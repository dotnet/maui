#nullable enable
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	public partial class TriStateCheckbox
	{
		static TriStateCheckbox()
		{
			IsCheckedProperty.RecoerceAfterPropertyChanging = true;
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
			TriStateCheckboxHandler.Mapper.ReplaceMappingForControls<ITriStateCheckbox, ITriStateCheckboxHandler>(nameof(Color), MapColor);
		}

		internal static void MapColor(ITriStateCheckboxHandler handler, ITriStateCheckbox view)
		{
			handler?.UpdateValue(nameof(ITriStateCheckbox.Foreground));
		}
	}
}
