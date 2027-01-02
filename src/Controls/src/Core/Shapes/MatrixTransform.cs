#nullable disable
namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// A transform that uses a <see cref="Matrix"/> to perform arbitrary linear transformations.
	/// </summary>
	public class MatrixTransform : Transform
	{
		/// <summary>Bindable property for <see cref="Matrix"/>.</summary>
		[BindableProperty<Matrix>]
		public static readonly BindableProperty MatrixProperty =
			BindableProperty<Matrix>.CreateCompatible(nameof(Matrix), typeof(MatrixTransform), new Matrix(),
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>
		/// Gets or sets the transformation matrix. This is a bindable property.
		/// </summary>
		public Matrix Matrix
		{
			set { SetValue((BindableProperty<Matrix>)MatrixProperty, value); }
			get { return GetValue((BindableProperty<Matrix>)MatrixProperty); }
		}

		static void OnTransformPropertyChanged(BindableObject bindable, Matrix oldValue, Matrix newValue)
		{
			(bindable as MatrixTransform).OnTransformPropertyChanged();
		}

		void OnTransformPropertyChanged()
		{
			Value = Matrix;
		}
	}
}
