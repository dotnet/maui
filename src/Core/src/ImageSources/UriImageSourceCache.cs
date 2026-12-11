#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui
{
	internal static class UriImageSourceCache
	{
		const string CacheFolderName = "MauiUriImageStreams";
		internal const long MaxCacheSize = 100 * 1024 * 1024;
		internal const long MaxCacheEntrySize = 25 * 1024 * 1024;
		internal const long MaxTemporaryCacheSize = 25 * 1024 * 1024;
		static readonly object s_locksSync = new();
		static readonly Dictionary<string, CacheLock> s_locks = new();
		static readonly object s_trimSync = new();
		static readonly object s_temporaryCacheSync = new();
		static readonly ConcurrentDictionary<string, CacheDirectory> s_cacheDirectories = new(StringComparer.Ordinal);
		static long s_temporaryCacheSize;

		public static async Task<Stream?> GetStreamAsync(
			Uri uri,
			TimeSpan cacheValidity,
			Func<CancellationToken, Task<Stream?>> download,
			Action<Exception> cacheError,
			CancellationToken cancellationToken)
		{
			if (cacheValidity <= TimeSpan.Zero)
				return await download(cancellationToken).ConfigureAwait(false);

			string cacheDirectory;
			try
			{
				cacheDirectory = FileSystem.CacheDirectory;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotImplementedException or NotSupportedException)
			{
				cacheError(ex);
				return await download(cancellationToken).ConfigureAwait(false);
			}

			return await GetStreamAsync(uri, cacheValidity, download, cacheDirectory, cancellationToken, cacheError).ConfigureAwait(false);
		}

		internal static async Task<Stream?> GetStreamAsync(
			Uri uri,
			TimeSpan cacheValidity,
			Func<CancellationToken, Task<Stream?>> download,
			string cacheDirectory,
			CancellationToken cancellationToken,
			Action<Exception>? cacheError = null,
			long maxCacheEntrySize = MaxCacheEntrySize,
			Func<string, FileStream>? createTemporaryFile = null)
		{
			if (cacheValidity <= TimeSpan.Zero)
				return await download(cancellationToken).ConfigureAwait(false);

			var cachePath = GetCachePath(uri, cacheDirectory);
			using var cacheLock = await AcquireLockAsync(cachePath, cancellationToken).ConfigureAwait(false);

			var cached = TryOpenCachedFile(cachePath, cacheValidity, cacheError);
			var cache = s_cacheDirectories.GetOrAdd(cacheDirectory, static (directory, state) =>
				new CacheDirectory(directory, state.cachePath, state.cacheError), (cachePath, cacheError));
			var startupTrim = cache.StartupTrim.Value;
			if (cached is not null)
				return cached;

			// Startup cleanup must finish before a miss can create a temporary file.
			if (!startupTrim.IsCompletedSuccessfully)
				await startupTrim.WaitAsync(cancellationToken).ConfigureAwait(false);

			string? temporaryPath;
			try
			{
				var directory = Path.GetDirectoryName(cachePath)!;
				Directory.CreateDirectory(directory);
				temporaryPath = Path.Combine(directory, $".{Path.GetFileName(cachePath)}.{Guid.NewGuid():N}.tmp");
			}
			catch (IOException ex)
			{
				cacheError?.Invoke(ex);
				return await download(cancellationToken).ConfigureAwait(false);
			}
			catch (UnauthorizedAccessException ex)
			{
				cacheError?.Invoke(ex);
				return await download(cancellationToken).ConfigureAwait(false);
			}

			var (downloaded, isExpired) = await DownloadOrOpenExpiredAsync().ConfigureAwait(false);
			if (isExpired)
				return downloaded;

			if (downloaded is null || !downloaded.CanRead)
			{
				downloaded?.Dispose();
				return null;
			}

			if (downloaded is IImageSourceCacheStream { CanCache: false })
			{
				cache.Delete(cachePath, cacheError);
				return downloaded;
			}

			if (downloaded is IImageSourceCacheStream { ExpectedLength: long contentLength } &&
				contentLength > maxCacheEntrySize)
			{
				return downloaded;
			}

			var cacheFileCreated = false;
			try
			{
				TemporaryCacheReservation? reservation = new();
				try
				{
					CopyResult copyResult = default;
					var cacheStream = createTemporaryFile?.Invoke(temporaryPath) ?? CreateTemporaryFile(temporaryPath);
					cacheFileCreated = true;
					try
					{
						copyResult = await CopyToCacheAsync(
							downloaded,
							cacheStream,
							maxCacheEntrySize,
							reservation,
							cacheError,
							cancellationToken).ConfigureAwait(false);
					}
					finally
					{
						try
						{
							cacheStream.Dispose();
						}
						catch (Exception ex) when (copyResult.Overflow is not null && ex is (IOException or UnauthorizedAccessException))
						{
							// The replay path checks the known-good prefix before using it.
							cancellationToken.ThrowIfCancellationRequested();
							cacheError?.Invoke(ex);
						}
					}

					if (copyResult.Overflow is not null)
					{
						var temporaryStream = new TemporaryAndNetworkStream(
							temporaryPath,
							copyResult.FileBytes,
							copyResult.Overflow,
							downloaded,
							reservation,
							cacheError);
						temporaryPath = null;
						reservation = null;
						return temporaryStream;
					}

					if (copyResult.FileBytes == 0)
						throw new ResponseReadException(new IOException("The image response body was empty."));

					downloaded.Dispose();
					downloaded = null;
					FileStream completedStream;
					bool needsTrim;
					var published = false;
					try
					{
						completedStream = cache.Publish(temporaryPath, cachePath, copyResult.FileBytes, cacheError, out published, out needsTrim);
					}
					catch (Exception ex) when (!published && ex is (IOException or UnauthorizedAccessException))
					{
						cacheError?.Invoke(ex);
						var temporaryStream = new TemporaryFileStream(OpenCacheFile(temporaryPath), temporaryPath, reservation, cacheError);
						temporaryPath = null;
						reservation = null;
						return temporaryStream;
					}

					temporaryPath = null;
					cacheLock.Dispose();
					try
					{
						if (needsTrim)
							await Task.Run(() => cache.TrimIfNeeded(cachePath, cacheError)).ConfigureAwait(false);
						return completedStream;
					}
					catch
					{
						completedStream.Dispose();
						throw;
					}
				}
				finally
				{
					if (temporaryPath is not null)
						TryDelete(new FileInfo(temporaryPath), cacheError);
					reservation?.Dispose();
				}
			}
			catch (IOException ex)
			{
				// A cache failure must not prevent a successfully downloaded image from loading.
				cacheError?.Invoke(ex);
				if (!cacheFileCreated)
					return downloaded;

				downloaded?.Dispose();
			}
			catch (UnauthorizedAccessException ex)
			{
				// A cache failure must not prevent a successfully downloaded image from loading.
				cacheError?.Invoke(ex);
				if (!cacheFileCreated)
					return downloaded;

				downloaded?.Dispose();
			}
			catch (ResponseReadException ex)
			{
				downloaded?.Dispose();
				if (UriImageLoader.IsTransient(ex.Cause, cancellationToken) &&
					TryOpenCachedFile(cachePath, TimeSpan.MaxValue, cacheError) is { } stale)
				{
					cacheError?.Invoke(ex.Cause);
					return stale;
				}

				cancellationToken.ThrowIfCancellationRequested();
				ExceptionDispatchInfo.Throw(ex.Cause);
				throw;
			}
			catch
			{
				downloaded?.Dispose();
				throw;
			}

			var (fallback, _) = await DownloadOrOpenExpiredAsync().ConfigureAwait(false);
			return fallback;

			async Task<(Stream? Stream, bool IsExpired)> DownloadOrOpenExpiredAsync()
			{
				try
				{
					return (await download(cancellationToken).ConfigureAwait(false), false);
				}
				catch (Exception ex) when (UriImageLoader.IsPermanentHttpFailure(ex))
				{
					cache.Delete(cachePath, cacheError);
					throw;
				}
				catch (Exception ex) when (UriImageLoader.IsTransient(ex, cancellationToken))
				{
					var stale = TryOpenCachedFile(cachePath, TimeSpan.MaxValue, cacheError);
					if (stale is null)
						throw;
					cacheError?.Invoke(ex);
					return (stale, true);
				}
			}
		}

		internal static string GetCachePath(Uri uri, string cacheDirectory)
		{
			byte[] hash;
			using (var sha256 = SHA256.Create())
				hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(uri.AbsoluteUri));

			var key = string.Concat(hash.Select(value => value.ToString("x2")));
			return Path.Combine(cacheDirectory, "com.microsoft.maui", CacheFolderName, key);
		}

		static bool IsCacheValid(string cachePath, TimeSpan cacheValidity)
		{
			if (cacheValidity <= TimeSpan.Zero)
				return false;

			if (!File.Exists(cachePath))
				return false;

			if (new FileInfo(cachePath).Length == 0)
				return false;

			return cacheValidity == TimeSpan.MaxValue ||
				DateTime.UtcNow - File.GetLastWriteTimeUtc(cachePath) < cacheValidity;
		}

		static FileStream? TryOpenCachedFile(string cachePath, TimeSpan cacheValidity, Action<Exception>? cacheError)
		{
			try
			{
				if (!IsCacheValid(cachePath, cacheValidity))
					return null;

				File.SetLastAccessTimeUtc(cachePath, DateTime.UtcNow);
				return OpenCacheFile(cachePath);
			}
			catch (IOException ex)
			{
				cacheError?.Invoke(ex);
				return null;
			}
			catch (UnauthorizedAccessException ex)
			{
				cacheError?.Invoke(ex);
				return null;
			}
		}

		static FileStream OpenCacheFile(string cachePath) =>
			new(cachePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

		// Disable write buffering so a failed write cannot invalidate earlier successful writes.
		static FileStream CreateTemporaryFile(string path) =>
			new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1, useAsync: true);

		static async Task<CopyResult> CopyToCacheAsync(
			Stream source,
			Stream destination,
			long maxCacheEntrySize,
			TemporaryCacheReservation reservation,
			Action<Exception>? cacheError,
			CancellationToken cancellationToken)
		{
			var buffer = new byte[81920];
			long fileBytes = 0;
			while (true)
			{
				int bytesRead;
				try
				{
					bytesRead = await source.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false);
				}
				catch (Exception ex) when (ex is IOException || UriImageLoader.IsTransient(ex, cancellationToken))
				{
					throw new ResponseReadException(ex);
				}

				if (bytesRead == 0)
					return new CopyResult(fileBytes, Overflow: null);

				if (fileBytes + bytesRead > maxCacheEntrySize || !reservation.TryReserve(bytesRead))
					return new CopyResult(fileBytes, buffer.AsSpan(0, bytesRead).ToArray());

				try
				{
					await destination.WriteAsync(buffer, 0, bytesRead, cancellationToken).ConfigureAwait(false);
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
				{
					cancellationToken.ThrowIfCancellationRequested();
					cacheError?.Invoke(ex);
					// Ignore any bytes the failed write may have appended; replay the entire chunk from memory.
					return new CopyResult(fileBytes, buffer.AsSpan(0, bytesRead).ToArray());
				}
				fileBytes += bytesRead;
			}
		}

		sealed class ResponseReadException(Exception cause) : Exception(cause.Message, cause)
		{
			public Exception Cause { get; } = cause;
		}

		internal static void TrimCache(
			string cacheDirectory,
			long maxCacheSize,
			string? protectedPath,
			Action<Exception>? cacheError = null,
			bool removeAllTemporaryFiles = false) =>
			ScanAndTrimCache(cacheDirectory, maxCacheSize, protectedPath, cacheError, removeAllTemporaryFiles);

		static long? ScanAndTrimCache(
			string cacheDirectory,
			long maxCacheSize,
			string? protectedPath,
			Action<Exception>? cacheError,
			bool removeAllTemporaryFiles = false)
		{
			var directory = Path.Combine(cacheDirectory, "com.microsoft.maui", CacheFolderName);
			lock (s_trimSync)
			{
				try
				{
					if (!Directory.Exists(directory))
						return 0;

					var files = new List<FileInfo>();
					long totalSize = 0;
					foreach (var file in new DirectoryInfo(directory).EnumerateFiles())
					{
						if (file.Name.EndsWith(".tmp", StringComparison.Ordinal))
						{
							if (removeAllTemporaryFiles)
								TryDelete(file, cacheError);
							continue;
						}

						files.Add(file);
						totalSize += file.Length;
					}

					if (totalSize <= maxCacheSize)
						return totalSize;

					files.Sort(static (left, right) => left.LastAccessTimeUtc.CompareTo(right.LastAccessTimeUtc));
					foreach (var file in files)
					{
						if (totalSize <= maxCacheSize)
							break;

						if (string.Equals(file.FullName, protectedPath, StringComparison.Ordinal))
							continue;

						var length = file.Length;
						if (TryDelete(file, cacheError))
							totalSize -= length;
					}

					return totalSize;
				}

				catch (IOException ex)
				{
					cacheError?.Invoke(ex);
				}
				catch (UnauthorizedAccessException ex)
				{
					cacheError?.Invoke(ex);
				}
			}

			return null;
		}

		sealed class CacheDirectory
		{
			readonly string _directory;
			readonly object _sync = new();
			long? _size;

			public CacheDirectory(string directory, string protectedPath, Action<Exception>? cacheError)
			{
				_directory = directory;
				StartupTrim = new Lazy<Task>(() => Task.Run(() =>
				{
					lock (_sync)
						_size = ScanAndTrimCache(_directory, MaxCacheSize, protectedPath, cacheError, removeAllTemporaryFiles: true);
				}));
			}

			public Lazy<Task> StartupTrim { get; }

			public FileStream Publish(string temporaryPath, string cachePath, long length, Action<Exception>? cacheError, out bool published, out bool needsTrim)
			{
				published = false;
				lock (_sync)
				{
					var previousSize = GetSize(new FileInfo(cachePath), cacheError);
					File.Move(temporaryPath, cachePath, overwrite: true);
					published = true;
					_size += length - previousSize;
					needsTrim = _size is null or > MaxCacheSize;
					return OpenCacheFile(cachePath);
				}
			}

			public void Delete(string cachePath, Action<Exception>? cacheError)
			{
				lock (_sync)
				{
					var file = new FileInfo(cachePath);
					var previousSize = GetSize(file, cacheError);
					if (TryDelete(file, cacheError))
						_size -= previousSize;
				}
			}

			public void TrimIfNeeded(string protectedPath, Action<Exception>? cacheError)
			{
				lock (_sync)
				{
					if (_size is null or > MaxCacheSize)
						_size = ScanAndTrimCache(_directory, MaxCacheSize, protectedPath, cacheError);
				}
			}

			static long? GetSize(FileInfo file, Action<Exception>? cacheError)
			{
				try
				{
					return file.Exists ? file.Length : 0;
				}
				catch (FileNotFoundException)
				{
					return 0;
				}
				catch (DirectoryNotFoundException)
				{
					return 0;
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
				{
					cacheError?.Invoke(ex);
					return null;
				}
			}
		}

		static bool TryDelete(FileInfo file, Action<Exception>? cacheError)
		{
			try
			{
				file.Delete();
				return true;
			}
			catch (IOException ex)
			{
				cacheError?.Invoke(ex);
				return false;
			}
			catch (UnauthorizedAccessException ex)
			{
				cacheError?.Invoke(ex);
				return false;
			}
		}

		static async Task<IDisposable> AcquireLockAsync(string key, CancellationToken cancellationToken)
		{
			CacheLock cacheLock;
			lock (s_locksSync)
			{
				if (!s_locks.TryGetValue(key, out cacheLock!))
				{
					cacheLock = new CacheLock();
					s_locks.Add(key, cacheLock);
				}

				cacheLock.ReferenceCount++;
			}

			try
			{
				await cacheLock.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
				return new LockReleaser(key, cacheLock);
			}
			catch
			{
				ReleaseReference(key, cacheLock, releaseSemaphore: false);
				throw;
			}
		}

		static void ReleaseReference(string key, CacheLock cacheLock, bool releaseSemaphore)
		{
			if (releaseSemaphore)
				cacheLock.Semaphore.Release();

			lock (s_locksSync)
			{
				cacheLock.ReferenceCount--;
				if (cacheLock.ReferenceCount == 0)
					s_locks.Remove(key);
			}
		}

		sealed class CacheLock
		{
			public int ReferenceCount { get; set; }

			public SemaphoreSlim Semaphore { get; } = new(1, 1);
		}

		sealed class LockReleaser : IDisposable
		{
			readonly string _key;
			readonly CacheLock _cacheLock;
			bool _disposed;

			public LockReleaser(string key, CacheLock cacheLock)
			{
				_key = key;
				_cacheLock = cacheLock;
			}

			public void Dispose()
			{
				if (_disposed)
					return;

				_disposed = true;
				ReleaseReference(_key, _cacheLock, releaseSemaphore: true);
			}
		}

		readonly record struct CopyResult(long FileBytes, byte[]? Overflow);

		sealed class TemporaryAndNetworkStream : Stream
		{
			readonly FileStream? _fileStream;
			readonly MemoryStream _overflowStream;
			readonly Stream _networkStream;
			readonly TemporaryFileLease _lease;
			readonly Action<Exception>? _cacheError;
			long _fileBytesRemaining;
			int _currentStream;

			public TemporaryAndNetworkStream(string path, long fileBytes, byte[] overflow, Stream networkStream, TemporaryCacheReservation reservation, Action<Exception>? cacheError)
			{
				if (fileBytes > 0)
				{
					if (new FileInfo(path).Length < fileBytes)
						throw new IOException("The temporary image cache lost part of the response.");
					_fileStream = OpenCacheFile(path);
				}
				_fileBytesRemaining = fileBytes;
				_overflowStream = new MemoryStream(overflow, writable: false);
				_networkStream = networkStream;
				_lease = new TemporaryFileLease(path, reservation);
				_cacheError = cacheError;
			}

			public override bool CanRead => true;
			public override bool CanSeek => false;
			public override bool CanWrite => false;
			public override long Length => throw new NotSupportedException();
			public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
			public override void Flush() { }

			public override int Read(byte[] buffer, int offset, int count)
			{
				ValidateBufferArguments(buffer, offset, count);
				if (count == 0)
					return 0;

				if (_fileBytesRemaining > 0)
					return AdvanceFileRead(_fileStream!.Read(buffer, offset, (int)Math.Min(count, _fileBytesRemaining)));

				while (_currentStream < 2)
				{
					var bytesRead = GetCurrentStream().Read(buffer, offset, count);
					if (bytesRead != 0)
						return bytesRead;

					_currentStream++;
				}

				return 0;
			}

			public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
			{
				ValidateBufferArguments(buffer, offset, count);
				if (count == 0)
					return 0;

				if (_fileBytesRemaining > 0)
				{
					var bytesRead = await _fileStream!.ReadAsync(buffer, offset, (int)Math.Min(count, _fileBytesRemaining), cancellationToken).ConfigureAwait(false);
					return AdvanceFileRead(bytesRead);
				}

				while (_currentStream < 2)
				{
					var bytesRead = await GetCurrentStream().ReadAsync(buffer, offset, count, cancellationToken).ConfigureAwait(false);
					if (bytesRead != 0)
						return bytesRead;

					_currentStream++;
				}

				return 0;
			}

			int AdvanceFileRead(int bytesRead)
			{
				if (bytesRead == 0)
					throw new IOException("The temporary image cache lost part of the response.");
				_fileBytesRemaining -= bytesRead;
				return bytesRead;
			}

			Stream GetCurrentStream() => _currentStream == 0 ? _overflowStream : _networkStream;

			public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
			public override void SetLength(long value) => throw new NotSupportedException();
			public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

			protected override void Dispose(bool disposing)
			{
				if (disposing)
				{
					try
					{
						_fileStream?.Dispose();
						_overflowStream.Dispose();
						_networkStream.Dispose();
					}
					finally
					{
						_lease.Dispose(_cacheError);
					}
				}

				base.Dispose(disposing);
			}
		}

		sealed class TemporaryFileStream : Stream
		{
			readonly Stream _stream;
			readonly TemporaryFileLease _lease;
			readonly Action<Exception>? _cacheError;

			public TemporaryFileStream(Stream stream, string path, TemporaryCacheReservation reservation, Action<Exception>? cacheError)
			{
				_stream = stream;
				_lease = new TemporaryFileLease(path, reservation);
				_cacheError = cacheError;
			}

			public override bool CanRead => _stream.CanRead;
			public override bool CanSeek => _stream.CanSeek;
			public override bool CanWrite => false;
			public override long Length => _stream.Length;
			public override long Position { get => _stream.Position; set => _stream.Position = value; }
			public override void Flush() => _stream.Flush();
			public override int Read(byte[] buffer, int offset, int count) => _stream.Read(buffer, offset, count);
			public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
				_stream.ReadAsync(buffer, offset, count, cancellationToken);
			public override long Seek(long offset, SeekOrigin origin) => _stream.Seek(offset, origin);
			public override void SetLength(long value) => throw new NotSupportedException();
			public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

			protected override void Dispose(bool disposing)
			{
				if (disposing)
				{
					try
					{
						_stream.Dispose();
					}
					finally
					{
						_lease.Dispose(_cacheError);
					}
				}

				base.Dispose(disposing);
			}
		}

		// Only transferred files need a finalizer. It does not retain the caller's stream or error callback.
		sealed class TemporaryFileLease(string path, TemporaryCacheReservation reservation)
		{
			string? _path = path;

			~TemporaryFileLease() => Release(cacheError: null);

			public void Dispose(Action<Exception>? cacheError)
			{
				try
				{
					Release(cacheError);
				}
				finally
				{
					GC.SuppressFinalize(this);
				}
			}

			void Release(Action<Exception>? cacheError)
			{
				var path = Interlocked.Exchange(ref _path, null);
				if (path is null)
					return;

				try
				{
					TryDelete(new FileInfo(path), cacheError);
				}
				finally
				{
					reservation.Dispose();
				}
			}
		}

		sealed class TemporaryCacheReservation : IDisposable
		{
			long _bytes;

			public bool TryReserve(int bytes)
			{
				lock (s_temporaryCacheSync)
				{
					if (s_temporaryCacheSize + bytes > MaxTemporaryCacheSize)
						return false;

					s_temporaryCacheSize += bytes;
					_bytes += bytes;
					return true;
				}
			}

			public void Dispose()
			{
				lock (s_temporaryCacheSync)
				{
					s_temporaryCacheSize -= _bytes;
					_bytes = 0;
				}
			}
		}
	}
}
