using System;
using System.Collections.Generic;
using Android.Graphics;
using Android.Text;

namespace Microsoft.Maui.Graphics.Platform
{
	public class PlatformCanvasStateService : IDisposable, ICanvasStateService<PlatformCanvasState>
	{
		// Enough for the states a drawable usually saves; more are disposed when released.
		const int MaxPooledStates = 4;

		private global::Android.Graphics.Paint _defaultFillPaint;
		private TextPaint _defaultFontPaint;
		private global::Android.Graphics.Paint _defaultStrokePaint;

		// A new state as CreateNew returns it, sharing the default paints. Pooled states are reset by copying it.
		private PlatformCanvasState _defaultState;

		// States that PlatformCanvas no longer uses. Reusing them saves creating three Java paints for every state.
		private Stack<PlatformCanvasState> _pooledStates;
		private bool _disposed;

		public PlatformCanvasState CreateNew(object context)
		{
			EnsureDefaults();

			if (TryTakePooledState(out var pooledState))
			{
				pooledState.CopyFrom(_defaultState, _defaultFontPaint);
				return pooledState;
			}

			var state = new PlatformCanvasState
			{
				FillPaint = new global::Android.Graphics.Paint(_defaultFillPaint),
				StrokePaint = new global::Android.Graphics.Paint(_defaultStrokePaint),
				FontPaint = new TextPaint(_defaultFontPaint),
				Font = null
			};

			return state;
		}

		public PlatformCanvasState CreateCopy(PlatformCanvasState prototype)
		{
			if (TryTakePooledState(out var pooledState))
			{
				EnsureDefaults();
				pooledState.CopyFrom(prototype, _defaultFontPaint);
				return pooledState;
			}

			return new PlatformCanvasState(prototype);
		}

		public void Reset(PlatformCanvasState currentState)
		{
			currentState.Reset(_defaultFontPaint, _defaultFillPaint, _defaultStrokePaint);
		}

		/// <summary>
		/// Takes back a state that the canvas no longer uses, to be returned by a later <see cref="CreateNew"/> or <see cref="CreateCopy"/>.
		/// </summary>
		internal void ReleaseState(PlatformCanvasState state)
		{
			if (_disposed || _pooledStates?.Count >= MaxPooledStates)
			{
				state.Dispose();
				return;
			}

			state.PrepareForReuse();
			(_pooledStates ??= new Stack<PlatformCanvasState>(MaxPooledStates)).Push(state);
		}

		private bool TryTakePooledState(out PlatformCanvasState state)
		{
			if (_pooledStates is { Count: > 0 })
			{
				state = _pooledStates.Pop();
				return true;
			}

			state = null;
			return false;
		}

		private void EnsureDefaults()
		{
			if (_defaultFillPaint != null)
				return;

			_defaultFillPaint = new global::Android.Graphics.Paint();
			_defaultFillPaint.SetARGB(255, 255, 255, 255);
			_defaultFillPaint.SetStyle(global::Android.Graphics.Paint.Style.Fill);
			_defaultFillPaint.AntiAlias = true;

			_defaultStrokePaint = new global::Android.Graphics.Paint();
			_defaultStrokePaint.SetARGB(255, 0, 0, 0);
			_defaultStrokePaint.StrokeWidth = 1;
			_defaultStrokePaint.StrokeMiter = CanvasDefaults.DefaultMiterLimit;
			_defaultStrokePaint.SetStyle(global::Android.Graphics.Paint.Style.Stroke);
			_defaultStrokePaint.AntiAlias = true;

			_defaultFontPaint = new TextPaint();
			_defaultFontPaint.SetARGB(255, 0, 0, 0);
			_defaultFontPaint.AntiAlias = true;

			var defaultFont = Typeface.Default;
			if (defaultFont != null)
				_defaultFontPaint.SetTypeface(defaultFont);
			else
				System.Diagnostics.Debug.WriteLine("Unable to set the default font paint to Default");

			_defaultState = new PlatformCanvasState
			{
				FillPaint = _defaultFillPaint,
				StrokePaint = _defaultStrokePaint,
				FontPaint = _defaultFontPaint,
				Font = null
			};
		}

		public void Dispose()
		{
			_disposed = true;

			while (_pooledStates is { Count: > 0 })
				_pooledStates.Pop().Dispose();

			_defaultFillPaint.Dispose();
			_defaultStrokePaint.Dispose();
			_defaultFontPaint.Dispose();
		}
	}
}
