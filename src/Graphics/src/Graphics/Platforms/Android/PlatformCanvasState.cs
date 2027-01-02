using System;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Text;
using Color = Android.Graphics.Color;

namespace Microsoft.Maui.Graphics.Platform
{
	public class PlatformCanvasState : CanvasState, IBlurrableCanvas
	{
		public float Alpha { get; set; } = 1;
		internal BlendMode? BlendOverride { get; set; }
		internal BlendMode BlendMode => BlendOverride ?? BlendMode.Normal;

		// Each paint is created from the shared defaults, and the deferred values below are applied to it,
		// only when it's first used. A paint that isn't valid may still hold a Java paint to be reused.
		private global::Android.Graphics.Paint _fillPaint;
		private bool _fillPaintIsValid;
		private bool _fillPaintWasCleared;
		private bool _fillPaintHasShader;
		private bool _fillColorIsGradientFallback;
		private BitmapDrawable _fillBitmap;
		private (float X, float Y) _bitmapScale;
		private FillGradient _fillGradient;
		private float _gradientScaleX;
		private float _gradientScaleY;
		// The wrapper can scale gradient bounds even when the native matrix handles stroke and font scaling.
		internal (float X, float Y) GradientBoundsScale { get; private set; } = (1, 1);
		private global::Android.Graphics.Paint _strokePaint;
		private bool _strokePaintIsValid;
		private bool _strokePaintWasCleared;
		private float _strokeWidth;
		private bool _strokeWidthIsSet;
		private DashPathEffect _strokeDashEffect;
		private float[] _scaledStrokeDashPattern;
		private float _scaledStrokeDashOffset;
		private IFont _font;
		private TextPaint _fontPaint;
		private bool _fontPaintIsValid;
		private bool _fontPaintWasCleared;
		private float _fontSize = 10f;
		private bool _fontSizeIsSet;
		private float _textSize;
		private bool _textSizeIsSet;
		private float _scaleX = 1;
		private float _scaleY = 1;
		private bool _typefaceInvalid;
		private bool _isBlurred;
		private float _blurRadius;
		private BlurMaskFilter _blurFilter;
		private bool _shadowed;
		private global::Android.Graphics.Color _shadowColor;
		private float _shadowX;
		private float _shadowY;
		private float _shadowBlur;

		private Color _strokeColor = Colors.Black;
		private Color _fillColor = Colors.White;
		private Color _fontColor = Colors.Black;

		public PlatformCanvasState()
		{
		}

		public PlatformCanvasState(PlatformCanvasState prototype) : base(prototype)
		{
			CopyPlatformStateFrom(prototype);
		}

		/// <summary>
		/// Makes this state a copy of <paramref name="prototype"/>, as the copy constructor does,
		/// but copies the prototype's paints into this state's existing paints instead of creating new ones.
		/// </summary>
		/// <param name="prototype">The state to copy.</param>
		internal void CopyFrom(PlatformCanvasState prototype)
		{
			CopyCanvasStateFrom(prototype);
			CopyPlatformStateFrom(prototype);
		}

		void CopyPlatformStateFrom(PlatformCanvasState prototype)
		{
			Alpha = prototype.Alpha;
			BlendOverride = prototype.BlendOverride;
			_strokeColor = prototype._strokeColor;
			_fillColor = prototype._fillColor;
			_fontColor = prototype._fontColor;

			_font = prototype._font;
			_fontSize = prototype._fontSize;
			_fontSizeIsSet = prototype._fontSizeIsSet;
			_textSize = prototype._textSize;
			_textSizeIsSet = prototype._textSizeIsSet;
			_strokeWidth = prototype._strokeWidth;
			_strokeWidthIsSet = prototype._strokeWidthIsSet;
			_scaleX = prototype._scaleX;
			_scaleY = prototype._scaleY;

			_isBlurred = prototype._isBlurred;
			_blurRadius = prototype._blurRadius;
			// The copied paints already use the prototype's blur filter. Paints created later create their own.
			_blurFilter?.Dispose();
			_blurFilter = null;

			_shadowed = prototype._shadowed;
			_shadowColor = prototype._shadowColor;
			_shadowX = prototype._shadowX;
			_shadowY = prototype._shadowY;
			_shadowBlur = prototype._shadowBlur;

			_fontPaintIsValid = prototype._fontPaintIsValid;
			_fontPaintWasCleared = prototype._fontPaintWasCleared;
			if (_fontPaintIsValid)
				_fontPaint = CopyFontPaint(_fontPaint, prototype.FontPaint);
			_typefaceInvalid = false;

			_fillPaintIsValid = prototype._fillPaintIsValid;
			_fillPaintWasCleared = prototype._fillPaintWasCleared;
			if (_fillPaintIsValid)
				_fillPaint = CopyPaint(_fillPaint, prototype._fillPaint);
			_fillPaintHasShader = prototype._fillPaintHasShader;
			_fillColorIsGradientFallback = prototype._fillColorIsGradientFallback;
			_fillBitmap = prototype._fillBitmap;
			_bitmapScale = prototype._bitmapScale;
			_fillGradient = prototype._fillGradient;
			_gradientScaleX = prototype._gradientScaleX;
			_gradientScaleY = prototype._gradientScaleY;
			GradientBoundsScale = prototype.GradientBoundsScale;

			_strokePaintIsValid = prototype._strokePaintIsValid;
			_strokePaintWasCleared = prototype._strokePaintWasCleared;
			if (_strokePaintIsValid)
				_strokePaint = CopyPaint(_strokePaint, prototype._strokePaint);
		}

