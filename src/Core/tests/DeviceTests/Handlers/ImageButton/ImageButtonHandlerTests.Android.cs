#nullable enable annotations

using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Android.Content;
using Android.Content.Res;
using Android.Views;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Collection(Material3FeatureSwitchTestCollection.Name)]
	public partial class ImageButtonHandlerTests
	{
		const string Material3FeatureSwitch = "Microsoft.Maui.RuntimeFeature." + nameof(RuntimeFeature.IsMaterial3Enabled);

		[Fact(DisplayName = "ImageButton uses MauiShapeableImageView with expected activity context")]
		public Task ImageButtonUsesMauiShapeableImageViewWithExpectedActivityContext()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler(new ImageButtonStub());

				var platformView = Assert.IsType<MauiShapeableImageView>(handler.PlatformView);
				Assert.IsNotType<MauiMaterialContextThemeWrapper>(platformView.Context);
				Assert.Same(MauiContext.Context.GetActivity(), platformView.Context.GetActivity());
			});
		}

		[Fact(DisplayName = "MauiShapeableImageView preserves public constructor context behavior")]
		public Task MauiShapeableImageViewPreservesPublicConstructorContextBehavior()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var platformView = new MauiShapeableImageView(MauiContext.Context);

				Assert.Same(MauiContext.Context.GetActivity(), platformView.Context.GetActivity());
				Assert.IsNotType<MauiMaterialContextThemeWrapper>(platformView.Context);
			});
		}

		[Theory(DisplayName = "MauiShapeableImageView uses the requested Material theme")]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task MauiShapeableImageViewUsesRequestedMaterialTheme(bool currentMaterial3, bool requestedMaterial3)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var currentContext = MauiMaterialContextThemeWrapper.Create(MauiContext.Context, currentMaterial3);
				var platformView = new MauiShapeableImageView(currentContext, requestedMaterial3);
				var actualContext = Assert.IsType<MauiMaterialContextThemeWrapper>(platformView.Context);

				Assert.Equal(requestedMaterial3, actualContext.UseMaterial3);
				Assert.Same(MauiContext.Context.GetActivity(), actualContext.GetActivity());

				if (currentMaterial3 == requestedMaterial3)
					Assert.Same(currentContext, actualContext);
				else
					Assert.NotSame(currentContext, actualContext);
			});
		}

		[Theory(DisplayName = "MauiMaterialContextThemeWrapper shares one wrapper per context and theme")]
		[InlineData(false)]
		[InlineData(true)]
		public Task MauiMaterialContextThemeWrapperSharesOneWrapperPerContextAndTheme(bool useMaterial3)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var context = new ConfigurableContext(MauiContext.Context);
				var wrapper = MauiMaterialContextThemeWrapper.Create(context, useMaterial3);

				Assert.Same(wrapper, MauiMaterialContextThemeWrapper.Create(context, useMaterial3));
				Assert.Same(wrapper, MauiMaterialContextThemeWrapper.Create(wrapper, useMaterial3));
				Assert.Equal(useMaterial3, wrapper.UseMaterial3);
				Assert.Same(context, wrapper.BaseContext);

				var otherTheme = MauiMaterialContextThemeWrapper.Create(wrapper, !useMaterial3);
				Assert.NotSame(wrapper, otherTheme);
				Assert.Same(otherTheme, MauiMaterialContextThemeWrapper.Create(context, !useMaterial3));
				Assert.Same(context, otherTheme.BaseContext);

				Assert.NotSame(wrapper, MauiMaterialContextThemeWrapper.Create(new ConfigurableContext(MauiContext.Context), useMaterial3));
			});
		}

		[Theory(DisplayName = "MauiMaterialContextThemeWrapper matches a new wrapper after an in-place configuration change")]
		[InlineData(false)]
		[InlineData(true)]
		public Task MauiMaterialContextThemeWrapperMatchesNewWrapperAfterInPlaceConfigurationChange(bool useMaterial3)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var baseContext = MauiContext.Context!;
				using var configuration = new Configuration(baseContext.Resources!.Configuration);
				// Android shares a ResourcesImpl between Resources with the same configuration, so use a font scale
				// nothing else uses: the in-place update below must only change resources this test owns.
				configuration.FontScale = useMaterial3 ? 1.3579f : 1.2468f;
				var resources = baseContext.CreateConfigurationContext(configuration)!.Resources!;
				var context = new ConfigurableContext(baseContext) { OverrideResources = resources };
				var themeResId = baseContext.Resources.GetIdentifier(
					useMaterial3 ? "Maui.Material3.Theme.Base" : "Maui.MainTheme.Base", "style", baseContext.PackageName);
				Assert.NotEqual(0, themeResId);

				var before = MauiMaterialContextThemeWrapper.Create(context, useMaterial3);
				var beforeColors = ResolveThemeColors(before);
				Assert.Equal(ResolveThemeColors(new ContextThemeWrapper(context, themeResId)), beforeColors);

				// Like a night mode change that the activity handles without being recreated: the same Resources
				// object is updated in place.
				var isNight = (resources.Configuration!.UiMode & UiMode.NightMask) == UiMode.NightYes;
				configuration.UiMode = (configuration.UiMode & ~UiMode.NightMask) | (isNight ? UiMode.NightNo : UiMode.NightYes);
