using System;
using System.Collections.Generic;
using Android.Graphics;
using APaint = Android.Graphics.Paint;

namespace Microsoft.Maui.Graphics.Platform
{
	internal sealed class PlatformBlendRenderer : IDisposable
	{
		const int MaxRetainedCommands = 64;

		Canvas _target;
		readonly Matrix _initialMatrix = new();
		bool _deferred;
		int _width;
		int _height;
		readonly List<(Action<Canvas> Apply, Path Clip)> _stateChanges = new();
		readonly Stack<int> _savedStateChangeCounts = new();
		readonly List<IDisposable> _resources = new List<IDisposable>();
		Picture _picture;
		Canvas _recording;
		Bitmap _destination;
		Canvas _destinationCanvas;
		Bitmap _source;
		Canvas _sourceCanvas;
		Bitmap _coverage;
		Canvas _coverageCanvas;
		int[] _coveragePixels;
		int[] _sourcePixels;
		int[] _destinationPixels;
		bool _ownsDestination;
		bool _needsIsolation;
		bool _hasStateChanges;
		bool _unrecorded;

		/// <summary>
		/// Gets whether the current draw used a blend mode other than <see cref="BlendMode.Normal"/>.
		/// </summary>
		internal bool UsedBlendModes => _needsIsolation;

		/// <summary>
		/// Draws straight to <paramref name="target"/> without recording earlier draws. Non-normal blend modes
		/// are drawn with normal blending, so content behind the view is never cleared or replaced.
		/// </summary>
		internal void BeginUnrecorded(Canvas target) => Begin(target, unrecorded: true);

		/// <summary>
		/// Gets whether this draw goes straight to the target without recording earlier draws.
		/// </summary>
		internal bool IsUnrecorded => _unrecorded;

		internal bool HasStateChanges => _hasStateChanges;

		/// <summary>
		/// Notes that the drawable asked for a non-normal blend mode that this draw renders as normal blending.
		/// </summary>
		internal void MarkBlendModeUsed() => _needsIsolation = true;

		internal void Begin(Canvas target, Bitmap bitmap = null, bool deferred = false, int width = 0, int height = 0, bool unrecorded = false)
		{
			_target = target;
			_deferred = deferred;
			_unrecorded = unrecorded;
			_width = width > 0 ? width : target.Width;
			_height = height > 0 ? height : target.Height;
#pragma warning disable CS0618 // The initial matrix is needed to present the local backing surface.
			target.GetMatrix(_initialMatrix);
#pragma warning restore CS0618
			if (bitmap is not null)
			{
				_destination = bitmap;
				_destinationCanvas = target;
			}
			else if (PlatformBlendModes.IsEnabled && !_unrecorded)
			{
				_picture = new Picture();
				_recording = _picture.BeginRecording(_width, _height);
			}
		}

		bool NeedsStateReplay => !_unrecorded && PlatformBlendModes.IsEnabled && (_deferred || _sourceCanvas is null);

		internal void ChangeState(Action<Canvas> change) => ChangeState(change, NeedsStateReplay);

		void ChangeState(Action<Canvas> change, bool record)
		{
			_hasStateChanges = true;
			if (!_deferred)
			{
				change(_target);
			}

			if (_recording != null)
			{
				change(_recording);
			}

			if (_destinationCanvas is not null && _destinationCanvas != _target)
			{
				change(_destinationCanvas);
			}

			if (_sourceCanvas is not null)
			{
				change(_sourceCanvas);
			}
			if (record)
			{
				_stateChanges.Add((change, null));
			}

			if (_coverageCanvas is not null)
			{
				change(_coverageCanvas);
			}
		}

		internal void ClipPath(Path path)
		{
			if (NeedsStateReplay)
			{
				var copy = new Path(path);
				Action<Canvas> clip = canvas => canvas.ClipPath(copy);
				_stateChanges.Add((clip, copy));
				ChangeState(clip, record: false);
			}
			else
			{
				ChangeState(canvas => canvas.ClipPath(path), record: false);
			}
		}

		internal void Save()
		{
			if (NeedsStateReplay)
				_savedStateChangeCounts.Push(_stateChanges.Count);

			ChangeState(static canvas => canvas.Save());
		}

