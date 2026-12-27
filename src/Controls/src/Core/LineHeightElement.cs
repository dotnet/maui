#nullable disable
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	static class LineHeightElement
	{
		/// <summary>Bindable property for <see cref="ILineHeightElement.LineHeight"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty LineHeightProperty =
			BindableProperty<double>.CreateCompatible(nameof(ILineHeightElement.LineHeight), typeof(ILineHeightElement), -1.0d,
									propertyChanged: OnLineHeightChanged);

		static void OnLineHeightChanged(BindableObject bindable, double oldValue, double newValue)
		{
			((ILineHeightElement)bindable).OnLineHeightChanged(oldValue, newValue);
		}

	}
}