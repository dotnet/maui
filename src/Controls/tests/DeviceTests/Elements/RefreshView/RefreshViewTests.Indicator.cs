using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class RefreshViewTests
	{
		void SetupIndicatorBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<RefreshView, RefreshViewHandler>();
					handlers.AddHandler<ScrollView, ScrollViewHandler>();
					handlers.AddHandler<Layout, LayoutHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});
		}

		static RefreshView CreateRefreshView(bool withIndicator)
		{
			var refreshView = new RefreshView
			{
				Content = new ScrollView { Content = new VerticalStackLayout { new Label { Text = "Content" } } },
			};

			if (withIndicator)
				refreshView.IndicatorTemplate = new DataTemplate(() => new Grid { HeightRequest = 40, Children = { new Label { Text = "Indicator" } } });

			return refreshView;
		}

		[Theory(DisplayName = "RefreshView and its indicator are collected after removal")]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		[InlineData(true, false)]
		public async Task RefreshViewDoesNotLeak(bool withIndicator, bool disconnectHandler)
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				// The parent stays attached and alive while collecting, so a removed child it still roots is caught.
				var layout = new Grid();

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					var references = await AddAndRemoveRefreshView(layout, withIndicator, disconnectHandler);

					await AssertionExtensions.WaitForGC(references);
				});

				GC.KeepAlive(layout);
			});
		}

		// Kept out of the test method so no locals keep the views rooted while collecting.
		[MethodImpl(MethodImplOptions.NoInlining)]
		async Task<WeakReference[]> AddAndRemoveRefreshView(Grid layout, bool withIndicator, bool disconnectHandler)
		{
			var references = new List<WeakReference>();
			var refreshView = CreateRefreshView(withIndicator);
			layout.Add(refreshView);

			await AssertIndicatorShownAsync(refreshView, withIndicator);

			var refreshHandler = refreshView.Handler;
			var platformView = refreshHandler.PlatformView;
			references.Add(new(refreshView));
			references.Add(new(refreshHandler));
			references.Add(new(platformView));

#if ANDROID || IOS || MACCATALYST || WINDOWS
			if (withIndicator)
			{
				var indicator = refreshView.IndicatorView;
				references.Add(new(indicator));
				references.Add(new(indicator.Handler));
				references.Add(new(indicator.Handler.PlatformView));
				references.Add(new(GetIndicatorHost(refreshView)));
			}
#endif

			layout.Remove(refreshView);
			if (disconnectHandler)
				refreshHandler.DisconnectHandler();

			Assert.Empty(layout);
			AssertRemovedFromPlatformParent(platformView);

			return references.ToArray();
		}

#if ANDROID || IOS || MACCATALYST || WINDOWS
		[Fact(DisplayName = "Programmatic refresh reports Refreshing then Idle to the indicator")]
		public async Task ProgrammaticRefreshUpdatesIndicatorState()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: true);
				var layout = new Grid { refreshView };

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					await AssertIndicatorShownAsync(refreshView, expected: true);

					refreshView.IsRefreshing = true;
					await WaitForIndicatorState(refreshView, RefreshIndicatorState.Refreshing, "Refreshing was not reported");

					refreshView.IsRefreshing = false;
					await WaitForIndicatorState(refreshView, RefreshIndicatorState.Idle, "Idle was not reported after refreshing stopped");
				});
			});
		}

		[Fact(DisplayName = "Indicator is re-measured when its content grows")]
		public async Task IndicatorIsRemeasuredWhenContentGrows()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: false);
				refreshView.IndicatorTemplate = new DataTemplate(() => new Grid { Children = { new Label { Text = "Pull" } } });
				var layout = new Grid { refreshView };
				// Page content is laid out with fixed constraints; that used to stop iOS from re-measuring the indicator.
				refreshView.ComputedConstraint = LayoutConstraint.Fixed;

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					await AssertIndicatorShownAsync(refreshView, expected: true);
					var indicator = refreshView.IndicatorView;
					Assert.Equal(LayoutConstraint.Fixed, refreshView.ComputedConstraint);
					Assert.Equal(LayoutConstraint.None, indicator.ComputedConstraint);
					// The iOS host arranges the indicator at its desired size; Android stretches it to the host width,
					// so check the measured size on the other platforms.
