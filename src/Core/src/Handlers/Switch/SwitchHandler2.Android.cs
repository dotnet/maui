using System;
using Google.Android.Material.MaterialSwitch;

namespace Microsoft.Maui.Handlers;

public class SwitchHandler2 : SwitchHandler
{
	public static new PropertyMapper<ISwitch, SwitchHandler2> Mapper =
  	new(SwitchHandler.Mapper)
  	{
		[nameof(ISwitch.TrackColor)] = MapTrackColor,
	  	[nameof(ISwitch.ThumbColor)] = MapThumbColor,
	};

	static readonly Action<IElementHandler, IElement>? s_defaultTrackColorMapping =
		Mapper.GetProperty(nameof(ISwitch.TrackColor));

	public static new CommandMapper<ISwitch, SwitchHandler2> CommandMapper =
	new(SwitchHandler.CommandMapper);

	public SwitchHandler2() : base(Mapper, CommandMapper)
	{
	}

	// A wrapper may decline to call the framework mapping, even if it did so for the previous state.
	internal bool UsesDefaultTrackColorMapping =>
		s_defaultTrackColorMapping is not null &&
		ReferenceEquals(_mapper.GetProperty(nameof(ISwitch.TrackColor)), s_defaultTrackColorMapping);

	protected override MaterialSwitch CreatePlatformView()
	{
		return new MaterialSwitch(MauiMaterialContextThemeWrapper.Create(Context));
	}

	private protected override void PrepareTrackTintForToggle(ISwitch view) =>
		(PlatformView as MaterialSwitch)?.PrepareTrackTintForToggle(view, UsesDefaultTrackColorMapping);

	public static new void MapTrackColor(ISwitchHandler handler, ISwitch view)
	{
		(handler.PlatformView as MaterialSwitch)?.UpdateTrackColor(view,
			useStatefulTint: handler is SwitchHandler2 { UsesDefaultTrackColorMapping: true });
	}

	public static new void MapThumbColor(ISwitchHandler handler, ISwitch view)
	{
		(handler.PlatformView as MaterialSwitch)?.UpdateThumbColor(view);
	}
}
