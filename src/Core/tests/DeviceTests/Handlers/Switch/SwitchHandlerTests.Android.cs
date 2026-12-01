using System;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using AColor = global::Android.Graphics.Color;
using ASwitch = AndroidX.AppCompat.Widget.SwitchCompat;
using Color = Microsoft.Maui.Graphics.Color;
using MaterialSwitch = Google.Android.Material.MaterialSwitch.MaterialSwitch;

namespace Microsoft.Maui.DeviceTests
{
	[Collection(SwitchMapperTestCollection.Name)]
	public partial class SwitchHandlerTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MaterialSwitchUsesCustomTrackTintWhileDisabled(bool isOn) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var platformView = CreateMaterialSwitch(MauiContext.Context!);
				var customColor = ContrastingTrackColor(platformView, isOn, enabled: false);
				var oppositeTint = GetTrackTint(platformView, !isOn, enabled: false);
				var view = new SwitchStub { IsOn = isOn, TrackColor = customColor };
				platformView.UpdateIsOn(view);
				platformView.UpdateTrackColor(view, useStatefulTint: true);

				platformView.Enabled = false;
				Assert.Equal(customColor.ToPlatform().ToArgb(), GetTrackTint(platformView, isOn, enabled: false));
				Assert.Equal(oppositeTint, GetTrackTint(platformView, !isOn, enabled: false));

