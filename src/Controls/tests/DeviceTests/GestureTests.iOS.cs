using System;
using System.Linq;
using System.Runtime.CompilerServices;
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
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReadOnlyEntryOnlyReceivesTouchesWithGesture(bool gestureAddedBeforeHandler)
		{
			var entry = new Entry { IsReadOnly = true };
			var tap = new TapGestureRecognizer();
			if (gestureAddedBeforeHandler)
				entry.GestureRecognizers.Add(tap);

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateReadOnlyGestureEntryHandler(entry);
				Assert.Equal(gestureAddedBeforeHandler, handler.PlatformView.UserInteractionEnabled);

				if (!gestureAddedBeforeHandler)
				{
					entry.GestureRecognizers.Add(tap);
					Assert.True(handler.PlatformView.UserInteractionEnabled);
				}

				Assert.False(handler.PlatformView.BecomeFirstResponder());

				entry.InputTransparent = true;
				Assert.False(handler.PlatformView.UserInteractionEnabled);

				entry.InputTransparent = false;
				Assert.True(handler.PlatformView.UserInteractionEnabled);

				entry.GestureRecognizers.Remove(tap);
				Assert.False(handler.PlatformView.UserInteractionEnabled);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReusedReadOnlyEntryHandlerKeepsIncomingGesturesEnabled(bool wrapped)
		{
			var outgoing = new Entry { IsReadOnly = true };
			outgoing.GestureRecognizers.Add(new TapGestureRecognizer());
			var incoming = new Entry { IsReadOnly = true };
			incoming.GestureRecognizers.Add(new TapGestureRecognizer { NumberOfTapsRequired = 3 });
			var withoutGestures = new Entry { IsReadOnly = true };
			if (wrapped)
			{
				outgoing.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry();
				incoming.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry();
				withoutGestures.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry();
			}

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateReadOnlyGestureEntryHandler(outgoing);
				var platformView = handler.PlatformView;
				var gestureTarget = handler.ContainerView ?? (UIView)platformView;
				Assert.Equal(wrapped, handler.HasContainer);
				Assert.True(platformView.UserInteractionEnabled);

				handler.SetVirtualView(incoming);

				Assert.Null(outgoing.Handler);
				Assert.Same(handler, incoming.Handler);
				Assert.Same(platformView, handler.PlatformView);
				Assert.Same(gestureTarget, handler.ContainerView ?? (UIView)platformView);
				Assert.True(platformView.UserInteractionEnabled);
				Assert.True(gestureTarget.UserInteractionEnabled);
				Assert.Contains((gestureTarget.GestureRecognizers ?? []).OfType<UITapGestureRecognizer>(),
					recognizer => recognizer.NumberOfTapsRequired == 3);
				Assert.False(platformView.BecomeFirstResponder());

				handler.SetVirtualView(withoutGestures);
				Assert.False(platformView.UserInteractionEnabled);
				Assert.False(gestureTarget.UserInteractionEnabled);
			});
		}

		[Fact]
		public async Task WrappedEntryUpdatesReadOnlyHitTesting()
		{
			var entry = new Entry();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateReadOnlyGestureEntryHandler(entry);
				handler.HasContainer = true;

				entry.IsReadOnly = true;
				Assert.False(handler.ContainerView.UserInteractionEnabled);

				var tap = new TapGestureRecognizer();
				entry.GestureRecognizers.Add(tap);
				Assert.True(handler.ContainerView.UserInteractionEnabled);

				entry.GestureRecognizers.Remove(tap);
				Assert.False(handler.ContainerView.UserInteractionEnabled);
			});
		}

		[Fact]
		public async Task UnwrappedReadOnlyEntryRespectsInputTransparentMapper()
		{
			var entry = new Entry { IsReadOnly = true };
			entry.GestureRecognizers.Add(new TapGestureRecognizer());

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateReadOnlyGestureEntryHandler<InputTransparentEntryHandler>(entry);
				Assert.False(handler.HasContainer);
				Assert.Same(entry, handler.PlatformView.MauiGestureEntry);
				Assert.False(handler.PlatformView.UserInteractionEnabled);

				entry.IsReadOnly = false;
				Assert.False(handler.PlatformView.UserInteractionEnabled);

				entry.IsReadOnly = true;
				Assert.False(handler.PlatformView.UserInteractionEnabled);
			});
		}

		class InputTransparentEntryHandler : EntryHandler
		{
			public InputTransparentEntryHandler() : base(CreateMapper())
			{
			}

			static IPropertyMapper CreateMapper()
			{
				var mapper = new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper);
				mapper.AppendToMapping(nameof(IView.InputTransparent), static (handler, _) =>
					handler.PlatformView.UserInteractionEnabled = false);
				return mapper;
			}
		}

		[Fact]
		public async Task CustomizedReadOnlyEntryKeepsFocusLifetimeWhenGesturesDisabled()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var legacyCount = await GetReadOnlyTransitionResignCount<LegacyReadOnlyEntryHandler>();
				var currentCount = await GetReadOnlyTransitionResignCount<CustomizedReadOnlyEntryHandler>();
				Assert.Equal(legacyCount, currentCount);
			});
		}

		Task<int> GetReadOnlyTransitionResignCount<THandler>() where THandler : EntryHandler, new()
		{
			var entry = new Entry();
			var handler = CreateReadOnlyGestureEntryHandler<THandler>(entry, gesturesEnabled: false);
			var platformView = Assert.IsType<ResignTrackingMauiTextField>(handler.PlatformView);
			return platformView.AttachAndRun(() =>
			{
				Assert.True(entry.Focus());
				Assert.True(platformView.IsFirstResponder);
				Assert.True(entry.IsFocused);
				var initialCount = platformView.ResignFirstResponderCount;

				entry.IsReadOnly = true;

				Assert.True(platformView.UserInteractionEnabled);
				Assert.True(platformView.CanBecomeFirstResponder);
				Assert.True(platformView.IsFirstResponder);
				Assert.True(entry.IsFocused);
				var transitionCount = platformView.ResignFirstResponderCount - initialCount;
				var mappedCount = platformView.ResignFirstResponderCount;

				entry.Unfocus();

				Assert.False(platformView.IsFirstResponder);
				Assert.False(entry.IsFocused);
				Assert.True(platformView.ResignFirstResponderCount > mappedCount);
				return transitionCount;
			});
		}

		class CustomizedReadOnlyEntryHandler : ResignTrackingEntryHandler
		{
			public CustomizedReadOnlyEntryHandler()
				: base(CreateMapper(useLegacyMapping: false))
			{
			}
		}

		class LegacyReadOnlyEntryHandler : ResignTrackingEntryHandler
		{
			public LegacyReadOnlyEntryHandler()
				: base(CreateMapper(useLegacyMapping: true))
			{
			}
		}

		abstract class ResignTrackingEntryHandler : EntryHandler
		{
			protected ResignTrackingEntryHandler(IPropertyMapper mapper)
				: base(mapper)
			{
			}

			protected override MauiTextField CreatePlatformView()
			{
				var platformEntry = new ResignTrackingMauiTextField
				{
					BorderStyle = UITextBorderStyle.RoundedRect,
					ClipsToBounds = true
				};

				platformEntry.AddMauiDoneAccessoryView(this);
				return platformEntry;
			}
		}

		static IPropertyMapper CreateMapper(bool useLegacyMapping)
		{
			var mapper = new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper);
			if (useLegacyMapping)
			{
				// The legacy mapper only changed native interaction, which can itself reach UIKit responder methods.
				mapper[nameof(IEntry.IsReadOnly)] = static (handler, entry) =>
					handler.PlatformView.UserInteractionEnabled = !(entry.IsReadOnly || entry.InputTransparent);
			}

			mapper.AppendToMapping(nameof(IEntry.IsReadOnly), (handler, entry) =>
			{
				if (entry.IsReadOnly)
				{
					if (!useLegacyMapping)
						Assert.True(handler.PlatformView.IsReadOnly);
					Assert.False(handler.PlatformView.UserInteractionEnabled);
					handler.PlatformView.UserInteractionEnabled = true;
				}
			});
			return mapper;
		}

		sealed class ResignTrackingMauiTextField : MauiTextField
		{
			public int ResignFirstResponderCount { get; private set; }

			public override bool ResignFirstResponder()
			{
				ResignFirstResponderCount++;
				return base.ResignFirstResponder();
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DisabledReadOnlyEntryWithGesturePassesTouchesToSibling(bool wrapped)
		{
			var entry = new Entry { IsReadOnly = true, IsEnabled = false };
			entry.GestureRecognizers.Add(new TapGestureRecognizer());
			if (wrapped)
				entry.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry();

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateReadOnlyGestureEntryHandler(entry);
				Assert.Equal(wrapped, handler.HasContainer);
				UIView foreground = handler.ContainerView is { } container ? container : handler.PlatformView;
				var bounds = new CGRect(0, 0, 100, 40);
				var point = new CGPoint(50, 20);

				using var root = new UIView(bounds);
				using var sibling = new UIView(bounds);
				root.AddSubview(sibling);
				root.AddSubview(foreground);

				await root.AttachAndRun(() =>
				{
					foreground.Frame = bounds;
					handler.PlatformView.Frame = bounds;

					Assert.False(handler.PlatformView.UserInteractionEnabled);
					if (wrapped)
						Assert.False(handler.ContainerView.UserInteractionEnabled);
					Assert.Same(sibling, root.HitTest(point, null));

					entry.IsEnabled = true;
					Assert.True(handler.PlatformView.UserInteractionEnabled);
					if (wrapped)
						Assert.True(handler.ContainerView.UserInteractionEnabled);
					var hit = root.HitTest(point, null);
					Assert.NotNull(hit);
					Assert.True(hit == foreground || hit.IsDescendantOfView(foreground));

					entry.IsEnabled = false;
					Assert.False(handler.PlatformView.UserInteractionEnabled);
					if (wrapped)
						Assert.False(handler.ContainerView.UserInteractionEnabled);
					Assert.Same(sibling, root.HitTest(point, null));

					if (wrapped)
					{
						entry.IsReadOnly = false;
						Assert.False(handler.PlatformView.Enabled);
						Assert.True(handler.PlatformView.UserInteractionEnabled);
						Assert.False(handler.ContainerView.UserInteractionEnabled);
						Assert.Same(sibling, root.HitTest(point, null));

						entry.IsEnabled = true;
						Assert.True(handler.ContainerView.UserInteractionEnabled);
						hit = root.HitTest(point, null);
						Assert.NotNull(hit);
						Assert.True(hit == foreground || hit.IsDescendantOfView(foreground));
					}
				});
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReadOnlyEntryWithSwipePassesThroughTouchesByDefault(bool wrapped)
		{
			var entry = new Entry { IsReadOnly = true };
			entry.GestureRecognizers.Add(new SwipeGestureRecognizer());
			if (wrapped)
				entry.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry();

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<EntryHandler>(entry);
				Assert.Equal(wrapped, handler.HasContainer);
				UIView foreground = handler.ContainerView ?? (UIView)handler.PlatformView;
				var bounds = new CGRect(0, 0, 100, 40);

				using var root = new UIView(bounds);
				using var sibling = new UIView(bounds);
				root.AddSubview(sibling);
				root.AddSubview(foreground);

				await root.AttachAndRun(() =>
				{
					foreground.Frame = bounds;
					handler.PlatformView.Frame = bounds;
					Assert.Same(sibling, root.HitTest(new CGPoint(50, 20), null));
				});
			});
		}

		EntryHandler CreateReadOnlyGestureEntryHandler(Entry entry) =>
			CreateReadOnlyGestureEntryHandler<EntryHandler>(entry);

		THandler CreateReadOnlyGestureEntryHandler<THandler>(Entry entry, bool gesturesEnabled = true) where THandler : EntryHandler, new()
		{
			AppContext.TryGetSwitch(MauiTextField.ReadOnlyEntryGesturesSwitch, out bool previous);
			AppContext.SetSwitch(MauiTextField.ReadOnlyEntryGesturesSwitch, gesturesEnabled);
			try
			{
				return CreateHandler<THandler>(entry);
			}
			finally
			{
				AppContext.SetSwitch(MauiTextField.ReadOnlyEntryGesturesSwitch, previous);
			}
		}

		[Fact]
		public async Task PlainTextFieldRemainsReadOnlyWhenInputTransparencyChanges()
		{
			var entry = new Entry { IsReadOnly = true, InputTransparent = true };

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<PlainTextFieldHandler>(entry);
				Assert.False(handler.PlatformView.UserInteractionEnabled);

				entry.InputTransparent = false;
				handler.UpdateValue(nameof(IView.InputTransparent));

				Assert.False(handler.PlatformView.UserInteractionEnabled);
			});
		}

		class PlainTextFieldHandler : ViewHandler<Entry, UITextField>
		{
			static readonly IPropertyMapper<Entry, PlainTextFieldHandler> Mapper =
				new PropertyMapper<Entry, PlainTextFieldHandler>(ViewHandler.ViewMapper)
				{
					[nameof(Entry.IsReadOnly)] = (handler, entry) =>
						handler.PlatformView.UpdateIsReadOnly(entry)
				};

			public PlainTextFieldHandler() : base(Mapper)
			{
			}

			protected override UITextField CreatePlatformView() => new UITextField();
		}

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
