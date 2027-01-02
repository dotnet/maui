#nullable disable
using Microsoft.Maui.Controls.Internals;
namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A state trigger that activates a visual state when <see cref="IsActive"/> is set to <see langword="true"/>.
	/// </summary>
	public sealed class StateTrigger : StateTriggerBase
	{
		/// <summary>
		/// Gets or sets a value indicating whether this trigger is active. This is a bindable property.
		/// </summary>
		public new bool IsActive
		{
			get => GetValue((BindableProperty<bool>)IsActiveProperty);
			set => SetValue((BindableProperty<bool>)IsActiveProperty, value);
		}

		/// <summary>Bindable property for <see cref="IsActive"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsActiveProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsActive), typeof(StateTrigger), false,
				propertyChanged: OnIsActiveChanged);

		static void OnIsActiveChanged(BindableObject bindable, bool oldvalue, bool newvalue)
		{
			if (newvalue is bool b)
			{
				((StateTrigger)bindable).UpdateState();
			}
		}

		protected override void OnAttached()
		{
			base.OnAttached();
			UpdateState();
		}

		void UpdateState()
		{
			SetActive(IsActive);
		}
	}
}
