#nullable disable
using System.Collections.Generic;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Controls
{
	public partial class Label
	{
		int _styleUpdateDepth;
		bool _backgroundUpdatePending;
		bool _backgroundColorUpdatePending;

		internal void BeginStyleUpdate() => _styleUpdateDepth++;

		internal void EndStyleUpdate(ILabelHandler initialHandler, object initialContainer)
		{
			if (--_styleUpdateDepth != 0)
			{
				return;
			}

			var updateBackground = _backgroundUpdatePending;
			var updateBackgroundColor = _backgroundColorUpdatePending;
			_backgroundUpdatePending = _backgroundColorUpdatePending = false;

			if (!updateBackground && !updateBackgroundColor)
			{
				return;
			}

			var handler = Handler as ILabelHandler;
			var containerBeforeFlush = handler?.ContainerView;

			if (updateBackground)
			{
				base.UpdateHandlerValue(nameof(Background), true);
			}

			if (updateBackgroundColor)
			{
				base.UpdateHandlerValue(nameof(BackgroundColor), true);
			}

			var container = handler?.ContainerView;
			if (handler is null || !ReferenceEquals(Handler, handler))
			{
				return;
			}

			// A setter such as VerticalTextAlignment can change the outermost native view before the background flush.
			if (ReferenceEquals(containerBeforeFlush, container) &&
				(!ReferenceEquals(initialHandler, handler) || ReferenceEquals(initialContainer, container)))
			{
				return;
			}

			handler.UpdateValue(nameof(TranslationX));
			if (ReferenceEquals(Handler, handler) && ReferenceEquals(handler.ContainerView, container) &&
				ToolTipProperties.GetText(this) is not null)
			{
				handler.UpdateValue(nameof(IToolTipElement.ToolTip));
			}

			if (container is not null && ReferenceEquals(Handler, handler) &&
				ReferenceEquals(handler.ContainerView, container) &&
				handler.PlatformView is { } textBlock && ReferenceEquals(textBlock.Parent, container))
			{
				textBlock.ClearMappedTextBlockTransformation();
				textBlock.ClearMappedTextBlockToolTip();
			}
		}

		private protected override void UpdateHandlerValue(string property, bool valueChanged)
		{
			// Unapplying a style can temporarily clear the background before the replacement is applied.
			if (_styleUpdateDepth != 0 && valueChanged)
			{
				if (property == nameof(Background))
				{
					_backgroundUpdatePending = true;
					return;
				}

				if (property == nameof(BackgroundColor))
				{
					_backgroundColorUpdatePending = true;
					return;
				}
			}

			base.UpdateHandlerValue(property, valueChanged);
		}

		public static void MapDetectReadingOrderFromContent(LabelHandler handler, Label label) =>
			MapDetectReadingOrderFromContent((ILabelHandler)handler, label);

		public static void MapText(LabelHandler handler, Label label) =>
			MapText((ILabelHandler)handler, label);

		public static void MapDetectReadingOrderFromContent(ILabelHandler handler, Label label) =>
			Platform.TextBlockExtensions.UpdateDetectReadingOrderFromContent(handler.PlatformView, label);

		public static void MapText(ILabelHandler handler, Label label) =>
			Platform.TextBlockExtensions.UpdateText(handler.PlatformView, label);

		public static void MapLineBreakMode(ILabelHandler handler, Label label) =>
			handler.PlatformView?.UpdateLineBreakMode(label);

		public static void MapMaxLines(ILabelHandler handler, Label label) =>
			handler.PlatformView?.UpdateMaxLines(label);

		protected override Size ArrangeOverride(Rect bounds)
		{
			var size = base.ArrangeOverride(bounds);

			RecalculateSpanPositions();

			return size;
		}

		void RecalculateSpanPositions()
		{
			if (Handler is not ILabelHandler labelHandler)
			{
				return;
			}

			var platformView = labelHandler.PlatformView;
			var virtualView = labelHandler.VirtualView as Label;
			if (platformView is null || virtualView is null)
			{
				return;
			}

			var formatted = virtualView.FormattedText;
			if (formatted is null)
			{
				return;
			}

			platformView.RecalculateSpanPositions(formatted);
		}
	}
}