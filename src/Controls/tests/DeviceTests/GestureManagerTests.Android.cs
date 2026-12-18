using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class GestureManagerTests
	{
		[Fact]
		public async Task DisablingViewWithLateTapUpdatesNativeStateBeforePropertyChangedObservers()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new BoxView();
				var handler = CreateHandler<BoxViewHandler>(view);
				var platformView = handler.PlatformView;
				platformView.ContextClickable = false;

				bool? contextClickableOnDisable = null;
				view.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName == VisualElement.IsEnabledProperty.PropertyName && !view.IsEnabled)
						contextClickableOnDisable = platformView.ContextClickable;
				};

				view.GestureRecognizers.Add(new TapGestureRecognizer());
				Assert.True(platformView.ContextClickable);

				view.IsEnabled = false;
				Assert.Equal(false, contextClickableOnDisable);
			});
		}

		[Fact]
		public async Task EmptyViewUsesCustomGestureManagerFactoryOnConnect()
		{
			var factory = new GestureManagerFactory();
			EnsureHandlerCreated(builder => builder.Services.AddSingleton<IGesturePlatformManagerFactory>(factory));

			await InvokeOnMainThreadAsync(() =>
			{
				var view = new BoxView();
				var handler = CreateHandler<BoxViewHandler>(view);

				Assert.Empty(((IGestureController)view).CompositeGestureRecognizers);
				Assert.Same(handler, factory.Handler);
				Assert.Same(factory.CreatedManager, GetInstalledManager(view));
			});
		}

		[Fact]
		public async Task EmptyViewUsesHandlerGestureManagerProviderOnConnect()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new BoxView();
				var handler = CreateHandler<GestureManagerProviderHandler>(view);

				Assert.Empty(((IGestureController)view).CompositeGestureRecognizers);
				Assert.NotNull(handler.CreatedManager);
				Assert.Same(handler.CreatedManager, GetInstalledManager(view));
			});
		}

		static IGesturePlatformManager GetInstalledManager(BoxView view)
		{
			var field = typeof(Controls.View).GetField("_gestureManager", BindingFlags.Instance | BindingFlags.NonPublic);
			return Assert.IsType<GestureManager>(field?.GetValue(view)).GesturePlatformManager;
		}

		sealed class GestureManagerFactory : IGesturePlatformManagerFactory
		{
			public IViewHandler Handler { get; private set; }
			public IGesturePlatformManager CreatedManager { get; private set; }

			public IGesturePlatformManager CreateGesturePlatformManager(IViewHandler handler)
			{
				Handler = handler;
				return CreatedManager = new CustomGestureManager();
			}
		}

		sealed class GestureManagerProviderHandler : BoxViewHandler, IGesturePlatformManagerProvider
		{
			public IGesturePlatformManager CreatedManager { get; private set; }

			public IGesturePlatformManager CreateGesturePlatformManager() =>
				CreatedManager = new CustomGestureManager();
		}

		sealed class CustomGestureManager : IGesturePlatformManager
		{
			public void Dispose() { }
		}
	}
}
