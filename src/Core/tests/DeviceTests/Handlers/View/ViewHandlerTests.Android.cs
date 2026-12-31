#nullable enable annotations

using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;
using Java.Interop;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using AColor = Android.Graphics.Color;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ViewHandlerTests
	{
		[Fact]
		public Task PlatformArrangeSkipsDisposedView()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<StubBaseHandler>(new StubBase());
				handler.PlatformView.Dispose();
				Assert.Equal(IntPtr.Zero, handler.PlatformView.Handle);

				handler.PlatformArrange(new Rect(0, 0, 100, 100));
			});
		}

		[Fact]
		public async Task SemanticsShareOneDelegateThatReadsEachViewsCurrentValues()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var first = new StubBase { AutomationId = "first" };
				first.Semantics.Description = "First";
				first.Semantics.Hint = "First hint";
				var second = new StubBase();
				second.Semantics.Description = "Second";
				var firstHandler = CreateHandler<StubBaseHandler>(first);
				var secondHandler = CreateHandler<StubBaseHandler>(second);
				var firstView = firstHandler.PlatformView;
				var secondView = secondHandler.PlatformView;

				var shared = Assert.IsType<SemanticAccessibilityDelegate>(ViewCompat.GetAccessibilityDelegate(firstView));
				Assert.Same(shared, ViewCompat.GetAccessibilityDelegate(secondView));
				using (var info = firstView.CreateAccessibilityNodeInfo())
				{
					Assert.Equal("First", info.ContentDescription);
					Assert.Equal("First hint", info.HintText);
					Assert.EndsWith(":id/first", info.ViewIdResourceName, StringComparison.Ordinal);
				}

				first.Semantics.Description = "Updated";
				firstHandler.UpdateValue(nameof(IView.Semantics));
				using (var info = firstView.CreateAccessibilityNodeInfo())
					Assert.Equal("Updated", info.ContentDescription);
				using (var info = secondView.CreateAccessibilityNodeInfo())
					Assert.Equal("Second", info.ContentDescription);

				((IElementHandler)firstHandler).DisconnectHandler();
				Assert.False(ViewCompat.GetAccessibilityDelegate(firstView) is SemanticAccessibilityDelegate);
				using (var info = secondView.CreateAccessibilityNodeInfo())
					Assert.Equal("Second", info.ContentDescription);
			});
		}

		[Fact]
		public async Task SemanticsWrapAnExistingDelegateAndRestoreItWhenCleared()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new StubBase();
				var handler = CreateHandler<StubBaseHandler>(view);
				using var existing = new StateDescriptionAccessibilityDelegate();
				ViewCompat.SetAccessibilityDelegate(handler.PlatformView, existing);

				view.Semantics.Description = "Description";
				handler.UpdateValue(nameof(IView.Semantics));
				var wrapper = Assert.IsType<MauiAccessibilityDelegateCompat>(ViewCompat.GetAccessibilityDelegate(handler.PlatformView));
				Assert.Same(existing, wrapper.WrappedDelegate);
				using (var info = handler.PlatformView.CreateAccessibilityNodeInfo())
				{
					Assert.Equal("Description", info.ContentDescription);
					Assert.Equal(StateDescriptionAccessibilityDelegate.State, info.StateDescription);
				}
				Assert.True(handler.PlatformView.PerformAccessibilityAction(
					(global::Android.Views.Accessibility.Action)StateDescriptionAccessibilityDelegate.ActionId, null));

				view.Semantics.Description = null;
				handler.UpdateValue(nameof(IView.Semantics));
				Assert.Same(existing, ViewCompat.GetAccessibilityDelegate(handler.PlatformView));
				ViewCompat.SetAccessibilityDelegate(handler.PlatformView, null);
			});
		}

		[Fact]
		public async Task SemanticsDelegateWrappedByAnotherDelegateCanBeClearedAndSetAgain()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new StubBase();
				view.Semantics.Description = "Description";
				var handler = CreateHandler<StubBaseHandler>(view);
				var platformView = handler.PlatformView;
				using var outer = new AccessibilityDelegateCompatWrapper(ViewCompat.GetAccessibilityDelegate(platformView));
				ViewCompat.SetAccessibilityDelegate(platformView, outer);

				view.Semantics.Description = null;
				handler.UpdateValue(nameof(IView.Semantics));
				Assert.Same(outer, ViewCompat.GetAccessibilityDelegate(platformView));
				using (var info = platformView.CreateAccessibilityNodeInfo())
					Assert.Null(info.ContentDescription);

				view.Semantics.Description = "Restored";
				handler.UpdateValue(nameof(IView.Semantics));
				Assert.Same(outer, ViewCompat.GetAccessibilityDelegate(platformView));
				using (var info = platformView.CreateAccessibilityNodeInfo())
					Assert.Equal("Restored", info.ContentDescription);

				((IElementHandler)handler).DisconnectHandler();
				using (var info = platformView.CreateAccessibilityNodeInfo())
					Assert.Null(info.ContentDescription);
				ViewCompat.SetAccessibilityDelegate(platformView, null);
			});
		}

		[Fact]
		public async Task SemanticsOfSearchBarUseADelegateOnItsTextField()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new SearchBarStub();
				view.Semantics.Description = "Search";
				var handler = CreateHandler<SearchBarHandler>(view);
				var textField = handler.PlatformView.GetSemanticPlatformElement();
				Assert.NotSame(handler.PlatformView, textField);

				var installed = Assert.IsType<MauiAccessibilityDelegateCompat>(ViewCompat.GetAccessibilityDelegate(textField));
				view.Semantics.Description = "Updated search";
				handler.UpdateValue(nameof(IView.Semantics));
				Assert.Same(installed, ViewCompat.GetAccessibilityDelegate(textField));
				using (var info = textField.CreateAccessibilityNodeInfo())
					Assert.Equal("Updated search", info.ContentDescription);

				((IElementHandler)handler).DisconnectHandler();
				Assert.Null(installed.Handler);
				Assert.False(ViewCompat.GetAccessibilityDelegate(textField) is MauiAccessibilityDelegateCompat);
			});
		}

		[Fact]
		public async Task SharedSemanticsDelegateDoesNotRetainDisconnectedHandler()
		{
			var (handlerReference, platformView) = await InvokeOnMainThreadAsync(CreateAndDisconnectHandlerWithSemantics);

			await AssertionExtensions.WaitForGC(handlerReference);
			GC.KeepAlive(platformView);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		(WeakReference Handler, AView PlatformView) CreateAndDisconnectHandlerWithSemantics()
		{
			var view = new StubBase();
			view.Semantics.Description = "Description";
			var handler = CreateHandler<StubBaseHandler>(view);
			var platformView = handler.PlatformView;
			Assert.IsType<SemanticAccessibilityDelegate>(ViewCompat.GetAccessibilityDelegate(platformView));

			((IElementHandler)handler).DisconnectHandler();

			return (new WeakReference(handler), platformView);
		}

		[Fact]
		public async Task ChildIsVisibleIfWrapperIsVisible()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var child = new Button(MauiContext.Context);
				child.Visibility = ViewStates.Gone;

				var wrapper = new WrapperView(MauiContext.Context);
				wrapper.Visibility = ViewStates.Gone;
				wrapper.AddView(child);

				Assert.Equal(ViewStates.Gone, wrapper.Visibility);
				Assert.Equal(ViewStates.Gone, child.Visibility);

				wrapper.Visibility = ViewStates.Visible;

				Assert.Equal(ViewStates.Visible, wrapper.Visibility);
				Assert.Equal(ViewStates.Visible, child.Visibility);
			});
		}

		[Fact]
		public async Task ShadowInvalidationOnlyFollowsImmediateChild()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var wrapper = new WrapperView(MauiContext.Context);
				var child = new AView(MauiContext.Context);
				var descendant = new AView(MauiContext.Context);

				wrapper.SetSolidShadow(10, 0, 0, AColor.Black.ToArgb());

				Assert.True(wrapper.ShouldInvalidateShadow(child, child));
				Assert.False(wrapper.ShouldInvalidateShadow(child, descendant));

				wrapper.SetNoShadow();

				Assert.False(wrapper.ShouldInvalidateShadow(child, child));
			});
		}

		[Fact]
		public async Task OpacityChangesOnShadowedWrapperInvalidateWithoutCreatingGlobalReferences()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var wrapper = new InvalidationCountingWrapperView(MauiContext.Context);
				wrapper.AddView(new AView(MauiContext.Context));
				wrapper.Shadow = new ShadowStub { Paint = new SolidPaint(Colors.Black), Radius = 10, Opacity = 1 };

				await wrapper.AttachAndRun(async () =>
				{
					wrapper.InvalidateCount = 0;
					var globalRefsBefore = JniRuntime.CurrentRuntime.GlobalReferenceCount;

					// One synchronous burst, the way an opacity animation writes frame after frame.
					for (int i = 0; i < 200; i++)
					{
						wrapper.UpdateOpacity(i % 2 == 0 ? 0.5 : 1.0);
					}

					var newGlobalRefs = JniRuntime.CurrentRuntime.GlobalReferenceCount - globalRefsBefore;
					Assert.True(newGlobalRefs < 20, $"200 opacity changes created {newGlobalRefs} JNI global references.");

					// The shadow still has to be redrawn after the opacity changes.
					for (int i = 0; i < 60 && wrapper.InvalidateCount == 0; i++)
					{
						await Task.Delay(16);
					}

					Assert.True(wrapper.InvalidateCount > 0, "The shadowed wrapper was not invalidated after its opacity changed.");
				});
			});
		}

		[Fact]
		public async Task ConnectingViewWithoutSemanticsSkipsAccessibilityDelegateLookup()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new StubBase();
				var handler = CreateHandler<StubBaseHandler, CountingAccessibilityDelegateHandler>(view, MauiContext);
				var platformView = Assert.IsType<CountingAccessibilityDelegateView>(handler.PlatformView);

				Assert.Equal(0, platformView.AccessibilityDelegateQueries);
				Assert.Null(ViewCompat.GetAccessibilityDelegate(platformView));

				// Semantics set after the handler is connected still install the delegate.
				view.Semantics.Description = "Description";
				handler.UpdateValue(nameof(IView.Semantics));
				Assert.IsType<SemanticAccessibilityDelegate>(ViewCompat.GetAccessibilityDelegate(platformView));

				// Clearing semantics after connect still removes the delegate.
				view.Semantics.Description = null;
				handler.UpdateValue(nameof(IView.Semantics));
				Assert.False(ViewCompat.GetAccessibilityDelegate(platformView) is SemanticAccessibilityDelegate);
				using (var info = platformView.CreateAccessibilityNodeInfo())
					Assert.Null(info.ContentDescription);

				((IElementHandler)handler).DisconnectHandler();
			});
		}

		sealed class CountingAccessibilityDelegateHandler : StubBaseHandler
		{
			protected override StubPlatformView CreatePlatformView() =>
				new CountingAccessibilityDelegateView(MauiContext!);
		}

		sealed class CountingAccessibilityDelegateView : StubPlatformView
		{
			public CountingAccessibilityDelegateView(IMauiContext mauiContext) : base(mauiContext)
			{
			}

			public int AccessibilityDelegateQueries { get; private set; }

			public override AView.AccessibilityDelegate? GetAccessibilityDelegate()
			{
				AccessibilityDelegateQueries++;
				return base.GetAccessibilityDelegate();
			}
		}

		class InvalidationCountingWrapperView : WrapperView
		{
			public InvalidationCountingWrapperView(Context context) : base(context)
			{
			}

			public int InvalidateCount { get; set; }

			public override void Invalidate()
			{
				InvalidateCount++;
				base.Invalidate();
			}
		}

		sealed class StateDescriptionAccessibilityDelegate : AccessibilityDelegateCompat
		{
			internal const string State = "Native state";
			internal const int ActionId = 0x01020000;

			public override void OnInitializeAccessibilityNodeInfo(AView host, AccessibilityNodeInfoCompat info)
			{
				base.OnInitializeAccessibilityNodeInfo(host, info);
				info.StateDescription = State;
			}

			public override bool PerformAccessibilityAction(AView host, int action, Bundle args)
				=> action == ActionId || base.PerformAccessibilityAction(host, action, args);
		}
	}
}