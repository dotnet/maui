#nullable disable
using System.Collections.Generic;
using System.ComponentModel;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A <see cref="WebViewSource"/> that loads content from a URL.
	/// </summary>
	public class UrlWebViewSource : WebViewSource
	{
		bool _applyingBindings;
		bool _sourceChanged;

		/// <summary>Bindable property for <see cref="Url"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty UrlProperty = BindableProperty<string>.CreateCompatible(nameof(Url), typeof(UrlWebViewSource), default(string),
			propertyChanged: (bindable, oldvalue, newvalue) => ((UrlWebViewSource)bindable).OnRequestChanged());

		/// <summary>Bindable property for <see cref="Headers"/>.</summary>
		[BindableProperty<IDictionary<string, string>>]
		public static readonly BindableProperty HeadersProperty = BindableProperty<IDictionary<string, string>>.CreateCompatible(nameof(Headers), typeof(UrlWebViewSource), default(IDictionary<string, string>),
			propertyChanged: (bindable, oldvalue, newvalue) => ((UrlWebViewSource)bindable).OnRequestChanged());

		void OnRequestChanged()
		{
			if (_applyingBindings)
				_sourceChanged = true;
			else
				OnSourceChanged();
		}

		private protected override void ApplyBindings(bool fromBindingContextChanged)
		{
			if (_applyingBindings)
			{
				base.ApplyBindings(fromBindingContextChanged);
				return;
			}

			_applyingBindings = true;
			bool sourceChanged;
			try
			{
				base.ApplyBindings(fromBindingContextChanged);
				sourceChanged = _sourceChanged;
			}
			finally
			{
				_applyingBindings = false;
				_sourceChanged = false;
			}

			if (sourceChanged)
				OnSourceChanged();
		}

		/// <summary>
		/// Gets or sets the URL to load in the <see cref="WebView"/>. This is a bindable property.
		/// </summary>
		public string Url
		{
			get { return GetValue((BindableProperty<string>)UrlProperty); }
			set { SetValue((BindableProperty<string>)UrlProperty, value); }
		}

		/// <summary>
		/// Gets or sets extra HTTP headers sent with the request for <see cref="Url"/>. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// <para>The headers are sent with the top-level request only: not with the page's resources (images, scripts,
		/// <c>fetch</c>/XHR) or with later navigations, such as links the user taps. Use <see cref="WebView.Cookies"/>
		/// for an authenticated session.</para>
		/// <para>The headers are sent only to the origin (scheme, host and port) of <see cref="Url"/>. A redirect to the
		/// same origin keeps them; a redirect to another origin, or from https to http, does not.</para>
		/// <para><see cref="WebView.Reload"/> sends them again while the page is still on the origin of <see cref="Url"/>.</para>
		/// <para>Setting this property loads the source again. Changing the dictionary in place does not: assign a new one.</para>
		/// </remarks>
		public IDictionary<string, string> Headers
		{
			get { return GetValue((BindableProperty<IDictionary<string, string>>)HeadersProperty); }
			set { SetValue((BindableProperty<IDictionary<string, string>>)HeadersProperty, value); }
		}

		/// <inheritdoc/>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public override void Load(IWebViewDelegate renderer)
		{
			if (Headers is { Count: > 0 } headers && renderer is IWebViewRequestDelegate requestDelegate)
			{
				// A copy: changing the dictionary later does not change the headers of this request.
				requestDelegate.LoadUrl(Url, new Dictionary<string, string>(headers));
			}
			else
			{
				renderer.LoadUrl(Url);
			}
		}
	}
}
