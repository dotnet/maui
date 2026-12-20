#nullable enable
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Xunit;
using Binding = Microsoft.UI.Xaml.Data.Binding;
using IBindableCustomPropertyImplementation = Microsoft.UI.Xaml.Data.IBindableCustomPropertyImplementation;
using WImage = Microsoft.UI.Xaml.Controls.Image;
using WImageSource = Microsoft.UI.Xaml.Media.ImageSource;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.Image)]
public class ImageCellTests : ControlsHandlerTestBase
{
	[Theory]
	[InlineData("Default")]
	[InlineData("Custom")]
	[InlineData("GroupHeader")]
	[InlineData("LocalHeight")]
	[InlineData("EqualLocalHeight")]
	[InlineData("BoundHeight")]
	public async Task OnlyDefaultCellTemplateTracksRenderHeight(string templateKind)
	{
		var button = new Button { Text = "Cell host" };
		await CreateHandlerAndAddToWindow<ButtonHandler>(button, async handler =>
		{
#pragma warning disable CS0618 // Exercise the compatibility cell renderer.
			var table = new TableView { HasUnevenRows = true, Parent = button };
			var cell = new TextCell { Height = 40, Parent = table };
#pragma warning restore CS0618
			var useDefault = templateKind is "Default" or "LocalHeight" or "EqualLocalHeight" or "BoundHeight";
			var resources = Microsoft.UI.Xaml.Application.Current.Resources;
			var row = templateKind switch
			{
				"Default" or "LocalHeight" or "EqualLocalHeight" or "BoundHeight" => Assert.IsType<CellControl>(
					Assert.IsType<Microsoft.UI.Xaml.DataTemplate>(resources["CellTemplate"]).LoadContent()),
				"GroupHeader" => Assert.IsType<CellControl>(
					Assert.IsType<Microsoft.UI.Xaml.Controls.GroupStyle>(resources["ListViewGroup"]).HeaderTemplate.LoadContent()),
				_ => new CellControl { Height = 80 },
			};
			var templateHeight = templateKind switch
			{
				"GroupHeader" => double.NaN,
				"EqualLocalHeight" => 40,
				_ => 80,
			};
			row.DataContext = cell;
			handler.PlatformView.Content = row;
			await row.OnLoadedAsync();

			Assert.Equal(useDefault ? 40 : templateHeight, row.Height);
			if (templateKind == "Default")
			{
				// Simulate the old parent's delayed callback after the row is loaded again.
				Assert.True(row.IsLoaded);
				var staleUnload = Assert.IsAssignableFrom<System.Reflection.MethodInfo>(
					typeof(CellControl).GetMethod("OnUnloaded", System.Reflection.BindingFlags.Instance |
						System.Reflection.BindingFlags.NonPublic));
				staleUnload.Invoke(row, [row, null]);
			}
			var nativeHeight = new Microsoft.UI.Xaml.Controls.Border { Height = 80 };
			if (templateKind == "LocalHeight")
				row.Height = nativeHeight.Height;
			else if (templateKind == "EqualLocalHeight")
				row.Height = templateHeight;
			else if (templateKind == "BoundHeight")
				row.SetBinding(FrameworkElement.HeightProperty, new Binding
				{
					Source = nativeHeight,
					Path = new PropertyPath(nameof(nativeHeight.Height))
				});

			var tracksHeight = templateKind == "Default";
			// The cell's content template binds natively to the cell, and WinUI cannot marshal its
			// PropertyChanged notifications from a worker thread, so update the cell on the UI thread.
			cell.Height = 50;
			if (tracksHeight)
				await AssertionExtensions.AssertEventually(() => row.Height == 50);
			else
			{
				cell.Height = 55;
				Assert.Equal(templateHeight, row.Height);
			}

			var unloaded = row.OnUnloadedAsync();
			handler.PlatformView.Content = null;
			await unloaded;
			cell.Height = 60;
			handler.PlatformView.Content = row;
			await row.OnLoadedAsync();
			Assert.Equal(tracksHeight ? 60 : templateHeight, row.Height);
			if (templateKind == "BoundHeight")
			{
				Assert.NotNull(row.GetBindingExpression(FrameworkElement.HeightProperty));
				nativeHeight.Height = 90;
				Assert.Equal(90, row.Height);
			}
		});
	}

