#nullable disable
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Flex = Microsoft.Maui.Layouts.Flex;

namespace Microsoft.Maui.Controls
{
	/// <summary>A Flexbox-like layout that lays out child elements in optionally wrappable rows or columns of child elements.</summary>
	/// <remarks>To opt into measuring and arranging explicit sizes consistently with margins,
	/// set the <c>Microsoft.Maui.Controls.FlexLayout.UseExplicitContentSize</c> AppContext switch
	/// before attaching a FlexLayout to its parent.</remarks>
	[ContentProperty(nameof(Children))]
	public class FlexLayout : Layout, IFlexLayout, ILayoutChildList
	{
		Flex.Item _root;

		/// <summary>Bindable property for attached property <see cref="Direction"/>.</summary>
		[BindableProperty<FlexDirection>]
		public static readonly BindableProperty DirectionProperty =
			BindableProperty<FlexDirection>.CreateCompatible(nameof(Direction), typeof(FlexLayout), FlexDirection.Row,
									propertyChanged: OnDirectionPropertyChanged);

		/// <summary>Bindable property for attached property <see cref="JustifyContent"/>.</summary>
		[BindableProperty<FlexJustify>]
		public static readonly BindableProperty JustifyContentProperty =
			BindableProperty<FlexJustify>.CreateCompatible(nameof(JustifyContent), typeof(FlexLayout), FlexJustify.Start,
									propertyChanged: OnJustifyContentPropertyChanged);

		/// <summary>Bindable property for attached property <see cref="AlignContent"/>.</summary>
		[BindableProperty<FlexAlignContent>]
		public static readonly BindableProperty AlignContentProperty =
			BindableProperty<FlexAlignContent>.CreateCompatible(nameof(AlignContent), typeof(FlexLayout), FlexAlignContent.Stretch,
									propertyChanged: OnAlignContentPropertyChanged);

		/// <summary>Bindable property for attached property <see cref="AlignItems"/>.</summary>
		[BindableProperty<FlexAlignItems>]
		public static readonly BindableProperty AlignItemsProperty =
			BindableProperty<FlexAlignItems>.CreateCompatible(nameof(AlignItems), typeof(FlexLayout), FlexAlignItems.Stretch,
									propertyChanged: OnAlignItemsPropertyChanged);

		/// <summary>Bindable property for attached property <see cref="Position"/>.</summary>
		[BindableProperty<FlexPosition>]
		public static readonly BindableProperty PositionProperty =
			BindableProperty<FlexPosition>.CreateCompatible(nameof(Position), typeof(FlexLayout), FlexPosition.Relative,
									propertyChanged: OnPositionPropertyChanged);

		/// <summary>Bindable property for attached property <see cref="Wrap"/>.</summary>
		[BindableProperty<FlexWrap>]
		public static readonly BindableProperty WrapProperty =
			BindableProperty<FlexWrap>.CreateCompatible(nameof(Wrap), typeof(FlexLayout), FlexWrap.NoWrap,
									propertyChanged: OnWrapPropertyChanged);

		/// <summary>Bindable property for attached property <c>Order</c>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty OrderProperty =
			BindableProperty<int>.CreateCompatible("Order", typeof(FlexLayout), default(int),
											propertyChanging: static (bindable, _, _) => MarkFlexItemPropertiesDirty(bindable), propertyChanged: OnOrderPropertyChanged);

		/// <summary>Bindable property for attached property <c>Grow</c>.</summary>
		[BindableProperty<float>]
		public static readonly BindableProperty GrowProperty =
			BindableProperty<float>.CreateCompatible("Grow", typeof(FlexLayout), default(float),
											propertyChanging: static (bindable, _, _) => MarkFlexItemPropertiesDirty(bindable), propertyChanged: OnGrowPropertyChanged, validateValue: (bindable, value) => value >= 0);

		/// <summary>Bindable property for attached property <c>Shrink</c>.</summary>
		[BindableProperty<float>]
		public static readonly BindableProperty ShrinkProperty =
			BindableProperty<float>.CreateCompatible("Shrink", typeof(FlexLayout), 1f,
											propertyChanging: static (bindable, _, _) => MarkFlexItemPropertiesDirty(bindable), propertyChanged: OnShrinkPropertyChanged, validateValue: (bindable, value) => value >= 0);

		/// <summary>Bindable property for attached property <c>AlignSelf</c>.</summary>
		[BindableProperty<FlexAlignSelf>]
		public static readonly BindableProperty AlignSelfProperty =
			BindableProperty<FlexAlignSelf>.CreateCompatible("AlignSelf", typeof(FlexLayout), FlexAlignSelf.Auto,
											propertyChanging: static (bindable, _, _) => MarkFlexItemPropertiesDirty(bindable), propertyChanged: OnAlignSelfPropertyChanged);

