using System;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class AppThemeTests : BaseTestFixture
	{
		MockAppInfo mockAppInfo;
		Application app;

		public AppThemeTests()
		{
			AppInfo.SetCurrent(mockAppInfo = new MockAppInfo() { RequestedTheme = AppTheme.Light });
			Application.Current = app = new Application();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				Application.Current = null;
			}

			base.Dispose(disposing);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SearchBarThemeColorsRefreshOncePerChange(bool customColors)
		{
			var searchBar = new SearchBar();
			if (customColors)
			{
				searchBar.TextColor = Colors.Red;
				searchBar.PlaceholderColor = Colors.Green;
				searchBar.CancelButtonColor = Colors.Blue;
			}

			var updates = new System.Collections.Generic.List<string>();
			searchBar.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(SearchBar.TextColor) ||
					args.PropertyName == nameof(SearchBar.PlaceholderColor) ||
					args.PropertyName == nameof(SearchBar.CancelButtonColor))
					updates.Add(args.PropertyName);
			};

			searchBar.Handler = new FontElementHandlerStub();
			updates.Clear();
			SetAppTheme(AppTheme.Dark);
			Assert.Equal(new[] { nameof(SearchBar.CancelButtonColor), nameof(SearchBar.PlaceholderColor), nameof(SearchBar.TextColor) }, updates.OrderBy(name => name, StringComparer.Ordinal));

			searchBar.Handler = null;
			updates.Clear();
			SetAppTheme(AppTheme.Light);
			Assert.Empty(updates);

			searchBar.Handler = new FontElementHandlerStub();
			updates.Clear();
			SetAppTheme(AppTheme.Dark);
			Assert.Equal(new[] { nameof(SearchBar.CancelButtonColor), nameof(SearchBar.PlaceholderColor), nameof(SearchBar.TextColor) }, updates.OrderBy(name => name, StringComparer.Ordinal));
			searchBar.Handler = null;
		}

		[Fact]
		public void ThemeChangeUsingSetAppThemeColor()
		{
			var label = new Label
			{
				Text = "Green on Light, Red on Dark"
			};
			app.LoadPage(new ContentPage { Content = label });

			label.SetAppThemeColor(Label.TextColorProperty, Colors.Green, Colors.Red);
			Assert.Equal(Colors.Green, label.TextColor);

			SetAppTheme(AppTheme.Dark);

			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void ThemeChangeUsingSetAppTheme()
		{

			var label = new Label
			{
				Text = "Green on Light, Red on Dark"
			};

			app.LoadPage(new ContentPage { Content = label });

			label.SetAppTheme(Label.TextColorProperty, Colors.Green, Colors.Red);
			Assert.Equal(Colors.Green, label.TextColor);

			SetAppTheme(AppTheme.Dark);

			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void ThemeChangeUsingSetBinding()
		{
			var label = new Label
			{
				Text = "Green on Light, Red on Dark"
			};
			app.LoadPage(new ContentPage { Content = label });

			label.SetBinding(Label.TextColorProperty, new AppThemeBinding { Light = Colors.Green, Dark = Colors.Red });
			Assert.Equal(Colors.Green, label.TextColor);

			SetAppTheme(AppTheme.Dark);

			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void ParentSetResolvesAppThemeDynamicResourceWithoutListener()
		{
			var view = new AppThemeResourceView();
			view.SetDynamicResource(AppThemeResourceView.ThemeProperty, AppThemeBinding.AppThemeResource);

			view.Parent = app;

			Assert.Equal(AppTheme.Light, view.Theme);
		}

		[Fact]
		public void ThemeChangeUsingUserAppTheme()
		{
			var label = new Label
			{
				Text = "Green on Light, Red on Dark"
			};
			app.LoadPage(new ContentPage { Content = label });

			label.SetAppThemeColor(Label.TextColorProperty, Colors.Green, Colors.Red);
			Assert.Equal(Colors.Green, label.TextColor);

			app.UserAppTheme = AppTheme.Dark;

			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void ShellIconThemeChangeNotifiesContentAndImplicitSection()
		{
			var icon = CreateThemedIcon();
			var content = new ShellContent { Content = new ContentPage(), Icon = icon };
			ShellSection section = content;
			var shell = new Shell { Items = { new TabBar { Items = { section } } } };
			app.LoadPage(shell);

			var contentUpdates = 0;
			var sectionUpdates = 0;
			content.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(BaseShellItem.Icon)) contentUpdates++; };
			section.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(BaseShellItem.Icon)) sectionUpdates++; };

			app.UserAppTheme = AppTheme.Dark;

			Assert.Equal(Colors.White, icon.Color);
			Assert.Same(icon, section.Icon);
			Assert.Null(icon.Parent);
			Assert.Equal(1, contentUpdates);
			Assert.Equal(1, sectionUpdates);
		}

		[Fact]
		public void SharedShellIconKeepsFollowingThemeUntilLastOwnerIsCleared()
		{
			var icon = CreateThemedIcon();
			var firstTab = new Tab { Icon = icon, Items = { new ShellContent { Content = new ContentPage() } } };
			var secondTab = new Tab { Icon = icon, Items = { new ShellContent { Content = new ContentPage() } } };
			var shell = new Shell { Items = { new TabBar { Items = { firstTab, secondTab } } } };
			app.LoadPage(shell);

			firstTab.ClearValue(BaseShellItem.IconProperty);
			var clearedTabUpdates = 0;
			firstTab.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(BaseShellItem.Icon))
					clearedTabUpdates++;
			};

			app.UserAppTheme = AppTheme.Dark;
			Assert.Equal(Colors.White, icon.Color);
			Assert.Equal(0, clearedTabUpdates);

			secondTab.ClearValue(BaseShellItem.IconProperty);
			app.UserAppTheme = AppTheme.Light;
			Assert.Equal(Colors.White, icon.Color);

			firstTab.Icon = icon;
			Assert.Equal(Colors.Black, icon.Color);
		}

		[Fact]
		public void SharedPageAndSliderImageKeepsFollowingThemeUntilLastOwnerIsCleared()
		{
			var icon = CreateThemedIcon();
			var slider = new Slider { ThumbImageSource = icon };
			var page = new ContentPage { Content = slider, IconImageSource = icon, BackgroundImageSource = icon };
			app.LoadPage(page);

			var iconUpdates = 0;
			var backgroundUpdates = 0;
			var thumbUpdates = 0;
			page.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Page.IconImageSource))
					iconUpdates++;
				else if (args.PropertyName == nameof(Page.BackgroundImageSource))
					backgroundUpdates++;
			};
			slider.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Slider.ThumbImageSource))
					thumbUpdates++;
			};

			SetAppTheme(AppTheme.Dark);
			Assert.Equal(Colors.White, icon.Color);
			Assert.Equal(1, iconUpdates);
			Assert.Equal(1, backgroundUpdates);
			Assert.Equal(1, thumbUpdates);

			page.ClearValue(Page.IconImageSourceProperty);
			slider.ClearValue(Slider.ThumbImageSourceProperty);
			iconUpdates = backgroundUpdates = thumbUpdates = 0;
			SetAppTheme(AppTheme.Light);
			Assert.Equal(Colors.Black, icon.Color);
			Assert.Equal(0, iconUpdates);
			Assert.Equal(1, backgroundUpdates);
			Assert.Equal(0, thumbUpdates);

			page.ClearValue(Page.BackgroundImageSourceProperty);
			SetAppTheme(AppTheme.Dark);
			Assert.Equal(Colors.Black, icon.Color);

			slider.ThumbImageSource = icon;
			Assert.Equal(Colors.White, icon.Color);
		}

		[Fact]
		public void ShadowTracksThemeAndDetachesWhenReplacedByEqualColorBrush()
		{
			var brush = new SolidColorBrush();
			brush.SetAppThemeColor(SolidColorBrush.ColorProperty, Colors.Black, Colors.White);
			var shadow = new Shadow { Brush = brush };
			var view = new Border { Shadow = shadow };
			app.LoadPage(new ContentPage { Content = view });

			var updates = 0;
			view.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(VisualElement.Shadow))
					updates++;
			};

			SetAppTheme(AppTheme.Dark);
			Assert.Equal(Colors.White, brush.Color);
			Assert.Equal(1, updates);

			shadow.Brush = Brush.White;
			updates = 0;
			SetAppTheme(AppTheme.Light);
			Assert.Equal(Colors.White, brush.Color);
			brush.Color = Colors.Red;
			Assert.Equal(0, updates);
		}

		static FontImageSource CreateThemedIcon()
		{
			var icon = new FontImageSource { Glyph = "A" };
			icon.SetAppThemeColor(FontImageSource.ColorProperty, Colors.Black, Colors.White);
			return icon;
		}

		[Fact]
		public void SharedShadowBrushDoesNotAccumulateStrongSubscriptions()
		{
			var brush = new SolidColorBrush(Colors.Black);
			var propertyChanged = typeof(BindableObject).GetField(nameof(BindableObject.PropertyChanged), BindingFlags.Instance | BindingFlags.NonPublic);
			var liveShadow = new Shadow { Brush = brush };
			var originalCount = SubscriberCount();
			var updates = 0;
			liveShadow.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Shadow.Brush))
					updates++;
			};

			WeakReference collectedShadow = null;
			for (var batch = 0; batch < 4; batch++)
			{
				for (var i = 0; i < 32; i++)
					collectedShadow = AttachCollectableShadow(brush);

				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
				Assert.False(collectedShadow.IsAlive);
			}

			Assert.Equal(originalCount, SubscriberCount());
			brush.Color = Colors.White;
			Assert.Equal(1, updates);
			GC.KeepAlive(liveShadow);

			int SubscriberCount() => (propertyChanged.GetValue(brush) as PropertyChangedEventHandler)?.GetInvocationList().Length ?? 0;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference AttachCollectableShadow(SolidColorBrush brush)
			=> new(new Shadow { Brush = brush });

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClearingShadowBrushContentsRemapsToNoPaint(bool gradient)
		{
			Brush brush = gradient
				? new LinearGradientBrush { GradientStops = { new GradientStop(Colors.Black, 0), new GradientStop(Colors.White, 1) } }
				: new SolidColorBrush(Colors.Black);
			var shadow = new Shadow { Brush = brush };
			var view = new Border { Shadow = shadow };
			Assert.NotNull(((IShadow)shadow).Paint);

			var remapped = false;
			view.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(VisualElement.Shadow))
				{
					Assert.Null(((IShadow)shadow).Paint);
					remapped = true;
				}
			};

			if (brush is GradientBrush gradientBrush)
				gradientBrush.GradientStops = null;
			else
				brush.ClearValue(SolidColorBrush.ColorProperty);

			Assert.True(remapped);
		}

		[Fact]
		public void InitialThemeIsCorrect()
		{
			var changed = 0;
			var newTheme = AppTheme.Unspecified;

			app.RequestedThemeChanged += (_, e) =>
			{
				changed++;
				newTheme = e.RequestedTheme;
			};

			Assert.Equal(AppTheme.Light, app.RequestedTheme);
			Assert.Equal(AppTheme.Light, app.PlatformAppTheme);
			Assert.Equal(AppTheme.Unspecified, app.UserAppTheme);

			Assert.Equal(0, changed);
			Assert.Equal(AppTheme.Unspecified, newTheme);
		}

		[Fact]
		public void SettingSameUserThemeDoesNotFireEvent()
		{
			var changed = 0;
			var newTheme = AppTheme.Unspecified;

			app.RequestedThemeChanged += (_, e) =>
			{
				changed++;
				newTheme = e.RequestedTheme;
			};

			app.UserAppTheme = AppTheme.Light;

			Assert.Equal(AppTheme.Light, app.RequestedTheme);
			Assert.Equal(AppTheme.Light, app.PlatformAppTheme);
			Assert.Equal(AppTheme.Light, app.UserAppTheme);

			Assert.Equal(0, changed);
			Assert.Equal(AppTheme.Unspecified, newTheme);
		}

		[Fact]
		public void SettingDifferentUserThemeDoesNotFireEvent()
		{
			var changed = 0;
			var newTheme = AppTheme.Unspecified;

			app.RequestedThemeChanged += (_, e) =>
			{
				changed++;
				newTheme = e.RequestedTheme;
			};

			app.UserAppTheme = AppTheme.Dark;

			Assert.Equal(AppTheme.Dark, app.RequestedTheme);
			Assert.Equal(AppTheme.Light, app.PlatformAppTheme);
			Assert.Equal(AppTheme.Dark, app.UserAppTheme);

			Assert.Equal(1, changed);
			Assert.Equal(AppTheme.Dark, newTheme);
		}

		[Fact]
		public void UnsettingUserThemeReverts()
		{
			var changed = 0;
			var newTheme = AppTheme.Unspecified;

			app.RequestedThemeChanged += (_, e) =>
			{
				changed++;
				newTheme = e.RequestedTheme;
			};

			app.UserAppTheme = AppTheme.Dark;
			app.UserAppTheme = AppTheme.Unspecified;

			Assert.Equal(AppTheme.Light, app.RequestedTheme);
			Assert.Equal(AppTheme.Light, app.PlatformAppTheme);
			Assert.Equal(AppTheme.Unspecified, app.UserAppTheme);

			Assert.Equal(2, changed);
			Assert.Equal(AppTheme.Light, newTheme);
		}

		[Fact]
		// https://github.com/dotnet/maui/issues/9736
		public void StyleSetsShellFlyoutBackgroundColor()
		{
			app.Resources.Add(new Style(typeof(Shell))
			{
				Setters = { new Setter { Property = Shell.FlyoutBackgroundColorProperty, Value = Colors.Red } }
			});

			var shell = new Shell();
			app.LoadPage(shell);

			Assert.Equal(Colors.Red, shell.FlyoutBackgroundColor);

			SetAppTheme(AppTheme.Dark);

			Assert.Equal(Colors.Red, shell.FlyoutBackgroundColor);
		}

		[Fact]
		public void ShellFlyoutBackgroundColorFollowsTheThemeWithoutAStyle()
		{
			var shell = new Shell();
			app.LoadPage(shell);

			Assert.Equal(Colors.White, shell.FlyoutBackgroundColor);

			SetAppTheme(AppTheme.Dark);

			Assert.Equal(Colors.Black, shell.FlyoutBackgroundColor);
		}

		void SetAppTheme(AppTheme theme)
		{
			mockAppInfo.RequestedTheme = theme;
			((IApplication)app).ThemeChanged();
		}

		[Fact]
		//https://github.com/dotnet/maui/issues/3188
		public void ThemeBindingRemovedOnOneTimeBindablePropertyWhenPropertySet()
		{
			var shell = new Shell();
			shell.SetAppThemeColor(Shell.FlyoutBackgroundProperty, Colors.White, Colors.Black);
			shell.FlyoutBackgroundColor = Colors.Pink;
			SetAppTheme(AppTheme.Dark);
			Assert.Equal(Colors.Pink, shell.FlyoutBackgroundColor);
		}

		void validateRadioButtonColors(RadioButton button, SolidColorBrush desiredBrush)
		{
			var border = (Border)(button as IVisualTreeElement).GetVisualChildren()[0];
			var grid = (Grid)border.Content;
			var outerEllipse = (Ellipse)grid[0];
			var innerEllipse = (Ellipse)grid[1];

			Assert.Equal(desiredBrush, outerEllipse.Stroke);
			Assert.Equal(desiredBrush, innerEllipse.Fill);
		}

		[Fact]
		public void CorrectDefaultRadioButtonThemeColorsInLightAndDarkModes()
		{
			validateRadioButtonColors(
				new RadioButton() { ControlTemplate = RadioButton.DefaultTemplate },
				Brush.Black);
			SetAppTheme(AppTheme.Dark);
			validateRadioButtonColors(
				new RadioButton() { ControlTemplate = RadioButton.DefaultTemplate },
				Brush.White);
		}

		[Fact]
		public void NullApplicationCurrentFallsBackToEssentials()
		{
			var label = new Label
			{
				Text = "Green on Light, Red on Dark"
			};
			app.LoadPage(new ContentPage { Content = label });

			label.SetAppThemeColor(Label.TextColorProperty, Colors.Green, Colors.Red);

			Application.Current = null;

			Assert.Equal(Colors.Green, label.TextColor);

			SetAppTheme(AppTheme.Dark);

			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		//https://github.com/dotnet/maui/issues/17478
		public void BindingConversion()
		{
			var border = new Border();
			border.SetAppTheme(Border.StrokeProperty, Colors.Red, Colors.Black);
		}

		class AppThemeResourceView : View
		{
			public static readonly BindableProperty ThemeProperty = BindableProperty.Create(nameof(Theme), typeof(AppTheme), typeof(AppThemeResourceView), AppTheme.Unspecified);

			public AppTheme Theme => (AppTheme)GetValue(ThemeProperty);
		}
	}
}