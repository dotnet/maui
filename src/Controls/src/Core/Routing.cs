#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace Microsoft.Maui.Controls
{
	/// <summary>Provides methods and properties to manage URI-based navigation routes in Shell applications.</summary>
	public static class Routing
	{
		static int s_routeCount = 0;
		static Dictionary<string, RouteFactory> s_routes = new(StringComparer.Ordinal);
		static Dictionary<string, Page> s_implicitPageRoutes = new(StringComparer.Ordinal);
		// The registered-route layer only changes on RegisterRoute/UnRegisterRoute/Clear; implicit
		// page routes change on every navigation and are layered on top of it.
		static RouteKeyIndex s_registeredRouteKeys;
		static RouteKeyIndex s_routeKeys;

		// Parsed templates for routes that contain "{param}" segments. The key
		// here is the same key used in <see cref="s_routes"/> (e.g.
		// "product/{sku}"); routes without templated segments are absent from
		// this dictionary so the literal fast paths remain unaffected.
		static Dictionary<string, RouteTemplate> s_routeTemplates = new(StringComparer.Ordinal);

		const string ImplicitPrefix = "IMPL_";
		const string DefaultPrefix = "D_FAULT_";
		internal const string PathSeparator = "/";

		// We only need these while a navigation is happening 
		internal static void ClearImplicitPageRoutes()
		{
			s_implicitPageRoutes.Clear();
			s_routeKeys = null;
		}

		internal static Page RegisterImplicitPageRoute(Page page)
		{
			var route = GetRoute(page);
			if (!IsUserDefined(route))
			{
				s_implicitPageRoutes.TryGetValue(route, out var previousPage);
				s_implicitPageRoutes[route] = page;
				s_routeKeys = null;

				return previousPage;
			}

			return null;
		}

		internal static void UnregisterImplicitPageRoute(Page page, string route, Page previousPage = null)
		{
			if (s_implicitPageRoutes.TryGetValue(route, out var registeredPage) &&
				ReferenceEquals(registeredPage, page))
			{
				if (previousPage is not null)
				{
					s_implicitPageRoutes[route] = previousPage;
				}
				else
				{
					s_implicitPageRoutes.Remove(route);
				}

				s_routeKeys = null;
			}
		}

		// Shell works much better if the entire nav stack can be represented by a string
		// If the users pushes pages without using routes we want these page keys tracked
		internal static void RegisterImplicitPageRoutes(Shell shell)
		{
			foreach (var page in GetPushedPages(shell))
			{
				RegisterImplicitPageRoute(page);
			}
		}

		internal static IEnumerable<Page> GetPushedPages(Shell shell)
		{
			foreach (var item in shell.Items)
			{
				foreach (var section in item.Items)
				{
					var navigationStackCount = section.Navigation.NavigationStack.Count;
					for (int i = 1; i < navigationStackCount; i++)
					{
						yield return section.Navigation.NavigationStack[i];
					}
					var navigationModalStackCount = section.Navigation.ModalStack.Count;
					for (int i = 0; i < navigationModalStackCount; i++)
					{
						var page = section.Navigation.ModalStack[i];
						yield return page;

						if (page is INavigationPageController np)
						{
							foreach (var npPages in np.Pages)
							{
								yield return npPages;
							}
						}
					}
				}
			}
		}

		internal static string GenerateImplicitRoute(string source)
		{
			if (IsImplicit(source))
				return source;

			return String.Concat(ImplicitPrefix, source);
		}

		internal static bool IsImplicit(string source)
		{
			return source.StartsWith(ImplicitPrefix, StringComparison.Ordinal);
		}

		internal static bool IsImplicit(BindableObject source)
		{
			return IsImplicit(GetRoute(source));
		}

		internal static bool IsDefault(string source)
		{
			return source.StartsWith(DefaultPrefix, StringComparison.Ordinal);
		}

		internal static bool IsDefault(BindableObject source)
		{
			return IsDefault(GetRoute(source));
		}

		internal static bool IsUserDefined(BindableObject source)
		{
			if (source == null)
				return false;

			return IsUserDefined(GetRoute(source));
		}

		internal static bool IsUserDefined(string route)
		{
			if (route == null)
				return false;

			return !(IsDefault(route) || IsImplicit(route));
		}

		internal static void Clear()
		{
			s_implicitPageRoutes.Clear();
			s_routes.Clear();
			s_routeTemplates.Clear();
			s_registeredRouteKeys = null;
			s_routeKeys = null;
		}

		// Returns true when the supplied route key was registered with a
		// template segment such as "product/{sku}". Used by the URI matcher
		// to decide whether to capture path parameters for the route.
		internal static bool IsTemplateRoute(string route)
		{
			if (string.IsNullOrEmpty(route))
				return false;

			return s_routeTemplates.ContainsKey(route);
		}

		internal static bool TryGetRouteTemplate(string route, out RouteTemplate template)
		{
			return s_routeTemplates.TryGetValue(route, out template);
		}

		/// <summary>Bindable property for attached property <c>Route</c>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty RouteProperty = CreateRouteProperty();

		// Internal attached property storing the resolved route URI for pages
		// created from template routes (e.g. "product/seed-tomato" for a page
		// whose Route is "product/{sku}"). Used by GetNavigationState to build
		// Shell.CurrentState.Location without leaking template tokens. The
		// page's Route property always keeps the registered template key so
		// that factory lookups and stack comparisons work correctly.
		internal static readonly BindableProperty ResolvedRouteProperty = CreateResolvedRouteProperty();

		[UnconditionalSuppressMessage("ReflectionAnalysis", "IL2111:ReflectionToDynamicallyAccessedMembers",
			Justification = "Same as RouteProperty — BindableProperty only needs Get* methods, not RegisterRoute.")]
		private static BindableProperty CreateResolvedRouteProperty()
			=> BindableProperty<string>.CreateCompatible("ResolvedRoute", typeof(Routing), null);

		internal static string GetResolvedRoute(BindableObject obj)
			=> obj.GetValue((BindableProperty<string>)ResolvedRouteProperty);

		internal static void SetResolvedRoute(Element obj, string value)
			=> obj.SetValue((BindableProperty<string>)ResolvedRouteProperty, value);

		[UnconditionalSuppressMessage("ReflectionAnalysis", "IL2111:ReflectionToDynamicallyAccessedMembers",
			Justification = "The CreateAttached method has a DynamicallyAccessedMembers annotation for all public methods"
			+ "on the declaring type. This includes the Routing.RegisterRoute(string, Type) method which also has a "
			+ "DynamicallyAccessedMembers annotation and the trimmer can't guarantee the availability of the requirements"
			+ "of the method. `BindableProperty` only needs methods starting with `Get`, so `RegisterRoute` is never accessed via reflection.")]
		private static BindableProperty CreateRouteProperty()
			=> BindableProperty<string>.CreateCompatible("Route", typeof(Routing), null,
				defaultValueCreator: CreateDefaultRoute);

		static string CreateDefaultRoute(BindableObject bindable)
		{
			return $"{DefaultPrefix}{bindable.GetType().Name}{++s_routeCount}";
		}

		internal static RouteKeyIndex GetRouteKeys()
		{
			var keys = s_routeKeys;
			if (keys != null)
				return keys;

			var registered = s_registeredRouteKeys ??= new RouteKeyIndex(FormatRouteKeys(s_routes.Keys));
			keys = s_implicitPageRoutes.Count == 0
				? registered
				: new RouteKeyIndex(registered, FormatRouteKeys(s_implicitPageRoutes.Keys));

			return s_routeKeys = keys;
		}

		static IEnumerable<string> FormatRouteKeys(IEnumerable<string> keys)
		{
			foreach (var key in keys)
				yield return ShellUriHandler.FormatUri(key);
		}

		/// <summary>Gets or creates content for the specified route using dependency injection services.</summary>
		/// <param name="route">The route string to get or create content for.</param>
		/// <param name="services">Optional service provider for dependency injection when creating new content instances.</param>
		/// <returns>The Element associated with the route, or null if not found and cannot be created.</returns>
		public static Element GetOrCreateContent(string route, IServiceProvider services = null)
		{
			Element result = null;

			if (s_implicitPageRoutes.TryGetValue(route, out var page))
			{
				return page;
			}

			if (s_routes.TryGetValue(route, out var content))
				result = content.GetOrCreate(services);

			if (result != null)
				SetRoute(result, route);

			return result;
		}

		/// <summary>Gets the route string for the specified <see cref="BindableObject"/>.</summary>
		/// <param name="obj">The object to get the route from.</param>
		/// <returns>The route string associated with the object.</returns>
		public static string GetRoute(BindableObject obj)
		{
			return obj.GetValue((BindableProperty<string>)RouteProperty);
		}

		internal static string GetRoutePathIfNotImplicit(Element obj)
		{
			var source = GetRoute(obj);
			if (IsImplicit(source))
				return String.Empty;

			return $"{source}/";
		}

		/// <summary>Formats a list of route segments into a single route string.</summary>
		/// <param name="segments">The route segments to format.</param>
		/// <returns>The formatted route string.</returns>
		public static string FormatRoute(List<string> segments)
		{
			var route = FormatRoute(String.Join(PathSeparator, segments));
			return route;
		}

		/// <summary>Formats a route string.</summary>
		/// <param name="route">The route string to format.</param>
		/// <returns>The formatted route string.</returns>
		public static string FormatRoute(string route)
		{
			return route;
		}

		/// <summary>Registers a route with a custom factory for creating navigation content.</summary>
		/// <param name="route">The route string to register.</param>
		/// <param name="factory">The factory that creates elements for this route.</param>
		public static void RegisterRoute(string route, RouteFactory factory)
		{
			if (!String.IsNullOrWhiteSpace(route))
				route = FormatRoute(route);
			ValidateRoute(route, factory);

			s_routes[route] = factory;

			// Templates are an additive opt-in: any route that contains a
			// "{param}" segment is parsed and remembered alongside the literal
			// registration. Routes without templated segments never enter
			// s_routeTemplates so existing literal fast paths are unaffected.
			if (RouteTemplate.ContainsTemplateSyntax(route))
			{
				var template = RouteTemplate.Parse(route, out var error);
				if (template == null)
					throw new ArgumentException(error, nameof(route));

				if (template.HasParameters)
					s_routeTemplates[route] = template;
			}

			s_registeredRouteKeys = null;
			s_routeKeys = null;
		}

		/// <summary>Removes a previously registered route.</summary>
		/// <param name="route">The route string to unregister.</param>
		public static void UnRegisterRoute(string route)
		{
			if (s_routes.Remove(route))
			{
				s_routeTemplates.Remove(route);
				s_registeredRouteKeys = null;
				s_routeKeys = null;
			}
		}

		/// <summary>Registers a route with a type that will be instantiated for navigation.</summary>
		/// <param name="route">The route string to register.</param>
		/// <param name="type">The type to instantiate when navigating to this route.</param>
		public static void RegisterRoute(
			string route,
			[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] Type type)
		{
			RegisterRoute(route, new TypeRouteFactory(type));
		}

		/// <summary>Sets the route string for the specified <see cref="Element"/>.</summary>
		/// <param name="obj">The element to set the route on.</param>
		/// <param name="value">The route string to set.</param>
		public static void SetRoute(Element obj, string value)
		{
			obj.SetValue((BindableProperty<string>)RouteProperty, value);
		}

		internal static void ValidateForDuplicates(Element element, string route)
		{
			// If setting the same route to the same element, no need to validate
			var currentRoute = GetRoute(element);
			if (currentRoute == route)
			{
				return;
			}

			// Only validate user-defined routes
			if (string.IsNullOrEmpty(route) || !IsUserDefined(route))
			{
				return;
			}

			// Check for duplicate routes among siblings (elements with the same parent)
			var parent = element.Parent;
			if (parent == null)
			{
				return;
			}

			foreach (var child in parent.LogicalChildrenInternal)
			{
				if (child == element)
					continue;

				var siblingRoute = GetRoute(child);
				if (siblingRoute == route)
				{
					throw new ArgumentException(
						$"Duplicated Route: \"{route}\" is already registered to another element of type {child.GetType().Name}. " +
						$"Routes must be unique among siblings to avoid navigation conflicts.",
						nameof(route));
				}
			}
		}

		internal static void RemoveElementRoute(Element element)
		{
			// No longer needed with sibling-based validation, but keep for API compatibility
		}

		static void ValidateRoute(string route, RouteFactory routeFactory)
		{
			if (string.IsNullOrWhiteSpace(route))
				throw new ArgumentNullException(nameof(route), "Route cannot be an empty string");

			routeFactory = routeFactory ?? throw new ArgumentNullException(nameof(routeFactory), "Route Factory cannot be null");

			var uri = new Uri(route, UriKind.RelativeOrAbsolute);

			var parts = uri.OriginalString.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
			foreach (var part in parts)
			{
				if (IsImplicit(part))
					throw new ArgumentException($"Route contains invalid characters in \"{part}\"");
			}

			RouteFactory existingRegistration = null;
			if (s_routes.TryGetValue(route, out existingRegistration) && !existingRegistration.Equals(routeFactory))
				throw new ArgumentException($"Duplicated Route: \"{route}\"");
		}

		class TypeRouteFactory : RouteFactory
		{
			[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
			readonly Type _type;

			public TypeRouteFactory(
				[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] Type type)
			{
				_type = type;
			}

			public override Element GetOrCreate()
			{
				return (Element)Activator.CreateInstance(_type);
			}

			public override Element GetOrCreate(IServiceProvider services)
			{
				if (services != null)
				{
					return (Element)Extensions.DependencyInjection.ActivatorUtilities.GetServiceOrCreateInstance(services, _type);
				}

				return (Element)Activator.CreateInstance(_type);
			}

			public override bool Equals(object obj)
			{
				if ((obj is TypeRouteFactory typeRouteFactory))
					return typeRouteFactory._type == _type;

				return false;
			}

			public override int GetHashCode()
			{
				return _type.GetHashCode();
			}
		}
	}
}
