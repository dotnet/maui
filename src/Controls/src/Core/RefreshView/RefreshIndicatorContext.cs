#nullable enable
using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// The binding context of the view created from <see cref="RefreshView.IndicatorTemplate"/>.
	/// It reports the state of the pull-to-refresh gesture so the indicator can react to it.
	/// </summary>
	[Experimental(RefreshViewDiagnostics.Experimental)]
	public sealed class RefreshIndicatorContext : INotifyPropertyChanged
	{
		static readonly PropertyChangedEventArgs StateChangedArgs = new(nameof(State));
		static readonly PropertyChangedEventArgs ProgressChangedArgs = new(nameof(Progress));

		RefreshIndicatorState _state;
		double _progress;

		internal RefreshIndicatorContext()
		{
		}

		/// <summary>Gets the current phase of the indicator.</summary>
		public RefreshIndicatorState State => _state;

		/// <summary>
		/// Gets the pull progress from 0 (not pulled) to 1 (refresh threshold reached).
		/// This is an estimate reported by the platform; it is 1 while refreshing or completing.
		/// </summary>
		public double Progress => _progress;

		/// <inheritdoc/>
		public event PropertyChangedEventHandler? PropertyChanged;

		/// <param name="rawProgress">Pull distance relative to the refresh threshold. May exceed 1.</param>
		/// <param name="isRefreshing">Whether the platform control is refreshing.</param>
		/// <param name="isActive">Whether the platform indicator is visible (pulling, refreshing or animating).</param>
		/// <param name="supportsArmed">Whether the platform can tell that releasing will start a refresh.</param>
		internal void Update(double rawProgress, bool isRefreshing, bool isActive, bool supportsArmed)
		{
			var state = GetState(_state, rawProgress, isRefreshing, isActive, supportsArmed);
			var progress = state switch
			{
				RefreshIndicatorState.Idle => 0d,
				RefreshIndicatorState.Refreshing or RefreshIndicatorState.Completing => 1d,
				_ => double.IsNaN(rawProgress) ? 0d : Math.Clamp(rawProgress, 0d, 1d),
			};

			SetState(state, progress);
		}

		internal void Reset() => SetState(RefreshIndicatorState.Idle, 0);

		internal static RefreshIndicatorState GetState(RefreshIndicatorState previous, double rawProgress, bool isRefreshing, bool isActive, bool supportsArmed)
		{
			if (isRefreshing)
				return RefreshIndicatorState.Refreshing;

			if (!isActive)
				return RefreshIndicatorState.Idle;

			if (previous is RefreshIndicatorState.Refreshing or RefreshIndicatorState.Completing)
				return RefreshIndicatorState.Completing;

			if (!(rawProgress > 0))
				return RefreshIndicatorState.Idle;

			if (supportsArmed && rawProgress >= 1)
				return RefreshIndicatorState.Armed;

			return RefreshIndicatorState.Pulling;
		}

		void SetState(RefreshIndicatorState state, double progress)
		{
			var stateChanged = _state != state;
			var progressChanged = _progress != progress;
			_state = state;
			_progress = progress;

			if (stateChanged)
				PropertyChanged?.Invoke(this, StateChangedArgs);
			if (progressChanged)
				PropertyChanged?.Invoke(this, ProgressChangedArgs);
		}
	}
}
