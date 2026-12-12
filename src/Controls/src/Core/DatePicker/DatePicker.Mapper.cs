#nullable disable
using System;
using Microsoft.Maui.Controls.Compatibility;

namespace Microsoft.Maui.Controls
{
	public partial class DatePicker
	{
		internal static new void RemapForControls()
		{
#if IOS
			PropertyMapper.RegisterFrameworkMappings(DatePickerHandler.Mapper, static mapper =>
				mapper.ReplaceMapping<DatePicker, IDatePickerHandler>(PlatformConfiguration.iOSSpecific.DatePicker.UpdateModeProperty.PropertyName, MapUpdateMode));
#endif
		}
	}
}