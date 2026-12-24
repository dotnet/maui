#nullable disable
using System;
using Android.Content;
using Android.Views;
using Microsoft.Maui.Graphics;
using AView = Android.Views.View;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public class ItemContentView : ViewGroup, IVisualTreeElementProvidable
	{
		Size? _pixelSize;
		WeakReference _reportMeasure;
		WeakReference _retrieveStaticSize;
		int _previousPixelWidth = -1;
		int _previousPixelHeight = -1;
		EventHandler _measureInvalidatedHandler;

		Action<Size> ReportMeasure
		{
			get => _reportMeasure?.Target as Action<Size>;
		}

		protected IPlatformViewHandler Content;
		internal IView View => Content?.VirtualView;

		IVisualTreeElement IVisualTreeElementProvidable.GetElement() => View as IVisualTreeElement;

		public ItemContentView(Context context) : base(context)
		{
		}

		internal AView.IOnClickListener ClickListener { get; private set; }

		/// <inheritdoc/>
		public override void SetOnClickListener(AView.IOnClickListener listener)
		{
			base.SetOnClickListener(listener);
			ClickListener = listener;
		}

		internal void ClickOn() => CallOnClick();

		AView PlatformView => Content?.ContainerView ?? Content?.PlatformView;

		internal Func<Size?> RetrieveStaticSize
		{
			get => _retrieveStaticSize?.Target as Func<Size?>;
			set => WeakReferenceExtensions.SetWeakTarget(ref _retrieveStaticSize, value);
		}

		internal void RealizeContent(View view, ItemsView itemsView)
		{
			Content = CreateHandler(view, itemsView);
			var platformView = PlatformView;

			//make sure we don't belong to a previous Holder
			platformView.RemoveFromParent();
			AddView(platformView);

			if (View is VisualElement visualElement)
			{
				visualElement.MeasureInvalidated += _measureInvalidatedHandler ??= ElementMeasureInvalidated;
			}
		}

		internal void Recycle()
		{
			if (View is VisualElement visualElement)
			{
				visualElement.MeasureInvalidated -= _measureInvalidatedHandler;
			}

			var platformView = PlatformView;

			if (platformView != null)
			{
				RemoveView(platformView);
			}

			Content = null;
			_pixelSize = null;
			WeakReferenceExtensions.SetWeakTarget(ref _reportMeasure, null);
			_previousPixelWidth = -1;
			_previousPixelHeight = -1;
		}

		internal void HandleItemSizingStrategy(Action<Size> reportMeasure, Size? size)
		{
			WeakReferenceExtensions.SetWeakTarget(ref _reportMeasure, reportMeasure);
			_pixelSize = size;
		}

		/// <summary>
		/// Invalidates the cached size so the next measure pass will re-measure the content.
		/// Called when the parent RecyclerView's size changes (e.g., after orientation change).
		/// </summary>
		internal void InvalidateCachedSize()
		{
			_pixelSize = null;
			_previousPixelWidth = -1;
			_previousPixelHeight = -1;
		}

		protected override void OnLayout(bool changed, int l, int t, int r, int b)
		{
			if (Content == null)
			{
				return;
			}

			if (View?.Handler is IPlatformViewHandler handler)
			{
				handler.LayoutVirtualView(l, t, r, b);
			}
		}

		protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
		{
			if (Content == null)
			{
				SetMeasuredDimension(0, 0);
				return;
			}

			int pixelWidth = MeasureSpec.GetSize(widthMeasureSpec);
			int pixelHeight = MeasureSpec.GetSize(heightMeasureSpec);
			var widthMode = MeasureSpecExtensions.GetMode(widthMeasureSpec);
			var heightMode = MeasureSpecExtensions.GetMode(heightMeasureSpec);

			// This checks to see if a static size has been set already on the adapter
			// The problem is that HandleItemSizingStrategy(Action<Size> reportMeasure, Size? size) 
			// is called during "Bind" and then measure is called on all visible cells after that
			// the result of this is that every single cell does an individual measure opposed to just using
			// the first cell to set the size.

			var possibleNewSize = RetrieveStaticSize?.Invoke();

			// This means a different cell has already set our new size
			// so let's just use that instead of perform our own speculative measure
			if (possibleNewSize is not null &&
				_pixelSize is not null &&
				!_pixelSize.Equals(possibleNewSize))
			{
				_pixelSize = possibleNewSize;
			}
			else
			{
				_pixelSize = _pixelSize ?? possibleNewSize;

				// If the measure changes significantly, we need to invalidate the pixel size
				// This will happen if the user rotates the device or even just changes the height/width
				// on the CollectionView itself. 
				// The Abs comparison I think is currently just a workaround for this
				// https://github.com/dotnet/maui/issues/22271
				// Once we fix 22271 I don't think we need this
				// I'm also curious if we would still need this https://github.com/dotnet/maui/pull/21140
				if (pixelWidth != 0 && Math.Abs(_previousPixelWidth - pixelWidth) > 1)
				{
					// We only need to worry about clearing pixel size if we've
					// already made a first pass
					if (_previousPixelWidth != -1)
					{
						_pixelSize = null;
					}
				}


				if (pixelHeight != 0 && Math.Abs(_previousPixelHeight - pixelHeight) > 1)
				{
					// We only need to worry about clearing pixel size if we've
					// already made a first pass
					if (_previousPixelHeight != -1)
					{
						_pixelSize = null;
					}
				}
			}

			if (pixelWidth != 0)
			{
				_previousPixelWidth = pixelWidth;
			}

			if (pixelHeight != 0)
			{
				_previousPixelHeight = pixelHeight;
			}

			// If we're using ItemSizingStrategy.MeasureFirstItem and now we have a set size, use that
			// Even though we already know the size we still need to pass the measure through to the children.
			if (_pixelSize is not null)
			{
				// If the platform childs measure has been invalidated, it's going to still want to
				// participate in the measure lifecycle in order to update its internal
				// book keeping.
				_ = (View.Handler as IPlatformViewHandler)?.MeasureVirtualView(
						MeasureSpec.MakeMeasureSpec((int)_pixelSize.Value.Width, MeasureSpecMode.Exactly),
						MeasureSpec.MakeMeasureSpec((int)_pixelSize.Value.Height, MeasureSpecMode.Exactly)
					);

				SetMeasuredDimension((int)_pixelSize.Value.Width, (int)_pixelSize.Value.Height);
				return;
			}

			var width = widthMode == MeasureSpecMode.Unspecified
				? double.PositiveInfinity
				: this.FromPixels(pixelWidth);

			var height = heightMode == MeasureSpecMode.Unspecified
				? double.PositiveInfinity
				: this.FromPixels(pixelHeight);

			var measure = View.Measure(width, height);

			if (pixelWidth == 0)
			{
				pixelWidth = (int)this.ToPixels(measure.Width);
			}

			if (pixelHeight == 0)
			{
				pixelHeight = (int)this.ToPixels(measure.Height);
			}

			ReportMeasure?.Invoke(new Size(pixelWidth, pixelHeight));

			SetMeasuredDimension(pixelWidth, pixelHeight);
		}

		internal bool CanSkipMeasureInvalidation(VisualElement view) =>
			ReferenceEquals(View, view) && !view.HasMeasureInvalidatedSubscribers(_measureInvalidatedHandler);

		void ElementMeasureInvalidated(object sender, EventArgs e)
		{
			if (this.IsAlive())
			{
				PlatformInterop.RequestLayoutIfNeeded(this);
			}
			else if (sender is VisualElement ve)
			{
				ve.MeasureInvalidated -= _measureInvalidatedHandler;
			}
		}

		static IPlatformViewHandler CreateHandler(View view, ItemsView itemsView) =>
			TemplateHelpers.GetHandler(view, itemsView.FindMauiContext());
	}
}
