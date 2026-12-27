#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.HotReload;

namespace Microsoft.Maui.Controls
{
	/// <summary>A visual element that is used to place layouts and controls on the screen.</summary>
	/// <remarks>
	/// This is the base class for <see cref="Layout"/> and most of the controls.
	/// Because <see cref="View" /> ultimately inherits from <see cref="BindableObject" />, application developers can use the Model-View-ViewModel architecture, as well as XAML, to develop portable user interfaces.
	/// </remarks>
	public partial class View : VisualElement, IViewController, IGestureController, IGestureRecognizers, IView, IPropertyMapperView, IHotReloadableView, IControlsView
	{
		protected internal IGestureController GestureController => this;

		/// <summary>Bindable property for <see cref="VerticalOptions"/>.</summary>
		[BindableProperty<LayoutOptions>]
		public static readonly BindableProperty VerticalOptionsProperty = BindableProperty<LayoutOptions>.CreateCompatible(nameof(VerticalOptions), typeof(View), LayoutOptions.Fill,
								propertyChanged: (bindable, oldvalue, newvalue) =>
								((View)bindable).InvalidateMeasureInternal(InvalidationTrigger.VerticalOptionsChanged));

		/// <summary>Bindable property for <see cref="HorizontalOptions"/>.</summary>
		[BindableProperty<LayoutOptions>]
		public static readonly BindableProperty HorizontalOptionsProperty = BindableProperty<LayoutOptions>.CreateCompatible(nameof(HorizontalOptions), typeof(View), LayoutOptions.Fill,
								propertyChanged: (bindable, oldvalue, newvalue) =>
								((View)bindable).InvalidateMeasureInternal(InvalidationTrigger.HorizontalOptionsChanged));

		/// <summary>Bindable property for <see cref="Margin"/>.</summary>
		[BindableProperty<Thickness>]
		public static readonly BindableProperty MarginProperty = BindableProperty<Thickness>.CreateCompatible(nameof(Margin), typeof(View), default(Thickness),
								propertyChanged: (bindable, oldvalue, newvalue) =>
								((View)bindable).InvalidateMeasureInternal(InvalidationTrigger.MarginChanged));

		[BindableProperty<double>]
		internal static readonly BindableProperty MarginLeftProperty =
			BindableProperty<double>.CreateCompatible("MarginLeft", typeof(View), default(double),
									propertyChanged: OnMarginLeftPropertyChanged);

		static void OnMarginLeftPropertyChanged(BindableObject bindable, double oldValue, double newValue)
		{
			var margin = bindable.GetValue((BindableProperty<Thickness>)MarginProperty);
			margin.Left = newValue;
			bindable.SetValue((BindableProperty<Thickness>)MarginProperty, margin);
		}

		[BindableProperty<double>]
		internal static readonly BindableProperty MarginTopProperty =
			BindableProperty<double>.CreateCompatible("MarginTop", typeof(View), default(double),
									propertyChanged: OnMarginTopPropertyChanged);

		static void OnMarginTopPropertyChanged(BindableObject bindable, double oldValue, double newValue)
		{
			var margin = bindable.GetValue((BindableProperty<Thickness>)MarginProperty);
			margin.Top = newValue;
			bindable.SetValue((BindableProperty<Thickness>)MarginProperty, margin);
		}

		[BindableProperty<double>]
		internal static readonly BindableProperty MarginRightProperty =
			BindableProperty<double>.CreateCompatible("MarginRight", typeof(View), default(double),
									propertyChanged: OnMarginRightPropertyChanged);

		static void OnMarginRightPropertyChanged(BindableObject bindable, double oldValue, double newValue)
		{
			var margin = bindable.GetValue((BindableProperty<Thickness>)MarginProperty);
			margin.Right = newValue;
			bindable.SetValue((BindableProperty<Thickness>)MarginProperty, margin);
		}

		[BindableProperty<double>]
		internal static readonly BindableProperty MarginBottomProperty =
			BindableProperty<double>.CreateCompatible("MarginBottom", typeof(View), default(double),
									propertyChanged: OnMarginBottomPropertyChanged);


