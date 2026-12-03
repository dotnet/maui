#nullable disable
namespace Microsoft.Maui.Controls
{
	static class PaddingElement
	{
		/// <summary>Bindable property for <see cref="IPaddingElement.Padding"/>.</summary>
		public static readonly BindableProperty PaddingProperty = BindableProperty<Thickness>.CreateCompatible(nameof(IPaddingElement.Padding), typeof(IPaddingElement), default(Thickness),
			propertyChanged: (bindable, oldValue, newValue) => ((IPaddingElement)bindable).OnPaddingPropertyChanged(oldValue, newValue),
			defaultValueCreator: bindable => ((IPaddingElement)bindable).PaddingDefaultValueCreator());

		/// <summary>Bindable property for attached property <c>PaddingLeft</c>.</summary>
		public static readonly BindableProperty PaddingLeftProperty =
			BindableProperty.Create("PaddingLeft", typeof(double), typeof(IPaddingElement), default(double),
									propertyChanged: OnPaddingLeftChanged);

		static void OnPaddingLeftChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var padding = bindable.GetValue((BindableProperty<Thickness>)PaddingProperty);
			padding.Left = (double)newValue;
			bindable.SetValue((BindableProperty<Thickness>)PaddingProperty, padding);
		}

		/// <summary>Bindable property for attached property <c>PaddingTop</c>.</summary>
		public static readonly BindableProperty PaddingTopProperty =
			BindableProperty.Create("PaddingTop", typeof(double), typeof(IPaddingElement), default(double),
									propertyChanged: OnPaddingTopChanged);

		static void OnPaddingTopChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var padding = bindable.GetValue((BindableProperty<Thickness>)PaddingProperty);
			padding.Top = (double)newValue;
			bindable.SetValue((BindableProperty<Thickness>)PaddingProperty, padding);
		}

		/// <summary>Bindable property for attached property <c>PaddingRight</c>.</summary>
		public static readonly BindableProperty PaddingRightProperty =
			BindableProperty.Create("PaddingRight", typeof(double), typeof(IPaddingElement), default(double),
									propertyChanged: OnPaddingRightChanged);

		static void OnPaddingRightChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var padding = bindable.GetValue((BindableProperty<Thickness>)PaddingProperty);
			padding.Right = (double)newValue;
			bindable.SetValue((BindableProperty<Thickness>)PaddingProperty, padding);
		}

		/// <summary>Bindable property for attached property <c>PaddingBottom</c>.</summary>
		public static readonly BindableProperty PaddingBottomProperty =
			BindableProperty.Create("PaddingBottom", typeof(double), typeof(IPaddingElement), default(double),
									propertyChanged: OnPaddingBottomChanged);

		static void OnPaddingBottomChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var padding = bindable.GetValue((BindableProperty<Thickness>)PaddingProperty);
			padding.Bottom = (double)newValue;
			bindable.SetValue((BindableProperty<Thickness>)PaddingProperty, padding);
		}
	}
}