		static global::Android.Graphics.Paint CopyPaint(global::Android.Graphics.Paint paint, global::Android.Graphics.Paint source)
		{
			if (paint is null)
				return new global::Android.Graphics.Paint(source);

			paint.Set(source);
			return paint;
		}

		// Matches new TextPaint(Paint), which copies the Paint properties and leaves the fields that TextPaint adds
		// at their defaults, whereas TextPaint.Set(TextPaint) would copy those fields too.
		static TextPaint CopyFontPaint(TextPaint paint, TextPaint source)
		{
			if (paint is null)
				return new TextPaint(source);

			paint.Set(DefaultPaints.Font);
			((global::Android.Graphics.Paint)paint).Set(source);
			return paint;
		}

		/// <summary>
		/// Releases what this state's paints reference but no longer need while the state waits to be reused.
		/// </summary>
		internal void PrepareForReuse()
		{
			// A bitmap shader would keep its bitmap alive.
			ClearFillPaintShader();
		}

		/// <summary>
		/// Whether the state has created (or been given) its fill, stroke and font paints. Used by tests.
		/// </summary>
		internal (bool Fill, bool Stroke, bool Font) HasPaints => (_fillPaintIsValid, _strokePaintIsValid, _fontPaintIsValid);

		internal bool HasFillPaintShader => _fillPaintHasShader;

		public Color StrokeColor
		{
			get => _strokeColor;
			set
			{
				if (_strokeColor != value)
				{
					_strokeColor = value;
					UpdateShadowState();
				}
			}
		}

		public Color FillColor
		{
			get => _fillColor;
			set
			{
				_fillColorIsGradientFallback = false;
				if (_fillColor != value)
				{
					_fillColor = value;
					UpdateShadowState();
				}
			}
		}

		public Color FontColor
		{
			get => _fontColor;
			set
			{
				if (_fontColor != value)
				{
					_fontColor = value;
					if (_fontPaintIsValid)
						_fontPaint.Color = AsFontColor(_fontColor);
					UpdateShadowState();
				}
			}
		}

		public LineCap StrokeLineCap
		{
			set
			{
				if (value == LineCap.Butt)
					StrokePaint.StrokeCap = global::Android.Graphics.Paint.Cap.Butt;
				else if (value == LineCap.Round)
					StrokePaint.StrokeCap = global::Android.Graphics.Paint.Cap.Round;
				else if (value == LineCap.Square)
					StrokePaint.StrokeCap = global::Android.Graphics.Paint.Cap.Square;
			}
		}

		public LineJoin StrokeLineJoin
		{
			set
			{
				if (value == LineJoin.Miter)
					StrokePaint.StrokeJoin = global::Android.Graphics.Paint.Join.Miter;
				else if (value == LineJoin.Round)
					StrokePaint.StrokeJoin = global::Android.Graphics.Paint.Join.Round;
				else if (value == LineJoin.Bevel)
					StrokePaint.StrokeJoin = global::Android.Graphics.Paint.Join.Bevel;
			}
		}

		public float MiterLimit
		{
			set => StrokePaint.StrokeMiter = value;
		}

