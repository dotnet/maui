using Microsoft.Maui;

namespace Microsoft.Maui.Controls
{
	public static class HandlerProperties
	{
		[BindableProperty<HandlerDisconnectPolicy>]
		public static readonly BindableProperty DisconnectPolicyProperty = BindableProperty<HandlerDisconnectPolicy>.CreateCompatible(
			"DisconnectPolicy",
			typeof(HandlerProperties),
			HandlerDisconnectPolicy.Automatic);

		public static void SetDisconnectPolicy(BindableObject target, HandlerDisconnectPolicy value)
		{
			target.SetValue((BindableProperty<HandlerDisconnectPolicy>)DisconnectPolicyProperty, value);
		}

		public static HandlerDisconnectPolicy GetDisconnectPolicy(BindableObject target)
		{
			return target.GetValue((BindableProperty<HandlerDisconnectPolicy>)DisconnectPolicyProperty);
		}
	}
}
