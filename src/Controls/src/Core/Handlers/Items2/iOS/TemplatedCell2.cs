#nullable disable
using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	public class TemplatedCell2 : ItemsViewCell2, IPlatformMeasureInvalidationController
	{
		internal const string ReuseId = "Microsoft.Maui.Controls.TemplatedCell2";

		readonly WeakEventManager _weakEventManager = new();

		public event EventHandler<EventArgs> ContentSizeChanged
		{
			add => _weakEventManager.AddEventHandler(value);
			remove => _weakEventManager.RemoveEventHandler(value);
		}

		public event EventHandler<LayoutAttributesChangedEventArgs2> LayoutAttributesChanged
		{
			add => _weakEventManager.AddEventHandler(value);
			remove => _weakEventManager.RemoveEventHandler(value);
		}

		protected CGSize ConstrainedSize;

		protected nfloat ConstrainedDimension;

		WeakReference<DataTemplate> _currentTemplate;

		bool _bound;
		bool _measureInvalidated;
		bool _needsArrange;
		bool _hasArrangedSize;
		bool _hasNativeBoundsSize;
		bool _isArranging;
		bool _invalidatedDuringArrange;
		bool _requiresSafeAreaReconciliation;
		Size _measuredSize;
		Size _cachedConstraints;
		Size _lastArrangedSize;
		Size _lastNativeBoundsSize;
		nfloat _lastArrangedContentWidth;

		// Indicates the cell is being used as a supplementary view (group header/footer)
		internal bool isSupplementaryView = false;
		internal bool MeasureInvalidated => _measureInvalidated;

		// Flags changes confined to the header/footer, preventing unnecessary recycling and revalidation of templated cells.
		internal bool isHeaderOrFooterChanged = false;

		public DataTemplate CurrentTemplate
		{
			get => _currentTemplate is not null && _currentTemplate.TryGetTarget(out var target) ? target : null;
			private set => _currentTemplate = value is null ? null : new(value);
		}

		// Keep track of the cell size so we can verify whether a measure invalidation 
		// actually changed the size of the cell
		//Size _size;

		//internal CGSize CurrentSize => _size.ToCGSize();

		[Export("initWithFrame:")]
		[Microsoft.Maui.Controls.Internals.Preserve(Conditional = true)]
		public TemplatedCell2(CGRect frame) : base(frame)
		{

		}

		public UICollectionViewScrollDirection ScrollDirection { get; set; }

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		internal IPlatformViewHandler PlatformHandler { get; set; }

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		internal UIView PlatformView { get; set; }

		// Resolve the handler's view first; unwrapping a Shadow/Clip WrapperView allocates its Subviews array.
		MauiView CellSafeAreaView =>
			MauiView.GetCellSafeAreaView(PlatformHandler?.PlatformView as UIView) ?? MauiView.GetCellSafeAreaView(PlatformView);

		CollectionViewHandler2 CollectionViewHandler
		{
			get
			{
				if (PlatformHandler?.VirtualView is View view &&
					view.Parent is ItemsView itemsView &&
					itemsView.Handler is CollectionViewHandler2 handler)
				{
					return handler;
				}
				return null;
			}
		}

		internal void Unbind()
		{
			_bound = false;
			ResetArrangeState();

			if (PlatformHandler?.VirtualView is View view)
			{
				//view.MeasureInvalidated -= MeasureInvalidated;
				view.BindingContext = null;
				if (view.Parent is ItemsView itemsView)
				{
					if (!isSupplementaryView && PlatformView is not GeneralWrapperView)
						itemsView.PreserveUnboundTemplateRoot(view);

					itemsView.RemoveLogicalChild(view);
				}
			}
		}

		public override UICollectionViewLayoutAttributes PreferredLayoutAttributesFittingAttributes(
			UICollectionViewLayoutAttributes layoutAttributes)
		{
			var preferredAttributes = base.PreferredLayoutAttributesFittingAttributes(layoutAttributes);

			if (PlatformHandler?.VirtualView is { } virtualView)
			{
				var constraints = GetMeasureConstraints(preferredAttributes);
				var constraintsChanged = _cachedConstraints != constraints;
				var shouldArrangeInline = false;

				if (_measureInvalidated || constraintsChanged)
				{
					// External invalidations need a synchronous arrange even if the outer
					// size is unchanged. Arrange-induced invalidations only need another
					// inline arrange when measurement produces a different size.
					shouldArrangeInline = !_invalidatedDuringArrange || constraintsChanged;
					_invalidatedDuringArrange = false;

					// Preserve invalidations raised by Measure or Arrange for the next pass.
					_measureInvalidated = false;

					// Only use the cached first-item measurement for actual item cells (not headers/footers)
					if (!isSupplementaryView)
					{
						var cachedSize = GetCachedFirstItemSizeFromHandler();
						if (cachedSize != CGSize.Empty)
						{
							_measuredSize = cachedSize.ToSize();
							virtualView.Measure(constraints.Width, constraints.Height);
						}
						else
						{
							_measuredSize = virtualView.Measure(constraints.Width, constraints.Height);
							// If this is the first item being measured, cache it for MeasureFirstItem strategy
							SetCachedFirstItemSizeToHandler(_measuredSize.ToCGSize());
						}
					}
					else
					{
						// For headers/footers, always measure directly without using or updating the first-item cache
						_measuredSize = virtualView.Measure(constraints.Width, constraints.Height);

						// A collapsed header/footer does not reserve space, but Measure() still
						// reports the content size because visibility is not part of a layout
						// measure pass. Collapse the growing dimension explicitly (#30924).
						if (virtualView.Visibility == Microsoft.Maui.Visibility.Collapsed)
						{
							_measuredSize = ScrollDirection == UICollectionViewScrollDirection.Vertical
								? new Size(_measuredSize.Width, 0)
								: new Size(0, _measuredSize.Height);
						}
					}
					_cachedConstraints = constraints;
					_needsArrange = true;
					_requiresSafeAreaReconciliation = RequiresSafeAreaReconciliation(virtualView);
				}

				var preferredSize = preferredAttributes.Size;
				// Use measured size only when unconstrained
				var size = new Size(
					double.IsPositiveInfinity(constraints.Width) ? _measuredSize.Width : preferredSize.Width,
					double.IsPositiveInfinity(constraints.Height) ? _measuredSize.Height : preferredSize.Height
				);

				preferredAttributes.Frame = new CGRect(preferredAttributes.Frame.Location, size);
				preferredAttributes.ZIndex = 2;

				if (_needsArrange &&
					(shouldArrangeInline ||
						!_hasArrangedSize ||
						!size.ToCGSize().IsCloseTo(_lastArrangedSize)))
				{
					ArrangeVirtualView(virtualView, size);
				}

			}

			return preferredAttributes;
		}

		private protected virtual Size GetMeasureConstraints(UICollectionViewLayoutAttributes preferredAttributes)
		{
			var constraints = ScrollDirection == UICollectionViewScrollDirection.Vertical
				? new Size(preferredAttributes.Size.Width, double.PositiveInfinity)
				: new Size(double.PositiveInfinity, preferredAttributes.Size.Height);
			return constraints;
		}

		/// <summary>
		/// Gets the cached first item size from the handler for MeasureFirstItem optimization.
		/// </summary>
		private CGSize GetCachedFirstItemSizeFromHandler()
		{
			return CollectionViewHandler?.GetCachedFirstItemSize() ?? CGSize.Empty;
		}

		/// <summary>
		/// Sets the cached first item size to the handler for MeasureFirstItem optimization.
		/// </summary>
		private void SetCachedFirstItemSizeToHandler(CGSize size)
		{
			CollectionViewHandler?.SetCachedFirstItemSize(size);
		}

		public override void LayoutSubviews()
		{
			base.LayoutSubviews();

			if (PlatformHandler?.VirtualView is { } virtualView)
			{
				var boundsSize = Bounds.Size.ToSize();
				var needsFinalArrange = _needsArrange;
				// Preferred sizing can advance _lastArrangedSize before UIKit applies new bounds.
				var boundsChanged = _hasNativeBoundsSize && !Bounds.Size.IsCloseTo(_lastNativeBoundsSize);
				_hasNativeBoundsSize = true;
				_lastNativeBoundsSize = boundsSize;
				if (_requiresSafeAreaReconciliation ||
					virtualView is ISafeAreaView2 { HasExplicitSafeAreaEdges: true })
				{
					_requiresSafeAreaReconciliation = RequiresSafeAreaReconciliation(virtualView);
				}

				var mauiView = CellSafeAreaView;
				var appliesSafeArea = _requiresSafeAreaReconciliation ||
					mauiView is { CellSafeAreaOverride.IsEmpty: false };

				if (!needsFinalArrange && !_hasArrangedSize)
				{
					return;
				}

				if (!needsFinalArrange && !boundsChanged && !appliesSafeArea)
				{
					return;
				}

				// A same-size arrange-induced invalidation converges through the
				// descendants' own native layout passes; no cell-level arrange is owed.
				_needsArrange = false;

				var safeAreaChanged = false;
				if (appliesSafeArea && mauiView is not null)
				{
					var previousCellSafeArea = mauiView.CellSafeAreaOverride;
					MauiView.ApplyCellSafeAreaOverride(this, virtualView, mauiView);
					safeAreaChanged = !previousCellSafeArea.EqualsAtPixelLevel(mauiView.CellSafeAreaOverride, mauiView.GetEffectiveDisplayScale());
				}

				var measuredConstraintsMatchBounds = Bounds.Size.IsCloseTo(new Size(
					double.IsPositiveInfinity(_cachedConstraints.Width) ? boundsSize.Width : _cachedConstraints.Width,
					double.IsPositiveInfinity(_cachedConstraints.Height) ? boundsSize.Height : _cachedConstraints.Height));

				if (safeAreaChanged ||
					(boundsChanged && (needsFinalArrange || measuredConstraintsMatchBounds)))
				{
					ArrangeVirtualView(virtualView, boundsSize);
				}
				else if (_hasArrangedSize &&
					ContentView.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft &&
					ContentView.Bounds.Width != _lastArrangedContentWidth)
				{
					// Preferred sizing may mirror the root in the old native coordinate space.
					// Correct its position without another managed arrange of the item subtree.
					PlatformHandler.PlatformArrange(virtualView.Frame);
					_lastArrangedContentWidth = ContentView.Bounds.Width;
				}
			}
		}

		public override void PrepareForReuse()
		{
			// Keep the virtual tree attached for reuse; BindVirtualView always
			// revalidates layout after applying the next binding context.
			_bound = false;
			ResetArrangeState();
			isSupplementaryView = false;
			base.PrepareForReuse();
		}

		public void Bind(DataTemplate template, object bindingContext, ItemsView itemsView)
		{
			var ownerHandler = itemsView.Handler;
			View virtualView = null;
			if (CurrentTemplate != template)
			{
				CurrentTemplate = template;
				virtualView = template.CreateContent(bindingContext, itemsView) as View;
			}
			else if (PlatformHandler?.VirtualView is View existingView)
			{
				virtualView = existingView;
			}

			BindVirtualView(virtualView, bindingContext, itemsView, false, ownerHandler);
		}

		public void Bind(View virtualView, ItemsView itemsView)
		{
			BindVirtualView(virtualView, itemsView.BindingContext, itemsView, true, ownerHandler: null);
		}

		void BindVirtualView(View virtualView, object bindingContext, ItemsView itemsView, bool needsContainer, IElementHandler ownerHandler)
		{
			ResetArrangeState();

			var oldElement = PlatformHandler?.VirtualView as View;

			if (oldElement is not null && oldElement != virtualView && isHeaderOrFooterChanged)
			{
				var oldPlatformView = PlatformView;
				var oldUnderlyingView = PlatformHandler.PlatformView;
				var callerOwned = oldPlatformView is GeneralWrapperView;
				oldElement.BindingContext = null;
				itemsView.RemoveLogicalChild(oldElement);
				ReleasePlatformView(oldPlatformView, oldUnderlyingView);

				if (!callerOwned)
					itemsView.DisconnectSupersededTemplatedItemView(oldElement);
			}

			if (PlatformHandler is null && virtualView is not null)
			{
				if (AbortIfOwnerChanged(virtualView, null, null))
					return;

				// Match CV1 by applying bindings before creating the platform tree.
				virtualView.BindingContext = bindingContext;

				if (AbortIfOwnerChanged(virtualView, null, null))
					return;

				var mauiContext = itemsView.FindMauiContext()!;

				var nativeView = virtualView.ToPlatform(mauiContext);

				// Wait for handler realization to complete before making the root visible to teardown.
				if (AbortIfOwnerChanged(virtualView, null, null))
					return;

				if (needsContainer)
				{
					PlatformView = new GeneralWrapperView(virtualView, mauiContext);
				}
				else
				{
					PlatformView = nativeView;
				}

				PlatformHandler = virtualView.Handler as IPlatformViewHandler;
				var underlyingView = PlatformHandler?.PlatformView;
				if (!needsContainer)
					itemsView.TrackTemplatedItemView(virtualView);

				SetupPlatformView(PlatformView, needsContainer);
				ContentView.MarkAsCrossPlatformLayoutBacking();

				if (AbortIfOwnerChanged(virtualView, nativeView, underlyingView))
					return;
				itemsView.AddLogicalChild(virtualView);
				if (AbortIfOwnerChanged(virtualView, nativeView, underlyingView))
					return;

				if (this.Selected)
				{
					UpdateVisualStates();
					UpdateSelectionColor();
					if (AbortIfOwnerChanged(virtualView, nativeView, underlyingView))
						return;
				}
			}

			if (PlatformHandler?.VirtualView is View view)
			{
				var platformView = PlatformView;
				var underlyingView = PlatformHandler.PlatformView;
				view.SetValueFromRenderer(BindableObject.BindingContextProperty, bindingContext);
				if (AbortIfOwnerChanged(view, platformView, underlyingView))
					return;

				if (view.Parent is null)
				{
					itemsView.AddLogicalChild(view);
					if (AbortIfOwnerChanged(view, platformView, underlyingView))
						return;
				}
			}

			_bound = true;
			((IPlatformMeasureInvalidationController)this).InvalidateMeasure();
			this.UpdateAccessibilityTraits(itemsView);

			bool AbortIfOwnerChanged(View view, UIView platformView, UIView underlyingView)
			{
				if (!OwnerHandlerChanged(itemsView, ownerHandler))
					return false;

				CurrentTemplate = null;
				_bound = false;
				if (ReferenceEquals(view.Parent, itemsView))
					itemsView.RemoveLogicalChild(view);
				if (view.Parent is null)
					view.DisconnectHandlers();
				ReleasePlatformView(platformView, underlyingView);
				return true;
			}
		}

		static bool OwnerHandlerChanged(ItemsView itemsView, IElementHandler ownerHandler) =>
			ownerHandler is not null && !ReferenceEquals(itemsView.Handler, ownerHandler);

		void ReleasePlatformView(UIView platformView, UIView underlyingView)
		{
			if (ReferenceEquals(PlatformView, platformView))
			{
				PlatformHandler = null;
				PlatformView = null;
			}

			if (platformView is not null && platformView.Superview == ContentView)
				platformView.RemoveFromSuperview();
			// Disconnecting a wrapped handler can replace the wrapper with its underlying view.
			if (underlyingView is not null && !ReferenceEquals(underlyingView, platformView) && underlyingView.Superview == ContentView)
				underlyingView.RemoveFromSuperview();
		}

		void ArrangeVirtualView(IView virtualView, Size size)
		{
			_lastArrangedContentWidth = ContentView.Bounds.Width;
			_isArranging = true;
			try
			{
				virtualView.Arrange(new Rect(Point.Zero, size));
			}
			finally
			{
				_isArranging = false;
			}

			_lastArrangedSize = size;
			_hasArrangedSize = true;
		}

		static bool RequiresSafeAreaReconciliation(IView virtualView)
		{
			if (virtualView is not ISafeAreaView2 { HasExplicitSafeAreaEdges: true } safeView)
			{
				return false;
			}

			var leftRegion = safeView.GetSafeAreaRegionsForEdge(0);
			var topRegion = safeView.GetSafeAreaRegionsForEdge(1);
			var rightRegion = safeView.GetSafeAreaRegionsForEdge(2);
			var bottomRegion = safeView.GetSafeAreaRegionsForEdge(3);

			return leftRegion != topRegion ||
				topRegion != rightRegion ||
				rightRegion != bottomRegion;
		}

		void ResetArrangeState()
		{
			_measureInvalidated = false;
			_needsArrange = false;
			_hasArrangedSize = false;
			_invalidatedDuringArrange = false;
			_requiresSafeAreaReconciliation = false;
			_lastArrangedSize = default;
			// Retain _cachedConstraints so MeasureFirstItem cells can reuse the
			// first-item measurement when the collection constraints are unchanged.

			if (CellSafeAreaView is MauiView mauiView && !mauiView.CellSafeAreaOverride.IsEmpty)
			{
				mauiView.CellSafeAreaOverride = SafeAreaPadding.Empty;
			}
		}

		bool IsUsingVSMForSelectionColor(View view)
		{
			var groups = VisualStateManager.GetVisualStateGroups(view);
			for (var groupIndex = 0; groupIndex < groups.Count; groupIndex++)
			{
				var group = groups[groupIndex];
				for (var stateIndex = 0; stateIndex < group.States.Count; stateIndex++)
				{
					var state = group.States[stateIndex];
					if (state.Name != VisualStateManager.CommonStates.Selected)
					{
						continue;
					}

					for (var setterIndex = 0; setterIndex < state.Setters.Count; setterIndex++)
					{
						var setter = state.Setters[setterIndex];
						if (setter.Property.PropertyName == VisualElement.BackgroundColorProperty.PropertyName ||
							setter.Property.PropertyName == VisualElement.BackgroundProperty.PropertyName)
						{
							return true;
						}
					}
				}
			}

			return false;
		}
		public override bool Selected
		{
			get => base.Selected;
			set
			{
				base.Selected = value;

				UpdateVisualStates();

				if (base.Selected)
				{
					// This must be called here otherwise the first item will have a gray background
					UpdateSelectionColor();
				}
			}
		}

		//protected abstract (bool, Size) NeedsContentSizeUpdate(Size currentSize);

		// void MeasureInvalidated(object sender, EventArgs args)
		// {
		// 	var (needsUpdate, toSize) = NeedsContentSizeUpdate(_size);
		//
		// 	if (!needsUpdate)
		// 	{
		// 		return;
		// 	}
		//
		// 	// Cache the size for next time
		// 	_size = toSize;
		//
		// 	// Let the controller know that things need to be laid out again
		// 	OnContentSizeChanged();
		// }

		protected void OnContentSizeChanged()
		{
			_weakEventManager.HandleEvent(this, EventArgs.Empty, nameof(ContentSizeChanged));
		}

		protected void OnLayoutAttributesChanged(UICollectionViewLayoutAttributes newAttributes)
		{
			_weakEventManager.HandleEvent(this, new LayoutAttributesChangedEventArgs2(newAttributes), nameof(LayoutAttributesChanged));
		}

		//protected abstract bool AttributesConsistentWithConstrainedDimension(UICollectionViewLayoutAttributes attributes);

		void UpdateVisualStates()
		{
			if (PlatformHandler?.VirtualView is VisualElement element)
			{
				element.IsItemSelected = Selected;
			}
		}

		void UpdateSelectionColor()
		{
			if (PlatformHandler?.VirtualView is not View view)
			{
				return;
			}

			UpdateSelectionColor(view);
		}

		void UpdateSelectionColor(View view)
		{
			if (SelectedBackgroundView is null)
			{
				return;
			}

			// Prevents the use of default color when there are VisualStateManager with Selected state setting the background color
			// First we check whether the cell has the default selected background color; if it does, then we should check
			// to see if the cell content is the VSM to set a selected color

			if (ColorExtensions.AreEqual(SelectedBackgroundView.BackgroundColor, ColorExtensions.Gray) && IsUsingVSMForSelectionColor(view))
			{
				SelectedBackgroundView.BackgroundColor = UIColor.Clear;
			}
		}

		void IPlatformMeasureInvalidationController.InvalidateAncestorsMeasuresWhenMovedToWindow()
		{
			// This is a no-op
		}

		bool IPlatformMeasureInvalidationController.InvalidateMeasure(bool isPropagating)
		{
			// If the cell is not bound (or getting unbounded), we don't want to measure it
			// and cause a useless and harming InvalidateLayout on the collection view layout
			if (!_measureInvalidated && _bound)
			{
				_measureInvalidated = true;
				_invalidatedDuringArrange = _isArranging;
				return true;
			}

			if (_measureInvalidated && _bound)
			{
				// Keep this true only when every coalesced invalidation occurred during Arrange.
				_invalidatedDuringArrange &= _isArranging;
			}

			return false;
		}
	}
}
