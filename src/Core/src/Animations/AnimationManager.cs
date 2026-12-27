using System;
using System.Collections.Generic;
using Microsoft.Maui.Platform;

namespace Microsoft.Maui.Animations
{
	/// <inheritdoc/>
	public class AnimationManager : IAnimationManager, IDisposable
	{
		const int IndexedAnimationThreshold = 16;

		readonly List<Animation?> _animations = new();
		Dictionary<Animation, int>? _animationIndices;
		Animation[]? _animationSnapshot;
		long _lastUpdate;
		long _gcInteraction;
		bool _disposedValue;
		bool _hasCustomAnimationType;

		/// <summary>
		/// Instantiate a new <see cref="AnimationManager"/> object.
		/// </summary>
		/// <param name="ticker">An instance of <see cref="ITicker"/> that will be used to time the animations.</param>
		public AnimationManager(ITicker ticker)
		{
			_lastUpdate = GetCurrentTick();

			Ticker = ticker;
			Ticker.Fire = OnFire;
		}

		/// <inheritdoc/>
		public ITicker Ticker { get; }

		/// <inheritdoc/>
		public double SpeedModifier { get; set; } = 1;

		/// <inheritdoc/>
		public bool AutoStartTicker { get; set; } = true;

		/// <inheritdoc/>
		public void Add(Animation animation)
		{
			// If this manager cannot run the animation, release any ownership callback.
			if (_disposedValue || !Ticker.SystemEnabled)
			{
				animation.OnAnimationManagerDisposed(this);
				return;
			}

			// Index only types with known identity equality; subclasses may change equality while registered.
			if (!_hasCustomAnimationType && animation.GetType() != typeof(Animation) && animation.GetType() != typeof(LerpingAnimation))
			{
				if (_animationIndices is not null)
					CompactAnimations();
				_animationIndices = null;
				_hasCustomAnimationType = true;
			}

			if (_hasCustomAnimationType || (_animationIndices is null && _animations.Count < IndexedAnimationThreshold))
			{
				if (!_animations.Contains(animation))
				{
					_animations.Add(animation);
					_animationSnapshot = null;
				}
			}
			else
				AddIndexedAnimation(animation);
			if (!Ticker.IsRunning && AutoStartTicker)
				Start();
		}

		void AddIndexedAnimation(Animation animation)
		{
			if (_animationIndices is null)
			{
				_animationIndices = new Dictionary<Animation, int>(ReferenceEqualityComparer.Instance);
				for (int i = 0; i < _animations.Count; i++)
					_animationIndices.Add(_animations[i]!, i);
			}

			// Bound tombstones even when callers repeatedly add/remove without ticking.
			if (_animations.Count > IndexedAnimationThreshold && _animations.Count / 2 > _animationIndices.Count)
				CompactAnimations();

			if (_animationIndices.TryAdd(animation, _animations.Count))
			{
				_animations.Add(animation);
				_animationSnapshot = null;
			}
		}

		/// <inheritdoc/>
		public void Remove(Animation animation)
		{
			RemoveAnimation(animation);

			if (_animations.Count == 0)
				End();
		}

		void RemoveAnimation(Animation animation)
		{
			if (_animationIndices is null)
			{
				if (_animations.Remove(animation))
				{
					_animationSnapshot = null;
					if (_animations.Count == 0)
						_hasCustomAnimationType = false;
				}
			}
			else if (animation is not null && _animationIndices.Remove(animation, out int index))
			{
				// Keep insertion order without shifting every subsequent animation.
				_animations[index] = null;
				_animationSnapshot = null;
				if (_animationIndices.Count == 0)
					_animations.Clear();
			}
		}

		void CompactAnimations()
		{
			int count = 0;
			for (int i = 0; i < _animations.Count; i++)
			{
				if (_animations[i] is Animation animation)
				{
					if (count != i)
					{
						_animations[count] = animation;
						_animationIndices![animation] = count;
					}
					count++;
				}
			}
			_animations.RemoveRange(count, _animations.Count - count);
		}

		Animation[] GetAnimationSnapshot()
		{
			if (_animationSnapshot is not null)
				return _animationSnapshot;

			if (_animations.Count == 0)
				return _animationSnapshot = Array.Empty<Animation>();

			if (_animationIndices is not null && _animationIndices.Count != _animations.Count)
				CompactAnimations();

			// Snapshots remain immutable so callbacks (including nested ticks) can mutate the manager.
			var snapshot = new Animation[_animations.Count];
			for (int i = 0; i < snapshot.Length; i++)
				snapshot[i] = _animations[i]!;
			return _animationSnapshot = snapshot;
		}

		void Start()
		{
			_lastUpdate = GetCurrentTick();
			if (_gcInteraction == 0)
				_gcInteraction = InteractionGCRegion.BeginInteraction();
			Ticker.Start();
		}

		void End()
		{
			Ticker?.Stop();
			InteractionGCRegion.EndInteraction(ref _gcInteraction);
		}

		static long GetCurrentTick() =>
			Environment.TickCount & int.MaxValue;

		void OnFire()
		{
			if (!Ticker.SystemEnabled)
			{
				// This is a hack - if we're here, the ticker has detected that animations are no longer enabled,
				// and it's invoked the Fire event one last time because that's the only communication mechanism
				// it currently has available with the AnimationManager. We need to force all the running animations
				// to move to their finished state and stop running.

				ForceFinishAnimations();
				return;
			}

			var now = GetCurrentTick();
			var milliseconds = TimeSpan.FromMilliseconds(now - _lastUpdate).TotalMilliseconds;
			_lastUpdate = now;

			Animation[] animations = GetAnimationSnapshot();

			foreach (var animation in animations)
			{
				OnAnimationTick(animation);
			}

			if (_animations.Count == 0)
				End();

			void OnAnimationTick(Animation animation)
			{
				if (animation.HasFinished)
				{
					RemoveAnimation(animation);
					animation.RemoveFromParent();
					return;
				}

				animation.Tick(AdjustSpeed(milliseconds));

				if (animation.HasFinished)
				{
					RemoveAnimation(animation);
					animation.RemoveFromParent();
				}
			}
		}

		protected virtual void Dispose(bool disposing)
		{
			if (!_disposedValue)
			{
				_disposedValue = true;

				Ticker.Fire -= OnFire;
				End();

				if (disposing)
				{
					Animation[] animations = GetAnimationSnapshot();
					_animations.Clear();
					_animationIndices?.Clear();
					_animationSnapshot = null;

					foreach (var animation in animations)
					{
						animation.OnAnimationManagerDisposed(this);
					}

					if (Ticker is IDisposable disposable)
					{
						disposable.Dispose();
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

		void ForceFinishAnimations()
		{
			Animation[] animations = GetAnimationSnapshot();

			foreach (var animation in animations)
			{
				ForceFinish(animation);
			}

			End();

			void ForceFinish(Animation animation)
			{
				animation.ForceFinish();
				RemoveAnimation(animation);
				animation.RemoveFromParent();
			}
		}

		internal virtual double AdjustSpeed(double elapsedMilliseconds)
		{
			return elapsedMilliseconds * SpeedModifier;
		}
	}
}