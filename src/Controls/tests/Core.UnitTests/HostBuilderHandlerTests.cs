using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.HotReload;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class HostBuilderHandlerTests
	{
		[Fact]
		public void DefaultHandlersAreRegistered()
		{
			var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.Build();

			Assert.NotNull(mauiApp.Services);
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();
			Assert.NotNull(handlers);
			var handler = handlers.GetHandler(typeof(Button));

			Assert.NotNull(handler);
			Assert.Equal(typeof(ButtonHandler), handler.GetType());
		}

		[Fact]
		public void CanSpecifyHandler()
		{
			var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<Button>(static _ => new ButtonHandlerStub()))
				.Build();

			Assert.NotNull(mauiApp.Services);
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();
			Assert.NotNull(handlers);

			var specificHandler = handlers.GetHandler(typeof(Button));

			Assert.NotNull(specificHandler);
			Assert.Equal(typeof(ButtonHandlerStub), specificHandler.GetType());
		}

		[Theory]
		[InlineData(typeof(ContentButton))]
		[InlineData(typeof(IContentButton))]
		public void ContentButtonHandlerTypeMatchesActivation(Type viewType)
		{
			using var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.Build();

			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.Equal(typeof(ContentButtonHandler), handlers.GetHandlerType(viewType));
			Assert.IsType<ContentButtonHandler>(handlers.GetHandler(viewType));
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void UnregisteredContentInterfaceImplementersResolveDefaultHandlers(bool useCoreDefaults, bool useMauiApp)
		{
			var contentButtonType = NSubstitute.Substitute.For<IContentButton>().GetType();
			var contentViewType = NSubstitute.Substitute.For<IContentView>().GetType();
			var builder = MauiApp.CreateBuilder(useDefaults: useCoreDefaults);
			if (useMauiApp)
				builder.UseMauiApp<ApplicationStub>();
			else
				builder.ConfigureMauiHandlers(handlers => handlers.AddMauiControlsHandlers());

			using var mauiApp = builder.Build();
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.IsType<ContentButtonHandler>(handlers.GetHandler(contentButtonType));
			Assert.Same(typeof(ContentButtonHandler), handlers.GetHandlerType(contentButtonType));
			Assert.IsType<ContentViewHandler>(handlers.GetHandler(contentViewType));
			Assert.Same(typeof(ContentViewHandler), handlers.GetHandlerType(contentViewType));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void HotReloadReplacesContentInterfaceDefaultHandler(bool contentButton)
		{
			var viewType = contentButton
				? NSubstitute.Substitute.For<IContentButton>().GetType()
				: NSubstitute.Substitute.For<IContentView>().GetType();
			var defaultHandlerType = contentButton ? typeof(ContentButtonHandler) : typeof(ContentViewHandler);
			var replacementHandlerType = contentButton ? typeof(AlternateContentButtonHandler) : typeof(AlternateContentViewHandler);
			using var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.Build();
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();
			MauiHotReloadHelper.RegisterHandlers(handlers.GetCollection());
			try
			{
				Assert.IsType(defaultHandlerType, handlers.GetHandler(viewType));

				MauiHotReloadHelper.RegisterHandlerReplacement(defaultHandlerType.FullName, replacementHandlerType);

				Assert.Same(replacementHandlerType, handlers.GetHandlerType(viewType));
				Assert.IsType(replacementHandlerType, handlers.GetHandler(viewType));
			}
			finally
			{
				MauiHotReloadHelper.Reset();
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void HotReloadReplacesContentInterfaceDefaultBeforeFirstResolutionInNewApp(bool contentButton, bool lookUpTypeFirst)
		{
			var viewType = contentButton
				? NSubstitute.Substitute.For<IContentButton>().GetType()
				: NSubstitute.Substitute.For<IContentView>().GetType();
			var defaultHandlerType = contentButton ? typeof(ContentButtonHandler) : typeof(ContentViewHandler);
			var replacementHandlerType = contentButton ? typeof(AlternateContentButtonHandler) : typeof(AlternateContentViewHandler);
			using var firstApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.Build();
			var firstFactory = firstApp.Services.GetRequiredService<IMauiHandlersFactory>();
			MauiHotReloadHelper.RegisterHandlers(firstFactory.GetCollection());
			try
			{
				MauiHotReloadHelper.RegisterHandlerReplacement(defaultHandlerType.FullName, replacementHandlerType);
				Assert.Same(replacementHandlerType, firstFactory.GetHandlerType(viewType));

				using var secondApp = MauiApp.CreateBuilder()
					.UseMauiApp<ApplicationStub>()
					.Build();
				var secondFactory = secondApp.Services.GetRequiredService<IMauiHandlersFactory>();

				if (lookUpTypeFirst)
					Assert.Same(replacementHandlerType, secondFactory.GetHandlerType(viewType));
				Assert.IsType(replacementHandlerType, secondFactory.GetHandler(viewType));
				Assert.Same(replacementHandlerType, secondFactory.GetHandlerType(viewType));
			}
			finally
			{
				MauiHotReloadHelper.Reset();
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void HybridWebViewHandlerResolvesWithoutRegistration(bool useControlsDefaults)
		{
			var builder = MauiApp.CreateBuilder();
			if (useControlsDefaults)
				builder.UseMauiApp<ApplicationStub>();

			using var mauiApp = builder.Build();
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.DoesNotContain(handlers.GetCollection(), descriptor => descriptor.ServiceType == typeof(HybridWebView));
			Assert.Equal(typeof(HybridWebViewHandler), handlers.GetHandlerType(typeof(HybridWebView)));
			Assert.IsType<HybridWebViewHandler>(handlers.GetHandler(typeof(HybridWebView)));
			Assert.Equal(typeof(HybridWebViewHandler), handlers.GetHandlerType(typeof(DerivedHybridWebView)));
			Assert.IsType<HybridWebViewHandler>(handlers.GetHandler(typeof(DerivedHybridWebView)));
		}

		[Fact]
		public void UseMauiAppRegistersHandlerServicesWhenCoreDefaultsAreDisabled()
		{
			using var mauiApp = MauiApp.CreateBuilder(useDefaults: false)
				.UseMauiApp<ApplicationStub>()
				.Build();

			var collection = mauiApp.Services.GetRequiredService<IMauiHandlersCollection>();
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.Same(collection, handlers.GetCollection());
			Assert.DoesNotContain(collection, descriptor => descriptor.ServiceType == typeof(HybridWebView));
			Assert.Equal(typeof(HybridWebViewHandler), handlers.GetHandlerType(typeof(HybridWebView)));
			Assert.IsType<HybridWebViewHandler>(handlers.GetHandler(typeof(HybridWebView)));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void HybridWebViewHandlerOverrideWinsRegardlessOfRegistrationOrder(bool registerBeforeDefaults)
		{
			var builder = MauiApp.CreateBuilder(useDefaults: false);
			if (registerBeforeDefaults)
				builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<HybridWebView>(static _ => new HybridWebViewHandlerStub()));

			builder.UseMauiApp<ApplicationStub>();
			if (!registerBeforeDefaults)
				builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<HybridWebView>(static _ => new HybridWebViewHandlerStub()));

			using var mauiApp = builder.Build();
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.Null(handlers.GetHandlerType(typeof(HybridWebView)));
			Assert.IsType<HybridWebViewHandlerStub>(handlers.GetHandler(typeof(HybridWebView)));
			Assert.IsType<HybridWebViewHandlerStub>(handlers.GetHandler(typeof(DerivedHybridWebView)));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void HybridWebViewTryAddHandlerDoesNotReplaceEnabledDefault(bool registerBeforeDefaults)
		{
			var builder = MauiApp.CreateBuilder(useDefaults: false);
			if (registerBeforeDefaults)
				builder.ConfigureMauiHandlers(handlers => handlers.TryAddHandler<HybridWebView>(static _ => new HybridWebViewHandlerStub()));

			builder.UseMauiApp<ApplicationStub>();
			if (!registerBeforeDefaults)
				builder.ConfigureMauiHandlers(handlers => handlers.TryAddHandler<HybridWebView>(static _ => new HybridWebViewHandlerStub()));

			using var mauiApp = builder.Build();
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.DoesNotContain(handlers.GetCollection(), descriptor => descriptor.ServiceType == typeof(HybridWebView));
			Assert.Equal(typeof(HybridWebViewHandler), handlers.GetHandlerType(typeof(HybridWebView)));
			Assert.IsType<HybridWebViewHandler>(handlers.GetHandler(typeof(HybridWebView)));
			Assert.IsType<HybridWebViewHandler>(handlers.GetHandler(typeof(DerivedHybridWebView)));
		}

		[Fact]
		public void HybridWebViewTaskManagerRemainsLazyAndScoped()
		{
			var builder = MauiApp.CreateBuilder().UseMauiApp<ApplicationStub>();
			var descriptor = Assert.Single(builder.Services, service => service.ServiceType == typeof(IHybridWebViewTaskManager));
			var factory = descriptor.ImplementationFactory;
			Assert.NotNull(factory);
			var activations = 0;
			builder.Services.Remove(descriptor);
			builder.Services.AddScoped<IHybridWebViewTaskManager>(services =>
			{
				activations++;
				return (IHybridWebViewTaskManager)factory(services);
			});

			using var mauiApp = builder.Build();
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();
			Assert.IsType<HybridWebViewHandler>(handlers.GetHandler(typeof(HybridWebView)));
			Assert.Equal(0, activations);
			Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);

			using var firstScope = mauiApp.Services.CreateScope();
			using var secondScope = mauiApp.Services.CreateScope();
			var firstManager = firstScope.ServiceProvider.GetRequiredService<IHybridWebViewTaskManager>();
			Assert.Same(firstManager, firstScope.ServiceProvider.GetRequiredService<IHybridWebViewTaskManager>());
			Assert.NotSame(firstManager, secondScope.ServiceProvider.GetRequiredService<IHybridWebViewTaskManager>());
			Assert.Equal(2, activations);
		}

		[Fact]
		public void TryAddHandlerDoesNotReplaceEnabledElementHandlerDefault()
		{
			var mauiApp = MauiApp.CreateBuilder()
				.ConfigureMauiHandlers(handlers => handlers.TryAddHandler<Button>(static _ => new ButtonHandlerStub()))
				.UseMauiApp<ApplicationStub>()
				.Build();

			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.IsType<ButtonHandler>(handlers.GetHandler(typeof(Button)));
		}

		[Fact]
		public void TryAddHandlerRegistersDerivedTypeWithoutDirectElementHandlerDefault()
		{
			var mauiApp = MauiApp.CreateBuilder()
				.ConfigureMauiHandlers(handlers => handlers.TryAddHandler<FancyButton>(static _ => new ButtonHandlerStub()))
				.UseMauiApp<ApplicationStub>()
				.Build();

			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.IsType<ButtonHandlerStub>(handlers.GetHandler(typeof(FancyButton)));
		}

		[Fact]
		public void TryAddHandlerRegistersWhenElementHandlerDefaultsAreDisabled()
		{
			var mauiApp = MauiApp.CreateBuilder(useDefaults: false)
				.ConfigureMauiHandlers(handlers => handlers.TryAddHandler<Button>(static _ => new ButtonHandlerStub()))
				.Build();

			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.IsType<ButtonHandlerStub>(handlers.GetHandler(typeof(Button)));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void AddMauiControlsHandlersPreservesDefaultsPolicy(bool useControlsDefaults)
		{
			var builder = MauiApp.CreateBuilder(useDefaults: false);
			if (useControlsDefaults)
				builder.UseMauiApp<ApplicationStub>();

			using var mauiApp = builder
				.ConfigureMauiHandlers(handlers =>
				{
					Assert.Same(handlers, handlers.AddMauiControlsHandlers());

#pragma warning disable RS0030 // This test verifies compatibility with type-based handler registrations.
					handlers.TryAddHandler(typeof(Button), typeof(ButtonHandlerStub));
#pragma warning restore RS0030

					var registrationCount = handlers.Count;
					Assert.Same(handlers, handlers.AddMauiControlsHandlers());
					Assert.Equal(registrationCount, handlers.Count);
				})
				.Build();

			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();
			var expectedHandlerType = useControlsDefaults ? typeof(ButtonHandler) : typeof(ButtonHandlerStub);
			Assert.Equal(expectedHandlerType, handlers.GetHandlerType(typeof(Button)));
			Assert.Equal(expectedHandlerType, handlers.GetHandler(typeof(Button)).GetType());
		}

		[Theory]
		[InlineData(typeof(IContentButton), typeof(ContentButtonHandler))]
		[InlineData(typeof(IContentView), typeof(ContentViewHandler))]
		[InlineData(typeof(TemplatedView), typeof(ContentViewHandler))]
		[InlineData(typeof(ContentPresenter), typeof(ContentViewHandler))]
		[InlineData(typeof(TitleBar), typeof(ContentViewHandler))]
		public void AddMauiControlsHandlersRegistersContentDefaultsWithoutUseMauiApp(Type viewType, Type handlerType)
		{
			using var mauiApp = MauiApp.CreateBuilder(useDefaults: false)
				.ConfigureMauiHandlers(handlers => handlers.AddMauiControlsHandlers())
				.Build();
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.Same(handlerType, handlers.GetHandlerType(viewType));
			Assert.IsType(handlerType, handlers.GetHandler(viewType));
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void AddMauiControlsHandlersPreservesContentOverrides(bool registerBeforeDefaults, bool useFactory)
		{
			using var mauiApp = MauiApp.CreateBuilder(useDefaults: false)
				.ConfigureMauiHandlers(handlers =>
				{
					void AddOverrides()
					{
						if (useFactory)
						{
							handlers.AddHandler<IContentButton>(static _ => new ButtonHandlerStub());
							handlers.AddHandler<IContentView>(static _ => new ButtonHandlerStub());
						}
						else
						{
#pragma warning disable RS0030 // GetHandlerType can only report type-based registrations.
							handlers.AddHandler<IContentButton, ButtonHandlerStub>();
							handlers.AddHandler<IContentView, ButtonHandlerStub>();
#pragma warning restore RS0030
						}
					}

					if (registerBeforeDefaults)
						AddOverrides();
					handlers.AddMauiControlsHandlers();
					if (!registerBeforeDefaults)
						AddOverrides();
					handlers.AddMauiControlsHandlers();
				})
				.Build();
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			foreach (var viewType in new[] { typeof(IContentButton), typeof(IContentView) })
			{
				Assert.Same(useFactory ? null : typeof(ButtonHandlerStub), handlers.GetHandlerType(viewType));
				Assert.IsType<ButtonHandlerStub>(handlers.GetHandler(viewType));
			}
		}

		[Fact]
		public void AddMauiControlsHandlersRestoresRemovedContentDefaults()
		{
			using var mauiApp = MauiApp.CreateBuilder(useDefaults: false)
				.ConfigureMauiHandlers(handlers => handlers.AddMauiControlsHandlers())
				.Build();
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();
			var collection = handlers.GetCollection();

			collection.RemoveAll(typeof(IContentButton));
			collection.RemoveAll(typeof(IContentView));
			Assert.Null(handlers.GetHandlerType(typeof(IContentButton)));
			Assert.Null(handlers.GetHandlerType(typeof(IContentView)));

			Assert.Same(collection, collection.AddMauiControlsHandlers());
			Assert.Same(typeof(ContentButtonHandler), handlers.GetHandlerType(typeof(IContentButton)));
			Assert.IsType<ContentButtonHandler>(handlers.GetHandler(typeof(IContentButton)));
			Assert.Same(typeof(ContentViewHandler), handlers.GetHandlerType(typeof(IContentView)));
			Assert.IsType<ContentViewHandler>(handlers.GetHandler(typeof(IContentView)));
		}

		[Fact]
		public void UseMauiAppFactoryRegistersContentDefaults()
		{
			using var mauiApp = MauiApp.CreateBuilder(useDefaults: false)
				.UseMauiApp<ApplicationStub>(static _ => new ApplicationStub())
				.Build();
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.Same(typeof(ContentButtonHandler), handlers.GetHandlerType(typeof(IContentButton)));
			Assert.IsType<ContentButtonHandler>(handlers.GetHandler(typeof(IContentButton)));
			Assert.Same(typeof(ContentViewHandler), handlers.GetHandlerType(typeof(IContentView)));
			Assert.IsType<ContentViewHandler>(handlers.GetHandler(typeof(IContentView)));
		}

		[Theory]
		[MemberData(nameof(BuiltInHandlerTypes))]
		public void VariousControlsGetCorrectHandler(Type viewType, Type handlerType)
		{
			var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.Build();

			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			var specificHandler = handlers.GetHandler(viewType);

			Assert.NotNull(specificHandler);
			Assert.Equal(handlerType, specificHandler.GetType());
		}

		public static TheoryData<Type, Type> BuiltInHandlerTypes => new()
		{
			{ typeof(ActivityIndicator), typeof(ActivityIndicatorHandler) },
			{ typeof(Border), typeof(BorderHandler) },
			{ typeof(BoxView), typeof(BoxViewHandler) },
			{ typeof(Button), typeof(ButtonHandler) },
			{ typeof(ContentButton), typeof(ContentButtonHandler) },
			{ typeof(IContentButton), typeof(ContentButtonHandler) },
			{ typeof(CheckBox), typeof(CheckBoxHandler) },
			{ typeof(TriStateCheckbox), typeof(TriStateCheckboxHandler) },
			{ typeof(ContentPage), typeof(PageHandler) },
			{ typeof(ContentView), typeof(ContentViewHandler) },
			{ typeof(DatePicker), typeof(DatePickerHandler) },
			{ typeof(Editor), typeof(EditorHandler) },
			{ typeof(Entry), typeof(EntryHandler) },
			{ typeof(GraphicsView), typeof(GraphicsViewHandler) },
			{ typeof(HybridWebView), typeof(HybridWebViewHandler) },
			{ typeof(Image), typeof(ImageHandler) },
			{ typeof(ImageButton), typeof(ImageButtonHandler) },
			{ typeof(IndicatorView), typeof(IndicatorViewHandler) },
			{ typeof(Label), typeof(LabelHandler) },
			{ typeof(Layout), typeof(LayoutHandler) },
			{ typeof(Page), typeof(PageHandler) },
			{ typeof(Picker), typeof(PickerHandler) },
			{ typeof(ProgressBar), typeof(ProgressBarHandler) },
			{ typeof(RadioButton), typeof(RadioButtonHandler) },
			{ typeof(RefreshView), typeof(RefreshViewHandler) },
			{ typeof(ScrollView), typeof(ScrollViewHandler) },
			{ typeof(SearchBar), typeof(SearchBarHandler) },
			{ typeof(Slider), typeof(SliderHandler) },
			{ typeof(Stepper), typeof(StepperHandler) },
			{ typeof(SwipeItem), typeof(SwipeItemMenuItemHandler) },
#if ANDROID || IOS || MACCATALYST || TIZEN
			{ typeof(SwipeItemView), typeof(SwipeItemViewHandler) },
#else
			{ typeof(SwipeItemView), typeof(ContentViewHandler) },
#endif
			{ typeof(SwipeView), typeof(SwipeViewHandler) },
			{ typeof(Switch), typeof(SwitchHandler) },
			{ typeof(TemplatedView), typeof(ContentViewHandler) },
			{ typeof(TimePicker), typeof(TimePickerHandler) },
			{ typeof(WebView), typeof(WebViewHandler) },
			{ typeof(MyTestCustomTemplatedView), typeof(ContentViewHandler) },
			{ typeof(Application), typeof(ApplicationHandler) },
			{ typeof(Window), typeof(WindowHandler) },
			{ typeof(Path), typeof(PathHandler) },
			{ typeof(Polygon), typeof(PolygonHandler) },
			{ typeof(Polyline), typeof(PolylineHandler) },
			{ typeof(RoundRectangle), typeof(RoundRectangleHandler) },
			{ typeof(Rectangle), typeof(RectangleHandler) },
			{ typeof(Line), typeof(LineHandler) },
			{ typeof(Ellipse), typeof(ShapeViewHandler) },
#if IOS || MACCATALYST
			{ typeof(CarouselView), typeof(Handlers.Items2.CarouselViewHandler2) },
			{ typeof(CollectionView), typeof(Handlers.Items2.CollectionViewHandler2) },
#else
			{ typeof(CarouselView), typeof(Handlers.Items.CarouselViewHandler) },
			{ typeof(CollectionView), typeof(Handlers.Items.CollectionViewHandler) },
#endif
#if WINDOWS || ANDROID || IOS || MACCATALYST || TIZEN
			{ typeof(FlyoutPage), typeof(FlyoutViewHandler) },
			{ typeof(NavigationPage), typeof(NavigationViewHandler) },
			{ typeof(TabbedPage), typeof(TabbedViewHandler) },
#endif
#if WINDOWS || ANDROID || TIZEN
			{ typeof(Toolbar), typeof(ToolbarHandler) },
#endif
#if IOS || MACCATALYST
			{ typeof(Shell), typeof(Handlers.Compatibility.ShellRenderer) },
#elif ANDROID || WINDOWS || TIZEN
			{ typeof(Shell), typeof(Handlers.ShellHandler) },
#endif
#if WINDOWS
			{ typeof(ShellContent), typeof(Handlers.ShellContentHandler) },
#endif
#if ANDROID || WINDOWS || TIZEN
			{ typeof(ShellItem), typeof(Handlers.ShellItemHandler) },
			{ typeof(ShellSection), typeof(Handlers.ShellSectionHandler) },
#endif
#if WINDOWS || MACCATALYST
			{ typeof(MenuBar), typeof(MenuBarHandler) },
			{ typeof(MenuBarItem), typeof(MenuBarItemHandler) },
			{ typeof(MenuFlyout), typeof(MenuFlyoutHandler) },
			{ typeof(MenuFlyoutItem), typeof(MenuFlyoutItemHandler) },
			{ typeof(MenuFlyoutSeparator), typeof(MenuFlyoutSeparatorHandler) },
			{ typeof(MenuFlyoutSubItem), typeof(MenuFlyoutSubItemHandler) },
#endif
#if WINDOWS || ANDROID || IOS || MACCATALYST
			{ typeof(EntryCell), typeof(Handlers.Compatibility.EntryCellRenderer) },
			{ typeof(ImageCell), typeof(Handlers.Compatibility.ImageCellRenderer) },
			{ typeof(SwitchCell), typeof(Handlers.Compatibility.SwitchCellRenderer) },
			{ typeof(TextCell), typeof(Handlers.Compatibility.TextCellRenderer) },
			{ typeof(ViewCell), typeof(Handlers.Compatibility.ViewCellRenderer) },
#endif
#if ANDROID || IOS || MACCATALYST
			{ typeof(ListView), typeof(Handlers.Compatibility.ListViewRenderer) },
			{ typeof(TableView), typeof(Handlers.Compatibility.TableViewRenderer) },
#endif
		};

		[Fact]
		public void RegisteredBaseControlHandlerOverridesInheritedElementHandlerAttribute()
		{
			var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers =>
				{
#pragma warning disable RS0030 // This test verifies compatibility with type-based handler registrations.
					handlers.AddHandler(typeof(Button), typeof(ButtonHandlerStub));
#pragma warning restore RS0030
				})
				.Build();

			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.IsType<ButtonHandlerStub>(handlers.GetHandler(typeof(FancyButton)));
			Assert.Same(typeof(ButtonHandlerStub), handlers.GetHandlerType(typeof(FancyButton)));
		}

		[Fact]
		public void RegistrationForDerivedClassOverridesInheritedElementHandlerAttribute()
		{
			using var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers =>
				{
#pragma warning disable RS0030 // GetHandlerType can only report type-based registrations.
					handlers.AddHandler(typeof(FancyButton), typeof(ButtonHandlerStub));
#pragma warning restore RS0030
				})
				.Build();

			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.IsType<ButtonHandlerStub>(handlers.GetHandler(typeof(FancierButton)));
			Assert.Same(typeof(ButtonHandlerStub), handlers.GetHandlerType(typeof(FancierButton)));
		}

		[Fact]
		public void InterfaceRegistrationDoesNotOverrideInheritedElementHandlerAttribute()
		{
			using var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<IButton>(static _ => new ButtonHandlerStub()))
				.Build();

			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			// The built-in Button default was a concrete registration, which outranked interface registrations.
			Assert.IsType<ButtonHandler>(handlers.GetHandler(typeof(Button)));
			Assert.IsType<ButtonHandler>(handlers.GetHandler(typeof(FancyButton)));
			Assert.Same(typeof(ButtonHandler), handlers.GetHandlerType(typeof(FancyButton)));
		}

		[Fact]
		public void BroaderClassRegistrationDoesNotOverrideNearerInheritedElementHandlerAttribute()
		{
			using var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<View>(static _ => new ButtonHandlerStub()))
				.Build();

			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.IsType<ButtonHandler>(handlers.GetHandler(typeof(FancyButton)));
			Assert.Same(typeof(ButtonHandler), handlers.GetHandlerType(typeof(FancyButton)));
		}

		[Fact]
		public void ContentViewDefaultOutranksMoreGeneralInterfaceRegistration()
		{
			using var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<IView>(static _ => new ButtonHandlerStub()))
				.Build();

			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.IsType<ContentViewHandler>(handlers.GetHandler(typeof(MyTestCustomTemplatedView)));
			Assert.Same(typeof(ContentViewHandler), handlers.GetHandlerType(typeof(MyTestCustomTemplatedView)));
		}

		[Fact]
		public void ContentButtonDefaultOutranksBroaderInterfaceRegistrations()
		{
			using var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<IButton>(static _ => new ButtonHandlerStub());
					handlers.AddHandler<IContentView>(static _ => new ButtonHandlerStub());
				})
				.Build();

			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.IsType<ContentButtonHandler>(handlers.GetHandler(typeof(IContentButton)));
			Assert.Same(typeof(ContentButtonHandler), handlers.GetHandlerType(typeof(IContentButton)));
		}

		[Fact]
		public void ContentButtonDefaultOutranksBroaderInterfaceRegistrationsForConcreteImplementation()
		{
			// A concrete, unattributed IContentButton implementation is resolved through the interface scan.
			var contentButtonType = NSubstitute.Substitute.For<IContentButton>().GetType();
			using var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<IButton>(static _ => new ButtonHandlerStub());
					handlers.AddHandler<IContentView>(static _ => new ButtonHandlerStub());
				})
				.Build();

			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			Assert.IsType<ContentButtonHandler>(handlers.GetHandler(contentButtonType));
			Assert.Same(typeof(ContentButtonHandler), handlers.GetHandlerType(contentButtonType));
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void ContentInterfaceOverridesAreIndependentOfRegistrationOrder(bool registerBeforeDefaults, bool tryAdd)
		{
			var builder = MauiApp.CreateBuilder();
			Action<IMauiHandlersCollection> register = handlers =>
			{
				if (tryAdd)
				{
					handlers.TryAddHandler<IContentButton, ButtonHandlerStub>();
					handlers.TryAddHandler<IContentView, ButtonHandlerStub>();
				}
				else
				{
#pragma warning disable RS0030 // GetHandlerType can only report type-based registrations.
					handlers.AddHandler<IContentButton, ButtonHandlerStub>();
					handlers.AddHandler<IContentView, ButtonHandlerStub>();
#pragma warning restore RS0030
				}
			};
			if (registerBeforeDefaults)
				builder.ConfigureMauiHandlers(register);

			builder.UseMauiApp<ApplicationStub>();
			if (!registerBeforeDefaults)
				builder.ConfigureMauiHandlers(register);

			using var mauiApp = builder.Build();
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();
			var contentButtonType = NSubstitute.Substitute.For<IContentButton>().GetType();
			var expectedButtonHandler = tryAdd ? typeof(ContentButtonHandler) : typeof(ButtonHandlerStub);
			var expectedViewHandler = tryAdd ? typeof(ContentViewHandler) : typeof(ButtonHandlerStub);

			Assert.IsType(expectedButtonHandler, handlers.GetHandler(contentButtonType));
			Assert.Same(expectedButtonHandler, handlers.GetHandlerType(contentButtonType));
			Assert.IsType(expectedViewHandler, handlers.GetHandler(typeof(MyTestCustomTemplatedView)));
			Assert.Same(expectedViewHandler, handlers.GetHandlerType(typeof(MyTestCustomTemplatedView)));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ContentInterfaceDefaultsCanBeRemovedAndReplaced(bool replace)
		{
			var contentButtonType = NSubstitute.Substitute.For<IContentButton>().GetType();
			var contentViewType = NSubstitute.Substitute.For<IContentView>().GetType();
			using var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.Build();
			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();
			var collection = handlers.GetCollection();
			Assert.Same(typeof(ContentButtonHandler), handlers.GetHandlerType(contentButtonType));
			Assert.Same(typeof(ContentViewHandler), handlers.GetHandlerType(contentViewType));

			collection.RemoveAll(typeof(IContentButton));
			collection.RemoveAll(typeof(IContentView));
			if (replace)
			{
				collection.TryAddHandler<IContentButton, ButtonHandlerStub>();
				collection.TryAddHandler<IContentView, ButtonHandlerStub>();
			}

			foreach (var viewType in new[] { contentButtonType, contentViewType })
			{
				if (replace)
				{
					Assert.IsType<ButtonHandlerStub>(handlers.GetHandler(viewType));
					Assert.Same(typeof(ButtonHandlerStub), handlers.GetHandlerType(viewType));
				}
				else
				{
					Assert.Null(handlers.GetHandlerType(viewType));
					Assert.Throws<HandlerNotFoundException>(() => handlers.GetHandler(viewType));
				}
			}
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void TryAddHandlerRespectsContentInterfaceDefaults(bool useControlsDefaults)
		{
			var builder = MauiApp.CreateBuilder(useDefaults: false);
			if (useControlsDefaults)
				builder.UseMauiApp<ApplicationStub>();

			using var mauiApp = builder
				.ConfigureMauiHandlers(handlers =>
				{
#pragma warning disable RS0030 // GetHandlerType can only report type-based registrations.
					handlers.TryAddHandler(typeof(IContentView), typeof(ButtonHandlerStub));
#pragma warning restore RS0030
					handlers.TryAddHandler<IContentButton>(static _ => new ButtonHandlerStub());
				})
				.Build();

			var handlers = mauiApp.Services.GetRequiredService<IMauiHandlersFactory>();

			var expectedContentViewHandler = useControlsDefaults ? typeof(ContentViewHandler) : typeof(ButtonHandlerStub);
			Assert.IsType(expectedContentViewHandler, handlers.GetHandler(typeof(MyTestCustomTemplatedView)));
			Assert.Same(expectedContentViewHandler, handlers.GetHandlerType(typeof(MyTestCustomTemplatedView)));

			var expectedContentButtonHandler = useControlsDefaults ? typeof(ContentButtonHandler) : typeof(ButtonHandlerStub);
			Assert.IsType(expectedContentButtonHandler, handlers.GetHandler(typeof(IContentButton)));
		}

		class MyTestCustomTemplatedView : TemplatedView
		{
		}

		class AlternateContentButtonHandler : ContentButtonHandler
		{
		}

		class AlternateContentViewHandler : ContentViewHandler
		{
		}

		class FancyButton : Button
		{
		}

		class DerivedHybridWebView : HybridWebView
		{
		}

		class HybridWebViewHandlerStub : HybridWebViewHandler
		{
		}

		class FancierButton : FancyButton
		{
		}
	}
}