#if IOS || MACCATALYST
					double GetWidth() => indicator.Width;
#else
					double GetWidth() => indicator.DesiredSize.Width;
#endif
					await AssertEventually(() => GetWidth() > 0, message: "The indicator was not laid out");
					var initialWidth = GetWidth();

					((Label)((Grid)indicator).Children[0]).Text = "Pull to refresh the content of this page";

					await AssertEventually(() => GetWidth() > initialWidth + 20,
						message: $"The indicator was not re-measured: width={GetWidth()} desired={indicator.DesiredSize.Width} initial={initialWidth}");
				});
			});
		}

		static async Task WaitForIndicatorState(RefreshView refreshView, RefreshIndicatorState expected, string message)
		{
			var context = refreshView.IndicatorContext;
			var deadline = DateTime.UtcNow.AddSeconds(3);
			while (context.State != expected && DateTime.UtcNow < deadline)
				await Task.Delay(50);

			Assert.True(context.State == expected, $"{message}: state={context.State} progress={context.Progress} {GetPlatformDiagnostics(refreshView)}");
		}

		[Fact(DisplayName = "Handler reuse moves the indicator to the new RefreshView")]
		public async Task HandlerReuseMovesIndicatorToNewRefreshView()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var first = CreateRefreshView(withIndicator: true);
				var second = CreateRefreshView(withIndicator: true);
				var layout = new Grid { first };

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					await AssertIndicatorShownAsync(first, expected: true);
					var handler = (RefreshViewHandler)first.Handler;
					var firstIndicator = first.IndicatorView;

					handler.SetVirtualView(second);

					Assert.Null(first.Handler);
					Assert.Same(handler, second.Handler);
					Assert.Null(firstIndicator.Handler);
					await AssertIndicatorShownAsync(second, expected: true);

					second.IsRefreshing = true;
					await WaitForIndicatorState(second, RefreshIndicatorState.Refreshing, "The reused handler did not report Refreshing to the new RefreshView");
					Assert.Equal(RefreshIndicatorState.Idle, first.IndicatorContext.State);

					second.IsRefreshing = false;
					await WaitForIndicatorState(second, RefreshIndicatorState.Idle, "The reused handler did not report Idle after refreshing stopped");
				});
			});
		}

		[Fact(DisplayName = "Disconnecting and reconnecting the handler restores and reattaches the indicator")]
		public async Task ReconnectingHandlerReattachesIndicator()
		{
			SetupIndicatorBuilder();

#if WINDOWS
			// This test uses separate window attachments with fresh content because reattaching a RefreshView
			// within the same window can crash WinUI, even with no template.
			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: true);
				var oldLayout = new Grid { refreshView };
				RefreshViewHandler oldHandler = null;
				object oldPlatformView = null;

				await AttachAndRun<LayoutHandler>(oldLayout, async _ =>
				{
					await AssertIndicatorShownAsync(refreshView, expected: true);
					oldHandler = (RefreshViewHandler)refreshView.Handler;
					oldPlatformView = oldHandler.PlatformView;
				});

				oldLayout.Remove(refreshView);
				((IElementHandler)oldHandler).DisconnectHandler();

				Assert.Null(refreshView.Handler);
				Assert.Null(refreshView.IndicatorView.Handler);
				Assert.Equal(RefreshIndicatorState.Idle, refreshView.IndicatorContext.State);
				AssertNativeIndicatorRestored(oldPlatformView);

				refreshView.Content = new ScrollView { Content = new VerticalStackLayout { new Label { Text = "Content" } } };
				var newLayout = new Grid { refreshView };

				// Attaching the RefreshView again creates a new handler and platform view and reattaches the indicator.
				await AttachAndRun<LayoutHandler>(newLayout, async _ =>
				{
					Assert.NotNull(refreshView.Handler);
					Assert.NotSame(oldHandler, refreshView.Handler);
					await AssertIndicatorShownAsync(refreshView, expected: true);

					refreshView.IsRefreshing = true;
					await WaitForIndicatorState(refreshView, RefreshIndicatorState.Refreshing, "The reconnected handler did not report Refreshing");
					refreshView.IsRefreshing = false;
					await WaitForIndicatorState(refreshView, RefreshIndicatorState.Idle, "The reconnected handler did not return to Idle");
				});
			});
