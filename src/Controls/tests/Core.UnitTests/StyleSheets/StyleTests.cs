using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Maui.Controls.Core.UnitTests;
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
		public void IndependentlyLoadedSheetsOwnTheirConvertedBrushes()
		{
			const string css = "label { background: red; }";
			var first = new Label();
			var second = new Label();
			StyleSheet.FromString(css).Apply(first, null);
			StyleSheet.FromString(css).Apply(second, null);

			Assert.IsType<SolidColorBrush>(first.Background).Color = Colors.Blue;
			Assert.Equal(Colors.Red, Assert.IsType<SolidColorBrush>(second.Background).Color);
			var later = new Label();
			StyleSheet.FromString(css).Apply(later, null);
			Assert.Equal(Colors.Red, Assert.IsType<SolidColorBrush>(later.Background).Color);
		}

		[Fact]
		public void IndependentlyLoadedSheetsOwnTheirConvertedCollections()
		{
			const string css = "border { stroke-dasharray: 1, 2; }";
			var first = new Border();
			var second = new Border();
			StyleSheet.FromString(css).Apply(first, null);
			StyleSheet.FromString(css).Apply(second, null);

			first.StrokeDashArray.Add(3);
			Assert.Equal(new double[] { 1, 2 }, second.StrokeDashArray);
		}

		[Fact]
		public void ImportantRulesStillCompareSelectorSpecificity()
		{
			var label = new Label { StyleId = "target" };
			StyleSheet.FromString("#target { color: red !important; } label { color: blue !important; }").Apply(label, null);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void RuntimeBorderShorthandKeepsFunctionalColor()
		{
			var button = new Button();
			StyleSheet.FromString("button { border: 1px solid rgb(255, 0, 0); }").Apply(button, null);
			Assert.Equal(Colors.Red, button.BorderColor);
			Assert.Equal(1, button.BorderWidth);
		}

		[Theory]
		[InlineData("calc(1rem + 2px + 3px)", 21)]
		[InlineData("calc((1rem + 2px) * 2 - 4px / 2)", 34)]
		[InlineData("calc(1rem + -2px)", 14)]
		public void RuntimeCalcSupportsComposedExpressions(string expression, double expected)
		{
			var label = new Label();
			StyleSheet.FromString($"label {{ font-size: {expression}; }}").Apply(label, null);
			Assert.Equal(expected, label.FontSize);
		}

		[Fact]
		public void RuntimeCalcSkipsUnsupportedDeclarationWithoutStoppingOtherStyles()
		{
			var label = new Label();
			StyleSheet.FromString("label { font-size: calc(12 / 0); color: red; }").Apply(label, null);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void VariableResolverLimitsFallbackNestingAndExpansionSize()
		{
			var fallback = "red";
			for (int i = 0; i < 33; i++)
				fallback = $"var(--missing, {fallback})";
			Assert.Null(CssVariableResolver.Resolve(fallback, null));
			Assert.Null(CssVariableResolver.Resolve("var(--text)var(--text)", new Dictionary<string, string>
			{
				["--text"] = new string('a', 40_000),
			}));
		}

		[Fact]
		public void VariableResolverLimitsWorkEvenForSmallOutput()
		{
			var variables = new Dictionary<string, string> { ["--empty0"] = "" };
			for (int i = 1; i <= 14; i++)
				variables[$"--empty{i}"] = $"var(--empty{i - 1})var(--empty{i - 1})";
			Assert.Null(CssVariableResolver.Resolve("var(--empty14)", variables));
		}

		[Theory]
		[InlineData(1024)]
		[InlineData(500)]
		public void MovedLabelUsesTheDestinationWindowsMediaStyling(int destinationWidth)
		{
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString("@media (min-width: 768px) { label { color: red; } }"));
			var label = new Label();
			var from = new ContentPage { Content = label };
			var to = new ContentPage();
			var first = new Window(from);
			var second = new Window(to);
			app.AddWindow(first);
			app.AddWindow(second);
			((IWindow)first).FrameChanged(new Rect(0, 0, 1024, 768));
			((IWindow)second).FrameChanged(new Rect(0, 0, destinationWidth, 768));
			Assert.Equal(Colors.Red, label.TextColor);

			from.Content = null;
			to.Content = label;
			var expected = destinationWidth >= 768 ? Colors.Red : Label.TextColorProperty.DefaultValue;
			Assert.Equal(expected, label.TextColor);
			((IWindow)first).FrameChanged(new Rect(0, 0, 500, 768));
			Assert.Equal(expected, label.TextColor);
			((IWindow)second).FrameChanged(new Rect(0, 0, 500, 768));
			Assert.Equal(Label.TextColorProperty.DefaultValue, label.TextColor);
		}

		[Fact]
		public void PrintMediaRulesDoNotApplyInAWindow()
		{
			var page = new ContentPage();
			var label = new Label();
			page.Resources.Add(StyleSheet.FromString("""
				@media screen { label { color: red; } }
				@media all { label { font-size: 20; } }
				@media print and (min-width: 768px) { label { opacity: 0; } }
				"""));
			page.Content = label;
			page.EvaluateMediaQueriesAndReapply(1024, 768, ApplicationModel.AppTheme.Light);
			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(20, label.FontSize);
			Assert.Equal(1, label.Opacity);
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

		[Fact]
		public void CssVariablesAreResolved()
		{
			var css = @":root { --primary: red; } label { color: var(--primary); }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var page = new ContentPage { Content = new Label() };
			app.LoadPage(page);
			Assert.Equal(Colors.Red, (page.Content as Label).TextColor);
		}

		[Fact]
		public void CssVariablesWithFallback()
		{
			var css = @"label { color: var(--missing, blue); }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var page = new ContentPage { Content = new Label() };
			app.LoadPage(page);
			Assert.Equal(Colors.Blue, (page.Content as Label).TextColor);
		}

		[Fact]
		public void CssVariablesReferenceOtherVariables()
		{
			var css = @":root { --base: green; --primary: var(--base); } label { color: var(--primary); }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var page = new ContentPage { Content = new Label() };
			app.LoadPage(page);
			Assert.Equal(Colors.Green, (page.Content as Label).TextColor);
		}

		[Fact]
		public void CssVariablesAcrossStyleSheets()
		{
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(":root { --bg: blue; }"));
			var page = new ContentPage { Content = new Label() };
			app.LoadPage(page);
			// Add page-level sheet after LoadPage so that app variables are in scope
			page.Resources.Add(StyleSheet.FromString("label { background-color: var(--bg); }"));
			Assert.Equal(Colors.Blue, (page.Content as Label).BackgroundColor);
		}

		[Fact]
		public void CssVariablesChildOverridesParent()
		{
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(":root { --color: white; }"));
			var page = new ContentPage { Content = new Label() };
			page.Resources.Add(StyleSheet.FromString(":root { --color: red; } label { color: var(--color); }"));
			app.LoadPage(page);
			Assert.Equal(Colors.Red, (page.Content as Label).TextColor);
		}

		[Fact]
		public void CssVariablesDeclaredInNonRootRule()
		{
			var css = @".theme { --accent: purple; } label { color: var(--accent); }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var page = new ContentPage { Content = new Label() };
			app.LoadPage(page);
			Assert.Equal(Colors.Purple, (page.Content as Label).TextColor);
		}

		[Fact]
		public void CssVariableCustomPropertyParsing()
		{
			// Verify --custom-name is parsed without errors
			var css = @":root { --my-custom-color: #FF5733; } label { color: var(--my-custom-color); }";
			var sheet = StyleSheet.FromString(css);
			Assert.NotNull(sheet.Variables);
			Assert.True(sheet.Variables.ContainsKey("--my-custom-color"));
			Assert.Equal("#FF5733", sheet.Variables["--my-custom-color"]);
		}

		// --- !important tests ---

		[Fact]
		public void ImportantDeclarationOverridesNormal()
		{
			// Two stylesheets: the first has !important, the second does not
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString("label { color: red !important; }"));
			var page = new ContentPage { Content = new Label() };
			app.LoadPage(page);
			// Apply a second stylesheet with a more specific selector (id) but without !important
			page.Resources.Add(StyleSheet.FromString("#myLabel { color: blue; }"));
			var label = (Label)page.Content;
			label.StyleId = "myLabel";
			app.LoadPage(page);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void ImportantDeclarationStrippedFromValue()
		{
			var styleString = @"background-color: #00ff00 !important;";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.NotNull(style);
			Assert.Contains("background-color", (IEnumerable<string>)style.ImportantDeclarations);
			Assert.Equal("#00ff00", style.Declarations["background-color"]);
		}

		// --- calc() / rem / em tests ---

		[Fact]
		public void RemUnitConvertsToPixels()
		{
			// 1rem = 16px default; font-size: 2rem should be 32
			Assert.Equal("32", CssValueResolver.ResolveUnits("2rem"));
		}

		[Fact]
		public void EmUnitConvertsToPixels()
		{
			Assert.Equal("24", CssValueResolver.ResolveUnits("1.5em"));
		}

		[Fact]
		public void PxUnitPassesThrough()
		{
			Assert.Equal("20", CssValueResolver.ResolveUnits("20px"));
		}

		[Fact]
		public void CalcSimpleAddition()
		{
			Assert.Equal("36", CssValueResolver.ResolveUnits("calc(1rem + 20px)"));
		}

		[Fact]
		public void CalcSubtraction()
		{
			Assert.Equal("12", CssValueResolver.ResolveUnits("calc(2rem - 20)"));
		}

		[Fact]
		public void CalcMultiplication()
		{
			Assert.Equal("48", CssValueResolver.ResolveUnits("calc(3rem * 1)"));
		}

		[Fact]
		public void CalcPlainNumbersUnchanged()
		{
			// plain number without unit passes through unchanged
			Assert.Equal("42", CssValueResolver.ResolveUnits("42"));
		}

		[Fact]
		public void RemAppliedViaStylesheet()
		{
			// End-to-end: stylesheet with rem unit applies resolved value
			var css = @"label { font-size: 1.5rem; }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var page = new ContentPage { Content = new Label() };
			app.LoadPage(page);
			Assert.Equal(24.0, (page.Content as Label).FontSize);
		}

		// --- New CSS property mapping tests ---

		[Fact]
		public void MaxHeightMapping()
		{
			var css = @"label { max-height: 100; }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var label = new Label();
			var page = new ContentPage { Content = label };
			app.LoadPage(page);
			Assert.Equal(100.0, label.MaximumHeightRequest);
		}

		[Fact]
		public void MaxWidthMapping()
		{
			var css = @"label { max-width: 200; }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var label = new Label();
			var page = new ContentPage { Content = label };
			app.LoadPage(page);
			Assert.Equal(200.0, label.MaximumWidthRequest);
		}

		[Fact]
		public void RotateMapping()
		{
			var css = @"label { rotate: 45; }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var label = new Label();
			var page = new ContentPage { Content = label };
			app.LoadPage(page);
			Assert.Equal(45.0, label.Rotation);
		}

		[Fact]
		public void ScaleMapping()
		{
			var css = @"label { scale: 2; }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var label = new Label();
			var page = new ContentPage { Content = label };
			app.LoadPage(page);
			Assert.Equal(2.0, label.Scale);
		}

		[Fact]
		public void ZIndexMapping()
		{
			var css = @"label { z-index: 5; }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var label = new Label();
			var page = new ContentPage { Content = label };
			app.LoadPage(page);
			Assert.Equal(5, label.ZIndex);
		}

		[Fact]
		public void FontWeightBoldMapping()
		{
			var css = @"label { font-weight: bold; }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var label = new Label();
			var page = new ContentPage { Content = label };
			app.LoadPage(page);
			Assert.Equal(FontAttributes.Bold, label.FontAttributes);
		}

		[Fact]
		public void GapMapsToSpacing()
		{
			var css = @"^layout { gap: 10; }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var stack = new VerticalStackLayout();
			var page = new ContentPage { Content = stack };
			app.LoadPage(page);
			Assert.Equal(10.0, stack.Spacing);
		}

		[Fact]
		public void StrokeDashArrayMapping()
		{
			var css = @"border { stroke-dasharray: 4, 2; }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var border = new Border();
			var page = new ContentPage { Content = border };
			app.LoadPage(page);
			Assert.NotNull(border.StrokeDashArray);
		}

		[Fact]
		public void OpacityWithRemUnit()
		{
			// opacity: 0.5 should still work (it's a plain double, not a unit)
			var css = @"label { opacity: 0.5; }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var label = new Label();
			var page = new ContentPage { Content = label };
			app.LoadPage(page);
			Assert.Equal(0.5, label.Opacity);
		}

		// --- Shorthand property expansion tests ---

		[Fact]
		public void BorderShorthandExpandsWidthAndColor()
		{
			var styleString = @"border: 2 solid red;";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.Equal("2", style.Declarations["border-width"]);
			Assert.Equal("red", style.Declarations["border-color"]);
			Assert.False(style.Declarations.ContainsKey("border"));
		}

		[Fact]
		public void BorderShorthandWithHexColor()
		{
			var styleString = @"border: 1 #ff0000;";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.Equal("1", style.Declarations["border-width"]);
			Assert.Equal("#ff0000", style.Declarations["border-color"]);
		}

		[Fact]
		public void FontShorthandExpandsAllProperties()
		{
			var styleString = @"font: italic bold 16 Arial;";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.Equal("italic", style.Declarations["font-style"]);
			Assert.Equal("bold", style.Declarations["font-weight"]);
			Assert.Equal("16", style.Declarations["font-size"]);
			Assert.Equal("Arial", style.Declarations["font-family"]);
			Assert.False(style.Declarations.ContainsKey("font"));
		}

		[Fact]
		public void FontShorthandSizeAndFamilyOnly()
		{
			var styleString = @"font: 14 Helvetica;";
			var style = Style.Parse(new CssReader(new StringReader(styleString)), '}');
			Assert.Equal("14", style.Declarations["font-size"]);
			Assert.Equal("Helvetica", style.Declarations["font-family"]);
		}

		[Fact]
		public void BorderShorthandAppliedEndToEnd()
		{
			var css = @"button { border: 3 solid blue; }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var button = new Button();
			var page = new ContentPage { Content = button };
			app.LoadPage(page);
			Assert.Equal(3.0, button.BorderWidth);
			Assert.Equal(Colors.Blue, button.BorderColor);
		}

		[Fact]
		public void FontShorthandAppliedEndToEnd()
		{
			var css = @"label { font: bold 20 sans-serif; }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var label = new Label();
			var page = new ContentPage { Content = label };
			app.LoadPage(page);
			Assert.Equal(FontAttributes.Bold, label.FontAttributes);
			Assert.Equal(20.0, label.FontSize);
			Assert.Equal("sans-serif", label.FontFamily);
		}

		// --- @import tests ---

		[Fact]
		public void ImportUrlParsed()
		{
			var css = @"@import url(""theme.css""); label { color: red; }";
			var sheet = StyleSheet.FromString(css);
			Assert.NotNull(sheet.Imports);
			Assert.Single(sheet.Imports);
			Assert.Equal("theme.css", sheet.Imports[0]);
		}

		[Fact]
		public void ImportStringParsed()
		{
			var css = @"@import ""base.css""; label { color: blue; }";
			var sheet = StyleSheet.FromString(css);
			Assert.NotNull(sheet.Imports);
			Assert.Equal("base.css", sheet.Imports[0]);
		}

		[Fact]
		public void MultipleImportsParsed()
		{
			var css = @"@import ""a.css""; @import url(""b.css""); label { color: green; }";
			var sheet = StyleSheet.FromString(css);
			Assert.Equal(2, sheet.Imports.Count);
			Assert.Equal("a.css", sheet.Imports[0]);
			Assert.Equal("b.css", sheet.Imports[1]);
		}

		[Fact]
		public void UnsupportedAtRulesSkipped()
		{
			// @media should be skipped without throwing
			var css = @"@media screen { label { color: red; } } label { color: blue; }";
			var sheet = StyleSheet.FromString(css);
			Assert.NotEmpty(sheet.Styles);
		}

		// --- inherit / unset keyword tests ---

		[Fact]
		public void InheritKeywordCopiesFromParent()
		{
			var css = @"^layout { background-color: red; } label { background-color: inherit; }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var label = new Label();
			var stack = new VerticalStackLayout { Children = { label } };
			var page = new ContentPage { Content = stack };
			app.LoadPage(page);
			Assert.Equal(Colors.Red, label.BackgroundColor);
		}

		[Fact]
		public void ConditionalUnsetRevertsToBaseAndPreservesLocalValue()
		{
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString("""
				label { background-color: red; }
				@media (min-width: 768px) { label { background-color: unset; } }
				"""));
			var label = new Label();
			var local = new Label { BackgroundColor = Colors.Green };
			var window = app.LoadPage(new ContentPage { Content = new VerticalStackLayout { Children = { label, local } } });

			((IWindow)window).FrameChanged(new Rect(0, 0, 1024, 768));
			Assert.Null(label.BackgroundColor);
			Assert.Equal(Colors.Green, local.BackgroundColor);
			((IWindow)window).FrameChanged(new Rect(0, 0, 500, 768));
			Assert.Equal(Colors.Red, label.BackgroundColor);
			Assert.Equal(Colors.Green, local.BackgroundColor);
		}

		[Fact]
		public void InitialKeywordResetsToDefault()
		{
			// First apply a color via CSS, then reset with initial
			var css = @"label { background-color: red; } label.reset { background-color: initial; }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var label = new Label();
			label.GetType().GetProperty("StyleClass")?.SetValue(label,
				new List<string> { "reset" });
			var page = new ContentPage { Content = label };
			app.LoadPage(page);
			// initial resets to the property default (null for BackgroundColor)
			Assert.Null(label.BackgroundColor);
		}

		[Fact]
		public void MediaQueryEvaluator_MinWidth_Matches()
		{
			Assert.True(MediaQueryEvaluator.Evaluate("(min-width: 768px)", 800, 600, ApplicationModel.AppTheme.Light));
			Assert.False(MediaQueryEvaluator.Evaluate("(min-width: 768px)", 500, 600, ApplicationModel.AppTheme.Light));
		}

		[Fact]
		public void MediaQueryEvaluator_MaxWidth_Matches()
		{
			Assert.True(MediaQueryEvaluator.Evaluate("(max-width: 1200px)", 800, 600, ApplicationModel.AppTheme.Light));
			Assert.False(MediaQueryEvaluator.Evaluate("(max-width: 1200px)", 1400, 600, ApplicationModel.AppTheme.Light));
		}

		[Fact]
		public void MediaQueryEvaluator_CompoundAnd()
		{
			Assert.True(MediaQueryEvaluator.Evaluate("(min-width: 576px) and (max-width: 768px)", 600, 600, ApplicationModel.AppTheme.Light));
			Assert.False(MediaQueryEvaluator.Evaluate("(min-width: 576px) and (max-width: 768px)", 900, 600, ApplicationModel.AppTheme.Light));
		}

		[Fact]
		public void MediaQueryEvaluator_ScreenAndMinWidth()
		{
			Assert.True(MediaQueryEvaluator.Evaluate("screen and (min-width: 768px)", 800, 600, ApplicationModel.AppTheme.Light));
		}

		[Fact]
		public void MediaQueryEvaluator_Orientation()
		{
			Assert.True(MediaQueryEvaluator.Evaluate("(orientation: portrait)", 400, 800, ApplicationModel.AppTheme.Light));
			Assert.True(MediaQueryEvaluator.Evaluate("(orientation: landscape)", 800, 400, ApplicationModel.AppTheme.Light));
			Assert.False(MediaQueryEvaluator.Evaluate("(orientation: landscape)", 400, 800, ApplicationModel.AppTheme.Light));
		}

		[Fact]
		public void MediaQueryEvaluator_PrefersColorScheme()
		{
			Assert.True(MediaQueryEvaluator.Evaluate("(prefers-color-scheme: dark)", 800, 600, ApplicationModel.AppTheme.Dark));
			Assert.False(MediaQueryEvaluator.Evaluate("(prefers-color-scheme: dark)", 800, 600, ApplicationModel.AppTheme.Light));
			Assert.True(MediaQueryEvaluator.Evaluate("(prefers-color-scheme: light)", 800, 600, ApplicationModel.AppTheme.Light));
		}

		[Fact]
		public void MediaQueryEvaluator_RemUnits()
		{
			// (min-width: 48rem) = (min-width: 768px)
			Assert.True(MediaQueryEvaluator.Evaluate("(min-width: 48rem)", 800, 600, ApplicationModel.AppTheme.Light));
			Assert.False(MediaQueryEvaluator.Evaluate("(min-width: 48rem)", 500, 600, ApplicationModel.AppTheme.Light));
		}

		[Fact]
		public void StyleSheet_MediaGroups_ActiveWhenConditionMet()
		{
			var scope = new Window();
			var sheet = StyleSheet.CreateCompiled(
				new CompiledCssRule[]
				{
					new CompiledCssRule("label", new[] { new KeyValuePair<string, string>("color", "red") })
				},
				new CompiledCssMediaGroup[]
				{
					new CompiledCssMediaGroup("(min-width: 768px)", new CompiledCssRule[]
					{
						new CompiledCssRule("label", new[] { new KeyValuePair<string, string>("color", "blue") })
					})
				});

			// Initially no media groups active
			Assert.NotNull(sheet.MediaGroups);
			Assert.Single(sheet.MediaGroups);
			Assert.False(sheet.IsMediaGroupActive(scope, 0));

			// Evaluate with wide window → group becomes active
			bool changed = sheet.EvaluateMediaQueries(scope, 1024, 768, ApplicationModel.AppTheme.Light);
			Assert.True(changed);
			Assert.True(sheet.IsMediaGroupActive(scope, 0));

			// Evaluate with narrow window → group becomes inactive
			changed = sheet.EvaluateMediaQueries(scope, 500, 768, ApplicationModel.AppTheme.Light);
			Assert.True(changed);
			Assert.False(sheet.IsMediaGroupActive(scope, 0));

			// Evaluate again with same narrow window → no change
			changed = sheet.EvaluateMediaQueries(scope, 500, 768, ApplicationModel.AppTheme.Light);
			Assert.False(changed);
		}

		[Fact]
		public void RuntimeParsing_MediaQuery_ParsesGroups()
		{
			var css = @"
label { color: red; }
@media (min-width: 768px) {
  label { color: blue; }
  .big { font-size: 24; }
}
@charset ""UTF-8"";
";
			var sheet = StyleSheet.FromString(css);
			Assert.NotNull(sheet.MediaGroups);
			Assert.Single(sheet.MediaGroups);
			Assert.Contains("min-width: 768px", sheet.MediaGroups[0].Condition, StringComparison.Ordinal);
			Assert.Equal(2, sheet.MediaGroups[0].Styles.Count);
		}

		[Fact]
		public void RuntimeParsing_MediaQuery_AppliesWhenActive()
		{
			var css = @"
label { color: red; }
@media (min-width: 768px) {
  label { color: blue; }
}
";
			var app = new MockApplication();
			var sheet = StyleSheet.FromString(css);
			app.Resources.Add(sheet);

			var label = new Label();
			var page = new ContentPage { Content = label };
			var window = app.LoadPage(page);

			// Base style applied (red) — media group not yet evaluated
			Assert.Equal(Colors.Red, label.TextColor);

			// Evaluate with wide window → media group becomes active
			sheet.EvaluateMediaQueries(window, 1024, 768, ApplicationModel.AppTheme.Light);
			// Re-apply to see the override
			sheet.Apply(label, null, window);

			Assert.Equal(Colors.Blue, label.TextColor);
		}

		[Fact]
		public void MediaQuery_DeactivationRevertsToBaseValue()
		{
			var css = @"
label { color: red; }
@media (min-width: 768px) {
  label { color: blue; }
}
";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var label = new Label();
			var page = new ContentPage { Content = label };
			app.LoadPage(page);

			page.EvaluateMediaQueriesAndReapply(1024, 768, ApplicationModel.AppTheme.Light);
			Assert.Equal(Colors.Blue, label.TextColor);

			page.EvaluateMediaQueriesAndReapply(500, 768, ApplicationModel.AppTheme.Light);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void MediaQuery_DeactivationClearsValueWithoutBaseRule()
		{
			var css = @"
@media (min-width: 768px) {
  label { color: blue; }
}
";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var label = new Label();
			var page = new ContentPage { Content = label };
			app.LoadPage(page);

			page.EvaluateMediaQueriesAndReapply(1024, 768, ApplicationModel.AppTheme.Light);
			Assert.Equal(Colors.Blue, label.TextColor);

			page.EvaluateMediaQueriesAndReapply(500, 768, ApplicationModel.AppTheme.Light);
			Assert.Equal(Label.TextColorProperty.DefaultValue, label.TextColor);
		}

		[Fact]
		public void MediaQuery_VariablesDeclaredInActiveGroupOverrideBase()
		{
			var css = @"
:root { --fg: red; }
label { color: var(--fg); }
@media (min-width: 768px) {
  :root { --fg: blue; }
}
";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var label = new Label();
			var page = new ContentPage { Content = label };
			app.LoadPage(page);
			Assert.Equal(Colors.Red, label.TextColor);

			page.EvaluateMediaQueriesAndReapply(1024, 768, ApplicationModel.AppTheme.Light);
			Assert.Equal(Colors.Blue, label.TextColor);

			page.EvaluateMediaQueriesAndReapply(500, 768, ApplicationModel.AppTheme.Light);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void SharedMediaQueriesRespondIndependentlyToWindowSizeAndTheme()
		{
			var app = new MockApplication { UserAppTheme = ApplicationModel.AppTheme.Light };
			app.Resources.Add(StyleSheet.FromString("""
				label { color: var(--fg); }
				@media (min-width: 768px) { :root { --fg: blue; } label { opacity: 0.5; } }
				@media (prefers-color-scheme: dark) { label { background-color: black; } }
				"""));
			var wideLabel = new Label();
			var smallLabel = new Label();
			var wide = new Window(new ContentPage { Content = wideLabel });
			var small = new Window(new ContentPage { Content = smallLabel });
			app.AddWindow(wide);
			app.AddWindow(small);

			((IWindow)wide).FrameChanged(new Rect(0, 0, 1024, 768));
			((IWindow)small).FrameChanged(new Rect(0, 0, 500, 768));
			Assert.Equal(Colors.Blue, wideLabel.TextColor);
			Assert.Equal(0.5, wideLabel.Opacity);
			Assert.Equal(Label.TextColorProperty.DefaultValue, smallLabel.TextColor);
			Assert.Equal(1, smallLabel.Opacity);

			app.UserAppTheme = ApplicationModel.AppTheme.Dark;
			Assert.Equal(Colors.Black, wideLabel.BackgroundColor);
			Assert.Equal(Colors.Black, smallLabel.BackgroundColor);

			((IWindow)wide).FrameChanged(new Rect(0, 0, 500, 768));
			Assert.Equal(Label.TextColorProperty.DefaultValue, wideLabel.TextColor);
			Assert.Equal(1, wideLabel.Opacity);
			Assert.Equal(Colors.Black, wideLabel.BackgroundColor);
		}

		[Fact]
		public void DeferredShorthandsExpandAfterVariableSubstitution()
		{
			var sheet = StyleSheet.FromString("button { border: var(--border); font: var(--font); }");
			var button = new Button();
			sheet.Apply(button, new Dictionary<string, string>
			{
				["--border"] = "2 solid red",
				["--font"] = "italic bold 16 Arial"
			});
			Assert.Equal(2, button.BorderWidth);
			Assert.Equal(Colors.Red, button.BorderColor);
			Assert.Equal(FontAttributes.Italic | FontAttributes.Bold, button.FontAttributes);
		}

		[Fact]
		public void LonghandAfterDeferredShorthandWinsEvenWhenRepeated()
		{
			var variables = new Dictionary<string, string> { ["--b"] = "2 solid red" };
			var first = new KeyValuePair<string, string>("border-color", "green");
			var shorthand = new KeyValuePair<string, string>("border", "var(--b)");
			var last = new KeyValuePair<string, string>("border-color", "blue");
			var runtime = StyleSheet.FromString("button { border-color: green; border: var(--b); border-color: blue; }");
			var compiled = StyleSheet.CreateCompiled(new[] { new CompiledCssRule("button", new[] { first, shorthand, last }) });
			foreach (var sheet in new[] { runtime, compiled })
			{
				var button = new Button();
				sheet.Apply(button, variables);
				Assert.Equal(Colors.Blue, button.BorderColor);
				Assert.Equal(2, button.BorderWidth);
			}
		}

		[Fact]
		public void FontWeightDoesNotResetItalic()
		{
			var label = new Label();
			StyleSheet.FromString("label { font-style: italic; } label { font-weight: normal !important; }").Apply(label, null);
			Assert.Equal(FontAttributes.Italic, label.FontAttributes);
		}

		[Fact]
		public void NamedFontSizeConversionUsesTheTargetControlType()
		{
			var sheet = StyleSheet.FromString("label { font-size: Title; } button { font-size: Title; }");
			var label = new Label();
			var button = new Button();
			sheet.Apply(label, null);
			sheet.Apply(button, null);
			Assert.Equal(17, label.FontSize);
			Assert.Equal(15, button.FontSize);
		}

		[Fact]
		public void LengthLikePlaceholderRemainsLiteral()
		{
			var entry = new Entry();
			StyleSheet.FromString("entry { -maui-placeholder: 20px; }").Apply(entry, null);
			Assert.Equal("20px", entry.Placeholder);
		}

		[Theory]
		[InlineData("label:not(:checked)")]
		[InlineData("label:not(:checked).ignored")]
		public void InvalidNegationDoesNotStyleAnyLabel(string selector)
		{
			var sheet = StyleSheet.FromString($"{selector} {{ opacity: 0; }} label {{ color: red; }}");
			var label = new Label { StyleClass = new[] { "ignored" } };
			sheet.Apply(label, null);
			Assert.Equal(1, label.Opacity);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void ResourceProviderOverridesCompiledStylesheet()
		{
			var assembly = typeof(StyleTests).Assembly;
			const string path = "Autopilot.HotReload.css";
			StyleSheet.RegisterCompiled(StyleSheet.GetCompiledKey(assembly, path), () => StyleSheet.FromString("label { color: blue; }"));
			var previous = Internals.ResourceLoader.ResourceProvider2;
			try
			{
				StyleSheet seen = null;
				Internals.ResourceLoader.ResourceProvider2 = query =>
				{
					seen = Assert.IsType<StyleSheet>(query.Instance);
					return new Internals.ResourceLoader.ResourceLoadingResponse { ResourceContent = "label { color: red; }" };
				};
				var sheet = StyleSheet.FromResource(path, assembly);
				Assert.Same(seen, sheet);
				var label = new Label();
				sheet.Apply(label, null);
				Assert.Equal(Colors.Red, label.TextColor);
			}
			finally
			{
				Internals.ResourceLoader.ResourceProvider2 = previous;
			}
		}

		[Theory]
		[InlineData("break-word", LineBreakMode.CharacterWrap)]
		[InlineData("normal", LineBreakMode.WordWrap)]
		public void OverflowWrapAcceptsCssKeywords(string value, LineBreakMode expected)
		{
			var label = new Label { LineBreakMode = LineBreakMode.NoWrap };
			label.ClearValue(Label.LineBreakModeProperty);
			StyleSheet.FromString($"label {{ overflow-wrap: {value}; }}").Apply(label, null);
			Assert.Equal(expected, label.LineBreakMode);
		}

		[Fact]
		public void UnsetOverridesCssWithoutRemovingLocalValues()
		{
			var sheet = StyleSheet.FromString("label { background-color: red; } label.reset { background-color: unset; }");
			var reset = new Label { StyleClass = new[] { "reset" } };
			var local = new Label { StyleClass = new[] { "reset" }, BackgroundColor = Colors.Blue };
			sheet.Apply(reset, null);
			sheet.Apply(local, null);
			Assert.Equal(Label.BackgroundColorProperty.DefaultValue, reset.BackgroundColor);
			Assert.Equal(Colors.Blue, local.BackgroundColor);
		}

		[Fact]
		public void MediaQuery_DescendantSheetsAreReevaluated()
		{
			var css = @"
label { color: red; }
@media (min-width: 768px) {
  label { color: blue; }
}
";
			var app = new MockApplication();
			var label = new Label();
			var view = new ContentView { Content = label };
			view.Resources.Add(StyleSheet.FromString(css));
			var page = new ContentPage { Content = view };
			app.LoadPage(page);
			Assert.Equal(Colors.Red, label.TextColor);

			page.EvaluateMediaQueriesAndReapply(1024, 768, ApplicationModel.AppTheme.Light);
			Assert.Equal(Colors.Blue, label.TextColor);
		}

		[Fact]
		public void CssVariableCycleUsesFallback()
		{
			var vars = new Dictionary<string, string> { ["--a"] = "var(--b)", ["--b"] = "var(--a)" };
			Assert.Equal("green", CssVariableResolver.Resolve("var(--a, green)", vars));
			Assert.Null(CssVariableResolver.Resolve("var(--a)", vars));
		}

		[Fact]
		public void CssVariableMissingWithoutFallbackInvalidatesWholeValue()
		{
			Assert.Null(CssVariableResolver.Resolve("1 var(--missing) 2", new Dictionary<string, string>()));
		}

		[Fact]
		public void CssVariableWithInvalidValueIsNotApplied()
		{
			var css = @"label { color: red; } label.x { color: var(--missing); }";
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			var label = new Label { StyleClass = new[] { "x" } };
			app.LoadPage(new ContentPage { Content = label });
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Theory]
		[InlineData("bolder", FontAttributes.Bold)]
		[InlineData("700", FontAttributes.Bold)]
		[InlineData("lighter", FontAttributes.None)]
		[InlineData("300", FontAttributes.None)]
		[InlineData("normal", FontAttributes.None)]
		public void FontWeightKeywordsAndNumbersMapToFontAttributes(string weight, FontAttributes expected)
		{
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString($"label {{ font-weight: {weight}; }}"));
			var label = new Label { FontAttributes = FontAttributes.Italic };
			label.ClearValue(Label.FontAttributesProperty);
			app.LoadPage(new ContentPage { Content = label });
			Assert.Equal(expected, label.FontAttributes);
		}

		[Fact]
		public void SameValueConvertedPerProperty()
		{
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString("label { rotate: 5; z-index: 5; }"));
			var label = new Label();
			app.LoadPage(new ContentPage { Content = label });
			Assert.Equal(5d, label.Rotation);
			Assert.Equal(5, label.ZIndex);
		}

		[Fact]
		public void CompiledStyleSheetsAreKeyedByAssembly()
		{
			var path = "Styles/" + Guid.NewGuid().ToString("N") + ".css";
			var thisAssembly = typeof(StyleTests).Assembly;
			StyleSheet.RegisterCompiled(StyleSheet.GetCompiledKey(thisAssembly, path),
				() => StyleSheet.CreateCompiled(new[] { new CompiledCssRule("label", new[] { new KeyValuePair<string, string>("color", "red") }) }));

			var sheet = StyleSheet.FromResource(path, thisAssembly);
			Assert.Single(sheet.Styles);
			Assert.NotSame(sheet, StyleSheet.FromResource(path, thisAssembly));
			Assert.NotEqual(StyleSheet.GetCompiledKey(thisAssembly, path), StyleSheet.GetCompiledKey(typeof(StyleSheet).Assembly, path));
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
