using System;
using System.ComponentModel;
using System.Windows.Input;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Recognizer for long press gestures. Fires when the user presses and holds for a specified duration.
	/// </summary>
	public sealed class LongPressGestureRecognizer : GestureRecognizer
	{
		/// <summary>Bindable property for <see cref="Command"/>.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty CommandProperty = BindableProperty<ICommand?>.CreateCompatible(nameof(Command), typeof(LongPressGestureRecognizer), null);

		/// <summary>Bindable property for <see cref="CommandParameter"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty CommandParameterProperty = BindableProperty<object?>.CreateCompatible(nameof(CommandParameter), typeof(LongPressGestureRecognizer), null);

		/// <summary>Bindable property for <see cref="MinimumPressDuration"/>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty MinimumPressDurationProperty = BindableProperty<int>.CreateCompatible(nameof(MinimumPressDuration), typeof(LongPressGestureRecognizer), 500,
			validateValue: (_, value) => value >= 0);

		/// <summary>Bindable property for <see cref="NumberOfTouchesRequired"/>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty NumberOfTouchesRequiredProperty = BindableProperty<int>.CreateCompatible(nameof(NumberOfTouchesRequired), typeof(LongPressGestureRecognizer), 1,
			validateValue: (_, value) => value > 0);

		/// <summary>Bindable property for <see cref="AllowableMovement"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty AllowableMovementProperty = BindableProperty<double>.CreateCompatible(nameof(AllowableMovement), typeof(LongPressGestureRecognizer), 10.0,
			validateValue: (_, value) => value >= 0.0);

		/// <summary>Bindable property for <see cref="State"/>.</summary>
		[BindableProperty<GestureStatus>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty StateProperty = BindableProperty<GestureStatus>.CreateCompatible(nameof(State), typeof(LongPressGestureRecognizer), GestureStatus.Canceled, BindingMode.OneWayToSource);

		/// <summary>
		/// Initializes a new instance of the <see cref="LongPressGestureRecognizer"/> class.
		/// </summary>
		public LongPressGestureRecognizer()
		{
		}

		/// <summary>
		/// Gets or sets the command to invoke when the long press gesture is recognized.
		/// </summary>
		public ICommand? Command
		{
			get { return GetValue((BindableProperty<ICommand?>)CommandProperty); }
			set { SetValue((BindableProperty<ICommand?>)CommandProperty, value); }
		}

		/// <summary>
		/// Gets or sets the parameter to pass to the <see cref="Command"/>.
		/// </summary>
		public object? CommandParameter
		{
			get { return GetValue(CommandParameterProperty); }
			set { SetValue(CommandParameterProperty, value); }
		}

		/// <summary>
		/// Gets or sets the minimum duration (in milliseconds) the user must press before the gesture is recognized.
		/// Default is 500 milliseconds.
		/// </summary>
		/// <remarks>
		/// <para><b>Platform Limitations:</b></para>
		/// <para><b>Android:</b> This property is not configurable on Android. The platform uses the system-default 
		/// long press timeout (typically 400ms from ViewConfiguration.getLongPressTimeout()), which cannot be changed 
		/// per gesture recognizer. The MinimumPressDuration value is ignored on Android.</para>
		/// </remarks>
		public int MinimumPressDuration
		{
			get { return GetValue((BindableProperty<int>)MinimumPressDurationProperty); }
			set { SetValue((BindableProperty<int>)MinimumPressDurationProperty, value); }
		}

		/// <summary>
		/// Gets or sets the number of touches required for the gesture to be recognized.
		/// Default is 1. Only supported on iOS and Mac Catalyst.
		/// </summary>
		/// <remarks>
		/// On Android and Windows, this property is ignored and the gesture always requires 1 touch.
		/// </remarks>
		public int NumberOfTouchesRequired
		{
			get { return GetValue((BindableProperty<int>)NumberOfTouchesRequiredProperty); }
			set { SetValue((BindableProperty<int>)NumberOfTouchesRequiredProperty, value); }
		}

		/// <summary>
		/// Gets or sets the maximum distance (in pixels) the touch can move before the gesture is cancelled.
		/// Default is 10 pixels.
		/// </summary>
		public double AllowableMovement
		{
			get { return GetValue((BindableProperty<double>)AllowableMovementProperty); }
			set { SetValue((BindableProperty<double>)AllowableMovementProperty, value); }
		}

		/// <summary>
		/// Gets the current state of the gesture. This property is updated in real-time on iOS and Mac Catalyst.
		/// On Android and Windows, it transitions directly from Canceled to Completed.
		/// </summary>
		public GestureStatus State
		{
			get { return GetValue((BindableProperty<GestureStatus>)StateProperty); }
			internal set { SetValue((BindableProperty<GestureStatus>)StateProperty, value); }
		}

		/// <summary>
		/// Occurs when the long press gesture is recognized, while the user is still pressing.
		/// </summary>
		public event EventHandler<LongPressedEventArgs>? LongPressed;

		/// <summary>
		/// Occurs when the long press gesture state changes. Primarily useful on iOS and Mac Catalyst
		/// for tracking Started, Running, Completed, and Canceled states.
		/// </summary>
		/// <remarks>
		/// On Android and Windows, this event reports Completed at recognition, rather than release,
		/// and does not provide Started/Running state updates.
		/// </remarks>
		public event EventHandler<LongPressingEventArgs>? LongPressing;

		/// <summary>
		/// Executes the associated <see cref="Command"/> and raises the <see cref="LongPressed"/> event.
		/// </summary>
		/// <param name="sender">The view on which the long press gesture was recognized.</param>
		/// <param name="getPosition">A function that returns the long press position relative to a specified element.</param>
		/// <remarks>
		/// <para>This infrastructure method is intended for gesture platform managers.</para>
		/// <para>Platform backends should raise this once when the press is recognized, without waiting
		/// for release. Backends with continuous state updates should first raise
		/// <see cref="GestureStatus.Started"/> and report <see cref="GestureStatus.Completed"/> on release
		/// or <see cref="GestureStatus.Canceled"/> on cancellation. Backends that only report recognition
		/// may raise <see cref="GestureStatus.Completed"/> immediately afterward. It must be called on
		/// the UI thread.</para>
		/// </remarks>
		/// <exception cref="ArgumentNullException"><paramref name="sender"/> is <see langword="null"/>.</exception>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendLongPressed(View sender, Func<IElement?, Point?>? getPosition = null)
		{
			_ = sender ?? throw new ArgumentNullException(nameof(sender));

			var cmd = Command;
			if (cmd != null && cmd.CanExecute(CommandParameter))
				cmd.Execute(CommandParameter);

			LongPressed?.Invoke(sender, new LongPressedEventArgs(CommandParameter, getPosition));
		}

		/// <summary>
		/// Updates <see cref="State"/> and raises the <see cref="LongPressing"/> event.
		/// </summary>
		/// <param name="sender">The view on which the long press gesture is being recognized.</param>
		/// <param name="status">The current status of the gesture.</param>
		/// <param name="getPosition">A function that returns the long press position relative to a specified element.</param>
		/// <remarks>
		/// <para>This infrastructure method is intended for gesture platform managers.</para>
		/// <para>Backends with continuous state updates should raise <see cref="GestureStatus.Started"/>
		/// once the press is recognized, <see cref="GestureStatus.Running"/> while it is held, and finish
		/// with either <see cref="GestureStatus.Completed"/> or <see cref="GestureStatus.Canceled"/>.
		/// Backends that only report recognition may raise <see cref="GestureStatus.Completed"/>
		/// immediately after <see cref="SendLongPressed(View, Func{IElement, Point?})"/>.
		/// It must be called on the UI thread.</para>
		/// </remarks>
		/// <exception cref="ArgumentNullException"><paramref name="sender"/> is <see langword="null"/>.</exception>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendLongPressing(View sender, GestureStatus status, Func<IElement?, Point?>? getPosition = null)
		{
			_ = sender ?? throw new ArgumentNullException(nameof(sender));

			State = status;
			LongPressing?.Invoke(sender, new LongPressingEventArgs(status, getPosition));
		}
	}
}