		public void SetStrokeDashPattern(float[] pattern, float strokeDashOffset, float strokeSize)
		{
			if (pattern == null || pattern.Length == 0 || strokeSize == 0)
			{
				StrokePaint.SetPathEffect(null);
				return;
			}

			float scale = strokeSize * ScaleX;
			float offset = scale == 1 ? strokeDashOffset : strokeDashOffset * scale;
			if (_strokeDashEffect is null || _scaledStrokeDashOffset != offset || !MatchesStrokeDashPattern(pattern, scale))
			{
				// A copied paint retains the Java/native effect independently of our managed peer.
				_strokeDashEffect?.Dispose();
				_strokeDashEffect = null;

				if (_scaledStrokeDashPattern?.Length != pattern.Length)
					_scaledStrokeDashPattern = new float[pattern.Length];
				for (int i = 0; i < pattern.Length; i++)
					_scaledStrokeDashPattern[i] = scale == 1 ? pattern[i] : pattern[i] * scale;

				_strokeDashEffect = new DashPathEffect(_scaledStrokeDashPattern, offset);
				_scaledStrokeDashOffset = offset;
			}

			StrokePaint.SetPathEffect(_strokeDashEffect);
		}

		bool MatchesStrokeDashPattern(float[] pattern, float scale)
		{
			if (_scaledStrokeDashPattern.Length != pattern.Length)
				return false;

			for (int i = 0; i < pattern.Length; i++)
			{
				float interval = scale == 1 ? pattern[i] : pattern[i] * scale;
				if (_scaledStrokeDashPattern[i] != interval)
					return false;
			}

			return true;
		}

		internal static DashPathEffect CreateDashEffect(float[] pattern, float offset, float scale)
		{
			// Android requires complete dash/gap pairs. Repeat odd sequences to preserve alternation.
			bool repeat = pattern.Length % 2 != 0;
			if (scale == 1 && !repeat)
				return new DashPathEffect(pattern, offset);

			var intervals = new float[repeat ? pattern.Length * 2 : pattern.Length];
			for (int i = 0; i < pattern.Length; i++)
				intervals[i] = pattern[i] * scale;

			if (repeat)
				System.Array.Copy(intervals, 0, intervals, pattern.Length, pattern.Length);

			return new DashPathEffect(intervals, offset * scale);
		}

		public bool AntiAlias
		{
			set => StrokePaint.AntiAlias = value;
		}

		public bool IsBlurred => _isBlurred;

		public float BlurRadius => _blurRadius;

		public void SetBlur(float aRadius)
		{
			if (aRadius != _blurRadius)
			{
				_blurFilter?.Dispose();
				_blurFilter = null;

				if (aRadius > 0)
				{
					_isBlurred = true;
					_blurRadius = aRadius;

					var blurFilter = BlurFilter;
					if (_fillPaintIsValid)
						_fillPaint.SetMaskFilter(blurFilter);
					if (_strokePaintIsValid)
						_strokePaint.SetMaskFilter(blurFilter);
					if (_fontPaintIsValid)
						_fontPaint.SetMaskFilter(blurFilter);
				}
				else
				{
					_isBlurred = false;
					_blurRadius = 0;

					if (_fillPaintIsValid)
						_fillPaint.SetMaskFilter(null);
					if (_strokePaintIsValid)
						_strokePaint.SetMaskFilter(null);
					if (_fontPaintIsValid)
						_fontPaint.SetMaskFilter(null);
				}
			}
		}

		public float PlatformStrokeSize
		{
			set => SetStrokeWidth(value * _scaleX);
		}

		public float FontSize
		{
			set
			{
				_fontSize = value;
				_fontSizeIsSet = true;
				SetTextSize(_fontSize * _scaleX);
			}
		}

		public IFont Font
		{
			set
			{
				if (_font != value)
				{
					_font = value;
					_typefaceInvalid = true;
				}
			}

			get => _font;
		}

		public TextPaint FontPaint
		{
			get
			{
				if (!_fontPaintIsValid)
					CreateFontPaint();
				else if (_typefaceInvalid)
				{
					_fontPaint.SetTypeface(_font?.ToTypeface() ?? Typeface.Default);
					_typefaceInvalid = false;
				}

				ApplyBlendOverride(_fontPaint);
				return _fontPaint;
			}

			set
			{
				_fontPaint = value;
				_fontPaintIsValid = value is not null;
				// A paint that was cleared is created again with only the defaults, as before paints were created lazily.
				_fontPaintWasCleared = value is null;
			}
		}

		public global::Android.Graphics.Paint FillPaint
		{
			private get => _fillPaintIsValid ? _fillPaint : CreateFillPaint();

			set
			{
				_fillPaint = value;
				_fillPaintIsValid = value is not null;
				// A paint that was cleared is created again with only the defaults, as before paints were created lazily.
				_fillPaintWasCleared = value is null;
				_fillPaintHasShader = false;
				_fillBitmap = null;
				_fillGradient = null;
			}
		}

