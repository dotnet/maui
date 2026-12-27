#if __IOS__ || MACCATALYST
using PlatformView = UIKit.UIView;
#elif MONOANDROID
using PlatformView = Android.Widget.EditText;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.Control;
#endif

#if __IOS__ || MACCATALYST || MONOANDROID || WINDOWS
using Microsoft.Maui.Platform;
#endif

namespace Microsoft.Maui.Handlers
{
	/// <summary>
	/// The <see cref="IInputBorder"/> mappings shared by the Entry, Editor, Picker, DatePicker and TimePicker handlers.
	/// </summary>
	internal static class InputBorderMapping
	{
		internal static void MapStroke(IViewHandler handler, IInputBorder border)
		{
#if WINDOWS
			(handler.PlatformView as PlatformView)?.UpdateInputBorderStroke(border);
#elif __IOS__ || MACCATALYST || MONOANDROID
			MapBorderWithBackground(handler, border);
#endif
		}

		internal static void MapStrokeThickness(IViewHandler handler, IInputBorder border)
		{
#if WINDOWS
			(handler.PlatformView as PlatformView)?.UpdateInputBorderStrokeThickness(border);
#elif __IOS__ || MACCATALYST || MONOANDROID
			MapBorderWithBackground(handler, border);
#endif
		}

		internal static void MapCornerRadius(IViewHandler handler, IInputBorder border)
		{
#if WINDOWS
			(handler.PlatformView as PlatformView)?.UpdateInputBorderCornerRadius(border);
#elif __IOS__ || MACCATALYST || MONOANDROID
			MapBorderWithBackground(handler, border);
#endif
		}

#if __IOS__ || MACCATALYST || MONOANDROID
		// On Android and iOS the border and the background are drawn by the same drawable/layer,
		// so the background mapping owns both. Only re-run it when a border is (or was) shown, so the
		// unset defaults cost nothing and leave the native look untouched.
		static void MapBorderWithBackground(IViewHandler handler, IInputBorder border)
		{
			if (handler.PlatformView is not PlatformView platformView)
				return;

			if (border.HasCustomBorder() || platformView.HasInputBorder())
				handler.UpdateValue(nameof(IView.Background));
		}
#endif
	}
}
