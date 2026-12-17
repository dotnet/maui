#if ANDROID || WINDOWS
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;
#if ANDROID
using Android.Graphics;
using Android.Graphics.Drawables;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Platform;
using NativeCheckBox = Google.Android.Material.CheckBox.MaterialCheckBox;
using NativeImage = Android.Graphics.Drawables.Drawable;
#elif WINDOWS
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Platform;
using NativeBinding = Microsoft.UI.Xaml.Data.Binding;
using NativeCheckBox = Microsoft.UI.Xaml.Controls.CheckBox;
using NativeImage = Microsoft.UI.Xaml.Media.ImageSource;
using NativeSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;
#endif

namespace Microsoft.Maui.DeviceTests
{
#if ANDROID
	[Collection(nameof(Material3HandlerResolutionTests))]
#endif
	[Category(TestCategory.CheckBox)]
	public class TriStateCheckboxTests : ControlsHandlerTestBase
	{
		interface IDelayedBackgroundSource : IImageSource
		{
		}

		sealed class DelayedBackgroundSource : ImageSource, IDelayedBackgroundSource
		{
			readonly TaskCompletionSource<IImageSourceServiceResult<NativeImage>> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
			public CancellationToken? LoadToken { get; private set; }

			public Task<IImageSourceServiceResult<NativeImage>> Load(CancellationToken token)
			{
				LoadToken = token;
				return _result.Task;
			}

#if WINDOWS
			public override Task<bool> Cancel() => Task.FromResult(_result.TrySetCanceled());
#endif

			public Task CompleteAndWaitForDisposalAsync(NativeImage image)
			{
				Assert.NotNull(LoadToken);
				var disposed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				_result.SetResult(new ImageSourceServiceResult(image, () => disposed.TrySetResult(true)));
				return disposed.Task.WaitAsync(TimeSpan.FromSeconds(5));
			}
		}

		sealed class DelayedBackgroundService : ImageSourceService, IImageSourceService<IDelayedBackgroundSource>
		{
#if ANDROID
			public override Task<IImageSourceServiceResult<NativeImage>> GetDrawableAsync(IImageSource source,
				global::Android.Content.Context context, CancellationToken cancellationToken = default) =>
#else
			public override Task<IImageSourceServiceResult<NativeImage>> GetImageSourceAsync(IImageSource source,
				float scale = 1, CancellationToken cancellationToken = default) =>
#endif
				Assert.IsType<DelayedBackgroundSource>(source).Load(cancellationToken);
		}

		void RegisterDelayedBackgroundService() =>
			EnsureHandlerCreated(builder => builder.ConfigureImageSources(services =>
				services.AddService<IDelayedBackgroundSource>(_ => new DelayedBackgroundService())));

		class StateHolder
		{
			public bool? State { get; set; }
		}

