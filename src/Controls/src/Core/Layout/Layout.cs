#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Layouts;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Base class for layouts that allow you to arrange and group UI controls in your application.
	/// </summary>
	[ContentProperty(nameof(Children))]
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
	[ElementHandler<LayoutHandler>]
	public abstract partial class Layout : View, Maui.ILayout, IZIndexTrackingLayout, IList<IView>, IBindableLayout, IPaddingElement, IVisualTreeElement, ISafeAreaView, IInputTransparentContainerElement, ISafeAreaView2, ISafeAreaElementController
	{
		protected ILayoutManager _layoutManager;

		ILayoutManager LayoutManager
		{
			get
			{
				return _layoutManager ??= GetLayoutManagerFromFactory(this) ?? CreateLayoutManager();
			}
		}

		static ILayoutManager GetLayoutManagerFromFactory(Layout layout)
		{
			var factory = layout.FindMauiContext()?.Services?.GetService<ILayoutManagerFactory>();
			return factory?.CreateLayoutManager(layout);
		}

		// The actual backing store for the IViews in the ILayout
		readonly private protected List<IView> _children = new();

		// Children whose ZIndex is not 0 (or cannot be observed), so handlers can skip z-ordering when it is 0.
		int _childrenWithZIndexCount;
		Dictionary<VisualElement, int> _zIndexMembership;
		bool _mayContainDuplicateZIndexChildren;

		/// <summary>
		/// Gets the child objects contained in this layout.
		/// </summary>
		public IList<IView> Children => this;

		IList IBindableLayout.Children => _children;

		/// <summary>
		/// Gets the child object count in this layout.
		/// </summary>
		public int Count => _children.Count;

		/// <summary>
		/// Gets whether this layout is readonly.
		/// </summary>
		public bool IsReadOnly => ((ICollection<IView>)_children).IsReadOnly;

		public IView this[int index]
		{
			get => _children[index];
			set
			{
				var old = _children[index];

				if (old == value)
				{
					return;
				}

				_children.RemoveAt(index);
				UntrackChildZIndex(old);
				if (old is Element oldElement)
				{
					RemoveLogicalChild(oldElement);
				}

				_children.Insert(index, value);
				TrackChildZIndex(value);

				if (value is Element newElement)
				{
					InsertLogicalChild(GetLogicalInsertIndex(index), newElement);
				}

				OnUpdate(index, value, old);
			}
		}

		/// <summary>Bindable property for <see cref="IsClippedToBounds"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsClippedToBoundsProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsClippedToBounds), typeof(Layout), false,
				propertyChanged: IsClippedToBoundsPropertyChanged);

		/// <summary>
		/// Gets or sets a value which determines if the layout should clip its children to its bounds.
		/// The default value is <see langword="false"/>.
		/// </summary>
		/// <remarks>
		/// On Windows, apps can opt into automatic overflow clipping for explicitly sized stack layouts
		/// by calling <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsWindowsAutomaticStackClippingEnabled", true)</c>
		/// before creating any layouts. This does not change the behavior when this property is <see langword="true"/>.
		/// </remarks>
		public bool IsClippedToBounds
		{
			get => GetValue((BindableProperty<bool>)IsClippedToBoundsProperty);
			set => SetValue((BindableProperty<bool>)IsClippedToBoundsProperty, value);
		}

		static void IsClippedToBoundsPropertyChanged(BindableObject bindableObject, bool oldValue, bool newValue)
		{
			if (bindableObject is IView view)
			{
				view.Handler?.UpdateValue(nameof(Maui.ILayout.ClipsToBounds));
			}
		}

		bool Maui.ILayout.ClipsToBounds => IsClippedToBounds;

		/// <summary>Bindable property for <see cref="Padding"/>.</summary>
		[BindableProperty<Thickness>]
		public static readonly BindableProperty PaddingProperty = PaddingElement.PaddingProperty;

		/// <summary>
		/// Gets or sets the inner padding of the layout.
		/// The default value is a <see cref="Thickness"/> with all values set to 0.
		/// </summary>
		/// <remarks>The padding is the space between the bounds of a layout and the bounding region into which its children should be arranged into.</remarks>
		public Thickness Padding
		{
			get => GetValue((BindableProperty<Thickness>)PaddingElement.PaddingProperty);
			set => SetValue((BindableProperty<Thickness>)PaddingElement.PaddingProperty, value);
		}

		/// <summary>Bindable property for <see cref="SafeAreaEdges"/>.</summary>
		[BindableProperty<SafeAreaEdges>]
		public static readonly BindableProperty SafeAreaEdgesProperty = SafeAreaElement.SafeAreaEdgesProperty;

		/// <summary>
		/// Gets or sets the safe area edges to obey for this layout.
		/// The default value is SafeAreaEdges.Container.
		/// </summary>
		/// <remarks>
		/// This property controls which edges of the layout should obey safe area insets.
		/// Use SafeAreaRegions.None for edge-to-edge content, SafeAreaRegions.All to obey all safe area insets, 
		/// SafeAreaRegions.Container for content that flows under keyboard but stays out of bars/notch, or SafeAreaRegions.SoftInput for keyboard-aware behavior.
		/// </remarks>
		public SafeAreaEdges SafeAreaEdges
		{
			get => GetValue((BindableProperty<SafeAreaEdges>)SafeAreaElement.SafeAreaEdgesProperty);
			set => SetValue((BindableProperty<SafeAreaEdges>)SafeAreaElement.SafeAreaEdgesProperty, value);
		}

		/// <inheritdoc cref="ISafeAreaView.IgnoreSafeArea"/>
		/// <remarks>
		/// This property is deprecated. Use SafeAreaElement.IgnoreSafeArea attached property instead for per-edge safe area control.
		/// </remarks>
		[System.Obsolete("Use SafeAreaElement.IgnoreSafeArea attached property instead for per-edge safe area control.")]
		public bool IgnoreSafeArea { get; set; }

		/// <summary>
		/// Creates a manager object that can measure this layout and arrange its children.
		/// </summary>
		/// <returns>An object that implements <see cref="ILayoutManager"/> that manages this layout.</returns>
		protected abstract ILayoutManager CreateLayoutManager();

		/// <summary>
		/// Returns an enumerator that lists all of the children in this layout.
		/// </summary>
		/// <returns>A <see cref="IEnumerator{T}"/> of type <see cref="IView"/> with all the children in this layout.</returns>
		public IEnumerator<IView> GetEnumerator() => _children.GetEnumerator();

		IEnumerator IEnumerable.GetEnumerator() => _children.GetEnumerator();

		protected override void InvalidateMeasureOverride()
		{
			base.InvalidateMeasureOverride();
		}

		/// <summary>
		/// Adds a child view to the end of this layout.
		/// </summary>
		/// <param name="child">The child view to add.</param>
		public void Add(IView child)
		{
			if (child == null)
			{
				return;
			}

			var index = _children.Count;
			_children.Add(child);
			TrackChildZIndex(child);

			if (child is Element element)
			{
				AddLogicalChild(element);
			}

			OnAdd(index, child);
		}

		/// <summary>
		/// Clears all child views from this layout.
		/// </summary>
		public void Clear()
		{
			int i = _children.Count - 1;

			if (i + 1 >= FastClearThreshold)
			{
				i = ClearFromEndWithoutSearching();
			}

			for (; i >= 0; i--)
			{
				var child = _children[i];
				_children.RemoveAt(i);
				UntrackChildZIndex(child);
				if (child is Element element)
				{
					RemoveLogicalChild(element);
				}
			}
			OnClear();
		}

		const int FastClearThreshold = 32;

		// Reused by Clear on this thread so that checking for equal children does not allocate.
		[ThreadStatic]
		static HashSet<Element> t_clearedChildren;

		// Removing the last child through RemoveLogicalChild(Element) searches the logical children
		// from the start, which makes clearing a large layout quadratic. When the logical children
		// mirror the children and contain no two equal elements, that search would always return
		// the last index, so it can be skipped. Returns the index at which the caller must
		// continue with the general loop: -1 when everything was removed here.
		int ClearFromEndWithoutSearching()
		{
			int i = _children.Count - 1;

			if (LogicalChildrenInternalBackingStore is not List<Element> logicalChildren
				|| logicalChildren.Count != _children.Count
				|| !HasNoEqualChildren(logicalChildren))
			{
				return i;
			}

			// Each removed child also stops listening to this layout's resources. Defer those
			// removals so that they neither search nor shift the listeners one at a time.
			if (!TryBeginDeferringResourcesChangedListenerRemovals())
			{
				return i;
			}

			try
			{
				int mutations = LogicalChildrenMutations;
				for (; i >= 0; i--)
				{
					var child = _children[i];
					_children.RemoveAt(i);
					UntrackChildZIndex(child);

					if (child is not Element element)
					{
						continue;
					}

					// A ChildRemoved or DescendantRemoved handler may change the children. Fall back to
					// the general path as soon as the logical children may differ from the snapshot.
					if (mutations != LogicalChildrenMutations
						|| logicalChildren.Count != i + 1
						|| !ReferenceEquals(logicalChildren[i], element))
					{
						RemoveLogicalChild(element);
						return i - 1;
					}

					logicalChildren.RemoveAt(i);
					OnChildRemoved(element, i);
				}

				return i;
			}
			finally
			{
				EndDeferringResourcesChangedListenerRemovals();
			}
		}

		bool HasNoEqualChildren(List<Element> logicalChildren)
		{
			// HashSet compares with the same Equals as IndexOf, so if every Add succeeds no child
			// equals an earlier one, and IndexOf would find each child at its own index.
			var seen = t_clearedChildren ??= new HashSet<Element>();
			t_clearedChildren = null;
			seen.EnsureCapacity(logicalChildren.Count);
			try
			{
				for (int j = 0; j < logicalChildren.Count; j++)
				{
					if (_children[j] is not Element element
						|| !ReferenceEquals(element, logicalChildren[j])
						|| !seen.Add(element))
					{
						return false;
					}
				}

				return true;
			}
			finally
			{
				seen.Clear();
				t_clearedChildren = seen;
			}
		}

		/// <summary>
		/// Determines if the specified child view is contained in this layout.
		/// </summary>
		/// <param name="item">The child view for which to determine if it is contained in this layout.</param>
		/// <returns><see langword="true"/> if <paramref name="item"/> exists in this layout, otherwise <see langword="false"/>.</returns>
		public bool Contains(IView item)
		{
			return _children.Contains(item);
		}

		/// <summary>
		/// Copies the child views to the specified array.
		/// </summary>
		/// <param name="array">The target array to copy the child views to.</param>
		/// <param name="arrayIndex">The index at which the copying needs to start.</param>
		public void CopyTo(IView[] array, int arrayIndex)
		{
			_children.CopyTo(array, arrayIndex);
		}

		/// <summary>
		/// Gets the index of a specified child view.
		/// </summary>
		/// <param name="item">The child view of which to determine the index.</param>
		/// <returns>The index of the specified view, if the view was not found this will return <c>-1</c>.</returns>
		public int IndexOf(IView item)
		{
			return _children.IndexOf(item);
		}

		/// <summary>
		/// Inserts a child view at the specified index.
		/// </summary>
		/// <param name="index">The index at which to specify the child view.</param>
		/// <param name="child">The child view to insert.</param>
		public void Insert(int index, IView child)
		{
			if (child == null)
			{
				return;
			}

			_children.Insert(index, child);
			TrackChildZIndex(child);

			if (child is Element element)
			{
				InsertLogicalChild(GetLogicalInsertIndex(index), element);
			}

			OnInsert(index, child);
		}

		int GetLogicalInsertIndex(int index)
		{
			var logicalChildren = LogicalChildrenInternalBackingStore;
			var logicalIndex = Math.Min(index, logicalChildren.Count);

			// Keep the original index when possible, while ordering view elements correctly
			// around non-Element views and independently added logical children.
			for (var i = index - 1; i >= 0; i--)
			{
				if (_children[i] is Element previous)
				{
					var previousIndex = logicalChildren.IndexOf(previous);
					if (previousIndex >= 0)
					{
						logicalIndex = Math.Max(logicalIndex, previousIndex + 1);
						break;
					}
				}
			}

			for (var i = index + 1; i < _children.Count; i++)
			{
				if (_children[i] is Element next)
				{
					var nextIndex = logicalChildren.IndexOf(next);
					if (nextIndex >= 0)
					{
						logicalIndex = Math.Min(logicalIndex, nextIndex);
						break;
					}
				}
			}

			return logicalIndex;
		}

		/// <summary>
		/// Removes a child view.
		/// </summary>
		/// <param name="child">The child view to remove.</param>
		/// <returns><see langword="true"/> if the view was removed successfully, otherwise <see langword="false"/>.</returns>
		public bool Remove(IView child)
		{
			if (child == null)
			{
				return false;
			}

			var index = _children.IndexOf(child);

			if (index == -1)
			{
				return false;
			}

			RemoveAt(index);

			return true;
		}

		/// <summary>
		/// Removes a child view at the specified index.
		/// </summary>
		/// <param name="index">The index at which to remove the child view.</param>
		public void RemoveAt(int index)
		{
			if (index >= Count)
			{
				return;
			}

			var child = _children[index];

			_children.RemoveAt(index);
			UntrackChildZIndex(child);

			if (child is Element element)
			{
				RemoveLogicalChild(element);
			}

			OnRemove(index, child);
		}

		/// <summary>
		/// Invoked when <see cref="Add(IView)"/> is called and notifies the handler associated to this layout.
		/// </summary>
		/// <param name="index">The index at which the child view was inserted.</param>
		/// <param name="view">The child view which was inserted.</param>
		protected virtual void OnAdd(int index, IView view)
		{
			NotifyHandler(nameof(ILayoutHandler.Add), index, view);
		}

		/// <summary>
		/// Invoked when <see cref="Clear"/> is called and notifies the handler associated to this layout.
		/// </summary>
		protected virtual void OnClear()
		{
			Handler?.Invoke(nameof(ILayoutHandler.Clear));
		}

		/// <summary>
		/// Invoked when <see cref="Insert(int, IView)"/> is called and notifies the handler associated to this layout.
		/// </summary>
		/// <param name="index">The index at which the child view was inserted.</param>
		/// <param name="view">The child view which was inserted.</param>
		protected virtual void OnRemove(int index, IView view)
		{
			NotifyHandler(nameof(ILayoutHandler.Remove), index, view);
		}

		/// <summary>
		/// Invoked when <see cref="RemoveAt(int)"/> is called and notifies the handler associated to this layout.
		/// </summary>
		/// <param name="index">The index at which the child view was removed.</param>
		/// <param name="view">The child view which was removed.</param>
		protected virtual void OnInsert(int index, IView view)
		{
			NotifyHandler(nameof(ILayoutHandler.Insert), index, view);
		}

		/// <summary>
		/// Invoked when <see cref="this[int]"/> is called and notifies the handler associated to this layout.
		/// </summary>
		/// <param name="index">The index at which the child view was updated.</param>
		/// <param name="view">The new child view which was added at <paramref name="index"/>.</param>
		/// <param name="oldView">The previous child view which was at <paramref name="index"/>.</param>
		protected virtual void OnUpdate(int index, IView view, IView oldView)
		{
			NotifyHandler(nameof(ILayoutHandler.Update), index, view);
		}

		bool IZIndexTrackingLayout.AllChildrenHaveDefaultZIndex =>
			!_mayContainDuplicateZIndexChildren && _childrenWithZIndexCount == 0;

		// Only VisualElement children report ZIndex changes (see OnChildZIndexChanged), so any other
		// child is conservatively treated as having a z-index.
		static bool MayHaveZIndex(IView child) => child is not VisualElement || child.ZIndex != 0;

		void TrackChildZIndex(IView child)
		{
			// Removing one occurrence can unparent the surviving occurrence, stopping ZIndex notifications.
			if (_children.Count > 1 && child is VisualElement element && ReferenceEquals(element.RealParent, this))
				_mayContainDuplicateZIndexChildren = true;

			if (MayHaveZIndex(child))
			{
				_childrenWithZIndexCount++;
			}

			if (_zIndexMembership is not null)
			{
				AddZIndexMembership(_zIndexMembership, child);
			}
		}

		void UntrackChildZIndex(IView child)
		{
			if (_children.Count == 0)
			{
				_mayContainDuplicateZIndexChildren = false;
				_childrenWithZIndexCount = 0;
			}

			if (MayHaveZIndex(child) && _childrenWithZIndexCount > 0)
			{
				_childrenWithZIndexCount--;
			}

			if (_zIndexMembership is not null && child is VisualElement element
				&& _zIndexMembership.TryGetValue(element, out var count))
			{
				if (count == 1)
					_zIndexMembership.Remove(element);
				else
					_zIndexMembership[element] = count - 1;
			}
		}

		internal void OnChildZIndexChanged(VisualElement child, int oldValue, int newValue)
		{
			if ((oldValue == 0) == (newValue == 0))
				return;

			if (_zIndexMembership is null && _children.Count > 1)
			{
				_zIndexMembership = new Dictionary<VisualElement, int>(_children.Count, ReferenceEqualityComparer.Instance);
				foreach (var view in _children)
					AddZIndexMembership(_zIndexMembership, view);
			}

			int count;
			if (_zIndexMembership is not null)
			{
				_zIndexMembership.TryGetValue(child, out count);
			}
			else
			{
				count = _children.Count == 1 && ReferenceEquals(_children[0], child) ? 1 : 0;
			}

			_childrenWithZIndexCount += newValue != 0 ? count : -count;
		}

		internal void RecountChildrenWithZIndex()
		{
			int count = 0;
			foreach (var view in _children)
			{
				if (MayHaveZIndex(view))
					count++;
			}
			_childrenWithZIndexCount = count;
		}

		static void AddZIndexMembership(Dictionary<VisualElement, int> membership, IView child)
		{
			if (child is VisualElement element)
			{
				membership.TryGetValue(element, out var count);
				membership[element] = count + 1;
			}
		}

		void NotifyHandler(string action, int index, IView view)
		{
			Handler?.Invoke(action, new Maui.Handlers.LayoutHandlerUpdate(index, view));
		}

		void IPaddingElement.OnPaddingPropertyChanged(Thickness oldValue, Thickness newValue)
		{
			(this as IView).InvalidateMeasure();
		}

		Thickness IPaddingElement.PaddingDefaultValueCreator()
		{
			return new Thickness(0);
		}

		SafeAreaEdges ISafeAreaElementController.SafeAreaEdgesDefaultValueCreator()
		{
			return SafeAreaEdges.Container;
		}

		public Graphics.Size CrossPlatformMeasure(double widthConstraint, double heightConstraint)
		{
			return LayoutManager.Measure(widthConstraint, heightConstraint);
		}

		public Graphics.Size CrossPlatformArrange(Graphics.Rect bounds)
		{
#if IOS
			return ArrangeWithLargeTitleScroll(bounds);
#else
			return LayoutManager.ArrangeChildren(bounds);
#endif
		}

		/// <summary>Bindable property for <see cref="CascadeInputTransparent"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty CascadeInputTransparentProperty = InputTransparentContainerElement.CascadeInputTransparentProperty;

		/// <summary>
		/// Gets or sets a value that controls whether child elements
		/// inherit the input transparency of this layout when the tranparency is <see langword="true"/>.
		/// </summary>
		/// <value>
		/// <see langword="true" /> to cause child elements to inherit the input transparency of this layout,
		/// when this layout's <see cref="VisualElement.InputTransparent" /> property is <see langword="true" />.
		/// <see langword="false" /> to cause child elements to ignore the input tranparency of this layout.
		/// </value>
		public bool CascadeInputTransparent
		{
			get => GetValue((BindableProperty<bool>)CascadeInputTransparentProperty);
			set => SetValue((BindableProperty<bool>)CascadeInputTransparentProperty, value);
		}

		private protected override string GetDebuggerDisplay()
		{
			return $"{base.GetDebuggerDisplay()}, ChildCount = {Count}";
		}


		/// <inheritdoc cref="ISafeAreaView2.SafeAreaInsets"/>
		Thickness ISafeAreaView2.SafeAreaInsets { set { } } // Default no-op implementation for layouts

		/// <inheritdoc cref="ISafeAreaView2.HasExplicitSafeAreaEdges"/>
		bool ISafeAreaView2.HasExplicitSafeAreaEdges => IsSetExplicitly(SafeAreaEdgesProperty);

		/// <inheritdoc cref="ISafeAreaView2.GetSafeAreaRegionsForEdge"/>
		SafeAreaRegions ISafeAreaView2.GetSafeAreaRegionsForEdge(int edge)
		{
			// Use direct property first
			var regionForEdge = SafeAreaEdges.GetEdge(edge);

			if (regionForEdge == SafeAreaRegions.Default)
			{
#pragma warning disable CS0618 // Type or member is obsolete
				if (IgnoreSafeArea)
				{
					return SafeAreaRegions.None;
				}
#pragma warning restore CS0618 // Type or member is obsolete

				return SafeAreaRegions.Container;
			}

#pragma warning disable CS0618 // Type or member is obsolete
			// By default this is false so if someone sets this to true, we return None for all edges
			if (IgnoreSafeArea)
			{
				// If IgnoreSafeArea is set, we return None for all edges
				return SafeAreaRegions.None;
			}
#pragma warning restore CS0618 // Type or member is obsolete

			// For Layout views, never return the old Default - return None instead
			// (since Default no longer exists in the new enum)
			return regionForEdge;
		}
	}
}
