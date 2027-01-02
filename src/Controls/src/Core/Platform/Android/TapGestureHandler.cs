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

		public bool OnTapUp(MotionEvent release, bool forwardSelection, bool sendTap)
		{
			if (GetView() is not { } view)
				return false;

			// SelectionChanged can disconnect the handler. Keep the source of the in-flight tap.
			if (forwardSelection)
				ForwardSelection(view, release);

			return sendTap && OnTap(view, 1, release);
		}

		void ForwardSelection(View view, MotionEvent release)
		{
			if (view.Parent is not SelectableItemsView { IsEnabled: true, SelectionMode: not SelectionMode.None } ||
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

		public bool OnTap(int count, MotionEvent? e) =>
			GetView() is { } view && OnTap(view, count, e);

		bool OnTap(View view, int count, MotionEvent? e)
		{
			Point point;

			if (e == null)
				point = new Point(-1, -1);
			else
				point = new Point(e.GetX(), e.GetY());

			var captured = false;

			var children = view.GetChildElements(point);

			if (children != null)
			{
				foreach (var recognizer in children.GetChildGesturesFor<TapGestureRecognizer>(recognizer => recognizer.NumberOfTapsRequired == count))
				{
					if (!CheckButtonMask(recognizer, e))
						continue;

					recognizer.SendTapped(view, relativeTo => e.CalculatePosition(GetView(), relativeTo));
					captured = true;
				}
			}

			if (captured)
				return captured;

			foreach (var gestureRecognizer in TapGestureRecognizers(view, count))
			{
				if (!CheckButtonMask(gestureRecognizer, e))
					continue;

				gestureRecognizer.SendTapped(view, relativeTo => e.CalculatePosition(GetView(), relativeTo));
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
			return view != null && view.GestureRecognizersOrEmpty.OfType<TapGestureRecognizer>().Any()
								|| GetChildElements().GetChildGesturesFor<TapGestureRecognizer>().Any();
		}

		public IEnumerable<TapGestureRecognizer> TapGestureRecognizers(int count)
		{
			var view = GetView();
			if (view == null)
				return Enumerable.Empty<TapGestureRecognizer>();

			return view.GestureRecognizersOrEmpty.GetGesturesFor<TapGestureRecognizer>(recognizer => recognizer.NumberOfTapsRequired == count);
		}

		static IEnumerable<TapGestureRecognizer> TapGestureRecognizers(View view, int count)
			=> view.GestureRecognizers.GetGesturesFor<TapGestureRecognizer>(recognizer => recognizer.NumberOfTapsRequired == count);
	}
}