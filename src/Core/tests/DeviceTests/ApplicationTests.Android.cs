using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Android.Content.Res;
using Java.Util;
using Microsoft.Maui.ApplicationModel;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Application)]
	public class ApplicationTests
	{
		[Fact(DisplayName = "Verify Application.Current exists on IPlatformApplication")]
		public void PlatformApplicationCurrentExists()
		{
			var platform = Microsoft.Maui.IPlatformApplication.Current;
			Assert.NotNull(platform);
			Assert.NotNull(platform.Services);
			Assert.NotNull(platform.Application);
		}

		[Fact]
		public Task FontScaleChangePreservesCachedLocalTimeZone() =>
			MainThread.InvokeOnMainThreadAsync(() =>
			{
				var application = MauiApplication.Current;
				using var configuration = new Configuration(application.Resources.Configuration);
				configuration.FontScale += 0.1f;
				var localTimeZone = TimeZoneInfo.Local;

				application.OnConfigurationChanged(configuration);

				Assert.Same(localTimeZone, TimeZoneInfo.Local);
			});

		[Fact]
		public Task LocaleChangeRefreshesSystemCulture() =>
			MainThread.InvokeOnMainThreadAsync(() =>
			{
				var application = MauiApplication.Current;
				using var originalConfiguration = new Configuration(application.Resources.Configuration);
				using var configuration = new Configuration(originalConfiguration);
				using var originalLocale = Locale.Default;
				var originalDefaultCulture = CultureInfo.DefaultThreadCurrentCulture;
				var originalDefaultUICulture = CultureInfo.DefaultThreadCurrentUICulture;
				var languageTag = CultureInfo.InstalledUICulture.Name == "fr-FR" ? "en-US" : "fr-FR";
				using var locale = Locale.ForLanguageTag(languageTag);
				configuration.SetLocale(locale);

				try
				{
					CultureInfo.DefaultThreadCurrentCulture = null;
					CultureInfo.DefaultThreadCurrentUICulture = null;
					_ = ReadDefaultCultures();
					Locale.Default = locale;
					application.OnConfigurationChanged(configuration);

					Assert.Equal(languageTag, CultureInfo.InstalledUICulture.Name);
					var (culture, uiCulture) = ReadDefaultCultures();
					Assert.Equal(languageTag, culture);
					Assert.Equal(languageTag, uiCulture);
				}
				finally
				{
					Locale.Default = originalLocale;
					application.OnConfigurationChanged(originalConfiguration);
					CultureInfo.DefaultThreadCurrentCulture = originalDefaultCulture;
					CultureInfo.DefaultThreadCurrentUICulture = originalDefaultUICulture;
				}
			});

		static (string Culture, string UICulture) ReadDefaultCultures()
		{
			using (ExecutionContext.SuppressFlow())
			{
				return Task.Run(() => (CultureInfo.CurrentCulture.Name, CultureInfo.CurrentUICulture.Name))
					.GetAwaiter().GetResult();
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task LocaleChangePreservesExplicitCulture(bool setThreadCulture)
		{
			return MainThread.InvokeOnMainThreadAsync(() =>
			{
				var application = MauiApplication.Current;
				using var originalConfiguration = new Configuration(application.Resources.Configuration);
				using var configuration = new Configuration(originalConfiguration);
				using var originalLocale = Locale.Default;
				var originalCulture = CultureInfo.CurrentCulture;
				var originalUICulture = CultureInfo.CurrentUICulture;
				var originalDefaultCulture = CultureInfo.DefaultThreadCurrentCulture;
				var originalDefaultUICulture = CultureInfo.DefaultThreadCurrentUICulture;
				var culture = new CultureInfo("de-DE");
				var uiCulture = new CultureInfo("ja-JP");
				var languageTag = CultureInfo.InstalledUICulture.Name == "fr-FR" ? "en-US" : "fr-FR";
				using var locale = Locale.ForLanguageTag(languageTag);
				configuration.SetLocale(locale);

				try
				{
					if (setThreadCulture)
					{
						CultureInfo.CurrentCulture = culture;
						CultureInfo.CurrentUICulture = uiCulture;
					}
					else
					{
						CultureInfo.DefaultThreadCurrentCulture = culture;
						CultureInfo.DefaultThreadCurrentUICulture = uiCulture;
					}

					var expectedCulture = CultureInfo.CurrentCulture;
					var expectedUICulture = CultureInfo.CurrentUICulture;
					Locale.Default = locale;
					application.OnConfigurationChanged(configuration);

					Assert.Equal(languageTag, CultureInfo.InstalledUICulture.Name);
					Assert.Same(expectedCulture, CultureInfo.CurrentCulture);
					Assert.Same(expectedUICulture, CultureInfo.CurrentUICulture);
					Assert.Same(setThreadCulture ? originalDefaultCulture : culture, CultureInfo.DefaultThreadCurrentCulture);
					Assert.Same(setThreadCulture ? originalDefaultUICulture : uiCulture, CultureInfo.DefaultThreadCurrentUICulture);
				}
				finally
				{
					Locale.Default = originalLocale;
					application.OnConfigurationChanged(originalConfiguration);
					CultureInfo.DefaultThreadCurrentCulture = originalDefaultCulture;
					CultureInfo.DefaultThreadCurrentUICulture = originalDefaultUICulture;
					CultureInfo.CurrentCulture = originalCulture;
					CultureInfo.CurrentUICulture = originalUICulture;
				}
			});
		}
	}
}