		static void OnMarginBottomPropertyChanged(BindableObject bindable, double oldValue, double newValue)
		{
			var margin = bindable.GetValue((BindableProperty<Thickness>)MarginProperty);
			margin.Bottom = newValue;
			bindable.SetValue((BindableProperty<Thickness>)MarginProperty, margin);
		}

		// Most views never get gesture recognizers, so the collection and its change subscription are created on first access
		ObservableCollection<IGestureRecognizer> _gestureRecognizers;
		bool _isViewConstructed;

		PointerGestureRecognizer _recognizerForPointerOverState;
		bool _tracksCssHover;

		/// <summary>
		/// Initializes a new instance of the <see cref="View"/> class
		/// </summary>
		/// <remarks>It is unlikely that an application developer would want to create an instance of <see cref="View"/> on their own.</remarks>
		protected internal View()
		{
			_isViewConstructed = true;

			// Recognizers can be added while base constructors run, before the subscription
			// can be attached (e.g. an application-level implicit style applying a ControlTemplate
			// that wires a tap gesture, https://github.com/dotnet/maui/issues/14949). Sync them
			// into the composite collection the platform gesture managers attach to.
			if (_gestureRecognizers is not null)
			{
				_gestureRecognizers.CollectionChanged += OnGestureRecognizersCollectionChanged;

				for (int i = 0; i < _gestureRecognizers.Count; i++)
				{
					var gestureRecognizer = _gestureRecognizers[i];
					if (gestureRecognizer is IElementDefinition item && ValidateGesture(gestureRecognizer))
					{
						item.Parent = this;
						GestureController.CompositeGestureRecognizers.Add(gestureRecognizer);
					}
				}
			}
		}

		ObservableCollection<IGestureRecognizer> CreateGestureRecognizers()
		{
			var gestureRecognizers = new ObservableCollection<IGestureRecognizer>();
			_gestureRecognizers = gestureRecognizers;

			// During base constructors the View constructor attaches the subscription and syncs the items
			if (_isViewConstructed)
				gestureRecognizers.CollectionChanged += OnGestureRecognizersCollectionChanged;

			return gestureRecognizers;
		}

		void OnGestureRecognizersCollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
		{
			void AddItems(IList newItems)
			{
				foreach (IElementDefinition item in newItems)
				{
					var gestureRecognizer = item as IGestureRecognizer;
					if (ValidateGesture(gestureRecognizer))
					{
						item.Parent = this;
						GestureController.CompositeGestureRecognizers.Add(gestureRecognizer);
					}
				}
			}

			void RemoveItems(IList oldItems)
			{
				foreach (IElementDefinition item in oldItems)
				{
					item.Parent = null;
					GestureController.CompositeGestureRecognizers.Remove(item as IGestureRecognizer);
				}
			}

			switch (args.Action)
			{
				case NotifyCollectionChangedAction.Add:
					AddItems(args.NewItems);
					break;
				case NotifyCollectionChangedAction.Remove:
					RemoveItems(args.OldItems);
					break;
				case NotifyCollectionChangedAction.Replace:
					AddItems(args.NewItems);
					RemoveItems(args.OldItems);
					break;
				case NotifyCollectionChangedAction.Reset:

					foreach (IGestureRecognizer gestureRecognizer in _gestureRecognizers)
					{
						if (gestureRecognizer is IElementDefinition item)
						{
							item.Parent = this;
						}
					}

					HashSet<IGestureRecognizer> compositeGestureRecognizers = new(GestureController.CompositeGestureRecognizers);

					foreach (IGestureRecognizer gestureRecognizer in compositeGestureRecognizers)
					{
						if (gestureRecognizer is IElementDefinition item)
						{
							if (item == _recognizerForPointerOverState)
								continue;

							if (_gestureRecognizers.Contains(gestureRecognizer))
							{
								item.Parent = this;
							}
							else
							{
								item.Parent = null;
								GestureController.CompositeGestureRecognizers.Remove(gestureRecognizer);
							}
						}
					}

					break;
			}
		}

