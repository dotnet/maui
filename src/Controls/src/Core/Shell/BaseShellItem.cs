#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.StyleSheets;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Base class for Shell navigation items providing common properties like Title, Icon, and Route.
	/// </summary>
	[DebuggerDisplay("Title = {Title}, Route = {Route}")]
	[DebuggerTypeProxy(typeof(BaseShellItemDebugView))]
	public class BaseShellItem : NavigableElement, IPropertyPropagationController, IVisualController, IFlowDirectionController, IWindowController
	{
		public event EventHandler Appearing;
		public event EventHandler Disappearing;

		bool _hasAppearing;
		const string DefaultFlyoutItemLabelStyle = "Default_FlyoutItemLabelStyle";
		const string DefaultFlyoutItemImageStyle = "Default_FlyoutItemImageStyle";
		const string DefaultFlyoutItemLayoutStyle = "Default_FlyoutItemLayoutStyle";

		protected private ObservableCollection<Element> DeclaredChildren { get; } = new ObservableCollection<Element>();

		#region PropertyKeys

		internal static readonly BindablePropertyKey IsCheckedPropertyKey = BindableProperty<bool>.CreateReadOnlyCompatible(nameof(IsChecked), typeof(BaseShellItem), false);

		#endregion PropertyKeys

		/// <summary>Bindable property for <see cref="FlyoutIcon"/>.</summary>
		[BindableProperty<ImageSource>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty FlyoutIconProperty =
			BindableProperty<ImageSource>.CreateCompatible(nameof(FlyoutIcon), typeof(BaseShellItem), null, BindingMode.OneTime);

		/// <summary>Bindable property for <see cref="Icon"/>.</summary>
		[BindableProperty<ImageSource>]
		public static readonly BindableProperty IconProperty =
			BindableProperty<ImageSource>.CreateCompatible(nameof(Icon), typeof(BaseShellItem), null, BindingMode.OneWay,
				propertyChanged: OnIconChanged);

		/// <summary>Bindable property for <see cref="IsChecked"/>.</summary>
		[BindableProperty<bool>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty IsCheckedProperty = IsCheckedPropertyKey.BindableProperty;

		/// <summary>Bindable property for <see cref="IsEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsEnabledProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsEnabled), typeof(BaseShellItem), true, BindingMode.OneWay);

		/// <summary>Bindable property for <see cref="Title"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty TitleProperty =
			BindableProperty<string>.CreateCompatible(nameof(Title), typeof(BaseShellItem), null, BindingMode.OneWay, propertyChanged: OnTitlePropertyChanged);

		/// <summary>Bindable property for <see cref="IsVisible"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsVisibleProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsVisible), typeof(BaseShellItem), true);

		/// <summary>Bindable property for <see cref="FlyoutItemIsVisible"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty FlyoutItemIsVisibleProperty =
			BindableProperty<bool>.CreateCompatible(nameof(FlyoutItemIsVisible), typeof(BaseShellItem), true, propertyChanged: OnFlyoutItemIsVisibleChanged);

		/// <summary>Bindable property for <see cref="BadgeText"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty BadgeTextProperty =
			BindableProperty<string>.CreateCompatible(nameof(BadgeText), typeof(BaseShellItem), null, BindingMode.OneWay);

		/// <summary>Bindable property for <see cref="BadgeColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty BadgeColorProperty =
			BindableProperty<Color>.CreateCompatible(nameof(BadgeColor), typeof(BaseShellItem), null, BindingMode.OneWay);

		/// <summary>Bindable property for <see cref="BadgeTextColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty BadgeTextColorProperty =
			BindableProperty<Color>.CreateCompatible(nameof(BadgeTextColor), typeof(BaseShellItem), null, BindingMode.OneWay);

		public BaseShellItem()
		{
			// DeclaredChildren backs the public Items collection, which can outlive its owner.
			var owner = new WeakReference<BaseShellItem>(this);
			DeclaredChildren.CollectionChanged += (_, args) =>
			{
				if (!owner.TryGetTarget(out var shellItem))
					return;

				if (args.NewItems != null)
					foreach (Element element in args.NewItems)
						shellItem.AddLogicalChild(element);

				if (args.OldItems != null)
					foreach (Element element in args.OldItems)
						shellItem.RemoveLogicalChild(element);
			};
		}

		/// <summary>
		/// Gets or sets the icon displayed for this item in the flyout. This is a bindable property.
		/// </summary>
		public ImageSource FlyoutIcon
		{
			get { return GetValue((BindableProperty<ImageSource>)FlyoutIconProperty); }
			set { SetValue((BindableProperty<ImageSource>)FlyoutIconProperty, value); }
		}

		/// <summary>
		/// Gets or sets the icon displayed for this item in the tab bar. This is a bindable property.
		/// </summary>
		public ImageSource Icon
		{
			get { return GetValue((BindableProperty<ImageSource>)IconProperty); }
			set { SetValue((BindableProperty<ImageSource>)IconProperty, value); }
		}

		/// <summary>
		/// Gets a value indicating whether this item is currently selected. This is a bindable property.
		/// </summary>
		public bool IsChecked => GetValue((BindableProperty<bool>)IsCheckedProperty);

		/// <summary>
		/// Gets or sets a value indicating whether this item is enabled. This is a bindable property.
		/// </summary>
		public bool IsEnabled
		{
			get { return GetValue((BindableProperty<bool>)IsEnabledProperty); }
			set { SetValue((BindableProperty<bool>)IsEnabledProperty, value); }
		}

		/// <summary>
		/// Gets or sets the route used for URI-based Shell navigation.
		/// </summary>
		public string Route
		{
			get { return Routing.GetRoute(this); }
			set
			{
				Routing.ValidateForDuplicates(this, value);
				Routing.SetRoute(this, value);
			}
		}

		/// <summary>
		/// Gets or sets the title displayed in the UI for this item. This is a bindable property.
		/// </summary>
		public string Title
		{
			get { return GetValue((BindableProperty<string>)TitleProperty); }
			set { SetValue((BindableProperty<string>)TitleProperty, value); }
		}

		/// <summary>
		/// Gets or sets a value indicating whether this item is visible in the Shell UI. This is a bindable property.
		/// </summary>
		public bool IsVisible
		{
			get => GetValue((BindableProperty<bool>)IsVisibleProperty);
			set => SetValue((BindableProperty<bool>)IsVisibleProperty, value);
		}

		/// <summary>
		/// Gets or sets a value indicating whether this item is visible in the flyout menu. This is a bindable property.
		/// </summary>
		public bool FlyoutItemIsVisible
		{
			get => GetValue((BindableProperty<bool>)FlyoutItemIsVisibleProperty);
			set => SetValue((BindableProperty<bool>)FlyoutItemIsVisibleProperty, value);
		}

		/// <summary>
		/// Gets or sets the badge text displayed on this Shell navigation item. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// Setting this property to a non-null, non-empty value will display a badge on the tab item.
		/// Set to an empty string to show a dot indicator (small badge with no text).
		/// Set to <see langword="null"/> to hide the badge.
		/// On Windows, only numeric values are displayed as numbers; non-numeric text (e.g., "New") shows as a dot indicator.
		/// </remarks>
		public string BadgeText
		{
			get => GetValue((BindableProperty<string>)BadgeTextProperty);
			set => SetValue((BindableProperty<string>)BadgeTextProperty, value);
		}

		/// <summary>
		/// Gets or sets the background color of the badge displayed on this Shell navigation item. This is a bindable property.
		/// </summary>
		public Color BadgeColor
		{
			get => GetValue((BindableProperty<Color>)BadgeColorProperty);
			set => SetValue((BindableProperty<Color>)BadgeColorProperty, value);
		}

		/// <summary>
		/// Gets or sets the foreground (text) color of the badge displayed on this Shell navigation item.
		/// When set to <see langword="null"/>, the platform default text color is used (typically white).
		/// This is a bindable property.
		/// </summary>
		/// <remarks>
		/// <para>
		/// Platform support:
		/// </para>
		/// <list type="bullet">
		/// <item><description><b>Android</b>: Maps to <c>BadgeDrawable.BadgeTextColor</c>.</description></item>
		/// <item><description><b>iOS/MacCatalyst</b>: Maps to <c>UITabBarItem.SetBadgeTextAttributes</c>.</description></item>
		/// <item><description><b>Windows</b>: Maps to <c>InfoBadge.Foreground</c>.</description></item>
		/// </list>
		/// </remarks>
		public Color BadgeTextColor
		{
			get => GetValue((BindableProperty<Color>)BadgeTextColorProperty);
			set => SetValue((BindableProperty<Color>)BadgeTextColorProperty, value);
		}


		internal bool IsPartOfVisibleTree()
		{
			if (Parent is IShellController shell)
				return shell.GetItems().Contains(this);
			else if (Parent is ShellGroupItem sgi)
				return sgi.ShellElementCollection.Contains(this);

			return false;
		}

		internal virtual void SendAppearing()
		{
			if (_hasAppearing)
				return;

			_hasAppearing = true;
			OnAppearing();
			Appearing?.Invoke(this, EventArgs.Empty);
		}

		internal virtual void SendDisappearing()
		{
			if (!_hasAppearing)
				return;

			_hasAppearing = false;
			OnDisappearing();
			Disappearing?.Invoke(this, EventArgs.Empty);
		}

		protected virtual void OnAppearing()
		{
		}

		protected virtual void OnDisappearing()
		{
		}

		internal void OnAppearing(Action action)
		{
			if (_hasAppearing)
				action();
			else
			{
				if (Navigation.ModalStack.Count > 0)
				{
					Navigation.ModalStack[Navigation.ModalStack.Count - 1]
						.OnAppearing(action);

					return;
				}
				else if (Navigation.NavigationStack.Count > 1)
				{
					Navigation.NavigationStack[Navigation.NavigationStack.Count - 1]
						.OnAppearing(action);

					return;
				}

				EventHandler eventHandler = null;
				eventHandler = (_, __) =>
				{
					this.Appearing -= eventHandler;
					action();
				};

				this.Appearing += eventHandler;
			}
		}

		IVisual _effectiveVisual = Microsoft.Maui.Controls.VisualMarker.Default;
		IVisual IVisualController.EffectiveVisual
		{
			get { return _effectiveVisual; }
			set
			{
				if (value == _effectiveVisual)
					return;

				_effectiveVisual = value;
				OnPropertyChanged(VisualElement.VisualProperty.PropertyName);
			}
		}
		IVisual IVisualController.Visual => Microsoft.Maui.Controls.VisualMarker.MatchParent;


		static void OnTitlePropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var shellItem = (BaseShellItem)bindable;
			if (shellItem.FindParentOfType<Shell>()?.Toolbar is ShellToolbar st)
				st.UpdateTitle();
		}

		static void OnIconChanged(BindableObject bindable, object oldValue, object newValue)
		{
			if (newValue == null || bindable.IsSet(FlyoutIconProperty))
				return;

			var shellItem = (BaseShellItem)bindable;
			shellItem.FlyoutIcon = (ImageSource)newValue;
		}

		static void OnFlyoutItemIsVisibleChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			Shell.SetFlyoutItemIsVisible(bindable, newValue);
		}

		protected override void OnPropertyChanged([CallerMemberName] string propertyName = null)
		{
			base.OnPropertyChanged(propertyName);
			if (Parent != null)
			{
				if (propertyName == Shell.ItemTemplateProperty.PropertyName || propertyName == nameof(Parent))
					Propagate(Shell.ItemTemplateProperty, this, Parent, true);
			}
		}

		internal static void PropagateFromParent(BindableProperty property, Element me)
		{
			if (me == null || me.Parent == null)
				return;
			Propagate(property, me.Parent, me, false);
		}

		internal static void Propagate(BindableProperty property, BindableObject from, BindableObject to, bool onlyToImplicit)
		{
			if (from == null || to == null)
				return;

			if (onlyToImplicit && Routing.IsImplicit(from))
				return;

			if (to is Shell)
				return;

			if (from.IsSet(property) && !to.IsSet(property))
			{
				if (property == Shell.TabBarIsVisibleProperty && to is Page)
				{
					to.SetValueCore(property, from.GetValue(property), SetValueFlags.None,
						BindableObject.SetValuePrivateFlags.Default, SetterSpecificity.ShellTabBarPropagation);
					return;
				}

				var item = to as BaseShellItem;
				if (item is not null)
					item._isPropagatingFromParent = true;

				try
				{
					to.SetValue(property, from.GetValue(property));
				}
				finally
				{
					if (item is not null)
						item._isPropagatingFromParent = false;
				}
			}
		}

		bool _isPropagatingFromParent;

		internal bool IsPropagatingFromParent => _isPropagatingFromParent;

		void IPropertyPropagationController.PropagatePropertyChanged(string propertyName)
		{
			PropertyPropagationExtensions.PropagatePropertyChanged(propertyName, this, ((IVisualTreeElement)this).GetVisualChildren());
		}

		EffectiveFlowDirection _effectiveFlowDirection = default(EffectiveFlowDirection);
		EffectiveFlowDirection IFlowDirectionController.EffectiveFlowDirection
		{
			get { return _effectiveFlowDirection; }
			set
			{
				if (value == _effectiveFlowDirection)
					return;

				_effectiveFlowDirection = value;

				var ve = (Parent as VisualElement);
				ve?.InvalidateMeasureInternal(InvalidationTrigger.Undefined);
				OnPropertyChanged(VisualElement.FlowDirectionProperty.PropertyName);
			}
		}

		bool IFlowDirectionController.ApplyEffectiveFlowDirectionToChildContainer => true;
		double IFlowDirectionController.Width => (Parent as VisualElement)?.Width ?? 0;

		WindowPropertyValue _window;

		static readonly BindablePropertyKey WindowPropertyKey = CreateWindowProperty();

		static BindablePropertyKey CreateWindowProperty()
		{
			var key = BindableProperty<Window>.CreateReadOnlyCompatible(nameof(Window), typeof(BaseShellItem), null);
			((BindableProperty<Window>)key.BindableProperty).WithInstanceDefault(
				static bindable => bindable is BaseShellItem element ? element._window.Value : null,
				static bindable => bindable is BaseShellItem element && element._window.IsSet);
			return key;
		}

		/// <summary>Bindable property for <see cref="Window"/>.</summary>
		[BindableProperty<Window>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty WindowProperty = WindowPropertyKey.BindableProperty;

		public Window Window => GetValue((BindableProperty<Window>)WindowProperty);

		Window IWindowController.Window
		{
			get => GetValue((BindableProperty<Window>)WindowProperty);
			set => _window.Set(this, WindowPropertyKey, value);
		}

		private protected override void OnInstanceDefaultContextCreated(BindableProperty property, BindablePropertyContext context)
		{
			base.OnInstanceDefaultContextCreated(property, context);
			if (ReferenceEquals(property, WindowProperty))
				_window.OnContextCreated((BindablePropertyContext<Window>)context);
		}

		internal virtual void ApplyQueryAttributes(ShellRouteParameters query)
		{
		}

		static void UpdateFlyoutItemStyles(Grid flyoutItemCell, IStyleSelectable source)
		{
			List<string> bindableObjectStyle = new List<string>() {
				DefaultFlyoutItemLabelStyle,
				DefaultFlyoutItemImageStyle,
				DefaultFlyoutItemLayoutStyle,
				FlyoutItem.LabelStyle,
				FlyoutItem.ImageStyle,
				FlyoutItem.LayoutStyle };

			if (source?.Classes != null)
				foreach (var styleClass in source.Classes)
					bindableObjectStyle.Add(styleClass);

			flyoutItemCell
				.StyleClass = bindableObjectStyle;
			flyoutItemCell.Children.OfType<Label>().First()
				.StyleClass = bindableObjectStyle;
			flyoutItemCell.Children.OfType<Image>().First()
				.StyleClass = bindableObjectStyle;
		}

		BindableObject NonImplicitParent
		{
			get
			{
				if (Parent is Shell)
					return Parent;

				var parent = (BaseShellItem)Parent;

				if (!Routing.IsImplicit(parent))
					return parent;

				return parent.NonImplicitParent;
			}
		}

		internal static DataTemplate CreateDefaultFlyoutItemCell(BindableObject bo)
		{
			return new DataTemplate(() =>
			{
				var grid = new Grid()
				{
#pragma warning disable CS0618 // Type or member is obsolete
					IgnoreSafeArea = true
#pragma warning restore CS0618 // Type or member is obsolete
				};

				if (OperatingSystem.IsWindows())
					grid.ColumnSpacing = grid.RowSpacing = 0;

				grid.Resources = new ResourceDictionary();

				var defaultLabelClass = new Style(typeof(Label))
				{
					Setters = {
						new Setter { Property = Label.VerticalTextAlignmentProperty, Value = TextAlignment.Center }
					},
					Class = DefaultFlyoutItemLabelStyle,
				};

				var defaultImageClass = new Style(typeof(Image))
				{
					Setters = {
						new Setter { Property = Image.VerticalOptionsProperty, Value = LayoutOptions.Center }
					},
					Class = DefaultFlyoutItemImageStyle,
				};

				var defaultGridClass = new Style(typeof(Grid))
				{
					Class = DefaultFlyoutItemLayoutStyle,
				};

				var groups = new VisualStateGroupList();

				var commonGroup = new VisualStateGroup();
				commonGroup.Name = "CommonStates";
				groups.Add(commonGroup);

				var normalState = new VisualState();
				normalState.Name = "Normal";
				commonGroup.States.Add(normalState);

				var selectedState = new VisualState();
				selectedState.Name = "Selected";

				if (!OperatingSystem.IsWindows())
				{
					selectedState.Setters.Add(new Setter
					{
						Property = VisualElement.BackgroundColorProperty,
						Value = new AppThemeBinding() { Light = Colors.Black.MultiplyAlpha(0.1f), Dark = Colors.White.MultiplyAlpha(0.1f) }
					});
				}

				normalState.Setters.Add(new Setter
				{
					Property = VisualElement.BackgroundColorProperty,
					Value = Colors.Transparent
				});

				commonGroup.States.Add(selectedState);

				defaultGridClass.Setters.Add(new Setter { Property = VisualStateManager.VisualStateGroupsProperty, Value = groups });

				if (OperatingSystem.IsAndroid())
					defaultGridClass.Setters.Add(new Setter { Property = Grid.HeightRequestProperty, Value = 50 });
				else
					defaultGridClass.Setters.Add(new Setter { Property = Grid.HeightRequestProperty, Value = 44 });


				ColumnDefinitionCollection columnDefinitions = new ColumnDefinitionCollection();

				if (OperatingSystem.IsAndroid())
					columnDefinitions.Add(new ColumnDefinition { Width = 54 });
				else if (OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst())
					columnDefinitions.Add(new ColumnDefinition { Width = 50 });
				else if (OperatingSystem.IsWindows())
					columnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
				else if (DeviceInfo.Platform == DevicePlatform.Tizen)
					columnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

				columnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
				defaultGridClass.Setters.Add(new Setter { Property = Grid.ColumnDefinitionsProperty, Value = columnDefinitions });

				BindingBase automationIdBinding = Binding.Create(static (Element element) => element.AutomationId);
				defaultGridClass.Setters.Add(new Setter { Property = Element.AutomationIdProperty, Value = automationIdBinding });

				BindingBase imageBinding = null;
				BindingBase labelBinding = null;
				if (bo is MenuItem)
				{
					imageBinding = Binding.Create(static (MenuItem item) => item.IconImageSource);
					labelBinding = Binding.Create(static (MenuItem item) => item.Text);
				}
				else
				{
					imageBinding = Binding.Create(static (BaseShellItem item) => item.FlyoutIcon);
					labelBinding = Binding.Create(static (BaseShellItem item) => item.Title);
				}

				var image = new Image();

				double sizeRequest = -1;
				if (OperatingSystem.IsAndroid())
					sizeRequest = 24;
				else if (OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst())
					sizeRequest = 22;
				else if (OperatingSystem.IsWindows())
					sizeRequest = 16;
				else if (DeviceInfo.Platform == DevicePlatform.Tizen)
					sizeRequest = 25;

				if (sizeRequest > 0)
				{
					defaultImageClass.Setters.Add(new Setter() { Property = Image.HeightRequestProperty, Value = sizeRequest });
					defaultImageClass.Setters.Add(new Setter() { Property = Image.WidthRequestProperty, Value = sizeRequest });
				}

				if (OperatingSystem.IsWindows())
				{
					defaultImageClass.Setters.Add(new Setter { Property = Image.HorizontalOptionsProperty, Value = LayoutOptions.Start });
					defaultImageClass.Setters.Add(new Setter { Property = Image.MarginProperty, Value = new Thickness(12, 0, 12, 0) });
				}

				defaultImageClass.Setters.Add(new Setter { Property = Image.SourceProperty, Value = imageBinding });

				grid.Add(image);

				var label = new Label();
				defaultLabelClass.Setters.Add(new Setter { Property = Label.TextProperty, Value = labelBinding });

				grid.Add(label, 1, 0);

				if (OperatingSystem.IsAndroid())
				{
					defaultLabelClass.Setters.Add(new Setter { Property = Label.FontSizeProperty, Value = 14 });
					defaultLabelClass.Setters.Add(new Setter { Property = Label.FontFamilyProperty, Value = "sans-serif-medium" });
					defaultLabelClass.Setters.Add(new Setter { Property = Label.MarginProperty, Value = new Thickness(20, 0, 0, 0) });

					// Apply the default flyout item text color at the lowest specificity (like a stylesheet default)
					// instead of through the "Default_FlyoutItemLabelStyle" class, which is applied at StyleLocal
					// specificity. This lets a user-provided implicit "Style TargetType=Label" (or any explicit style)
					// override the flyout item text color, matching iOS/Windows where no default color is set.
					if (Application.Current == null)
					{
						label.SetValue(Label.TextColorProperty, Colors.Black.MultiplyAlpha(0.87f), new SetterSpecificity());
					}
					else
					{
						label.SetBinding(
							Label.TextColorProperty,
							new AppThemeBinding { Light = Colors.Black.MultiplyAlpha(0.87f), Dark = Colors.White },
							new SetterSpecificity());
					}
				}
				else if (OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst())
				{
					defaultLabelClass.Setters.Add(new Setter { Property = Label.FontSizeProperty, Value = 14 });
					defaultLabelClass.Setters.Add(new Setter { Property = Label.FontAttributesProperty, Value = FontAttributes.Bold });
				}
				else if (OperatingSystem.IsWindows())
				{
					defaultLabelClass.Setters.Add(new Setter { Property = Label.HorizontalOptionsProperty, Value = LayoutOptions.Start });
					defaultLabelClass.Setters.Add(new Setter { Property = Label.HorizontalTextAlignmentProperty, Value = TextAlignment.Start });
				}
				else if (DeviceInfo.Platform == DevicePlatform.Tizen)
				{
					defaultLabelClass.Setters.Add(new Setter { Property = Label.HorizontalOptionsProperty, Value = LayoutOptions.Start });
					defaultLabelClass.Setters.Add(new Setter { Property = Label.HorizontalTextAlignmentProperty, Value = TextAlignment.Start });
				}

				INameScope nameScope = new NameScope();
				NameScope.SetNameScope(grid, nameScope);
				nameScope.RegisterName("FlyoutItemLayout", grid);
				nameScope.RegisterName("FlyoutItemImage", image);
				nameScope.RegisterName("FlyoutItemLabel", label);


				ActionDisposable previousBindingContext = null;
				grid.BindingContextChanged += (sender, _) =>
				{
					previousBindingContext?.Dispose();
					previousBindingContext = null;

					if (sender is Grid g)
					{
						var bo = g.BindingContext as BindableObject;
						var styleClassSource = Shell.GetBindableObjectWithFlyoutItemTemplate(bo) as IStyleSelectable;
						UpdateFlyoutItemStyles(g, styleClassSource);

						// this means they haven't changed the BaseShellItemContext so we are
						// going to propagate the semantic properties to the default template
						if (g.BindingContext is BaseShellItem bsi)
						{
							previousBindingContext = SemanticProperties.FakeBindSemanticProperties(bsi, g);

							// If the user hasn't set a semantic property on the flyout item then we'll
							// just bind the semantic description to the title
							if (!g.IsSet(SemanticProperties.DescriptionProperty))
							{
								g.SetBinding(SemanticProperties.DescriptionProperty, static (BaseShellItem item) => item.Title);
							}
						}
					}
				};

				grid.Resources = new ResourceDictionary() { defaultGridClass, defaultLabelClass, defaultImageClass };
				return grid;
			});
		}


		/// <summary>
		/// Provides a debug view for the <see cref="BaseShellItem"/> class.
		/// </summary>
		/// <param name="baseShellItem">The <see cref="BaseShellItem"/> instance to debug.</param>
		private protected class BaseShellItemDebugView(BaseShellItem baseShellItem)
		{
			public ImageSource Icon => baseShellItem.Icon;

			public ImageSource FlyoutIcon => baseShellItem.FlyoutIcon;

			public bool FlyoutItemIsVisible => baseShellItem.FlyoutItemIsVisible;

			public string Route => baseShellItem.Route;
		}

	}

	public interface IQueryAttributable
	{
		void ApplyQueryAttributes(IDictionary<string, object> query);

#nullable enable
		/// <summary>Applies <see cref="QueryPropertyAttribute"/> properties. Implemented by the MAUI source generator.</summary>
		/// <param name="query">The current query parameters.</param>
		/// <param name="previousQuery">The previously applied query parameters.</param>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		void ApplyQueryProperties(IDictionary<string, object> query, IDictionary<string, object> previousQuery) { }
#nullable disable
	}
}
