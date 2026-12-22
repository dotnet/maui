#nullable disable
using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using static Microsoft.Maui.Primitives.Dimension;

namespace Microsoft.Maui.Controls
{
	/// <summary>A control that can edit multiple lines of text.</summary>
#if ANDROID
	[EditorHandler]
#else
	[ElementHandler(typeof(EditorHandler))]
#endif
	public partial class Editor : InputView, IEditorController, ITextAlignmentElement, IElementConfiguration<Editor>, IEditor
	{
#if ANDROID
		internal sealed class EditorHandlerAttribute : ElementHandlerAttribute
		{
			[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
			public override Type GetHandlerType()
			{
				if (RuntimeFeature.IsMaterial3Enabled)
					return typeof(EditorHandler2);

				return typeof(EditorHandler);
			}
		}
#endif

		/// <summary>Identifies the Text bindable property.</summary>
		[BindableProperty<string>(DefaultBindingMode = BindingMode.TwoWay)]
		public new static readonly BindableProperty TextProperty = InputView.TextProperty;

		/// <inheritdoc cref="InputView.FontFamilyProperty"/>
		[BindableProperty<string>]
		public new static readonly BindableProperty FontFamilyProperty = InputView.FontFamilyProperty;

		/// <inheritdoc cref="InputView.FontSizeProperty"/>
		[BindableProperty<double>]
		public new static readonly BindableProperty FontSizeProperty = InputView.FontSizeProperty;

		/// <inheritdoc cref="InputView.FontAttributesProperty"/>
		[BindableProperty<FontAttributes>]
		public new static readonly BindableProperty FontAttributesProperty = InputView.FontAttributesProperty;

		/// <inheritdoc cref="InputView.FontAutoScalingEnabledProperty"/>
		[BindableProperty<bool>]
		public new static readonly BindableProperty FontAutoScalingEnabledProperty = InputView.FontAutoScalingEnabledProperty;

		/// <summary>Backing store for the <see cref="Microsoft.Maui.Controls.InputView.TextColor"/> property.</summary>
		[BindableProperty<Color>]
		public new static readonly BindableProperty TextColorProperty = InputView.TextColorProperty;

		/// <summary>Bindable property for character spacing in the editor text. This is a bindable property.</summary>
		[BindableProperty<double>]
		public new static readonly BindableProperty CharacterSpacingProperty = InputView.CharacterSpacingProperty;

		/// <summary>Backing store for the <see cref="Microsoft.Maui.Controls.InputView.Placeholder"/> property.</summary>
		[BindableProperty<string>]
		public new static readonly BindableProperty PlaceholderProperty = InputView.PlaceholderProperty;

		/// <summary>Backing store for the <see cref="Microsoft.Maui.Controls.InputView.PlaceholderColor"/> property.</summary>
		[BindableProperty<Color>]
		public new static readonly BindableProperty PlaceholderColorProperty = InputView.PlaceholderColorProperty;

		/// <inheritdoc cref="InputView.IsTextPredictionEnabledProperty"/>
		[BindableProperty<bool>]
		public new static readonly BindableProperty IsTextPredictionEnabledProperty = InputView.IsTextPredictionEnabledProperty;

		/// <inheritdoc cref="InputView.CursorPositionProperty"/>
		[BindableProperty<int>]
		public new static readonly BindableProperty CursorPositionProperty = InputView.CursorPositionProperty;

		/// <inheritdoc cref="InputView.SelectionLengthProperty"/>
		[BindableProperty<int>]
		public new static readonly BindableProperty SelectionLengthProperty = InputView.SelectionLengthProperty;

		/// <summary>Bindable property for <see cref="AutoSize"/>.</summary>
		[BindableProperty<EditorAutoSizeOption>]
		public static readonly BindableProperty AutoSizeProperty = BindableProperty<EditorAutoSizeOption>.CreateCompatible(nameof(AutoSize), typeof(Editor), defaultValue: EditorAutoSizeOption.Disabled, propertyChanged: (bindable, oldValue, newValue)
			=> ((Editor)bindable)?.UpdateAutoSizeOption());

