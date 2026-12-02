#nullable enable
using System;
using Microsoft.Maui.Primitives;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WRect = global::Windows.Foundation.Rect;
using WSize = global::Windows.Foundation.Size;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;

namespace Microsoft.Maui.Platform
{
	public partial class LayoutPanel : MauiPanel
	{
		const int BackgroundLayerZIndex = int.MinValue;
		Canvas? _backgroundLayer;
		RectangleGeometry? _boundsClip;
		public bool ClipsToBounds { get; set; }

		// Creates a MauiLayoutAutomationPeer so a Layout's AutomationId is visible to UI Automation
		// clients while keeping anonymous layouts out of the screen-reader tree. On net10/main the peer
		// is internal; the net11 version (https://github.com/dotnet/maui/pull/35597) makes it public.
		protected override AutomationPeer OnCreateAutomationPeer()
		{
			return new MauiLayoutAutomationPeer(this);
		}

		// TODO: Possibly reconcile this code with ViewHandlerExtensions.LayoutVirtualView
		// If you make changes here please review if those changes should also
		// apply to ViewHandlerExtensions.LayoutVirtualView
		protected override WSize ArrangeOverride(WSize finalSize)
		{
			var actual = base.ArrangeOverride(finalSize);

			if (_backgroundLayer is not null)
			{
				_backgroundLayer.Measure(finalSize);
				_backgroundLayer.Arrange(new WRect(0, 0, finalSize.Width, finalSize.Height));
			}

			// Border shape clipping is applied to ContentPanel's stationary clip host.
			// This rectangular clip handles explicit clipping and constrained stack overflow.
			if (ClipsToBounds || HasConstrainedStackOverflow(finalSize))
			{
				_boundsClip ??= new RectangleGeometry();
				_boundsClip.Rect = new WRect(0, 0, finalSize.Width, finalSize.Height);
				Clip = _boundsClip;
			}
			else
			{
				Clip = null;
			}

			return actual;
		}

		bool HasConstrainedStackOverflow(WSize finalSize)
		{
			if (CrossPlatformLayout is not IStackLayout stack)
			{
				return false;
			}

			bool constrainWidth = Dimension.IsExplicitSet(stack.Width);
			bool constrainHeight = Dimension.IsExplicitSet(stack.Height);
			if (!constrainWidth && !constrainHeight)
			{
				return false;
			}

			for (int i = 0; i < stack.Count; i++)
			{
				var child = stack[i];
				if (child.Visibility != Maui.Visibility.Visible)
				{
					continue;
				}

				var frame = child.Frame;
				var margin = child.Margin;
				// Don't count overhang that is fully accounted for by a negative margin on that edge.
				if ((constrainWidth && (frame.Left < Math.Min(0, margin.Left) || frame.Right + Math.Min(0, margin.Right) > finalSize.Width)) ||
					(constrainHeight && (frame.Top < Math.Min(0, margin.Top) || frame.Bottom + Math.Min(0, margin.Bottom) > finalSize.Height)))
				{
					return true;
				}
			}

			return false;
		}

		public void UpdateInputTransparent(bool inputTransparent, Brush? background)
		{
			if (inputTransparent)
			{
				MakeInputTransparent(background);
			}
			else
			{
				MakeInputVisible(background);
			}
		}

		void MakeInputTransparent(Brush? background)
		{
			Background = null;

			if (background == null)
			{
				// If the background is null, we don't need the background layer
				RemoveBackgroundLayer();
			}
			else
			{
				// Add the background layer to handle the background brush
				AddBackgroundLayer();
				_backgroundLayer!.Background = background;
			}
		}

		void MakeInputVisible(Brush? background)
		{
			// If we aren't input transparent, we don't need the background layer hack
			RemoveBackgroundLayer();

			if (background == null)
			{
				// We can't have a null background, because that would allow input through
				// So we'll make the background color transparent (visually the same as null, but consumes input)
				background = new WSolidColorBrush(UI.Colors.Transparent);
			}

			Background = background;
		}

		void AddBackgroundLayer()
		{
			// In WinUI, once a control has hit testing disabled, all of its child controls
			// also have hit testing disabled. The exception is a Panel with its
			// Background Brush set to `null`; the Panel will be invisible to hit testing, but its
			// children will work just fine.

			// In order to handle the situation where we need the layout to be invisible to hit testing,
			// the child controls to be visible to hit testing, *and* we need to support non-null
			// background brushes, we append another empty Panel which is invisible to hit testing; that
			// Panel will be our Background brush. We force it behind real layout children using ZIndex.

			if (_backgroundLayer == null)
			{
				_backgroundLayer = new Canvas { IsHitTestVisible = false };
				Canvas.SetZIndex(_backgroundLayer, BackgroundLayerZIndex);
			}

			if (!CachedChildren.Contains(_backgroundLayer))
			{
				CachedChildren.Add(_backgroundLayer);
			}
		}

		void RemoveBackgroundLayer()
		{
			if (_backgroundLayer == null)
			{
				return;
			}

			CachedChildren.Remove(_backgroundLayer);
			_backgroundLayer = null;
		}
	}
}