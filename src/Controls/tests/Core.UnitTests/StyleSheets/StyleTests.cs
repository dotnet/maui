using System;
using System.Globalization;
using System.IO;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.StyleSheets.UnitTests
{
	using StackLayout = Microsoft.Maui.Controls.Compatibility.StackLayout;

	// All CSS-related tests share this collection to prevent parallel execution,
	// since CssDisabledTests modifies global AppContext state
	[Collection("StyleSheet")]
	public class StyleTests : BaseTestFixture
	{
		public StyleTests()
		{
			ApplicationExtensions.CreateAndSetMockApplication();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				Application.ClearCurrent();
			}

			base.Dispose(disposing);
		}

		[Fact]
		public void PropertiesAreApplied()
		{
			var styleString = @"background-color: #ff0000;";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.NotNull(style);

			var ve = new VisualElement();
			Assert.Null(ve.BackgroundColor);
			style.Apply(ve);
			Assert.Equal(ve.BackgroundColor, Colors.Red);
		}

		[Fact]
		public void PropertiesSetByStyleDoesNotOverrideManualOne()
		{
			var styleString = @"background-color: #ff0000;";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.NotNull(style);

			var ve = new VisualElement() { BackgroundColor = Colors.Pink };
			Assert.Equal(ve.BackgroundColor, Colors.Pink);

			style.Apply(ve);
			Assert.Equal(ve.BackgroundColor, Colors.Pink);
		}

		[Fact]
		public void StylesAreCascading()
		{
			//color should cascade, background-color should not
			var styleString = @"background-color: #ff0000; color: #00ff00;";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.NotNull(style);

			var label = new Label();
			var layout = new StackLayout
			{
				Children = {
					label,
				}
			};

			Assert.Null(layout.BackgroundColor);
			Assert.Null(label.BackgroundColor);
			Assert.Null(label.TextColor);

			style.Apply(layout);
			Assert.Equal(layout.BackgroundColor, Colors.Red);
			Assert.Null(label.BackgroundColor);
			Assert.Equal(label.TextColor, Colors.Lime);
		}

		[Fact]
		public void PropertiesAreOnlySetOnMatchingElements()
		{
			var styleString = @"background-color: #ff0000; color: #00ff00;";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.NotNull(style);

			var layout = new StackLayout();
			Assert.Null(layout.GetValue(TextElement.TextColorProperty));
		}

		[Fact]
		public void StyleSheetsOnAppAreApplied()
		{
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString("label{ color: red;}"));
			var page = new ContentPage
			{
				Content = new Label()
			};
			app.LoadPage(page);
			Assert.Equal((page.Content as Label).TextColor, Colors.Red);
		}

		[Theory]
		[InlineData("background-color", "rgb(255,0,0) !important")]
		[InlineData("background-color", "rgba(255,0,0,1)! IMPORTANT ")]
		[InlineData("background", "rgb(255,0,0) !important")]
		public void StyleSheetAppliesFunctionalColorWithPriorityMarker(string property, string value)
		{
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString($"label {{ {property}: {value}; }}"));
			var label = new Label();
			app.LoadPage(new ContentPage { Content = label });

			var color = property == "background" ? Assert.IsType<SolidColorBrush>(label.Background).Color : label.BackgroundColor;
			Assert.Equal(Colors.Red, color);
		}

		[Theory]
		[InlineData("rgb(255,0,0) !importantjunk")]
		[InlineData("rgb(255,0,0) junk !important")]
		public void StyleSheetRejectsMalformedFunctionalColorSuffix(string value)
		{
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString($"label {{ background-color: {value}; }}"));

			Assert.Throws<XamlParseException>(() => app.LoadPage(new ContentPage { Content = new Label() }));
		}

		[Fact]
		public void StyleSheetsOnAppAreAppliedBeforePageStyleSheet()
		{
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString("label{ color: white; background-color: blue; }"));
			var page = new ContentPage
			{
				Content = new Label()
			};
			page.Resources.Add(StyleSheet.FromString("label{ color: red; }"));
			app.LoadPage(page);
			Assert.Equal((page.Content as Label).TextColor, Colors.Red);
			Assert.Equal((page.Content as Label).BackgroundColor, Colors.Blue);
		}

		[Fact]
		public void StyleSheetsOnChildAreReAppliedWhenParentStyleSheetAdded()
		{
			var app = new MockApplication();
			var page = new ContentPage
			{
				Content = new Label()
			};
			page.Resources.Add(StyleSheet.FromString("label{ color: red; }"));
			app.LoadPage(page);
			Assert.Equal((page.Content as Label).TextColor, Colors.Red);

			app.Resources.Add(StyleSheet.FromString("label{ color: white; background-color: blue; }"));
			Assert.Equal((page.Content as Label).BackgroundColor, Colors.Blue);
			Assert.Equal((page.Content as Label).TextColor, Colors.Red);
		}

		[Fact]
		public void StyleSheetsOnSubviewAreAppliedBeforePageStyleSheet()
		{
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString("label{ color: white; }"));
			var label = new Label();
			label.Resources.Add(StyleSheet.FromString("label{color: yellow;}"));

			var page = new ContentPage
			{
				Content = label
			};
			page.Resources.Add(StyleSheet.FromString("label{ color: red; }"));
			app.LoadPage(page);
			Assert.Equal((page.Content as Label).TextColor, Colors.Yellow);
		}

		[Fact]
		public void CSSStyleAppliedAfterReEnablingInitiallyDisabledButton_Issue12550()
		{
			// https://github.com/dotnet/maui/issues/12550
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString("button{ background-color: green; }"));

			var button = new Button { IsEnabled = false };
			var page = new ContentPage { Content = button };
			app.LoadPage(page);

			button.IsEnabled = true;

			Assert.Equal(Colors.Green, button.BackgroundColor);
		}

		[Theory]
		[InlineData("en-US")]
		[InlineData("de-DE")]
		[InlineData("fr-FR")]
		public void TransformValuesUseInvariantCulture(string culture)
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

			var styleString = @"transform: translate(10.5,20.25) scale(1.5,1.5) rotate(45.5);";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.NotNull(style);

			var ve = new VisualElement();
			style.Apply(ve);

			Assert.Equal(10.5, ve.TranslationX);
			Assert.Equal(20.25, ve.TranslationY);
			Assert.Equal(1.5, ve.ScaleX);
			Assert.Equal(1.5, ve.ScaleY);
			Assert.Equal(45.5, ve.Rotation);
		}

		[Theory]
		[InlineData("en-US")]
		[InlineData("de-DE")]
		public void SingleAxisTransformValuesUseInvariantCulture(string culture)
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

			var styleString = @"transform: translateX(1.5) translateY(2.5) scaleX(0.5) scaleY(0.75) rotateX(12.5) rotateY(22.5);";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.NotNull(style);

			var ve = new VisualElement();
			style.Apply(ve);

			Assert.Equal(1.5, ve.TranslationX);
			Assert.Equal(2.5, ve.TranslationY);
			Assert.Equal(0.5, ve.ScaleX);
			Assert.Equal(0.75, ve.ScaleY);
			Assert.Equal(12.5, ve.RotationX);
			Assert.Equal(22.5, ve.RotationY);
		}

		[Theory]
		[InlineData("en-US")]
		[InlineData("de-DE")]
		public void TransformValuesAcceptExponentNotation(string culture)
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

			var styleString = @"transform: rotate(1e2) scale(1e-1,2.5e-1);";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.NotNull(style);

			var ve = new VisualElement();
			style.Apply(ve);

			Assert.Equal(100, ve.Rotation);
			Assert.Equal(0.1, ve.ScaleX);
			Assert.Equal(0.25, ve.ScaleY);
		}

		[Theory]
		[InlineData("en-US")]
		[InlineData("de-DE")]
		[InlineData("fr-FR")]
		public void TransformScaleWithSingleValueScalesBothAxes(string culture)
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

			var styleString = @"transform: scale(2.5);";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.NotNull(style);

			var ve = new VisualElement();
			style.Apply(ve);

			Assert.Equal(2.5, ve.ScaleX);
			Assert.Equal(2.5, ve.ScaleY);
		}

		[Theory]
		[InlineData("en-US")]
		[InlineData("de-DE")]
		[InlineData("fr-FR")]
		public void TransformTranslateWithSingleValueTranslatesXOnly(string culture)
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

			var styleString = @"transform: translate(10.5);";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.NotNull(style);

			var ve = new VisualElement();
			style.Apply(ve);

			Assert.Equal(10.5, ve.TranslationX);
			Assert.Equal(0, ve.TranslationY);
		}

		[Fact]
		public void TransformScaleAndTranslateWithTwoValues()
		{
			var styleString = @"transform: scale(2,3) translate(10,20);";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.NotNull(style);

			var ve = new VisualElement();
			style.Apply(ve);

			Assert.Equal(2, ve.ScaleX);
			Assert.Equal(3, ve.ScaleY);
			Assert.Equal(10, ve.TranslationX);
			Assert.Equal(20, ve.TranslationY);
		}

	}

	// All CSS-related tests share this collection to prevent parallel execution,
	// since CssDisabledTests modifies global AppContext state
	[Collection("StyleSheet")]
	public class CssDisabledTests : BaseTestFixture
	{
		const string CssSwitchName = "Microsoft.Maui.RuntimeFeature.IsCssEnabled";
		readonly bool _originalCssEnabled;

		public CssDisabledTests()
		{
			// Save original value
			_originalCssEnabled = RuntimeFeature.IsCssEnabled;

			// Disable CSS for these tests
			AppContext.SetSwitch(CssSwitchName, false);
			ApplicationExtensions.CreateAndSetMockApplication();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				// Restore original CSS setting
				AppContext.SetSwitch(CssSwitchName, _originalCssEnabled);
				Application.ClearCurrent();
			}

			base.Dispose(disposing);
		}

		[Fact]
		public void StyleParseThrowsWhenCssDisabled()
		{
			var styleString = @"background-color: #ff0000;";
			Assert.Throws<NotSupportedException>(() =>
				Style.Parse(new CssReader(new StringReader(styleString)), '}'));
		}

		[Fact]
		public void SettingStyleClassDoesNotThrowWhenCssDisabled()
		{
			// This simulates what happens in the test host app when CSS is disabled
			// Setting StyleClass should not throw even when CSS is disabled
			var label = new Label();

			// This should NOT throw - the app should work even when CSS is disabled
			// and no CSS stylesheets are actually used
			label.StyleClass = new[] { "myclass" };
		}

		[Fact]
		public void GetPropertyThrowsWhenCssDisabled()
		{
			// When CSS is disabled, GetProperty should throw because CSS operations are not supported
			var ve = new VisualElement();
			var stylable = (IStylable)ve;

			Assert.Throws<NotSupportedException>(() => stylable.GetProperty("background-color", false));
		}
	}
}
