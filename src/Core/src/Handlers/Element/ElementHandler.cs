using System;
#if HANDLER_INSTRUMENTATION
using Microsoft.Maui.Diagnostics;
#endif

namespace Microsoft.Maui.Handlers
{
	public abstract partial class ElementHandler : IElementHandler, IElementHandlerStateExhibitor
	{
		public static IPropertyMapper<IElement, IElementHandler> ElementMapper = new PropertyMapper<IElement, IElementHandler>()
		{
		};

		public static CommandMapper<IElement, IElementHandler> ElementCommandMapper = new CommandMapper<IElement, IElementHandler>()
		{
		};

		internal readonly IPropertyMapper _defaultMapper;
		internal readonly CommandMapper? _commandMapper;
		internal IPropertyMapper _mapper;
		ElementHandlerState _handlerState;
		bool _isDisconnecting;

		ElementHandlerState IElementHandlerStateExhibitor.State => _handlerState;

		protected ElementHandler(IPropertyMapper mapper, CommandMapper? commandMapper = null)
		{
			_ = mapper ?? throw new ArgumentNullException(nameof(mapper));
			_defaultMapper = mapper;
			_mapper = _defaultMapper;
			_commandMapper = commandMapper;
		}

		public IMauiContext? MauiContext { get; private set; }

		public IServiceProvider? Services => MauiContext?.Services;

		public object? PlatformView { get; private protected set; }

		public IElement? VirtualView { get; private protected set; }

		public virtual void SetMauiContext(IMauiContext mauiContext) =>
			MauiContext = mauiContext;

		public virtual void SetVirtualView(IElement view)
		{
			_ = view ?? throw new ArgumentNullException(nameof(view));

			if (VirtualView == view)
			{
				return;
			}

#if HANDLER_INSTRUMENTATION
			using var setVirtualViewActivity = HandlerInstrumentation.Start("SetVirtualView", this, view);
#endif

			var oldVirtualView = VirtualView;

			bool setupPlatformView = oldVirtualView == null;

			VirtualView = view;
			if (PlatformView is null)
			{
				_handlerState = ElementHandlerState.Connecting;
#if HANDLER_INSTRUMENTATION
				using (HandlerInstrumentation.Start("CreatePlatformElement", this, view))
#endif
				{
					PlatformView = CreatePlatformElement();
				}
			}
			else
			{
				_handlerState = ElementHandlerState.Reconnecting;
			}

#if HANDLER_INSTRUMENTATION
			using (HandlerInstrumentation.Start("AssignHandler", this, view))
#endif
			{
				if (VirtualView.Handler != this)
				{
					VirtualView.Handler = this;
				}

				// We set the previous virtual view to null after setting it on the incoming virtual view.
				// This makes it easier for the incoming virtual view to have influence
				// on how the exchange of handlers happens.
				// We will just set the handler to null ourselves as a last resort cleanup
				if (oldVirtualView?.Handler != null)
				{
					oldVirtualView.Handler = null;
				}
			}

			if (setupPlatformView)
			{
#if HANDLER_INSTRUMENTATION
				using (HandlerInstrumentation.Start("ConnectHandler", this, view))
#endif
				{
					ConnectHandler(PlatformView);
				}
			}

#if HANDLER_INSTRUMENTATION
			using (HandlerInstrumentation.Start("ResolveMapper", this, view))
#endif
			{
				_mapper = _defaultMapper;

				if (VirtualView is IPropertyMapperView imv)
				{
					var map = imv.GetPropertyMapperOverrides();
					if (map is not null)
					{
						map.Chained = new[] { _defaultMapper };
						_mapper = map;
					}
				}
			}

#if HANDLER_INSTRUMENTATION
			using (HandlerInstrumentation.Start("UpdateProperties", this, view))
#endif
			{
				_mapper.UpdateProperties(this, VirtualView);
			}

			_handlerState = ElementHandlerState.Connected;
		}

		public virtual void UpdateValue(string property)
		{
			if (VirtualView == null)
				return;

#if ANDROID
			// Inline image cancellation can notify observers after the platform view has been cleared.
			if (_isDisconnecting && PlatformView is null && this is IImageHandler)
				return;
#endif

			_mapper?.UpdateProperty(this, VirtualView, property);
		}

		public virtual void Invoke(string command, object? args)
		{
			if (VirtualView == null)
				return;

			_commandMapper?.Invoke(this, VirtualView, command, args);
		}

		private protected abstract object OnCreatePlatformElement();

		object CreatePlatformElement() =>
			OnCreatePlatformElement();

		private protected abstract void OnConnectHandler(object platformView);

		void ConnectHandler(object platformView) =>
			OnConnectHandler(platformView);

		private protected abstract void OnDisconnectHandler(object platformView);

		void DisconnectHandler(object platformView, ViewExtensions.HandlerDisconnectTraversal? traversal)
		{
			OnDisconnectHandler(platformView);

			var oldVirtualView = VirtualView;
			// Do not clear the handler if the virtual view has already switched to a new one.
			if (oldVirtualView?.Handler == this)
				oldVirtualView.Handler = null;

			VirtualView = null;

			if (oldVirtualView is not null)
				OnDisconnected(oldVirtualView, traversal);
		}

		void IElementHandler.DisconnectHandler()
		{
			if (_isDisconnecting)
				return;

			if (PlatformView != null && VirtualView != null)
			{
				var traversal = ViewExtensions.GetDisconnectTraversal(this, VirtualView);
				_isDisconnecting = true;
				try
				{
					// OnDisconnecting can invoke user code that disconnects the same handler.
					// Keep the platform view available for mappings until the hook returns.
					OnDisconnecting();

					var oldPlatformView = PlatformView;
					PlatformView = null;
					DisconnectHandler(oldPlatformView, traversal);
				}
				finally
				{
					_isDisconnecting = false;
				}
			}

			_handlerState = ElementHandlerState.Disconnected;
		}

		// Runs while PlatformView is still set, so overrides can use it to unwind platform state.
		private protected virtual void OnDisconnecting()
		{
		}

		// Runs after the virtual view has released this handler.
		private protected virtual void OnDisconnected(IElement oldVirtualView, ViewExtensions.HandlerDisconnectTraversal? traversal)
		{
		}
	}
}
