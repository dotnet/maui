#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	internal static class TemplateUtilities
	{
#if PLATFORM
		static readonly ConditionalWeakTable<Element, PendingUnload> s_pendingUnloads = new();
#endif

		internal const string DisconnectRemovedViewsSwitch = RuntimeFeature.DisconnectRemovedViewsSwitch;

		internal static bool DisconnectRemovedViewsEnabled =>
			RuntimeFeature.DisconnectRemovedViewsEnabled;

		internal static bool HasControlTemplate(IControlTemplated controlTemplated) =>
#if ANDROID || IOS || MACCATALYST
			controlTemplated is RadioButton { HasFallbackControlTemplate: true } ||
#endif
			controlTemplated?.ControlTemplate is not null;

		public static async Task<Element> FindTemplatedParentAsync(Element element, CancellationToken cancellationToken = default)
		{
			if (element.RealParent is Application)
				return null;

			var skipCount = 0;
			element = await GetRealParentAsync(element, cancellationToken);
			while (!cancellationToken.IsCancellationRequested && !Application.IsApplicationOrNull(element))
			{
				var controlTemplated = element as IControlTemplated;
				if (HasControlTemplate(controlTemplated))
				{
					if (skipCount == 0)
						return element;
					skipCount--;
				}
				if (element is ContentPresenter)
					skipCount++;
				element = await GetRealParentAsync(element, cancellationToken);
			}

			return null;
		}

		/// <summary>
		/// Finds the templated parent of the element synchronously. Returns false if it can't be found until an
		/// element of its ancestry gets a parent.
		/// </summary>
		public static bool TryFindTemplatedParent(Element element, out Element templatedParent)
		{
			templatedParent = null;
			var skipCount = 0;
			var current = element;
			while (true)
			{
				var parent = current.RealParent;
				if (parent is Application)
					return true;
				// A factory can pass the element to another template. Wait for the real ancestry.
				if (parent is null)
					return false;

				if (parent is IControlTemplated { ControlTemplate: not null })
				{
					if (skipCount == 0)
					{
						templatedParent = parent;
						return true;
					}
					skipCount--;
				}
				if (parent is ContentPresenter)
					skipCount++;
				current = parent;
			}
		}

		public static Task<Element> GetRealParentAsync(Element element)
		{
			Element parent = element.RealParent;
			if (parent is Application)
				return Task.FromResult<Element>(null);

			if (parent != null)
				return Task.FromResult(parent);

			return WaitForParentAsync(element, cancellationToken);
		}

		static async Task<Element> WaitForParentAsync(Element element, CancellationToken cancellationToken)
		{
			var tcs = new TaskCompletionSource<Element>();
			EventHandler handler = null;
			handler = (sender, args) =>
			{
				element.ParentSet -= handler;
				tcs.TrySetResult(element.RealParent);
			};
			element.ParentSet += handler;

			using var registration = cancellationToken.Register(() =>
			{
				element.ParentSet -= handler;
				tcs.TrySetResult(null);
			});
			return await tcs.Task;
		}

		public static void OnContentChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var self = (IControlTemplated)bindable;
			var newElement = (Element)newValue;
			if (self.ControlTemplate == null)
			{
				var oldContent = oldValue as Element;
				bool ownedOldContent = oldContent?.RealParent == bindable;

						if (!isSwipeItems)
							self.RemoveAt(i);
					}
				}
				else if (bindable is RefreshView { IndicatorView: { } indicator })
				{
					// Keep the custom refresh indicator in the logical tree
					for (int i = self.InternalChildren.Count - 1; i >= 0; i--)
					{
						if (self.InternalChildren[i] != indicator)
							self.RemoveAt(i);
					}
				}
				else
				{
					// For other controls, remove all children
					while (self.InternalChildren.Count > 0)
					{
						self.RemoveAt(self.InternalChildren.Count - 1);
					}
				}

				if (newValue != null)
					self.AddLogicalChild(newElement);

				if (ownedOldContent)
					DisconnectRemovedView(oldContent);
			}
			else
			{
				if (newElement != null)
				{
					BindableObject.SetInheritedBindingContext(newElement, bindable.BindingContext);
				}
			}

			DisconnectPreservedContent(bindable, oldValue);
		}

		static readonly ConditionalWeakTable<BindableObject, View> s_preservedContent = new();

		internal static void PreserveRemovedContent(Element owner, View content)
		{
			if (content.RealParent is null && content.Handler is not null)
			{
				if (!s_preservedContent.Remove(owner))
					owner.HandlerChanging += OnPreservedContentOwnerHandlerChanging;

				s_preservedContent.Add(owner, content);
			}
		}

		internal static void DisconnectPreservedContent(BindableObject owner, object oldValue)
		{
			if (owner is Element element && oldValue is View oldContent && s_preservedContent.TryGetValue(owner, out var preserved)
				&& ReferenceEquals(oldContent, preserved))
			{
				ReleasePreservedContent(element, preserved);
			}
		}

		static void OnPreservedContentOwnerHandlerChanging(object sender, HandlerChangingEventArgs args)
		{
			// Preserved content is outside the visual tree and won't be reached by its teardown.
			if (args.NewHandler is null && sender is Element owner && s_preservedContent.TryGetValue(owner, out var content))
				ReleasePreservedContent(owner, content);
		}

		static void ReleasePreservedContent(Element owner, View content)
		{
			s_preservedContent.Remove(owner);
			owner.HandlerChanging -= OnPreservedContentOwnerHandlerChanging;
			DisconnectRemovedView(content);
		}

		public static void OnControlTemplateChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var self = (IControlTemplated)bindable;

			// First make sure any old ContentPresenters are no longer bound up. This MUST be
			// done before we attempt to make the new template.
			if (oldValue != null || self.TemplateRoot is not null)
			{
				var queue = new Queue<Element>(16);
				queue.Enqueue((Element)self);

				// The custom refresh indicator survives template changes, so leave its presenters bound.
				var keptIndicator = (bindable as RefreshView)?.IndicatorView;

				while (queue.Count > 0)
				{
					IReadOnlyList<Element> children = queue.Dequeue().LogicalChildrenInternal;
					for (var i = 0; i < children.Count; i++)
					{
						Element child = children[i];
						if (keptIndicator is not null && ReferenceEquals(child, keptIndicator))
							continue;

						var controlTemplated = child as IControlTemplated;

						var presenter = child as ContentPresenter;
						if (presenter != null)
							presenter.Clear();
						else if (!HasControlTemplate(controlTemplated))
							queue.Enqueue(child);
					}
				}
			}

			// Now remove all remnants of any other children just to be sure
			if (bindable is RefreshView { IndicatorView: { } indicator })
			{
				// Keep the custom refresh indicator in the logical tree
				for (int i = self.InternalChildren.Count - 1; i >= 0; i--)
				{
					if (self.InternalChildren[i] != indicator)
						self.RemoveAt(i);
				}
			}
			else
			{
				while (self.InternalChildren.Count > 0)
				{
					self.RemoveAt(self.InternalChildren.Count - 1);
				}
			}

			ControlTemplate template = self.ControlTemplate;
