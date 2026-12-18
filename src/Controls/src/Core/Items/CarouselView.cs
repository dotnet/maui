#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A view that presents a scrollable collection of items where each item 'snaps' into place after scrolling.
	/// </summary>
	/// <remarks>
	/// <see cref="CarouselView"/> is useful for displaying a horizontal or vertical carousel of items,
	/// where the user can swipe through items and each item snaps into view. Unlike <see cref="CollectionView"/>,
	/// <see cref="CarouselView"/> enforces single-item snap points and provides additional features like looping
	/// and position tracking.
	/// On Android, a nonlooping carousel with an observable non-<see cref="IList"/> source can retain the legacy
	/// insertion callback for an ambiguous indexless add delivered synchronously outside native layout, when applying
	/// that insertion to the previous snapshot produces the new snapshot. Otherwise an ambiguous add refreshes the adapter.
	/// Earlier collection event subscribers can see the previous adapter contents, including in a looping carousel. Set
	/// <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsAndroidCollectionViewLiveEnumerableEnabled", true)</c>
	/// before attaching the handler to restore live reads for a carousel with this source.
	/// With this switch, avoid mutating the source during native RecyclerView layout because changes are not deferred.
	/// With <see cref="Loop"/> disabled and <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>, a UI-thread
	/// insertion may wait behind a background replacement or move, so a <see cref="Position"/> calculated from the adapter's
	/// count immediately after appending may still refer to the previous last item.
	/// <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsAndroidCollectionViewSynchronousAppendEnabled", true)</c>
	/// restores immediate insertion outside native layout when only indexed background replacements in the same
	/// collection are queued and the insertion is at the end or after every queued replacement range.
	/// The insertion notification then precedes those replacement notifications.
	/// With <see cref="Loop"/> enabled and <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>, the switch
	/// restores immediate tail appends after initialization when only indexed background replacements are queued
	/// and the carousel is idle with no pending selection or indexed scroll.
	/// The same conditions apply with <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/> when the first
	/// item is selected and all queued replacements are after it.
	/// With <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>, they apply to an <see cref="IList"/> source
	/// when the last item is selected and all queued replacements are before it.
	/// In a nonlooping carousel with <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>, the switch also lets
	/// a tail append to an <see cref="IList"/> source run immediately after initialization if queued indexed moves
	/// and replacements leave the selected position untouched and there is no pending selection or scroll.
	/// The same conditions apply with <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>.
	/// With <see cref="Loop"/> disabled and <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>, the switch
	/// also restores immediate tail appends, including before first layout, when only indexed background replacements are
	/// pending and there is no queued selection or scroll. After initialization, a tail append to an <see cref="IList"/>
	/// can also precede queued indexed moves and replacements confined to items before the selected last item.
	/// Without the switch, the count and lookup still reflect
	/// the previous snapshot until the queued append is delivered.
	/// With <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/> or
	/// <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>, an indexed UI-thread replacement outside native layout
	/// can precede disjoint indexed background replacements without enabling the switch, including at the selected
	/// position in a looping carousel.
	/// In an initialized nonlooping carousel, <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/> also
	/// permits that replacement ahead of disjoint replacements for an <see cref="IList"/> source.
	/// It also applies in an initialized looping carousel when only disjoint indexed replacements are pending
	/// and there is no pending selection or scroll.
	/// With <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/> or
	/// <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>, an unaffected replacement in such a source
	/// can also precede a trailing insertion.
	/// With <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>, this also applies to a tail append.
	/// With <see cref="Loop"/> disabled and <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>, an indexed UI-thread move can also precede
	/// disjoint indexed background replacements, and an indexed removal can precede replacements before the removed
	/// range if the current position remains valid. Changes still wait during native layout or pending selection replay.
	/// After initialization, a tail removal from an <see cref="IList"/> source can also precede pending indexed
	/// moves and replacements before the removed range that leave the selected position untouched, if the removal
	/// is after that position.
	/// In an initialized nonlooping carousel with <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/> and an <see cref="IList"/> source,
	/// set <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsAndroidCollectionViewSynchronousMoveEnabled", true)</c>
	/// to also restore immediate lookup and notification when only disjoint indexed background moves and replacements are queued.
	/// With <see cref="Loop"/> enabled and <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>
	/// or <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>, the same switch
	/// allows a move ahead of disjoint indexed background replacements in an <see cref="IList"/> when neither edit
	/// affects the selected index and the initialized carousel is idle with no pending selection or indexed scroll.
	/// With <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>, this also applies if the last item is selected.
	/// With <see cref="Loop"/> disabled and <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>, a disjoint move
	/// or removal wholly after the selected position can also run immediately.
	/// In that mode, the synchronous move switch also lets a move or tail removal precede queued indexed moves
	/// and replacements in the same <see cref="IList"/> when neither edit affects the selected index and the
	/// tail removal is after that index.
	/// With <see cref="Loop"/> disabled and <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>, a disjoint
	/// move or removal in an <see cref="IList"/> source wholly after the selected position can also run immediately
	/// after initialization. A move wholly before a selected last item can also run immediately if no pending
	/// replacement affects that selection. The synchronous move switch also allows that move to precede queued
	/// indexed moves and replacements that affect neither the moved range nor the selected last item.
	/// For removal, queued indexed replacements must be before the removed range. The synchronous move switch
	/// also lets a tail removal precede queued indexed moves and replacements before the selected item when
	/// that item becomes the new last item.
	/// With <see cref="Loop"/> disabled and <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>,
	/// <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsAndroidCollectionViewSynchronousAppendEnabled", true)</c>
	/// restores tail appends under the same queue conditions. This lets a subsequent direct platform scroll to an
	/// existing item run synchronously, preserving an existing <c>ScrollTo</c> override's post-scroll effects.
	/// Other edits can still wait behind queued changes. Until delivery, adapter lookups reflect the previous
	/// snapshot, and adapter notifications can arrive in a different order than before.
	/// Posted background changes can be delivered in batches, so an application dispatcher callback posted between
	/// two changes may observe both changes already applied. Set
	/// <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsAndroidItemsViewPreserveBackgroundDispatchOrderEnabled", true)</c>
	/// before attaching the handler to preserve separate background delivery turns outside native layout.
	/// Changes still wait while RecyclerView is computing a layout.
	/// A scroll called directly on the Android platform view may be deferred. Custom platform views should move
	/// effects that must run after the native scroll from their <c>ScrollTo</c> override to <c>OnScrollToApplied</c>;
	/// by default, the original <c>ScrollTo</c> override is not called again when a direct request is replayed.
	/// If an existing override can run more than once for the same request, set
	/// <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsAndroidItemsViewPlatformScrollOverrideReplayEnabled", true)</c>
	/// to call it again when the deferred scroll is applied.
	/// </remarks>
