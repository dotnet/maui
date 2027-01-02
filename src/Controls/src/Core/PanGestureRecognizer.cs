#nullable disable
using System;
using System.ComponentModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Platform;

namespace Microsoft.Maui.Controls
{
	/// <summary>A gesture recognizer for panning content that is larger than its parent view.</summary>
	public class PanGestureRecognizer : GestureRecognizer, IPanGestureController
	{
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static AutoId CurrentId { get; } = new();

		/// <summary>Bindable property for <see cref="TouchPoints"/>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty TouchPointsProperty = BindableProperty<int>.CreateCompatible(nameof(TouchPoints), typeof(PanGestureRecognizer), 1);

		/// <summary>Gets or sets the number of touch points in the gesture. This is a bindable property.</summary>
		public int TouchPoints
		{
			get { return GetValue((BindableProperty<int>)TouchPointsProperty); }
			set { SetValue((BindableProperty<int>)TouchPointsProperty, value); }
		}

		long _gcInteraction;

		void IPanGestureController.SendPan(Element sender, double totalX, double totalY, int gestureId)
		{
			PanUpdated?.Invoke(sender, new PanUpdatedEventArgs(GestureStatus.Running, gestureId, totalX, totalY));
		}

		void IPanGestureController.SendPanCanceled(Element sender, int gestureId)
		{
			InteractionGCRegion.EndInteraction(ref _gcInteraction);
			PanUpdated?.Invoke(sender, new PanUpdatedEventArgs(GestureStatus.Canceled, gestureId));
		}

		void IPanGestureController.SendPanCompleted(Element sender, int gestureId)
		{
			InteractionGCRegion.EndInteraction(ref _gcInteraction);
			PanUpdated?.Invoke(sender, new PanUpdatedEventArgs(GestureStatus.Completed, gestureId));
		}

		void IPanGestureController.SendPanStarted(Element sender, int gestureId)
		{
			// Defer collections while the user drags; a spring-back animation started on completion holds its own interaction.
			if (_gcInteraction == 0)
				_gcInteraction = InteractionGCRegion.BeginInteraction();
			PanUpdated?.Invoke(sender, new PanUpdatedEventArgs(GestureStatus.Started, gestureId));
		}

		public event EventHandler<PanUpdatedEventArgs> PanUpdated;
	}
}
