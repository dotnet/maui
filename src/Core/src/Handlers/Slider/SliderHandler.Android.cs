using System;
using Android.Content;
using Android.Views;
using Android.Widget;

namespace Microsoft.Maui.Handlers
{
	public partial class SliderHandler : ViewHandler<ISlider, SeekBar>
	{
		SeekBarChangeListener ChangeListener { get; } = new SeekBarChangeListener();

		protected override SeekBar CreatePlatformView()
		{
			return new SteppedSeekBar(Context)
			{
				DuplicateParentStateEnabled = false,
				Max = (int)SliderExtensions.PlatformMaxValue
			};
		}

		protected override void ConnectHandler(SeekBar platformView)
		{
			base.ConnectHandler(platformView);
			if (platformView is SteppedSeekBar stepped)
				stepped.StepHandler = this;

			ChangeListener.Handler = this;
			platformView.SetOnSeekBarChangeListener(ChangeListener);
		}

		protected override void DisconnectHandler(SeekBar platformView)
		{
			if (platformView is SteppedSeekBar stepped)
				stepped.StepHandler = null;

			ChangeListener.Handler = null;
			platformView.SetOnSeekBarChangeListener(null);
			base.DisconnectHandler(platformView);
		}

		public static void MapMinimum(ISliderHandler handler, ISlider slider)
		{
			if (slider is ISteppedSlider { StepSize: not null })
				handler.UpdateValue(nameof(ISlider.Value));
			else
				handler.PlatformView?.UpdateMinimum(slider);
		}

		public static void MapMaximum(ISliderHandler handler, ISlider slider)
		{
			if (slider is ISteppedSlider { StepSize: not null })
				handler.UpdateValue(nameof(ISlider.Value));
			else
				handler.PlatformView?.UpdateMaximum(slider);
		}

		static void MapSeekBarStepSize(ISliderHandler handler, ISlider slider)
		{
			// SeekBar always uses the same native range; only its position needs updating.
			if (slider is ISteppedSlider stepped && (stepped.StepSize is null
				? stepped.ConsumeStepSizeReset()
				: !PropertyMapperPassScope.IsRedundantBulkPassRedirect(handler, nameof(ISteppedSlider.StepSize), nameof(ISlider.Value))))
				handler.UpdateValue(nameof(ISlider.Value));
		}

		public static void MapValue(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateValue(slider);
		}

		public static void MapMinimumTrackColor(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateMinimumTrackColor(slider);
		}

		public static void MapMaximumTrackColor(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateMaximumTrackColor(slider);
		}

		public static void MapThumbColor(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateThumbColor(slider);
		}

		public static void MapThumbImageSource(ISliderHandler handler, ISlider slider)
		{
			var provider = handler.GetRequiredService<IImageSourceServiceProvider>();

			handler.PlatformView?.UpdateThumbImageSourceAsync(slider, provider)
				.FireAndForget(handler);
		}

		void OnProgressChanged(int progress, bool fromUser)
		{
			if (!fromUser || ((IElementHandler)this).VirtualView is not ISlider slider)
				return;
			}

			double position = progress / SliderExtensions.PlatformMaxValue;
			if (slider is ISteppedSlider stepped && SliderSteps.TryCreate(stepped, out var steps))
			{
				steps.ApplyInput(this, steps.AtPosition(position));
				return;
			}

			slider.Value = slider.Minimum + (slider.Maximum - slider.Minimum) * position;
		}

		void OnStartTrackingTouch(SeekBar seekBar) =>
			VirtualView?.DragStarted();

		void OnStopTrackingTouch(SeekBar seekBar) =>
			VirtualView?.DragCompleted();

		internal class SeekBarChangeListener : Java.Lang.Object, SeekBar.IOnSeekBarChangeListener
		{
			public SliderHandler? Handler { get; set; }

			public SeekBarChangeListener()
			{
			}

