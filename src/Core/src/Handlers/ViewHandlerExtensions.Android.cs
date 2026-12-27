using System;
using System.Runtime.CompilerServices;
using Android.Content;
using Android.Views;
using Android.Widget;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using static Android.Views.View;
using PlatformView = Android.Views.View;

namespace Microsoft.Maui
{
	internal static partial class ViewHandlerExtensions
	{
		// TODO: Possibly reconcile this code with LayoutViewGroup.OnLayout
		// If you make changes here please review if those changes should also
		// apply to LayoutViewGroup.OnLayout
		internal static Size LayoutVirtualView(
			this IPlatformViewHandler viewHandler,
			int l, int t, int r, int b,
			ICrossPlatformLayout? layout = null)
		{
			var context = viewHandler.MauiContext?.Context;
			var virtualView = viewHandler.VirtualView;
			var platformView = viewHandler.PlatformView;

			if (context == null || virtualView == null || platformView == null)
			{
				return Size.Zero;
			}

			var destination = context.ToCrossPlatformRectInReferenceFrame(l, t, r, b);
			return layout is null ? virtualView.Arrange(destination) : layout.CrossPlatformArrange(destination);
		}

		// TODO: Possibly reconcile this code with LayoutViewGroup.OnMeasure
		// If you make changes here please review if those changes should also
		// apply to LayoutViewGroup.OnMeasure
		internal static Size MeasureVirtualView(
			this IPlatformViewHandler viewHandler,
			int widthMeasureSpec,
			int heightMeasureSpec,
			ICrossPlatformLayout? layout = null)
		{
			var context = viewHandler.MauiContext?.Context;
			var virtualView = viewHandler.VirtualView;
			var platformView = viewHandler.PlatformView;

			if (context == null || virtualView == null || platformView == null)
			{
				return Size.Zero;
			}

			var deviceIndependentWidth = widthMeasureSpec.ToDouble(context);
			var deviceIndependentHeight = heightMeasureSpec.ToDouble(context);

			var widthMode = MeasureSpecExtensions.GetMode(widthMeasureSpec);
			var heightMode = MeasureSpecExtensions.GetMode(heightMeasureSpec);

			var measure = layout is null
				? virtualView.Measure(deviceIndependentWidth, deviceIndependentHeight)
				: layout.CrossPlatformMeasure(deviceIndependentWidth, deviceIndependentHeight);

			// If the measure spec was exact, we should return the explicit size value, even if the content
			// measure came out to a different size
			var width = widthMode == MeasureSpecMode.Exactly ? deviceIndependentWidth : measure.Width;
			var height = heightMode == MeasureSpecMode.Exactly ? deviceIndependentHeight : measure.Height;

			var platformWidth = context.ToPixels(width);
			var platformHeight = context.ToPixels(height);

			// Minimum values win over everything
			platformWidth = Math.Max(platformView.MinimumWidth, platformWidth);
			platformHeight = Math.Max(platformView.MinimumHeight, platformHeight);

			return new Size(platformWidth, platformHeight);
		}

		internal static Size GetDesiredSizeFromHandler(this IViewHandler viewHandler, double widthConstraint, double heightConstraint)
		{
			var context = viewHandler.MauiContext?.Context;
			var platformView = viewHandler.ToPlatform();
			var virtualView = viewHandler.VirtualView;

			if (platformView == null || virtualView == null || context == null)
			{
				return Size.Zero;
			}

			// Create a spec to handle the native measure
			var widthSpec = context.CreateMeasureSpec(widthConstraint, virtualView.Width, virtualView.MinimumWidth, virtualView.MaximumWidth);
			var heightSpec = context.CreateMeasureSpec(heightConstraint, virtualView.Height, virtualView.MinimumHeight, virtualView.MaximumHeight);

			var packed = PlatformInterop.MeasureAndGetWidthAndHeight(platformView, widthSpec, heightSpec);
			var measuredWidth = (int)(packed >> 32);
			var measuredHeight = (int)(packed & 0xffffffffL);

			// Convert back to xplat sizes for the return value
			return context.FromPixels(measuredWidth, measuredHeight);
		}

		internal static void PlatformArrangeHandler(this IViewHandler viewHandler, Rect frame, CommandMapper? commandMapper = null)
		{
			var platformView = viewHandler.ToPlatform();

			var context = viewHandler.MauiContext?.Context;
			var mauiContext = viewHandler.MauiContext;

			if (!platformView.IsAlive() || mauiContext == null || context == null)
			{
				return;
			}

			if (frame.Width < 0 || frame.Height < 0)
			{
				// This is a legacy layout value from Controls, nothing is actually laying out yet so we just ignore it
				return;
			}

			var (left, top, right, bottom) = context.ToPixels(frame);

			// Mirrors within an RTL parent's padded content box so asymmetric padding (e.g. landscape display-cutout insets)
			// doesn't shift the child (dotnet/maui#36543). Done in Java to avoid a peer lookup of the parent.
			PlatformInterop.LayoutView(platformView, left, top, right, bottom);

			if (commandMapper is null)
				Handlers.ViewHandler.InvokeFrame(viewHandler, frame);
			else if (viewHandler.VirtualView is IElement element)
				commandMapper.InvokeBoxingArgsIfRead(viewHandler, element, nameof(IView.Frame), frame, Handlers.ViewHandler.BuiltInFrameCommand);
		}

		/// <summary>
		/// The measure pass might have an Unspecified/AtMost measure specs,
		/// and this means the text is probably on the edge of the view.
		/// This is because the view is trying to take up the least amount of 
		/// space possible.
		/// In order to finally place the text in the correct position,
		/// we need to measure it again with more exact/final sizes.
		/// </summary>
		internal static void PrepareForTextViewArrange(this IViewHandler handler, Rect frame)
		{
			if (frame.Width < 0 || frame.Height < 0)
			{
				return;
			}

			var platformView = handler.ToPlatform();
			if (platformView == null)
			{
				return;
			}

			var virtualView = handler.VirtualView;
			if (virtualView == null)
			{
				return;
			}

			// Depending on our layout situation, the TextView may need an additional measurement pass at the final size
			// in order to properly handle any TextAlignment properties and some internal bookkeeping
			if (virtualView.NeedsExactMeasure())
			{
				platformView.Measure(platformView.MakeMeasureSpecExact(frame.Width), platformView.MakeMeasureSpecExact(frame.Height));
			}
		}

		static bool NeedsExactMeasure(this IView virtualView)
		{
			if (virtualView.VerticalLayoutAlignment != Primitives.LayoutAlignment.Fill
				&& virtualView.HorizontalLayoutAlignment != Primitives.LayoutAlignment.Fill)
			{
				// Layout Alignments of Start, Center, and End will be laying out the TextView at its measured size,
				// so we won't need another pass with MeasureSpecMode.Exactly
				return false;
			}

			if (virtualView.Width >= 0 && virtualView.Height >= 0)
			{
				// If the Width and Height are both explicit, then we've already done MeasureSpecMode.Exactly in 
				// both dimensions; no need to do it again
				return false;
			}

			// We're going to need a second measurement pass so TextView can properly handle alignments
			return true;
		}

		internal static int MakeMeasureSpecExact(this PlatformView view, double size)
		{
			// Convert to a native size to create the spec for measuring
			var deviceSize = (int)view.ToPixels(size);
			return MeasureSpecMode.Exactly.MakeMeasureSpec(deviceSize);
		}
	}
}
