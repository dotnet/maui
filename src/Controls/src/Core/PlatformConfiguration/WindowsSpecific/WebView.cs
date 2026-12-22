#nullable disable

namespace Microsoft.Maui.Controls.PlatformConfiguration.WindowsSpecific
{
	using Microsoft.Maui.Controls.Internals;
	using FormsElement = Maui.Controls.WebView;

	/// <summary>Controls whether JavaScript alerts are enabled for a web view.</summary>
	public static class WebView
	{
		/// <summary>Bindable property for <see cref="IsJavaScriptAlertEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsJavaScriptAlertEnabledProperty = BindableProperty<bool>.CreateCompatible("IsJavaScriptAlertEnabled", typeof(WebView), false);

		/// <summary>Returns a Boolean value that tells whether the web view allows JavaScript alerts.</summary>
		/// <param name="element">The web view element whose JavaScript alert permissions to return.</param>
		/// <returns>A Boolean value that tells whether the web view allows JavaScript alerts.</returns>
		public static bool GetIsJavaScriptAlertEnabled(BindableObject element)
		{
			return element.GetValue((BindableProperty<bool>)IsJavaScriptAlertEnabledProperty);
		}

		/// <summary>Sets whether JavaScript alerts are enabled for the web view on Windows.</summary>
		/// <param name="element">The element to configure.</param>
		/// <param name="value"><see langword="true"/> to enable JavaScript alerts.</param>
		public static void SetIsJavaScriptAlertEnabled(BindableObject element, bool value)
		{
			element.SetValue((BindableProperty<bool>)IsJavaScriptAlertEnabledProperty, value);
		}

		/// <summary>Returns a Boolean value that tells whether the web view allows JavaScript alerts.</summary>
		/// <param name="config">The platform configuration for the web view element whose JavaScript alert permissions to return.</param>
		/// <returns>A Boolean value that tells whether the web view allows JavaScript alerts.</returns>
		public static bool IsJavaScriptAlertEnabled(this IPlatformElementConfiguration<Windows, FormsElement> config)
		{
			return GetIsJavaScriptAlertEnabled(config.Element);
		}

		/// <summary>Sets whether JavaScript alerts are enabled for the web view on Windows.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <param name="value"><see langword="true"/> to enable JavaScript alerts.</param>
		/// <returns>The updated platform configuration.</returns>
		public static IPlatformElementConfiguration<Windows, FormsElement> SetIsJavaScriptAlertEnabled(this IPlatformElementConfiguration<Windows, FormsElement> config, bool value)
		{
			SetIsJavaScriptAlertEnabled(config.Element, value);
			return config;
		}

		/// <summary>Bindable property for attached property <c>ExecutionMode</c>.</summary>
		[BindableProperty<WebViewExecutionMode>]
		public static readonly BindableProperty ExecutionModeProperty = BindableProperty<WebViewExecutionMode>.CreateCompatible("ExecutionMode", typeof(WebView), WebViewExecutionMode.SameThread);

		public static WebViewExecutionMode GetExecutionMode(BindableObject element)
		{
			return element.GetValue((BindableProperty<WebViewExecutionMode>)ExecutionModeProperty);
		}

		public static void SetExecutionMode(BindableObject element, WebViewExecutionMode value)
		{
			element.SetValue((BindableProperty<WebViewExecutionMode>)ExecutionModeProperty, value);
		}

		public static WebViewExecutionMode GetExecutionMode(this IPlatformElementConfiguration<Windows, FormsElement> config)
		{
			return GetExecutionMode(config.Element);
		}

		public static IPlatformElementConfiguration<Windows, FormsElement> SetExecutionMode(this IPlatformElementConfiguration<Windows, FormsElement> config, WebViewExecutionMode value)
		{
			SetExecutionMode(config.Element, value);
			return config;
		}
	}
}