#else
			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: true);
				var layout = new Grid { refreshView };

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					await AssertIndicatorShownAsync(refreshView, expected: true);
					var oldHandler = (RefreshViewHandler)refreshView.Handler;
					var oldPlatformView = oldHandler.PlatformView;

					layout.Remove(refreshView);
					((IElementHandler)oldHandler).DisconnectHandler();

					Assert.Null(refreshView.Handler);
					Assert.Null(refreshView.IndicatorView.Handler);
					Assert.Equal(RefreshIndicatorState.Idle, refreshView.IndicatorContext.State);
					AssertNativeIndicatorRestored(oldPlatformView);

					// Adding the RefreshView back creates a new handler and platform view and reattaches the indicator.
					layout.Add(refreshView);
					Assert.NotNull(refreshView.Handler);
					Assert.NotSame(oldHandler, refreshView.Handler);
					await AssertIndicatorShownAsync(refreshView, expected: true);

					refreshView.IsRefreshing = true;
					await WaitForIndicatorState(refreshView, RefreshIndicatorState.Refreshing, "The reconnected handler did not report Refreshing");
					refreshView.IsRefreshing = false;
				});
			});
#endif
		}

		[Fact(DisplayName = "Removing the indicator template restores the platform indicator")]
		public async Task RemovingIndicatorTemplateRestoresPlatformIndicator()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: false);
				var layout = new Grid { refreshView };

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					var platformView = refreshView.Handler.PlatformView;
					var nativeState = CaptureNativeIndicatorState(platformView);

					refreshView.IndicatorTemplate = new DataTemplate(() => new Label { Text = "Indicator" });
					await AssertIndicatorShownAsync(refreshView, expected: true);
					AssertNativeIndicatorHidden(platformView, nativeState);
					var indicator = refreshView.IndicatorView;

					refreshView.IndicatorTemplate = null;

					Assert.Null(refreshView.IndicatorView);
					Assert.Null(indicator.Handler);
					await AssertIndicatorShownAsync(refreshView, expected: false);
					AssertNativeIndicatorStateEqual(platformView, nativeState);
				});
			});
		}

		[Theory(DisplayName = "Template code that changes the template while the indicator is created wins")]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task ChangingTemplateWhileIndicatorIsCreated(bool replace, bool setBeforeHandler)
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: false);
				var replacement = new DataTemplate(() => new Label { Text = "Replacement" });
				Label removed = null;
				var template = new DataTemplate(() =>
				{
					var label = removed = new Label { Text = "Removed" };
					label.HandlerChanged += (_, _) =>
					{
						if (label.Handler is not null && refreshView.IndicatorView == label)
							refreshView.IndicatorTemplate = replace ? replacement : null;
					};
					return label;
				});

				// Before the handler exists the indicator is connected from HandlerChanged rather than from the
				// IndicatorTemplate setter, so the template change inside the indicator's HandlerChanged runs immediately.
				if (setBeforeHandler)
					refreshView.IndicatorTemplate = template;

				var layout = new Grid { refreshView };

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					var platformView = refreshView.Handler.PlatformView;
					var nativeState = setBeforeHandler ? null : CaptureNativeIndicatorState(platformView);

					if (!setBeforeHandler)
						refreshView.IndicatorTemplate = template;

					Assert.NotNull(removed);
					Assert.Null(removed.Handler);
					Assert.Null(removed.Parent);

					if (replace)
					{
						Assert.Equal("Replacement", Assert.IsType<Label>(refreshView.IndicatorView).Text);
						await AssertIndicatorShownAsync(refreshView, expected: true);
					}
					else
					{
						Assert.Null(refreshView.IndicatorView);
						await AssertIndicatorShownAsync(refreshView, expected: false);
						if (nativeState is not null)
							AssertNativeIndicatorStateEqual(platformView, nativeState);
					}
				});
			});
		}
