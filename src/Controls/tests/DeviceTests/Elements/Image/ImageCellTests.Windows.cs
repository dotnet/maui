#nullable enable
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Xunit;
using WImage = Microsoft.UI.Xaml.Controls.Image;
using WImageSource = Microsoft.UI.Xaml.Media.ImageSource;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.Image)]
public class ImageCellTests : ControlsHandlerTestBase
{
	[Fact]
	public async Task PublicBindingSourcesExposeGeneratedXamlMembers()
	{
		var button = new Button { Text = "Metadata host" };
		await CreateHandlerAndAddToWindow<ButtonHandler>(button, _ =>
		{
			var provider = Assert.IsAssignableFrom<Microsoft.UI.Xaml.Markup.IXamlMetadataProvider>(
				Microsoft.UI.Xaml.Application.Current);
			var context = new Controls.Platform.ItemTemplateContext(null, "Item", button, width: 42);
			var contextType = provider.GetXamlType(typeof(Controls.Platform.ItemTemplateContext));
			Assert.NotNull(contextType);
			Assert.True(contextType.IsBindable);
			Assert.Equal("Item", contextType.GetMember(nameof(context.Item)).GetValue(context));
			Assert.Equal(42d, contextType.GetMember(nameof(context.ItemWidth)).GetValue(context));
			var page = new ContentPage { Title = "Page" };
			var pageType = provider.GetXamlType(typeof(Page));
			Assert.NotNull(pageType);
			Assert.True(pageType.IsBindable);
			Assert.Equal("Page", pageType.GetMember(nameof(Page.Title)).GetValue(page));
#pragma warning disable CS0618 // ImageCell is the legacy binding source under test.
			var cell = new ImageCell { ImageSource = new FontImageSource { Glyph = "X" } };
			var cellType = provider.GetXamlType(typeof(ImageCell));
			Assert.NotNull(cellType);
			Assert.True(cellType.IsBindable);
			Assert.Same(cell.ImageSource, cellType.GetMember(nameof(ImageCell.ImageSource)).GetValue(cell));
#pragma warning restore CS0618
			return Task.CompletedTask;
		});
	}

	[Theory]
	[InlineData("Mutate")]
	[InlineData("Replace")]
	[InlineData("Reassign")]
	[InlineData("Clear")]
	[InlineData("Unload")]
	public async Task MutableCellImagesCancelAndDisposeObsoleteLoads(string update)
	{
		var service = new CellImageService();
		EnsureHandlerCreated(builder =>
			builder.ConfigureImageSources(services => services.AddService<IFontImageSource>(_ => service)));
		var button = new Button { Text = "Image host" };

		await CreateHandlerAndAddToWindow<ButtonHandler>(button, async handler =>
		{
			var font = new FontImageSource { Glyph = "X", Parent = button };
#pragma warning disable CS0618 // ImageCell is the legacy control under test.
			var cell = new ImageCell { ImageSource = font };
#pragma warning restore CS0618
			var template = Assert.IsType<Microsoft.UI.Xaml.DataTemplate>(
				Microsoft.UI.Xaml.Application.Current.Resources["ImageCell"]);
			var content = Assert.IsAssignableFrom<FrameworkElement>(template.LoadContent());
			content.DataContext = cell;
			handler.PlatformView.Content = content;
			await content.OnLoadedAsync();
			var image = Assert.IsType<WImage>(content.GetFirstDescendant<WImage>());
			await image.OnLoadedAsync();
			await AssertionExtensions.AssertEventually(() => image.Source is not null);
			var firstBitmap = image.Source;
			var initialLoads = service.LoadCount;
			Assert.True(initialLoads > 0);

			font.Glyph = "Y";
			Assert.Equal(initialLoads + 1, service.LoadCount);
			Assert.NotSame(firstBitmap, image.Source);

			var completion = new TaskCompletionSource<IImageSourceServiceResult<WImageSource>?>();
			service.Pending = completion.Task;
			font.Glyph = "Z";
			Assert.Equal(initialLoads + 2, service.LoadCount);
			var canceledToken = service.LastToken;
			service.Pending = null;
			if (update == "Mutate")
				font.Glyph = "W";
			else if (update == "Replace")
				cell.ImageSource = new FontImageSource { Glyph = "W", Parent = button };
			else if (update == "Reassign")
			{
				cell.ImageSource = null;
				cell.ImageSource = font;
			}
			else if (update == "Clear")
				cell.ImageSource = null;
			else
			{
				handler.PlatformView.Content = null;
				await AssertionExtensions.AssertEventually(() => !image.IsLoaded);
			}

			Assert.True(canceledToken.IsCancellationRequested);
			var expected = image.Source;
			if (update is "Clear" or "Unload")
				Assert.Null(expected);
			else
				Assert.NotNull(expected);
			var obsolete = new ImageSourceServiceResult(new WriteableBitmap(37, 43));
			completion.SetResult(obsolete);
			await AssertionExtensions.AssertEventually(() => obsolete.IsDisposed);
			Assert.Same(expected, image.Source);

			if (update == "Unload")
			{
				handler.PlatformView.Content = content;
				await image.OnLoadedAsync();
				await AssertionExtensions.AssertEventually(() => image.Source is not null);
				var reloaded = image.Source;
				font.Glyph = "V";
				Assert.NotSame(reloaded, image.Source);
			}
		});
	}

	sealed class CellImageService : IImageSourceService<IFontImageSource>
	{
		public Task<IImageSourceServiceResult<WImageSource>?>? Pending { get; set; }
		public int LoadCount { get; private set; }
		public CancellationToken LastToken { get; private set; }

		public Task<IImageSourceServiceResult<WImageSource>?> GetImageSourceAsync(
			IImageSource source, float scale = 1, CancellationToken cancellationToken = default)
		{
			LoadCount++;
			LastToken = cancellationToken;
			return Pending ?? Task.FromResult<IImageSourceServiceResult<WImageSource>?>(
				new ImageSourceServiceResult(new WriteableBitmap(12, 18)));
		}
	}
}