		/// <summary>Bindable property for attached property <c>Basis</c>.</summary>
		[BindableProperty<FlexBasis>]
		public static readonly BindableProperty BasisProperty =
			BindableProperty<FlexBasis>.CreateCompatible("Basis", typeof(FlexLayout), FlexBasis.Auto,
											propertyChanging: static (bindable, _, _) => MarkFlexItemPropertiesDirty(bindable), propertyChanged: OnBasisPropertyChanged);

		/// <summary>Gets or sets the flex direction for child elements within this layout.</summary>
		/// <remarks>The following image shows the options for</remarks>
		public FlexDirection Direction
		{
			get => GetValue((BindableProperty<FlexDirection>)DirectionProperty);
			set => SetValue((BindableProperty<FlexDirection>)DirectionProperty, value);
		}

		/// <summary>Gets or sets a value that that describes how child elements are justified when there is extra space around them.</summary>
		/// <remarks>The following image shows options for</remarks>
		public FlexJustify JustifyContent
		{
			get => GetValue((BindableProperty<FlexJustify>)JustifyContentProperty);
			set => SetValue((BindableProperty<FlexJustify>)JustifyContentProperty, value);
		}

		/// <summary>Gets or sets a value that controls how multiple rows or columns of child elements are aligned.</summary>
		/// <remarks>This property behaves similarly to</remarks>
		public FlexAlignContent AlignContent
		{
			get => GetValue((BindableProperty<FlexAlignContent>)AlignContentProperty);
			set => SetValue((BindableProperty<FlexAlignContent>)AlignContentProperty, value);
		}

		/// <summary>Gets or sets a value that controls how child elements are arranged within their row or column.</summary>
		/// <remarks>The following image shows the options for</remarks>
		public FlexAlignItems AlignItems
		{
			get => GetValue((BindableProperty<FlexAlignItems>)AlignItemsProperty);
			set => SetValue((BindableProperty<FlexAlignItems>)AlignItemsProperty, value);
		}

		/// <summary>Gets or sets a value that controls whether the coordinates of child elements are specified in absolute or relative terms. This is a bindable property.</summary>
		public FlexPosition Position
		{
			get => GetValue((BindableProperty<FlexPosition>)PositionProperty);
			set => SetValue((BindableProperty<FlexPosition>)PositionProperty, value);
		}

		/// <summary>Gets or sets a value that controls whether and how child elements within this layout wrap. This is a bindable property.</summary>
		public FlexWrap Wrap
		{
			get => GetValue((BindableProperty<FlexWrap>)WrapProperty);
			set => SetValue((BindableProperty<FlexWrap>)WrapProperty, value);
		}

		/// <summary>Gets the order that this element appears in the flex layout.</summary>
		/// <param name="bindable">The element to get the order for.</param>
		/// <returns>The order value for the element.</returns>
		public static int GetOrder(BindableObject bindable)
			=> bindable.GetValue((BindableProperty<int>)OrderProperty);

		/// <summary>Sets the order that this element appears in the flex layout.</summary>
		/// <param name="bindable">The element to set the order for.</param>
		/// <param name="value">The order value to set.</param>
		public static void SetOrder(BindableObject bindable, int value)
			=> bindable.SetValue((BindableProperty<int>)OrderProperty, value);

		/// <summary>Gets the flex grow factor for the element.</summary>
		/// <param name="bindable">The element to get the grow factor for.</param>
		/// <returns>The grow factor value.</returns>
		public static float GetGrow(BindableObject bindable)
			=> bindable.GetValue((BindableProperty<float>)GrowProperty);

		/// <summary>Sets the flex grow factor for the element.</summary>
		/// <param name="bindable">The element to set the grow factor for.</param>
		/// <param name="value">The grow factor value to set.</param>
		public static void SetGrow(BindableObject bindable, float value)
			=> bindable.SetValue((BindableProperty<float>)GrowProperty, value);

		/// <summary>Gets the flex shrink factor for the element.</summary>
		/// <param name="bindable">The element to get the shrink factor for.</param>
		/// <returns>The shrink factor value.</returns>
		public static float GetShrink(BindableObject bindable)
			=> bindable.GetValue((BindableProperty<float>)ShrinkProperty);

		/// <summary>Sets the flex shrink factor for the element.</summary>
		/// <param name="bindable">The element to set the shrink factor for.</param>
		/// <param name="value">The shrink factor value to set.</param>
		public static void SetShrink(BindableObject bindable, float value)
			=> bindable.SetValue((BindableProperty<float>)ShrinkProperty, value);

