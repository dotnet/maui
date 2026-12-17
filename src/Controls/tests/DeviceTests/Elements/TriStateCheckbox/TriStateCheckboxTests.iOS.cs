using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using CoreAnimation;
using CoreGraphics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.CheckBox)]
	public class TriStateCheckboxAppleTests : ControlsHandlerTestBase
	{
		class StateHolder
		{
			public bool? State { get; set; } = false;
		}

		[Theory]
		[InlineData(true)]
		[InlineData(null)]
		public Task PrependedStateMappingDoesNotOverwriteReconnectedReplacement(bool? originalState) =>
			InvokeOnMainThreadAsync(() =>
			{
				var source = new StateHolder();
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
					Assert.Equal("0", handler.PlatformView.AccessibilityValue);
					Assert.Equal(0, events);
					Assert.Equal(0, executions);

					replacement.IsChecked = true;
					Assert.True(source.State);
					Assert.Equal("1", handler.PlatformView.AccessibilityValue);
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
				var original = new TriStateCheckbox { Color = Colors.Red };
				var replacement = new TriStateCheckbox { Color = Colors.Green };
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
					Assert.Equal(Colors.Green, handler.PlatformView.CheckBoxTintColor);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task FactoryViewActivationCyclesStateAndWritesBackBinding() =>
			InvokeOnMainThreadAsync(() =>
			{
				var source = new StateHolder();
				var checkbox = new TriStateCheckbox { BindingContext = source };
				checkbox.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));
				var values = new List<bool?>();
				int executions = 0;
				checkbox.Command = new Command(() => executions++);
				checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
				using var native = new MauiCheckBox();
				var handler = CreateFactoryHandler(checkbox, native);

				try
				{
					Assert.Same(native, handler.PlatformView);
					foreach (bool? state in new bool?[] { true, null, false })
					{
						native.SendActionForControlEvents(UIControlEvent.TouchUpInside);
						Assert.Equal(state, checkbox.IsChecked);
						Assert.Equal(state, source.State);
					}
					checkbox.IsEnabled = false;
					native.SendActionForControlEvents(UIControlEvent.TouchUpInside);
					Assert.False(checkbox.IsChecked);
					Assert.False(source.State);
					Assert.Equal(new bool?[] { true, null, false }, values);
					Assert.Equal(3, executions);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}

				native.Enabled = true;
				native.SendActionForControlEvents(UIControlEvent.TouchUpInside);
				Assert.True(native.IsChecked);
				Assert.False(checkbox.IsChecked);
				Assert.Equal(3, executions);
			});

		[Fact]
		public Task MixedFactoryViewCanBeReusedByBooleanCheckBox() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new MauiCheckBox();
				var triState = CreateFactoryHandler(new TriStateCheckbox { IsChecked = null }, native);
				try
				{
					Assert.Equal("mixed", native.AccessibilityValue);
				}
				finally
				{
					((IElementHandler)triState).DisconnectHandler();
				}

				var originalFactory = CheckBoxHandler.PlatformViewFactory;
				CheckBoxHandler.PlatformViewFactory = _ => native;
				var checkbox = new CheckBox();
				CheckBoxHandler handler;
				try
				{
					handler = CreateHandler<CheckBoxHandler>(checkbox);
				}
				finally
				{
					CheckBoxHandler.PlatformViewFactory = originalFactory;
				}

				try
				{
					Assert.Same(native, handler.PlatformView);
					Assert.Equal("0", native.AccessibilityValue);
					native.SendActionForControlEvents(UIControlEvent.TouchUpInside);
					Assert.True(checkbox.IsChecked);
					Assert.Equal("1", native.AccessibilityValue);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task ClearingManagedColorRestoresFactoryViewTint() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new MauiCheckBox { CheckBoxTintColor = Colors.Red };
				var checkbox = new TriStateCheckbox();
				var handler = CreateFactoryHandler(checkbox, native);
				try
				{
					Assert.Equal(Colors.Red, native.CheckBoxTintColor);
					checkbox.Color = Colors.Blue;
					Assert.Equal(Colors.Blue, native.CheckBoxTintColor);
					checkbox.Color = null;
					Assert.Equal(Colors.Red, native.CheckBoxTintColor);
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
		public Task ResettingManagedBackgroundPreservesNativeColor(bool disconnect, bool replace) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new MauiCheckBox { BackgroundColor = UIColor.Red };
				var checkbox = new TriStateCheckbox();
				var handler = CreateFactoryHandler(checkbox, native);
				var expected = replace ? UIColor.Green : UIColor.Red;
				try
				{
					Assert.Equal(UIColor.Red, native.BackgroundColor);
					checkbox.BackgroundColor = Colors.Blue;
					Assert.Equal(UIColor.Blue, native.BackgroundColor);
					if (replace)
						native.BackgroundColor = expected;
					if (!disconnect)
					{
						checkbox.ClearValue(VisualElement.BackgroundColorProperty);
						Assert.Equal(expected, native.BackgroundColor);
					}
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
				Assert.Equal(expected, native.BackgroundColor);
			});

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
						checkbox.Background = new SolidColorBrush(Colors.Blue);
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

		[Theory]
		[InlineData("clear")]
		[InlineData("replace")]
		[InlineData("disconnect")]
		[InlineData("dispose")]
		public Task LateImageBackgroundDoesNotOverwriteNewerBackground(string reset)
		{
			EnsureHandlerCreated(builder => builder.ConfigureImageSources(services =>
				services.AddService<IDelayedBackgroundImageSource>(_ => new DelayedBackgroundImageService())));
			return InvokeOnMainThreadAsync(async () =>
			{
				const string layerName = Microsoft.Maui.Platform.ViewExtensions.BackgroundLayerName;
				var bounds = new CGRect(0, 0, 24, 24);
				using var native = new MauiCheckBox { Frame = bounds, BackgroundColor = UIColor.Red };
				using var original = new CALayer { Name = layerName };
				native.Layer.InsertSublayer(original, 0);
				using var renderer = new UIGraphicsImageRenderer(bounds.Size);
				using var image = renderer.CreateImage(context =>
				{
					UIColor.Green.SetFill();
					context.CGContext.FillRect(bounds);
				});
				var checkbox = new TriStateCheckbox();
				var handler = (IElementHandler)CreateFactoryHandler(checkbox, native);
				var connected = true;
				try
				{
					var current = new DelayedBackgroundImageSource();
					checkbox.Background = new ImageBrush(current);
					await current.CompleteAsync(image);
					Assert.Equal(UIColor.Clear, native.BackgroundColor);
					var imageLayer = Assert.Single(native.Layer.Sublayers!, layer => layer.Name == layerName);
					Assert.NotNull(imageLayer.Contents);
					Assert.Null(original.SuperLayer);

					var stale = new DelayedBackgroundImageSource();
					checkbox.Background = new ImageBrush(stale);
					await stale.WaitForLoadAsync();
					switch (reset)
					{
						case "clear":
							checkbox.ClearValue(VisualElement.BackgroundProperty);
							break;
						case "replace":
							checkbox.Background = new SolidColorBrush(Colors.Blue);
							break;
						case "disconnect":
						case "dispose":
							handler.DisconnectHandler();
							connected = false;
							break;
					}

					if (reset == "dispose")
						native.Dispose();

					var result = await stale.CompleteAsync(image);
					Assert.True(result.IsDisposed);
					if (reset == "dispose")
						return;

					Assert.Equal(reset == "replace" ? UIColor.Blue : UIColor.Red, native.BackgroundColor);
					if (reset == "replace")
						Assert.DoesNotContain(native.Layer.Sublayers ?? [], layer => layer.Name == layerName);
					else
						Assert.Equal(original, Assert.Single(native.Layer.Sublayers!, layer => layer.Name == layerName));
				}
				finally
				{
					if (connected)
						handler.DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task PublicBackgroundImageUpdateChecksViewLifetimeAfterLoad(bool dispose)
		{
			EnsureHandlerCreated(builder => builder.ConfigureImageSources(services =>
				services.AddService<IDelayedBackgroundImageSource>(_ => new DelayedBackgroundImageService())));
			return InvokeOnMainThreadAsync(async () =>
			{
				var bounds = new CGRect(0, 0, 24, 24);
				using var native = new UIView { Frame = bounds, BackgroundColor = UIColor.Red };
				using var renderer = new UIGraphicsImageRenderer(bounds.Size);
				using var image = renderer.CreateImage(context =>
				{
					UIColor.Green.SetFill();
					context.CGContext.FillRect(bounds);
				});
				var provider = MauiContext.Services.GetRequiredService<IImageSourceServiceProvider>();
				var source = new DelayedBackgroundImageSource();
				var update = native.UpdateBackgroundImageSourceAsync(source, provider);
				await source.WaitForLoadAsync();
				if (dispose)
					native.Dispose();

				using var result = await source.CompleteAsync(image);
				await update;
				Assert.Equal(dispose, result.IsDisposed);
				Assert.Equal(!dispose, result.WasRead);
				if (!dispose)
				{
					Assert.Equal(UIColor.Clear, native.BackgroundColor);
					var layer = Assert.Single(native.Layer.Sublayers!, layer =>
						layer.Name == Microsoft.Maui.Platform.ViewExtensions.BackgroundLayerName);
					Assert.NotNull(layer.Contents);
				}
			});
		}

		[Fact]
		public Task PrependedBackgroundMappingDoesNotCancelReplacementImage()
		{
			EnsureHandlerCreated(builder => builder.ConfigureImageSources(services =>
				services.AddService<IDelayedBackgroundImageSource>(_ => new DelayedBackgroundImageService())));
			return InvokeOnMainThreadAsync(async () =>
			{
				var source = new DelayedBackgroundImageSource();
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
					using var renderer = new UIGraphicsImageRenderer(new CGSize(1, 1));
					using var image = renderer.CreateImage(context =>
					{
						UIColor.Green.SetFill();
						context.CGContext.FillRect(new CGRect(0, 0, 1, 1));
					});
					using var result = await source.CompleteAsync(image);
					var layer = Assert.Single(handler.PlatformView.Layer.Sublayers!, layer =>
						layer.Name == Microsoft.Maui.Platform.ViewExtensions.BackgroundLayerName);
					Assert.True(result.WasRead);
					Assert.NotNull(layer.Contents);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
					await source.Cancel();
				}
			});
		}

		[Fact]
		public Task CancellingImageSourceDoesNotReplaceOwnedAppleBackground()
		{
			EnsureHandlerCreated(builder => builder.ConfigureImageSources(services =>
				services.AddService<IDelayedBackgroundImageSource>(_ => new DelayedBackgroundImageService())));
			return InvokeOnMainThreadAsync(async () =>
			{
				using var native = new UIView { BackgroundColor = UIColor.Red };
				var provider = MauiContext.Services.GetRequiredService<IImageSourceServiceProvider>();
				var source = new DelayedBackgroundImageSource();
				bool applied = false;
				var update = native.UpdateBackgroundImageSourceAsync(source, provider, _ => applied = true);

				await source.WaitForLoadAsync();
				Assert.True(await source.Cancel());
				await update;

				Assert.False(applied);
				Assert.Equal(UIColor.Red, native.BackgroundColor);
			});
		}

		[Fact]
		public Task PendingBackgroundImageDoesNotRetainDisconnectedCheckbox()
		{
			EnsureHandlerCreated(builder => builder.ConfigureImageSources(services =>
				services.AddService<IDelayedBackgroundImageSource>(_ => new DelayedBackgroundImageService())));
			return InvokeOnMainThreadAsync(async () =>
			{
				var source = new DelayedBackgroundImageSource();
				var checkbox = StartBackgroundLoadAndDisconnect(source);
				await source.WaitForLoadAsync();
				try
				{
					GC.Collect();
					GC.WaitForPendingFinalizers();
					GC.Collect();
					Assert.False(checkbox.IsAlive);
				}
				finally
				{
					using var image = new UIImage();
					using var result = await source.CompleteAsync(image);
					Assert.True(result.IsDisposed);
				}
			});
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		WeakReference StartBackgroundLoadAndDisconnect(DelayedBackgroundImageSource source)
		{
			var checkbox = new TriStateCheckbox();
			var handler = (IElementHandler)CreateHandler<TriStateCheckboxHandler>(checkbox);
			checkbox.Background = new ImageBrush(source);
			handler.DisconnectHandler();
			Assert.Null(handler.VirtualView);
			return new WeakReference(checkbox);
		}

		interface IDelayedBackgroundImageSource : IImageSource
		{
		}

		sealed class DelayedBackgroundImageSource : ImageSource, IDelayedBackgroundImageSource
		{
			readonly TaskCompletionSource<IImageSourceServiceResult<UIImage>> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
			readonly TaskCompletionSource<bool> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public Task<IImageSourceServiceResult<UIImage>> Load()
			{
				_started.TrySetResult(true);
				return _completion.Task;
			}

			public async Task<DelayedBackgroundImageResult> CompleteAsync(UIImage image)
			{
				await WaitForLoadAsync();
				var processed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				var result = new DelayedBackgroundImageResult(image, processed);
				_completion.SetResult(result);
				await processed.Task.WaitAsync(TimeSpan.FromSeconds(5));
				return result;
			}

			public Task WaitForLoadAsync() => _started.Task.WaitAsync(TimeSpan.FromSeconds(5));

			public override Task<bool> Cancel() => Task.FromResult(_completion.TrySetCanceled());
		}

		sealed class DelayedBackgroundImageResult(UIImage image, TaskCompletionSource<bool> processed)
			: ImageSourceServiceLoadResult(() => processed.TrySetResult(true)), IImageSourceServiceResult<UIImage>
		{
			public bool WasRead { get; private set; }

			public UIImage Value
			{
				get
				{
					WasRead = true;
					// The mapper has no awaits after reading Value, so this runs after it finishes on the main thread.
					Assert.True(Foundation.NSThread.IsMain);
					CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => { processed.TrySetResult(true); });
					return image;
				}
			}
		}

		sealed class DelayedBackgroundImageService : IImageSourceService<IDelayedBackgroundImageSource>
		{
			public Task<IImageSourceServiceResult<UIImage>> GetImageAsync(IImageSource source, float scale = 1,
				CancellationToken cancellationToken = default) =>
				Assert.IsType<DelayedBackgroundImageSource>(source).Load();
		}

		[Fact]
		public Task MappingEmptyBackgroundDoesNotAllocatePerUpdate() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new MauiCheckBox();
				var handler = CreateFactoryHandler(new TriStateCheckbox(), native);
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

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ClearingManagedBackgroundKeepsEqualNativeColorReplacement(bool remap) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new MauiCheckBox { BackgroundColor = UIColor.Red };
				var checkbox = new TriStateCheckbox { BackgroundColor = Colors.Blue };
				var handler = CreateFactoryHandler(checkbox, native);
				try
				{
					Assert.Equal(UIColor.Blue, native.BackgroundColor);
					native.BackgroundColor = UIColor.Blue;
					if (remap)
					{
						checkbox.BackgroundColor = Colors.Lime;
						Assert.Equal(UIColor.Green, native.BackgroundColor);
					}
					checkbox.ClearValue(VisualElement.BackgroundColorProperty);
					Assert.Equal(UIColor.Blue, native.BackgroundColor);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ClearingManagedBackgroundRestoresOnlyUnreplacedFactoryLayer(bool replace) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new MauiCheckBox();
				using var original = new CALayer { Name = Microsoft.Maui.Platform.ViewExtensions.BackgroundLayerName };
				using var replacement = new CALayer { Name = original.Name };
				native.Layer.InsertSublayer(original, 0);
				var checkbox = new TriStateCheckbox();
				var handler = CreateFactoryHandler(checkbox, native);
				try
				{
					Assert.Equal(native.Layer, original.SuperLayer);
					checkbox.BackgroundColor = Colors.Blue;
					Assert.Null(original.SuperLayer);
					if (replace)
						native.Layer.InsertSublayer(replacement, 0);
					checkbox.ClearValue(VisualElement.BackgroundColorProperty);
					Assert.Equal(native.Layer, (replace ? replacement : original).SuperLayer);
					if (replace)
						Assert.Null(original.SuperLayer);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ResettingManagedBackgroundDoesNotReclaimReparentedFactoryLayer(bool disconnect) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new MauiCheckBox();
				using var newOwner = new UIView();
				using var original = new CALayer { Name = Microsoft.Maui.Platform.ViewExtensions.BackgroundLayerName };
				native.Layer.InsertSublayer(original, 0);
				var checkbox = new TriStateCheckbox();
				var handler = (IElementHandler)CreateFactoryHandler(checkbox, native);
				try
				{
					checkbox.BackgroundColor = Colors.Blue;
					Assert.Null(original.SuperLayer);
					newOwner.Layer.AddSublayer(original);
					Assert.Equal(newOwner.Layer, original.SuperLayer);

					if (disconnect)
						handler.DisconnectHandler();
					else
						checkbox.ClearValue(VisualElement.BackgroundColorProperty);

					Assert.Equal(newOwner.Layer, original.SuperLayer);
				}
				finally
				{
					if (handler.PlatformView is not null)
						handler.DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ClearingManagedColorPreservesExplicitAndInheritedNativeTints(bool inheritsTint) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var parent = new UIView { TintColor = UIColor.Red };
				using var native = new MauiCheckBox();
				parent.AddSubview(native);
				if (!inheritsTint)
				{
					native.TintColor = UIColor.Yellow;
					native.ImageView.TintColor = UIColor.Green;
				}

				var checkbox = new TriStateCheckbox { Color = Colors.Blue };
				var handler = CreateFactoryHandler(checkbox, native);
				try
				{
					Assert.Equal(Colors.Blue, native.CheckBoxTintColor);
					checkbox.Color = null;
					parent.TintColor = UIColor.Purple;
					Assert.Null(native.CheckBoxTintColor);
					Assert.Equal(inheritsTint ? UIColor.Purple : UIColor.Yellow, native.TintColor);
					Assert.Equal(inheritsTint ? UIColor.Purple : UIColor.Green, native.ImageView.TintColor);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		TriStateCheckboxHandler CreateFactoryHandler(TriStateCheckbox checkbox, MauiCheckBox native)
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

		[Fact]
		public Task ManagedColorTintsFactoryTemplateImageWithoutChangingNativeTint() =>
			InvokeOnMainThreadAsync(() =>
			{
				var bounds = new CGRect(0, 0, 8, 8);
				using var format = new UIGraphicsImageRendererFormat();
				format.Scale = format.Scale == 1 ? 2 : 1;
				using var renderer = new UIGraphicsImageRenderer(bounds.Size, format);
				using var source = renderer.CreateImage(context =>
				{
					UIColor.White.SetFill();
					context.CGContext.FillRect(new CGRect(0, 0, 4, 8));
				});
				using var template = source.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);
				using var native = new FactoryImageCheckBox(template) { TintColor = UIColor.Red };
				var checkbox = new TriStateCheckbox { Color = Colors.Blue };
				var handler = CreateFactoryHandler(checkbox, native);
				try
				{
					var tinted = native.ImageForState(UIControlState.Normal);
					Assert.Equal(UIImageRenderingMode.AlwaysOriginal, tinted.RenderingMode);
					var scale = tinted.CurrentScale;
					Assert.Equal(source.CurrentScale, scale);
					Assert.Equal(source.CGImage.Width, tinted.CGImage.Width);
					Assert.Equal(source.CGImage.Height, tinted.CGImage.Height);
					tinted.AssertColorAtPoint(Colors.Blue.ToPlatform(), (int)(2 * scale), (int)(4 * scale));
					Assert.Equal(0, tinted.GetPixel((int)(6 * scale), (int)(4 * scale))[3]);
					Assert.Equal(UIColor.Red, native.TintColor);

					checkbox.Color = Colors.Lime;
					tinted = native.ImageForState(UIControlState.Normal);
					Assert.Equal(UIImageRenderingMode.AlwaysOriginal, tinted.RenderingMode);
					tinted.AssertColorAtPoint(Colors.Lime.ToPlatform(), (int)(2 * scale), (int)(4 * scale));

					checkbox.Color = null;
					Assert.Equal(UIImageRenderingMode.AlwaysTemplate, native.ImageForState(UIControlState.Normal).RenderingMode);
					Assert.Equal(UIColor.Red, native.TintColor);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task ManagedColorDoesNotTintFactoryOriginalImage() =>
			InvokeOnMainThreadAsync(() =>
			{
				var bounds = new CGRect(0, 0, 8, 8);
				using var renderer = new UIGraphicsImageRenderer(bounds.Size);
				using var source = renderer.CreateImage(context =>
				{
					UIColor.Red.SetFill();
					context.CGContext.FillRect(bounds);
				});
				using var original = source.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
				using var native = new FactoryImageCheckBox(original);
				var checkbox = new TriStateCheckbox { Color = Colors.Blue };
				var handler = CreateFactoryHandler(checkbox, native);
				try
				{
					native.ImageForState(UIControlState.Normal).AssertColorAtPoint(UIColor.Red, 2, 2);

					checkbox.Color = Colors.Lime;
					native.ImageForState(UIControlState.Normal).AssertColorAtPoint(UIColor.Red, 2, 2);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		class FactoryImageCheckBox(UIImage image) : MauiCheckBox
		{
			protected override UIImage GetCheckBoxImage() => image;
		}

		[Fact]
		public Task CheckedAndMixedTransitionsSetNativeImageOnce() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new ImageCountingCheckBox();
				var checkbox = new TriStateCheckbox { IsChecked = true, Color = Colors.Blue };
				var handler = CreateFactoryHandler(checkbox, native);
				try
				{
					var originalCount = native.ImagesSet;
					checkbox.IsChecked = null;
					Assert.Equal(originalCount + 1, native.ImagesSet);
					Assert.Equal("mixed", native.AccessibilityValue);

					checkbox.IsChecked = true;
					Assert.Equal(originalCount + 2, native.ImagesSet);
					Assert.Equal("1", native.AccessibilityValue);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		class ImageCountingCheckBox : MauiCheckBox
		{
			public int ImagesSet { get; private set; }

			public override void SetImage(UIImage image, UIControlState forState)
			{
				ImagesSet++;
				base.SetImage(image, forState);
			}
		}

		[Fact]
		public Task NativeAccessibilityDistinguishesMixedFromBothBooleanStates() =>
			InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox { IsChecked = null };
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				try
				{
					var native = handler.PlatformView;
					Assert.Equal("mixed", native.AccessibilityValue);
					checkbox.IsChecked = true;
					Assert.Equal("1", native.AccessibilityValue);
					checkbox.IsChecked = false;
					Assert.Equal("0", native.AccessibilityValue);
					checkbox.IsChecked = null;
					Assert.Equal("mixed", native.AccessibilityValue);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task TransparentFactoryTintDoesNotPoisonSharedMixedImage() =>
			InvokeOnMainThreadAsync(() =>
			{
				// Exercise first use independently of the order in which device tests run.
				var cache = typeof(MauiCheckBox).GetField("Indeterminate", BindingFlags.Static | BindingFlags.NonPublic)!;
				var previous = cache.GetValue(null);
				cache.SetValue(null, null);
				try
				{
					using var transparent = new MauiCheckBox { CheckBoxTintColor = Colors.Transparent };
					using var opaque = new MauiCheckBox { CheckBoxTintColor = Colors.Red };
					opaque.LayoutSubviews();
					var first = CreateFactoryHandler(new TriStateCheckbox { IsChecked = null }, transparent);
					try
					{
						transparent.LayoutSubviews();
						Assert.Equal(UIImageRenderingMode.AlwaysTemplate, transparent.ImageForState(UIControlState.Normal).RenderingMode);

						var checkbox = new TriStateCheckbox { IsChecked = null };
						var second = CreateFactoryHandler(checkbox, opaque);
						try
						{
							AssertMixedMask(opaque, UIImageRenderingMode.AlwaysTemplate);
							checkbox.Color = Colors.White;
							AssertMixedMask(opaque, UIImageRenderingMode.AlwaysOriginal);

							checkbox.Color = null;
							AssertMixedMask(opaque, UIImageRenderingMode.AlwaysTemplate);
						}
						finally
						{
							((IElementHandler)second).DisconnectHandler();
						}
					}
					finally
					{
						((IElementHandler)first).DisconnectHandler();
					}
				}
				finally
				{
					cache.SetValue(null, previous);
				}
			});

		static void AssertMixedMask(MauiCheckBox checkbox, UIImageRenderingMode mode)
		{
			var image = checkbox.ImageForState(UIControlState.Normal);
			Assert.Equal(mode, image.RenderingMode);
			var scale = image.CurrentScale;
			var center = (int)(9 * scale);
			Assert.Equal(255, image.GetPixel(center, (int)(4 * scale))[3]);
			Assert.InRange((int)image.GetPixel(center, center)[3], 0, 64);
		}

		[Fact]
		public Task MixedImageDiffersFromBooleanImagesAndTracksDisabledTint() =>
			InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox();
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				try
				{
					var native = handler.PlatformView;
					native.LayoutSubviews();
					var uncheckedImage = ReadImage(native);
					checkbox.IsChecked = true;
					var checkedImage = ReadImage(native);
					checkbox.IsChecked = null;
					var mixedImage = ReadImage(native);
					Assert.NotEqual(uncheckedImage, mixedImage);
					Assert.NotEqual(checkedImage, mixedImage);

					checkbox.IsEnabled = false;
					checkbox.Color = Colors.Red;
					Assert.Equal(UIImageRenderingMode.AlwaysOriginal, native.ImageForState(UIControlState.Normal).RenderingMode);
					var redMixedImage = ReadImage(native);
					checkbox.IsChecked = false;
					Assert.NotEqual(redMixedImage, ReadImage(native));
					checkbox.IsChecked = true;
					Assert.NotEqual(redMixedImage, ReadImage(native));
					checkbox.IsChecked = null;

					checkbox.Color = Colors.Blue;
					Assert.NotEqual(redMixedImage, ReadImage(native));
					checkbox.Color = null;
					Assert.Equal(UIImageRenderingMode.AlwaysTemplate, native.ImageForState(UIControlState.Normal).RenderingMode);
					Assert.Equal(mixedImage, ReadImage(native));
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		static byte[] ReadImage(MauiCheckBox checkbox)
		{
			using var imageData = checkbox.ImageForState(UIControlState.Normal).AsPNG();
			return imageData.ToArray();
		}
	}
}
