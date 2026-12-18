#nullable disable
using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Microsoft.Maui.Handlers
{
	public partial class StepperHandler : ViewHandler<IStepper, MauiStepper>
	{
		protected override MauiStepper CreatePlatformView() => new MauiStepper();

		protected override void ConnectHandler(MauiStepper platformView)
		{
			platformView.ValueChanged += OnValueChanged;
			platformView.GotFocus += OnFocusChanged;
			platformView.LostFocus += OnFocusChanged;

			base.ConnectHandler(platformView);
		}

		protected override void DisconnectHandler(MauiStepper platformView)
		{
			platformView.ValueChanged -= OnValueChanged;
			platformView.GotFocus -= OnFocusChanged;
			platformView.LostFocus -= OnFocusChanged;

			base.DisconnectHandler(platformView);
		}

		public static void MapMinimum(IStepperHandler handler, IStepper stepper)
		{
			handler.PlatformView?.UpdateMinimum(stepper);
		}

		public static void MapMaximum(IStepperHandler handler, IStepper stepper)
		{
			handler.PlatformView?.UpdateMaximum(stepper);
		}

		public static void MapIncrement(IStepperHandler handler, IStepper stepper)
		{
			handler.PlatformView?.UpdateInterval(stepper);
		}

		public static void MapValue(IStepperHandler handler, IStepper stepper)
		{
			handler.PlatformView?.UpdateValue(stepper);
		}

		// This is a Windows-specific mapping
		public static void MapBackground(IStepperHandler handler, IStepper view)
		{
			handler.PlatformView?.UpdateBackground(view);
		}

		void OnFocusChanged(object sender, RoutedEventArgs e)
		{
			if (sender is not MauiStepper stepper || stepper != PlatformView)
				return;

			// A button can lose focus to another button in the same template.
			var focusedElement = stepper.XamlRoot is { } root
				? FocusManager.GetFocusedElement(root) as DependencyObject
				: null;

			for (var element = focusedElement; element is UIElement; element = VisualTreeHelper.GetParent(element))
			{
				if (element == stepper)
				{
					UpdateIsFocused(true);
					return;
				}
			}

			UpdateIsFocused(false);
		}

		void OnValueChanged(object sender, EventArgs e)
		{
			if (VirtualView == null || PlatformView == null)
				return;

			if (VirtualView.Value != PlatformView.Value)
			{
				VirtualView.Value = PlatformView.Value;
			}
		}
	}
}