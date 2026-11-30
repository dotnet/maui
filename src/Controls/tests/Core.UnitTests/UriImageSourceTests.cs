using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using IOPath = System.IO.Path;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class UriImageSourceTests : BaseTestFixture
	{

		public UriImageSourceTests()
		{

			networkcalls = 0;
		}

		static Random rnd = new Random();
		static int networkcalls = 0;
		static async Task<Stream> GetStreamAsync(Uri uri, CancellationToken cancellationToken)
		{
			await Task.Delay(rnd.Next(30, 2000));
			if (cancellationToken.IsCancellationRequested)
				throw new TaskCanceledException();
			networkcalls++;
			return typeof(UriImageSourceTests).Assembly.GetManifestResourceStream(uri.LocalPath.Substring(1));
		}

		[Fact(Skip = "LoadImageFromStream")]
		public void LoadImageFromStream()
		{
			IStreamImageSource loader = new UriImageSource
			{
				Uri = new Uri("http://foo.com/Images/crimson.jpg"),
			};
			Stream s0 = loader.GetStreamAsync().Result;

			Assert.Equal(79109, s0.Length);
		}

		[Fact(Skip = "SecondCallLoadFromCache")]
		public void SecondCallLoadFromCache()
		{
			IStreamImageSource loader = new UriImageSource
			{
				Uri = new Uri("http://foo.com/Images/crimson.jpg"),
			};
			Assert.Equal(0, networkcalls);

			using (var s0 = loader.GetStreamAsync().Result)
			{
				Assert.Equal(79109, s0.Length);
				Assert.Equal(1, networkcalls);
			}

			using (var s1 = loader.GetStreamAsync().Result)
			{
				Assert.Equal(79109, s1.Length);
				Assert.Equal(1, networkcalls);
			}
		}

		[Fact(Skip = "DoNotKeepFailedRetrieveInCache")]
		public void DoNotKeepFailedRetrieveInCache()
		{
			IStreamImageSource loader = new UriImageSource
			{
				Uri = new Uri("http://foo.com/missing.png"),
			};
			Assert.Equal(0, networkcalls);

			var s0 = loader.GetStreamAsync().Result;
			Assert.Null(s0);
			Assert.Equal(1, networkcalls);

			var s1 = loader.GetStreamAsync().Result;
			Assert.Null(s1);
			Assert.Equal(2, networkcalls);
		}

		[Fact(Skip = "ConcurrentCallsOnSameUriAreQueued")]
		public void ConcurrentCallsOnSameUriAreQueued()
		{
			IStreamImageSource loader = new UriImageSource
			{
				Uri = new Uri("http://foo.com/Images/crimson.jpg"),
			};
			Assert.Equal(0, networkcalls);

			var t0 = loader.GetStreamAsync();
			var t1 = loader.GetStreamAsync();

			//var s0 = t0.Result;
			using (var s1 = t1.Result)
			{
				Assert.Equal(1, networkcalls);
				Assert.Equal(79109, s1.Length);
			}
		}

		[Fact]
		public async Task CancelCancelsTheLoadsOfTheImageSource()
		{
			var source = new UriImageSource { Uri = new Uri("https://example.com/image.png") };
			var other = new UriImageSource { Uri = new Uri("https://example.com/image.png") };
			var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
			Task<int> Load(CancellationToken token) => release.Task.WaitAsync(token);

			var load = ((ILoaderUriImageSource)source).RunLoadAsync(Load, CancellationToken.None);
			var otherLoad = ((ILoaderUriImageSource)other).RunLoadAsync(Load, CancellationToken.None);

			Assert.True(await source.Cancel());
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);

			// Other image sources, and later loads of this one, are not affected.
			var laterLoad = ((ILoaderUriImageSource)source).RunLoadAsync(Load, CancellationToken.None);
			release.SetResult(1);
			Assert.Equal(1, await otherLoad);
			Assert.Equal(1, await laterLoad);
			Assert.False(await source.Cancel());
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CancelReturnsTrueOnlyForLoadsWhoseResultIsNotUsed(bool fails)
		{
			for (var i = 0; i < 500; i++)
			{
				var source = new UriImageSource { Uri = new Uri("https://example.com/image.png") };
				var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
				var load = ((ILoaderUriImageSource)source).RunLoadAsync(token => release.Task.WaitAsync(token), CancellationToken.None);

				// The load finishes (or fails) while it is cancelled.
				if (fails)
					release.SetException(new InvalidOperationException());
				else
					release.SetResult(1);
				var cancelled = await source.Cancel();

				if (cancelled)
					await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);
				else if (fails)
					await Assert.ThrowsAsync<InvalidOperationException>(() => load);
				else
					Assert.Equal(1, await load);
			}
		}

		[Fact]
		public async Task LoadsOfTheSameImageSourceDoNotCancelEachOther()
		{
			var source = new UriImageSource { Uri = new Uri("https://example.com/image.png") };
			var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
			Task<int> Load(CancellationToken token) => release.Task.WaitAsync(token);

			var first = ((ILoaderUriImageSource)source).RunLoadAsync(Load, CancellationToken.None);
			var second = ((ILoaderUriImageSource)source).RunLoadAsync(Load, CancellationToken.None);
			release.SetResult(1);

			Assert.Equal(1, await first);
			Assert.Equal(1, await second);
		}

		[Fact]
		public void NullUriDoesNotCrash()
		{
			var loader = new UriImageSource();
			loader.Uri = null;
		}

		[Fact]
		public void MaxResponseContentBufferSizeDefaultsTo50MiB()
		{
			var originalValue = AppContext.GetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey);

			try
			{
				AppContext.SetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey, null);

				Assert.Equal(50 * 1024 * 1024, UriImageSource.GetMaxResponseContentBufferSize());
			}
			finally
			{
				AppContext.SetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey, originalValue);
			}
		}

		[Fact]
		public void MaxResponseContentBufferSizeCanBeConfigured()
		{
			var originalValue = AppContext.GetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey);

			try
			{
				foreach (var configuredValue in new object[] { 1024, 2048L, "4096" })
				{
					AppContext.SetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey, configuredValue);

					Assert.Equal(Convert.ToInt32(configuredValue), UriImageSource.GetMaxResponseContentBufferSize());
				}
			}
			finally
			{
				AppContext.SetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey, originalValue);
			}
		}

		[Theory]
		[InlineData(0)]
		[InlineData(-1)]
		[InlineData(2147483648L)]
		[InlineData("invalid")]
		public void MaxResponseContentBufferSizeRejectsInvalidValues(object configuredValue)
		{
			var originalValue = AppContext.GetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey);

			try
			{
				AppContext.SetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey, configuredValue);

				Assert.Throws<InvalidOperationException>(() => UriImageSource.GetMaxResponseContentBufferSize());
			}
			finally
			{
				AppContext.SetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey, originalValue);
			}
		}

		[Fact]
		public void UrlHashKeyAreTheSame()
		{
			var urlHash1 = Crc64.ComputeHashString("http://www.optipess.com/wp-content/uploads/2010/08/02_Bad-Comics6-10.png?a=bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbasdasdasdasdasasdasdasdasdasd");
			var urlHash2 = Crc64.ComputeHashString("http://www.optipess.com/wp-content/uploads/2010/08/02_Bad-Comics6-10.png?a=bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbasdasdasdasdasasdasdasdasdasd");
			Assert.True(urlHash1 == urlHash2);
		}

		[Fact]
		public void UrlHashKeyAreNotTheSame()
		{
			var urlHash1 = Crc64.ComputeHashString("http://www.optipess.com/wp-content/uploads/2010/08/02_Bad-Comics6-10.png?a=bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbasdasdasdasdasasdasdasdasdasd");
			var urlHash2 = Crc64.ComputeHashString("http://www.optipess.com/wp-content/uploads/2010/08/02_Bad-Comics6-10.png?a=bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbasdasdasdasdasasdasda");
			Assert.True(urlHash1 != urlHash2);
		}

	}
}
