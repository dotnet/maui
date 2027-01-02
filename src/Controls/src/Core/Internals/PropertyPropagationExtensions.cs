#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>Extension methods for propagating property values through the visual tree.</summary>
	public static class PropertyPropagationExtensions
	{
		[Obsolete]
		internal static void PropagatePropertyChanged(string propertyName, Element element, IEnumerable children)
		{
			if (children == null)
				return;

			PropagatePropertyChanged(propertyName, element, children.OfType<IVisualTreeElement>().ToList());
		}

		internal static void PropagatePropertyChanged(string propertyName, Element element, IReadOnlyList<IVisualTreeElement> children)
		{
			if (propertyName == null || propertyName == VisualElement.FlowDirectionProperty.PropertyName)
				SetFlowDirectionFromParent(element);

			if (propertyName == null || propertyName == VisualElement.VisualProperty.PropertyName)
				SetVisualFromParent(element);

			if (propertyName == null || propertyName == VisualElement.WindowProperty.PropertyName)
				SetWindowFromParent(element);

			if (propertyName == null || propertyName == Shell.NavBarHasShadowProperty.PropertyName)
				BaseShellItem.PropagateFromParent(Shell.NavBarHasShadowProperty, element);

			if (propertyName == null || propertyName == Shell.TabBarIsVisibleProperty.PropertyName)
				BaseShellItem.PropagateFromParent(Shell.TabBarIsVisibleProperty, element);

			if (propertyName == null || propertyName == Shell.NavBarIsVisibleProperty.PropertyName)
				BaseShellItem.PropagateFromParent(Shell.NavBarIsVisibleProperty, element);

			if (propertyName == null || propertyName == Shell.NavBarVisibilityAnimationEnabledProperty.PropertyName)
				BaseShellItem.PropagateFromParent(Shell.NavBarVisibilityAnimationEnabledProperty, element);

			foreach (var child in children.ToArray())
			{
				if (child is IPropertyPropagationController view)
				{
					view.PropagatePropertyChanged(propertyName);
				}
			}
		}

		/// <param name="propertyName">The propertyName parameter.</param>
		/// <param name="target">The target parameter.</param>
		/// <param name="source">The source parameter.</param>
		public static void PropagatePropertyChanged(string propertyName, Element target, Element source)
		{
			if (propertyName == null || propertyName == VisualElement.FlowDirectionProperty.PropertyName)
				PropagateFlowDirection(target, source);

			if (propertyName == null || propertyName == VisualElement.VisualProperty.PropertyName)
				PropagateVisual(target, source);

			if (propertyName == null || propertyName == VisualElement.WindowProperty.PropertyName)
				PropagateWindow(target, source);

			if (target is IPropertyPropagationController view)
				view.PropagatePropertyChanged(propertyName);
		}

		internal static void PropagateFlowDirection(Element target, Element source)
		{
			IFlowDirectionController controller = target as IFlowDirectionController;
			if (controller == null)
				return;

			var previousDirection = controller.EffectiveFlowDirection;
			if (source is IFlowDirectionController sourceController)
			{
				if (previousDirection.IsImplicit())
				{
					var flowDirection = sourceController.EffectiveFlowDirection.ToFlowDirection();

					if (flowDirection != previousDirection.ToFlowDirection())
					{
						controller.EffectiveFlowDirection = flowDirection.ToEffectiveFlowDirection();
					}
				}

				controller.EffectiveFlowDirection = controller.EffectiveFlowDirection;
			}

#if IOS || MACCATALYST
			// An explicit ancestor can be removed without changing the effective direction.
			if ((target is ProgressBar
#if MACCATALYST
				or DatePicker or TimePicker
#endif
				) && target is VisualElement { FlowDirection: FlowDirection.MatchParent } view &&
				previousDirection == controller.EffectiveFlowDirection)
			{
				view.Handler?.UpdateValue(nameof(VisualElement.FlowDirection));
			}
#endif
		}

		internal static void SetFlowDirectionFromParent(Element child)
		{
			PropagateFlowDirection(child, child.Parent);
		}

		internal static void PropagateVisual(Element target, Element source)
		{
			IVisualController targetController = target as IVisualController;
			if (targetController == null)
				return;

			if (targetController.Visual != VisualMarker.MatchParent)
			{
				targetController.EffectiveVisual = targetController.Visual;
				return;
			}

			if (source is IVisualController sourceController)
				targetController.EffectiveVisual = sourceController.EffectiveVisual;
		}

		internal static void SetVisualFromParent(Element child)
		{
			PropagateVisual(child, child.Parent);
		}

		internal static void PropagateWindow(Element target, Element source)
		{
			var controller = target as IWindowController;
			if (controller == null)
				return;

			var sourceController = source as IWindowController;

			controller.Window = sourceController?.Window;
		}

		internal static void SetWindowFromParent(Element child)
		{
			PropagateWindow(child, child.Parent);
		}
	}
}
