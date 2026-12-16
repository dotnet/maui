using System;
using System.Threading.Tasks;
using Android.Content;
using AndroidX.SwipeRefreshLayout.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class RefreshViewTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeRefreshDefersCommandAndIgnoresDisconnectedHandler(bool disconnect)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<RefreshView, CallbackRefreshViewHandler>()));
			var executed = 0;
			var refreshView = new RefreshView { Command = new Command(() => executed++) };

			await CreateHandlerAndAddToWindow<CallbackRefreshViewHandler>(refreshView, async handler =>
			{
				var nativeView = Assert.IsType<CallbackRefreshLayout>(handler.PlatformView);
				nativeView.RaiseRefresh();
				Assert.Equal(0, executed);

				if (disconnect)
					((IElementHandler)handler).DisconnectHandler();

				var posted = new TaskCompletionSource();
				nativeView.Post(() => posted.SetResult());
				await posted.Task.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Equal(disconnect ? 0 : 1, executed);
			});
		}

		class CallbackRefreshViewHandler : RefreshViewHandler
		{
			protected override MauiSwipeRefreshLayout CreatePlatformView() => new CallbackRefreshLayout(Context);
		}

		class CallbackRefreshLayout(Context context) : MauiSwipeRefreshLayout(context)
		{
			SwipeRefreshLayout.IOnRefreshListener _listener;

			public override void SetOnRefreshListener(SwipeRefreshLayout.IOnRefreshListener listener)
			{
				base.SetOnRefreshListener(listener);
				_listener = listener;
			}

			public void RaiseRefresh() => _listener.OnRefresh();
		}
	}
}
