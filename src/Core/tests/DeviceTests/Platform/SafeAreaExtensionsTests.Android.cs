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

		[Fact]
		public Task RealScreenSizeMatchesDisplayMetrics() =>
			InvokeOnMainThreadAsync(() =>
			{
				var context = MauiProgram.DefaultContext;
				var display = context.GetActivity()?.WindowManager?.DefaultDisplay;
				Assert.NotNull(display);
				using var expected = new DisplayMetrics();
#pragma warning disable CA1422 // Compare with the native API that provides the full display size.
				display.GetRealMetrics(expected);
#pragma warning restore CA1422

				var actual = SafeAreaExtensions.GetRealScreenSize(context);
				Assert.NotNull(actual);
				Assert.Equal((expected.WidthPixels, expected.HeightPixels), actual.Value);
			});

		[Fact]
		public Task RealScreenSizeIsNullWithoutAWindowManager() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var context = new NoWindowServiceContext(MauiProgram.DefaultContext);

				Assert.Null(SafeAreaExtensions.GetRealScreenSize(context));
			});

		[Fact]
		public Task RealScreenSizeThrowsWhenTheWindowServiceIsNotAWindowManager() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var context = new NonWindowManagerWindowServiceContext(MauiProgram.DefaultContext);

				Assert.Throws<InvalidCastException>(() => SafeAreaExtensions.GetRealScreenSize(context));
			});

		[Theory]
		[InlineData(0, true, TopInset, false)]
		[InlineData(1, true, TopInset, false)]
		[InlineData(TopInset - 1, true, TopInset, false)]
		[InlineData(TopInset, true, TopInset, false)]
		[InlineData(TopInset + 1, true, TopInset, false)]
		[InlineData(1, false, 0, false)]
		[InlineData(1, false, 0, true)]
		public async Task TopInsetRetainedOnlyForFullHeightTransitions(int offset, bool fullHeight, int expectedTopInset, bool useNewContext)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var activityContext = MauiProgram.DefaultContext;
				using var newContext = useNewContext
					? activityContext.CreateConfigurationContext(activityContext.Resources.Configuration)
					: null;
				var context = newContext ?? activityContext;
				// Keep the new context's window-service peer alive while insets are applied.
				using var windowService = useNewContext ? context.GetSystemService(Context.WindowService) : null;
				if (useNewContext)
					Assert.NotNull(windowService);
				var (screenWidth, screenHeight) = GetScreenSize(activityContext);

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

		const int ImeBottom = 800;

		[Fact]
		public async Task SettledDispatchSharesScreenSizeOnlyWithinTheCurrentLooperTurn()
		{
			using var context = new WindowServiceCountingContext(MauiProgram.DefaultContext);
			using var listener = new MauiWindowInsetListener();
			using var parent = new FrameLayout(context);
			using var first = new PositionedView(context, 0);
			using var second = new PositionedView(context, 0);
			using var systemBars = AInsets.Of(0, TopInset, 0, 40);
			using var builder = new WindowInsetsCompat.Builder();
			using var insets = builder.SetInsets(WindowInsetsCompat.Type.SystemBars(), systemBars).Build();
			var initialReads = 0;

			void Apply(AView view)
			{
				using var remaining = SafeAreaExtensions.ApplyAdjustedSafeAreaInsetsPx(insets, new SafeAreaLayoutStub(), context, view);
				Assert.Equal(TopInset, view.PaddingTop);
			}

			try
			{
				await InvokeOnMainThreadAsync(() =>
				{
					listener.RegisterView(parent);
					parent.AddView(first);
					parent.AddView(second);
					var (width, height) = GetScreenSize(context);
					first.Layout(0, 0, width, height);
					second.Layout(0, 0, width, height);
					Assert.Same(listener, MauiWindowInsetListener.FindListenerForView(first));

					initialReads = context.WindowServiceReads;
					Apply(first);
					Apply(second);
					Assert.Equal(initialReads + 1, context.WindowServiceReads);
				});

				// The next main-looper turn is a new dispatch and must re-read the display.
				await InvokeOnMainThreadAsync(() =>
				{
					Apply(first);
					Assert.Equal(initialReads + 2, context.WindowServiceReads);
				});
			}
			finally
			{
				await InvokeOnMainThreadAsync(() =>
				{
					MauiWindowInsetListener.UnregisterView(parent);
					listener.ResetAllViews();
					parent.RemoveAllViews();
				});
			}
		}

		[Fact]
		public async Task ImeProgressSharesScreenSizeOnlyWithinTheCurrentFrame()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				const int restingBottom = 40;
				const int gap = 10;
				using var context = new WindowServiceCountingContext(MauiProgram.DefaultContext);
				var (width, height) = GetScreenSize(context);
				using var windowParams = new WindowManagerLayoutParams { SoftInputMode = SoftInput.AdjustNothing };
				using var container = new PositionedView(context, 0)
				{
					CrossPlatformLayout = new SafeAreaLayoutStub { Regions = SafeAreaRegions.All },
					LayoutParameters = windowParams
				};
				using var softInput = new PositionedView(context, -gap)
				{
					CrossPlatformLayout = new SafeAreaLayoutStub { Regions = SafeAreaRegions.SoftInput },
					LayoutParameters = windowParams
				};
				container.Layout(0, 0, width, height);
				softInput.Layout(0, 0, width, height);

				using var listener = new MauiWindowInsetListener();
				using var animation = new WindowInsetsAnimationCompat(WindowInsetsCompat.Type.Ime(), null, 250);
				using var first = CreateFrame(restingBottom, 20);
				using var second = CreateFrame(restingBottom, 30);
				using var third = CreateFrame(restingBottom + 10, 20);

				listener.OnPrepare(animation);
				listener.OnApplyWindowInsets(container, first);
				listener.OnApplyWindowInsets(softInput, first);
				var animations = new[] { animation };
				var initialReads = context.WindowServiceReads;
				listener.OnProgress(first, animations);
				Assert.Equal(restingBottom, container.PaddingBottom);
				Assert.Equal(20 - gap, softInput.PaddingBottom);
				Assert.Equal(initialReads + 1, context.WindowServiceReads);

				listener.OnProgress(second, animations);
				Assert.Equal(30, container.PaddingBottom);
				Assert.Equal(30 - gap, softInput.PaddingBottom);
				Assert.Equal(initialReads + 2, context.WindowServiceReads);

				listener.OnProgress(third, animations);
				Assert.Equal(restingBottom + 10, container.PaddingBottom);
				Assert.Equal(20 - gap, softInput.PaddingBottom);
				Assert.Equal(initialReads + 3, context.WindowServiceReads);
			});
		}

		static WindowInsetsCompat CreateFrame(int containerBottom, int keyboardBottom)
		{
			using var bars = AInsets.Of(0, 0, 0, containerBottom);
			using var ime = AInsets.Of(0, 0, 0, keyboardBottom);
			using var builder = new WindowInsetsCompat.Builder();
			var frame = builder
				.SetInsets(WindowInsetsCompat.Type.SystemBars(), bars)
				.SetInsets(WindowInsetsCompat.Type.Ime(), ime)
				.Build();
			Assert.Equal(keyboardBottom, frame.GetInsets(WindowInsetsCompat.Type.Ime()).Bottom);
			return frame;
		}

		[Theory]
		[InlineData(0, ImeBottom, false)]
		[InlineData(200, ImeBottom - 200, false)]
		[InlineData(ImeBottom + 100, 0, false)]
		[InlineData(200, ImeBottom - 200, true)]
		public async Task AnimatedSoftInputInsetCoversOnlyTheKeyboardOverlap(int gapToScreenBottom, int expectedBottomInset, bool useNewContext)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var activityContext = MauiProgram.DefaultContext;
				using var newContext = useNewContext
					? activityContext.CreateConfigurationContext(activityContext.Resources.Configuration)
					: null;
				var context = newContext ?? activityContext;
				using var windowService = useNewContext ? context.GetSystemService(Context.WindowService) : null;
				if (useNewContext)
					Assert.NotNull(windowService);
				var (screenWidth, screenHeight) = GetScreenSize(activityContext);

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
				var frame = new SafeAreaExtensions.AnimatedSoftInputInsets(insets, insets.GetInsets(WindowInsetsCompat.Type.Ime())?.Bottom ?? 0, isImeOpening: true);
				var padded = SafeAreaExtensions.ApplyAnimatedSoftInputInsetsPx(
					ref frame, new SafeAreaLayoutStub { Regions = SafeAreaRegions.SoftInput }, context, view);

				Assert.Equal(expectedBottomInset, view.PaddingBottom);
				Assert.Equal(expectedBottomInset > 0, padded);
			});
		}

		internal static (int Width, int Height) GetScreenSize(Context context)
		{
			var windowManager = context.GetActivity()?.WindowManager;
			Assert.NotNull(windowManager);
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

		class PositionedView : AView, ICrossPlatformLayoutBacking
		{
			readonly int _top;

			public ICrossPlatformLayout CrossPlatformLayout { get; set; }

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

		class NoWindowServiceContext(Context context) : ContextWrapper(context)
		{
			public override Java.Lang.Object GetSystemService(string name) =>
				name == WindowService ? null : base.GetSystemService(name);
		}

		class NonWindowManagerWindowServiceContext(Context context) : ContextWrapper(context)
		{
			public override Java.Lang.Object GetSystemService(string name) =>
				name == WindowService ? new Java.Lang.String("not a window manager") : base.GetSystemService(name);
		}

		class WindowServiceCountingContext(Context context) : ContextWrapper(context)
		{
			public int WindowServiceReads { get; private set; }

			public override Java.Lang.Object GetSystemService(string name)
			{
				if (name == WindowService)
				{
					WindowServiceReads++;
				}

				return base.GetSystemService(name);
			}
		}
	}
}
