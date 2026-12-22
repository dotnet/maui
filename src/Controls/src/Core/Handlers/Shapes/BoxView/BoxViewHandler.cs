namespace Microsoft.Maui.Controls.Handlers
{
	public partial class BoxViewHandler : ShapeViewHandler
	{
		internal override bool UsesBaseInvokeForFrame => GetType() == typeof(BoxViewHandler);
	}
}