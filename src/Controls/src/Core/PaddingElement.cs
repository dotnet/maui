#nullable disable
namespace Microsoft.Maui.Controls
{
	static class PaddingElement
	{
		internal static readonly BindableProperty<Thickness> TypedPaddingProperty =
			BindableProperty<Thickness>.CreateCompatible(nameof(IPaddingElement.Padding), typeof(IPaddingElement), default(Thickness),
				propertyChanged: (bindable, oldValue, newValue) => ((IPaddingElement)bindable).OnPaddingPropertyChanged(oldValue, newValue),
				defaultValueCreator: bindable => ((IPaddingElement)bindable).PaddingDefaultValueCreator());

		/// <summary>Bindable property for <see cref="IPaddingElement.Padding"/>.</summary>
		public static readonly BindableProperty PaddingProperty = TypedPaddingProperty;

		/// <summary>Bindable property for attached property <c>PaddingLeft</c>.</summary>
		public static readonly BindableProperty PaddingLeftProperty =
			BindableProperty.Create("PaddingLeft", typeof(double), typeof(IPaddingElement), default(double),
									propertyChanged: OnPaddingLeftChanged);

		static void OnPaddingLeftChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var padding = bindable.GetValue(TypedPaddingProperty);
			padding.Left = (double)newValue;
			bindable.SetValue(TypedPaddingProperty, padding);
		}

		/// <summary>Bindable property for attached property <c>PaddingTop</c>.</summary>
		public static readonly BindableProperty PaddingTopProperty =
			BindableProperty.Create("PaddingTop", typeof(double), typeof(IPaddingElement), default(double),
									propertyChanged: OnPaddingTopChanged);

		static void OnPaddingTopChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var padding = bindable.GetValue(TypedPaddingProperty);
			padding.Top = (double)newValue;
			bindable.SetValue(TypedPaddingProperty, padding);
		}

		/// <summary>Bindable property for attached property <c>PaddingRight</c>.</summary>
		public static readonly BindableProperty PaddingRightProperty =
			BindableProperty.Create("PaddingRight", typeof(double), typeof(IPaddingElement), default(double),
									propertyChanged: OnPaddingRightChanged);

		static void OnPaddingRightChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var padding = bindable.GetValue(TypedPaddingProperty);
			padding.Right = (double)newValue;
			bindable.SetValue(TypedPaddingProperty, padding);
		}

		/// <summary>Bindable property for attached property <c>PaddingBottom</c>.</summary>
		public static readonly BindableProperty PaddingBottomProperty =
			BindableProperty.Create("PaddingBottom", typeof(double), typeof(IPaddingElement), default(double),
									propertyChanged: OnPaddingBottomChanged);

		static void OnPaddingBottomChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var padding = bindable.GetValue(TypedPaddingProperty);
			padding.Bottom = (double)newValue;
			bindable.SetValue(TypedPaddingProperty, padding);
		}
	}
}