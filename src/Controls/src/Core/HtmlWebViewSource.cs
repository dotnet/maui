#nullable disable
using System.ComponentModel;

namespace Microsoft.Maui.Controls
{
	/// <summary>A WebViewSource bound to an HTML-formatted string.</summary>
	public class HtmlWebViewSource : WebViewSource
	{
		/// <summary>Bindable property for <see cref="Html"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty HtmlProperty = BindableProperty<string>.CreateCompatible(nameof(Html), typeof(HtmlWebViewSource), default(string),
			propertyChanged: (bindable, oldvalue, newvalue) => ((HtmlWebViewSource)bindable).OnSourceChanged());

		/// <summary>Bindable property for <see cref="BaseUrl"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty BaseUrlProperty = BindableProperty<string>.CreateCompatible(nameof(BaseUrl), typeof(HtmlWebViewSource), default(string),
			propertyChanged: (bindable, oldvalue, newvalue) => ((HtmlWebViewSource)bindable).OnSourceChanged());

		/// <summary>The base URL for the source HTML document. This is a bindable property.</summary>
		public string BaseUrl
		{
			get { return GetValue((BindableProperty<string>)BaseUrlProperty); }
			set { SetValue((BindableProperty<string>)BaseUrlProperty, value); }
		}

		/// <summary>The HTML content. This is a bindable property.</summary>
		public string Html
		{
			get { return GetValue((BindableProperty<string>)HtmlProperty); }
			set { SetValue((BindableProperty<string>)HtmlProperty, value); }
		}

		/// <summary>Loads the specified <paramref name="renderer"/> with the current base URL and HTML.</summary>
		/// <param name="renderer">The renderer into which to load html content.</param>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public override void Load(IWebViewDelegate renderer)
		{
			renderer.LoadHtml(Html, BaseUrl);
		}
	}
}