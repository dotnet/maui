namespace MauiApp1;

public partial class ThemesPanel : ContentView
{
    public ThemesPanel() => InitializeComponent();
    void ToggleTheme(object? s, EventArgs e) =>
        SetTheme(Application.Current!.RequestedTheme != AppTheme.Dark);
    void SetTheme(bool dark)
    {
        Application.Current!.UserAppTheme = dark ? AppTheme.Dark : AppTheme.Light;
        ThemeState.Text = dark ? "Theme: DARK" : "Theme: LIGHT";
        Probe.Event("theme", dark ? "dark" : "light");
    }
    public async Task Verify(Probe p)
    {
        bool tablet = DeviceInfo.Idiom == DeviceIdiom.Tablet;
        p.Equal("platform.literal.text", "Android flight deck", Platform.Text);
        p.Equal("platform.literal.thickness", new Thickness(4,6), Platform.Margin);
        p.Near("platform.extended.font", Device.GetNamedSize(NamedSize.Large, typeof(Label)), Platform.FontSize);
        p.Equal("platform.resource.text", "Android flight deck", PlatformResource.Text);
        p.Equal("platform.resource.object", new Thickness(8,12), PlatformResource.Margin);
        p.Equal("platform.generic.object", new Thickness(3,7), PlatformObject.Margin);
        p.Equal("idiom.selected", tablet ? "Tablet" : "Phone", Idiom.Text);
        p.Near("idiom.extended.font", Device.GetNamedSize(tablet ? NamedSize.Large : NamedSize.Small, typeof(Label)), Idiom.FontSize);
        p.Equal("idiom.literal.padding", tablet ? new Thickness(6,8) : new Thickness(2,4), Idiom.Padding);
        p.Equal("idiom.generic.object", tablet ? new Thickness(7,9) : new Thickness(3,5), IdiomObject.Margin);
        p.Equal("idiom.resource.text", "Android flight deck", IdiomResource.Text);
        p.Equal("idiom.resource.thickness", new Thickness(8,12), IdiomResource.Margin);
        p.Near("idiom.resource.typed.font", 23, IdiomResource.FontSize);
        double buttonSize = Device.GetNamedSize(tablet ? NamedSize.Large : NamedSize.Small, typeof(Button));
        p.Near("idiom.button.extended.font", buttonSize, IdiomFontButton.FontSize);
        p.Near("idiom.style.button.extended.font", buttonSize, IdiomStyledButton.FontSize);
        p.Near("custom.platform", 11, CustomPlatform.Signal);
        p.Near("custom.idiom", tablet ? 17 : 13, CustomIdiom.Signal);
        p.Near("style.platform.font", 22, StyledTheme.FontSize);
        p.Equal("style.idiom.padding", tablet ? new Thickness(7,9) : new Thickness(3,5), StyledTheme.Padding);
        VisualStateManager.GoToState(VsmTheme, "Themed");
        for (int cycle = 0; cycle < 3; cycle++)
        foreach (bool dark in new[] { false, true })
        {
            SetTheme(dark); await Task.Delay(180);
            string key = $"theme.c{cycle}.{(dark ? "dark" : "light")}";
            Color ink = dark ? Colors.Gold : Colors.Navy;
            p.Equal(key+".requested", dark ? AppTheme.Dark : AppTheme.Light, Application.Current!.RequestedTheme);
            p.Equal(key+".literal.color", ink, Literal.TextColor);
            p.Equal(key+".literal.brush", dark ? Color.FromArgb("#263445") : Colors.AliceBlue, ((SolidColorBrush)Literal.Background).Color);
            p.Equal(key+".literal.margin", dark ? new Thickness(6,8) : new Thickness(2,4), Literal.Margin);
            p.Equal(key+".resource", ink, Resource.TextColor);
            p.Equal(key+".property-element", ink, ObjectTheme.TextColor);
            p.Equal(key+".xstatic", ink, StaticObject.TextColor);
            p.Near(key+".extended.font", Device.GetNamedSize(dark ? NamedSize.Large : NamedSize.Small, typeof(Label)), ExtendedFont.FontSize);
            p.Equal(key+".style", dark ? Colors.Coral : Colors.Teal, StyledTheme.TextColor);
            p.Near(key+".custom.converter", dark ? 9 : 7, CustomTheme.Signal);
            p.Equal(key+".image", "dotnet_bot.png", ((FileImageSource)ThemeImage.Source).File);
            p.Equal(key+".vsm.binding", ink, VsmTheme.TextColor);
            VisualStateManager.GoToState(VsmTheme, "Rest");
            p.Equal(key+".vsm.restore", Colors.SteelBlue, VsmTheme.TextColor);
            VisualStateManager.GoToState(VsmTheme, "Themed");
            p.Equal(key+".vsm.reactivate", ink, VsmTheme.TextColor);
        }
        SetTheme(false);
    }
}
