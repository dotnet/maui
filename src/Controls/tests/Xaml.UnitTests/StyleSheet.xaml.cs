using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Maui.Graphics;
using Xunit;
using CssStyleSheet = Microsoft.Maui.Controls.StyleSheets.StyleSheet;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class StyleSheet : ContentPage
{
	public StyleSheet() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests
	{
		[Theory]
		[XamlInflatorData]
		internal void EmbeddedStyleSheetsAreLoaded(XamlInflator inflator)
		{
			var layout = new StyleSheet(inflator);
			Assert.True(layout.Resources.StyleSheets[0].Styles.Count >= 1);
		}

		[Theory]
		[XamlInflatorData]
		internal void StyleSheetsAreApplied(XamlInflator inflator)
		{
			var layout = new StyleSheet(inflator);
			Assert.Equal(Colors.Azure, layout.label0.TextColor);
			Assert.Equal(Colors.AliceBlue, layout.label0.BackgroundColor);
		}

		[Theory]
		[InlineData("css/foo.css")]
		[InlineData("css/bar.css")]
		internal void CssResourcesAreCompiledToTheParsedStyleSheet(string path)
		{
			var assembly = typeof(StyleSheet).Assembly;
			var compiledRules = (IDictionary)typeof(CssStyleSheet).GetField("s_compiledRules", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
			Assert.True(compiledRules.Contains(CssStyleSheet.GetCompiledKey(assembly, path)));

			string css;
			using (var stream = assembly.GetManifestResourceStream(XamlResourceIdAttribute.GetResourceIdForPath(assembly, path)!)!)
			using (var reader = new StreamReader(stream))
				css = reader.ReadToEnd();
			var parsed = CssStyleSheet.FromString(css);
			var compiled = CssStyleSheet.FromResource(path, assembly);

			Assert.Equal(parsed.Styles.Count, compiled.Styles.Count);
			Assert.Equal(parsed.Styles.Values.Select(s => s.Declarations.ToArray()), compiled.Styles.Values.Select(s => s.Declarations.ToArray()));
		}
	}
}
