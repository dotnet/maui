#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Recognizes drop gestures and handles data transfer during drag and drop operations.
	/// </summary>
	public class DropGestureRecognizer : GestureRecognizer
	{
		/// <summary>Bindable property for <see cref="AllowDrop"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty AllowDropProperty = BindableProperty<bool>.CreateCompatible(nameof(AllowDrop), typeof(DropGestureRecognizer), true);

		/// <summary>Bindable property for <see cref="DragOverCommand"/>.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty DragOverCommandProperty = BindableProperty<ICommand>.CreateCompatible(nameof(DragOverCommand), typeof(DropGestureRecognizer), null);

		/// <summary>Bindable property for <see cref="DragOverCommandParameter"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty DragOverCommandParameterProperty = BindableProperty<object>.CreateCompatible(nameof(DragOverCommandParameter), typeof(DropGestureRecognizer), null);

		/// <summary>Bindable property for <see cref="DragLeaveCommand"/>.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty DragLeaveCommandProperty = BindableProperty<ICommand>.CreateCompatible(nameof(DragLeaveCommand), typeof(DropGestureRecognizer), null);

		/// <summary>Bindable property for <see cref="DragLeaveCommandParameter"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty DragLeaveCommandParameterProperty = BindableProperty<object>.CreateCompatible(nameof(DragLeaveCommandParameter), typeof(DropGestureRecognizer), null);

		/// <summary>Bindable property for <see cref="DropCommand"/>.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty DropCommandProperty = BindableProperty<ICommand>.CreateCompatible(nameof(DropCommand), typeof(DropGestureRecognizer), null);

		/// <summary>Bindable property for <see cref="DropCommandParameter"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty DropCommandParameterProperty = BindableProperty<object>.CreateCompatible(nameof(DropCommandParameter), typeof(DropGestureRecognizer), null);

		/// <summary>
		/// Initializes a new instance of the <see cref="DropGestureRecognizer"/> class.
		/// </summary>
		public DropGestureRecognizer()
		{
		}

		/// <summary>
		/// Occurs when a dragged element leaves the drop target.
		/// </summary>
		public event EventHandler<DragEventArgs> DragLeave;

		/// <summary>
		/// Occurs when a dragged element is over the drop target.
		/// </summary>
		public event EventHandler<DragEventArgs> DragOver;

		/// <summary>
		/// Occurs when an element is dropped on the drop target.
		/// </summary>
		public event EventHandler<DropEventArgs> Drop;

		/// <summary>
		/// Gets or sets a value indicating whether the element can accept dropped data. This is a bindable property.
		/// </summary>
		public bool AllowDrop
		{
			get { return GetValue((BindableProperty<bool>)AllowDropProperty); }
			set { SetValue((BindableProperty<bool>)AllowDropProperty, value); }
		}

		/// <summary>
		/// Gets or sets the command to invoke when a dragged element is over the drop target. This is a bindable property.
		/// </summary>
		public ICommand DragOverCommand
		{
			get { return GetValue((BindableProperty<ICommand>)DragOverCommandProperty); }
			set { SetValue((BindableProperty<ICommand>)DragOverCommandProperty, value); }
		}

		/// <summary>
		/// Gets or sets the parameter to pass to <see cref="DragOverCommand"/>. This is a bindable property.
		/// </summary>
		public object DragOverCommandParameter
		{
			get { return (object)GetValue(DragOverCommandParameterProperty); }
			set { SetValue(DragOverCommandParameterProperty, value); }
		}

		/// <summary>
		/// Gets or sets the command to invoke when a dragged element leaves the drop target. This is a bindable property.
		/// </summary>
		public ICommand DragLeaveCommand
		{
			get { return GetValue((BindableProperty<ICommand>)DragLeaveCommandProperty); }
			set { SetValue((BindableProperty<ICommand>)DragLeaveCommandProperty, value); }
		}

		/// <summary>
		/// Gets or sets the parameter to pass to <see cref="DragLeaveCommand"/>. This is a bindable property.
		/// </summary>
		public object DragLeaveCommandParameter
		{
			get { return (object)GetValue(DragLeaveCommandParameterProperty); }
			set { SetValue(DragLeaveCommandParameterProperty, value); }
		}

		/// <summary>
		/// Gets or sets the command to invoke when an element is dropped. This is a bindable property.
		/// </summary>
		public ICommand DropCommand
		{
			get { return GetValue((BindableProperty<ICommand>)DropCommandProperty); }
			set { SetValue((BindableProperty<ICommand>)DropCommandProperty, value); }
		}

		/// <summary>
		/// Gets or sets the parameter to pass to <see cref="DropCommand"/>. This is a bindable property.
		/// </summary>
		public object DropCommandParameter
		{
			get { return (object)GetValue(DropCommandParameterProperty); }
			set { SetValue(DropCommandParameterProperty, value); }
		}

		/// <summary>
		/// Raises the <see cref="DragOver"/> event.
		/// </summary>
		/// <param name="args">The event arguments.</param>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendDragOver(DragEventArgs args)
		{
			DragOverCommand?.Execute(DragOverCommandParameter);
			DragOver?.Invoke(Parent ?? this, args);
		}

#nullable enable
		/// <summary>
		/// Executes the associated command and raises the <see cref="DragLeave"/> event.
		/// </summary>
		/// <param name="args">The event arguments that describe the drag operation.</param>
		/// <remarks>This infrastructure method is intended for gesture platform managers.</remarks>
		/// <exception cref="ArgumentNullException"><paramref name="args"/> is <see langword="null"/>.</exception>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendDragLeave(DragEventArgs args)
		{
			_ = args ?? throw new ArgumentNullException(nameof(args));

			DragLeaveCommand?.Execute(DragLeaveCommandParameter);
			DragLeave?.Invoke(Parent ?? this, args);
		}

		/// <summary>
		/// Executes the associated command, raises the <see cref="Drop"/> event, and performs default drop processing when the event is not handled.
		/// </summary>
		/// <param name="args">The event arguments that describe the drop operation.</param>
		/// <returns>A task that completes when event dispatch and any default drop processing are complete.</returns>
		/// <remarks>This infrastructure method is intended for gesture platform managers.</remarks>
		/// <exception cref="ArgumentNullException"><paramref name="args"/> is <see langword="null"/>.</exception>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public Task SendDrop(DropEventArgs args)
		{
			_ = args ?? throw new ArgumentNullException(nameof(args));

			return SendDropCore(args);
		}
#nullable disable

		async Task SendDropCore(DropEventArgs args)
		{
			if (!AllowDrop)
				return;

			DropCommand?.Execute(DropCommandParameter);
			Drop?.Invoke(Parent ?? this, args);

			if (!args.Handled)
			{
				var dataView = args.Data;
				var internalProperties = dataView.PropertiesInternal;
				IView dragSource = null;
				ImageSource sourceTarget = await dataView.GetImageAsync();
				string text = await dataView.GetTextAsync();

				if (internalProperties.ContainsKey("DragSource"))
				{
					dragSource = (IView)internalProperties["DragSource"];
					if (sourceTarget == null && dragSource is IImageElement imageElement)
						sourceTarget = imageElement.Source;

					if (String.IsNullOrWhiteSpace(text))
					{
						text = dragSource.GetStringValue();
					}
				}

				if (Parent is IImageElement && sourceTarget == null)
					sourceTarget = text;

				if (Parent is Image image)
					image.Source = sourceTarget;
				else if (Parent is ImageButton ib)
					ib.Source = sourceTarget;
				else if (Parent is Button b)
					b.ImageSource = sourceTarget;

				Parent?.TrySetValue(text);
			}
		}
	}
}