#if ANDROID || IOS || MACCATALYST
			if (self is RadioButton templatedRadioButton)
				template = templatedRadioButton.UpdateFallbackControlTemplate(template);
#endif
			if (template == null)
			{
				if (DisconnectRemovedViewsEnabled && bindable is IContentView contentView)
				{
					if (bindable is RadioButton radioButton)
						radioButton.ClearCachedTemplateRoot();

					var content = GetDirectContent(bindable);
					if (content is { RealParent: null })
						self.AddLogicalChild(content);

					if (contentView.Handler is { } handler
						&& (bindable is ContentView or ContentPage || handler is IContentViewHandler
#if ANDROID || IOS || MACCATALYST || WINDOWS
							|| (bindable is RadioButton && handler is IRadioButtonHandler)
#endif
						))
						handler.UpdateValue(nameof(IContentView.Content));
				}
			}
			else
			{
				ApplyControlTemplate(self, template, (ControlTemplate)oldValue, (ControlTemplate)newValue);
			}
		}

		static View GetDirectContent(BindableObject owner) => owner switch
		{
			ContentView view => view.Content,
			ContentPage page => page.Content,
			_ => null
		};

		internal static void ApplyControlTemplate(IControlTemplated self, ControlTemplate template, ControlTemplate oldValue, ControlTemplate newValue)
		{
			var content = template.CreateContent() as View;
			if (content == null)
			{
				throw new NotSupportedException("ControlTemplate must return a type derived from View.");
			}

			self.AddLogicalChild(content);
			self.OnControlTemplateChanged(oldValue, newValue);
			self.TemplateRoot = content;
			self.OnApplyTemplate();
		}

		static void RemoveContentChildren(IControlTemplated self, SwipeView swipeView = null)
		{
			for (int childIndex = self.InternalChildren.Count - 1; childIndex >= 0;)
			{
				var child = self.InternalChildren[childIndex];

				// Keep attached flyouts parented so their items inherit the owner's binding context.
				if (child is FlyoutBase ||
					(swipeView is not null &&
					 (child == swipeView.RightItems || child == swipeView.LeftItems ||
					  child == swipeView.TopItems || child == swipeView.BottomItems)))
				{
					childIndex--;
					continue;
				}

				self.RemoveAt(childIndex);
				// ChildRemoved handlers can change the logical children synchronously.
				childIndex = self.InternalChildren.Count - 1;
			}
		}

		public static object GetTemplateChild(this IControlTemplated controlTemplated, string name)
		{
			return controlTemplated.TemplateRoot?.FindByName(name);
		}

		internal static void OnChildRemoved(IControlTemplated controlTemplated, Element removedChild)
		{
			if (removedChild == controlTemplated.TemplateRoot)
			{
				controlTemplated.TemplateRoot = null;
				DisconnectRemovedView(removedChild);
			}
		}

		internal static void DisconnectRemovedView(Element element)
		{
			if (element is not IView view || view.Handler is not { } handler || element.RealParent is not null
				|| !DisconnectRemovedViewsEnabled)
				return;

#if PLATFORM
			if (s_pendingUnloads.TryGetValue(element, out _))
				return;

			// The logical removal happens before the native parent detaches the view,
			// so wait for the platform unload to keep Handler available during Unloaded.
			if (element.IsLoadedOnPlatform())
			{
				var pending = new PendingUnload(element, view, handler);
				s_pendingUnloads.Add(element, pending);
				pending.Subscribe();
				return;
			}
#endif

			view.DisconnectHandlers();
		}

