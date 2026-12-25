#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;

namespace Microsoft.Maui.Controls
{
	/// <summary>A native button that presents a single view, optionally through a control template.</summary>
	/// <remarks>
	/// Content is presentation-only; interactive descendants are not supported.
	/// Set <see cref="SemanticProperties.DescriptionProperty"/> to give the button an accessible name.
	/// The command executes before <see cref="Clicked"/>, as with <see cref="Button"/>.
	/// </remarks>
	[ElementHandler<Microsoft.Maui.Handlers.ContentButtonHandler>]
	public partial class ContentButton : ContentView, IContentButton, IButtonElement, ICommandElement,
		IElementConfiguration<ContentButton>, ICrossPlatformLayout
	{
		/// <summary>Bindable property for <see cref="Command"/>.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty CommandProperty = ButtonElement.CommandProperty;

		/// <summary>Bindable property for <see cref="CommandParameter"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty CommandParameterProperty = ButtonElement.CommandParameterProperty;

		/// <summary>Bindable property for <see cref="BorderColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty BorderColorProperty =
			BindableProperty<Color?>.CreateCompatible(nameof(BorderColor), typeof(ContentButton), null);

		/// <summary>Bindable property for <see cref="BorderWidth"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty BorderWidthProperty =
			BindableProperty<double>.CreateCompatible(nameof(BorderWidth), typeof(ContentButton), -1d,
				propertyChanged: OnBorderWidthChanged);

		/// <summary>Bindable property for <see cref="CornerRadius"/>.</summary>
		[BindableProperty<CornerRadius>]
		public static readonly BindableProperty CornerRadiusProperty =
			BindableProperty<CornerRadius>.CreateCompatible(nameof(CornerRadius), typeof(ContentButton), new CornerRadius(BorderElement.DefaultCornerRadius));

		static readonly BindablePropertyKey IsPressedPropertyKey =
			BindableProperty<bool>.CreateReadOnlyCompatible(nameof(IsPressed), typeof(ContentButton), false);

		/// <summary>Bindable property for the read-only <see cref="IsPressed"/> property.</summary>
		[BindableProperty<bool>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty IsPressedProperty = IsPressedPropertyKey.BindableProperty;

		readonly Lazy<PlatformConfigurationRegistry<ContentButton>> _platformConfigurationRegistry;
		WeakCommandSubscription? _commandSubscription;

		/// <summary>Creates a content button.</summary>
		public ContentButton()
		{
			_platformConfigurationRegistry = new(() => new PlatformConfigurationRegistry<ContentButton>(this));
		}

		/// <summary>Gets or sets the command invoked when the button is activated.</summary>
		public ICommand? Command
		{
			get => GetValue((BindableProperty<ICommand?>)CommandProperty);
			set => SetValue((BindableProperty<ICommand?>)CommandProperty, value);
		}

		/// <summary>Gets or sets the parameter supplied to the command.</summary>
		public object? CommandParameter
		{
			get => GetValue(CommandParameterProperty);
			set => SetValue(CommandParameterProperty, value);
		}

		/// <summary>Gets or sets the border color.</summary>
		public Color? BorderColor
		{
			get => GetValue((BindableProperty<Color?>)BorderColorProperty);
			set => SetValue((BindableProperty<Color?>)BorderColorProperty, value);
		}

		/// <summary>Gets or sets the border width in device-independent units. The default is -1.</summary>
		public double BorderWidth
		{
			get => GetValue((BindableProperty<double>)BorderWidthProperty);
			set => SetValue((BindableProperty<double>)BorderWidthProperty, value);
		}

		/// <summary>Gets or sets the corner radius in device-independent units. The default uses the native radius.</summary>
		/// <value>
		/// The radius of each corner. The default is -1 for every corner, which keeps the platform's default shape.
		/// A single value such as <c>CornerRadius="8"</c> rounds every corner; four values such as
		/// <c>CornerRadius="8,8,0,0"</c> set the top-left, top-right, bottom-left and bottom-right corners.
		/// A negative corner uses the platform default for that corner.
		/// </value>
		public CornerRadius CornerRadius
		{
			get => GetValue((BindableProperty<CornerRadius>)CornerRadiusProperty);
			set => SetValue((BindableProperty<CornerRadius>)CornerRadiusProperty, value);
		}

		/// <summary>Gets whether the button is pressed.</summary>
		public bool IsPressed => GetValue((BindableProperty<bool>)IsPressedProperty);

		/// <summary>Occurs after the command executes when the button is activated.</summary>
		public event EventHandler? Clicked;

		/// <summary>Occurs when the enabled button is pressed.</summary>
		public event EventHandler? Pressed;

		/// <summary>Occurs when the press ends, including cancellation.</summary>
		public event EventHandler? Released;

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, ContentButton> On<T>() where T : IConfigPlatform =>
			_platformConfigurationRegistry.Value.On<T>();

		/// <inheritdoc/>
		protected override bool IsEnabledCore => base.IsEnabledCore && CommandElement.GetCanExecute(this, CommandProperty);

		/// <inheritdoc/>
		protected internal override void ChangeVisualState()
		{
			if (IsEnabled && IsPressed)
				VisualStateManager.GoToState(this, ButtonElement.PressedVisualState);
			else
				base.ChangeVisualState();
		}

		/// <inheritdoc/>
		protected override void OnPropertyChanged([CallerMemberName] string? propertyName = null)
		{
			base.OnPropertyChanged(propertyName);
			if (propertyName == BorderColorProperty.PropertyName)
				Handler?.UpdateValue(nameof(IButtonStroke.StrokeColor));
			else if (propertyName == BorderWidthProperty.PropertyName)
				Handler?.UpdateValue(nameof(IButtonStroke.StrokeThickness));
		}

		static void OnBorderWidthChanged(BindableObject bindable, double oldValue, double newValue) =>
			((ContentButton)bindable).InvalidateMeasure();

		WeakCommandSubscription? ICommandElement.CleanupTracker
		{
			get => _commandSubscription;
			set => _commandSubscription = value;
		}

		void ICommandElement.CanExecuteChanged(object? sender, EventArgs e) => RefreshIsEnabledProperty();
		void IButtonElement.SetIsPressed(bool isPressed) => SetValueTyped<bool>(IsPressedPropertyKey, isPressed);
		void IButtonElement.PropagateUpClicked() => Clicked?.Invoke(this, EventArgs.Empty);
		void IButtonElement.PropagateUpPressed() => Pressed?.Invoke(this, EventArgs.Empty);
		void IButtonElement.PropagateUpReleased() => Released?.Invoke(this, EventArgs.Empty);
		void IButton.Clicked() => ButtonElement.ElementClicked(this, this);
		void IButton.Pressed() => ButtonElement.ElementPressed(this, this);
		void IButton.Released() => ButtonElement.ElementReleased(this, this);
		Color IButtonStroke.StrokeColor => BorderColor!;
		double IButtonStroke.StrokeThickness => BorderWidth;
		CornerRadius IButtonStroke.CornerRadius => CornerRadius;
		Size ICrossPlatformLayout.CrossPlatformMeasure(double widthConstraint, double heightConstraint) =>
			ContentButtonLayout.Measure(this, widthConstraint, heightConstraint);
		Size ICrossPlatformLayout.CrossPlatformArrange(Rect bounds) => ContentButtonLayout.Arrange(this, bounds);
		Size IContentView.CrossPlatformMeasure(double widthConstraint, double heightConstraint) =>
			((ICrossPlatformLayout)this).CrossPlatformMeasure(widthConstraint, heightConstraint);
		Size IContentView.CrossPlatformArrange(Rect bounds) => ((ICrossPlatformLayout)this).CrossPlatformArrange(bounds);
	}
}
