using System;
using System.Runtime.InteropServices;
using CoreAnimation;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public static class LayerExtensions
	{
		static readonly NativeHandle SublayersSelector = Selector.GetHandle("sublayers");
		static readonly NativeHandle ValueForKeySelector = Selector.GetHandle("valueForKey:");
		static readonly NativeHandle IndexOfObjectSelector = Selector.GetHandle("indexOfObject:");
		static readonly NativeHandle ObjectAtIndexSelector = Selector.GetHandle("objectAtIndex:");
		static readonly NativeHandle NameSelector = Selector.GetHandle("name");
		static readonly NativeHandle IsEqualToStringSelector = Selector.GetHandle("isEqualToString:");
		static readonly NSString BackgroundLayerNativeName = new(ViewExtensions.BackgroundLayerName);
		static readonly NSString NameKey = new("name");
		static readonly nuint NSNotFound = (nuint)nint.MaxValue;

		public static void InsertBackgroundLayer(this UIView control, CALayer backgroundLayer, int index = -1)
		{
			control.RemoveBackgroundLayer();
			control.AddBackgroundLayer(backgroundLayer, index);
		}

		/// <summary>Inserts a background layer into a view that has no MAUI background layer.</summary>
		internal static void AddBackgroundLayer(this UIView control, CALayer backgroundLayer, int index = -1)
		{
			if (backgroundLayer != null)
			{
				var layer = control.Layer;

				// Ensure the background layer always renders behind subview layers,
				// even if UIKit reorganizes the sublayer array during layout passes.
				// Setting ZPosition before insertion is safe — it's a property on the
				// layer object and only takes effect once added to the sublayer hierarchy.
				backgroundLayer.ZPosition = -1;

				if (index > -1)
					layer.InsertSublayer(backgroundLayer, index);
				else
					layer.AddSublayer(backgroundLayer);

				(backgroundLayer as IAutoSizableCALayer)?.AutoSizeToSuperLayer();
			}
		}

		/// <summary>Whether the view hosts a gradient background layer created by MAUI.</summary>
		internal static bool HasGradientBackgroundLayer(this UIView control)
		{
			var layer = control.Layer;
			if (layer is null)
				return false;

			return layer.FindBackgroundSublayer() is StaticCAGradientLayer;
		}

		public static void RemoveBackgroundLayer(this UIView control)
		{
			var layer = control.Layer;

			if (layer == null)
				return;

			if (IsBackgroundLayer(layer.Handle))
			{
				layer.RemoveFromSuperLayer();
				GC.KeepAlive(layer);
				return;
			}

			var backgroundLayer = layer.FindBackgroundSublayer();
			if (backgroundLayer is not null)
			{
				backgroundLayer.RemoveFromSuperLayer();
				if (control is MauiImageButton imageButton)
					imageButton.SetBackgroundLayer(null);
			}
		}

		/// <summary>Returns the first sublayer named <see cref="ViewExtensions.BackgroundLayerName"/>, if any.</summary>
		/// <remarks>
		/// The sublayers include the backing layer of every subview. Reading <see cref="CALayer.Sublayers"/> and
		/// <see cref="CALayer.Name"/> would allocate an array and look up or create a managed wrapper for every
		/// sublayer on each background update, so the names are compared natively and only the match is wrapped.
		/// </remarks>
		internal static CALayer? FindBackgroundSublayer(this CALayer layer)
		{
			var match = NativeHandle.Zero;
			unsafe
			{
				// SAFETY: layer is a live CALayer kept alive below. -sublayers returns nil or an NSArray of CALayer,
				// and -valueForKey: on it returns an NSArray of their names (NSNull for nil names). Both arrays are
				// autoreleased, so they stay alive during this synchronous scan. -indexOfObject: compares the cached
				// NSString with isEqual:, and -objectAtIndex: is only called with an index it returned.
				// Each signature matches its declaration.
				var sublayers = NativeHandle_objc_msgSend(layer.Handle, SublayersSelector);
				if (sublayers != NativeHandle.Zero)
				{
					var names = NativeHandle_objc_msgSend_NativeHandle(sublayers, ValueForKeySelector, NameKey.Handle);
					if (names != NativeHandle.Zero)
					{
						var index = nuint_objc_msgSend_NativeHandle(names, IndexOfObjectSelector, BackgroundLayerNativeName.Handle);
						if (index != NSNotFound)
							match = NativeHandle_objc_msgSend_nuint(sublayers, ObjectAtIndexSelector, index);
					}
				}
			}

			var backgroundLayer = match == NativeHandle.Zero ? null : Runtime.GetNSObject<CALayer>(match);
			GC.KeepAlive(layer);
			return backgroundLayer;
		}

		/// <summary>Whether a live CALayer handle is named <see cref="ViewExtensions.BackgroundLayerName"/>.</summary>
		static bool IsBackgroundLayer(NativeHandle layer)
		{
			unsafe
			{
				// SAFETY: callers pass a live CALayer. -name returns nil or an NSString, which is only passed to
				// -isEqualToString: of the cached NSString. Both signatures match their declarations.
				var name = NativeHandle_objc_msgSend(layer, NameSelector);
				return name != NativeHandle.Zero &&
					byte_objc_msgSend_NativeHandle(BackgroundLayerNativeName.Handle, IsEqualToStringSelector, name) != 0;
			}
		}

		/// <summary>Sends a message that takes no arguments and returns an object pointer.</summary>
		/// <safety>
		/// <paramref name="receiver"/> must be a live Objective-C object, and <paramref name="selector"/>
		/// must name a method on it with exactly this signature.
		/// </safety>
		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static unsafe extern NativeHandle NativeHandle_objc_msgSend(NativeHandle receiver, NativeHandle selector);

		/// <summary>Sends a message that takes one object-pointer argument and returns an object pointer.</summary>
		/// <safety>
		/// <paramref name="receiver"/> must be a live Objective-C object, <paramref name="selector"/> must name
		/// a method on it with exactly this signature, and <paramref name="arg1"/> must be nil or a live object
		/// of the type the method expects.
		/// </safety>
		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static unsafe extern NativeHandle NativeHandle_objc_msgSend_NativeHandle(NativeHandle receiver, NativeHandle selector, NativeHandle arg1);

		/// <summary>Sends a message that takes one object-pointer argument and returns an unsigned integer.</summary>
		/// <safety>
		/// <paramref name="receiver"/> must be a live Objective-C object, <paramref name="selector"/> must name
		/// a method on it with exactly this signature, and <paramref name="arg1"/> must be nil or a live object
		/// of the type the method expects.
		/// </safety>
		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static unsafe extern nuint nuint_objc_msgSend_NativeHandle(NativeHandle receiver, NativeHandle selector, NativeHandle arg1);

		/// <summary>Sends a message that takes one unsigned integer argument and returns an object pointer.</summary>
		/// <safety>
		/// <paramref name="receiver"/> must be a live Objective-C object, <paramref name="selector"/> must name
		/// a method on it with exactly this signature, and <paramref name="arg1"/> must be valid for that method.
		/// </safety>
		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static unsafe extern NativeHandle NativeHandle_objc_msgSend_nuint(NativeHandle receiver, NativeHandle selector, nuint arg1);

		/// <summary>Sends a message that takes one object-pointer argument and returns an Objective-C BOOL.</summary>
		/// <safety>
		/// <paramref name="receiver"/> must be a live Objective-C object, <paramref name="selector"/> must name
		/// a method on it with exactly this signature, and <paramref name="arg1"/> must be nil or a live object
		/// of the type the method expects.
		/// </safety>
		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static unsafe extern byte byte_objc_msgSend_NativeHandle(NativeHandle receiver, NativeHandle selector, NativeHandle arg1);
	}
}
