using System;
using System.Collections.Specialized;
using Microsoft.Maui.Controls.Platform;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class GestureManagerTests : BaseTestFixture
	{
		[Fact]
		public void ConnectsWithWindowAndHandlerSet()
		{
			var handler = Substitute.For<IViewHandler>();
			var view = Substitute.For<IControlsView>();

			view.Window.Returns(new Window());
			view.Handler.Returns(handler);

			GestureManager gestureManager = new GestureManager(view);
			Assert.True(gestureManager.IsConnected);
		}

		[Fact]
		public void DoesntConnectWithOnlyWindowSet()
		{
			var handler = Substitute.For<IViewHandler>();
			var view = Substitute.For<IControlsView>();

			view.Window.Returns(new Window());

			GestureManager gestureManager = new GestureManager(view);
			Assert.True(gestureManager.IsConnected);
		}

		[Fact]
		public void ConnectsWithOnlyHandlerSet()
		{
			var handler = Substitute.For<IViewHandler>();
			var view = Substitute.For<IControlsView>();

			view.Handler.Returns(handler);

			GestureManager gestureManager = new GestureManager(view);
			Assert.True(gestureManager.IsConnected);
		}

		[Fact]
		public void DisconnectsWhenWindowIsRemoved()
		{
			var handler = Substitute.For<IViewHandler>();
			var view = Substitute.For<IControlsView>();

			view.Window.Returns(new Window());
			view.Handler.Returns(handler);

			GestureManager gestureManager = new GestureManager(view);
			view.Window.Returns((Window)null);
			view.WindowChanged += Raise.Event<EventHandler>(view, EventArgs.Empty);

			Assert.False(gestureManager.IsConnected);
		}

		[Fact]
		public void DisconnectsWhenHandlerIsRemoved()
		{
			var view = Substitute.For<IControlsView>();

			view.Window.Returns(new Window());
			view.Handler.Returns(Substitute.For<IViewHandler>());

			GestureManager gestureManager = new GestureManager(view);
			view.Handler.Returns((IViewHandler)null);
			view.HandlerChanged += Raise.Event<EventHandler>(view, EventArgs.Empty);

			Assert.False(gestureManager.IsConnected);
		}

		[Fact]
		public void PlatformManagerChangesWhenHandlerChanged()
		{
			var view = Substitute.For<IControlsView>();

			view.Window.Returns(new Window());
			view.Handler.Returns(Substitute.For<IViewHandler>());
			GestureManager gestureManager = new GestureManager(view);
			var platformManagerForHandler1 = gestureManager.GesturePlatformManager;
			view.Handler.Returns(Substitute.For<IViewHandler>());
			view.HandlerChanged += Raise.Event<EventHandler>(view, EventArgs.Empty);

			Assert.NotEqual(gestureManager.GesturePlatformManager, platformManagerForHandler1);
		}

		[Fact]
		public void PlatformManagerChangesWhenContainerViewChanged()
		{
			var view = Substitute.For<IControlsView>();
			var handler = Substitute.For<IViewHandler>();

			handler.ContainerView.Returns(null);
			view.Window.Returns(new Window());
			view.Handler.Returns(handler);

			GestureManager gestureManager = new GestureManager(view);
			var platformManagerForHandler1 = gestureManager.GesturePlatformManager;

			handler.ContainerView.Returns(new object());
			view.PlatformContainerViewChanged += Raise.Event<EventHandler>(view, EventArgs.Empty);

			Assert.NotEqual(gestureManager.GesturePlatformManager, platformManagerForHandler1);
		}

		[Fact]
		public void UsesDefaultGesturePlatformManagerWhenHandlerDoesNotProvideCustomManager()
		{
			var handler = Substitute.For<IViewHandler>();
			var view = Substitute.For<IControlsView>();

			view.Handler.Returns(handler);

			GestureManager gestureManager = new GestureManager(view);

			Assert.NotNull(gestureManager.GesturePlatformManager);
			Assert.IsType<GesturePlatformManager>(gestureManager.GesturePlatformManager);
		}

		[Fact]
		public void UsesCustomGesturePlatformManagerWhenHandlerProvidesOne()
		{
			var handler = Substitute.For<IViewHandler, IGesturePlatformManagerProvider>();
			var gesturePlatformManagerProvider = (IGesturePlatformManagerProvider)handler;
			var view = Substitute.For<IControlsView>();
			var customManager = Substitute.For<IGesturePlatformManager>();

			gesturePlatformManagerProvider.CreateGesturePlatformManager().Returns(customManager);
			view.Handler.Returns((IViewHandler)handler);

			GestureManager gestureManager = new GestureManager(view);

			Assert.NotNull(gestureManager.GesturePlatformManager);
			Assert.Equal(customManager, gestureManager.GesturePlatformManager);
			gesturePlatformManagerProvider.Received(1).CreateGesturePlatformManager();
		}

		[Fact]
		public void ThrowsWhenHandlerProvidedManagerIsNull()
		{
			var handler = Substitute.For<IViewHandler, IGesturePlatformManagerProvider>();
			var gesturePlatformManagerProvider = (IGesturePlatformManagerProvider)handler;
			var view = Substitute.For<IControlsView>();

			gesturePlatformManagerProvider.CreateGesturePlatformManager().Returns((IGesturePlatformManager)null);
			view.Handler.Returns((IViewHandler)handler);

			Assert.Throws<InvalidOperationException>(() => new GestureManager(view));
			gesturePlatformManagerProvider.Received(1).CreateGesturePlatformManager();
		}

		[Fact]
		public void HandlerProvidedManagerIsDisposedOnDisconnect()
		{
			var handler = Substitute.For<IViewHandler, IGesturePlatformManagerProvider>();
			var gesturePlatformManagerProvider = (IGesturePlatformManagerProvider)handler;
			var view = Substitute.For<IControlsView>();
			var customManager = Substitute.For<IGesturePlatformManager>();

			gesturePlatformManagerProvider.CreateGesturePlatformManager().Returns(customManager);
			view.Handler.Returns((IViewHandler)handler);

			GestureManager gestureManager = new GestureManager(view);

			view.Handler.Returns((IViewHandler)null);
			view.HandlerChanging += Raise.Event<EventHandler<HandlerChangingEventArgs>>(view, new HandlerChangingEventArgs((IViewHandler)handler, null));

			customManager.Received(1).Dispose();
		}

		[Fact]
		public void HandlerProviderCreatesNewManagerAfterReconnect()
		{
			var handler = Substitute.For<IViewHandler, IGesturePlatformManagerProvider>();
			var gesturePlatformManagerProvider = (IGesturePlatformManagerProvider)handler;
			var view = Substitute.For<IControlsView>();
			var customManager = Substitute.For<IGesturePlatformManager>();
			var customManager2 = Substitute.For<IGesturePlatformManager>();

			gesturePlatformManagerProvider.CreateGesturePlatformManager().Returns(customManager);
			view.Handler.Returns((IViewHandler)handler);

			GestureManager gestureManager = new GestureManager(view);
			Assert.Equal(customManager, gestureManager.GesturePlatformManager);

			view.Handler.Returns((IViewHandler)null);
			view.HandlerChanging += Raise.Event<EventHandler<HandlerChangingEventArgs>>(view, new HandlerChangingEventArgs((IViewHandler)handler, null));
			Assert.False(gestureManager.IsConnected);

			var handler2 = Substitute.For<IViewHandler, IGesturePlatformManagerProvider>();
			var gesturePlatformManagerProvider2 = (IGesturePlatformManagerProvider)handler2;
			gesturePlatformManagerProvider2.CreateGesturePlatformManager().Returns(customManager2);
			view.Handler.Returns((IViewHandler)handler2);
			view.HandlerChanged += Raise.Event<EventHandler>(view, EventArgs.Empty);

			Assert.Equal(customManager2, gestureManager.GesturePlatformManager);
			customManager.Received(1).Dispose();
			customManager2.DidNotReceive().Dispose();
			gesturePlatformManagerProvider.Received(1).CreateGesturePlatformManager();
			gesturePlatformManagerProvider2.Received(1).CreateGesturePlatformManager();
		}

		[Fact]
		public void UsesFactoryRegisteredInServicesToCreateManager()
		{
			var customManager = Substitute.For<IGesturePlatformManager>();
			var factory = Substitute.For<IGesturePlatformManagerFactory>();

			var handler = Substitute.For<IViewHandler>();
			var mauiContext = Substitute.For<IMauiContext>();
			var services = Substitute.For<IServiceProvider>();
			services.GetService(typeof(IGesturePlatformManagerFactory)).Returns(factory);
			mauiContext.Services.Returns(services);
			handler.MauiContext.Returns(mauiContext);
			factory.CreateGesturePlatformManager(handler).Returns(customManager);

			var view = Substitute.For<IControlsView>();
			view.Handler.Returns(handler);

			GestureManager gestureManager = new GestureManager(view);

			Assert.Equal(customManager, gestureManager.GesturePlatformManager);
			factory.Received(1).CreateGesturePlatformManager(handler);

			view.Handler.Returns((IViewHandler)null);
			view.HandlerChanging += Raise.Event<EventHandler<HandlerChangingEventArgs>>(view, new HandlerChangingEventArgs(handler, null));
			customManager.Received(1).Dispose();
		}

		[Fact]
		public void ServicesFactoryTakesPrecedenceOverHandlerProvider()
		{
			var factoryManager = Substitute.For<IGesturePlatformManager>();
			var factory = Substitute.For<IGesturePlatformManagerFactory>();

			var handler = Substitute.For<IViewHandler, IGesturePlatformManagerProvider>();
			var provider = (IGesturePlatformManagerProvider)handler;
			var providerManager = Substitute.For<IGesturePlatformManager>();
			provider.CreateGesturePlatformManager().Returns(providerManager);

			var mauiContext = Substitute.For<IMauiContext>();
			var services = Substitute.For<IServiceProvider>();
			services.GetService(typeof(IGesturePlatformManagerFactory)).Returns(factory);
			mauiContext.Services.Returns(services);
			((IViewHandler)handler).MauiContext.Returns(mauiContext);
			factory.CreateGesturePlatformManager((IViewHandler)handler).Returns(factoryManager);

			var view = Substitute.For<IControlsView>();
			view.Handler.Returns((IViewHandler)handler);

			GestureManager gestureManager = new GestureManager(view);

			Assert.Equal(factoryManager, gestureManager.GesturePlatformManager);
			provider.DidNotReceive().CreateGesturePlatformManager();
		}

		[Fact]
		public void ThrowsWhenFactoryProvidedManagerIsNull()
		{
			var factory = Substitute.For<IGesturePlatformManagerFactory>();

			var handler = Substitute.For<IViewHandler>();
			var mauiContext = Substitute.For<IMauiContext>();
			var services = Substitute.For<IServiceProvider>();
			services.GetService(typeof(IGesturePlatformManagerFactory)).Returns(factory);
			mauiContext.Services.Returns(services);
			handler.MauiContext.Returns(mauiContext);
			factory.CreateGesturePlatformManager(handler).Returns((IGesturePlatformManager)null);

			var view = Substitute.For<IControlsView>();
			view.Handler.Returns(handler);

			Assert.Throws<InvalidOperationException>(() => new GestureManager(view));
			factory.Received(1).CreateGesturePlatformManager(handler);
		}

		[Fact]
		public void ViewWithoutGesturesDoesNotCreateGestureManager()
		{
			var view = new View { Handler = new HandlerStub() };
			((IWindowController)view).Window = new Window();

			Assert.Null(view.GestureManagerForTesting);
		}

		[Fact]
		public void GestureAddedAfterHandlerConnectsCreatesConnectedGestureManager()
		{
			var view = new View { Handler = new HandlerStub() };

			view.GestureRecognizers.Add(new TapGestureRecognizer());

			Assert.NotNull(view.GestureManagerForTesting);
			Assert.True(view.GestureManagerForTesting.IsConnected);
		}

		[Fact]
		public void GestureAddedBeforeHandlerConnectsWhenHandlerIsSet()
		{
			var view = new View();
			view.GestureRecognizers.Add(new DropGestureRecognizer());

			Assert.False(view.GestureManagerForTesting.IsConnected);

			view.Handler = new HandlerStub();

			Assert.True(view.GestureManagerForTesting.IsConnected);
		}

		[Fact]
		public void GestureManagerFollowsHandlerChangesAfterGesturesAreRemoved()
		{
			var view = new View { Handler = new HandlerStub() };
			var tap = new TapGestureRecognizer();
			view.GestureRecognizers.Add(tap);
			view.GestureRecognizers.Remove(tap);
			var gestureManager = view.GestureManagerForTesting;
			var platformManager = gestureManager.GesturePlatformManager;

			view.Handler = new HandlerStub();

			Assert.Same(gestureManager, view.GestureManagerForTesting);
			Assert.True(gestureManager.IsConnected);
			Assert.NotSame(platformManager, gestureManager.GesturePlatformManager);

			view.Handler = null;

			Assert.False(gestureManager.IsConnected);
		}

		[Fact]
		public void PointerOverVisualStateCreatesGestureManager()
		{
			var view = new View { Handler = new HandlerStub() };

			VisualStateManager.SetVisualStateGroups(view, new VisualStateGroupList
			{
				new VisualStateGroup
				{
					Name = "CommonStates",
					States = { new VisualState { Name = VisualStateManager.CommonStates.PointerOver } }
				}
			});

			Assert.True(view.GestureManagerForTesting?.IsConnected);
		}

		[Fact]
		public void SpanGestureCreatesGestureManager()
		{
			var span = new Span { Text = "tap" };
			span.GestureRecognizers.Add(new TapGestureRecognizer());
			var label = new Label { Handler = new HandlerStub() };

			label.FormattedText = new FormattedString { Spans = { span } };

			Assert.True(label.GestureManagerForTesting?.IsConnected);
		}

		[Fact]
		public void HandlerProvidedManagerIsCreatedForViewWithoutGestures()
		{
			var customManager = Substitute.For<IGesturePlatformManager>();
			var view = new View { Handler = new GestureProviderHandlerStub(customManager) };

			Assert.Same(customManager, view.GestureManagerForTesting?.GesturePlatformManager);
		}

		[Fact]
		public void FactoryRegisteredInServicesIsUsedForViewWithoutGestures()
		{
			var customManager = Substitute.For<IGesturePlatformManager>();
			var factory = Substitute.For<IGesturePlatformManagerFactory>();
			factory.CreateGesturePlatformManager(Arg.Any<IViewHandler>()).Returns(customManager);
			var services = Substitute.For<IServiceProvider>();
			services.GetService(typeof(IGesturePlatformManagerFactory)).Returns(factory);
			var handler = new HandlerStub();
			handler.SetMauiContext(new MauiContext(services));

			var view = new View { Handler = handler };

			Assert.Same(customManager, view.GestureManagerForTesting?.GesturePlatformManager);
		}

		[Fact]
		public void GestureManagerExistsWhenFirstGestureChangeIsNotified()
		{
			var view = new View { Handler = new HandlerStub() };
			bool? hadManager = null;
			((INotifyCollectionChanged)view.GestureController.CompositeGestureRecognizers).CollectionChanged +=
				(s, e) => hadManager ??= view.GestureManagerForTesting is not null;

			view.GestureRecognizers.Add(new TapGestureRecognizer());

			Assert.True(hadManager);
		}

		[Fact]
		public void FactoryAddingGestureCreatesSingleManager()
		{
			var view = new View();
			int created = 0;
			var handler = new GestureProviderHandlerStub(() =>
			{
				created++;
				view.GestureRecognizers.Add(new TapGestureRecognizer());
				return Substitute.For<IGesturePlatformManager>();
			});

			view.Handler = handler;

			Assert.Equal(1, created);
			Assert.True(view.GestureManagerForTesting?.IsConnected);
		}

		[Fact]
		public void HandlerProvidedManagerExistsWhenHandlerChangedIsRaised()
		{
			var customManager = Substitute.For<IGesturePlatformManager>();
			var view = new View();
			IGesturePlatformManager managerInHandlerChanged = null;
			view.HandlerChanged += (s, e) => managerInHandlerChanged = view.GestureManagerForTesting?.GesturePlatformManager;

			view.Handler = new GestureProviderHandlerStub(customManager);

			Assert.Same(customManager, managerInHandlerChanged);
		}

		class GestureProviderHandlerStub : HandlerStub, IGesturePlatformManagerProvider
		{
			readonly Func<IGesturePlatformManager> _createManager;

			public GestureProviderHandlerStub(IGesturePlatformManager manager) => _createManager = () => manager;

			public GestureProviderHandlerStub(Func<IGesturePlatformManager> createManager) => _createManager = createManager;

			public IGesturePlatformManager CreateGesturePlatformManager() => _createManager();
		}
	}
}