				var newColor = ContrastingTrackColor(platformView, isOn, enabled: false);
				view.TrackColor = newColor;
				platformView.UpdateTrackColor(view, useStatefulTint: true);
				Assert.Equal(newColor.ToPlatform().ToArgb(), GetTrackTint(platformView, isOn, enabled: false));
				Assert.Equal(oppositeTint, GetTrackTint(platformView, !isOn, enabled: false));
			});

		[Fact]
		public Task MaterialSwitchHandlerRunsLateParentIsOnCustomization() =>
			InvokeOnMainThreadAsync(() =>
			{
				const string key = nameof(ISwitch.IsOn);
				var child = SwitchHandler2.Mapper;
				var parent = SwitchHandler.Mapper;
				var original = parent.GetProperty(key);
				Assert.NotNull(original);
				var view = new SwitchStub();
				try
				{
					// Drop a possibly cached mapping pass from an earlier test to model startup.
					child.Chained = child.Chained;
					parent.AppendToMapping(key, (handler, mappedView) =>
					{
						if (ReferenceEquals(mappedView, view))
							handler.PlatformView.ContentDescription = mappedView.IsOn ? "On" : "Off";
					});

					var handler = CreateMaterialSwitchHandler(view);
					Assert.Equal("Off", handler.PlatformView.ContentDescription);

					view.IsOn = true;
					Assert.Equal("On", handler.PlatformView.ContentDescription);
				}
				finally
				{
					parent.Add(key, original);
					child.Chained = child.Chained;
				}
			});

		SwitchHandler2 CreateMaterialSwitchHandler(ISwitch view)
		{
			var themedContext = MauiMaterialContextThemeWrapper.Create(MauiContext.Context!, useMaterial3: true);
			var context = new MauiContext(MauiContext.Services, themedContext);
			var handler = CreateHandler<SwitchHandler2>(view, context);
			GC.KeepAlive(themedContext);
			return handler;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MaterialSwitchRestoresThemeTrackTintWhenColorIsCleared(bool isOn) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var platformView = CreateMaterialSwitch(MauiContext.Context!);
				var themeTint = GetTrackTint(platformView, isOn);
				var disabledThemeTint = GetTrackTint(platformView, isOn, enabled: false);
				var customColor = ContrastingTrackColor(platformView, isOn);
				var view = new SwitchStub { IsOn = isOn, TrackColor = customColor };
				platformView.UpdateIsOn(view);
				platformView.UpdateTrackColor(view);
				Assert.Equal(customColor.ToPlatform().ToArgb(), GetTrackTint(platformView, isOn));

				view.TrackColor = null;
				platformView.UpdateTrackColor(view);
				Assert.Equal(themeTint, GetTrackTint(platformView, isOn));
				Assert.Equal(disabledThemeTint, GetTrackTint(platformView, isOn, enabled: false));
			});

		[Fact]
		public Task MaterialSwitchRestoresDisabledUncheckedTintWhenOnlyThatTintDiffers() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var platformView = CreateMaterialSwitch(MauiContext.Context!);
				var enabledOff = AColor.Red.ToArgb();
				var disabledOff = AColor.Blue.ToArgb();
				using var themeTint = ColorStateListExtensions.CreateSwitchTrack(
					AColor.Green.ToArgb(), enabledOff, AColor.Gray.ToArgb(), disabledOff);
				platformView.TrackTintList = themeTint;
				var view = new SwitchStub { TrackColor = Graphics.Colors.Red };
				platformView.UpdateTrackColor(view, useStatefulTint: true);
				Assert.Equal(enabledOff, GetTrackTint(platformView, isOn: false));
				Assert.Equal(enabledOff, GetTrackTint(platformView, isOn: false, enabled: false));

				view.TrackColor = null;
				platformView.UpdateTrackColor(view, useStatefulTint: true);
				Assert.Equal(enabledOff, GetTrackTint(platformView, isOn: false));
				Assert.Equal(disabledOff, GetTrackTint(platformView, isOn: false, enabled: false));
			});

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task MaterialSwitchHandlerUpdatesConstantTrackColorOnIsOnOnlyChange(bool initiallyOn, bool wrapTrackColorMapping) =>
			InvokeOnMainThreadAsync(() =>
			{
				const string key = nameof(ISwitch.TrackColor);
				using var themedView = CreateMaterialSwitch(MauiContext.Context!);
				var customColor = ContrastingTrackColor(themedView, !initiallyOn);
				var view = new SwitchStub { IsOn = initiallyOn, TrackColor = customColor };
				var originalMapper = SwitchHandler2.Mapper;
				var trackColorCalls = 0;
				try
				{
					if (wrapTrackColorMapping)
					{
						var mapper = new PropertyMapper<ISwitch, SwitchHandler2>(originalMapper);
						mapper.AppendToMapping(key, (_, _) => trackColorCalls++);
						SwitchHandler2.Mapper = mapper;
					}

					var handler = CreateMaterialSwitchHandler(view);
					var platformView = (MaterialSwitch)handler.PlatformView;
					var argb = customColor.ToPlatform().ToArgb();
					Assert.Equal(initiallyOn, platformView.Checked);
					Assert.Equal(argb, GetTrackTint(platformView, initiallyOn));
					Assert.Equal(wrapTrackColorMapping ? 1 : 0, trackColorCalls);
					if (!wrapTrackColorMapping)
						Assert.NotEqual(argb, GetTrackTint(platformView, !initiallyOn));

					view.IsOn = !initiallyOn;

					Assert.Equal(!initiallyOn, platformView.Checked);
					Assert.Equal(argb, GetTrackTint(platformView, !initiallyOn));
					Assert.Equal(argb, GetTrackTint(platformView, !initiallyOn, enabled: false));
					Assert.Equal(wrapTrackColorMapping ? 1 : 0, trackColorCalls);
				}
				finally
				{
					SwitchHandler2.Mapper = originalMapper;
				}
			});

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task MaterialSwitchHandlerPreservesTrackColorAfterWrappingMapping(bool initiallyOn, bool stateSpecificColor) =>
			InvokeOnMainThreadAsync(() =>
			{
				const string key = nameof(ISwitch.TrackColor);
				var originalMapper = SwitchHandler2.Mapper;
				var mapper = new PropertyMapper<ISwitch, SwitchHandler2>(originalMapper);
				using var themedView = CreateMaterialSwitch(MauiContext.Context!);
				var customColor = ContrastingTrackColor(themedView, !initiallyOn);
				SwitchStub view = stateSpecificColor
					? new StateTrackColorSwitchStub { IsOn = initiallyOn, OnColor = customColor }
					: new SwitchStub { IsOn = initiallyOn, TrackColor = customColor };
				var argb = customColor.ToPlatform().ToArgb();
				var trackColorCalls = 0;
				try
				{
					SwitchHandler2.Mapper = mapper;
					var handler = CreateMaterialSwitchHandler(view);
					var platformView = (MaterialSwitch)handler.PlatformView;
					Assert.True(handler.UsesDefaultTrackColorMapping);
					Assert.Equal(initiallyOn, platformView.Checked);
					Assert.Equal(argb, GetTrackTint(platformView, initiallyOn));
					Assert.NotEqual(argb, GetTrackTint(platformView, !initiallyOn));

					if (stateSpecificColor)
						mapper.ModifyMapping(key, (_, _, _) => trackColorCalls++);
					else
						mapper.AppendToMapping(key, (_, _) => trackColorCalls++);
					Assert.False(handler.UsesDefaultTrackColorMapping);
					view.IsOn = !initiallyOn;

					Assert.Equal(!initiallyOn, platformView.Checked);
					Assert.Equal(argb, GetTrackTint(platformView, !initiallyOn));
					Assert.Equal(argb, GetTrackTint(platformView, !initiallyOn, enabled: false));
					Assert.Equal(0, trackColorCalls);
				}
				finally
				{
					SwitchHandler2.Mapper = originalMapper;
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MaterialSwitchHandlerPreservesNativeTrackTintOnIsOnOnlyChange(bool wrapTrackColorMapping) =>
			InvokeOnMainThreadAsync(() =>
			{
				var originalMapper = SwitchHandler2.Mapper;
				var mapper = new PropertyMapper<ISwitch, SwitchHandler2>(originalMapper);
				try
				{
					SwitchHandler2.Mapper = mapper;
					var view = new SwitchStub();
					var handler = CreateMaterialSwitchHandler(view);
					var platformView = (MaterialSwitch)handler.PlatformView;
					var customColor = ContrastingTrackColor(platformView, isOn: true).ToPlatform();
					using var appTint = global::Android.Content.Res.ColorStateList.ValueOf(customColor);
					platformView.TrackTintList = appTint;
					if (wrapTrackColorMapping)
						mapper.AppendToMapping(nameof(ISwitch.TrackColor), (_, _) => { });

					view.IsOn = true;

					Assert.True(platformView.Checked);
					Assert.Same(appTint, platformView.TrackTintList);
					Assert.Equal(customColor.ToArgb(), GetTrackTint(platformView, isOn: true));
				}
				finally
				{
					SwitchHandler2.Mapper = originalMapper;
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MaterialSwitchHandlerKeepsConstantTrackColorWhenMappingCallsPublicExtension(bool initiallyOn) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var themedView = CreateMaterialSwitch(MauiContext.Context!);
				var customColor = ContrastingTrackColor(themedView, !initiallyOn);
				var view = new SwitchStub { IsOn = initiallyOn, TrackColor = customColor };
				var originalMapper = SwitchHandler2.Mapper;
				var mapper = new PropertyMapper<ISwitch, SwitchHandler2>(originalMapper);
				mapper.Add(nameof(ISwitch.TrackColor), (handler, mappedView) =>
					((MaterialSwitch)handler.PlatformView).UpdateTrackColor(mappedView));
				try
				{
					SwitchHandler2.Mapper = mapper;
					var handler = CreateMaterialSwitchHandler(view);
					var platformView = (MaterialSwitch)handler.PlatformView;
					var argb = customColor.ToPlatform().ToArgb();
					Assert.Equal(argb, GetTrackTint(platformView, initiallyOn));

					view.IsOn = !initiallyOn;

					Assert.Equal(!initiallyOn, platformView.Checked);
					Assert.Equal(argb, GetTrackTint(platformView, !initiallyOn));
					Assert.Equal(argb, GetTrackTint(platformView, !initiallyOn, enabled: false));
				}
				finally
				{
					SwitchHandler2.Mapper = originalMapper;
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MaterialSwitchHandlerKeepsCheckedTintAfterPreviouslyUsedOffColorIsCleared(bool nativeToggle) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var themedView = CreateMaterialSwitch(MauiContext.Context!);
				var defaultOff = GetTrackTint(themedView, isOn: false);
				var defaultDisabledOff = GetTrackTint(themedView, isOn: false, enabled: false);
				var offColor = ContrastingTrackColor(themedView, isOn: false);
				var onColor = ContrastingTrackColor(themedView, isOn: true, avoid: offColor);
				var view = new StateTrackColorSwitchStub { OnColor = onColor, OffColor = offColor };
				var handler = CreateMaterialSwitchHandler(view);
				var platformView = (MaterialSwitch)handler.PlatformView;

				view.IsOn = true;
				view.OffColor = null;
				handler.UpdateValue(nameof(ISwitch.TrackColor));
				Assert.True(platformView.Checked);
				Assert.Equal(offColor.ToPlatform().ToArgb(), GetTrackTint(platformView, isOn: false));

				if (nativeToggle)
					platformView.Checked = false;
				else
					view.IsOn = false;

				Assert.False(view.IsOn);
				Assert.False(platformView.Checked);
				Assert.Equal(onColor.ToPlatform().ToArgb(), GetTrackTint(platformView, isOn: true));
				Assert.Equal(onColor.ToPlatform().ToArgb(), GetTrackTint(platformView, isOn: true, enabled: false));
				Assert.Equal(defaultOff, GetTrackTint(platformView, isOn: false));
				Assert.Equal(defaultDisabledOff, GetTrackTint(platformView, isOn: false, enabled: false));
			});

		sealed class StateTrackColorSwitchStub : SwitchStub, ISwitch
		{
			public Color OnColor { get; set; }
			public Color OffColor { get; set; }

			Color ISwitch.TrackColor => IsOn ? OnColor : OffColor;
		}

		static MaterialSwitch CreateMaterialSwitch(global::Android.Content.Context context) =>
			new(MauiMaterialContextThemeWrapper.Create(context, useMaterial3: true));

		static Color ContrastingTrackColor(MaterialSwitch platformView, bool isOn, bool enabled = true, Color avoid = null)
		{
			var tint = GetTrackTint(platformView, isOn, enabled);
			if (tint != AColor.Red.ToArgb() && avoid != Graphics.Colors.Red)
				return Graphics.Colors.Red;
			if (tint != AColor.Blue.ToArgb() && avoid != Graphics.Colors.Blue)
				return Graphics.Colors.Blue;
			return Graphics.Colors.Green;
		}

		static int GetTrackTint(MaterialSwitch platformView, bool isOn, bool enabled = true)
		{
			const int enabledState = global::Android.Resource.Attribute.StateEnabled;
			const int checkedState = global::Android.Resource.Attribute.StateChecked;
			int[] states = enabled
				? (isOn ? [enabledState, checkedState] : [enabledState])
				: (isOn ? [checkedState] : []);
			var tint = platformView.TrackTintList;
			Assert.NotNull(tint);
			return tint.GetColorForState(states, AColor.Transparent);
		}

		[Fact]
		public Task MaterialSwitchKeepsUncheckedThemeSelectorAfterToggleOff() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var platformView = CreateMaterialSwitch(MauiContext.Context!);
				const int enabled = global::Android.Resource.Attribute.StateEnabled;
				const int focused = global::Android.Resource.Attribute.StateFocused;
				const int pressed = global::Android.Resource.Attribute.StatePressed;
				const int checkedState = global::Android.Resource.Attribute.StateChecked;
				const int focusedPressedTint = unchecked((int)0x800000FF);
				using var themeTint = new global::Android.Content.Res.ColorStateList(
					[[enabled, focused, pressed, -checkedState], [enabled, focused, -checkedState], [enabled, -checkedState], []],
					[focusedPressedTint, AColor.Blue.ToArgb(), AColor.Gray.ToArgb(), AColor.Green.ToArgb()]);
				platformView.TrackTintList = themeTint;
				var view = new SwitchStub { IsOn = true, TrackColor = Graphics.Colors.Red };
				platformView.UpdateIsOn(view);
				platformView.UpdateTrackColor(view, useStatefulTint: true);

				view.IsOn = false;
				view.TrackColor = null;
				platformView.UpdateIsOn(view);
				platformView.UpdateTrackColor(view, useStatefulTint: true);

				var tint = platformView.TrackTintList;
				Assert.NotNull(tint);
				Assert.Equal(AColor.Blue.ToArgb(), tint.GetColorForState([enabled, focused], AColor.Transparent));
				Assert.Equal(focusedPressedTint, tint.GetColorForState([enabled, focused, pressed], AColor.Transparent));
				Assert.Equal(AColor.Gray.ToArgb(), tint.GetColorForState([enabled], AColor.Transparent));
				Assert.Equal(AColor.Red.ToArgb(), tint.GetColorForState([enabled, focused, checkedState], AColor.Transparent));

				platformView.UpdateTrackColor(view, useStatefulTint: true);
				Assert.Equal(focusedPressedTint, platformView.TrackTintList!.GetColorForState([enabled, focused, pressed], AColor.Transparent));

				using var alphaTint = tint.WithAlpha(64);
				Assert.Equal(0x400000FF, alphaTint.GetColorForState([enabled, focused, pressed], AColor.Transparent));
			});

		[Fact]
		public Task MaterialSwitchKeepsCustomOnTintWhenTurningOffWithoutOffColor() =>
			InvokeOnMainThreadAsync(() =>
			{
				var context = MauiContext.Context!;
				using var platformView = new MaterialSwitch(MauiMaterialContextThemeWrapper.Create(context, useMaterial3: true));
				const int enabled = global::Android.Resource.Attribute.StateEnabled;
				const int checkedState = global::Android.Resource.Attribute.StateChecked;
				var themeTint = platformView.TrackTintList;
				Assert.NotNull(themeTint);
				var defaultOffColor = themeTint.GetColorForState([enabled], AColor.Transparent);
				var defaultOnColor = themeTint.GetColorForState([enabled, checkedState], AColor.Transparent);
				var customOnColor = Color.FromArgb(defaultOnColor == unchecked((int)0xFFDFD8F7) ? "#FF0000" : "#DFD8F7");

				var view = new SwitchStub { IsOn = true, TrackColor = customOnColor };
				platformView.UpdateIsOn(view);
				platformView.UpdateTrackColor(view, useStatefulTint: true);

				view.IsOn = false;
				view.TrackColor = null;
				platformView.UpdateIsOn(view);
				platformView.UpdateTrackColor(view, useStatefulTint: true);

				var transitionTint = platformView.TrackTintList;
				Assert.NotNull(transitionTint);
				Assert.Equal(customOnColor.ToPlatform().ToArgb(), transitionTint.GetColorForState([enabled, checkedState], AColor.Transparent));
				Assert.Equal(defaultOffColor, transitionTint.GetColorForState([enabled], AColor.Transparent));
			});

		void SetIsOn(SwitchHandler switchHandler, bool value) =>
			GetNativeSwitch(switchHandler).Checked = value;

		ASwitch GetNativeSwitch(SwitchHandler switchHandler) =>
			(ASwitch)switchHandler.PlatformView;

		bool GetNativeIsOn(SwitchHandler switchHandler) =>
			GetNativeSwitch(switchHandler).Checked;

		Task ValidateTrackColor(ISwitch switchStub, Color color, Action action = null, string updatePropertyValue = null) =>
			ValidateHasColor(switchStub, color, action, updatePropertyValue: updatePropertyValue);

		Task ValidateThumbColor(ISwitch switchStub, Color color, Action action = null, string updatePropertyValue = null) =>
			ValidateHasColor(switchStub, color, action, updatePropertyValue: updatePropertyValue);
	}

	[CollectionDefinition(nameof(SwitchMapperTestCollection), DisableParallelization = true)]
	public sealed class SwitchMapperTestCollection
	{
		public const string Name = nameof(SwitchMapperTestCollection);
	}
}