		/// <summary>Gets the self-alignment override for the element within the flex layout.</summary>
		/// <param name="bindable">The element to get the alignment for.</param>
		/// <returns>The self-alignment value.</returns>
		public static FlexAlignSelf GetAlignSelf(BindableObject bindable)
			=> bindable.GetValue((BindableProperty<FlexAlignSelf>)AlignSelfProperty);

		/// <summary>Sets the self-alignment override for the element within the flex layout.</summary>
		/// <param name="bindable">The element to set the alignment for.</param>
		/// <param name="value">The self-alignment value to set.</param>
		public static void SetAlignSelf(BindableObject bindable, FlexAlignSelf value)
			=> bindable.SetValue((BindableProperty<FlexAlignSelf>)AlignSelfProperty, value);

		/// <summary>Gets the flex basis (initial size) for the element along the main axis.</summary>
		/// <param name="bindable">The element to get the basis for.</param>
		/// <returns>The flex basis value.</returns>
		public static FlexBasis GetBasis(BindableObject bindable)
			=> bindable.GetValue((BindableProperty<FlexBasis>)BasisProperty);

		/// <summary>Sets the flex basis (initial size) for the element along the main axis.</summary>
		/// <param name="bindable">The element to set the basis for.</param>
		/// <param name="value">The flex basis value to set.</param>
		public static void SetBasis(BindableObject bindable, FlexBasis value)
			=> bindable.SetValue((BindableProperty<FlexBasis>)BasisProperty, value);

		[BindableProperty<Flex.Item>]
		static readonly BindableProperty FlexItemProperty =
			BindableProperty<Flex.Item>.CreateCompatible("FlexItem", typeof(FlexLayout), null);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static Flex.Item GetFlexItem(BindableObject bindable)
			=> bindable.GetValue((BindableProperty<Flex.Item>)FlexItemProperty);

		// The Flex.Item values for these attached properties are refreshed lazily from the
		// BindableObject on the next layout pass. Marking the item in both the changing and the
		// changed callbacks keeps it dirty until after the new value is stored, so layouts run by
		// PropertyChanging/PropertyChanged subscribers and reentrant ClearValue calls cannot leave
		// a stale value behind.
		static bool MarkFlexItemPropertiesDirty(BindableObject bindable)
		{
			if (!bindable.IsSet(FlexItemProperty))
				return false;
			GetFlexItem(bindable).NeedsFlexPropertiesUpdate = true;
			return true;
		}

		static void OnOrderPropertyChanged(BindableObject bindable, int oldValue, int newValue)
		{
			if (MarkFlexItemPropertiesDirty(bindable))
				((VisualElement)bindable).InvalidateMeasureInternal(InvalidationTrigger.Undefined);
		}

		static void OnGrowPropertyChanged(BindableObject bindable, float oldValue, float newValue)
		{
			if (MarkFlexItemPropertiesDirty(bindable))
				((VisualElement)bindable).InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
		}

		static void OnShrinkPropertyChanged(BindableObject bindable, float oldValue, float newValue)
		{
			if (MarkFlexItemPropertiesDirty(bindable))
				((VisualElement)bindable).InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
		}

		static void OnAlignSelfPropertyChanged(BindableObject bindable, FlexAlignSelf oldValue, FlexAlignSelf newValue)
		{
			if (MarkFlexItemPropertiesDirty(bindable))
				((VisualElement)bindable).InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
		}

		static void OnBasisPropertyChanged(BindableObject bindable, FlexBasis oldValue, FlexBasis newValue)
		{
			if (MarkFlexItemPropertiesDirty(bindable))
				((VisualElement)bindable).InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
		}

		static void OnDirectionPropertyChanged(BindableObject bindable, FlexDirection oldValue, FlexDirection newValue)
		{
			var flexLayout = bindable as FlexLayout;
			if (flexLayout._root == null)
				return;
			flexLayout._root.Direction = (Flex.Direction)newValue;
			flexLayout.InvalidateMeasure();
		}

		static void OnJustifyContentPropertyChanged(BindableObject bindable, FlexJustify oldValue, FlexJustify newValue)
		{
			var flexLayout = bindable as FlexLayout;
			if (flexLayout._root == null)
				return;
			flexLayout._root.JustifyContent = (Flex.Justify)newValue;
			flexLayout.InvalidateMeasure();
		}

		static void OnAlignContentPropertyChanged(BindableObject bindable, FlexAlignContent oldValue, FlexAlignContent newValue)
		{
			var flexLayout = bindable as FlexLayout;
			if (flexLayout._root == null)
				return;
			flexLayout._root.AlignContent = (Flex.AlignContent)newValue;
			flexLayout.InvalidateMeasure();
		}