#if PLATFORM
		sealed class PendingUnload(Element element, IView view, IElementHandler handler)
		{
			IDisposable _subscription;
			bool _active = true;

			internal void Subscribe()
			{
				element.ParentSet += OnParentSet;
				element.HandlerChanging += OnHandlerChanging;
				var subscription = element.OnUnloaded(OnUnloaded);
				if (_active)
					_subscription = subscription;
				else
					subscription.Dispose();
			}

			static void OnParentSet(object sender, EventArgs args)
			{
				if (sender is Element { RealParent: not null } parented
					&& s_pendingUnloads.TryGetValue(parented, out var pending))
					pending.Cancel();
			}

			static void OnHandlerChanging(object sender, HandlerChangingEventArgs args)
			{
				if (sender is Element changing && s_pendingUnloads.TryGetValue(changing, out var pending))
					pending.Cancel();
			}

			void OnUnloaded()
			{
#if IOS || MACCATALYST
				if (handler.PlatformView is UIKit.UIView platformView)
				{
					// UIKit queues MAUI unload notifications for the root and its descendants.
					platformView.BeginInvokeOnMainThread(CompleteUnload);
					return;
				}
#endif
				CompleteUnload();
			}

			void CompleteUnload()
			{
				if (!_active)
					return;

				Cancel();
				if (element.RealParent is not null || element.Handler != handler)
					return;

#if IOS || MACCATALYST
				if (element.IsLoadedOnPlatform())
					return;
#endif
				view.DisconnectHandlers();
			}

			void Cancel()
			{
				if (!_active)
					return;

				_active = false;
				s_pendingUnloads.Remove(element);
				element.ParentSet -= OnParentSet;
				element.HandlerChanging -= OnHandlerChanging;
				_subscription?.Dispose();
				_subscription = null;
			}
		}
#endif
	}
}