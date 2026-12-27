using System.Globalization;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui21693 : ContentPage
{
	public Maui21693() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : BaseTestFixture
	{
		readonly MockApplication _app;

		public Tests()
		{
			AppInfo.SetCurrent(new MockAppInfo());
			Application.Current = _app = new MockApplication();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				Application.Current = null;
				AppInfo.SetCurrent(null);
			}

			base.Dispose(disposing);
		}

		[Theory]
		[XamlInflatorData]
		internal void DynamicResourceAppliesAppThemeBinding(XamlInflator inflator)
		{
			_app.UserAppTheme = AppTheme.Light;
			var page = new Maui21693(inflator);
			_app.LoadPage(page);

			Assert.Equal(Colors.Black, page.FirstLabel.TextColor);
			Assert.Equal(Colors.Black, page.SecondLabel.TextColor);
			Assert.Equal(Colors.Black, page.LiteralLabel.TextColor);
			Assert.Equal(page.InlineOpacityLabel.Opacity, page.DynamicOpacityLabel.Opacity);
			Assert.Equal(0.5, page.DynamicOpacityLabel.Opacity);

			_app.UserAppTheme = AppTheme.Dark;
			Assert.Equal(Colors.White, page.FirstLabel.TextColor);
			Assert.Equal(Colors.White, page.SecondLabel.TextColor);
			Assert.Equal(Colors.White, page.LiteralLabel.TextColor);
			Assert.Equal(page.InlineOpacityLabel.Opacity, page.DynamicOpacityLabel.Opacity);
			Assert.Equal(0.8, page.DynamicOpacityLabel.Opacity);

			page.FirstLabel.TextColor = Colors.Red;
			page.Resources["ThemedTextColor"] = Colors.Blue;
			_app.UserAppTheme = AppTheme.Light;

			Assert.Equal(Colors.Red, page.FirstLabel.TextColor);
			Assert.Equal(Colors.Blue, page.SecondLabel.TextColor);
			Assert.Equal(Colors.Black, page.LiteralLabel.TextColor);
		}

		[Theory]
		[XamlInflatorData]
		internal void DynamicResourceConvertsNumericThemeValuesInvariantly(XamlInflator inflator)
		{
			var originalCulture = CultureInfo.CurrentCulture;
			try
			{
				CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
				_app.UserAppTheme = AppTheme.Light;
				var page = new Maui21693(inflator);
				_app.LoadPage(page);

				Assert.Equal(0.5, page.InlineOpacityLabel.Opacity);
				Assert.Equal(page.InlineOpacityLabel.Opacity, page.DynamicOpacityLabel.Opacity);
			}
			finally
			{
				CultureInfo.CurrentCulture = originalCulture;
			}
		}

		[Theory]
		[XamlInflatorData]
		internal void PageScopedGradientStopFollowsTheme(XamlInflator inflator)
		{
			_app.UserAppTheme = AppTheme.Light;
			var page = new Maui21693(inflator);
			_app.LoadPage(page);
			var stop = Assert.IsType<LinearGradientBrush>(page.GradientLabel.Background).GradientStops[0];

			Assert.Equal(Colors.Black, stop.Color);
			_app.UserAppTheme = AppTheme.Dark;
			Assert.Equal(Colors.White, stop.Color);
			_app.UserAppTheme = AppTheme.Light;
			Assert.Equal(Colors.Black, stop.Color);
		}

		[Theory]
		[XamlInflatorData]
		internal void DynamicResourceConvertsThemedFontSize(XamlInflator inflator)
		{
			_app.UserAppTheme = AppTheme.Light;
			var page = new Maui21693(inflator);
			_app.LoadPage(page);
			page.DynamicFontSizeLabel.SetDynamicResource(Label.FontSizeProperty, "ThemedFontSize");

			Assert.Equal(14d, page.DynamicFontSizeLabel.FontSize);
			_app.UserAppTheme = AppTheme.Dark;
			Assert.Equal(20d, page.DynamicFontSizeLabel.FontSize);
		}

		[Theory]
		[XamlInflatorData]
		internal void ReattachedViewRefreshesItsLocalThemeResource(XamlInflator inflator)
		{
			_app.UserAppTheme = AppTheme.Light;
			var page = new Maui21693(inflator);
			_app.LoadPage(page);
			var layout = Assert.IsType<VerticalStackLayout>(page.Content);
			var label = page.RemovedDictionaryLabel;
			label.Resources["LocalThemeColor"] = new AppThemeBinding { Light = Colors.Black, Dark = Colors.White };
			label.SetDynamicResource(Label.TextColorProperty, "LocalThemeColor");
			Assert.Equal(Colors.Black, label.TextColor);

			layout.Children.Remove(label);
			_app.UserAppTheme = AppTheme.Dark;
			Assert.Equal(Colors.Black, label.TextColor);
			layout.Children.Add(label);

			Assert.Equal(Colors.White, label.TextColor);
			_app.UserAppTheme = AppTheme.Light;
			Assert.Equal(Colors.Black, label.TextColor);
		}

		[Theory]
		[XamlInflatorData]
		internal void ParentThemeSnapshotPreservesDescendantResourceOverrides(XamlInflator inflator)
		{
			_app.UserAppTheme = AppTheme.Light;
			var page = new Maui21693(inflator);
			_app.LoadPage(page);
			var child = new Label { Resources = { ["LiteralTextColor"] = Colors.Red } };
			child.SetDynamicResource(Label.TextColorProperty, "LiteralTextColor");
			var container = new VerticalStackLayout();
			container.Children.Add(child);
			var layout = Assert.IsType<VerticalStackLayout>(page.Content);

			layout.Children.Add(container);

			Assert.Equal(Colors.Red, child.TextColor);
			layout.Children.Remove(container);
			_app.UserAppTheme = AppTheme.Dark;
			layout.Children.Add(container);
			Assert.Equal(Colors.Red, child.TextColor);
		}

		[Theory]
		[XamlInflatorData]
		internal void ThemeChangeDoesNotResolvePlainNonSharedResources(XamlInflator inflator)
		{
			_app.UserAppTheme = AppTheme.Light;
			var page = new Maui21693(inflator);
			_app.LoadPage(page);
			var factoryCalls = 0;
			page.Resources.AddFactory("PlainColor", () =>
			{
				factoryCalls++;
				return Colors.Blue;
			}, shared: false);
			page.RemovedDictionaryLabel.SetDynamicResource(Label.TextColorProperty, "PlainColor");
			Assert.Equal(Colors.Blue, page.RemovedDictionaryLabel.TextColor);
			var initialCalls = factoryCalls;
			Assert.True(initialCalls > 0);

			_app.UserAppTheme = AppTheme.Dark;
			_app.UserAppTheme = AppTheme.Light;

			Assert.Equal(initialCalls, factoryCalls);
			Assert.Equal(Colors.Blue, page.RemovedDictionaryLabel.TextColor);
		}

		[Theory]
		[XamlInflatorData]
		internal void ParentDictionaryRemovalPreservesChildMergedOverrides(XamlInflator inflator)
		{
			_app.UserAppTheme = AppTheme.Light;
			_app.Resources["MergedOverride"] = Colors.Blue;
			var page = new Maui21693(inflator);
			var parentDictionary = new ResourceDictionary { ["MergedOverride"] = Colors.Black };
			page.Resources.MergedDictionaries.Add(parentDictionary);
			_app.LoadPage(page);
			var layout = Assert.IsType<VerticalStackLayout>(page.Content);
			var mergedOnly = new Label();
			var withLocalEntry = new Label { Resources = { ["Unrelated"] = true } };
			foreach (var label in new[] { mergedOnly, withLocalEntry })
			{
				label.Resources.MergedDictionaries.Add(new ResourceDictionary { ["MergedOverride"] = Colors.Red });
				label.SetDynamicResource(Label.TextColorProperty, "MergedOverride");
				layout.Children.Add(label);
				Assert.Equal(Colors.Red, label.TextColor);
			}

			page.Resources.MergedDictionaries.Remove(parentDictionary);

			Assert.Equal(Colors.Red, mergedOnly.TextColor);
			Assert.Equal(Colors.Red, withLocalEntry.TextColor);
			_app.UserAppTheme = AppTheme.Dark;
			Assert.Equal(Colors.Red, mergedOnly.TextColor);
			Assert.Equal(Colors.Red, withLocalEntry.TextColor);
		}

		[Theory]
		[XamlInflatorData]
		internal void ReattachmentResolvesNonSharedThemeResourceOnce(XamlInflator inflator)
		{
			_app.UserAppTheme = AppTheme.Light;
			var page = new Maui21693(inflator);
			_app.LoadPage(page);
			var factoryCalls = 0;
			page.Resources.AddFactory("NonSharedTheme", () =>
			{
				factoryCalls++;
				return new AppThemeBinding { Light = Colors.Black, Dark = Colors.White };
			}, shared: false);
			var label = page.RemovedDictionaryLabel;
			label.SetDynamicResource(Label.TextColorProperty, "NonSharedTheme");
			Assert.Equal(Colors.Black, label.TextColor);
			var layout = Assert.IsType<VerticalStackLayout>(page.Content);
			layout.Children.Remove(label);
			_app.UserAppTheme = AppTheme.Dark;
			var callsBeforeReattachment = factoryCalls;

			layout.Children.Add(label);

			Assert.Equal(callsBeforeReattachment + 1, factoryCalls);
			Assert.Equal(Colors.White, label.TextColor);
			_app.UserAppTheme = AppTheme.Light;
			Assert.Equal(Colors.Black, label.TextColor);
		}
	}
}