		static void OnAlignItemsPropertyChanged(BindableObject bindable, FlexAlignItems oldValue, FlexAlignItems newValue)
		{
			var flexLayout = (FlexLayout)bindable;
			if (flexLayout._root == null)
				return;
			flexLayout._root.AlignItems = (Flex.AlignItems)newValue;
			flexLayout.InvalidateMeasure();
		}

		static void OnPositionPropertyChanged(BindableObject bindable, FlexPosition oldValue, FlexPosition newValue)
		{
			var flexLayout = (FlexLayout)bindable;
			if (flexLayout._root == null)
				return;
			flexLayout._root.Position = (Flex.Position)newValue;
			flexLayout.InvalidateMeasure();
		}

		static void OnWrapPropertyChanged(BindableObject bindable, FlexWrap oldValue, FlexWrap newValue)
		{
			var flexLayout = bindable as FlexLayout;
			if (flexLayout._root == null)
				return;
			flexLayout._root.Wrap = (Flex.Wrap)newValue;
			flexLayout.InvalidateMeasure();
		}

		// Only non-BindableObject children store their attached values here, so create it on first use.
		Dictionary<IView, FlexInfo> _viewInfo;

		FlexInfo GetViewInfo(IView view)
		{
			ArgumentNullException.ThrowIfNull(view, "key");
			return _viewInfo is not null ? _viewInfo[view] : throw new KeyNotFoundException();
		}

		class FlexInfo
		{
			public int Order { get; set; }
			public float Grow { get; set; }
			public float Shrink { get; set; }
			public FlexAlignSelf AlignSelf { get; set; }
			public FlexBasis Basis { get; set; }
			public Flex.Item FlexItem { get; set; }
		}

