#nullable enable
using System;
using System.ComponentModel;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>A <see cref="BindingBase"/> that applies a slim compiled binding, for an API that only takes a <see cref="BindingBase"/>.</summary>
	/// <remarks>
	/// <para>
	/// The source generators assign it where a binding must be a <see cref="BindingBase"/>: a binding of a
	/// <see cref="MultiBinding"/>, whose bindings update its own properties of type <see cref="object"/>, and
	/// <see cref="Picker.ItemDisplayBinding"/>. Applying, unapplying and cloning it applies, unapplies and clones the slim
	/// binding, which updates its target itself, so the adapter isn't involved when the source changes.
	/// </para>
	/// <para>
	/// The <see cref="BindingBase.Mode"/> is the mode of the slim binding. <see cref="BindingBase.StringFormat"/>,
	/// <see cref="BindingBase.FallbackValue"/> and <see cref="BindingBase.TargetNullValue"/> aren't used.
	/// </para>
	/// </remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public sealed class BindingSlimAdapter : BindingBase
	{
		readonly IBinding _binding;

		/// <summary>Creates a <see cref="BindingBase"/> that applies <paramref name="binding"/>.</summary>
		/// <param name="binding">
		/// A slim binding, such as <see cref="OneWayBindingSlim{TSource, TProperty}"/>, or a <see cref="SourcedBindingSlim"/>.
		/// </param>
		/// <exception cref="ArgumentException"><paramref name="binding"/> is a <see cref="BindingBase"/>.</exception>
		public BindingSlimAdapter(IBinding binding)
		{
			ArgumentNullException.ThrowIfNull(binding);
			if (binding is BindingBase)
				throw new ArgumentException($"{nameof(BindingSlimAdapter)} only applies a slim binding.", nameof(binding));

			_binding = binding;
			Mode = binding.Mode;
		}

		internal IBinding Binding => _binding;

		internal override void Apply(bool fromTarget)
		{
			base.Apply(fromTarget);
			_binding.Apply(fromTarget);
		}

		internal override void Apply(object? context, BindableObject bindObj, BindableProperty targetProperty, bool fromBindingContextChanged, SetterSpecificity specificity)
		{
			base.Apply(context, bindObj, targetProperty, fromBindingContextChanged, specificity);
			_binding.Apply(context, bindObj, targetProperty, fromBindingContextChanged, specificity);
		}

		internal override void Unapply(bool fromBindingContextChanged = false)
		{
			_binding.Unapply(fromBindingContextChanged);
			base.Unapply(fromBindingContextChanged);
		}

		internal override BindingBase Clone() => new BindingSlimAdapter(_binding.Clone());
	}
}
