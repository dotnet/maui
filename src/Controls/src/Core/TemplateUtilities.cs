#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;

namespace Microsoft.Maui.Controls
{
	internal static class TemplateUtilities
	{
		public static async Task<Element> FindTemplatedParentAsync(Element element)
		{
			if (element.RealParent is Application)
				return null;

			var skipCount = 0;
			element = await GetRealParentAsync(element);
			while (!Application.IsApplicationOrNull(element))
			{
				var controlTemplated = element as IControlTemplated;
				if (controlTemplated?.ControlTemplate != null)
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

		// The templated view whose ControlTemplate content is being created. Bindings to the templated parent in the
		// content are applied while it is built bottom-up, before its elements are in the tree: they resolve to it
		// instead of waiting for each level of the content to get a parent.
		[ThreadStatic]
		static Element s_instantiatingTemplatedParent;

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
				if (parent is null)
				{
					// The element isn't in the tree yet. Content created by a ControlTemplate belongs to its templated
					// view, unless it is presented by a ContentPresenter whose templated view is not known yet.
					if (s_instantiatingTemplatedParent is not null && skipCount == 0)
					{
						templatedParent = s_instantiatingTemplatedParent;
						return true;
					}
					return false;
				}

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
			if (oldValue != null)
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
						else if (controlTemplated == null || controlTemplated.ControlTemplate == null)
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
			if (template == null)
			{
				// do nothing for now
			}
			else
			{
				var previousTemplatedParent = s_instantiatingTemplatedParent;
				s_instantiatingTemplatedParent = (Element)bindable;
				View content;
				try
				{
					content = template.CreateContent() as View;
				}
				finally
				{
					s_instantiatingTemplatedParent = previousTemplatedParent;
				}
				if (content == null)
				{
					throw new NotSupportedException("ControlTemplate must return a type derived from View.");
				}

				self.AddLogicalChild(content);
				var controlTemplated = (IControlTemplated)bindable;
				controlTemplated.OnControlTemplateChanged((ControlTemplate)oldValue, (ControlTemplate)newValue);
				controlTemplated.TemplateRoot = content;
				controlTemplated.OnApplyTemplate();
			}
		}

		public static object GetTemplateChild(this IControlTemplated controlTemplated, string name)
		{
			return controlTemplated.TemplateRoot?.FindByName(name);
		}

		internal static void OnChildRemoved(IControlTemplated controlTemplated, Element removedChild)
		{
			if (removedChild == controlTemplated.TemplateRoot)
				controlTemplated.TemplateRoot = null;
		}
	}
}