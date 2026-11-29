#nullable disable
namespace Microsoft.Maui.Controls
{
	public abstract class StackBase : Layout, IStackLayout
	{
		internal static readonly BindableProperty<double> TypedSpacingProperty = BindableProperty<double>.CreateCompatible(nameof(Spacing), typeof(StackBase), 0d,
				propertyChanged: (bindable, oldvalue, newvalue) => ((IView)bindable).InvalidateMeasure());

		/// <summary>Bindable property for <see cref="Spacing"/>.</summary>
		public static readonly BindableProperty SpacingProperty = TypedSpacingProperty;

		public double Spacing
		{
			get { return GetValue(TypedSpacingProperty); }
			set { SetValue(TypedSpacingProperty, value); }
		}
	}
}