		public global::Android.Graphics.Paint StrokePaint
		{
			private get => _strokePaintIsValid ? _strokePaint : CreateStrokePaint();

			set
			{
				_strokePaint = value;
				_strokePaintIsValid = value is not null;
				// A paint that was cleared is created again with only the defaults, as before paints were created lazily.
				_strokePaintWasCleared = value is null;
			}
		}

		TextPaint CreateFontPaint()
		{
			var paint = _fontPaint = DefaultPaints.CreateFont(_fontPaint);
			_fontPaintIsValid = true;
			_typefaceInvalid = false;

			if (_fontPaintWasCleared)
			{
				_fontPaintWasCleared = false;
				return paint;
			}

			if (!ReferenceEquals(_fontColor, Colors.Black))
				paint.Color = AsFontColor(_fontColor);
			if (_textSizeIsSet)
				paint.TextSize = _textSize;
			if (_font is not null)
				paint.SetTypeface(_font.ToTypeface() ?? Typeface.Default);

			ApplyDeferredEffects(paint, FontColor);
			return paint;
		}

		global::Android.Graphics.Paint CreateFillPaint()
		{
			_fillPaint = CreateOrReset(_fillPaint, DefaultPaints.Fill);
			_fillPaintIsValid = true;
			if (_fillPaintWasCleared)
				_fillPaintWasCleared = false;
			else
				ApplyDeferredEffects(_fillPaint, FillColor);
			return _fillPaint;
		}

		global::Android.Graphics.Paint CreateStrokePaint()
		{
			var paint = _strokePaint = CreateOrReset(_strokePaint, DefaultPaints.Stroke);
			_strokePaintIsValid = true;
			if (_strokePaintWasCleared)
			{
				_strokePaintWasCleared = false;
				return paint;
			}

			if (_strokeWidthIsSet)
				paint.StrokeWidth = _strokeWidth;
			ApplyDeferredEffects(paint, StrokeColor);
			return paint;
		}

		static global::Android.Graphics.Paint CreateOrReset(global::Android.Graphics.Paint paint, global::Android.Graphics.Paint defaults)
		{
			if (paint is null)
				return new global::Android.Graphics.Paint(defaults);

			paint.Set(defaults);
			return paint;
		}

		// Applies the blur and shadow that were set while the paint didn't exist.
		void ApplyDeferredEffects(global::Android.Graphics.Paint paint, Color color)
		{
			if (_isBlurred)
				paint.SetMaskFilter(BlurFilter);
			if (_shadowed)
				ApplyShadow(paint, color?.Alpha ?? 1);
		}

		BlurMaskFilter BlurFilter => _blurFilter ??= new BlurMaskFilter(_blurRadius, BlurMaskFilter.Blur.Normal);

		static global::Android.Graphics.Color AsFontColor(Color color) =>
			color is not null ? color.AsColor() : global::Android.Graphics.Color.Black;

		void SetStrokeWidth(float width)
		{
			_strokeWidth = width;
			_strokeWidthIsSet = true;
			if (_strokePaintIsValid)
				_strokePaint.StrokeWidth = width;
		}

		void SetTextSize(float size)
		{
			_textSize = size;
			_textSizeIsSet = true;
			if (_fontPaintIsValid)
				_fontPaint.TextSize = size;
		}

		public global::Android.Graphics.Paint StrokePaintWithAlpha
		{
			get
			{
				var paint = StrokePaint;

				var r = (int)(_strokeColor.Red * 255f);
				var g = (int)(_strokeColor.Green * 255f);
				var b = (int)(_strokeColor.Blue * 255f);
				var a = (int)(_strokeColor.Alpha * 255f * Alpha);

				paint.SetARGB(a, r, g, b);
				ApplyBlendOverride(paint);
				return paint;
			}
		}

		public global::Android.Graphics.Paint FillPaintWithAlpha
		{
			get
			{
				var paint = FillPaint;

				var r = (int)(_fillColor.Red * 255f);
				var g = (int)(_fillColor.Green * 255f);
				var b = (int)(_fillColor.Blue * 255f);
				var a = (int)(_fillColor.Alpha * 255f * Alpha);

				paint.SetARGB(a, r, g, b);
				ApplyBlendOverride(paint);
				return paint;
			}
		}