		/// <summary>The collection of gesture recognizers associated with this view.</summary>
		/// <remarks>
		/// Adding items to this collection will associate gesture events with this element.
		/// It is not recommended to add gesture recognizers for gestures that elements already natively support.
		/// <para>
		/// For example, adding a <see cref="TapGestureRecognizer"/> to a <see cref="Button"/> may lead to unexpected results.
		/// </para>
		/// </remarks>
		public IList<IGestureRecognizer> GestureRecognizers
		{
			get { return _gestureRecognizers ?? CreateGestureRecognizers(); }
		}

		/// <summary>
		/// The <see cref="GestureRecognizers"/>, or an empty read-only list when the collection hasn't been created yet.
		/// Use for reading only, so reading doesn't create the collection.
		/// </summary>
		internal IList<IGestureRecognizer> GestureRecognizersOrEmpty =>
			(IList<IGestureRecognizer>)_gestureRecognizers ?? Array.Empty<IGestureRecognizer>();

		CompositeGestureRecognizerCollection _compositeGestureRecognizers;
		IList<IGestureRecognizer> IGestureController.CompositeGestureRecognizers
		{
			get
			{
				if (_compositeGestureRecognizers == null)
				{
					_compositeGestureRecognizers = new CompositeGestureRecognizerCollection(this);
					CheckPointerOver();
				}

				return _compositeGestureRecognizers;
			}
		}

		// The platform gesture machinery is only needed once the view has gestures (including span,
		// pointer-over and drag/drop recognizers, which all end up in the composite collection).
		sealed class CompositeGestureRecognizerCollection : ObservableCollection<IGestureRecognizer>
		{
			readonly View _owner;

			public CompositeGestureRecognizerCollection(View owner) => _owner = owner;

			protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
			{
				// Created before the notification so the new platform manager handles this change too
				// (e.g. Android refreshes the accessibility delegate on gesture collection changes)
				if (Count > 0)
					_owner.EnsureGestureManager();

				base.OnCollectionChanged(e);
			}
		}

		bool _creatingGestureManager;

		void EnsureGestureManager()
		{
			// A custom gesture platform manager factory can add recognizers while the manager is created
			if (_gestureManager is not null || _creatingGestureManager)
				return;

			_creatingGestureManager = true;
			try
			{
				_gestureManager = new GestureManager(this);
			}
			finally
			{
				_creatingGestureManager = false;
			}
		}

		internal GestureManager GestureManagerForTesting => _gestureManager;

		internal IList<IGestureRecognizer> GestureRecognizersCollectionForTesting => _gestureRecognizers;

		protected internal override void ChangeVisualState()
		{
			CheckPointerOver();

			if (_recognizerForPointerOverState == null && IsPointerOver)
				SetPointerOver(false, false);

			base.ChangeVisualState();
		}

		internal void SetCssHoverTracking(bool track)
		{
			if (_tracksCssHover == track)
				return;
			_tracksCssHover = track;
			CheckPointerOver();
			if (_recognizerForPointerOverState == null && IsPointerOver)
				SetPointerOver(false, false);
		}

		void CheckPointerOver() =>
			PointerGestureRecognizer
				.SetupForPointerOver(this, static (view, result) => ((View)view).SetPointerOver(result), ref _recognizerForPointerOverState, _tracksCssHover);

		/// <summary>
		/// Gets the child elements that are visually beneath the specified <paramref name="point" />.
		/// </summary>
		/// <param name="point">The point under which to search for child elements.</param>
		/// <returns>All child elements visually beneath <paramref name="point"/>.</returns>
		public virtual IList<GestureElement> GetChildElements(Point point)
		{
			return null;
		}

		/// <summary>
		/// Gets or sets the <see cref="LayoutOptions" /> that define how the element gets arranged in a layout cycle. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// Assigning <see cref="HorizontalOptions"/> modifies how the element is arranged when there is excess space available along the X axis from the parent layout.
		/// If multiple elements inside a layout are set to expand, the extra space is distributed proportionally.
		/// </remarks>
		public LayoutOptions HorizontalOptions
		{
			get { return GetValue((BindableProperty<LayoutOptions>)HorizontalOptionsProperty); }
			set { SetValue((BindableProperty<LayoutOptions>)HorizontalOptionsProperty, value); }
		}

