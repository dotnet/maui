#nullable disable
namespace Microsoft.Maui.Controls
{
	static class PaddingElement
	{
		/// <summary>Bindable property for <see cref="IPaddingElement.Padding"/>.</summary>
		[BindableProperty<Thickness>]
		public static readonly BindableProperty PaddingProperty = BindableProperty<Thickness>.CreateCompatible(nameof(IPaddingElement.Padding), typeof(IPaddingElement), default(Thickness),
			propertyChanged: (bindable, oldValue, newValue) => ((IPaddingElement)bindable).OnPaddingPropertyChanged(oldValue, newValue),
			defaultValueCreator: bindable => ((IPaddingElement)bindable).PaddingDefaultValueCreator());

		/// <summary>Bindable property for attached property <c>PaddingLeft</c>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty PaddingLeftProperty =
			BindableProperty<double>.CreateCompatible("PaddingLeft", typeof(IPaddingElement), default(double),
									propertyChanged: OnPaddingLeftChanged);

		static void OnPaddingLeftChanged(BindableObject bindable, double oldValue, double newValue)
		{
			var padding = bindable.GetValue((BindableProperty<Thickness>)PaddingProperty);
			padding.Left = newValue;
			bindable.SetValue((BindableProperty<Thickness>)PaddingProperty, padding);
		}

		/// <summary>Bindable property for attached property <c>PaddingTop</c>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty PaddingTopProperty =
			BindableProperty<double>.CreateCompatible("PaddingTop", typeof(IPaddingElement), default(double),
									propertyChanged: OnPaddingTopChanged);

		static void OnPaddingTopChanged(BindableObject bindable, double oldValue, double newValue)
		{
			var padding = bindable.GetValue((BindableProperty<Thickness>)PaddingProperty);
			padding.Top = newValue;
			bindable.SetValue((BindableProperty<Thickness>)PaddingProperty, padding);
		}

		/// <summary>Bindable property for attached property <c>PaddingRight</c>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty PaddingRightProperty =
			BindableProperty<double>.CreateCompatible("PaddingRight", typeof(IPaddingElement), default(double),
									propertyChanged: OnPaddingRightChanged);

		static void OnPaddingRightChanged(BindableObject bindable, double oldValue, double newValue)
		{
			var padding = bindable.GetValue((BindableProperty<Thickness>)PaddingProperty);
			padding.Right = newValue;
			bindable.SetValue((BindableProperty<Thickness>)PaddingProperty, padding);
		}

		/// <summary>Bindable property for attached property <c>PaddingBottom</c>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty PaddingBottomProperty =
			BindableProperty<double>.CreateCompatible("PaddingBottom", typeof(IPaddingElement), default(double),
									propertyChanged: OnPaddingBottomChanged);

		static void OnPaddingBottomChanged(BindableObject bindable, double oldValue, double newValue)
		{
			var padding = bindable.GetValue((BindableProperty<Thickness>)PaddingProperty);
			padding.Bottom = newValue;
			bindable.SetValue((BindableProperty<Thickness>)PaddingProperty, padding);
		}
	}
}