#nullable disable
using System;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	internal class ImmutableBrush : SolidColorBrush
	{
		static readonly BindablePropertyKey ColorPropertyKey =
			BindableProperty<Color>.CreateReadOnlyCompatible(nameof(Color), typeof(ImmutableBrush), null);

		[BindableProperty<Color>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public new static readonly BindableProperty ColorProperty = ColorPropertyKey.BindableProperty;

		public ImmutableBrush(Color color)
		{
			SetValueTyped<Color>(ColorPropertyKey, color);
		}

		public override Color Color
		{
			get => GetValue((BindableProperty<Color>)ColorProperty);
			set { }
		}

		private protected override void OnParentChangingCore(Element oldParent, Element newParent)
		{
			throw new InvalidOperationException("Parent cannot be set on this Brush.");
		}
	}
}
