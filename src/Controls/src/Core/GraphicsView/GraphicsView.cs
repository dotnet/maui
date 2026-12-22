#nullable disable
using System;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	[ElementHandler(typeof(GraphicsViewHandler))]
	public class GraphicsView : View, IGraphicsView
	{
		public event EventHandler<TouchEventArgs> StartHoverInteraction;
		public event EventHandler<TouchEventArgs> MoveHoverInteraction;
		public event EventHandler EndHoverInteraction;
		public event EventHandler<TouchEventArgs> StartInteraction;
		public event EventHandler<TouchEventArgs> DragInteraction;
		public event EventHandler<TouchEventArgs> EndInteraction;
		public event EventHandler CancelInteraction;

		/// <summary>Bindable property for <see cref="Drawable"/>.</summary>
		[BindableProperty<IDrawable>]
		public static readonly BindableProperty DrawableProperty =
			BindableProperty<IDrawable>.CreateCompatible(nameof(Drawable), typeof(GraphicsView), null, propertyChanged: OnDrawablePropertyChanged);

		public IDrawable Drawable
		{
			set { SetValue((BindableProperty<IDrawable>)DrawableProperty, value); }
			get { return GetValue((BindableProperty<IDrawable>)DrawableProperty); }
		}

		/// <summary>Bindable property for <see cref="MirrorContentForRtl"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty MirrorContentForRtlProperty =
			BindableProperty<bool>.CreateCompatible(nameof(MirrorContentForRtl), typeof(GraphicsView), false);

		/// <summary>
		/// Gets or sets a value indicating whether the drawn content is mirrored horizontally
		/// when the view uses a right-to-left <see cref="VisualElement.FlowDirection"/> on Android.
		/// The default is <c>false</c>, so text and other content keep their normal orientation.
		/// Set it to <c>true</c> to restore the mirrored drawing behavior of earlier versions.
		/// </summary>
		public bool MirrorContentForRtl
		{
			get => GetValue((BindableProperty<bool>)MirrorContentForRtlProperty);
			set => SetValue((BindableProperty<bool>)MirrorContentForRtlProperty, value);
		}

		public void Invalidate()
		{
			Handler?.Invoke(nameof(IGraphicsView.Invalidate));
		}

		void IGraphicsView.CancelInteraction() => CancelInteraction?.Invoke(this, EventArgs.Empty);

		void IGraphicsView.DragInteraction(PointF[] points) => DragInteraction?.Invoke(this, new TouchEventArgs(points, true));

		void IGraphicsView.EndHoverInteraction() => EndHoverInteraction?.Invoke(this, EventArgs.Empty);

		void IGraphicsView.EndInteraction(PointF[] points, bool isInsideBounds) => EndInteraction?.Invoke(this, new TouchEventArgs(points, isInsideBounds));

		void IGraphicsView.StartHoverInteraction(PointF[] points) => StartHoverInteraction?.Invoke(this, new TouchEventArgs(points, true));

		void IGraphicsView.MoveHoverInteraction(PointF[] points) => MoveHoverInteraction?.Invoke(this, new TouchEventArgs(points, true));

		void IGraphicsView.StartInteraction(PointF[] points) => StartInteraction?.Invoke(this, new TouchEventArgs(points, true));

		protected override void OnBindingContextChanged()
		{
			base.OnBindingContextChanged();
			if (Drawable is BindableObject bindable)
			{
				SetInheritedBindingContext(bindable, BindingContext);
			}
		}

		static void OnDrawablePropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			if (oldValue is BindableObject oldDrawable)
			{
				SetInheritedBindingContext(oldDrawable, null);
			}

			if (newValue is BindableObject newDrawable)
			{
				SetInheritedBindingContext(newDrawable, bindable.BindingContext);
			}
		}
	}
	public class TouchEventArgs : EventArgs
	{
		public TouchEventArgs()
		{

		}

		public TouchEventArgs(PointF[] points, bool isInsideBounds)
		{
			Touches = points;
			IsInsideBounds = isInsideBounds;
		}

		/// <summary>
		/// This is only used for EndInteraction;
		/// </summary>
		public bool IsInsideBounds { get; private set; }

		public PointF[] Touches { get; private set; }
	}

}