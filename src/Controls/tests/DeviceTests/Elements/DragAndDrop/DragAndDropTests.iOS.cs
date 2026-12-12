using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Gesture)]
	public class DragAndDropTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task SessionDidUpdateDefaultsToCopy(bool allowsMove)
		{
			return WithSession(allowsMove, (label, update) =>
			{
				label.GestureRecognizers.Add(new DropGestureRecognizer());

				using var proposal = update();

				Assert.Equal(UIDropOperation.Copy, proposal.Operation);
			});
		}

		[Theory]
		[InlineData(DataPackageOperation.None, false, UIDropOperation.Cancel)]
		[InlineData(DataPackageOperation.None, true, UIDropOperation.Cancel)]
		[InlineData(DataPackageOperation.Copy, false, UIDropOperation.Copy)]
		[InlineData(DataPackageOperation.Copy, true, UIDropOperation.Copy)]
		[InlineData(DataPackageOperation.Move, false, UIDropOperation.Cancel)]
		[InlineData(DataPackageOperation.Move, true, UIDropOperation.Move)]
		[InlineData(DataPackageOperation.Copy | DataPackageOperation.Move, false, UIDropOperation.Copy)]
		[InlineData(DataPackageOperation.Copy | DataPackageOperation.Move, true, UIDropOperation.Copy)]
		public Task SessionDidUpdateRoutesAcceptedOperation(DataPackageOperation accepted, bool allowsMove, UIDropOperation expected)
		{
			return WithSession(allowsMove, (label, update) =>
			{
				var recognizer = new DropGestureRecognizer();
				var raised = false;
				recognizer.DragOver += (_, args) =>
				{
					raised = true;
					Assert.Equal(DataPackageOperation.Copy, args.AcceptedOperation);
					Assert.NotNull(args.PlatformArgs);
					Assert.Same(label.Handler.PlatformView, args.PlatformArgs.Sender);
					args.AcceptedOperation = accepted;
				};
				label.GestureRecognizers.Add(recognizer);

				using var proposal = update();

				Assert.True(raised);
				Assert.Equal(expected, proposal.Operation);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task SessionDidUpdateWithoutDropRecognizerCancels(bool allowsMove, bool addUnrelatedRecognizer)
		{
			return WithSession(allowsMove, (label, update) =>
			{
				if (addUnrelatedRecognizer)
					label.GestureRecognizers.Add(new TapGestureRecognizer());

				using var proposal = update();

				Assert.Equal(UIDropOperation.Cancel, proposal.Operation);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task SessionDidUpdateSkipsDisabledDropRecognizer(bool allowsMove)
		{
			return WithSession(allowsMove, (label, update) =>
			{
				var recognizer = new DropGestureRecognizer { AllowDrop = false };
				recognizer.DragOver += (_, _) => Assert.Fail("A disabled drop recognizer must not receive DragOver.");
				label.GestureRecognizers.Add(recognizer);

				using var proposal = update();

				Assert.Equal(UIDropOperation.Cancel, proposal.Operation);
			});
		}

		[Theory]
		[InlineData(DataPackageOperation.Copy, false, UIDropOperation.Move)]
		[InlineData(DataPackageOperation.Move, false, UIDropOperation.Move)]
		[InlineData(DataPackageOperation.Move, true, UIDropOperation.Copy)]
		[InlineData(DataPackageOperation.Copy | DataPackageOperation.Move, true, UIDropOperation.Forbidden)]
		[InlineData(DataPackageOperation.Copy, true, UIDropOperation.Cancel)]
		[InlineData(DataPackageOperation.None, true, UIDropOperation.Move)]
		[InlineData(DataPackageOperation.None, false, UIDropOperation.Copy)]
		public Task SessionDidUpdateHonorsCustomProposalOnlyWhenAccepted(DataPackageOperation accepted, bool allowsMove, UIDropOperation customOperation)
		{
			return WithSession(allowsMove, (label, update) =>
			{
				using var customProposal = new UIDropProposal(customOperation);
				var recognizer = new DropGestureRecognizer();
				recognizer.DragOver += (_, args) =>
				{
					args.AcceptedOperation = accepted;
					args.PlatformArgs.SetDropProposal(customProposal);
				};
				label.GestureRecognizers.Add(recognizer);

				var proposal = update();
				if (accepted == DataPackageOperation.None)
				{
					using (proposal)
					{
						Assert.NotSame(customProposal, proposal);
						Assert.Equal(UIDropOperation.Cancel, proposal.Operation);
					}
				}
				else
				{
					Assert.Same(customProposal, proposal);
					Assert.Equal(customOperation, proposal.Operation);
				}
			});
		}

		[Theory]
		[InlineData(DataPackageOperation.Move, DataPackageOperation.None, true, UIDropOperation.Move)]
		[InlineData(DataPackageOperation.Move, DataPackageOperation.None, false, UIDropOperation.Cancel)]
		[InlineData(DataPackageOperation.Copy, DataPackageOperation.None, true, UIDropOperation.Copy)]
		[InlineData(DataPackageOperation.None, DataPackageOperation.Move, true, UIDropOperation.Move)]
		[InlineData(DataPackageOperation.Copy, DataPackageOperation.Move, true, UIDropOperation.Copy)]
		[InlineData(DataPackageOperation.Copy, DataPackageOperation.Move, false, UIDropOperation.Copy)]
		[InlineData(DataPackageOperation.Move, DataPackageOperation.Copy, true, UIDropOperation.Copy)]
		[InlineData(DataPackageOperation.None, DataPackageOperation.None, true, UIDropOperation.Cancel)]
		public Task SessionDidUpdateCombinesRecognizerAcceptance(DataPackageOperation first, DataPackageOperation second, bool allowsMove, UIDropOperation expected)
		{
			return WithSession(allowsMove, (label, update) =>
			{
				var calls = new List<int>();
				var firstRecognizer = new DropGestureRecognizer();
				firstRecognizer.DragOver += (_, args) =>
				{
					calls.Add(1);
					args.AcceptedOperation = first;
				};
				var secondRecognizer = new DropGestureRecognizer();
				secondRecognizer.DragOver += (_, args) =>
				{
					calls.Add(2);
					args.AcceptedOperation = second;
				};
				label.GestureRecognizers.Add(firstRecognizer);
				var disabledRecognizer = new DropGestureRecognizer { AllowDrop = false };
				disabledRecognizer.DragOver += (_, _) => Assert.Fail("A disabled drop recognizer must not receive DragOver.");
				label.GestureRecognizers.Add(disabledRecognizer);
				label.GestureRecognizers.Add(secondRecognizer);

				using var proposal = update();

				Assert.Equal(new[] { 1, 2 }, calls);
				Assert.Equal(expected, proposal.Operation);
			});
		}

		[Fact]
		public Task SessionDidUpdateDoesNotRetainPreviousAcceptance()
		{
			return WithSession(true, (label, update) =>
			{
				var accepted = DataPackageOperation.Move;
				var recognizer = new DropGestureRecognizer();
				recognizer.DragOver += (_, args) =>
				{
					Assert.Equal(DataPackageOperation.Copy, args.AcceptedOperation);
					args.AcceptedOperation = accepted;
				};
				label.GestureRecognizers.Add(recognizer);

				using var firstProposal = update();
				Assert.Equal(UIDropOperation.Move, firstProposal.Operation);

				accepted = DataPackageOperation.None;
				using var secondProposal = update();
				Assert.Equal(UIDropOperation.Cancel, secondProposal.Operation);
			});
		}

		[Fact]
		public Task SessionDidUpdateDoesNotRetainPreviousCustomProposal()
		{
			return WithSession(true, (label, update) =>
			{
				using var customProposal = new UIDropProposal(UIDropOperation.Forbidden);
				var useCustomProposal = true;
				var recognizer = new DropGestureRecognizer();
				recognizer.DragOver += (_, args) =>
				{
					args.AcceptedOperation = DataPackageOperation.Move;
					if (useCustomProposal)
						args.PlatformArgs.SetDropProposal(customProposal);
				};
				label.GestureRecognizers.Add(recognizer);

				Assert.Same(customProposal, update());

				useCustomProposal = false;
				using var proposal = update();
				Assert.Equal(UIDropOperation.Move, proposal.Operation);
			});
		}

		[Theory]
		[InlineData(DataPackageOperation.Copy, UIDropOperation.Copy)]
		[InlineData(DataPackageOperation.Move, UIDropOperation.Move)]
		public Task SessionDidUpdateReevaluatesChangedRecognizers(DataPackageOperation accepted, UIDropOperation expected)
		{
			return WithSession(true, (label, update) =>
			{
				var calls = 0;
				var recognizer = new DropGestureRecognizer();
				recognizer.DragOver += (_, args) =>
				{
					calls++;
					args.AcceptedOperation = accepted;
				};
				label.GestureRecognizers.Add(recognizer);

				using var initial = update();
				Assert.Equal(expected, initial.Operation);
				Assert.Equal(1, calls);

				recognizer.AllowDrop = false;
				using var disabled = update();
				Assert.Equal(UIDropOperation.Cancel, disabled.Operation);
				Assert.Equal(1, calls);

				recognizer.AllowDrop = true;
				using var enabled = update();
				Assert.Equal(expected, enabled.Operation);
				Assert.Equal(2, calls);

				label.GestureRecognizers.Remove(recognizer);
				using var removed = update();
				Assert.Equal(UIDropOperation.Cancel, removed.Operation);
				Assert.Equal(2, calls);

				label.GestureRecognizers.Add(new DropGestureRecognizer());
				using var replacement = update();
				Assert.Equal(UIDropOperation.Copy, replacement.Operation);
			});
		}

		[Theory]
		[InlineData(DataPackageOperation.None, UIDropOperation.Cancel)]
		[InlineData(DataPackageOperation.Copy, UIDropOperation.Copy)]
		[InlineData(DataPackageOperation.Move, UIDropOperation.Move)]
		public Task SessionDidUpdatePreservesAcceptanceThroughPassiveRecognizer(DataPackageOperation accepted, UIDropOperation expected)
		{
			return WithSession(true, (label, update) =>
			{
				var calls = new List<string>();
				var first = new DropGestureRecognizer();
				first.DragOver += (_, args) =>
				{
					calls.Add("first");
					args.AcceptedOperation = accepted;
				};
				var second = new DropGestureRecognizer
				{
					DragOverCommand = new Command(() => calls.Add("command"))
				};
				second.DragOver += (_, args) =>
				{
					calls.Add("second");
					Assert.Equal(accepted, args.AcceptedOperation);
				};
				label.GestureRecognizers.Add(first);
				label.GestureRecognizers.Add(second);

				using var proposal = update();

				Assert.Equal(new[] { "first", "command", "second" }, calls);
				Assert.Equal(expected, proposal.Operation);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task DragPositionIsAvailableAfterGarbageCollectionDuringHandler(bool dragLeave)
		{
			var location = new CGPoint(12, 34);
			return WithSession(true, () => new DragSession(new CGPoint(56, 78)), (label, update, exit) =>
			{
				Point? position = null;
				void CapturePosition(DragEventArgs args)
				{
					// Position must remain available from the destination session while the event handler runs.
					GC.Collect();
					GC.WaitForPendingFinalizers();
					GC.Collect();
					position = args.GetPosition(label);
				}

				var recognizer = new DropGestureRecognizer();
				if (dragLeave)
					recognizer.DragLeave += (_, args) => CapturePosition(args);
				else
					recognizer.DragOver += (_, args) => CapturePosition(args);
				label.GestureRecognizers.Add(recognizer);

				if (dragLeave)
					exit();
				else
					update().Dispose();

				Assert.Equal(new Point(location.X, location.Y), position);
			}, location);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task DragPositionIsAvailableWithoutLocalDragSession(bool dragLeave)
		{
			var location = new CGPoint(12, 34);
			return WithSession(true, null, (label, update, exit) =>
			{
				var raised = false;
				Point? position = null;
				var recognizer = new DropGestureRecognizer();
				void CapturePosition(DragEventArgs args)
				{
					raised = true;
					position = args.GetPosition(label);
				}

				if (dragLeave)
					recognizer.DragLeave += (_, args) => CapturePosition(args);
				else
					recognizer.DragOver += (_, args) => CapturePosition(args);
				label.GestureRecognizers.Add(recognizer);

				if (dragLeave)
					exit();
				else
					update().Dispose();

				Assert.True(raised);
				Assert.Equal(new Point(location.X, location.Y), position);
			}, location);
		}

#if MACCATALYST
		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task ReusingItemProviderPreservesCurrentFormatsAndDragData(bool preserveDataAcrossWindows, bool concurrent)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				const string key = "dragged-object";
				var firstPayload = new object();
				var secondPayload = new object();
				using var providerText = new NSString("custom provider");
				using var sharedProvider = new NSItemProvider(providerText);
				var source = new Label { Text = "Drag source" };
				var target = new Label { Text = "Drop target" };
				var sourceHandler = CreateHandler<LabelHandler>(source);
				var targetHandler = CreateHandler<LabelHandler>(target);
				using var sourceDelegate = new DragAndDropDelegate(sourceHandler);
				using var targetDelegate = new DragAndDropDelegate(targetHandler);
				using var dragInteraction = new UIDragInteraction(sourceDelegate);
				using var dropInteraction = new UIDropInteraction(targetDelegate);
				using var firstSession = new DragSession(CGPoint.Empty);
				using var secondSession = new DragSession(CGPoint.Empty);

				var dragCount = 0;
				var dragRecognizer = new DragGestureRecognizer();
				dragRecognizer.DragStarting += (_, args) =>
				{
					args.Data.Properties.Add(key, ++dragCount == 1 ? firstPayload : secondPayload);
					args.PlatformArgs.SetItemProvider(sharedProvider);
				};
				source.GestureRecognizers.Add(dragRecognizer);

				var completed = 0;
				DataPackage overData = null;
				var dropRecognizer = new DropGestureRecognizer();
				dropRecognizer.DragOver += (_, args) => overData = args.Data;
				dropRecognizer.Drop += (_, _) => completed++;
				target.GestureRecognizers.Add(dropRecognizer);

				UIDragItem[] firstItems = null;
				UIDragItem[] secondItems = null;
				const string switchName = DragAndDropDelegate.PreserveCustomDragDataAcrossWindowsSwitch;
				AppContext.TryGetSwitch(switchName, out var previousValue);
				try
				{
					AppContext.SetSwitch(switchName, preserveDataAcrossWindows);
					firstItems = sourceDelegate.HandleDragStarting(source, sourceHandler, firstSession,
						new PlatformDragStartingEventArgs(sourceHandler.PlatformView, dragInteraction, firstSession));
					firstSession.Items = firstItems;

					if (!concurrent)
						sourceDelegate.SessionDidEnd(dragInteraction, firstSession, UIDropOperation.Copy);

					sharedProvider.RegisterDataRepresentation("com.adobe.pdf", NSItemProviderRepresentationVisibility.All, completion =>
					{
						using var data = NSData.FromString("%PDF-1.7");
						completion(data, null);
						return null;
					});
					sharedProvider.SuggestedName = "updated.pdf";

					secondItems = sourceDelegate.HandleDragStarting(source, sourceHandler, secondSession,
						new PlatformDragStartingEventArgs(sourceHandler.PlatformView, dragInteraction, secondSession));
					secondSession.Items = secondItems;

					Assert.Empty(Array.FindAll(sharedProvider.RegisteredTypeIdentifiers,
						identifier => identifier.StartsWith("com.microsoft.maui.dragdrop.", StringComparison.Ordinal)));
					if (!preserveDataAcrossWindows)
					{
						Assert.Same(sharedProvider, firstItems[0].ItemProvider);
						Assert.Same(sharedProvider, secondItems[0].ItemProvider);

						using var localDropSession = new DropSession(true, () => secondSession, secondItems);
						using (targetDelegate.SessionDidUpdate(dropInteraction, localDropSession))
							Assert.Same(secondPayload, overData.Properties[key]);

						using var untaggedProvider = (NSItemProvider)secondItems[0].ItemProvider.Copy();
						using var untaggedItem = new UIDragItem(untaggedProvider);
						using var crossWindowSession = new DropSession(true, items: new[] { untaggedItem });
						using (targetDelegate.SessionDidUpdate(dropInteraction, crossWindowSession))
							Assert.Null(overData);
						return;
					}

					Assert.NotSame(firstItems[0].ItemProvider, secondItems[0].ItemProvider);
					Assert.False(firstItems[0].ItemProvider.HasItemConformingTo("com.adobe.pdf"));
					Assert.True(secondItems[0].ItemProvider.HasItemConformingTo("public.utf8-plain-text"));
					Assert.True(secondItems[0].ItemProvider.HasItemConformingTo("com.adobe.pdf"));
					Assert.Equal("updated.pdf", secondItems[0].ItemProvider.SuggestedName);

					using var firstCopiedProvider = (NSItemProvider)firstItems[0].ItemProvider.Copy();
					using var firstDestinationItem = new UIDragItem(firstCopiedProvider);
					using var firstDropSession = new DropSession(true, items: new[] { firstDestinationItem });
					using (targetDelegate.SessionDidUpdate(dropInteraction, firstDropSession))
					{
						if (concurrent)
							Assert.Same(firstPayload, overData.Properties[key]);
						else
							Assert.Null(overData);
					}
					if (concurrent)
					{
						targetDelegate.PerformDrop(dropInteraction, firstDropSession);
						sourceDelegate.SessionDidEnd(dragInteraction, firstSession, UIDropOperation.Copy);
					}

					using var secondCopiedProvider = (NSItemProvider)secondItems[0].ItemProvider.Copy();
					using var secondDestinationItem = new UIDragItem(secondCopiedProvider);
					using var secondDropSession = new DropSession(true, items: new[] { secondDestinationItem });
					overData = null;
					using (targetDelegate.SessionDidUpdate(dropInteraction, secondDropSession))
					{
						Assert.Same(secondPayload, overData.Properties[key]);
					}
					targetDelegate.PerformDrop(dropInteraction, secondDropSession);
					sourceDelegate.SessionDidEnd(dragInteraction, secondSession, UIDropOperation.Copy);

					Assert.Equal(concurrent ? 2 : 1, completed);
				}
				finally
				{
					AppContext.SetSwitch(switchName, previousValue);
					sourceDelegate.Disconnect();
					targetDelegate.Disconnect();
					((IElementHandler)sourceHandler).DisconnectHandler();
					((IElementHandler)targetHandler).DisconnectHandler();
					if (firstItems is not null)
					{
						foreach (var item in firstItems)
							item.Dispose();
					}
					if (secondItems is not null)
					{
						foreach (var item in secondItems)
							item.Dispose();
					}
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task ReusingCustomDragItemsPreservesIdentityAndLocalData(bool hasCustomLocalObject, bool preserveDataAcrossWindows)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				const string key = "dragged-object";
				using var text = new NSString("custom item");
				using var provider = new NSItemProvider(text);
				using var originalItem = new UIDragItem(provider);
				var cachedItems = new[] { originalItem };
				var source = new Label { Text = "Drag source" };
				var target = new Label { Text = "Drop target" };
				var sourceHandler = CreateHandler<LabelHandler>(source);
				var targetHandler = CreateHandler<LabelHandler>(target);
				using var sourceDelegate = new DragAndDropDelegate(sourceHandler);
				using var targetDelegate = new DragAndDropDelegate(targetHandler);
				using var dragInteraction = new UIDragInteraction(sourceDelegate);
				using var dropInteraction = new UIDropInteraction(targetDelegate);

				object payload = null;
				var dragRecognizer = new DragGestureRecognizer();
				dragRecognizer.DragStarting += (_, args) =>
				{
					args.Data.Properties.Add(key, payload);
					args.PlatformArgs.SetDragItems(cachedItems);
				};
				source.GestureRecognizers.Add(dragRecognizer);

				DataPackage overData = null;
				DataPackageView dropData = null;
				var dropRecognizer = new DropGestureRecognizer();
				dropRecognizer.DragOver += (_, args) => overData = args.Data;
				dropRecognizer.Drop += (_, args) => dropData = args.Data;
				target.GestureRecognizers.Add(dropRecognizer);

				const string switchName = DragAndDropDelegate.PreserveCustomDragDataAcrossWindowsSwitch;
				AppContext.TryGetSwitch(switchName, out var previousValue);
				try
				{
					AppContext.SetSwitch(switchName, preserveDataAcrossWindows);
					for (int drag = 0; drag < 2; drag++)
					{
						payload = new object();
						originalItem.LocalObject = hasCustomLocalObject ? text : null;
						using var dragSession = new DragSession(CGPoint.Empty);
						var items = sourceDelegate.HandleDragStarting(source, sourceHandler, dragSession,
							new PlatformDragStartingEventArgs(sourceHandler.PlatformView, dragInteraction, dragSession));
						using var copiedItem = ReferenceEquals(originalItem, items[0]) ? null : items[0];
						dragSession.Items = items;

						var recovers = preserveDataAcrossWindows && !hasCustomLocalObject;

						Assert.Same(originalItem, cachedItems[0]);
						Assert.Same(provider, originalItem.ItemProvider);
						Assert.Empty(Array.FindAll(provider.RegisteredTypeIdentifiers,
							identifier => identifier.StartsWith("com.microsoft.maui.dragdrop.", StringComparison.Ordinal)));
						if (preserveDataAcrossWindows)
							Assert.NotSame(cachedItems, items);
						else
							Assert.Same(cachedItems, items);

						if (hasCustomLocalObject)
						{
							Assert.Same(originalItem, items[0]);
							Assert.Same(text, originalItem.LocalObject);
						}
						else if (recovers)
						{
							Assert.NotSame(originalItem, items[0]);
							Assert.NotSame(provider, items[0].ItemProvider);
							Assert.Null(originalItem.LocalObject);
						}
						else
						{
							Assert.NotNull(originalItem.LocalObject);
						}

						using var localDropSession = new DropSession(true, () => dragSession, items);
						overData = null;
						using (targetDelegate.SessionDidUpdate(dropInteraction, localDropSession))
						{
							if (hasCustomLocalObject)
								Assert.Null(overData);
							else
								Assert.Same(payload, overData.Properties[key]);
						}
						targetDelegate.PerformDrop(dropInteraction, localDropSession);
						if (hasCustomLocalObject)
							Assert.Empty(dropData.Properties);
						else
							Assert.Same(payload, dropData.Properties[key]);

						using var destinationProvider = (NSItemProvider)items[0].ItemProvider.Copy();
						using var destinationItem = new UIDragItem(destinationProvider);
						using var crossWindowSession = new DropSession(true, items: new[] { destinationItem });
						overData = null;
						using (targetDelegate.SessionDidUpdate(dropInteraction, crossWindowSession))
						{
							if (recovers)
								Assert.Same(payload, overData.Properties[key]);
							else
								Assert.Null(overData);
						}
						dropData = null;
						targetDelegate.PerformDrop(dropInteraction, crossWindowSession);
						Assert.NotNull(dropData);
						if (recovers)
							Assert.Same(payload, dropData.Properties[key]);
						else
							Assert.Empty(dropData.Properties);
						sourceDelegate.SessionDidEnd(dragInteraction, dragSession, UIDropOperation.Copy);
					}
				}
				finally
				{
					AppContext.SetSwitch(switchName, previousValue);
					sourceDelegate.Disconnect();
					targetDelegate.Disconnect();
					((IElementHandler)sourceHandler).DisconnectHandler();
					((IElementHandler)targetHandler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task DropPreservesDataWhenDestinationItemHasNoLocalObject(bool hasLocalSession)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				const string key = "dragged-object";
				var payload = new object();
				var source = new Label { Text = "Drag source" };
				var target = new Label { Text = "Drop target" };
				var sourceHandler = CreateHandler<LabelHandler>(source);
				var targetHandler = CreateHandler<LabelHandler>(target);
				using var sourceDelegate = new DragAndDropDelegate(sourceHandler);
				using var targetDelegate = new DragAndDropDelegate(targetHandler);
				using var dragInteraction = new UIDragInteraction(sourceDelegate);
				using var dropInteraction = new UIDropInteraction(targetDelegate);
				using var dragSession = new DragSession(CGPoint.Empty);

				var completed = 0;
				var dragRecognizer = new DragGestureRecognizer();
				dragRecognizer.DragStarting += (_, args) =>
				{
					args.Data.Text = "drag text";
					args.Data.Properties.Add(key, payload);
				};
				dragRecognizer.DropCompleted += (_, _) => completed++;
				source.GestureRecognizers.Add(dragRecognizer);

				DataPackage overData = null;
				DataPackage leaveData = null;
				DataPackageView dropData = null;
				var dropRecognizer = new DropGestureRecognizer();
				dropRecognizer.DragOver += (_, args) => overData = args.Data;
				dropRecognizer.DragLeave += (_, args) => leaveData = args.Data;
				dropRecognizer.Drop += (_, args) => dropData = args.Data;
				target.GestureRecognizers.Add(dropRecognizer);

				var items = sourceDelegate.HandleDragStarting(source, sourceHandler, dragSession,
					new PlatformDragStartingEventArgs(sourceHandler.PlatformView, dragInteraction, dragSession));
				using var copiedProvider = (NSItemProvider)items[0].ItemProvider.Copy();
				using var destinationItem = new UIDragItem(copiedProvider);
				dragSession.Items = hasLocalSession ? new[] { destinationItem } : items;
				using var dropSession = new DropSession(true, hasLocalSession ? () => dragSession : null, new[] { destinationItem });
				try
				{
					Assert.Null(destinationItem.LocalObject);

					using var externalText = new NSString("external");
					using var externalProvider = new NSItemProvider(externalText);
					using var externalItem = new UIDragItem(externalProvider) { LocalObject = externalText };
					using var externalSession = new DropSession(true, items: new[] { externalItem });
					using (targetDelegate.SessionDidUpdate(dropInteraction, externalSession))
					{
						Assert.Null(overData);
					}
					targetDelegate.PerformDrop(dropInteraction, externalSession);
					Assert.NotNull(dropData);
					Assert.Empty(dropData.Properties);
					Assert.Equal(0, completed);
					dropData = null;

					using var customLocalObjectItem = new UIDragItem(copiedProvider) { LocalObject = externalText };
					using var customLocalObjectSession = new DragSession(CGPoint.Empty) { Items = new[] { customLocalObjectItem } };
					using var customLocalObjectDropSession = new DropSession(true, () => customLocalObjectSession, new[] { destinationItem });
					overData = null;
					using (targetDelegate.SessionDidUpdate(dropInteraction, customLocalObjectDropSession))
					{
						Assert.Null(overData);
					}

					using var proposal = targetDelegate.SessionDidUpdate(dropInteraction, dropSession);
					targetDelegate.SessionDidExit(dropInteraction, dropSession);
					targetDelegate.PerformDrop(dropInteraction, dropSession);

					Assert.Equal(UIDropOperation.Copy, proposal.Operation);
					Assert.NotNull(overData);
					Assert.Same(payload, overData.Properties[key]);
					Assert.Equal("drag text", overData.Text);
					Assert.NotNull(leaveData);
					Assert.Same(payload, leaveData.Properties[key]);
					Assert.NotNull(dropData);
					Assert.Same(payload, dropData.Properties[key]);
					Assert.Equal(1, completed);

					sourceDelegate.SessionDidEnd(dragInteraction, dragSession, UIDropOperation.Copy);
					using var expiredSession = new DropSession(true, items: new[] { destinationItem });
					overData = null;
					dropData = null;
					using (targetDelegate.SessionDidUpdate(dropInteraction, expiredSession))
					{
						Assert.Null(overData);
					}
					targetDelegate.PerformDrop(dropInteraction, expiredSession);
					Assert.NotNull(dropData);
					Assert.Empty(dropData.Properties);
					Assert.Equal(1, completed);
				}
				finally
				{
					sourceDelegate.Disconnect();
					targetDelegate.Disconnect();
					((IElementHandler)sourceHandler).DisconnectHandler();
					((IElementHandler)targetHandler).DisconnectHandler();
					foreach (var item in items)
						item.Dispose();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ProviderStateIsReleasedOnCancellationOrDisconnect(bool disconnect)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var label = new Label { Text = "Drag source and drop target" };
				var handler = CreateHandler<LabelHandler>(label);
				using var sourceDelegate = new DragAndDropDelegate(handler);
				using var dropDelegate = new DragAndDropDelegate(handler);
				using var dragInteraction = new UIDragInteraction(sourceDelegate);
				using var interaction = new UIDropInteraction(dropDelegate);
				using var dragSession = new DragSession(CGPoint.Empty);
				var dragRecognizer = new DragGestureRecognizer();
				dragRecognizer.DragStarting += (_, args) => args.Data.Properties.Add("dragged-object", new object());
				label.GestureRecognizers.Add(dragRecognizer);
				var items = sourceDelegate.HandleDragStarting(label, handler, dragSession,
					new PlatformDragStartingEventArgs(handler.PlatformView, dragInteraction, dragSession));
				dragSession.Items = items;
				using var copiedProvider = (NSItemProvider)items[0].ItemProvider.Copy();
				using var item = new UIDragItem(copiedProvider);
				using var session = new DropSession(true, items: new[] { item });
				DataPackage overData = null;
				DataPackageView dropData = null;
				var recognizer = new DropGestureRecognizer();
				recognizer.DragOver += (_, args) => overData = args.Data;
				recognizer.Drop += (_, args) => dropData = args.Data;
				label.GestureRecognizers.Add(recognizer);
				try
				{
					using (dropDelegate.SessionDidUpdate(interaction, session))
					{
						Assert.NotNull(overData);
					}

					if (disconnect)
						sourceDelegate.Disconnect();
					else
						sourceDelegate.SessionDidEnd(dragInteraction, dragSession, UIDropOperation.Cancel);
					overData = null;

					using var proposal = dropDelegate.SessionDidUpdate(interaction, session);
					dropDelegate.PerformDrop(interaction, session);

					Assert.Null(overData);
					Assert.NotNull(dropData);
					Assert.Empty(dropData.Properties);
				}
				finally
				{
					sourceDelegate.Disconnect();
					dropDelegate.Disconnect();
					((IElementHandler)handler).DisconnectHandler();
					foreach (var dragItem in items)
						dragItem.Dispose();
				}
			});
		}
#endif

		Task WithSession(bool allowsMove, Action<Label, Func<UIDropProposal>> test) =>
			WithSession(allowsMove, null, (label, update, _) => test(label, update));

		Task WithSession(bool allowsMove, Func<IUIDragSession> localDragSession, Action<Label, Func<UIDropProposal>, Action> test, CGPoint location = default)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var label = new Label { Text = "Drop target" };
				var handler = CreateHandler<LabelHandler>(label);
				using var dropDelegate = new DragAndDropDelegate(handler);
				using var interaction = new UIDropInteraction(dropDelegate);
				using var session = new DropSession(allowsMove, localDragSession, location: location);
				try
				{
					test(label, () => dropDelegate.SessionDidUpdate(interaction, session), () => dropDelegate.SessionDidExit(interaction, session));
				}
				finally
				{
					dropDelegate.Disconnect();
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		sealed class DropSession : NSObject, IUIDropSession
		{
			readonly Func<IUIDragSession> _localDragSession;
			readonly UIDragItem[] _items;
			readonly CGPoint _location;

			public DropSession(bool allowsMove, Func<IUIDragSession> localDragSession = null, UIDragItem[] items = null, CGPoint location = default)
			{
				AllowsMoveOperation = allowsMove;
				_localDragSession = localDragSession;
				_items = items ?? Array.Empty<UIDragItem>();
				_location = location;
			}

			public bool AllowsMoveOperation { get; }
			public UIDragItem[] Items => _items;
			public bool RestrictedToDraggingApplication => false;
			public IUIDragSession LocalDragSession => _localDragSession?.Invoke();
			public UIDropSessionProgressIndicatorStyle ProgressIndicatorStyle { get; set; }
			public NSProgress Progress => throw new NotSupportedException();
			public CGPoint LocationInView(UIView view) => _location;
			public bool HasConformingItems(string[] typeIdentifiers) => false;
			public bool CanLoadObjects(Class itemProviderReadingClass) => false;
			public NSProgress LoadObjects(Class itemProviderReadingClass, Action<INSItemProviderReading[]> completion) =>
				throw new NotSupportedException();
		}

		sealed class DragSession : NSObject, IUIDragSession
		{
			readonly CGPoint _location;

			public DragSession(CGPoint location)
			{
				_location = location;
			}

			public bool AllowsMoveOperation => true;
			public UIDragItem[] Items { get; set; } = Array.Empty<UIDragItem>();
			public bool RestrictedToDraggingApplication => false;
			public NSObject LocalContext { get; set; }
			public CGPoint LocationInView(UIView view) => _location;
			public bool HasConformingItems(string[] typeIdentifiers) => false;
			public bool CanLoadObjects(Class itemProviderReadingClass) => false;
		}
	}
}
