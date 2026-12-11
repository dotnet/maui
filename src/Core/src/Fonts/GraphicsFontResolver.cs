#nullable enable
using System;
using System.Collections.Generic;

namespace Microsoft.Maui
{
	/// <summary>
	/// Lets <see cref="Microsoft.Maui.Graphics.ICanvas"/> use fonts registered through <c>ConfigureFonts</c>.
	/// </summary>
	/// <remarks>
	/// Microsoft.Maui.Graphics sits below this assembly and cannot see <see cref="IFontRegistrar"/>, so on its
	/// own it resolves font names only against platform fonts and app assets. Only registered names are
	/// routed through <see cref="IFontManager"/>; anything else keeps resolving the way Graphics always has.
	/// </remarks>
	static partial class GraphicsFontResolver
	{
		public static void Install(IFontRegistrar fontRegistrar, IFontManager fontManager) =>
			Install(fontRegistrar, () => fontManager);

		// The font manager is resolved on first use so registering fonts does not create it at startup.
		public static void Install(IFontRegistrar fontRegistrar, Func<IFontManager?> getFontManager) =>
			InstallPlatformResolver(fontRegistrar, new Lazy<IFontManager?>(getFontManager));

		internal sealed class AppLifetime : IDisposable
		{
			internal AppLifetime(IFontRegistrar fontRegistrar, Func<IFontManager?> getFontManager) =>
				InstallPlatformResolver(fontRegistrar, new Lazy<IFontManager?>(getFontManager), this);

			internal IDisposable? Installation { private get; set; }

			public void Dispose()
			{
				Installation?.Dispose();
				Installation = null;
			}
		}

		static partial void InstallPlatformResolver(IFontRegistrar fontRegistrar, Lazy<IFontManager?> fontManager, AppLifetime? lifetime = null);

		static void SetResolver<T>(Func<T?> get, Action<T?> set, T? resolver, AppLifetime? lifetime)
			where T : Delegate
		{
			if (lifetime is null)
				set(resolver);
			else
				lifetime.Installation = new ResolverInstallation<T>(get, set, resolver);
		}

		sealed class ResolverInstallation<T> : IDisposable where T : Delegate
		{
			static readonly LinkedList<ResolverInstallation<T>> Installations = new();
			readonly Func<T?> _get;
			readonly Action<T?> _set;
			readonly T? _resolver;
			T? _previous;
			readonly LinkedListNode<ResolverInstallation<T>> _node;

			internal ResolverInstallation(Func<T?> get, Action<T?> set, T? resolver)
			{
				_get = get;
				_set = set;
				_resolver = resolver;
				lock (Installations)
				{
					_previous = get();
					_node = Installations.AddLast(this);
					set(resolver);
				}
			}

			public void Dispose()
			{
				lock (Installations)
				{
					if (_node.List is null)
						return;

					// Bypass an app disposed before the app that replaced its resolver.
					if (_node.Next is { Value: var next })
					{
						if (ReferenceEquals(next._previous, _resolver))
							next._previous = _previous;
					}
					else if (ReferenceEquals(_get(), _resolver))
						_set(_previous);

					Installations.Remove(_node);
				}
			}
		}
	}
}
