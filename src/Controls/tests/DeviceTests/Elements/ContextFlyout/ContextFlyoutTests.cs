using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{

	[Category(TestCategory.MenuFlyout)]
	public partial class ContextFlyoutTests : ControlsHandlerTestBase
	{
		void SetupBuilder(Action<IMauiHandlersCollection> configureHandlers = null)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Layout, LayoutHandler>();
					handlers.AddHandler<Label, LabelHandler>();
					handlers.AddHandler<Entry, EntryHandler>();
					handlers.AddHandler<Editor, EditorHandler>();
					handlers.AddHandler<SearchBar, SearchBarHandler>();
					handlers.AddHandler<Picker, PickerHandler>();
					handlers.AddHandler<DatePicker, DatePickerHandler>();
					handlers.AddHandler<Button, ButtonHandler>();
					handlers.AddHandler<Page, PageHandler>();
#if IOS || MACCATALYST
					handlers.AddHandler<CollectionView, Microsoft.Maui.Controls.Handlers.Items2.CollectionViewHandler2>();
#else
					handlers.AddHandler<CollectionView, Microsoft.Maui.Controls.Handlers.Items.CollectionViewHandler>();
#endif

					handlers.AddHandler<MenuFlyout, MenuFlyoutHandler>();
					handlers.AddHandler<MenuFlyoutItem, MenuFlyoutItemHandler>();
					handlers.AddHandler<MenuFlyoutSubItem, MenuFlyoutSubItemHandler>();
					handlers.AddHandler<MenuFlyoutSeparator, MenuFlyoutSeparatorHandler>();
					configureHandlers?.Invoke(handlers);
				});
			});
		}

#if ANDROID || IOS || MACCATALYST || WINDOWS
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CompatibilityRendererPackagesContextFlyoutOnlyWithLegacySwitch(bool useLegacyPackaging)
		{
			SetupBuilder(handlers =>
			{
				handlers.AddHandler<AutoPackageTarget, AutoPackageRenderer>();
				handlers.AddHandler<VisualFlyout, LabelHandler>();
			});
			var child = new Label { Text = "Ordinary child" };
			var flyout = new VisualFlyout();
			var view = new AutoPackageTarget(flyout) { WidthRequest = 150, HeightRequest = 50 };
			view.AddLogicalChild(child);
			view.AddLogicalChild(flyout);

			await InvokeOnMainThreadAsync(() =>
			{
				const string switchName = "Microsoft.Maui.RuntimeFeature.UseLegacyContextFlyoutViewPackaging";
				var wasEnabled = RuntimeFeature.UseLegacyContextFlyoutViewPackaging;
				if (useLegacyPackaging)
					AppContext.SetSwitch(switchName, true);

				try
				{
					var renderer = Assert.IsType<AutoPackageRenderer>(CreateHandler(view));
					Assert.NotNull(child.Handler);
					if (useLegacyPackaging)
						Assert.NotNull(flyout.Handler);
					var expectedChildCount = useLegacyPackaging ? 2 : 1;
#if ANDROID
					Assert.Equal(expectedChildCount, renderer.ChildCount);
					Assert.Same(child.Handler.PlatformView, renderer.GetChildAt(0));
					if (useLegacyPackaging)
						Assert.Same(flyout.Handler.PlatformView, renderer.GetChildAt(1));
#elif WINDOWS
					Assert.Equal(expectedChildCount, renderer.CachedChildren.Count);
					Assert.Same(child.Handler.PlatformView, renderer.CachedChildren[0]);
					if (useLegacyPackaging)
						Assert.Same(flyout.Handler.PlatformView, renderer.CachedChildren[1]);
#else
					var children = renderer.Subviews;
					Assert.Equal(expectedChildCount, children.Length);
					Assert.Same(child.Handler.PlatformView, children[0]);
					if (useLegacyPackaging)
						Assert.Same(flyout.Handler.PlatformView, children[1]);
#endif
				}
				finally
				{
					if (useLegacyPackaging)
						AppContext.SetSwitch(switchName, wasEnabled);
				}
			});
		}

		// A standard MenuFlyout isn't an IView and never reaches the renderer's conversion.
		class VisualFlyout : Label, IFlyout
		{
		}

		class AutoPackageTarget(VisualFlyout flyout) : View, IContextFlyoutElement
		{
			IFlyout IContextFlyoutElement.ContextFlyout => flyout;
		}

#if WINDOWS
		class AutoPackageRenderer : Microsoft.Maui.Controls.Handlers.Compatibility.VisualElementRenderer<AutoPackageTarget, Microsoft.UI.Xaml.FrameworkElement>
#else
		class AutoPackageRenderer : Microsoft.Maui.Controls.Handlers.Compatibility.VisualElementRenderer<AutoPackageTarget>
#endif
		{
#if ANDROID
			public AutoPackageRenderer(global::Android.Content.Context context) : base(context)
			{
			}
#endif
		}
#endif

		const string MobileContextFlyoutsSwitch = "Microsoft.Maui.RuntimeFeature.AreMobileContextFlyoutsEnabled";

		// Runs the action with context flyouts on iOS and Android turned off, like MauiEnableMobileContextFlyouts=false
		static async Task WithMobileContextFlyoutsDisabled(Func<Task> action)
		{
			AppContext.SetSwitch(MobileContextFlyoutsSwitch, false);
			try
			{
				await action();
			}
			finally
			{
				AppContext.SetSwitch(MobileContextFlyoutsSwitch, true);
			}
		}

		// Copy, Disabled, ---, Edit > Nested
		static MenuFlyout CreateFlyout(out MenuFlyoutItem nested)
		{
			nested = new MenuFlyoutItem { Text = "Nested" };
			var subItem = new MenuFlyoutSubItem { Text = "Edit" };
			subItem.Add(nested);

			return new MenuFlyout
			{
				new MenuFlyoutItem { Text = "Copy" },
				new MenuFlyoutItem { Text = "Disabled", IsEnabled = false },
				new MenuFlyoutSeparator(),
				subItem,
			};
		}

		class ContextMenuViewModel : INotifyPropertyChanged
		{
			string _title;

			public string Title
			{
				get => _title;
				set
				{
					_title = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
				}
			}

			public event PropertyChangedEventHandler PropertyChanged;
		}
	}
}
