using System.Collections.Generic;

namespace Microsoft.Maui
{
	/// <summary>
	/// Loads a URL with extra HTTP request headers. Implemented by the platform web views next to
	/// <see cref="IWebViewDelegate"/>.
	/// </summary>
	public interface IWebViewRequestDelegate
	{
		/// <summary>
		/// Loads <paramref name="url"/> and sends <paramref name="headers"/> with the top-level request.
		/// The headers are sent only to the origin (scheme, host and port) of <paramref name="url"/>:
		/// they do not follow a redirect to another origin.
		/// </summary>
		/// <param name="url">The URL to load.</param>
		/// <param name="headers">The extra request headers, or <see langword="null"/> for none.</param>
		void LoadUrl(string? url, IReadOnlyDictionary<string, string>? headers);
	}
}
