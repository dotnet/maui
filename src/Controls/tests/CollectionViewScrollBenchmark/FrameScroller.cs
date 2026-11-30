#if ANDROID
using Android.Views;
using AndroidX.RecyclerView.Widget;
#elif IOS || MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Foundation;
using UIKit;
#endif

namespace Maui.Controls.CollectionViewScrollBenchmark;

/// <summary>Drives the platform list view frame by frame.</summary>
sealed partial class FrameScroller
{
	Action<long>? _callback;

	/// <summary>Runs <paramref name="callback"/> once, at the start of the next frame, with that frame's time in ns.</summary>
	public void PostFrame(Action<long> callback)
	{
		_callback = callback;
		RequestFrame();
	}

	public Task WaitForFramesAsync(int count)
	{
		var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		void Tick(long frameTimeNanos)
		{
			if (--count <= 0)
				completion.SetResult();
			else
				PostFrame(Tick);
		}

		PostFrame(Tick);
		return completion.Task;
	}

	void OnFrame(long frameTimeNanos)
	{
		var callback = _callback;
		_callback = null;
		callback?.Invoke(frameTimeNanos);
	}
}

#if ANDROID
sealed partial class FrameScroller : IDisposable
{
	readonly RecyclerView _recyclerView;
	readonly FrameCallback _frameCallback;
	readonly float _density;

	public FrameScroller(CollectionView collectionView)
	{
		_recyclerView = collectionView.Handler?.PlatformView as RecyclerView
			?? throw new InvalidOperationException("The CollectionView has no RecyclerView.");
		_frameCallback = new FrameCallback(this);
		_density = _recyclerView.Resources?.DisplayMetrics?.Density ?? 1;
		RefreshRate = _recyclerView.Display?.RefreshRate ?? 60;
	}

	public double RefreshRate { get; }

	public string NativeViewType => _recyclerView.GetType().FullName ?? "";

	/// <summary>Converts dp to whole pixels, so that every frame scrolls by exactly the same amount.</summary>
	public double ToNative(double dp) => Math.Round(dp * _density);

	public void ScrollBy(double pixels) => _recyclerView.ScrollBy(0, (int)pixels);

	public void ResetToTop() => _recyclerView.ScrollToPosition(0);

	void RequestFrame() => Choreographer.Instance!.PostFrameCallback(_frameCallback);

	public void Dispose()
	{
		Choreographer.Instance?.RemoveFrameCallback(_frameCallback);
		_frameCallback.Dispose();
	}

	sealed class FrameCallback : Java.Lang.Object, Choreographer.IFrameCallback
	{
		readonly FrameScroller _owner;

		public FrameCallback(FrameScroller owner) => _owner = owner;

		public void DoFrame(long frameTimeNanos) => _owner.OnFrame(frameTimeNanos);
	}
}
#elif IOS || MACCATALYST
sealed partial class FrameScroller : IDisposable
{
	readonly UICollectionView _collectionView;
	readonly CADisplayLink _displayLink;

	public FrameScroller(CollectionView collectionView)
	{
		_collectionView = FindCollectionView(collectionView.Handler?.PlatformView as UIView)
			?? throw new InvalidOperationException("The CollectionView has no UICollectionView.");

		// The same frame rate on 60 Hz and 120 Hz displays keeps the work per frame comparable.
		RefreshRate = Math.Min(60, _collectionView.Window?.Screen.MaximumFramesPerSecond ?? 60);
		_displayLink = CADisplayLink.Create(OnDisplayLink);
		_displayLink.PreferredFrameRateRange = CAFrameRateRange.Create((float)RefreshRate, (float)RefreshRate, (float)RefreshRate);
		_displayLink.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
	}

	public double RefreshRate { get; }

	public string NativeViewType => _collectionView.GetType().FullName ?? "";

	public double ToNative(double points) => points;

	public void ScrollBy(double points)
	{
		var offset = _collectionView.ContentOffset;
		_collectionView.SetContentOffset(new CGPoint(offset.X, offset.Y + (nfloat)points), false);
	}

	public void ResetToTop() =>
		_collectionView.SetContentOffset(new CGPoint(_collectionView.ContentOffset.X, -_collectionView.AdjustedContentInset.Top), false);

	// The display link fires on every frame; frames that nobody asked for are ignored.
	void RequestFrame()
	{
	}

	void OnDisplayLink() => OnFrame((long)(_displayLink.Timestamp * 1e9));

	public void Dispose() => _displayLink.Invalidate();

	static UICollectionView? FindCollectionView(UIView? view)
	{
		if (view is UICollectionView collectionView)
			return collectionView;

		foreach (var subview in view?.Subviews ?? Array.Empty<UIView>())
		{
			if (FindCollectionView(subview) is { } found)
				return found;
		}

		return null;
	}
}
#endif
