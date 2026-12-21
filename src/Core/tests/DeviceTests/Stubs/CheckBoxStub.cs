using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.DeviceTests.Stubs
{
	public partial class CheckBoxStub : StubBase, ICheckBox, ICheckBoxContent
	{
		public bool IsChecked { get; set; }
		public Paint Foreground { get; set; }
		public object Content { get; set; }
	}
}