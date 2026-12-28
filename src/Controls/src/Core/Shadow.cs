#nullable disable
using System;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	public class Shadow : Element, IShadow
	{
		/// <summary>Bindable property for <see cref="Radius"/>.</summary>
		public static readonly BindableProperty RadiusProperty = BindableProperty.Create(nameof(Radius), typeof(float), typeof(Shadow), 10f);

		/// <summary>Bindable property for <see cref="Opacity"/>.</summary>
		public static readonly BindableProperty OpacityProperty = BindableProperty.Create(nameof(Opacity), typeof(float), typeof(Shadow), 1f);

		/// <summary>Bindable property for <see cref="Brush"/>.</summary>
		public static readonly BindableProperty BrushProperty = BindableProperty.Create(nameof(Brush), typeof(Brush), typeof(Shadow), Brush.Black);

		/// <summary>Bindable property for <see cref="Offset"/>.</summary>
		public static readonly BindableProperty OffsetProperty = BindableProperty.Create(nameof(Offset), typeof(Point), typeof(Shadow), null);

		Paint IShadow.Paint => Brush is { IsEmpty: false } brush ? (Paint)brush : null;

		internal readonly MergedStyle _mergedStyle;
		Brush _observedBrush;
		WeakBrushChangedProxy _brushProxy;
		EventHandler _brushChanged;

		public Shadow()
		{
			_mergedStyle = new MergedStyle(GetType(), this);
		}

		private protected override void OnBindablePropertySet(BindableProperty property, object original, object value, bool changed, bool willFirePropertyChanged)
		{
			base.OnBindablePropertySet(property, original, value, changed, willFirePropertyChanged);

			// Distinct brushes with the same color compare equal but still need separate subscriptions.
			if (property == BrushProperty)
			{
				UpdateBrushSubscription();
			}
		}

		void UpdateBrushSubscription()
		{
			var brush = Brush;
			var mutableBrush = brush is ImmutableBrush ? null : brush;
			if (ReferenceEquals(_observedBrush, mutableBrush))
			{
				return;
			}

			if (_observedBrush is not null)
			{
				RemoveOwnedThemeListener(_observedBrush);
				_brushProxy?.Unsubscribe();
			}

			_observedBrush = mutableBrush;
			if (mutableBrush is not null)
			{
				_brushChanged ??= OnBrushChanged;
				(_brushProxy ??= new()).Subscribe(mutableBrush, _brushChanged);
				AddOwnedThemeListener(mutableBrush);
			}
		}

		void OnBrushChanged(object sender, EventArgs e)
		{
			if (ReferenceEquals(sender, Brush))
			{
				OnPropertyChanged(nameof(Brush));
			}
		}

		public float Radius
		{
			get { return (float)GetValue(RadiusProperty); }
			set { SetValue(RadiusProperty, value); }
		}

		public float Opacity
		{
			get { return (float)GetValue(OpacityProperty); }
			set { SetValue(OpacityProperty, value); }
		}

		public Brush Brush
		{
			get { return (Brush)GetValue(BrushProperty); }
			set { SetValue(BrushProperty, value); }
		}

		public Point Offset
		{
			get { return (Point)GetValue(OffsetProperty); }
			set { SetValue(OffsetProperty, value); }
		}
	}
}
