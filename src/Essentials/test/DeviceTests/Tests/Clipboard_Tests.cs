using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Xunit;
#if ANDROID
using Android.Content;
#endif

namespace Microsoft.Maui.Essentials.DeviceTests
{
	[Category("Clipboard")]
	public class Clipboard_Tests
	{
		[Theory]
		[InlineData("text")]
		[InlineData("some really long test text")]
		[InlineData("")]
		[Trait(Traits.UI, Traits.FeatureSupport.Supported)]
		public Task Set_Clipboard_Values(string text)
		{
			return Utils.OnMainThread(async () =>
			{
				await Clipboard.SetTextAsync(text);
				Assert.True(Clipboard.HasText);
			});
		}

		[Theory]
		[InlineData("text")]
		[InlineData("some really long test text")]
		[Trait(Traits.UI, Traits.FeatureSupport.Supported)]
		public Task Get_Clipboard_Values(string text)
		{
			return Utils.OnMainThread(async () =>
			{
				await Clipboard.SetTextAsync(text);
				var clipText = await Clipboard.GetTextAsync();

				Assert.NotNull(clipText);
				Assert.Equal(text, clipText);
			});
		}

#if ANDROID
		[Theory]
		[InlineData("text/html")]
		[InlineData("text/csv")]
		[Trait(Traits.UI, Traits.FeatureSupport.Supported)]
		public Task HasText_When_Clipboard_Advertises_A_Text_Format(string mimeType) =>
			Utils.OnMainThread(() =>
			{
				GetAndroidClipboard().PrimaryClip = mimeType == "text/html"
					? ClipData.NewHtmlText("test", "text", "<b>text</b>")
					: new ClipData("test", new[] { mimeType }, new ClipData.Item("name,value"));

				Assert.True(Clipboard.HasText);
			});

		[Fact]
		[Trait(Traits.UI, Traits.FeatureSupport.Supported)]
		public Task HasText_Is_False_For_An_Intent_Clip() =>
			Utils.OnMainThread(() =>
			{
				GetAndroidClipboard().PrimaryClip = ClipData.NewIntent("test", new Intent(Intent.ActionView));

				Assert.False(Clipboard.HasText);
			});

		[Fact]
		[Trait(Traits.UI, Traits.FeatureSupport.Supported)]
		public Task HasText_Is_False_For_A_Uri_Only_Clip() =>
			Utils.OnMainThread(() =>
			{
				GetAndroidClipboard().PrimaryClip = ClipData.NewRawUri("test", global::Android.Net.Uri.Parse("https://example.com"));

				Assert.False(Clipboard.HasText);
			});

		[Fact]
		[Trait(Traits.UI, Traits.FeatureSupport.Supported)]
		public Task Mixed_Clip_Advertises_Text_But_First_Item_Has_No_Text() =>
			Utils.OnMainThread(async () =>
			{
				var uri = global::Android.Net.Uri.Parse("https://example.com");
				var clip = new ClipData("test", new[] { "text/uri-list", "text/plain" }, new ClipData.Item(uri));
				clip.AddItem(new ClipData.Item("text"));
				GetAndroidClipboard().PrimaryClip = clip;

				Assert.True(Clipboard.HasText);
				Assert.Null(await Clipboard.GetTextAsync());
			});

		[Fact]
		[Trait(Traits.UI, Traits.FeatureSupport.Supported)]
		public Task HasText_Is_False_When_Clipboard_Is_Cleared() =>
			Utils.OnMainThread(async () =>
			{
				if (!System.OperatingSystem.IsAndroidVersionAtLeast(28))
				{
					Assert.Skip("Clearing the Android clipboard requires API level 28 or later.");
					return;
				}

				await Clipboard.SetTextAsync("text");
				GetAndroidClipboard().ClearPrimaryClip();

				Assert.False(Clipboard.HasText);
			});

		static ClipboardManager GetAndroidClipboard() =>
			Assert.IsAssignableFrom<ClipboardManager>(
				global::Android.App.Application.Context.GetSystemService(Context.ClipboardService));
#endif
	}
}