		/// <summary>Bindable property for <see cref="HorizontalTextAlignment"/>.</summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty HorizontalTextAlignmentProperty = TextAlignmentElement.HorizontalTextAlignmentProperty;

		/// <summary>Bindable property for <see cref="VerticalTextAlignment"/>.</summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty VerticalTextAlignmentProperty = BindableProperty<TextAlignment>.CreateCompatible(nameof(VerticalTextAlignment), typeof(Editor), TextAlignment.Start);

		/// <summary>Bindable property for <see cref="ReturnCommand"/>.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty ReturnCommandProperty = BindableProperty<ICommand>.CreateCompatible(nameof(ReturnCommand), typeof(Editor), default(ICommand));

		/// <summary>Bindable property for <see cref="ReturnCommandParameter"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty ReturnCommandParameterProperty = BindableProperty<object>.CreateCompatible(nameof(ReturnCommandParameter), typeof(Editor), default(object));

		readonly Lazy<PlatformConfigurationRegistry<Editor>> _platformConfigurationRegistry;

		/// <summary>Gets or sets a value that controls whether the editor will change size to accommodate input as the user enters it. This is a bindable property.</summary>
		/// <value>An <see cref="EditorAutoSizeOption"/> value. The default is <see cref="EditorAutoSizeOption.Disabled"/>.</value>
		/// <remarks>Automatic resizing is turned off by default.</remarks>
		public EditorAutoSizeOption AutoSize
		{
			get { return GetValue((BindableProperty<EditorAutoSizeOption>)AutoSizeProperty); }
			set { SetValue((BindableProperty<EditorAutoSizeOption>)AutoSizeProperty, value); }
		}

		/// <summary>
		/// Gets or sets the horizontal alignment of the text within the editor. This is a bindable property.
		/// </summary>
		/// <value>A <see cref="TextAlignment"/> value. The default is <see cref="TextAlignment.Start"/>.</value>
		public TextAlignment HorizontalTextAlignment
		{
			get { return GetValue((BindableProperty<TextAlignment>)HorizontalTextAlignmentProperty); }
			set { SetValue((BindableProperty<TextAlignment>)HorizontalTextAlignmentProperty, value); }
		}

		/// <summary>
		/// Gets or sets the vertical alignment of the text within the editor. This is a bindable property.
		/// </summary>
		/// <value>A <see cref="TextAlignment"/> value. The default is <see cref="TextAlignment.Start"/>.</value>
		public TextAlignment VerticalTextAlignment
		{
			get { return GetValue((BindableProperty<TextAlignment>)VerticalTextAlignmentProperty); }
			set { SetValue((BindableProperty<TextAlignment>)VerticalTextAlignmentProperty, value); }
		}

		/// <summary>
		/// Gets or sets the command to run when the editor text is completed.
		/// This is a bindable property.
		/// </summary>
		public ICommand ReturnCommand
		{
			get => GetValue((BindableProperty<ICommand>)ReturnCommandProperty);
			set => SetValue((BindableProperty<ICommand>)ReturnCommandProperty, value);
		}

		/// <summary>
		/// Gets or sets the parameter object for the <see cref="ReturnCommand" /> that can be used to provide extra information.
		/// This is a bindable property.
		/// </summary>
		public object ReturnCommandParameter
		{
			get => GetValue(ReturnCommandParameterProperty);
			set => SetValue(ReturnCommandParameterProperty, value);
		}


		void UpdateAutoSizeOption()
		{
			if (AutoSize == EditorAutoSizeOption.TextChanges && this.IsShimmed())
				InvalidateMeasure();
		}

