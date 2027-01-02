#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;

using Microsoft.Maui.Devices;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>A <see cref="Microsoft.Maui.Controls.View"/> that serves as a base class for views that contain a templated list of items.</summary>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
	public abstract class ItemsView : View
	{

		/// <summary>Bindable property for <see cref="EmptyView"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty EmptyViewProperty =
			BindableProperty<object>.CreateCompatible(nameof(EmptyView), typeof(ItemsView), null);

		/// <summary>
		/// Gets or sets the view or object to display when the <see cref="ItemsSource"/> is empty or <see langword="null"/>.
		/// </summary>
		/// <value>The empty view content, which can be a string, view, or any object. Use <see cref="EmptyViewTemplate"/> to customize rendering.</value>
		/// <remarks>
		/// The empty view provides user feedback when there are no items to display.
		/// If <see cref="EmptyViewTemplate"/> is set, it is used to render the empty view; otherwise, the object's string representation or the view itself is displayed.
		/// </remarks>
		public object EmptyView
		{
			get => GetValue(EmptyViewProperty);
			set => SetValue(EmptyViewProperty, value);
		}

		/// <summary>Bindable property for <see cref="EmptyViewTemplate"/>.</summary>
		[BindableProperty<DataTemplate>]
		public static readonly BindableProperty EmptyViewTemplateProperty =
			BindableProperty<DataTemplate>.CreateCompatible(nameof(EmptyViewTemplate), typeof(ItemsView), null);

		/// <summary>
		/// Gets or sets the <see cref="DataTemplate"/> used to render the <see cref="EmptyView"/>.
		/// </summary>
		/// <value>A <see cref="DataTemplate"/> that defines how the empty view is displayed, or <see langword="null"/> to use default rendering.</value>
		/// <remarks>
		/// The template's binding context is set to the <see cref="EmptyView"/> object.
		/// This allows for rich, custom layouts to be displayed when the collection is empty.
		/// </remarks>
		public DataTemplate EmptyViewTemplate
		{
			get => GetValue((BindableProperty<DataTemplate>)EmptyViewTemplateProperty);
			set => SetValue((BindableProperty<DataTemplate>)EmptyViewTemplateProperty, value);
		}

		/// <summary>Bindable property for <see cref="ItemsSource"/>.</summary>
		[BindableProperty<IEnumerable>]
		public static readonly BindableProperty ItemsSourceProperty =
			BindableProperty<IEnumerable>.CreateCompatible(nameof(ItemsSource), typeof(ItemsView), null);

		/// <summary>
		/// Gets or sets the collection of items to be displayed.
		/// </summary>
		/// <value>An <see cref="IEnumerable"/> collection of items to display, or <see langword="null"/> to display the <see cref="EmptyView"/>.</value>
		/// <remarks>
		/// The items source can be any collection that implements <see cref="IEnumerable"/>.
		/// For automatic UI updates when the collection changes, use an <see cref="ObservableCollection{T}"/> or implement <see cref="System.Collections.Specialized.INotifyCollectionChanged"/>.
		/// </remarks>
		public IEnumerable ItemsSource
		{
			get => GetValue((BindableProperty<IEnumerable>)ItemsSourceProperty);
			set => SetValue((BindableProperty<IEnumerable>)ItemsSourceProperty, value);
		}

		/// <summary>Bindable property for <see cref="RemainingItemsThresholdReachedCommand"/>.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty RemainingItemsThresholdReachedCommandProperty =
			BindableProperty<ICommand>.CreateCompatible(nameof(RemainingItemsThresholdReachedCommand), typeof(ItemsView), null);

		/// <summary>
		/// Gets or sets the command to execute when the remaining items threshold is reached during scrolling.
		/// </summary>
		/// <value>An <see cref="ICommand"/> to execute, or <see langword="null"/> for no command.</value>
		/// <remarks>
		/// This command is commonly used to implement incremental loading (infinite scroll).
		/// When scrolling reaches the threshold specified by <see cref="RemainingItemsThreshold"/>, this command is executed,
		/// allowing you to load more items asynchronously.
		/// </remarks>
		public ICommand RemainingItemsThresholdReachedCommand
		{
			get => GetValue((BindableProperty<ICommand>)RemainingItemsThresholdReachedCommandProperty);
			set => SetValue((BindableProperty<ICommand>)RemainingItemsThresholdReachedCommandProperty, value);
		}

		/// <summary>Bindable property for <see cref="RemainingItemsThresholdReachedCommandParameter"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty RemainingItemsThresholdReachedCommandParameterProperty = BindableProperty<object>.CreateCompatible(nameof(RemainingItemsThresholdReachedCommandParameter), typeof(ItemsView), default(object));

		/// <summary>
		/// Gets or sets the parameter to pass to the <see cref="RemainingItemsThresholdReachedCommand"/>.
		/// </summary>
		/// <value>The command parameter, or <see langword="null"/> if no parameter is needed.</value>
		public object RemainingItemsThresholdReachedCommandParameter
		{
			get => GetValue(RemainingItemsThresholdReachedCommandParameterProperty);
			set => SetValue(RemainingItemsThresholdReachedCommandParameterProperty, value);
		}

		/// <summary>Bindable property for <see cref="HorizontalScrollBarVisibility"/>.</summary>
		[BindableProperty<ScrollBarVisibility>]
		public static readonly BindableProperty HorizontalScrollBarVisibilityProperty = BindableProperty<ScrollBarVisibility>.CreateCompatible(
			nameof(HorizontalScrollBarVisibility),
			typeof(ItemsView),
			ScrollBarVisibility.Default);

		/// <summary>
		/// Gets or sets the visibility of the horizontal scroll bar.
		/// </summary>
		/// <value>A <see cref="ScrollBarVisibility"/> value. The default is <see cref="ScrollBarVisibility.Default"/>.</value>
		public ScrollBarVisibility HorizontalScrollBarVisibility
		{
			get => GetValue((BindableProperty<ScrollBarVisibility>)HorizontalScrollBarVisibilityProperty);
			set => SetValue((BindableProperty<ScrollBarVisibility>)HorizontalScrollBarVisibilityProperty, value);
		}

		/// <summary>Bindable property for <see cref="VerticalScrollBarVisibility"/>.</summary>
		[BindableProperty<ScrollBarVisibility>]
		public static readonly BindableProperty VerticalScrollBarVisibilityProperty = BindableProperty<ScrollBarVisibility>.CreateCompatible(
			nameof(VerticalScrollBarVisibility),
			typeof(ItemsView),
			ScrollBarVisibility.Default);

		/// <summary>
		/// Gets or sets the visibility of the vertical scroll bar.
		/// </summary>
		/// <value>A <see cref="ScrollBarVisibility"/> value. The default is <see cref="ScrollBarVisibility.Default"/>.</value>
		public ScrollBarVisibility VerticalScrollBarVisibility
		{
			get => GetValue((BindableProperty<ScrollBarVisibility>)VerticalScrollBarVisibilityProperty);
			set => SetValue((BindableProperty<ScrollBarVisibility>)VerticalScrollBarVisibilityProperty, value);
		}

		/// <summary>Bindable property for <see cref="RemainingItemsThreshold"/>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty RemainingItemsThresholdProperty =
			BindableProperty<int>.CreateCompatible(nameof(RemainingItemsThreshold), typeof(ItemsView), -1, validateValue: (bindable, value) => value >= -1);

		/// <summary>
		/// Gets or sets the number of remaining items in the view that trigger the <see cref="RemainingItemsThresholdReached"/> event.
		/// </summary>
		/// <value>The threshold count. Must be -1 or greater. The default is -1 (disabled).</value>
		/// <remarks>
		/// When scrolling reaches a point where only this many items remain to be displayed, the <see cref="RemainingItemsThresholdReached"/> event fires.
		/// Set to -1 to disable the threshold behavior. This is commonly used for implementing infinite scroll or incremental loading.
		/// </remarks>
		public int RemainingItemsThreshold
		{
			get => GetValue((BindableProperty<int>)RemainingItemsThresholdProperty);
			set => SetValue((BindableProperty<int>)RemainingItemsThresholdProperty, value);
		}

		[BindableProperty<IItemsLayout>]
		internal static readonly BindableProperty InternalItemsLayoutProperty =
			BindableProperty<IItemsLayout>.CreateCompatible(nameof(ItemsLayout), typeof(ItemsView),
				null, propertyChanged: OnInternalItemsLayoutPropertyChanged,
				defaultValueCreator: (b) => LinearItemsLayout.CreateVerticalDefault()).WithDeferredDefaultValueCreation();

		static void OnInternalItemsLayoutPropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			if (oldValue is BindableObject boOld)
				SetInheritedBindingContext(boOld, null);

			if (newValue is BindableObject boNew)
				SetInheritedBindingContext(boNew, bindable.BindingContext);

			// The item constraints depend on the layout orientation.
			((ItemsView)bindable).ComputeConstrainsForChildren();
		}

		protected IItemsLayout InternalItemsLayout
		{
			get => GetValue((BindableProperty<IItemsLayout>)InternalItemsLayoutProperty);
			set => SetValue((BindableProperty<IItemsLayout>)InternalItemsLayoutProperty, value);
		}

		/// <summary>Bindable property for <see cref="ItemTemplate"/>.</summary>
		[BindableProperty<DataTemplate>]
		public static readonly BindableProperty ItemTemplateProperty =
			BindableProperty<DataTemplate>.CreateCompatible(nameof(ItemTemplate), typeof(ItemsView));

		/// <summary>
		/// Gets or sets the <see cref="DataTemplate"/> used to render each item in the collection.
		/// </summary>
		/// <value>A <see cref="DataTemplate"/> that defines how items are displayed, or <see langword="null"/> to use default rendering.</value>
		/// <remarks>
		/// The template's binding context is set to each item in the <see cref="ItemsSource"/>.
		/// For dynamic template selection based on item data, use a <see cref="DataTemplateSelector"/> instead.
		/// </remarks>
		public DataTemplate ItemTemplate
		{
			get => GetValue((BindableProperty<DataTemplate>)ItemTemplateProperty);
			set => SetValue((BindableProperty<DataTemplate>)ItemTemplateProperty, value);
		}

		/// <summary>Bindable property for <see cref="ItemsUpdatingScrollMode"/>.</summary>
		[BindableProperty<ItemsUpdatingScrollMode>]
		public static readonly BindableProperty ItemsUpdatingScrollModeProperty =
			BindableProperty<ItemsUpdatingScrollMode>.CreateCompatible(nameof(ItemsUpdatingScrollMode), typeof(ItemsView),
				default(ItemsUpdatingScrollMode));

		/// <summary>
		/// Gets or sets the scroll behavior when items are added, removed, or updated in the collection.
		/// </summary>
		/// <value>An <see cref="ItemsUpdatingScrollMode"/> value. The default is <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>.</value>
		/// <remarks>
		/// This property controls how the view maintains its scroll position when the <see cref="ItemsSource"/> changes.
		/// Use <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/> for chat-like interfaces where new items are added at the end.
		/// </remarks>
		public ItemsUpdatingScrollMode ItemsUpdatingScrollMode
		{
			get => GetValue((BindableProperty<ItemsUpdatingScrollMode>)ItemsUpdatingScrollModeProperty);
			set => SetValue((BindableProperty<ItemsUpdatingScrollMode>)ItemsUpdatingScrollModeProperty, value);
		}

		/// <summary>
		/// Scrolls the items view to the item at the specified index.
		/// </summary>
		/// <param name="index">The zero-based index of the item to scroll to.</param>
		/// <param name="groupIndex">The zero-based index of the group containing the item, or -1 if not grouped.</param>
		/// <param name="position">The position where the item should appear in the visible area after scrolling.</param>
		/// <param name="animate"><see langword="true"/> to animate the scroll; <see langword="false"/> to jump immediately.</param>
		public void ScrollTo(int index, int groupIndex = -1,
			ScrollToPosition position = ScrollToPosition.MakeVisible, bool animate = true)
		{
			if (DismissScroll())
				return;

			OnScrollToRequested(new ScrollToRequestEventArgs(index, groupIndex, position, animate));
		}

		/// <summary>
		/// Scrolls the items view to the specified data item.
		/// </summary>
		/// <param name="item">The data item to scroll to.</param>
		/// <param name="group">The group object containing the item, or <see langword="null"/> if not grouped.</param>
		/// <param name="position">The position where the item should appear in the visible area after scrolling.</param>
		/// <param name="animate"><see langword="true"/> to animate the scroll; <see langword="false"/> to jump immediately.</param>
		public void ScrollTo(object item, object group = null,
			ScrollToPosition position = ScrollToPosition.MakeVisible, bool animate = true)
		{
			if (DismissScroll())
				return;

			OnScrollToRequested(new ScrollToRequestEventArgs(item, group, position, animate));
		}

		/// <summary>
		/// Manually triggers the remaining items threshold behavior.
		/// </summary>
		/// <remarks>
		/// This method raises the <see cref="RemainingItemsThresholdReached"/> event and executes the <see cref="RemainingItemsThresholdReachedCommand"/>.
		/// It's typically called by platform-specific renderers when scrolling reaches the threshold, but can be called manually if needed.
		/// </remarks>
		public void SendRemainingItemsThresholdReached()
		{
			RemainingItemsThresholdReached?.Invoke(this, EventArgs.Empty);

			if (RemainingItemsThresholdReachedCommand?.CanExecute(RemainingItemsThresholdReachedCommandParameter) == true)
				RemainingItemsThresholdReachedCommand?.Execute(RemainingItemsThresholdReachedCommandParameter);

			OnRemainingItemsThresholdReached();
		}

		/// <param name="e">The event arguments.</param>
		public void SendScrolled(ItemsViewScrolledEventArgs e)
		{
			Scrolled?.Invoke(this, e);

			OnScrolled(e);
		}

		/// <summary>
		/// Whether scroll notifications may be observed. Custom types always receive notifications so that
		/// overrides of <see cref="OnScrolled"/> are preserved without reflecting over their methods.
		/// </summary>
		internal bool HasScrolledObservers
		{
			get
			{
				var type = GetType();
				return Scrolled is not null ||
					(type != typeof(ItemsView) && type != typeof(StructuredItemsView) &&
					type != typeof(SelectableItemsView) && type != typeof(GroupableItemsView) &&
					type != typeof(ReorderableItemsView) && type != typeof(CollectionView) &&
					type != typeof(CarouselView));
			}
		}

		/// <summary>
		/// Whether a scroll needs the visible items: for scroll notifications or the remaining items threshold.
		/// Handlers can skip finding them (and the event arguments) on each scroll when neither needs them.
		/// </summary>
		internal bool NeedsVisibleItemsOnScroll => RemainingItemsThreshold != -1 || HasScrolledObservers;

		public event EventHandler<ScrollToRequestEventArgs> ScrollToRequested;

		public event EventHandler<ItemsViewScrolledEventArgs> Scrolled;

		public event EventHandler RemainingItemsThresholdReached;

		[Obsolete("Use MeasureOverride instead")]
		protected override SizeRequest OnMeasure(double widthConstraint, double heightConstraint)
		{
			// TODO hartez 2018-05-22 05:04 PM This 40,40 is what LV1 does; can we come up with something less arbitrary?
			var minimumSize = new Size(40, 40);

			var scaled = DeviceDisplay.MainDisplayInfo.GetScaledScreenSize();
			var maxWidth = Math.Min(scaled.Width, widthConstraint);
			var maxHeight = Math.Min(scaled.Height, heightConstraint);

			Size request = new Size(maxWidth, maxHeight);

			return new SizeRequest(request, minimumSize);
		}

		protected virtual void OnScrollToRequested(ScrollToRequestEventArgs e)
		{
			ScrollToRequested?.Invoke(this, e);
		}

		protected virtual void OnRemainingItemsThresholdReached()
		{

		}

		protected virtual void OnScrolled(ItemsViewScrolledEventArgs e)
		{

		}

		protected override void OnBindingContextChanged()
		{
			base.OnBindingContextChanged();
			if (InternalItemsLayout is BindableObject bo)
				SetInheritedBindingContext(bo, BindingContext);
		}

		private protected override string GetDebuggerDisplay()
		{
			var itemsSourceText = DebuggerDisplayHelpers.GetDebugText(nameof(ItemsSource), ItemsSource?.GetType());
			return $"{base.GetDebuggerDisplay()}, {itemsSourceText}";
		}

		private bool DismissScroll()
		{
			return Handler is null || ItemsSource is null;
		}

		List<WeakReference<View>> _templatedItemViews;
		ConditionalWeakTable<IVisualTreeElement, View> _unboundTemplateRoots;

		internal void TrackTemplatedItemView(View view)
		{
			_templatedItemViews ??= new();

			if (_templatedItemViews.Count == _templatedItemViews.Capacity)
				_templatedItemViews.RemoveAll(reference => !reference.TryGetTarget(out _));

			_templatedItemViews.Add(new(view));
		}

		internal void PreserveUnboundTemplateRoot(View root)
		{
			if (_templatedItemViews is not null)
				PreserveUnboundRoot(root, ref _unboundTemplateRoots);
		}

		internal static void PreserveUnboundRoot(View root, ref ConditionalWeakTable<IVisualTreeElement, View> unboundRoots)
		{
			PreserveForDescendants(root, root, ref unboundRoots);

			static void PreserveForDescendants(IVisualTreeElement element, View root, ref ConditionalWeakTable<IVisualTreeElement, View> unboundRoots)
			{
				var children = element.GetVisualChildren();
				for (var i = 0; i < children.Count; i++)
				{
					var child = children[i];
					var roots = unboundRoots ??= new();
					// A surviving descendant must keep its detached root reachable, but
					// a template tree with no surviving members should still be collectible.
					if (!roots.TryGetValue(child, out var previousRoot) || !ReferenceEquals(previousRoot, root))
					{
						roots.Remove(child);
						roots.Add(child, root);
					}

					PreserveForDescendants(child, root, ref unboundRoots);
				}
			}
		}

		internal void DisconnectSupersededTemplatedItemView(View view)
		{
			if (_templatedItemViews is not { } references)
				return;

			var wasTracked = false;
			for (var i = references.Count - 1; i >= 0; i--)
			{
				if (references[i].TryGetTarget(out var target) && ReferenceEquals(target, view))
				{
					references.RemoveAt(i);
					wasTracked = true;
				}
			}

			// A retired weak root may die before teardown even while a descendant survives.
			if (wasTracked && view.Parent is null)
				view.DisconnectHandlers();
		}

		internal void DisconnectTemplatedItemViews(Maui.ViewExtensions.HandlerDisconnectTraversal traversal = null)
		{
			if (_templatedItemViews is null)
				return;

			var references = _templatedItemViews;
			_templatedItemViews = null;
			var unboundRoots = _unboundTemplateRoots;
			_unboundTemplateRoots = null;

			foreach (var reference in references)
			{
				// Leave cells in the original tree snapshot to its ordered traversal,
				// even if native teardown has already removed them from our logical children.
				if (reference.TryGetTarget(out var view) && (view.Parent is null || view.Parent == this) &&
					traversal?.Contains(view) != true)
					view.DisconnectHandlers();
			}

			GC.KeepAlive(unboundRoots);
		}
	}
}
