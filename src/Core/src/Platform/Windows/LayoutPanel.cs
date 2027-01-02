#nullable enable
using System;
using Microsoft.Maui.Primitives;
using Microsoft.UI.Xaml;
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
		WSize? _singleAxisClipSize;
		bool _clipWidth;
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
			_singleAxisClipSize = null;
			var actual = base.ArrangeOverride(finalSize);

			if (_backgroundLayer is not null)
			{
				_backgroundLayer.Measure(finalSize);
				_backgroundLayer.Arrange(new WRect(0, 0, finalSize.Width, finalSize.Height));
			}

			// Border shape clipping is applied to ContentPanel's stationary clip host.
			// This rectangular clip handles explicit clipping and constrained stack overflow.
			if (ClipsToBounds)
			{
				SetBoundsClip(new WRect(0, 0, finalSize.Width, finalSize.Height));
			}
			else
			{
				var (clipWidth, clipHeight) = GetConstrainedStackClipAxes(finalSize);
				if (clipWidth != clipHeight)
				{
					_singleAxisClipSize = finalSize;
					_clipWidth = clipWidth;
					UpdateConstrainedStackClip();
				}
				else
				{
					SetBoundsClip(clipWidth ? new WRect(0, 0, finalSize.Width, finalSize.Height) : null);
				}
			}

			return actual;
		}

		void SetBoundsClip(WRect? clipBounds)
		{
			if (clipBounds is { } bounds)
			{
				_boundsClip ??= new RectangleGeometry();
				if (!_boundsClip.Rect.Equals(bounds))
				{
					_boundsClip.Rect = bounds;
				}

				if (Clip != _boundsClip)
				{
					Clip = _boundsClip;
				}
			}
			else if (Clip is not null)
			{
				Clip = null;
			}
		}

		(bool Width, bool Height) GetConstrainedStackClipAxes(WSize finalSize)
		{
			// A custom stack or manager may arrange children differently.
			if (CrossPlatformLayout is not IStackLayout stack || stack is not IStackLayoutOrientation orientation ||
				!RuntimeFeature.IsWindowsAutomaticStackClippingEnabled)
			{
				return default;
			}

			bool constrainWidth = Dimension.IsExplicitSet(stack.Width);
			bool constrainHeight = Dimension.IsExplicitSet(stack.Height);
			if (!constrainWidth && !constrainHeight)
			{
				return default;
			}

			if (orientation.IsHorizontal is not bool horizontal)
			{
				return default;
			}

			bool usesStandardSlots = orientation.UsesStandardSlots;
			double spacing = stack.Spacing;
			if (spacing < 0 && usesStandardSlots && (horizontal ? constrainWidth : constrainHeight) &&
				StackContentFitsWithOverlap(stack, horizontal, horizontal ? finalSize.Width : finalSize.Height))
			{
				if (horizontal)
					constrainWidth = false;
				else
					constrainHeight = false;
			}

			if (!constrainWidth && !constrainHeight)
			{
				return default;
			}

			var padding = stack.Padding;
			double left = Math.Min(0, padding.Left);
			double top = Math.Min(0, padding.Top);
			double right = finalSize.Width - Math.Min(0, padding.Right);
			double bottom = finalSize.Height - Math.Min(0, padding.Bottom);
			bool trackStackSlots = usesStandardSlots && (horizontal ? constrainWidth : constrainHeight);
			double slotStart = horizontal ? padding.Left : padding.Top;
			bool clipWidth = false, clipHeight = false;

			for (int i = 0; i < stack.Count; i++)
			{
				var child = stack[i];
				if (child.Visibility == Maui.Visibility.Collapsed)
				{
					continue;
				}

				if (child.Visibility == Maui.Visibility.Visible)
				{
					var frame = child.Frame;
					var margin = child.Margin;
					// Grid slots cannot be reconstructed from the child sizes. On their stacking
					// axis check the trailing edge only, so an intentional leading offset is not clipped.
					if (constrainWidth && !clipWidth)
					{
						double leftLimit = horizontal ? Math.Min(0, slotStart) : left;
						clipWidth = ((!horizontal || usesStandardSlots) && frame.Left < leftLimit + Math.Min(0, margin.Left)) ||
							frame.Right + Math.Min(0, margin.Right) > right;
					}

					if (constrainHeight && !clipHeight)
					{
						double topLimit = horizontal ? top : Math.Min(0, slotStart);
						clipHeight = ((horizontal || usesStandardSlots) && frame.Top < topLimit + Math.Min(0, margin.Top)) ||
							frame.Bottom + Math.Min(0, margin.Bottom) > bottom;
					}

					if (clipWidth && clipHeight)
					{
						return (true, true);
					}
				}

				if (trackStackSlots)
				{
					// Match each manager's cursor arithmetic at fractional positions.
					if (horizontal)
					{
						slotStart += child.DesiredSize.Width;
						slotStart += spacing;
					}
					else
					{
						slotStart += child.DesiredSize.Height + spacing;
					}
				}
			}

			return (clipWidth, clipHeight);
		}

		internal void UpdateConstrainedStackClip()
		{
			if (_singleAxisClipSize is not { } finalSize || ClipsToBounds || CrossPlatformLayout is not IStackLayout stack)
			{
				return;
			}

			double min = 0;
			double max = _clipWidth ? finalSize.Height : finalSize.Width;
			for (int i = 0; i < stack.Count; i++)
			{
				var child = stack[i];
				if (child.Visibility != Maui.Visibility.Visible)
				{
					continue;
				}

				var frame = child.Frame;
				min = Math.Min(min, _clipWidth ? frame.Top : frame.Left);
				max = Math.Max(max, _clipWidth ? frame.Bottom : frame.Right);
			}

			var children = CachedChildren;
			for (int i = 0; i < children.Count; i++)
			{
				if (children[i] is not FrameworkElement child || child.Visibility != Microsoft.UI.Xaml.Visibility.Visible ||
					(child.RenderTransform is null && child.Projection is null))
				{
					continue;
				}

				var bounds = child.TransformToVisual(this).TransformBounds(
					new WRect(0, 0, child.ActualWidth, child.ActualHeight));
				double start = _clipWidth ? bounds.Top : bounds.Left;
				double end = _clipWidth ? bounds.Bottom : bounds.Right;
				if (double.IsFinite(start) && double.IsFinite(end))
				{
					min = Math.Min(min, start);
					max = Math.Max(max, end);
				}
			}

			SetBoundsClip(_clipWidth
				? new WRect(0, min, finalSize.Width, max - min)
				: new WRect(min, 0, max - min, finalSize.Height));
		}

		static bool StackContentFitsWithOverlap(IStackLayout stack, bool horizontal, double available)
		{
			var padding = stack.Padding;

			// Positive trailing padding does not move any arranged child.
			double extent = 0;
			int count = 0;
			for (int i = 0; i < stack.Count; i++)
			{
				var child = stack[i];
				if (child.Visibility == Maui.Visibility.Collapsed)
				{
					continue;
				}

				var desired = child.DesiredSize;
				extent += horizontal ? desired.Width : desired.Height;
				count++;
			}

			if (count < 2)
			{
				return false;
			}

			extent += stack.Spacing * (count - 1);
			extent += horizontal ? padding.Left + Math.Min(0, padding.Right) : padding.Top + Math.Min(0, padding.Bottom);
			// Allow sub-pixel rounding noise from summing fractional margins and spacing.
			const double extentTolerance = 1e-6;
			return extent - available <= extentTolerance;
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

		// The background layer is owned by this panel, but handlers clear CachedChildren when
		// (re)building the logical children. Re-append it afterwards so it stays last and does not
		// shift logical child indexes.
		internal void RestoreBackgroundLayer()
		{
			if (_backgroundLayer is not null && !CachedChildren.Contains(_backgroundLayer))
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