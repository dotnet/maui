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
			return new MauiSeekBar(Context)
			{
				DuplicateParentStateEnabled = false,
				Max = (int)SliderExtensions.PlatformMaxValue
			};
		}

		protected override void ConnectHandler(SeekBar platformView)
		{
			ChangeListener.Handler = this;
			platformView.SetOnSeekBarChangeListener(ChangeListener);
		}

		protected override void DisconnectHandler(SeekBar platformView)
		{
			ChangeListener.Handler = null;
			platformView.SetOnSeekBarChangeListener(null);
		}

		public static void MapMinimum(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateMinimum(slider);
		}

		public static void MapMaximum(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateMaximum(slider);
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

		void OnProgressChanged(SeekBar seekBar, int progress, bool fromUser)
		{
			if (VirtualView == null || !fromUser)
			{
				return;
			}

			var min = VirtualView.Minimum;
			var max = VirtualView.Maximum;

			var value = min + (max - min) * (progress / SliderExtensions.PlatformMaxValue);

			VirtualView.Value = value;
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

				Handler.OnProgressChanged(seekBar, progress, fromUser);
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
			bool _ignoreMouseWheelFallback;

			public MauiSeekBar(Context context) : base(context)
			{
				_touchSlop = ViewConfiguration.Get(context)!.ScaledTouchSlop;
			}

			public override bool OnGenericMotionEvent(MotionEvent? e)
			{
				if (e is not null &&
					e.ActionMasked == MotionEventActions.Scroll)
				{
					return true;
				}

				return base.OnGenericMotionEvent(e);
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
					_ignoreMouseWheelFallback =
						Enabled &&
						e.GetToolType(0) == MotionEventToolType.Mouse &&
						(int)e.ButtonState == 0;

					if (_ignoreMouseWheelFallback)
					{
						return true;
					}

					if (!Enabled || e.GetToolType(0) == MotionEventToolType.Mouse)
					{
						return base.OnTouchEvent(e);
					}

					_pendingDown = MotionEvent.Obtain(e);
					_primaryPointerId = e.GetPointerId(0);
					return true;
				}

				if (_ignoreMouseWheelFallback)
				{
					if (action is MotionEventActions.Up or MotionEventActions.Cancel)
					{
						_ignoreMouseWheelFallback = false;
					}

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

				if (action == MotionEventActions.Up &&
					_maximumVerticalMovement > _touchSlop &&
					deltaX <= _touchSlop)
				{
					ClearPendingDown();
					return true;
				}

				if (action == MotionEventActions.Move && deltaX <= _touchSlop)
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