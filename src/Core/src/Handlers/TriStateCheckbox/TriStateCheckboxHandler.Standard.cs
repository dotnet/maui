using System;

namespace Microsoft.Maui.Handlers
{
	public partial class TriStateCheckboxHandler : ViewHandler<ITriStateCheckbox, object>
	{
		protected override object CreatePlatformView() => throw new NotImplementedException();
		public static partial void MapIsChecked(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox) { }
		public static partial void MapForeground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox) { }
	}
}
