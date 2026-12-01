using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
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
			var parent = SwitchHandler.Mapper;
			var child = SwitchHandler2.Mapper;
			var originalIsOn = parent.GetProperty(isOnKey);
			var originalTrackColor = child.GetProperty(trackColorKey);
			Assert.NotNull(originalIsOn);
			Assert.NotNull(originalTrackColor);
			var view = new Switch();
			var callbacks = new List<(string Property, bool IsChecked)>();
			var themedContext = MauiMaterialContextThemeWrapper.Create(MauiContext.Context!, useMaterial3: true);
			try
			{
				parent.AppendToMapping(isOnKey, (handler, mappedView) =>
				{
					if (ReferenceEquals(mappedView, view))
						callbacks.Add((isOnKey, handler.PlatformView.Checked));
				});
				child.AppendToMapping(trackColorKey, (handler, mappedView) =>
				{
					if (ReferenceEquals(mappedView, view))
						callbacks.Add((trackColorKey, handler.PlatformView.Checked));
				});
				CreateHandler<SwitchHandler2>(view, new MauiContext(MauiContext.Services, themedContext));
				callbacks.Clear();

				view.IsToggled = true;
				view.IsToggled = false;

				Assert.Equal(new[]
				{
					(isOnKey, true), (trackColorKey, true),
					(isOnKey, false), (trackColorKey, false),
				}, callbacks);
			}
			finally
			{
				parent.Add(isOnKey, originalIsOn);
				child.Add(trackColorKey, originalTrackColor);
				GC.KeepAlive(themedContext);
			}
		});
}

[CollectionDefinition(nameof(MaterialSwitchMapperTests), DisableParallelization = true)]
public sealed class MaterialSwitchMapperTestCollection
{
}
