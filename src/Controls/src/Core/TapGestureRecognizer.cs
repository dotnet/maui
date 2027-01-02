using System;
using System.ComponentModel;
using System.Windows.Input;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>Recognizes tap gestures on the attached element.</summary>
	public sealed class TapGestureRecognizer : GestureRecognizer
	{
		/// <summary>Bindable property for <see cref="Command"/>. This is a bindable property.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty CommandProperty = BindableProperty<ICommand?>.CreateCompatible(nameof(Command), typeof(TapGestureRecognizer), null);

		/// <summary>Bindable property for <see cref="CommandParameter"/>. This is a bindable property.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty CommandParameterProperty = BindableProperty<object?>.CreateCompatible(nameof(CommandParameter), typeof(TapGestureRecognizer), null);

		/// <summary>Bindable property for <see cref="NumberOfTapsRequired"/>. This is a bindable property.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty NumberOfTapsRequiredProperty = BindableProperty<int>.CreateCompatible(nameof(NumberOfTapsRequired), typeof(TapGestureRecognizer), 1);

		/// <summary>Bindable property for <see cref="Buttons"/>. This is a bindable property.</summary>
		[BindableProperty<ButtonsMask>]
		public static readonly BindableProperty ButtonsProperty = BindableProperty<ButtonsMask>.CreateCompatible(nameof(Buttons), typeof(TapGestureRecognizer), ButtonsMask.Primary);

		/// <summary>Initializes a new instance of the <see cref="TapGestureRecognizer"/> class.</summary>
		public TapGestureRecognizer()
		{
		}

		/// <summary>Gets or sets the command to invoke when the gesture is recognized. This is a bindable property.</summary>
		public ICommand? Command
		{
			get { return GetValue((BindableProperty<ICommand?>)CommandProperty); }
			set { SetValue((BindableProperty<ICommand?>)CommandProperty, value); }
		}

		/// <summary>Gets or sets the parameter to pass to the <see cref="Command"/>. This is a bindable property.</summary>
		public object? CommandParameter
		{
			get { return GetValue(CommandParameterProperty); }
			set { SetValue(CommandParameterProperty, value); }
		}

		/// <summary>Gets or sets the number of taps required to trigger the gesture. Default is 1. This is a bindable property.</summary>
		public int NumberOfTapsRequired
		{
			get { return GetValue((BindableProperty<int>)NumberOfTapsRequiredProperty); }
			set { SetValue((BindableProperty<int>)NumberOfTapsRequiredProperty, value); }
		}

		/// <summary>Gets or sets the button mask that triggers the gesture. This is a bindable property.</summary>
		public ButtonsMask Buttons
		{
			get { return GetValue((BindableProperty<ButtonsMask>)ButtonsProperty); }
			set { SetValue((BindableProperty<ButtonsMask>)ButtonsProperty, value); }
		}

		/// <summary>Occurs when a tap gesture is recognized on the element.</summary>
		public event EventHandler<TappedEventArgs>? Tapped;

		/// <summary>
		/// Executes the associated command and raises the <see cref="Tapped"/> event.
		/// </summary>
		/// <param name="sender">The view on which the tap gesture was recognized.</param>
		/// <param name="getPosition">A function that returns the tap position relative to a specified element.</param>
		/// <remarks>This infrastructure method is intended for gesture platform managers.</remarks>
		/// <exception cref="ArgumentNullException"><paramref name="sender"/> is <see langword="null"/>.</exception>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendTapped(View sender, Func<IElement?, Point?>? getPosition = null)
		{
			_ = sender ?? throw new ArgumentNullException(nameof(sender));

			var cmd = Command;
			if (cmd != null && cmd.CanExecute(CommandParameter))
				cmd.Execute(CommandParameter);

			Tapped?.Invoke(sender, new TappedEventArgs(CommandParameter, getPosition, Buttons));
		}

	}
}