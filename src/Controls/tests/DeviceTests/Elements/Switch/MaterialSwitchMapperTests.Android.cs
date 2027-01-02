using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using AAttribute = Android.Resource.Attribute;
using AColor = Android.Graphics.Color;
using MaterialSwitch = Google.Android.Material.MaterialSwitch.MaterialSwitch;
using Switch = Microsoft.Maui.Controls.Switch;

namespace Microsoft.Maui.DeviceTests;

[Collection(nameof(MaterialSwitchMapperTests))]
public class MaterialSwitchMapperTests : ControlsHandlerTestBase
{
	[Fact]
	public Task ProgrammaticToggleRunsIsOnThenTrackColorMappingOnce() =>
		InvokeOnMainThreadAsync(() =>
		{
			const string isOnKey = nameof(ISwitch.IsOn);
			const string trackColorKey = nameof(ISwitch.TrackColor);
			var view = new Switch();
			var callbacks = new List<(string Property, bool IsChecked)>();
			var mapper = view.GetRendererOverrides<Switch>();
			foreach (var key in new[] { isOnKey, trackColorKey })
			{
				var original = SwitchHandler2.Mapper.GetProperty(key);
				Assert.NotNull(original);
				mapper.Add(key, (handler, mappedView) =>
				{
					original(handler, mappedView);
					callbacks.Add((key, ((SwitchHandler2)handler).PlatformView.Checked));
				});
			}
			var themedContext = MauiMaterialContextThemeWrapper.Create(MauiContext.Context!, useMaterial3: true);
			CreateHandler<SwitchHandler2>(view, new MauiContext(MauiContext.Services, themedContext));
			callbacks.Clear();

			view.IsToggled = true;
			view.IsToggled = false;

			Assert.Equal(new[]
			{
				(isOnKey, true), (trackColorKey, true),
				(isOnKey, false), (trackColorKey, false),
			}, callbacks);
			GC.KeepAlive(themedContext);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ProgrammaticToggleRespectsConditionalTrackColorMapping(bool perViewOverride) =>
		InvokeOnMainThreadAsync(() =>
		{
			const string key = nameof(ISwitch.TrackColor);
			var originalMapper = SwitchHandler2.Mapper;
			var view = new Switch { IsToggled = true, OnColor = Graphics.Colors.Red, OffColor = Graphics.Colors.Blue };
			var themedContext = MauiMaterialContextThemeWrapper.Create(MauiContext.Context!, useMaterial3: true);
			var uncheckedCallbacks = new List<bool>();
			bool ShouldMapTrackColor(IElementHandler handler, ISwitch mappedView)
			{
				if (mappedView.IsOn)
					return true;

				uncheckedCallbacks.Add(((SwitchHandler2)handler).PlatformView.Checked);
				return false;
			}

			try
			{
				if (perViewOverride)
				{
					var original = originalMapper.GetProperty(key);
					Assert.NotNull(original);
					view.GetRendererOverrides<Switch>().Add(key, (handler, mappedView) =>
					{
						if (ShouldMapTrackColor(handler, mappedView))
							original(handler, mappedView);
					});
				}
				else
				{
					var mapper = new PropertyMapper<ISwitch, SwitchHandler2>(originalMapper);
					mapper.ModifyMapping(key, (handler, mappedView, previous) =>
					{
						if (ShouldMapTrackColor(handler, mappedView))
							previous?.Invoke(handler, mappedView);
					});
					SwitchHandler2.Mapper = mapper;
				}

				var handler = CreateHandler<SwitchHandler2>(view, new MauiContext(MauiContext.Services, themedContext));
				var platformView = (MaterialSwitch)handler.PlatformView;
				Assert.True(platformView.Checked);
				var originalTint = platformView.TrackTintList;
				Assert.NotNull(originalTint);
				Assert.Equal(AColor.Red.ToArgb(), originalTint.GetColorForState(
					[AAttribute.StateEnabled, AAttribute.StateChecked], AColor.Transparent));
				view.IsToggled = false;

				Assert.False(platformView.Checked);
				Assert.False(Assert.Single(uncheckedCallbacks));
				var actualTint = platformView.TrackTintList;
				Assert.NotNull(actualTint);
				Assert.Same(originalTint, actualTint);
				Assert.Equal(AColor.Red.ToArgb(), actualTint.GetColorForState([AAttribute.StateEnabled], AColor.Transparent));
			}
			finally
			{
				SwitchHandler2.Mapper = originalMapper;
				GC.KeepAlive(themedContext);
			}
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task DefaultMapperPreservesOnColorWhenSwitchTurnsOff(bool nativeToggle) =>
		InvokeOnMainThreadAsync(() =>
		{
			var view = new Switch();
			var themedContext = MauiMaterialContextThemeWrapper.Create(MauiContext.Context!, useMaterial3: true);
			var handler = CreateHandler<SwitchHandler2>(view, new MauiContext(MauiContext.Services, themedContext));
			Assert.True(handler.UsesDefaultTrackColorMapping);
			var platformView = (MaterialSwitch)handler.PlatformView;
			var themeTint = platformView.TrackTintList;
			Assert.NotNull(themeTint);
			int[] checkedState = [AAttribute.StateEnabled, AAttribute.StateChecked];
			int[] uncheckedState = [AAttribute.StateEnabled];
			int[] disabledCheckedState = [AAttribute.StateChecked];
			var themeOff = themeTint.GetColorForState(uncheckedState, AColor.Transparent);
			var themeDisabledOff = themeTint.GetColorForState([], AColor.Transparent);
			var themeOn = themeTint.GetColorForState(checkedState, AColor.Transparent);
			view.OnColor = themeOn == AColor.Red.ToArgb() ? Graphics.Colors.Blue : Graphics.Colors.Red;
			var customOn = view.OnColor.ToPlatform().ToArgb();

			view.IsToggled = true;
			Assert.True(platformView.Checked);
			Assert.Equal(customOn, platformView.TrackTintList!.GetColorForState(checkedState, AColor.Transparent));

			if (nativeToggle)
				platformView.Checked = false;
			else
				view.IsToggled = false;

			Assert.False(view.IsToggled);
			Assert.False(platformView.Checked);
			var transitionTint = platformView.TrackTintList;
			Assert.NotNull(transitionTint);
			Assert.Equal(customOn, transitionTint.GetColorForState(checkedState, AColor.Transparent));
			Assert.Equal(themeOff, transitionTint.GetColorForState(uncheckedState, AColor.Transparent));
			Assert.Equal(customOn, transitionTint.GetColorForState(disabledCheckedState, AColor.Transparent));
			Assert.Equal(themeDisabledOff, transitionTint.GetColorForState([], AColor.Transparent));
			GC.KeepAlive(themedContext);
		});

	[Fact]
	public Task DefaultMapperRestoresCheckedThemeTintWhenOnColorIsCleared() =>
		InvokeOnMainThreadAsync(() =>
		{
			var view = new Switch { IsToggled = true };
			var themedContext = MauiMaterialContextThemeWrapper.Create(MauiContext.Context!, useMaterial3: true);
			var handler = CreateHandler<SwitchHandler2>(view, new MauiContext(MauiContext.Services, themedContext));
			Assert.True(handler.UsesDefaultTrackColorMapping);
			var platformView = (MaterialSwitch)handler.PlatformView;
			var themeTint = platformView.TrackTintList;
			Assert.NotNull(themeTint);
			int[] enabledChecked = [AAttribute.StateEnabled, AAttribute.StateChecked];
			int[] disabledChecked = [AAttribute.StateChecked];
			var themeOn = themeTint.GetColorForState(enabledChecked, AColor.Transparent);
			var themeDisabledOn = themeTint.GetColorForState(disabledChecked, AColor.Transparent);
			var customColor = Array.Find(new[] { Graphics.Colors.Red, Graphics.Colors.Blue, Graphics.Colors.Green }, color =>
			{
				var argb = color.ToPlatform().ToArgb();
				return argb != themeOn && argb != themeDisabledOn;
			});
			Assert.NotNull(customColor);
			view.OnColor = customColor;
			var customTint = platformView.TrackTintList;
			Assert.NotNull(customTint);
			var customArgb = customColor.ToPlatform().ToArgb();
			Assert.Equal(customArgb, customTint.GetColorForState(enabledChecked, AColor.Transparent));
			Assert.Equal(customArgb, customTint.GetColorForState(disabledChecked, AColor.Transparent));

			view.OnColor = null;

			Assert.True(platformView.Checked);
			Assert.Equal(themeOn, platformView.TrackTintList!.GetColorForState(enabledChecked, AColor.Transparent));
			Assert.Equal(themeDisabledOn, platformView.TrackTintList!.GetColorForState(disabledChecked, AColor.Transparent));
			GC.KeepAlive(themedContext);
		});
}

[CollectionDefinition(nameof(MaterialSwitchMapperTests), DisableParallelization = true)]
public sealed class MaterialSwitchMapperTestCollection
{
}
