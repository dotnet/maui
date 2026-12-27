namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Represents a shortcut key for a <see cref="MenuFlyoutItem"/>.
	/// </summary>
	public class KeyboardAccelerator : BindableObject, IKeyboardAccelerator
	{
		/// <summary>
		/// Bindable property for <see cref="Modifiers"/>.
		/// </summary>
		[BindableProperty<KeyboardAcceleratorModifiers>]
		public static readonly BindableProperty ModifiersProperty = BindableProperty<KeyboardAcceleratorModifiers>.CreateCompatible(nameof(Modifiers), typeof(KeyboardAccelerator), KeyboardAcceleratorModifiers.None);

		/// <summary>
		/// Bindable property for <see cref="Key"/>.
		/// </summary>
		[BindableProperty<string>]
		public static readonly BindableProperty KeyProperty = BindableProperty<string?>.CreateCompatible(nameof(Key), typeof(KeyboardAccelerator), null);

		/// <summary>
		/// Identifies the modifiers for the keyboard accelerator.
		/// </summary>
		public KeyboardAcceleratorModifiers Modifiers
		{
			get => GetValue((BindableProperty<KeyboardAcceleratorModifiers>)ModifiersProperty);
			set => SetValue((BindableProperty<KeyboardAcceleratorModifiers>)ModifiersProperty, value);
		}

		/// <summary>
		/// Identifies the key for the keyboard accelerator.
		/// </summary>
		public string? Key
		{
			get => GetValue((BindableProperty<string?>)KeyProperty);
			set => SetValue((BindableProperty<string?>)KeyProperty, value);
		}
	}
}
