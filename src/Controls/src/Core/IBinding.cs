#nullable enable

namespace Microsoft.Maui.Controls
{
	/// <summary>A binding that can be assigned with <see cref="BindableObject.SetBinding(BindableProperty, IBinding)"/>.</summary>
	/// <remarks>
	/// Implemented by <see cref="BindingBase"/> and by the slim compiled bindings, such as
	/// <see cref="Internals.OneWayBindingSlim{TSource, TProperty}"/>. Only .NET MAUI can implement this interface.
	/// </remarks>
	public interface IBinding
	{
		/// <summary>Gets the requested binding mode. <see cref="BindingMode.Default"/> uses the default mode of the target property.</summary>
		BindingMode Mode { get; }

		/// <summary>Updates the target, or the source when <paramref name="fromTarget"/> is <see langword="true"/>.</summary>
		internal void Apply(bool fromTarget);

		/// <summary>Applies the binding to a new binding context or target.</summary>
		internal void Apply(object? context, BindableObject target, BindableProperty property, bool fromBindingContextChanged, SetterSpecificity specificity);

		/// <summary>Detaches the binding from its binding context, and from its target unless <paramref name="fromBindingContextChanged"/>.</summary>
		internal void Unapply(bool fromBindingContextChanged = false);

		/// <summary>
		/// Returns an unapplied binding with the same configuration, for another target. A binding is applied to one target, so a
		/// <see cref="Setter"/>, which can apply its value to many, applies a copy to each.
		/// </summary>
		internal IBinding Clone();
	}
}
