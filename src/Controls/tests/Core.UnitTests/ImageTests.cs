using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class ImageTests : BaseTestFixture
	{
		[Fact]
		public void TestSizing()
		{
			var image = new Image { Source = ImageSource.FromFile("File.png"), Handler = new SizedHandler() };

			var result = image.Measure(double.PositiveInfinity, double.PositiveInfinity, MeasureFlags.None);

			Assert.Equal(100, result.Request.Width);
			Assert.Equal(20, result.Request.Height);
		}

		[Fact]
		public void TestAspectSizingWithConstrainedHeight()
		{
			var image = new Image { Source = ImageSource.FromFile("File.png"), Handler = new SizedHandler() };

			var result = image.Measure(double.PositiveInfinity, 10, MeasureFlags.None);

			Assert.Equal(50, result.Request.Width);
			Assert.Equal(10, result.Request.Height);
		}

		[Fact]
		public void TestAspectSizingWithConstrainedWidth()
		{
			var image = new Image { Source = ImageSource.FromFile("File.png"), Handler = new SizedHandler() };

			var result = image.Measure(25, double.PositiveInfinity, MeasureFlags.None);

			Assert.Equal(25, result.Request.Width);
			Assert.Equal(5, result.Request.Height);
		}

		[Fact]
		public void TestAspectFillSizingWithConstrainedHeight()
		{
			var image = new Image { Source = ImageSource.FromFile("File.png"), Handler = new SizedHandler() };

			image.Aspect = Aspect.AspectFill;
			var result = image.Measure(double.PositiveInfinity, 10, MeasureFlags.None);

			Assert.Equal(50, result.Request.Width);
			Assert.Equal(10, result.Request.Height);
		}

		[Fact]
		public void TestAspectFillSizingWithConstrainedWidth()
		{
			var image = new Image { Source = ImageSource.FromFile("File.png"), Handler = new SizedHandler() };

			image.Aspect = Aspect.AspectFill;
			var result = image.Measure(25, double.PositiveInfinity, MeasureFlags.None);

			Assert.Equal(25, result.Request.Width);
			Assert.Equal(5, result.Request.Height);
		}

		[Fact]
		public void TestFillSizingWithConstrainedHeight()
		{
			var image = new Image { Source = ImageSource.FromFile("File.png"), Handler = new SizedHandler() };

			image.Aspect = Aspect.AspectFill;
			var result = image.Measure(double.PositiveInfinity, 10, MeasureFlags.None);

			Assert.Equal(50, result.Request.Width);
			Assert.Equal(10, result.Request.Height);
		}

		[Fact]
		public void TestFillSizingWithConstrainedWidth()
		{
			var image = new Image { Source = ImageSource.FromFile("File.png"), Handler = new SizedHandler() };

			image.Aspect = Aspect.AspectFill;
			var result = image.Measure(25, double.PositiveInfinity, MeasureFlags.None);

			Assert.Equal(25, result.Request.Width);
			Assert.Equal(5, result.Request.Height);
		}

		[Fact]
		public void TestSizeChanged()
		{
			var image = new Image { Source = "File0.png" };
			Assert.Equal("File0.png", ((FileImageSource)image.Source).File);

			var preferredSizeChanged = false;
			image.MeasureInvalidated += (sender, args) => preferredSizeChanged = true;

			image.Source = "File1.png";
			Assert.Equal("File1.png", ((FileImageSource)image.Source).File);
			Assert.True(preferredSizeChanged);
		}

		[Fact]
		public void SourceChangeDoesNotTriggerResizeWhenWidthAndHeightExplicit()
		{
			var image = new Image
			{
				Source = "File0.png",
				WidthRequest = 20,
				HeightRequest = 20
			};

			int preferredSizeChanged = 0;
			image.MeasureInvalidated += (sender, args) => preferredSizeChanged++;

			image.Source = "File1.png";

			Assert.Equal("File1.png", ((FileImageSource)image.Source).File);
			Assert.Equal(0, preferredSizeChanged);
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public void SourceChangeTriggersResizeWhenExplicitButLayoutAlignmentIsNotFill(bool setHorizontalCenter, bool setVerticalCenter)
		{
			var image = new Image
			{
				Source = "File0.png",
				WidthRequest = 20,
				HeightRequest = 20
			};

			if (setHorizontalCenter)
				image.HorizontalOptions = LayoutOptions.Center;

			if (setVerticalCenter)
				image.VerticalOptions = LayoutOptions.Center;

			int preferredSizeChanged = 0;
			image.MeasureInvalidated += (sender, args) => preferredSizeChanged++;

			image.Source = "File1.png";

			Assert.Equal("File1.png", ((FileImageSource)image.Source).File);
			Assert.Equal(1, preferredSizeChanged);
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public void SourceChangeTriggersResizeWhenWidthOrHeightIsImplicit(bool setWidth, bool setHeight)
		{
			var image = new Image { Source = "File0.png" };

			if (setWidth)
				image.WidthRequest = 20;

			if (setHeight)
				image.HeightRequest = 20;

			int preferredSizeChanged = 0;
			image.MeasureInvalidated += (sender, args) => preferredSizeChanged++;

			image.Source = "File1.png";

			Assert.Equal("File1.png", ((FileImageSource)image.Source).File);
			Assert.Equal(1, preferredSizeChanged);
		}

		[Fact]
		public void TestSource()
		{
			var image = new Image();

			Assert.Null(image.Source);

			bool signaled = false;
			image.PropertyChanged += (sender, e) =>
			{
				if (e.PropertyName == "Source")
					signaled = true;
			};

			var source = ImageSource.FromFile("File.png");
			image.Source = source;

			Assert.Equal(source, image.Source);
			Assert.True(signaled);
		}

		[Fact]
		public void TestSourceDoubleSet()
		{
			var image = new Image { Source = ImageSource.FromFile("File.png") };

			bool signaled = false;
			image.PropertyChanged += (sender, e) =>
			{
				if (e.PropertyName == "Source")
					signaled = true;
			};

			image.Source = image.Source;

			Assert.False(signaled);
		}

		[Fact]
		public void TestFileImageSourceChanged()
		{
			var source = (FileImageSource)ImageSource.FromFile("File.png");

			bool signaled = false;
			source.SourceChanged += (sender, e) =>
			{
				signaled = true;
			};

			source.File = "Other.png";
			Assert.Equal("Other.png", source.File);

			Assert.True(signaled);
		}

		[Fact]
		public void SharedSourceNotifiesInSubscriptionOrderAndDetachesOnReplacement()
		{
			var source = new FileImageSource { File = "first.png" };
			var notifications = new List<string>();
			EventHandler directHandler = (_, _) => notifications.Add("source");
			source.SourceChanged += directHandler;
			var first = new Image { Source = source };
			var second = new Image { Source = source };
			first.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Image.Source))
					notifications.Add("first");
			};
			second.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Image.Source))
					notifications.Add("second");
			};

			source.File = "second.png";
			Assert.Equal(new[] { "source", "first", "second" }, notifications);

			first.Source = new FileImageSource { File = "replacement.png" };
			notifications.Clear();
			source.File = "third.png";
			Assert.Equal(new[] { "source", "second" }, notifications);
			GC.KeepAlive(directHandler);
			GC.KeepAlive(first);
			GC.KeepAlive(second);
		}

		[Fact]
		public void SourceNotifiesImageBeforeLaterSubscriptions()
		{
			var source = new FileImageSource { File = "first.png" };
			var notifications = new List<string>();
			var first = new Image { Source = source };
			first.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Image.Source))
					notifications.Add("first");
			};
			EventHandler directHandler = (_, _) => notifications.Add("source");
			source.SourceChanged += directHandler;
			var second = new Image { Source = source };
			second.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Image.Source))
					notifications.Add("second");
			};

			source.File = "second.png";
			Assert.Equal(new[] { "first", "source", "second" }, notifications);

			source.SourceChanged -= directHandler;
			first.Source = null;
			notifications.Clear();
			source.File = "third.png";
			Assert.Equal(new[] { "second" }, notifications);
			GC.KeepAlive(first);
			GC.KeepAlive(second);
		}

		[Fact]
		public void SourceNotifiesEarlierHandlerBeforeImageAddedLater()
		{
			var source = new FileImageSource { File = "first.png" };
			var notifications = new List<string>();
			var first = new Image { Source = source };
			first.Source = null;
			source.SourceChanged += (_, _) => notifications.Add("source");
			var second = new Image { Source = source };
			second.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Image.Source))
					notifications.Add("second");
			};

			source.File = "second.png";
			Assert.Equal(new[] { "source", "second" }, notifications);
			GC.KeepAlive(second);
		}

		[Fact]
		public void TestFileImageSourcePropertiesChangedTriggerResize()
		{
			var source = new FileImageSource();
			var image = new Image { Source = source };
			bool fired = false;
			image.MeasureInvalidated += (sender, e) => fired = true;
			Assert.Null(source.File);
			source.File = "foo.png";
			Assert.NotNull(source.File);
			Assert.True(fired);
		}

		[Fact]
		public void FileImageSourcePropertiesChangedDoesNotTriggerResizeWhenWidthAndHeightExplicit()
		{
			var source = new FileImageSource();
			var image = new Image
			{
				Source = source,
				WidthRequest = 20,
				HeightRequest = 20
			};
			bool fired = false;
			image.MeasureInvalidated += (sender, e) => fired = true;

			Assert.Null(source.File);
			source.File = "foo.png";

			Assert.NotNull(source.File);
			Assert.False(fired);
		}

		[Fact]
		public void TestStreamImageSourcePropertiesChangedTriggerResize()
		{
			var source = new StreamImageSource();
			var image = new Image { Source = source };
			bool fired = false;
			image.MeasureInvalidated += (sender, e) => fired = true;
			Assert.Null(source.Stream);
			source.Stream = token => Task.FromResult<Stream>(null);
			Assert.NotNull(source.Stream);
			Assert.True(fired);
		}

		[Fact]
		public void StreamImageSourcePropertiesChangedDoesNotTriggerResizeWhenWidthAndHeightExplicit()
		{
			var source = new StreamImageSource();
			var image = new Image
			{
				Source = source,
				WidthRequest = 20,
				HeightRequest = 20
			};
			bool fired = false;
			image.MeasureInvalidated += (sender, e) => fired = true;

			Assert.Null(source.Stream);
			source.Stream = token => Task.FromResult<Stream>(null);

			Assert.NotNull(source.Stream);
			Assert.False(fired);
		}

		[Fact]
		public void TestImageSourceToNullCancelsLoading()
		{
			var cancelled = false;

			var image = new Image();
			var mockImageRenderer = new MockImageRenderer(image);
			var loader = new StreamImageSource { Stream = GetStreamAsync };

			image.Source = loader;
			Assert.True(image.IsLoading);

			image.Source = null;
			mockImageRenderer.CompletionSource.Task.Wait();
			Assert.False(image.IsLoading);
			Assert.True(cancelled);

			async Task<Stream> GetStreamAsync(CancellationToken cancellationToken)
			{
				try
				{
					await Task.Delay(5000, cancellationToken);
				}
				catch (TaskCanceledException)
				{
					cancelled = true;
					throw;
				}

				if (cancellationToken.IsCancellationRequested)
				{
					cancelled = true;
					throw new TaskCanceledException();
				}

				return typeof(ImageTests).Assembly.GetManifestResourceStream("dummy");
			}
		}

		class MockImageRenderer
		{
			public MockImageRenderer(Image element)
			{
				Element = element;
				Element.PropertyChanged += (sender, e) =>
				{
					if (e.PropertyName == nameof(Image.Source))
						Load();
				};
			}

			public Image Element { get; set; }

			public TaskCompletionSource<bool> CompletionSource { get; private set; } = new TaskCompletionSource<bool>();

			public async void Load()
			{
				if (initialLoad && Element.Source != null)
				{
					initialLoad = false;
					var controller = (IImageController)Element;
					try
					{
						controller.SetIsLoading(true);
						await ((IStreamImageSource)Element.Source).GetStreamAsync();
					}
					catch (OperationCanceledException)
					{
						// this is expected
					}
					finally
					{
						controller.SetIsLoading(false);
						CompletionSource.SetResult(true);
					}
				}
			}

			bool initialLoad = true;
		}

		[Fact]
		public void LoadingStateFollowsLoadingEvents()
		{
			var image = new Image { Source = "https://example.com/image.png" };
			var events = (IImageSourcePartEvents)image;
			var loaded = 0;
			ImageFailedEventArgs failed = null;
			image.ImageLoaded += (_, _) => loaded++;
			image.ImageFailed += (_, e) => failed = e;

			Assert.Equal(ImageLoadingState.Idle, image.LoadingState);

			events.LoadingStarted();
			Assert.Equal(ImageLoadingState.Loading, image.LoadingState);

			events.LoadingCompleted(true);
			Assert.Equal(ImageLoadingState.Loaded, image.LoadingState);
			Assert.Equal(1, loaded);

			var exception = new InvalidOperationException("boom");
			events.LoadingStarted();
			events.LoadingFailed(exception);
			Assert.Equal(ImageLoadingState.Failed, image.LoadingState);
			Assert.Same(exception, failed.Exception);
			Assert.Equal(1, loaded);
		}

		[Fact]
		public void CancelledLoadsDoNotChangeLoadingState()
		{
			var image = new Image { Source = "https://example.com/image.png" };
			var events = (IImageSourcePartEvents)image;
			var loaded = 0;
			image.ImageLoaded += (_, _) => loaded++;

			// The newer load started before the older one reported that it was replaced.
			events.LoadingStarted();
			events.LoadingStarted();
			events.LoadingCompleted(false);

			Assert.Equal(ImageLoadingState.Loading, image.LoadingState);
			Assert.Equal(0, loaded);
		}

		[Fact]
		public void ClearingSourceResetsLoadingState()
		{
			var image = new Image { Source = "https://example.com/image.png" };
			((IImageSourcePartEvents)image).LoadingStarted();
			((IImageSourcePartEvents)image).LoadingFailed(new InvalidOperationException());

			image.Source = null;

			Assert.Equal(ImageLoadingState.Idle, image.LoadingState);
		}

		[Fact]
		public void RemovingHandlerWhileLoadingResetsLoadingState()
		{
			var image = new Image { Source = "https://example.com/image.png", Handler = new SizedHandler() };
			((IImageSourcePartEvents)image).LoadingStarted();

			image.Handler = null;

			Assert.Equal(ImageLoadingState.Idle, image.LoadingState);
		}

		[Fact]
		public void ReloadLoadsTheSourceAgain()
		{
			var sourceMapped = 0;
			var mapper = new PropertyMapper<IImage, IImageHandler>(ImageHandler.Mapper)
			{
				[nameof(IImage.Source)] = (_, _) => sourceMapped++,
			};
			var image = new Image { Source = "https://example.com/image.png", Handler = new SizedHandler(mapper) };
			sourceMapped = 0;

			image.Reload();

			Assert.Equal(1, sourceMapped);
		}

		[Fact]
		public void SettingErrorSourceAfterAFailureDoesNotReload()
		{
			var sourceMapped = 0;
			var mapper = new PropertyMapper<IImage, IImageHandler>(ImageHandler.Mapper)
			{
				[nameof(IImage.Source)] = (_, _) => sourceMapped++,
			};
			var image = new Image { Source = "https://example.com/image.png", Handler = new SizedHandler(mapper) };
			sourceMapped = 0;

			// For example from an ImageFailed handler: must not start another download (and possibly another failure).
			((IImageSourcePartEvents)image).LoadingFailed(new InvalidOperationException());
			image.ErrorSource = "error.png";

			Assert.Equal(0, sourceMapped);
		}

		[Fact]
		public void FallbackSourcesInheritTheBindingContext()
		{
			var context = new object();
			var image = new Image { PlaceholderSource = new FontImageSource(), ErrorSource = new FontImageSource() };

			image.BindingContext = context;
			Assert.Same(context, image.PlaceholderSource.BindingContext);
			Assert.Same(context, image.ErrorSource.BindingContext);

			image.ErrorSource = new FontImageSource();
			Assert.Same(context, image.ErrorSource.BindingContext);
		}

		[Fact]
		public void FallbackSourcesAreExposedToHandlers()
		{
			var image = new Image { PlaceholderSource = "placeholder.png", ErrorSource = "error.png", KeepPreviousImageWhileLoading = true };
			var fallbacks = (IImageSourcePartFallbacks)image;

			Assert.Same(image.PlaceholderSource, fallbacks.PlaceholderSource);
			Assert.Same(image.ErrorSource, fallbacks.ErrorSource);
			Assert.True(fallbacks.KeepPreviousImageWhileLoading);
			Assert.Equal("placeholder.png", ((FileImageSource)image.PlaceholderSource).File);
		}

		class SizedHandler : ImageHandler
		{
			Size _size;

			public SizedHandler(Size size) => _size = size;

			public SizedHandler() => _size = new(100, 20);

			public SizedHandler(IPropertyMapper mapper)
				: base(mapper) => _size = new(100, 20);

			protected override object CreatePlatformView() => new();

			public override Size GetDesiredSize(double widthConstraint, double heightConstraint) => _size;
		}
	}
}
