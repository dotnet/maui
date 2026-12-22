namespace Microsoft.Maui.Controls.Handlers
{
	public partial class BoxViewHandler : ShapeViewHandler
	{
		internal override bool IsFrameworkHandlerType => FrameworkHandlerTypes.IsDeclaredInControls(this);
	}
}