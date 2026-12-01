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

		internal static readonly BindableProperty<LayoutOptions> TypedVerticalOptionsProperty =
			BindableProperty<LayoutOptions>.CreateCompatible(nameof(VerticalOptions), typeof(View), LayoutOptions.Fill,
									propertyChanged: (bindable, oldvalue, newvalue) =>
									((View)bindable).InvalidateMeasureInternal(InvalidationTrigger.VerticalOptionsChanged));

		/// <summary>Bindable property for <see cref="VerticalOptions"/>.</summary>
		public static readonly BindableProperty VerticalOptionsProperty = TypedVerticalOptionsProperty;

		internal static readonly BindableProperty<LayoutOptions> TypedHorizontalOptionsProperty =
			BindableProperty<LayoutOptions>.CreateCompatible(nameof(HorizontalOptions), typeof(View), LayoutOptions.Fill,
									propertyChanged: (bindable, oldvalue, newvalue) =>
									((View)bindable).InvalidateMeasureInternal(InvalidationTrigger.HorizontalOptionsChanged));

		/// <summary>Bindable property for <see cref="HorizontalOptions"/>.</summary>
		public static readonly BindableProperty HorizontalOptionsProperty = TypedHorizontalOptionsProperty;

		internal static readonly BindableProperty<Thickness> TypedMarginProperty =
			BindableProperty<Thickness>.CreateCompatible(nameof(Margin), typeof(View), default(Thickness),
									propertyChanged: (bindable, oldvalue, newvalue) =>
									((View)bindable).InvalidateMeasureInternal(InvalidationTrigger.MarginChanged));

		/// <summary>Bindable property for <see cref="Margin"/>.</summary>
		public static readonly BindableProperty MarginProperty = TypedMarginProperty;

		internal static readonly BindableProperty MarginLeftProperty =
			BindableProperty.Create("MarginLeft", typeof(double), typeof(View), default(double),
									propertyChanged: OnMarginLeftPropertyChanged);

		static void OnMarginLeftPropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var margin = bindable.GetValue(TypedMarginProperty);
			margin.Left = (double)newValue;
			bindable.SetValue(TypedMarginProperty, margin);
		}

		internal static readonly BindableProperty MarginTopProperty =
			BindableProperty.Create("MarginTop", typeof(double), typeof(View), default(double),
									propertyChanged: OnMarginTopPropertyChanged);

		static void OnMarginTopPropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var margin = bindable.GetValue(TypedMarginProperty);
			margin.Top = (double)newValue;
			bindable.SetValue(TypedMarginProperty, margin);
		}

		internal static readonly BindableProperty MarginRightProperty =
			BindableProperty.Create("MarginRight", typeof(double), typeof(View), default(double),
									propertyChanged: OnMarginRightPropertyChanged);

		static void OnMarginRightPropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var margin = bindable.GetValue(TypedMarginProperty);
			margin.Right = (double)newValue;
			bindable.SetValue(TypedMarginProperty, margin);
		}

		internal static readonly BindableProperty MarginBottomProperty =
			BindableProperty.Create("MarginBottom", typeof(double), typeof(View), default(double),
									propertyChanged: OnMarginBottomPropertyChanged);


		static void OnMarginBottomPropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var margin = bindable.GetValue(TypedMarginProperty);
			margin.Bottom = (double)newValue;
			bindable.SetValue(TypedMarginProperty, margin);
		}

		readonly ObservableCollection<IGestureRecognizer> _gestureRecognizers = new ObservableCollection<IGestureRecognizer>();

		PointerGestureRecognizer _recognizerForPointerOverState;

		/// <summary>
		/// Initializes a new instance of the <see cref="View"/> class
		/// </summary>
		/// <remarks>It is unlikely that an application developer would want to create an instance of <see cref="View"/> on their own.</remarks>
		protected internal View()
		{
			_gestureManager = new GestureManager(this);
			_gestureRecognizers.CollectionChanged += (sender, args) =>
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
			};

			// Recognizers can be added while base constructors run, before the subscription
			// above exists (e.g. an application-level implicit style applying a ControlTemplate
			// that wires a tap gesture, https://github.com/dotnet/maui/issues/14949). Sync them
			// into the composite collection the platform gesture managers attach to.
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
			get { return _gestureRecognizers; }
		}

		ObservableCollection<IGestureRecognizer> _compositeGestureRecognizers;
		IList<IGestureRecognizer> IGestureController.CompositeGestureRecognizers
		{
			get
			{
				if (_compositeGestureRecognizers == null)
				{
					_compositeGestureRecognizers = new ObservableCollection<IGestureRecognizer>();
					CheckPointerOver();
				}

				return _compositeGestureRecognizers;
			}
		}

		protected internal override void ChangeVisualState()
		{
			CheckPointerOver();

			if (_recognizerForPointerOverState == null && IsPointerOver)
				SetPointerOver(false, false);

			base.ChangeVisualState();
		}

		void CheckPointerOver() =>
			PointerGestureRecognizer
				.SetupForPointerOverVSM(this, (result) => SetPointerOver(result), ref _recognizerForPointerOverState);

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
			get { return GetValue(TypedHorizontalOptionsProperty); }
			set { SetValue(TypedHorizontalOptionsProperty, value); }
		}

		/// <summary>
		/// Gets or set the margin for the view.
		/// </summary>
		public Thickness Margin
		{
			get { return GetValue(TypedMarginProperty); }
			set { SetValue(TypedMarginProperty, value); }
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
			get { return GetValue(TypedVerticalOptionsProperty); }
			set { SetValue(TypedVerticalOptionsProperty, value); }
		}

		/// <summary>
		/// Invoked whenever the binding context of the <see cref="View" /> changes. 
		/// </summary>
		/// <remarks>This method can be overridden to add class handling for this event. Overrides must call the base method.</remarks>
		protected override void OnBindingContextChanged()
		{
			var gestureRecognizers = GestureRecognizers;
			if (gestureRecognizers.Count > 0)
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
		GestureManager _gestureManager;

		private protected override void OnHandlerChangedCore()
		{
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