using System;
using Android.Animation;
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
		readonly Func<bool>? _isLegacyAnimatorScaleEnabled;
		bool _animatorCanceled;
		bool _finishingLegacyAnimations;
		bool _disposedValue;
		readonly DurationScaleListener? _durationScaleListener;

		/// <summary>
		/// Creates a new Android <see cref="PlatformTicker"/> object. 
		/// </summary>
		/// <param name="manager">Reference to an <see cref="IEnergySaverListenerManager"/> object to determine the energy saving status of the device.</param>
		public PlatformTicker(IEnergySaverListenerManager manager)
			: this(manager, new ValueAnimator())
		{
		}

		internal PlatformTicker(IEnergySaverListenerManager manager, ValueAnimator animator)
			: this(manager, animator, OperatingSystem.IsAndroidVersionAtLeast(24) &&
				!OperatingSystem.IsAndroidVersionAtLeast(26) ? HasNonzeroAnimatorDurationScale : null)
		{
		}

		internal PlatformTicker(IEnergySaverListenerManager manager, ValueAnimator animator, Func<bool>? isLegacyAnimatorScaleEnabled)
		{
			_manager = manager;
			_val = animator;
			_isLegacyAnimatorScaleEnabled = isLegacyAnimatorScaleEnabled;
			_val.SetIntValues(0, 100); // avoid crash
			_val.RepeatCount = ValueAnimator.Infinite;
			_val.Update += (s, e) => Fire?.Invoke();
			if (_isLegacyAnimatorScaleEnabled is not null)
			{
				_val.AnimationCancel += (_, _) => _animatorCanceled = true;
				_val.AnimationEnd += OnLegacyAnimatorEnd;
			}

			CheckAnimationEnabledStatus();

			_manager.Add(this);

			if (_isLegacyAnimatorScaleEnabled is null && OperatingSystem.IsAndroidVersionAtLeast(33))
			{
				_durationScaleListener = new DurationScaleListener(CheckAnimationEnabledStatus);
				ValueAnimator.RegisterDurationScaleChangeListener(_durationScaleListener);
			}
		}

		/// <inheritdoc/>
		public override bool IsRunning => _val.IsStarted;

		/// <inheritdoc/>
		public override bool SystemEnabled
		{
			get => base.SystemEnabled && (_isLegacyAnimatorScaleEnabled is null ||
				(!_finishingLegacyAnimations && (IsRunning || _isLegacyAnimatorScaleEnabled())));
			protected set => base.SystemEnabled = value;
		}

		/// <inheritdoc/>
		public override void Start() => _val.Start();

		/// <inheritdoc/>
		public override void Stop() => _val.Cancel();

		void OnLegacyAnimatorEnd(object? sender, EventArgs args)
		{
			if (_animatorCanceled)
			{
				_animatorCanceled = false;
				return;
			}

			_finishingLegacyAnimations = true;
			try
			{
				Fire?.Invoke();
			}
			finally
			{
				_finishingLegacyAnimations = false;
			}
		}

		/// <inheritdoc/>
		protected virtual void Dispose(bool disposing)
		{
			if (!_disposedValue)
			{
				if (disposing)
				{
					_manager.Remove(this);

					if (OperatingSystem.IsAndroidVersionAtLeast(33) && _durationScaleListener != null)
					{
						ValueAnimator.UnregisterDurationScaleChangeListener(_durationScaleListener);
					}
				}

				_disposedValue = true;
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
			SystemEnabled = AreAnimationsEnabled();
		}

		internal void CheckAnimationEnabledStatus()
		{
			SystemEnabled = AreAnimationsEnabled();
		}

		bool AreAnimationsEnabled()
		{
			if (_isLegacyAnimatorScaleEnabled is null && OperatingSystem.IsAndroidVersionAtLeast(26))
			{
				// For more recent API levels, we can just check this method and be done with it
				// https://developer.android.com/reference/android/animation/ValueAnimator#areAnimatorsEnabled()
				return ValueAnimator.AreAnimatorsEnabled();
			}

			// For API levels which support power saving but not AreAnimatorsEnabled, we can check the
			// power save mode; for these API levels, power saving == ON will mean that animations are disabled
			if (Devices.Battery.EnergySaverStatus == Devices.EnergySaverStatus.On)
				return false;

			return _isLegacyAnimatorScaleEnabled is not null || HasNonzeroAnimatorDurationScale();
		}

		static bool HasNonzeroAnimatorDurationScale()
		{
			var resolver = AApplication.Context.ContentResolver;
			return GlobalSettings.GetFloat(resolver, GlobalSettings.AnimatorDurationScale, 1f) > 0;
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
