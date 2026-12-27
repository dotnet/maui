#nullable disable
namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// Base class for all transforms that can be applied to shapes.
	/// </summary>
	[System.ComponentModel.TypeConverter(typeof(TransformTypeConverter))]
	public class Transform : BindableObject
	{
		/// <summary>Bindable property for <see cref="Value"/>.</summary>
		[BindableProperty<Matrix>]
		public static readonly BindableProperty ValueProperty =
		   BindableProperty<Matrix>.CreateCompatible(nameof(Value), typeof(Transform), new Matrix());

		/// <summary>
		/// Gets or sets the transformation matrix. This is a bindable property.
		/// </summary>
		public Matrix Value
		{
			set { SetValue((BindableProperty<Matrix>)ValueProperty, value); }
			get { return GetValue((BindableProperty<Matrix>)ValueProperty); }
		}
	}
}
