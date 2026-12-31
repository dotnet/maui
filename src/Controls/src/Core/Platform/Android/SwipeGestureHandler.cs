#nullable disable
using System;
using System.Linq;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls.Platform
{
	internal class SwipeGestureHandler
	{
		Func<double, double> PixelTranslation
		{
			get
			{
				return (input) =>
				{
					var context = GetView()?.Handler?.MauiContext?.Context;
					if (context == null)
						return 0;

					return context.FromPixels(input);
				};
			}
		}

		public SwipeGestureHandler(Func<View> getView)
		{
			GetView = getView;
		}

		Func<View> GetView { get; }

		public bool OnSwipe(float x, float y)
		{
			View view = GetView();

			if (view == null)
				return false;

			var result = false;
			foreach (SwipeGestureRecognizer swipeGesture in
					 view.GestureRecognizers.GetGesturesFor<SwipeGestureRecognizer>())
			{
				((ISwipeGestureController)swipeGesture).SendSwipe(view, PixelTranslation(x), PixelTranslation(y));
				result = true;
			}

			return result;
		}

		public bool OnSwipeComplete()
			=> CompleteSwipe(null);

		internal bool CompleteSwipe(float x, float y)
			=> CompleteSwipe((x, y));

		bool CompleteSwipe((float X, float Y)? displacement)
		{
			View view = GetView();

			if (view == null)
				return false;

			var context = displacement.HasValue ? view.Handler?.MauiContext?.Context : null;
			var delta = displacement.GetValueOrDefault();
			var totalX = context?.FromPixels(delta.X) ?? 0;
			var totalY = context?.FromPixels(delta.Y) ?? 0;
			foreach (SwipeGestureRecognizer swipeGesture in view.GestureRecognizers.GetGesturesFor<SwipeGestureRecognizer>())
			{
				var detected = displacement.HasValue
					? swipeGesture.DetectSwipe(view, swipeGesture.Direction, totalX, totalY)
					: ((ISwipeGestureController)swipeGesture).DetectSwipe(view, swipeGesture.Direction);
				if (detected)
				{
					return true;
				}
			}

			return false;
		}

		public bool HasAnyGestures()
		{
			var view = GetView();
			return view != null && view.GestureRecognizers.OfType<SwipeGestureRecognizer>().Any();
		}
	}
}