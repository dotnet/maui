#nullable enable
using System;
using System.IO;
using System.Reflection;

namespace Microsoft.Maui.Platform
{
	internal static class ReflectionExtensions
	{
		internal static object[]? GetCustomAttributesSafe(this Assembly assembly, Type attrType)
		{
			try
			{
				return assembly.GetCustomAttributes(attrType, true);
			}
			catch (FileNotFoundException ex)
			{
				// Sometimes the previewer doesn't actually have everything required for these loads to work
				System.Diagnostics.Debug.WriteLine($"Unable to read {attrType} attributes from {assembly.GetName().Name}: {ex.GetType().Name}");
			}

			return null;
		}

		public static bool IsInstanceOfType(this Type self, object o)
		{
			return self.IsAssignableFrom(o.GetType());
		}
	}
}