#nullable disable
using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.Maui.Controls
{
	/// <summary>Abstract class whose implementors load images from files, URIs, or streams.</summary>
	[System.ComponentModel.TypeConverter(typeof(ImageSourceConverter))]
	public abstract partial class ImageSource : Element
	{
		readonly object _loadLock = new();
		ImageSourceLoad _load;

		private protected sealed class ImageSourceLoad
		{
			readonly object _lock = new();
			readonly CancellationTokenSource _cancellation = new();
			readonly CancellationToken _token;
			TaskCompletionSource<bool> _cancellationCompletion;
			bool _cancellationRequested;
			bool _cancelling;
			bool _completed;
			bool _disposed;

			public ImageSourceLoad()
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

			public Task<bool> CancelAndWait()
			{
				TaskCompletionSource<bool> completion;
				lock (_lock)
				{
					if (_completed)
						return Task.FromResult(false);

					completion = _cancellationCompletion;
					if (completion is not null)
						return completion.Task;

					_cancellationCompletion = completion =
						new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				}

				Cancel();
				return Task.FromResult(false);
			}

			public void Complete(bool cancelled)
			{
				TaskCompletionSource<bool> completion;
				bool dispose;
				lock (_lock)
				{
					if (_completed)
						return;

					_completed = true;
					completion = _cancellationCompletion;
					dispose = !_cancelling && !_disposed;
					_disposed |= dispose;
				}

				completion?.TrySetResult(cancelled);
				if (dispose)
					_cancellation.Dispose();
			}
		}

		WeakEventManager _weakEventManager;

		// The only subscriber of SourceChanged, while there is no other: an image source usually belongs to one image, and a
		// weak reference is much smaller than a WeakEventManager. Any other subscription moves it to the manager first, which
		// keeps the subscriptions in order.
		WeakReference<IImageElement> _imageElement;

		static readonly Action<object, object, object> s_onImageElementSourceChanged =
			static (target, sender, args) => ((IImageElement)target).OnImageSourceSourceChanged(sender, (EventArgs)args);

		internal void AddImageElementSourceChanged(IImageElement subscriber)
		{
			if (_imageElement is null && _weakEventManager is null)
			{
				_imageElement = new WeakReference<IImageElement>(subscriber);
				return;
			}

			GetWeakEventManager().AddWeakEventHandler(nameof(SourceChanged), subscriber, s_onImageElementSourceChanged);
		}

		internal void RemoveImageElementSourceChanged(IImageElement subscriber)
		{
			if (_imageElement is not null)
			{
				if (!_imageElement.TryGetTarget(out var current) || ReferenceEquals(current, subscriber))
					_imageElement = null;
				return;
			}

			_weakEventManager?.RemoveWeakEventHandler(nameof(SourceChanged), subscriber, s_onImageElementSourceChanged);
		}

		WeakEventManager GetWeakEventManager()
		{
			_weakEventManager ??= new();
			if (_imageElement is not null)
			{
				if (_imageElement.TryGetTarget(out var subscriber))
					_weakEventManager.AddWeakEventHandler(nameof(SourceChanged), subscriber, s_onImageElementSourceChanged);
				_imageElement = null;
			}

			return _weakEventManager;
		}

		// Created on first use: most image sources never get an implicit style.
		internal MergedStyle _mergedStyle;

		internal MergedStyle MergedStyle => _mergedStyle ??= new MergedStyle(this);

		// Some consumers supply an inherited context without parenting the source.
		internal interface IBindingContextConsumer { }

		internal bool HasBindingContextConsumer => _weakEventManager.HasSubscriber<IBindingContextConsumer>(nameof(SourceChanged));

		WeakReference<Element> _bindingContextOwner;

		internal Element BindingContextOwner
		{
			get => _bindingContextOwner is not null && _bindingContextOwner.TryGetTarget(out var owner) ? owner : null;
			set => _bindingContextOwner = value is null ? null : new WeakReference<Element>(value);
		}

		protected ImageSource()
		{
			MergedStyle.RegisterImplicitStyles(this);
		}

		/// <summary>
		/// Forces unapply and reapply of the current merged style.
		/// This method is intended for infrastructure use (e.g., Hot Reload) and should not be used in application code.
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void InvalidateStyle() => _mergedStyle?.Reapply();

		/// <summary>Gets a value indicating whether this image source is empty.</summary>
		public virtual bool IsEmpty => false;

		public static bool IsNullOrEmpty(ImageSource imageSource) =>
			imageSource == null || imageSource.IsEmpty;

		internal bool IsLoading
		{
			get { return Volatile.Read(ref _load) != null; }
		}

		/// <summary>Cancels the pending image load operation, if any.</summary>
		/// <returns>A task that returns <see langword="true"/> if the cancel succeeded.</returns>
		public virtual Task<bool> Cancel()
		{
			var load = Volatile.Read(ref _load);
			if (load == null)
				return Task.FromResult(false);

			return load.CancelAndWait();
		}

		/// <summary>Creates an <see cref="ImageSource"/> from the specified file path.</summary>
		/// <param name="file">The path to the image file.</param>
		/// <returns>A <see cref="FileImageSource"/> for the specified file.</returns>
		public static ImageSource FromFile(string file)
		{
			return new FileImageSource { File = file };
		}

		/// <summary>Creates an <see cref="ImageSource"/> from an embedded resource in the assembly containing the specified type.</summary>
		/// <param name="resource">The name of the embedded resource.</param>
		/// <param name="resolvingType">A type whose assembly contains the resource.</param>
		/// <returns>A <see cref="StreamImageSource"/> for the embedded resource.</returns>
		public static ImageSource FromResource(string resource, Type resolvingType)
		{
			return FromResource(resource, resolvingType.Assembly);
		}

		/// <summary>Creates an <see cref="ImageSource"/> from an embedded resource in the specified assembly.</summary>
		/// <param name="resource">The name of the embedded resource.</param>
		/// <param name="sourceAssembly">The assembly containing the resource, or <see langword="null"/> to use the calling assembly.</param>
		/// <returns>A <see cref="StreamImageSource"/> for the embedded resource.</returns>
		public static ImageSource FromResource(string resource, Assembly sourceAssembly = null)
		{
			sourceAssembly = sourceAssembly ?? Assembly.GetCallingAssembly();

			return FromStream(() => sourceAssembly.GetManifestResourceStream(resource));
		}

		/// <summary>Creates an <see cref="ImageSource"/> from a stream factory function.</summary>
		/// <param name="stream">A factory function that returns a stream containing the image data.</param>
		/// <returns>A <see cref="StreamImageSource"/> for the stream.</returns>
		public static ImageSource FromStream(Func<Stream> stream)
		{
			return new StreamImageSource { Stream = token => Task.Run(stream, token) };
		}

		/// <summary>Creates an <see cref="ImageSource"/> from an async stream factory function.</summary>
		/// <param name="stream">A cancellable async factory function that returns a stream containing the image data.</param>
		/// <returns>A <see cref="StreamImageSource"/> for the stream.</returns>
		public static ImageSource FromStream(Func<CancellationToken, Task<Stream>> stream)
		{
			return new StreamImageSource { Stream = stream };
		}

		/// <summary>Creates an <see cref="ImageSource"/> from an absolute URI.</summary>
		/// <param name="uri">The absolute URI of the image.</param>
		/// <returns>A <see cref="UriImageSource"/> for the URI.</returns>
		public static ImageSource FromUri(Uri uri)
		{
			if (!uri.IsAbsoluteUri)
				throw new ArgumentException("uri is relative");
			return new UriImageSource { Uri = uri };
		}

		public static implicit operator ImageSource(string source)
		{
			return FromFileOrUri(source);
		}

		// Absolute URIs always contain a scheme delimiter. Skipping Uri.TryCreate for plain
		// file names avoids allocating the UriFormatException it creates internally on failure.
		// Strings without ':' can only parse as implicit file paths, which are loaded as files anyway.
		internal static ImageSource FromFileOrUri(string source)
		{
			if (source is not null && source.IndexOf(':', StringComparison.Ordinal) >= 0
				&& Uri.TryCreate(source, UriKind.Absolute, out Uri uri) && uri.Scheme != "file")
			{
				return FromUri(uri);
			}

			return FromFile(source);
		}

		public static implicit operator ImageSource(Uri uri)
		{
			if (uri == null)
				return null;

			if (!uri.IsAbsoluteUri)
				throw new ArgumentException("uri is relative");
			return FromUri(uri);
		}

		private protected Task OnLoadingCompleted(ImageSourceLoad load, bool cancelled)
		{
			lock (_loadLock)
			{
				if (ReferenceEquals(_load, load))
					_load = null;
			}

			load.Complete(cancelled);
			return Task.CompletedTask;
		}

		private protected Task<ImageSourceLoad> OnLoadingStarted()
		{
			var load = new ImageSourceLoad();
			ImageSourceLoad previous;
			lock (_loadLock)
			{
				previous = _load;
				_load = load;
			}

			previous?.Cancel();
			return Task.FromResult(load);
		}

		private protected void CancelLoading()
		{
			Volatile.Read(ref _load)?.Cancel();
		}

		protected void OnSourceChanged()
		{
			if (_sourceChangeDeferrals > 0)
			{
				_hasDeferredSourceChange = true;
				return;
			}

			if (_imageElement is not null)
			{
				if (!_imageElement.TryGetTarget(out var subscriber))
				{
					_imageElement = null;
					return;
				}

				try
				{
					subscriber.OnImageSourceSourceChanged(this, EventArgs.Empty);
				}
				catch (Exception ex)
				{
					// Match the exception that a subscription of the WeakEventManager reports.
					throw new TargetInvocationException(ex);
				}

				return;
			}

			_weakEventManager?.HandleEvent(this, EventArgs.Empty, nameof(SourceChanged));
		}

		int _sourceChangeDeferrals;
		bool _hasDeferredSourceChange;

		/// <summary>
		/// Applies an inherited binding context and raises <see cref="SourceChanged"/> at most once,
		/// after all the bindings were applied, so that consumers don't load intermediate sources
		/// (for example the new glyph with the old color) when several bound properties change together.
		/// </summary>
		internal static void SetInheritedBindingContextCoalesced(ImageSource source, object context)
		{
			source._sourceChangeDeferrals++;
			try
			{
				SetInheritedBindingContext(source, context);
			}
			finally
			{
				if (--source._sourceChangeDeferrals == 0 && source._hasDeferredSourceChange)
				{
					source._hasDeferredSourceChange = false;
					source.OnSourceChanged();
				}
			}
		}

		internal event EventHandler SourceChanged
		{
			add { GetWeakEventManager().AddEventHandler(value); }
			remove
			{
				ArgumentNullException.ThrowIfNull(value, "handler");
				_weakEventManager?.RemoveEventHandler(value);
			}
		}
	}
}
