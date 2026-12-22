using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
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
				return (Initial: initial, Reset: reset);
			});

			Assert.NotEqual(DependencyProperty.UnsetValue, values.Initial);
			Assert.Equal(DependencyProperty.UnsetValue, values.Reset);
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
					LineHeight = lineHeight
				};
				var reference = new LabelStub
				{
					Text = label.Text,
					Font = Font.SystemFontOfSize(newSize),
					LineHeight = lineHeight
				};
				var handler = CreateHandler(label);
				var referenceHandler = CreateHandler(reference);
				var constraint = new global::Windows.Foundation.Size(600, double.PositiveInfinity);
				handler.PlatformView.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
				referenceHandler.PlatformView.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
				handler.PlatformView.Measure(constraint);

				label.Font = Font.SystemFontOfSize(newSize);
				handler.UpdateValue(nameof(ILabel.Font));

				Assert.Equal(newSize, handler.PlatformView.FontSize);
				Assert.Equal(referenceHandler.PlatformView.LineHeight, handler.PlatformView.LineHeight);
				handler.PlatformView.Measure(constraint);
				referenceHandler.PlatformView.Measure(constraint);
				Assert.True(referenceHandler.PlatformView.DesiredSize.Height > 0);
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
		public async Task FontChangeUsesCustomLineHeightMapping()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var label = new LabelStub { Text = "Test", Font = Font.SystemFontOfSize(16), LineHeight = 1.1 };
				var mapper = new PropertyMapper<ILabel, LabelHandler>(LabelHandler.Mapper);
				mapper.AppendToMapping(nameof(ILabel.LineHeight), (handler, view) =>
					handler.PlatformView.LineHeight = handler.PlatformView.FontSize * view.LineHeight + 10);
				var handler = new LabelHandler(mapper);
				InitializeViewHandler(label, handler);

				label.Font = Font.SystemFontOfSize(32);
				handler.UpdateValue(nameof(ILabel.Font));

				Assert.Equal(32 * label.LineHeight + 10, handler.PlatformView.LineHeight, 4);
			});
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