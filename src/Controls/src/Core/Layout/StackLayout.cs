#nullable disable
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A <see cref="Layout" /> that positions child elements in a single line which can be oriented vertically or horizontally.
	/// </summary>
	/// <remarks>
	/// Also see the specialized <see cref="VerticalStackLayout" /> and <see cref="HorizontalStackLayout" />, which might be more suitable if you do not need to change the orientation at runtime.
	/// </remarks>
	public class StackLayout : StackBase, IStackLayout, IStackLayoutOrientation
	{
		bool? IStackLayoutOrientation.IsHorizontal =>
			_layoutManager is StackLayoutManager manager &&
			manager.GetType() == typeof(StackLayoutManager) &&
			ReferenceEquals(manager.Stack, this) ? Orientation == StackOrientation.Horizontal : null;

		bool IStackLayoutOrientation.UsesStandardSlots =>
			_layoutManager is StackLayoutManager { LastArrangedUsesStandardSlots: true };

		/// <summary>Bindable property for <see cref="Orientation"/>.</summary>
		[BindableProperty<StackOrientation>]
		public static readonly BindableProperty OrientationProperty = BindableProperty<StackOrientation>.CreateCompatible(nameof(Orientation), typeof(StackLayout), StackOrientation.Vertical,
			propertyChanged: OrientationChanged);

		/// <summary>
		/// Gets or sets the value which indicates the direction which child elements are positioned. Default value is <see cref="StackOrientation.Vertical"/>.
		/// This is a bindable property.
		/// </summary>
		public StackOrientation Orientation
		{
			get { return GetValue((BindableProperty<StackOrientation>)OrientationProperty); }
			set { SetValue((BindableProperty<StackOrientation>)OrientationProperty, value); }
		}

		static void OrientationChanged(BindableObject bindable, StackOrientation oldValue, StackOrientation newValue)
		{
			var layout = (StackLayout)bindable;
			layout.InvalidateMeasure();
		}

		protected override ILayoutManager CreateLayoutManager()
		{
			return new StackLayoutManager(this);
		}

		protected override LayoutConstraint ComputeConstraintForView(View view)
		{
			if (Orientation == StackOrientation.Horizontal)
			{
				if ((Constraint & LayoutConstraint.VerticallyFixed) != 0 && view.VerticalOptions.Alignment == LayoutAlignment.Fill)
				{
					return LayoutConstraint.VerticallyFixed;
				}
				else
				{
					return LayoutConstraint.None;
				}
			}
			else
			{
				if ((Constraint & LayoutConstraint.HorizontallyFixed) != 0 && view.HorizontalOptions.Alignment == LayoutAlignment.Fill)
				{
					return LayoutConstraint.HorizontallyFixed;
				}
				else
				{
					return LayoutConstraint.None;
				}
			}
		}
	}
}
