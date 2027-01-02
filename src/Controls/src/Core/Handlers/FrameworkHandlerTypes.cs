namespace Microsoft.Maui.Controls.Handlers
{
	static class FrameworkHandlerTypes
	{
		// Handler types declared in Controls don't override Invoke (ControlsViewHandlersDoNotOverrideInvoke checks that),
		// but app subclasses of them might.
		internal static bool IsDeclaredInControls(object handler) =>
			handler.GetType().Assembly == typeof(FrameworkHandlerTypes).Assembly;
	}
}
