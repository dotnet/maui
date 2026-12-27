using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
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
					return;

				Handler.OnProgressChanged(progress, fromUser);
			}

			public void OnStartTrackingTouch(SeekBar? seekBar)
			{
				if (Handler == null || seekBar == null)
					return;

				Handler.OnStartTrackingTouch(seekBar);
			}

			public void OnStopTrackingTouch(SeekBar? seekBar)
			{
				if (Handler == null || seekBar == null)
					return;

				Handler.OnStopTrackingTouch(seekBar);
			}
		}
	}
}