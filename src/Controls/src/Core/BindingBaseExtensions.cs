#nullable disable
using System.Runtime.CompilerServices;

namespace Microsoft.Maui.Controls
{
	static class BindingBaseExtensions
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static BindingMode GetRealizedMode(this BindingBase self, BindableProperty property)
			=> GetRealizedMode(self.Mode != BindingMode.Default ? self.Mode : self.GetDefaultBindingMode(property), property);

		/// <summary>The mode in which a binding of any type updates <paramref name="property"/>.</summary>
		public static BindingMode GetRealizedMode(this IBinding self, BindableProperty property)
			=> self is BindingBase binding ? binding.GetRealizedMode(property) : GetRealizedMode(self.Mode, property);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static BindingMode GetRealizedMode(BindingMode requestedMode, BindableProperty property)
		{
			var mode = requestedMode != BindingMode.Default ? requestedMode : property.DefaultBindingMode;

			if (mode == BindingMode.TwoWay && property.IsReadOnly)
				return BindingMode.OneWayToSource;

			return mode;
		}
	}
}