#nullable disable
using System;
using System.ComponentModel;
using Foundation;
using Microsoft.Maui.Controls.Internals;

#if __MOBILE__
using UIKit;
namespace Microsoft.Maui.Controls.Compatibility.Platform.iOS
#else
using UIView = AppKit.NSView;
namespace Microsoft.Maui.Controls.Compatibility.Platform.MacOS
#endif
{
	class NativeViewPropertyListener : NSObject, IPlatformBindingListener
	{
		WeakReference<UIView> _observedView;
		NSString _key;
		string TargetProperty { get; set; }

		public NativeViewPropertyListener(string targetProperty)
		{
			TargetProperty = targetProperty;
		}

		event PropertyChangedEventHandler PropertyChanged;

		event PropertyChangedEventHandler INotifyPropertyChanged.PropertyChanged
		{
			add => PropertyChanged += value;
			remove => PropertyChanged -= value;
		}

		public void StartObserving(UIView view, NSString key)
		{
			view.AddObserver(this, key, NSKeyValueObservingOptions.New, IntPtr.Zero);
			_observedView = new WeakReference<UIView>(view);
			_key = key;
		}

		public void Detach()
		{
			if (_observedView != null && _observedView.TryGetTarget(out var view))
			{
				view.RemoveObserver(this, _key);
			}

			_observedView = null;
			_key = null;
		}

		public override void ObserveValue(NSString keyPath, NSObject ofObject, NSDictionary change, IntPtr context)
		{
			if (keyPath.ToString().Equals(TargetProperty, StringComparison.OrdinalIgnoreCase))
				PropertyChanged?.Invoke(ofObject, new PropertyChangedEventArgs(TargetProperty));
			else
				base.ObserveValue(keyPath, ofObject, change, context);
		}
	}
}