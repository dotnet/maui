using System;
using System.Threading.Tasks;
using Android.Content;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.Core.View;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Platform;
using Xunit;
using AInsets = AndroidX.Core.Graphics.Insets;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Layout)]
	public class SafeAreaExtensionsTests : TestBase
	{
		const int TopInset = 100;

		[Theory]
		[InlineData(0, true, TopInset)]
		[InlineData(1, true, TopInset)]
		[InlineData(TopInset - 1, true, TopInset)]
		[InlineData(TopInset, true, TopInset)]
		[InlineData(TopInset + 1, true, TopInset)]
		[InlineData(1, false, 0)]
		public async Task TopInsetRetainedOnlyForFullHeightTransitions(int offset, bool fullHeight, int expectedTopInset)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var context = MauiProgram.DefaultContext;
				var (screenWidth, screenHeight) = GetScreenSize(context);

				var height = fullHeight ? screenHeight : screenHeight / 2;
				var top = fullHeight ? offset : screenHeight - height + offset;
				using var view = new PositionedView(context, top);
				view.Layout(0, 0, screenWidth, height);

				using var builder = new WindowInsetsCompat.Builder();
				using var systemBars = AInsets.Of(0, TopInset, 0, 40);
				using var insets = builder
					.SetInsets(WindowInsetsCompat.Type.SystemBars(), systemBars)
					.Build();
				using var remainingInsets = SafeAreaExtensions.ApplyAdjustedSafeAreaInsetsPx(
					insets, new SafeAreaLayoutStub(), context, view);

				Assert.Equal(expectedTopInset, view.PaddingTop);
				Assert.NotNull(remainingInsets);
				using var remainingSystemBars = remainingInsets.GetInsets(WindowInsetsCompat.Type.SystemBars());
				Assert.Equal(expectedTopInset > 0 ? 0 : TopInset, remainingSystemBars.Top);
			});
		}

		[Fact]
		public async Task SoftInputDoesNotApplySystemBarInsets()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var context = MauiProgram.DefaultContext;
				var (screenWidth, screenHeight) = GetScreenSize(context);
				using var view = new PositionedView(context, 0);
				view.Layout(0, 0, screenWidth, screenHeight);

				using var builder = new WindowInsetsCompat.Builder();
				using var systemBars = AInsets.Of(30, TopInset, 50, 40);
				using var insets = builder
					.SetInsets(WindowInsetsCompat.Type.SystemBars(), systemBars)
					.Build();
				using var remainingInsets = SafeAreaExtensions.ApplyAdjustedSafeAreaInsetsPx(
					insets, new SafeAreaLayoutStub { Regions = SafeAreaRegions.SoftInput }, context, view);

				Assert.Equal(0, view.PaddingLeft);
				Assert.Equal(0, view.PaddingTop);
				Assert.Equal(0, view.PaddingRight);
				Assert.Equal(0, view.PaddingBottom);
			});
		}

		const int ImeBottom = 800;

		[Theory]
		[InlineData(0, ImeBottom)]
		[InlineData(200, ImeBottom - 200)]
		[InlineData(ImeBottom + 100, 0)]
		public async Task AnimatedSoftInputInsetCoversOnlyTheKeyboardOverlap(int gapToScreenBottom, int expectedBottomInset)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var context = MauiProgram.DefaultContext;
				var (screenWidth, screenHeight) = GetScreenSize(context);

				// Keep a laid-out view even when the bottom gap exceeds the screen height.
				using var view = new PositionedView(context, -gapToScreenBottom);
				view.Layout(0, 0, screenWidth, screenHeight);
				var viewLocation = new int[2];
				view.GetLocationOnScreen(viewLocation);
				Assert.True(view.Height > 0);
				Assert.Equal(gapToScreenBottom, screenHeight - (viewLocation[1] + view.Height));

				using var builder = new WindowInsetsCompat.Builder();
				using var ime = AInsets.Of(0, 0, 0, ImeBottom);
				using var insets = builder
					.SetInsets(WindowInsetsCompat.Type.Ime(), ime)
					.Build();
				var padded = SafeAreaExtensions.ApplyAnimatedSoftInputInsetsPx(
					insets, new SafeAreaLayoutStub { Regions = SafeAreaRegions.SoftInput }, context, view, isImeOpening: true);

				Assert.Equal(expectedBottomInset, view.PaddingBottom);
				Assert.Equal(expectedBottomInset > 0, padded);
			});
		}

		[Theory]
		[InlineData(0)]
		[InlineData(100)]
		public async Task AnimatedAndSettledImeInsetsUseTheSameWindowFrame(int gapToWindowBottom)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				const int windowTop = 50;
				const int gapToScreenBottom = 200;
				var context = MauiProgram.DefaultContext;
				var (screenWidth, screenHeight) = GetScreenSize(context);
				var windowHeight = screenHeight - windowTop - gapToScreenBottom;
				using var window = new FrameLayout(context);
				using var view = new WindowedView(context, windowLeftOnScreen: 0, windowTopOnScreen: windowTop);
				window.AddView(view);
				window.Layout(0, 0, screenWidth, windowHeight);
				view.Layout(0, 0, screenWidth, windowHeight - gapToWindowBottom);
				Assert.True(view.Height > 0);
				var viewLocation = new int[2];
				view.GetLocationOnScreen(viewLocation);
				Assert.Equal(gapToScreenBottom + gapToWindowBottom, screenHeight - (viewLocation[1] + view.Height));

				using var builder = new WindowInsetsCompat.Builder();
				using var ime = AInsets.Of(0, 0, 0, ImeBottom);
				using var insets = builder.SetInsets(WindowInsetsCompat.Type.Ime(), ime).Build();
				var layout = new SafeAreaLayoutStub { Regions = SafeAreaRegions.SoftInput };
				var expectedBottomInset = ImeBottom - gapToWindowBottom;

				Assert.True(SafeAreaExtensions.ApplyAnimatedSoftInputInsetsPx(insets, layout, context, view, isImeOpening: true));
				Assert.Equal(expectedBottomInset, view.PaddingBottom);

				using var remainingInsets = SafeAreaExtensions.ApplyAdjustedSafeAreaInsetsPx(insets, layout, context, view);
				Assert.Equal(expectedBottomInset, view.PaddingBottom);
			});
		}

		const int CutoutWidth = 80;
		const int NavigationBarOverlap = 50;

		// On Android 14 and earlier a landscape window doesn't extend into the display cutout, so the
		// window starts or ends short of the screen edge, and a navigation bar on the cutout's side
		// only partly overlaps it. The insets are relative to that window, not to the screen.
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task InsetsAreMeasuredAgainstTheWindowWhenItDoesNotCoverTheScreen(bool cutoutOnLeft)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var context = MauiProgram.DefaultContext;
				var (screenWidth, screenHeight) = GetScreenSize(context);
				var windowWidth = screenWidth - CutoutWidth;

				using var window = new FrameLayout(context);
				using var view = new WindowedView(context, windowLeftOnScreen: cutoutOnLeft ? CutoutWidth : 0);
				window.AddView(view);
				window.Layout(0, 0, windowWidth, screenHeight);
				view.Layout(0, 0, windowWidth, screenHeight);

				using var builder = new WindowInsetsCompat.Builder();
				using var systemBars = cutoutOnLeft
					? AInsets.Of(NavigationBarOverlap, 0, 0, 0)
					: AInsets.Of(0, 0, NavigationBarOverlap, 0);
				using var insets = builder
					.SetInsets(WindowInsetsCompat.Type.SystemBars(), systemBars)
					.Build();
				using var remainingInsets = SafeAreaExtensions.ApplyAdjustedSafeAreaInsetsPx(
					insets, new SafeAreaLayoutStub(), context, view);

				Assert.Equal(cutoutOnLeft ? NavigationBarOverlap : 0, view.PaddingLeft);
				Assert.Equal(cutoutOnLeft ? 0 : NavigationBarOverlap, view.PaddingRight);
			});
		}

		static (int Width, int Height) GetScreenSize(Context context)
		{
			// Resolve the typed Java peer before the inset helper calls GetSystemService.
			var windowManager = context.GetActivity()?.WindowManager;
			Assert.NotNull(windowManager);
			Assert.IsAssignableFrom<IWindowManager>(context.GetSystemService(Context.WindowService));
			if (OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				using var windowMetrics = windowManager.MaximumWindowMetrics;
				using var bounds = windowMetrics.Bounds;
				return (bounds.Width(), bounds.Height());
			}

			using var metrics = new DisplayMetrics();
			Assert.NotNull(windowManager.DefaultDisplay);
			windowManager.DefaultDisplay.GetRealMetrics(metrics);
			return (metrics.WidthPixels, metrics.HeightPixels);
		}

		class SafeAreaLayoutStub : LayoutStub, ISafeAreaView2
		{
			public bool HasExplicitSafeAreaEdges => true;

			public Thickness SafeAreaInsets { get; set; }

			public SafeAreaRegions Regions { get; set; } = SafeAreaRegions.Container;

			public SafeAreaRegions GetSafeAreaRegionsForEdge(int edge) => Regions;
		}

		class PositionedView : AView
		{
			readonly int _top;

			public PositionedView(Context context, int top) : base(context)
			{
				_top = top;
			}

			public override void GetLocationOnScreen(int[] outLocation)
			{
				ArgumentNullException.ThrowIfNull(outLocation);
				outLocation[0] = 0;
				outLocation[1] = _top;
			}
		}

		class WindowedView : AView
		{
			readonly int _windowLeftOnScreen;
			readonly int _windowTopOnScreen;

			public WindowedView(Context context, int windowLeftOnScreen, int windowTopOnScreen = 0) : base(context)
			{
				_windowLeftOnScreen = windowLeftOnScreen;
				_windowTopOnScreen = windowTopOnScreen;
			}

			public override void GetLocationOnScreen(int[] outLocation)
			{
				ArgumentNullException.ThrowIfNull(outLocation);
				base.GetLocationInWindow(outLocation);
				outLocation[0] += _windowLeftOnScreen;
				outLocation[1] += _windowTopOnScreen;
			}
		}
	}
}