		internal void Restore()
		{
			if (_savedStateChangeCounts.TryPop(out int count))
			{
				ChangeState(static canvas => canvas.Restore(), record: false);
				// A restored native save scope has no effect on a surface created later.
				RemoveStateChangesFrom(count);
			}
			else
			{
				ChangeState(static canvas => canvas.Restore());
			}
		}

		void RemoveStateChangesFrom(int count)
		{
			for (int i = count; i < _stateChanges.Count; i++)
				_stateChanges[i].Clip?.Dispose();

			_stateChanges.RemoveRange(count, _stateChanges.Count - count);
		}

		void ClearStateChanges()
		{
			RemoveStateChangesFrom(0);
			_savedStateChangeCounts.Clear();
		}

		/// <summary>
		/// Replaces every surface's matrix with <paramref name="matrix"/> relative to that surface's
		/// starting matrix. The native target starts at its original matrix; local surfaces start at identity.
		/// The renderer takes ownership of <paramref name="matrix"/>.
		/// </summary>
		internal void SetMatrix(Matrix matrix)
		{
			_resources.Add(matrix);
			ChangeState(canvas =>
			{
				if (canvas == _target)
				{
					using var absolute = new Matrix(_initialMatrix);
					absolute.PreConcat(matrix);
					canvas.Matrix = absolute;
				}
				else
				{
					canvas.Matrix = matrix;
				}
			});
		}

		/// <summary>
		/// Gets the current matrix relative to the surfaces' starting matrices.
		/// </summary>
		internal void GetMatrix(Matrix result)
		{
			if (!_hasStateChanges)
			{
				result.Reset();
				return;
			}

#pragma warning disable CS0618 // Android Canvas.GetMatrix is deprecated.
			// Local surfaces start at identity, so their matrix is already relative.
			if (_recording is not null)
			{
				_recording.GetMatrix(result);
			}
			else if (_destinationCanvas is not null && _destinationCanvas != _target)
			{
				_destinationCanvas.GetMatrix(result);
			}
			else
			{
				_target.GetMatrix(result);
				using var inverse = new Matrix();
				if (_initialMatrix.Invert(inverse))
				{
					result.PostConcat(inverse);
				}
			}
#pragma warning restore CS0618
		}

		internal void UseNativeCanvas()
		{
			if (!_deferred)
			{
				return;
			}

			// Flush earlier managed draws before the caller can draw on the native canvas.
			if (_ownsDestination)
			{
				Present();
			}
			else
			{
				_picture.EndRecording();
				DrawRecording();
				var prefix = _picture;
				_recording.Dispose();
				_resources.Add(prefix);
				_picture = new Picture();
				_recording = _picture.BeginRecording(_width, _height);
				_recording.DrawPicture(prefix);
			}

			foreach (var (change, _) in _stateChanges)
			{
				change(_target);
				if (_recording is not null)
				{
					change(_recording);
				}
			}
			if (_sourceCanvas is not null)
			{
				ClearStateChanges();
			}

			_deferred = false;
		}

		internal void Draw<T>(T state, Action<Canvas, T> draw, BlendMode mode, Action<Canvas, T> drawCoverage)
		{
			_needsIsolation |= mode != BlendMode.Normal;
			if (_unrecorded || !PlatformBlendModes.RequiresSoftware(mode))
			{
				if (_destinationCanvas is not null)
				{
					draw(_destinationCanvas, state);
				}
				else if (!_deferred)
				{
					draw(_target, state);
				}

				if (_recording is not null)
				{
					draw(_recording, state);
				}
			}
			else
			{
				EnsureSoftwareSurface();
				_source.EraseColor(global::Android.Graphics.Color.Transparent);
				draw(_sourceCanvas, state);
				if (drawCoverage != null)
				{
					_coverage.EraseColor(global::Android.Graphics.Color.Transparent);
					drawCoverage(_coverageCanvas, state);
					_coverage.GetPixels(_coveragePixels, 0, _width, 0, 0, _width, _height);
				}
				int width = _destination.Width;
				int height = _destination.Height;
				_source.GetPixels(_sourcePixels, 0, width, 0, 0, width, height);
				_destination.GetPixels(_destinationPixels, 0, width, 0, 0, width, height);
				for (int i = 0; i < _sourcePixels.Length; i++)
				{
					float coverage = drawCoverage != null
						? ((uint)_coveragePixels[i] >> 24) / 255f
						: 1;
					_destinationPixels[i] = BlendModeCompositor.PlusDarker(_sourcePixels[i], _destinationPixels[i], coverage);
				}
				_destination.SetPixels(_destinationPixels, 0, width, 0, 0, width, height);
			}

			if (_ownsDestination && !_deferred)
			{
				Present();
			}
		}