		/// <summary>
		/// Occurs when the user finalizes the text in the editor with a completion action.
		/// </summary>
		/// <remarks>
		/// This event is typically raised when the user presses a hardware or software keyboard's done/return key,
		/// although the specific trigger may vary by platform.
		/// </remarks>
		public event EventHandler Completed;
		double _previousWidthConstraint;
		double _previousHeightConstraint;
		double _previousWidthRequest;
		double _previousHeightRequest;
		Thickness _previousMargin;

		Rect _previousBounds;

		/// <summary>Initializes a new instance of the Editor class.</summary>
		/// <remarks>The following example creates a Editor with a Chat keyboard that fills the available space.</remarks>
		public Editor()
		{
			_platformConfigurationRegistry = new Lazy<PlatformConfigurationRegistry<Editor>>(() => new PlatformConfigurationRegistry<Editor>(this));
		}

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, Editor> On<T>() where T : IConfigPlatform
		{
			return _platformConfigurationRegistry.Value.On<T>();
		}

		/// <summary>Internal API for Microsoft.Maui.Controls platform use.</summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendCompleted()
		{
			if (IsEnabled)
			{
				Completed?.Invoke(this, EventArgs.Empty);

				if (ReturnCommand is not null && ReturnCommand.CanExecute(ReturnCommandParameter))
				{
					ReturnCommand.Execute(ReturnCommandParameter);
				}
			}
		}

		protected override void OnTextChanged(string oldValue, string newValue)
		{
			base.OnTextChanged(oldValue, newValue);

			if (AutoSize == EditorAutoSizeOption.TextChanges)
			{
				InvalidateMeasure();
			}
		}

		public void OnHorizontalTextAlignmentPropertyChanged(TextAlignment oldValue, TextAlignment newValue)
		{
		}

		void IEditor.Completed()
		{
			(this as IEditorController).SendCompleted();
		}

		protected override Size ArrangeOverride(Rect bounds)
		{
			_previousBounds = bounds;
			return base.ArrangeOverride(bounds);
		}

		protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
		{
			if (AutoSize == EditorAutoSizeOption.TextChanges)
			{
				return base.MeasureOverride(widthConstraint, heightConstraint);
			}

			IView view = this;
			if (Width > 0 &&
				Height > 0 &&
				// If the user hasn't changed any of the WxH constraints then we don't want to remeasure
				// We want the Editor to remain the same size
				_previousWidthRequest == WidthRequest &&
				_previousHeightRequest == HeightRequest &&
				_previousMargin == Margin &&
				// If the user has explicitly set the width and height we don't need to special case around AutoSize
				// The explicitly set values will already stop any resizing from happening
				(!IsExplicitSet(view.Width) || !IsExplicitSet(view.Height))
				)
			{
				// check if the min/max constraints have changed and are no longer valid
				if (IsExplicitSet(view.MinimumWidth) && Width < view.MinimumWidth ||
					IsExplicitSet(view.MaximumWidth) && Width > view.MaximumWidth ||
					IsExplicitSet(view.MinimumHeight) && Height < view.MinimumHeight ||
					IsExplicitSet(view.MaximumHeight) && Height > view.MaximumHeight)
				{
					_previousWidthConstraint = -1;
					_previousHeightConstraint = -1;
				}
				else if ((TheSame(_previousHeightConstraint, heightConstraint) &&
					TheSame(_previousWidthConstraint, widthConstraint)) ||
					(TheSame(_previousHeightConstraint, _previousBounds.Height) &&
					TheSame(_previousWidthConstraint, _previousBounds.Width)))
				{
					// Just return previously established desired size
					return DesiredSize;
				}
			}

			_previousWidthRequest = WidthRequest;
			_previousHeightRequest = HeightRequest;
			_previousMargin = Margin;
			_previousWidthConstraint = widthConstraint;
			_previousHeightConstraint = heightConstraint;

			return base.MeasureOverride(widthConstraint, heightConstraint);

			bool TheSame(double width, double otherWidth)
			{
				return width == otherWidth ||
					(width - otherWidth) < double.Epsilon;
			}
		}

		internal override bool TrySetValue(string text)
		{
			Text = text;
			return true;
		}
	}
}
