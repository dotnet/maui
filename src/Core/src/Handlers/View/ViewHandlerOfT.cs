using System;
#if IOS || MACCATALYST
using PlatformView = UIKit.UIView;
#elif MONOANDROID
using Microsoft.Maui.Platform;
using PlatformView = Android.Views.View;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.FrameworkElement;
#elif !PLATFORM || (!IOS && !ANDROID)
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui.Handlers
{
	public abstract partial class ViewHandler<TVirtualView, TPlatformView> : ViewHandler, IViewHandler, IViewHandler<TVirtualView, TPlatformView>
		where TVirtualView : class, IView
#if PLATFORM || IOS || ANDROID || WINDOWS
		where TPlatformView : PlatformView
#else
		where TPlatformView : class
#endif
	{
		[HotReload.OnHotReload]
		internal static void OnHotReload()
		{
		}

		protected ViewHandler(IPropertyMapper mapper, CommandMapper? commandMapper = null)
			: base(mapper, commandMapper)
		{
		}

		public new TPlatformView PlatformView
		{
			get => (TPlatformView?)base.PlatformView ?? throw new InvalidOperationException($"PlatformView cannot be null here");
			private protected set => base.PlatformView = value;
		}

		public new TVirtualView VirtualView
		{
			get => (TVirtualView?)base.VirtualView ?? throw new InvalidOperationException($"VirtualView cannot be null here");
			private protected set => base.VirtualView = value;
		}

		IView? IViewHandler.VirtualView => base.VirtualView;

		IElement? IElementHandler.VirtualView => base.VirtualView;

		object? IElementHandler.PlatformView => base.PlatformView;

		public virtual void SetVirtualView(IView view)
		{
#if ANDROID
			var viewChanged = base.VirtualView != view;
			using var connecting = viewChanged ? new PlatformFocusTracker.ConnectingHandlerScope(this) : default;
#endif
			base.SetVirtualView(view);
#if ANDROID
			// App mappings can make the native view focusable during initialization.
			if (viewChanged)
				ViewHandler.RememberFocusableForFocusTracking(this);
#endif
		}

		public sealed override void SetVirtualView(IElement view) =>
			SetVirtualView((IView)view);

		public static Func<ViewHandler<TVirtualView, TPlatformView>, TPlatformView>? PlatformViewFactory { get; set; }

		protected abstract TPlatformView CreatePlatformView();

		protected virtual void ConnectHandler(TPlatformView platformView)
		{
		}

		protected virtual void DisconnectHandler(TPlatformView platformView)
		{
		}

		private protected override PlatformView OnCreatePlatformView()
		{
			return PlatformViewFactory?.Invoke(this) ?? CreatePlatformView();
		}

		private protected override void OnConnectHandler(PlatformView platformView) =>
			ConnectHandler((TPlatformView)platformView);

		private protected override void OnDisconnectHandler(PlatformView platformView) =>
			DisconnectHandler((TPlatformView)platformView);
	}
}