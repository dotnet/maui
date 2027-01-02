#nullable disable
using System;
using System.Windows.Input;

namespace Microsoft.Maui.Controls
{
	/// <summary>Recognizes swipe gestures on the attached element.</summary>
	public sealed class SwipeGestureRecognizer : GestureRecognizer, ISwipeGestureController
	{
		// Default threshold in pixels before a swipe is detected.
		const uint DefaultSwipeThreshold = 100;

		double _totalX, _totalY;

		/// <summary>Bindable property for <see cref="Command"/>. This is a bindable property.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty CommandProperty = BindableProperty<ICommand>.CreateCompatible(nameof(Command), typeof(SwipeGestureRecognizer), null);

		/// <summary>Bindable property for <see cref="CommandParameter"/>. This is a bindable property.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty CommandParameterProperty = BindableProperty<object>.CreateCompatible(nameof(CommandParameter), typeof(SwipeGestureRecognizer), null);

		/// <summary>Bindable property for <see cref="Direction"/>. This is a bindable property.</summary>
		[BindableProperty<SwipeDirection>]
		public static readonly BindableProperty DirectionProperty = BindableProperty<SwipeDirection>.CreateCompatible(nameof(Direction), typeof(SwipeGestureRecognizer), default(SwipeDirection));

		/// <summary>Bindable property for <see cref="Threshold"/>. This is a bindable property.</summary>
		[BindableProperty<uint>]
		public static readonly BindableProperty ThresholdProperty = BindableProperty<uint>.CreateCompatible(nameof(Threshold), typeof(SwipeGestureRecognizer), DefaultSwipeThreshold);

		/// <summary>Gets or sets the command to invoke when the gesture is recognized. This is a bindable property.</summary>
		public ICommand Command
		{
			get { return GetValue((BindableProperty<ICommand>)CommandProperty); }
			set { SetValue((BindableProperty<ICommand>)CommandProperty, value); }
		}

		/// <summary>Gets or sets the parameter to pass to the <see cref="Command"/>. This is a bindable property.</summary>
		public object CommandParameter
		{
			get { return GetValue(CommandParameterProperty); }
			set { SetValue(CommandParameterProperty, value); }
		}

		/// <summary>Gets or sets the direction(s) of swipes to recognize. This is a bindable property.</summary>
		public SwipeDirection Direction
		{
			get { return GetValue((BindableProperty<SwipeDirection>)DirectionProperty); }
			set { SetValue((BindableProperty<SwipeDirection>)DirectionProperty, value); }
		}

		/// <summary>Gets or sets the minimum distance in pixels the swipe must travel to be recognized. Default is 100. This is a bindable property.</summary>
		public uint Threshold
		{
			get { return GetValue((BindableProperty<uint>)ThresholdProperty); }
			set { SetValue((BindableProperty<uint>)ThresholdProperty, value); }
		}

		/// <summary>Occurs when a swipe gesture is recognized on the element.</summary>
		public event EventHandler<SwipedEventArgs> Swiped;

		void ISwipeGestureController.SendSwipe(Element sender, double totalX, double totalY)
		{
			_totalX = totalX;
			_totalY = totalY;
		}

		bool ISwipeGestureController.DetectSwipe(View sender, SwipeDirection direction)
			=> DetectSwipe(sender, direction, _totalX, _totalY);

		internal bool DetectSwipe(View sender, SwipeDirection direction, double totalX, double totalY)
		{
			var detected = false;
			var threshold = Threshold;

			var detectedDirection = (SwipeDirection)(0);

			if (direction.IsLeft())
			{
				if (totalX < -threshold)
				{
					detected = true;
					detectedDirection |= SwipeDirection.Left;
				}
			}

			if (direction.IsRight())
			{
				if (totalX > threshold)
				{
					detected = true;
					detectedDirection |= SwipeDirection.Right;
				}
			}

			if (direction.IsDown())
			{
				if (totalY > threshold)
				{
					detected = true;
					detectedDirection |= SwipeDirection.Down;
				}
			}

			if (direction.IsUp())
			{
				if (totalY < -threshold)
				{
					detected = true;
					detectedDirection |= SwipeDirection.Up;
				}
			}

			if (detected)
			{
				SendSwiped(sender, detectedDirection);
			}

			return detected;
		}

		/// <summary>Invokes the <see cref="Swiped"/> event and executes the <see cref="Command"/>.</summary>
		/// <param name="sender">The view that detected the swipe.</param>
		/// <param name="direction">The direction of the swipe.</param>
		public void SendSwiped(View sender, SwipeDirection direction)
		{
			ICommand cmd = Command;
			if (cmd != null && cmd.CanExecute(CommandParameter))
				cmd.Execute(CommandParameter);

			Swiped?.Invoke(sender, new SwipedEventArgs(CommandParameter, direction));
		}
	}

	static class SwipeDirectionExtensions
	{
		public static bool IsLeft(this SwipeDirection self)
		{
			return (self & SwipeDirection.Left) == SwipeDirection.Left;
		}
		public static bool IsRight(this SwipeDirection self)
		{
			return (self & SwipeDirection.Right) == SwipeDirection.Right;
		}
		public static bool IsUp(this SwipeDirection self)
		{
			return (self & SwipeDirection.Up) == SwipeDirection.Up;
		}
		public static bool IsDown(this SwipeDirection self)
		{
			return (self & SwipeDirection.Down) == SwipeDirection.Down;
		}
	}
}