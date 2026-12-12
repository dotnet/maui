using Android.Content;
using Android.Views;
using Microsoft.Maui.Graphics;
using AView = Android.Views.View;

namespace Microsoft.Maui.Controls.Platform;

internal static class MotionEventExtensions
{
	public static bool IsSecondary(this MotionEvent me)
	{
		var buttonState = me?.ButtonState ?? MotionEventButtonState.Primary;

		return
		  buttonState == MotionEventButtonState.Secondary ||
		  buttonState == MotionEventButtonState.StylusSecondary;
	}

	internal static Point? CalculatePosition(this MotionEvent? e, IElement? sourceElement, IElement? relativeElement)
	{
		var context = sourceElement?.Handler?.MauiContext?.Context;

		if (context == null)
			return null;

		if (e == null)
			return null;

		if (relativeElement == null)
		{
			return new Point(context.FromPixels(e.RawX), context.FromPixels(e.RawY));
		}

		if (relativeElement == sourceElement)
		{
			return new Point(context.FromPixels(e.GetX()), context.FromPixels(e.GetY()));
		}

		if (relativeElement?.Handler?.PlatformView is AView aView)
		{
			var location = aView.GetLocationOnScreenPx();

			var x = e.RawX - location.X;
			var y = e.RawY - location.Y;

			return new Point(context.FromPixels(x), context.FromPixels(y));
		}

		return null;
	}

	internal static Point? CalculatePositionFromSnapshot(Context? context, IElement? sourceElement, IElement? relativeElement, Point localPosition, Point rawPosition)
	{
		if (context == null)
		{
			return null;
		}

		if (relativeElement == null)
		{
			return new Point(context.FromPixels(rawPosition.X), context.FromPixels(rawPosition.Y));
		}

		if (relativeElement == sourceElement)
		{
			return new Point(context.FromPixels(localPosition.X), context.FromPixels(localPosition.Y));
		}

		if (relativeElement.Handler?.PlatformView is AView aView)
		{
			var location = aView.GetLocationOnScreenPx();

			var x = rawPosition.X - location.X;
			var y = rawPosition.Y - location.Y;

			return new Point(context.FromPixels(x), context.FromPixels(y));
		}

		return null;
	}
}
