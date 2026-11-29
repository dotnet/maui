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
		static readonly NativeHandle NameSelector = Selector.GetHandle("name");
		static readonly NSString BackgroundLayerName = new(ViewExtensions.BackgroundLayerName);

		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static extern NativeHandle SendObjectGetter(NativeHandle receiver, NativeHandle selector);

		[DllImport(Constants.CoreFoundationLibrary)]
		static extern nint CFArrayGetCount(NativeHandle array);

		[DllImport(Constants.CoreFoundationLibrary)]
		static extern NativeHandle CFArrayGetValueAtIndex(NativeHandle array, nint index);

		[DllImport(Constants.CoreFoundationLibrary)]
		static extern byte CFEqual(NativeHandle first, NativeHandle second);

		internal static float GetEffectiveCornerRadius(this CALayer layer, int cornerRadius)
		{
			var bounds = layer.Bounds;
			if (bounds.Width <= 0 || bounds.Height <= 0)
			{
				return (float)cornerRadius;
			}

			return (float)Math.Min(cornerRadius, Math.Min(bounds.Width, bounds.Height) / 2);
		}

		internal static void UpdateBackgroundLayerCornerRadius(this UIView control, int cornerRadius)
		{
			if (cornerRadius < 0 || control.Layer is not { } layer)
				return;

			// NSArray is toll-free bridged to CFArray; read the current snapshot without marshaling a CALayer[].
			var sublayers = SendObjectGetter(layer.Handle, SublayersSelector);
			var count = sublayers == NativeHandle.Zero ? 0 : CFArrayGetCount(sublayers);
			for (nint i = 0; i < count; i++)
			{
				var handle = CFArrayGetValueAtIndex(sublayers, i);
				var name = SendObjectGetter(handle, NameSelector);
				if (name != NativeHandle.Zero && CFEqual(name, BackgroundLayerName.Handle) != 0 &&
					Runtime.GetNSObject<CALayer>(handle) is { } sublayer)
				{
					sublayer.CornerRadius = sublayer.GetEffectiveCornerRadius(cornerRadius);
					break;
				}
			}

			GC.KeepAlive(layer);
		}

		public static void InsertBackgroundLayer(this UIView control, CALayer backgroundLayer, int index = -1)
		{
			control.RemoveBackgroundLayer();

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

		public static void RemoveBackgroundLayer(this UIView control)
		{
			var layer = control.Layer;

			if (layer == null)
				return;

			if (layer.Name == ViewExtensions.BackgroundLayerName)
			{
				layer.RemoveFromSuperLayer();
				return;
			}

			var sublayers = layer.Sublayers;
			if (sublayers is null || sublayers.Length == 0)
				return;

			foreach (var subLayer in sublayers)
			{
				if (subLayer.Name == ViewExtensions.BackgroundLayerName)
				{
					subLayer.RemoveFromSuperLayer();
					break;
				}
			}
		}
	}
}