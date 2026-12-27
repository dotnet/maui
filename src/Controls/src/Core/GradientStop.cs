#nullable disable
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>Represents a color and offset within a <see cref="GradientBrush"/>.</summary>
	public class GradientStop : Element
	{
		/// <summary>Bindable property for <see cref="Color"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty ColorProperty = BindableProperty<Color>.CreateCompatible(
			nameof(Color), typeof(GradientStop), null);

		/// <summary>Gets or sets the color of this gradient stop. This is a bindable property.</summary>
		public Color Color
		{
			get => GetValue((BindableProperty<Color>)ColorProperty);
			set => SetValue((BindableProperty<Color>)ColorProperty, value);
		}

		/// <summary>Bindable property for <see cref="Offset"/>.</summary>
		[BindableProperty<float>]
		public static readonly BindableProperty OffsetProperty = BindableProperty<float>.CreateCompatible(
			nameof(Offset), typeof(GradientStop), 0f);

		/// <summary>Gets or sets the position of this gradient stop (0.0 to 1.0). This is a bindable property.</summary>
		public float Offset
		{
			get => GetValue((BindableProperty<float>)OffsetProperty);
			set => SetValue((BindableProperty<float>)OffsetProperty, value);
		}

		/// <summary>Initializes a new instance of the <see cref="GradientStop"/> class.</summary>
		public GradientStop() { }

		/// <summary>Initializes a new instance of the <see cref="GradientStop"/> class with the specified color and offset.</summary>
		/// <param name="color">The color of this gradient stop.</param>
		/// <param name="offset">The position of this gradient stop (0.0 to 1.0).</param>
		public GradientStop(Color color, float offset)
		{
			Color = color;
			Offset = offset;
		}

		// Explicit crefs replace legacy unqualified inheritdoc entries during mdoc import.
		/// <inheritdoc cref="object.Equals(object)"/>
		/// <summary>Determines whether the specified object is equal to the current <see cref="GradientStop"/>, using an approximate comparison for <see cref="Offset"/>.</summary>
		/// <param name="obj">The object to compare with the current object.</param>
		/// <returns><see langword="true"/> if the specified object is a <see cref="GradientStop"/> with the same <see cref="Color"/> and an <see cref="Offset"/> value within a small tolerance of the current object; otherwise, <see langword="false"/>.</returns>
		public override bool Equals(object obj)
		{
			if (!(obj is GradientStop dest))
				return false;

			return Color == dest.Color && global::System.Math.Abs(Offset - dest.Offset) < 0.00001;
		}

		/// <inheritdoc cref="object.GetHashCode"/>
		/// <summary>Serves as the default hash function.</summary>
		/// <returns>A hash code for the current object.</returns>
		public override int GetHashCode() => Color is null ? 0 : Color.GetHashCode();
	}
}