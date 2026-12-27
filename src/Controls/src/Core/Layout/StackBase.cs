#nullable disable
namespace Microsoft.Maui.Controls
{
	public abstract class StackBase : Layout, IStackLayout
	{

		/// <summary>Bindable property for <see cref="Spacing"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty SpacingProperty = BindableProperty<double>.CreateCompatible(nameof(Spacing), typeof(StackBase), 0d,
				propertyChanged: (bindable, oldvalue, newvalue) => ((IView)bindable).InvalidateMeasure());

		public double Spacing
		{
			get { return GetValue((BindableProperty<double>)SpacingProperty); }
			set { SetValue((BindableProperty<double>)SpacingProperty, value); }
		}
	}
}