		/// <summary>
		/// Gets or set the margin for the view.
		/// </summary>
		public Thickness Margin
		{
			get { return GetValue((BindableProperty<Thickness>)MarginProperty); }
			set { SetValue((BindableProperty<Thickness>)MarginProperty, value); }
		}

		/// <summary>
		/// Gets or sets the <see cref="LayoutOptions" /> that define how the element gets arrange in a layout cycle. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// Assigning <see cref="VerticalOptions"/> modifies how the element is arrange when there is excess space available along the Y axis from the parent layout.
		/// If multiple elements inside a layout are set to expand, the extra space is distributed proportionally.
		/// </remarks>
		public LayoutOptions VerticalOptions
		{
			get { return GetValue((BindableProperty<LayoutOptions>)VerticalOptionsProperty); }
			set { SetValue((BindableProperty<LayoutOptions>)VerticalOptionsProperty, value); }
		}

		/// <summary>
		/// Invoked whenever the binding context of the <see cref="View" /> changes. 
		/// </summary>
		/// <remarks>This method can be overridden to add class handling for this event. Overrides must call the base method.</remarks>
		protected override void OnBindingContextChanged()
		{
			var gestureRecognizers = _gestureRecognizers;
			if (gestureRecognizers is { Count: > 0 })
			{
				this.PropagateBindingContext(gestureRecognizers);
			}

			base.OnBindingContextChanged();
		}

		bool ValidateGesture(IGestureRecognizer gesture)
		{
			if (gesture == null)
				return false;
			if (gesture is PinchGestureRecognizer && _gestureRecognizers.GetGesturesFor<PinchGestureRecognizer>().Count() > 1)
				throw new InvalidOperationException($"Only one {nameof(PinchGestureRecognizer)} per view is allowed");
			return true;
		}

#nullable enable
		/// <inheritdoc/>
		Thickness IView.Margin => Margin;
		partial void HandlerChangedPartial();
		GestureManager? _gestureManager;

		private protected override void OnHandlerChangedCore()
		{
			// Set up before HandlerChanged is raised, like a manager that already exists.
			// Once created, the gesture manager follows handler changes itself.
			if (_gestureManager is null && Handler is IViewHandler handler && GestureManager.IsRequiredWithoutGestures(handler))
				EnsureGestureManager();

			base.OnHandlerChangedCore();

			HandlerChangedPartial();
		}

		/// <summary>
		/// Represents the view's internal <see cref="PropertyMapper"/>.
		/// </summary>
		/// <remarks>Contains the unique property overrides that are used by <see cref="IPropertyMapperView.GetPropertyMapperOverrides"/>.</remarks>
		protected PropertyMapper propertyMapper;

		internal protected PropertyMapper<T> GetRendererOverrides<T>() where T : IView =>
			(PropertyMapper<T>)(propertyMapper as PropertyMapper<T> ?? (propertyMapper = new PropertyMapper<T>()));

		PropertyMapper IPropertyMapperView.GetPropertyMapperOverrides() => propertyMapper;

		/// <inheritdoc/>
		Primitives.LayoutAlignment IView.HorizontalLayoutAlignment => HorizontalOptions.ToCore();

		/// <inheritdoc/>
		Primitives.LayoutAlignment IView.VerticalLayoutAlignment => VerticalOptions.ToCore();

		#region HotReload

		IView IReplaceableView.ReplacedView =>
			RuntimeFeature.IsHotReloadEnabled ? MauiHotReloadHelper.GetReplacedView(this) ?? this : this;

		IReloadHandler IHotReloadableView.ReloadHandler { get; set; }

		void IHotReloadableView.TransferState(IView newView)
		{
			if (!RuntimeFeature.IsHotReloadEnabled)
				return;

			//TODO: LEt you hot reload the the ViewModel
			if (newView is View v)
				v.BindingContext = BindingContext;
		}

		void IHotReloadableView.Reload()
		{
			if (!RuntimeFeature.IsHotReloadEnabled)
				return;

			Dispatcher.Dispatch(() =>
			{
				this.CheckHandlers();
				//Handler = null;
				var reloadHandler = ((IHotReloadableView)this).ReloadHandler;
				reloadHandler?.Reload();
				//TODO: if reload handler is null, Do a manual reload?
			});
		}

		#endregion

#nullable disable
	}
}