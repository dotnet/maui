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
	internal sealed class SteppedSeekBar(Context context) : SeekBar(context)
	{
		internal IElementHandler? StepHandler { get; set; }
		ISlider? Slider => StepHandler?.VirtualView as ISlider;

		public override bool OnKeyDown(Keycode keyCode, KeyEvent? e) =>
			SliderAndroidInput.HandleKey(Slider, keyCode, LayoutDirection) || base.OnKeyDown(keyCode, e);

		public override bool PerformAccessibilityAction(AccessibilityAction action, Bundle? arguments) =>
			SliderAndroidInput.HandleAdjustment(Slider, action) ?? base.PerformAccessibilityAction(action, arguments);

		public override void OnInitializeAccessibilityNodeInfo(AccessibilityNodeInfo? info)
		{
			base.OnInitializeAccessibilityNodeInfo(info);
			SliderAndroidInput.UpdateNode(Slider, info);
		}
	}

	internal sealed class SteppedMaterialSlider(Context context) : MaterialSlider(context)
	{
		StepNodeProvider? _provider;
		IElementHandler? _stepHandler;
		ISlider? Slider => _stepHandler?.VirtualView as ISlider;

		internal void SetStepHandler(IElementHandler? handler)
		{
			_stepHandler = handler;
			if (_provider is not null)
				_provider.StepHandler = handler;
		}

		public override bool OnKeyDown(Keycode keyCode, KeyEvent e) =>
			SliderAndroidInput.HandleKey(Slider, keyCode, LayoutDirection) || base.OnKeyDown(keyCode, e);

		public override AccessibilityNodeProvider? AccessibilityNodeProvider
		{
			get
			{
				var nativeProvider = base.AccessibilityNodeProvider;
				if (nativeProvider is null || Slider is not ISlider slider || !SliderSteps.TryCreate(slider, out _))
					return nativeProvider;
				return _provider ??= new StepNodeProvider(nativeProvider) { StepHandler = _stepHandler };
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				SetStepHandler(null);
				_provider?.Dispose();
				_provider = null;
			}

			base.Dispose(disposing);
		}

		sealed class StepNodeProvider(AccessibilityNodeProvider nativeProvider) : AccessibilityNodeProvider
		{
			internal IElementHandler? StepHandler { get; set; }
			ISlider? Slider => StepHandler?.VirtualView as ISlider;

			public override AccessibilityNodeInfo? CreateAccessibilityNodeInfo(int virtualViewId)
			{
				var node = nativeProvider.CreateAccessibilityNodeInfo(virtualViewId);
				if (virtualViewId >= 0)
					SliderAndroidInput.UpdateNode(Slider, node);
				return node;
			}

			public override AccessibilityNodeInfo? FindFocus(NodeFocus focus)
			{
				var node = nativeProvider.FindFocus(focus);
				SliderAndroidInput.UpdateNode(Slider, node);
				return node;
			}

			public override bool PerformAction(int virtualViewId, AccessibilityAction action, Bundle? arguments) =>
				(virtualViewId >= 0 ? SliderAndroidInput.HandleAdjustment(Slider, action) : null) ??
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
			return direction != 0 && (slider is { IsEnabled: false }
				? SliderSteps.TryCreate(slider, out _)
				: SliderSteps.TryMove(slider, direction));
		}

		// Null delegates to native handling; false rejects a stepped action without falling through.
		internal static bool? HandleAdjustment(ISlider? slider, AccessibilityAction action)
		{
			int direction = action switch
			{
				AccessibilityAction.ScrollForward => 1,
				AccessibilityAction.ScrollBackward => -1,
				_ => 0
			};
			if (direction == 0)
				return null;
			if (slider is { IsEnabled: false })
				return SliderSteps.TryCreate(slider, out _) ? false : null;
			return SliderSteps.TryMove(slider, direction) ? true : null;
		}

		internal static void UpdateNode(ISlider? slider, AccessibilityNodeInfo? node)
		{
			if (node is not null && slider is not null && SliderSteps.TryCreate(slider, out _) &&
				OperatingSystem.IsAndroidVersionAtLeast(30))
				node.StateDescription = slider.Value.ToString("G", CultureInfo.CurrentCulture);
		}
	}
}