	[Fact]
	public async Task PublicBindingSourcesUseGeneratedCustomProperties()
	{
		await InvokeOnMainThreadAsync(() =>
		{
			var context = new Controls.Platform.ItemTemplateContext(null, "Item", new Button(), width: 42);
			Assert.Equal("Item", BindToText(context, nameof(context.Item)));
			Assert.Equal("42", BindToText(context, nameof(context.ItemWidth)));
			Assert.Equal("Page", BindToText(new ContentPage { Title = "Page" }, nameof(Page.Title)));
#pragma warning disable CS0618 // ImageCell is the legacy binding source under test.
			var cell = new ImageCell { AutomationId = "Cell", Text = "Text" };
			Assert.IsAssignableFrom<IBindableCustomPropertyImplementation>(cell);
			Assert.Equal("Cell", BindToText(cell, nameof(ImageCell.AutomationId)));
			Assert.Equal("Text", BindToText(cell, nameof(ImageCell.Text)));
#pragma warning restore CS0618
		});

		static string BindToText(object source, string path)
		{
			Assert.IsAssignableFrom<IBindableCustomPropertyImplementation>(source);
			var textBlock = new Microsoft.UI.Xaml.Controls.TextBlock();
			textBlock.SetBinding(Microsoft.UI.Xaml.Controls.TextBlock.TextProperty,
				new Microsoft.UI.Xaml.Data.Binding { Source = source, Path = new PropertyPath(path) });
			return textBlock.Text;
		}
	}

	[Theory]
	[InlineData("Mutate")]
	[InlineData("Replace")]
	[InlineData("Reassign")]
	[InlineData("Clear")]
	[InlineData("Unload")]
	[InlineData("StaleUnload")]
	[InlineData("ReentrantDispose")]
	public async Task MutableCellImagesCancelAndDisposeObsoleteLoads(string update)
	{
		var service = new CellImageService();
		EnsureHandlerCreated(builder =>
			builder.ConfigureImageSources(services => services.AddService<IFontImageSource>(_ => service)));
		var button = new Button { Text = "Image host" };

		await CreateHandlerAndAddToWindow<ButtonHandler>(button, async handler =>
		{
			var font = new FontImageSource { Glyph = "X", Parent = button };
			// The release callback changes a different property than the test's update. A same-property write would be
			// deferred by BindableObject until the update's handlers return, so it wouldn't start a load re-entrantly.
			if (update == "ReentrantDispose")
				service.Pending = Task.FromResult<IImageSourceServiceResult<WImageSource>?>(
					new ImageSourceServiceResult(new WriteableBitmap(12, 18), () => font.Size = 42));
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

			if (update == "StaleUnload")
			{
				AssertionExtensions.InvokeStaleObserverUnload(typeof(CellImage), image);
				Assert.Same(firstBitmap, image.Source);
				Assert.Equal(initialLoads, service.LoadCount);

				font.Glyph = "Y";
				Assert.Equal(initialLoads + 1, service.LoadCount);
				Assert.NotNull(image.Source);
				Assert.NotSame(firstBitmap, image.Source);
				return;
			}

			if (update == "ReentrantDispose")
			{
				var replacement = new ImageSourceServiceResult(new WriteableBitmap(37, 43));
				service.Pending = Task.FromResult<IImageSourceServiceResult<WImageSource>?>(replacement);
				font.Glyph = "Y";
				Assert.Equal(initialLoads + 1, service.LoadCount);
				Assert.Same(replacement.Value, image.Source);
				Assert.False(replacement.IsDisposed);

				service.Pending = null;
				font.Glyph = "Z";
				Assert.True(replacement.IsDisposed);
				return;
			}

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
				var unloaded = image.OnUnloadedAsync();
				handler.PlatformView.Content = null;
				await unloaded;
				Assert.False(image.IsLoaded);
				var loadsBeforeMutation = service.LoadCount;
				font.Glyph = "U";
				Assert.Equal(loadsBeforeMutation, service.LoadCount);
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

	[Fact]
	public async Task TemplateImagePreservesNativeSourceBindingDuringAndAfterLoad()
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

			var initialLoads = service.LoadCount;
			var completion = new TaskCompletionSource<IImageSourceServiceResult<WImageSource>?>();
			service.Pending = completion.Task;
			font.Glyph = "Y";
			Assert.Null(image.Source);
			Assert.Equal(initialLoads + 1, service.LoadCount);

			var native = new WImage { Source = new WriteableBitmap(32, 32) };
			image.SetBinding(WImage.SourceProperty, new Binding
			{
				Source = native,
				Path = new PropertyPath(nameof(native.Source))
			});
			var unused = new ImageSourceServiceResult(new WriteableBitmap(16, 16));
			completion.SetResult(unused);
			await AssertionExtensions.AssertEventually(() => unused.IsDisposed);
			Assert.Same(native.Source, image.Source);

			service.Pending = null;
			var unloaded = image.OnUnloadedAsync();
			handler.PlatformView.Content = null;
			await unloaded;
			handler.PlatformView.Content = content;
			await image.OnLoadedAsync();
			font.Glyph = "Z";
			Assert.Equal(initialLoads + 1, service.LoadCount);
			Assert.NotNull(image.GetBindingExpression(WImage.SourceProperty));
			native.Source = new WriteableBitmap(48, 48);
			Assert.Same(native.Source, image.Source);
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
