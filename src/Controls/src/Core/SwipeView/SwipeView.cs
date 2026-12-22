#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Xml.Linq;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Represents a view that provides context-specific swipe interactions.
	/// </summary>
	[ContentProperty(nameof(Content))]
	[ElementHandler(typeof(SwipeViewHandler))]
	public partial class SwipeView : ContentView, IElementConfiguration<SwipeView>, ISwipeViewController, ISwipeView, IVisualTreeElement
	{
		readonly Lazy<PlatformConfigurationRegistry<SwipeView>> _platformConfigurationRegistry;

		readonly List<ISwipeItem> _swipeItems = new List<ISwipeItem>();

		// Content.PropertyChanged used to be subscribed to with a plain (strong) event handler,
		// which kept this SwipeView alive for as long as a shared/long-lived Content instance was
		// alive. Route the subscription through a weak-event proxy instead. Allocated lazily
		// (only once Content is actually set) to avoid the allocation for SwipeViews that never
		// set Content.
		WeakNotifyPropertyChangedProxy _contentPropertyChangedProxy;
		PropertyChangedEventHandler _contentPropertyChanged;

		/// <summary>
		/// Initializes a new instance of the <see cref="SwipeView"/> class.
		/// </summary>
		public SwipeView()
		{
			_platformConfigurationRegistry = new Lazy<PlatformConfigurationRegistry<SwipeView>>(() => new PlatformConfigurationRegistry<SwipeView>(this));

			// This just disables any of the legacy layout code from running
			DisableLayout = true;

			// SwipeItems is an Element so it participates in the Visual Hierarchy.
			// This is why we add each set of items to the logical children of swipeview
			AddLogicalChild(RightItems);
			AddLogicalChild(LeftItems);
			AddLogicalChild(TopItems);
			AddLogicalChild(BottomItems);
		}

		/// <summary>Bindable property for <see cref="Threshold"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty ThresholdProperty =
			BindableProperty<double>.CreateCompatible(nameof(Threshold), typeof(SwipeView), default(double));

		/// <summary>Bindable property for <see cref="LeftItems"/>.</summary>
		[BindableProperty<SwipeItems>]
		public static readonly BindableProperty LeftItemsProperty =
			BindableProperty<SwipeItems>.CreateCompatible(nameof(LeftItems), typeof(SwipeView), null, BindingMode.OneWay, null, defaultValueCreator: SwipeItemsDefaultValueCreator,
				propertyChanged: OnSwipeItemsChanged);

		/// <summary>Bindable property for <see cref="RightItems"/>.</summary>
		[BindableProperty<SwipeItems>]
		public static readonly BindableProperty RightItemsProperty =
			BindableProperty<SwipeItems>.CreateCompatible(nameof(RightItems), typeof(SwipeView), null, BindingMode.OneWay, null, defaultValueCreator: SwipeItemsDefaultValueCreator,
				propertyChanged: OnSwipeItemsChanged);

		/// <summary>Bindable property for <see cref="TopItems"/>.</summary>
		[BindableProperty<SwipeItems>]
		public static readonly BindableProperty TopItemsProperty =
			BindableProperty<SwipeItems>.CreateCompatible(nameof(TopItems), typeof(SwipeView), null, BindingMode.OneWay, null, defaultValueCreator: SwipeItemsDefaultValueCreator,
				propertyChanged: OnSwipeItemsChanged);

		/// <summary>Bindable property for <see cref="BottomItems"/>.</summary>
		[BindableProperty<SwipeItems>]
		public static readonly BindableProperty BottomItemsProperty =
			BindableProperty<SwipeItems>.CreateCompatible(nameof(BottomItems), typeof(SwipeView), null, BindingMode.OneWay, null, defaultValueCreator: SwipeItemsDefaultValueCreator,
				propertyChanged: OnSwipeItemsChanged);

		/// <summary>
		/// Gets or sets the swipe threshold distance.
		/// </summary>
		public double Threshold
		{
			get { return GetValue((BindableProperty<double>)ThresholdProperty); }
			set { SetValue((BindableProperty<double>)ThresholdProperty, value); }
		}

		/// <summary>
		/// Gets or sets the collection of swipe items on the left side.
		/// </summary>
		public SwipeItems LeftItems
		{
			get { return GetValue((BindableProperty<SwipeItems>)LeftItemsProperty); }
			set { SetValue((BindableProperty<SwipeItems>)LeftItemsProperty, value); }
		}

		/// <summary>
		/// Gets or sets the collection of swipe items on the right side.
		/// </summary>
		public SwipeItems RightItems
		{
			get { return GetValue((BindableProperty<SwipeItems>)RightItemsProperty); }
			set { SetValue((BindableProperty<SwipeItems>)RightItemsProperty, value); }
		}

		/// <summary>
		/// Gets or sets the collection of swipe items on the top side.
		/// </summary>
		public SwipeItems TopItems
		{
			get { return GetValue((BindableProperty<SwipeItems>)TopItemsProperty); }
			set { SetValue((BindableProperty<SwipeItems>)TopItemsProperty, value); }
		}

		/// <summary>
		/// Gets or sets the collection of swipe items on the bottom side.
		/// </summary>
		public SwipeItems BottomItems
		{
			get { return GetValue((BindableProperty<SwipeItems>)BottomItemsProperty); }
			set { SetValue((BindableProperty<SwipeItems>)BottomItemsProperty, value); }
		}

		bool ISwipeViewController.IsOpen
		{
			get => ((ISwipeView)this).IsOpen;
			set => ((ISwipeView)this).IsOpen = value;
		}

		IReadOnlyList<Maui.IVisualTreeElement> IVisualTreeElement.GetVisualChildren()
		{
			List<Maui.IVisualTreeElement> elements = new List<IVisualTreeElement>();

			// I realize we are adding these all via AddLogicalChild but the base Compatibility.Layout
			// Implements IVisualTreeElement.GetVisualChildren() and ruins that so we need to explicitly
			// implement IVTE so we can collect up all the logical children for IVTE
			// This is required for hot reload and live visual tree to work as well

			elements.Add(LeftItems);
			elements.Add(RightItems);
			elements.Add(TopItems);
			elements.Add(BottomItems);

			foreach (var item in LogicalChildrenInternal)
			{
				if (item is IVisualTreeElement vte)
				{
					elements.Add(vte);
				}
			}

			return elements;
		}

		protected override void OnBindingContextChanged()
		{
			base.OnBindingContextChanged();
			SetInheritedBindingContext(LeftItems, BindingContext);
			SetInheritedBindingContext(RightItems, BindingContext);
			SetInheritedBindingContext(TopItems, BindingContext);
			SetInheritedBindingContext(BottomItems, BindingContext);

			// In Windows and Android, new cells are created when rebinding, so _isOpen is false.
			// In iOS, CollectionView reuses cells, so SwipeView remain open (_isOpen = true).
			// When new cells are recreated, the swipe state is reset. 
			// When cells are reused (iOS), the open state is maintained.
			// Fix for iOS: Close SwipeView when BindingContext changes to prevent stale open state
#if IOS || MACCATALYST
			if (_isOpen)
			{
				((ISwipeView)this).RequestClose(new SwipeViewCloseRequest(false));
			}
#endif
		}

		static void OnSwipeItemsChanged(BindableObject bindable, object oldValue, object newValue)
		{
			if (bindable is not SwipeView swipeView)
				return;

			if (oldValue is SwipeItems oldItems)
			{
				swipeView.RemoveLogicalChild(oldItems);
			}

			if (newValue is SwipeItems newItems)
			{
				// AddLogicalChild reassigns newItems.Parent to this SwipeView. When SwipeItems is
				// cached/shared across multiple SwipeView instances, subsequent assignments
				// reparent it away from the previous owner, so previous SwipeViews are not held
				// alive through this collection. SwipeItems itself self-subscribes to its own
				// CollectionChanged / PropertyChanged events and uses Parent (this SwipeView) to
				// notify the handler — we intentionally do NOT add closure-based subscriptions
				// here, since those captured `swipeView` and prevented GC when SwipeItems was
				// shared across SwipeViews (issue #35481).
				swipeView.AddLogicalChild(newItems);
			}
		}

		public event EventHandler<SwipeStartedEventArgs> SwipeStarted;
		public event EventHandler<SwipeChangingEventArgs> SwipeChanging;
		public event EventHandler<SwipeEndedEventArgs> SwipeEnded;

		[EditorBrowsable(EditorBrowsableState.Never)]
		public event EventHandler<OpenRequestedEventArgs> OpenRequested;

		[EditorBrowsable(EditorBrowsableState.Never)]
		public event EventHandler<CloseRequestedEventArgs> CloseRequested;

		/// <summary>Opens the SwipeView to reveal the specified swipe item.</summary>
		/// <param name="openSwipeItem">Specifies which side of the SwipeView to open (Left, Right, Top, or Bottom).</param>
		/// <param name="animated">Whether to animate the opening transition. Defaults to true.</param>
		public void Open(OpenSwipeItem openSwipeItem, bool animated = true)
		{
			OpenRequested?.Invoke(this, new OpenRequestedEventArgs(openSwipeItem, animated));
			((ISwipeView)this).RequestOpen(new SwipeViewOpenRequest(openSwipeItem, animated));
		}

		/// <summary>
		/// Closes the swipe view.
		/// </summary>
		public void Close(bool animated = true)
		{
			CloseRequested?.Invoke(this, new CloseRequestedEventArgs(animated));
			((ISwipeView)this).RequestClose(new SwipeViewCloseRequest(animated));
		}

		void ISwipeViewController.SendSwipeStarted(SwipeStartedEventArgs args) => SwipeStarted?.Invoke(this, args);

		void ISwipeViewController.SendSwipeChanging(SwipeChangingEventArgs args) => SwipeChanging?.Invoke(this, args);

		void ISwipeViewController.SendSwipeEnded(SwipeEndedEventArgs args) => SwipeEnded?.Invoke(this, args);

		SwipeItems SwipeItemsDefaultValueCreator() => new SwipeItems();

		static SwipeItems SwipeItemsDefaultValueCreator(BindableObject bindable)
		{
			var swipeView = ((SwipeView)bindable);
			return swipeView.SwipeItemsDefaultValueCreator();
		}

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, SwipeView> On<T>() where T : IConfigPlatform
		{
			return _platformConfigurationRegistry.Value.On<T>();
		}

#nullable enable
		const float SwipeMinimumDelta = 10f;
		static readonly SwipeViewCloseRequest s_parentScrollCloseRequest = new(Animated: true);

		bool _isOpen;
		double _previousScrollX;
		double _previousScrollY;
		View? _scrollParent;
		Element? _templateParent;
		SwipeDirection? _swipeDirection;

		ISwipeItems ISwipeView.LeftItems => new HandlerSwipeItems(LeftItems);

		ISwipeItems ISwipeView.RightItems => new HandlerSwipeItems(RightItems);

		ISwipeItems ISwipeView.TopItems => new HandlerSwipeItems(TopItems);

		ISwipeItems ISwipeView.BottomItems => new HandlerSwipeItems(BottomItems);

		bool ISwipeView.IsOpen
		{
			get => _isOpen;
			set
			{
				if (_isOpen != value)
				{
					_isOpen = value;
					Handler?.UpdateValue(nameof(ISwipeView.IsOpen));
				}
			}
		}

#if IOS
		SwipeTransitionMode ISwipeView.SwipeTransitionMode =>
			Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.SwipeView.GetSwipeTransitionMode(this);
#elif ANDROID
		SwipeTransitionMode ISwipeView.SwipeTransitionMode =>
			Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.SwipeView.GetSwipeTransitionMode(this);
#else
		SwipeTransitionMode ISwipeView.SwipeTransitionMode => SwipeTransitionMode.Reveal;
#endif

		protected override void OnChildAdded(Element child)
		{
			base.OnChildAdded(child);

			// Skip SwipeItems children: they are logical children for visual-tree purposes only;
			// subscribing to their PropertyChanged would create a strong reference from a
			// potentially cached/long-lived SwipeItems back to this SwipeView.
			if (child is not SwipeItems)
			{
				_contentPropertyChanged ??= OnPropertyChanged;
				_contentPropertyChangedProxy ??= new();
				TrackWeakEventProxy(_contentPropertyChangedProxy);
				_contentPropertyChangedProxy.Subscribe(child, _contentPropertyChanged);
			}
		}

		protected override void OnChildRemoved(Element child, int oldLogicalIndex)
		{
			base.OnChildRemoved(child, oldLogicalIndex);

			//only unsubscribe if the removed child is still the proxy's
			// tracked source — guards against unsubscribing a subscription for a newer Content.
			if (child is not SwipeItems)
			{
				if (_contentPropertyChangedProxy is not null &&
					_contentPropertyChangedProxy.TryGetSource(out var source) && ReferenceEquals(source, child))
				{
					_contentPropertyChangedProxy.Unsubscribe();
				}
			}
		}

		void OnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.PropertyName == IsEnabledProperty.PropertyName)
				Handler?.UpdateValue(nameof(IsEnabled));
			else if (e.PropertyName == MarginProperty.PropertyName)
				UpdateMargin();
		}

		private protected override void OnParentChangedCore()
		{
			base.OnParentChangedCore();

			if (_templateParent != null)
			{
				_templateParent.ParentChanged -= OnTemplateParentChanged;
				_templateParent = null;
			}
			UnsubscribeFromParentScrolledEvents();

			// Try direct discovery first (works when the visual tree is already connected)
			if (SubscribeToNearestScrollParent(this))
				return;

			// Deferred discovery for DataTemplate scenarios where the tree isn't fully connected yet
			_templateParent = this.FindParentWith(x => x.Parent == null, false);
			if (_templateParent != null)
				_templateParent.ParentChanged += OnTemplateParentChanged;
		}

		void UnsubscribeFromParentScrolledEvents()
		{
			if (_scrollParent is ScrollView scrollView)
			{
				scrollView.Scrolled -= OnParentScrolled;
			}
#pragma warning disable CS0618 // Type or member is obsolete
			else if (_scrollParent is ListView listView)
			{
				listView.Scrolled -= OnParentScrolled;
			}
#pragma warning restore CS0618 // Type or member is obsolete
			else if (_scrollParent is CollectionView collectionView)
			{
				collectionView.Scrolled -= OnParentScrolled;
			}
			_scrollParent = null;
		}

		void OnTemplateParentChanged(object? sender, EventArgs e)
		{
			UnsubscribeFromParentScrolledEvents();

			if (_templateParent?.Parent != null)
			{
				SubscribeToNearestScrollParent(_templateParent);
			}
		}

		bool SubscribeToNearestScrollParent(Element startElement)
		{
			_scrollParent = startElement.FindParentOfType<ScrollView>();

			if (_scrollParent is ScrollView scrollView)
			{
				scrollView.Scrolled += OnParentScrolled;
				return true;
			}

#pragma warning disable CS0618 // Type or member is obsolete
			_scrollParent = startElement.FindParentOfType<ListView>();

			if (_scrollParent is ListView listView)
			{
				listView.Scrolled += OnParentScrolled;
				return true;
			}
#pragma warning restore CS0618 // Type or member is obsolete

			_scrollParent = startElement.FindParentOfType<Microsoft.Maui.Controls.CollectionView>();

			if (_scrollParent is Microsoft.Maui.Controls.CollectionView collectionView)
			{
				collectionView.Scrolled += OnParentScrolled;
				return true;
			}

			return false;
		}

		void UpdateMargin()
		{
			if (this is not ISwipeView swipeView)
				return;

			if (swipeView.IsOpen)
				swipeView.RequestClose(new SwipeViewCloseRequest(false));
		}

		void OnParentScrolled(object? sender, ScrolledEventArgs e)
		{
			var horizontalDelta = Math.Abs(e.ScrollX - _previousScrollX);
			var verticalDelta = Math.Abs(e.ScrollY - _previousScrollY);

			if (horizontalDelta > SwipeMinimumDelta || verticalDelta > SwipeMinimumDelta)
				((ISwipeView)this).RequestClose(s_parentScrollCloseRequest);

			_previousScrollX = e.ScrollX;
			_previousScrollY = e.ScrollY;
		}

		void OnParentScrolled(object? sender, ItemsViewScrolledEventArgs e)
		{
			if (Math.Abs(e.HorizontalDelta) > SwipeMinimumDelta || Math.Abs(e.VerticalDelta) > SwipeMinimumDelta)
				((ISwipeView)this).RequestClose(s_parentScrollCloseRequest);
		}

		void ISwipeView.SwipeStarted(SwipeViewSwipeStarted swipeStarted)
		{
			_swipeDirection = swipeStarted.SwipeDirection;
			var swipeStartedEventArgs = new SwipeStartedEventArgs(swipeStarted.SwipeDirection);
			((ISwipeViewController)this).SendSwipeStarted(swipeStartedEventArgs);
		}

		void ISwipeView.SwipeChanging(SwipeViewSwipeChanging swipeChanging)
		{
			var swipeChangingEventArgs = new SwipeChangingEventArgs(swipeChanging.SwipeDirection, swipeChanging.Offset);
			((ISwipeViewController)this).SendSwipeChanging(swipeChangingEventArgs);
		}

		void ISwipeView.SwipeEnded(SwipeViewSwipeEnded swipeEnded)
		{
			_swipeDirection = swipeEnded.SwipeDirection;
			var swipeEndedEventArgs = new SwipeEndedEventArgs(swipeEnded.SwipeDirection, swipeEnded.IsOpen);
			((ISwipeViewController)this).SendSwipeEnded(swipeEndedEventArgs);
		}

		void ISwipeView.RequestOpen(SwipeViewOpenRequest swipeOpenRequest)
		{
			switch (swipeOpenRequest.OpenSwipeItem)
			{
				case OpenSwipeItem.LeftItems:
					_swipeDirection = SwipeDirection.Right;
					break;
				case OpenSwipeItem.TopItems:
					_swipeDirection = SwipeDirection.Down;
					break;
				case OpenSwipeItem.RightItems:
					_swipeDirection = SwipeDirection.Left;
					break;
				case OpenSwipeItem.BottomItems:
					_swipeDirection = SwipeDirection.Up;
					break;
				default:
					_swipeDirection = null;
					break;
			}

			Handler?.Invoke(nameof(ISwipeView.RequestOpen), swipeOpenRequest);
		}

		void ISwipeView.RequestClose(SwipeViewCloseRequest swipeCloseRequest)
		{
			Handler?.Invoke(nameof(ISwipeView.RequestClose), swipeCloseRequest);
		}

		class HandlerSwipeItems : List<Maui.ISwipeItem>, ISwipeItems
		{
			readonly SwipeItems _swipeItems;

			public HandlerSwipeItems(SwipeItems swipeItems) : base(swipeItems)
			{
				_swipeItems = swipeItems;
			}

			public SwipeMode Mode => _swipeItems.Mode;

			public SwipeBehaviorOnInvoked SwipeBehaviorOnInvoked => _swipeItems.SwipeBehaviorOnInvoked;
		}
#nullable disable
	}
}