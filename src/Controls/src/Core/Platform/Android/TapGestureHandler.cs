using System;
using System.Collections.Generic;
using System.Linq;
using Android.Views;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls.Platform
{
	internal class TapGestureHandler
	{
		public TapGestureHandler(Func<View?> getView, Func<IList<GestureElement>> getChildElements)
		{
			GetView = getView;
			GetChildElements = getChildElements;
		}

		Func<IList<GestureElement>> GetChildElements { get; }
		Func<View?> GetView { get; }

		public void OnSingleTapUp(MotionEvent release)
		{
			if (GetView() is not View { Parent: SelectableItemsView { IsEnabled: true, SelectionMode: not SelectionMode.None } } view ||
				view is ItemsView ||
				view.Handler is not IPlatformViewHandler handler ||
				handler.PlatformView is not { Clickable: false } platformView ||
				!HasAnyGestures())
			{
				return;
			}

			var touchTarget = handler.ContainerView ?? platformView;
			float x = release.GetX();
			float y = release.GetY();
			if (x < 0 || y < 0 || x >= touchTarget.Width || y >= touchTarget.Height)
			{
				return;
			}

			// A gesture on the template root consumes the touch before the item's native click listener.
			if (touchTarget.Parent is ItemContentView { Clickable: true } itemContent)
			{
				itemContent.ClickOn();
			}
		}

		public void OnSingleClick()
		{
			// only handle click if we don't have double tap registered
			if (TapGestureRecognizers(2).Any())
				return;

			OnTap(1, null);
		}

		public bool OnTap(int count, MotionEvent? e)
		{
			Point point;

			if (e == null)
				point = new Point(-1, -1);
			else
				point = new Point(e.GetX(), e.GetY());

			var view = GetView();

			if (view == null)
				return false;

			var captured = false;

			var children = view.GetChildElements(point);

			if (children != null)
			{
				foreach (var recognizer in children.GetChildGesturesFor<TapGestureRecognizer>(recognizer => recognizer.NumberOfTapsRequired == count))
				{
					if (!CheckButtonMask(recognizer, e))
						continue;

					recognizer.SendTapped(view, (view) => e.CalculatePosition(GetView(), view));
					captured = true;
				}
			}

			if (captured)
				return captured;

			IEnumerable<TapGestureRecognizer> gestureRecognizers = TapGestureRecognizers(count);
			foreach (var gestureRecognizer in gestureRecognizers)
			{
				if (!CheckButtonMask(gestureRecognizer, e))
					continue;

				gestureRecognizer.SendTapped(view, (view) => e.CalculatePosition(GetView(), view));
				captured = true;
			}

			return captured;

			bool CheckButtonMask(TapGestureRecognizer tapGestureRecognizer, MotionEvent? motionEvent)
			{
				if (tapGestureRecognizer.Buttons == ButtonsMask.Secondary)
				{
					var buttonState = motionEvent?.ButtonState ?? MotionEventButtonState.Primary;

					return
						buttonState == MotionEventButtonState.Secondary ||
						buttonState == MotionEventButtonState.StylusSecondary;
				}

				return (tapGestureRecognizer.Buttons & ButtonsMask.Primary) == ButtonsMask.Primary;
			}
		}

		public bool HasAnyGestures()
		{
			var view = GetView();
			return view != null && view.GestureRecognizers.OfType<TapGestureRecognizer>().Any()
								|| GetChildElements().GetChildGesturesFor<TapGestureRecognizer>().Any();
		}

		public IEnumerable<TapGestureRecognizer> TapGestureRecognizers(int count)
		{
			var view = GetView();
			if (view == null)
				return Enumerable.Empty<TapGestureRecognizer>();

			return view.GestureRecognizers.GetGesturesFor<TapGestureRecognizer>(recognizer => recognizer.NumberOfTapsRequired == count);
		}

	}
}