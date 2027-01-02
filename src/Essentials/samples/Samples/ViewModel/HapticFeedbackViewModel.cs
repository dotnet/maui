using System;
using System.Windows.Input;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Devices;

namespace Samples.ViewModel
{
	public class HapticFeedbackViewModel : BaseViewModel
	{
		bool isSupported = HapticFeedback.IsSupported;

		public HapticFeedbackViewModel()
		{
			PerformCommand = new Command<HapticFeedbackType>(OnPerform);
		}

		public ICommand PerformCommand { get; }

		public bool IsSupported
		{
			get => isSupported;
			set => SetProperty(ref isSupported, value);
		}

		void OnPerform(HapticFeedbackType type)
		{
			try
			{
				HapticFeedback.Perform(type);
			}
			catch (FeatureNotSupportedException)
			{
				IsSupported = false;
			}
			catch (Exception ex)
			{
				DisplayAlertAsync($"Unable to HapticFeedback: {ex.Message}");
			}
		}
	}
}
