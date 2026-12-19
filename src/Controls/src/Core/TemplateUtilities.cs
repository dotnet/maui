#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	internal static class TemplateUtilities
	{
		internal const string DisconnectRemovedViewsSwitch = RuntimeFeature.DisconnectRemovedViewsSwitch;

		internal static bool DisconnectRemovedViewsEnabled =>
			RuntimeFeature.DisconnectRemovedViewsEnabled;

		internal static bool HasControlTemplate(IControlTemplated controlTemplated) =>
#if ANDROID || IOS || MACCATALYST
			controlTemplated is RadioButton { HasFallbackControlTemplate: true } ||
#endif
			controlTemplated?.ControlTemplate is not null;

		public static async Task<Element> FindTemplatedParentAsync(Element element)
		{
			if (element.RealParent is Application)
				return null;

			var skipCount = 0;
			element = await GetRealParentAsync(element);
			while (!Application.IsApplicationOrNull(element))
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
				element = await GetRealParentAsync(element);
			}

			return null;
		}

		public static Task<Element> GetRealParentAsync(Element element)
		{
			Element parent = element.RealParent;
			if (parent is Application)
				return Task.FromResult<Element>(null);

			if (parent != null)
				return Task.FromResult(parent);

			var tcs = new TaskCompletionSource<Element>();
			EventHandler handler = null;
			handler = (sender, args) =>
			{
				tcs.TrySetResult(element.RealParent);
				element.ParentSet -= handler;
			};
			element.ParentSet += handler;

			return tcs.Task;
		}

		public static void OnContentChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var self = (IControlTemplated)bindable;
			var newElement = (Element)newValue;
			if (self.ControlTemplate == null)
			{
				var oldContent = oldValue as Element;
				bool ownedOldContent = oldContent?.RealParent == bindable;

				// Preserve the SwipeItems in logical tree during content changes
				if (bindable is SwipeView swipeView)
				{
					// Remove all children except SwipeItems
					for (int i = self.InternalChildren.Count - 1; i >= 0; i--)
					{
						var child = self.InternalChildren[i];
						bool isSwipeItems = child == swipeView.RightItems ||
										   child == swipeView.LeftItems ||
										   child == swipeView.TopItems ||
										   child == swipeView.BottomItems;

						if (!isSwipeItems)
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

				while (queue.Count > 0)
				{
					IReadOnlyList<Element> children = queue.Dequeue().LogicalChildrenInternal;
					for (var i = 0; i < children.Count; i++)
					{
						Element child = children[i];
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
			while (self.InternalChildren.Count > 0)
			{
				self.RemoveAt(self.InternalChildren.Count - 1);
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

					var content = bindable switch
					{
						ContentView view => view.Content,
						ContentPage page => page.Content,
						_ => null
					};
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
			// The logical removal happens before the native parent detaches the view,
			// so wait for the platform unload to keep Handler available during Unloaded.
			if (element.IsLoadedOnPlatform())
			{
				DisconnectAfterUnload(element, view, handler);
				return;
			}
#endif

			view.DisconnectHandlers();

#if PLATFORM
			static void DisconnectAfterUnload(Element element, IView view, IElementHandler handler)
			{
				element.OnUnloaded(() =>
				{
					if (element.RealParent is null && view.Handler == handler)
						view.DisconnectHandlers();
				});
			}
#endif
		}
	}
}