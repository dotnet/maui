using System;
using System.Runtime.InteropServices;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// The <see cref="UIButton"/> used by the ImageButton handler.
	/// </summary>
	/// <remarks>
	/// A <see cref="UIButtonConfiguration"/> always lays out the image at its natural size. The ImageButton
	/// image must fill the area inside the padding so the image view's content mode can apply the Aspect.
	/// </remarks>
	internal class MauiImageButton : UIButton
	{
		static readonly NativeHandle ButtonWithTypeSelector = Selector.GetHandle("buttonWithType:");

		internal UIUserInterfaceLayoutDirection? InsetsLayoutDirection { get; set; }

		protected MauiImageButton(NativeHandle handle) : base(handle)
		{
		}

		/// <summary>
		/// Creates a <see cref="UIButtonType.System"/> button so the image keeps the system highlight behavior.
		/// </summary>
		/// <remarks>
		/// The managed <see cref="UIButton(UIButtonType)"/> constructor cannot create a subclass instance,
		/// so the instance is created by sending <c>buttonWithType:</c> to the subclass.
		/// </remarks>
		internal static MauiImageButton Create()
		{
			var handle = NativeHandle_objc_msgSend_nint(Class.GetHandle(typeof(MauiImageButton)), ButtonWithTypeSelector, (nint)(long)UIButtonType.System);
			var button = Runtime.GetNSObject<MauiImageButton>(handle)
				?? throw new InvalidOperationException("Unable to create the ImageButton platform view.");

			button.Configuration = UIButtonConfiguration.PlainButtonConfiguration;
			return button;
		}

		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static extern NativeHandle NativeHandle_objc_msgSend_nint(NativeHandle receiver, NativeHandle selector, nint arg);

		public override void LayoutSubviews()
		{
			base.LayoutSubviews();

			if (Configuration is not { } config || ImageView is not { } imageView || imageView.Image is null)
				return;

			var insets = config.ContentInsets;
			var layoutDirection = EffectiveUserInterfaceLayoutDirection;
			if (InsetsLayoutDirection is { } previousDirection && previousDirection != layoutDirection)
			{
				InsetsLayoutDirection = layoutDirection;
				if (insets.Leading != insets.Trailing)
				{
					// MAUI padding is physical, but UIKit insets follow the effective direction.
					insets = new NSDirectionalEdgeInsets(insets.Top, insets.Trailing, insets.Bottom, insets.Leading);
					config.ContentInsets = insets;
					Configuration = config;
				}
			}

			var isRightToLeft = layoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;
			var left = isRightToLeft ? insets.Trailing : insets.Leading;
			var right = isRightToLeft ? insets.Leading : insets.Trailing;

			var bounds = Bounds;
			imageView.Frame = new CGRect(
				left,
				insets.Top,
				(nfloat)Math.Max(0, bounds.Width - left - right),
				(nfloat)Math.Max(0, bounds.Height - insets.Top - insets.Bottom));
		}
	}
}
