using System;
using System.Globalization;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Views.Accessibility;
using Android.Widget;
using AccessibilityAction = Android.Views.Accessibility.Action;
using MaterialSlider = Google.Android.Material.Slider.Slider;

namespace Microsoft.Maui.Handlers
{
	internal sealed class SteppedSeekBar(Context context, Func<ISlider?> getSlider) : SeekBar(context)
	{
		public override bool OnKeyDown(Keycode keyCode, KeyEvent? e) =>
			SliderAndroidInput.HandleKey(getSlider(), keyCode, LayoutDirection) || base.OnKeyDown(keyCode, e);

		public override bool PerformAccessibilityAction(AccessibilityAction action, Bundle? arguments) =>
			SliderAndroidInput.HandleAdjustment(getSlider(), action) || base.PerformAccessibilityAction(action, arguments);

		public override void OnInitializeAccessibilityNodeInfo(AccessibilityNodeInfo? info)
		{
			base.OnInitializeAccessibilityNodeInfo(info);
			SliderAndroidInput.UpdateNode(getSlider(), info);
		}
	}

	internal sealed class SteppedMaterialSlider(Context context, Func<ISlider?> getSlider) : MaterialSlider(context)
	{
		StepNodeProvider? _provider;

		public override bool OnKeyDown(Keycode keyCode, KeyEvent e) =>
			SliderAndroidInput.HandleKey(getSlider(), keyCode, LayoutDirection) || base.OnKeyDown(keyCode, e);

		public override AccessibilityNodeProvider? AccessibilityNodeProvider
		{
			get
			{
				var nativeProvider = base.AccessibilityNodeProvider;
				if (nativeProvider is null || getSlider() is not ISlider slider || !SliderSteps.TryCreate(slider, out _))
					return nativeProvider;
				return _provider ??= new StepNodeProvider(nativeProvider, getSlider);
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_provider?.Dispose();
				_provider = null;
			}

			base.Dispose(disposing);
		}

		sealed class StepNodeProvider(AccessibilityNodeProvider nativeProvider, Func<ISlider?> getSlider) : AccessibilityNodeProvider
		{
			public override AccessibilityNodeInfo? CreateAccessibilityNodeInfo(int virtualViewId)
			{
				var node = nativeProvider.CreateAccessibilityNodeInfo(virtualViewId);
				if (virtualViewId >= 0)
					SliderAndroidInput.UpdateNode(getSlider(), node);
				return node;
			}

			public override AccessibilityNodeInfo? FindFocus(NodeFocus focus)
			{
				var node = nativeProvider.FindFocus(focus);
				SliderAndroidInput.UpdateNode(getSlider(), node);
				return node;
			}

			public override bool PerformAction(int virtualViewId, AccessibilityAction action, Bundle? arguments) =>
				(virtualViewId >= 0 && SliderAndroidInput.HandleAdjustment(getSlider(), action)) ||
				nativeProvider.PerformAction(virtualViewId, action, arguments);
		}
	}

	static class SliderAndroidInput
	{
		internal static bool HandleKey(ISlider? slider, Keycode key, LayoutDirection layoutDirection)
		{
			int horizontal = layoutDirection == LayoutDirection.Rtl ? -1 : 1;
			int direction = key switch
			{
				Keycode.DpadLeft => -horizontal,
				Keycode.DpadRight => horizontal,
				Keycode.Minus => -1,
				Keycode.Plus or Keycode.Equals => 1,
				_ => 0
			};
			return direction != 0 && SliderSteps.TryMove(slider, direction);
		}

		internal static bool HandleAdjustment(ISlider? slider, AccessibilityAction action) =>
			action switch
			{
				AccessibilityAction.ScrollForward => SliderSteps.TryMove(slider, 1),
				AccessibilityAction.ScrollBackward => SliderSteps.TryMove(slider, -1),
				_ => false
			};

		internal static void UpdateNode(ISlider? slider, AccessibilityNodeInfo? node)
		{
			if (node is not null && slider is not null && SliderSteps.TryCreate(slider, out _) &&
				OperatingSystem.IsAndroidVersionAtLeast(30))
				node.StateDescription = slider.Value.ToString("G", CultureInfo.CurrentCulture);
		}
	}
}
