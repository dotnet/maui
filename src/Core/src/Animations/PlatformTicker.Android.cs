using System;
using Android.Animation;
using Android.Database;
using Java.Interop;
using AApplication = Android.App.Application;
using GlobalSettings = Android.Provider.Settings.Global;

namespace Microsoft.Maui.Animations
{
	/// <inheritdoc/>
	public class PlatformTicker : Ticker, IDisposable, IEnergySaverListener
	{
		readonly IEnergySaverListenerManager _manager;
		readonly ValueAnimator _val;
		readonly DurationScaleObserver? _durationScaleObserver;
		bool _disposedValue;
		readonly DurationScaleListener? _durationScaleListener;

		/// <summary>
		/// Creates a new Android <see cref="PlatformTicker"/> object. 
		/// </summary>
		/// <param name="manager">Reference to an <see cref="IEnergySaverListenerManager"/> object to determine the energy saving status of the device.</param>
		public PlatformTicker(IEnergySaverListenerManager manager)
		{
			_manager = manager;
			_val = new ValueAnimator();
			_val.SetIntValues(0, 100); // avoid crash
			_val.RepeatCount = ValueAnimator.Infinite;
			_val.Update += (s, e) => Fire?.Invoke();

			if (!OperatingSystem.IsAndroidVersionAtLeast(26))
			{
				var resolver = AApplication.Context.ContentResolver;
				var uri = GlobalSettings.GetUriFor(GlobalSettings.AnimatorDurationScale);

				if (resolver != null && uri != null)
				{
					_durationScaleObserver = new DurationScaleObserver(CheckAnimationEnabledStatus);
					resolver.RegisterContentObserver(uri, false, _durationScaleObserver);
				}
			}

			CheckAnimationEnabledStatus();

			_manager.Add(this);

			if (OperatingSystem.IsAndroidVersionAtLeast(33))
			{
				_durationScaleListener = new DurationScaleListener(CheckAnimationEnabledStatus);
				ValueAnimator.RegisterDurationScaleChangeListener(_durationScaleListener);
			}
		}

		/// <inheritdoc/>
		public override bool IsRunning => _val.IsStarted;

		/// <inheritdoc/>
		public override void Start() => _val.Start();

		/// <inheritdoc/>
		public override void Stop() => _val.Cancel();

		/// <inheritdoc/>
		protected virtual void Dispose(bool disposing)
		{
			if (!_disposedValue)
			{
				_disposedValue = true;

				if (disposing)
				{
					_manager.Remove(this);

					if (OperatingSystem.IsAndroidVersionAtLeast(33) && _durationScaleListener != null)
					{
						ValueAnimator.UnregisterDurationScaleChangeListener(_durationScaleListener);
					}

					if (_durationScaleObserver != null)
					{
						AApplication.Context.ContentResolver?.UnregisterContentObserver(_durationScaleObserver);
						_durationScaleObserver.Dispose();
					}
				}
			}
		}

		/// <inheritdoc/>
		public void Dispose()
		{
			Dispose(disposing: true);
			GC.SuppressFinalize(this);
		}

		void IEnergySaverListener.OnStatusUpdated(bool energySaverEnabled)
		{
			// Moving in and out of power saving mode may enable/disable animations, depending on
			// some other settings; we should check 
			CheckAnimationEnabledStatus();
		}

		internal void CheckAnimationEnabledStatus()
		{
			if (_disposedValue)
				return;

			var notifyWhenStopped = !OperatingSystem.IsAndroidVersionAtLeast(26) && base.SystemEnabled && !IsRunning;
			SystemEnabled = AreAnimationsEnabled();

			if (notifyWhenStopped && !base.SystemEnabled)
				Fire?.Invoke();
		}

		static bool AreAnimationsEnabled()
		{
			if (OperatingSystem.IsAndroidVersionAtLeast(26))
			{
				// For more recent API levels, we can just check this method and be done with it
				// https://developer.android.com/reference/android/animation/ValueAnimator#areAnimatorsEnabled()
				return ValueAnimator.AreAnimatorsEnabled();
			}

			// For API levels which support power saving but not AreAnimatorsEnabled, we can check the
			// power save mode; for these API levels, power saving == ON will mean that animations are disabled
			if (Devices.Battery.EnergySaverStatus == Devices.EnergySaverStatus.On)
				return false;

			// Android 7.x ends the ticker's ValueAnimator after one frame at duration scale 0, despite
			// RepeatCount Infinite, so awaited animations would never finish.
			var contentResolver = AApplication.Context.ContentResolver;
			return GlobalSettings.GetFloat(contentResolver, GlobalSettings.AnimatorDurationScale, 1f) > 0;
		}

		class DurationScaleObserver : ContentObserver
		{
			readonly Action _check;

			public DurationScaleObserver(Action check)
				: base(new global::Android.OS.Handler(global::Android.OS.Looper.MainLooper!))
			{
				_check = check;
			}

			public override void OnChange(bool selfChange) => _check.Invoke();
		}

		class DurationScaleListener : Java.Lang.Object, ValueAnimator.IDurationScaleChangeListener
		{
			readonly Action _check;

			public DurationScaleListener(Action check)
			{
				_check = check;
			}

			public void OnChanged(float scale)
			{
				_check.Invoke();
			}
		}
	}
}