		public int GetOrder(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<int>)OrderProperty),
				_ => GetViewInfo(view).Order,
			};
		}

		public void SetOrder(IView view, int order)
		{
			switch (view)
			{
				case BindableObject bo:
					bo.SetValue((BindableProperty<int>)OrderProperty, order);
					break;
				default:
					GetViewInfo(view).Order = order;
					break;
			}
		}

		public float GetGrow(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<float>)GrowProperty),
				_ => GetViewInfo(view).Grow,
			};
		}

		public void SetGrow(IView view, float grow)
		{
			switch (view)
			{
				case BindableObject bo:
					bo.SetValue((BindableProperty<float>)GrowProperty, grow);
					break;
				default:
					GetViewInfo(view).Grow = grow;
					break;
			}
		}

		public float GetShrink(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<float>)ShrinkProperty),
				_ => GetViewInfo(view).Shrink,
			};
		}

		public void SetShrink(IView view, float shrink)
		{
			switch (view)
			{
				case BindableObject bo:
					bo.SetValue((BindableProperty<float>)ShrinkProperty, shrink);
					break;
				default:
					GetViewInfo(view).Shrink = shrink;
					break;
			}
		}

		public FlexAlignSelf GetAlignSelf(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<FlexAlignSelf>)AlignSelfProperty),
				_ => GetViewInfo(view).AlignSelf,
			};
		}

		public void SetAlignSelf(IView view, FlexAlignSelf alignSelf)
		{
			switch (view)
			{
				case BindableObject bo:
					bo.SetValue((BindableProperty<FlexAlignSelf>)AlignSelfProperty, alignSelf);
					break;
				default:
					GetViewInfo(view).AlignSelf = alignSelf;
					break;
			}
		}

		public FlexBasis GetBasis(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<FlexBasis>)BasisProperty),
				_ => GetViewInfo(view).Basis,
			};
		}

		public void SetBasis(IView view, FlexBasis basis)
		{
			switch (view)
			{
				case BindableObject bo:
					bo.SetValue((BindableProperty<FlexBasis>)BasisProperty, basis);
					break;
				default:
					GetViewInfo(view).Basis = basis;
					break;
			}
		}

		internal Flex.Item GetFlexItem(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<Flex.Item>)FlexItemProperty),
				_ => GetViewInfo(view).FlexItem,
			};
		}

		void SetFlexItem(IView view, Flex.Item flexItem)
		{
			switch (view)
			{
				case BindableObject bo:
					bo.SetValue((BindableProperty<Flex.Item>)FlexItemProperty, flexItem);
					break;
				default:
					GetViewInfo(view).FlexItem = flexItem;
					break;
			}
		}

		Thickness GetMargin(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<Thickness>)MarginProperty),
				_ => view.Margin
			};
		}

		double GetWidth(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<double>)WidthRequestProperty),
				_ => view.Width
			};
		}

		double GetHeight(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<double>)HeightRequestProperty),
				_ => view.Height
			};
		}

		// Clamp an explicit size by the view's minimum and maximum, as its own measure does, so
		// the engine sizes the item at the size the view is actually arranged at
		static double ResolveExplicitSize(double explicitSize, double minimum, double maximum) =>
			LayoutManager.ResolveConstraints(double.PositiveInfinity, explicitSize, explicitSize, minimum, maximum);

		bool GetIsVisible(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<bool>)IsVisibleProperty),
				_ => view.Visibility != Visibility.Collapsed
			};
		}

		void InitItemProperties(IView view, Flex.Item item)
		{
			InitFlexProperties(view, item);
			UpdateItemProperties(view, item);
		}

		void InitFlexProperties(IView view, Flex.Item item)
		{
			item.Order = GetOrder(view);
			item.Grow = GetGrow(view);
			item.Shrink = GetShrink(view);
			item.Basis = GetBasis(view).ToFlexBasis();
			item.AlignSelf = (Flex.AlignSelf)GetAlignSelf(view);
			item.NeedsFlexPropertiesUpdate = false;
		}

		void UpdateItemProperties(IView view, Flex.Item item)
		{
			var (mleft, mtop, mright, mbottom) = GetMargin(view);
			item.MarginLeft = (float)mleft;
			item.MarginTop = (float)mtop;
			item.MarginRight = (float)mright;
			item.MarginBottom = (float)mbottom;
			bool useExplicitContentSize = _root.UseExplicitContentSize;
			item.HasNonFillMainAxisAlignment = useExplicitContentSize && _root.Wrap != Flex.Wrap.NoWrap &&
				(_root.Direction is Flex.Direction.Row or Flex.Direction.RowReverse
					? view.HorizontalLayoutAlignment : view.VerticalLayoutAlignment) != Primitives.LayoutAlignment.Fill;
			var width = GetWidth(view);
			item.Width = width < 0 ? float.NaN : (float)(useExplicitContentSize ? ResolveExplicitSize(width, view.MinimumWidth, view.MaximumWidth) : width);
			var height = GetHeight(view);
			item.Height = height < 0 ? float.NaN : (float)(useExplicitContentSize ? ResolveExplicitSize(height, view.MinimumHeight, view.MaximumHeight) : height);
			item.IsVisible = GetIsVisible(view);

			if (view is IPadding viewWithPadding)
			{
				var (pleft, ptop, pright, pbottom) = viewWithPadding.Padding;
				item.PaddingLeft = (float)pleft;
				item.PaddingTop = (float)ptop;
				item.PaddingRight = (float)pright;
				item.PaddingBottom = (float)pbottom;
			}
		}

		// Until we can rewrite the FlexLayout engine to handle measurement properly (without the "in measure mode" hacks)
		// we need to replace the default implementation of CrossPlatformMeasure.
		// And we need to disable the public API analyzer briefly, because it doesn't understand hiding.
		new public Graphics.Size CrossPlatformMeasure(double widthConstraint, double heightConstraint)
		{
			if (_root is null)
			{
				return Graphics.Size.Zero;
			}

			var layoutManager = _layoutManager ??= CreateLayoutManager();

			Graphics.Size result;
			InMeasureMode = true;
			try
			{
				result = layoutManager.Measure(widthConstraint, heightConstraint);
			}
			finally
			{
				InMeasureMode = false;
			}

			MeasureNestedFlexLayouts();

			return result;
		}

		void MeasureNestedFlexLayouts()
		{
			if (_root is not { } root)
			{
				return;
			}

			var itemBounds = (IFlexLayoutItemBounds)this;
			for (int i = 0; i < Count; i++)
			{
				var child = this[i];
				if (child is not FlexLayout nested || nested._root?.Parent != root || !nested.IsVisible)
				{
					continue;
				}

				// The engine lays out the nested item's children but does not measure the view
				// itself. Use the same bounds as Arrange once flex sizing is done.
				var bounds = itemBounds.GetFlexItemBounds(child);
				var margin = child.Margin;
				child.Measure(
					Math.Max(bounds.Width, margin.HorizontalThickness),
					Math.Max(bounds.Height, margin.VerticalThickness));
			}
		}

		internal bool InMeasureMode { get; set; }

		bool IsHorizontalMainAxis => Direction is FlexDirection.Row or FlexDirection.RowReverse;

		internal override Rect ComputeArrangeFrame(Rect bounds)
		{
			if (Parent is not FlexLayout parent ||
				parent._layoutManager is not FlexLayoutManager ||
				_root is not { Position: Flex.Position.Relative, Shrink: > 0 } item ||
				item.Parent != parent._root)
			{
				return base.ComputeArrangeFrame(bounds);
			}

			// A handler can report the explicit request even when flex assigned a smaller slot.
			// Limit the size used for alignment without losing the measured size for a later arrange.
			var desiredSize = ((IView)this).DesiredSize;
			if (parent.IsHorizontalMainAxis)
				desiredSize.Width = Math.Min(desiredSize.Width, Math.Max(bounds.Width, Margin.HorizontalThickness));
			else
				desiredSize.Height = Math.Min(desiredSize.Height, Math.Max(bounds.Height, Margin.VerticalThickness));

			return this.ComputeFrame(bounds, desiredSize);
		}

		void AddFlexItem(int index, IView child)
		{
			if (_root == null)
				return;

			if (child is not BindableObject)
			{
				// If this is a pure Core IView, we need to track all the flex properties
				// locally because we don't have attached properties for them
				(_viewInfo ??= new()).Add(child, new FlexInfo());
			}

			var item = (child as FlexLayout)?._root ?? new Flex.Item();
			InitItemProperties(child, item);
			if (child is not FlexLayout)
			{
				(float Request, float Content) measuredWidth = (float.NaN, 0);
				(float Request, float Content) measuredHeight = (float.NaN, 0);
				item.SelfSizing = (Flex.Item it, ref float w, ref float h, bool inMeasureMode) =>
				{
					Size request;
					bool useExplicitContentSize = it.Parent.UseExplicitContentSize;
					bool useMainAxisContentSize = it.UsesContentSizeOnWrappingMainAxis;
					bool mainAxisIsHorizontal = IsHorizontalMainAxis;

					if (inMeasureMode)
					{
						var sizeConstraints = item.GetConstraints();

						sizeConstraints.Width = (inMeasureMode && sizeConstraints.Width == 0) ? double.PositiveInfinity : sizeConstraints.Width;
						sizeConstraints.Height = (inMeasureMode && sizeConstraints.Height == 0) ? double.PositiveInfinity : sizeConstraints.Height;
						// An explicit request already reserves the child's size. Reducing its measure
						// constraint by the margin would make the platform content smaller (#41519).
						double requestedWidth = useExplicitContentSize ? it.Width : GetWidth(child);
						double requestedHeight = useExplicitContentSize ? it.Height : GetHeight(child);
						bool hasExplicitWidth = requestedWidth >= 0;
						bool hasExplicitHeight = requestedHeight >= 0;

						// Fix for #27520: GetConstraints() returns the whole container size, but an
						// auto-sized item can never be arranged larger than that container minus its
						// own margins — grow/shrink only redistribute space within those bounds.
						// Measuring with the wider constraint lets wrapping content (e.g. Label
						// text) wrap against a width it will never receive at arrange time, and
						// the overflowing line ends up cut off. Tighten each axis by the item's
						// margins first when the arrange path also subtracts them twice.
						if (!hasExplicitWidth && !(useMainAxisContentSize && mainAxisIsHorizontal) &&
							!double.IsPositiveInfinity(sizeConstraints.Width))
						{
							sizeConstraints.Width = Math.Max(0, sizeConstraints.Width - (it.MarginLeft + it.MarginRight));
						}

						if (!hasExplicitHeight && !(useMainAxisContentSize && !mainAxisIsHorizontal) &&
							!double.IsPositiveInfinity(sizeConstraints.Height))
						{
							sizeConstraints.Height = Math.Max(0, sizeConstraints.Height - (it.MarginTop + it.MarginBottom));
						}

						if (useMainAxisContentSize && !it.Basis.IsAuto)
						{
							// Match ComputeFrame: a filling child's maximum limits content, not the margins.
							if (mainAxisIsHorizontal && !hasExplicitWidth && !float.IsNaN(w))
							{
								double margin = child.Margin.HorizontalThickness;
								double slot = it.HasNonFillMainAxisAlignment ? w : Math.Min(w, child.MaximumWidth + margin);
								sizeConstraints.Width = Math.Max(margin, Math.Min(sizeConstraints.Width, slot));
							}
							else if (!mainAxisIsHorizontal && !hasExplicitHeight && !float.IsNaN(h))
							{
								double margin = child.Margin.VerticalThickness;
								double slot = it.HasNonFillMainAxisAlignment ? h : Math.Min(h, child.MaximumHeight + margin);
								sizeConstraints.Height = Math.Max(margin, Math.Min(sizeConstraints.Height, slot));
							}
						}

						// In the cross axis, an explicit size takes precedence over the engine slot.
						// Explicit requests are content sizes (the item's resolved size, clamped by
						// its minimum and maximum), so include the margin that the child's measure
						// pass will remove. Auto-sized items use the engine's cross-axis size (w/h),
						// which already accounts for the margin.
						if (mainAxisIsHorizontal)
						{
							if (hasExplicitHeight)
								sizeConstraints.Height = Math.Min(sizeConstraints.Height, requestedHeight + child.Margin.VerticalThickness);
							else if (!float.IsNaN(h) && h > 0 && h < sizeConstraints.Height)
								sizeConstraints.Height = h;
						}
						else
						{
							if (hasExplicitWidth)
								sizeConstraints.Width = Math.Min(sizeConstraints.Width, requestedWidth + child.Margin.HorizontalThickness);
							else if (!float.IsNaN(w) && w > 0 && w < sizeConstraints.Width)
								sizeConstraints.Width = w;
						}

						if (child is Image)
						{
							// This is a hack to get FlexLayout to behave like it did in Forms
							// Forms always did its initial image measure unconstrained, which would return
							// the intrinsic size of the image (no scaling or aspect ratio adjustments)

							sizeConstraints.Width = double.PositiveInfinity;
							sizeConstraints.Height = double.PositiveInfinity;
						}

						request = child.Measure(sizeConstraints.Width, sizeConstraints.Height);
					}
					else
					{
						// Arrange pass, do not ever run a measure here!
						request = child.DesiredSize;
					}

					// The engine adds margins to the main-axis content size when laying out a line.
					if (useMainAxisContentSize)
					{
						if (mainAxisIsHorizontal && float.IsNaN(it.Width))
							request.Width = Math.Max(0, request.Width - (it.MarginLeft + it.MarginRight));
						else if (!mainAxisIsHorizontal && float.IsNaN(it.Height))
							request.Height = Math.Max(0, request.Height - (it.MarginTop + it.MarginBottom));
					}

					if (useExplicitContentSize)
					{
						if (inMeasureMode)
						{
							// A handler can measure differently from the explicit request. Keep
							// that content size, not the margin-inclusive desired size.
							measuredWidth = (it.Width, float.IsNaN(it.Width) ? 0 : (float)Math.Max(0, request.Width - (it.MarginLeft + it.MarginRight)));
							measuredHeight = (it.Height, float.IsNaN(it.Height) ? 0 : (float)Math.Max(0, request.Height - (it.MarginTop + it.MarginBottom)));
						}

						// If a request changed since measure, keep the current engine size (#31109).
						w = float.IsNaN(it.Width) ? (float)request.Width : it.Width == measuredWidth.Request ? measuredWidth.Content : float.NaN;
						h = float.IsNaN(it.Height) ? (float)request.Height : it.Height == measuredHeight.Request ? measuredHeight.Content : float.NaN;
					}
					else
					{
						w = !inMeasureMode && !float.IsNaN(it.Width) ? float.NaN : (float)request.Width;
						h = !inMeasureMode && !float.IsNaN(it.Height) ? float.NaN : (float)request.Height;
					}
				};
			}

			_root.InsertAt(index, item);
			SetFlexItem(child, item);
		}

		void RemoveFlexItem(IView child)
		{
			if (_root == null)
				return;

			var item = GetFlexItem(child);
			_root.Remove(item);

			switch (child)
			{
				case BindableObject bo:
					bo.ClearValue(FlexItemProperty);
					break;
				default:
					_viewInfo?.Remove(child);
					break;
			}
		}

		protected override ILayoutManager CreateLayoutManager()
		{
			return new FlexLayoutManager(this);
		}

		List<IView> ILayoutChildList.ChildList => GetType() == typeof(FlexLayout) ? _children : null;

		public Graphics.Rect GetFlexFrame(IView view) =>
			GetFlexItem(view)?.GetFrame() ?? Graphics.Rect.Zero;

		Graphics.Rect IFlexLayoutItemBounds.GetFlexItemBounds(IView view)
		{
			bool isNestedFlexLayout = view is FlexLayout;
			// Nested layouts have no self-sizing callback to include margins in the frame.
			if (_root is null || (!_root.UseExplicitContentSize && !isNestedFlexLayout))
			{
				return ((IFlexLayout)this).GetFlexFrame(view);
			}

			var item = GetFlexItem(view);
			if (item is null)
			{
				return Graphics.Rect.Zero;
			}

			// Through the interface, so a subclass that re-implements GetFlexFrame is still honored
			var bounds = ((IFlexLayout)this).GetFlexFrame(view);

			bool isAbsolute = item.Position == Flex.Position.Absolute;
			if (isAbsolute && !isNestedFlexLayout)
			{
				return bounds;
			}

			// Measure and arrange use the same margin-inclusive bounds. An in-flow content-sized frame
			// already starts after the leading margin, while an absolute frame does not.
			// A wrapped item's automatic cross size comes from the full line size instead.
			// Use the mode that produced the frame: unbounded main-axis layout disables wrapping temporarily.
			bool isInFlowNestedFlexLayout = isNestedFlexLayout && !isAbsolute;
			bool useMainAxisContentSize = isInFlowNestedFlexLayout || item.UsesContentSizeOnWrappingMainAxis;
			bool useCrossAxisContentSize = isInFlowNestedFlexLayout && !_root.LaidOutWithWrap;
			bool mainAxisIsHorizontal = IsHorizontalMainAxis;
			bool widthIsContentSize = !float.IsNaN(item.Width) || (mainAxisIsHorizontal ? useMainAxisContentSize : useCrossAxisContentSize);
			bool heightIsContentSize = !float.IsNaN(item.Height) || (mainAxisIsHorizontal ? useCrossAxisContentSize : useMainAxisContentSize);
			if (!isAbsolute)
			{
				if (widthIsContentSize || isInFlowNestedFlexLayout)
					bounds.X -= item.MarginLeft;
				if (heightIsContentSize || isInFlowNestedFlexLayout)
					bounds.Y -= item.MarginTop;
			}

			if (widthIsContentSize)
				bounds.Width += item.MarginLeft + item.MarginRight;
			if (heightIsContentSize)
				bounds.Height += item.MarginTop + item.MarginBottom;

			return bounds;
		}

		void EnsureFlexItemPropertiesUpdated()
		{
			for (int n = 0; n < this.Count; n++)
			{
				var child = this[n];
				var flexItem = GetFlexItem(child);

				// Bindable children only need Order, Grow, Shrink, Basis and AlignSelf re-read
				// when one of those attached properties has changed since the last pass.
				if (child is not BindableObject || flexItem.NeedsFlexPropertiesUpdate)
				{
					InitFlexProperties(child, flexItem);
				}

				UpdateItemProperties(child, flexItem);
				EnsureNestedFlexPropertiesUpdated(child, flexItem);
			}
		}

		// A nested FlexLayout's items are laid out as part of the root, so its own Layout()
		// returns early. Refresh only the attached flex properties that changed for its items.
		static void EnsureNestedFlexPropertiesUpdated(IView child, Flex.Item flexItem)
		{
			if (child is not FlexLayout nested || nested._root != flexItem)
				return;

			for (int n = 0; n < nested.Count; n++)
			{
				if (nested[n] is not BindableObject nestedChild)
					continue;

				var nestedItem = GetFlexItem(nestedChild);
				if (nestedItem.NeedsFlexPropertiesUpdate)
				{
					nested.InitFlexProperties((IView)nestedChild, nestedItem);
				}

				EnsureNestedFlexPropertiesUpdated((IView)nestedChild, nestedItem);
			}
		}

		public void Layout(double width, double height)
		{
			if (_root == null)
				return;

			if (_root.Parent != null)   //Layout is only computed at root level
				return;

			EnsureFlexItemPropertiesUpdated();

			_root.Width = !double.IsPositiveInfinity((width)) ? (float)width : 0;
			_root.Height = !double.IsPositiveInfinity((height)) ? (float)height : 0;
			_root.Layout(InMeasureMode);
		}

		protected override void OnParentSet()
		{
			base.OnParentSet();
			if (Parent != null && _root == null)
				PopulateLayout();
			else if (Parent == null && _root != null)
				ClearLayout();
		}

		void PopulateLayout()
		{
			InitLayoutProperties(_root = new Flex.Item());
			for (var i = 0; i < Children.Count; i++)
			{
				AddFlexItem(i, Children[i]);
			}
		}

		void ClearLayout()
		{
			foreach (var child in Children)
				RemoveFlexItem(child);
			_root = null;
		}

		void InitLayoutProperties(Flex.Item item)
		{
			item.AlignContent = (Flex.AlignContent)GetValue((BindableProperty<FlexAlignContent>)AlignContentProperty);
			item.AlignItems = (Flex.AlignItems)GetValue((BindableProperty<FlexAlignItems>)AlignItemsProperty);
			item.Direction = (Flex.Direction)GetValue((BindableProperty<FlexDirection>)DirectionProperty);
			item.JustifyContent = (Flex.Justify)GetValue((BindableProperty<FlexJustify>)JustifyContentProperty);
			item.Wrap = (Flex.Wrap)GetValue((BindableProperty<FlexWrap>)WrapProperty);
		}

		protected override void OnAdd(int index, IView view)
		{
			AddFlexItem(index, view);
			base.OnAdd(index, view);
		}

		protected override void OnInsert(int index, IView view)
		{
			AddFlexItem(index, view);
			base.OnInsert(index, view);
		}

		protected override void OnUpdate(int index, IView view, IView oldView)
		{
			RemoveFlexItem(oldView);
			AddFlexItem(index, view);
			base.OnUpdate(index, view, oldView);
		}

		protected override void OnRemove(int index, IView view)
		{
			base.OnRemove(index, view);
			RemoveFlexItem(view);
		}

		protected override void OnClear()
		{
			base.OnClear();
			ClearLayout();
			PopulateLayout();
		}
	}
}
