using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.View)]
	public class NativeViewPeerTests : TestBase
	{
		[Fact]
		public Task SuperviewReconstructsWrapperViewPeer() =>
			InvokeOnMainThreadAsync(AssertSuperviewReconstructsPeer<WrapperView>);

		[Fact]
		public Task SuperviewReconstructsContentViewPeer() =>
			InvokeOnMainThreadAsync(AssertSuperviewReconstructsPeer<ContentView>);

		[Fact]
		public Task SuperviewReconstructsLayoutViewPeer() =>
			InvokeOnMainThreadAsync(AssertSuperviewReconstructsPeer<LayoutView>);

		[Fact]
		public Task SuperviewReconstructsContentButtonPeers() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var button = Assert.IsType<MauiContentButton>(AssertSuperviewReconstructsPeer(typeof(MauiContentButton)));
				Assert.NotNull(button.ContentContainerView);
				AssertSuperviewReconstructsPeer(button.ContentContainerView.GetType()).Dispose();
			});

		static void AssertSuperviewReconstructsPeer<T>() where T : UIView =>
			AssertSuperviewReconstructsPeer(typeof(T)).Dispose();

		static UIView AssertSuperviewReconstructsPeer(Type type)
		{
			using var nativeOwner = new UIView();
			using var child = new UIView();

			// Native initialization bypasses managed constructors, giving us a retained
			// UIView with no managed peer without depending on GC or toggle-reference timing.
			IntPtr parentHandle;
			// SAFETY: Class.GetHandle returns the registered class object for the UIView subclass.
			// +alloc returns an uninitialized instance owned by us, and -initWithFrame: consumes it and
			// returns the initialized (retained) view or nil. Both signatures match the declared externs.
			unsafe
			{
				var allocated = Send(Class.GetHandle(type), Selector.GetHandle("alloc"));
				parentHandle = InitWithFrame(allocated, Selector.GetHandle("initWithFrame:"), CGRect.Empty);
			}
			Assert.NotEqual(IntPtr.Zero, parentHandle);
			try
			{
				Assert.Null(Runtime.TryGetNSObject(parentHandle));
				// SAFETY: nativeOwner, child and parentHandle are live UIViews (the managed wrappers
				// and our +1 reference keep them alive), and -addSubview: takes one UIView and returns void.
				unsafe
				{
					Send((IntPtr)nativeOwner.Handle, Selector.GetHandle("addSubview:"), parentHandle);
					Send(parentHandle, Selector.GetHandle("addSubview:"), (IntPtr)child.Handle);
				}

				var reconstructedParent = child.Superview;
				Assert.IsType(type, reconstructedParent);
				Assert.Equal(parentHandle, (IntPtr)reconstructedParent.Handle);
				Assert.Same(reconstructedParent, child.Superview);
				return reconstructedParent;
			}
			finally
			{
				// SAFETY: This balances the +1 reference returned by -initWithFrame: exactly once;
				// nativeOwner's subview array keeps its own reference while the managed peer is in use.
				unsafe
				{
					Send(parentHandle, Selector.GetHandle("release"));
				}
			}
		}

		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static unsafe extern IntPtr Send(IntPtr receiver, IntPtr selector);

		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static unsafe extern void Send(IntPtr receiver, IntPtr selector, IntPtr argument);

		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static unsafe extern IntPtr InitWithFrame(IntPtr receiver, IntPtr selector, CGRect frame);
	}
}
