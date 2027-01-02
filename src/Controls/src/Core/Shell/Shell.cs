#nullable disable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// The main navigation container for .NET MAUI apps, providing flyout and tab-based navigation.
	/// </summary>
	[ContentProperty(nameof(Items))]
	[DebuggerTypeProxy(typeof(ShellDebugView))]
#if IOS || MACCATALYST
	[ShellHandler]
#elif ANDROID || WINDOWS || TIZEN
	[ElementHandler<Handlers.ShellHandler>]
#endif
	public partial class Shell : Page, IShellController, IPropertyPropagationController, IPageContainer<Page>, IFlyoutView
	{
#if IOS || MACCATALYST
		/// <summary>
		/// Selects the Shell handler on Apple platforms. Only the handler selected by the
		/// <c>UseiOSShellHandler</c> feature switch is preserved by the trimmer.
		/// </summary>
		internal sealed class ShellHandlerAttribute : ElementHandlerAttribute
		{
			[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
			public override Type GetHandlerType()
			{
				if (RuntimeFeature.IsiOSShellHandlerEnabled)
					return typeof(Handlers.ShellHandler);

				return typeof(Handlers.Compatibility.ShellRenderer);
			}
		}
#endif

		/// <summary>
		/// The currently presented page.
		/// </summary>
		public Page CurrentPage => GetVisiblePage() as Page;

		/// <summary>
		/// Controls the behavior of the page's back button.
		/// </summary>
		[BindableProperty<BackButtonBehavior>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty BackButtonBehaviorProperty =
			BindableProperty<BackButtonBehavior>.CreateCompatible("BackButtonBehavior", typeof(Shell), null, BindingMode.OneTime,
				propertyChanged: OnBackButonBehaviorPropertyChanged);

		static void OnBackButonBehaviorPropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			if (oldValue is BackButtonBehavior oldHandlerProperties)
				SetInheritedBindingContext(oldHandlerProperties, null);
			if (newValue is BackButtonBehavior newHandlerProperties)
				SetInheritedBindingContext(newHandlerProperties, bindable.BindingContext);
		}

		/// <summary>
		/// Defines the navigation animation that occurs when a page is navigated to with the <see cref="GoToAsync(ShellNavigationState, bool)"/> method.
		/// Also controls if the content is presented in a modal way or not.
		/// </summary>
		[BindableProperty<PresentationMode>]
		public static readonly BindableProperty PresentationModeProperty = BindableProperty<PresentationMode>.CreateCompatible("PresentationMode", typeof(Shell), PresentationMode.Animated);

		/// <summary>
		/// Manages the behavior used to open the flyout.
		/// </summary>
		/// <remarks>
		/// The flyout can be accessed through the hamburger icon or by swiping from the side of the screen. 
		/// This behavior can be changed by setting the <see cref = "FlyoutBehavior" /> property.
		/// </remarks>
		[BindableProperty<FlyoutBehavior>]
		public static readonly BindableProperty FlyoutBehaviorProperty =
			BindableProperty<FlyoutBehavior>.CreateCompatible(nameof(FlyoutBehavior), typeof(Shell), FlyoutBehavior.Flyout,
				propertyChanged: OnFlyoutBehaviorChanged);

		/// <summary>
		/// Manages if the navigation bar is visible when a page is presented. 
		/// </summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty NavBarIsVisibleProperty =
			BindableProperty<bool>.CreateCompatible("NavBarIsVisible", typeof(Shell), true, propertyChanged: OnNavBarIsVisibleChanged);

		/// <summary>
		/// Determines if the navigation bar visibility change should be animated.
		/// </summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty NavBarVisibilityAnimationEnabledProperty =
			BindableProperty<bool>.CreateCompatible("NavBarVisibilityAnimationEnabled", typeof(Shell), true);

		private static void OnNavBarIsVisibleChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			// Nav bar visibility change is only interesting from the Shell down to the current Page.
			// Make sure the ShellToolbar knows about any possible change.
			Shell shell = bindable as Shell
				?? (bindable as BaseShellItem)?.FindParentOfType<Shell>()
				?? (bindable as Page)?.FindParentOfType<Shell>();
			shell?.OnPropertyChanged(NavBarIsVisibleProperty.PropertyName);
		}

		/// <summary>
		/// Controls whether the navigation bar has a shadow.
		/// </summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty NavBarHasShadowProperty =
			BindableProperty<bool>.CreateCompatible("NavBarHasShadow", typeof(Shell), false,
				defaultValueCreator: (b) => DeviceInfo.Platform == DevicePlatform.Android);

		/// <summary>
		/// Controls the <see cref = "Shell" /> search functionality.
		/// </summary>
		/// <remarks>
		/// The property's <see cref="BindableProperty.ReturnType"/> is <see cref="ISearchHandlerController"/> so that
		/// platform search views can be trimmed from apps that never create a <see cref="SearchHandler"/>.
		/// Values must still be <see cref="SearchHandler"/> instances or <see langword="null"/>.
		/// </remarks>
		[BindableProperty<ISearchHandlerController>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty SearchHandlerProperty =
			BindableProperty<ISearchHandlerController>.CreateCompatible("SearchHandler", typeof(Shell), null, BindingMode.OneTime,
				validateValue: static (bindable, value) => value is null or SearchHandler,
				propertyChanged: OnSearchHandlerPropertyChanged);

		static void OnSearchHandlerPropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			if (oldValue is SearchHandler oldHandler)
				SetInheritedBindingContext(oldHandler, null);
			if (newValue is SearchHandler newHandler)
				SetInheritedBindingContext(newHandler, bindable.BindingContext);
		}

		/// <summary>
		/// The <see cref = "FlyoutItem" /> visibility.
		/// Flyout items are visible in the flyout by default.
		/// </summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty FlyoutItemIsVisibleProperty =
			BindableProperty<bool>.CreateCompatible("FlyoutItemIsVisible", typeof(Shell), true, propertyChanged: OnFlyoutItemIsVisibleChanged);
		public static bool GetFlyoutItemIsVisible(BindableObject obj) => obj.GetValue((BindableProperty<bool>)FlyoutItemIsVisibleProperty);

		/// <summary>
		/// Sets a value that determines if an object has a visible <see cref = "FlyoutItem" /> in the flyout menu.
		/// Flyout items are visible in the flyout by default. However, an item can be hidden in the flyout with the <see cref = "FlyoutItemIsVisibleProperty" />.
		/// </summary>
		/// <param name="obj">The object that sets the visibility of flyout items.</param>
		/// <param name="isVisible"><see langword="true"/> to set the flyout item as visible; otherwise, <see langword="false"/>.</param>
		public static void SetFlyoutItemIsVisible(BindableObject obj, bool isVisible) => obj.SetValue((BindableProperty<bool>)FlyoutItemIsVisibleProperty, isVisible);

		static void OnFlyoutItemIsVisibleChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			if (bindable is Element element)
				element
					.FindParentOfType<Shell>()
					?.SendFlyoutItemsChanged();

			if (bindable is BaseShellItem baseShellItem && baseShellItem.FlyoutItemIsVisible != newValue)
				baseShellItem.FlyoutItemIsVisible = newValue;
		}

		/// <summary>
		/// Manages the bottom tab bar visibility.
		/// </summary>
		/// <remarks>
		/// The tab bar and tabs are visible in <see cref = "Shell" /> applications by default. 
		/// </remarks>
		[BindableProperty<bool>]
		public static readonly BindableProperty TabBarIsVisibleProperty =
			BindableProperty<bool>.CreateCompatible("TabBarIsVisible", typeof(Shell), true);

		/// <summary>
		/// Enables any <see cref = "View" /> to be displayed in the navigation bar.
		/// </summary>
		[BindableProperty<View>]
		public static readonly BindableProperty TitleViewProperty =
			BindableProperty<View>.CreateCompatible("TitleView", typeof(Shell), null, propertyChanged: OnTitleViewChanged);

		/// <summary>
		/// Customizes the appearance of each <see cref = "MenuItem" />.
		/// </summary>
		[BindableProperty<DataTemplate>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty MenuItemTemplateProperty =
			BindableProperty<DataTemplate>.CreateCompatible(nameof(MenuItemTemplate), typeof(Shell), null, BindingMode.OneTime);

		/// <summary>
		/// Gets the <see cref = "DataTemplate" /> applied to <see cref = "MenuItem" /> objects in the MenuItems collection.
		/// </summary>
		/// <param name="obj">The object to get the <see cref="DataTemplate"/> from.</param>
		/// <returns>The <see cref = "DataTemplate" /> applied to <paramref name="obj"/>.</returns>
		public static DataTemplate GetMenuItemTemplate(BindableObject obj) => obj.GetValue((BindableProperty<DataTemplate>)MenuItemTemplateProperty);

		/// <summary>
		/// Sets the <see cref = "DataTemplate" /> applied to <see cref = "MenuItem" /> objects in the MenuItems collection.
		/// Shell provides the Text and IconImageSource properties to the BindingContext of the <see cref = "MenuItemTemplate" />. 
		/// </summary>
		/// <remarks>
		/// Title can be used instead of Text, and Icon instead of IconImageSource. This allows reuse of the same template for menu items and flyout items.
		/// </remarks>
		/// <param name="obj">The object that sets the <see cref = "DataTemplate" /> applied to <see cref = "MenuItem" /> objects.</param>
		/// <param name="menuItemTemplate">The <see cref = "DataTemplate" /> applied to <see cref = "MenuItem" /> objects.</param>
		public static void SetMenuItemTemplate(BindableObject obj, DataTemplate menuItemTemplate) => obj.SetValue((BindableProperty<DataTemplate>)MenuItemTemplateProperty, menuItemTemplate);

		/// <summary>
		///  The <see cref = "DataTemplate" /> applied to each <see cref = "FlyoutItem" /> object managed by Shell.
		/// </summary>
		[BindableProperty<DataTemplate>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty ItemTemplateProperty =
			BindableProperty<DataTemplate>.CreateCompatible(nameof(ItemTemplate), typeof(Shell), null, BindingMode.OneTime);

		/// <summary>
		/// Gets the <see cref = "DataTemplate" /> applied to each <see cref = "FlyoutItem" /> object managed by Shell.
		/// </summary>
		/// <param name="obj">The object that sets the <see cref = "DataTemplate" /> applied to Item objects.</param>
		/// <returns>The <see cref = "DataTemplate" /> applied to Item objects.</returns>
		public static DataTemplate GetItemTemplate(BindableObject obj) => obj.GetValue((BindableProperty<DataTemplate>)ItemTemplateProperty);

		/// <summary>
		/// Sets the <see cref = "DataTemplate" /> applied to each <see cref = "FlyoutItem" /> object managed by Shell.
		/// </summary>
		/// <param name="obj">The object that sets the <see cref = "DataTemplate" /> applied to Item objects.</param>
		/// <param name="itemTemplate">The <see cref = "DataTemplate" /> applied to Item objects.</param>
		public static void SetItemTemplate(BindableObject obj, DataTemplate itemTemplate) => obj.SetValue((BindableProperty<DataTemplate>)ItemTemplateProperty, itemTemplate);

		/// <summary>
		/// Gets the <see cref="BackButtonBehavior"/> for the specified <paramref name="obj"/>.
		/// </summary>
		/// <param name="obj">The object from which to get the back button behavior.</param>
		/// <returns>The back button behavior for the object.</returns>
		public static BackButtonBehavior GetBackButtonBehavior(BindableObject obj) => obj.GetValue((BindableProperty<BackButtonBehavior>)BackButtonBehaviorProperty);

		/// <summary>
		/// Gets the BackButtonBehavior for the given page, with fallback to Shell if not set on the page.
		/// </summary>
		internal static BackButtonBehavior GetEffectiveBackButtonBehavior(BindableObject page)
		{
			if (page == null)
				return null;

			// First check if the page has its own BackButtonBehavior
			var behavior = GetBackButtonBehavior(page);
			if (behavior != null)
				return behavior;

			// Fallback: check if the Shell itself has a BackButtonBehavior
			if (page is Element element)
			{
				var shell = element.FindParentOfType<Shell>();
				if (shell != null)
				{
					behavior = GetBackButtonBehavior(shell);
					if (behavior != null)
						return behavior;
				}
			}

			return null;
		}

		/// <summary>
		/// Sets the back button behavior when the given <paramref name="obj"/> is presented.
		/// </summary>
		/// <remarks>
		/// If the <paramref name="obj"/> is not a page, this property won't do anything.
		/// </remarks>
		/// <param name="obj">The page that dictates the Shell's back button behavior when active.</param>
		/// <param name="behavior">The back button behavior.</param>
		public static void SetBackButtonBehavior(BindableObject obj, BackButtonBehavior behavior) => obj.SetValue((BindableProperty<BackButtonBehavior>)BackButtonBehaviorProperty, behavior);

		/// <summary>
		/// Gets the navigation animation that occurs when a page is navigated to with the <see cref = "GoToAsync(ShellNavigationState, bool)" /> method.
		/// </summary>
		/// <param name="obj">The object that modifies the tabs visibility.</param>
		/// <returns>The navigation animation that occurs when a page is navigated to.</returns>
		public static PresentationMode GetPresentationMode(BindableObject obj) => obj.GetValue((BindableProperty<PresentationMode>)PresentationModeProperty);

		/// <summary>
		/// Sets the navigation animation that plays when a <see cref="Page"/> is navigated to with the <see cref = "GoToAsync(ShellNavigationState, bool)" /> method.
		/// </summary>
		/// <param name="obj">The object that modifies the tabs visibility.</param>
		/// <param name="presentationMode">Defines the navigation animation that occurs when a page is navigated.</param>
		public static void SetPresentationMode(BindableObject obj, PresentationMode presentationMode) => obj.SetValue((BindableProperty<PresentationMode>)PresentationModeProperty, presentationMode);

		/// <summary>
		/// Gets the behavior used to open the flyout when the given <paramref name="obj"/> is presented.
		/// </summary>
		/// <param name="obj">The object that modifies the Shell behavior used to open the flyout.</param>
		/// <returns>The behavior used to open the flyout.</returns>
		public static FlyoutBehavior GetFlyoutBehavior(BindableObject obj) => obj.GetValue((BindableProperty<FlyoutBehavior>)FlyoutBehaviorProperty);

		/// <summary>
		/// Sets the behavior used to open the flyout when the given <paramref name="obj"/> is presented.
		/// </summary>
		/// <remarks>
		/// The flyout can be accessed through the hamburger icon or by swiping from the side of the screen.
		/// However, this behavior can be changed by setting the <see cref = "FlyoutBehavior" /> attached property.
		/// </remarks>
		/// <param name="obj">The object that modifies the Shell behavior used to open the flyout.</param>
		/// <param name="value">The behavior used to open the flyout.</param>
		public static void SetFlyoutBehavior(BindableObject obj, FlyoutBehavior value) => obj.SetValue((BindableProperty<FlyoutBehavior>)FlyoutBehaviorProperty, value);

		/// <summary>
		/// Gets the width of the flyout.
		/// </summary>
		/// <param name="obj">The object that modifies the width of the flyout.</param>
		/// <returns>The width of the flyout.</returns>
		public static double GetFlyoutWidth(BindableObject obj) => obj.GetValue((BindableProperty<double>)FlyoutWidthProperty);

		/// <summary>
		/// Sets the width of the flyout when the given <paramref name="obj"/> is active.
		/// This enables scenarios such as expanding the flyout across the entire screen.
		/// </summary>
		/// <param name="obj">The object that modifies the width of the flyout.</param>
		/// <param name="value">Defines the width of the flyout.</param>
		public static void SetFlyoutWidth(BindableObject obj, double value) => obj.SetValue((BindableProperty<double>)FlyoutWidthProperty, value);

		/// <summary>
		/// Gets the height of the flyout when the given <paramref name="obj"/> is active.
		/// </summary>
		/// <param name="obj">The object that modifies the height of the flyout.</param>
		/// <returns>The height of the flyout.</returns>
		public static double GetFlyoutHeight(BindableObject obj) => obj.GetValue((BindableProperty<double>)FlyoutHeightProperty);

		/// <summary>
		/// Sets the height of the flyout.
		/// </summary>
		/// <remarks>
		/// The height of the flyout can be customized by setting the Shell.FlyoutHeight attached properties to double value.
		/// This enables scenarios such as reducing the height of the flyout so that it doesn't obscure the tab bar.
		/// </remarks>
		/// <param name="obj">The object that modifies the height of the flyout.</param>
		/// <param name="value">Defines the height of the flyout.</param>
		public static void SetFlyoutHeight(BindableObject obj, double value) => obj.SetValue((BindableProperty<double>)FlyoutHeightProperty, value);

		/// <summary>
		/// Gets a value indicating if the navigation bar is visible when when the given <paramref name="obj"/> is active. 
		/// </summary>
		/// <param name="obj">The object that that gets the navigation bar visibility.</param>
		/// <returns><see langword="true"/> if the navigation bar is visible; otherwise, <see langword="false"/>.</returns>
		public static bool GetNavBarIsVisible(BindableObject obj) => obj.GetValue((BindableProperty<bool>)NavBarIsVisibleProperty);

		/// <summary>
		/// Controls if the navigation bar is visible when the given <paramref name="obj"/> is presented. 
		/// By default the value of the property is <see langword="true"/>.
		/// </summary>
		/// <param name="obj">The object that modifies the navigation bar visibility.</param>
		/// <param name="value"><see langword="true"/> to set the navigation bar as visible; otherwise, <see langword="false"/>.</param>
		public static void SetNavBarIsVisible(BindableObject obj, bool value) => obj.SetValue((BindableProperty<bool>)NavBarIsVisibleProperty, value);

		/// <summary>
		/// Gets a value indicating whether the navigation bar visibility change is animated for the given <paramref name="obj"/>.
		/// </summary>
		/// <param name="obj">The object that retrieves the animation setting.</param>
		/// <returns><see langword="true"/> if the animation is enabled; otherwise, <see langword="false"/>.</returns>
		public static bool GetNavBarVisibilityAnimationEnabled(BindableObject obj) => obj.GetValue((BindableProperty<bool>)NavBarVisibilityAnimationEnabledProperty);

		/// <summary>
		/// Sets whether the navigation bar visibility change should be animated for the given <paramref name="obj"/>.
		/// By default, the value of the property is <see langword="true"/>.
		/// </summary>
		/// <param name="obj">The object that modifies the animation setting.</param>
		/// <param name="value"><see langword="true"/> to enable animation; otherwise, <see langword="false"/>.</param>
		public static void SetNavBarVisibilityAnimationEnabled(BindableObject obj, bool value) => obj.SetValue((BindableProperty<bool>)NavBarVisibilityAnimationEnabledProperty, value);


		/// <summary>
		/// Gets a value that represents if the navigation bar has a shadow when the given <paramref name="obj"/> is active.
		/// </summary>
		/// <param name="obj">The object that modifies if the navigation bar has a shadow.</param>
		/// <returns><see langword="true"/> if the navigation bar has a shadow when <paramref name="obj"/> is presented, otherwise, <see langword="false"/>.</returns>
		public static bool GetNavBarHasShadow(BindableObject obj) => obj.GetValue((BindableProperty<bool>)NavBarHasShadowProperty);

		/// <summary>
		/// Controls whether the navigation bar has a shadow when the given <paramref name="obj"/> is active. 
		/// By default the value of the property is <see langword="true"/> on Android, and <see langword="false"/> on other platforms.
		/// </summary>
		/// <param name="obj">The object that modifies if the navigation bar has a shadow.</param>
		/// <param name="value">Manages if the navigation bar has a shadow.</param>
		public static void SetNavBarHasShadow(BindableObject obj, bool value) => obj.SetValue((BindableProperty<bool>)NavBarHasShadowProperty, value);

		/// <summary>
		/// Gets the integrated search functionality.
		/// </summary>
		/// <param name="obj">The object that modifies the Shell search functionality.</param>
		/// <returns>The integrated search functionality.</returns>
		public static SearchHandler GetSearchHandler(BindableObject obj) => (SearchHandler)obj.GetValue((BindableProperty<ISearchHandlerController>)SearchHandlerProperty);

		/// <summary>
		/// Sets the handler responsible for implementing the integrated search functionality for when the given <paramref name="obj"/> is active.
		/// Enabling this property results in a search box being added at the top of the page.
		/// </summary>
		/// <param name="obj">The object that modifies the Shell search functionality.</param>
		/// <param name="handler">Defines the integrated search functionality.</param>
		public static void SetSearchHandler(BindableObject obj, SearchHandler handler) => obj.SetValue((BindableProperty<ISearchHandlerController>)SearchHandlerProperty, handler);

		/// <summary>
		/// Gets the tabs visibility when the given <paramref name="obj"/> is active.
		/// </summary>
		/// <param name="obj">The object that modifies the tabs visibility.</param>
		/// <returns><see langword="true"/> if the tab bar is visible; otherwise, <see langword="false"/>.</returns>
		public static bool GetTabBarIsVisible(BindableObject obj) => obj.GetValue((BindableProperty<bool>)TabBarIsVisibleProperty);

		/// <summary>
		/// Sets the tabs visibility when the given <paramref name="obj"/> is active.
		/// </summary>
		/// <remarks>
		/// The tab bar and tabs are visible in Shell applications by default. However, the tab bar can be hidden by setting the Shell.TabBarIsVisible attached property to false.
		/// While this property can be set on a subclassed Shell object, it's typically set on any ShellContent or ContentPage objects that want to make the tab bar invisible.
		/// </remarks>
		/// <param name="obj">The object that modifies the tabs visibility.</param>
		/// <param name="value"><see langword="true"/> to set the tab bar as visible; otherwise, <see langword="false"/>.</param>
		public static void SetTabBarIsVisible(BindableObject obj, bool value) => obj.SetValue((BindableProperty<bool>)TabBarIsVisibleProperty, value);

		/// <summary>
		/// Gets any <see cref = "View" /> to be displayed in the navigation bar when the given <paramref name="obj"/> is active.
		/// </summary>
		/// <param name="obj">The object to which the TitleView is set.</param>
		/// <returns>The View to be displayed in the navigation bar.</returns>
		public static View GetTitleView(BindableObject obj) => obj.GetValue((BindableProperty<View>)TitleViewProperty);

		/// <summary>
		/// Sets any <see cref = "View" /> to be displayed in the navigation bar when the given <paramref name="obj"/> is active.
		/// </summary>
		/// <param name="obj">The object to which the TitleView is set.</param>
		/// <param name="value">The View to be displayed in the navigation bar.</param>
		public static void SetTitleView(BindableObject obj, View value) => obj.SetValue((BindableProperty<View>)TitleViewProperty, value);

		// Determines whether the Shell's Title was set by the user (explicit code, style, or a binding)
		// as opposed to being mirrored from the current page by the renderer (FromHandler) or never set
		// at all (DefaultValue). This lets ShellToolbar mirror the page title into Shell.Title for
		// TitleView bindings without clobbering a title the user set intentionally.
		internal bool IsTitleSetByUser()
		{
			if (GetIsBound(TitleProperty))
				return true;

			var context = GetContext(TitleProperty);
			if (context is null)
				return false;

			var specificity = context.Values.GetSpecificity();
			return specificity != SetterSpecificity.DefaultValue && specificity != SetterSpecificity.FromHandler;
		}

		// Returns the Title only when it was set by the user. Used by the native window title
		// fallback so that a renderer-mirrored page title never leaks into the platform chrome.
		internal string GetUserSetTitle() => IsTitleSetByUser() ? Title : null;

		static void OnFlyoutBehaviorChanged(BindableObject bindable, FlyoutBehavior oldValue, FlyoutBehavior newValue)
		{
			var element = (Element)bindable;

			while (!Application.IsApplicationOrWindowOrNull(element))
			{
				if (element is Shell shell)
					shell.NotifyFlyoutBehaviorObservers();
				element = element.Parent;
			}
		}

		/// <summary>
		/// Defines the background color in the Shell chrome. 
		/// The color won't fill in behind the Shell content.
		/// </summary>
		[BindableProperty<Color>]
		public static readonly new BindableProperty BackgroundColorProperty =
			BindableProperty<Color>.CreateCompatible("BackgroundColor", typeof(Shell), null,
				propertyChanged: OnShellAppearanceValueChanged);

		/// <summary>
		/// Defines the color to shade text and icons that are disabled.
		/// </summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty DisabledColorProperty =
			BindableProperty<Color>.CreateCompatible("DisabledColor", typeof(Shell), null,
				propertyChanged: OnShellAppearanceValueChanged);

		/// <summary>
		/// Defines the color to shade text and icons.
		/// </summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty ForegroundColorProperty =
			BindableProperty<Color>.CreateCompatible("ForegroundColor", typeof(Shell), null,
				propertyChanged: OnShellAppearanceValueChanged);

		/// <summary>
		/// Defines the background color for the tab bar. If the property is unset, the <see cref = "BackgroundColorProperty" /> value is used.
		/// </summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TabBarBackgroundColorProperty =
			BindableProperty<Color>.CreateCompatible("TabBarBackgroundColor", typeof(Shell), null,
				propertyChanged: OnShellAppearanceValueChanged);

		/// <summary>
		/// Defines the disabled color for the tab bar. If the property is unset, the <see cref = "DisabledColorProperty" /> value is used.
		/// </summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TabBarDisabledColorProperty =
			BindableProperty<Color>.CreateCompatible("TabBarDisabledColor", typeof(Shell), null,
				propertyChanged: OnShellAppearanceValueChanged);

		/// <summary>Bindable property for attached property <c>TabBarForegroundColor</c>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TabBarForegroundColorProperty =
			BindableProperty<Color>.CreateCompatible("TabBarForegroundColor", typeof(Shell), null,
				propertyChanged: OnShellAppearanceValueChanged);

		/// <summary>
		/// Defines the title color for the tab bar. If the property is unset, the <see cref = "TitleColorProperty" /> value will be used.
		/// </summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TabBarTitleColorProperty =
			BindableProperty<Color>.CreateCompatible("TabBarTitleColor", typeof(Shell), null,
				propertyChanged: OnShellAppearanceValueChanged);

		/// <summary>
		/// Defines the unselected color for the tab bar. If the property is unset, the <see cref = "UnselectedColorProperty" /> value is used.
		/// </summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TabBarUnselectedColorProperty =
			BindableProperty<Color>.CreateCompatible("TabBarUnselectedColor", typeof(Shell), null,
				propertyChanged: OnShellAppearanceValueChanged);

		/// <summary>
		/// Defines the title color for the tab bar. If the property is unset, the <see cref = "TitleColorProperty" /> value will be used.
		/// </summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TitleColorProperty =
			BindableProperty<Color>.CreateCompatible("TitleColor", typeof(Shell), null,
				propertyChanged: OnShellAppearanceValueChanged);

		/// <summary>
		/// Defines the unselected color for the tab bar. If the property is unset, the <see cref = "UnselectedColorProperty" /> value is used.
		/// </summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty UnselectedColorProperty =
			BindableProperty<Color>.CreateCompatible("UnselectedColor", typeof(Shell), null,
				propertyChanged: OnShellAppearanceValueChanged);

		/// <summary>
		/// Defines the background brush for the Shell toolbar. Supports gradient brushes.
		/// </summary>
		[BindableProperty<Brush>]
		public static readonly new BindableProperty BackgroundProperty =
			BindableProperty<Brush>.CreateCompatible("Background", typeof(Shell), Brush.Default,
				propertyChanged: OnShellAppearanceValueChanged);

		/// <summary>
		/// The backdrop of the flyout, which is the appearance of the flyout overlay.
		/// </summary>
		[BindableProperty<Brush>]
		public static readonly BindableProperty FlyoutBackdropProperty =
			BindableProperty<Brush>.CreateCompatible(nameof(FlyoutBackdrop), typeof(Shell), Brush.Default,
				propertyChanged: OnShellAppearanceValueChanged);

		/// <summary>
		/// The width of the flyout.
		/// This enables scenarios such as expanding the flyout across the entire screen.
		/// </summary>
		[BindableProperty<double>]
		public static readonly BindableProperty FlyoutWidthProperty =
			BindableProperty<double>.CreateCompatible(nameof(FlyoutWidth), typeof(Shell), -1d,
				propertyChanged: (b, o, n) => OnShellAppearanceValueChanged(b, o, n));

		/// <summary>
		/// The height of the flyout.
		/// This enables scenarios such as reducing the height of the flyout so that it doesn't obscure the tab bar.
		/// </summary>
		[BindableProperty<double>]
		public static readonly BindableProperty FlyoutHeightProperty =
			BindableProperty<double>.CreateCompatible(nameof(FlyoutHeight), typeof(Shell), -1d,
				propertyChanged: (b, o, n) => OnShellAppearanceValueChanged(b, o, n));

		/// <summary>
		/// Gets the background color in the Shell chrome. 
		/// </summary>
		/// <param name="obj">The object to which the background color is set.</param>
		/// <returns>The background color from the Shell chrome.</returns>
		public static Color GetBackgroundColor(BindableObject obj) => obj.GetValue((BindableProperty<Color>)BackgroundColorProperty);

		/// <summary>
		/// Sets the background color in the Shell chrome. 
		/// The color won't fill in behind the Shell content.
		/// </summary>
		/// <param name="obj">The object to which the background color is set.</param>
		/// <param name="value">The background color for the Shell chrome.</param>
		public static void SetBackgroundColor(BindableObject obj, Color value) => obj.SetValue((BindableProperty<Color>)BackgroundColorProperty, value);

		/// <summary>
		/// Gets the color to shade text and icons that are disabled.
		/// </summary>
		/// <param name="obj">The object to which the disabled color is set.</param>
		/// <returns>The disabled color for the tab bar.</returns>
		public static Color GetDisabledColor(BindableObject obj) => obj.GetValue((BindableProperty<Color>)DisabledColorProperty);

		/// <summary>
		/// Sets the color to shade text and icons that are disabled.
		/// </summary>
		/// <param name="obj">The object to which the disabled color is set.</param>
		/// <param name="value">The disabled color for the tab bar.</param>
		public static void SetDisabledColor(BindableObject obj, Color value) => obj.SetValue((BindableProperty<Color>)DisabledColorProperty, value);

		/// <summary>
		/// Gets the foreground color for the tab bar. 
		/// </summary>
		/// <param name="obj">The object to which the foreground color is set.</param>
		/// <returns>The foreground color for the tab bar.</returns>
		public static Color GetForegroundColor(BindableObject obj) => obj.GetValue((BindableProperty<Color>)ForegroundColorProperty);

		/// <summary>
		/// Defines the foreground color for the tab bar. 
		/// If the property is unset, the <see cref = "ForegroundColorProperty" /> value is used.
		/// </summary>
		/// <param name="obj">The object to which the foreground color is set.</param>
		/// <param name="value">The foreground color for the tab bar.</param>
		public static void SetForegroundColor(BindableObject obj, Color value) => obj.SetValue((BindableProperty<Color>)ForegroundColorProperty, value);

		/// <summary>
		/// Gets the background color for the tab bar.
		/// </summary>
		/// <param name="obj">The object to which the color is set.</param>
		/// <returns>The background color for the tab bar.</returns>
		public static Color GetTabBarBackgroundColor(BindableObject obj) => obj.GetValue((BindableProperty<Color>)TabBarBackgroundColorProperty);

		/// <summary>
		/// Sets the background color for the tab bar. 
		/// If the property is unset, the BackgroundColor property value is used.
		/// </summary>
		/// <param name="obj">The object to which the color is set.</param>
		/// <param name="value">The background color for the tab bar.</param>
		public static void SetTabBarBackgroundColor(BindableObject obj, Color value) => obj.SetValue((BindableProperty<Color>)TabBarBackgroundColorProperty, value);

		/// <summary>
		/// Gets the color of the tab bar when it's disabled. 
		/// </summary>
		/// <param name="obj">The object to which the color is set.</param>
		/// <returns>The disabled color for the tab bar.</returns>
		public static Color GetTabBarDisabledColor(BindableObject obj) => obj.GetValue((BindableProperty<Color>)TabBarDisabledColorProperty);

		/// <summary>
		/// Sets the disabled color for the tab bar. 
		/// If the property is unset, the <see cref = "DisabledColorProperty" /> value is used.
		/// </summary>
		/// <param name="obj">The object to which the color is set.</param>
		/// <param name="value">The color to set for the tab bar is disabled.</param>
		public static void SetTabBarDisabledColor(BindableObject obj, Color value) => obj.SetValue((BindableProperty<Color>)TabBarDisabledColorProperty, value);

		/// <summary>
		/// Gets the foreground color for the tab bar. 
		/// </summary>
		/// <param name="obj">The object to which the color is set.</param>
		/// <returns>The foreground color for the tab bar.</returns>
		public static Color GetTabBarForegroundColor(BindableObject obj) => obj.GetValue((BindableProperty<Color>)TabBarForegroundColorProperty);

		/// <summary>
		/// Sets the foreground color for the tab bar. 
		/// If the property is unset, the ForegroundColor property value is used.
		/// </summary>
		/// <param name="obj">The object to which the color is set.</param>
		/// <param name="value">The foreground color for the tab bar.</param>
		public static void SetTabBarForegroundColor(BindableObject obj, Color value) => obj.SetValue((BindableProperty<Color>)TabBarForegroundColorProperty, value);

		/// <summary>
		/// Gets the title color for the tab bar. 
		/// </summary>
		/// <param name="obj">The object to which the color is set.</param>
		/// <returns>The title color for the tab bar.</returns>
		public static Color GetTabBarTitleColor(BindableObject obj) => obj.GetValue((BindableProperty<Color>)TabBarTitleColorProperty);

		/// <summary>
		/// Sets the title color for the tab bar. 
		/// If the property is unset, the <see cref="TitleColorProperty" /> value will be used.
		/// </summary>
		/// <param name="obj">The object to which the color is set.</param>
		/// <param name="value">The title color for the tab bar.</param>
		public static void SetTabBarTitleColor(BindableObject obj, Color value) => obj.SetValue((BindableProperty<Color>)TabBarTitleColorProperty, value);

		/// <summary>
		/// Gets the unselected color for the tab bar. 
		/// If the property is unset, the UnselectedColor property value is used.
		/// </summary>
		/// <param name="obj">The object to which the color is set.</param>
		public static Color GetTabBarUnselectedColor(BindableObject obj) => obj.GetValue((BindableProperty<Color>)TabBarUnselectedColorProperty);

		/// <summary>
		/// Sets the unselected color for the tab bar. 
		/// If the property is unset, the UnselectedColor property value is used.
		/// </summary>
		/// <param name="obj">The object to which the color is set.</param>
		/// <param name="value">The unselected color for the tab bar.</param>
		public static void SetTabBarUnselectedColor(BindableObject obj, Color value) => obj.SetValue((BindableProperty<Color>)TabBarUnselectedColorProperty, value);

		/// <summary>
		/// Gets the color used for the title of the current page.
		/// </summary>
		/// <param name="obj">The object to which the color is set.</param>
		/// <returns>The unselected color for the tab bar.</returns>
		public static Color GetTitleColor(BindableObject obj) => obj.GetValue((BindableProperty<Color>)TitleColorProperty);

		/// <summary>
		/// Sets the color used for the title of the current page.
		/// </summary>
		/// <param name="obj">The object to which the color is set.</param>
		/// <param name="value">The color used for the title of the current page.</param>
		public static void SetTitleColor(BindableObject obj, Color value) => obj.SetValue((BindableProperty<Color>)TitleColorProperty, value);

		/// <summary>
		/// Gets the color for unselected text and icons in the Shell chrome.
		/// </summary>
		/// <param name="obj">The object to which the color is set.</param>
		/// <returns>The color for unselected text and icons in the Shell chrome.</returns>
		public static Color GetUnselectedColor(BindableObject obj) => obj.GetValue((BindableProperty<Color>)UnselectedColorProperty);

		/// <summary>
		/// Sets the color for unselected text and icons in the Shell chrome.
		/// </summary>
		/// <param name="obj">The object to which the color is set.</param>
		/// <param name="value">The color for unselected text and icons in the Shell chrome.</param>
		public static void SetUnselectedColor(BindableObject obj, Color value) => obj.SetValue((BindableProperty<Color>)UnselectedColorProperty, value);

		/// <summary>
		/// Gets the backdrop of the flyout, which is the appearance of the flyout overlay.
		/// </summary>
		/// <param name="obj">The object to which the backdrop brush is set.</param>
		/// <returns>The brush for the backdrop of the flyout, which is the appearance of the flyout overlay.</returns>
		public static Brush GetFlyoutBackdrop(BindableObject obj) => obj.GetValue((BindableProperty<Brush>)FlyoutBackdropProperty);

		/// <summary>
		/// Sets the backdrop of the flyout, which is the appearance of the flyout overlay.
		/// </summary>
		/// <param name="obj">The object that sets the backdrop brush.</param>
		/// <param name="value">The brushed used in the backdrop of the flyout.</param>
		public static void SetFlyoutBackdrop(BindableObject obj, Brush value) => obj.SetValue((BindableProperty<Brush>)FlyoutBackdropProperty, value);

		/// <summary>
		/// Gets the background brush for the Shell toolbar.
		/// </summary>
		/// <param name="obj">The object from which to get the background brush.</param>
		/// <returns>The background brush for the Shell toolbar.</returns>
		public static Brush GetBackground(BindableObject obj) => obj.GetValue((BindableProperty<Brush>)BackgroundProperty);

		/// <summary>
		/// Sets the background brush for the Shell toolbar.
		/// </summary>
		/// <param name="obj">The object on which to set the background brush.</param>
		/// <param name="value">The brush to use as the Shell toolbar background.</param>
		public static void SetBackground(BindableObject obj, Brush value) => obj.SetValue((BindableProperty<Brush>)BackgroundProperty, value);

		static void OnShellAppearanceValueChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var item = (Element)bindable;
			var source = item;

			while (!Application.IsApplicationOrWindowOrNull(item))
			{
				if (item is IShellController shell)
				{
					shell.AppearanceChanged(source, true);
					return;
				}
				item = item.Parent;
			}
		}

		static readonly BindablePropertyKey CurrentStatePropertyKey =
			BindableProperty<ShellNavigationState>.CreateReadOnlyCompatible(nameof(CurrentState), typeof(Shell), null);

		static readonly BindablePropertyKey ItemsPropertyKey = BindableProperty<ShellItemCollection>.CreateReadOnlyCompatible(nameof(Items), typeof(Shell), null,
				defaultValueCreator: bo => new ShellItemCollection { Inner = new ElementCollection<ShellItem>(((Shell)bo).InternalChildren) });

		List<AppearanceObserverRegistration> _appearanceObservers = new List<AppearanceObserverRegistration>();
		int _appearanceObserversVersion;
		List<IFlyoutBehaviorObserver> _flyoutBehaviorObservers = new List<IFlyoutBehaviorObserver>();

		sealed class AppearanceObserverRegistration
		{
			public readonly IAppearanceObserver Observer;
			public readonly Element Pivot;
			public List<WeakBrushChangedProxy> BrushProxies;
			// Keep the callback alive while its brush proxies hold only weak references to it.
			public EventHandler BrushChanged;

			public AppearanceObserverRegistration(IAppearanceObserver observer, Element pivot)
			{
				Observer = observer;
				Pivot = pivot;
			}
		}


#nullable enable
		/// <summary>
		/// Resolves the application-defined flyout <see cref="DataTemplate"/> for a flyout item.
		/// </summary>
		/// <param name="shell">
		/// The <see cref="Shell"/> that owns <paramref name="flyoutItem"/>. When <see langword="null"/>, the owning Shell is
		/// resolved from <paramref name="flyoutItem"/>; if it cannot be resolved, only templates set on the item itself are considered.
		/// </param>
		/// <param name="flyoutItem">A flyout item produced by <see cref="IShellController.GenerateFlyoutGrouping"/>.</param>
		/// <returns>
		/// The application-defined <see cref="DataTemplate"/> for <paramref name="flyoutItem"/>, or <see langword="null"/> when the
		/// application has not supplied one and the caller should use its own platform-native default flyout item presentation.
		/// </returns>
		/// <exception cref="ArgumentNullException"><paramref name="flyoutItem"/> is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>
		/// This is the supported entry point for custom Shell backends. It applies the same precedence the built-in backends use:
		/// a template set on the item wins over a template set on the Shell, <see cref="MenuItemTemplateProperty"/> is used for menu
		/// items and <see cref="ItemTemplateProperty"/> for everything else, and the pair of objects that backs a menu item is
		/// resolved internally so a template set on either one is found.
		/// </para>
		/// <para>
		/// The returned value may be a <see cref="DataTemplateSelector"/>. Call
		/// <see cref="Internals.DataTemplateExtensions.SelectDataTemplate(DataTemplate, object, BindableObject)"/> before creating
		/// content. Bind the created content to <paramref name="flyoutItem"/>, which is what the built-in Android, iOS, and Windows
		/// backends do.
		/// </para>
		/// </remarks>
		/// <example>
		/// <code><![CDATA[
		/// View CreateFlyoutItemView(Shell shell, BindableObject flyoutItem)
		/// {
		///     var template = Shell.ResolveFlyoutItemTemplate(shell, flyoutItem);
		///
		///     if (template is null)
		///         return CreatePlatformDefaultFlyoutItemView(flyoutItem);
		///
		///     var view = (View)template.SelectDataTemplate(flyoutItem, shell).CreateContent();
		///     view.BindingContext = flyoutItem;
		///     return view;
		/// }
		/// ]]></code>
		/// </example>
		public static DataTemplate? ResolveFlyoutItemTemplate(Shell? shell, BindableObject flyoutItem)
		{
			if (flyoutItem is null)
				throw new ArgumentNullException(nameof(flyoutItem));

			shell ??= (flyoutItem as Element)?.FindParentOfType<Shell>();

			BindableProperty bp = flyoutItem is IMenuItemController ? MenuItemTemplateProperty : ItemTemplateProperty;

			// An explicitly set template wins even when its value is null, which lets an application opt a single item
			// out of a Shell level template. A null value is reported as "no template" so callers fall back safely.
			BindableObject templateSource = GetBindableObjectWithFlyoutItemTemplate(flyoutItem);

			if (templateSource.IsSet(bp))
				return templateSource.GetValue(bp) as DataTemplate;

			if (shell is not null && shell.IsSet(bp))
				return shell.GetValue(bp) as DataTemplate;

			return null;
		}

		/// <summary>
		/// Gets the object that carries the flyout template for <paramref name="bo"/>.
		/// </summary>
		/// <remarks>
		/// A menu item in the flyout is backed by a pair of objects: the public <see cref="MenuItem"/> and the internal
		/// <c>MenuShellItem</c> wrapper (or the item's parent for <c>ShellContent.MenuItems</c>). The template may be set on
		/// either one, so this resolves whichever object actually holds it.
		/// </remarks>
		internal static BindableObject GetBindableObjectWithFlyoutItemTemplate(BindableObject bo)
		{
			if (bo is IMenuItemController)
			{
				if (bo is MenuItem mi && mi.Parent != null && mi.Parent.IsSet(MenuItemTemplateProperty))
					return mi.Parent;
				else if (bo is MenuShellItem msi && msi.MenuItem != null && msi.MenuItem.IsSet(MenuItemTemplateProperty))
					return msi.MenuItem;
			}

			return bo;
		}
#nullable disable

		DataTemplate IShellController.GetFlyoutItemDataTemplate(BindableObject bo)
			=> ResolveFlyoutItemTemplate(this, bo) ?? BaseShellItem.CreateDefaultFlyoutItemCell(bo);

		event EventHandler IShellController.StructureChanged
		{
			add { _structureChanged += value; }
			remove { _structureChanged -= value; }
		}

		event EventHandler _structureChanged;

		event EventHandler IShellController.FlyoutItemsChanged
		{
			add { _flyoutManager.FlyoutItemsChanged += value; }
			remove { _flyoutManager.FlyoutItemsChanged -= value; }
		}

		View IShellController.FlyoutHeader => FlyoutHeaderView;
		View IShellController.FlyoutFooter => FlyoutFooterView;
		View IShellController.FlyoutContent => FlyoutContentView;

		IShellController ShellController => this;

		void IShellController.AddAppearanceObserver(IAppearanceObserver observer, Element pivot)
		{
			var registration = new AppearanceObserverRegistration(observer, pivot);
			_appearanceObservers.Add(registration);
			_appearanceObserversVersion++;
			UpdateAppearanceObserver(registration);
		}

		void UpdateAppearanceObserver(AppearanceObserverRegistration registration, Brush changedBrush = null)
		{
			var appearance = GetAppearanceForPivot(registration.Pivot);
			if (changedBrush is not null && appearance?.UsesBackgroundForTabBar == true)
				appearance.TabBarBackgroundBrushChanged = ReferenceEquals(appearance.Background, changedBrush);
			UpdateAppearanceObserverBrush(registration, appearance);
			UpdateToolbarAppearanceFeatures(registration.Pivot, appearance);
			registration.Observer.OnAppearanceChanged(appearance);
		}

		void UpdateAppearanceObserverBrush(AppearanceObserverRegistration registration, ShellAppearance appearance)
		{
			var brushes = appearance?.BackgroundBrushes;
			var proxies = registration.BrushProxies;
			bool sameBrushes = (proxies?.Count ?? 0) == (brushes?.Count ?? 0);
			for (int i = 0; sameBrushes && i < (proxies?.Count ?? 0); i++)
			{
				sameBrushes = proxies[i].TryGetSource(out var currentBrush) &&
					ReferenceEquals(currentBrush, brushes[i]);
			}

			if (sameBrushes)
				return;

			RemoveAppearanceObserverBrush(registration);

			if (brushes is { Count: > 0 })
			{
				registration.BrushChanged = (sender, _) => UpdateAppearanceObserver(registration, sender as Brush);
				proxies = new List<WeakBrushChangedProxy>(brushes.Count);
				for (int i = 0; i < brushes.Count; i++)
				{
					var proxy = new WeakBrushChangedProxy();
					proxy.Subscribe(brushes[i], registration.BrushChanged);
					proxies.Add(proxy);
				}
				registration.BrushProxies = proxies;
			}
		}

		static void RemoveAppearanceObserverBrush(AppearanceObserverRegistration registration)
		{
			if (registration.BrushProxies is { } proxies)
			{
				for (int i = 0; i < proxies.Count; i++)
					proxies[i].Unsubscribe();
				registration.BrushProxies = null;
				registration.BrushChanged = null;
			}
		}

		void IShellController.AddFlyoutBehaviorObserver(IFlyoutBehaviorObserver observer)
		{
			_flyoutBehaviorObservers.Add(observer);

			// We need to wait until the visible page has been created before we try to calculate
			// the flyout behavior
			if (GetVisiblePage() != null)
				observer.OnFlyoutBehaviorChanged(GetEffectiveFlyoutBehavior());
		}

		void UpdateToolbarAppearanceFeatures(Element pivot, ShellAppearance appearance)
		{
			// Android sets these inside its renderer
			// once we convert Android to be all handlers we can adjust
			if (pivot is ShellContent || pivot is ShellSection || pivot is ContentPage)
			{
				appearance = appearance ?? GetAppearanceForPivot(pivot);

				Toolbar.BarTextColor = appearance?.TitleColor ?? DefaultTitleColor;
				if (!Brush.IsNullOrEmpty(appearance?.Background))
				{
					Toolbar.BarBackground = appearance.Background;
				}
				else
				{
					Toolbar.BarBackground = appearance?.BackgroundColor ?? DefaultBackgroundColor;
				}
				Toolbar.IconColor = appearance?.ForegroundColor ?? DefaultForegroundColor;
			}
		}

#if ANDROID
		static Color DefaultBackgroundColor => ResolveThemeColor(
			RuntimeFeature.IsMaterial3Enabled ? Color.FromArgb("#FEF7FF") : Color.FromArgb("#2c3e50"),
			RuntimeFeature.IsMaterial3Enabled ? Color.FromArgb("#141218") : Color.FromArgb("#1B3147"));
		static Color DefaultForegroundColor => ResolveThemeColor(
			RuntimeFeature.IsMaterial3Enabled ? Color.FromArgb("#1D1B20") : Colors.Black,
			RuntimeFeature.IsMaterial3Enabled ? Color.FromArgb("#E6E0E9") : Colors.White);
		static Color DefaultTitleColor => ResolveThemeColor(
			RuntimeFeature.IsMaterial3Enabled ? Color.FromArgb("#1D1B20") : Colors.White,
			RuntimeFeature.IsMaterial3Enabled ? Color.FromArgb("#E6E0E9") : Colors.White);

		static bool IsDarkTheme => (Application.Current?.RequestedTheme == AppTheme.Dark);

		static Color ResolveThemeColor(Color light, Color dark)
		{
			if (IsDarkTheme)
			{
				return dark;
			}

			return light;
		}
#else
		static Color DefaultBackgroundColor => null;
		static readonly Color DefaultForegroundColor = null;
		static readonly Color DefaultTitleColor = null;
#endif


		void IShellController.AppearanceChanged(Element source, bool appearanceSet)
		{
			if (!appearanceSet)
			{
				// This bubbles up whenever there is an kind of structure/page change
				// So its also quite useful for checking the FlyoutBehavior conditions
				NotifyFlyoutBehaviorObservers();
			}

			UpdateToolbarAppearanceFeatures(source, null);

			// here we wish to notify every element whose "pivot line" contains the source
			// To do that we first need to find the leaf node in the line, and then walk up
			// to see if we find the source on the way up.

			// If this is not an appearanceSet event but just a structural change, then we only
			// need walk up from the source to look for the pivot as items below the change
			// can't be affected by it

			// An observer callback can add or remove observers (e.g. by disconnecting a handler),
			// so iterate by index and resynchronize when the list changes.
			for (int i = 0; i < _appearanceObservers.Count; i++)
			{
				var registration = _appearanceObservers[i];
				var pivot = registration.Pivot;

				Element target;
				Element leaf;
				if (appearanceSet)
				{
					leaf = WalkToPage(pivot);
					target = source;
				}
				else
				{
					leaf = source;
					target = pivot;
				}

				while (!Application.IsApplicationOrWindowOrNull(leaf))
				{
					if (leaf == target)
					{
						var version = _appearanceObserversVersion;
						UpdateAppearanceObserver(registration);
						if (version != _appearanceObserversVersion)
						{
							// Continue after this registration, or at the same slot if it was removed.
							int index = _appearanceObservers.IndexOf(registration);
							i = index >= 0 ? index : i - 1;
						}
						break;
					}

					leaf = leaf.Parent;
				}
			}
		}

		ShellNavigationState IShellController.GetNavigationState(ShellItem shellItem, ShellSection shellSection, ShellContent shellContent, bool includeStack)
			=> ShellNavigationManager.GetNavigationState(shellItem, shellSection, shellContent, includeStack ? shellSection.Stack.ToList() : null, includeStack ? shellSection.Navigation.ModalStack.ToList() : null);

		void OnFlyoutItemSelected(Element element, bool platformInitiated) =>
			OnFlyoutItemSelectedAsync(element, platformInitiated).FireAndForget(Handler);

		void IShellController.OnFlyoutItemSelected(Element element) =>
			OnFlyoutItemSelected(element, true);

		Task IShellController.OnFlyoutItemSelectedAsync(Element element) =>
			OnFlyoutItemSelectedAsync(element, true);

		Task OnFlyoutItemSelectedAsync(Element element, bool platformInitiated)
		{
			ShellItem shellItem = null;
			ShellSection shellSection = null;
			ShellContent shellContent = null;

			switch (element)
			{
				case MenuShellItem menuShellItem:
					((IMenuItemController)menuShellItem.MenuItem).Activate();
					break;
				case ShellItem i:
					shellItem = i;
					break;
				case ShellSection s:
					shellItem = s.Parent as ShellItem;
					shellSection = s;
					break;
				case ShellContent c:
					shellItem = c.Parent.Parent as ShellItem;
					shellSection = c.Parent as ShellSection;
					shellContent = c;
					break;
				case MenuItem m:
					((IMenuItemController)m).Activate();
					break;
			}

			if (shellItem == null || !shellItem.IsEnabled)
				return Task.CompletedTask;

			shellSection = shellSection ?? shellItem.CurrentItem;
			shellContent = shellContent ?? shellSection?.CurrentItem;

			if (platformInitiated && FlyoutIsPresented && GetEffectiveFlyoutBehavior() != FlyoutBehavior.Locked)
				SetValueFromRenderer(FlyoutIsPresentedProperty, BooleanBoxes.FalseBox);

			if (shellSection == null)
				shellItem.PropertyChanged += OnShellItemPropertyChanged;
			else if (shellContent == null)
				shellSection.PropertyChanged += OnShellItemPropertyChanged;
			else
			{
				if (this.CurrentItem == null)
				{
					var state = ShellNavigationManager.GetNavigationState(shellItem, shellSection, shellContent, shellSection.Navigation.NavigationStack, null);
					var requestBuilder = new RouteRequestBuilder(new List<string>()
					{
						shellItem.Route,
						shellSection.Route,
						shellContent.Route
					});

					var node = new ShellUriHandler.NodeLocation();
					node.SetNode(shellContent);
					requestBuilder.AddMatch(node);

					var navRequest =
						new ShellNavigationRequest(
							new RequestDefinition(requestBuilder, this),
							 ShellNavigationRequest.WhatToDoWithTheStack.ReplaceIt,
							 String.Empty,
							 String.Empty);

					var navParameters = new ShellNavigationParameters()
					{
						TargetState = state,
						Animated = false,
						EnableRelativeShellRoutes = false,
						DeferredArgs = null,
						Parameters = null
					};

					return _navigationManager
						.GoToAsync(navParameters, navRequest);

				}
				else
				{
					var navParameters = ShellNavigationManager.GetNavigationParameters(shellItem, shellSection, shellContent, shellSection.Navigation.NavigationStack, null);

					return _navigationManager
						.GoToAsync(navParameters);
				}
			}

			return Task.CompletedTask;
		}

		void OnShellItemPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == CurrentItemProperty.PropertyName)
			{
				(sender as BindableObject).PropertyChanged -= OnShellItemPropertyChanged;
				if (sender is ShellItem item)
					OnFlyoutItemSelected(item, false);
				else if (sender is ShellSection section)
					OnFlyoutItemSelected(section.Parent, false);
			}
		}

		bool IShellController.ProposeNavigation(ShellNavigationSource source, ShellItem shellItem, ShellSection shellSection, ShellContent shellContent, IReadOnlyList<Page> stack, bool canCancel)
		{
			return _navigationManager.ProposeNavigationOutsideGotoAsync(source, shellItem, shellSection, shellContent, stack, canCancel, true);
		}

		bool IShellController.RemoveAppearanceObserver(IAppearanceObserver observer)
		{
			for (int i = 0; i < _appearanceObservers.Count; i++)
			{
				if (_appearanceObservers[i].Observer == observer)
				{
					RemoveAppearanceObserverBrush(_appearanceObservers[i]);
					_appearanceObservers.RemoveAt(i);
					_appearanceObserversVersion++;
					return true;
				}
			}

			return false;
		}

		bool IShellController.RemoveFlyoutBehaviorObserver(IFlyoutBehaviorObserver observer)
			=> _flyoutBehaviorObservers.Remove(observer);

		void IShellController.UpdateCurrentState(ShellNavigationSource source)
		{
			var oldState = CurrentState;
			var shellItem = CurrentItem;
			var shellSection = shellItem?.CurrentItem;
			var shellContent = shellSection?.CurrentItem;
			var stack = shellSection?.Stack;
			var modalStack = shellSection?.Navigation?.ModalStack;
			var result = ShellNavigationManager.GetNavigationState(shellItem, shellSection, shellContent, stack, modalStack);

			if (result?.Location != oldState?.Location)
			{
				SetValueFromRenderer(CurrentStatePropertyKey, result);

				// Fire NavigatingFrom after state is updated so CurrentPage is the destination.
				if (_previousPage is not null && CurrentPage is { } destinationPage)
					SendNavigatingFrom(destinationPage, source);

				_navigationManager.HandleNavigated(new ShellNavigatedEventArgs(oldState, CurrentState, source));
			}
		}

		internal void SendNavigatingFrom(Page destinationPage, ShellNavigationSource source)
		{
			if (_previousPage is not { } previousPage)
				return;

			var navigationType = source switch
			{
				ShellNavigationSource.Pop => NavigationType.Pop,
				ShellNavigationSource.Push => NavigationType.Push,
				ShellNavigationSource.PopToRoot => NavigationType.PopToRoot,
				ShellNavigationSource.Insert => NavigationType.Insert,
				ShellNavigationSource.Remove => NavigationType.Remove,
				_ => NavigationType.Replace,
			};

			previousPage.SendNavigatingFrom(new NavigatingFromEventArgs(destinationPage, navigationType));
		}

		ReadOnlyCollection<ShellItem> IShellController.GetItems() => ((ShellItemCollection)Items).VisibleItemsReadOnly;

		event NotifyCollectionChangedEventHandler IShellController.ItemsCollectionChanged
		{
			add { ((ShellItemCollection)Items).VisibleItemsChanged += value; }
			remove { ((ShellItemCollection)Items).VisibleItemsChanged -= value; }
		}

		/// <summary>
		/// Gets the current <see cref="Shell"/> instance from the active application window.
		/// </summary>
		public static Shell Current
		{
			get
			{
				if (Application.Current is null || Application.Current.Windows.Count == 0)
					return null;

				if (Application.Current.Windows.Count == 1)
				{
					return Application.Current.Windows[0].Page as Shell;
				}

				// Check if shell is activated
				Shell currentShell = null;
				Shell returnIfThereIsJustOneShell = null;
				bool tooManyShells = false;
				foreach (var window in Application.Current.Windows)
				{
					if (window.Page is Shell shell)
					{
						if (returnIfThereIsJustOneShell is not null)
							tooManyShells = true;
						else
							returnIfThereIsJustOneShell = shell;

						if (window.IsActivated)
						{
							if (currentShell is not null)
							{
								currentShell = null;
								break;
							}

							currentShell = shell;
						}

					}
				}

				if (currentShell is not null)
				{
					return currentShell;
				}

				if (!tooManyShells && returnIfThereIsJustOneShell is not null)
				{
					return returnIfThereIsJustOneShell;
				}

				throw new InvalidOperationException($"Unable to determine the current Shell instance you want to use. Please access Shell via the Windows property on {Application.Current.GetType()}.");
			}
		}

		internal ShellNavigationManager NavigationManager => _navigationManager;

		/// <summary>Asynchronously navigates to the specified <paramref name="state"/>.</summary>
		/// <param name="state">The shell navigation state to navigate to.</param>
		/// <returns>A task that represents the asynchronous navigation operation.</returns>
		public Task GoToAsync(ShellNavigationState state)
		{
			return _navigationManager.GoToAsync(state, null, false);
		}

		/// <summary>Asynchronously navigates to the specified <paramref name="state"/> with animation control.</summary>
		/// <param name="state">The shell navigation state to navigate to.</param>
		/// <param name="animate">Whether to animate the navigation transition.</param>
		/// <returns>A task that represents the asynchronous navigation operation.</returns>
		public Task GoToAsync(ShellNavigationState state, bool animate)
		{
			return _navigationManager.GoToAsync(state, animate, false);
		}

		/// <summary>Asynchronously navigates to the specified state with optional parameters.</summary>
		/// <param name="state">The shell navigation state to navigate to.</param>
		/// <param name="parameters">Optional parameters to pass to the destination page.</param>
		/// <returns>A task that represents the asynchronous navigation operation.</returns>
		public Task GoToAsync(ShellNavigationState state, IDictionary<string, object> parameters)
		{
			return _navigationManager.GoToAsync(state, null, false, parameters: new ShellRouteParameters(parameters));
		}

		/// <summary>Asynchronously navigates to the specified state with animation control and optional parameters.</summary>
		/// <param name="state">The shell navigation state to navigate to.</param>
		/// <param name="animate">Whether to animate the navigation transition.</param>
		/// <param name="parameters">Optional parameters to pass to the destination page.</param>
		/// <returns>A task that represents the asynchronous navigation operation.</returns>
		public Task GoToAsync(ShellNavigationState state, bool animate, IDictionary<string, object> parameters)
		{
			return _navigationManager.GoToAsync(state, animate, false, parameters: new ShellRouteParameters(parameters));
		}

		/// <summary>
		/// This method navigates to a <see cref="ShellNavigationState" /> and returns a <see cref="Task" /> that will complete once the navigation animation.
		/// </summary>
		/// <param name="state">Defines the path for Shell to navigate to.</param>
		/// <param name="shellNavigationQueryParameters">Parameters to use for this specific navigation operation.</param>
		/// <returns></returns>
		public Task GoToAsync(ShellNavigationState state, ShellNavigationQueryParameters shellNavigationQueryParameters)
		{
			return _navigationManager.GoToAsync(state, null, false, parameters: new ShellRouteParameters(shellNavigationQueryParameters));
		}

		/// <summary>
		/// This method navigates to a <see cref="ShellNavigationState" /> and returns a <see cref="Task" />.
		/// </summary>
		/// <param name="state">Defines the path for Shell to navigate to.</param>
		/// <param name="animate">Indicates if your transition is animated</param>
		/// <param name="shellNavigationQueryParameters">Parameters to use for this specific navigation operation.</param>
		/// <returns></returns>
		public Task GoToAsync(ShellNavigationState state, bool animate, ShellNavigationQueryParameters shellNavigationQueryParameters)
		{
			return _navigationManager.GoToAsync(state, animate, false, parameters: new ShellRouteParameters(shellNavigationQueryParameters));
		}

		/// <summary>
		/// The currently selected ShellItem.
		/// </summary>
		[BindableProperty<ShellItem>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty CurrentItemProperty =
			BindableProperty<ShellItem>.CreateCompatible(nameof(CurrentItem), typeof(Shell), null, BindingMode.TwoWay,
				propertyChanging: OnCurrentItemChanging,
				propertyChanged: OnCurrentItemChanged);

		/// <summary>Bindable property for <see cref="CurrentState"/>.</summary>
		[BindableProperty<ShellNavigationState>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty CurrentStateProperty = CurrentStatePropertyKey.BindableProperty;

		/// <summary>
		/// Sets the flyout background image, of type ImageSource, to a file, embedded resource, URI, or stream.
		/// </summary>
		/// <remarks>
		/// The flyout background image appears beneath the flyout header and behind any flyout items, menu items, and the flyout footer. 
		/// </remarks>
		[BindableProperty<ImageSource>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty FlyoutBackgroundImageProperty =
			BindableProperty<ImageSource>.CreateCompatible(nameof(FlyoutBackgroundImage), typeof(Shell), default(ImageSource), BindingMode.OneTime);

		/// <summary>
		/// The aspect ratio of the background image.
		/// </summary>
		[BindableProperty<Aspect>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty FlyoutBackgroundImageAspectProperty =
			BindableProperty<Aspect>.CreateCompatible(nameof(FlyoutBackgroundImageAspect), typeof(Shell), default(Aspect), BindingMode.OneTime);

		/// <summary>
		/// The background color of the Shell Flyout.
		/// </summary>
		[BindableProperty<Color>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty FlyoutBackgroundColorProperty =
			BindableProperty<Color>.CreateCompatible(nameof(FlyoutBackgroundColor), typeof(Shell), null, BindingMode.OneTime);

		/// <summary>Bindable property for <see cref="FlyoutBackground"/>.</summary>
		[BindableProperty<Brush>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty FlyoutBackgroundProperty =
			BindableProperty<Brush>.CreateCompatible(nameof(FlyoutBackground), typeof(Shell), SolidColorBrush.Default, BindingMode.OneTime);

		/// <summary>Bindable property for <see cref="FlyoutHeaderBehavior"/>.</summary>
		[BindableProperty<FlyoutHeaderBehavior>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty FlyoutHeaderBehaviorProperty =
			BindableProperty<FlyoutHeaderBehavior>.CreateCompatible(nameof(FlyoutHeaderBehavior), typeof(Shell), FlyoutHeaderBehavior.Default, BindingMode.OneTime);

		/// <summary>
		/// The flyout header appearance.
		/// The flyout header is the content that optionally appears at the top of the flyout.
		/// </summary>
		[BindableProperty<object>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty FlyoutHeaderProperty =
			BindableProperty<object>.CreateCompatible(nameof(FlyoutHeader), typeof(Shell), null, BindingMode.OneTime,
				propertyChanging: OnFlyoutHeaderChanging);

		/// <summary>
		/// The flyout footer appearance.
		/// The flyout footer is the content that optionally appears at the bottom of the flyout.
		/// </summary>
		[BindableProperty<object>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty FlyoutFooterProperty =
			BindableProperty<object>.CreateCompatible(nameof(FlyoutFooter), typeof(Shell), null, BindingMode.OneTime,
				propertyChanging: OnFlyoutFooterChanging);

		/// <summary>
		/// The flyout header appearance can be defined by setting a <see cref = "DataTemplate" />.
		/// </summary>
		[BindableProperty<DataTemplate>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty FlyoutHeaderTemplateProperty =
			BindableProperty<DataTemplate>.CreateCompatible(nameof(FlyoutHeaderTemplate), typeof(Shell), null, BindingMode.OneTime,
				propertyChanging: OnFlyoutHeaderTemplateChanging);

		/// <summary>
		/// The flyout footer appearance can be defined by setting a <see cref = "DataTemplate" />.
		/// </summary>
		[BindableProperty<DataTemplate>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty FlyoutFooterTemplateProperty =
			BindableProperty<DataTemplate>.CreateCompatible(nameof(FlyoutFooterTemplate), typeof(Shell), null, BindingMode.OneTime,
				propertyChanging: OnFlyoutFooterTemplateChanging);

		/// <summary>
		/// The flyout can be programmatically opened and closed by setting the FlyoutIsPresented property to a boolean value that indicates whether the flyout is currently open.
		/// </summary>
		[BindableProperty<bool>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty FlyoutIsPresentedProperty =
			BindableProperty<bool>.CreateCompatible(nameof(FlyoutIsPresented), typeof(Shell), false, BindingMode.TwoWay);

		/// <summary>Bindable property for <see cref="Items"/>.</summary>
		[BindableProperty<ShellItemCollection>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty ItemsProperty = ItemsPropertyKey.BindableProperty;

		/// <summary>
		/// By default, Shell applications have a hamburger icon which, when pressed, opens the flyout.
		/// This icon can be changed by setting the FlyoutIcon property.
		/// </summary>
		[BindableProperty<ImageSource>]
		public static readonly BindableProperty FlyoutIconProperty =
			BindableProperty<ImageSource>.CreateCompatible(nameof(FlyoutIcon), typeof(Shell), null);

		/// <summary>
		/// Modifies the behavior of the flyout scroll.
		/// By default, a flyout can be scrolled vertically when the flyout items don't fit in the flyout. 
		/// </summary>
		[BindableProperty<ScrollMode>]
		public static readonly BindableProperty FlyoutVerticalScrollModeProperty =
			BindableProperty<ScrollMode>.CreateCompatible(nameof(FlyoutVerticalScrollMode), typeof(Shell), ScrollMode.Auto);

		View _flyoutHeaderView;
		View _flyoutFooterView;
		ShellNavigationManager _navigationManager;
		ShellFlyoutItemsManager _flyoutManager;
		Page _previousPage;
		NavigationType _navigationType;
		Page _pendingPreviousPage;
		NavigationType _pendingNavigationType;

		/// <summary>Initializes a new instance of the <see cref="Shell"/> class.</summary>
		// Preserve MenuShellItem's public properties for string-based bindings in flyout item templates.
		[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(MenuShellItem))]
		public Shell()
		{
			Toolbar = new ShellToolbar(this);

			_navigationManager = new ShellNavigationManager(this);
			_navigationManager.Navigated += (_, args) => SendNavigated(args);
			_navigationManager.Navigating += (_, args) => SendNavigating(args);

			_flyoutManager = new ShellFlyoutItemsManager(this, () => Handler?.UpdateValue(nameof(FlyoutItems)));
			Navigation = new NavigationImpl(this);
			Route = Routing.GenerateImplicitRoute("shell");
			Initialize();

			if (Application.Current is not null &&
				(DeviceInfo.Platform != DevicePlatform.Android || !RuntimeFeature.IsMaterial3Enabled))
			{
				// This is only the default, so it must not win over a Style setter like a regular binding would
				this.SetBinding(Shell.FlyoutBackgroundColorProperty,
					new AppThemeBinding
					{
						Light = Colors.White,
						Dark = Colors.Black,
						Mode = BindingMode.OneWay
					},
					new SetterSpecificity());
			}

			ShellController.ItemsCollectionChanged += (_, __) => Handler?.UpdateValue(nameof(Items));
		}

		private protected override void OnHandlerChangingCore(HandlerChangingEventArgs args)
		{
			base.OnHandlerChangingCore(args);

			if (Application.Current == null)
				return;

			if (args.NewHandler == null)
#pragma warning disable CS0618 // Type or member is obsolete
				Application.Current.RequestedThemeChanged -= OnRequestedThemeChanged;

			if (args.NewHandler != null && args.OldHandler == null)
				Application.Current.RequestedThemeChanged += OnRequestedThemeChanged;
#pragma warning restore CS0618 // Type or member is obsolete
		}

		private void OnRequestedThemeChanged(object sender, AppThemeChangedEventArgs e)
		{
			ShellController.AppearanceChanged(GetCurrentShellPage(), false);
		}

		void Initialize()
		{
			if (CurrentItem != null)
				SetCurrentItem()
					.FireAndForget(Handler);

			((ShellElementCollection)Items).VisibleItemsChangedInternal += async (s, e) =>
			{
				await SetCurrentItem();

				SendStructureChanged();
				SendFlyoutItemsChanged();
			};

			async Task SetCurrentItem()
			{
				// Items and routes can change while a navigation is pending, so wait for it to
				// finish before choosing an item. Otherwise the navigation below targets a stale route.
				while (true)
				{
					if (CurrentItem != null && ShellController.GetItems().Contains(CurrentItem))
						return;

					var pendingNavigation = CurrentItem?.CurrentItem?.PendingNavigationTask;
					if (pendingNavigation == null)
						break;

					await pendingNavigation;
				}

				var shellItems = ShellController.GetItems();
				ShellItem shellItem = null;

				// If shell item has been removed try to renavigate to current location
				// Just in case the item was replaced. This is mainly relevant for hot reload
				if (CurrentItem != null)
				{
					try
					{
						var location = CurrentState.Location;
						var navRequest = ShellUriHandler.GetNavigationRequest(this, ((ShellNavigationState)location).FullLocation, false, false);

						if (navRequest != null)
						{
							var item = navRequest.Request.Item;
							var section = navRequest.Request.Section;
							var Content = navRequest.Request.Content;

							if (IsValidRoute(item) && IsValidRoute(section) && IsValidRoute(Content))
							{
								await GoToAsync(location, false);
								return;
							}

							bool IsValidRoute(BaseShellItem baseShellItem)
							{
								if (baseShellItem == null)
									return true;

								if (!baseShellItem.IsVisible)
									return false;

								return baseShellItem.IsPartOfVisibleTree();
							}
						}
					}
					catch (Exception exc)
					{
						MauiLogger<Shell>.Log(LogLevel.Warning, exc, "If you're using hot reload add a route to everything in your shell file");
					}
				}

				if (shellItem == null)
				{
					foreach (var item in shellItems)
					{
						if (item is ShellItem && ValidDefaultShellItem(item))
						{
							shellItem = item;
							break;
						}
					}
				}

				if (shellItem != null)
					await OnFlyoutItemSelectedAsync(shellItem, false).ConfigureAwait(false);
			}
		}

		/// <summary>
		/// Modifies the behavior of the flyout scroll.
		/// </summary>
		public ScrollMode FlyoutVerticalScrollMode
		{
			get => GetValue((BindableProperty<ScrollMode>)FlyoutVerticalScrollModeProperty);
			set => SetValue((BindableProperty<ScrollMode>)FlyoutVerticalScrollModeProperty, value);
		}

		public event EventHandler<ShellNavigatedEventArgs> Navigated;
		public event EventHandler<ShellNavigatingEventArgs> Navigating;


		/// <summary>
		/// Gets or sets the icon that, when pressed, opens the flyout.
		/// </summary>
		public ImageSource FlyoutIcon
		{
			get => GetValue((BindableProperty<ImageSource>)FlyoutIconProperty);
			set => SetValue((BindableProperty<ImageSource>)FlyoutIconProperty, value);
		}

		/// <summary>
		/// The currently selected ShellItem.
		/// </summary>
		public ShellItem CurrentItem
		{
			get => GetValue((BindableProperty<ShellItem>)CurrentItemProperty);
			set => SetValue((BindableProperty<ShellItem>)CurrentItemProperty, value);
		}

		internal ShellContent CurrentContent => CurrentItem?.CurrentItem?.CurrentItem;
		internal ShellSection CurrentSection => CurrentItem?.CurrentItem;

		/// <summary>Gets the current navigation state of the Shell. This is a bindable property.</summary>
		public ShellNavigationState CurrentState => GetValue((BindableProperty<ShellNavigationState>)CurrentStateProperty);

		/// <summary>
		/// Gets or sets the flyout background image. Of type ImageSource, could be a file, embedded resource, URI, or stream.
		/// </summary>
		[System.ComponentModel.TypeConverter(typeof(ImageSourceConverter))]
		public ImageSource FlyoutBackgroundImage
		{
			get => GetValue((BindableProperty<ImageSource>)FlyoutBackgroundImageProperty);
			set => SetValue((BindableProperty<ImageSource>)FlyoutBackgroundImageProperty, value);
		}

		/// <summary>
		/// Gets or sets the aspect ratio of the background image.
		/// </summary>
		public Aspect FlyoutBackgroundImageAspect
		{
			get => GetValue((BindableProperty<Aspect>)FlyoutBackgroundImageAspectProperty);
			set => SetValue((BindableProperty<Aspect>)FlyoutBackgroundImageAspectProperty, value);
		}

		/// <summary>
		/// Gets or sets the background color of the flyout.
		/// </summary>
		public Color FlyoutBackgroundColor
		{
			get => GetValue((BindableProperty<Color>)FlyoutBackgroundColorProperty);
			set => SetValue((BindableProperty<Color>)FlyoutBackgroundColorProperty, value);
		}

		/// <summary>
		/// Gets or sets the background color of the Shell Flyout.
		/// </summary>
		public Brush FlyoutBackground
		{
			get => GetValue((BindableProperty<Brush>)FlyoutBackgroundProperty);
			set => SetValue((BindableProperty<Brush>)FlyoutBackgroundProperty, value);
		}

		/// <summary>
		/// Gets or sets the backdrop of the flyout, which is the appearance of the flyout overlay.
		/// </summary>
		public Brush FlyoutBackdrop
		{
			get => GetValue((BindableProperty<Brush>)FlyoutBackdropProperty);
			set => SetValue((BindableProperty<Brush>)FlyoutBackdropProperty, value);
		}

		/// <summary>
		/// Gets or sets the width of the flyout.
		/// </summary>
		public double FlyoutWidth
		{
			get => GetValue((BindableProperty<double>)FlyoutWidthProperty);
			set => SetValue((BindableProperty<double>)FlyoutWidthProperty, value);
		}

		/// <summary>
		/// Gets or sets the height of the flyout.
		/// </summary>
		public double FlyoutHeight
		{
			get => GetValue((BindableProperty<double>)FlyoutHeightProperty);
			set => SetValue((BindableProperty<double>)FlyoutHeightProperty, value);
		}

		/// <summary>
		/// Gets or sets the behavior to open the flyout.
		/// </summary>
		public FlyoutBehavior FlyoutBehavior
		{
			get => GetValue((BindableProperty<FlyoutBehavior>)FlyoutBehaviorProperty);
			set => SetValue((BindableProperty<FlyoutBehavior>)FlyoutBehaviorProperty, value);
		}

		/// <summary>
		/// Gets or sets the View that define the appearance of the flyout header.
		/// The flyout header is the content that optionally appears at the top of the flyout.
		/// </summary>
		public object FlyoutHeader
		{
			get => GetValue(FlyoutHeaderProperty);
			set => SetValue(FlyoutHeaderProperty, value);
		}

		/// <summary>
		/// Gets or sets the View that define the appearance of the flyout footer.
		/// The flyout footer is the content that optionally appears at the bottom of the flyout.
		/// </summary>
		public object FlyoutFooter
		{
			get => GetValue(FlyoutFooterProperty);
			set => SetValue(FlyoutFooterProperty, value);
		}

		/// <summary>
		/// Gets or sets the header behavior for the flyout.
		/// </summary>
		public FlyoutHeaderBehavior FlyoutHeaderBehavior
		{
			get => GetValue((BindableProperty<FlyoutHeaderBehavior>)FlyoutHeaderBehaviorProperty);
			set => SetValue((BindableProperty<FlyoutHeaderBehavior>)FlyoutHeaderBehaviorProperty, value);
		}

		/// <summary>
		/// Gets or sets the flyout header appearance using a <see cref = "DataTemplate" />.
		/// </summary>
		public DataTemplate FlyoutHeaderTemplate
		{
			get => GetValue((BindableProperty<DataTemplate>)FlyoutHeaderTemplateProperty);
			set => SetValue((BindableProperty<DataTemplate>)FlyoutHeaderTemplateProperty, value);
		}

		/// <summary>
		/// Gets or sets the flyout footer appearance using a <see cref = "DataTemplate" />.
		/// </summary>
		public DataTemplate FlyoutFooterTemplate
		{
			get => GetValue((BindableProperty<DataTemplate>)FlyoutFooterTemplateProperty);
			set => SetValue((BindableProperty<DataTemplate>)FlyoutFooterTemplateProperty, value);
		}


		/// <summary>
		/// Gets or sets the visible status of the flyout.
		/// </summary>
		public bool FlyoutIsPresented
		{
			get => GetValue((BindableProperty<bool>)FlyoutIsPresentedProperty);
			set => SetValue((BindableProperty<bool>)FlyoutIsPresentedProperty, value);
		}

		/// <summary>Gets the collection of <see cref="ShellItem"/> objects in the Shell. This is a bindable property.</summary>
		public IList<ShellItem> Items => (IList<ShellItem>)GetValue(ItemsProperty);

		/// <summary>
		/// Gets or sets <see cref = "DataTemplate" /> applied to each of the Items.
		/// </summary>
		public DataTemplate ItemTemplate
		{
			get => GetItemTemplate(this);
			set => SetItemTemplate(this, value);
		}

		/// <summary>
		/// Gets or sets the <see cref = "DataTemplate" /> applied to MenuItem objects in the MenuItems collection.
		/// </summary>
		public DataTemplate MenuItemTemplate
		{
			get => GetMenuItemTemplate(this);
			set => SetMenuItemTemplate(this, value);
		}

		internal string Route
		{
			get => Routing.GetRoute(this);
			set => Routing.SetRoute(this, value);
		}

		internal string RouteHost { get; set; } = "shell";

		internal string RouteScheme { get; set; } = "app";

		View FlyoutHeaderView
		{
			get => _flyoutHeaderView;
		}

		View FlyoutFooterView
		{
			get => _flyoutFooterView;
		}

		protected override void OnBindingContextChanged()
		{
			base.OnBindingContextChanged();

			if (FlyoutHeaderView != null)
				SetInheritedBindingContext(FlyoutHeaderView, BindingContext);

			if (FlyoutFooterView != null)
				SetInheritedBindingContext(FlyoutFooterView, BindingContext);

			if (FlyoutContentView != null)
				SetInheritedBindingContext(FlyoutContentView, BindingContext);
		}


		internal void SendFlyoutItemsChanged() => _flyoutManager.CheckIfFlyoutItemsChanged();

		public IEnumerable FlyoutItems => _flyoutManager.FlyoutItems;

		List<List<Element>> IShellController.GenerateFlyoutGrouping() =>
			_flyoutManager.GenerateFlyoutGrouping();

		internal void SendStructureChanged()
		{
			UpdateChecked(this);
			_structureChanged?.Invoke(this, EventArgs.Empty);
		}

		bool _backButtonPressedFromGesture;

#if WINDOWS
		[ThreadStatic]
		static (Shell Target, Shell Origin) s_backRequest;

		internal bool SendBackButtonPressedWithOrigin(Shell origin)
		{
			// Set the origin before virtual dispatch so direct reentrant calls get their own scope.
			var previous = s_backRequest;
			s_backRequest = (this, origin);
			try
			{
				return OnBackButtonPressed();
			}
			finally
			{
				s_backRequest = previous;
			}
		}
#endif

		internal bool SendBackButtonPressedFromGesture()
		{
			_backButtonPressedFromGesture = true;
			try
			{
				return SendBackButtonPressed();
			}
			finally
			{
				_backButtonPressedFromGesture = false;
			}
		}

		private protected override Func<bool> CreatePageOnBackButtonPressed() => base.OnBackButtonPressed;

		private protected override bool OnFrameworkBackButtonPressed()
		{
#if WINDOWS || !PLATFORM
#if WINDOWS
			var dispatchOrigin = s_backRequest.Target == this ? s_backRequest.Origin : null;
			var visiblePage = GetVisiblePage();
			var backButtonBehavior = visiblePage is Page currentPage && currentPage == GetCurrentShellPage()
				? ShellToolbar.GetWindowsBackButtonDispatchBehavior(this, currentPage, dispatchOrigin)
				: GetEffectiveBackButtonBehavior(visiblePage);
#else
			var backButtonBehavior = GetEffectiveBackButtonBehavior(GetVisiblePage());
#endif
			if (backButtonBehavior != null)
			{
				var command = backButtonBehavior.GetPropertyIfSet<ICommand>(BackButtonBehavior.CommandProperty, null);
				var commandParameter = backButtonBehavior.GetPropertyIfSet<object>(BackButtonBehavior.CommandParameterProperty, null);

				if (command != null)
				{
#if WINDOWS
					if (!backButtonBehavior.IsEnabled || !command.CanExecute(commandParameter))
						return true;
#endif
					command.Execute(commandParameter);
					return true;
				}
			}
#endif

			if (GetVisiblePage() is Page page &&
#if WINDOWS
				(page is Shell nestedShell
					? nestedShell.SendBackButtonPressedWithOrigin(dispatchOrigin ?? this)
					: page.SendBackButtonPressed()))
#else
				page.SendBackButtonPressed())
#endif
				return true;

			if (_backButtonPressedFromGesture)
			{
				return false;
			}

			var currentContent = CurrentItem?.CurrentItem;
			if (currentContent != null && currentContent.Stack.Count > 1)
			{
				NavigationPop();
				return true;
			}

			var args = new ShellNavigatingEventArgs(this.CurrentState, new ShellNavigationState(""), ShellNavigationSource.Pop, true);
			_navigationManager.HandleNavigating(args);
			return args.Cancelled;

			async void NavigationPop()
			{
				try
				{
					await currentContent.Navigation.PopAsync();
				}
				catch (Exception exc)
				{
					MauiLogger<Shell>.Log(LogLevel.Warning, exc, "Failed to Navigate Back");
				}
			}
		}

		bool ValidDefaultShellItem(Element child) => !(child is MenuShellItem);

		void SendNavigated(ShellNavigatedEventArgs args)
		{
			// Take the previous page before raising Navigated: a navigation started from a
			// Navigated handler replaces _previousPage before NavigatedFrom is sent below.
			var previousPage = _previousPage;
			_previousPage = null;

			Navigated?.Invoke(this, args);
			OnNavigated(args);

			previousPage?.PropertyChanged -= OnCurrentPagePropertyChanged;

			_navigationType = NavigationType.Replace;

			switch (args.Source)
			{
				case ShellNavigationSource.Pop:
					_navigationType = NavigationType.Pop;
					break;
				case ShellNavigationSource.ShellItemChanged:
					_navigationType = NavigationType.Replace;
					break;
				case ShellNavigationSource.ShellSectionChanged:
					_navigationType = NavigationType.Replace;
					break;
				case ShellNavigationSource.ShellContentChanged:
					_navigationType = NavigationType.Replace;
					break;
				case ShellNavigationSource.Push:
					_navigationType = NavigationType.Push;
					break;
				case ShellNavigationSource.PopToRoot:
					_navigationType = NavigationType.PopToRoot;
					break;
				case ShellNavigationSource.Insert:
					_navigationType = NavigationType.Insert;
					break;
			}

			previousPage?.SendNavigatedFrom(new NavigatedFromEventArgs(CurrentPage, _navigationType));
			PropagateSendNavigatedTo(previousPage);

			TrackCurrentPage(CurrentPage);

			CurrentItem?.Handler?.UpdateValue(Shell.TabBarIsVisibleProperty.PropertyName);
			(this.Window as Window)?.NotifyNavigationStateChanged();
		}

		void OnCurrentPageLoaded(object sender, EventArgs e)
		{
			if (sender is Page page)
			{
				page.Loaded -= OnCurrentPageLoaded;
				page.SendNavigatedTo(new NavigatedToEventArgs(_pendingPreviousPage, _pendingNavigationType));
				_pendingPreviousPage = null;
				_pendingNavigationType = default;
#if ANDROID
				// Restore flyout behavior observers after deferred NavigatedTo timing
				// Android requires this call to maintain flyout functionality
				CurrentContent?.EvaluateDisconnect();
#endif
			}
		}

		void PropagateSendNavigatedTo(Page previousPage)
		{
			if (CurrentPage is null)
			{
				return;
			}

			// Check if the Loaded event has actually been fired (not just IsLoaded which checks platform attachment).
			// On iOS 26.1+, IsLoaded (view attached) can be true before the Loaded event is dispatched.
			// On Windows, the Loaded event fires synchronously so IsLoadedFired is already true here.
			if (CurrentPage.IsLoadedFired)
			{
				CurrentPage.SendNavigatedTo(new NavigatedToEventArgs(previousPage, _navigationType));
			}
			else
			{
				// Keep it so OnCurrentPageLoaded receives the correct PreviousPage
				// in NavigatedToEventArgs when it fires asynchronously.
				_pendingPreviousPage = previousPage;
				_pendingNavigationType = _navigationType;
				CurrentPage.Loaded += OnCurrentPageLoaded;
			}
		}

		internal PropertyChangedEventHandler CurrentPagePropertyChanged;

		WeakReference<Page> _trackedCurrentPage;
		internal bool IsCurrentPageTrackingSuspended { get; private set; }

		void TrackCurrentPage(Page page)
		{
			if (_trackedCurrentPage is not null && _trackedCurrentPage.TryGetTarget(out var tracked))
				tracked.PropertyChanged -= OnCurrentPagePropertyChanged;
			if (IsCurrentPageTrackingSuspended)
				page = null;

			page?.PropertyChanged -= OnCurrentPagePropertyChanged;
			_trackedCurrentPage = page is null ? null : new WeakReference<Page>(page);
			page?.PropertyChanged += OnCurrentPagePropertyChanged;
		}

		internal void SetCurrentPageTracking(bool track)
		{
			IsCurrentPageTrackingSuspended = !track;
			TrackCurrentPage(track ? CurrentPage : null);

			if (Toolbar is ShellToolbar shellToolbar)
			{
				if (track)
					shellToolbar.ApplyChanges();
				else
					shellToolbar.ReleaseCurrentPage();
			}
		}

		void OnCurrentPagePropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			CurrentPagePropertyChanged?.Invoke(this, e);

			if (e.Is(Shell.TabBarIsVisibleProperty))
				CurrentItem?.Handler?.UpdateValue(Shell.TabBarIsVisibleProperty.PropertyName);
		}

		void SendNavigating(ShellNavigatingEventArgs args)
		{
			Navigating?.Invoke(this, args);
			OnNavigating(args);

			PrepareCurrentPageForNavigation(CurrentPage, !args.Cancelled);
		}

		void PrepareCurrentPageForNavigation(Page currentPage, bool capturePreviousPage)
		{
			if (currentPage is null)
				return;

			if (capturePreviousPage)
				_previousPage = currentPage;

			// Unsubscribe Loaded handler if navigating away before page loads to prevent memory leaks.
			if (!currentPage.IsLoadedFired)
			{
				currentPage.Loaded -= OnCurrentPageLoaded;
			}
		}

		protected virtual void OnNavigated(ShellNavigatedEventArgs args)
		{
		}

		protected virtual void OnNavigating(ShellNavigatingEventArgs args)
		{

		}

		static void OnCurrentItemChanged(BindableObject bindable, object oldValue, object newValue)
		{
			if (oldValue is ShellItem oldShellItem)
			{
				oldShellItem.SendDisappearing();

				foreach (var section in oldShellItem.Items)
				{
					foreach (var content in section.Items)
					{
						content.EvaluateDisconnect();
					}
				}
			}

			if (newValue == null)
				return;

			if (newValue is ShellItem newShellItem)
				newShellItem.SendAppearing();

			var shell = (Shell)bindable;
			UpdateChecked(shell);

			shell.ShellController.AppearanceChanged(shell, false);
			shell.ShellController.UpdateCurrentState(ShellNavigationSource.ShellItemChanged);

			// If the new ShellItem is a FlyoutItem or a ShellGroupItem, we need to update the QueryAttributes
			var existing = (ShellRouteParameters)shell.CurrentContent?.GetValue(ShellContent.QueryAttributesProperty);
			bool isRelevantShellItem = shell.CurrentItem is FlyoutItem || shell.CurrentItem is ShellGroupItem;
			bool isNewValueDifferent = oldValue is not null && newValue is not null && existing is null;

			if (isNewValueDifferent && isRelevantShellItem)
			{
				ShellContent currentShellContent = shell.CurrentItem.CurrentItem?.CurrentItem;
				currentShellContent?.SetValue((BindableProperty<ShellRouteParameters>)ShellContent.QueryAttributesProperty, new ShellRouteParameters());
			}
			shell.CurrentContent?.ApplyQueryAttributesFromSelection();

			if (shell.CurrentItem?.CurrentItem != null)
				shell.ShellController.AppearanceChanged(shell.CurrentItem.CurrentItem, false);
		}

		static void OnCurrentItemChanging(BindableObject bindable, object oldValue, object newValue)
		{
			var shell = (Shell)bindable;
			var shellItem = (ShellItem)newValue;

			if (!shell.Items.Contains(shellItem))
				shell.Items.Add(shellItem);

			var shellSection = shellItem.CurrentItem;
			if (shellSection?.CurrentItem is not { } shellContent)
			{
				if (!shell._navigationManager.AccumulateNavigatedEvents)
				{
					// A manual assignment can already have removed the renderer's CurrentItem value.
					var oldSection = (oldValue as ShellItem)?.CurrentItem as IShellSectionController;
					shell.PrepareCurrentPageForNavigation(oldSection?.PresentedPage, capturePreviousPage: true);
				}

				return;
			}

			var stack = shellSection.Stack;
			shell._navigationManager.ProposeNavigationOutsideGotoAsync(ShellNavigationSource.ShellItemChanged, shellItem, shellSection, shellContent, stack, false, true);
		}

		static void UpdateChecked(Element root, bool isChecked = true)
		{
			if (root is BaseShellItem baseItem)
			{
				if (!isChecked && !baseItem.IsChecked)
					return;
				baseItem.SetValueTyped<bool>(BaseShellItem.IsCheckedPropertyKey, isChecked);
			}

			if (root is Shell shell)
			{
				ShellItem currentItem = shell.CurrentItem;
				var items = shell.ShellController.GetItems();
				var count = items.Count;
				for (int i = 0; i < count; i++)
				{
					ShellItem item = items[i];
					UpdateChecked(item, isChecked && item == currentItem);
				}
			}
			else if (root is ShellItem shellItem)
			{
				var currentItem = shellItem.CurrentItem;
				var items = (shellItem as IShellItemController).GetItems();
				var count = items.Count;
				for (int i = 0; i < count; i++)
				{
					ShellSection item = items[i];
					UpdateChecked(item, isChecked && item == currentItem);
				}
			}
			else if (root is ShellSection shellSection)
			{
				var currentItem = shellSection.CurrentItem;
				var items = (shellSection as IShellSectionController).GetItems();
				var count = items.Count;
				for (int i = 0; i < count; i++)
				{
					ShellContent item = items[i];
					UpdateChecked(item, isChecked && item == currentItem);
				}
			}
		}

		static void OnFlyoutHeaderChanging(BindableObject bindable, object oldValue, object newValue)
		{
			var shell = (Shell)bindable;
			shell.OnFlyoutHeaderChanged(oldValue, newValue);
		}

		static void OnFlyoutFooterChanging(BindableObject bindable, object oldValue, object newValue)
		{
			var shell = (Shell)bindable;
			shell.OnFlyoutFooterChanged(oldValue, newValue);
		}

		static void OnFlyoutHeaderTemplateChanging(BindableObject bindable, object oldValue, object newValue)
		{
			var shell = (Shell)bindable;
			shell.OnFlyoutHeaderTemplateChanged((DataTemplate)oldValue, (DataTemplate)newValue);
		}

		static void OnFlyoutFooterTemplateChanging(BindableObject bindable, object oldValue, object newValue)
		{
			var shell = (Shell)bindable;
			shell.OnFlyoutFooterTemplateChanged((DataTemplate)oldValue, (DataTemplate)newValue);
		}

		static void OnTitleViewChanged(BindableObject bindable, object oldValue, object newValue) =>
			bindable.AddRemoveLogicalChildren(oldValue, newValue);

		internal FlyoutBehavior GetEffectiveFlyoutBehavior()
		{
			ShellItem rootItem = null;
			return GetEffectiveValue(Shell.FlyoutBehaviorProperty,
				() =>
				{
					if (this.IsSet(FlyoutBehaviorProperty))
						return FlyoutBehavior;

					if (rootItem is FlyoutItem)
						return FlyoutBehavior.Flyout;
					else if (rootItem is TabBar)
						return FlyoutBehavior.Disabled;
					// This means the user hasn't specified
					// a ShellItem so we don't want the flyout to show up
					// if there is only one ShellItem.
					//
					// This will happen if the user only specifies a
					// single ContentPage
					else if (rootItem != null && Routing.IsImplicit(rootItem))
					{
						if (Items.Count <= 1)
							return FlyoutBehavior.Disabled;
					}

					return FlyoutBehavior;
				},
				(o) => rootItem = rootItem ?? o as ShellItem);
		}

		internal T GetEffectiveValue<T>(BindableProperty property, T defaultValue, bool ignoreImplicit = false)
		{
			return GetEffectiveValue<T>(property, () => defaultValue, null, ignoreImplicit: ignoreImplicit);
		}

		internal T GetEffectiveValue<T>(
			BindableProperty property,
			Func<T> defaultValue,
			Action<Element> observer,
			Element element = null,
			bool ignoreImplicit = false)
		{
			element = element ?? (Element)GetCurrentShellPage() ?? CurrentContent;
			while (element != this && element != null)
			{
				observer?.Invoke(element);

				if (ignoreImplicit && Routing.IsImplicit(element))
				{
					// If this is an implicitly created route.
					// A route that the user doesn't have inside their Shell file.
					// Then we don't want to consider it as a value to use.
					// So we let the code just go to the next parent.
				}
				else if (element.IsSet(property))
					return (T)element.GetValue(property);

				element = element.Parent;
			}

			if (defaultValue == null)
				return default(T);

			return defaultValue();
		}

		internal ShellAppearance GetAppearanceForPivot(Element pivot)
		{
			// this algorithm is pretty simple
			// 1) Get the "CurrentPage" by walking down from the pivot
			//		Walking down goes Shell -> ShellItem -> ShellContent -> ShellContent.Stack.Last
			// 2) Walk up from the pivot to the root Shell. Stop walking as soon as you find a ShellAppearance and return
			// 3) If nothing found, return null

			pivot = WalkToPage(pivot);

			bool foundShellContent = false;
			bool anySet = false;
			ShellAppearance result = new ShellAppearance();
			// Now we walk up
			while (!Application.IsApplicationOrWindowOrNull(pivot))
			{
				if (pivot is ShellContent)
					foundShellContent = true;

				// One minor deviation here. Even though a pushed page is technically the child of
				// a ShellSection and not the ShellContent, we want the root ShellContent to 
				// be taken into account. Yes this could behave oddly if the developer switches
				// tabs while a page is pushed, however that is in the developers wheelhouse
				// and this will be the generally expected behavior.
				if (!foundShellContent && pivot is ShellSection shellSection && shellSection.CurrentItem != null)
				{
					if (result.Ingest(shellSection.CurrentItem))
						anySet = true;
				}

				if (result.Ingest(pivot))
					anySet = true;

				pivot = pivot.Parent;
			}

			if (anySet)
			{
				result.MakeComplete();
				return result;
			}
			return null;
		}

		internal void NotifyFlyoutBehaviorObservers()
		{
			if (CurrentItem == null || GetVisiblePage() == null)
				return;

			var behavior = (this as IFlyoutView).FlyoutBehavior;
			for (int i = 0; i < _flyoutBehaviorObservers.Count; i++)
				_flyoutBehaviorObservers[i].OnFlyoutBehaviorChanged(behavior);

			Handler?.UpdateValue(nameof(IFlyoutView.FlyoutBehavior));
		}

		void OnFlyoutHeaderChanged(object oldVal, object newVal)
		{
			ShellTemplatedViewManager.OnViewDataChanged(
				FlyoutHeaderTemplate,
				ref _flyoutHeaderView,
				newVal,
				(element) => RemoveLogicalChild(element),
				AddLogicalChild);
		}

		void OnFlyoutHeaderTemplateChanged(DataTemplate oldValue, DataTemplate newValue)
		{
			ShellTemplatedViewManager.OnViewTemplateChanged(
				newValue,
				ref _flyoutHeaderView,
				FlyoutHeader,
				(element) => RemoveLogicalChild(element),
				AddLogicalChild,
				this);
		}

		void OnFlyoutFooterChanged(object oldVal, object newVal)
		{
			ShellTemplatedViewManager.OnViewDataChanged(
				FlyoutFooterTemplate,
				ref _flyoutFooterView,
				newVal,
				(element) => RemoveLogicalChild(element),
				AddLogicalChild);
		}

		void OnFlyoutFooterTemplateChanged(DataTemplate oldValue, DataTemplate newValue)
		{
			ShellTemplatedViewManager.OnViewTemplateChanged(
				newValue,
				ref _flyoutFooterView,
				FlyoutFooter,
				(element) => RemoveLogicalChild(element),
				AddLogicalChild,
				this);
		}

		internal Element GetVisiblePage()
		{
			if (CurrentItem?.CurrentItem is IShellSectionController scc)
				return scc.PresentedPage;

			return null;
		}

		internal void SendPageAppearing(Page page)
		{
			if (Toolbar is ShellToolbar shellToolbar)
				shellToolbar.ApplyChanges();

			page.SendAppearing();
		}

		// This returns the current shell page that's visible
		// without including the modal stack
		internal Page GetCurrentShellPage()
		{
			var navStack = CurrentSection?.Navigation?.NavigationStack;
			Page currentPage = null;

			if (navStack != null)
			{
				currentPage = navStack[navStack.Count - 1] ??
					((IShellContentController)CurrentContent)?.Page;
			}

			return currentPage;
		}

		Element WalkToPage(Element element)
		{
			switch (element)
			{
				case Shell shell:
					element = shell.CurrentItem;
					break;
				case ShellItem shellItem:
					element = shellItem.CurrentItem;
					break;
				case ShellSection shellSection:
					// IShellSectionController.PresentedPage would return the top modal page when a modal
					// is open, but modal pages are parented to the Window, so walking up from one never
					// reaches the Shell. Use the top page of the section's own stack instead.
					var stack = shellSection.Stack;
					element = (stack.Count > 1 ? stack[stack.Count - 1] : ((IShellContentController)shellSection.CurrentItem)?.Page) ?? element;
					break;
			}

			return element;
		}

		void IPropertyPropagationController.PropagatePropertyChanged(string propertyName)
		{
			PropertyPropagationExtensions.PropagatePropertyChanged(propertyName, this, ((IVisualTreeElement)this).GetVisualChildren());
		}

		[Obsolete("Use ArrangeOverride instead")]
		protected override void LayoutChildren(double x, double y, double width, double height)
		{
			// Page by default tries to layout all logical children
			// we don't want this behavior with shell
		}

		IView IFlyoutView.Flyout => this.FlyoutContentView;
		IView IFlyoutView.Detail => null;

		bool IFlyoutView.IsPresented { get => FlyoutIsPresented; set => FlyoutIsPresented = value; }

		bool IFlyoutView.IsGestureEnabled => false;

		FlyoutBehavior IFlyoutView.FlyoutBehavior
		{
			get
			{
				return GetEffectiveFlyoutBehavior();
			}
		}

		protected override void OnPropertyChanged([CallerMemberName] string propertyName = null)
		{
			base.OnPropertyChanged(propertyName);
			if (propertyName == Shell.FlyoutIsPresentedProperty.PropertyName)
			{
				Handler?.UpdateValue(nameof(IFlyoutView.IsPresented));
				// Refresh Enabled on the predictive back callback; flyout state affects whether back is consumed here.
				(this.Window as Window)?.NotifyNavigationStateChanged();
			}
		}

		#region Shell Flyout Content


		/// <summary>
		/// Flyout items, which represent the flyout content.
		/// </summary>
		/// <remarks>
		/// Can optionally be replaced with custom content.
		/// </remarks>
		[BindableProperty<object>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty FlyoutContentProperty =
			BindableProperty<object>.CreateCompatible(nameof(FlyoutContent), typeof(Shell), null, BindingMode.OneTime, propertyChanging: OnFlyoutContentChanging);

		/// <summary>
		/// The flyout content can be defined by setting a <see cref = "DataTemplate" />.
		/// A flyout header can optionally be displayed above your flyout content, and a flyout footer can optionally be displayed below your flyout content.
		/// </summary>
		[BindableProperty<DataTemplate>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty FlyoutContentTemplateProperty =
			BindableProperty<DataTemplate>.CreateCompatible(nameof(FlyoutContentTemplate), typeof(Shell), null, BindingMode.OneTime, propertyChanging: OnFlyoutContentTemplateChanging);

		View _flyoutContentView;

		public object FlyoutContent
		{
			get => GetValue(FlyoutContentProperty);
			set => SetValue(FlyoutContentProperty, value);
		}

		public DataTemplate FlyoutContentTemplate
		{
			get => GetValue((BindableProperty<DataTemplate>)FlyoutContentTemplateProperty);
			set => SetValue((BindableProperty<DataTemplate>)FlyoutContentTemplateProperty, value);
		}

		View FlyoutContentView
		{
			get => _flyoutContentView;
		}

		void OnFlyoutContentChanged(object oldVal, object newVal)
		{
			ShellTemplatedViewManager.OnViewDataChanged(
				FlyoutContentTemplate,
				ref _flyoutContentView,
				newVal,
				(element) => RemoveLogicalChild(element),
				AddLogicalChild);
		}

		void OnFlyoutContentTemplateChanged(DataTemplate oldValue, DataTemplate newValue)
		{
			ShellTemplatedViewManager.OnViewTemplateChanged(
				newValue,
				ref _flyoutContentView,
				FlyoutContent,
				(element) => RemoveLogicalChild(element),
				AddLogicalChild,
				this);
		}

		static void OnFlyoutContentChanging(BindableObject bindable, object oldValue, object newValue)
		{
			var shell = (Shell)bindable;
			shell.OnFlyoutContentChanged(oldValue, newValue);
		}

		static void OnFlyoutContentTemplateChanging(BindableObject bindable, object oldValue, object newValue)
		{
			var shell = (Shell)bindable;
			shell.OnFlyoutContentTemplateChanged((DataTemplate)oldValue, (DataTemplate)newValue);
		}
		#endregion

		class NavigationImpl : NavigationProxy
		{
			readonly Shell _shell;

			NavigationProxy SectionProxy => _shell.CurrentItem?.CurrentItem?.NavigationProxy;

			public NavigationImpl(Shell shell) => _shell = shell;

			protected override IReadOnlyList<Page> GetNavigationStack() => SectionProxy?.NavigationStack;

			protected override void OnInsertPageBefore(Page page, Page before) => SectionProxy.InsertPageBefore(page, before);

			protected override Task<Page> OnPopAsync(bool animated) => SectionProxy.PopAsync(animated);

			protected override Task OnPopToRootAsync(bool animated) => SectionProxy.PopToRootAsync(animated);

			protected override Task OnPushAsync(Page page, bool animated) => SectionProxy.PushAsync(page, animated);

			protected override void OnRemovePage(Page page) => SectionProxy.RemovePage(page);

			protected override async Task<Page> OnPopModal(bool animated)
			{
				if (!_shell.NavigationManager.AccumulateNavigatedEvents)
				{
					var page = _shell.CurrentPage;
					await _shell.GoToAsync("..", animated);
					return page;
				}

				var modalPopped = await base.OnPopModal(animated);

				if (ModalStack.Count == 0 && !_shell.CurrentItem.CurrentItem.IsPoppingModalStack)
					_shell.CurrentItem.SendAppearing();

				return modalPopped;
			}

			protected override async Task OnPushModal(Page modal, bool animated)
			{
				if (_shell.CurrentSection is null)
				{
					await base.OnPushModal(modal, animated);
					return;
				}

				if (!_shell.NavigationManager.AccumulateNavigatedEvents)
				{
					// This will route the modal push through the shell section which is setup
					// to update the shell state after a modal push
					await _shell.CurrentSection.Navigation.PushModalAsync(modal, animated);
					return;
				}

				if (ModalStack.Count == 0)
					_shell.CurrentItem.SendDisappearing();

				await base.OnPushModal(modal, animated);

				modal.NavigationProxy.Inner = new NavigationImplWrapper(modal.NavigationProxy.Inner, this);
			}

			class NavigationImplWrapper : NavigationProxy
			{
				readonly INavigation _shellProxy;

				public NavigationImplWrapper(INavigation proxy, INavigation shellProxy)
				{
					Inner = proxy;
					_shellProxy = shellProxy;

				}

				protected override Task<Page> OnPopModal(bool animated) => _shellProxy.PopModalAsync(animated);

				protected override Task OnPushModal(Page modal, bool animated) => _shellProxy.PushModalAsync(modal, animated);
			}
		}


		/// <summary>
		/// Provides a debug view for the Shell class.
		/// </summary>
		/// <param name="shell">The Shell instance to debug.</param>
		private sealed class ShellDebugView(Shell shell)
		{
			public Page CurrentPage => shell.CurrentPage;

			public ShellNavigationState CurrentState => shell.CurrentState;

			public Uri AbsoluteUrl => shell.CurrentState.FullLocation;

			public FlyoutBehavior FlyoutBehavior => shell.FlyoutBehavior;

			public IEnumerable FlyoutItems => shell.FlyoutItems;

			public Window Windows => shell.Window;
		}
	}
}
