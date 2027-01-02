using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	[CollectionDefinition(nameof(EntryHandlerTests), DisableParallelization = true)]
	public class EntryHandlerTestsCollection { }

	[Collection(nameof(EntryHandlerTests))]
	public partial class EntryHandlerTests
	{
		[Fact]
		public Task ThickInputBorderLeavesRoomForEntryText() => InvokeOnMainThreadAsync(() =>
		{
			const double thickness = 24;
			var entry = new EntryStub { Text = "Test", Width = double.NaN, Height = double.NaN };
			var handler = CreateHandler<EntryHandler>(entry);
			var nativeHeight = handler.GetDesiredSize(300, 300).Height;

			entry.StrokeThickness = thickness;
			handler.UpdateValue(nameof(IInputBorder.StrokeThickness));

			var desired = handler.GetDesiredSize(300, 300);
			handler.PlatformArrange(new Rect(0, 0, desired.Width, desired.Height));
			var native = handler.PlatformView;
			var editingRect = native.EditingRect(native.Bounds);
			Assert.True(desired.Height > nativeHeight);
			Assert.True(editingRect.Height >= native.Font.LineHeight - 1);

			entry.StrokeThickness = null;
			handler.UpdateValue(nameof(IInputBorder.StrokeThickness));
			Assert.Equal(nativeHeight, handler.GetDesiredSize(300, 300).Height);
		});

		[Fact]
		public Task ResizingEntryInvalidatesItsInputBorder() => InvokeOnMainThreadAsync(() =>
		{
			var entry = new EntryStub { StrokeThickness = 2 };
			var handler = CreateHandler<EntryHandler>(entry);
			var native = handler.PlatformView;
			handler.PlatformArrange(new Rect(0, 0, 100, 40));
			var layer = Assert.IsType<MauiCALayer>(native.Layer.Sublayers?.SingleOrDefault(
				layer => layer.Name == Platform.ViewExtensions.BackgroundLayerName));
			layer.DisplayIfNeeded();
			Assert.Equal(100, (double)layer.Bounds.Width);
			Assert.False(layer.NeedsDisplay);

			handler.PlatformArrange(new Rect(0, 0, 200, 40));

			Assert.Equal(200, (double)layer.Bounds.Width);
			Assert.True(layer.NeedsDisplay);
		});

		[Fact]
		public Task RoundedInputBackgroundPreservesImplicitGradientStops() => InvokeOnMainThreadAsync(() =>
		{
			var pixels = DrawRoundedInputGradient([new(0, Colors.Red), new(0, Colors.Blue)]);
			var first = GradientPixelIndex(5);
			var middle = GradientPixelIndex(25);
			var last = GradientPixelIndex(75);
			Assert.True(pixels[first] > pixels[first + 2]);
			Assert.InRange(pixels[middle], (byte)80, (byte)180);
			Assert.InRange(pixels[middle + 2], (byte)80, (byte)180);
			Assert.True(pixels[last + 2] > pixels[last]);
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task RoundedInputBorderSortsGradientStopsWithTheirColors(bool stroke) => InvokeOnMainThreadAsync(() =>
		{
			var pixels = DrawRoundedInputGradient([new(0, Colors.Red), new(1, Colors.Blue), new(0.5f, Colors.Lime)], stroke);
			var y = stroke ? 3 : GradientHeight / 2;
			Assert.True(pixels[GradientPixelIndex(5, y)] > 200);
			Assert.True(pixels[GradientPixelIndex(50, y) + 1] > 200);
			Assert.True(pixels[GradientPixelIndex(95, y) + 2] > 200);
		});

		const int GradientWidth = 100, GradientHeight = 40, GradientBytesPerPixel = 4;

		static int GradientPixelIndex(int x, int y = GradientHeight / 2) => (y * GradientWidth + x) * GradientBytesPerPixel;

		byte[] DrawRoundedInputGradient(PaintGradientStop[] stops, bool stroke = false)
		{
			var entry = new EntryStub { CornerRadius = 8 };
			var gradient = new LinearGradientPaint(stops, new Point(0, 0), new Point(1, 0));
			if (stroke)
			{
				entry.Stroke = gradient;
				entry.StrokeThickness = 6;
			}
			else
			{
				entry.Background = gradient;
			}

			var handler = CreateHandler<EntryHandler>(entry);
			handler.PlatformArrange(new Rect(0, 0, GradientWidth, GradientHeight));
			var layer = Assert.IsType<MauiCALayer>(handler.PlatformView.Layer.Sublayers?.SingleOrDefault(
				layer => layer.Name == Platform.ViewExtensions.BackgroundLayerName));
			var pixels = new byte[GradientWidth * GradientHeight * GradientBytesPerPixel];
			using var colorSpace = CGColorSpace.CreateDeviceRGB();
			using var bitmap = new CGBitmapContext(pixels, GradientWidth, GradientHeight, 8, GradientWidth * GradientBytesPerPixel,
				colorSpace, CGImageAlphaInfo.PremultipliedLast);
			layer.LayoutSublayers();
			layer.DrawInContext(bitmap);

			return pixels;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task PendingImageBackgroundDoesNotReplaceAnInputBorder(bool enableBorder) => InvokeOnMainThreadAsync(async () =>
		{
			var entry = new EntryStub();
			var provider = new PendingEntryImageService();
			var context = new MauiContext(MauiContext.Services);
			context.AddSpecific<IImageSourceServiceProvider>(provider);
			var handler = CreateHandler<EntryHandler>(entry, context);
			var native = handler.PlatformView;
			entry.Background = new ImageSourcePaint(new CustomImageSourceStub(Colors.Red));
			handler.UpdateValue(nameof(IView.Background));
			Assert.True(provider.LoadStarted);

			if (enableBorder)
			{
				entry.StrokeThickness = 2;
				handler.UpdateValue(nameof(IInputBorder.StrokeThickness));
			}

			var border = GetBackgroundLayer();
			if (enableBorder)
				Assert.IsType<MauiCALayer>(border);
			else
				Assert.Null(border);

			using var image = await new CustomImageCacheStub().Get(Colors.Red);
			using var result = new ImageSourceServiceResult(image);
			provider.Result.SetResult(result);

			if (enableBorder)
			{
				await AssertEventually(() => result.IsDisposed || !ReferenceEquals(border, GetBackgroundLayer()));
				Assert.Same(border, GetBackgroundLayer());
				Assert.True(result.IsDisposed);
			}
			else
				await AssertEventually(() => GetBackgroundLayer()?.Contents is not null);

			CoreAnimation.CALayer GetBackgroundLayer() =>
				native.Layer.Sublayers?.SingleOrDefault(layer => layer.Name == Platform.ViewExtensions.BackgroundLayerName);
		});

		sealed class PendingEntryImageService : IImageSourceServiceProvider, IImageSourceService
		{
			public TaskCompletionSource<IImageSourceServiceResult<UIImage>> Result { get; } =
				new(TaskCreationOptions.RunContinuationsAsynchronously);

			public bool LoadStarted { get; private set; }

			public IServiceProvider HostServiceProvider => this;

			public IImageSourceService GetImageSourceService(Type imageSource) => this;

			public object GetService(Type serviceType) => serviceType == typeof(IImageSourceService) ? this : null;

			public Task<IImageSourceServiceResult<UIImage>> GetImageAsync(IImageSource imageSource, float scale, CancellationToken cancellationToken)
			{
				LoadStarted = true;
				return Result.Task;
			}
		}

		[Fact(DisplayName = "Horizontal TextAlignment Initializes Correctly")]
		public async Task HorizontalTextAlignmentInitializesCorrectly()
		{
			var xplatHorizontalTextAlignment = TextAlignment.End;

			var entry = new EntryStub()
			{
				Text = "Test",
				HorizontalTextAlignment = xplatHorizontalTextAlignment
			};

			UITextAlignment expectedValue = UITextAlignment.Right;

			var values = await GetValueAsync(entry, (handler) =>
			{
				return new
				{
					ViewValue = entry.HorizontalTextAlignment,
					PlatformViewValue = GetNativeHorizontalTextAlignment(handler)
				};
			});

			Assert.Equal(xplatHorizontalTextAlignment, values.ViewValue);
			values.PlatformViewValue.AssertHasFlag(expectedValue);
		}

		[Fact(DisplayName = "ReturnType Initializes Correctly")]
		public async Task ReturnTypeInitializesCorrectly()
		{
			var xplatReturnType = ReturnType.Next;
			var entry = new EntryStub()
			{
				Text = "Test",
				ReturnType = xplatReturnType
			};

			UIReturnKeyType expectedValue = UIReturnKeyType.Next;

			var values = await GetValueAsync(entry, (handler) =>
			{
				return new
				{
					ViewValue = entry.ReturnType,
					PlatformViewValue = GetNativeReturnType(handler)
				};
			});

			Assert.Equal(xplatReturnType, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue);
		}

		[Fact(DisplayName = "CharacterSpacing Initializes Correctly")]
		public async Task CharacterSpacingInitializesCorrectly()
		{
			string originalText = "Some Test Text";
			var xplatCharacterSpacing = 4;

			var entry = new EntryStub()
			{
				CharacterSpacing = xplatCharacterSpacing,
				Text = originalText
			};

			var values = await GetValueAsync(entry, (handler) =>
			{
				return new
				{
					ViewValue = entry.CharacterSpacing,
					PlatformViewValue = GetNativeCharacterSpacing(handler)
				};
			});

			Assert.Equal(xplatCharacterSpacing, values.ViewValue);
			Assert.Equal(xplatCharacterSpacing, values.PlatformViewValue);
		}

		[Fact(DisplayName = "Clear button image resets when TextColor is null")]
		public async Task ClearButtonImageResetsWhenTextColorIsNull()
		{
			EntryStub entry = new EntryStub
			{
				Text = "MAUI",
				ClearButtonVisibility = ClearButtonVisibility.WhileEditing,
				TextColor = null
			};

			await AttachAndRun(entry, async (handler) =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded());
				Assert.True(handler.PlatformView.BecomeFirstResponder());
				await AssertEventually(() => handler.PlatformView.IsFirstResponder);

				var clearButton = GetNativeClearButton(handler);
				Assert.NotNull(clearButton);

				var defaultImage = clearButton.ImageForState(UIControlState.Normal);
				Assert.NotNull(defaultImage);
				Assert.Equal(UIImageRenderingMode.AlwaysOriginal, defaultImage.RenderingMode);

				entry.TextColor = Colors.Purple;
				handler.UpdateValue(nameof(IEntry.TextColor));

				var tintedImage = clearButton.ImageForState(UIControlState.Normal);
				Assert.NotNull(tintedImage);
				Assert.Equal(UIImageRenderingMode.Automatic, tintedImage.RenderingMode);

				entry.TextColor = null;
				handler.UpdateValue(nameof(IEntry.TextColor));

				// UIKit restores the original AlwaysOriginal system image when SetImage(null) is called
				// on this private clearButton — ImageForState(.Highlighted) must return non-null for re-tinting to work.
				var resetImage = clearButton.ImageForState(UIControlState.Normal);
				Assert.NotNull(resetImage);
				Assert.Equal(UIImageRenderingMode.AlwaysOriginal, resetImage.RenderingMode);

				entry.TextColor = Colors.Blue;
				handler.UpdateValue(nameof(IEntry.TextColor));

				// Verify re-tinting works after reset (null→color→null→color)
				// Confirms ImageForState(.Highlighted) returns the original after SetImage(null)
				var retintedImage = clearButton.ImageForState(UIControlState.Normal);
				Assert.NotNull(retintedImage);
				Assert.Equal(UIImageRenderingMode.Automatic, retintedImage.RenderingMode);
			});
		}

		[Fact(DisplayName = "Clear button tint matches TextColor at full opacity")]
		public async Task ClearButtonTintMatchesTextColorAtFullOpacity()
		{
			EntryStub entry = new EntryStub
			{
				Text = "MAUI",
				ClearButtonVisibility = ClearButtonVisibility.WhileEditing,
				TextColor = null
			};

			await AttachAndRun(entry, async (handler) =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded());
				Assert.True(handler.PlatformView.BecomeFirstResponder());
				await AssertEventually(() => handler.PlatformView.IsFirstResponder);

				var clearButton = GetNativeClearButton(handler);
				Assert.NotNull(clearButton);

				entry.TextColor = Colors.Blue;
				handler.UpdateValue(nameof(IEntry.TextColor));

				var tintedImage = clearButton.ImageForState(UIControlState.Normal);
				Assert.NotNull(tintedImage);

				Assert.Equal(UIImageRenderingMode.Automatic, tintedImage.RenderingMode);

				// the clear button was tinted from the system symbol image, which UIImage.Draw re-rasterizes
				// at reduced opacity (~20%), so the glyph never reached full opacity and looked dimmed.
				// The tinted glyph must contain fully opaque pixels so it matches TextColor.
				Assert.Equal(byte.MaxValue, GetMaxAlpha(tintedImage));
			});
		}

		[Fact]
		public async Task NextMovesToNextEntry()
		{
			var entry1 = new EntryStub
			{
				Text = "Entry 1",
				ReturnType = ReturnType.Next
			};

			var entry2 = new EntryStub
			{
				Text = "Entry 2",
				ReturnType = ReturnType.Next
			};

			await NextMovesHelper(() =>
			{
				KeyboardAutoManager.GoToNextResponderOrResign(entry1.ToPlatform(), customSuperView: entry1.ToPlatform().Superview);
				Assert.True(entry2.IsFocused);
			}, entry1, entry2);
		}

		[Fact]
		public async Task NextMovesPastNotEnabledEntry()
		{
			var entry1 = new EntryStub
			{
				Text = "Entry 1",
				ReturnType = ReturnType.Next
			};

			var entry2 = new EntryStub
			{
				Text = "Entry 2",
				ReturnType = ReturnType.Next,
				IsEnabled = false
			};

			var entry3 = new EntryStub
			{
				Text = "Entry 2",
				ReturnType = ReturnType.Next
			};

			await NextMovesHelper(() =>
			{
				KeyboardAutoManager.GoToNextResponderOrResign(entry1.ToPlatform(), customSuperView: entry1.ToPlatform().Superview);
				Assert.True(entry3.IsFocused);
			}, entry1, entry2, entry3);
		}

		[Fact]
		public async Task NextMovesToEditor()
		{
			var entry = new EntryStub
			{
				Text = "Entry",
				ReturnType = ReturnType.Next
			};

			var editor = new EditorStub
			{
				Text = "Editor"
			};

			await NextMovesHelper(() =>
			{
				KeyboardAutoManager.GoToNextResponderOrResign(entry.ToPlatform(), customSuperView: entry.ToPlatform().Superview);
				Assert.True(editor.IsFocused);
			}, entry, editor);
		}

		[Fact]
		public async Task NextMovesPastNotEnabledEditor()
		{
			var entry = new EntryStub
			{
				Text = "Entry",
				ReturnType = ReturnType.Next
			};

			var editor1 = new EditorStub
			{
				Text = "Editor1",
				IsEnabled = false
			};

			var editor2 = new EditorStub
			{
				Text = "Editor2"
			};

			await NextMovesHelper(() =>
			{
				KeyboardAutoManager.GoToNextResponderOrResign(entry.ToPlatform(), customSuperView: entry.ToPlatform().Superview);
				Assert.True(editor2.IsFocused);
			}, entry, editor1, editor2);
		}

		[Fact]
		public async Task NextMovesToSearchBar()
		{
			var entry = new EntryStub
			{
				Text = "Entry",
				ReturnType = ReturnType.Next
			};

			var searchBar = new SearchBarStub
			{
				Text = "Search Bar"
			};

			await NextMovesHelper(() =>
			{
				KeyboardAutoManager.GoToNextResponderOrResign(entry.ToPlatform(), customSuperView: entry.ToPlatform().Superview);
				var uISearchBar = searchBar.Handler.PlatformView as UISearchBar;
				Assert.True(uISearchBar.GetSearchTextField().IsFirstResponder);
			}, entry, searchBar);
		}

		[Fact]
		public async Task NextMovesRightToLeftEntry()
		{
			var hsl = new HorizontalStackLayoutStub
			{
				FlowDirection = FlowDirection.RightToLeft
			};

			var entry1 = new EntryStub
			{
				ReturnType = ReturnType.Next
			};

			var entry2 = new EntryStub
			{
				ReturnType = ReturnType.Next
			};

			hsl.Add(entry1);
			hsl.Add(entry2);

			await NextMovesHelper(() =>
			{
				KeyboardAutoManager.GoToNextResponderOrResign(entry1.ToPlatform(), customSuperView: hsl.ToPlatform().Superview);
				var entry1Rect = entry1.ToPlatform().ConvertRectToView(entry1.ToPlatform().Bounds, hsl.ToPlatform());
				var entry2Rect = entry2.ToPlatform().ConvertRectToView(entry2.ToPlatform().Bounds, hsl.ToPlatform());
				Assert.True(entry1Rect.Right > entry2Rect.Right);
				Assert.True(entry2.IsFocused);
			}, hsl);
		}

		[Fact]
		public async Task NextMovesRightToLeftMultilineEntry()
		{
			var hsl1 = new HorizontalStackLayoutStub
			{
				FlowDirection = FlowDirection.RightToLeft
			};

			var hsl2 = new HorizontalStackLayoutStub
			{
				FlowDirection = FlowDirection.RightToLeft
			};

			var entry1 = new EntryStub
			{
				ReturnType = ReturnType.Next,
				Width = 25
			};

			var entry2 = new EntryStub
			{
				ReturnType = ReturnType.Next,
				Width = 25
			};

			var entry3 = new EntryStub
			{
				ReturnType = ReturnType.Next,
				Width = 25
			};

			var entry4 = new EntryStub
			{
				ReturnType = ReturnType.Next,
				Width = 25
			};

			hsl1.Add(entry1);
			hsl1.Add(entry2);
			hsl2.Add(entry3);
			hsl2.Add(entry4);

			await NextMovesHelper(() =>
			{
				KeyboardAutoManager.GoToNextResponderOrResign(entry2.ToPlatform(), customSuperView: hsl1.ToPlatform().Superview);
				var entry2Rect = entry2.ToPlatform().ConvertRectToView(entry2.ToPlatform().Bounds, hsl1.ToPlatform());
				var entry3Rect = entry3.ToPlatform().ConvertRectToView(entry3.ToPlatform().Bounds, hsl2.ToPlatform());
				Assert.True(entry2Rect.Right < entry3Rect.Right);
				Assert.True(entry3.IsFocused);
			}, hsl1, hsl2);
		}

		[Fact]
		public async Task NextMovesLtrToRtlMultilineEntry()
		{
			var hsl1 = new HorizontalStackLayoutStub
			{
				FlowDirection = FlowDirection.LeftToRight
			};

			var hsl2 = new HorizontalStackLayoutStub
			{
				FlowDirection = FlowDirection.RightToLeft
			};

			var entry1 = new EntryStub
			{
				ReturnType = ReturnType.Next,
				Width = 25
			};

			var entry2 = new EntryStub
			{
				ReturnType = ReturnType.Next,
				Width = 25
			};

			var entry3 = new EntryStub
			{
				ReturnType = ReturnType.Next,
				Width = 25
			};

			var entry4 = new EntryStub
			{
				ReturnType = ReturnType.Next,
				Width = 25
			};

			hsl1.Add(entry1);
			hsl1.Add(entry2);
			hsl2.Add(entry3);
			hsl2.Add(entry4);

			await NextMovesHelper(() =>
			{
				KeyboardAutoManager.GoToNextResponderOrResign(entry2.ToPlatform(), customSuperView: hsl1.ToPlatform().Superview);
				var entry2Rect = entry2.ToPlatform().ConvertRectToView(entry2.ToPlatform().Bounds, hsl1.ToPlatform());
				var entry3Rect = entry3.ToPlatform().ConvertRectToView(entry3.ToPlatform().Bounds, hsl2.ToPlatform());
				Assert.True(entry2Rect.Right < entry3Rect.Right);
				Assert.True(entry3.IsFocused);
			}, hsl1, hsl2);
		}

		[Fact]
		public async Task NextMovesRtlToLtrMultilineEntry()
		{
			var hsl1 = new HorizontalStackLayoutStub
			{
				FlowDirection = FlowDirection.RightToLeft
			};

			var hsl2 = new HorizontalStackLayoutStub
			{
				FlowDirection = FlowDirection.LeftToRight
			};

			var entry1 = new EntryStub
			{
				ReturnType = ReturnType.Next
			};

			var entry2 = new EntryStub
			{
				ReturnType = ReturnType.Next
			};

			var entry3 = new EntryStub
			{
				ReturnType = ReturnType.Next
			};

			var entry4 = new EntryStub
			{
				ReturnType = ReturnType.Next
			};

			hsl1.Add(entry1);
			hsl1.Add(entry2);
			hsl2.Add(entry3);
			hsl2.Add(entry4);

			await NextMovesHelper(() =>
			{
				KeyboardAutoManager.GoToNextResponderOrResign(entry2.ToPlatform(), customSuperView: hsl1.ToPlatform().Superview);
				var entry2Rect = entry2.ToPlatform().ConvertRectToView(entry2.ToPlatform().Bounds, hsl1.ToPlatform());
				var entry3Rect = entry3.ToPlatform().ConvertRectToView(entry3.ToPlatform().Bounds, hsl2.ToPlatform());
				Assert.True(entry2Rect.Right > entry3Rect.Right);
				Assert.True(entry3.IsFocused);
			}, hsl1, hsl2);
		}

		[Fact]
		public async Task NextMovesBackToTop()
		{
			var entry1 = new EntryStub
			{
				ReturnType = ReturnType.Next
			};

			var entry2 = new EntryStub
			{
				ReturnType = ReturnType.Next
			};

			await NextMovesHelper(() =>
			{
				KeyboardAutoManager.GoToNextResponderOrResign(entry2.ToPlatform(), customSuperView: entry1.ToPlatform().Superview);
				Assert.True(entry1.IsFocused);
			}, entry1, entry2);
		}

		[Fact]
		public async Task NextMovesBackToTopIgnoringNotEnabled()
		{
			var entry1 = new EntryStub
			{
				ReturnType = ReturnType.Next,
				IsEnabled = false
			};

			var editor = new EntryStub
			{
				ReturnType = ReturnType.Next,
				IsEnabled = false
			};

			var entry2 = new EntryStub
			{
				ReturnType = ReturnType.Next
			};

			var entry3 = new EntryStub
			{
				ReturnType = ReturnType.Next
			};

			await NextMovesHelper(() =>
			{
				KeyboardAutoManager.GoToNextResponderOrResign(entry3.ToPlatform(), customSuperView: entry1.ToPlatform().Superview);
				Assert.True(entry2.IsFocused);
			}, entry1, editor, entry2, entry3);
		}

		[Fact]
		public async Task NextMovesSkipsHiddenSibling()
		{
			var entry1 = new EntryStub
			{
				ReturnType = ReturnType.Next,
			};

			var entry2 = new EntryStub
			{
				Visibility = Visibility.Hidden,
				ReturnType = ReturnType.Next,
			};

			var entry3 = new EntryStub
			{
				ReturnType = ReturnType.Next
			};

			await NextMovesHelper(() =>
			{
				KeyboardAutoManager.GoToNextResponderOrResign(entry1.ToPlatform(), customSuperView: entry1.ToPlatform().Superview);
				Assert.True(entry3.IsFocused);
			}, entry1, entry2, entry3);
		}

		[Fact]
		public async Task NextMovesSkipsHiddenParent()
		{
			var entry1 = new EntryStub
			{
				ReturnType = ReturnType.Next,
			};

			var entry2 = new EntryStub
			{
				ReturnType = ReturnType.Next,
			};

			var entry3 = new EntryStub
			{
				ReturnType = ReturnType.Next
			};

			var vsl1 = new VerticalStackLayoutStub();
			vsl1.Add(entry1);
			var vsl2 = new VerticalStackLayoutStub { Visibility = Visibility.Hidden };
			vsl2.Add(entry2);
			var vsl3 = new VerticalStackLayoutStub();
			vsl3.Add(entry3);

			await NextMovesHelper(() =>
			{
				KeyboardAutoManager.GoToNextResponderOrResign(entry1.ToPlatform(), customSuperView: vsl1.ToPlatform().Superview);
				Assert.True(entry3.IsFocused);
			}, vsl1, vsl2, vsl3);
		}

		[Fact]
		public async Task NextMovesSkipsHiddenAncestor()
		{
			var entry1 = new EntryStub
			{
				ReturnType = ReturnType.Next,
			};

			var entry2 = new EntryStub
			{
				ReturnType = ReturnType.Next,
			};

			var entry3 = new EntryStub
			{
				ReturnType = ReturnType.Next
			};

			var vsl1 = new VerticalStackLayoutStub();
			vsl1.Add(entry1);
			var vsl2 = new VerticalStackLayoutStub { Visibility = Visibility.Hidden };
			var vsl2_1 = new VerticalStackLayoutStub();
			var vsl2_2 = new VerticalStackLayoutStub();
			vsl2.Add(vsl2_1);
			vsl2_1.Add(vsl2_2);
			vsl2_2.Add(entry2);
			var vsl3 = new VerticalStackLayoutStub();
			vsl3.Add(entry3);

			await NextMovesHelper(() =>
			{
				KeyboardAutoManager.GoToNextResponderOrResign(entry1.ToPlatform(), customSuperView: vsl1.ToPlatform().Superview);
				Assert.True(entry3.IsFocused);
			}, vsl1, vsl2, vsl3);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NextTraversalRespectsReadOnlyEntryGesturesOptIn(bool gesturesEnabled)
		{
			var entry1 = new EntryStub
			{
				ReturnType = ReturnType.Next,
			};

			var readOnlyEntry = new EntryStub
			{
				IsReadOnly = true,
				PropertyMapperOverrides = CreateInteractiveReadOnlyMapper()
			};

			var editor1 = new EditorStub
			{
				IsReadOnly = true
			};

			var editor2 = new EditorStub();

			var vsl = new VerticalStackLayoutStub
			{
				entry1,
				readOnlyEntry,
				editor1,
				editor2
			};

			await NextMovesHelper(gesturesEnabled, () =>
			{
				Assert.True(readOnlyEntry.ToPlatform().UserInteractionEnabled);
				Assert.Equal(!gesturesEnabled, readOnlyEntry.ToPlatform().CanBecomeFirstResponder);
				Assert.True(entry1.ToPlatform().BecomeFirstResponder());
				KeyboardAutoManager.GoToNextResponderOrResign(entry1.ToPlatform(), customSuperView: vsl.ToPlatform().Superview);
				Assert.Equal(!gesturesEnabled, readOnlyEntry.IsFocused);
				Assert.False(editor1.IsFocused);
				Assert.Equal(gesturesEnabled, editor2.IsFocused);
			}, vsl);
		}

		static PropertyMapper<IEntry, IEntryHandler> CreateInteractiveReadOnlyMapper()
		{
			var mapper = new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper);
			mapper.AppendToMapping(
				nameof(IEntry.IsReadOnly),
				static (handler, entry) =>
				{
					if (entry.IsReadOnly)
						handler.PlatformView.UserInteractionEnabled = true;
				});
			return mapper;
		}

		Task NextMovesHelper(Action action = null, params StubBase[] views) =>
			NextMovesHelper(null, action, views);

		async Task NextMovesHelper(bool? gesturesEnabled, Action action, params StubBase[] views)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handler =>
				{
					handler.AddHandler<VerticalStackLayoutStub, LayoutHandler>();
					handler.AddHandler<HorizontalStackLayoutStub, LayoutHandler>();
					handler.AddHandler<EntryStub, EntryHandler>();
					handler.AddHandler<EditorStub, EditorHandler>();
					handler.AddHandler<SearchBarStub, SearchBarHandler>();
				});
			});

			var layout = new VerticalStackLayoutStub();

			foreach (var view in views)
			{
				layout.Add(view);
			}

			layout.Width = 300;
			layout.Height = 150;

			await InvokeOnMainThreadAsync(async () =>
			{
				var contentViewHandler = gesturesEnabled is bool enabled
					? WithReadOnlyEntryGestures(enabled, () => CreateHandler<LayoutHandler>(layout))
					: CreateHandler<LayoutHandler>(layout);
				await contentViewHandler.PlatformView.AttachAndRun(() =>
				{
					action?.Invoke();
				});
			});
		}

		[Fact]
		public async Task ScrollEntry()
		{
			var entry1 = new EntryStub
			{
				Height = 600
			};

			var entry2 = new EntryStub
			{
				Height = 200
			};

			await ScrollHelper(async () => await ScrollToText(entry2), entry1, entry2);
		}

		[Fact]
		public async Task ScrollEditor()
		{
			var entry = new EntryStub
			{
				Height = 600
			};

			var editor = new EditorStub
			{
				Height = 200
			};

			await ScrollHelper(async () => await ScrollToText(editor), entry, editor);
		}

		[Fact]
		public async Task ScrollNextEntry()
		{
			var entry1 = new EntryStub
			{
				Height = 600,
				ReturnType = ReturnType.Next
			};

			var entry2 = new EntryStub
			{
				Height = 200
			};

			await ScrollHelper(async () => await ScrollToNext(entry1, entry2), entry1, entry2);
		}

		[Fact]
		public async Task ScrollNextEditor()
		{
			var entry = new EntryStub
			{
				Height = 600,
				ReturnType = ReturnType.Next
			};

			var editor = new EditorStub
			{
				Height = 200
			};

			await ScrollHelper(async () => await ScrollToNext(entry, editor), entry, editor);
		}

		[Fact]
		public async Task EditorWithCursorBelowItsVisibleTextDoesNotMovePageDown()
		{
			const int keyboardClearance = 20;
			const double positionTolerance = 1;
			var editor = new EditorStub
			{
				Text = "First\nSecond\nThird\nFourth\nFifth\nSixth"
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				using var scrollView = new UIScrollView(new CGRect(0, 0, 280, 280))
				{
					ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Never,
					ContentSize = new CGSize(280, 560)
				};
				var handler = CreateHandler<EditorHandler>(editor);
				var textView = handler.PlatformView;
				textView.Frame = new CGRect(0, 20, 280, 60);
				scrollView.AddSubview(textView);

				await scrollView.AttachAndRun(async () =>
				{
					textView.SelectedRange = new NSRange(0, 0);
					Assert.True(textView.BecomeFirstResponder());

					try
					{
						// Some simulators run with the software keyboard disabled.
						if (!await Wait(() => KeyboardAutoManagerScroll.IsKeyboardShowing, 1000))
							return;

						await Task.Delay(500);

						textView.SelectedRange = new NSRange(editor.Text.Length, 0);
						textView.ContentOffset = CGPoint.Empty;
						var cursorRect = Assert.IsType<CGRect>(KeyboardAutoManagerScroll.FindCursorPosition());
						var editorRect = textView.ConvertRectToView(textView.Bounds, null);
						var scrollRect = scrollView.ConvertRectToView(scrollView.Bounds, null);
						var bottomBoundary = Math.Min(scrollRect.Bottom, KeyboardAutoManagerScroll.FindKeyboardHeight()) - keyboardClearance;
						Assert.True(editorRect.Bottom - bottomBoundary < -positionTolerance, "The unclamped move must be detectably negative.");
						Assert.True(cursorRect.Y >= editorRect.Bottom, "The caret must be below the editor viewport.");

						// Keep the later scroll-view adjustment from replacing the negative move.
						Assert.True(cursorRect.Bottom <= bottomBoundary, "The caret must remain above the outer scroll boundary.");

						UIView.PerformWithoutAnimation(KeyboardAutoManagerScroll.AdjustPosition);

						var editorRectAfterAdjust = textView.ConvertRectToView(textView.Bounds, null);
						Assert.InRange(Math.Abs((double)(editorRectAfterAdjust.Y - editorRect.Y)), 0, positionTolerance);
					}
					finally
					{
						textView.ResignFirstResponder();
						await textView.WaitForKeyboardToHide();
					}
				});
			});
		}

		[Fact]
		public async Task CursorPositionPreservedDuringInsertTextWithTextTransformUppercase()
		{
			var entry = new EntryStub();

			await AttachAndRun(entry, (handler) =>
			{
				var textField = GetNativeEntry(handler);

				textField.BecomeFirstResponder();

				foreach (var c in "hello")
				{
					textField.InsertText(c.ToString());
				}

				UpdateCursorStartPosition(handler, 2);
				Assert.Equal(2, GetCursorStartPosition(handler));

				textField.InsertText("x");
				Assert.Equal(3, GetCursorStartPosition(handler));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReadOnlyEntryWithoutGesturesPassesThroughTouches(bool inputTransparent)
		{
			var entry = new EntryStub
			{
				IsReadOnly = true,
				InputTransparent = inputTransparent
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = WithReadOnlyEntryGestures(true, () => CreateHandler<EntryHandler>(entry));
				await handler.PlatformView.AttachAndRun(() =>
				{
					Assert.False(handler.PlatformView.UserInteractionEnabled);
					handler.PlatformView.ShouldBeginEditing += _ => true;
					Assert.False(handler.PlatformView.BecomeFirstResponder());

					if (inputTransparent)
						return;

					entry.IsReadOnly = false;
					handler.UpdateValue(nameof(IEntry.IsReadOnly));
					Assert.True(handler.PlatformView.BecomeFirstResponder());

					entry.IsReadOnly = true;
					handler.UpdateValue(nameof(IEntry.IsReadOnly));
					Assert.False(handler.PlatformView.IsFirstResponder);
					Assert.False(handler.PlatformView.UserInteractionEnabled);
					Assert.False(handler.PlatformView.BecomeFirstResponder());
				});
			});
		}

		[Fact]
		public async Task StandaloneReadOnlyTextFieldDoesNotBeginEditing()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				using var textField = WithReadOnlyEntryGestures(true, () => new MauiTextField());
				textField.UpdateIsReadOnly(new EntryStub { IsReadOnly = true });

				Assert.False(textField.UserInteractionEnabled);
				Assert.False(textField.CanBecomeFirstResponder);
			});
		}

		static T WithReadOnlyEntryGestures<T>(bool enabled, Func<T> create)
		{
			bool wasConfigured = AppContext.TryGetSwitch(
				MauiTextField.ReadOnlyEntryGesturesSwitch,
				out bool previousValue);

			AppContext.SetSwitch(MauiTextField.ReadOnlyEntryGesturesSwitch, enabled);
			try
			{
				return create();
			}
			finally
			{
				AppContext.SetSwitch(
					MauiTextField.ReadOnlyEntryGesturesSwitch,
					wasConfigured && previousValue);
			}
		}

		async Task ScrollHelper(Func<Task> func, params StubBase[] views)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handler =>
				{
					handler.AddHandler<VerticalStackLayoutStub, LayoutHandler>();
					handler.AddHandler<EntryStub, EntryHandler>();
					handler.AddHandler<EditorStub, EditorHandler>();
				});
			});

			var layout = new VerticalStackLayoutStub();

			foreach (var view in views)
			{
				layout.Add(view);
			}

			layout.Width = 300;
			layout.Height = 800;

			await InvokeOnMainThreadAsync(async () =>
			{
				var contentViewHandler = CreateHandler<LayoutHandler>(layout);
				var contentPlatformView = contentViewHandler.PlatformView;

				await contentPlatformView.AttachAndRun(async () => await func.Invoke());
			});
		}

		async Task ScrollToText(StubBase selectedStub)
		{
			var uiTextField = selectedStub.ToPlatform();
			Assert.True(uiTextField.BecomeFirstResponder());

			var isKeyboardShowing = await Wait(() => KeyboardAutoManagerScroll.IsKeyboardShowing, 1000);

			// on an iOS simulator that has softKeyboard toggled off, we will not see the keyboard
			if (isKeyboardShowing)
			{
				try
				{
					await AssertEventually(() =>
					{
						var cursorRect = KeyboardAutoManagerScroll.FindCursorPosition();
						Assert.True(cursorRect.HasValue, "CursorRect should not be null");
						return cursorRect.Value.Y < KeyboardAutoManagerScroll.FindKeyboardHeight();
					}, message: "cursor position");
				}
				finally
				{
					uiTextField.ResignFirstResponder();
					await uiTextField.WaitForKeyboardToHide();
				}
			}
		}

		async Task ScrollToNext(StubBase originalStub, StubBase nextStub)
		{
			var originalUIText = originalStub.ToPlatform();
			var nextUIText = nextStub.ToPlatform();

			KeyboardAutoManager.GoToNextResponderOrResign(originalUIText, customSuperView: originalUIText.Superview);

			Assert.True(nextUIText.BecomeFirstResponder());

			var isKeyboardShowing = await Wait(() => KeyboardAutoManagerScroll.IsKeyboardShowing, 1000);

			// on an iOS simulator that has softKeyboard toggled off, we will not see the keyboard
			if (isKeyboardShowing)
			{
				try
				{
					await AssertEventually(() =>
					{
						var cursorRect = KeyboardAutoManagerScroll.FindCursorPosition();
						Assert.True(cursorRect.HasValue, "CursorRect should not be null");
						return cursorRect.Value.Y < KeyboardAutoManagerScroll.FindKeyboardHeight();
					}, message: "cursor position");
				}
				finally
				{
					nextUIText.ResignFirstResponder();
					await nextUIText.WaitForKeyboardToHide();
				}
			}
		}

		double GetNativeCharacterSpacing(EntryHandler entryHandler)
		{
			var entry = GetNativeEntry(entryHandler);
			return entry.AttributedText.GetCharacterSpacing();
		}

		static UITextField GetNativeEntry(EntryHandler entryHandler) =>
			(UITextField)entryHandler.PlatformView;

		static string GetNativeText(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).Text;

		internal static void SetNativeText(EntryHandler entryHandler, string text) =>
			GetNativeEntry(entryHandler).Text = text;

		internal static int GetCursorStartPosition(EntryHandler entryHandler)
		{
			var control = GetNativeEntry(entryHandler);
			return (int)control.GetOffsetFromPosition(control.BeginningOfDocument, control.SelectedTextRange.Start);
		}

		internal static void UpdateCursorStartPosition(EntryHandler entryHandler, int position)
		{
			var control = GetNativeEntry(entryHandler);
			var endPosition = control.GetPosition(control.BeginningOfDocument, position);
			control.SelectedTextRange = control.GetTextRange(endPosition, endPosition);
		}

		Color GetNativeTextColor(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).TextColor.ToColor();

		bool GetNativeIsPassword(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).SecureTextEntry;

		string GetNativePlaceholder(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).Placeholder;

		bool GetNativeIsTextPredictionEnabled(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).AutocorrectionType == UITextAutocorrectionType.Yes;

		bool GetNativeIsSpellCheckEnabled(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).SpellCheckingType == UITextSpellCheckingType.Yes;

		bool GetNativeIsReadOnly(EntryHandler entryHandler) =>
			entryHandler.PlatformView.IsReadOnly;

		bool GetNativeIsNumericKeyboard(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).KeyboardType == UIKeyboardType.DecimalPad;

		bool GetNativeIsEmailKeyboard(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).KeyboardType == UIKeyboardType.EmailAddress;

		bool GetNativeIsTelephoneKeyboard(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).KeyboardType == UIKeyboardType.PhonePad;

		bool GetNativeIsUrlKeyboard(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).KeyboardType == UIKeyboardType.Url;

		bool GetNativeIsTextKeyboard(EntryHandler entryHandler)
		{
			var nativeEntry = GetNativeEntry(entryHandler);

			return nativeEntry.AutocapitalizationType == UITextAutocapitalizationType.Sentences &&
				nativeEntry.AutocorrectionType == UITextAutocorrectionType.Yes &&
				nativeEntry.SpellCheckingType == UITextSpellCheckingType.Yes;
		}

		bool GetNativeIsChatKeyboard(EntryHandler entryHandler)
		{
			var nativeEntry = GetNativeEntry(entryHandler);

			return nativeEntry.AutocapitalizationType == UITextAutocapitalizationType.Sentences &&
				nativeEntry.AutocorrectionType == UITextAutocorrectionType.Yes &&
				nativeEntry.SpellCheckingType == UITextSpellCheckingType.Yes;
		}

		bool GetNativeClearButtonVisibility(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).ClearButtonMode == UITextFieldViewMode.WhileEditing;

		static UIButton GetNativeClearButton(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).ValueForKey(new NSString("clearButton")) as UIButton;

		static byte GetMaxAlpha(UIImage image)
		{
			const int bitsPerComponent = 8;
			const int bytesPerPixel = 4; // R, G, B, A (CGImageAlphaInfo.PremultipliedLast)
			const int alphaByteOffset = 3; // A is the 4th byte within each RGBA pixel

			var cgImage = image.CGImage;
			Assert.NotNull(cgImage);

			var width = (int)cgImage.Width;
			var height = (int)cgImage.Height;
			var bytesPerRow = width * bytesPerPixel;
			var pixels = new byte[height * bytesPerRow];

			using var colorSpace = CGColorSpace.CreateDeviceRGB();
			using (var context = new CGBitmapContext(pixels, width, height, bitsPerComponent, bytesPerRow, colorSpace, CGImageAlphaInfo.PremultipliedLast))
			{
				context.DrawImage(new CGRect(0, 0, width, height), cgImage);
			}

			byte maxAlpha = 0;
			for (int i = alphaByteOffset; i < pixels.Length; i += bytesPerPixel)
			{
				if (pixels[i] == byte.MaxValue)
				{
					return byte.MaxValue;
				}

				if (pixels[i] > maxAlpha)
				{
					maxAlpha = pixels[i];
				}
			}

			return maxAlpha;
		}

		UITextAlignment GetNativeHorizontalTextAlignment(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).TextAlignment;

		UIControlContentVerticalAlignment GetNativeVerticalTextAlignment(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).VerticalAlignment;

		UIControlContentVerticalAlignment GetNativeVerticalTextAlignment(TextAlignment textAlignment) =>
			textAlignment.ToPlatformVertical();

		UIReturnKeyType GetNativeReturnType(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).ReturnKeyType;

		int GetNativeCursorPosition(EntryHandler entryHandler)
		{
			var textField = GetNativeEntry(entryHandler);

			if (textField != null && textField.SelectedTextRange != null)
				return (int)textField.GetOffsetFromPosition(textField.BeginningOfDocument, textField.SelectedTextRange.Start);

			return -1;
		}

		int GetNativeSelectionLength(EntryHandler entryHandler)
		{
			var textField = GetNativeEntry(entryHandler);

			if (textField != null && textField.SelectedTextRange != null)
				return (int)textField.GetOffsetFromPosition(textField.SelectedTextRange.Start, textField.SelectedTextRange.End);

			return -1;
		}
	}
}