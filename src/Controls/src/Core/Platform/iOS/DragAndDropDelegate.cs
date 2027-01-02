#nullable disable
#if __MOBILE__
using System;
#if MACCATALYST
using System.Collections.Concurrent;
#endif
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using CoreGraphics;
using Foundation;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Controls.Platform
{
	[SupportedOSPlatform("ios11.0")]
	class DragAndDropDelegate : NSObject, IUIDragInteractionDelegate, IUIDropInteractionDelegate
	{
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The drag/drop delegate releases the handler reference in Disconnect when the platform interactions are disconnected.")]
		IPlatformViewHandler _viewHandler;
		PlatformDragStartingEventArgs _platformDragStartingEventArgs;
#if MACCATALYST
		internal const string PreserveCustomDragDataAcrossWindowsSwitch = "Microsoft.Maui.Controls.PreserveCustomDragDataAcrossWindows";
		static readonly ConcurrentDictionary<string, CustomLocalStateData> s_dragStates = new();

		static bool PreserveCustomDragDataAcrossWindows =>
			AppContext.TryGetSwitch(PreserveCustomDragDataAcrossWindowsSwitch, out var enabled) && enabled;
#endif

		public DragAndDropDelegate(IPlatformViewHandler viewHandler)
		{
			_viewHandler = viewHandler;
		}

		public void Disconnect()
		{
#if MACCATALYST
			ReleaseLocalState();
#endif
			_viewHandler = null;
		}

		[Export("dragInteraction:prefersFullSizePreviewsForSession:")]
		[Preserve(Conditional = true)]
		public bool PrefersFullSizePreviews(UIDragInteraction interaction, IUIDragSession session)
		{
			return _platformDragStartingEventArgs?.PrefersFullSizePreviews?.Invoke(interaction, session) ?? false;
		}

		[Export("dropInteraction:sessionDidEnd:")]
		[Preserve(Conditional = true)]
		public void SessionDidEnd(UIDropInteraction interaction, IUIDropSession session)
		{
			_platformDragStartingEventArgs = null;
		}

		[Export("dragInteraction:session:didEndWithOperation:")]
		public void SessionDidEnd(UIDragInteraction interaction, IUIDragSession session, UIDropOperation operation)
		{
#if MACCATALYST
			ReleaseLocalState(session);
#endif
			_platformDragStartingEventArgs = null;
		}

		[Export("dragInteraction:session:willEndWithOperation:")]
		[Preserve(Conditional = true)]
		public void SessionWillEnd(UIDragInteraction interaction, IUIDragSession session, UIDropOperation operation)
		{
			if ((operation == UIDropOperation.Cancel || operation == UIDropOperation.Forbidden) &&
				session.Items.Length > 0 &&
				session.Items[0].LocalObject is CustomLocalStateData cdi)
			{
				this.HandleDropCompleted(cdi.View, new PlatformDropCompletedEventArgs(cdi.View.Handler.PlatformView as UIView, interaction, session, operation));
			}
		}

		[Preserve(Conditional = true)]
		public UIDragItem[] GetItemsForBeginningSession(UIDragInteraction interaction, IUIDragSession session)
		{
			return HandleDragStarting((View)_viewHandler.VirtualView, _viewHandler, session, new PlatformDragStartingEventArgs(_viewHandler.PlatformView, interaction, session));
		}

		[Export("dropInteraction:canHandleSession:")]
		[Preserve(Conditional = true)]
		public bool CanHandleSession(UIDropInteraction interaction, IUIDropSession session) => true;

		[Export("dropInteraction:sessionDidExit:")]
		[Preserve(Conditional = true)]
		public void SessionDidExit(UIDropInteraction interaction, IUIDropSession session)
		{
			var package = GetLocalState(session)?.DataPackage;

			HandleDragLeave((View)_viewHandler.VirtualView, package, session, new PlatformDragEventArgs(_viewHandler.PlatformView, interaction, session));
		}

		[Export("dropInteraction:sessionDidUpdate:")]
		[Preserve(Conditional = true)]
		public UIDropProposal SessionDidUpdate(UIDropInteraction interaction, IUIDropSession session)
		{
			UIDropOperation operation = UIDropOperation.Cancel;

			var package = GetLocalState(session)?.DataPackage;

			var platformArgs = new PlatformDragEventArgs(_viewHandler.PlatformView, interaction, session);

			var acceptedOperation = HandleDragOver((View)_viewHandler.VirtualView, package, session, platformArgs);
			if (acceptedOperation != DataPackageOperation.None)
			{
				if (platformArgs.DropProposal is not null)
					return platformArgs.DropProposal;

				if ((acceptedOperation & DataPackageOperation.Copy) != 0)
					operation = UIDropOperation.Copy;
				else if ((acceptedOperation & DataPackageOperation.Move) != 0 && session.AllowsMoveOperation)
					operation = UIDropOperation.Move;
			}

			return new UIDropProposal(operation);
		}

		[Export("dropInteraction:performDrop:")]
		[Preserve(Conditional = true)]
		public void PerformDrop(UIDropInteraction interaction, IUIDropSession session)
		{
			if (GetLocalState(session) is CustomLocalStateData cdi &&
				_viewHandler.VirtualView is View view)
			{
				HandleDrop(view, cdi.DataPackage, session, new PlatformDropEventArgs(cdi.View.Handler?.PlatformView as UIView, interaction, session));
				HandleDropCompleted(cdi.View, new PlatformDropCompletedEventArgs(cdi.View.Handler?.PlatformView as UIView, interaction, session));
			}
			else if (_viewHandler.VirtualView is View v)
			{
				// if the developer added their own LocalObject, pass in null and still allow the HandleDrop to fire
				HandleDrop(v, null, session, new PlatformDropEventArgs(null, interaction, session));
			}
		}

		static CustomLocalStateData GetLocalState(IUIDropSession session)
		{
			var localSession = session.LocalDragSession;
			if (localSession != null)
			{
				var localItems = localSession.Items;
				if (localItems.Length > 0)
				{
					if (localItems[0].LocalObject is CustomLocalStateData localState)
						return localState;

					if (localItems[0].LocalObject is not null)
						return null;
				}
			}

#if MACCATALYST
			// Cross-window Catalyst drops can lose both the local session and LocalObject.
			// Only an active, process-private item-provider token can recover their managed data.
			var items = session.Items;
			if (items.Length > 0)
			{
				CustomLocalStateData state = null;
				foreach (var identifier in items[0].ItemProvider.RegisteredTypeIdentifiers)
				{
					if (s_dragStates.TryGetValue(identifier, out var candidate))
					{
						// A reused provider can expose tokens for multiple active drags; don't guess which payload belongs to this drop.
						if (state != null && !ReferenceEquals(state, candidate))
							return null;

						state = candidate;
					}
				}

				return state;
			}
#endif
			return null;
		}

#if MACCATALYST
		void ReleaseLocalState(IUIDragSession session = null)
		{
			foreach (var entry in s_dragStates)
			{
				if (ReferenceEquals(entry.Value.Handler, _viewHandler) &&
					(session == null || entry.Value.SessionHandle == session.Handle))
				{
					s_dragStates.TryRemove(entry.Key, out _);
				}
			}
		}
#endif

		void SendEventArgs<TRecognizer>(Action<TRecognizer> func, View view)
			where TRecognizer : class
		{
			var gestures =
				view.GestureRecognizersOrEmpty;

			if (gestures == null)
				return;

			foreach (var gesture in gestures)
			{
				if (gesture is TRecognizer recognizer)
					func(recognizer);
			}
		}


		public UIDragItem[] HandleDragStarting(View element, IPlatformViewHandler handler, IUIDragSession session, PlatformDragStartingEventArgs platformArgs)
		{
			UIDragItem[] returnValue = null;
			// if we touch and hold an item but do not move it, the _platformDragStartingEventArgs could be assigned. Reset it here in that case.
			_platformDragStartingEventArgs = null;
			SendEventArgs<DragGestureRecognizer>(rec =>
			{
				if (!rec.CanDrag)
					return;

				var viewHandlerRef = new WeakReference(handler);
				var sessionRef = new WeakReference(session);

				var args = rec.SendDragStarting(element, (relativeTo) => CalculatePosition(relativeTo, viewHandlerRef, sessionRef), platformArgs);

				if (args.Cancel)
					return;

#pragma warning disable CS0618 // Type or member is obsolete
				if (!args.Handled)
#pragma warning restore CS0618 // Type or member is obsolete
				{
					_platformDragStartingEventArgs = args.PlatformArgs;

					if (args.PlatformArgs.DragItems is UIDragItem[] dragItems)
					{
#if MACCATALYST
						if (PreserveCustomDragDataAcrossWindows)
						{
							// Opt-in: return tagged copies in a new array so the caller's array, items and providers stay reusable.
							var sessionItems = new UIDragItem[dragItems.Length];
							for (int i = 0; i < dragItems.Length; i++)
							{
								var item = dragItems[i];
								if (item.LocalObject is null)
								{
									item = CreateDragItemWithCopiedProvider(item.ItemProvider);
									item.PreviewProvider = dragItems[i].PreviewProvider;
									RegisterLocalState(item, handler, args.Data, session);
								}
								sessionItems[i] = item;
							}
							returnValue = sessionItems;
							return;
						}
#endif
						foreach (var item in dragItems)
						{
							if (item.LocalObject is null)
								AttachLocalState(item, handler, args.Data);
						}
						returnValue = dragItems;
						return;
					}

					UIImage uIImage = null;
					string clipDescription = String.Empty;
					NSItemProvider itemProvider = null;

					if (handler.PlatformView is UIImageView iv)
						uIImage = iv.Image;

					if (handler.PlatformView is UIButton b && b.ImageView != null)
						uIImage = b.ImageView.Image;

					if (uIImage != null)
					{
						if (uIImage != null)
							itemProvider = new NSItemProvider(uIImage);
						else
							itemProvider = new NSItemProvider(new NSString(""));

						if (args.Data.Image == null && handler.VirtualView is IImageElement imageElement)
							args.Data.Image = imageElement.Source;
					}
					else
					{
						string text = args.Data.Text ?? clipDescription;

						if (String.IsNullOrWhiteSpace(text))
						{
							itemProvider = new NSItemProvider(handler.PlatformView.ConvertToImage());
						}
						else
						{
							itemProvider = new NSItemProvider(new NSString(text));
						}
					}

					var customProvider = args.PlatformArgs.ItemProvider;
					UIDragItem dragItem;
#if MACCATALYST
					if (customProvider is null || PreserveCustomDragDataAcrossWindows)
					{
						dragItem = customProvider is null
							? new UIDragItem(itemProvider)
							: CreateDragItemWithCopiedProvider(customProvider);
						RegisterLocalState(dragItem, handler, args.Data, session);
					}
					else
#endif
					{
						dragItem = new UIDragItem(customProvider ?? itemProvider);
						AttachLocalState(dragItem, handler, args.Data);
					}

					if (args.PlatformArgs.PreviewProvider is not null)
						dragItem.PreviewProvider = args.PlatformArgs.PreviewProvider;

					returnValue = new UIDragItem[] { dragItem };
				}
			},
			element);

			return returnValue ?? Array.Empty<UIDragItem>();
		}

#if MACCATALYST
		static void RegisterLocalState(UIDragItem dragItem, IPlatformViewHandler handler, DataPackage data, IUIDragSession session)
		{
			var state = AttachLocalState(dragItem, handler, data);
			state.SessionHandle = session.Handle;
			var identifier = $"com.microsoft.maui.dragdrop.{Guid.NewGuid():N}";
			dragItem.ItemProvider.RegisterDataRepresentation(identifier, NSItemProviderRepresentationVisibility.OwnProcess, completion =>
			{
				using var marker = new NSData();
				completion(marker, null);
				return null;
			});
			s_dragStates[identifier] = state;
		}

		static UIDragItem CreateDragItemWithCopiedProvider(NSItemProvider provider)
		{
			using var copy = (NSItemProvider)provider.Copy();
			return new UIDragItem(copy);
		}
#endif

		static CustomLocalStateData AttachLocalState(UIDragItem dragItem, IPlatformViewHandler handler, DataPackage data)
		{
			var state = new CustomLocalStateData()
			{
				Handler = handler,
				View = handler.VirtualView as View,
				DataPackage = data
			};
			dragItem.LocalObject = state;
			return state;
		}

		void HandleDropCompleted(View element, PlatformDropCompletedEventArgs platformArgs)
		{
			var args = new DropCompletedEventArgs(platformArgs);
			SendEventArgs<DragGestureRecognizer>(rec => rec.SendDropCompleted(args), element);
		}

		bool HandleDragLeave(View element, DataPackage dataPackage, IUIDragDropSession session, PlatformDragEventArgs platformArgs)
		{
			var viewHandlerRef = new WeakReference(_viewHandler);
			var sessionRef = session is null ? null : new WeakReference(session);

			var dragEventArgs = new DragEventArgs(dataPackage, (relativeTo) => CalculatePosition(relativeTo, viewHandlerRef, sessionRef), platformArgs);

			bool validTarget = false;
			SendEventArgs<DropGestureRecognizer>(rec =>
			{
				if (!rec.AllowDrop)
					return;

				rec.SendDragLeave(dragEventArgs);
				validTarget = validTarget || dragEventArgs.AcceptedOperation != DataPackageOperation.None;
			}, element);

			// The event args only reference the drag session weakly, so keep it alive while handlers can call GetPosition.
			GC.KeepAlive(session);

			return validTarget;
		}

		DataPackageOperation HandleDragOver(View element, DataPackage dataPackage, IUIDragDropSession session, PlatformDragEventArgs platformArgs)
		{
			var viewHandlerRef = new WeakReference(_viewHandler);
			var sessionRef = session is null ? null : new WeakReference(session);

			var dragEventArgs = new DragEventArgs(dataPackage, (relativeTo) => CalculatePosition(relativeTo, viewHandlerRef, sessionRef), platformArgs);

			var acceptedOperation = DataPackageOperation.None;
			SendEventArgs<DropGestureRecognizer>(rec =>
			{
				if (!rec.AllowDrop)
					return;

				rec.SendDragOver(dragEventArgs);
				acceptedOperation |= dragEventArgs.AcceptedOperation;
			}, element);

			// The event args only reference the drag session weakly, so keep it alive while handlers can call GetPosition.
			GC.KeepAlive(session);

			return acceptedOperation;
		}

		void HandleDrop(View element, DataPackage datapackage, IUIDropSession session, PlatformDropEventArgs platformArgs)
		{
			var viewHandlerRef = new WeakReference(_viewHandler);
			var sessionRef = session is null ? null : new WeakReference(session);

			var args = new DropEventArgs(datapackage?.View, (relativeTo) => CalculatePosition(relativeTo, viewHandlerRef, sessionRef), platformArgs);
			SendEventArgs<DropGestureRecognizer>(async rec =>
			{
				if (!rec.AllowDrop)
					return;

				try
				{
					await rec.SendDrop(args);
				}
				catch (Exception dropExc)
				{
					MauiLogger<DropGestureRecognizer>.Log(LogLevel.Warning, dropExc, "Error sending drop event");
				}
			}, (View)element);
		}

		static internal Point? CalculatePosition(IElement relativeTo, WeakReference viewHandlerRef, WeakReference sessionRef)
		{
			if (sessionRef?.Target is not IUIDragDropSession session)
				return null;

			var viewHandler = viewHandlerRef.Target as IPlatformViewHandler;

			var virtualView = viewHandler?.VirtualView;
			var platformView = viewHandler?.PlatformView;
			var relativeView = relativeTo?.Handler?.PlatformView as UIView;

			CGPoint dragLocation;

			if (virtualView is null)
				return null;

			// If relativeTo is null we get the location on the screen
			if (relativeTo is null)
			{
				var screenLocation = virtualView.GetLocationOnScreen();
				dragLocation = session.LocationInView(platformView);

				if (!screenLocation.HasValue)
					return null;

				double x = dragLocation.X + screenLocation.Value.X;
				double y = dragLocation.Y + screenLocation.Value.Y;

				return new Point(x, y);
			}

			// If relativeTo is the same as the view sending the event, we get the position relative to itself
			if (relativeTo == virtualView)
			{
				dragLocation = session.LocationInView(platformView);
				return new Point(dragLocation.X, dragLocation.Y);
			}
			else if (relativeView is not null)
			{
				dragLocation = session.LocationInView(relativeView);
				return new Point(dragLocation.X, dragLocation.Y);
			}

			return null;
		}

		class CustomLocalStateData : NSObject
		{
			public View View { get; set; }
			[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The local drag state is session-scoped; the Catalyst registry releases it on source-session completion or handler disconnect.")]
			public IViewHandler Handler { get; set; }
			public DataPackage DataPackage { get; set; }
#if MACCATALYST
			public ObjCRuntime.NativeHandle SessionHandle { get; set; }
#endif
		}
	}
}
#endif
