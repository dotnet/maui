#nullable enable
using System;
using System.ComponentModel;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>
	/// For use by generated code. Attaches conversions of values to the type of the bindable property they are applied to,
	/// for values whose type is only known at runtime: the result of a value converter or a <see cref="MultiBinding"/>,
	/// or a dynamic resource.
	/// </summary>
	/// <remarks>
	/// A conversion runs before the runtime's own conversion and must produce what that conversion would. For example,
	/// it calls an implicit operator directly instead of letting the runtime look it up with reflection, and returns any
	/// value it doesn't handle unchanged. As it depends only on the type of the property, the first conversion attached
	/// for a dynamic resource is kept on the property and serves every dynamic resource applied to it.
	/// </remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public static class TargetValueConversion
	{
		/// <summary>Converts the values that <paramref name="binding"/> applies to its target property.</summary>
		/// <param name="binding">The binding.</param>
		/// <param name="convert">The conversion to the type of the target property.</param>
		public static void SetConversion(TypedBindingBase binding, Func<object?, object?> convert)
			=> (binding ?? throw new ArgumentNullException(nameof(binding))).TargetConversion = convert ?? throw new ArgumentNullException(nameof(convert));

		/// <summary>Converts the values that <paramref name="binding"/> applies to its target property.</summary>
		/// <param name="binding">The binding.</param>
		/// <param name="convert">The conversion to the type of the target property.</param>
		public static void SetConversion(MultiBinding binding, Func<object?, object?> convert)
			=> (binding ?? throw new ArgumentNullException(nameof(binding))).TargetConversion = convert ?? throw new ArgumentNullException(nameof(convert));

		/// <summary>Converts the values of <paramref name="resource"/> when a setter or an <see cref="AppThemeBinding"/> applies it to a property.</summary>
		/// <param name="resource">The dynamic resource.</param>
		/// <param name="convert">The conversion to the type of the property the resource is applied to.</param>
		public static void SetConversion(DynamicResource resource, Func<object?, object?> convert)
			=> (resource ?? throw new ArgumentNullException(nameof(resource))).TargetConversion = convert ?? throw new ArgumentNullException(nameof(convert));

		/// <summary>Sets <paramref name="property"/> to track the resource with the key <paramref name="key"/>, converting its values.</summary>
		/// <param name="bindable">The object whose property tracks the resource.</param>
		/// <param name="property">The property.</param>
		/// <param name="key">The key of the resource.</param>
		/// <param name="convert">The conversion to the type of <paramref name="property"/>.</param>
		public static void SetDynamicResource(BindableObject bindable, BindableProperty property, string key, Func<object?, object?> convert)
		{
			if (bindable is null)
				throw new ArgumentNullException(nameof(bindable));
			if (convert is null)
				throw new ArgumentNullException(nameof(convert));

			(property ?? throw new ArgumentNullException(nameof(property))).ResourceConversion ??= convert;
			bindable.SetDynamicResource(property, key);
		}
	}
}
