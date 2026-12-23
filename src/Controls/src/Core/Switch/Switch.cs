#nullable disable
using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Represents a control that the user can toggle between two states: on or off.
	/// </summary>
	/// <remarks>
	/// A <see cref="Switch"/> is a UI element that can be toggled between on and off states.
	/// Use the <see cref="IsToggled"/> property to determine or set the current state.
	/// </remarks>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
#if ANDROID
	[SwitchHandler]
#else
	[ElementHandler(typeof(SwitchHandler))]
#endif
	public partial class Switch : View, IElementConfiguration<Switch>, ISwitch
	{
#if ANDROID
		internal sealed class SwitchHandlerAttribute : ElementHandlerAttribute
		{
			[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
			public override Type GetHandlerType()
			{
				if (RuntimeFeature.IsMaterial3Enabled)
					return typeof(SwitchHandler2);

				return typeof(SwitchHandler);
			}
		}
#endif

		/// <summary>
		/// The visual state name for when the switch is in the on position.
		/// </summary>
		/// <value>The string "On".</value>
		public const string SwitchOnVisualState = "On";
		
		/// <summary>
		/// The visual state name for when the switch is in the off position.
		/// </summary>
		/// <value>The string "Off".</value>
		public const string SwitchOffVisualState = "Off";

		/// <summary>Bindable property for <see cref="IsToggled"/>. This is a bindable property.</summary>
		[BindableProperty<bool>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty IsToggledProperty = BindableProperty<bool>.CreateCompatible(nameof(IsToggled), typeof(Switch), false, propertyChanged: (bindable, oldValue, newValue) =>
		{
			((Switch)bindable).Toggled?.Invoke(bindable, new ToggledEventArgs(newValue));
			((Switch)bindable).ChangeVisualState();
			((IView)bindable)?.Handler?.UpdateValue(nameof(ISwitch.TrackColor));

		}, defaultBindingMode: BindingMode.TwoWay);

		/// <summary>Bindable property for <see cref="OnColor"/>. This is a bindable property.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty OnColorProperty = BindableProperty<Color>.CreateCompatible(nameof(OnColor), typeof(Switch), null,
			propertyChanged: (bindable, oldValue, newValue) =>
			{
				((IView)bindable)?.Handler?.UpdateValue(nameof(ISwitch.TrackColor));
			});

		/// <summary>Bindable property for <see cref="OffColor"/>. This is a bindable property.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty OffColorProperty = BindableProperty<Color>.CreateCompatible(nameof(OffColor), typeof(Switch), null,
			propertyChanged: (bindable, oldValue, newValue) =>
			{
				((IView)bindable)?.Handler?.UpdateValue(nameof(ISwitch.TrackColor));
			});

		/// <summary>Bindable property for <see cref="ThumbColor"/>. This is a bindable property.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty ThumbColorProperty = BindableProperty<Color>.CreateCompatible(nameof(ThumbColor), typeof(Switch), null);

		/// <summary>
		/// Gets or sets the color of the switch track when it is in the on position.
		/// This is a bindable property.
		/// </summary>
		/// <value>The <see cref="Color"/> of the track when on. The default is <see langword="null"/>, which uses the platform default.</value>
		public Color OnColor
		{
			get { return GetValue((BindableProperty<Color>)OnColorProperty); }
			set { SetValue((BindableProperty<Color>)OnColorProperty, value); }
		}

		/// <summary>
		/// Gets or sets the color of the switch track when it is in the off position.
		/// This is a bindable property.
		/// </summary>
		/// <value>The <see cref="Color"/> of the track when off. The default is <see langword="null"/>, which uses the platform default.</value>
		public Color OffColor
		{
			get { return GetValue((BindableProperty<Color>)OffColorProperty); }
			set { SetValue((BindableProperty<Color>)OffColorProperty, value); }
		}


		/// <summary>
		/// Gets or sets the color of the switch thumb (the movable circular part).
		/// This is a bindable property.
		/// </summary>
		/// <value>The <see cref="Color"/> of the thumb. The default is <see langword="null"/>, which uses the platform default.</value>
		public Color ThumbColor
		{
			get { return GetValue((BindableProperty<Color>)ThumbColorProperty); }
			set { SetValue((BindableProperty<Color>)ThumbColorProperty, value); }
		}

		readonly Lazy<PlatformConfigurationRegistry<Switch>> _platformConfigurationRegistry;

		/// <summary>
		/// Initializes a new instance of the <see cref="Switch"/> class.
		/// </summary>
		public Switch()
		{
			_platformConfigurationRegistry = new Lazy<PlatformConfigurationRegistry<Switch>>(() => new PlatformConfigurationRegistry<Switch>(this));
		}

		/// <summary>
		/// Gets or sets a value indicating whether the switch is in the on position.
		/// This is a bindable property.
		/// </summary>
		/// <value><see langword="true"/> if the switch is on; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
		public bool IsToggled
		{
			get { return GetValue((BindableProperty<bool>)IsToggledProperty); }
			set { SetValue((BindableProperty<bool>)IsToggledProperty, value); }
		}

		protected internal override void ChangeVisualState()
		{
			base.ChangeVisualState();
			if (IsEnabled && IsToggled)
				VisualStateManager.GoToState(this, SwitchOnVisualState);
			else if (IsEnabled && !IsToggled)
				VisualStateManager.GoToState(this, SwitchOffVisualState);
		}

		/// <summary>
		/// Occurs when the <see cref="IsToggled"/> property changes.
		/// </summary>
		public event EventHandler<ToggledEventArgs> Toggled;

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, Switch> On<T>() where T : IConfigPlatform
		{
			return _platformConfigurationRegistry.Value.On<T>();
		}

		// Not a Controls mapper remap: custom ISwitch handlers only know the Core IsOn key, so update through it.
		protected override void OnPropertyChanged([CallerMemberName] string propertyName = null)
		{
			base.OnPropertyChanged(propertyName);

			if (propertyName == IsToggledProperty.PropertyName)
				Handler?.UpdateValue(nameof(ISwitch.IsOn));
		}

		Color ISwitch.TrackColor
		{
			get
			{
				if (IsToggled)
				{
					return OnColor;
				}
				else
				{
					return OffColor;
				}
			}
		}

		bool ISwitch.IsOn
		{
			get => IsToggled;
			set => SetValue(IsToggledProperty, BooleanBoxes.Box(value), SetterSpecificity.FromHandler);
		}

		private protected override string GetDebuggerDisplay()
		{
			return $"{base.GetDebuggerDisplay()}, IsToggled = {IsToggled}";
		}

		internal override bool TrySetValue(string text)
		{
			if (bool.TryParse(text, out bool swResult))
			{
				IsToggled = swResult;
				return true;
			}

			return false;
		}
	}
}
