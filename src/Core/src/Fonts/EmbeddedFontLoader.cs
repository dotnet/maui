#nullable enable
using System;
#if __ANDROID__
using System.IO;
#endif

namespace Microsoft.Maui
{
	/// <inheritdoc/>
	public partial class EmbeddedFontLoader : IEmbeddedFontLoader
	{
		readonly IServiceProvider? _serviceProvider;

		/// <summary>
		/// Creates a new <see cref="EmbeddedFontLoader"/> instance.
		/// </summary>
		public EmbeddedFontLoader()
			: this(null)
		{
		}

		/// <summary>
		/// Creates a new <see cref="EmbeddedFontLoader"/> instance.
		/// </summary>
		/// <param name="serviceProvider">The applications <see cref="IServiceProvider"/>.
		/// Typically this is provided through dependency injection.</param>
		public EmbeddedFontLoader(IServiceProvider? serviceProvider = null)
#if __ANDROID__
			: base(Path.GetTempPath, serviceProvider)
#endif
		{
			_serviceProvider = serviceProvider;
		}
	}
}