#nullable disable
using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.Maui.Controls
{
	internal class StreamWrapper : Stream, IImageSourceCacheStream
	{
		readonly Stream _wrapped;
		readonly bool _canCache;
		readonly long? _expectedLength;
		readonly CancellationToken _cancellationToken;
		readonly HttpResponseOwner _responseOwner;
		int _remainingBytes;
		bool _atEnd;
		ArraySegment<byte> _prefix;
		IDisposable _additionalDisposable;

		public StreamWrapper(Stream wrapped)
			: this(wrapped, null)
		{
		}

		public StreamWrapper(Stream wrapped, IDisposable additionalDisposable)
			: this(wrapped, additionalDisposable, canCache: true, expectedLength: null, default)
		{
		}

		StreamWrapper(
			Stream wrapped,
			IDisposable additionalDisposable,
			bool canCache,
			long? expectedLength,
			CancellationToken cancellationToken,
			HttpResponseOwner responseOwner = null,
			int maxSize = 0)
		{
			if (wrapped == null)
				throw new ArgumentNullException(nameof(wrapped));

			_wrapped = wrapped;
			_additionalDisposable = additionalDisposable;
			_canCache = canCache;
			_expectedLength = expectedLength;
			_cancellationToken = cancellationToken;
			_responseOwner = responseOwner;
			_remainingBytes = maxSize;
		}

		public bool CanCache => _canCache;

		public long? ExpectedLength => _expectedLength;

		public override bool CanRead
		{
			get { return (_atEnd && _additionalDisposable is not null) || _wrapped.CanRead; }
		}

		public override bool CanSeek
		{
			get { return _wrapped.CanSeek; }
		}

		public override bool CanWrite
		{
			get { return _wrapped.CanWrite; }
		}

		public override long Length
		{
			get { return _wrapped.Length; }
		}

		public override long Position
		{
			get { return _wrapped.Position; }
			set { _wrapped.Position = value; }
		}

		public event EventHandler Disposed;

		public override void Flush()
		{
			_wrapped.Flush();
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			ThrowIfRequestStopped();
			try
			{
				if (count > 0 && _prefix.Count > 0)
					return ReadPrefix(buffer, offset, count);
				if (_atEnd)
					return 0;
				return CountNetworkBytes(_wrapped.Read(buffer, offset, LimitRead(count)), count);
			}
			catch (Exception ex) when (
				ex is IOException or ObjectDisposedException or OperationCanceledException)
			{
				ThrowIfRequestStopped();
				throw;
			}
		}

		public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
		{
			ThrowIfRequestStopped();
			cancellationToken.ThrowIfCancellationRequested();
			try
			{
				if (count > 0 && _prefix.Count > 0)
					return ReadPrefix(buffer, offset, count);
				if (_atEnd)
					return 0;
				return CountNetworkBytes(await _wrapped.ReadAsync(buffer, offset, LimitRead(count), cancellationToken).ConfigureAwait(false), count);
			}
			catch (Exception ex) when (
				ex is IOException or ObjectDisposedException or OperationCanceledException)
			{
				ThrowIfRequestStopped();
				throw;
			}
		}

		void ThrowIfRequestStopped()
		{
			_cancellationToken.ThrowIfCancellationRequested();
			if (_responseOwner?.TimedOut == true)
				throw new TimeoutException("Downloading the image response body timed out.");
		}

		int ReadPrefix(byte[] buffer, int offset, int count)
		{
			var copied = Math.Min(count, _prefix.Count);
			Array.Copy(_prefix.Array, _prefix.Offset, buffer, offset, copied);
			_prefix = new ArraySegment<byte>(_prefix.Array, _prefix.Offset + copied, _prefix.Count - copied);
			return copied;
		}

		int LimitRead(int count) => _responseOwner is null || count <= _remainingBytes
			? count
			: _remainingBytes + 1;

		int CountNetworkBytes(int count, int requested)
		{
			ThrowIfRequestStopped();
			if (_responseOwner is not null)
			{
				if (count > _remainingBytes)
				{
					_responseOwner.Dispose();
					throw new InvalidDataException("The image response exceeded the configured maximum download size.");
				}
				_remainingBytes -= count;
				if (count > 0)
					_responseOwner.ResetTimeout();
				else if (requested > 0)
				{
					_atEnd = true;
					_responseOwner.Dispose();
				}
			}
			return count;
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			return _wrapped.Seek(offset, origin);
		}

		public override void SetLength(long value)
		{
			_wrapped.SetLength(value);
		}

		public override void Write(byte[] buffer, int offset, int count)
		{
			_wrapped.Write(buffer, offset, count);
		}

		protected override void Dispose(bool disposing)
		{
			_wrapped.Dispose();
			_atEnd = false;
			_prefix = default;
			Disposed?.Invoke(this, EventArgs.Empty);
			_additionalDisposable?.Dispose();
			_additionalDisposable = null;

			base.Dispose(disposing);
		}

		public static async Task<Stream> GetStreamAsync(
			Uri uri,
			CancellationToken cancellationToken,
			HttpClient client,
			CancellationToken responseCancellationToken = default,
			TimeSpan? bodyTimeout = null)
		{
			HttpResponseMessage response = null;
			HttpResponseOwner owner = null;
			var hasSlot = false;
			var transferred = false;
			try
			{
				var maxSize = UriImageLoader.GetDefaultMaxDownloadSize();
				await UriImageLoader.SharedDownloadSlots.WaitAsync(cancellationToken).ConfigureAwait(false);
				hasSlot = true;
				response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
				if (!response.IsSuccessStatusCode)
					throw UriImageLoader.CreateHttpException(uri, response);

				var length = response.Content.Headers.ContentLength;
				if (length > maxSize)
					throw new InvalidDataException($"The image at '{uri}' exceeded the configured maximum download size.");

				owner = new HttpResponseOwner(response, responseCancellationToken, bodyTimeout ?? ImageLoadingOptions.DefaultRequestTimeout);
				hasSlot = false;
				var stream = await response.Content.ReadAsStreamAsync(owner.Token).ConfigureAwait(false);
				var wrapper = new StreamWrapper(
					stream,
					owner,
					canCache: CanReuseResponse(response),
					expectedLength: length,
					responseCancellationToken,
					owner,
					maxSize);

				if (UriImageLoader.IsNonImageMediaType(response.Content.Headers.ContentType?.MediaType))
				{
					// Replay the sniffed bytes to callers and to the disk cache.
					var prefix = new byte[12];
					var read = 0;
					while (read < prefix.Length)
					{
						var count = await wrapper.ReadAsync(prefix, read, prefix.Length - read, cancellationToken).ConfigureAwait(false);
						if (count == 0)
							break;
						read += count;
					}
					if (!UriImageLoader.HasImageSignature(prefix.AsSpan(0, read)))
						throw new InvalidDataException($"The response from '{uri}' was not an image.");
					wrapper._prefix = new ArraySegment<byte>(prefix, 0, read);
				}

				owner = null;
				response = null;
				transferred = true;
				return wrapper;
			}
			catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested && !responseCancellationToken.IsCancellationRequested)
			{
				throw new TimeoutException($"Downloading the image at '{uri}' timed out.", ex);
			}
			finally
			{
				if (owner is not null)
					owner.Dispose();
				else if (!transferred)
				{
					response?.Dispose();
					if (hasSlot)
						UriImageLoader.SharedDownloadSlots.Release();
				}
			}
		}

		static bool CanReuseResponse(HttpResponseMessage response)
		{
			var headers = response.Headers;
			var cacheControl = headers.CacheControl;
			if (cacheControl is { NoStore: true } or { NoCache: true })
				return false;

			if (cacheControl?.MaxAge is { } maxAge)
				return maxAge > (headers.Age ?? TimeSpan.Zero);

			if (cacheControl is null)
			{
				foreach (var directive in headers.Pragma)
				{
					if (string.Equals(directive.Name, "no-cache", StringComparison.OrdinalIgnoreCase))
						return false;
				}
			}

			return response.Content.Headers.Expires is not { } expires || expires > DateTimeOffset.UtcNow;
		}

		sealed class HttpResponseOwner : IDisposable
		{
			readonly HttpResponseMessage _response;
			readonly CancellationTokenSource _deadline;
			readonly CancellationToken _userToken;
			readonly TimeSpan _timeout;
			readonly CancellationTokenRegistration _cancellationRegistration;
			int _disposed;
			int _ownershipReleased;

			public HttpResponseOwner(HttpResponseMessage response, CancellationToken cancellationToken, TimeSpan timeout)
			{
				_response = response;
				_userToken = cancellationToken;
				_timeout = timeout;
				_deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				_deadline.CancelAfter(timeout);
				_cancellationRegistration = _deadline.Token.Register(
					static state => ((HttpResponseOwner)state).DisposeResources(),
					this);
			}

			public CancellationToken Token => _deadline.Token;
			public bool TimedOut => _deadline.IsCancellationRequested && !_userToken.IsCancellationRequested;
			public void ResetTimeout() => _deadline.CancelAfter(_timeout);

			public void Dispose()
			{
				if (Interlocked.Exchange(ref _ownershipReleased, 1) != 0)
					return;
				_cancellationRegistration.Dispose();
				_deadline.Dispose();
				DisposeResources();
			}

			void DisposeResources()
			{
				if (Interlocked.Exchange(ref _disposed, 1) != 0)
					return;

				_response.Dispose();
				UriImageLoader.SharedDownloadSlots.Release();
			}
		}
	}
}