#pragma warning disable CA1422 // Updating a Resources object in place is what Android does for handled configuration changes
				resources.UpdateConfiguration(configuration, resources.DisplayMetrics);
#pragma warning restore CA1422
				Assert.Same(resources, context.Resources);

				var after = MauiMaterialContextThemeWrapper.Create(context, useMaterial3);

				Assert.NotSame(before, after);
				Assert.Same(after, MauiMaterialContextThemeWrapper.Create(context, useMaterial3));
				Assert.Equal(ResolveThemeColors(new ContextThemeWrapper(context, themeResId)), ResolveThemeColors(after));
			});

			static string ResolveThemeColors(Context context)
			{
				var attributes = new[]
				{
					global::Android.Resource.Attribute.ColorBackground,
					global::Android.Resource.Attribute.ColorPrimary,
					global::Android.Resource.Attribute.ColorAccent,
					global::Android.Resource.Attribute.TextColorPrimary,
				};

				var values = new System.Collections.Generic.List<string>();
				foreach (var attribute in attributes)
				{
					using var value = new global::Android.Util.TypedValue();
					Assert.True(context.Theme!.ResolveAttribute(attribute, value, true));
					var color = value.Type >= global::Android.Util.DataType.FirstColorInt && value.Type <= global::Android.Util.DataType.LastColorInt
						? value.Data
						: context.GetColorStateList(value.ResourceId)!.DefaultColor;
					values.Add(color.ToString("X8", System.Globalization.CultureInfo.InvariantCulture));
				}

				return string.Join(",", values);
			}
		}

		[Fact(DisplayName = "MauiMaterialContextThemeWrapper gives each activity its own wrapper and doesn't keep it alive")]
		public async Task MauiMaterialContextThemeWrapperGivesEachActivityItsOwnWrapperAndDoesNotKeepItAlive()
		{
			// MAUI's lifecycle hook makes every new activity the device tests' default context, so restore it.
			var testContext = MauiProgramDefaults.DefaultContext;
			var defaultContextProperty = typeof(MauiProgramDefaults).GetProperty(nameof(MauiProgramDefaults.DefaultContext))!;
			MaterialThemeWrapperTestActivity.Reset();
			await InvokeOnMainThreadAsync(() =>
			{
				var appContext = global::Android.App.Application.Context;
				using var intent = new Intent(appContext, typeof(MaterialThemeWrapperTestActivity));
				intent.AddFlags(ActivityFlags.NewTask);
				appContext.StartActivity(intent);
			});
			WeakReference[] references;
			try
			{
				var activity = await MaterialThemeWrapperTestActivity.Created.Task.WaitAsync(TimeSpan.FromSeconds(10));
				defaultContextProperty.SetValue(null, testContext);

				references = await InvokeOnMainThreadAsync(() => UseWrapperInActivity(testContext, activity));
				await MaterialThemeWrapperTestActivity.Destroyed.Task.WaitAsync(TimeSpan.FromSeconds(10));
			}
			finally
			{
				defaultContextProperty.SetValue(null, testContext);
			}

			// The view holding the shared wrapper (and through it the activity) is still referenced, so the
			// activity must stay alive. This shows the collection check below can see a retained activity.
			Assert.False(await AssertionExtensions.WaitForCollect(references), "The activity was collected while a view still used its wrapper.");
			MaterialThemeWrapperTestActivity.RetainedView = null;

			await AssertionExtensions.WaitForGC(references);
			GC.KeepAlive(testContext);

			[MethodImpl(MethodImplOptions.NoInlining)]
			static WeakReference[] UseWrapperInActivity(Context testContext, WeakReference activityReference)
			{
				var secondActivity = (MaterialThemeWrapperTestActivity)activityReference.Target!;
				var testWrapper = MauiMaterialContextThemeWrapper.Create(testContext);
				var wrapper = MauiMaterialContextThemeWrapper.Create(secondActivity);

				Assert.NotSame(testWrapper, wrapper);
				Assert.Same(secondActivity, wrapper.BaseContext);
				Assert.Same(wrapper, MauiMaterialContextThemeWrapper.Create(secondActivity));
				Assert.Same(testWrapper, MauiMaterialContextThemeWrapper.Create(testContext));

				var view = new Google.Android.Material.Button.MaterialButton(wrapper) { Text = "Second activity" };
				secondActivity.SetContentView(view);
				MaterialThemeWrapperTestActivity.RetainedView = new global::Android.Views.View(wrapper);
				secondActivity.Finish();

				return [new WeakReference(secondActivity), new WeakReference(wrapper), new WeakReference(view)];
			}
		}

		[Fact(DisplayName = "MauiMaterialContextThemeWrapper keeps a shared wrapper while a view uses it")]
		public async Task MauiMaterialContextThemeWrapperKeepsSharedWrapperWhileAViewUsesIt()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var context = new ConfigurableContext(MauiContext.Context);
				var view = CreateView(context);

				await Task.Yield();
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();

				Assert.Same(view.Context, MauiMaterialContextThemeWrapper.Create(context));
				GC.KeepAlive(view);
			});

			[MethodImpl(MethodImplOptions.NoInlining)]
			static global::Android.Views.View CreateView(Context context) =>
				new global::Android.Views.View(MauiMaterialContextThemeWrapper.Create(context));
		}

		[Fact(DisplayName = "MauiMaterialContextThemeWrapper does not keep its context alive")]
		public async Task MauiMaterialContextThemeWrapperDoesNotKeepItsContextAlive()
		{
			var references = await InvokeOnMainThreadAsync(() => CreateUnusedWrapper(MauiContext.Context!));

			await AssertionExtensions.WaitForGC(references);

			[MethodImpl(MethodImplOptions.NoInlining)]
			static WeakReference[] CreateUnusedWrapper(Context baseContext)
			{
				var context = new ConfigurableContext(baseContext);
				var wrapper = MauiMaterialContextThemeWrapper.Create(context);
				var view = new global::Android.Views.View(wrapper);
				return [new WeakReference(context), new WeakReference(wrapper), new WeakReference(view)];
			}
		}

		[Fact(DisplayName = "ImageButton stroke is drawn without surfacing ColorStateLists")]
		public async Task ImageButtonStrokeIsDrawnWithoutSurfacingColorStateLists()
		{
			var imageButton = new ImageButtonStub
			{
				Background = new SolidPaint(Colors.Blue),
				StrokeColor = Colors.Blue,
				StrokeThickness = 10,
				Height = 100,
				Width = 100,
			};

			ImageButtonHandler handler = null;
			var colorStateLists = await InvokeOnMainThreadAsync(() => SurfacedPeers.CreatedBy<global::Android.Content.Res.ColorStateList>(() =>
			{
				handler = CreateHandler(imageButton);
				imageButton.StrokeColor = Colors.Red;
				handler.UpdateValue(nameof(IButtonStroke.StrokeColor));
				handler.UpdateValue(nameof(IImageButton.Padding));
			}));

			// Only the ripple color of the new background
			Assert.True(colorStateLists.Count <= 1, $"Expected at most one ColorStateList, but found {colorStateLists.Count}");
			await InvokeOnMainThreadAsync(() => handler.PlatformView.AssertContainsColor(Colors.Red, MauiContext));
		}

		[Fact(DisplayName = "ImageButton applies Material 3 theme when enabled")]
		public Task ImageButtonAppliesMaterial3ThemeWhenEnabled()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				bool wasMaterial3Enabled = RuntimeFeature.IsMaterial3Enabled;
				AppContext.SetSwitch(Material3FeatureSwitch, true);
				try
				{
					var handler = CreateHandler(new ImageButtonStub());
					var platformView = Assert.IsType<MauiShapeableImageView>(handler.PlatformView);
					var themedContext = Assert.IsType<MauiMaterialContextThemeWrapper>(platformView.Context);

					Assert.True(themedContext.UseMaterial3);
					Assert.Same(MauiContext.Context.GetActivity(), themedContext.GetActivity());
				}
				finally
				{
					AppContext.SetSwitch(Material3FeatureSwitch, wasMaterial3Enabled);
				}
			});
		}

		[Fact(DisplayName = "MauiShapeableImageView clears combined padding after measure")]
		public Task MauiShapeableImageViewClearsCombinedPaddingAfterMeasure()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var platformView = new MauiShapeableImageView(MauiContext.Context);
				platformView.SetContentPadding(1, 2, 3, 4);
				platformView.SetPadding(5, 6, 7, 8);

				var measureSpec = View.MeasureSpec.MakeMeasureSpec(100, MeasureSpecMode.Exactly);
				platformView.Measure(measureSpec, measureSpec);

				Assert.Equal(0, platformView.PaddingLeft);
				Assert.Equal(0, platformView.PaddingTop);
				Assert.Equal(0, platformView.PaddingRight);
				Assert.Equal(0, platformView.PaddingBottom);
			});
		}

		[Fact(DisplayName = "Clip ImageButton with Background works Correctly")]
		public async Task ClipImageButtonWithBackgroundWorks()
		{
			Color expected = Colors.Yellow;

			var brush = new SolidPaintStub(expected);

			var imageButton = new ImageButtonStub
			{
				Background = brush,
				Clip = new EllipseShapeStub()
			};

			await ValidateHasColor(imageButton, expected);
		}

		[Fact(DisplayName = "Background renders when CornerRadius is larger than half the size")]
		public async Task BackgroundRendersWhenCornerRadiusIsLargerThanHalfTheSize()
		{
			Color expected = Colors.Red;

			var imageButton = new ImageButtonStub
			{
				Background = new SolidPaintStub(expected),
				CornerRadius = 100
			};

			await ValidateHasColor(imageButton, expected);
		}
		[Fact(DisplayName = "Custom CornerRadius mapping is kept after layout")]
		public async Task CustomCornerRadiusMappingIsKeptAfterLayout()
		{
			var imageButton = new ImageButtonStub
			{
				Background = new SolidPaintStub(Colors.Red),
				CornerRadius = 100,
				PropertyMapperOverrides = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper)
				{
					[nameof(IImageButton.CornerRadius)] = (handler, view) =>
					{
						ImageButtonHandler.MapCornerRadius(handler, view);
						handler.PlatformView.ShapeAppearanceModel = handler.PlatformView.ShapeAppearanceModel
							.ToBuilder()
							.SetAllCornerSizes(0)
							.Build();
					}
				}
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(imageButton);

				await handler.PlatformView.AttachAndRun(() =>
				{
					var cornerSize = handler.PlatformView.ShapeAppearanceModel.TopLeftCornerSize
						.GetCornerSize(new global::Android.Graphics.RectF(0, 0, handler.PlatformView.Width, handler.PlatformView.Height));

					Assert.Equal(0, cornerSize);
				});
			});
		}
		[Fact(DisplayName = "CornerRadius mapping is reapplied only when the size changes")]
		public async Task CornerRadiusMappingIsReappliedOnlyWhenTheSizeChanges()
		{
			var mappingCount = 0;
			var imageButton = new ImageButtonStub
			{
				Background = new SolidPaintStub(Colors.Red),
				CornerRadius = 100,
				PropertyMapperOverrides = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper)
				{
					[nameof(IImageButton.CornerRadius)] = (handler, view) =>
					{
						ImageButtonHandler.MapCornerRadius(handler, view);
						mappingCount++;
					}
				}
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(imageButton);

				await handler.PlatformView.AttachAndRun(() =>
				{
					var platformView = handler.PlatformView;

					var countBeforeMove = mappingCount;
					platformView.Layout(platformView.Left + 10, platformView.Top, platformView.Right + 10, platformView.Bottom);
					Assert.Equal(countBeforeMove, mappingCount);

					platformView.Layout(platformView.Left, platformView.Top, platformView.Right + 10, platformView.Bottom);
					Assert.Equal(countBeforeMove + 1, mappingCount);
				});
			});
		}



		Google.Android.Material.ImageView.ShapeableImageView GetPlatformImageButton(ImageButtonHandler buttonHandler) =>
			buttonHandler.PlatformView;

		Task PerformClick(IImageButton button)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				GetPlatformImageButton(CreateHandler(button)).PerformClick();
			});
		}

		bool ImageSourceLoaded(ImageButtonHandler imageButtonHandler) =>
			imageButtonHandler.PlatformView.Drawable != null;
	}

	[global::Android.App.Activity(Theme = "@style/Maui.MainTheme.NoActionBar", Exported = false)]
	public class MaterialThemeWrapperTestActivity : AndroidX.AppCompat.App.AppCompatActivity
	{
		internal static TaskCompletionSource<WeakReference> Created { get; private set; } = new();
		internal static TaskCompletionSource Destroyed { get; private set; } = new();
		internal static global::Android.Views.View? RetainedView { get; set; }

		internal static void Reset()
		{
			Created = new(TaskCreationOptions.RunContinuationsAsynchronously);
			Destroyed = new(TaskCreationOptions.RunContinuationsAsynchronously);
			RetainedView = null;
		}

		protected override void OnCreate(global::Android.OS.Bundle? savedInstanceState)
		{
			base.OnCreate(savedInstanceState);
			Created.TrySetResult(new WeakReference(this));
		}

		protected override void OnDestroy()
		{
			base.OnDestroy();
			Destroyed.TrySetResult();
		}
	}

	sealed class ConfigurableContext : ContextWrapper
	{
		public ConfigurableContext(Context? context)
			: base(context)
		{
		}

		public Resources? OverrideResources { get; set; }

		public override Resources? Resources => OverrideResources ?? base.Resources;
	}

	[CollectionDefinition(Name, DisableParallelization = true)]
	public sealed class Material3FeatureSwitchTestCollection
	{
		public const string Name = "Material3FeatureSwitch";
	}
}
