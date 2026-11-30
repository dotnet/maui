#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Reflection;
using Microsoft.Extensions.Logging;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Provides helpers for source-generated <see cref="IQueryAttributable"/> implementations.
	/// </summary>
	/// <remarks>
	/// The conversion depends on where a parameter came from (navigation, <see cref="ShellContent.QueryString"/> or
	/// <see cref="ShellContent.QueryParameters"/>), which is not visible through <see cref="IDictionary{TKey, TValue}"/>.
	/// </remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public static class QueryPropertyConversion
	{
		/// <summary>Converts a query parameter value for a <see cref="string"/> property.</summary>
		/// <param name="query">The query passed to the query-property application method.</param>
		/// <param name="queryId">The query parameter name.</param>
		/// <param name="value">The query parameter value.</param>
		/// <returns>The value to assign to the property.</returns>
		public static string? ConvertToString(IDictionary<string, object> query, string queryId, object? value)
		{
			if (value is null)
				return null;

			var parameters = query as ShellRouteParameters;
			if (parameters?.IsShellContentQueryParameter(queryId) == true)
				return Convert.ToString(value, CultureInfo.InvariantCulture);

			if (parameters?.IsShellContentQueryStringParameter(queryId) == true)
				return (string)value;

			return WebUtility.UrlDecode((string)value);
		}

		/// <summary>Gets the culture used to convert a query parameter value for a non-<see cref="string"/> property.</summary>
		/// <param name="query">The query passed to the query-property application method.</param>
		/// <param name="queryId">The query parameter name.</param>
		/// <returns>The format provider to pass to <see cref="Convert.ChangeType(object, Type, IFormatProvider)"/>.</returns>
		public static IFormatProvider GetFormatProvider(IDictionary<string, object> query, string queryId) =>
			query is ShellRouteParameters parameters && parameters.IsShellContentParameter(queryId)
				? CultureInfo.InvariantCulture
				: CultureInfo.CurrentCulture;

		[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "This compatibility diagnostic only checks for the QueryProperty attribute; it does not enumerate setters or apply values.")]
		internal static void ThrowIfQueryPropertySourceGenerationIsMissing(object target)
		{
			var type = target.GetType();
			if (type.IsDefined(typeof(QueryPropertyAttribute), inherit: true))
				ThrowQueryPropertySourceGenerationFailure(type);
		}

		/// <summary>Validates that the target's runtime type has a generated query-property implementation.</summary>
		/// <param name="target">The instance receiving query properties.</param>
		/// <param name="implementationType">The type declaring the generated implementation.</param>
		[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "This compatibility guard reflects over derived runtime types to preserve runtime QueryProperty lookup; generated implementations avoid reflection.")]
		[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "Only derived runtime types without their own generated handler reach this compatibility guard.")]
		public static void ValidateGeneratedQueryProperties(object target, Type implementationType)
		{
			if (target is null)
				throw new ArgumentNullException(nameof(target));
			if (implementationType is null)
				throw new ArgumentNullException(nameof(implementationType));

			var type = target.GetType();
			if (type != implementationType)
			{
				if (type.GetCustomAttributes(typeof(QueryPropertyAttribute), inherit: false).Length > 0)
					ThrowQueryPropertySourceGenerationFailure(type);

				foreach (QueryPropertyAttribute attribute in implementationType.GetCustomAttributes(typeof(QueryPropertyAttribute), inherit: true))
				{
					var generatedProperty = implementationType.GetRuntimeProperty(attribute.Name);
					var runtimeProperty = type.GetRuntimeProperty(attribute.Name);
					if (generatedProperty is null
						|| runtimeProperty is null
						|| generatedProperty.DeclaringType != runtimeProperty.DeclaringType
						|| generatedProperty.PropertyType != runtimeProperty.PropertyType)
						ThrowQueryPropertySourceGenerationFailure(type);
				}
			}
		}

		internal static void ThrowQueryPropertySourceGenerationFailure(Type type)
		{
			var message = $"The type '{type.FullName}' uses [QueryProperty], but the MAUI source generator did not generate a compatible {nameof(IQueryAttributable)} implementation. Rebuild the type as partial with the .NET MAUI 12 source generator enabled, or remove its [QueryProperty] attributes and handle the values in {nameof(IQueryAttributable)}.{nameof(IQueryAttributable.ApplyQueryAttributes)}.";
			MauiLogger<ShellContent>.Log(LogLevel.Error, message);
			throw new InvalidOperationException(message);
		}
	}
}
