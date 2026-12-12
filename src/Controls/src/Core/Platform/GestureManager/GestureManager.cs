#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls.Platform
{
	internal class GestureManager
	{
		readonly IControlsView _view;
		object? _containerView;
		object? _platformView;
		object? _handler;
		bool _didHaveWindow;
#if ANDROID
		INotifyCollectionChanged? _deferredRecognizers;
#endif

		public bool IsConnected => GesturePlatformManager != null;
		public IGesturePlatformManager? GesturePlatformManager { get; private set; }

		public GestureManager(IControlsView view)
		{
			_view = view;
			view.HandlerChanging += OnHandlerChanging;
			view.HandlerChanged += OnHandlerChanged;
			view.WindowChanged += OnWindowChanged;
			view.PlatformContainerViewChanged += OnPlatformContainerViewChanged;

			SetupGestureManager();
		}

		void OnPlatformContainerViewChanged(object? sender, EventArgs e) =>
			SetupGestureManager();

		void OnWindowChanged(object? sender, EventArgs e) =>
			SetupGestureManager();

		void OnHandlerChanged(object? sender, EventArgs e) =>
			SetupGestureManager();

		void OnHandlerChanging(object? sender, HandlerChangingEventArgs e) =>
			DisconnectGestures();

		void DisconnectGestures()
		{
#if ANDROID
			if (_deferredRecognizers is not null)
			{
				_deferredRecognizers.CollectionChanged -= OnDeferredRecognizersChanged;
				if (_view is VisualElement element)
					element.PropertyChanged -= OnDeferredElementPropertyChanged;

				_deferredRecognizers = null;
			}
#endif
			GesturePlatformManager?.Dispose();
			GesturePlatformManager = null;
			_handler = null;
			_didHaveWindow = false;
			_containerView = null;
			_platformView = null;
		}

		void SetupGestureManager()
		{
			var handler = _view.Handler;

			if (handler == null ||
				(_didHaveWindow && _view.Window == null))
			{
				DisconnectGestures();
				return;
			}

			if (_containerView != handler.ContainerView ||
				_platformView != handler.PlatformView ||
				_handler != handler)
			{
				DisconnectGestures();
			}

			// Already set up (or no-op attempted) for the current handler/view tuple.
			if (_handler is not null)
				return;

#if ANDROID
			GesturePlatformManager = NeedsGesturePlatformManager(handler) ? CreateGesturePlatformManager(handler) : null;
#else
			GesturePlatformManager = CreateGesturePlatformManager(handler);
#endif

			_handler = handler;
			_containerView = handler.ContainerView;
			_platformView = handler.PlatformView;
			_didHaveWindow = _view.Window != null;
		}

		IGesturePlatformManager? CreateGesturePlatformManager(IViewHandler handler)
		{
			// Prefer an application-registered factory (issue #33364: resolve via Services),
			// then a handler-scoped provider, then the default platform manager.
			var factory = GetOptionalGesturePlatformManagerFactory(handler.MauiContext?.Services);
			if (factory is not null)
			{
#if IOS || MACCATALYST
				if (RuntimeFeature.IsAccessibilityContentHierarchyEnabled)
					Microsoft.Maui.Platform.SemanticExtensions.NotifyHandlerLifecycleCallback();
#endif
				return factory.CreateGesturePlatformManager(handler)
					?? throw new InvalidOperationException($"{nameof(IGesturePlatformManagerFactory)}.{nameof(IGesturePlatformManagerFactory.CreateGesturePlatformManager)} cannot return null.");
			}

			if (handler is IGesturePlatformManagerProvider provider)
			{
				return provider.CreateGesturePlatformManager()
					?? throw new InvalidOperationException($"{nameof(IGesturePlatformManagerProvider)}.{nameof(IGesturePlatformManagerProvider.CreateGesturePlatformManager)} cannot return null.");
			}

#if IOS || MACCATALYST || WINDOWS
			// The Apple and Windows GesturePlatformManager implementations require an
			// IPlatformViewHandler. Skip them for custom/third-party handlers that use
			// a different platform-view contract and provide their own gesture handling. (#35044)
			if (handler is not IPlatformViewHandler)
			{
				handler.MauiContext?.CreateLogger<GestureManager>()?.LogDebug(
					"Skipping the built-in gesture manager because handler {HandlerType} does not implement IPlatformViewHandler.",
					handler.GetType());
				return null;
			}
#endif

			return new GesturePlatformManager(handler);
		}

#if ANDROID
		bool NeedsGesturePlatformManager(IViewHandler handler)
		{
			if (_view is not Element element ||
				element.GetCompositeGestureRecognizers() is not { Count: 0 } recognizers ||
				recognizers is not INotifyCollectionChanged observable)
			{
				return true;
			}

			if (handler is IGesturePlatformManagerProvider ||
				GetOptionalGesturePlatformManagerFactory(handler.MauiContext?.Services) is not null)
			{
				return true;
			}

			if (_deferredRecognizers is null)
			{
				// Subscribe at connection so native state updates before later subscribers.
				_deferredRecognizers = observable;
				observable.CollectionChanged += OnDeferredRecognizersChanged;
				if (element is VisualElement visualElement)
					visualElement.PropertyChanged += OnDeferredElementPropertyChanged;
			}

			return false;
		}

		void OnDeferredRecognizersChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			if (!ReferenceEquals(sender, _deferredRecognizers))
				return;

			if (GesturePlatformManager is GesturePlatformManager platformManager)
			{
				platformManager.UpdateGestureRecognizers();
				return;
			}

			if (_handler is not IViewHandler handler ||
				sender is not IList<IGestureRecognizer> { Count: > 0 })
			{
				return;
			}

			GesturePlatformManager = new GesturePlatformManager(handler, subscribeToElementChanges: false);
			_didHaveWindow |= _view.Window is not null;
			if (_view is View view)
			{
				view.AddOrRemoveControlsAccessibilityDelegate();
			}
		}

		void OnDeferredElementPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (_deferredRecognizers is not null && GesturePlatformManager is GesturePlatformManager platformManager)
				platformManager.UpdateProperty(e.PropertyName);
		}
#endif

		// Resolves the optional gesture factory. Uses the non-generic GetService with a cast
		// to return null on both unregistered services and type mismatches, without swallowing
		// genuine construction failures from the factory itself.
		static IGesturePlatformManagerFactory? GetOptionalGesturePlatformManagerFactory(IServiceProvider? services)
		{
			if (services is null)
				return null;

			return services.GetService(typeof(IGesturePlatformManagerFactory)) as IGesturePlatformManagerFactory;
		}
	}
}