		public void SetFillPaintShader(Shader shader)
		{
			if (shader is not null || _fillPaintIsValid)
				FillPaint.SetShader(shader);
			_fillPaintHasShader = shader is not null;
			_fillBitmap = null;
			_fillGradient = null;
		}

		internal void SetFillBitmap(Bitmap bitmap, Matrix scratchMatrix)
		{
			// Keep the Java bitmap alive even if the caller disposes its managed image wrapper.
			var source = new BitmapDrawable(null, bitmap);
			ApplyFillBitmap(source, bitmap, _scaleX, _scaleY, scratchMatrix);
		}

		internal void SetFillBitmapScale(float sx, float sy, Matrix scratchMatrix)
		{
			if (_fillBitmap is { } source && _bitmapScale != (sx, sy))
				ApplyFillBitmap(source, source.Bitmap, sx, sy, scratchMatrix);
		}

		void ApplyFillBitmap(BitmapDrawable source, Bitmap bitmap, float sx, float sy, Matrix scratchMatrix)
		{
			// Saved states keep their original shader and share only the source bitmap.
			using var shader = new BitmapShader(bitmap, Shader.TileMode.Repeat, Shader.TileMode.Repeat);
			scratchMatrix.SetScale(sx, sy);
			shader.SetLocalMatrix(scratchMatrix);
			SetFillPaintShader(shader);
			_fillBitmap = source;
			_bitmapScale = (sx, sy);
		}

		internal void ClearFillPaintShader()
		{
			if (_fillPaintHasShader)
				SetFillPaintShader(null);
			else
				_fillGradient = null;
		}

		internal bool SetFillGradient(FillGradient gradient, (float X, float Y) scale) => ApplyFillGradient(gradient, scale.X, scale.Y);

		internal void MarkFillColorAsGradientFallback() => _fillColorIsGradientFallback = true;

		bool ApplyFillGradient(FillGradient gradient, float sx, float sy)
		{
			// Saved states share the original shader. Replace it on this paint rather than mutating it.
			var shader = gradient.GetShader(sx, sy);
			if (shader is not null)
				SetFillPaintShader(shader);
			else
				ClearFillPaintShader();
			_fillGradient = gradient;
			_gradientScaleX = sx;
			_gradientScaleY = sy;
			return shader is not null;
		}

		internal sealed class FillGradient
		{
			// The prepared gradient and its shader are reused while a paint, its stops and the bounds stay
			// the same, so drawing an unchanged gradient doesn't create a Java shader or arrays every time.
			static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GradientPaint, FillGradient> s_lastGradients = new();

			readonly RectF _bounds;
			readonly float _scaleX;
			readonly float _scaleY;
			readonly float _alpha;
			readonly Point _start;
			readonly Point _end;
			readonly float? _radius;
			readonly double _sourceRadius;
			readonly Graphics.Color[] _sourceColors;
			readonly float[] _sourceOffsets;
			readonly int[] _colors;
			readonly float[] _stops;

			// The shader is shared by every paint and state that uses this gradient on the thread that created it,
			// so it's never disposed explicitly; the GC releases it with the last reference. Android creates a
			// shader's native object lazily without synchronization, so other threads get their own shader.
			// It's published together with its scale and thread so a reader never pairs it with another scale.
			ScaledShader _shader;

			sealed record ScaledShader(Shader Shader, float ScaleX, float ScaleY, int ThreadId);

			internal static FillGradient Get(GradientPaint paint, RectF bounds, float alpha, (float X, float Y) boundsScale)
			{
				if (s_lastGradients.TryGetValue(paint, out var gradient) && gradient.Matches(paint, bounds, alpha, boundsScale))
					return gradient;

				gradient = new FillGradient(paint, bounds, alpha, boundsScale);
				s_lastGradients.AddOrUpdate(paint, gradient);
				return gradient;
			}

			internal FillGradient(GradientPaint paint, RectF bounds, float alpha, (float X, float Y) boundsScale)
			{
				_bounds = bounds;
				(_scaleX, _scaleY) = boundsScale;
				_alpha = alpha;
				if (paint is LinearGradientPaint linear)
				{
					_start = linear.StartPoint;
					_end = linear.EndPoint;
				}
				else
				{
					var radial = (RadialGradientPaint)paint;
					_start = radial.Center;
					_sourceRadius = radial.Radius;
					_radius = (float)radial.Radius;
				}

				var sourceStops = paint.GradientStops;
				_sourceColors = new Graphics.Color[sourceStops.Length];
				_sourceOffsets = new float[sourceStops.Length];
				for (int i = 0; i < sourceStops.Length; i++)
				{
					_sourceColors[i] = sourceStops[i].Color;
					_sourceOffsets[i] = sourceStops[i].Offset;
				}

				var stops = paint.GetSortedStops();
				_colors = new int[stops.Length];
				_stops = new float[stops.Length];
				for (int i = 0; i < stops.Length; i++)
				{
					var color = stops[i].Color;
					color.ToRgb(out var r, out var g, out var b);
					var a = (byte)((color.Alpha * alpha).Clamp(0, 1) * 255f);
					_colors[i] = a << 24 | r << 16 | g << 8 | b;
					_stops[i] = stops[i].Offset;
				}
			}

