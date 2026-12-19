using Google.Android.Material.Slider;

namespace Microsoft.Maui.Handlers;

public class SliderHandler2 : ViewHandler<ISlider, Slider>
{
    public static PropertyMapper<ISlider, SliderHandler2> Mapper =
            new(ViewMapper)
            {
                [nameof(ISlider.Value)] = MapValue,
                [nameof(ISlider.Minimum)] = MapMinimum,
                [nameof(ISlider.Maximum)] = MapMaximum,
                [nameof(ISlider.MinimumTrackColor)] = MapMinimumTrackColor,
                [nameof(ISlider.MaximumTrackColor)] = MapMaximumTrackColor,
                [nameof(ISlider.ThumbColor)] = MapThumbColor,
                [nameof(ISlider.ThumbImageSource)] = MapThumbImageSource,
                [nameof(ISteppedSlider.StepSize)] = SliderStepMapper.MapRangeAndValue,
            };

    public static CommandMapper<ISlider, SliderHandler2> CommandMapper =
            new(ViewCommandMapper);

    public SliderHandler2() : base(Mapper, CommandMapper)
    {
    }

    protected override Slider CreatePlatformView()
    {
        return new SteppedMaterialSlider(MauiMaterialContextThemeWrapper.Create(Context))
        {
            DuplicateParentStateEnabled = false,
            LabelBehavior = LabelFormatter.LabelGone,
        };
    }

    protected override void ConnectHandler(Slider platformView)
    {
        base.ConnectHandler(platformView);
        if (platformView is SteppedMaterialSlider stepped)
            stepped.SetStepHandler(this);

        platformView.Change += OnChange;
        platformView.StartTrackingTouch += OnStartTrackingTouch;
        platformView.StopTrackingTouch += OnStopTrackingTouch;
    }

    protected override void DisconnectHandler(Slider platformView)
    {
        if (platformView is SteppedMaterialSlider stepped)
            stepped.SetStepHandler(null);

        platformView.Change -= OnChange;
        platformView.StartTrackingTouch -= OnStartTrackingTouch;
        platformView.StopTrackingTouch -= OnStopTrackingTouch;
        base.DisconnectHandler(platformView);
    }

    // Slider.ChangeEventArgs: P0 = slider (Slider), P1 = value (float), P2 = fromUser (bool)
    void OnChange(object? sender, Slider.ChangeEventArgs e)
    {
        if (!e.P2 || ((IElementHandler)this).VirtualView is not ISlider slider)
            return;

        if (slider is ISteppedSlider stepped && SliderSteps.TryCreate(stepped, out var steps))
        {
            steps.ApplyInput(this, steps.AtPosition(e.P1));
            return;
        }

        if ((float)slider.Value != e.P1)
        {
            slider.Value = e.P1;
        }
    }

    void OnStartTrackingTouch(object? sender, Slider.StartTrackingTouchEventArgs e)
    {
        VirtualView?.DragStarted();
    }

    void OnStopTrackingTouch(object? sender, Slider.StopTrackingTouchEventArgs e)
    {
        VirtualView?.DragCompleted();
    }

    public static void MapValue(SliderHandler2 handler, ISlider slider)
    {
        handler.PlatformView?.UpdateValue(slider);
    }

    public static void MapMinimum(SliderHandler2 handler, ISlider slider)
    {
        if (!TryMapSteppedRange(handler, slider))
            handler.PlatformView?.UpdateMinimum(slider);
    }

    public static void MapMaximum(SliderHandler2 handler, ISlider slider)
    {
        if (!TryMapSteppedRange(handler, slider))
            handler.PlatformView?.UpdateMaximum(slider);
    }

    static bool TryMapSteppedRange(SliderHandler2 handler, ISlider slider)
    {
        if (handler.PlatformView is not { } platformView || !SliderSteps.TryCreate(slider, out _))
            return false;

        // An invalid grid can leave either native bound in logical coordinates.
        platformView.UpdateMinimum(slider);
        platformView.UpdateMaximum(slider);
        handler.UpdateValue(nameof(ISlider.Value));
        return true;
    }

    public static void MapMinimumTrackColor(SliderHandler2 handler, ISlider slider)
    {
        handler.PlatformView?.UpdateMinimumTrackColor(slider);
    }

    public static void MapMaximumTrackColor(SliderHandler2 handler, ISlider slider)
    {
        handler.PlatformView?.UpdateMaximumTrackColor(slider);
    }

    public static void MapThumbColor(SliderHandler2 handler, ISlider slider)
    {
        handler.PlatformView?.UpdateThumbColor(slider);
    }

    public static void MapThumbImageSource(SliderHandler2 handler, ISlider slider)
    {
        var provider = handler.GetRequiredService<IImageSourceServiceProvider>();

        handler.PlatformView?.UpdateThumbImageSourceAsync(slider, provider)
            .FireAndForget(handler);
    }
}