#endif

#if ANDROID
		[Theory(DisplayName = "Clearing the indicator from Loaded during handler reuse restores the Android spinner")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HandlerReuseClearingIndicatorFromLoadedRestoresSpinner(bool hadIndicator)
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var first = CreateRefreshView(withIndicator: hadIndicator);
				var second = CreateRefreshView(withIndicator: false);
				var layout = new Grid { first };

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					await AssertIndicatorShownAsync(first, expected: hadIndicator);
					var handler = (RefreshViewHandler)first.Handler;
					var platformView = handler.PlatformView;
					await AssertEventually(() => platformView.IsAttachedToWindow);

					MauiRefreshIndicatorHost loadedHost = null;
					var indicator = new Label { Text = "Clears on load" };
					indicator.Loaded += (_, _) =>
					{
						loadedHost = platformView.IndicatorHost;
						second.IndicatorTemplate = null;
					};
					second.IndicatorTemplate = new DataTemplate(() => indicator);

					handler.SetVirtualView(second);

					Assert.Same(handler, second.Handler);
					Assert.Null(second.IndicatorTemplate);
					Assert.Null(indicator.Handler);
					Assert.NotNull(loadedHost);
					Assert.Null(loadedHost.Parent);
					AssertNativeIndicatorRestored(platformView);
				});
			});
		}

		static object GetIndicatorHost(RefreshView refreshView) =>
			((MauiSwipeRefreshLayout)refreshView.Handler.PlatformView).IndicatorHost;

		static async Task AssertIndicatorShownAsync(RefreshView refreshView, bool expected)
		{
			var layout = (MauiSwipeRefreshLayout)refreshView.Handler.PlatformView;
			if (!expected)
			{
				AssertNativeIndicatorRestored(layout);
				return;
			}

			var host = layout.IndicatorHost;
			Assert.NotNull(host);
			Assert.Same(refreshView.IndicatorView.Handler.PlatformView, host.IndicatorPlatformView);
			Assert.Equal(0f, layout.CircleImageView.Alpha);
			await AssertEventually(() => host.Parent is not null, message: "The indicator host was not added to the overlay");
		}

		static void AssertNativeIndicatorRestored(object platformView)
		{
			var layout = (MauiSwipeRefreshLayout)platformView;
			Assert.Null(layout.IndicatorHost);
			Assert.Equal(1f, layout.CircleImageView.Alpha);
		}
		static string GetPlatformDiagnostics(RefreshView refreshView) => string.Empty;

		static void AssertRemovedFromPlatformParent(object platformView) =>
			Assert.Null(((global::Android.Views.View)platformView).Parent);

		static object CaptureNativeIndicatorState(object platformView)
		{
			var alpha = ((MauiSwipeRefreshLayout)platformView).CircleImageView.Alpha;
			Assert.Equal(1f, alpha);
			return alpha;
		}

		static void AssertNativeIndicatorHidden(object platformView, object state) =>
			Assert.Equal(0f, ((MauiSwipeRefreshLayout)platformView).CircleImageView.Alpha);

		static void AssertNativeIndicatorStateEqual(object platformView, object state) =>
			Assert.Equal((float)state, ((MauiSwipeRefreshLayout)platformView).CircleImageView.Alpha);
