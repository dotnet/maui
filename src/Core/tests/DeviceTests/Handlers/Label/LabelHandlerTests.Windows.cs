using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class LabelHandlerTests
	{
		[Theory]
		[Category(TestCategory.Fonts)]
		[InlineData(true, Skip = "https://github.com/dotnet/maui/issues/26749")]
		[InlineData(false)]
		public async Task FontFamilyIsCorrectForRendering(bool validateSize)
		{
			var label = new LabelStub
			{
				Font = Font.OfSize("Ion", 20),
				Text = "\xf30c",
			};

			var (bounds, font) = await GetValueAsync(label, handler =>
			{
				var fe = handler.VirtualView.ToPlatform();
				var tb = fe as TextBlock;

				return tb.AttachAndRun(() => (tb.GetBoundingBox(), tb.FontFamily.Source), MauiContext);
			});

			var expectedFont = "ms-appx:///ionicons.ttf#Ionicons";

			Assert.Equal(expectedFont, font);

			if (validateSize)
			{
				Assert.True(bounds.Width > 20, $"Width ({bounds.Width}x{bounds.Height}) was too narrow, the font probably did not load correctly.");
				Assert.True(bounds.Height < 30, $"Height ({bounds.Width}x{bounds.Height}) was too tall, the font probably did not load correctly.");
			}
		}

		[Theory]
		[Category(TestCategory.Fonts)]
		[InlineData(true, Skip = "https://github.com/dotnet/maui/issues/26749")]
		[InlineData(false)]
		public async Task EmbeddedFontFamilyIsCorrectForRendering(bool validateSize)
		{
			var label = new LabelStub
			{
				Font = Font.OfSize("Embedded", 20),
				Text = "\xf30c",
			};

			var (bounds, font) = await GetValueAsync(label, handler =>
			{
				var fe = handler.VirtualView.ToPlatform();
				var tb = fe as TextBlock;

				return tb.AttachAndRun(() => (tb.GetBoundingBox(), tb.FontFamily.Source), MauiContext);
			});


#if UNPACKAGED
			var expectedSuffix = "Fonts\\ionicons.ttf#Ionicons";
			var root = Path.GetFullPath(Path.Combine(FileSystem.CacheDirectory, ".."));
			var fullFontName = Path.GetFullPath(Path.Combine(root, expectedSuffix));
			var expectedFont = "ms-appx:///" + fullFontName.Replace("\\", "/", StringComparison.OrdinalIgnoreCase);
#else
			var expectedFont = "ms-appdata:///temp/Fonts/ionicons.ttf#Ionicons";
#endif

			Assert.Equal(expectedFont, font);

			if (validateSize)
			{
				Assert.True(bounds.Width > 20, $"Width ({bounds.Width}x{bounds.Height}) was too narrow, the font probably did not load correctly.");
				Assert.True(bounds.Height < 30, $"Height ({bounds.Width}x{bounds.Height}) was too tall, the font probably did not load correctly.");
			}
		}

		[Fact(DisplayName = "LineHeight Resets To Default")]
		public async Task LineHeightResetsToDefault()
		{
			var label = new LabelStub
			{
				Text = "Test",
				LineHeight = 3,
			};

			var handler = await CreateHandlerAsync(label);

			var values = await InvokeOnMainThreadAsync(() =>
			{
				var initial = handler.PlatformView.ReadLocalValue(TextBlock.LineHeightProperty);

				label.LineHeight = -1;
				handler.UpdateValue(nameof(ILabel.LineHeight));

				var reset = handler.PlatformView.ReadLocalValue(TextBlock.LineHeightProperty);
				label.Font = Font.SystemFontOfSize(32);
				handler.UpdateValue(nameof(ILabel.Font));
				var afterFontChange = handler.PlatformView.ReadLocalValue(TextBlock.LineHeightProperty);

				label.LineHeight = 2;
				handler.UpdateValue(nameof(ILabel.LineHeight));
				var restored = handler.PlatformView.LineHeight;
				label.Font = Font.SystemFontOfSize(40);
				handler.UpdateValue(nameof(ILabel.Font));

				return (Initial: initial, Reset: reset, AfterFontChange: afterFontChange, Restored: restored,
					AfterRestoredFontChange: handler.PlatformView.LineHeight);
			});

			Assert.NotEqual(DependencyProperty.UnsetValue, values.Initial);
			Assert.Equal(DependencyProperty.UnsetValue, values.Reset);
			Assert.Equal(DependencyProperty.UnsetValue, values.AfterFontChange);
			Assert.Equal(64, values.Restored);
			Assert.Equal(80, values.AfterRestoredFontChange);
		}

		[Theory]
		[InlineData(16, 32, 1.1)]
		[InlineData(32, 16, 1.1)]
		[InlineData(16, 32, 0)]
		public async Task LineHeightTracksFontSize(double initialSize, double newSize, double lineHeight)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var label = new LabelStub
				{
					Text = "The quick brown fox jumps over the lazy dog and runs away.",
					Font = Font.SystemFontOfSize(initialSize),
					LineHeight = lineHeight,
					Width = Primitives.Dimension.Unset,
					Height = Primitives.Dimension.Unset
				};
				var reference = new LabelStub
				{
					Text = label.Text,
					Font = Font.SystemFontOfSize(newSize),
					LineHeight = lineHeight,
					Width = label.Width,
					Height = label.Height
				};
				var handler = CreateHandler(label);
				var referenceHandler = CreateHandler(reference);
				var constraint = new global::Windows.Foundation.Size(160, double.PositiveInfinity);
				handler.PlatformView.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
				referenceHandler.PlatformView.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
				handler.PlatformView.TextWrapping = TextWrapping.Wrap;
				referenceHandler.PlatformView.TextWrapping = TextWrapping.Wrap;
				handler.PlatformView.Measure(constraint);

				label.Font = Font.SystemFontOfSize(newSize);
				handler.UpdateValue(nameof(ILabel.Font));

				Assert.Equal(newSize, handler.PlatformView.FontSize);
				Assert.Equal(referenceHandler.PlatformView.LineHeight, handler.PlatformView.LineHeight);
				referenceHandler.PlatformView.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
				var singleLineHeight = referenceHandler.PlatformView.DesiredSize.Height;
				referenceHandler.PlatformView.Measure(constraint);
				Assert.True(referenceHandler.PlatformView.DesiredSize.Height > singleLineHeight,
					"The reference label must wrap onto multiple lines.");
				handler.PlatformView.Measure(constraint);
				Assert.Equal(referenceHandler.PlatformView.DesiredSize.Height, handler.PlatformView.DesiredSize.Height);
			});
		}

		[Fact]
		public async Task FontChangePreservesNativeLineHeightWhenUnset()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var label = new LabelStub { Text = "Test", Font = Font.SystemFontOfSize(16) };
				var handler = CreateHandler(label);
				handler.PlatformView.LineHeight = 42;

				label.Font = Font.SystemFontOfSize(32);
				handler.UpdateValue(nameof(ILabel.Font));

				Assert.Equal(42, handler.PlatformView.LineHeight);
			});
		}

		[Fact]
		public async Task FontChangeTracksCustomFontWithoutRemappingLineHeight()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var label = new LabelStub { Text = "Test", Font = Font.SystemFontOfSize(16), LineHeight = 1.1 };
				var mapper = new PropertyMapper<ILabel, LabelHandler>(LabelHandler.Mapper);
				mapper.AppendToMapping(nameof(ILabel.Font), (handler, view) =>
					handler.PlatformView.FontSize = Math.Max(24, handler.PlatformView.FontSize));
				int lineHeightUpdates = 0;
				mapper.AppendToMapping(nameof(ILabel.LineHeight), (handler, view) =>
					lineHeightUpdates++);
				var handler = new LabelHandler(mapper);
				InitializeViewHandler(label, handler);
				Assert.Equal(24 * label.LineHeight, handler.PlatformView.LineHeight, 4);
				lineHeightUpdates = 0;

				label.Font = Font.SystemFontOfSize(20);
				handler.UpdateValue(nameof(ILabel.Font));
				Assert.Equal(0, lineHeightUpdates);
				Assert.Equal(24, handler.PlatformView.FontSize);
				Assert.Equal(24 * label.LineHeight, handler.PlatformView.LineHeight, 4);

				label.Font = Font.SystemFontOfSize(32);
				handler.UpdateValue(nameof(ILabel.Font));
				Assert.Equal(0, lineHeightUpdates);
				Assert.Equal(32 * label.LineHeight, handler.PlatformView.LineHeight, 4);
			});
		}

		[Fact]
		public async Task LineHeightMapsOnceOnAttachmentAndReattachment()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var label = new LabelStub { Text = "Test", Font = Font.SystemFontOfSize(16), LineHeight = 1.1 };
				var mapper = new PropertyMapper<ILabel, LabelHandler>(LabelHandler.Mapper);
				int lineHeightUpdates = 0;
				mapper.AppendToMapping(nameof(ILabel.LineHeight), (handler, view) => lineHeightUpdates++);
				var handler = new LabelHandler(mapper);
				InitializeViewHandler(label, handler);
				Assert.Equal(1, lineHeightUpdates);

				var platformView = handler.PlatformView;
				var replacement = new LabelStub { Text = "Replacement", Font = Font.SystemFontOfSize(20), LineHeight = 1.5 };
				handler.SetVirtualView(replacement);
				Assert.Same(platformView, handler.PlatformView);
				Assert.Equal(2, lineHeightUpdates);
				Assert.Equal(30, handler.PlatformView.LineHeight, 4);

				replacement.Font = Font.SystemFontOfSize(32);
				handler.UpdateValue(nameof(ILabel.Font));
				Assert.Equal(2, lineHeightUpdates);
				Assert.Equal(48, handler.PlatformView.LineHeight, 4);

				((IElementHandler)handler).DisconnectHandler();
				handler.SetVirtualView(label);
				Assert.Equal(3, lineHeightUpdates);
				label.Font = Font.SystemFontOfSize(32);
				handler.UpdateValue(nameof(ILabel.Font));
				Assert.Equal(3, lineHeightUpdates);
				Assert.Equal(32 * label.LineHeight, handler.PlatformView.LineHeight, 4);
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task LineHeightMappingCanUpdateFontWithoutReentry(bool duringAttachment)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var label = new LabelStub { Text = "Test", Font = Font.SystemFontOfSize(16), LineHeight = 1.1 };
				var mapper = new PropertyMapper<ILabel, LabelHandler>(LabelHandler.Mapper);
				int lineHeightUpdates = 0;
				bool updateFont = duringAttachment;
				mapper.AppendToMapping(nameof(ILabel.LineHeight), (handler, view) =>
				{
					lineHeightUpdates++;
					// Bound the reproduction instead of overflowing the test runner's stack.
					if (updateFont && lineHeightUpdates < 8)
						handler.UpdateValue(nameof(ILabel.Font));
				});
				var handler = new LabelHandler(mapper);
				InitializeViewHandler(label, handler);

				if (!duringAttachment)
				{
					lineHeightUpdates = 0;
					updateFont = true;
					handler.UpdateValue(nameof(ILabel.LineHeight));
				}

				Assert.Equal(1, lineHeightUpdates);
			});
		}

		[Theory]
		[InlineData(true, false, 2)]
		[InlineData(false, true, 1)]
		public async Task FontMappingWorkaroundPreservesLineHeightCallbackCount(bool duringAttachment, bool clampAfterWorkaround, int expectedUpdates)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var label = new LabelStub { Text = "Test", Font = Font.SystemFontOfSize(16), LineHeight = 1.1 };
				var mapper = new PropertyMapper<ILabel, LabelHandler>(LabelHandler.Mapper);
				mapper.AppendToMapping(nameof(ITextStyle.Font), (handler, view) =>
				{
					if (view.LineHeight >= 0)
						handler.UpdateValue(nameof(ILabel.LineHeight));
				});
				if (clampAfterWorkaround)
					mapper.AppendToMapping(nameof(ILabel.Font), (handler, view) =>
						handler.PlatformView.FontSize = Math.Max(24, handler.PlatformView.FontSize));
				int lineHeightUpdates = 0;
				mapper.AppendToMapping(nameof(ILabel.LineHeight), (handler, view) => lineHeightUpdates++);
				var handler = new LabelHandler(mapper);
				InitializeViewHandler(label, handler);

				if (!duringAttachment)
				{
					lineHeightUpdates = 0;
					label.Font = Font.SystemFontOfSize(clampAfterWorkaround ? 20 : 32);
					handler.UpdateValue(nameof(ILabel.Font));
				}

				Assert.Equal(expectedUpdates, lineHeightUpdates);
				Assert.Equal(handler.PlatformView.FontSize * label.LineHeight, handler.PlatformView.LineHeight, 4);
			});
		}

		[Fact]
		public async Task FontChangesPreserveCustomNativeLineHeight()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var label = new LabelStub { Text = "Test", Font = Font.SystemFontOfSize(16), LineHeight = 1.1 };
				var mapper = new PropertyMapper<ILabel, LabelHandler>(LabelHandler.Mapper);
				int lineHeightUpdates = 0;
				mapper.AppendToMapping(nameof(ILabel.LineHeight), (handler, view) =>
				{
					lineHeightUpdates++;
					handler.PlatformView.LineHeight = 42;
				});
				var handler = new LabelHandler(mapper);
				InitializeViewHandler(label, handler);
				lineHeightUpdates = 0;

				label.Font = Font.SystemFontOfSize(32);
				handler.UpdateValue(nameof(ILabel.Font));

				Assert.Equal(0, lineHeightUpdates);
				Assert.Equal(42, handler.PlatformView.LineHeight);
			});
		}

		bool GetNativeIsTextSelectable(LabelHandler labelHandler) =>
			GetPlatformLabel(labelHandler).IsTextSelectionEnabled;

		[Fact(DisplayName = "IsEnabled Changes Update Text Selection")]
		public async Task IsEnabledChangesUpdateTextSelection()
		{
			var label = new LabelStub { Text = "Test", IsTextSelectable = true };

			var handler = await CreateHandlerAsync(label);

			var values = await InvokeOnMainThreadAsync(() =>
			{
				var initial = GetNativeIsTextSelectable(handler);

				label.IsEnabled = false;
				handler.UpdateValue(nameof(IView.IsEnabled));
				var disabled = GetNativeIsTextSelectable(handler);

				label.IsEnabled = true;
				handler.UpdateValue(nameof(IView.IsEnabled));
				var enabled = GetNativeIsTextSelectable(handler);

				label.IsEnabled = false;
				handler.UpdateValue(nameof(IView.IsEnabled));
				var disabledAgain = GetNativeIsTextSelectable(handler);

				return (initial, disabled, enabled, disabledAgain);
			});

			Assert.Equal((true, false, true, false), values);
		}

		[Fact(DisplayName = "IsEnabled Mapping Appended To ViewMapper Still Runs For Label")]
		public async Task AppendedIsEnabledMappingStillRunsForLabel()
		{
			var label = new LabelStub { Text = "Test", IsTextSelectable = true };
			var handler = await CreateHandlerAsync(label);

			// The mapper is shared and can't be restored, so the callback is switched off again afterwards.
			var active = true;
			var calls = 0;
			ViewHandler.ViewMapper.AppendToMapping<IView, IViewHandler>(nameof(IView.IsEnabled), (h, v) =>
			{
				if (active)
				{
					calls++;
				}
			});

			try
			{
				var selectable = await InvokeOnMainThreadAsync(() =>
				{
					label.IsEnabled = false;
					handler.UpdateValue(nameof(IView.IsEnabled));
					return GetNativeIsTextSelectable(handler);
				});

				Assert.Equal(1, calls);
				Assert.False(selectable);
			}
			finally
			{
				active = false;
			}
		}

		[Fact(DisplayName = "Unset IsTextSelectable Keeps Native Selection")]
		public async Task UnsetIsTextSelectableKeepsNativeSelection()
		{
			var label = new LabelStub { Text = "Test" };
			var handler = await CreateHandlerAsync(label);

			var isSelectable = await InvokeOnMainThreadAsync(() =>
			{
				GetPlatformLabel(handler).IsTextSelectionEnabled = true;
				handler.UpdateValue(nameof(ILabel.IsTextSelectable));
				return GetNativeIsTextSelectable(handler);
			});

			Assert.True(isSelectable);
		}

		TextBlock GetPlatformLabel(LabelHandler labelHandler) =>
			labelHandler.PlatformView;

		string GetNativeText(LabelHandler labelHandler) =>
			GetPlatformLabel(labelHandler).Text;

		Color GetNativeTextColor(LabelHandler labelHandler)
		{
			var platformLabel = GetPlatformLabel(labelHandler);

			var foreground = platformLabel.Foreground;

			if (foreground is SolidColorBrush solidColorBrush)
				return solidColorBrush.Color.ToColor();

			return null;
		}

		UI.Xaml.TextAlignment GetNativeHorizontalTextAlignment(LabelHandler labelHandler) =>
			GetPlatformLabel(labelHandler).TextAlignment;
	}
}