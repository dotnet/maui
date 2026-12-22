#nullable enable
using System.ComponentModel;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>Shared instances of value converters, which the XAML source generator passes to compiled bindings.</summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public static class ConverterHelper
	{
		/// <summary>Returns the instance of <typeparamref name="TConverter"/> that every caller shares.</summary>
		/// <typeparam name="TConverter">A converter without state, whose instances all convert the same way.</typeparam>
		/// <remarks>
		/// The XAML source generator passes it for a converter element that sets no properties, such as
		/// <c>&lt;Binding.Converter&gt;&lt;local:MyConverter /&gt;&lt;/Binding.Converter&gt;</c>, instead of creating a
		/// converter for every binding. A converter that keeps state between conversions must be a resource or set a property.
		/// </remarks>
		public static TConverter GetInstance<TConverter>()
			where TConverter : class, IValueConverter, new()
			=> Shared<TConverter>.Instance;

		static class Shared<TConverter>
			where TConverter : class, IValueConverter, new()
		{
			public static readonly TConverter Instance = new();
		}
	}
}
