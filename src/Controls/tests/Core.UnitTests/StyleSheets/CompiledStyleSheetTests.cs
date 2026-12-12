using System;
using System.Collections.Generic;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.StyleSheets.UnitTests
{
	using StackLayout = Microsoft.Maui.Controls.Compatibility.StackLayout;

	[Collection("StyleSheet")]
	public class CompiledStyleSheetTests : BaseTestFixture
	{
		public CompiledStyleSheetTests()
		{
			ApplicationExtensions.CreateAndSetMockApplication();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				ResourceLoader.ResourceProvider2 = null;
				Application.ClearCurrent();
			}

			base.Dispose(disposing);
		}

		static CompiledCssRule Rule(string selector, params string[] nameValues)
		{
			var declarations = new KeyValuePair<string, string>[nameValues.Length / 2];
			for (var i = 0; i < declarations.Length; i++)
				declarations[i] = new KeyValuePair<string, string>(nameValues[2 * i], nameValues[2 * i + 1]);
			return new CompiledCssRule(selector, declarations);
		}

		static string UniquePath() => $"Compiled/{Guid.NewGuid():N}.css";

		[Fact]
		public void CompiledStyleSheetIsApplied()
		{
			var sheet = StyleSheet.CreateCompiled(new[]
			{
				Rule("stacklayout > label", "color", "red"),
				Rule(".accent ", "background-color", "blue"),
			});
			var label = new Label { StyleClass = new[] { "accent" } };
			var page = new ContentPage { Content = new StackLayout { Children = { label } } };

			page.Resources.Add(sheet);

			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(Colors.Blue, label.BackgroundColor);
		}

		[Fact]
		public void FromResourceUsesRegisteredRulesWithoutReadingTheResource()
		{
			var assembly = typeof(CompiledStyleSheetTests).Assembly;
			var path = UniquePath();
			var calls = 0;
			StyleSheet.RegisterCompiled(StyleSheet.GetCompiledKey(assembly, path), () =>
			{
				calls++;
				return new[] { Rule("label", "color", "red") };
			});

			// The path has no embedded resource: reading it would throw.
			var first = StyleSheet.FromResource(path, assembly);
			var second = StyleSheet.FromResource(path, assembly);

			Assert.Single(first.Styles);
			Assert.NotSame(first, second);
			Assert.NotSame(first.Styles, second.Styles);
			Assert.Equal(2, calls);
		}

		[Fact]
		public void RegisteredRulesAreScopedToTheirAssembly()
		{
			var path = UniquePath();
			StyleSheet.RegisterCompiled(StyleSheet.GetCompiledKey(typeof(CompiledStyleSheetTests).Assembly, path), () => new[] { Rule("label", "color", "red") });

			Assert.Throws<Xaml.XamlParseException>(() => StyleSheet.FromResource(path, typeof(StyleSheet).Assembly));
		}

		[Fact]
		public void HotReloadContentTakesPrecedenceOverRegisteredRules()
		{
			var assembly = typeof(CompiledStyleSheetTests).Assembly;
			var path = UniquePath();
			StyleSheet.RegisterCompiled(StyleSheet.GetCompiledKey(assembly, path), () => new[] { Rule("label", "color", "red") });
			object instance = null;
			ResourceLoader.ResourceProvider2 = query =>
			{
				instance = query.Instance;
				return new ResourceLoader.ResourceLoadingResponse { ResourceContent = "label { color: blue; } button { color: green; }" };
			};

			var sheet = StyleSheet.FromResource(path, assembly);

			Assert.Same(instance, sheet);
			Assert.Equal(2, sheet.Styles.Count);
		}

		[Fact]
		public void CompiledStyleSheetIsTheInstanceGivenToTheResourceProvider()
		{
			var assembly = typeof(CompiledStyleSheetTests).Assembly;
			var path = UniquePath();
			StyleSheet.RegisterCompiled(StyleSheet.GetCompiledKey(assembly, path), () => new[] { Rule("label", "color", "red") });
			object instance = null;
			ResourceLoader.ResourceProvider2 = query =>
			{
				instance = query.Instance;
				return null;
			};

			var sheet = StyleSheet.FromResource(path, assembly);

			Assert.Same(instance, sheet);
			Assert.Single(sheet.Styles);
		}

		[Fact]
		public void CompiledRulesRejectedByTheParserThrowLikeTheParser()
		{
			Assert.Throws<ArgumentException>(() => StyleSheet.FromString("label { color: red; color: blue; }"));
			Assert.Throws<ArgumentException>(() => StyleSheet.CreateCompiled(new[] { Rule("label", "color", "red", "color", "blue") }));

			Assert.Throws<ArgumentException>(() => StyleSheet.FromString("{ color: red; } { color: blue; }"));
			Assert.Throws<ArgumentException>(() => StyleSheet.CreateCompiled(new[] { Rule("", "color", "red"), Rule(" ", "color", "blue") }));
		}
	}

	[Collection("StyleSheet")]
	public class CompiledStyleSheetCssDisabledTests : BaseTestFixture
	{
		const string CssSwitchName = "Microsoft.Maui.RuntimeFeature.IsCssEnabled";
		readonly bool _originalCssEnabled;

		public CompiledStyleSheetCssDisabledTests()
		{
			_originalCssEnabled = RuntimeFeature.IsCssEnabled;
			AppContext.SetSwitch(CssSwitchName, false);
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				AppContext.SetSwitch(CssSwitchName, _originalCssEnabled);

			base.Dispose(disposing);
		}

		[Fact]
		public void CreateCompiledThrowsLikeFromStringWhenCssDisabled()
		{
			Assert.Throws<NotSupportedException>(() => StyleSheet.FromString("label { color: red; }"));
			Assert.Throws<NotSupportedException>(() => StyleSheet.CreateCompiled(new[] { new CompiledCssRule("label", new[] { new KeyValuePair<string, string>("color", "red") }) }));

			// Neither parses a declaration block for an empty stylesheet, so neither throws.
			StyleSheet.FromString("");
			StyleSheet.CreateCompiled(Array.Empty<CompiledCssRule>());
		}
	}
}