#if IOS || MACCATALYST
	[ElementHandler(typeof(Handlers.Items2.CarouselViewHandler2))]
#else
	[ElementHandler(typeof(Handlers.Items.CarouselViewHandler))]
#endif
	public class CarouselView : ItemsView
	{
		/// <summary>
		/// Visual state name for the current item in the carousel.
		/// </summary>
		/// <value>The string "CurrentItem".</value>
		public const string CurrentItemVisualState = "CurrentItem";

		/// <summary>
		/// Visual state name for the next item in the carousel.
		/// </summary>
		/// <value>The string "NextItem".</value>
		public const string NextItemVisualState = "NextItem";

		/// <summary>
		/// Visual state name for the previous item in the carousel.
		/// </summary>
		/// <value>The string "PreviousItem".</value>
		public const string PreviousItemVisualState = "PreviousItem";

		/// <summary>
		/// Visual state name for items that are neither current, next, nor previous.
		/// </summary>
		/// <value>The string "DefaultItem".</value>
		public const string DefaultItemVisualState = "DefaultItem";

		/// <summary>Bindable property for <see cref="Loop"/>.</summary>
		public static readonly BindableProperty LoopProperty = BindableProperty<bool>.CreateCompatible(nameof(Loop), typeof(CarouselView), true, BindingMode.OneTime);

		/// <summary>
		/// Gets or sets a value indicating whether the carousel loops back to the first item after reaching the last item.
		/// </summary>
		/// <value><see langword="true"/> if the carousel should loop continuously; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
		/// <remarks>
		/// When enabled, scrolling past the last item returns to the first item, and scrolling before the first item goes to the last item.
		/// </remarks>
		public bool Loop
		{
			get { return GetValue((BindableProperty<bool>)LoopProperty); }
			set { SetValue((BindableProperty<bool>)LoopProperty, value); }
		}

		/// <summary>Bindable property for <see cref="PeekAreaInsets"/>.</summary>
		public static readonly BindableProperty PeekAreaInsetsProperty = BindableProperty<Thickness>.CreateCompatible(nameof(PeekAreaInsets), typeof(CarouselView), default(Thickness));

		/// <summary>
		/// Gets or sets the amount of space to reserve on each side of the current item to show a peek of adjacent items.
		/// </summary>
		/// <value>A <see cref="Thickness"/> value defining the peek area insets. The default is 0 on all sides.</value>
		/// <remarks>
		/// Use this property to show a preview of adjacent items on either side of the current item.
		/// This helps users understand that more items are available by swiping.
		/// </remarks>
		public Thickness PeekAreaInsets
		{
			get { return GetValue((BindableProperty<Thickness>)PeekAreaInsetsProperty); }
			set { SetValue((BindableProperty<Thickness>)PeekAreaInsetsProperty, value); }
		}

		static readonly BindablePropertyKey VisibleViewsPropertyKey = BindableProperty<ObservableCollection<View>>.CreateReadOnlyCompatible(nameof(VisibleViews), typeof(CarouselView), null, defaultValueCreator: (b) => new ObservableCollection<View>());

		/// <summary>Bindable property for <see cref="VisibleViews"/>.</summary>
		public static readonly BindableProperty VisibleViewsProperty = VisibleViewsPropertyKey.BindableProperty;

		/// <summary>
		/// Gets the collection of views currently visible in the carousel.
		/// </summary>
		/// <value>An <see cref="ObservableCollection{T}"/> of <see cref="View"/> objects that are currently visible.</value>
		/// <remarks>
		/// This collection is automatically updated as the user scrolls through the carousel.
		/// It includes the current item and any partially visible adjacent items based on <see cref="PeekAreaInsets"/>.
		/// </remarks>
		public ObservableCollection<View> VisibleViews => GetValue((BindableProperty<ObservableCollection<View>>)VisibleViewsProperty);

		static readonly BindablePropertyKey IsDraggingPropertyKey = BindableProperty<bool>.CreateReadOnlyCompatible(nameof(IsDragging), typeof(CarouselView), false);

		/// <summary>Bindable property for <see cref="IsDragging"/>.</summary>
		public static readonly BindableProperty IsDraggingProperty = IsDraggingPropertyKey.BindableProperty;

		/// <summary>
		/// Gets a value indicating whether the user is currently dragging the carousel.
		/// </summary>
		/// <value><see langword="true"/> if the user is actively dragging; otherwise, <see langword="false"/>.</value>
		/// <remarks>
		/// This property is set to <see langword="true"/> when the user begins a drag gesture and returns to <see langword="false"/>
		/// when the gesture completes or is cancelled.
		/// </remarks>
		public bool IsDragging => GetValue((BindableProperty<bool>)IsDraggingProperty);

		/// <summary>Bindable property for <see cref="IsBounceEnabled"/>.</summary>
		public static readonly BindableProperty IsBounceEnabledProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsBounceEnabled), typeof(CarouselView), true);

		/// <summary>
		/// Gets or sets a value indicating whether bounce effects are enabled when scrolling reaches the end of the carousel.
		/// </summary>
		/// <value><see langword="true"/> to enable bounce effects; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
		/// <remarks>
		/// On iOS, this controls whether the carousel bounces when reaching the first or last item.
		/// The effect may vary by platform.
		/// </remarks>
		public bool IsBounceEnabled
		{
			get { return GetValue((BindableProperty<bool>)IsBounceEnabledProperty); }
			set { SetValue((BindableProperty<bool>)IsBounceEnabledProperty, value); }
		}

		/// <summary>Bindable property for <see cref="IsSwipeEnabled"/>.</summary>
		public static readonly BindableProperty IsSwipeEnabledProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsSwipeEnabled), typeof(CarouselView), true);

		/// <summary>
		/// Gets or sets a value indicating whether swipe gestures are enabled for navigation.
		/// </summary>
		/// <value><see langword="true"/> to enable swipe gestures; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
		/// <remarks>
		/// When disabled, users cannot navigate between items using swipe gestures.
		/// Programmatic navigation using <see cref="Position"/> or <see cref="CurrentItem"/> still works when this is disabled.
		/// </remarks>
		public bool IsSwipeEnabled
		{
			get { return GetValue((BindableProperty<bool>)IsSwipeEnabledProperty); }
			set { SetValue((BindableProperty<bool>)IsSwipeEnabledProperty, value); }
		}

		/// <summary>Bindable property for <see cref="IsScrollAnimated"/>.</summary>
		public static readonly BindableProperty IsScrollAnimatedProperty =
		BindableProperty<bool>.CreateCompatible(nameof(IsScrollAnimated), typeof(CarouselView), true);

		/// <summary>
		/// Gets or sets a value indicating whether scrolling between items is animated.
		/// </summary>
		/// <value><see langword="true"/> to animate scrolling; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
		/// <remarks>
		/// When <see langword="true"/>, programmatic changes to <see cref="Position"/> or <see cref="CurrentItem"/>
		/// will animate the transition. When <see langword="false"/>, the carousel jumps instantly to the new position.
		/// </remarks>
		public bool IsScrollAnimated
		{
			get { return GetValue((BindableProperty<bool>)IsScrollAnimatedProperty); }
			set { SetValue((BindableProperty<bool>)IsScrollAnimatedProperty, value); }
		}

		/// <summary>Bindable property for <see cref="CurrentItem"/>.</summary>
		public static readonly BindableProperty CurrentItemProperty =
		BindableProperty.Create(nameof(CurrentItem), typeof(object), typeof(CarouselView), default, BindingMode.TwoWay,
			propertyChanged: CurrentItemPropertyChanged);

		/// <summary>Bindable property for <see cref="CurrentItemChangedCommand"/>.</summary>
		public static readonly BindableProperty CurrentItemChangedCommandProperty =
			BindableProperty<ICommand>.CreateCompatible(nameof(CurrentItemChangedCommand), typeof(CarouselView));

		/// <summary>Bindable property for <see cref="CurrentItemChangedCommandParameter"/>.</summary>
		public static readonly BindableProperty CurrentItemChangedCommandParameterProperty =
			BindableProperty.Create(nameof(CurrentItemChangedCommandParameter), typeof(object), typeof(CarouselView));

		/// <summary>
		/// Gets or sets the currently displayed item in the carousel.
		/// </summary>
		/// <value>The data item currently centered in the carousel, or <see langword="null"/> if no item is selected.</value>
		/// <remarks>
		/// This property is bindable and supports two-way binding. Setting this property programmatically
		/// will scroll the carousel to display the specified item.
		/// </remarks>
		public object CurrentItem
		{
			get => GetValue(CurrentItemProperty);
			set => SetValue(CurrentItemProperty, value);
		}

		/// <summary>
		/// Gets or sets the command to execute when the current item changes.
		/// </summary>
		/// <value>An <see cref="ICommand"/> to execute when the current item changes.</value>
		public ICommand CurrentItemChangedCommand
		{
			get => GetValue((BindableProperty<ICommand>)CurrentItemChangedCommandProperty);
			set => SetValue((BindableProperty<ICommand>)CurrentItemChangedCommandProperty, value);
		}

		/// <summary>
		/// Gets or sets the parameter to pass to <see cref="CurrentItemChangedCommand"/>.
		/// </summary>
		/// <value>The parameter object to pass to the command.</value>
		public object CurrentItemChangedCommandParameter
		{
			get => GetValue(CurrentItemChangedCommandParameterProperty);
			set => SetValue(CurrentItemChangedCommandParameterProperty, value);
		}

		static void CurrentItemPropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var carouselView = (CarouselView)bindable;

			var args = new CurrentItemChangedEventArgs(oldValue, newValue);

			var command = carouselView.CurrentItemChangedCommand;

			if (command != null)
			{
				var commandParameter = carouselView.CurrentItemChangedCommandParameter;

				if (command.CanExecute(commandParameter))
				{
					command.Execute(commandParameter);
				}
			}

			carouselView.CurrentItemChanged?.Invoke(carouselView, args);

			carouselView.OnCurrentItemChanged(args);
		}

		/// <summary>Bindable property for <see cref="Position"/>.</summary>
		public static readonly BindableProperty PositionProperty =
		BindableProperty<int>.CreateCompatible(nameof(Position), typeof(CarouselView), default(int), BindingMode.TwoWay,
			propertyChanged: PositionPropertyChanged);

		/// <summary>Bindable property for <see cref="PositionChangedCommand"/>.</summary>
		public static readonly BindableProperty PositionChangedCommandProperty =
			BindableProperty<ICommand>.CreateCompatible(nameof(PositionChangedCommand), typeof(CarouselView));

		/// <summary>Bindable property for <see cref="PositionChangedCommandParameter"/>.</summary>
		public static readonly BindableProperty PositionChangedCommandParameterProperty =
			BindableProperty.Create(nameof(PositionChangedCommandParameter), typeof(object),
				typeof(CarouselView));

		/// <summary>
		/// Gets or sets the index of the currently displayed item in the carousel.
		/// </summary>
		/// <value>The zero-based index of the current item. The default is 0.</value>
		/// <remarks>
		/// This property is bindable and supports two-way binding. Setting this property programmatically
		/// will scroll the carousel to display the item at the specified index.
		/// </remarks>
		public int Position
		{
			get => GetValue((BindableProperty<int>)PositionProperty);
			set => SetValue((BindableProperty<int>)PositionProperty, value);
		}

		/// <summary>
		/// Gets or sets the command to execute when the carousel position changes.
		/// </summary>
		/// <value>An <see cref="ICommand"/> to execute when the position changes.</value>
		public ICommand PositionChangedCommand
		{
			get => GetValue((BindableProperty<ICommand>)PositionChangedCommandProperty);
			set => SetValue((BindableProperty<ICommand>)PositionChangedCommandProperty, value);
		}

		/// <summary>
		/// Gets or sets the parameter to pass to <see cref="PositionChangedCommand"/>.
		/// </summary>
		/// <value>The parameter object to pass to the command.</value>
		public object PositionChangedCommandParameter
		{
			get => GetValue(PositionChangedCommandParameterProperty);
			set => SetValue(PositionChangedCommandParameterProperty, value);
		}

		/// <summary>Bindable property for <see cref="ItemsLayout"/>.</summary>
		public static readonly BindableProperty ItemsLayoutProperty =
			BindableProperty<LinearItemsLayout>.CreateCompatible(nameof(ItemsLayout), typeof(ItemsView),
				null, defaultValueCreator: (b) => LinearItemsLayout.CreateCarouselHorizontalDefault());

		/// <summary>
		/// Gets or sets the layout used to arrange items in the carousel.
		/// </summary>
		/// <value>A <see cref="LinearItemsLayout"/> that defines the layout direction and snap behavior. The default is a horizontal layout with mandatory single snap points.</value>
		/// <remarks>
		/// The items layout determines whether items are arranged horizontally or vertically,
		/// and controls snap behavior through <see cref="ItemsLayout.SnapPointsType"/> and <see cref="ItemsLayout.SnapPointsAlignment"/>.
		/// </remarks>
		[System.ComponentModel.TypeConverter(typeof(CarouselLayoutTypeConverter))]
		public LinearItemsLayout ItemsLayout
		{
			get => GetValue((BindableProperty<LinearItemsLayout>)ItemsLayoutProperty);
			set => SetValue((BindableProperty<LinearItemsLayout>)ItemsLayoutProperty, value);
		}

		/// <summary>
		/// Sets the <see cref="IndicatorView"/> to synchronize with this carousel's position and items.
		/// </summary>
		/// <value>The <see cref="IndicatorView"/> to link to this carousel.</value>
		/// <remarks>
		/// Setting this property automatically binds the indicator view's <see cref="IndicatorView.Position"/> and
		/// <see cref="IndicatorView.ItemsSource"/> to this carousel's corresponding properties.
		/// </remarks>
		[System.ComponentModel.TypeConverter(typeof(ReferenceTypeConverter))]
		public IndicatorView IndicatorView
		{
			set => LinkToIndicatorView(this, value);
		}

		static void LinkToIndicatorView(CarouselView carouselView, IndicatorView indicatorView)
		{
			if (indicatorView == null)
				return;

			indicatorView.SetBinding(IndicatorView.PositionProperty, static (CarouselView carousel) => carousel.Position, source: carouselView);
			indicatorView.SetBinding(IndicatorView.ItemsSourceProperty, static (CarouselView carousel) => carousel.ItemsSource, source: carouselView);
		}

		/// <summary>
		/// Gets or sets a value indicating whether the carousel is currently scrolling.
		/// </summary>
		/// <value><see langword="true"/> if scrolling is in progress; otherwise, <see langword="false"/>.</value>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public bool IsScrolling { get; set; }

		/// <summary>
		/// Occurs when the <see cref="CurrentItem"/> changes.
		/// </summary>
		public event EventHandler<CurrentItemChangedEventArgs> CurrentItemChanged;

		/// <summary>
		/// Occurs when the <see cref="Position"/> changes.
		/// </summary>
		public event EventHandler<PositionChangedEventArgs> PositionChanged;

		/// <summary>
		/// Initializes a new instance of the <see cref="CarouselView"/> class.
		/// </summary>
		public CarouselView()
		{
			ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal)
			{
				SnapPointsType = SnapPointsType.MandatorySingle,
				SnapPointsAlignment = SnapPointsAlignment.Center
			};
		}

		/// <summary>
		/// Called when the position changes. Override this method to add custom logic when the carousel position changes.
		/// </summary>
		/// <param name="args">Event arguments containing the previous and new position values.</param>
		protected virtual void OnPositionChanged(PositionChangedEventArgs args)
		{
		}

		/// <summary>
		/// Called when the current item changes. Override this method to add custom logic when the current item changes.
		/// </summary>
		/// <param name="args">Event arguments containing the previous and new current items.</param>
		protected virtual void OnCurrentItemChanged(EventArgs args)
		{
		}

		static void PositionPropertyChanged(BindableObject bindable, int oldValue, int newValue)
		{
			var carousel = (CarouselView)bindable;

			var args = new PositionChangedEventArgs(oldValue, newValue);

			var command = carousel.PositionChangedCommand;

			if (command != null)
			{
				var commandParameter = carousel.PositionChangedCommandParameter;

				if (command.CanExecute(commandParameter))
				{
					command.Execute(commandParameter);
				}
			}

			carousel.PositionChanged?.Invoke(carousel, args);

			carousel.OnPositionChanged(args);
		}

		/// <summary>
		/// Sets the dragging state of the carousel. For internal use by platform renderers.
		/// </summary>
		/// <param name="value">The value to set.</param>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SetIsDragging(bool value)
		{
			SetValueTyped<bool>(IsDraggingPropertyKey, value);
		}

		/// <summary>
		/// Gets a value indicating whether position changes should be animated. For internal use by platform renderers.
		/// </summary>
		/// <value><see langword="true"/> if position changes should be animated; otherwise, <see langword="false"/>.</value>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public virtual bool AnimatePositionChanges => IsScrollAnimated;

		/// <summary>
		/// Gets a value indicating whether current item changes should be animated. For internal use by platform renderers.
		/// </summary>
		/// <value><see langword="true"/> if current item changes should be animated; otherwise, <see langword="false"/>.</value>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public virtual bool AnimateCurrentItemChanges => IsScrollAnimated;

	}
}
