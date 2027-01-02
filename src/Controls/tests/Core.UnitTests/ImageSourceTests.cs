using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class ImageSourceTests : BaseTestFixture
	{
		[Fact]
		public void SharedFontImageSourceBoundsCollectedSubscriptions()
		{
			var source = new FontImageSource { Glyph = "x" };
			for (int batch = 0; batch < 6; batch++)
			{
				var references = CreateImageSubscribers(source);
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();

				Assert.All(references, reference => Assert.False(reference.IsAlive));
				Assert.InRange(GetSubscriptionCount(source), 1, 64);
			}

			GC.KeepAlive(source);
		}

		static int GetSubscriptionCount(ImageSource source)
		{
			var managerField = typeof(ImageSource).GetField("_weakEventManager", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(managerField);
			var manager = Assert.IsType<WeakEventManager>(managerField.GetValue(source));
			var subscriptionsField = typeof(WeakEventManager).GetField("_eventHandlers", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(subscriptionsField);
			var subscriptions = Assert.IsAssignableFrom<IDictionary>(subscriptionsField.GetValue(manager));
			return subscriptions.Values.Cast<IList>().Sum(list => list.Count);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference[] CreateImageSubscribers(FontImageSource source)
		{
			var subscribers = new Element[16];
			var references = new WeakReference[subscribers.Length];
			for (int i = 0; i < subscribers.Length; i++)
			{
				subscribers[i] = new Image { Source = source };
				references[i] = new WeakReference(subscribers[i]);
			}

			GC.KeepAlive(subscribers);
			return references;
		}

		[Fact]
		public void TestConstructors()
		{
			var filesource = new FileImageSource { File = "File.png" };
			Assert.Equal("File.png", filesource.File);

			Func<CancellationToken, Task<Stream>> stream = token => new Task<Stream>(() => new FileStream("Foo", System.IO.FileMode.Open), token);
			var streamsource = new StreamImageSource { Stream = stream };
			Assert.Equal(stream, streamsource.Stream);
		}

		[Fact]
		public void TestHelpers()
		{
			var imagesource = ImageSource.FromFile("File.png");
			Assert.IsType<FileImageSource>(imagesource);
			Assert.Equal("File.png", ((FileImageSource)imagesource).File);

			Func<Stream> stream = () => new System.IO.FileStream("Foo", System.IO.FileMode.Open);
			var streamsource = ImageSource.FromStream(stream);
			Assert.IsType<StreamImageSource>(streamsource);

			var urisource = ImageSource.FromUri(new Uri("http://xamarin.com/img.png"));
			Assert.IsType<UriImageSource>(urisource);
			Assert.Equal("http://xamarin.com/img.png", ((UriImageSource)(urisource)).Uri.AbsoluteUri);
		}

		[Fact]
		public void TestImplicitFileConversion()
		{
			var image = new Image { Source = "File.png" };
			Assert.True(image.Source != null);
			Assert.IsType<FileImageSource>(image.Source);
			Assert.Equal("File.png", ((FileImageSource)(image.Source)).File);
		}

		[Fact]
		public void TestImplicitStringConversionWhenNull()
		{
			string s = null;
			var sut = (ImageSource)s;
			Assert.IsType<FileImageSource>(sut);
			Assert.Null(((FileImageSource)sut).File);
		}

		[Fact]
		public void TestImplicitUriConversion()
		{
			var image = new Image { Source = new Uri("http://xamarin.com/img.png") };
			Assert.True(image.Source != null);
			Assert.IsType<UriImageSource>(image.Source);
			Assert.Equal("http://xamarin.com/img.png", ((UriImageSource)(image.Source)).Uri.AbsoluteUri);
		}

		[Fact]
		public void TestImplicitStringUriConversion()
		{
			var image = new Image { Source = "http://xamarin.com/img.png" };
			Assert.True(image.Source != null);
			Assert.IsType<UriImageSource>(image.Source);
			Assert.Equal("http://xamarin.com/img.png", ((UriImageSource)(image.Source)).Uri.AbsoluteUri);
		}

		[Fact]
		public void TestImplicitUriConversionWhenNull()
		{
			Uri u = null;
			var sut = (ImageSource)u;
			Assert.Null(sut);
		}

		[Fact]
		public void TestSetStringValue()
		{
			var image = new Image();
			image.SetValue(Image.SourceProperty, "foo.png");
			Assert.NotNull(image.Source);
			Assert.IsType<FileImageSource>(image.Source);
			Assert.Equal("foo.png", ((FileImageSource)(image.Source)).File);
		}

		[Fact]
		public void TextBindToStringValue()
		{
			var image = new Image();
			image.SetBinding(Image.SourceProperty, ".");
			Assert.Null(image.Source);
			image.BindingContext = "foo.png";
			Assert.NotNull(image.Source);
			Assert.IsType<FileImageSource>(image.Source);
			Assert.Equal("foo.png", ((FileImageSource)(image.Source)).File);
		}

		[Fact]
		public void TextBindToStringUriValue()
		{
			var image = new Image();
			image.SetBinding(Image.SourceProperty, ".");
			Assert.Null(image.Source);
			image.BindingContext = "http://xamarin.com/img.png";
			Assert.NotNull(image.Source);
			Assert.IsType<UriImageSource>(image.Source);
			Assert.Equal("http://xamarin.com/img.png", ((UriImageSource)(image.Source)).Uri.AbsoluteUri);
		}

		[Fact]
		public void TextBindToUriValue()
		{
			var image = new Image();
			image.SetBinding(Image.SourceProperty, ".");
			Assert.Null(image.Source);
			image.BindingContext = new Uri("http://xamarin.com/img.png");
			Assert.NotNull(image.Source);
			Assert.IsType<UriImageSource>(image.Source);
			Assert.Equal("http://xamarin.com/img.png", ((UriImageSource)(image.Source)).Uri.AbsoluteUri);
		}

		[Theory]
		[InlineData("foo.png", false)]
		[InlineData("images/foo.png", false)]
		[InlineData("/var/images/foo.png", false)]
		[InlineData("\\\\server\\share\\foo.png", false)]
		[InlineData("C:\\images\\foo.png", false)]
		[InlineData("file:///var/images/foo.png", false)]
		[InlineData("a%3Afoo.png", false)]
		[InlineData("", false)]
		[InlineData("http://xamarin.com/img.png", true)]
		[InlineData(" https://xamarin.com/img.png", true)]
		[InlineData("ms-appx:///foo.png", true)]
		public void StringConversionClassifiesFilesAndUris(string value, bool isUri)
		{
			var converted = (ImageSource)new ImageSourceConverter().ConvertFromInvariantString(value);
			ImageSource implicitConversion = value;

			foreach (var source in new[] { converted, implicitConversion })
			{
				if (isUri)
				{
					Assert.Equal(new Uri(value), Assert.IsType<UriImageSource>(source).Uri);
				}
				else
				{
					Assert.Equal(value, Assert.IsType<FileImageSource>(source).File);
				}
			}
		}

		class MockImageSource : ImageSource
		{
		}

		[Fact]
		public void TestBindingContextPropagation()
		{
			var context = new object();
			var image = new Image();
			image.BindingContext = context;
			var source = new MockImageSource();
			image.Source = source;
			Assert.Same(context, source.BindingContext);

			image = new Image();
			source = new MockImageSource();
			image.Source = source;
			image.BindingContext = context;
			Assert.Same(context, source.BindingContext);
		}

		record GlyphRow(string Glyph, Microsoft.Maui.Graphics.Color Color);

		static FontImageSource CreateBoundFontImageSource()
		{
			var source = new FontImageSource();
			source.SetBinding(FontImageSource.GlyphProperty, nameof(GlyphRow.Glyph));
			source.SetBinding(FontImageSource.ColorProperty, nameof(GlyphRow.Color));
			return source;
		}

		[Fact]
		public void ImageRaisesOneSourceChangeWhenSeveralSourceBindingsChangeTogether()
		{
			var source = CreateBoundFontImageSource();
			var image = new Image { Source = source, BindingContext = new GlyphRow("a", Microsoft.Maui.Graphics.Colors.Red) };
			var observed = new List<(string, Microsoft.Maui.Graphics.Color)>();
			image.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == Image.SourceProperty.PropertyName)
					observed.Add((source.Glyph, source.Color));
			};

			image.BindingContext = new GlyphRow("b", Microsoft.Maui.Graphics.Colors.Blue);

			Assert.Equal([("b", Microsoft.Maui.Graphics.Colors.Blue)], observed);

			// Changes outside a binding context change are still raised immediately and individually.
			observed.Clear();
			source.Color = Microsoft.Maui.Graphics.Colors.Green;
			source.Glyph = "c";

			Assert.Equal([("b", Microsoft.Maui.Graphics.Colors.Green), ("c", Microsoft.Maui.Graphics.Colors.Green)], observed);
		}

		[Fact]
		public void ButtonRaisesOneImageSourceChangeWhenSeveralSourceBindingsChangeTogether()
		{
			var source = CreateBoundFontImageSource();
			var button = new Button { ImageSource = source, BindingContext = new GlyphRow("a", Microsoft.Maui.Graphics.Colors.Red) };
			var count = 0;
			button.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == Button.ImageSourceProperty.PropertyName)
					count++;
			};

			button.BindingContext = new GlyphRow("b", Microsoft.Maui.Graphics.Colors.Blue);

			Assert.Equal(1, count);
			Assert.Equal("b", source.Glyph);
			Assert.Equal(Microsoft.Maui.Graphics.Colors.Blue, source.Color);
		}

		[Fact]
		public void ImplicitCastOnAbsolutePathsShouldCreateAFileImageSource()
		{
			var path = "/private/var/mobile/Containers/Data/Application/B1E5AB19-F815-4B4A-AB97-BD4571D53743/Documents/temp/IMG_20140603_150614_preview.jpg";
			var image = new Image { Source = path };
			Assert.IsType<FileImageSource>(image.Source);
		}

		[Fact]
		public async Task CancelCompletes()
		{
			var imageSource = new StreamImageSource
			{
				Stream = _ => Task.FromResult<Stream>(new MemoryStream())
			};
			await ((IStreamImageSource)imageSource).GetStreamAsync();
			await imageSource.Cancel(); // This should complete!
		}

		[Fact]
		public async Task OlderLoadCompletionDoesNotDropCurrentCancellation()
		{
			var started = new[]
			{
				new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
				new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
				new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
			};
			var release = new[]
			{
				new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
				new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
				new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
			};
			var loadCount = 0;
			var tokens = new CancellationToken[3];

			var imageSource = new StreamImageSource
			{
				Stream = async token =>
				{
					var index = Interlocked.Increment(ref loadCount) - 1;
					tokens[index] = token;
					started[index].TrySetResult();
					await release[index].Task;

					return new MemoryStream();
				}
			};

			Task<Stream> firstLoad = null;
			Task<Stream> secondLoad = null;
			Task<Stream> thirdLoad = null;
			try
			{
				firstLoad = ((IStreamImageSource)imageSource).GetStreamAsync();
				await started[0].Task.WaitAsync(TimeSpan.FromSeconds(5));

				secondLoad = ((IStreamImageSource)imageSource).GetStreamAsync();
				await started[1].Task.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.True(tokens[0].IsCancellationRequested);

				release[0].TrySetResult();
				(await firstLoad).Dispose();

				thirdLoad = ((IStreamImageSource)imageSource).GetStreamAsync();
				await started[2].Task.WaitAsync(TimeSpan.FromSeconds(5));

				Assert.True(tokens[1].IsCancellationRequested);
				Assert.False(tokens[2].IsCancellationRequested);

				release[1].TrySetResult();
				release[2].TrySetResult();

				(await secondLoad).Dispose();
				(await thirdLoad).Dispose();
			}
			finally
			{
				foreach (var gate in release)
					gate.TrySetResult();
			}
		}

		[Fact]
		public async Task CompletedLoadUnregistersCancellationCallback()
		{
			using var userCancellation = new CancellationTokenSource();
			var load = await CompleteLoadAndGetLoad(userCancellation.Token);
			using var replacementCancellation = new CancellationTokenSource();

			var loadType = load.GetType();
			SetLoadField(load, loadType, "_cancellation", replacementCancellation);
			SetLoadField(load, loadType, "_cancellationRequested", false);
			SetLoadField(load, loadType, "_completed", false);
			SetLoadField(load, loadType, "_disposed", false);

			userCancellation.Cancel();

			Assert.False(replacementCancellation.IsCancellationRequested);
		}

		static void SetLoadField(object load, Type loadType, string name, object value)
		{
			try
			{
				loadType
					.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
					.SetValue(load, value);
			}
			catch (FieldAccessException exception)
			{
				throw new InvalidOperationException(
					$"Could not prepare the {name} registration probe.",
					exception);
			}
		}

		static async Task<object> CompleteLoadAndGetLoad(CancellationToken cancellationToken)
		{
			var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var imageSource = new StreamImageSource
			{
				Stream = async token =>
				{
					await release.Task;
					return new MemoryStream();
				}
			};

			var load = ((IStreamImageSource)imageSource).GetStreamAsync(cancellationToken);
			var imageSourceLoad = GetImageSourceLoad(imageSource);
			Assert.NotNull(imageSourceLoad);
			release.SetResult();
			(await load).Dispose();

			return imageSourceLoad;
		}

		[Fact]
		public async Task FailedLoadReleasesCancellationSource()
		{
			var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			CancellationTokenSource cancellation = null;
			StreamImageSource imageSource = null;
			imageSource = new StreamImageSource
			{
				Stream = async _ =>
				{
					cancellation = GetCancellationSource(imageSource);
					started.TrySetResult();
					await release.Task;
					throw new InvalidOperationException("load failed");
				}
			};

			var load = ((IStreamImageSource)imageSource).GetStreamAsync();
			await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
			release.TrySetResult();

			await Assert.ThrowsAsync<InvalidOperationException>(() => load);
			Assert.Throws<ObjectDisposedException>(() => cancellation.Token);
		}

		static CancellationTokenSource GetCancellationSource(ImageSource imageSource)
		{
			var load = GetImageSourceLoad(imageSource);
			return (CancellationTokenSource)load
				.GetType()
				.GetField("_cancellation", BindingFlags.Instance | BindingFlags.NonPublic)
				.GetValue(load);
		}

		static object GetImageSourceLoad(ImageSource imageSource) =>
			typeof(ImageSource)
				.GetField("_load", BindingFlags.Instance | BindingFlags.NonPublic)
				.GetValue(imageSource);

		[Fact]
		public void SettingNewImageeSourceClearsParentOnOldImageSource()
		{
			var image = new Image { Source = "File.png" };
			var imageSource = image.Source;
			Assert.Equal(image, imageSource.Parent);
			image.Source = "File2.png";
			Assert.Null(imageSource.Parent);
			Assert.Equal(image, image.Source.Parent);
		}
	}
}