using System;
using System.Linq;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Internals;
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
		public void ThemeBindingSetBeforeAttachFollowsThemeOnAttach()
		{
			var label = new Label();
			label.SetAppThemeColor(Label.TextColorProperty, Colors.Green, Colors.Red);

			app.UserAppTheme = AppTheme.Dark;
			app.LoadPage(new ContentPage { Content = label });

			Assert.Equal(Colors.Red, label.TextColor);

			app.UserAppTheme = AppTheme.Light;

			Assert.Equal(Colors.Green, label.TextColor);
		}

		[Fact]
		public void StyleThemeBindingStopsFollowingThemeWhenStyleIsRemoved()
		{
			var style = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.TextColorProperty, Value = new AppThemeBinding { Light = Colors.Green, Dark = Colors.Red } } }
			};
			var label = new Label { Style = style };
			app.LoadPage(new ContentPage { Content = label });
			Assert.Equal(Colors.Green, label.TextColor);

			label.Style = null;
			app.UserAppTheme = AppTheme.Dark;

			Assert.Null(label.TextColor);

			label.Style = style;

			Assert.Equal(Colors.Red, label.TextColor);

			app.UserAppTheme = AppTheme.Light;

			Assert.Equal(Colors.Green, label.TextColor);
		}

		[Fact]
		public void ThemeBindingWithDynamicResourceValuesFollowsThemeAndResource()
		{
			var page = new ContentPage();
			page.Resources["LightColor"] = Colors.Green;
			page.Resources["DarkColor"] = Colors.Red;
			var label = new Label();
			label.SetBinding(Label.TextColorProperty, new AppThemeBinding { Light = new DynamicResource("LightColor"), Dark = new DynamicResource("DarkColor") });
			page.Content = label;
			app.LoadPage(page);

			Assert.Equal(Colors.Green, label.TextColor);

			app.UserAppTheme = AppTheme.Dark;
			Assert.Equal(Colors.Red, label.TextColor);

			page.Resources["DarkColor"] = Colors.Blue;
			Assert.Equal(Colors.Blue, label.TextColor);

			app.UserAppTheme = AppTheme.Light;
			Assert.Equal(Colors.Green, label.TextColor);
		}

		[Fact]
		public void ConstantStyleThemeSetterFollowsThemeWithoutBinding()
		{
			var style = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.TextColorProperty, Value = new AppThemeBinding { Light = Colors.Green, Dark = Colors.Red } } }
			};
			var label = new Label { Style = style };
			app.LoadPage(new ContentPage { Content = label });

			Assert.False(label.GetIsBound(Label.TextColorProperty));
			Assert.Equal(Colors.Green, label.TextColor);

			app.UserAppTheme = AppTheme.Dark;
			Assert.Equal(Colors.Red, label.TextColor);

			label.TextColor = Colors.Blue;
			app.UserAppTheme = AppTheme.Light;
			Assert.Equal(Colors.Blue, label.TextColor);

			label.ClearValue(Label.TextColorProperty);
			Assert.Equal(Colors.Green, label.TextColor);
		}

		[Fact]
		public void RemoveBindingStopsConstantStyleThemeSetter()
		{
			var label = new Label
			{
				Style = new Style(typeof(Label))
				{
					Setters = { new Setter { Property = Label.TextColorProperty, Value = new AppThemeBinding { Light = Colors.Green, Dark = Colors.Red } } }
				}
			};
			app.LoadPage(new ContentPage { Content = label });
			Assert.Equal(Colors.Green, label.TextColor);

			label.RemoveBinding(Label.TextColorProperty);
			app.UserAppTheme = AppTheme.Dark;

			Assert.Equal(Colors.Green, label.TextColor);
		}

		[Fact]
		public void ThemedSetterDoesNotWriteToOverriddenTwoWayBinding()
		{
			var model = new ThemeTextModel { Text = "original" };
			var baseStyle = new Style(typeof(Entry))
			{
				Setters = { new Setter { Property = Entry.TextProperty, Value = new Binding(nameof(ThemeTextModel.Text), BindingMode.TwoWay) } }
			};
			var style = new Style(typeof(Entry))
			{
				BasedOn = baseStyle,
				Setters = { new Setter { Property = Entry.TextProperty, Value = new AppThemeBinding { Light = "light", Dark = "dark" } } }
			};
			var entry = new Entry { BindingContext = model, Style = style };
			app.LoadPage(new ContentPage { Content = entry });
			Assert.Equal("light", entry.Text);
			Assert.Equal("original", model.Text);

			app.UserAppTheme = AppTheme.Dark;

			Assert.Equal("dark", entry.Text);
			Assert.Equal("original", model.Text);
		}

		[Fact]
		public void BindingSetAfterThemedSetterTakesPrecedenceUntilRemoved()
		{
			var entry = new Entry
			{
				BindingContext = new ThemeTextModel { Text = "original" },
				Style = new Style(typeof(Entry))
				{
					Setters = { new Setter { Property = Entry.TextProperty, Value = new AppThemeBinding { Light = "light", Dark = "dark" } } }
				}
			};
			app.LoadPage(new ContentPage { Content = entry });
			entry.SetBinding(Entry.TextProperty, new Binding(nameof(ThemeTextModel.Text), BindingMode.TwoWay));

			app.UserAppTheme = AppTheme.Dark;
			Assert.Equal("original", entry.Text);
			Assert.Equal("original", ((ThemeTextModel)entry.BindingContext).Text);

			entry.RemoveBinding(Entry.TextProperty);
			Assert.Equal("dark", entry.Text);
		}

		sealed class ThemeTextModel
		{
			public string Text { get; set; }
		}

		[Fact]
		public void ThemedBindingContextOverridesInheritedContext()
		{
			var lightModel = new object();
			var darkModel = new object();
			var label = new Label
			{
				Style = new Style(typeof(Label))
				{
					Setters = { new Setter { Property = BindableObject.BindingContextProperty, Value = new AppThemeBinding { Light = lightModel, Dark = darkModel } } }
				}
			};
			app.LoadPage(new ContentPage { BindingContext = new object(), Content = label });
			Assert.Same(lightModel, label.BindingContext);

			app.UserAppTheme = AppTheme.Dark;
			Assert.Same(darkModel, label.BindingContext);
		}

		[Fact]
		public void ExplicitStyleThemeSetterRevealsImplicitStyleThemeSetterWhenRemoved()
		{
			var page = new ContentPage();
			page.Resources.Add(new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.TextColorProperty, Value = new AppThemeBinding { Light = Colors.Green, Dark = Colors.Red } } }
			});
			var explicitStyle = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.TextColorProperty, Value = new AppThemeBinding { Light = Colors.Yellow, Dark = Colors.Blue } } }
			};
			var label = new Label { Style = explicitStyle };
			page.Content = label;
			app.LoadPage(page);
			Assert.Equal(Colors.Yellow, label.TextColor);

			app.UserAppTheme = AppTheme.Dark;
			Assert.Equal(Colors.Blue, label.TextColor);

			label.Style = null;
			Assert.Equal(Colors.Red, label.TextColor);

			app.UserAppTheme = AppTheme.Light;
			Assert.Equal(Colors.Green, label.TextColor);
		}

		[Fact]
		public void ThemeSetterAddedWhileDetachedRefreshesOnReattach()
		{
			var label = new Label();
			var textColorSetter = new Setter { Property = Label.TextColorProperty, Value = new AppThemeBinding { Light = Colors.Green, Dark = Colors.Red } };
			textColorSetter.Apply(label, SetterSpecificity.DefaultValue);
			var page = new ContentPage { Content = label };
			app.LoadPage(page);
			app.UserAppTheme = AppTheme.Dark;
			app.UserAppTheme = AppTheme.Light;
			Assert.Equal(Colors.Green, label.TextColor);

			page.Content = null;
			app.UserAppTheme = AppTheme.Dark;
			label.Style = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = new AppThemeBinding { Light = Colors.Yellow, Dark = Colors.Blue } } }
			};
			Assert.Equal(Colors.Blue, label.BackgroundColor);

			app.UserAppTheme = AppTheme.Light;
			page.Content = label;
			Assert.Equal(Colors.Yellow, label.BackgroundColor);
		}

		[Fact]
		public void StyleThemeSetterWithDynamicResourceValuesFollowsThemeAndResource()
		{
			var page = new ContentPage();
			page.Resources["LightColor"] = Colors.Green;
			page.Resources["DarkColor"] = Colors.Red;
			var style = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.TextColorProperty, Value = new AppThemeBinding { Light = new DynamicResource("LightColor"), Dark = new DynamicResource("DarkColor") } } }
			};
			var label = new Label { Style = style };
			page.Content = label;
			app.LoadPage(page);
			Assert.True(label.GetIsBound(Label.TextColorProperty));
			Assert.Equal(Colors.Green, label.TextColor);

			app.UserAppTheme = AppTheme.Dark;
			Assert.Equal(Colors.Red, label.TextColor);

			page.Resources["DarkColor"] = Colors.Blue;
			Assert.Equal(Colors.Blue, label.TextColor);
		}

		[Theory]
		[InlineData("Light")]
		[InlineData("Dark")]
		[InlineData("Default")]
		public void StyleThemeSetterWithOneDynamicResourceValueKeepsBinding(string dynamicBranch)
		{
			var page = new ContentPage();
			page.Resources["Themed"] = Colors.Blue;
			var resource = new DynamicResource("Themed");
			var values = new AppThemeBinding
			{
				Light = dynamicBranch == "Light" ? resource : Colors.Green,
				Dark = dynamicBranch == "Dark" ? resource : Colors.Red,
			};
			if (dynamicBranch == "Default")
				values.Default = resource;
			var label = new Label { Style = new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextColorProperty, Value = values } } } };
			page.Content = label;
			app.LoadPage(page);

			Assert.True(label.GetIsBound(Label.TextColorProperty));
		}

		[Fact]
		public void EditingSharedStyleThemeValuesOnlyAffectsLaterTargets()
		{
			var values = new AppThemeBinding { Light = Colors.Green, Dark = Colors.Red };
			var style = new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextColorProperty, Value = values } } };
			var first = new Label { Style = style };
			var layout = new VerticalStackLayout { first };
			app.LoadPage(new ContentPage { Content = layout });

			values.Dark = Colors.Blue;
			var second = new Label { Style = style };
			layout.Add(second);
			app.UserAppTheme = AppTheme.Dark;

			Assert.Equal(Colors.Red, first.TextColor);
			Assert.Equal(Colors.Blue, second.TextColor);
		}

		[Fact]
		public void UnapplyBindingsSuspendsConstantStyleThemeSetters()
		{
			var style = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.TextColorProperty, Value = new AppThemeBinding { Light = Colors.Green, Dark = Colors.Red } } }
			};
			var label = new SuspendableLabel { Style = style };
			app.LoadPage(new ContentPage { Content = label });

			label.Suspend();
			app.UserAppTheme = AppTheme.Dark;
			Assert.Equal(Colors.Green, label.TextColor);

			label.Resume();
			Assert.Equal(Colors.Red, label.TextColor);

			app.UserAppTheme = AppTheme.Light;
			Assert.Equal(Colors.Green, label.TextColor);
		}

		[Fact]
		public void ReadOnlyPropertyStyleThemeSetterKeepsBinding()
		{
			var style = new Style(typeof(AppThemeResourceView))
			{
				Setters = { new Setter { Property = AppThemeResourceView.ReadOnlyThemeProperty, Value = new AppThemeBinding { Light = AppTheme.Light, Dark = AppTheme.Dark } } }
			};
			var view = new AppThemeResourceView { Style = style };

			Assert.True(view.GetIsBound(AppThemeResourceView.ReadOnlyThemeProperty));
		}

		class SuspendableLabel : Label
		{
			public void Suspend() => UnapplyBindings();
			public void Resume() => ApplyBindings();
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
		public void SpanClassStylesRespondIndependentlyToThemeChanges()
		{
			var accent = new Span { StyleClass = new[] { "accent" } };
			var warning = new Span { StyleClass = new[] { "warning" } };
			var label = new Label { FormattedText = new FormattedString { Spans = { accent, warning } } };
			var page = new ContentPage
			{
				Resources = new ResourceDictionary
				{
					new Style(typeof(Span))
					{
						Class = "accent",
						Setters =
						{
							new Setter
							{
								Property = Span.TextColorProperty,
								Value = new AppThemeBinding { Light = Colors.Blue, Dark = Colors.LightBlue }
							}
						}
					},
					new Style(typeof(Span))
					{
						Class = "warning",
						Setters =
						{
							new Setter
							{
								Property = Span.TextColorProperty,
								Value = new AppThemeBinding { Light = Colors.Red, Dark = Colors.Pink }
							}
						}
					}
				},
				Content = label
			};
			app.LoadPage(page);

			Assert.Equal(Colors.Blue, accent.TextColor);
			Assert.Equal(Colors.Red, warning.TextColor);
			SetAppTheme(AppTheme.Dark);
			Assert.Equal(Colors.LightBlue, accent.TextColor);
			Assert.Equal(Colors.Pink, warning.TextColor);
			SetAppTheme(AppTheme.Light);
			Assert.Equal(Colors.Blue, accent.TextColor);
			Assert.Equal(Colors.Red, warning.TextColor);

			accent.StyleClass = new[] { "warning" };
			Assert.Equal(Colors.Red, accent.TextColor);
			SetAppTheme(AppTheme.Dark);
			Assert.Equal(Colors.Pink, accent.TextColor);

			accent.StyleClass = null;
			Assert.Null(accent.TextColor);
			SetAppTheme(AppTheme.Light);
			Assert.Null(accent.TextColor);
			Assert.Equal(Colors.Red, warning.TextColor);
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

			static readonly BindablePropertyKey ReadOnlyThemePropertyKey = BindableProperty.CreateReadOnly("ReadOnlyTheme", typeof(AppTheme), typeof(AppThemeResourceView), AppTheme.Unspecified);
			public static readonly BindableProperty ReadOnlyThemeProperty = ReadOnlyThemePropertyKey.BindableProperty;

			public AppTheme Theme => (AppTheme)GetValue(ThemeProperty);
		}
	}
}