using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.Maui.TestUtils.DeviceTests.Runners;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[CollectionDefinition(nameof(GestureTests), DisableParallelization = true)]
	public class GestureTestsCollection { }

	[Category(TestCategory.Gesture)]
	[Collection(nameof(GestureTests))]
	public class GestureTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task UserInteractionEnabledTrueWhenInitializedWithGestureRecognizer()
		{
			var label = new Label();
			label.GestureRecognizers.Add(new TapGestureRecognizer() { NumberOfTapsRequired = 1 });

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<LabelHandler>(label);
				Assert.True(handler.PlatformView.UserInteractionEnabled);
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task PassiveWheelRecognizerAllowsEnclosingScrollViewPan(bool useEvent) =>
			InvokeOnMainThreadAsync(() =>
			{
				if (!OperatingSystem.IsIOSVersionAtLeast(15) && !OperatingSystem.IsMacCatalystVersionAtLeast(15))
					return;

				var pointer = new PointerGestureRecognizer();
				if (useEvent)
					pointer.PointerWheelChanged += (_, _) => { };
				else
					pointer.PointerWheelChangedCommand = new Command(() => Assert.Fail("Disabled command executed"), () => false);

				var label = new Label();
				label.GestureRecognizers.Add(pointer);
				var nativeLabel = CreateHandler<LabelHandler>(label).PlatformView;
				using var scrollView = new UIScrollView();
				scrollView.AddSubview(nativeLabel);
				var wheel = Assert.Single(nativeLabel.GestureRecognizers.OfType<UIPanGestureRecognizer>());
				var scrollPan = scrollView.PanGestureRecognizer;

				Assert.True(wheel.ShouldBegin?.Invoke(wheel));
				Assert.True(wheel.ShouldRecognizeSimultaneously?.Invoke(wheel, scrollPan));
				Assert.False(wheel.ShouldBeRequiredToFailBy?.Invoke(wheel, scrollPan) ?? false);
			});

		[Fact]
		public Task WheelPositionInParentAccountsForChildScale() =>
			InvokeOnMainThreadAsync(() =>
			{
				var parent = new Grid();
				var nativeParent = CreateHandler<LayoutHandler>(parent).PlatformView;
				using var nativeChild = new UIView(new CGRect(0, 0, 100, 100));
				nativeParent.AddSubview(nativeChild);
				nativeChild.Center = new CGPoint(100, 100);
				nativeChild.Transform = CGAffineTransform.MakeScale(2, 2);

				var position = GesturePlatformManager.GetPointerWheelPosition(nativeChild, new CGPoint(25, 30), parent);

				Assert.Equal(new Graphics.Point(50, 60), position);
			});

#if MACCATALYST
		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task RetainedSecondaryTapDoesNotKeepDisconnectedEntryAlive(bool removeBeforeDisconnect, bool switchToPrimary)
		{
			var tap = new TapGestureRecognizer { Buttons = ButtonsMask.Secondary, NumberOfTapsRequired = 3 };
			var entry = await InvokeOnMainThreadAsync(() => DisconnectSecondaryTapEntry(tap, removeBeforeDisconnect, switchToPrimary));

			await AssertionExtensions.WaitForGC(entry);
			GC.KeepAlive(tap);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		WeakReference DisconnectSecondaryTapEntry(TapGestureRecognizer tap, bool removeBeforeDisconnect, bool switchToPrimary)
		{
			var entry = new Entry { IsReadOnly = true, BindingContext = new object() };
			entry.GestureRecognizers.Add(tap);
			var handler = CreateHandler<EntryHandler>(entry);
			Assert.Single(handler.PlatformView.Interactions.OfType<GesturePlatformManager.FakeRightClickContextMenuInteraction>());
			entry.GestureRecognizers.Add(new SwipeGestureRecognizer());

			if (switchToPrimary)
			{
				tap.Buttons = ButtonsMask.Primary;
				Assert.Empty(handler.PlatformView.Interactions.OfType<GesturePlatformManager.FakeRightClickContextMenuInteraction>());
				Assert.Contains((handler.PlatformView.GestureRecognizers ?? []).OfType<UITapGestureRecognizer>(),
					recognizer => recognizer.NumberOfTapsRequired == 3);
			}

			if (removeBeforeDisconnect)
				Assert.True(entry.GestureRecognizers.Remove(tap));

			((IElementHandler)handler).DisconnectHandler();

			if (!removeBeforeDisconnect)
				Assert.True(entry.GestureRecognizers.Remove(tap));

			return new WeakReference(entry);
		}

		[Fact(
#if MACCATALYST
			Skip = "Fails on Mac Catalyst, fixme"
#endif
			)]
		public async Task InteractionsAreRemovedWhenGestureIsRemoved()
		{
			var label = new Label();
			label.GestureRecognizers.Add(new TapGestureRecognizer() { Buttons = ButtonsMask.Secondary });

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<LabelHandler>(label);

				var interactions =
					handler.PlatformView.Interactions.OfType<GesturePlatformManager.FakeRightClickContextMenuInteraction>()
						.ToList();

				Assert.Single(interactions);

				label.GestureRecognizers.RemoveAt(0);

				interactions =
					handler.PlatformView.Interactions.OfType<GesturePlatformManager.FakeRightClickContextMenuInteraction>()
						.ToList();

				Assert.Empty(interactions);
			});
		}

		[Fact(
#if MACCATALYST
			Skip = "Fails on Mac Catalyst, fixme"
#endif
			)]
		public async Task InteractionsAreRemovedWhenGestureButtonMaskChanged()
		{
			var label = new Label();
			label.GestureRecognizers.Add(new TapGestureRecognizer() { Buttons = ButtonsMask.Secondary });

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<LabelHandler>(label);

				var interactions =
					handler.PlatformView.Interactions.OfType<GesturePlatformManager.FakeRightClickContextMenuInteraction>()
						.ToList();

				Assert.Single(interactions);

				(label.GestureRecognizers[0] as TapGestureRecognizer).Buttons = ButtonsMask.Primary;

				interactions =
					handler.PlatformView.Interactions.OfType<GesturePlatformManager.FakeRightClickContextMenuInteraction>()
						.ToList();

				Assert.Empty(interactions);
			});
		}
