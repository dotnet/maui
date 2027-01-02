#nullable enable
using System;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Declares that a field of type <see cref="BindableProperty"/> holds a <see cref="BindableProperty{T}"/>.
	/// </summary>
	/// <typeparam name="T">The type of the values of the property.</typeparam>
	/// <remarks>
	/// <para>
	/// Changing the type of a public field from <see cref="BindableProperty"/> to <see cref="BindableProperty{T}"/> breaks
	/// assemblies that were compiled against it. The source generators of compiled bindings read this attribute instead, and
	/// create bindings that read and write the values of the property without boxing them.
	/// </para>
	/// <para>
	/// The field must be initialized with a <see cref="BindableProperty{T}"/> of the same <typeparamref name="T"/>, and
	/// <see cref="DefaultBindingMode"/> must be the default binding mode that it is created with. The attribute is only read at
	/// compile time, and trimming removes it.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// [BindableProperty&lt;string&gt;]
	/// public static readonly BindableProperty TextProperty = BindableProperty&lt;string&gt;.CreateCompatible(nameof(Text), typeof(MyView), null);
	/// </code>
	/// </example>
	[AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
	public sealed class BindablePropertyAttribute<T> : Attribute
	{
		/// <summary>
		/// The default binding mode of the property, <see cref="BindingMode.OneWay"/> unless set. It lets the source generators
		/// create the binding of the mode that a binding without an explicit mode realizes, also for a property of a referenced
		/// assembly, instead of resolving the mode at runtime.
		/// </summary>
		public BindingMode DefaultBindingMode { get; set; } = BindingMode.OneWay;
	}
}
