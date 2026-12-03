#nullable enable
using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Xml;

namespace Microsoft.Maui.Controls.Xaml
{
	/// <summary>
	/// Registers XAML source info for runtime-inflated objects, sharing one <see cref="Uri"/> per XAML file.
	/// </summary>
	static class XamlSourceInfoRegistrar
	{
		static readonly ConcurrentDictionary<(Type rootType, Assembly assembly), Uri?> s_uris = new();

		internal static void Register(object? target, object? rootElement, Assembly? assembly, IXmlLineInfo? lineInfo, bool onlyIfMissing = false)
		{
			if (!VisualDiagnostics.IsEnabled || target is null || rootElement is null || lineInfo is null)
				return;

			// Source info is keyed by identity: boxed values and interned strings can't be looked up,
			// and markup extensions are temporaries whose provided value is registered instead.
			if (target is string || target is IMarkupExtension || target.GetType().IsValueType)
				return;

			if (onlyIfMissing && VisualDiagnostics.GetSourceInfo(target) is not null)
				return;

			if (GetSourceUri(rootElement.GetType(), assembly ?? rootElement.GetType().Assembly) is Uri uri)
				VisualDiagnostics.RegisterSourceInfo(target, uri, lineInfo.LineNumber, lineInfo.LinePosition);
		}

		static Uri? GetSourceUri(Type rootType, Assembly assembly)
			=> s_uris.GetOrAdd((rootType, assembly), static key =>
			{
				if (key.rootType.GetCustomAttribute<XamlFilePathAttribute>(inherit: false)?.FilePath is not string path)
					return null;
				return new Uri($"{path};assembly={key.assembly.GetName().Name}", UriKind.Relative);
			});
	}
}
