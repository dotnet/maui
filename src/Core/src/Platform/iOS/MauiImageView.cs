using System;
using System.Diagnostics.CodeAnalysis;
using CoreGraphics;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public class MauiImageView : UIImageView, IUIViewLifeCycleEvents
	{
		readonly WeakReference<IImageHandler>? _handler;

		public MauiImageView(IImageHandler handler) => _handler = new(handler);

		[Obsolete("Use MauiImageView(IImageHandler handler) instead. See https://github.com/dotnet/maui/issues/41007", error: true)]
		public MauiImageView()
		{
		}

		[Obsolete("Use MauiImageView(IImageHandler handler) instead. See https://github.com/dotnet/maui/issues/41007", error: true)]
		public MauiImageView(CGRect frame)
			: base(frame)
		{
		}

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = IUIViewLifeCycleEvents.UnconditionalSuppressMessage)]
		EventHandler? _movedToWindow;
		event EventHandler IUIViewLifeCycleEvents.MovedToWindow
		{
			add => _movedToWindow += value;
			remove => _movedToWindow -= value;
		}

		public override void LayoutSubviews()
		{
			base.LayoutSubviews();

			// A large image is decoded at the size it is displayed at; decode it again when the view grows.
			if (_handler is not null && _handler.TryGetTarget(out var handler))
				handler.SourceLoader.UpdateDecodedSize();
		}

		public override void MovedToWindow()
		{
			if (_handler is not null && _handler.TryGetTarget(out var handler))
			{
				handler.OnWindowChanged();
			}
			_movedToWindow?.Invoke(this, EventArgs.Empty);
		}

		[Obsolete("Use IImageHandler.OnWindowChanged() instead. See https://github.com/dotnet/maui/issues/41007", error: true)]
		public event EventHandler? WindowChanged
		{
			add { }
			remove { }
		}
	}
}