		void EnsureSoftwareSurface()
		{
			if (_sourceCanvas is not null)
			{
				return;
			}

			int width = _width;
			int height = _height;
			if (_destination is null)
			{
				_destination = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888);
				_destinationCanvas = new Canvas(_destination);
				_ownsDestination = true;
				_picture.EndRecording();
				_destinationCanvas.DrawPicture(_picture);
				_recording.Dispose();
				_recording = null;
				_picture.Dispose();
				_picture = null;
				foreach (var (change, _) in _stateChanges)
				{
					change(_destinationCanvas);
				}
			}

			_source = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888);
			_sourceCanvas = new Canvas(_source);
			_coverage = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888);
			_coverageCanvas = new Canvas(_coverage);
			foreach (var (change, _) in _stateChanges)
			{
				change(_sourceCanvas);
				change(_coverageCanvas);
			}
			if (!_deferred)
			{
				ClearStateChanges();
			}

			_sourcePixels = new int[checked(width * height)];
			_destinationPixels = new int[_sourcePixels.Length];
			_coveragePixels = new int[_sourcePixels.Length];
		}

		void Present()
		{
			int save = _target.Save();
			try
			{
				if (!_deferred)
				{
					_target.Matrix = _initialMatrix;
				}

				using var paint = new APaint();
				PlatformBlendModes.Apply(paint, _deferred ? BlendMode.Normal : BlendMode.Copy);
				using var bounds = new global::Android.Graphics.Rect(0, 0, _width, _height);
				_target.DrawBitmap(_destination, null, bounds, paint);
			}
			finally
			{
				_target.RestoreToCount(save);
			}
		}

		void DrawRecording()
		{
			int save = _needsIsolation ? _target.SaveLayer(0, 0, _width, _height, null) : _target.Save();
			try
			{
				_target.DrawPicture(_picture);
			}
			finally
			{
				_target.RestoreToCount(save);
			}
		}

		internal void End()
		{
			if (_target is null)
				return;

			try
			{
				if (_recording is not null)
					_picture.EndRecording();

				if (_deferred)
				{
					if (_ownsDestination)
						Present();
					else if (_recording is not null)
						DrawRecording();
				}
			}
			finally
			{
				ReleaseDrawResources();
			}
		}

		void ReleaseDrawResources()
		{
			// Keep the recorder and its scratch matrix, not the previous draw's content or target.
			_recording?.Dispose();
			_recording = null;
			_picture?.Dispose();
			_picture = null;
			_sourceCanvas?.Dispose();
			_sourceCanvas = null;
			_source?.Dispose();
			_source = null;
			_coverageCanvas?.Dispose();
			_coverageCanvas = null;
			_coverage?.Dispose();
			_coverage = null;
			if (_ownsDestination)
			{
				_destinationCanvas.Dispose();
				_destination.Dispose();
			}
			_destinationCanvas = null;
			_destination = null;
			_sourcePixels = null;
			_coveragePixels = null;
			_destinationPixels = null;
			_target = null;
			_ownsDestination = false;
			_needsIsolation = false;
			_hasStateChanges = false;
			_unrecorded = false;
			ClearStateChanges();
			foreach (var resource in _resources)
			{
				resource.Dispose();
			}
			_resources.Clear();

			// A single complex drawing should not permanently grow the recorder's scratch storage.
			if (_stateChanges.Capacity > MaxRetainedCommands)
				_stateChanges.Capacity = 0;
			if (_savedStateChangeCounts.Capacity > MaxRetainedCommands)
				_savedStateChangeCounts.TrimExcess();
			if (_resources.Capacity > MaxRetainedCommands)
				_resources.Capacity = 0;
		}

		public void Dispose()
		{
			try
			{
				End();
			}
			finally
			{
				_initialMatrix.Dispose();
			}
		}
	}
}
