namespace MauiApp1;

public partial class RulesPanel : ContentView
{
    bool alerts;
    public RulesPanel() => InitializeComponent();
    void ToggleAlerts(object? s, EventArgs e) => SetAlerts(!alerts);
    void SetAlerts(bool value)
    {
        alerts = value;
        Numeric.FontSize = Typed.FontSize = MultiTyped.FontSize = value ? 40 : 18;
        Colored.TextColor = TypedColor.TextColor = MultiTyped.TextColor = value ? Colors.Red : Colors.Navy;
        Multi.FlowDirection = value ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Multi.Margin = value ? new Thickness(1,2) : new Thickness(0);
        Styled.IsEnabled = !value;
        Signal.Signal = value ? 9 : 7;
        VisualStateManager.GoToState(Vsm, value ? "Alert" : "Nominal");
        Probe.Event("alerts", value ? "armed" : "idle");
    }

    public Task Verify(Probe p)
    {
        p.Near("custom.literal", 7, Signal.Signal);
        p.Near("custom.setter", 5, StyledSignal.Signal);
        p.Equal("style.base.margin", new Thickness(4,6), Styled.Margin);
        p.Equal("style.base.color", Colors.Navy, Styled.TextColor);
        p.Equal("style.derived.brush", Colors.LightBlue, ((SolidColorBrush)Styled.Background).Color);
        for (int cycle = 0; cycle < 3; cycle++)
        {
            string key = $"rules.c{cycle}";
            SetAlerts(false);
            p.Equal(key+".numeric.initial", "numeric idle", Numeric.Text);
            // Exhaust all four truth-table combinations, twice per condition order.
            foreach (bool reversed in new[] { false, true })
            foreach (bool a in new[] { false, true })
            foreach (bool b in new[] { false, true })
            {
                if (reversed)
                {
                    Multi.Margin = b ? new Thickness(1,2) : new Thickness(0);
                    Multi.FlowDirection = a ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                    MultiTyped.FontSize = b ? 40 : 18;
                    MultiTyped.TextColor = a ? Colors.Red : Colors.Navy;
                }
                else
                {
                    Multi.FlowDirection = a ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                    Multi.Margin = b ? new Thickness(1,2) : new Thickness(0);
                    MultiTyped.TextColor = a ? Colors.Red : Colors.Navy;
                    MultiTyped.FontSize = b ? 40 : 18;
                }
                p.Equal($"{key}.multi.{reversed}.{a}.{b}", a && b ? "multi armed" : "multi idle", Multi.Text);
                p.Equal($"{key}.typedmulti.{reversed}.{a}.{b}", a && b ? "typed multi armed" : "typed multi idle", MultiTyped.Text);
            }
            SetAlerts(true);
            p.Equal(key+".numeric.active", "numeric armed", Numeric.Text);
            p.Equal(key+".numeric.setter.color", Colors.Red, Numeric.TextColor);
            p.Equal(key+".numeric.setter.margin", new Thickness(9,11), Numeric.Margin);
            p.Equal(key+".color.active", "color armed", Colored.Text);
            p.Equal(key+".typed.numeric.active", "typed armed", Typed.Text);
            p.Equal(key+".typed.color.active", "typed color armed", TypedColor.Text);
            p.Equal(key+".style.active", Colors.Salmon, ((SolidColorBrush)Styled.Background).Color);
            p.Equal(key+".style.active.margin", new Thickness(10,12), Styled.Margin);
            p.Equal(key+".vsm.active", Colors.Red, Vsm.TextColor);
            p.Equal(key+".vsm.padding", new Thickness(12,14), Vsm.Padding);
            p.Equal(key+".custom.active", Colors.Red, Signal.TextColor);
            SetAlerts(false);
            p.Equal(key+".numeric.restored", "numeric idle", Numeric.Text);
            p.Equal(key+".numeric.style.restored", Colors.Navy, Numeric.TextColor);
            p.Equal(key+".numeric.margin.restored", new Thickness(4,6), Numeric.Margin);
            p.Equal(key+".color.restored", "color idle", Colored.Text);
            p.Equal(key+".color.padding.restored", new Thickness(0), Colored.Padding);
            p.Equal(key+".typed.numeric.restored", "typed idle", Typed.Text);
            p.Equal(key+".typed.color.restored", "typed color idle", TypedColor.Text);
            p.Equal(key+".multi.restored", "multi idle", Multi.Text);
            p.Equal(key+".typed.multi.restored", "typed multi idle", MultiTyped.Text);
            p.Equal(key+".style.restored", Colors.LightBlue, ((SolidColorBrush)Styled.Background).Color);
            p.Equal(key+".style.margin.restored", new Thickness(4,6), Styled.Margin);
            p.Equal(key+".vsm.restored", Colors.Navy, Vsm.TextColor);
            p.Equal(key+".vsm.padding.restored", new Thickness(4), Vsm.Padding);
            p.Equal(key+".custom.restored", Colors.Navy, Signal.TextColor);
        }
        // Non-XAML API control: already-typed values must not require string conversion.
        var typed = new Label { Text="off", TextColor=Colors.Navy };
        typed.Triggers.Add(new Trigger(typeof(Label)) {
            Property=Label.TextColorProperty, Value=Colors.Red,
            Setters={ new Setter { Property=Label.TextProperty, Value="on" } }
        });
        typed.TextColor = Colors.Red;
        p.Equal("csharp.typed.trigger.activate", "on", typed.Text);
        typed.TextColor = Colors.Navy;
        p.Equal("csharp.typed.trigger.restore", "off", typed.Text);
        return Task.CompletedTask;
    }
}