			bool Matches(GradientPaint paint, RectF bounds, float alpha, (float X, float Y) boundsScale)
			{
				if (!_bounds.Equals(bounds) || _scaleX != boundsScale.X || _scaleY != boundsScale.Y || _alpha != alpha)
					return false;

				if (paint is LinearGradientPaint linear)
				{
					if (_radius is not null || linear.StartPoint != _start || linear.EndPoint != _end)
						return false;
				}
				else if (paint is not RadialGradientPaint radial || _radius is null || radial.Center != _start || radial.Radius != _sourceRadius)
				{
					return false;
				}

				// Stops are mutable and colors are immutable, so compare each stop's current color and offset.
				var stops = paint.GradientStops;
				if (stops.Length != _sourceColors.Length)
					return false;

				for (int i = 0; i < stops.Length; i++)
				{
					if (stops[i] is not { } stop || stop.Offset != _sourceOffsets[i] || !Equals(stop.Color, _sourceColors[i]))
						return false;
				}

				return true;
			}

			internal Shader GetShader(float sx, float sy)
			{
				int threadId = Environment.CurrentManagedThreadId;
				var cached = _shader;
				if (cached is not null && cached.ThreadId == threadId && cached.ScaleX == sx && cached.ScaleY == sy)
					return cached.Shader;

				var shader = CreateShader(sx, sy);
				if (shader is not null && (cached is null || cached.ThreadId == threadId))
					_shader = new ScaledShader(shader, sx, sy, threadId);

				return shader;
			}

			Shader CreateShader(float sx, float sy)
			{
				float ratioX = _scaleX == 0 ? 1 : sx / _scaleX;
				float ratioY = _scaleY == 0 ? 1 : sy / _scaleY;
				var bounds = new RectF(_bounds.X * ratioX, _bounds.Y * ratioY, _bounds.Width * ratioX, _bounds.Height * ratioY);
				float x = (float)(_start.X * bounds.Width) + bounds.X;
				float y = (float)(_start.Y * bounds.Height) + bounds.Y;
				if (_radius is float relativeRadius)
				{
					float radius = relativeRadius * Math.Max(bounds.Height, bounds.Width);
					if (radius == 0)
						radius = GeometryUtil.GetDistance(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
					// Android rejects a zero radius. Keep the logical gradient if the transform collapsed it.
					if (radius == 0 && sx == 0 && sy == 0 && (_bounds.Width != 0 || _bounds.Height != 0))
						return null;
					return new RadialGradient(x, y, radius, _colors, _stops, Shader.TileMode.Clamp);
				}

				float endX = (float)(_end.X * bounds.Width) + bounds.X;
				float endY = (float)(_end.Y * bounds.Height) + bounds.Y;
				return new LinearGradient(x, y, endX, endY, _colors, _stops, Shader.TileMode.Clamp);
			}
		}

		public void SetFillPaintFilterBitmap(bool value)
		{
			FillPaint.FilterBitmap = value;
		}

		public float ScaledStrokeSize => StrokeSize * _scaleX;

		public float ScaledFontSize => _fontSize * _scaleX;

		public new float ScaleX => _scaleX;

		public new float ScaleY => _scaleY;

		#region IDisposable Members

		public override void Dispose()
		{
			_fontPaint?.Dispose();
			_fontPaint = null;
			_fontPaintIsValid = false;

			_strokePaint?.Dispose();
			_strokePaint = null;
			_strokePaintIsValid = false;
			_strokeDashEffect?.Dispose();
			_strokeDashEffect = null;
			_scaledStrokeDashPattern = null;

			_fillPaint?.Dispose();
			_fillPaint = null;
			_fillPaintIsValid = false;
			_fillBitmap = null;

			_blurFilter?.Dispose();
			_blurFilter = null;

			base.Dispose();
		}

		#endregion