		[Theory]
		[InlineData(true)]
		[InlineData(null)]
		public Task PrependedStateMappingDoesNotOverwriteReconnectedReplacement(bool? originalState) =>
			InvokeOnMainThreadAsync(() =>
			{
				var source = new StateHolder { State = false };
				var replacement = new TriStateCheckbox { BindingContext = source };
				replacement.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State), BindingMode.TwoWay);
				int events = 0;
				int executions = 0;
				replacement.CheckedChanged += (_, _) => events++;
				replacement.Command = new Command(() => executions++);
				var armed = false;
				var mapper = new PropertyMapper<ITriStateCheckbox, ITriStateCheckboxHandler>(TriStateCheckboxHandler.Mapper);
				mapper.PrependToMapping(nameof(ITriStateCheckbox.IsChecked), (handler, _) =>
				{
					if (armed)
					{
						armed = false;
						handler.DisconnectHandler();
						handler.SetVirtualView(replacement);
					}
				});
				var original = new TriStateCheckbox { IsChecked = originalState };
				var handler = new TriStateCheckboxHandler(mapper);
				InitializeViewHandler(original, handler);
				try
				{
					var originalPeer = handler.PlatformView;
					armed = true;
					handler.UpdateValue(nameof(ITriStateCheckbox.IsChecked));

					Assert.False(armed);
					Assert.Same(replacement, ((IElementHandler)handler).VirtualView);
					Assert.NotSame(originalPeer, handler.PlatformView);
					Assert.False(replacement.IsChecked);
					Assert.False(source.State);
					Assert.False(GetNativeState(handler.PlatformView));
					Assert.Equal(0, events);
					Assert.Equal(0, executions);

					replacement.IsChecked = true;
					Assert.True(source.State);
					Assert.True(GetNativeState(handler.PlatformView));
					Assert.Equal(1, events);
					Assert.Equal(1, executions);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task PrependedForegroundMappingDoesNotOverwriteReconnectedReplacement() =>
			InvokeOnMainThreadAsync(() =>
			{
				var original = new TriStateCheckbox { Color = Graphics.Colors.Red };
				var replacement = new TriStateCheckbox { Color = Graphics.Colors.Green };
				var armed = false;
				var mapper = new PropertyMapper<ITriStateCheckbox, ITriStateCheckboxHandler>(TriStateCheckboxHandler.Mapper);
				mapper.PrependToMapping(nameof(ITriStateCheckbox.Foreground), (handler, _) =>
				{
					if (armed)
					{
						armed = false;
						handler.DisconnectHandler();
						handler.SetVirtualView(replacement);
					}
				});
				var handler = new TriStateCheckboxHandler(mapper);
				InitializeViewHandler(original, handler);
				try
				{
					var originalPeer = handler.PlatformView;
					armed = true;
					handler.UpdateValue(nameof(ITriStateCheckbox.Foreground));

					Assert.False(armed);
					Assert.Same(replacement, ((IElementHandler)handler).VirtualView);
					Assert.NotSame(originalPeer, handler.PlatformView);
#if ANDROID
					Assert.Equal(Graphics.Colors.Green.ToPlatform().ToArgb(),
						handler.PlatformView.ButtonTintList!.DefaultColor);
#elif WINDOWS
					Assert.Equal(Microsoft.UI.Colors.Green,
						Assert.IsType<NativeSolidColorBrush>(handler.PlatformView.Foreground).Color);
#endif
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task PrependedBackgroundMappingDoesNotCancelReplacementImage()
		{
			RegisterDelayedBackgroundService();
			return InvokeOnMainThreadAsync(async () =>
			{
				var source = new DelayedBackgroundSource();
				var replacement = new TriStateCheckbox { Background = new ImageBrush(source) };
				var armed = false;
				var mapper = new PropertyMapper<ITriStateCheckbox, ITriStateCheckboxHandler>(TriStateCheckboxHandler.Mapper);
				mapper.PrependToMapping(nameof(ITriStateCheckbox.Background), (handler, _) =>
				{
					if (armed)
					{
						armed = false;
						handler.DisconnectHandler();
						handler.SetVirtualView(replacement);
					}
				});
				var handler = new TriStateCheckboxHandler(mapper);
				InitializeViewHandler(new TriStateCheckbox(), handler);
				try
				{
					armed = true;
					handler.UpdateValue(nameof(ITriStateCheckbox.Background));

					Assert.Same(replacement, ((IElementHandler)handler).VirtualView);
					Assert.NotNull(source.LoadToken);
					Assert.False(source.LoadToken.Value.IsCancellationRequested);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
					if (source.LoadToken.HasValue)
					{
#if ANDROID
						using var image = new ColorDrawable(Color.Green);
#elif WINDOWS
						var image = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
#endif
						await source.CompleteAndWaitForDisposalAsync(image);
					}
				}
			});
		}

		[Theory]
		[InlineData("clear")]
		[InlineData("replace")]
		[InlineData("disconnect")]
		public Task ObsoleteImageBackgroundCancelsPendingStream(string reset) =>
			InvokeOnMainThreadAsync(async () =>
			{
				using var cleanup = new CancellationTokenSource();
				var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
				var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				var source = ImageSource.FromStream(async token =>
				{
					using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, cleanup.Token);
					started.TrySetResult(token);
					try
					{
						await Task.Delay(Timeout.Infinite, linked.Token);
						return System.IO.Stream.Null;
					}
					finally
					{
						completed.TrySetResult(true);
					}
				});
				var checkbox = new TriStateCheckbox();
				var handler = (IElementHandler)CreateHandler<TriStateCheckboxHandler>(checkbox);
				try
				{
					checkbox.Background = new ImageBrush(source);
					var token = await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.False(completed.Task.IsCompleted);

					if (reset == "disconnect")
					{
						handler.DisconnectHandler();
					}
					else if (reset == "replace")
					{
						checkbox.Background = new SolidColorBrush(Graphics.Colors.Blue);
					}
					else
					{
						checkbox.ClearValue(VisualElement.BackgroundProperty);
					}

					Assert.True(token.IsCancellationRequested);
					await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
				}
				finally
				{
					cleanup.Cancel();
					handler.DisconnectHandler();
					if (started.Task.IsCompletedSuccessfully)
					{
						await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					}
				}
			});

#if ANDROID
		[Theory]
		[InlineData(nameof(ITriStateCheckbox.IsChecked))]
		[InlineData(nameof(ITriStateCheckbox.Foreground))]
		[InlineData(nameof(ITriStateCheckbox.Background))]
		public Task PrependedMappingCanDisconnectHandler(string property) =>
			InvokeOnMainThreadAsync(() =>
			{
				var armed = false;
				var mapper = new PropertyMapper<ITriStateCheckbox, ITriStateCheckboxHandler>(TriStateCheckboxHandler.Mapper);
				mapper.PrependToMapping(property, (handler, _) =>
				{
					if (armed)
						handler.DisconnectHandler();
				});
				var checkbox = new TriStateCheckbox();
				var handler = new TriStateCheckboxHandler(mapper);
				InitializeViewHandler(checkbox, handler);
				try
				{
					armed = true;
					if (property == nameof(ITriStateCheckbox.IsChecked))
						checkbox.IsChecked = true;
					else if (property == nameof(ITriStateCheckbox.Foreground))
						checkbox.Color = Graphics.Colors.Blue;
					else
						checkbox.Background = new SolidColorBrush(Graphics.Colors.Blue);

					Assert.Null(((IElementHandler)handler).PlatformView);
				}
				finally
				{
					if (((IElementHandler)handler).PlatformView is not null)
						((IElementHandler)handler).DisconnectHandler();
				}
			});
#endif

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		[InlineData(null)]
		public Task NativeStateChangesUpdateManagedStateAndBinding(bool? state) =>
			InvokeOnMainThreadAsync(() =>
			{
				var source = new StateHolder { State = state != true };
				var checkbox = new TriStateCheckbox { BindingContext = source };
				checkbox.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));
				var values = new List<bool?>();
				int executions = 0;
				checkbox.Command = new Command(() => executions++);
				checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				try
				{
					SetNativeState(handler.PlatformView, state);

					Assert.Equal(state, checkbox.IsChecked);
					Assert.Equal(state, source.State);
					Assert.Equal(state, GetNativeState(handler.PlatformView));
					Assert.Equal(new[] { state }, values);
					Assert.Equal(1, executions);
					Assert.True(checkbox.GetIsBound(TriStateCheckbox.IsCheckedProperty));
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task NativeMixedStateIsNormalizedWhenThreeStateIsDisabled(bool initialState) =>
			InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox { TriState = false, IsChecked = initialState };
				var values = new List<bool?>();
				checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				try
				{
					SetNativeState(handler.PlatformView, null);

					Assert.False(checkbox.IsChecked);
					Assert.False(GetNativeState(handler.PlatformView));
					Assert.Equal(initialState ? new bool?[] { false } : [], values);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task ManagedChangesAndNativeActivationNotifyOncePerTransition() =>
			InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox();
				var values = new List<bool?>();
				int executions = 0;
				checkbox.Command = new Command(() => executions++);
				checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				try
				{
					Assert.Empty(values);
					Assert.Equal(0, executions);
					checkbox.IsChecked = true;
					checkbox.IsChecked = null;
					checkbox.IsChecked = false;
					ActivateNative(handler.PlatformView);
					Assert.True(checkbox.IsChecked);
					ActivateNative(handler.PlatformView);
					Assert.Null(checkbox.IsChecked);
					ActivateNative(handler.PlatformView);

					Assert.False(checkbox.IsChecked);
					Assert.False(GetNativeState(handler.PlatformView));
					Assert.Equal(new bool?[] { true, null, false, true, null, false }, values);
					Assert.Equal(6, executions);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task NativeChangePreservesReentrantManagedAssignment() =>
			InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox();
				var values = new List<bool?>();
				checkbox.CheckedChanged += (_, e) =>
				{
					values.Add(e.Value);
					if (e.Value == true)
					{
						checkbox.IsChecked = null;
					}
				};
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				try
				{
					SetNativeState(handler.PlatformView, true);

					Assert.Null(checkbox.IsChecked);
					Assert.Null(GetNativeState(handler.PlatformView));
					Assert.Equal(new bool?[] { true, null }, values);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task NativeChangeCanDisconnectOrReconnectHandlerSynchronously(bool fromCommand, bool reconnect) =>
			InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox();
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				var elementHandler = (IElementHandler)handler;
				var platformView = handler.PlatformView;
				var replacement = reconnect ? new TriStateCheckbox() : null;

				void DisconnectOrReconnect()
				{
					elementHandler.DisconnectHandler();
					if (replacement is not null)
						handler.SetVirtualView(replacement);
				}

				if (fromCommand)
					checkbox.Command = new Command(DisconnectOrReconnect);
				else
					checkbox.CheckedChanged += (_, _) => DisconnectOrReconnect();

				try
				{
					SetNativeState(platformView, true);

					Assert.True(checkbox.IsChecked);
					Assert.Same(replacement, elementHandler.VirtualView);
					if (replacement is null)
					{
						Assert.Null(elementHandler.PlatformView);
					}
					else
					{
						Assert.NotSame(platformView, handler.PlatformView);
						Assert.False(replacement.IsChecked);
						Assert.False(GetNativeState(handler.PlatformView));
					}
				}
				finally
				{
					elementHandler.DisconnectHandler();
				}
			});

		[Fact]
		public Task DisconnectedNativeViewCannotUpdateReconnectedControl() =>
			InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox();
				var values = new List<bool?>();
				checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				var disconnectedView = handler.PlatformView;
				try
				{
					((IElementHandler)handler).DisconnectHandler();
					SetNativeState(disconnectedView, true);
					Assert.False(checkbox.IsChecked);
					Assert.Empty(values);

					handler.SetVirtualView(checkbox);
					Assert.False(GetNativeState(handler.PlatformView));
					Assert.Empty(values);
					SetNativeState(handler.PlatformView, true);
					SetNativeState(disconnectedView, false);

					Assert.True(checkbox.IsChecked);
					Assert.Equal(new bool?[] { true }, values);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		static void SetNativeState(NativeCheckBox checkbox, bool? state)
		{
#if ANDROID
			checkbox.CheckedState = state switch
			{
				true => NativeCheckBox.StateChecked,
				false => NativeCheckBox.StateUnchecked,
				null => NativeCheckBox.StateIndeterminate,
			};
#elif WINDOWS
			checkbox.IsChecked = state;
#endif
		}

		static bool? GetNativeState(NativeCheckBox checkbox)
		{
#if ANDROID
			return checkbox.CheckedState switch
			{
				NativeCheckBox.StateChecked => true,
				NativeCheckBox.StateIndeterminate => null,
				_ => false,
			};
#elif WINDOWS
			return checkbox.IsChecked;
#endif
		}

		static void ActivateNative(NativeCheckBox checkbox)
		{
#if ANDROID
			checkbox.PerformClick();
#elif WINDOWS
			var peer = new Microsoft.UI.Xaml.Automation.Peers.CheckBoxAutomationPeer(checkbox);
			((Microsoft.UI.Xaml.Automation.Provider.IToggleProvider)peer).Toggle();
#endif
		}

#if ANDROID
		[Theory]
		[InlineData("clear")]
		[InlineData("replace")]
		[InlineData("disconnect")]
		public Task CancelledBackgroundImageCannotReplaceCurrentDrawable(string reset)
		{
			RegisterDelayedBackgroundService();
			return InvokeOnMainThreadAsync(async () =>
			{
				using var native = new CustomAndroidCheckBox(MauiMaterialContextThemeWrapper.Create(MauiContext.Context!, false));
				using var original = new ColorDrawable(Color.Red);
				using var obsolete = new ColorDrawable(Color.Green);
				native.Background = original;
				var checkbox = new TriStateCheckbox { Background = new SolidColorBrush(Graphics.Colors.Blue) };
				var factory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				IElementHandler handler;
				try
				{
					handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = factory;
				}

				try
				{
					var managed = Assert.IsType<ColorDrawable>(native.Background);
					Assert.Equal(Color.Blue.ToArgb(), managed.Color.ToArgb());
					var delayed = new DelayedBackgroundSource();
					checkbox.Background = new ImageBrush(delayed);
					Assert.Same(managed, native.Background);
					if (reset == "disconnect")
						handler.DisconnectHandler();
					else if (reset == "replace")
						checkbox.Background = new SolidColorBrush(Graphics.Colors.Yellow);
					else
						checkbox.ClearValue(VisualElement.BackgroundProperty);

					Assert.True(delayed.LoadToken?.IsCancellationRequested);
					var expected = native.Background;
					if (reset == "replace")
						Assert.Equal(Color.Yellow.ToArgb(), Assert.IsType<ColorDrawable>(expected).Color.ToArgb());
					else
						Assert.Same(original, expected);

					await delayed.CompleteAndWaitForDisposalAsync(obsolete);
					Assert.Same(expected, native.Background);
				}
				finally
				{
					handler.DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData("disconnect")]
		[InlineData("reconnect")]
		[InlineData("clear")]
		public Task BackgroundCancellationDoesNotOverwriteReentrantChange(string action)
		{
			RegisterDelayedBackgroundService();
			return InvokeOnMainThreadAsync(async () =>
			{
				using var native = new CustomAndroidCheckBox(MauiMaterialContextThemeWrapper.Create(MauiContext.Context!, false));
				using var original = new ColorDrawable(Color.Red);
				using var obsolete = new ColorDrawable(Color.Green);
				native.Background = original;
				var checkbox = new TriStateCheckbox { Background = new SolidColorBrush(Graphics.Colors.Blue) };
				var factory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				IElementHandler handler;
				try
				{
					handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = factory;
				}

				var delayed = new DelayedBackgroundSource();
				try
				{
					var managed = Assert.IsType<ColorDrawable>(native.Background);
					Assert.NotSame(original, managed);
					Assert.Equal(Color.Blue.ToArgb(), managed.Color.ToArgb());
					checkbox.Background = new ImageBrush(delayed);
					Assert.Same(managed, native.Background);
					Assert.NotNull(delayed.LoadToken);
					using var registration = delayed.LoadToken.Value.Register(() =>
					{
						if (action == "clear")
						{
							checkbox.ClearValue(VisualElement.BackgroundProperty);
						}
						else
						{
							handler.DisconnectHandler();
							if (action == "reconnect")
								handler.SetVirtualView(new TriStateCheckbox());
						}
					});

					checkbox.Background = new SolidColorBrush(Graphics.Colors.Yellow);

					Assert.True(delayed.LoadToken.Value.IsCancellationRequested);
					Assert.Same(original, native.Background);
					if (action == "clear")
					{
						Assert.False(checkbox.IsSet(VisualElement.BackgroundProperty));
						Assert.Same(Brush.Default, checkbox.Background);
						Assert.Same(checkbox, handler.VirtualView);
						Assert.Same(native, handler.PlatformView);
					}
					else if (action == "reconnect")
					{
						Assert.NotNull(handler.PlatformView);
						Assert.NotSame(native, handler.PlatformView);
					}
					else
					{
						Assert.Null(handler.PlatformView);
					}
				}
				finally
				{
					handler.DisconnectHandler();
					if (delayed.LoadToken.HasValue)
						await delayed.CompleteAndWaitForDisposalAsync(obsolete);
				}
			});
		}

		sealed class SourceCancelledUriImageService : ImageSourceService, IImageSourceService<UriImageSource>
		{
			public CancellationToken HandlerToken { get; private set; }
			public bool SourceCancelled { get; private set; }

			public override Task<IImageSourceServiceResult<NativeImage>> GetDrawableAsync(IImageSource source,
				global::Android.Content.Context context, CancellationToken cancellationToken = default)
			{
				HandlerToken = cancellationToken;
				var uri = Assert.IsType<UriImageSource>(source);
				return ((ILoaderUriImageSource)uri).RunLoadAsync<IImageSourceServiceResult<NativeImage>>(
					async token =>
					{
						// Cancel the pending source load inline so the mapper observes the result before returning.
						SourceCancelled = await uri.Cancel();
						token.ThrowIfCancellationRequested();
						return null;
					}, cancellationToken);
			}
		}

		sealed class BackgroundMappingLogger : ILogger<ITriStateCheckboxHandler>
		{
			public Exception Error { get; private set; }

			public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;

			public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Error;

			public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception,
				Func<TState, Exception, string> formatter)
			{
				if (logLevel == LogLevel.Error)
					Error = exception;
			}
		}

		[Fact]
		public Task CancellingUriSourceDoesNotFaultBackgroundMapping()
		{
			var service = new SourceCancelledUriImageService();
			var logger = new BackgroundMappingLogger();
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureImageSources(services => services.AddService<UriImageSource>(_ => service));
				builder.Services.AddSingleton<ILogger<ITriStateCheckboxHandler>>(logger);
			});
			return InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox();
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				try
				{
					var native = handler.PlatformView;
					var original = native.Background;
					checkbox.Background = new ImageBrush(new UriImageSource { Uri = new Uri("https://example.invalid/checkbox.png") });
					Assert.True(service.HandlerToken.CanBeCanceled);
					Assert.True(service.SourceCancelled);
					Assert.False(service.HandlerToken.IsCancellationRequested);
					Assert.Null(logger.Error);
					Assert.Same(original, native.Background);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task PackagedImageBackgroundReplacesManagedColorAndRestoresFactoryDrawable(bool disconnect) =>
			InvokeOnMainThreadAsync(async () =>
			{
				using var native = new CustomAndroidCheckBox(MauiMaterialContextThemeWrapper.Create(MauiContext.Context!, false));
				using var original = new ColorDrawable(Color.Red);
				native.Background = original;
				var checkbox = new TriStateCheckbox();
				var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				TriStateCheckboxHandler handler;
				try
				{
					handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
				}

				try
				{
					checkbox.Background = new SolidColorBrush(Graphics.Colors.Blue);
					Assert.Equal(Color.Blue, Assert.IsType<ColorDrawable>(native.Background).Color);

					checkbox.Background = new ImageBrush(ImageSource.FromFile("red.png"));
					await AssertHelpers.AssertEventually(
						() => native.Background is BitmapDrawable { Bitmap: not null }, timeout: 5000);

					if (!disconnect)
					{
						checkbox.ClearValue(VisualElement.BackgroundProperty);
						Assert.Equal(original, native.Background);
					}
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
				Assert.Equal(original, native.Background);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ReplacingManagedBackgroundKeepsAppDrawable(bool disconnect) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new CustomAndroidCheckBox(MauiMaterialContextThemeWrapper.Create(MauiContext.Context!, false));
				using var original = new ColorDrawable(Color.Red);
				using var replacement = new ColorDrawable(Color.Green);
				native.Background = original;
				var checkbox = new TriStateCheckbox { BackgroundColor = Graphics.Colors.Blue };
				var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				try
				{
					var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
					try
					{
						Assert.Equal(Color.Blue, Assert.IsType<ColorDrawable>(native.Background).Color);
						native.Background = replacement;
						if (!disconnect)
						{
							checkbox.ClearValue(VisualElement.BackgroundColorProperty);
							Assert.Equal(replacement, native.Background);
						}
					}
					finally
					{
						((IElementHandler)handler).DisconnectHandler();
					}
					Assert.Equal(replacement, native.Background);
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
				}
			});

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		public Task FactoryBackgroundSurvivesManagedOverride(bool solid, bool disconnect) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new CustomAndroidCheckBox(MauiMaterialContextThemeWrapper.Create(MauiContext.Context!, false));
				using var stateful = new StateListDrawable();
				using var enabled = new ColorDrawable(Color.Red);
				using var disabled = new ColorDrawable(Color.Green);
				stateful.AddState([global::Android.Resource.Attribute.StateEnabled], enabled);
				stateful.AddState([], disabled);
				Drawable background = solid ? enabled : stateful;
				native.Background = background;
				var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				try
				{
					var checkbox = new TriStateCheckbox();
					var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
					try
					{
						Assert.Equal(background, native.Background);
						Assert.Equal(Color.Red, Assert.IsType<ColorDrawable>(solid ? background : stateful.Current).Color);
						checkbox.BackgroundColor = Graphics.Colors.Blue;
						Assert.Equal(Color.Blue, Assert.IsType<ColorDrawable>(native.Background).Color);
						Assert.Equal(Color.Red, enabled.Color);
						if (disconnect)
						{
							checkbox.BackgroundColor = Graphics.Colors.Transparent;
							Assert.Null(native.Background);
						}
						else
						{
							checkbox.ClearValue(VisualElement.BackgroundColorProperty);
							Assert.Equal(background, native.Background);
						}
					}
					finally
					{
						((IElementHandler)handler).DisconnectHandler();
					}

					Assert.Equal(background, native.Background);
					if (!solid)
					{
						native.Enabled = false;
						Assert.Equal(Color.Green, Assert.IsType<ColorDrawable>(stateful.Current).Color);
					}
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
				}
			});

		[Fact]
		public Task FactoryViewKeepsNativeButtonTintUntilManagedColorIsSet() =>
			InvokeOnMainThreadAsync(() =>
			{
				const string material3Switch = "Microsoft.Maui.RuntimeFeature.IsMaterial3Enabled";
				System.AppContext.TryGetSwitch(material3Switch, out var originalMaterial3);
				var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
				using var native = new CustomAndroidCheckBox(MauiMaterialContextThemeWrapper.Create(MauiContext.Context!, false));
				using var tint = global::Android.Content.Res.ColorStateList.ValueOf(Color.Red);
				native.ButtonTintList = tint;
				var checkbox = new TriStateCheckbox();
				try
				{
					System.AppContext.SetSwitch(material3Switch, false);
					TriStateCheckboxHandler.PlatformViewFactory = _ => native;
					var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
					try
					{
						Assert.Equal(tint.DefaultColor, native.ButtonTintList!.DefaultColor);
						checkbox.Color = Graphics.Colors.Blue;
						Assert.NotEqual(tint.DefaultColor, native.ButtonTintList!.DefaultColor);
						checkbox.Color = null;
						Assert.Equal(tint.DefaultColor, native.ButtonTintList!.DefaultColor);
					}
					finally
					{
						((IElementHandler)handler).DisconnectHandler();
					}
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
					System.AppContext.SetSwitch(material3Switch, originalMaterial3);
				}
			});

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(false, false, true)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(true, true, true)]
		public Task ManagedTintResetPreservesIndependentNativeReplacement(bool replaceTintList, bool disconnect, bool retint) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new CustomAndroidCheckBox(MauiMaterialContextThemeWrapper.Create(MauiContext.Context!, false));
				using var originalTint = global::Android.Content.Res.ColorStateList.ValueOf(Color.Red);
				using var replacementTint = global::Android.Content.Res.ColorStateList.ValueOf(Color.Green);
				native.ButtonTintList = originalTint;
				native.ButtonTintMode = PorterDuff.Mode.Multiply;
				var checkbox = new TriStateCheckbox { Color = Graphics.Colors.Blue };
				var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				try
				{
					var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
					try
					{
						Assert.Equal(Color.Blue.ToArgb(), native.ButtonTintList!.DefaultColor);
						Assert.Equal(PorterDuff.Mode.SrcIn, native.GetMaterialButtonTintMode());
						if (replaceTintList)
							native.ButtonTintList = replacementTint;
						else
							native.ButtonTintMode = PorterDuff.Mode.Screen;

						if (retint)
						{
							checkbox.Color = Graphics.Colors.Yellow;
							Assert.Equal(Color.Yellow.ToArgb(), native.ButtonTintList!.DefaultColor);
							Assert.Equal(PorterDuff.Mode.SrcIn, native.GetMaterialButtonTintMode());
						}

						if (!disconnect)
						{
							checkbox.Color = null;
							AssertNativeTint();
						}
					}
					finally
					{
						((IElementHandler)handler).DisconnectHandler();
					}
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
				}

				AssertNativeTint();

				void AssertNativeTint()
				{
					Assert.Equal((replaceTintList ? replacementTint : originalTint).DefaultColor, native.ButtonTintList!.DefaultColor);
					Assert.Equal(replaceTintList ? PorterDuff.Mode.Multiply : PorterDuff.Mode.Screen, native.GetMaterialButtonTintMode());
				}
			});

		[Fact]
		public Task FactoryViewCyclesAndIgnoresNativeToggleWhileDisabled() =>
			InvokeOnMainThreadAsync(() =>
			{
				var source = new StateHolder { State = true };
				var checkbox = new TriStateCheckbox { BindingContext = source };
				checkbox.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));
				var values = new List<bool?>();
				int executions = 0;
				checkbox.Command = new Command(() => executions++);
				checkbox.CheckedChanged += (_, e) => values.Add(e.Value);

				using var native = new CustomAndroidCheckBox(MauiMaterialContextThemeWrapper.Create(MauiContext.Context!));
				var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				TriStateCheckboxHandler handler;
				try
				{
					handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
				}

				try
				{
					Assert.Same(native, handler.PlatformView);
					int clicks = 0;
					native.Click += (_, _) => clicks++;
					Assert.True(native.PerformClick());
					Assert.Null(checkbox.IsChecked);
					Assert.Null(GetNativeState(native));
					Assert.Null(source.State);
					checkbox.IsEnabled = false;
					Assert.False(native.Enabled);
					native.Toggle();
					Assert.Null(checkbox.IsChecked);
					Assert.Null(GetNativeState(native));
					Assert.Null(source.State);
					Assert.Equal(new bool?[] { null }, values);
					Assert.Equal(1, executions);
					checkbox.IsEnabled = true;
					Assert.True(native.PerformClick());
					Assert.True(native.PerformClick());
					Assert.True(checkbox.IsChecked);
					Assert.True(GetNativeState(native));
					Assert.True(source.State);
					Assert.Equal(new bool?[] { null, false, true }, values);
					Assert.Equal(3, executions);
					Assert.Equal(3, clicks);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		class CustomAndroidCheckBox(global::Android.Content.Context context) : MauiTriStateCheckBox(context);

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MixedButtonDrawsDifferentlyFromBothBooleanStates(bool material3) =>
			InvokeOnMainThreadAsync(() =>
			{
				var context = MauiMaterialContextThemeWrapper.Create(MauiContext.Context!, material3);
				using var reference = new NativeCheckBox(context);
				using var native = new MauiTriStateCheckBox(context);
				if (material3)
				{
					Assert.NotNull(reference.ButtonIconDrawable);
					Assert.Equal(ReadButtonPixels(reference, null), ReadButtonPixels(native, null));
				}
				else
				{
					Assert.Null(reference.ButtonIconDrawable);
				}

				var mixed = ReadButtonPixels(native, null);
				Assert.NotEqual(ReadButtonPixels(native, false), mixed);
				Assert.NotEqual(ReadButtonPixels(native, true), mixed);
			});

		[Fact]
		public Task MissingIconDoesNotReplaceCustomStyledButton() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var context = new global::Android.Views.ContextThemeWrapper(
					MauiContext.Context!, Resource.Style.TriStateCheckboxCustomTheme);
				using var reference = new NativeCheckBox(context);
				using var native = new MauiTriStateCheckBox(context);
				Assert.Null(reference.ButtonIconDrawable);
				Assert.Null(native.ButtonIconDrawable);
				Assert.Equal(ReadButtonPixels(reference, false), ReadButtonPixels(native, false));
			});

		static int[] ReadButtonPixels(NativeCheckBox checkbox, bool? state)
		{
			SetNativeState(checkbox, state);
			checkbox.JumpDrawablesToCurrentState();
			const int size = 160;
			int spec = global::Android.Views.View.MeasureSpec.MakeMeasureSpec(size, global::Android.Views.MeasureSpecMode.Exactly);
			checkbox.Measure(spec, spec);
			checkbox.Layout(0, 0, size, size);
			using var bitmap = Bitmap.CreateBitmap(size, size, Bitmap.Config.Argb8888!)!;
			using var canvas = new Canvas(bitmap);
			checkbox.Draw(canvas);
			var pixels = new int[size * size];
			bitmap.GetPixels(pixels, 0, size, 0, 0, size, size);
			return pixels;
		}
#elif WINDOWS
		[Fact]
		public Task CancellingImageSourceDoesNotReplaceOwnedWindowsBackground()
		{
			RegisterDelayedBackgroundService();
			return InvokeOnMainThreadAsync(async () =>
			{
				var original = new NativeSolidColorBrush(Microsoft.UI.Colors.Red);
				var native = new NativeCheckBox { Background = original };
				var source = new DelayedBackgroundSource();
				var provider = MauiContext.Services.GetRequiredService<IImageSourceServiceProvider>();
				bool applied = false;
				var update = native.UpdateBackgroundImageAsync(source, provider, _ => applied = true);

				Assert.NotNull(source.LoadToken);
				Assert.True(await source.Cancel());
				await update;

				Assert.False(applied);
				Assert.Same(original, native.Background);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task RestoringForegroundPreservesOverrideInstalledByNativeCallback(bool replaceResources) =>
			InvokeOnMainThreadAsync(() =>
			{
				const string fill = "CheckBoxCheckBackgroundFillIndeterminate";
				const string addedFill = "CheckBoxCheckBackgroundFillIndeterminateDisabled";
				var original = new NativeSolidColorBrush(Microsoft.UI.Colors.Red);
				var native = new NativeCheckBox { Foreground = original };
				var originalResources = native.Resources;
				originalResources[fill] = original;
				var checkbox = new TriStateCheckbox { Color = Graphics.Colors.Blue };
				var handler = CreateWindowsFactoryHandler(checkbox, native);
				var property = NativeCheckBox.ForegroundProperty;
				bool reapplied = false;
				var token = native.RegisterPropertyChangedCallback(property, (_, _) =>
				{
					if (!reapplied && ReferenceEquals(original, native.Foreground))
					{
						reapplied = true;
						checkbox.Color = Graphics.Colors.Green;
					}
				});
				try
				{
					if (replaceResources)
					{
						native.Resources = new Microsoft.UI.Xaml.ResourceDictionary { [fill] = original };
						handler.UpdateValue(nameof(ITriStateCheckbox.Foreground));
						Assert.Same(original, originalResources[fill]);
					}
					else
					{
						checkbox.ClearValue(TriStateCheckbox.ColorProperty);
					}

					Assert.True(reapplied);
					Assert.Equal(Graphics.Colors.Green, checkbox.Color);
					Assert.Equal(Microsoft.UI.Colors.Green, Assert.IsType<NativeSolidColorBrush>(native.Foreground).Color);
					Assert.Equal(Microsoft.UI.Colors.Green, Assert.IsType<NativeSolidColorBrush>(native.Resources[fill]).Color);

					checkbox.ClearValue(TriStateCheckbox.ColorProperty);
					Assert.Same(original, native.Foreground);
					Assert.Same(original, native.Resources[fill]);
					Assert.DoesNotContain(native.Resources, entry => addedFill.Equals(entry.Key));
				}
				finally
				{
					native.UnregisterPropertyChangedCallback(property, token);
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task DisconnectAllowsManagedColorUpdateFromNativeForegroundCallback() =>
			InvokeOnMainThreadAsync(() =>
			{
				var original = new NativeSolidColorBrush(Microsoft.UI.Colors.Red);
				var native = new NativeCheckBox { Foreground = original };
				var checkbox = new TriStateCheckbox { Color = Graphics.Colors.Blue };
				var handler = CreateWindowsFactoryHandler(checkbox, native);
				var property = NativeCheckBox.ForegroundProperty;
				var token = native.RegisterPropertyChangedCallback(property, (_, _) =>
				{
					if (ReferenceEquals(original, native.Foreground))
						checkbox.Color = Graphics.Colors.Green;
				});
				try
				{
					((IElementHandler)handler).DisconnectHandler();
					Assert.Equal(Graphics.Colors.Green, checkbox.Color);
					Assert.Same(original, native.Foreground);
					Assert.Null(checkbox.Handler);
				}
				finally
				{
					native.UnregisterPropertyChangedCallback(property, token);
				}
			});

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, true)]
		[InlineData(true, true, true)]
		public Task ResettingManagedBackgroundPreservesNativeSource(bool bound, bool disconnect, bool replace) =>
			InvokeOnMainThreadAsync(() =>
			{
				var original = new NativeSolidColorBrush(Microsoft.UI.Colors.Red);
				var replacement = new NativeSolidColorBrush(Microsoft.UI.Colors.Green);
				var source = new NativeCheckBox { Background = original };
				var native = new NativeCheckBox();
				var property = NativeCheckBox.BackgroundProperty;
				if (bound)
				{
					native.SetBinding(property, new NativeBinding
					{
						Source = source,
						Path = new Microsoft.UI.Xaml.PropertyPath(nameof(source.Background)),
					});
				}
				else
				{
					native.Background = original;
				}
				var checkbox = new TriStateCheckbox();
				var handler = CreateWindowsFactoryHandler(checkbox, native);
				try
				{
					Assert.Same(original, native.Background);
					if (bound)
						Assert.Same(source, native.GetBindingExpression(property)?.ParentBinding.Source);
					checkbox.BackgroundColor = Graphics.Colors.Blue;
					Assert.Equal(Microsoft.UI.Colors.Blue, Assert.IsType<NativeSolidColorBrush>(native.Background).Color);
					if (replace)
						native.Background = replacement;
					if (!disconnect)
					{
						checkbox.ClearValue(VisualElement.BackgroundColorProperty);
						Assert.Same(replace ? replacement : original, native.Background);
					}
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
				Assert.Same(replace ? replacement : original, native.Background);
				if (replace)
				{
					Assert.Null(native.GetBindingExpression(property));
					Assert.Same(replacement, native.ReadLocalValue(property));
				}
				else if (bound)
				{
					Assert.Same(source, native.GetBindingExpression(property)?.ParentBinding.Source);
					var updated = new NativeSolidColorBrush(Microsoft.UI.Colors.Green);
					source.Background = updated;
					Assert.Same(updated, native.Background);
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ResettingImageBackgroundRestoresNativeBinding(bool disconnect) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var original = new NativeSolidColorBrush(Microsoft.UI.Colors.Red);
				var source = new NativeCheckBox { Background = original };
				var native = new NativeCheckBox();
				var property = NativeCheckBox.BackgroundProperty;
				native.SetBinding(property, new NativeBinding
				{
					Source = source,
					Path = new Microsoft.UI.Xaml.PropertyPath(nameof(source.Background)),
				});
				var checkbox = new TriStateCheckbox();
				var handler = CreateWindowsFactoryHandler(checkbox, native);
				try
				{
					Assert.Same(original, native.Background);
					Assert.Same(source, native.GetBindingExpression(property)?.ParentBinding.Source);

					checkbox.Background = new ImageBrush(ImageSource.FromFile("red.png"));
					await AssertHelpers.AssertEventually(
						() => native.Background is Microsoft.UI.Xaml.Media.ImageBrush { ImageSource: not null }, timeout: 5000);
					Assert.Null(native.GetBindingExpression(property));

					if (!disconnect)
					{
						checkbox.ClearValue(VisualElement.BackgroundProperty);
						AssertRestoredBinding();
					}
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}

				if (disconnect)
					AssertRestoredBinding();

				void AssertRestoredBinding()
				{
					Assert.Same(original, native.Background);
					Assert.Same(source, native.GetBindingExpression(property)?.ParentBinding.Source);
					var updated = new NativeSolidColorBrush(Microsoft.UI.Colors.Green);
					source.Background = updated;
					Assert.Same(updated, native.Background);
				}
			});

		[Fact]
		public Task ClearingPendingImageBackgroundKeepsNativeBindingActive()
		{
			RegisterDelayedBackgroundService();
			return InvokeOnMainThreadAsync(async () =>
			{
				var source = new NativeCheckBox { Background = new NativeSolidColorBrush(Microsoft.UI.Colors.Red) };
				var native = new NativeCheckBox();
				var property = NativeCheckBox.BackgroundProperty;
				native.SetBinding(property, new NativeBinding
				{
					Source = source,
					Path = new Microsoft.UI.Xaml.PropertyPath(nameof(source.Background)),
				});
				var checkbox = new TriStateCheckbox();
				var handler = CreateWindowsFactoryHandler(checkbox, native);
				try
				{
					var delayed = new DelayedBackgroundSource();
					checkbox.Background = new ImageBrush(delayed);
					checkbox.ClearValue(VisualElement.BackgroundProperty);
					await delayed.CompleteAndWaitForDisposalAsync(new Microsoft.UI.Xaml.Media.Imaging.BitmapImage());

					Assert.Same(source, native.GetBindingExpression(property)?.ParentBinding.Source);
					source.Background = new NativeSolidColorBrush(Microsoft.UI.Colors.Green);
					Assert.Same(source.Background, native.Background);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public Task RemappingIsThreeStateDoesNotOverwriteReplacementOnSamePeer() =>
			InvokeOnMainThreadAsync(() =>
			{
				var native = new NativeCheckBox();
				var original = new TriStateCheckbox { IsChecked = true };
				var source = new StateHolder { State = false };
				var replacement = new TriStateCheckbox { BindingContext = source };
				replacement.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));
				var handler = (IElementHandler)CreateWindowsFactoryHandler(original, native);
				bool reattached = false;
				native.IsThreeState = false;
				var property = NativeCheckBox.IsThreeStateProperty;
				long token = 0;
				token = native.RegisterPropertyChangedCallback(property, (_, _) =>
				{
					native.UnregisterPropertyChangedCallback(property, token);
					token = 0;
					handler.DisconnectHandler();
					var factory = TriStateCheckboxHandler.PlatformViewFactory;
					TriStateCheckboxHandler.PlatformViewFactory = _ => native;
					try
					{
						handler.SetVirtualView(replacement);
						reattached = true;
					}
					finally
					{
						TriStateCheckboxHandler.PlatformViewFactory = factory;
					}
				});
				try
				{
					handler.UpdateValue(nameof(ITriStateCheckbox.IsChecked));

					Assert.True(reattached);
					Assert.Same(native, handler.PlatformView);
					Assert.Same(replacement, handler.VirtualView);
					Assert.False(native.IsChecked);
					Assert.False(replacement.IsChecked);
					Assert.False(source.State);
				}
				finally
				{
					if (token != 0)
						native.UnregisterPropertyChangedCallback(property, token);
					handler.DisconnectHandler();
				}
			});

		[Fact]
		public Task MappingEmptyBackgroundDoesNotAllocatePerUpdate() =>
			InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateWindowsFactoryHandler(new TriStateCheckbox(), new NativeCheckBox());
				try
				{
					var property = nameof(IView.Background);
					for (int i = 0; i < 128; i++)
						handler.UpdateValue(property);

					long before = GC.GetAllocatedBytesForCurrentThread();
					for (int i = 0; i < 1024; i++)
						handler.UpdateValue(property);
					Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 4096);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		TriStateCheckboxHandler CreateWindowsFactoryHandler(TriStateCheckbox checkbox, NativeCheckBox native)
		{
			var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
			TriStateCheckboxHandler.PlatformViewFactory = _ => native;
			try
			{
				return CreateHandler<TriStateCheckboxHandler>(checkbox);
			}
			finally
			{
				TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task DisconnectPreservesReplacementIsThreeStateBinding(bool remapState) =>
			InvokeOnMainThreadAsync(() =>
			{
				var native = new NativeCheckBox();
				var source = new NativeCheckBox { IsThreeState = !remapState };
				var property = NativeCheckBox.IsThreeStateProperty;
				var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				try
				{
					Assert.Equal(Microsoft.UI.Xaml.DependencyProperty.UnsetValue, native.ReadLocalValue(property));
					var handler = CreateHandler<TriStateCheckboxHandler>(new TriStateCheckbox());
					try
					{
						Assert.True(native.IsThreeState);
						native.SetBinding(property, new NativeBinding
						{
							Source = source,
							Path = new Microsoft.UI.Xaml.PropertyPath(nameof(source.IsThreeState)),
						});
						Assert.Same(source, native.GetBindingExpression(property)?.ParentBinding.Source);
						Assert.Equal(!remapState, native.IsThreeState);
						if (remapState)
						{
							handler.UpdateValue(nameof(ITriStateCheckbox.IsChecked));
							Assert.True(native.IsThreeState);
							Assert.Null(native.GetBindingExpression(property));
						}
					}
					finally
					{
						((IElementHandler)handler).DisconnectHandler();
					}
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
				}

				Assert.Same(source, native.GetBindingExpression(property)?.ParentBinding.Source);
				source.IsThreeState = remapState;
				Assert.Equal(remapState, native.IsThreeState);
			});

		[Fact]
		public Task FactoryViewCanBeReusedByBooleanCheckBox() =>
			InvokeOnMainThreadAsync(() =>
			{
				var native = new NativeCheckBox();
				var originalTriStateFactory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				try
				{
					var handler = CreateHandler<TriStateCheckboxHandler>(new TriStateCheckbox { IsChecked = null });
					try
					{
						Assert.True(native.IsThreeState);
					}
					finally
					{
						((IElementHandler)handler).DisconnectHandler();
					}
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalTriStateFactory;
				}

				var originalFactory = CheckBoxHandler.PlatformViewFactory;
				CheckBoxHandler.PlatformViewFactory = _ => native;
				try
				{
					var checkbox = new CheckBox { IsChecked = true };
					var handler = CreateHandler<CheckBoxHandler>(checkbox);
					try
					{
						ActivateNative(native);
						Assert.False(native.IsChecked);
						Assert.False(checkbox.IsChecked);
					}
					finally
					{
						((IElementHandler)handler).DisconnectHandler();
					}
				}
				finally
				{
					CheckBoxHandler.PlatformViewFactory = originalFactory;
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task DisconnectRestoresOwnedTintAndKeepsNativeReplacements(bool replaceForeground) =>
			InvokeOnMainThreadAsync(() =>
			{
				const string fill = "CheckBoxCheckBackgroundFillIndeterminate";
				const string pressedFill = "CheckBoxCheckBackgroundFillIndeterminatePressed";
				const string disabledFill = "CheckBoxCheckBackgroundFillIndeterminateDisabled";
				var original = new NativeSolidColorBrush(Microsoft.UI.Colors.Red);
				var replacement = new NativeSolidColorBrush(Microsoft.UI.Colors.Green);
				var source = new Microsoft.UI.Xaml.Controls.TextBlock { Foreground = original };
				var native = new NativeCheckBox();
				var property = NativeCheckBox.ForegroundProperty;
				native.SetBinding(property, new NativeBinding
				{
					Source = source,
					Path = new Microsoft.UI.Xaml.PropertyPath(nameof(source.Foreground)),
				});
				Assert.Same(source, native.GetBindingExpression(property)?.ParentBinding.Source);
				native.Resources[fill] = original;
				var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				try
				{
					var handler = CreateHandler<TriStateCheckboxHandler>(new TriStateCheckbox { Color = Graphics.Colors.Blue });
					try
					{
						Assert.Null(native.GetBindingExpression(property));
						Assert.NotSame(original, native.Resources[fill]);
						Assert.Contains(native.Resources, entry => disabledFill.Equals(entry.Key));
						var tintedFill = native.Resources[fill];
						Assert.True(native.Resources.Remove(pressedFill));
						Assert.DoesNotContain(native.Resources, entry => pressedFill.Equals(entry.Key));
						Assert.Same(tintedFill, native.Resources[fill]);
						native.Resources[pressedFill] = replacement;
						if (replaceForeground)
							native.Foreground = replacement;
					}
					finally
					{
						((IElementHandler)handler).DisconnectHandler();
					}
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
				}

				Assert.Same(original, native.Resources[fill]);
				Assert.Same(replacement, native.Resources[pressedFill]);
				Assert.DoesNotContain(native.Resources, entry => disabledFill.Equals(entry.Key));
				if (replaceForeground)
				{
					Assert.Null(native.GetBindingExpression(property));
					Assert.Same(replacement, native.Foreground);
				}
				else
				{
					Assert.Same(source, native.GetBindingExpression(property)?.ParentBinding.Source);
				}
			});

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public Task RemovingTintPreservesEqualValuedForegroundBinding(bool disconnect, bool retint) =>
			InvokeOnMainThreadAsync(() =>
			{
				var native = new NativeCheckBox { Foreground = new NativeSolidColorBrush(Microsoft.UI.Colors.Red) };
				var checkbox = new TriStateCheckbox { Color = Graphics.Colors.Blue };
				var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				TriStateCheckboxHandler handler;
				try
				{
					handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
				}

				try
				{
					var applied = Assert.IsType<NativeSolidColorBrush>(native.Foreground);
					Assert.Equal(Microsoft.UI.Colors.Blue, applied.Color);
					var source = new Microsoft.UI.Xaml.Controls.TextBlock { Foreground = applied };
					var property = NativeCheckBox.ForegroundProperty;
					native.SetBinding(property, new NativeBinding
					{
						Source = source,
						Path = new Microsoft.UI.Xaml.PropertyPath(nameof(source.Foreground)),
					});
					Assert.Same(applied, native.Foreground);
					Assert.Same(source, native.GetBindingExpression(property)?.ParentBinding.Source);

					if (retint)
					{
						checkbox.Color = Graphics.Colors.Yellow;
						Assert.Null(native.GetBindingExpression(property));
						Assert.Equal(Microsoft.UI.Colors.Yellow, Assert.IsType<NativeSolidColorBrush>(native.Foreground).Color);
					}

					if (disconnect)
						((IElementHandler)handler).DisconnectHandler();
					else
						checkbox.Color = null;

					Assert.Same(source, native.GetBindingExpression(property)?.ParentBinding.Source);
					var replacement = new NativeSolidColorBrush(Microsoft.UI.Colors.Green);
					source.Foreground = replacement;
					Assert.Same(replacement, native.Foreground);
				}
				finally
				{
					if (((IElementHandler)handler).VirtualView is not null)
						((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task ClearingTintRevealsCurrentMergedIndeterminateResource() =>
			InvokeOnMainThreadAsync(() =>
			{
				const string fill = "CheckBoxCheckBackgroundFillIndeterminate";
				var original = new NativeSolidColorBrush(Microsoft.UI.Colors.Red);
				var replacement = new NativeSolidColorBrush(Microsoft.UI.Colors.Green);
				var native = new NativeCheckBox();
				var merged = new Microsoft.UI.Xaml.ResourceDictionary { [fill] = original };
				native.Resources.MergedDictionaries.Add(merged);
				var checkbox = new TriStateCheckbox { IsChecked = null };
				var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				TriStateCheckboxHandler handler;
				try
				{
					handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
				}

				try
				{
					Assert.Same(original, native.Resources[fill]);
					checkbox.Color = Graphics.Colors.Blue;
					Assert.Contains(native.Resources, entry => fill.Equals(entry.Key));
					Assert.NotSame(original, native.Resources[fill]);
					checkbox.Color = null;
					Assert.DoesNotContain(native.Resources, entry => fill.Equals(entry.Key));
					Assert.Same(original, native.Resources[fill]);
					merged.Remove(fill);
					merged[fill] = replacement;
					Assert.Same(replacement, native.Resources[fill]);
					checkbox.Color = Graphics.Colors.Blue;
					checkbox.Color = Graphics.Colors.Yellow;
					Assert.NotSame(replacement, native.Resources[fill]);
					checkbox.Color = null;
					Assert.DoesNotContain(native.Resources, entry => fill.Equals(entry.Key));
					Assert.Same(replacement, native.Resources[fill]);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ClearingTintRestoresNativeResourcesAndKeepsAppReplacements(bool retint) =>
			InvokeOnMainThreadAsync(() =>
			{
				const string fill = "CheckBoxCheckBackgroundFillIndeterminate";
				const string pressedFill = "CheckBoxCheckBackgroundFillIndeterminatePressed";
				const string disabledFill = "CheckBoxCheckBackgroundFillIndeterminateDisabled";
				var original = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Red);
				var replacement = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Green);
				var native = new NativeCheckBox();
				native.Resources[fill] = original;
				native.Resources[disabledFill] = new NativeSolidColorBrush(Microsoft.UI.Colors.Purple);
				var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				var checkbox = new TriStateCheckbox();
				TriStateCheckboxHandler handler;
				try
				{
					handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
				}

				try
				{
					Assert.Same(original, native.Resources[fill]);
					checkbox.Color = Graphics.Colors.Blue;
					Assert.NotSame(original, native.Resources[fill]);
					Assert.Contains(native.Resources, entry => pressedFill.Equals(entry.Key));
					Assert.True(native.Resources.Remove(pressedFill));
					native.Resources[pressedFill] = replacement;
					if (retint)
					{
						checkbox.Color = Graphics.Colors.Yellow;
						Assert.NotSame(replacement, native.Resources[pressedFill]);
					}
					Assert.True(native.Resources.Remove(disabledFill));
					checkbox.Color = null;
					Assert.Same(original, native.Resources[fill]);
					Assert.Same(replacement, native.Resources[pressedFill]);
					Assert.DoesNotContain(native.Resources, entry => disabledFill.Equals(entry.Key));
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task RetintingAfterNativeResourcesReplacementRestoresBothDictionaries() =>
			InvokeOnMainThreadAsync(() =>
			{
				const string fill = "CheckBoxCheckBackgroundFillIndeterminate";
				const string pressedFill = "CheckBoxCheckBackgroundFillIndeterminatePressed";
				var originalFill = new NativeSolidColorBrush(Microsoft.UI.Colors.Red);
				var replacementFill = new NativeSolidColorBrush(Microsoft.UI.Colors.Green);
				var native = new NativeCheckBox();
				var originalResources = native.Resources;
				originalResources[fill] = originalFill;
				var replacementResources = new Microsoft.UI.Xaml.ResourceDictionary { [fill] = replacementFill };
				var checkbox = new TriStateCheckbox { Color = Graphics.Colors.Blue, IsChecked = null };
				var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				TriStateCheckboxHandler handler;
				try
				{
					handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
				}

				try
				{
					Assert.Equal(Microsoft.UI.Colors.Blue, Assert.IsType<NativeSolidColorBrush>(originalResources[fill]).Color);
					Assert.Contains(originalResources, entry => pressedFill.Equals(entry.Key));

					native.Resources = replacementResources;
					checkbox.Color = Graphics.Colors.Yellow;

					Assert.Same(originalFill, originalResources[fill]);
					Assert.DoesNotContain(originalResources, entry => pressedFill.Equals(entry.Key));
					Assert.Equal(Microsoft.UI.Colors.Yellow, Assert.IsType<NativeSolidColorBrush>(replacementResources[fill]).Color);
					Assert.Equal(Microsoft.UI.Colors.Yellow, Assert.IsType<NativeSolidColorBrush>(replacementResources[pressedFill]).Color);

					checkbox.Color = null;

					Assert.Same(replacementFill, replacementResources[fill]);
					Assert.DoesNotContain(replacementResources, entry => pressedFill.Equals(entry.Key));
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
#endif
	}
}
#endif
