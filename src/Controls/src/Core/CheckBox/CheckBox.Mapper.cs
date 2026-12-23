#nullable disable
using System;
using System.Text;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	public partial class CheckBox
	{
		static CheckBox()
		{
			// Register dependency: Command depends on CommandParameter for CanExecute evaluation
			// See https://github.com/dotnet/maui/issues/31939
			CommandProperty.DependsOn(CommandParameterProperty);
		}

		static readonly OneTimeInitializationAction s_remappedForControls = new(RemapForControlsOnce);
		internal override void RemapForControls()
		{
			base.RemapForControls();
			s_remappedForControls.InvokeOnce();
		}

		static void RemapForControlsOnce()
		{
			CheckBoxHandler.Mapper.ReplaceMappingForControls<ICheckBox, ICheckBoxHandler>(nameof(Color), MapColor);
#if ANDROID
			CheckBoxHandler.Mapper.ReplaceMappingForControls<CheckBox, ICheckBoxHandler>(nameof(ICheckBox.Foreground), MapForeground);
#endif
		}

#if ANDROID
		// Foreground wraps Color in a new SolidPaint on every read; pass the color straight through.
		static void MapForeground(ICheckBoxHandler handler, CheckBox checkBox)
		{
			if (handler?.PlatformView is { } platformView)
				global::Microsoft.Maui.Platform.CheckBoxExtensions.UpdateCheckBoxColor(platformView, checkBox.Color);
		}
#endif

		internal static void MapColor(ICheckBoxHandler handler, ICheckBox view)
		{
			handler?.UpdateValue(nameof(ICheckBox.Foreground));
		}
	}
}
