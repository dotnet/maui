using System;
using System.ComponentModel;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Provides pointer gesture recognition and events.
	/// </summary>
	public sealed class PointerGestureRecognizer : GestureRecognizer
	{
		/// <summary>
		/// The command to invoke when the pointer has entered the view. This is a bindable property.
		/// </summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty PointerEnteredCommandProperty = BindableProperty<ICommand?>.CreateCompatible(nameof(PointerEnteredCommand), typeof(PointerGestureRecognizer), null);

		/// <summary>
		/// An object to be passed to PointerEnteredCommand. This is a bindable property.
		/// </summary>
		[BindableProperty<object>]
		public static readonly BindableProperty PointerEnteredCommandParameterProperty = BindableProperty<object?>.CreateCompatible(nameof(PointerEnteredCommandParameter), typeof(PointerGestureRecognizer), null);

		/// <summary>
		/// The command to invoke when the pointer has exited the view. This is a bindable property.
		/// </summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty PointerExitedCommandProperty = BindableProperty<ICommand?>.CreateCompatible(nameof(PointerExitedCommand), typeof(PointerGestureRecognizer), null);

		/// <summary>
		/// An object to be passed to PointerExitedCommand. This is a bindable property.
		/// </summary>
		[BindableProperty<object>]
		public static readonly BindableProperty PointerExitedCommandParameterProperty = BindableProperty<object?>.CreateCompatible(nameof(PointerExitedCommandParameter), typeof(PointerGestureRecognizer), null);

		/// <summary>
		/// The command to invoke when the pointer has moved within the view. This is a bindable property.
		/// </summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty PointerMovedCommandProperty = BindableProperty<ICommand?>.CreateCompatible(nameof(PointerMovedCommand), typeof(PointerGestureRecognizer), null);

		/// <summary>
		/// An object to be passed to the PointerMovedCommand. This is a bindable property.
		/// </summary>
		[BindableProperty<object>]
		public static readonly BindableProperty PointerMovedCommandParameterProperty = BindableProperty<object?>.CreateCompatible(nameof(PointerMovedCommandParameter), typeof(PointerGestureRecognizer), null);

		/// <summary>
		/// The command to invoke when the pointer initiates a press within the view. This is a bindable property.
		/// </summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty PointerPressedCommandProperty = BindableProperty<ICommand?>.CreateCompatible(nameof(PointerPressedCommand), typeof(PointerGestureRecognizer), null);

		/// <summary>
		/// An object to be passed to the PointerPressedCommand. This is a bindable property.
		/// </summary>
		[BindableProperty<object>]
		public static readonly BindableProperty PointerPressedCommandParameterProperty = BindableProperty<object?>.CreateCompatible(nameof(PointerPressedCommandParameter), typeof(PointerGestureRecognizer), null);

		/// <summary>
		/// A command to invoke when the pointer that has previous initiated a press is released within the view. This is a bindable property.
		/// </summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty PointerReleasedCommandProperty = BindableProperty<ICommand?>.CreateCompatible(nameof(PointerReleasedCommand), typeof(PointerGestureRecognizer), null);

		/// <summary>
		/// An object to be passed to the PointerReleasedCommand. This is a bindable property.
		/// </summary>
		[BindableProperty<object>]
		public static readonly BindableProperty PointerReleasedCommandParameterProperty = BindableProperty<object?>.CreateCompatible(nameof(PointerReleasedCommandParameter), typeof(PointerGestureRecognizer), null);

		/// <summary>
		/// The command to invoke when the pointer wheel changes within the view. This is a bindable property.
		/// </summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty PointerWheelChangedCommandProperty = BindableProperty<ICommand?>.CreateCompatible(nameof(PointerWheelChangedCommand), typeof(PointerGestureRecognizer), null);

		/// <summary>
		/// An object to be passed to the PointerWheelChangedCommand. This is a bindable property.
		/// </summary>
		[BindableProperty<object>]
		public static readonly BindableProperty PointerWheelChangedCommandParameterProperty = BindableProperty<object?>.CreateCompatible(nameof(PointerWheelChangedCommandParameter), typeof(PointerGestureRecognizer), null);

		/// <summary>
		/// Bindable property for <see cref="Buttons"/>.
		/// </summary>
		[BindableProperty<ButtonsMask>]
		public static readonly BindableProperty ButtonsProperty = BindableProperty<ButtonsMask>.CreateCompatible(nameof(Buttons), typeof(PointerGestureRecognizer), ButtonsMask.Primary);

		/// <summary>
		/// Initializes a new instance of PointerGestureRecognizer.
		/// </summary>
		public PointerGestureRecognizer()
		{
		}

		/// <summary>
		/// Raised when the pointer enters the view.
		/// </summary>
		public event EventHandler<PointerEventArgs>? PointerEntered;

		/// <summary>
		/// Raised when the pointer exits the view.
		/// </summary>
		public event EventHandler<PointerEventArgs>? PointerExited;

		/// <summary>
		/// Raised when the pointer moves within the view.
		/// </summary>
		public event EventHandler<PointerEventArgs>? PointerMoved;

		/// <summary>
		/// Raised when the pointer initiates a press within the view.
		/// </summary>
		public event EventHandler<PointerEventArgs>? PointerPressed;

		/// <summary>
		/// Raised when the pointer that has previous initiated a press is released within the view.
		/// </summary>
		/// <remarks>
		/// <para>
		/// <b>Secondary / Right Button behavior (iOS &amp; Mac Catalyst):</b> When <see cref="Buttons"/> is set to include
		/// <see cref="ButtonsMask.Secondary"/> on iOS or Mac Catalyst, a secondary pointer press is simulated using an internal
		/// ("fake") context menu gesture – the same approach used by <see cref="TapGestureRecognizer"/>. Because UIKit does not
		/// expose a stable API for tracking a continuous right-button (secondary) down state, the framework will raise
		/// <see cref="PointerPressed"/> followed immediately by <see cref="PointerReleased"/> for a secondary click. There is no
		/// intermediate prolonged pressed state for secondary button interactions on these platforms.
		/// </para>
		/// <para>
		/// If you need to distinguish a primary press/release sequence from a secondary one, inspect <see cref="PointerEventArgs.Button"/>
		/// in the event handlers. Do not rely on timing (e.g., expecting a noticeable delay between pressed and released) for secondary
		/// interactions on iOS/Mac Catalyst as both events may fire in immediate succession.
		/// </para>
		/// </remarks>
		public event EventHandler<PointerEventArgs>? PointerReleased;

		/// <summary>
		/// Raised when the pointer wheel (mouse wheel, tilt wheel, or trackpad scroll) changes while the pointer is over the view.
		/// </summary>
		/// <remarks>
		/// This event is raised on Windows, Mac Catalyst, and iPadOS 15+ (with a connected mouse or trackpad).
		/// It is not raised on Android.
		/// See <see cref="PointerWheelChangedEventArgs"/> for details about delta units and direction.
		/// </remarks>
		public event EventHandler<PointerWheelChangedEventArgs>? PointerWheelChanged;

		/// <summary>
		/// Identifies the PointerEnteredCommand bindable property.
		/// </summary>
		public ICommand PointerEnteredCommand
		{
			get { return GetValue((BindableProperty<ICommand>)PointerEnteredCommandProperty); }
			set { SetValue((BindableProperty<ICommand?>)PointerEnteredCommandProperty, value); }
		}

		/// <summary>
		/// Identifies the PointerEnteredCommandParameter bindable property.
		/// </summary>
		public object PointerEnteredCommandParameter
		{
			get { return GetValue(PointerEnteredCommandParameterProperty); }
			set { SetValue(PointerEnteredCommandParameterProperty, value); }
		}

		/// <summary>
		/// Identifies the PointerExitedCommand bindable property.
		/// </summary>
		public ICommand PointerExitedCommand
		{
			get { return GetValue((BindableProperty<ICommand>)PointerExitedCommandProperty); }
			set { SetValue((BindableProperty<ICommand?>)PointerExitedCommandProperty, value); }
		}

		/// <summary>
		/// Identifies the PointerExitedCommandParameter bindable property.
		/// </summary>
		public object PointerExitedCommandParameter
		{
			get { return GetValue(PointerExitedCommandParameterProperty); }
			set { SetValue(PointerExitedCommandParameterProperty, value); }
		}

		/// <summary>
		/// Identifies the PointerMovedCommand bindable property.
		/// </summary>
		public ICommand PointerMovedCommand
		{
			get { return GetValue((BindableProperty<ICommand>)PointerMovedCommandProperty); }
			set { SetValue((BindableProperty<ICommand?>)PointerMovedCommandProperty, value); }
		}

		/// <summary>
		/// Identifies the PointerMovedCommandParameter bindable property.
		/// </summary>
		public object PointerMovedCommandParameter
		{
			get { return GetValue(PointerMovedCommandParameterProperty); }
			set { SetValue(PointerMovedCommandParameterProperty, value); }
		}

		/// <summary>
		/// Identifies the PointerPressedCommand bindable property.
		/// </summary>
		public ICommand PointerPressedCommand
		{
			get { return GetValue((BindableProperty<ICommand>)PointerPressedCommandProperty); }
			set { SetValue((BindableProperty<ICommand?>)PointerPressedCommandProperty, value); }
		}

		/// <summary>
		/// Identifies the PointerPressedCommandParameter bindable property.
		/// </summary>
		public object PointerPressedCommandParameter
		{
			get { return GetValue(PointerPressedCommandParameterProperty); }
			set { SetValue(PointerPressedCommandParameterProperty, value); }
		}

		/// <summary>
		/// Identifies the PointerReleasedCommand bindable property.
		/// </summary>
		/// <remarks>
		/// See the remarks on <see cref="PointerReleased"/> for platform-specific behavior when handling secondary (right) button
		/// interactions. Command handlers may receive a release immediately after a press for secondary clicks on iOS/Mac Catalyst.
		/// </remarks>
		public ICommand PointerReleasedCommand
		{
			get { return GetValue((BindableProperty<ICommand>)PointerReleasedCommandProperty); }
			set { SetValue((BindableProperty<ICommand?>)PointerReleasedCommandProperty, value); }
		}

		/// <summary>
		/// Identifies the PointerReleasedCommandParameter bindable property.
		/// </summary>
		public object PointerReleasedCommandParameter
		{
			get { return GetValue(PointerReleasedCommandParameterProperty); }
			set { SetValue(PointerReleasedCommandParameterProperty, value); }
		}

		/// <summary>
		/// Gets or sets the command to invoke when the pointer wheel changes within the view. This is a bindable property.
		/// </summary>
		/// <remarks>This command is invoked on Windows, Mac Catalyst, and iPadOS 15+ (with a connected mouse or trackpad).</remarks>
		public ICommand PointerWheelChangedCommand
		{
			get { return GetValue((BindableProperty<ICommand>)PointerWheelChangedCommandProperty); }
			set { SetValue((BindableProperty<ICommand?>)PointerWheelChangedCommandProperty, value); }
		}

		/// <summary>
		/// Gets or sets the parameter to pass to <see cref="PointerWheelChangedCommand"/>. This is a bindable property.
		/// </summary>
		public object PointerWheelChangedCommandParameter
		{
			get { return GetValue(PointerWheelChangedCommandParameterProperty); }
			set { SetValue(PointerWheelChangedCommandParameterProperty, value); }
		}

		/// <summary>
		/// Gets or sets the mouse buttons that should trigger the pointer events. This is a bindable property.
		/// </summary>
		public ButtonsMask Buttons
		{
			get { return GetValue((BindableProperty<ButtonsMask>)ButtonsProperty); }
			set { SetValue((BindableProperty<ButtonsMask>)ButtonsProperty, value); }
		}

		/// <summary>
		/// Executes the associated command and raises the <see cref="PointerEntered"/> event.
		/// </summary>
		/// <param name="sender">The view that the pointer entered.</param>
		/// <param name="getPosition">A function that returns the pointer position relative to a specified element.</param>
		/// <param name="platformArgs">The platform-specific data associated with the pointer event.</param>
		/// <param name="button">The button associated with the pointer event.</param>
		/// <remarks>This infrastructure method is intended for gesture platform managers.</remarks>
		/// <exception cref="ArgumentNullException"><paramref name="sender"/> is <see langword="null"/>.</exception>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendPointerEntered(View sender, Func<IElement?, Point?>? getPosition, PlatformPointerEventArgs? platformArgs = null, ButtonsMask button = ButtonsMask.Primary)
		{
			_ = sender ?? throw new ArgumentNullException(nameof(sender));

			ICommand cmd = PointerEnteredCommand;
			if (cmd?.CanExecute(PointerEnteredCommandParameter) == true)
				cmd.Execute(PointerEnteredCommandParameter);

			EventHandler<PointerEventArgs>? handler = PointerEntered;
			handler?.Invoke(sender, new PointerEventArgs(getPosition, platformArgs, button));
		}

		/// <summary>
		/// Executes the associated command and raises the <see cref="PointerExited"/> event.
		/// </summary>
		/// <param name="sender">The view that the pointer exited.</param>
		/// <param name="getPosition">A function that returns the pointer position relative to a specified element.</param>
		/// <param name="platformArgs">The platform-specific data associated with the pointer event.</param>
		/// <param name="button">The button associated with the pointer event.</param>
		/// <remarks>This infrastructure method is intended for gesture platform managers.</remarks>
		/// <exception cref="ArgumentNullException"><paramref name="sender"/> is <see langword="null"/>.</exception>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendPointerExited(View sender, Func<IElement?, Point?>? getPosition, PlatformPointerEventArgs? platformArgs = null, ButtonsMask button = ButtonsMask.Primary)
		{
			_ = sender ?? throw new ArgumentNullException(nameof(sender));

			ICommand cmd = PointerExitedCommand;
			if (cmd?.CanExecute(PointerExitedCommandParameter) == true)
				cmd.Execute(PointerExitedCommandParameter);

			EventHandler<PointerEventArgs>? handler = PointerExited;
			handler?.Invoke(sender, new PointerEventArgs(getPosition, platformArgs, button));
		}

		/// <summary>
		/// Executes the associated command and raises the <see cref="PointerMoved"/> event.
		/// </summary>
		/// <param name="sender">The view within which the pointer moved.</param>
		/// <param name="getPosition">A function that returns the pointer position relative to a specified element.</param>
		/// <param name="platformArgs">The platform-specific data associated with the pointer event.</param>
		/// <param name="button">The button associated with the pointer event.</param>
		/// <remarks>This infrastructure method is intended for gesture platform managers.</remarks>
		/// <exception cref="ArgumentNullException"><paramref name="sender"/> is <see langword="null"/>.</exception>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendPointerMoved(View sender, Func<IElement?, Point?>? getPosition, PlatformPointerEventArgs? platformArgs = null, ButtonsMask button = ButtonsMask.Primary)
		{
			_ = sender ?? throw new ArgumentNullException(nameof(sender));

			ICommand cmd = PointerMovedCommand;
			if (cmd?.CanExecute(PointerMovedCommandParameter) == true)
				cmd.Execute(PointerMovedCommandParameter);

			EventHandler<PointerEventArgs>? handler = PointerMoved;
			handler?.Invoke(sender, new PointerEventArgs(getPosition, platformArgs, button));
		}

		/// <summary>
		/// Executes the associated command and raises the <see cref="PointerPressed"/> event.
		/// </summary>
		/// <param name="sender">The view on which the pointer was pressed.</param>
		/// <param name="getPosition">A function that returns the pointer position relative to a specified element.</param>
		/// <param name="platformArgs">The platform-specific data associated with the pointer event.</param>
		/// <param name="button">The button associated with the pointer event.</param>
		/// <remarks>This infrastructure method is intended for gesture platform managers.</remarks>
		/// <exception cref="ArgumentNullException"><paramref name="sender"/> is <see langword="null"/>.</exception>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendPointerPressed(View sender, Func<IElement?, Point?>? getPosition, PlatformPointerEventArgs? platformArgs = null, ButtonsMask button = ButtonsMask.Primary)
		{
			_ = sender ?? throw new ArgumentNullException(nameof(sender));

			ICommand cmd = PointerPressedCommand;
			if (cmd?.CanExecute(PointerPressedCommandParameter) == true)
				cmd.Execute(PointerPressedCommandParameter);

			EventHandler<PointerEventArgs>? handler = PointerPressed;
			handler?.Invoke(sender, new PointerEventArgs(getPosition, platformArgs, button));
		}

		/// <summary>
		/// Executes the associated command and raises the <see cref="PointerReleased"/> event.
		/// </summary>
		/// <param name="sender">The view on which the pointer was released.</param>
		/// <param name="getPosition">A function that returns the pointer position relative to a specified element.</param>
		/// <param name="platformArgs">The platform-specific data associated with the pointer event.</param>
		/// <param name="button">The button associated with the pointer event.</param>
		/// <remarks>This infrastructure method is intended for gesture platform managers.</remarks>
		/// <exception cref="ArgumentNullException"><paramref name="sender"/> is <see langword="null"/>.</exception>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendPointerReleased(View sender, Func<IElement?, Point?>? getPosition, PlatformPointerEventArgs? platformArgs = null, ButtonsMask button = ButtonsMask.Primary)
		{
			_ = sender ?? throw new ArgumentNullException(nameof(sender));

			ICommand cmd = PointerReleasedCommand;
			if (cmd?.CanExecute(PointerReleasedCommandParameter) == true)
				cmd.Execute(PointerReleasedCommandParameter);

			EventHandler<PointerEventArgs>? handler = PointerReleased;
			handler?.Invoke(sender, new PointerEventArgs(getPosition, platformArgs, button));
		}

		internal bool HasPointerWheelChangedSubscribers =>
			PointerWheelChanged is not null || PointerWheelChangedCommand is not null;

		/// <summary>
		/// Executes the associated command and raises the <see cref="PointerWheelChanged"/> event.
		/// </summary>
		/// <returns><see langword="true"/> if a handler marked the event as handled; otherwise, <see langword="false"/>.</returns>
		internal bool SendPointerWheelChanged(View sender, Func<IElement?, Point?>? getPosition, PlatformPointerEventArgs? platformArgs, double deltaX, double deltaY)
		{
			_ = sender ?? throw new ArgumentNullException(nameof(sender));

			ICommand cmd = PointerWheelChangedCommand;
			if (cmd?.CanExecute(PointerWheelChangedCommandParameter) == true)
				cmd.Execute(PointerWheelChangedCommandParameter);

			EventHandler<PointerWheelChangedEventArgs>? handler = PointerWheelChanged;
			if (handler is null)
				return false;

			var args = new PointerWheelChangedEventArgs(getPosition, platformArgs, deltaX, deltaY);
			handler.Invoke(sender, args);
			return args.Handled;
		}

		// Runs on every visual state change, so nothing is allocated unless the recognizer is created.
		internal static void SetupForPointerOver(
			VisualElement element,
			Action<VisualElement, bool> updatePointerState,
			ref PointerGestureRecognizer? recognizer,
			bool tracksCssHover)
		{
			bool shouldTrack = tracksCssHover || element.HasVisualState(VisualStateManager.CommonStates.PointerOver);

			if (shouldTrack && recognizer == null)
			{
				recognizer = CreateForPointerOver(element, updatePointerState);
				((IGestureController)element).CompositeGestureRecognizers.Add(recognizer);
			}
			else if (!shouldTrack && recognizer != null)
			{
				((IGestureController)element).CompositeGestureRecognizers.Remove(recognizer);
				recognizer = null;
			}
		}

		static PointerGestureRecognizer CreateForPointerOver(VisualElement element, Action<VisualElement, bool> updatePointerState)
		{
			var recognizer = new PointerGestureRecognizer();
			recognizer.PointerEntered += (s, e) => updatePointerState(element, true);
			recognizer.PointerExited += (s, e) => updatePointerState(element, false);
			return recognizer;
		}
	}
}