		public void SetShadow(float blur, float sx, float sy, global::Android.Graphics.Color color)
		{
			_shadowed = true;
			_shadowBlur = blur;
			_shadowX = sx;
			_shadowY = sy;
			_shadowColor = color;

			ApplyShadowToCreatedPaints();
		}

		public global::Android.Graphics.Paint GetShadowPaint(float sx, float sy)
		{
			if (_shadowed)
			{
				var shadowPaint = new global::Android.Graphics.Paint();
				shadowPaint.SetARGB(255, 0, 0, 0);
				shadowPaint.SetStyle(global::Android.Graphics.Paint.Style.Fill);
				shadowPaint.AntiAlias = true;
				shadowPaint.SetShadowLayer(_shadowBlur, _shadowX * sx, _shadowY * sy, _shadowColor);
				shadowPaint.Alpha = (int)(Alpha * 255f);
				return shadowPaint;
			}

			return null;
		}

		public global::Android.Graphics.Paint GetImagePaint(float sx, float sy)
		{
			var imagePaint = GetShadowPaint(sx, sy);
			if (imagePaint == null && (Alpha < 1 || BlendMode != BlendMode.Normal))
			{
				imagePaint = new global::Android.Graphics.Paint();
				imagePaint.SetARGB(255, 0, 0, 0);
				imagePaint.SetStyle(global::Android.Graphics.Paint.Style.Fill);
				imagePaint.AntiAlias = true;
				imagePaint.Alpha = (int)(Alpha * 255f);
			}

			if (imagePaint is not null)
				ApplyBlendOverride(imagePaint);

			return imagePaint;
		}

		/// <summary>
		/// Configures <paramref name="paint"/>, creating it if needed, as <see cref="GetImagePaint"/> configures the paint it creates.
		/// </summary>
		/// <returns><see langword="false"/> if images are drawn without a paint, as when <see cref="GetImagePaint"/> returns <see langword="null"/>.</returns>
		internal bool ConfigureImagePaint(ref global::Android.Graphics.Paint paint)
		{
			if (!_shadowed && Alpha >= 1 && BlendMode == BlendMode.Normal)
				return false;

			if (paint is null)
				paint = new global::Android.Graphics.Paint();
			else
				paint.Reset();

			paint.SetARGB(255, 0, 0, 0);
			paint.SetStyle(global::Android.Graphics.Paint.Style.Fill);
			paint.AntiAlias = true;
			if (_shadowed)
				paint.SetShadowLayer(_shadowBlur, _shadowX, _shadowY, _shadowColor);
			paint.Alpha = (int)(Alpha * 255f);
			ApplyBlendOverride(paint);
			return true;
		}

		void ApplyBlendOverride(global::Android.Graphics.Paint paint)
		{
			if (BlendOverride is BlendMode mode)
				PlatformBlendModes.Apply(paint, mode);
		}

		internal bool UsesDefaultTextSize => !_textSizeIsSet;

		public void SetScale(float sx, float sy)
		{
			_scaleX *= sx;
			_scaleY *= sy;
			ScaleGradientBounds(sx, sy);
			SetStrokeWidth(StrokeSize * _scaleX);
			SetTextSize(_fontSize * _scaleX);
		}

		internal void ScaleGradientBounds(float sx, float sy) =>
			GradientBoundsScale = (GradientBoundsScale.X * sx, GradientBoundsScale.Y * sy);

		internal void SetGradientBoundsScale((float X, float Y) scale)
		{
			if (_fillGradient is not null && scale.X > 0 && scale.Y > 0 &&
				(_gradientScaleX != scale.X || _gradientScaleY != scale.Y))
			{
				bool wasDeferred = !_fillPaintHasShader;
				bool restoreFillColor = wasDeferred && _fillColorIsGradientFallback;
				try
				{
					if (ApplyFillGradient(_fillGradient, scale.X, scale.Y) && restoreFillColor)
						FillColor = Colors.White;
				}
				catch (Java.Lang.IllegalArgumentException exc) when (wasDeferred)
				{
					System.Diagnostics.Debug.WriteLine(exc);
					ClearFillPaintShader();
				}
			}

			GradientBoundsScale = scale;
		}

		internal void SetAbsoluteScale(float sx, float sy, bool baseUsesDefaultTextSize)
		{
			_scaleY = sy;
			if (_scaleX != sx)
			{
				_scaleX = sx;
				SetStrokeWidth(StrokeSize * _scaleX);
			}

			if (_fontSizeIsSet || !baseUsesDefaultTextSize)
			{
				SetTextSize(_fontSize * _scaleX);
			}
			else if (_textSizeIsSet)
			{
				_textSizeIsSet = false;
				if (_fontPaintIsValid)
					_fontPaint.TextSize = DefaultPaints.Font.TextSize;
			}
		}