#elif IOS || MACCATALYST
		static object GetIndicatorHost(RefreshView refreshView) =>
			((MauiRefreshView)refreshView.Handler.PlatformView).IndicatorHost;

		static async Task AssertIndicatorShownAsync(RefreshView refreshView, bool expected)
		{
			var platformView = (MauiRefreshView)refreshView.Handler.PlatformView;
			if (!expected)
			{
				AssertNativeIndicatorRestored(platformView);
				return;
			}

			var host = platformView.IndicatorHost;
			Assert.NotNull(host);
			Assert.Same(refreshView.IndicatorView.Handler.PlatformView, host.IndicatorPlatformView);
			Assert.Same(platformView.RefreshControl, host.Superview);
			await AssertEventually(() => host.Window is not null, message: "The indicator host is not in a window");
		}

		static string GetPlatformDiagnostics(RefreshView refreshView)
		{
			var platformView = (MauiRefreshView)refreshView.Handler.PlatformView;
			var control = platformView.RefreshControl;
			var scrollView = control.Superview as UIKit.UIScrollView;
			return $"control={control.Frame} refreshing={control.Refreshing} hidden={control.Hidden} alpha={control.Alpha} offset={scrollView?.ContentOffset} inset={scrollView?.AdjustedContentInset} host={platformView.IndicatorHost?.Frame}";
		}

		static void AssertNativeIndicatorRestored(object platformView)
		{
			var refreshView = (MauiRefreshView)platformView;
			Assert.Null(refreshView.IndicatorHost);
			Assert.DoesNotContain(refreshView.RefreshControl.Subviews, subview => subview is MauiRefreshIndicatorHost);
		}

		static void AssertRemovedFromPlatformParent(object platformView) =>
			Assert.Null(((UIKit.UIView)platformView).Superview);

		static object CaptureNativeIndicatorState(object platformView)
		{
			var control = ((MauiRefreshView)platformView).RefreshControl;
			control.LayoutIfNeeded();
			var state = new List<(UIKit.UIView View, bool Hidden)>();
			foreach (var subview in control.Subviews)
				state.Add((subview, subview.Hidden));

			Assert.Contains(state, s => !s.Hidden);
			return state;
		}

		static void AssertNativeIndicatorHidden(object platformView, object state)
		{
			foreach (var (view, _) in (List<(UIKit.UIView View, bool Hidden)>)state)
				Assert.True(view.Hidden, $"Native refresh content {view.GetType().Name} is still visible");
		}

		static void AssertNativeIndicatorStateEqual(object platformView, object state)
		{
			var control = ((MauiRefreshView)platformView).RefreshControl;
			foreach (var (view, hidden) in (List<(UIKit.UIView View, bool Hidden)>)state)
			{
				Assert.Same(control, view.Superview);
				Assert.True(hidden == view.Hidden, $"Native refresh content {view.GetType().Name} Hidden={view.Hidden}, expected {hidden}");
			}
		}