#endif

		[Theory]
		[InlineData(1, 2)]
		[InlineData(2, 3)]
		[InlineData(3, 1)]
		[InlineData(1, 3)]
		public async Task ChangingNumberOfTapsRequiredUpdatesNativeGestureRecognizerForSpan(int initialTaps, int updatedTaps)
		{
			var tapGestureRecognizer = new TapGestureRecognizer { NumberOfTapsRequired = initialTaps };

			var span = new Span { Text = "Tap me" };
			span.GestureRecognizers.Add(tapGestureRecognizer);

			var label = new Label
			{
				FormattedText = new FormattedString
				{
					Spans = { span }
				}
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<LabelHandler>(label);

				UITapGestureRecognizer GetNativeTapGestureRecognizer() =>
					handler.PlatformView.GestureRecognizers?.OfType<UITapGestureRecognizer>().FirstOrDefault();

				Assert.Equal((nuint)initialTaps, GetNativeTapGestureRecognizer().NumberOfTapsRequired);

				tapGestureRecognizer.NumberOfTapsRequired = updatedTaps;

				Assert.Equal((nuint)updatedTaps, GetNativeTapGestureRecognizer().NumberOfTapsRequired);
			});
		}

		[Fact]
		public async Task HandlerWithoutGesturesDoesNotReadInteractions()
		{
			var view = new CountingElement();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CountingHandler>(view);
				var platformView = (CountingPlatformView)handler.PlatformView;

				Assert.Equal(0, platformView.Reads);

				view.GestureRecognizers.Add(new TapGestureRecognizer());

				Assert.Equal(0, platformView.Reads);

				((IElementHandler)handler).DisconnectHandler();
			});
		}

		[Fact]
		public async Task DragInteractionIsRecreatedAfterNativeRemoval()
		{
			var label = new Label();
			label.GestureRecognizers.Add(new DragGestureRecognizer());

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<LabelHandler>(label);
				var platformView = handler.PlatformView;

				platformView.RemoveInteraction(Assert.Single(platformView.Interactions.OfType<UIDragInteraction>()));

				label.GestureRecognizers.Add(new TapGestureRecognizer());

				Assert.Single(platformView.Interactions.OfType<UIDragInteraction>());
			});
		}

		class CountingElement : View
		{
		}

		class CountingPlatformView : UIView
		{
			public int Reads { get; private set; }

			public override IUIInteraction[] Interactions
			{
				get
				{
					Reads++;
					return base.Interactions;
				}
			}
		}

		class CountingHandler : ViewHandler<CountingElement, CountingPlatformView>
		{
			public CountingHandler() : base(ViewMapper)
			{
			}

			protected override CountingPlatformView CreatePlatformView() => new CountingPlatformView();
		}

#if MACCATALYST
		[Fact]
		public async Task SecondaryTapInteractionIsRecreatedAfterNativeRemoval()
		{
			var label = new Label();
			var tap = new TapGestureRecognizer() { Buttons = ButtonsMask.Secondary };
			label.GestureRecognizers.Add(tap);

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<LabelHandler>(label);
				var first = Assert.Single(handler.PlatformView.Interactions.OfType<GesturePlatformManager.FakeRightClickContextMenuInteraction>());

				handler.PlatformView.RemoveInteraction((IUIInteraction)first);
				label.GestureRecognizers.Add(new TapGestureRecognizer());

				var recreated = Assert.Single(handler.PlatformView.Interactions.OfType<GesturePlatformManager.FakeRightClickContextMenuInteraction>());
				Assert.NotSame(first, recreated);

				tap.Buttons = ButtonsMask.Primary;

				Assert.Empty(handler.PlatformView.Interactions.OfType<GesturePlatformManager.FakeRightClickContextMenuInteraction>());
			});
		}
#endif
	}
}
