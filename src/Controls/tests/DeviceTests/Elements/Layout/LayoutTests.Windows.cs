using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Automation.Peers;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[CollectionDefinition(nameof(WindowsLayoutTests), DisableParallelization = true)]
	public class WindowsLayoutTests
	{
	}

	[Collection(nameof(WindowsLayoutTests))]
	public partial class LayoutTests
	{
		sealed class AutomaticStackClippingScope : IDisposable
		{
			readonly bool _previous = RuntimeFeature.IsWindowsAutomaticStackClippingEnabled;

			public AutomaticStackClippingScope(bool enabled = true) =>
				AppContext.SetSwitch(RuntimeFeature.WindowsAutomaticStackClippingSwitch, enabled);

			public void Dispose() =>
				AppContext.SetSwitch(RuntimeFeature.WindowsAutomaticStackClippingSwitch, _previous);
		}

		void ValidateInputTransparentOnPlatformView(IView view)
		{
			var handler = (IPlatformViewHandler)view.ToHandler(MauiContext);

			if (handler.PlatformView is LayoutPanel lp)
			{
				Assert.True(lp.IsHitTestVisible);
			}
			else
			{
				Assert.Equal(view.InputTransparent, !handler.PlatformView.IsHitTestVisible);
			}
		}
		void SetupLayoutBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Button, ButtonHandler>();
					handlers.AddHandler<Grid, LayoutHandler>();
					handlers.AddHandler<Label, LabelHandler>();
					handlers.AddHandler<VerticalStackLayout, LayoutHandler>();
					handlers.AddHandler<HorizontalStackLayout, LayoutHandler>();
					handlers.AddHandler<AbsoluteLayout, LayoutHandler>();
					handlers.AddHandler<FlexLayout, LayoutHandler>();
					handlers.AddHandler<StackLayout, LayoutHandler>();
				});
			});
		}

		[Fact]
		public async Task CustomStackRetainsOverlapUnlessClippingIsRequested()
		{
			using var clipping = new AutomaticStackClippingScope();
			SetupLayoutBuilder();

			var first = new Grid { HeightRequest = 120, VerticalOptions = LayoutOptions.Start };
			var second = new Grid { HeightRequest = 20 };
			var stack = new CustomVerticalStack
			{
				HeightRequest = 80,
				Spacing = -60,
				Children = { first, second }
			};

			var handler = await CreateHandlerAsync<LayoutHandler>(stack);
			await InvokeOnMainThreadAsync(() =>
			{
				var panel = handler.PlatformView;
				var size = new global::Windows.Foundation.Size(80, 80);
				var slot = new global::Windows.Foundation.Rect(0, 0, 80, 80);
				panel.Measure(size);
				panel.Arrange(slot);

				Assert.True(first.Frame.Bottom > panel.ActualHeight);
				Assert.Equal(80d, second.Frame.Bottom);
				Assert.Null(panel.Clip);

				stack.IsClippedToBounds = true;
				panel.Measure(size);
				panel.Arrange(slot);
				Assert.NotNull(panel.Clip);
			});
		}

		sealed class CustomVerticalStack : StackBase
		{
			protected override Layouts.ILayoutManager CreateLayoutManager() => new Layouts.VerticalStackLayoutManager(this);
		}

		[Fact]
		public async Task BuiltInStackSubclassWithCustomManagerRetainsOverlapUnlessClippingIsRequested()
		{
			using var clipping = new AutomaticStackClippingScope();
			SetupLayoutBuilder();

			var first = new Grid { WidthRequest = 120, HorizontalOptions = LayoutOptions.Start };
			var second = new Grid { WidthRequest = 20, HorizontalOptions = LayoutOptions.Start };
			var stack = new VerticalStackWithHorizontalManager
			{
				WidthRequest = 80,
				Spacing = -60,
				Children = { first, second }
			};

			var handler = await CreateHandlerAsync<LayoutHandler>(stack);
			await InvokeOnMainThreadAsync(() =>
			{
				var panel = handler.PlatformView;
				var size = new global::Windows.Foundation.Size(80, 80);
				var slot = new global::Windows.Foundation.Rect(0, 0, 80, 80);
				panel.Measure(size);
				panel.Arrange(slot);

				Assert.True(first.Frame.Right > panel.ActualWidth);
				Assert.Equal(60d, second.Frame.Left);
				Assert.Equal(80d, second.Frame.Right);
				Assert.Null(panel.Clip);

				stack.IsClippedToBounds = true;
				panel.Measure(size);
				panel.Arrange(slot);
				Assert.NotNull(panel.Clip);
			});
		}

		sealed class VerticalStackWithHorizontalManager : VerticalStackLayout
		{
			protected override Layouts.ILayoutManager CreateLayoutManager() => new Layouts.HorizontalStackLayoutManager(this);
		}

		[Theory]
		[InlineData(StackOrientation.Vertical)]
		[InlineData(StackOrientation.Horizontal)]
		public async Task StackClipsOverflowOnlyWithSizeRequest(StackOrientation orientation)
		{
			using var clipping = new AutomaticStackClippingScope();
			SetupLayoutBuilder();

			bool vertical = orientation == StackOrientation.Vertical;
			var child = new Grid
			{
				HeightRequest = vertical ? 120 : 40,
				WidthRequest = vertical ? 40 : 120
			};
			var stack = new StackLayout
			{
				Orientation = orientation,
				IsClippedToBounds = false,
				Children = { child }
			};

			var handler = await CreateHandlerAsync<LayoutHandler>(stack);
			await InvokeOnMainThreadAsync(() =>
			{
				var panel = handler.PlatformView;
				void Arrange()
				{
					panel.Measure(new global::Windows.Foundation.Size(80, 80));
					panel.Arrange(new global::Windows.Foundation.Rect(0, 0, 80, 80));
					Assert.True(vertical ? child.Frame.Bottom > panel.ActualHeight : child.Frame.Right > panel.ActualWidth);
				}

				Arrange();
				Assert.Null(panel.Clip);

				if (vertical)
					stack.HeightRequest = 80;
				else
					stack.WidthRequest = 80;
				Arrange();
				Assert.NotNull(panel.Clip);
			});
		}

		[Theory]
		[InlineData(StackOrientation.Vertical)]
		[InlineData(StackOrientation.Horizontal)]
		public async Task ExplicitlySizedStackPreservesNegativeSpacingOverlapWhenContentFits(StackOrientation orientation)
		{
			using var clipping = new AutomaticStackClippingScope();
			SetupLayoutBuilder();

			bool vertical = orientation == StackOrientation.Vertical;
			var first = new Grid
			{
				HeightRequest = vertical ? 120 : 40,
				WidthRequest = vertical ? 40 : 120,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start
			};
			var second = new Grid { HeightRequest = 20, WidthRequest = 20 };
			var stack = new StackLayout
			{
				Orientation = orientation,
				HeightRequest = 80,
				WidthRequest = 80,
				Spacing = -60,
				IsClippedToBounds = false,
				Children = { first, second }
			};

			var handler = await CreateHandlerAsync<LayoutHandler>(stack);
			await InvokeOnMainThreadAsync(() =>
			{
				var panel = handler.PlatformView;
				void Arrange()
				{
					panel.Measure(new global::Windows.Foundation.Size(80, 80));
					panel.Arrange(new global::Windows.Foundation.Rect(0, 0, 80, 80));
				}

				Arrange();
				Assert.Equal(120d, vertical ? first.Frame.Bottom : first.Frame.Right);
				Assert.Equal(80d, vertical ? second.Frame.Bottom : second.Frame.Right);
				Assert.Null(panel.Clip);

				second.IsVisible = false;
				Arrange();
				Assert.True(vertical ? first.Frame.Bottom > panel.ActualHeight : first.Frame.Right > panel.ActualWidth);
				Assert.NotNull(panel.Clip);

				second.IsVisible = true;
				Arrange();
				Assert.True(vertical ? first.Frame.Bottom > panel.ActualHeight : first.Frame.Right > panel.ActualWidth);
				Assert.Equal(80d, vertical ? second.Frame.Bottom : second.Frame.Right);
				Assert.Null(panel.Clip);

				stack.Padding = vertical ? new Thickness(0, 0, 0, 20) : new Thickness(0, 0, 20, 0);
				Arrange();
				Assert.Equal(120d, vertical ? first.Frame.Bottom : first.Frame.Right);
				Assert.Equal(80d, vertical ? second.Frame.Bottom : second.Frame.Right);
				Assert.Null(panel.Clip);

				stack.Spacing = -50;
				Arrange();
				Assert.Equal(90d, vertical ? second.Frame.Bottom : second.Frame.Right);
				Assert.NotNull(panel.Clip);

				stack.Padding = new Thickness(0);
				stack.Spacing = -60;
				if (vertical)
					first.WidthRequest = 120;
				else
					first.HeightRequest = 120;
				Arrange();
				Assert.Equal(120d, vertical ? first.Frame.Right : first.Frame.Bottom);
				var clip = Assert.IsType<Microsoft.UI.Xaml.Media.RectangleGeometry>(panel.Clip);
				Assert.Equal(vertical ? 80d : 120d, clip.Rect.Width);
				Assert.Equal(vertical ? 120d : 80d, clip.Rect.Height);

				if (vertical)
					stack.HeightRequest = -1;
				else
					stack.WidthRequest = -1;
				Arrange();
				clip = Assert.IsType<Microsoft.UI.Xaml.Media.RectangleGeometry>(panel.Clip);
				Assert.Equal(vertical ? 80d : 120d, clip.Rect.Width);
				Assert.Equal(vertical ? 120d : 80d, clip.Rect.Height);

				if (vertical)
				{
					first.WidthRequest = 40;
					stack.HeightRequest = 80;
				}
				else
				{
					first.HeightRequest = 40;
					stack.WidthRequest = 80;
				}

				stack.Padding = vertical ? new Thickness(0, -10, 0, 0) : new Thickness(-10, 0, 0, 0);
				Arrange();
				Assert.Equal(-10d, vertical ? first.Frame.Top : first.Frame.Left);
				Assert.Null(panel.Clip);

				stack.Padding = new Thickness(0);
				if (vertical)
					first.WidthRequest = 120;
				else
					first.HeightRequest = 120;
				stack.IsClippedToBounds = true;
				Arrange();
				clip = Assert.IsType<Microsoft.UI.Xaml.Media.RectangleGeometry>(panel.Clip);
				Assert.Equal(new global::Windows.Foundation.Rect(0, 0, 80, 80), clip.Rect);
			});
		}

		[Theory]
		[InlineData(StackOrientation.Vertical)]
		[InlineData(StackOrientation.Horizontal)]
		public async Task FractionalMarginsDoNotClipFittingStackOverlap(StackOrientation orientation)
		{
			using var clipping = new AutomaticStackClippingScope();
			SetupLayoutBuilder();

			bool vertical = orientation == StackOrientation.Vertical;
			var first = new Grid
			{
				HeightRequest = vertical ? 120 : 20,
				WidthRequest = vertical ? 20 : 120,
				Margin = vertical ? new Thickness(0, 0, 0, 0.2) : new Thickness(0, 0, 0.2, 0),
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start
			};
			var second = new Grid
			{
				HeightRequest = 20,
				WidthRequest = 20,
				Margin = vertical ? new Thickness(0, 0, 0, 0.1) : new Thickness(0, 0, 0.1, 0),
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start
			};
			var stack = new StackLayout
			{
				Orientation = orientation,
				HeightRequest = vertical ? 80 : -1,
				WidthRequest = vertical ? -1 : 80,
				Spacing = -60.3,
				Children = { first, second }
			};

			var handler = await CreateHandlerAsync<LayoutHandler>(stack);
			await InvokeOnMainThreadAsync(() =>
			{
				var panel = handler.PlatformView;
				void Arrange()
				{
					panel.Measure(new global::Windows.Foundation.Size(80, 80));
					panel.Arrange(new global::Windows.Foundation.Rect(0, 0, 80, 80));
				}

				Arrange();
				Assert.Equal(120d, vertical ? first.Frame.Bottom : first.Frame.Right);
				Assert.Equal(79.9, vertical ? second.Frame.Bottom : second.Frame.Right, 8);
				Assert.Null(panel.Clip);

				stack.Spacing = -60;
				Arrange();
				Assert.True((vertical ? second.Frame.Bottom : second.Frame.Right) > 80);
				Assert.NotNull(panel.Clip);
			});
		}

		[Theory]
		[InlineData(StackOrientation.Vertical)]
		[InlineData(StackOrientation.Horizontal)]
		public async Task ExpandingStackPreservesStackingAxisOverlap(StackOrientation orientation)
		{
			using var clipping = new AutomaticStackClippingScope();
			SetupLayoutBuilder();

			bool vertical = orientation == StackOrientation.Vertical;
			var expand = new LayoutOptions(LayoutAlignment.Start, expands: true);
			var first = new Grid
			{
				HeightRequest = vertical ? 30 : 20,
				WidthRequest = vertical ? 20 : 30,
				HorizontalOptions = vertical ? LayoutOptions.Start : expand,
				VerticalOptions = vertical ? expand : LayoutOptions.Start
			};
			var second = new Grid
			{
				HeightRequest = vertical ? 120 : 20,
				WidthRequest = vertical ? 20 : 120,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start
			};
			var stack = new StackLayout
			{
				Orientation = orientation,
				HeightRequest = 80,
				WidthRequest = 80,
				Spacing = -60,
				Padding = vertical ? new Thickness(0, 0, 0, 20) : new Thickness(0, 0, 20, 0),
				Children = { first, second }
			};

			var handler = await CreateHandlerAsync<LayoutHandler>(stack);
			await InvokeOnMainThreadAsync(() =>
			{
				var panel = handler.PlatformView;
				void Arrange()
				{
					panel.Measure(new global::Windows.Foundation.Size(80, 80));
					panel.Arrange(new global::Windows.Foundation.Rect(0, 0, 80, 80));
				}

				Arrange();
				// A sequential stack would advance by the first child's 30-unit frame, not the grid's zero-unit star slot.
				Assert.Equal(30d, vertical ? first.Frame.Height : first.Frame.Width);
				Assert.Equal(-60d, vertical ? second.Frame.Top : second.Frame.Left);
				Assert.Equal(60d, vertical ? second.Frame.Bottom : second.Frame.Right);
				Assert.Null(panel.Clip);

				if (vertical)
					first.WidthRequest = 120;
				else
					first.HeightRequest = 120;
				Arrange();
				Assert.True(vertical ? first.Frame.Right > panel.ActualWidth : first.Frame.Bottom > panel.ActualHeight);
				var clip = Assert.IsType<Microsoft.UI.Xaml.Media.RectangleGeometry>(panel.Clip);
				Assert.Equal(vertical
					? new global::Windows.Foundation.Rect(0, -60, 80, 140)
					: new global::Windows.Foundation.Rect(-60, 0, 140, 80), clip.Rect);

				if (vertical)
					first.WidthRequest = 20;
				else
					first.HeightRequest = 20;
				Arrange();
				Assert.Null(panel.Clip);

				stack.IsClippedToBounds = true;
				Arrange();
				Assert.NotNull(panel.Clip);
			});
		}

		[Theory]
		[InlineData(StackOrientation.Vertical, false, 0)]
		[InlineData(StackOrientation.Horizontal, false, 0)]
		[InlineData(StackOrientation.Vertical, true, 0)]
		[InlineData(StackOrientation.Horizontal, true, 0)]
		[InlineData(StackOrientation.Vertical, true, -1)]
		[InlineData(StackOrientation.Horizontal, true, -1)]
		public async Task ExplicitlySizedStackClipsOnlyWhileChildOverflows(StackOrientation orientation, bool expands, double spacing)
		{
			using var clipping = new AutomaticStackClippingScope();
			SetupLayoutBuilder();

			bool vertical = orientation == StackOrientation.Vertical;
			var stack = new StackLayout
			{
				Orientation = orientation,
				HeightRequest = vertical ? 80 : -1,
				WidthRequest = vertical ? -1 : 80,
				Spacing = spacing
			};
			var stackingOptions = new LayoutOptions(LayoutAlignment.Start, expands);
			var label = new Label
			{
				Text = "Stack child",
				HeightRequest = vertical ? 120 : -1,
				WidthRequest = vertical ? -1 : 120,
				HorizontalOptions = vertical ? LayoutOptions.Fill : stackingOptions,
				VerticalOptions = vertical ? stackingOptions : LayoutOptions.Fill
			};
			stack.Add(label);

			var handler = await CreateHandlerAsync<LayoutHandler>(stack);
			await InvokeOnMainThreadAsync(() =>
			{
				var panel = handler.PlatformView;
				var slot = new global::Windows.Foundation.Rect(0, 0, vertical ? 160 : 80, vertical ? 80 : 160);
				panel.Measure(new global::Windows.Foundation.Size(slot.Width, slot.Height));
				panel.Arrange(slot);

				Assert.True((vertical ? label.Frame.Bottom : label.Frame.Right) > 80);
				var clip = Assert.IsType<Microsoft.UI.Xaml.Media.RectangleGeometry>(panel.Clip);
				Assert.Equal(80d, vertical ? clip.Rect.Height : clip.Rect.Width);

				if (expands)
				{
					var endAndExpand = new LayoutOptions(LayoutAlignment.End, expands: true);
					if (vertical)
						label.VerticalOptions = endAndExpand;
					else
						label.HorizontalOptions = endAndExpand;

					panel.Measure(new global::Windows.Foundation.Size(slot.Width, slot.Height));
					panel.Arrange(slot);
					Assert.Equal(-40d, vertical ? label.Frame.Top : label.Frame.Left);
					Assert.Equal(80d, vertical ? label.Frame.Bottom : label.Frame.Right);
					Assert.Null(panel.Clip);
				}

				if (vertical)
					label.HeightRequest = 40;
				else
					label.WidthRequest = 40;

				panel.Measure(new global::Windows.Foundation.Size(slot.Width, slot.Height));
				panel.Arrange(slot);

				Assert.Null(panel.Clip);
			});
		}

		[Theory]
		[InlineData(StackOrientation.Vertical)]
		[InlineData(StackOrientation.Horizontal)]
		public async Task AutomaticStackClipPreservesTranslationOnOtherAxis(StackOrientation orientation)
		{
			using var clipping = new AutomaticStackClippingScope();
			SetupLayoutBuilder();

			bool vertical = orientation == StackOrientation.Vertical;
			var overflowing = new Grid
			{
				WidthRequest = vertical ? 120 : 40,
				HeightRequest = vertical ? 40 : 120,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start
			};
			var translated = new Grid
			{
				WidthRequest = 20,
				HeightRequest = 20,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				TranslationX = vertical ? 0 : 40,
				TranslationY = vertical ? 40 : 0
			};
			var stack = new StackLayout
			{
				Orientation = orientation,
				WidthRequest = vertical ? 80 : -1,
				HeightRequest = vertical ? -1 : 80,
				Children = { overflowing, translated }
			};

			var handler = await CreateHandlerAsync<LayoutHandler>(stack);
			await InvokeOnMainThreadAsync(() =>
			{
				var panel = handler.PlatformView;
				var slot = new global::Windows.Foundation.Rect(0, 0, vertical ? 80 : 60, vertical ? 60 : 80);
				panel.Measure(new global::Windows.Foundation.Size(slot.Width, slot.Height));
				panel.Arrange(slot);

				var frame = translated.Frame;
				Assert.Equal(60d, vertical ? frame.Bottom : frame.Right);
				var nativeChild = Assert.IsType<LayoutPanel>(translated.Handler!.PlatformView);
				double NativeStart()
				{
					var origin = nativeChild.TransformToVisual(panel).TransformPoint(new global::Windows.Foundation.Point(0, 0));
					return vertical ? origin.Y : origin.X;
				}

				Assert.Equal(80d, NativeStart());
				var clip = Assert.IsType<Microsoft.UI.Xaml.Media.RectangleGeometry>(panel.Clip);
				Assert.Equal(vertical
					? new global::Windows.Foundation.Rect(0, 0, 80, 100)
					: new global::Windows.Foundation.Rect(0, 0, 100, 80), clip.Rect);

				if (vertical)
					translated.TranslationY = -60;
				else
					translated.TranslationX = -60;

				Assert.Equal(frame, translated.Frame);
				Assert.Equal(-20d, NativeStart());
				Assert.Equal(vertical
					? new global::Windows.Foundation.Rect(0, -20, 80, 80)
					: new global::Windows.Foundation.Rect(-20, 0, 80, 80), clip.Rect);

				translated.TranslationX = 0;
				translated.TranslationY = 0;
				Assert.Equal(40d, NativeStart());
				Assert.Equal(slot, clip.Rect);

				stack.IsClippedToBounds = true;
				panel.Arrange(slot);
				if (vertical)
					translated.TranslationY = 40;
				else
					translated.TranslationX = 40;

				Assert.Equal(80d, NativeStart());
				Assert.Equal(slot, Assert.IsType<Microsoft.UI.Xaml.Media.RectangleGeometry>(panel.Clip).Rect);
			});
		}

		[Theory]
		[InlineData(StackOrientation.Vertical)]
		[InlineData(StackOrientation.Horizontal)]
		public async Task TranslatedStackDescendantIsNotClippedWithoutOptIn(StackOrientation orientation)
		{
			using var clipping = new AutomaticStackClippingScope(enabled: false);
			SetupLayoutBuilder();

			bool vertical = orientation == StackOrientation.Vertical;
			var overflowing = new Grid
			{
				WidthRequest = vertical ? 120 : 40,
				HeightRequest = vertical ? 40 : 120,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start
			};
			var translated = new Grid
			{
				WidthRequest = 20,
				HeightRequest = 20,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start
			};
			var outer = new Grid
			{
				WidthRequest = 20,
				HeightRequest = 20,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				Children = { translated }
			};
			var stack = new StackLayout
			{
				Orientation = orientation,
				WidthRequest = vertical ? 80 : -1,
				HeightRequest = vertical ? -1 : 80,
				IsClippedToBounds = false,
				Children = { overflowing, outer }
			};

			var handler = await CreateHandlerAsync<LayoutHandler>(stack);
			await InvokeOnMainThreadAsync(() =>
			{
				var panel = handler.PlatformView;
				var slot = new global::Windows.Foundation.Rect(0, 0, vertical ? 80 : 60, vertical ? 60 : 80);
				panel.Measure(new global::Windows.Foundation.Size(slot.Width, slot.Height));
				panel.Arrange(slot);
				Assert.True(vertical ? overflowing.Frame.Right > slot.Width : overflowing.Frame.Bottom > slot.Height);
				Assert.Null(panel.Clip);

				if (vertical)
					translated.TranslationY = 40;
				else
					translated.TranslationX = 40;

				var nativeChild = Assert.IsType<LayoutPanel>(translated.Handler!.PlatformView);
				var origin = nativeChild.TransformToVisual(panel).TransformPoint(new global::Windows.Foundation.Point(0, 0));
				Assert.Equal(80d, vertical ? origin.Y : origin.X);
				Assert.Null(panel.Clip);

				stack.IsClippedToBounds = true;
				panel.Arrange(slot);
				Assert.Equal(slot, Assert.IsType<Microsoft.UI.Xaml.Media.RectangleGeometry>(panel.Clip).Rect);
			});
		}

		[Theory]
		[InlineData(StackOrientation.Vertical)]
		[InlineData(StackOrientation.Horizontal)]
		public async Task ExplicitlySizedStackDoesNotClipNegativeMarginOverlap(StackOrientation orientation)
		{
			using var clipping = new AutomaticStackClippingScope();
			SetupLayoutBuilder();

			bool vertical = orientation == StackOrientation.Vertical;
			var child = new Grid
			{
				HeightRequest = 40,
				WidthRequest = 40,
				VerticalOptions = LayoutOptions.Start,
				HorizontalOptions = LayoutOptions.Start,
				Margin = vertical ? new Thickness(0, -10, 0, 0) : new Thickness(-10, 0, 0, 0)
			};
			var stack = new StackLayout
			{
				Orientation = orientation,
				HeightRequest = vertical ? 80 : -1,
				WidthRequest = vertical ? -1 : 80,
				IsClippedToBounds = false,
				Children = { child }
			};

			var handler = await CreateHandlerAsync<LayoutHandler>(stack);
			await InvokeOnMainThreadAsync(() =>
			{
				var panel = handler.PlatformView;
				var slot = new global::Windows.Foundation.Rect(0, 0, 80, 80);
				panel.Measure(new global::Windows.Foundation.Size(slot.Width, slot.Height));
				panel.Arrange(slot);

				Assert.Equal(-10d, vertical ? child.Frame.Top : child.Frame.Left);
				Assert.Null(panel.Clip);

				if (vertical)
					child.HeightRequest = 120;
				else
					child.WidthRequest = 120;

				panel.Measure(new global::Windows.Foundation.Size(slot.Width, slot.Height));
				panel.Arrange(slot);

				Assert.True((vertical ? child.Frame.Bottom : child.Frame.Right) > 80);
				Assert.NotNull(panel.Clip);

				if (vertical)
					child.HeightRequest = 40;
				else
					child.WidthRequest = 40;
				stack.IsClippedToBounds = true;

				panel.Measure(new global::Windows.Foundation.Size(slot.Width, slot.Height));
				panel.Arrange(slot);

				Assert.Equal(30d, vertical ? child.Frame.Bottom : child.Frame.Right);
				Assert.NotNull(panel.Clip);
			});
		}

		[Theory]
		[InlineData(StackOrientation.Vertical)]
		[InlineData(StackOrientation.Horizontal)]
		public async Task ExplicitlySizedStackDoesNotClipNegativePaddingOrInheritedMargin(StackOrientation orientation)
		{
			using var clipping = new AutomaticStackClippingScope();
			SetupLayoutBuilder();

			bool vertical = orientation == StackOrientation.Vertical;
			var first = new Grid
			{
				HeightRequest = 20,
				WidthRequest = 20,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start
			};
			var second = new Grid
			{
				HeightRequest = 40,
				WidthRequest = 40,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start
			};
			var stack = new StackLayout
			{
				Orientation = orientation,
				HeightRequest = vertical ? 80 : -1,
				WidthRequest = vertical ? -1 : 80,
				Padding = vertical ? new Thickness(0, -10, 0, 0) : new Thickness(-10, 0, 0, 0),
				Children = { first, second }
			};

			var handler = await CreateHandlerAsync<LayoutHandler>(stack);
			await InvokeOnMainThreadAsync(() =>
			{
				var panel = handler.PlatformView;
				void Arrange()
				{
					panel.Measure(new global::Windows.Foundation.Size(80, 80));
					panel.Arrange(new global::Windows.Foundation.Rect(0, 0, 80, 80));
				}

				Arrange();
				Assert.Equal(-10d, vertical ? first.Frame.Top : first.Frame.Left);
				Assert.Null(panel.Clip);

				stack.Padding = new Thickness(0);
				first.Margin = vertical ? new Thickness(0, 0, 0, -40) : new Thickness(0, 0, -40, 0);
				Arrange();
				Assert.Equal(-20d, vertical ? second.Frame.Top : second.Frame.Left);
				Assert.Null(panel.Clip);

				if (vertical)
					second.HeightRequest = 120;
				else
					second.WidthRequest = 120;
				Arrange();
				Assert.Equal(100d, vertical ? second.Frame.Bottom : second.Frame.Right);
				Assert.NotNull(panel.Clip);

				first.Margin = new Thickness(0);
				stack.Spacing = -60;
				stack.Padding = vertical ? new Thickness(0, 0, 0, 20) : new Thickness(0, 0, 20, 0);

				Arrange();
				Assert.Equal(-40d, vertical ? second.Frame.Top : second.Frame.Left);
				Assert.Equal(80d, vertical ? second.Frame.Bottom : second.Frame.Right);
				Assert.Null(panel.Clip);

				if (vertical)
					second.HeightRequest = 121;
				else
					second.WidthRequest = 121;
				Arrange();
				Assert.Equal(-40d, vertical ? second.Frame.Top : second.Frame.Left);
				Assert.Equal(81d, vertical ? second.Frame.Bottom : second.Frame.Right);
				Assert.NotNull(panel.Clip);
			});
		}

		[Fact]
		public async Task WrappedLabelDoesNotRenderOverStackSibling()
		{
			using var clipping = new AutomaticStackClippingScope();
			SetupLayoutBuilder();

			var label = new Label
			{
				Text = "MAUI controls can be displayed as the root view or added dynamically at runtime. " +
					"This text wraps across several lines and needs more space than the stack provides.",
				TextColor = Colors.Red,
				FontSize = 24,
				LineBreakMode = LineBreakMode.WordWrap
			};
			var stack = new StackLayout
			{
				HeightRequest = 80,
				IsClippedToBounds = false,
				BackgroundColor = Colors.LightPink,
				// Keep the sibling's background from hiding leaked text.
				ZIndex = 1,
				Children = { label }
			};
			var sibling = new Grid { HeightRequest = 80, BackgroundColor = Colors.White };
			var root = new VerticalStackLayout
			{
				WidthRequest = 200,
				HeightRequest = 160,
				Children = { stack, sibling }
			};

			await AttachAndRun(root, async (LayoutHandler handler) =>
			{
				using var bitmap = await handler.PlatformView.ToBitmap(MauiContext);
				Assert.True(label.Height > stack.Height);
				await bitmap.AssertContainsColor(Colors.Red,
					rect => new RectF(0, 0, rect.Width, rect.Height / 2));
				await bitmap.AssertDoesNotContainColor(Colors.Red,
					rect => new RectF(0, rect.Height / 2 + 1, rect.Width, rect.Height / 2 - 1));
			});
		}

		[Theory]
		[InlineData(true, false, 1098)]
		[InlineData(false, true, 1110)]
		[InlineData(true, true, 1110)]
		public async Task ChangingGridColumnsAndChildGridSpanUpdatesNativeBounds(bool changeWidth, bool changeSpan, double expandedWidth)
		{
			SetupLayoutBuilder();

			var root = new Grid
			{
				ColumnDefinitions = new ColumnDefinitionCollection(
					new ColumnDefinition(330),
					new ColumnDefinition(GridLength.Star),
					new ColumnDefinition(390)),
				ColumnSpacing = 12,
				Padding = 12,
				WidthRequest = 1476,
				HeightRequest = 300
			};
			var main = new Grid();
			root.Add(main, 1);

			await AttachAndRun(root, async (LayoutHandler handler) =>
			{
				var nativeMain = main.ToPlatform(MauiContext);
				Assert.Equal(708, nativeMain.ActualWidth, 0.5);

				for (int i = 0; i < 3; i++)
				{
					if (changeWidth)
						root.ColumnDefinitions[2].Width = 0;
					if (changeSpan)
						Grid.SetColumnSpan(main, 2);

					await AssertionExtensions.AssertEventually(() => Math.Abs(nativeMain.ActualWidth - expandedWidth) < 0.5);
					Assert.Equal(expandedWidth, main.Width, 0.5);
					var position = nativeMain.TransformToVisual(handler.PlatformView)
						.TransformPoint(new global::Windows.Foundation.Point());
					Assert.Equal(354, position.X, 0.5);
					Assert.Equal(12, position.Y, 0.5);

					if (changeWidth)
						root.ColumnDefinitions[2].Width = 390;
					if (changeSpan)
						Grid.SetColumnSpan(main, 1);

					await AssertionExtensions.AssertEventually(() => Math.Abs(nativeMain.ActualWidth - 708) < 0.5);
					Assert.Equal(708, main.Width, 0.5);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task InputTransparentLayoutContainerRemainsHitTestVisible(bool cascadeInputTransparent)
		{
			SetupLayoutBuilder();

			var button = new Button();
			var grid = new Grid
			{
				CascadeInputTransparent = cascadeInputTransparent,
				Clip = new EllipseGeometry(new Point(50, 50), 50, 50),
				HeightRequest = 100,
				InputTransparent = true,
				WidthRequest = 100
			};
			grid.Add(button);

			await AttachAndRun(grid, (LayoutHandler handler) =>
			{
				var container = Assert.IsType<WrapperView>(handler.ContainerView);
				var buttonHandler = Assert.IsType<ButtonHandler>(button.Handler);

				Assert.True(container.IsHitTestVisible);
				Assert.Equal(!cascadeInputTransparent, buttonHandler.PlatformView.IsHitTestVisible);

				grid.InputTransparent = false;
				Assert.True(container.IsHitTestVisible);
				Assert.True(buttonHandler.PlatformView.IsHitTestVisible);

				grid.InputTransparent = true;
				Assert.True(container.IsHitTestVisible);
				Assert.Equal(!cascadeInputTransparent, buttonHandler.PlatformView.IsHitTestVisible);
			});
		}

		[Fact(DisplayName = "LayoutPanel creates a MauiLayoutAutomationPeer")]
		public async Task LayoutPanelCreatesMauiLayoutAutomationPeer()
		{
			SetupLayoutBuilder();

			var grid = new Grid();

			await AttachAndRun(grid, (LayoutHandler handler) =>
			{
				var peer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);
				Assert.IsType<MauiLayoutAutomationPeer>(peer);
			});
		}

		[Fact(DisplayName = "LayoutPanel AutomationPeer default control type is Custom with lowercase class name as localized type")]
		public async Task LayoutPanelAutomationPeerDefaultControlTypeIsCustom()
		{
			SetupLayoutBuilder();

			var grid = new Grid();

			await AttachAndRun(grid, (LayoutHandler handler) =>
			{
				var peer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);
				Assert.Equal(AutomationControlType.Custom, peer.GetAutomationControlType());
				// UIA spec requires Custom elements to have a non-empty LocalizedControlType.
				// For anonymous layouts, we return the lowercase cross-platform type name.
				Assert.Equal("grid", peer.GetLocalizedControlType());
			});
		}

		[Theory(DisplayName = "LayoutPanel class name reflects cross-platform layout type")]
		[InlineData(typeof(Grid), "Grid")]
		[InlineData(typeof(VerticalStackLayout), "VerticalStackLayout")]
		[InlineData(typeof(HorizontalStackLayout), "HorizontalStackLayout")]
		[InlineData(typeof(AbsoluteLayout), "AbsoluteLayout")]
		[InlineData(typeof(FlexLayout), "FlexLayout")]
		[InlineData(typeof(StackLayout), "StackLayout")]
		public async Task LayoutPanelClassNameReflectsCrossPlatformType(Type layoutType, string expectedClassName)
		{
			SetupLayoutBuilder();

			var layout = (Layout)Activator.CreateInstance(layoutType)!;

			// FlexLayout._root is only initialized when it has a MAUI parent.
			// Wrap it in a VerticalStackLayout so OnParentSet() fires before layout runs.
			Layout root = layout is FlexLayout
				? new VerticalStackLayout { layout }
				: layout;

			await AttachAndRun(root, (LayoutHandler handler) =>
			{
				// For FlexLayout, find the inner FlexLayout's platform view via its handler
				var targetView = layout is FlexLayout
					? (layout.Handler as LayoutHandler)?.PlatformView ?? handler.PlatformView
					: handler.PlatformView;

				var peer = FrameworkElementAutomationPeer.CreatePeerForElement(targetView);
				Assert.Equal(expectedClassName, peer.GetClassName());
			});
		}

		[Theory(DisplayName = "LayoutPanel AutomationId is exposed via the automation peer")]
		[InlineData(true)]
		[InlineData(false)]
		public async Task LayoutPanelAutomationIdIsExposedViaPeer(bool hasAutomationId)
		{
			SetupLayoutBuilder();

			var grid = new Grid();
			if (hasAutomationId)
				grid.AutomationId = "TestGrid";

			await AttachAndRun(grid, (LayoutHandler handler) =>
			{
				var peer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);
				var expected = hasAutomationId ? "TestGrid" : string.Empty;
				Assert.Equal(expected, peer.GetAutomationId());
			});
		}

		[Fact(DisplayName = "LayoutPanel AutomationPeer is not keyboard focusable")]
		public async Task LayoutPanelAutomationPeerIsNotKeyboardFocusable()
		{
			SetupLayoutBuilder();

			var grid = new Grid();

			await AttachAndRun(grid, (LayoutHandler handler) =>
			{
				var peer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);
				Assert.False(peer.IsKeyboardFocusable());
			});
		}

		[Fact(DisplayName = "LayoutPanel without automation signals is excluded from Control and Content views")]
		public async Task LayoutPanelWithoutAutomationSignalsIsExcludedFromControlAndContentViews()
		{
			SetupLayoutBuilder();

			var grid = new Grid();

			await AttachAndRun(grid, (LayoutHandler handler) =>
			{
				var peer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);
				Assert.False(peer.IsControlElement());
				Assert.False(peer.IsContentElement());
			});
		}

		[Fact(DisplayName = "LayoutPanel with AutomationId is included in Control view only")]
		public async Task LayoutPanelWithAutomationIdIsIncludedInControlViewOnly()
		{
			SetupLayoutBuilder();

			var grid = new Grid { AutomationId = "TestGrid" };

			await AttachAndRun(grid, (LayoutHandler handler) =>
			{
				var peer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);

				Assert.Equal("TestGrid", peer.GetAutomationId());
				Assert.True(peer.IsControlElement());
				Assert.False(peer.IsContentElement());
				Assert.Equal(AutomationControlType.Custom, peer.GetAutomationControlType());
				// UIA spec requires Custom elements to have a non-empty LocalizedControlType.
				Assert.Equal("grid", peer.GetLocalizedControlType());
			});
		}

		[Fact(DisplayName = "LayoutPanel opts into Control view when AutomationProperties.IsInAccessibleTree is true")]
		public async Task LayoutPanelOptsIntoControlViewViaIsInAccessibleTree()
		{
			SetupLayoutBuilder();

			var grid = new Grid();
			AutomationProperties.SetIsInAccessibleTree(grid, true);

			await AttachAndRun(grid, (LayoutHandler handler) =>
			{
				var peer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);
				Assert.True(peer.IsControlElement());
				Assert.True(peer.IsContentElement());
				Assert.Equal(AutomationControlType.Pane, peer.GetAutomationControlType());
			});
		}

		[Fact(DisplayName = "LayoutPanel opts into Control view when SemanticProperties.Description is set")]
		public async Task LayoutPanelOptsIntoControlViewWhenDescriptionIsSet()
		{
			SetupLayoutBuilder();

			var grid = new Grid();
			SemanticProperties.SetDescription(grid, "Welcome card");

			await AttachAndRun(grid, (LayoutHandler handler) =>
			{
				var peer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);
				Assert.True(peer.IsControlElement());
				Assert.Equal(AutomationControlType.Pane, peer.GetAutomationControlType());
			});
		}

		[Fact(DisplayName = "LayoutPanel opts into Control view when SemanticProperties.Hint is set")]
		public async Task LayoutPanelOptsIntoControlViewWhenHintIsSet()
		{
			SetupLayoutBuilder();

			var grid = new Grid();
			SemanticProperties.SetHint(grid, "Contains welcome card actions");

			await AttachAndRun(grid, (LayoutHandler handler) =>
			{
				var peer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);
				Assert.True(peer.IsControlElement());
				Assert.Equal(AutomationControlType.Pane, peer.GetAutomationControlType());
			});
		}

		[Fact(DisplayName = "LayoutPanel explicit accessible-tree opt out overrides AutomationId and SemanticProperties.Description")]
		public async Task LayoutPanelAccessibleTreeOptOutOverridesAutomationIdAndDescription()
		{
			SetupLayoutBuilder();

			var grid = new Grid { AutomationId = "TestGrid" };
			SemanticProperties.SetDescription(grid, "Welcome card");
			AutomationProperties.SetIsInAccessibleTree(grid, false);

			await AttachAndRun(grid, (LayoutHandler handler) =>
			{
				var peer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);
				Assert.Equal("TestGrid", peer.GetAutomationId());
				Assert.False(peer.IsControlElement());
				Assert.False(peer.IsContentElement());
			});
		}

		[Fact(DisplayName = "LayoutPanel ignores whitespace-only SemanticProperties.Description")]
		public async Task LayoutPanelDoesNotOptIntoControlViewWhenDescriptionIsWhitespace()
		{
			SetupLayoutBuilder();

			var grid = new Grid();
			SemanticProperties.SetDescription(grid, "   ");

			await AttachAndRun(grid, (LayoutHandler handler) =>
			{
				var peer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);
				Assert.False(peer.IsControlElement());
			});
		}

		[Fact(DisplayName = "LayoutPanel ignores whitespace-only SemanticProperties.Hint")]
		public async Task LayoutPanelDoesNotOptIntoControlViewWhenHintIsWhitespace()
		{
			SetupLayoutBuilder();

			var grid = new Grid();
			SemanticProperties.SetHint(grid, "   ");

			await AttachAndRun(grid, (LayoutHandler handler) =>
			{
				var peer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);
				Assert.False(peer.IsControlElement());
			});
		}

		[Fact(DisplayName = "LayoutPanel AutomationId is exposed via the peer when set at runtime")]
		public async Task LayoutPanelAutomationPeerUpdatesWhenAutomationIdChangesAtRuntime()
		{
			SetupLayoutBuilder();

			var grid = new Grid();

			await AttachAndRun(grid, (LayoutHandler handler) =>
			{
				var peer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);

				// Initially no AutomationId.
				Assert.Equal(string.Empty, peer.GetAutomationId());

				// Set AutomationId at runtime -- peer should reflect the new value.
				// Note: MAUI AutomationId is write-once (Element.cs enforces this),
				// so we can only test the transition from unset -> set, not set -> cleared.
				grid.AutomationId = "DynamicGrid";
				Assert.Equal("DynamicGrid", peer.GetAutomationId());
			});
		}
	}
}
