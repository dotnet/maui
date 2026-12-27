#nullable disable
using System;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>A <see cref="Microsoft.Maui.Controls.Cell"/> with primary <see cref="Microsoft.Maui.Controls.TextCell.Text"/>  and <see cref="Microsoft.Maui.Controls.TextCell.Detail"/> text.</summary>
	[Obsolete("The controls which use TextCell (ListView and TableView) are obsolete. Please use CollectionView instead.")]
#if WINDOWS || ANDROID || IOS || MACCATALYST
#pragma warning disable CS0618 // Type or member is obsolete
	[ElementHandler(typeof(Handlers.Compatibility.TextCellRenderer))]
#pragma warning restore CS0618 // Type or member is obsolete
#endif
#if WINDOWS
	[WinRT.GeneratedBindableCustomProperty(["AutomationId", "Text", "TextColor", "Detail", "DetailColor"], [])]
#endif
	public partial class TextCell : Cell, ICommandElement
	{
		/// <summary>Bindable property for <see cref="Command"/>.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty CommandProperty;

		/// <summary>Bindable property for <see cref="CommandParameter"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty CommandParameterProperty;

		static TextCell()
		{
			CommandParameterProperty = BindableProperty<object>.CreateCompatible(nameof(CommandParameter), typeof(TextCell),
				null,
				propertyChanged: CommandElement.OnCommandParameterChanged);

			CommandProperty = BindableProperty<ICommand>.CreateCompatible(nameof(Command), typeof(TextCell),
				propertyChanging: CommandElement.OnCommandChanging,
				propertyChanged: CommandElement.OnCommandChanged);

			// Register dependency: Command depends on CommandParameter for CanExecute evaluation
			// See https://github.com/dotnet/maui/issues/31939
			CommandProperty.DependsOn(CommandParameterProperty);
		}

		/// <summary>Bindable property for <see cref="Text"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty TextProperty = BindableProperty<string>.CreateCompatible(nameof(Text), typeof(TextCell), default(string));

		/// <summary>Bindable property for <see cref="Detail"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty DetailProperty = BindableProperty<string>.CreateCompatible(nameof(Detail), typeof(TextCell), default(string));

		/// <summary>Bindable property for <see cref="TextColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TextColorProperty = BindableProperty<Color>.CreateCompatible(nameof(TextColor), typeof(TextCell), null);

		/// <summary>Bindable property for <see cref="DetailColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty DetailColorProperty = BindableProperty<Color>.CreateCompatible(nameof(DetailColor), typeof(TextCell), null);

		/// <summary>Gets or sets the ICommand to be executed when the TextCell is tapped. This is a bindable property.</summary>
		/// <remarks>Setting the Command property has a side effect of changing the Enabled property depending on ICommand.CanExecute.</remarks>
		public ICommand Command
		{
			get { return GetValue((BindableProperty<ICommand>)CommandProperty); }
			set { SetValue((BindableProperty<ICommand>)CommandProperty, value); }
		}

		/// <summary>Gets or sets the parameter passed when invoking the Command. This is a bindable property.</summary>
		public object CommandParameter
		{
			get { return GetValue(CommandParameterProperty); }
			set { SetValue(CommandParameterProperty, value); }
		}

		/// <summary>Gets or sets the secondary text to be displayed in the TextCell. This is a bindable property.</summary>
		public string Detail
		{
			get { return GetValue((BindableProperty<string>)DetailProperty); }
			set { SetValue((BindableProperty<string>)DetailProperty, value); }
		}

		/// <summary>Gets or sets the color to render the secondary text. This is a bindable property.</summary>
		/// <remarks>Not all platforms may support transparent text rendering. Using Color.Default will result in the system theme color being used.</remarks>
		public Color DetailColor
		{
			get { return GetValue((BindableProperty<Color>)DetailColorProperty); }
			set { SetValue((BindableProperty<Color>)DetailColorProperty, value); }
		}

		/// <summary>Gets or sets the primary text to be displayed. This is a bindable property.</summary>
		public string Text
		{
			get { return GetValue((BindableProperty<string>)TextProperty); }
			set { SetValue((BindableProperty<string>)TextProperty, value); }
		}

		/// <summary>Gets or sets the color to render the primary text. This is a bindable property.</summary>
		/// <remarks>Not all platforms may support transparent text rendering. Using Color.Default will result in the system theme color being used. Color.Default is the default color value.</remarks>
		public Color TextColor
		{
			get { return GetValue((BindableProperty<Color>)TextColorProperty); }
			set { SetValue((BindableProperty<Color>)TextColorProperty, value); }
		}

		protected internal override void OnTapped()
		{
			base.OnTapped();

			if (!IsEnabled)
			{
				return;
			}

			Command?.Execute(CommandParameter);
		}

		void ICommandElement.CanExecuteChanged(object sender, EventArgs eventArgs)
		{
			IsEnabled = CommandElement.GetCanExecute(this, CommandProperty);
		}

		WeakCommandSubscription ICommandElement.CleanupTracker { get; set; }
	}
}