			public void OnProgressChanged(SeekBar? seekBar, int progress, bool fromUser)
			{
				if (Handler == null || seekBar == null)
				{
					return;
				}

				Handler.OnProgressChanged(progress, fromUser);
			}

			public void OnStartTrackingTouch(SeekBar? seekBar)
			{
				if (Handler == null || seekBar == null)
				{
					return;
				}

				Handler.OnStartTrackingTouch(seekBar);
			}

			public void OnStopTrackingTouch(SeekBar? seekBar)
			{
				if (Handler == null || seekBar == null)
				{
					return;
				}

				Handler.OnStopTrackingTouch(seekBar);
			}
		}

		sealed class MauiSeekBar : SeekBar
		{
			const int InvalidPointerId = -1;

			readonly int _touchSlop;
			MotionEvent? _pendingDown;
			float _maximumVerticalMovement;
			int _primaryPointerId = InvalidPointerId;
			bool _ignoreTouchGesture;

			public MauiSeekBar(Context context) : base(context)
			{
				_touchSlop = ViewConfiguration.Get(context)!.ScaledTouchSlop;
			}

			public override bool OnTouchEvent(MotionEvent? e)
			{
				if (e is null)
				{
					return base.OnTouchEvent(e);
				}

				var action = e.ActionMasked;
				if (action == MotionEventActions.Down)
				{
					ClearPendingDown();
					_ignoreTouchGesture = false;

					if (!Enabled || e.GetToolType(0) == MotionEventToolType.Mouse)
					{
						return base.OnTouchEvent(e);
					}

					_pendingDown = MotionEvent.Obtain(e);
					_primaryPointerId = e.GetPointerId(0);
					return true;
				}

				if (_ignoreTouchGesture)
				{
					if (action is MotionEventActions.Up or MotionEventActions.Cancel)
					{
						_ignoreTouchGesture = false;
					}

					return true;
				}

				if (_pendingDown is not { } down)
				{
					return base.OnTouchEvent(e);
				}

				if (action == MotionEventActions.Cancel)
				{
					ClearPendingDown();
					_ignoreTouchGesture = true;
					return true;
				}

				if (action == MotionEventActions.PointerDown)
				{
					return true;
				}

				if (action == MotionEventActions.PointerUp)
				{
					if (e.GetPointerId(e.ActionIndex) == _primaryPointerId)
					{
						ClearPendingDown();
						_ignoreTouchGesture = true;
					}

					return true;
				}

				if (action != MotionEventActions.Move && action != MotionEventActions.Up)
				{
					return true;
				}

				var pointerIndex = e.FindPointerIndex(_primaryPointerId);
				if (pointerIndex < 0)
				{
					ClearPendingDown();
					_ignoreTouchGesture = true;
					return true;
				}

				var deltaX = Math.Abs(e.GetX(pointerIndex) - down.GetX(0));
				var deltaY = Math.Abs(e.GetY(pointerIndex) - down.GetY(0));
				_maximumVerticalMovement = Math.Max(_maximumVerticalMovement, deltaY);
				var isHorizontalDrag = deltaX > _touchSlop && deltaX > deltaY;

				if (action == MotionEventActions.Up &&
					_maximumVerticalMovement > _touchSlop &&
					!isHorizontalDrag)
				{
					ClearPendingDown();
					return true;
				}

				if (action == MotionEventActions.Move && !isHorizontalDrag)
				{
					return true;
				}

				_pendingDown = null;
				_maximumVerticalMovement = 0;
				_primaryPointerId = InvalidPointerId;
				using (down)
				{
					base.OnTouchEvent(down);
				}

				return base.OnTouchEvent(e);
			}

			protected override void OnDetachedFromWindow()
			{
				ClearPendingDown();
				base.OnDetachedFromWindow();
			}

			void ClearPendingDown()
			{
				_pendingDown?.Dispose();
				_pendingDown = null;
				_maximumVerticalMovement = 0;
				_primaryPointerId = InvalidPointerId;
			}

		}
	}
}