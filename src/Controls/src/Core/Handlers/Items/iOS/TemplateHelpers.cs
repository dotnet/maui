#nullable disable
using System;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using UIKit;
using MauiActivityIndicator = Microsoft.Maui.Platform.MauiActivityIndicator;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal static class TemplateHelpers
	{
		internal static void ResumeActivityIndicators(IVisualTreeElement element)
		{
			if (element is IActivityIndicator activityIndicator)
			{
				if (activityIndicator is { IsRunning: true, Visibility: Visibility.Visible } &&
					activityIndicator.Handler is { PlatformView: MauiActivityIndicator indicator } handler &&
					(!indicator.IsAnimating || indicator.Hidden))
				{
					handler.UpdateValue(nameof(IActivityIndicator.IsRunning));
					// Reapply app visibility mappings after IsRunning resets native Hidden.
					handler.UpdateValue(nameof(IActivityIndicator.Visibility));
				}

				return;
			}

			// Nested item views manage the display lifecycle of their own cells.
			if (element is ItemsView)
				return;

			if (element is SwipeView swipeView)
			{
				// Swipe actions are not part of the displayed row content.
				if (((IContentView)swipeView).PresentedContent is IVisualTreeElement content)
					ResumeActivityIndicators(content);

				return;
			}

#pragma warning disable CS0618 // Compatibility layouts return a snapshot from GetVisualChildren.
			var children = element is Microsoft.Maui.Controls.Compatibility.Layout layout
				? layout.VisualChildrenForTraversal
				: element.GetVisualChildren();
#pragma warning restore CS0618
			for (var i = 0; i < children.Count; i++)
				ResumeActivityIndicators(children[i]);
		}

		public static IPlatformViewHandler GetHandler(View view, IMauiContext context)
		{
			if (view == null)
			{
				throw new ArgumentNullException(nameof(view));
			}
			var handler = view.Handler;

			if (handler == null)
				handler = view.ToHandler(context);

			(handler.PlatformView as UIView).Frame = view.Bounds.ToCGRect();

			return (IPlatformViewHandler)handler;
		}

		public static (UIView PlatformView, VisualElement FormsElement) RealizeView(object view, DataTemplate viewTemplate, ItemsView itemsView)
		{
			if (viewTemplate != null)
			{
				// Run this through the extension method in case it's really a DataTemplateSelector
				viewTemplate = viewTemplate.SelectDataTemplate(view, itemsView);

				// We have a template; turn it into a Forms view 
				var templateElement = viewTemplate.CreateContent() as View;

				// Make sure the Visual property is available when the renderer is created
				PropertyPropagationExtensions.PropagatePropertyChanged(null, templateElement, itemsView);

				var renderer = GetHandler(templateElement, itemsView.FindMauiContext());

				var element = renderer.VirtualView as VisualElement;

				// and set the view as its BindingContext
				element.BindingContext = view;

				return (renderer.ToPlatform(), element);
			}

			if (view is View mauiView)
			{
				// Make sure the Visual property is available when the renderer is created
				PropertyPropagationExtensions.PropagatePropertyChanged(null, mauiView, itemsView);

				// No template, and the EmptyView is a Maui view; use that
				// But we need to wrap it in a GeneralWrapperView so it can be measured and arranged
				var wrapperView = new GeneralWrapperView(mauiView, itemsView.FindMauiContext());
				wrapperView.Frame = mauiView.Bounds.ToCGRect();
				return (wrapperView, mauiView);
			}

			return (new UILabel { TextAlignment = UITextAlignment.Center, Text = $"{view}" }, null);
		}
	}
}