#elif WINDOWS
		[Fact]
		public async Task RemovingIndicatorWhileRestoringOldVisualizerKeepsReplacementContent()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: false);
				await AttachAndRun<LayoutHandler>(new Grid { refreshView }, async _ =>
				{
					var container = (Microsoft.UI.Xaml.Controls.RefreshContainer)refreshView.Handler.PlatformView;
					await AssertEventually(() => container.Visualizer?.Content is not null);
					var original = container.Visualizer;
					var originalContent = original.Content;
					var replacementContent = new Microsoft.UI.Xaml.Controls.SymbolIcon(Microsoft.UI.Xaml.Controls.Symbol.Refresh);
					var replacement = new Microsoft.UI.Xaml.Controls.RefreshVisualizer { Content = replacementContent };

					refreshView.IndicatorTemplate = new DataTemplate(() => new Label { Text = "Indicator" });
					await AssertIndicatorShownAsync(refreshView, expected: true);
					var host = MauiRefreshIndicatorHost.GetHost(container);
					var contentProperty = Microsoft.UI.Xaml.Controls.RefreshVisualizer.ContentProperty;
					var token = original.RegisterPropertyChangedCallback(contentProperty, (_, _) =>
					{
						if (ReferenceEquals(original.Content, originalContent))
							refreshView.IndicatorTemplate = null;
					});

					try
					{
						container.Visualizer = replacement;
					}
					finally
					{
						original.UnregisterPropertyChangedCallback(contentProperty, token);
					}

					Assert.Null(refreshView.IndicatorTemplate);
					Assert.Null(MauiRefreshIndicatorHost.GetHost(container));
					Assert.Null(host.Visualizer);
					Assert.Same(originalContent, original.Content);
					Assert.Same(replacementContent, replacement.Content);
				});
			});
		}

		[Fact]
		public async Task RemovingIndicatorFromVisualizerContentCallbackDoesNotLeaveCallbacks()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: false);
				await AttachAndRun<LayoutHandler>(new Grid { refreshView }, async _ =>
				{
					var container = (Microsoft.UI.Xaml.Controls.RefreshContainer)refreshView.Handler.PlatformView;
					await AssertEventually(() => container.Visualizer?.Content is not null);
					var visualizer = container.Visualizer;
					var original = visualizer.Content;
					var contentProperty = Microsoft.UI.Xaml.Controls.RefreshVisualizer.ContentProperty;
					var detachedHosts = new List<MauiRefreshIndicatorHost>();
					var token = visualizer.RegisterPropertyChangedCallback(contentProperty, (_, _) =>
					{
						if (visualizer.Content is MauiRefreshIndicatorHost host)
						{
							detachedHosts.Add(host);
							refreshView.IndicatorTemplate = null;
						}
					});

					try
					{
						for (int i = 0; i < 3; i++)
						{
							refreshView.IndicatorTemplate = new DataTemplate(() => new Label { Text = "Indicator" });
							Assert.Same(original, visualizer.Content);
							Assert.Null(refreshView.IndicatorView);
							Assert.Null(MauiRefreshIndicatorHost.GetHost(container));
						}
					}
					finally
					{
						visualizer.UnregisterPropertyChangedCallback(contentProperty, token);
					}

					Assert.Equal(3, detachedHosts.Count);
					foreach (var host in detachedHosts)
						Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(host).Opacity = 0.25f;

					var orientation = visualizer.Orientation;
					visualizer.Orientation = orientation == Microsoft.UI.Xaml.Controls.RefreshVisualizerOrientation.Normal
						? Microsoft.UI.Xaml.Controls.RefreshVisualizerOrientation.Auto
						: Microsoft.UI.Xaml.Controls.RefreshVisualizerOrientation.Normal;
					foreach (var host in detachedHosts)
						Assert.Equal(0.25f, Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(host).Opacity);

					container.RequestRefresh();
					try
					{
						await AssertEventually(() => refreshView.IsRefreshing &&
							visualizer.State == Microsoft.UI.Xaml.Controls.RefreshVisualizerState.Refreshing);
						foreach (var host in detachedHosts)
							Assert.Equal(0.25f, Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(host).Opacity);
					}
					finally
					{
						refreshView.IsRefreshing = false;
					}
				});
			});
		}

		[Fact]
		public async Task ClearingIndicatorRestoresVisualizerContentStyle()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: false);
				await AttachAndRun<LayoutHandler>(new Grid { refreshView }, async _ =>
				{
					var container = (Microsoft.UI.Xaml.Controls.RefreshContainer)refreshView.Handler.PlatformView;
					await AssertEventually(() => container.Visualizer is not null);
					var contentProperty = Microsoft.UI.Xaml.Controls.RefreshVisualizer.ContentProperty;
					var original = new Microsoft.UI.Xaml.Controls.SymbolIcon(Microsoft.UI.Xaml.Controls.Symbol.Refresh);
					var updated = new Microsoft.UI.Xaml.Controls.SymbolIcon(Microsoft.UI.Xaml.Controls.Symbol.Refresh);
					var visualizer = new Microsoft.UI.Xaml.Controls.RefreshVisualizer { Style = ContentStyle(original) };
					container.Visualizer = visualizer;
					await AssertEventually(() => ReferenceEquals(original, visualizer.Content));
					Assert.Equal(Microsoft.UI.Xaml.DependencyProperty.UnsetValue, visualizer.ReadLocalValue(contentProperty));

					refreshView.IndicatorTemplate = new DataTemplate(() => new Label { Text = "Indicator" });
					await AssertIndicatorShownAsync(refreshView, expected: true);

					visualizer.Style = ContentStyle(updated);
					refreshView.IndicatorTemplate = null;
					await AssertEventually(() => ReferenceEquals(updated, visualizer.Content),
						message: "The indicator override masked the current visualizer style");
					Assert.Equal(Microsoft.UI.Xaml.DependencyProperty.UnsetValue, visualizer.ReadLocalValue(contentProperty));

					var later = new Microsoft.UI.Xaml.Controls.SymbolIcon(Microsoft.UI.Xaml.Controls.Symbol.Refresh);
					visualizer.Style = ContentStyle(later);
					await AssertEventually(() => ReferenceEquals(later, visualizer.Content),
						message: "The restored visualizer content stopped following style changes");
				});
			});

			static Microsoft.UI.Xaml.Style ContentStyle(Microsoft.UI.Xaml.UIElement content) =>
				new(typeof(Microsoft.UI.Xaml.Controls.RefreshVisualizer))
				{
					Setters = { new Microsoft.UI.Xaml.Setter(Microsoft.UI.Xaml.Controls.RefreshVisualizer.ContentProperty, content) }
				};
		}

		[Fact]
		public async Task ClearingIndicatorRestoresVisualizerContentBinding()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: false);
				await AttachAndRun<LayoutHandler>(new Grid { refreshView }, async _ =>
				{
					var container = (Microsoft.UI.Xaml.Controls.RefreshContainer)refreshView.Handler.PlatformView;
					await AssertEventually(() => container.Visualizer is not null);
					var visualizer = container.Visualizer;
					var original = new Microsoft.UI.Xaml.Controls.SymbolIcon(Microsoft.UI.Xaml.Controls.Symbol.Refresh);
					var source = new Microsoft.UI.Xaml.Controls.Border { Tag = original };
					visualizer.SetBinding(Microsoft.UI.Xaml.Controls.RefreshVisualizer.ContentProperty, new Microsoft.UI.Xaml.Data.Binding
					{
						Source = source,
						Path = new Microsoft.UI.Xaml.PropertyPath(nameof(source.Tag)),
						Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay
					});
					await AssertEventually(() => ReferenceEquals(original, visualizer.Content));

					refreshView.IndicatorTemplate = new DataTemplate(() => new Label { Text = "Indicator" });
					await AssertIndicatorShownAsync(refreshView, expected: true);

					var updated = new Microsoft.UI.Xaml.Controls.SymbolIcon(Microsoft.UI.Xaml.Controls.Symbol.Refresh);
					source.Tag = updated;
					refreshView.IndicatorTemplate = null;
					await AssertEventually(() => ReferenceEquals(updated, visualizer.Content),
						message: "The restored visualizer binding did not read the current source value");

					source.Tag = original;
					await AssertEventually(() => ReferenceEquals(original, visualizer.Content),
						message: "The restored visualizer binding stopped receiving source updates");
				});
			});
		}

		[Fact]
		public async Task ReplacingVisualizerMovesIndicatorAndRestoresOriginalContent()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: false);
				await AttachAndRun<LayoutHandler>(new Grid { refreshView }, async _ =>
				{
					var container = (Microsoft.UI.Xaml.Controls.RefreshContainer)refreshView.Handler.PlatformView;
					await AssertEventually(() => container.Visualizer is not null);
					var original = container.Visualizer;
					var originalContent = new Microsoft.UI.Xaml.Controls.SymbolIcon(Microsoft.UI.Xaml.Controls.Symbol.Refresh);
					original.Content = originalContent;
					refreshView.IndicatorTemplate = new DataTemplate(() => new Label { Text = "Indicator" });
					await AssertIndicatorShownAsync(refreshView, expected: true);

					var replacementContent = new Microsoft.UI.Xaml.Controls.SymbolIcon(Microsoft.UI.Xaml.Controls.Symbol.Refresh);
					var replacement = new Microsoft.UI.Xaml.Controls.RefreshVisualizer { Content = replacementContent };
					container.Visualizer = replacement;
					await AssertIndicatorShownAsync(refreshView, expected: true);
					Assert.Same(originalContent, original.Content);

					refreshView.IsRefreshing = true;
					await WaitForIndicatorState(refreshView, RefreshIndicatorState.Refreshing, "The replacement visualizer did not report Refreshing");
					refreshView.IsRefreshing = false;
					await WaitForIndicatorState(refreshView, RefreshIndicatorState.Idle, "The replacement visualizer did not return to Idle");

					container.Visualizer = original;
					await AssertIndicatorShownAsync(refreshView, expected: true);
					Assert.Same(replacementContent, replacement.Content);

					refreshView.IndicatorTemplate = null;
					Assert.Same(originalContent, original.Content);
					container.Visualizer = replacement;
					Assert.Same(replacementContent, replacement.Content);
				});
			});
		}

		static object GetIndicatorHost(RefreshView refreshView) =>
			MauiRefreshIndicatorHost.GetHost((Microsoft.UI.Xaml.Controls.RefreshContainer)refreshView.Handler.PlatformView);

		static async Task AssertIndicatorShownAsync(RefreshView refreshView, bool expected)
		{
			var container = (Microsoft.UI.Xaml.Controls.RefreshContainer)refreshView.Handler.PlatformView;
			if (!expected)
			{
				AssertNativeIndicatorRestored(container);
				return;
			}

			var host = MauiRefreshIndicatorHost.GetHost(container);
			Assert.NotNull(host);
			Assert.Same(refreshView.IndicatorView.Handler.ContainerView ?? refreshView.IndicatorView.Handler.PlatformView, host.IndicatorPlatformView);
			await AssertEventually(() => ReferenceEquals(container.Visualizer?.Content, host), message: "The indicator host is not the visualizer content");
			Assert.Same(container.Visualizer, host.Visualizer);
		}

		static string GetPlatformDiagnostics(RefreshView refreshView)
		{
			var container = (Microsoft.UI.Xaml.Controls.RefreshContainer)refreshView.Handler.PlatformView;
			return $"visualizer={container.Visualizer?.State} content={container.Visualizer?.Content?.GetType().Name}";
		}

		static void AssertNativeIndicatorRestored(object platformView)
		{
			var container = (Microsoft.UI.Xaml.Controls.RefreshContainer)platformView;
			Assert.Null(MauiRefreshIndicatorHost.GetHost(container));
			Assert.False(container.Visualizer?.Content is MauiRefreshIndicatorHost, "The visualizer still shows the custom indicator");
		}

		static void AssertRemovedFromPlatformParent(object platformView) =>
			Assert.Null(((Microsoft.UI.Xaml.FrameworkElement)platformView).Parent);

		static object CaptureNativeIndicatorState(object platformView)
		{
			var visualizer = ((Microsoft.UI.Xaml.Controls.RefreshContainer)platformView).Visualizer;
			Assert.NotNull(visualizer);
			// Box with the exact tuple type the helpers unbox; (RefreshVisualizer, UIElement) would not unbox to it.
			return ((Microsoft.UI.Xaml.Controls.RefreshVisualizer, object))(visualizer, visualizer.Content);
		}

		static void AssertNativeIndicatorHidden(object platformView, object state)
		{
			var (visualizer, _) = ((Microsoft.UI.Xaml.Controls.RefreshVisualizer, object))state;
			Assert.Same(visualizer, ((Microsoft.UI.Xaml.Controls.RefreshContainer)platformView).Visualizer);
			Assert.IsType<MauiRefreshIndicatorHost>(visualizer.Content);
		}

		static void AssertNativeIndicatorStateEqual(object platformView, object state)
		{
			var (visualizer, content) = ((Microsoft.UI.Xaml.Controls.RefreshVisualizer, object))state;
			Assert.Same(visualizer, ((Microsoft.UI.Xaml.Controls.RefreshContainer)platformView).Visualizer);
			Assert.Same(content, visualizer.Content);
		}
#else
		static string GetPlatformDiagnostics(RefreshView refreshView) => string.Empty;

		static Task AssertIndicatorShownAsync(RefreshView refreshView, bool expected) => Task.CompletedTask;

		static void AssertNativeIndicatorRestored(object platformView)
		{
		}

		static void AssertRemovedFromPlatformParent(object platformView)
		{
		}
#endif
	}
}
