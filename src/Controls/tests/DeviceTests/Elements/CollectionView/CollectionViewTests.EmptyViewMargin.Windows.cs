using System;
using System.Collections.ObjectModel;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Hosting;
using Microsoft.UI.Xaml;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using WCanvas = Microsoft.UI.Xaml.Controls.Canvas;
using WContentControl = Microsoft.UI.Xaml.Controls.ContentControl;
using WThickness = Microsoft.UI.Xaml.Thickness;
using WListViewBase = Microsoft.UI.Xaml.Controls.ListViewBase;
using WRect = global::Windows.Foundation.Rect;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CollectionViewTests
	{
		[Theory]
		[InlineData(false, false)]
		[InlineData(true, true)]
		public async Task EmptyViewCustomTemplateRetainsBoundMarginAndHeaderSpacing(bool grid, bool horizontal)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, BoundMarginCollectionViewHandler>();
			}));
			var empty = new Controls.Grid { BackgroundColor = Microsoft.Maui.Graphics.Colors.Red };
			var collection = MarginTestCollection(grid, horizontal, empty);
			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				var list = handler.PlatformView;
				await AssertEventually(() => FindMarginTestHost(list) is { IsLoaded: true });
				var host = FindMarginTestHost(list);
				var binding = host.GetBindingExpression(FrameworkElement.MarginProperty);
				Assert.NotNull(binding);

				async Task Check(double margin, double headerExtent, string phase)
				{
					await AssertEventually(() =>
					{
						if (empty.Handler?.PlatformView is not FrameworkElement native || native.ActualWidth <= 0 || native.ActualHeight <= 0)
							return false;
						var bounds = MarginTestBounds(native, list);
						var expected = margin + headerExtent;
						return host.Margin == new WThickness(margin)
							&& Math.Abs((horizontal ? bounds.X : bounds.Y) - expected) <= 1;
					}, timeout: 2500, message: $"Custom template margin/spacing failed: {phase}");
					Assert.Same(binding, host.GetBindingExpression(FrameworkElement.MarginProperty));
				}

				await Check(12, 0, "initial");
				collection.Header = new Label { HeightRequest = 50, WidthRequest = 50 };
				await Check(12, 50, "header added");
				list.Tag = new WThickness(24);
				await Check(24, 50, "bound margin changed with header");
				collection.Header = null;
				await Check(24, 0, "header removed");
				list.Tag = new WThickness(36);
				await Check(36, 0, "bound margin changed without header");
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, true)]
		[InlineData(true, false, true)]
		[InlineData(true, true, false)]
		public async Task EmptyViewLayoutTracksHeaderFooterAndSourceChanges(bool grid, bool horizontal, bool templates)
		{
			SetupBuilder();
			var empty = new Controls.Grid { BackgroundColor = Microsoft.Maui.Graphics.Colors.Red };
			var header = new Label { WidthRequest = 50, HeightRequest = 50 };
			var footer = new Label { WidthRequest = 40, HeightRequest = 40 };
			var collection = MarginTestCollection(grid, horizontal, empty);
			if (templates)
			{
				collection.HeaderTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(VisualElement.WidthRequestProperty, "Size.WidthRequest");
					label.SetBinding(VisualElement.HeightRequestProperty, "Size.HeightRequest");
					return label;
				});
				collection.FooterTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(VisualElement.WidthRequestProperty, "Size.WidthRequest");
					label.SetBinding(VisualElement.HeightRequestProperty, "Size.HeightRequest");
					return label;
				});
				collection.Header = new { Size = header };
				collection.Footer = new { Size = footer };
			}
			else
			{
				collection.Header = header;
				collection.Footer = footer;
			}

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				var list = handler.PlatformView;
				async Task Check(double leading, double trailing, string phase)
				{
					await AssertEventually(() =>
					{
						if (empty.Handler?.PlatformView is not FrameworkElement native || native.ActualWidth <= 0 || native.ActualHeight <= 0)
							return false;
						var bounds = MarginTestBounds(native, list);
						double actualLeading = horizontal ? bounds.X : bounds.Y;
						double actualTrailing = horizontal ? list.ActualWidth - bounds.Right : list.ActualHeight - bounds.Bottom;
						return Math.Abs(leading - actualLeading) <= 1 && Math.Abs(trailing - actualTrailing) <= 1;
					}, timeout: 2500, message: $"Stale EmptyView layout: {phase}, grid={grid}, horizontal={horizontal}, templates={templates}");
				}

				await Check(50, 40, "initial");
				if (horizontal)
					header.WidthRequest = 100;
				else
					header.HeightRequest = 100;
				await Check(100, 40, "header grown");
				for (int i = 0; i < 2; i++)
				{
					collection.ItemsSource = new[] { "Item" };
					await AssertEventually(() => FindMarginTestHost(list).Visibility == Microsoft.UI.Xaml.Visibility.Collapsed);
					collection.ItemsSource = null;
					await Check(100, 40, "null source restored with header and footer");
				}
				collection.Header = null;
				collection.HeaderTemplate = null;
				await Check(0, 40, "header removed with footer retained");
				collection.Footer = null;
				collection.FooterTemplate = null;
				await Check(0, 0, "both removed");

				collection.Footer = new Label { WidthRequest = 40, HeightRequest = 40 };
				await Check(0, 40, "footer added");
				collection.Footer = null;
				await Check(0, 0, "footer removed");

				var items = new ObservableCollection<string>();
				collection.ItemsSource = items;
				await Check(0, 0, "empty source");
				items.Add("item");
				await AssertEventually(() => FindMarginTestHost(list).Visibility == Microsoft.UI.Xaml.Visibility.Collapsed);
				items.Clear();
				await Check(0, 0, "items cleared");
				collection.ItemsSource = null;
				await Check(0, 0, "null source restored");
			});
		}

		[Theory]
		[InlineData(false, false, 300, 0)]
		[InlineData(false, false, 160, 0)]
		[InlineData(true, true, 155, 0)]
		[InlineData(false, false, 50, 300)]
		[InlineData(false, false, 100, 100)]
		public async Task EmptyViewRemainsVisibleWhenHeaderAndFooterExceedAvailableSpace(
			bool grid, bool horizontal, double headerExtent, double footerExtent)
		{
			SetupBuilder();
			const double roomyExtent = 480;
			const double viewportExtent = 160;
			var empty = new Label
			{
				Text = "No items found",
				Padding = 6,
				BackgroundColor = Microsoft.Maui.Graphics.Colors.Red,
			};
			bool requiresHorizontalFallback = horizontal && viewportExtent - headerExtent - footerExtent <= empty.Padding.HorizontalThickness;
			var collection = MarginTestCollection(grid, horizontal, empty);
			void SetViewport(double extent)
			{
				if (horizontal)
					collection.WidthRequest = extent;
				else
					collection.HeightRequest = extent;
			}

			SetViewport(viewportExtent);
			static View CreateDecoration(bool horizontal, double extent) => new Controls.Grid
			{
				WidthRequest = horizontal ? extent : -1,
				HeightRequest = horizontal ? -1 : extent,
				BackgroundColor = Microsoft.Maui.Graphics.Colors.Blue,
			};

			collection.Header = CreateDecoration(horizontal, headerExtent);
			if (footerExtent > 0)
				collection.Footer = CreateDecoration(horizontal, footerExtent);

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				var list = handler.PlatformView;
				WRect bounds = default;
				double Start() => horizontal ? bounds.X : bounds.Y;
				double Extent() => horizontal ? bounds.Width : bounds.Height;
				double Viewport() => horizontal ? list.ActualWidth : list.ActualHeight;
				bool ReadBounds()
				{
					if (empty.Handler?.PlatformView is not FrameworkElement { IsLoaded: true } native)
						return false;

					bounds = MarginTestBounds(native, list);
					return true;
				}

				async Task CheckShortViewport(double? expectedExtent = null)
				{
					bool fits = await Wait(() =>
					{
						if (!ReadBounds() || Math.Abs(Viewport() - viewportExtent) > 1)
							return false;

						var content = (FrameworkElement)(empty.Handler.ContainerView ?? empty.Handler.PlatformView);
						var slot = Microsoft.UI.Xaml.Controls.Primitives.LayoutInformation.GetLayoutSlot(content);
						double available = horizontal ? slot.Width : slot.Height;
						double end = Start() + Extent();
						return Start() >= 0 && Extent() > 0 && end <= Viewport() + 1
							&& available >= Extent() - 1
							&& (!requiresHorizontalFallback || Start() < headerExtent - 1 || end > Viewport() - footerExtent + 1)
							&& (expectedExtent is null || Math.Abs(Extent() - expectedExtent.Value) <= 1);
					}, timeout: 2500);
					Assert.True(fits, $"Expected EmptyView to fit with extent {expectedExtent}; bounds: {bounds}, viewport: {Viewport()}.");

					var bitmap = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
					await bitmap.RenderAsync(list);
					var pixels = (await bitmap.GetPixelsAsync()).ToArray();
					// Sample inside the label's padding to check it isn't painted over by a decoration.
					int x = (int)((bounds.X + 3) * bitmap.PixelWidth / list.ActualWidth);
					int y = (int)((bounds.Y + 3) * bitmap.PixelHeight / list.ActualHeight);
					int offset = (y * bitmap.PixelWidth + x) * 4;
					var color = global::Windows.UI.Color.FromArgb(pixels[offset + 3], pixels[offset + 2], pixels[offset + 1], pixels[offset]);
					Assert.Equal(global::Microsoft.UI.Colors.Red, color);
				}

				await CheckShortViewport();
				double initialExtent = Extent();
				SetViewport(roomyExtent);
				await AssertEventually(() => ReadBounds() && Math.Abs(Viewport() - roomyExtent) <= 1
					&& Math.Abs(Start() - headerExtent) <= 1 && Extent() > 0);
				double emptyExtent = Extent();
				Assert.InRange(initialExtent, emptyExtent - 1, emptyExtent + 1);

				SetViewport(viewportExtent);
				await CheckShortViewport(emptyExtent);
			});
		}

		[Theory]
		[InlineData(160, 160, 40, 0)]
		[InlineData(200, 140, 90, 0)]
		[InlineData(200, 140, 90, 120)]
		public async Task OversizedEmptyViewDoesNotPaintOverHeader(double viewportHeight, double emptyHeight, double headerHeight, double footerHeight)
		{
			SetupBuilder();
			var empty = new Controls.Grid
			{
				HeightRequest = emptyHeight,
				BackgroundColor = Microsoft.Maui.Graphics.Colors.Red,
				Children = { new Label { Text = "No items", VerticalOptions = LayoutOptions.End } },
			};
			var header = new Controls.Grid
			{
				HeightRequest = headerHeight,
				BackgroundColor = Microsoft.Maui.Graphics.Colors.Blue,
			};
			var collection = MarginTestCollection(false, false, empty);
			collection.HeightRequest = viewportHeight;
			collection.Header = header;
			if (footerHeight > 0)
			{
				collection.Footer = new Controls.Grid { HeightRequest = footerHeight };
			}

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				var list = handler.PlatformView;
				await AssertEventually(() => empty.Handler?.PlatformView is FrameworkElement native
					&& native.ActualHeight >= emptyHeight - 1
					&& header.Handler?.PlatformView is FrameworkElement headerNative
					&& headerNative.ActualHeight >= headerHeight - 1
					&& Math.Abs(MarginTestBounds(native, list).Top - (viewportHeight - emptyHeight)) <= 1);

				var bitmap = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
				await bitmap.RenderAsync(list);
				var pixels = (await bitmap.GetPixelsAsync()).ToArray();

				global::Windows.UI.Color ReadColor(double y)
				{
					int row = (int)(y * bitmap.PixelHeight / list.ActualHeight);
					int offset = (row * bitmap.PixelWidth + bitmap.PixelWidth / 2) * 4;
					return global::Windows.UI.Color.FromArgb(pixels[offset + 3], pixels[offset + 2], pixels[offset + 1], pixels[offset]);
				}

				Assert.Equal(global::Microsoft.UI.Colors.Blue, ReadColor(headerHeight - 10));
				Assert.Equal(global::Microsoft.UI.Colors.Red, ReadColor(headerHeight + 20));
			});
		}

		[Theory]
		[InlineData(140, 60, false)]
		[InlineData(200, 0, false)]
		[InlineData(140, 60, true)]
		public async Task EmptyViewButtonPaintsAboveHeaderWhenTheGapCannotShowIt(double emptyHeight, double buttonTop, bool changeAppearance)
		{
			SetupBuilder();
			const double viewportHeight = 200;
			var retry = new Button
			{
				Text = "Retry",
				BackgroundColor = Microsoft.Maui.Graphics.Colors.Red,
				WidthRequest = 120,
				HeightRequest = 40,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Start,
			};
			var empty = new Controls.Grid { HeightRequest = emptyHeight, Children = { retry } };
			var header = new Controls.Grid
			{
				HeightRequest = 150,
				BackgroundColor = Microsoft.Maui.Graphics.Colors.Blue,
				Opacity = changeAppearance ? 0.5 : 1,
			};
			var collection = MarginTestCollection(false, false, empty);
			collection.HeightRequest = viewportHeight;
			collection.Header = header;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				var list = handler.PlatformView;
				WRect bounds = default;
				await AssertEventually(() =>
				{
					if (retry.Handler?.PlatformView is not FrameworkElement { IsLoaded: true } button
						|| header.Handler?.PlatformView is not FrameworkElement { IsLoaded: true } decoration)
					{
						return false;
					}

					bounds = MarginTestBounds(button, list);
					var headerBounds = MarginTestBounds(decoration, list);
					return Math.Abs(bounds.Top - buttonTop) <= 1 && bounds.Height >= 39 && bounds.Bottom < headerBounds.Bottom;
				});

				var host = FindMarginTestHost(list);
				Assert.NotNull(host);
				if (changeAppearance)
				{
					Assert.Equal(0, WCanvas.GetZIndex(host));
					header.Opacity = 1;
					await AssertEventually(() => WCanvas.GetZIndex(host) == 1);
				}

				var bitmap = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
				await bitmap.RenderAsync(list);
				var pixels = (await bitmap.GetPixelsAsync()).ToArray();
				int x = (int)((bounds.Left + 12) * bitmap.PixelWidth / list.ActualWidth);
				int y = (int)((bounds.Top + bounds.Height / 2) * bitmap.PixelHeight / list.ActualHeight);
				int offset = (y * bitmap.PixelWidth + x) * 4;
				var color = global::Windows.UI.Color.FromArgb(pixels[offset + 3], pixels[offset + 2], pixels[offset + 1], pixels[offset]);
				Assert.Equal(global::Microsoft.UI.Colors.Red, color);

				if (emptyHeight == viewportHeight)
				{
					Assert.Equal(1, WCanvas.GetZIndex(host));
					empty.BackgroundColor = Microsoft.Maui.Graphics.Colors.Red;
					await AssertEventually(() => WCanvas.GetZIndex(host) == 0, message: "An opaque viewport-sized EmptyView should not paint over the header");
					empty.BackgroundColor = Microsoft.Maui.Graphics.Colors.Transparent;
					await AssertEventually(() => WCanvas.GetZIndex(host) == 1, message: "A transparent viewport-sized EmptyView should reveal the covered Retry button");
				}

				if (changeAppearance)
				{
					header.Opacity = 0.5;
					await AssertEventually(() => WCanvas.GetZIndex(host) == 0);
					header.Opacity = 1;
					await AssertEventually(() => WCanvas.GetZIndex(host) == 1);

					header.BackgroundColor = Microsoft.Maui.Graphics.Colors.Transparent;
					await AssertEventually(() => WCanvas.GetZIndex(host) == 0, message: "A transparent header should not promote the EmptyView");
					header.BackgroundColor = Microsoft.Maui.Graphics.Colors.Blue;
					await AssertEventually(() => WCanvas.GetZIndex(host) == 1, message: "An opaque header should promote the covered Retry button");
					retry.Opacity = 0;
					await AssertEventually(() => WCanvas.GetZIndex(host) == 0, message: "An invisible Retry button should not promote the EmptyView");
					retry.Opacity = 1;
					await AssertEventually(() => WCanvas.GetZIndex(host) == 1, message: "A visible Retry button should promote the EmptyView again");
				}
			});
		}

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		public async Task HorizontalEmptyViewWrapsBetweenHeaderAndFooter(bool grid, bool hasRoomToWrap)
		{
			SetupBuilder();
			var empty = new Label
			{
				Text = "Empty view can wrap safely",
				FontFamily = "Courier New",
				FontSize = 16,
				LineBreakMode = LineBreakMode.WordWrap,
				VerticalOptions = LayoutOptions.Start,
			};
			var collection = MarginTestCollection(grid, true, empty);
			collection.HeightRequest = 100;
			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				var list = handler.PlatformView;
				await AssertEventually(() => empty.Handler?.PlatformView is FrameworkElement { ActualHeight: > 0 });
				var native = (FrameworkElement)empty.Handler.PlatformView;
				double lineHeight = native.ActualHeight;

				collection.Header = new Label { WidthRequest = 50 };
				collection.Footer = new Label { WidthRequest = 50 };
				if (!hasRoomToWrap)
					collection.HeightRequest = lineHeight + 2;

				await AssertEventually(() =>
				{
					var bounds = MarginTestBounds(native, list);
					if (!hasRoomToWrap)
						return Math.Abs(list.ActualHeight - lineHeight - 2) <= 1
							&& bounds.Left > 1 && bounds.Width > list.ActualWidth - 99
							&& Math.Abs(bounds.Height - lineHeight) <= 1;

					return bounds.Left >= 49 && bounds.Right <= list.ActualWidth - 49
						&& bounds.Height > lineHeight + 1;
				}, timeout: 2500, message: $"EmptyView did not use the expected slot (room to wrap: {hasRoomToWrap})");
			});
		}

		[Theory]
		[InlineData(false, true, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, true)]
		[InlineData(true, false, true)]
		public async Task AspectFitEmptyViewScalesBetweenHeaderAndFooter(bool grid, bool horizontal, bool fixedCrossExtent)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
				handlers.AddHandler<Image, Microsoft.Maui.Handlers.ImageHandler>();
			}));
			var empty = new Image { Aspect = Aspect.AspectFit };
			View overlay = empty;
			if (fixedCrossExtent)
			{
				overlay = new Controls.Grid
				{
					WidthRequest = horizontal ? -1 : 110,
					HeightRequest = horizontal ? 110 : -1,
					Children = { empty },
				};
			}
			var collection = MarginTestCollection(grid, horizontal, overlay);
			collection.WidthRequest = horizontal ? 300 : 130;
			collection.HeightRequest = horizontal ? 130 : 300;
			if (horizontal)
				empty.VerticalOptions = LayoutOptions.Start;
			else
				empty.HorizontalOptions = LayoutOptions.Start;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				var list = handler.PlatformView;
				var native = (Microsoft.UI.Xaml.Controls.Image)empty.Handler.PlatformView;
				native.Source = new Microsoft.UI.Xaml.Media.Imaging.WriteableBitmap(horizontal ? 280 : 100, horizontal ? 100 : 280);
				await AssertEventually(() => horizontal
					? native.ActualWidth > 200 && native.ActualHeight > 90
					: native.ActualHeight > 200 && native.ActualWidth > 90);
				double originalCrossExtent = horizontal ? native.ActualHeight : native.ActualWidth;

				Label Decoration() => horizontal ? new Label { WidthRequest = 50 } : new Label { HeightRequest = 50 };
				collection.Header = Decoration();
				collection.Footer = Decoration();

				await AssertEventually(() =>
				{
					var bounds = MarginTestBounds(native, list);
					if (fixedCrossExtent)
					{
						var overlayBounds = MarginTestBounds((FrameworkElement)overlay.Handler.PlatformView, list);
						if (horizontal
							? Math.Abs(overlayBounds.Left - 50) > 1 || Math.Abs(overlayBounds.Width - 200) > 1 || Math.Abs(overlayBounds.Height - 110) > 1
							: Math.Abs(overlayBounds.Top - 50) > 1 || Math.Abs(overlayBounds.Height - 200) > 1 || Math.Abs(overlayBounds.Width - 110) > 1)
							return false;
					}

					return bounds.Width > 0 && bounds.Height > 0 && (horizontal
						? bounds.Left >= 49 && bounds.Right <= list.ActualWidth - 49
							&& bounds.Height < originalCrossExtent - 1
						: bounds.Top >= 49 && bounds.Bottom <= list.ActualHeight - 49
							&& bounds.Width < originalCrossExtent - 1);
				}, timeout: 2500, message: "AspectFit EmptyView did not scale into the gap between the decorations");
			});
		}

		[Fact]
		public async Task FixedGridColumnEmptyViewKeepsItsWidthWhenGapIsTooSmall()
		{
			SetupBuilder();
			var empty = new Controls.Grid
			{
				HeightRequest = 110,
				ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(280) } },
			};
			var collection = MarginTestCollection(false, true, empty);
			collection.HeightRequest = 130;
			collection.Header = new Label { WidthRequest = 50 };
			collection.Footer = new Label { WidthRequest = 50 };

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				await AssertEventually(() =>
				{
					if (empty.Handler?.PlatformView is not FrameworkElement { IsLoaded: true } native)
						return false;

					var slot = Microsoft.UI.Xaml.Controls.Primitives.LayoutInformation.GetLayoutSlot(native);
					return Math.Abs(slot.X - 20) <= 1 && Math.Abs(slot.Width - 280) <= 1;
				}, timeout: 2500, message: "EmptyView lost its full-width fallback slot");
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ClippedStackEmptyViewKeepsRoomForBothChildren(bool horizontal)
		{
			SetupBuilder();
			var first = new Button { Text = "First", WidthRequest = 140, HeightRequest = 140 };
			var second = new Button { Text = "Retry", WidthRequest = 140, HeightRequest = 140 };
			StackBase empty = horizontal ? new HorizontalStackLayout { HeightRequest = 150 }
				: new VerticalStackLayout { WidthRequest = 150 };
			empty.IsClippedToBounds = true;
			empty.Children.Add(first);
			empty.Children.Add(second);
			var collection = MarginTestCollection(false, horizontal, empty);
			collection.HeightRequest = 300;
			collection.Header = new Label { WidthRequest = 50, HeightRequest = 50 };
			collection.Footer = new Label { WidthRequest = 50, HeightRequest = 50 };

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				await AssertEventually(() =>
				{
					if (empty.Handler?.PlatformView is not FrameworkElement { IsLoaded: true } stack
						|| second.Handler?.PlatformView is not FrameworkElement { IsLoaded: true } retry)
						return false;

					var bounds = MarginTestBounds(retry, stack);
					return horizontal
						? bounds.Width >= 139 && bounds.Right <= stack.ActualWidth + 1
						: bounds.Height >= 139 && bounds.Bottom <= stack.ActualHeight + 1;
				}, timeout: 2500, message: "The reduced EmptyView slot clipped the second stack child");
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, true)]
		public async Task EmptyViewLayoutPreservesRuntimeMarginAndPadding(bool grid, bool horizontal)
		{
			SetupBuilder();
			var empty = new Controls.Grid { BackgroundColor = Microsoft.Maui.Graphics.Colors.Red };
			var collection = MarginTestCollection(grid, horizontal, empty);
			collection.Header = new Label { HeightRequest = 50, WidthRequest = 50 };
			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				var list = handler.PlatformView;
				var host = FindMarginTestHost(list);
				host.Margin = new WThickness(12, 14, 16, 18);
				host.Padding = new WThickness(3, 5, 7, 9);
				await AssertEventually(() =>
				{
					if (empty.Handler?.PlatformView is not FrameworkElement native)
						return false;
					var bounds = MarginTestBounds(native, list);
					return Math.Abs(bounds.X - (15 + (horizontal ? 50 : 0))) <= 1
						&& Math.Abs(bounds.Y - (19 + (horizontal ? 0 : 50))) <= 1;
				}, timeout: 2500, message: "EmptyView lost its host margin or host padding");
				Assert.Equal(new WThickness(12, 14, 16, 18), host.Margin);
				collection.Header = null;
				host.Margin = new WThickness(21, 22, 23, 24);
				await AssertEventually(() =>
				{
					var bounds = MarginTestBounds((FrameworkElement)empty.Handler.PlatformView, list);
					return Math.Abs(bounds.X - 24) <= 1 && Math.Abs(bounds.Y - 27) <= 1;
				}, timeout: 2500, message: "Removing the header did not keep the runtime host margin");
				Assert.Equal(new WThickness(21, 22, 23, 24), host.Margin);
			});
		}

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task EmptyViewLayoutSupportsRtlAndStringContent(bool grid, bool horizontal)
		{
			SetupBuilder();
			var collection = MarginTestCollection(grid, horizontal, "Empty text");
			collection.FlowDirection = Microsoft.Maui.FlowDirection.RightToLeft;
			collection.Header = new Label { Text = "Header", HeightRequest = 50, WidthRequest = 50 };
			collection.Footer = new Label { Text = "Footer", HeightRequest = 40, WidthRequest = 40 };
			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				var list = handler.PlatformView;
				await AssertEventually(() =>
				{
					var text = FindMarginTestText(list, "Empty text");
					var header = FindMarginTestText(list, "Header");
					var footer = FindMarginTestText(list, "Footer");
					if (text is null || header is null || footer is null || text.ActualWidth <= 0 || text.ActualHeight <= 0)
						return false;
					var e = MarginTestBounds(text, list);
					var h = MarginTestBounds(header, list);
					var f = MarginTestBounds(footer, list);
					return horizontal
						? (e.Right <= h.Left + 1 || h.Right <= e.Left + 1) && (e.Right <= f.Left + 1 || f.Right <= e.Left + 1)
						: e.Top >= h.Bottom - 1 && e.Bottom <= f.Top + 1;
				}, timeout: 2500, message: "RTL string EmptyView overlaps header/footer");
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task StringEmptyViewKeepsViewportCenterWhenItClearsHeader(bool useNullSource)
		{
			SetupBuilder();
			const string emptyText = "No items";
			var header = new Label { HeightRequest = 40 };
			var oldEmptyView = new Label { Text = "Previous empty view", Margin = new Thickness(0, 20, 0, 0) };
			var collection = MarginTestCollection(false, false, emptyText);
			collection.ItemsSource = useNullSource ? null : new ObservableCollection<string>();
			collection.Header = header;
			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				var list = handler.PlatformView;

				Task CheckCenter(double offset) => AssertEventually(() =>
				{
					if (FindMarginTestText(list, emptyText) is not { ActualHeight: > 0 } text)
						return false;

					var bounds = MarginTestBounds(text, list);
					return Math.Abs(bounds.Y + bounds.Height / 2 - list.ActualHeight / 2 - offset) <= 1;
				}, timeout: 2500, message: $"Expected EmptyView to be centered with offset {offset}");

				await CheckCenter(0);
				collection.EmptyView = oldEmptyView;
				await AssertEventually(() => oldEmptyView.Handler?.PlatformView is FrameworkElement { IsLoaded: true, ActualHeight: > 0 });
				collection.EmptyView = emptyText;
				await CheckCenter(0);

				header.HeightRequest = 250;
				await CheckCenter(125);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task NonNullSourceEmptyViewLayoutSwitchControlsCenteredGridPlacement(bool grid, bool useLegacyLayout)
		{
			SetupBuilder();
			const string switchName = FormsListView.UseLegacyNonNullSourceEmptyViewLayoutSwitch;
			var items = new ObservableCollection<string>();
			var message = new Label { Text = "No items", VerticalOptions = LayoutOptions.Center };
			var collection = MarginTestCollection(grid, false, new Controls.Grid { message });
			collection.ItemsSource = items;
			collection.Header = new Label { HeightRequest = 40 };

			AppContext.TryGetSwitch(switchName, out bool previous);
			AppContext.SetSwitch(switchName, useLegacyLayout);
			try
			{
				await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
				{
					var list = handler.PlatformView;
					Task CheckCenter(double offset) => AssertEventually(() =>
					{
						if (message.Handler?.PlatformView is not FrameworkElement { ActualHeight: > 0 } native)
							return false;

						var bounds = MarginTestBounds(native, list);
						return Math.Abs(bounds.Y + bounds.Height / 2 - list.ActualHeight / 2 - offset) <= 1;
					}, timeout: 2500, message: $"Expected the centered Grid message to have offset {offset}");

					double nonNullOffset = useLegacyLayout ? 0 : 20;
					await CheckCenter(nonNullOffset);
					collection.ItemsSource = null;
					await CheckCenter(20);
					collection.ItemsSource = items;
					await CheckCenter(nonNullOffset);
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task EmptyViewLayoutHandlesContentAndTemplateReplacement(bool grid)
		{
			SetupBuilder();
			var collection = MarginTestCollection(grid, false, new Label { Text = "First empty" });
			collection.Header = new Label { HeightRequest = 50 };
			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				var list = handler.PlatformView;
				await AssertEventually(() => FindMarginTestText(list, "First empty") is { ActualHeight: > 0 });
				collection.EmptyView = new Controls.Grid { new Label { Text = "Second empty" } };
				await AssertEventually(() => FindMarginTestText(list, "Second empty") is { ActualHeight: > 0 }
					&& FindMarginTestText(list, "First empty") is null);
				collection.EmptyViewTemplate = new Controls.DataTemplate(() => new Label { Text = "Templated empty" });
				await AssertEventually(() => FindMarginTestText(list, "Templated empty") is { ActualHeight: > 0 });
				collection.EmptyView = null;
				collection.EmptyViewTemplate = null;
				await AssertEventually(() => FindMarginTestHost(list).Visibility == Microsoft.UI.Xaml.Visibility.Collapsed);
				collection.EmptyView = "Restored empty";
				await AssertEventually(() => FindMarginTestText(list, "Restored empty") is { ActualHeight: > 0 });
				list.Template = (Microsoft.UI.Xaml.Controls.ControlTemplate)Microsoft.UI.Xaml.Application.Current.Resources[
					grid ? "EmptyViewMarginGridTemplate" : "EmptyViewMarginListTemplate"];
				list.Tag = new WThickness(12);
				list.ApplyTemplate();
				await AssertEventually(() => FindMarginTestText(list, "Restored empty") is { ActualHeight: > 0 });
				Assert.NotNull(FindMarginTestHost(list).GetBindingExpression(FrameworkElement.MarginProperty));
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task EmptyViewLayoutPreservesLegacyCarousel(bool horizontal, bool swipe)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CarouselView, CarouselViewHandler>();
			}));
			var carousel = new CarouselView
			{
				WidthRequest = 300,
				HeightRequest = 400,
				Loop = false,
				IsSwipeEnabled = swipe,
				ItemsLayout = new LinearItemsLayout(horizontal ? ItemsLayoutOrientation.Horizontal : ItemsLayoutOrientation.Vertical),
				EmptyView = new Label { Text = "Empty carousel" },
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Carousel item" }),
			};
			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var list = handler.PlatformView;
				await AssertEventually(() => FindMarginTestText(list, "Empty carousel") is { ActualHeight: > 0 });
				var items = new ObservableCollection<string> { "Item" };
				carousel.ItemsSource = items;
				await AssertEventually(() => FindMarginTestHost(list).Visibility == Microsoft.UI.Xaml.Visibility.Collapsed);
				items.Clear();
				await AssertEventually(() => FindMarginTestHost(list).Visibility == Microsoft.UI.Xaml.Visibility.Visible
					&& FindMarginTestText(list, "Empty carousel") is { ActualHeight: > 0 });
			});
		}

		static Microsoft.UI.Xaml.Controls.TextBlock FindMarginTestText(DependencyObject root, string text)
		{
			if (root is Microsoft.UI.Xaml.Controls.TextBlock element && element.Text == text && element.IsLoaded)
				return element;
			for (int i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root); i++)
			{
				if (FindMarginTestText(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i), text) is { } found)
					return found;
			}
			return null;
		}

		class BoundMarginCollectionViewHandler : CollectionViewHandler
		{
			protected override WListViewBase CreatePlatformView()
			{
				var list = base.CreatePlatformView();
				list.Tag = new WThickness(12);
				list.Template = (Microsoft.UI.Xaml.Controls.ControlTemplate)Microsoft.UI.Xaml.Application.Current.Resources[
					VirtualView.ItemsLayout is GridItemsLayout ? "EmptyViewMarginGridTemplate" : "EmptyViewMarginListTemplate"];
				return list;
			}
		}

		static CollectionView MarginTestCollection(bool grid, bool horizontal, object empty)
		{
			var orientation = horizontal ? ItemsLayoutOrientation.Horizontal : ItemsLayoutOrientation.Vertical;
			return new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 400,
				EmptyView = empty,
				ItemsLayout = grid ? new GridItemsLayout(2, orientation) : new LinearItemsLayout(orientation),
			};
		}

		static WRect MarginTestBounds(FrameworkElement element, FrameworkElement relativeTo) =>
			element.TransformToVisual(relativeTo).TransformBounds(new WRect(0, 0, element.ActualWidth, element.ActualHeight));

		static WContentControl FindMarginTestHost(DependencyObject root)
		{
			if (root is WContentControl { Name: "EmptyViewContentControl" } host)
				return host;
			for (int i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root); i++)
			{
				if (FindMarginTestHost(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i)) is { } found)
					return found;
			}
			return null;
		}
	}
}
