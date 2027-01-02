#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;

#if IOS || MACCATALYST
using PlatformImage = UIKit.UIImage;
using PlatformView = UIKit.UIView;
#elif ANDROID
using PlatformImage = Android.Graphics.Drawables.Drawable;
using PlatformView = Android.Views.View;
#elif WINDOWS
using PlatformImage = Microsoft.UI.Xaml.Media.ImageSource;
using PlatformView = Microsoft.UI.Xaml.FrameworkElement;
#elif !PLATFORM || (!IOS && !ANDROID)
using PlatformImage = System.Object;
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui
{
	internal class ImageSourceServiceResultManager
	{
		sealed class Load
		{
			readonly object _lock = new();
			readonly CancellationTokenSource _cancellation = new();
			readonly CancellationToken _token;
			bool _cancellationRequested;
			bool _cancelling;
			bool _completed;
			bool _disposed;

			public Load()
			{
				_token = _cancellation.Token;
			}

			public CancellationToken Token => _token;

			public void Cancel()
			{
				lock (_lock)
				{
					if (_cancellationRequested || _completed || _disposed)
						return;

					_cancellationRequested = true;
					_cancelling = true;
				}

				try
				{
					_cancellation.Cancel();
				}
				finally
				{
					bool dispose;
					lock (_lock)
					{
						_cancelling = false;
						dispose = _completed && !_disposed;
						_disposed |= dispose;
					}

					if (dispose)
						_cancellation.Dispose();
				}
			}

			public void Complete()
			{
				bool dispose;
				lock (_lock)
				{
					if (_completed)
						return;

					_completed = true;
					dispose = !_cancelling && !_disposed;
					_disposed |= dispose;
				}

				if (dispose)
					_cancellation.Dispose();
			}
		}

		readonly object _lock = new();
		readonly Dictionary<CancellationToken, Load> _loads = new();
		Load? _sourceLoad;
		IDisposable? _sourceResult;
		readonly object _lock = new();

		public bool IsLoading
		{
			get
			{
				lock (_lock)
					return _sourceLoad is not null;
			}
		}

		public CancellationToken Token
		{
			get
			{
				lock (_lock)
					return _sourceLoad?.Token ?? default;
			}
		}

		public bool IsResolutionDependent { get; private set; }

		public float CurrentResolution { get; private set; } = 1.0f;

		public CancellationToken BeginLoad()
		{
			Load load = new();
			Load? previousLoad;
			IDisposable? previousResult;
			lock (_lock)
			{
				previousLoad = _sourceLoad;
				previousResult = _sourceResult;
				_sourceLoad = load;
				_sourceResult = null;
				_loads.Add(load.Token, load);
			}

			try
			{
				try
				{
					previousResult?.Dispose();
				}
				finally
				{
					previousLoad?.Cancel();
				}
			}
			catch
			{
				CompleteLoad(null, load.Token);
				throw;
			}

			return load.Token;
		}

		public void CompleteLoad<T>(
			IImageSourceServiceResult<T>? result,
			PlatformView uiContext,
			CancellationToken token)
		{
			bool isResolutionDependent = result?.IsResolutionDependent ?? false;
			float currentResolution = 1.0f;
#if IOS || MACCATALYST || WINDOWS
			if (result is not null)
				currentResolution = uiContext.GetDisplayDensity();
#endif

			CompleteLoad(result, token, isResolutionDependent, currentResolution);
		}

		public void CompleteLoad(IDisposable? result, CancellationToken token) =>
			CompleteLoad(result, token, false, 1.0f);

		void CompleteLoad(
			IDisposable? result,
			CancellationToken token,
			bool isResolutionDependent,
			float currentResolution)
		{
			Load? load = null;
			bool isCurrent = false;
			lock (_lock)
			{
				if (_loads.Remove(token, out load) &&
					ReferenceEquals(_sourceLoad, load))
				{
					isCurrent = true;
					_sourceLoad = null;
					if (result is not null)
						_sourceResult = result;
					IsResolutionDependent = isResolutionDependent;
					CurrentResolution = currentResolution;
				}
			}

			load?.Complete();

			if (!isCurrent)
				result?.Dispose();
		}

		public bool RequiresReload(PlatformView uiContext)
		{
			bool isResolutionDependent;
			float currentResolution;
			lock (_lock)
			{
				isResolutionDependent = IsResolutionDependent;
				currentResolution = CurrentResolution;
			}

			if (!isResolutionDependent)
				return false;

#if IOS || MACCATALYST || WINDOWS
			if (uiContext is not null)
			{
				var newResolution = uiContext.GetDisplayDensity();
				return currentResolution != newResolution;
			}
#endif

			return false;
		}

		/// <summary>
		/// Records the result of the load that is in progress as soon as its image is shown, so that a load that is
		/// started before it completes releases (or keeps) it.
		/// </summary>
		public bool TrySetResult(IDisposable result, CancellationToken token)
		{
			lock (_lock)
			{
				if (_sourceLoad?.Token != token)
					return false;

				_sourceResult = result;
				return true;
			}
		}

		/// <summary>
		/// Takes the result of the completed load, so that starting the next load does not release it.
		/// </summary>
		public IDisposable? DetachResult()
		{
			lock (_lock)
			{
				var result = _sourceResult;
				_sourceResult = null;
				return result;
			}
		}

		/// <summary>
		/// Replaces the result of the completed load with another image of the same source (for example decoded at a larger size).
		/// </summary>
		public void ReplaceResult(IDisposable result)
		{
			IDisposable? previous;
			lock (_lock)
			{
				previous = _sourceResult;
				_sourceResult = result;
			}
			previous?.Dispose();
		}

		public void Reset()
		{
			var token = BeginLoad();
			CompleteLoad(null, token);
		}
	}
}