		public void Reset(global::Android.Graphics.Paint aFontPaint, global::Android.Graphics.Paint aFillPaint, global::Android.Graphics.Paint aStrokePaint)
		{
			_fontPaint?.Dispose();
			_fontPaint = ReferenceEquals(aFontPaint, DefaultPaints.Font) ? DefaultPaints.CreateFont(null) : new TextPaint(aFontPaint);
			_fontPaintIsValid = true;

			_fillPaint?.Dispose();
			_fillPaint = new global::Android.Graphics.Paint(aFillPaint);
			_fillPaintIsValid = true;
			_fillPaintHasShader = false;
			_fillBitmap = null;
			_fillGradient = null;

			_strokePaint?.Dispose();
			_strokePaint = new global::Android.Graphics.Paint(aStrokePaint);
			_strokePaintIsValid = true;

			_textSizeIsSet = false;
			_fontSizeIsSet = false;
			_strokeWidthIsSet = false;
			_fontPaintWasCleared = false;
			_fillPaintWasCleared = false;
			_strokePaintWasCleared = false;
			_typefaceInvalid = false;
			_font = null;
			_fontSize = 10f;
			Alpha = 1;
			BlendOverride = null;
			_scaleX = 1;
			_scaleY = 1;
			GradientBoundsScale = (1, 1);
		}

		void ApplyShadow(global::Android.Graphics.Paint paint, float alpha)
		{
			if (alpha > 0)
			{
				paint.SetShadowLayer(_shadowBlur, _shadowX, _shadowY, _shadowColor);
			}
			else
			{
				paint.ClearShadowLayer();
			}
		}

		void UpdateShadowState()
		{
			if (_shadowed)
				ApplyShadowToCreatedPaints();
		}

		void ApplyShadowToCreatedPaints()
		{
			if (_fillPaintIsValid)
				ApplyShadow(_fillPaint, FillColor.Alpha);
			if (_strokePaintIsValid)
				ApplyShadow(_strokePaint, StrokeColor.Alpha);
			if (_fontPaintIsValid)
				ApplyShadow(_fontPaint, FontColor.Alpha);
		}

		/// <summary>
		/// The paints that new states start from. They're shared by every canvas, so they must never be changed;
		/// states only copy them into their own paints.
		/// </summary>
		internal static class DefaultPaints
		{
			internal static readonly global::Android.Graphics.Paint Fill = CreateFill();
			internal static readonly global::Android.Graphics.Paint Stroke = CreateStroke();
			// Used only to reset the fields that TextPaint adds to Paint. New font paints are created by CreateFont
			// rather than copied from it, so that they use the current locale, which a copy would not update.
			internal static readonly TextPaint Font = CreateFont(null);

			static global::Android.Graphics.Paint CreateFill()
			{
				var paint = new global::Android.Graphics.Paint();
				paint.SetARGB(255, 255, 255, 255);
				paint.SetStyle(global::Android.Graphics.Paint.Style.Fill);
				paint.AntiAlias = true;
				return paint;
			}

			static global::Android.Graphics.Paint CreateStroke()
			{
				var paint = new global::Android.Graphics.Paint();
				paint.SetARGB(255, 0, 0, 0);
				paint.StrokeWidth = 1;
				paint.StrokeMiter = CanvasDefaults.DefaultMiterLimit;
				paint.SetStyle(global::Android.Graphics.Paint.Style.Stroke);
				paint.AntiAlias = true;
				return paint;
			}

			/// <summary>
			/// Creates a default font paint, or resets <paramref name="paint"/> to one.
			/// </summary>
			internal static TextPaint CreateFont(TextPaint paint)
			{
				if (paint is null)
				{
					paint = new TextPaint();
				}
				else
				{
					// Set resets the fields that TextPaint adds; Reset then resets the rest, including the locale.
					paint.Set(Font);
					paint.Reset();
				}

				paint.SetARGB(255, 0, 0, 0);
				paint.AntiAlias = true;

				var defaultFont = Typeface.Default;
				if (defaultFont != null)
					paint.SetTypeface(defaultFont);
				else
					System.Diagnostics.Debug.WriteLine("Unable to set the default font paint to Default");

				return paint;
			}
		}
	}
}
