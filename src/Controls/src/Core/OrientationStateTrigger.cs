#nullable disable
using System;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Devices;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A state trigger that activates when the device orientation matches the specified <see cref="Orientation"/>.
	/// </summary>
	public sealed class OrientationStateTrigger : StateTriggerBase
	{
		readonly WeakDisplayInfoChangedProxy _displayInfoProxy = new();
		// The proxy holds the handler weakly, so the trigger keeps it alive.
		readonly EventHandler<DisplayInfoChangedEventArgs> _displayInfoChanged;

		/// <summary>
		/// Initializes a new instance of the <see cref="OrientationStateTrigger"/> class.
		/// </summary>
		public OrientationStateTrigger()
		{
			_displayInfoChanged = OnInfoPropertyChanged;
			UpdateState();
		}

		/// <summary>
		/// Gets or sets the orientation that activates this trigger. This is a bindable property.
		/// </summary>
		public DisplayOrientation Orientation
		{
			get => GetValue((BindableProperty<DisplayOrientation>)OrientationProperty);
			set => SetValue((BindableProperty<DisplayOrientation>)OrientationProperty, value);
		}

		/// <summary>Bindable property for <see cref="Orientation"/>.</summary>
		[BindableProperty<DisplayOrientation>]
		public static readonly BindableProperty OrientationProperty =
			BindableProperty<DisplayOrientation>.CreateCompatible(nameof(Orientation), typeof(OrientationStateTrigger), DisplayOrientation.Unknown,
				propertyChanged: OnOrientationChanged);

		static void OnOrientationChanged(BindableObject bindable, DisplayOrientation oldvalue, DisplayOrientation newvalue)
		{
			((OrientationStateTrigger)bindable).UpdateState();
		}

		protected override void OnAttached()
		{
			base.OnAttached();

			if (!DesignMode.IsDesignModeEnabled)
			{
				UpdateState();
				_displayInfoProxy.Subscribe(DeviceDisplay.Current, _displayInfoChanged);
			}
		}

		protected override void OnDetached()
		{
			base.OnDetached();

			_displayInfoProxy.Unsubscribe();
		}

		void OnInfoPropertyChanged(object sender, DisplayInfoChangedEventArgs e) =>
			UpdateState();

		void UpdateState()
		{
			var currentOrientation = DeviceDisplay.MainDisplayInfo.Orientation;
			if (Orientation.IsLandscape())
				SetActive(currentOrientation.IsLandscape());
			else if (Orientation.IsPortrait())
				SetActive(currentOrientation.IsPortrait());
			else SetActive(false);
		}
	}
}