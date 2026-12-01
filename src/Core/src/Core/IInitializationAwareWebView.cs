namespace Microsoft.Maui;

public interface IInitializationAwareWebView : IView
{
	/// <summary>
	/// Invoked when web view initialization is starting. This event allows the application to perform additional configuration.
	/// </summary>
	void WebViewInitializationStarted(WebViewInitializationStartedEventArgs args) { }

	/// <summary>
	/// Invoked when the web view has been initialized.
	/// </summary>
	void WebViewInitializationCompleted(WebViewInitializationCompletedEventArgs args) { }
}
