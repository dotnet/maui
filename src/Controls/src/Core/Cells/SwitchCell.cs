#nullable disable
using System;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>A <see cref="Microsoft.Maui.Controls.Cell"/> with a label and an on/off switch.</summary>
	[Obsolete("The controls which use SwitchCell (ListView and TableView) are obsolete. Please use CollectionView instead.")]
#if WINDOWS || ANDROID || IOS || MACCATALYST
#pragma warning disable CS0618 // Type or member is obsolete
	[ElementHandler(typeof(Handlers.Compatibility.SwitchCellRenderer))]
#pragma warning restore CS0618 // Type or member is obsolete
#endif
#if WINDOWS
	[WinRT.GeneratedBindableCustomProperty(["AutomationId", "Text", "On", "IsEnabled"], [])]
#endif
	public partial class SwitchCell : Cell
	{
		/// <summary>Bindable property for <see cref="On"/>.</summary>
		[BindableProperty<bool>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty OnProperty = BindableProperty<bool>.CreateCompatible(nameof(On), typeof(SwitchCell), false, propertyChanged: (obj, oldValue, newValue) =>
		{
			var switchCell = (SwitchCell)obj;
			switchCell.OnChanged?.Invoke(obj, new ToggledEventArgs(newValue));
		}, defaultBindingMode: BindingMode.TwoWay);

		/// <summary>Bindable property for <see cref="Text"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty TextProperty = BindableProperty<string>.CreateCompatible(nameof(Text), typeof(SwitchCell), default(string));

		/// <summary>Bindable property for <see cref="OnColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty OnColorProperty = BindableProperty<Color>.CreateCompatible(nameof(OnColor), typeof(SwitchCell), null);

		/// <summary>Gets or sets the color of the switch when it is in the "On" position. This is a bindable property.</summary>
		public Color OnColor
		{
			get { return GetValue((BindableProperty<Color>)OnColorProperty); }
			set { SetValue((BindableProperty<Color>)OnColorProperty, value); }
		}

		/// <summary>Gets or sets the state of the switch. This is a bindable property.</summary>
		public bool On
		{
			get { return GetValue((BindableProperty<bool>)OnProperty); }
			set { SetValue((BindableProperty<bool>)OnProperty, value); }
		}

		/// <summary>Gets or sets the text displayed next to the switch. This is a bindable property.</summary>
		public string Text
		{
			get { return GetValue((BindableProperty<string>)TextProperty); }
			set { SetValue((BindableProperty<string>)TextProperty, value); }
		}

		public event EventHandler<ToggledEventArgs> OnChanged;
	}
}