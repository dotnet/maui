#nullable disable
using System;
using System.Buffers;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Diagnostics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Geometry = Microsoft.Maui.Controls.Shapes.Geometry;
using Rect = Microsoft.Maui.Graphics.Rect;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// An <see cref="Element" /> that occupies an area on the screen, has a visual appearance, and can obtain touch input.
	/// </summary>
	/// <remarks>
	/// The base class for most .NET MAUI on-screen elements. Provides most properties, events, and methods for presenting an item on screen.
	/// </remarks>

	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
	public partial class VisualElement : NavigableElement, IAnimatable, IVisualElementController, IResourcesProvider, IStyleElement, IFlowDirectionController, IPropertyPropagationController, IVisualController, IWindowController, IView, IControlsVisualElement, IConstrainedView, IViewLocalVisibility
	{
		/// <summary>Bindable property for <see cref="NavigableElement.Navigation"/>.</summary>
		[BindableProperty<INavigation>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public new static readonly BindableProperty NavigationProperty = NavigableElement.NavigationProperty;

		/// <inheritdoc cref="StyleableElement.StyleProperty" />
		[BindableProperty<Style>]
		public new static readonly BindableProperty StyleProperty = NavigableElement.StyleProperty;

		bool _inputTransparentExplicit = (bool)InputTransparentProperty.DefaultValue;

		/// <summary>Bindable property for <see cref="InputTransparent"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty InputTransparentProperty = BindableProperty<bool>.CreateCompatible(
			nameof(InputTransparent), typeof(VisualElement), false,
			propertyChanged: OnInputTransparentPropertyChanged, coerceValue: CoerceInputTransparentProperty);

		bool _isEnabledExplicit = (bool)IsEnabledProperty.DefaultValue;

		/// <summary>Bindable property for <see cref="IsEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsEnabledProperty = BindableProperty<bool>.CreateCompatible(nameof(IsEnabled), typeof(VisualElement), true, propertyChanged: OnIsEnabledPropertyChanged, coerceValue: CoerceIsEnabledProperty);

		// X, Y, Width and Height are read from the frame (see PublishedFrame) rather than stored, unless something
		// creates a context for one of them (a binding to it, for example).
		static readonly BindablePropertyKey XPropertyKey = FrameComponent(BindableProperty<double>.CreateReadOnlyCompatible(nameof(X), typeof(VisualElement), default(double)),
			static bindable => bindable is VisualElement element ? element.PublishedFrame.X : 0d);

		/// <summary>Bindable property for <see cref="X"/>.</summary>
		[BindableProperty<double>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty XProperty = XPropertyKey.BindableProperty;

		static readonly BindablePropertyKey YPropertyKey = FrameComponent(BindableProperty<double>.CreateReadOnlyCompatible(nameof(Y), typeof(VisualElement), default(double)),
			static bindable => bindable is VisualElement element ? element.PublishedFrame.Y : 0d);

		/// <summary>Bindable property for <see cref="Y"/>.</summary>
		[BindableProperty<double>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty YProperty = YPropertyKey.BindableProperty;

		/// <summary>Bindable property for <see cref="AnchorX"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty AnchorXProperty = BindableProperty<double>.CreateCompatible(nameof(AnchorX), typeof(VisualElement), .5d);

		/// <summary>Bindable property for <see cref="AnchorY"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty AnchorYProperty = BindableProperty<double>.CreateCompatible(nameof(AnchorY), typeof(VisualElement), .5d);

		/// <summary>Bindable property for <see cref="TranslationX"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty TranslationXProperty = BindableProperty<double>.CreateCompatible(nameof(TranslationX), typeof(VisualElement), 0d);

		/// <summary>Bindable property for <see cref="TranslationY"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty TranslationYProperty = BindableProperty<double>.CreateCompatible(nameof(TranslationY), typeof(VisualElement), 0d);

		static readonly BindablePropertyKey WidthPropertyKey = FrameComponent(BindableProperty<double>.CreateReadOnlyCompatible(nameof(Width), typeof(VisualElement), -1d,
			coerceValue: (bindable, value) => CoerceSize(value)),
			static bindable => bindable is VisualElement element ? CoerceSize(element.PublishedFrame.Width) : -1d);

		/// <summary>Bindable property for <see cref="Width"/>.</summary>
		[BindableProperty<double>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty WidthProperty = WidthPropertyKey.BindableProperty;

		static readonly BindablePropertyKey HeightPropertyKey = FrameComponent(BindableProperty<double>.CreateReadOnlyCompatible(nameof(Height), typeof(VisualElement), -1d,
			coerceValue: (bindable, value) => CoerceSize(value)),
			static bindable => bindable is VisualElement element ? CoerceSize(element.PublishedFrame.Height) : -1d);

		static double CoerceSize(double value) => double.IsNaN(value) ? 0d : value;

		static BindablePropertyKey FrameComponent(BindablePropertyKey key, Func<BindableObject, double> instanceDefault)
		{
			((BindableProperty<double>)key.BindableProperty).WithInstanceDefault(instanceDefault, static bindable => bindable is VisualElement { _frameAssigned: true });
			return key;
		}

		/// <summary>Bindable property for <see cref="Height"/>.</summary>
		[BindableProperty<double>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty HeightProperty = HeightPropertyKey.BindableProperty;

		/// <summary>Bindable property for <see cref="Rotation"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty RotationProperty = BindableProperty<double>.CreateCompatible(nameof(Rotation), typeof(VisualElement), default(double));

		/// <summary>Bindable property for <see cref="RotationX"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty RotationXProperty = BindableProperty<double>.CreateCompatible(nameof(RotationX), typeof(VisualElement), default(double));

		/// <summary>Bindable property for <see cref="RotationY"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty RotationYProperty = BindableProperty<double>.CreateCompatible(nameof(RotationY), typeof(VisualElement), default(double));

		/// <summary>Bindable property for <see cref="Scale"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty ScaleProperty = BindableProperty<double>.CreateCompatible(nameof(Scale), typeof(VisualElement), 1d);

		/// <summary>Bindable property for <see cref="ScaleX"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty ScaleXProperty = BindableProperty<double>.CreateCompatible(nameof(ScaleX), typeof(VisualElement), 1d);

		/// <summary>Bindable property for <see cref="ScaleY"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty ScaleYProperty = BindableProperty<double>.CreateCompatible(nameof(ScaleY), typeof(VisualElement), 1d);

		[BindableProperty<string>]
		internal static readonly BindableProperty TransformProperty = BindableProperty<string>.CreateCompatible("Transform", typeof(VisualElement), null, propertyChanged: OnTransformChanged);

		/// <summary>Bindable property for <see cref="Clip"/>.</summary>
		[BindableProperty<Geometry>]
		public static readonly BindableProperty ClipProperty = BindableProperty<Geometry>.CreateCompatible(nameof(Clip), typeof(VisualElement), null,
			propertyChanging: (bindable, oldvalue, newvalue) =>
			{
				if (oldvalue != null)
					(bindable as VisualElement)?.StopNotifyingClipChanges();
			},
			propertyChanged: (bindable, oldvalue, newvalue) =>
			{
				if (newvalue != null)
					(bindable as VisualElement)?.NotifyClipChanges();
			});

		void NotifyClipChanges()
		{
			var clip = Clip;
			if (clip != null)
			{
				_clipChanged ??= (sender, e) => OnPropertyChanged(nameof(Clip));
				_clipProxy ??= new();
				TrackWeakEventProxy(_clipProxy);
				_clipProxy.Subscribe(clip, _clipChanged);
			}
		}

		void StopNotifyingClipChanges()
		{
			_clipProxy?.Unsubscribe();
		}

		class WeakClipChangedProxy : WeakEventProxy<Geometry, EventHandler>
		{
			void OnClipChanged(object sender, EventArgs e)
			{
				if (TryGetHandler(out var handler))
				{
					handler(sender, e);
				}
				else
				{
					Unsubscribe();
				}
			}

			public override void Subscribe(Geometry source, EventHandler handler)
			{
				if (TryGetSource(out var s))
				{
					s.PropertyChanged -= OnClipChanged;

					if (s is GeometryGroup g)
						g.InvalidateGeometryRequested -= OnClipChanged;
				}

				source.PropertyChanged += OnClipChanged;
				if (source is GeometryGroup geometryGroup)
					geometryGroup.InvalidateGeometryRequested += OnClipChanged;

				base.Subscribe(source, handler);
			}

			public override void Unsubscribe()
			{
				if (TryGetSource(out var s))
				{
					s.PropertyChanged -= OnClipChanged;

					if (s is GeometryGroup g)
						g.InvalidateGeometryRequested -= OnClipChanged;
				}
				base.Unsubscribe();
			}
		}

		/// <summary>Bindable property for <see cref="Visual"/>.</summary>
		[BindableProperty<IVisual>]
		public static readonly BindableProperty VisualProperty =
			BindableProperty<IVisual>.CreateCompatible(nameof(Visual), typeof(VisualElement), VisualMarker.MatchParent,
									validateValue: (b, v) => v != null, propertyChanged: OnVisualChanged);

		static IVisual _defaultVisual = VisualMarker.Default;
		IVisual _effectiveVisual = _defaultVisual;

		/// <summary>
		/// Gets or sets a <see cref="IVisual"/> implementation that overrides the visual appearance of an element. This is a bindable property.
		/// </summary>
		[TypeConverter(typeof(VisualTypeConverter))]
		public IVisual Visual
		{
			get { return GetValue((BindableProperty<IVisual>)VisualProperty); }
			set { SetValue((BindableProperty<IVisual>)VisualProperty, value); }
		}

		internal static void SetDefaultVisual(IVisual visual) => _defaultVisual = visual;

		/// <inheritdoc/>
		IVisual IVisualController.EffectiveVisual
		{
			get { return _effectiveVisual; }
			set
			{
				if (value == _effectiveVisual)
					return;

				_effectiveVisual = value;
				OnPropertyChanged(VisualProperty.PropertyName);
			}
		}

		static void OnTransformChanged(BindableObject bindable, object oldValue, object newValue)
		{
			if ((string)newValue == "none")
			{
				bindable.ClearValue(TranslationXProperty);
				bindable.ClearValue(TranslationYProperty);
				bindable.ClearValue(RotationProperty);
				bindable.ClearValue(RotationXProperty);
				bindable.ClearValue(RotationYProperty);
				bindable.ClearValue(ScaleProperty);
				bindable.ClearValue(ScaleXProperty);
				bindable.ClearValue(ScaleYProperty);
				return;
			}
			ParseTransform(((string)newValue).AsSpan(), bindable,
				static (target, property, value) => target.SetValue((BindableProperty<double>)property, value));
		}

		internal static void ParseTransform<TState>(ReadOnlySpan<char> transforms, TState state,
			Action<TState, BindableProperty, double> set, bool strict = false)
		{
			foreach (Range range in transforms.Split(' '))
			{
				var transform = transforms[range];
				var openBracket = transform.IndexOf('(');
				var closeBracket = transform.IndexOf(')');
				if (openBracket < 0 || closeBracket < 0 || (strict && (closeBracket < openBracket || closeBracket != transform.Length - 1)))
					throw new FormatException("Format for transform is 'none | transform(value) [transform(value) ]*'");
				var transformName = transform.Slice(0, openBracket);
				var value = transform.Slice(openBracket + 1, closeBracket - openBracket - 1);
				double translationX, translationY, scaleX, scaleY, rotateX, rotateY, rotate;
				if (MatchesTransformName(transformName, "translateX", strict) && TryParseTransformValue(value, strict, out translationX))
					set(state, TranslationXProperty, translationX);
				else if (MatchesTransformName(transformName, "translateY", strict) && TryParseTransformValue(value, strict, out translationY))
					set(state, TranslationYProperty, translationY);
				else if (MatchesTransformName(transformName, "translate", strict))
				{
					// translate(tx) is the same as translate(tx, 0)
					SplitTransformValues(value, strict, out var first, out var second, out var hasSecond);
					translationY = 0;
					if (TryParseTransformValue(first, strict, out translationX) && (!hasSecond || TryParseTransformValue(second, strict, out translationY)))
					{
						set(state, TranslationXProperty, translationX);
						set(state, TranslationYProperty, translationY);
					}
					else if (strict)
						throw new FormatException("Invalid translate arguments");
				}
				else if (MatchesTransformName(transformName, "scaleX", strict) && TryParseTransformValue(value, strict, out scaleX))
					set(state, ScaleXProperty, scaleX);
				else if (MatchesTransformName(transformName, "scaleY", strict) && TryParseTransformValue(value, strict, out scaleY))
					set(state, ScaleYProperty, scaleY);
				else if (MatchesTransformName(transformName, "scale", strict))
				{
					// scale(s) is the same as scale(s, s)
					SplitTransformValues(value, strict, out var first, out var second, out var hasSecond);
					scaleY = 0;
					if (TryParseTransformValue(first, strict, out scaleX) && (!hasSecond || TryParseTransformValue(second, strict, out scaleY)))
					{
						set(state, ScaleXProperty, scaleX);
						set(state, ScaleYProperty, hasSecond ? scaleY : scaleX);
					}
					else if (strict)
						throw new FormatException("Invalid scale arguments");
				}
				else if (MatchesTransformName(transformName, "rotateX", strict) && TryParseTransformValue(value, strict, out rotateX))
					set(state, RotationXProperty, rotateX);
				else if (MatchesTransformName(transformName, "rotateY", strict) && TryParseTransformValue(value, strict, out rotateY))
					set(state, RotationYProperty, rotateY);
				else if (MatchesTransformName(transformName, "rotate", strict) && TryParseTransformValue(value, strict, out rotate))
					set(state, RotationProperty, rotate);
				else
					throw new FormatException("Invalid transform name");
			}
		}

		static bool MatchesTransformName(ReadOnlySpan<char> name, string expected, bool strict)
			=> strict ? name.Equals(expected, StringComparison.OrdinalIgnoreCase) : name.StartsWith(expected, StringComparison.OrdinalIgnoreCase);

		static bool TryParseTransformValue(ReadOnlySpan<char> value, bool strict, out double result)
			=> double.TryParse(value, strict ? NumberStyles.Float : NumberStyles.Float | NumberStyles.AllowThousands,
				CultureInfo.InvariantCulture, out result) && (!strict || double.IsFinite(result));

		// The legacy transform property ignores any arguments after the second.
		static void SplitTransformValues(ReadOnlySpan<char> value, bool strict, out ReadOnlySpan<char> first, out ReadOnlySpan<char> second, out bool hasSecond)
		{
			int comma = value.IndexOf(',');
			if (comma < 0)
			{
				first = value;
				second = default;
				hasSecond = false;
				return;
			}

			first = value.Slice(0, comma);
			second = value.Slice(comma + 1);
			int nextComma = second.IndexOf(',');
			if (nextComma >= 0)
			{
				if (strict)
					throw new FormatException("Expected at most two transform arguments");
				second = second.Slice(0, nextComma);
			}
			hasSecond = true;
		}

		[BindableProperty<Point>]
		internal static readonly BindableProperty TransformOriginProperty =
			BindableProperty<Point>.CreateCompatible("TransformOrigin", typeof(VisualElement), new Point(.5d, .5d),
									propertyChanged: (b, o, n) => { (((VisualElement)b).AnchorX, ((VisualElement)b).AnchorY) = n; });

		/// <summary>Bindable property for <see cref="IsVisible"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsVisibleProperty = BindableProperty<bool>.CreateCompatible(nameof(IsVisible), typeof(VisualElement), true,
			propertyChanged: static (bindable, oldvalue, newvalue) => ((VisualElement)bindable).OnIsVisibleChanged(oldvalue, newvalue));

		bool _isVisibleCumulative = (bool)IsVisibleProperty.DefaultValue;

		/// <summary>Bindable property for <see cref="Opacity"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty OpacityProperty = BindableProperty<double>.CreateCompatible(nameof(Opacity), typeof(VisualElement), 1d,
			coerceValue: static (bindable, value) => value.Clamp(0, 1));

		/// <summary>Bindable property for <see cref="BackgroundColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty BackgroundColorProperty = BindableProperty<Color>.CreateCompatible(nameof(BackgroundColor), typeof(VisualElement), null);

		/// <summary>Bindable property for <see cref="Background"/>.</summary>
		[BindableProperty<Brush>]
		public static readonly BindableProperty BackgroundProperty = BindableProperty<Brush>.CreateCompatible(nameof(Background), typeof(VisualElement), Brush.Default,
			propertyChanging: (bindable, oldvalue, newvalue) =>
			{
				if (oldvalue == null)
					return;

				(bindable as VisualElement)?.StopNotifyingBackgroundChanges();
			},
			propertyChanged: (bindable, oldvalue, newvalue) =>
			{
				if (newvalue == null)
					return;

				(bindable as VisualElement)?.NotifyBackgroundChanges();
			});

		WeakBackgroundChangedProxy _backgroundProxy;
		WeakClipChangedProxy _clipProxy;
		EventHandler _backgroundChanged, _clipChanged;
		WeakNotifyPropertyChangedProxy _shadowProxy = null;
		PropertyChangedEventHandler _shadowChanged;

		void NotifyBackgroundChanges()
		{
			var background = Background;
			if (background is ImmutableBrush)
				return;

			if (background != null)
			{
				SetInheritedBindingContext(background, BindingContext);
				_backgroundChanged ??= (sender, e) => OnPropertyChanged(nameof(Background));
				_backgroundProxy ??= new();
				TrackWeakEventProxy(_backgroundProxy);
				_backgroundProxy.Subscribe(background, _backgroundChanged);

				RefreshResourcesOnBrushAttachment();
				AddResourceScopeChangedListener(background.OnParentResourcesChanged);
			}
		}

		void StopNotifyingBackgroundChanges()
		{
			var background = Background;
			if (background is ImmutableBrush)
				return;

			if (background != null)
			{
				((IElementDefinition)this).RemoveResourcesChangedListener(background.OnParentResourcesChanged);

				SetInheritedBindingContext(background, null);
				_backgroundProxy?.Unsubscribe();
			}
		}

		class WeakBackgroundChangedProxy : WeakEventProxy<Brush, EventHandler>
		{
			void OnBackgroundChanged(object sender, EventArgs e)
			{
				if (TryGetHandler(out var handler))
				{
					handler(sender, e);
				}
				else
				{
					Unsubscribe();
				}
			}

			public override void Subscribe(Brush source, EventHandler handler)
			{
				if (TryGetSource(out var s))
				{
					s.PropertyChanged -= OnBackgroundChanged;

					if (s is GradientBrush g)
						g.InvalidateGradientBrushRequested -= OnBackgroundChanged;
				}

				source.PropertyChanged += OnBackgroundChanged;
				if (source is GradientBrush gradientBrush)
					gradientBrush.InvalidateGradientBrushRequested += OnBackgroundChanged;

				base.Subscribe(source, handler);
			}

			public override void Unsubscribe()
			{
				if (TryGetSource(out var s))
				{
					s.PropertyChanged -= OnBackgroundChanged;

					if (s is GradientBrush g)
						g.InvalidateGradientBrushRequested -= OnBackgroundChanged;
				}
				base.Unsubscribe();
			}
		}

		internal static readonly BindablePropertyKey BehaviorsPropertyKey = BindableProperty<IList<Behavior>>.CreateReadOnlyCompatible(nameof(Behaviors), typeof(VisualElement), default(IList<Behavior>),
			defaultValueCreator: bindable =>
			{
				var collection = new AttachedCollection<Behavior>();
				collection.AttachTo(bindable);
				return collection;
			});

		/// <summary>Bindable property for <see cref="Behaviors"/>.</summary>
		[BindableProperty<IList<Behavior>>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty BehaviorsProperty = BehaviorsPropertyKey.BindableProperty;

		internal static readonly BindablePropertyKey TriggersPropertyKey = BindableProperty<IList<TriggerBase>>.CreateReadOnlyCompatible(nameof(Triggers), typeof(VisualElement), default(IList<TriggerBase>),
			defaultValueCreator: bindable =>
			{
				var collection = new AttachedCollection<TriggerBase>();
				collection.AttachTo(bindable);
				return collection;
			});

		/// <summary>Bindable property for <see cref="Triggers"/>.</summary>
		[BindableProperty<IList<TriggerBase>>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty TriggersProperty = TriggersPropertyKey.BindableProperty;

		/// <summary>Bindable property for <see cref="WidthRequest"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty WidthRequestProperty = BindableProperty<double>.CreateCompatible(nameof(WidthRequest), typeof(VisualElement), -1d, propertyChanged: static (bindable, _, _) => OnRequestChanged(bindable, null, null));

		/// <summary>Bindable property for <see cref="HeightRequest"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty HeightRequestProperty = BindableProperty<double>.CreateCompatible(nameof(HeightRequest), typeof(VisualElement), -1d, propertyChanged: static (bindable, _, _) => OnRequestChanged(bindable, null, null));

		/// <summary>Bindable property for <see cref="MinimumWidthRequest"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty MinimumWidthRequestProperty = BindableProperty<double>.CreateCompatible(nameof(MinimumWidthRequest), typeof(VisualElement), -1d, propertyChanged: static (bindable, _, _) => OnRequestChanged(bindable, null, null));


		/// <summary>Bindable property for <see cref="MinimumHeightRequest"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty MinimumHeightRequestProperty = BindableProperty<double>.CreateCompatible(nameof(MinimumHeightRequest), typeof(VisualElement), -1d, propertyChanged: static (bindable, _, _) => OnRequestChanged(bindable, null, null));

		/// <summary>Bindable property for <see cref="MaximumWidthRequest"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty MaximumWidthRequestProperty = BindableProperty<double>.CreateCompatible(nameof(MaximumWidthRequest), typeof(VisualElement), double.PositiveInfinity, propertyChanged: static (bindable, _, _) => OnRequestChanged(bindable, null, null));

		/// <summary>Bindable property for <see cref="MaximumHeightRequest"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty MaximumHeightRequestProperty = BindableProperty<double>.CreateCompatible(nameof(MaximumHeightRequest), typeof(VisualElement), double.PositiveInfinity, propertyChanged: static (bindable, _, _) => OnRequestChanged(bindable, null, null));

		/// <summary>Bindable property for <see cref="IsFocused"/>.</summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static readonly BindablePropertyKey IsFocusedPropertyKey = BindableProperty<bool>.CreateReadOnlyCompatible(nameof(IsFocused),
			typeof(VisualElement), default(bool), propertyChanged: OnIsFocusedPropertyChanged);

		/// <summary>Bindable property for <see cref="IsFocused"/>.</summary>
		[BindableProperty<bool>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty IsFocusedProperty = IsFocusedPropertyKey.BindableProperty;

		/// <summary>Bindable property for <see cref="FlowDirection"/>.</summary>
		[BindableProperty<FlowDirection>]
		public static readonly BindableProperty FlowDirectionProperty = BindableProperty<FlowDirection>.CreateCompatible(nameof(FlowDirection), typeof(VisualElement), FlowDirection.MatchParent, propertyChanging: FlowDirectionChanging, propertyChanged: FlowDirectionChanged);

		IFlowDirectionController FlowController => this;

		/// <summary>
		/// Gets or sets the layout flow direction. This is a bindable property.
		/// </summary>
		[TypeConverter(typeof(FlowDirectionConverter))]
		public FlowDirection FlowDirection
		{
			get { return GetValue((BindableProperty<FlowDirection>)FlowDirectionProperty); }
			set { SetValue((BindableProperty<FlowDirection>)FlowDirectionProperty, value); }
		}

		EffectiveFlowDirection _effectiveFlowDirection = default(EffectiveFlowDirection);
		EffectiveFlowDirection IFlowDirectionController.EffectiveFlowDirection
		{
			get => _effectiveFlowDirection;
			set => SetEffectiveFlowDirection(value, true);
		}

		void SetEffectiveFlowDirection(EffectiveFlowDirection value, bool fireFlowDirectionPropertyChanged)
		{
			if (value == _effectiveFlowDirection)
				return;

			_effectiveFlowDirection = value;
			InvalidateMeasureInternal(InvalidationTrigger.Undefined);

			if (fireFlowDirectionPropertyChanged)
				OnPropertyChanged(FlowDirectionProperty.PropertyName);

		}

		/// <inheritdoc/>
		EffectiveFlowDirection IVisualElementController.EffectiveFlowDirection => FlowController.EffectiveFlowDirection;

		WindowPropertyValue _window;

		static readonly BindablePropertyKey WindowPropertyKey = CreateWindowProperty();

		static BindablePropertyKey CreateWindowProperty()
		{
			var key = BindableProperty<Window>.CreateReadOnlyCompatible(
				nameof(Window), typeof(VisualElement), null, propertyChanged: OnWindowChanged);
			((BindableProperty<Window>)key.BindableProperty).WithInstanceDefault(
				static bindable => bindable is VisualElement element ? element._window.Value : null,
				static bindable => bindable is VisualElement element && element._window.IsSet);
			return key;
		}

		/// <summary>Bindable property for <see cref="Window"/>.</summary>
		[BindableProperty<Window>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty WindowProperty = WindowPropertyKey.BindableProperty;

		/// <summary>
		/// Gets the <see cref="Window"/> that is associated with an element. This is a read-only bindable property.
		/// </summary>
		public Window Window => GetValue((BindableProperty<Window>)WindowProperty);

		/// <inheritdoc/>
		Window IWindowController.Window
		{
			get => GetValue((BindableProperty<Window>)WindowProperty);
			set => _window.Set(this, WindowPropertyKey, value);
		}

#pragma warning disable CS0618 // Type or member is obsolete
		// Only used by the legacy (obsolete) measure path, so it is created lazily
		Dictionary<Size, SizeRequest> _measureCache;
#pragma warning restore CS0618 // Type or member is obsolete

		int _batched;
		LayoutConstraint _computedConstraint;

		bool _isInPlatformLayout;

		bool _isPlatformStateConsistent = true;

		bool _isPlatformEnabled;

		double _mockHeight = -1;

		double _mockWidth = -1;

		double _mockX = -1;

		double _mockY = -1;

		LayoutConstraint _selfConstraint;

		/// <summary>
		/// Initializes a new instance of the <see cref="VisualElement"/> class.
		/// </summary>
		protected internal VisualElement()
		{
		}

		/// <summary>
		/// Gets or sets the X component of the center point for any transform operation, relative to the bounds of the element. This is a bindable property.
		/// </summary>
		/// <remarks>The default value is 0.5.</remarks>
		public double AnchorX
		{
			get { return GetValue((BindableProperty<double>)AnchorXProperty); }
			set { SetValue((BindableProperty<double>)AnchorXProperty, value); }
		}

		/// <summary>
		/// Gets or sets the Y component of the center point for any transform operation, relative to the bounds of the element. This is a bindable property.
		/// </summary>
		/// <remarks>The default value is 0.5.</remarks>
		public double AnchorY
		{
			get { return GetValue((BindableProperty<double>)AnchorYProperty); }
			set { SetValue((BindableProperty<double>)AnchorYProperty, value); }
		}

		/// <summary>
		/// Gets or sets the <see cref="Color"/> which will fill the background of an element. This is a bindable property.
		/// </summary>
		/// <remarks>For background gradients and such, use <see cref="Background"/>.</remarks>
		public Color BackgroundColor
		{
			get { return GetValue((BindableProperty<Color>)BackgroundColorProperty); }
			set { SetValue((BindableProperty<Color>)BackgroundColorProperty, value); }
		}

		/// <summary>
		/// Gets or sets the <see cref="Brush"/> which will be used to fill the background of an element. This is a bindable property.
		/// </summary>
		[TypeConverter(typeof(BrushTypeConverter))]
		public Brush Background
		{
			get { return GetValue((BindableProperty<Brush>)BackgroundProperty); }
			set { SetValue((BindableProperty<Brush>)BackgroundProperty, value); }
		}

		/// <summary>
		/// Gets the list of <see cref="Behavior"/> objects associated to this element. This is a read-only bindable property.
		/// </summary>
		/// <remarks>Behaviors do not inherit the element's <see cref="BindableObject.BindingContext"/>, so bindings inside them do not inherit the enclosing <c>x:DataType</c>.</remarks>
		[Xaml.DoesNotInheritDataType]
		public IList<Behavior> Behaviors
		{
			get { return GetValue((BindableProperty<IList<Behavior>>)BehaviorsProperty); }
		}

		/// <summary>
		/// Gets the bounds of the element in device-independent units.
		/// </summary>
		/// <remarks><see cref="Bounds"/> is assigned during layout.</remarks>
		public Rect Bounds
		{
			get { return IsMocked() ? new Rect(_mockX, _mockY, _mockWidth, _mockHeight) : _frame; }
			private set
			{
				Frame = value;
			}
		}

		/// <summary>
		/// Gets the current rendered height of this element in device-independent units. This is a read-only bindable property.
		/// </summary>
		/// <value>
		/// The height of the element in device-independent units (DIUs).
		/// </value>
		/// <remarks>
		/// <para>The height of an element is set during layout.</para>
		/// <para>
		/// Device-independent units (DIUs) provide a consistent unit of measurement across different screen densities.
		/// One device-independent unit equals one pixel on a 96-DPI display.
		/// </para>
		/// </remarks>
		public double Height
		{
			get { return _mockHeight == -1 ? (_frameComponentStored ? GetValue((BindableProperty<double>)HeightProperty) : CoerceSize(PublishedFrame.Height)) : _mockHeight; }
		}

		/// <summary>
		/// Gets or sets the desired height override of this element in device-independent units. This is a bindable property.
		/// </summary>
		/// <value>
		/// The desired height in device-independent units (DIUs), or -1 if unset.
		/// </value>
		/// <remarks>
		/// <para>The default value is -1, which means the value is unset; the effective minimum height will be zero.</para>
		/// <para><see cref="HeightRequest"/> does not immediately change the <see cref="Bounds"/> of an element; setting the <see cref="HeightRequest"/> will change the resulting height of the element during the next layout pass.</para>
		/// <para>
		/// Device-independent units (DIUs) provide a consistent unit of measurement across different screen densities.
		/// One device-independent unit equals one pixel on a 96-DPI display.
		/// </para>
		/// </remarks>
		public double HeightRequest
		{
			get { return GetValue((BindableProperty<double>)HeightRequestProperty); }
			set { SetValue((BindableProperty<double>)HeightRequestProperty, value); }
		}

		/// <summary>
		/// Gets or sets a value indicating whether this element responds to hit testing during user interaction. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// <para>The default value is <see langword="false"/>.</para>
		/// <para>Setting <see cref="InputTransparent"/> to <see langword="true"/> makes the element invisible to touch and pointer input. The input is passed to the first non-input-transparent element that is visually behind the input transparent element. </para>
		/// </remarks>
		public bool InputTransparent
		{
			get { return GetValue((BindableProperty<bool>)InputTransparentProperty); }
			set { SetValue((BindableProperty<bool>)InputTransparentProperty, value); }
		}

		/// <summary>
		/// Gets or sets a value indicating whether this element is enabled in the user interface. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// <para>The default value is <see langword="true"/>.</para>
		/// <para>Elements that are not enabled will not receive focus or respond to input events.</para>
		/// </remarks>
		public bool IsEnabled
		{
			get { return GetValue((BindableProperty<bool>)IsEnabledProperty); }
			set { SetValue((BindableProperty<bool>)IsEnabledProperty, value); }
		}

		/// <summary>
		/// This value represents the cumulative IsEnabled value.
		/// All types that override this property need to also invoke
		/// the RefreshIsEnabledProperty() method if the value will change.
		/// </summary>
		protected virtual bool IsEnabledCore
		{
			get
			{
				if (_isEnabledExplicit == false)
				{
					// If the explicitly set value is false, then nothing else matters
					// And we can save the effort of a Parent check
					return false;
				}

				var parent = Parent as VisualElement;
				if (parent is not null && !parent.IsEnabled)
					return false;

				return _isEnabledExplicit;
			}
		}

		/// <summary>
		/// This value represents the cumulative InputTransparent value.
		/// 
		/// This method is not virtual as none of the derived types actually need
		/// to change the calculation. If this ever needs to change, then the
		/// InputTransparentContainerElement.OnCascadeInputTransparentPropertyChanged
		/// method should also call the RefreshPropertyValue() method - just like how the
		/// RefreshIsEnabledProperty() method does.
		/// </summary>
		private protected bool InputTransparentCore
		{
			get
			{
				if (_inputTransparentExplicit == true)
				{
					// If the explicitly set value is true, then nothing else matters
					// And we can save the effort of a Parent check
					return true;
				}

				var parent = Parent as IInputTransparentContainerElement;
				while (parent is not null)
				{
					if (parent.CascadeInputTransparent && parent.InputTransparent)
						return true;
					parent = parent.Parent as IInputTransparentContainerElement;
				}

				return _inputTransparentExplicit;
			}
		}

		/// <summary>
		/// Gets a value indicating whether this element is focused currently. This is a bindable property.
		/// </summary>
		/// <remarks>Applications may have multiple focuses depending on the implementation of the underlying platform. Menus and modals in particular may leave multiple items with focus.</remarks>
		public bool IsFocused => GetValue((BindableProperty<bool>)IsFocusedProperty);

		/// <summary>
		/// Gets or sets a value that determines whether this element will be visible on screen and take up space in layouts. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// <para>This property represents the visibility set directly on the element. The effective visibility, available through <see cref="IView.Visibility"/>, also depends on the visibility of the element's ancestors.</para>
		/// <para>When an element has <see cref="IsVisible"/> set to <see langword="false"/> it will no longer take up space in layouts or be eligible to receive any kind of input event.</para>
		/// <para>When a hidden container is measured explicitly, its locally visible children can still contribute to its measured size.</para>
		/// </remarks>
		[TypeConverter(typeof(VisibilityConverter))]
		public bool IsVisible
		{
			get { return GetValue((BindableProperty<bool>)IsVisibleProperty); }
			set { SetValue((BindableProperty<bool>)IsVisibleProperty, value); }
		}

		/// <summary>
		/// Gets or sets the minimum height the element will request during layout in device-independent units. This is a bindable property.
		/// </summary>
		/// <value>
		/// The minimum height in device-independent units (DIUs), or -1 if unset.
		/// </value>
		/// <remarks>
		/// <para>The default value is -1, which means the value is unset and a height will be determined automatically.</para>
		/// <para><see cref="MinimumHeightRequest"/> is used to ensure that the element has at least the specified height during layout.</para>
		/// <para>
		/// Device-independent units (DIUs) provide a consistent unit of measurement across different screen densities.
		/// One device-independent unit equals one pixel on a 96-DPI display.
		/// </para>
		/// </remarks>
		public double MinimumHeightRequest
		{
			get { return GetValue((BindableProperty<double>)MinimumHeightRequestProperty); }
			set { SetValue((BindableProperty<double>)MinimumHeightRequestProperty, value); }
		}

		/// <summary>
		/// Gets or sets the minimum width the element will request during layout in device-independent units. This is a bindable property.
		/// </summary>
		/// <value>
		/// The minimum width in device-independent units (DIUs), or -1 if unset.
		/// </value>
		/// <remarks>
		/// <para>The default value is -1, which means the value is unset; the effective minimum width will be zero.</para>
		/// <para><see cref="MinimumWidthRequest"/> is used to ensure that the element has at least the specified width during layout.</para>
		/// <para>
		/// Device-independent units (DIUs) provide a consistent unit of measurement across different screen densities.
		/// One device-independent unit equals one pixel on a 96-DPI display.
		/// </para>
		/// </remarks>
		public double MinimumWidthRequest
		{
			get { return GetValue((BindableProperty<double>)MinimumWidthRequestProperty); }
			set { SetValue((BindableProperty<double>)MinimumWidthRequestProperty, value); }
		}

		/// <summary>
		/// Gets or sets the maximum height the element will request during layout in device-independent units. This is a bindable property.
		/// </summary>
		/// <value>
		/// The maximum height in device-independent units (DIUs). The default is <see cref="double.PositiveInfinity"/>.
		/// </value>
		/// <remarks>
		/// <para>The default value is <see cref="double.PositiveInfinity"/>.</para>
		/// <para><see cref="MaximumHeightRequest"/> is used to ensure that the element has no more than the specified height during layout.</para>
		/// <para>
		/// Device-independent units (DIUs) provide a consistent unit of measurement across different screen densities.
		/// One device-independent unit equals one pixel on a 96-DPI display.
		/// </para>
		/// </remarks>
		public double MaximumHeightRequest
		{
			get { return GetValue((BindableProperty<double>)MaximumHeightRequestProperty); }
			set { SetValue((BindableProperty<double>)MaximumHeightRequestProperty, value); }
		}

		/// <summary>
		/// Gets or sets the maximum width the element will request during layout in device-independent units. This is a bindable property.
		/// </summary>
		/// <value>
		/// The maximum width in device-independent units (DIUs). The default is <see cref="double.PositiveInfinity"/>.
		/// </value>
		/// <remarks>
		/// <para>The default value is <see cref="double.PositiveInfinity"/>.</para>
		/// <para><see cref="MaximumWidthRequest"/> is used to ensure the element has no more than the specified width during layout.</para>
		/// <para>
		/// Device-independent units (DIUs) provide a consistent unit of measurement across different screen densities.
		/// One device-independent unit equals one pixel on a 96-DPI display.
		/// </para>
		/// </remarks>
		public double MaximumWidthRequest
		{
			get { return GetValue((BindableProperty<double>)MaximumWidthRequestProperty); }
			set { SetValue((BindableProperty<double>)MaximumWidthRequestProperty, value); }
		}

		/// <summary>
		/// Gets or sets the opacity value applied to the element when it is rendered. The range of this value is 0 to 1; values outside this range will be set to the nearest valid value. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// <para>The default value is 1.0.</para>
		/// <para>
		/// The opacity value has no effect unless <see cref="IsVisible"/> is <see langword="true"/>. The effective opacity of an element is the value of <see cref="Opacity"/> multiplied by the opacity of the element's <c>Parent</c>. If a parent has 0.5 opacity, and a child has 0.5 opacity, the child will render with an effective 0.25 opacity.
		/// </para>
		/// </remarks>
		public double Opacity
		{
			get { return GetValue((BindableProperty<double>)OpacityProperty); }
			set { SetValue((BindableProperty<double>)OpacityProperty, value); }
		}

		/// <summary>
		/// Gets or sets the rotation (in degrees) about the Z-axis (affine rotation) when the element is rendered. This is a bindable property.
		/// </summary>
		/// <remarks>Rotation is applied relative to <see cref="AnchorX" /> and <see cref="AnchorY" />.</remarks>
		public double Rotation
		{
			get { return GetValue((BindableProperty<double>)RotationProperty); }
			set { SetValue((BindableProperty<double>)RotationProperty, value); }
		}

		/// <summary>
		/// Gets or sets the rotation (in degrees) about the X-axis (perspective rotation) when the element is rendered. This is a bindable property.
		/// </summary>
		/// <remarks>Rotation is applied relative to <see cref="AnchorX" /> and <see cref="AnchorY" />.</remarks>
		public double RotationX
		{
			get { return GetValue((BindableProperty<double>)RotationXProperty); }
			set { SetValue((BindableProperty<double>)RotationXProperty, value); }
		}

		/// <summary>
		/// Gets or sets the rotation (in degrees) about the Y-axis (perspective rotation) when the element is rendered. This is a bindable property.
		/// </summary>
		/// <remarks>Rotation is applied relative to <see cref="AnchorX" /> and <see cref="AnchorY" />.</remarks>
		public double RotationY
		{
			get { return GetValue((BindableProperty<double>)RotationYProperty); }
			set { SetValue((BindableProperty<double>)RotationYProperty, value); }
		}

		/// <summary>
		/// Gets or sets the scale factor applied to the element. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// <para>Default value is 1.0.</para>
		/// <para><see cref="Scale"/> is applied relative to <see cref="AnchorX" /> and <see cref="AnchorY" />.</para>
		/// </remarks>
		public double Scale
		{
			get => GetValue((BindableProperty<double>)ScaleProperty);
			set => SetValue((BindableProperty<double>)ScaleProperty, value);
		}

		/// <summary>
		/// Gets or sets a scale value to apply to the X direction. This is a bindable property.
		/// </summary>
		/// <remarks>The default value is 1.0.</remarks>
		public double ScaleX
		{
			get => GetValue((BindableProperty<double>)ScaleXProperty);
			set => SetValue((BindableProperty<double>)ScaleXProperty, value);
		}

		/// <summary>
		/// Gets or sets a scale value to apply to the Y direction. This is a bindable property.
		/// </summary>
		/// <remarks>The default value is 1.0.</remarks>
		public double ScaleY
		{
			get => GetValue((BindableProperty<double>)ScaleYProperty);
			set => SetValue((BindableProperty<double>)ScaleYProperty, value);
		}

		/// <summary>
		/// Gets or sets the X translation delta of the element in device-independent units. This is a bindable property.
		/// </summary>
		/// <value>
		/// The X translation offset in device-independent units (DIUs).
		/// </value>
		/// <remarks>
		/// <para>Translation is applied post layout. It is particularly good for applying animations. Translating an element outside the bounds of its parent container may prevent inputs from working.</para>
		/// <para>
		/// Device-independent units (DIUs) provide a consistent unit of measurement across different screen densities.
		/// One device-independent unit equals one pixel on a 96-DPI display.
		/// </para>
		/// </remarks>
		public double TranslationX
		{
			get { return GetValue((BindableProperty<double>)TranslationXProperty); }
			set { SetValue((BindableProperty<double>)TranslationXProperty, value); }
		}

		/// <summary>
		/// Gets or sets the Y translation delta of the element in device-independent units. This is a bindable property.
		/// </summary>
		/// <value>
		/// The Y translation offset in device-independent units (DIUs).
		/// </value>
		/// <remarks>
		/// <para>Translation is applied post layout. It is particularly good for applying animations. Translating an element outside the bounds of its parent container may prevent inputs from working.</para>
		/// <para>
		/// Device-independent units (DIUs) provide a consistent unit of measurement across different screen densities.
		/// One device-independent unit equals one pixel on a 96-DPI display.
		/// </para>
		/// </remarks>
		public double TranslationY
		{
			get { return GetValue((BindableProperty<double>)TranslationYProperty); }
			set { SetValue((BindableProperty<double>)TranslationYProperty, value); }
		}

		/// <summary>
		/// Gets the list of <see cref="TriggerBase"/> objects associated to this element. This is a read-only bindable property.
		/// </summary>
		public IList<TriggerBase> Triggers => GetValue((BindableProperty<IList<TriggerBase>>)TriggersProperty);

		/// <summary>
		/// Gets the current width of this element in device-independent units. This is a read-only bindable property.
		/// </summary>
		/// <value>
		/// The width of the element in device-independent units (DIUs).
		/// </value>
		/// <remarks>
		/// <para>The width value of an element is set during the layout cycle.</para>
		/// <para>
		/// Device-independent units (DIUs) provide a consistent unit of measurement across different screen densities.
		/// One device-independent unit equals one pixel on a 96-DPI display.
		/// </para>
		/// </remarks>
		public double Width
		{
			get { return _mockWidth == -1 ? (_frameComponentStored ? GetValue((BindableProperty<double>)WidthProperty) : CoerceSize(PublishedFrame.Width)) : _mockWidth; }
		}

		/// <summary>
		/// Gets or sets the desired width override of this element in device-independent units. This is a bindable property.
		/// </summary>
		/// <value>
		/// The desired width in device-independent units (DIUs), or -1 if unset.
		/// </value>
		/// <remarks>
		/// <para>The default value is -1, which means the value is unset and a width will be determined automatically.</para>
		/// <para><see cref="WidthRequest"/> does not immediately change the <see cref="Bounds"/> of an element; setting the <see cref="WidthRequest"/> will change the resulting width of the element during the next layout pass.</para>
		/// <para>
		/// Device-independent units (DIUs) provide a consistent unit of measurement across different screen densities.
		/// One device-independent unit equals one pixel on a 96-DPI display.
		/// </para>
		/// </remarks>
		public double WidthRequest
		{
			get { return GetValue((BindableProperty<double>)WidthRequestProperty); }
			set { SetValue((BindableProperty<double>)WidthRequestProperty, value); }
		}

		/// <summary>
		/// Gets the current X position of this element in device-independent units. This is a read-only bindable property.
		/// </summary>
		/// <value>
		/// The X coordinate of the element's position in device-independent units (DIUs).
		/// </value>
		/// <remarks>
		/// <para>The position of an element is set during layout.</para>
		/// <para>
		/// Device-independent units (DIUs) provide a consistent unit of measurement across different screen densities.
		/// One device-independent unit equals one pixel on a 96-DPI display.
		/// </para>
		/// </remarks>
		public double X
		{
			get { return _mockX == -1 ? (_frameComponentStored ? GetValue((BindableProperty<double>)XProperty) : PublishedFrame.X) : _mockX; }
		}

		/// <summary>
		/// Gets the current Y position of this element in device-independent units. This is a read-only bindable property.
		/// </summary>
		/// <value>
		/// The Y coordinate of the element's position in device-independent units (DIUs).
		/// </value>
		/// <remarks>
		/// <para>The position of an element is set during layout.</para>
		/// <para>
		/// Device-independent units (DIUs) provide a consistent unit of measurement across different screen densities.
		/// One device-independent unit equals one pixel on a 96-DPI display.
		/// </para>
		/// </remarks>
		public double Y
		{
			get { return _mockY == -1 ? (_frameComponentStored ? GetValue((BindableProperty<double>)YProperty) : PublishedFrame.Y) : _mockY; }
		}

		/// <summary>
		/// Specifies the clipping region for an element. This is a bindable property.
		/// </summary>
		/// <remarks>When an element is rendered, only the portion of the element that falls inside the clipping <see cref="Geometry"/> is displayed, while any content that extends outside the clipping region is clipped (that is, not displayed).</remarks>
		[TypeConverter(typeof(PathGeometryConverter))]
		public Geometry Clip
		{
			get { return GetValue((BindableProperty<Geometry>)ClipProperty); }
			set { SetValue((BindableProperty<Geometry>)ClipProperty, value); }
		}

		/// <summary>
		/// Gets a value that indicates there are batched changes done for this element.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public bool Batched => _batched > 0;

		internal LayoutConstraint ComputedConstraint
		{
			get { return _computedConstraint; }
			set
			{
				if (_computedConstraint == value)
					return;

				LayoutConstraint oldConstraint = Constraint;
				_computedConstraint = value;
				LayoutConstraint newConstraint = Constraint;
				if (oldConstraint != newConstraint)
					OnConstraintChanged(oldConstraint, newConstraint);
			}
		}

		internal LayoutConstraint Constraint => ComputedConstraint | SelfConstraint;

		bool IConstrainedView.HasFixedConstraints => Constraint == LayoutConstraint.Fixed;

		/// <summary>
		/// Gets a value that indicates that layout for this element is disabled.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public bool DisableLayout { get; set; }

		/// <summary>
		/// Gets or sets a value that indicates that this element is currently going through the platform layout cycle.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public bool IsInPlatformLayout
		{
			get
			{
				if (_isInPlatformLayout)
					return true;

				Element parent = RealParent;
				if (parent != null)
				{
					var visualElement = parent as VisualElement;
					if (visualElement != null && visualElement.IsInPlatformLayout)
						return true;
				}

				return false;
			}
			set { _isInPlatformLayout = value; }
		}

		/// <summary>
		/// Gets or sets a value that indicates that this element is currently consistent with the platform equivalent element state.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public bool IsPlatformStateConsistent
		{
			get { return _isPlatformStateConsistent; }
			set
			{
				if (_isPlatformStateConsistent == value)
					return;
				_isPlatformStateConsistent = value;
				if (value && IsPlatformEnabled)
					InvalidateMeasureInternal(InvalidationTrigger.RendererReady);
			}
		}

		[EditorBrowsable(EditorBrowsableState.Never)]
		internal event EventHandler PlatformEnabledChanged;

		/// <summary>
		/// Gets or sets a value that indicates whether this elements's platform equivalent element is enabled.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public bool IsPlatformEnabled
		{
			get { return _isPlatformEnabled; }
			set
			{
				if (value == _isPlatformEnabled)
					return;

				_isPlatformEnabled = value;
				if (value && IsPlatformStateConsistent)
					InvalidateMeasureInternal(InvalidationTrigger.RendererReady);

				OnIsPlatformEnabledChanged();
				PlatformEnabledChanged?.Invoke(this, EventArgs.Empty);
			}
		}

		internal LayoutConstraint SelfConstraint
		{
			get { return _selfConstraint; }
			set
			{
				if (_selfConstraint == value)
					return;

				LayoutConstraint oldConstraint = Constraint;
				_selfConstraint = value;
				LayoutConstraint newConstraint = Constraint;
				if (oldConstraint != newConstraint)
				{
					OnConstraintChanged(oldConstraint, newConstraint);
				}
			}
		}

		/// <summary>
		/// Signals the start of a batch of changes to the elements properties. This can benefit performance if a bigger number of property values are changed.
		/// </summary>
		/// <remarks>
		/// <para>Application authors will generally not need to batch updates manually as the animation framework will do this for them.</para>
		/// <para>When the operation is done, <see cref="BatchCommit"/> should be called.</para>
		/// </remarks>
		public void BatchBegin() => _batched++;

		/// <summary>
		/// Signals the end of a batch of commands to the element and that those commands should now be committed.
		/// </summary>
		/// <remarks>This method only ensures that updates sent during the batch have been committed. It does not ensure that they were not committed before calling this.</remarks>
		public void BatchCommit()
		{
			_batched = Math.Max(0, _batched - 1);
			if (!Batched)
			{
				BatchCommitted?.Invoke(this, new EventArg<VisualElement>(this));
			}
		}

		ResourceDictionary _resources;
		bool IResourcesProvider.IsResourcesCreated => _resources != null;

		/// <summary>
		/// Gets or sets the local resource dictionary.
		/// </summary>
		/// <remarks>
		/// <para>In XAML, resource dictionaries are filled with key/value pairs that are specified in XAML and consequently created at runtime. The keys in the resource dictionary are specified with the <c>x:Key</c> attribute of the XAML tag for the type to create. An object of that type is created, and is initialized with the property and field values that are specified either by additional attributes or by nested tags, both of which, when present, are simply string representations of the property or field names. The object is then inserted into the <see cref="ResourceDictionary" /> for the enclosing type at runtime.</para>
		/// <para>Resource dictionaries and their associated XML provide the application developer with a convenient method to reuse code inside the XAML compile-time and runtime engines.</para>
		/// <para>For more information, see: <see href="https://learn.microsoft.com/dotnet/maui/fundamentals/resource-dictionaries">Resource Dictionaries (Microsoft Learn)</see>.</para>
		/// </remarks>
		public ResourceDictionary Resources
		{
			get
			{
				if (_resources != null)
					return _resources;
				_resources = new ResourceDictionary();
				((IResourceDictionary)_resources).ValuesChanged += OnResourcesChanged;
				_resources.ValuesRemoved += OnResourcesChanged;
				return _resources;
			}
			set
			{
				if (_resources == value)
					return;
				OnPropertyChanging();
				var oldResources = _resources;
				if (_resources != null)
				{
					((IResourceDictionary)_resources).ValuesChanged -= OnResourcesChanged;
					_resources.ValuesRemoved -= OnResourcesChanged;
				}
				_resources = value;
				if (_resources != null)
				{
					((IResourceDictionary)_resources).ValuesChanged += OnResourcesChanged;
					_resources.ValuesRemoved += OnResourcesChanged;
				}
				OnResourcesReplaced(oldResources, value);
				OnPropertyChanged();
			}
		}

		/// <summary>
		/// Signals that the platform equivalent element for this element's size has changed and a new layout cycle might be needed.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void PlatformSizeChanged() => InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);

		/// <summary>
		/// Occurs when the order of this element's children changes.
		/// </summary>
		public event EventHandler ChildrenReordered;

		/// <summary>
		/// Attempts to set focus to this element.
		/// </summary>
		/// <returns>
		/// <see langword="true"/> if the keyboard focus was set to this element; <see langword = "false" /> if the call to this method did not force a focus change.
		/// </returns>
		/// <remarks>Element must be able to receive focus for this to work. Calling <see cref="Focus"/> on offscreen or unrealized elements has undefined behavior.</remarks>
		public bool Focus() =>
			this.RequestFocus();

		/// <summary>
		/// Occurs when this element is focused.
		/// </summary>
		public event EventHandler<FocusEventArgs> Focused;

		[Obsolete]
		SizeRequest GetSizeRequest(double widthConstraint, double heightConstraint)
		{
			var constraintSize = new Size(widthConstraint, heightConstraint);
			if (_measureCache is not null && _measureCache.TryGetValue(constraintSize, out SizeRequest cachedResult))
				return cachedResult;

			double widthRequest = WidthRequest;
			double heightRequest = HeightRequest;
			if (widthRequest >= 0)
				widthConstraint = Math.Min(widthConstraint, widthRequest);
			if (heightRequest >= 0)
				heightConstraint = Math.Min(heightConstraint, heightRequest);

			SizeRequest result = OnMeasure(widthConstraint, heightConstraint);
			bool hasMinimum = result.Minimum != result.Request;
			Size request = result.Request;
			Size minimum = result.Minimum;

			if (heightRequest != -1 && !double.IsNaN(heightRequest))
			{
				request.Height = heightRequest;
				if (!hasMinimum)
					minimum.Height = heightRequest;
			}

			if (widthRequest != -1 && !double.IsNaN(widthRequest))
			{
				request.Width = widthRequest;
				if (!hasMinimum)
					minimum.Width = widthRequest;
			}

			double minimumHeightRequest = MinimumHeightRequest;
			double minimumWidthRequest = MinimumWidthRequest;

			if (minimumHeightRequest != -1)
				minimum.Height = minimumHeightRequest;
			if (minimumWidthRequest != -1)
				minimum.Width = minimumWidthRequest;

			minimum.Height = Math.Min(request.Height, minimum.Height);
			minimum.Width = Math.Min(request.Width, minimum.Width);

			var r = new SizeRequest(request, minimum);

			if (r.Request.Width > 0 && r.Request.Height > 0)
				(_measureCache ??= new Dictionary<Size, SizeRequest>())[constraintSize] = r;

			return r;
		}

		/// <summary>
		/// Returns the minimum size that an element needs in order to be displayed on the device. Margins are excluded from the measurement, but returned with the size.
		/// It is not recommended to call this method outside of the `MeasureOverride` pass on the parent element.
		/// </summary>
		/// <param name="widthConstraint">The suggested maximum width constraint for the element to render.</param>
		/// <param name="heightConstraint">The suggested maximum height constraint for the element to render.</param>
		/// <returns>The minimum size that an element needs in order to be displayed on the device. </returns>
		/// <remarks>If the minimum size that the element needs in order to be displayed on the device is larger than can be accommodated by <paramref name="widthConstraint" /> and <paramref name="heightConstraint" />, the return value may represent a rectangle that is larger in either one or both of those parameters.</remarks>
		public Size Measure(double widthConstraint, double heightConstraint)
		{
			var result = (this as IView).Measure(widthConstraint, heightConstraint);
			return result;
		}

		/// <summary>
		/// Returns the minimum size that an element needs in order to be displayed on the device.
		/// </summary>
		/// <param name="widthConstraint">The suggested maximum width constraint for the element to render.</param>
		/// <param name="heightConstraint">The suggested maximum height constraint for the element to render.</param>
		/// <param name="flags">A value that controls whether margins are included in the returned size.</param>
		/// <returns>The minimum size that an element needs in order to be displayed on the device.</returns>
		/// <remarks>If the minimum size that the element needs in order to be displayed on the device is larger than can be accommodated by <paramref name="widthConstraint" /> and <paramref name="heightConstraint" />, the return value may represent a rectangle that is larger in either one or both of those parameters.</remarks>
		[Obsolete("Use Measure with no flags.")]
		public virtual SizeRequest Measure(double widthConstraint, double heightConstraint, MeasureFlags flags = MeasureFlags.None)
		{
			bool includeMargins = (flags & MeasureFlags.IncludeMargins) != 0;
			Thickness margin = default(Thickness);
			if (includeMargins)
			{
				if (this is View view)
					margin = view.Margin;
				widthConstraint = Math.Max(0, widthConstraint - margin.HorizontalThickness);
				heightConstraint = Math.Max(0, heightConstraint - margin.VerticalThickness);
			}

			SizeRequest result = GetSizeRequest(widthConstraint, heightConstraint);

			if (includeMargins && !margin.IsEmpty)
			{
				result.Minimum = new Size(result.Minimum.Width + margin.HorizontalThickness, result.Minimum.Height + margin.VerticalThickness);
				result.Request = new Size(result.Request.Width + margin.HorizontalThickness, result.Request.Height + margin.VerticalThickness);
			}

			DesiredSize = result.Request;
			return result;
		}

		/// <summary>
		/// Occurs when the current measure of an element has been invalidated.
		/// </summary>
		public event EventHandler MeasureInvalidated;

		internal bool HasMeasureInvalidatedSubscribers(EventHandler except = null) =>
			MeasureInvalidated is not null && MeasureInvalidated != except;

		/// <summary>
		/// Occurs when the size of an element changed.
		/// </summary>
		public event EventHandler SizeChanged;

		/// <summary>
		/// Unsets keyboard focus on this element.
		/// </summary>
		/// <remarks>Element must already have focus for this to have any effect.</remarks>
		public void Unfocus()
		{
			if (!IsFocused)
				return;

			Handler?.Invoke(nameof(IView.Unfocus));
			FocusChangeRequested?.Invoke(this, new FocusRequestArgs());
		}

		/// <summary>
		/// Occurs when this element is unfocused.
		/// </summary>
		/// <remarks>This event is not triggered when the element does not currently have focus.</remarks>
		public event EventHandler<FocusEventArgs> Unfocused;

		/// <summary>
		/// Marks the current measure of an element as invalidated.
		/// </summary>
		protected virtual void InvalidateMeasure() => InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);

		/// <summary>
		/// Invoked when the binding context of this element has changed.
		/// </summary>
		protected override void OnBindingContextChanged()
		{
			PropagateBindingContextToStateTriggers();
			PropagateBindingContextToBrush();
			PropagateBindingContextToShadow();

			base.OnBindingContextChanged();
		}

		/// <summary>
		/// Invoked when a child object is added to this element.
		/// </summary>
		/// <param name="child">The child object that is added to this element.</param>
		protected override void OnChildAdded(Element child)
		{
			base.OnChildAdded(child);

			if (child is View view)
			{
				view.ComputedConstraint = ComputeConstraintForView(view);
			}
		}

		/// <summary>
		/// Invoked when a child object is removed from this element.
		/// </summary>
		/// <param name="child">The child element that is removed from this element.</param>
		/// <param name="oldLogicalIndex">The logical index <paramref name="child"/> previously had within this element.</param>
		protected override void OnChildRemoved(Element child, int oldLogicalIndex)
		{
			base.OnChildRemoved(child, oldLogicalIndex);

			if (child is View view)
			{
				view.ComputedConstraint = LayoutConstraint.None;
			}
		}

		private protected override void OnParentChangingCore(Element oldParent, Element newParent)
		{
			base.OnParentChangingCore(oldParent, newParent);

			if (oldParent is StructuredItemsView && IsSet(StructuredItemsView.IsItemTemplateRootProperty))
			{
				ClearValue(StructuredItemsView.IsItemTemplateRootProperty);
				ComputedConstraint = LayoutConstraint.None;
			}
		}

		/// <summary>
		/// Raises the <see cref="ChildrenReordered"/> event.
		/// </summary>
		protected void OnChildrenReordered()
			=> ChildrenReordered?.Invoke(this, EventArgs.Empty);

		/// <summary>
		/// Method that is called when a layout measurement happens.
		/// </summary>
		/// <param name="widthConstraint">The width constraint to request.</param>
		/// <param name="heightConstraint">The height constraint to request.</param>
		/// <returns>The requested size that the element requires in order to be displayed on the device.</returns>
		[Obsolete("Use MeasureOverride instead")]
		protected virtual SizeRequest OnMeasure(double widthConstraint, double heightConstraint)
		{
			if (!IsPlatformEnabled)
				return new SizeRequest(new Size(-1, -1));

			return Handler?.GetDesiredSize(widthConstraint, heightConstraint) ?? new();
		}

		/// <summary>
		/// Method that is called when the size of the element is set during a layout cycle. Implement this method to add class handling for this event.
		/// </summary>
		/// <param name="width">The new width of the element.</param>
		/// <param name="height">The new height of the element.</param>
		protected virtual void OnSizeAllocated(double width, double height)
		{
		}

		/// <summary>
		/// Method that is called during a layout cycle to signal the start of a sub-tree layout.
		/// </summary>
		/// <param name="width">The newly allocated width.</param>
		/// <param name="height">The newly allocated height.</param>
		/// <remarks>Calling <see cref="SizeAllocated(double, double)"/> will start a new layout cycle on the children of the element. Excessive calls to this method may cause performance problems.</remarks>
		protected void SizeAllocated(double width, double height) => OnSizeAllocated(width, height);

		/// <summary>
		/// Occurs when a batch of property changes have been committed by calling <see cref="BatchCommit"/>.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public event EventHandler<EventArg<VisualElement>> BatchCommitted;

		internal void ComputeConstrainsForChildren()
		{
			for (var i = 0; i < LogicalChildrenInternal.Count; i++)
			{
				if (LogicalChildrenInternal[i] is View child)
					child.ComputedConstraint = ComputeConstraintForView(child);
			}
		}

		protected virtual LayoutConstraint ComputeConstraintForView(View view) => LayoutConstraint.None;

		/// <summary>
		/// Occurs when a focus change is requested.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[Obsolete("This is now handled through VisualElement.MapFocus, this event handler will be removed in the future.")]
		[EditorBrowsable(EditorBrowsableState.Never)]
		public event EventHandler<FocusRequestArgs> FocusChangeRequested;
		internal void InvokeFocusChangeRequested(FocusRequestArgs args) =>
			FocusChangeRequested?.Invoke(this, args);
		internal bool HasFocusChangeRequestedEvent => FocusChangeRequested is not null;

		/// <summary>
		/// Invalidates the measure of an element.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		[Obsolete("Use InvalidateMeasure instead.")]
		public void InvalidateMeasureNonVirtual(InvalidationTrigger trigger)
		{
			InvalidateMeasureInternal(trigger);
		}

		internal virtual void InvalidateMeasureInternal(InvalidationTrigger trigger)
		{
			InvalidateMeasureCache();

			switch (trigger)
			{
				case InvalidationTrigger.MarginChanged:
					ParentView?.InvalidateMeasure();
					break;
				case InvalidationTrigger.HorizontalOptionsChanged:
				case InvalidationTrigger.VerticalOptionsChanged:
					if (this is View thisView && Parent is VisualElement visualParent)

					{
						thisView.ComputedConstraint = visualParent.ComputeConstraintForView(thisView);
					}

					// TODO ezhart Once we get InvalidateArrange sorted, HorizontalOptionsChanged and 
					// VerticalOptionsChanged will need to call ParentView.InvalidateArrange() instead
					ParentView?.InvalidateMeasure();
					break;
				default:
					(this as IView)?.InvalidateMeasure();
					break;
			}

			InvokeMeasureInvalidated(trigger);
#pragma warning disable CS0618 // Type or member is obsolete
			(Parent as VisualElement)?.OnChildMeasureInvalidated(this, trigger);
#pragma warning restore CS0618 // Type or member is obsolete
		}

		private protected void InvokeMeasureInvalidated(InvalidationTrigger trigger)
		{
			MeasureInvalidated?.Invoke(this, InvalidationEventArgs.GetCached(trigger));
		}

		/// <summary>
		/// A flag that determines whether the measure invalidated event should not be propagated up the visual tree.
		/// </summary>
		/// <remarks>
		/// Propagation will still occur within legacy layout subtrees.
		/// </remarks>
		internal static bool SkipMeasureInvalidatedPropagation { get; set /* for testing purpose */; } =
			AppContext.TryGetSwitch("Microsoft.Maui.RuntimeFeature.SkipMeasureInvalidatedPropagation", out var enabled) && enabled;

		internal virtual void OnChildMeasureInvalidated(VisualElement child, InvalidationTrigger trigger)
		{
			if (SkipMeasureInvalidatedPropagation)
			{
				return;
			}

			var propagatedTrigger = GetPropagatedTrigger(trigger);
			InvokeMeasureInvalidated(propagatedTrigger);
			(Parent as VisualElement)?.OnChildMeasureInvalidated(this, propagatedTrigger);
		}

		private protected static InvalidationTrigger GetPropagatedTrigger(InvalidationTrigger trigger)
		{
			var propagatedTrigger = trigger == InvalidationTrigger.RendererReady ? trigger : InvalidationTrigger.MeasureChanged;
			return propagatedTrigger;
		}

		private protected void InvalidateMeasureCache()
		{
			_measureCache?.Clear();
		}

		/// <inheritdoc/>
		void IVisualElementController.InvalidateMeasure(InvalidationTrigger trigger) => InvalidateMeasureInternal(trigger);

		internal void InvalidateStateTriggers(bool attach)
		{
			if (!this.HasVisualStateGroups())
				return;

			var groups = GetValue((BindableProperty<VisualStateGroupList>)VisualStateManager.VisualStateGroupsProperty);

			if (groups.GetType() != typeof(VisualStateGroupList))
			{
				// A subclass may reimplement IList<VisualStateGroup>, so go through the interface.
				foreach (var group in (IList<VisualStateGroup>)groups)
					foreach (var state in group.StateList)
						foreach (var stateTrigger in state.StateTriggerList)
							SendStateTrigger(stateTrigger, attach);
				return;
			}

			if (groups.Count == 0)
				return;

			foreach (var group in groups.Groups)
				foreach (var state in group.StateList)
					foreach (var stateTrigger in state.StateTriggerList)
						SendStateTrigger(stateTrigger, attach);

			static void SendStateTrigger(StateTriggerBase stateTrigger, bool attach)
			{
				if (attach)
					stateTrigger.SendAttached();
				else
					stateTrigger.SendDetached();
			}
		}

		internal void MockBounds(Rect bounds)
		{
			(_mockX, _mockY, _mockWidth, _mockHeight) = bounds;
		}

		bool IsMocked()
		{
			return _mockX != -1 || _mockY != -1 || _mockWidth != -1 || _mockHeight != -1;
		}

		internal virtual void OnConstraintChanged(LayoutConstraint oldConstraint, LayoutConstraint newConstraint) => ComputeConstrainsForChildren();

		internal virtual void OnIsPlatformEnabledChanged()
		{
		}

		internal virtual void OnIsVisibleChanged(bool oldValue, bool newValue)
		{
			var wasEffectivelyVisible = _isVisibleCumulative;
			(this as IPropertyPropagationController)?.PropagatePropertyChanged(IsVisibleProperty.PropertyName);

			// Local visibility still affects measurement when an ancestor is hidden.
			if (!wasEffectivelyVisible && !_isVisibleCumulative)
				InvalidateMeasureInternal(InvalidationTrigger.Undefined);
		}

		internal override void OnParentResourcesChanged(IEnumerable<KeyValuePair<string, object>> values)
		{
			if (values == null)
				return;

			if (!((IResourcesProvider)this).IsResourcesCreated)
			{
				base.OnParentResourcesChanged(values);
				return;
			}

			// Collect keys once without resolving lazy resources (issue #35500).
			var localKeys = new HashSet<string>(StringComparer.Ordinal);
			Resources.AddMergedResourceKeysTo(localKeys);
			if (localKeys.Count == 0)
			{
				base.OnParentResourcesChanged(values);
				return;
			}

			var seenKeys = new HashSet<string>(StringComparer.Ordinal);
			var changedResources = new List<KeyValuePair<string, object>>();
			foreach (KeyValuePair<string, object> value in values)
			{
				if (!seenKeys.Add(value.Key))
					continue;
				if (!localKeys.Contains(value.Key))
					changedResources.Add(value);
				else if (value.Key.StartsWith(Style.StyleClassPrefix, StringComparison.Ordinal)
					&& Resources.TryGetValue(value.Key, out var localValue)
					&& localValue is IList<Style> localStyles
					&& value.Value is IList<Style> parentStyles)
				{
					var mergedClassStyles = new List<Style>(localStyles);
					mergedClassStyles.AddRange(parentStyles);
					changedResources.Add(new KeyValuePair<string, object>(value.Key, mergedClassStyles));
				}
			}
			if (changedResources.Count != 0)
				OnResourcesChanged(changedResources);
		}

		internal override void OnParentResourceScopeChanged(ResourceScopeChangedEventArgs e)
		{
			// Our own resources take precedence over the new ancestors' for this subtree.
			if (!e.IsMergedStyleClassPhase && ((IResourcesProvider)this).IsResourcesCreated && Resources.Count != 0)
			{
				var resources = Resources;
				var merged = e.TakeMergedStyleClasses(resources, out var mergedKeys);
				e = e.ShadowedBy(resources, mergedKeys);
				// Deliver merged classes to the entire subtree before any ordinary resource updates.
				if (merged is not null)
					base.OnParentResourceScopeChanged(merged);
			}

			base.OnParentResourceScopeChanged(e);
		}

		internal override void OnParentResourcesChangedKeys(IEnumerable<string> keys, Func<string, object> resolver)
		{
			if (keys == null)
				return;

			if (!((IResourcesProvider)this).IsResourcesCreated || Resources.Count == 0)
			{
				base.OnParentResourcesChangedKeys(keys, resolver);
				return;
			}

			// Build a set of keys we already have in our resources (child takes precedence).
			// Iterate keys only to avoid resolving lazy resources (issue #35500).
			var innerKeys = new HashSet<string>(StringComparer.Ordinal);
			foreach (string key in Resources.Keys)
				innerKeys.Add(key);

			// Filter parent keys - only include keys we don't have, except style classes which get merged
			var filteredKeys = new List<string>();
			var mergedStyleClasses = new List<KeyValuePair<string, object>>();

			foreach (string key in keys)
			{
				if (innerKeys.Add(key))
				{
					// Key doesn't exist in our resources, include it
					filteredKeys.Add(key);
				}
				else if (key.StartsWith(Style.StyleClassPrefix, StringComparison.Ordinal))
				{
					// Style classes need to be merged - child's styles combined with parent's styles
					var parentStyles = resolver?.Invoke(key) as List<Style>;
					var childStyles = Resources[key] as List<Style>;
					if (parentStyles != null && childStyles != null)
					{
						var mergedClassStyles = new List<Style>(childStyles);
						mergedClassStyles.AddRange(parentStyles);
						mergedStyleClasses.Add(new KeyValuePair<string, object>(key, mergedClassStyles));
					}
					else if (parentStyles != null)
					{
						// Child has the key but it's not a style list - just include parent styles
						mergedStyleClasses.Add(new KeyValuePair<string, object>(key, parentStyles));
					}
				}
			}

			if (mergedStyleClasses.Count > 0)
				OnResourcesChanged(mergedStyleClasses);

			if (filteredKeys.Count != 0)
				OnResourcesChangedKeys(filteredKeys, resolver);
		}

		internal void UnmockBounds() => _mockX = _mockY = _mockWidth = _mockHeight = -1;

		void PropagateBindingContextToStateTriggers()
		{
			// Don't create the default (empty) list just to find out there are no triggers.
			if (GetContext(VisualStateManager.VisualStateGroupsProperty)?.Values.GetSpecificityAndValue().Value is not IList<VisualStateGroup> { Count: > 0 } groups)
				return;

			if (groups.GetType() != typeof(VisualStateGroupList))
			{
				// A subclass may reimplement IList<VisualStateGroup>, so go through the interface.
				foreach (var group in groups)
					foreach (var state in group.StateList)
						foreach (var stateTrigger in state.StateTriggerList)
							SetInheritedBindingContext(stateTrigger, BindingContext);
				return;
			}

			foreach (var group in ((VisualStateGroupList)groups).Groups)
				foreach (var state in group.StateList)
					foreach (var stateTrigger in state.StateTriggerList)
						SetInheritedBindingContext(stateTrigger, BindingContext);
		}

		void OnFocused() => Focused?.Invoke(this, new FocusEventArgs(this, true));

		internal void ChangeVisualStateInternal() => ChangeVisualState();

		bool _isPointerOver;
		bool _isItemSelected;

		/// <summary>
		/// Gets or sets whether this element is in the Selected visual state.
		/// Platform handlers (CollectionView, Shell flyout, IndicatorView) use this property
		/// to select/deselect items. The setter includes an equality guard to avoid redundant
		/// state recomputation and routes through <see cref="ChangeVisualState"/> so that
		/// IsEnabled and other state priorities (Disabled, PointerOver, Normal) are respected.
		/// </summary>
		internal bool IsItemSelected
		{
			get => _isItemSelected;
			set
			{
				if (_isItemSelected == value)
				{
					return;
				}

				_isItemSelected = value;
				ChangeVisualState();
			}
		}

		internal bool IsPointerOver
		{
			get { return _isPointerOver; }
		}

		private protected void SetPointerOver(bool value, bool callChangeVisualState = true)
		{
			if (_isPointerOver == value)
				return;

			_isPointerOver = value;
			if (callChangeVisualState)
				ChangeVisualState();
			OnCssStateChanged();
		}

		private protected override bool IsInCssState(StyleSheets.CssPseudoClass pseudoClass) => pseudoClass switch
		{
			StyleSheets.CssPseudoClass.Hover => IsPointerOver,
			StyleSheets.CssPseudoClass.Focus => IsFocused,
			StyleSheets.CssPseudoClass.Disabled => !IsEnabled,
			StyleSheets.CssPseudoClass.Enabled => IsEnabled,
			_ => false,
		};

		void OnCssStateChanged(BindableProperty property = null)
		{
			if (HasEnhancedStyleSheets && RuntimeFeature.IsEnhancedCssEnabled && RuntimeFeature.IsCssEnabled)
			{
				// Start the cascade after delayed setters drain, so feedback stays within one replay budget.
				if (property != null)
					NotifyWhenPropertySetSettles(property);
				else
					StyleSheets.CssCascade.OnStateChanged(this);
			}
		}

		private protected override void OnPropertySetSettled(BindableProperty property)
		{
			if ((property == IsEnabledProperty || property == IsFocusedProperty)
				&& RuntimeFeature.IsCssEnabled && RuntimeFeature.IsEnhancedCssEnabled
				&& (property != IsEnabledProperty || !DeferCssUntilAncestorIsEnabledSettles()))
				StyleSheets.CssCascade.OnStateChanged(this);
			base.OnPropertySetSettled(property);
		}

		bool DeferCssUntilAncestorIsEnabledSettles()
		{
			// Inherited changes can settle on the child before a parent has drained its delayed setters.
			// Let that ancestor restyle the subtree after its setter finishes.
			for (var current = Parent; current is VisualElement ancestor; current = ancestor.Parent)
			{
				if (ancestor.TryDeferUntilPropertySetSettles(IsEnabledProperty))
					return true;
			}

			return false;
		}

		/// <summary>
		/// Changes the current visual state based on this elements current property values.
		/// </summary>
		protected internal virtual void ChangeVisualState()
		{
			try
			{
				if (!IsEnabled)
				{
					VisualStateManager.GoToState(this, VisualStateManager.CommonStates.Disabled);
				}
				else
				{
					bool isSelected = this.IsElementInSelectedState();
					string targetState = isSelected ? VisualStateManager.CommonStates.Selected
													: (IsPointerOver ? VisualStateManager.CommonStates.PointerOver : VisualStateManager.CommonStates.Normal);

					VisualStateManager.GoToState(this, targetState);
				}

				if (IsEnabled)
				{
					// Focus needs to be handled independently; otherwise, if no actual Focus state is supplied
					// in the control's visual states, the state can end up stuck in PointerOver after the pointer
					// exits and the control still has focus.
					VisualStateManager.GoToState(this,
						IsFocused ? VisualStateManager.CommonStates.Focused : VisualStateManager.CommonStates.Unfocused);
				}
			}
			catch (InvalidOperationException)
			{
				// Swallow "PlatformView cannot be null here" thrown when a visual state cascade fans out
				// during handler disconnect (e.g. on Windows: navigating away from a focused control runs
				// UpdateIsFocused(false) inside DisconnectHandler -> ChangeVisualState -> VSM Setter ->
				// mapper -> strongly-typed PlatformView accessor). The handler/PlatformView has already
				// been released, so there is nothing for the mapper to update. See dotnet/maui#27101.
			}
		}

		static void OnVisualChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var self = bindable as IVisualController;
			var newVisual = (IVisual)newValue;

			if (newVisual.IsMatchParent())
				self.EffectiveVisual = Microsoft.Maui.Controls.VisualMarker.Default;
			else
				self.EffectiveVisual = (IVisual)newValue;

			(self as IPropertyPropagationController)?.PropagatePropertyChanged(VisualElement.VisualProperty.PropertyName);
		}

		static void FlowDirectionChanging(BindableObject bindable, FlowDirection oldValue, FlowDirection newValue)
		{
			var self = bindable as IFlowDirectionController;

			if (self.EffectiveFlowDirection.IsExplicit() && oldValue == newValue)
				return;

			var newFlowDirection = newValue.ToEffectiveFlowDirection(isExplicit: true);

			if (self is VisualElement ve)
				ve.SetEffectiveFlowDirection(newFlowDirection, false);
			else
				self.EffectiveFlowDirection = newFlowDirection;
		}

		static void FlowDirectionChanged(BindableObject bindable, FlowDirection oldValue, FlowDirection newValue)
		{
			(bindable as IPropertyPropagationController)?.PropagatePropertyChanged(VisualElement.FlowDirectionProperty.PropertyName);
		}

		static bool CoerceIsEnabledProperty(BindableObject bindable, bool value)
		{
			if (bindable is VisualElement visualElement)
			{
				visualElement._isEnabledExplicit = value;
				return visualElement.IsEnabledCore;
			}

			return false;
		}

		static void OnIsEnabledPropertyChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			var element = (VisualElement)bindable;

			if (element == null)
				return;

			element.ChangeVisualState();
			element.OnCssStateChanged(IsEnabledProperty);

			(bindable as IPropertyPropagationController)?.PropagatePropertyChanged(VisualElement.IsEnabledProperty.PropertyName);
		}

		static bool CoerceInputTransparentProperty(BindableObject bindable, bool value)
		{
			if (bindable is VisualElement visualElement)
			{
				visualElement._inputTransparentExplicit = value;
				return visualElement.InputTransparentCore;
			}

			return false;
		}

		static void OnInputTransparentPropertyChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			(bindable as IPropertyPropagationController)?.PropagatePropertyChanged(VisualElement.InputTransparentProperty.PropertyName);
		}

		static void OnIsFocusedPropertyChanged(BindableObject bindable, bool oldvalue, bool newvalue)
		{
			var element = (VisualElement)bindable;

			if (element == null)
			{
				return;
			}

			var isFocused = newvalue;
			if (isFocused)
			{
				element.OnFocused();
			}
			else
			{
				element.OnUnfocus();
			}

			element.ChangeVisualState();
			element.OnCssStateChanged(IsFocusedProperty);
		}

		static void OnRequestChanged(BindableObject bindable, object oldvalue, object newvalue)
		{
			var constraint = LayoutConstraint.None;
			var element = (VisualElement)bindable;
			if (element.WidthRequest >= 0)
			{
				constraint |= LayoutConstraint.HorizontallyFixed;
			}
			if (element.HeightRequest >= 0)
			{
				constraint |= LayoutConstraint.VerticallyFixed;
			}

			element.SelfConstraint = constraint;

			if (element is IView fe)
			{
				fe.Handler?.UpdateValue(nameof(IView.Width));
				fe.Handler?.UpdateValue(nameof(IView.Height));
				fe.Handler?.UpdateValue(nameof(IView.MinimumHeight));
				fe.Handler?.UpdateValue(nameof(IView.MinimumWidth));
				fe.Handler?.UpdateValue(nameof(IView.MaximumHeight));
				fe.Handler?.UpdateValue(nameof(IView.MaximumWidth));
			}

			((VisualElement)bindable).InvalidateMeasureInternal(InvalidationTrigger.SizeRequestChanged);
		}

		void OnUnfocus() => Unfocused?.Invoke(this, new FocusEventArgs(this, false));

		bool IFlowDirectionController.ApplyEffectiveFlowDirectionToChildContainer => true;

		void IPropertyPropagationController.PropagatePropertyChanged(string propertyName)
		{
			if (propertyName == null || propertyName == IsEnabledProperty.PropertyName)
				this.RefreshPropertyValue(IsEnabledProperty, _isEnabledExplicit);

			if (propertyName == null || propertyName == InputTransparentProperty.PropertyName)
				this.RefreshPropertyValue(InputTransparentProperty, _inputTransparentExplicit);

			var effectiveVisibilityChanged = false;
			if (propertyName == null || propertyName == IsVisibleProperty.PropertyName)
				effectiveVisibilityChanged = UpdateEffectiveVisibility();

			if (propertyName == IsVisibleProperty.PropertyName && !effectiveVisibilityChanged)
				return;

			PropertyPropagationExtensions.PropagatePropertyChanged(propertyName, this, ((IVisualTreeElement)this).GetVisualChildren());

			if (effectiveVisibilityChanged)
				InvalidateMeasureInternal(InvalidationTrigger.Undefined);
		}

		bool UpdateEffectiveVisibility()
		{
			var isVisible = IsVisible && (Parent is not VisualElement parent || parent._isVisibleCumulative);
			if (_isVisibleCumulative == isVisible)
				return false;

			_isVisibleCumulative = isVisible;
			Handler?.UpdateValue(nameof(IView.Visibility));
			return true;
		}

		/// <summary>
		/// This method must always be called if some event occurs and the value of
		/// the <see cref="IsEnabledCore"/> property will change.
		/// </summary>
		protected void RefreshIsEnabledProperty() =>
			this.RefreshPropertyValue(IsEnabledProperty, _isEnabledExplicit);

		void UpdateBoundsComponents(Rect bounds)
		{
			if (_frame == bounds)
				return;

			if (_publishingFrame && IsRaisingFrameComponentNotification())
			{
				var pending = t_framePublication ??= new FramePublication();
				pending.PendingFrames ??= new Queue<(VisualElement Element, Rect Bounds)>();
				pending.PendingFrames.Enqueue((this, bounds));
				_frameVersion++;
				return;
			}

			// Readers of X, Y, Width and Height see the previous frame until each component is announced, as when they
			// were stored one after the other.
			var previous = PublishedFrame;
			var previousWidth = Width;
			var previousHeight = Height;
			_publishedFrame = previous;
			_frame = bounds;
			_frameAssigned = true;
			int version = ++_frameVersion;

			var publication = t_framePublication ??= new FramePublication();
			var outerOwner = publication.Owner;
			var outerPublished = publication.Published;
			var wasPublishing = _publishingFrame;
			publication.Owner = this;
			publication.Published = previous;
			_publishingFrame = true;

			BatchBegin();

			try
			{
				bool completed;
				try
				{
					completed = PublishFrameComponent(publication, version, FramePart.X, previous.X, bounds.X)
						&& PublishFrameComponent(publication, version, FramePart.Y, previous.Y, bounds.Y)
						&& PublishFrameComponent(publication, version, FramePart.Width, CoerceSize(previous.Width), CoerceSize(bounds.Width))
						&& PublishFrameComponent(publication, version, FramePart.Height, CoerceSize(previous.Height), CoerceSize(bounds.Height));
				}
				finally
				{
					// An outer update of this element continues from what this one announced.
					if (ReferenceEquals(outerOwner, this))
						outerPublished = _frame;
					publication.Owner = outerOwner;
					publication.Published = outerPublished;
					_publishingFrame = wasPublishing;
				}

				if (previousHeight != Height || previousWidth != Width)
				{
					if (completed)
					{
						SizeAllocated(Width, Height);
						SizeChanged?.Invoke(this, EventArgs.Empty);
					}
					else
					{
						publication.PendingSizes ??= new Queue<(VisualElement Element, double Width, double Height)>();
						publication.PendingSizes.Enqueue((this, previousWidth, previousHeight));
					}
				}
			}
			finally
			{
				try
				{
					if (outerOwner is null)
						DrainPendingFrameUpdates(publication);
				}
				finally
				{
					BatchCommit();
				}
			}
		}

		bool IsRaisingFrameComponentNotification()
			=> IsRaisingPropertySetNotification(nameof(X))
				|| IsRaisingPropertySetNotification(nameof(Y))
				|| IsRaisingPropertySetNotification(nameof(Width))
				|| IsRaisingPropertySetNotification(nameof(Height));

		static void DrainPendingFrameUpdates(FramePublication publication)
		{
			if (publication.IsDrainingPendingFrames)
				return;

			publication.IsDrainingPendingFrames = true;
			try
			{
				while (publication.PendingFrames is { Count: > 0 } || publication.PendingSizes is { Count: > 0 })
				{
					if (publication.PendingFrames is { Count: > 0 })
					{
						var update = publication.PendingFrames.Dequeue();
						update.Element.UpdateBoundsComponents(update.Bounds);
					}
					else if (publication.PendingSizes is { Count: > 0 })
					{
						var size = publication.PendingSizes.Dequeue();
						if (size.Width != size.Element.Width || size.Height != size.Element.Height)
						{
							size.Element.SizeAllocated(size.Element.Width, size.Element.Height);
							size.Element.SizeChanged?.Invoke(size.Element, EventArgs.Empty);
						}
					}
				}
			}
			finally
			{
				// A throwing notification must not leave work to replay during an unrelated layout.
				publication.PendingFrames?.Clear();
				publication.PendingSizes?.Clear();
				publication.IsDrainingPendingFrames = false;
			}
		}

		enum FramePart
		{
			X,
			Y,
			Width,
			Height,
		}

		// The element whose frame is being announced on this thread, and the components announced so far. Nested
		// updates of other elements save and restore them.
		sealed class FramePublication
		{
			public VisualElement Owner;
			public Rect Published;
			public Queue<(VisualElement Element, Rect Bounds)> PendingFrames;
			public Queue<(VisualElement Element, double Width, double Height)> PendingSizes;
			public bool IsDrainingPendingFrames;
		}

		[ThreadStatic]
		static FramePublication t_framePublication;

		bool _publishingFrame;

		// Set by the first frame: X, Y, Width and Height then count as set, as when the frame stored them.
		bool _frameAssigned;

		// Set once something created a context for X, Y, Width or Height (a binding to one, for example): their getters
		// then go through the property store.
		bool _frameComponentStored;

		// Tells an update whether a notification handler started another one.
		int _frameVersion;

		Rect _publishedFrame;

		// What X, Y, Width and Height are when they aren't stored. While an element laid out from one of this element's
		// notifications announces its own frame, readers on this element see only the components already announced.
		Rect PublishedFrame => _publishingFrame ? GetPublishingFrame() : _frame;

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		Rect GetPublishingFrame() => _publishedFrame;

		private protected override void OnInstanceDefaultContextCreated(BindableProperty property, BindablePropertyContext context)
		{
			base.OnInstanceDefaultContextCreated(property, context);
			if (ReferenceEquals(property, WindowProperty))
				_window.OnContextCreated((BindablePropertyContext<Window>)context);
			if (ReferenceEquals(property, XProperty) || ReferenceEquals(property, YProperty) || ReferenceEquals(property, WidthProperty) || ReferenceEquals(property, HeightProperty))
				_frameComponentStored = true;
		}

		// Announces one component: as the stored property it was, if something created a context for it, otherwise by
		// raising the notifications of a set around making the new value readable. Returns false when a notification
		// handler laid the element out again, which leaves the rest to that nested update.
		bool PublishFrameComponent(FramePublication publication, int version, FramePart component, double original, double value)
		{
			var (property, key) = component switch
			{
				FramePart.X => (XProperty, XPropertyKey),
				FramePart.Y => (YProperty, YPropertyKey),
				FramePart.Width => (WidthProperty, WidthPropertyKey),
				_ => (HeightProperty, HeightPropertyKey),
			};

			if (_frameComponentStored && GetContext(property) is not null)
			{
				SetPublished(publication, component, value);
				SetValueTyped(key, value);
				return _frameVersion == version;
			}

			// The same comparison as a typed set's.
			if (original.Equals(value))
			{
				SetPublished(publication, component, value);
				return true;
			}

			var typed = (BindableProperty<double>)property;
			OnUnstoredPropertyChanging(typed, original, value);
			if (_frameVersion != version)
				return false;

			SetPublished(publication, component, value);
			if (_frameComponentStored && GetContext(property) is { } storedContext)
			{
				var typedContext = (BindablePropertyContext<double>)storedContext;
				typedContext.SetValue(SetterSpecificity.ManualValueSetter, value);
				typedContext.Attributes &= ~BindableContextAttributes.IsDefaultValueCreated;
				OnUnstoredPropertyChanged(typed, original, value);
				return _frameVersion == version;
			}

			OnUnstoredPropertyChanged(typed, original, value);
			return _frameVersion == version;
		}

		void SetPublished(FramePublication publication, FramePart component, double value)
		{
			switch (component)
			{
				case FramePart.X:
					publication.Published.X = value;
					break;
				case FramePart.Y:
					publication.Published.Y = value;
					break;
				case FramePart.Width:
					publication.Published.Width = value;
					break;
				default:
					publication.Published.Height = value;
					break;
			}

			_publishedFrame = publication.Published;
		}

#nullable enable
		Semantics? _semantics;
		bool _isLoadedFired;
		internal bool IsLoadedFired => _isLoadedFired;
		EventHandler? _loaded;
		EventHandler? _unloaded;
		bool _watchingPlatformLoaded;
		// Set once OnWindowHandlerChanged has ever been subscribed, so detaching (which allocates a
		// delegate) is skipped for elements that never subscribed.
		bool _subscribedToWindowHandlerChanged;
		Rect _frame = new Rect(0, 0, -1, -1);
		event EventHandler? _windowChanged;
		event EventHandler? _platformContainerViewChanged;

		/// <summary>
		/// Gets or sets the frame this element resides in on screen.
		/// </summary>
		/// <remarks>Setting this property outside of <see cref="ArrangeOverride"/> won't do anything. If you want to influence this property you'll need to override <see cref="ArrangeOverride"/></remarks>
		public Rect Frame
		{
			get => _frame;
			set
			{
				if (_frame == value)
					return;

				UpdateBoundsComponents(value);
			}
		}

		/// <summary>
		/// Gets or sets the <see cref="IViewHandler"/> associated to this element.
		/// </summary>
		new public IViewHandler? Handler
		{
			get => (IViewHandler?)base.Handler;
			set => base.Handler = value;
		}

		private protected override void OnHandlerChangedCore()
		{
			base.OnHandlerChangedCore();

			IsPlatformEnabled = Handler != null;
			UpdatePlatformUnloadedLoadedWiring(Window);
		}

		/// <inheritdoc/>
		Paint? IView.Background
		{
			get
			{
				if (!Brush.IsNullOrEmpty(Background))
					return Background;
				// Build the SolidPaint directly; wrapping the color in a SolidColorBrush first
				// would allocate a full Element only for the implicit Brush -> Paint conversion.
				var backgroundColor = BackgroundColor;
				if (backgroundColor.IsNotDefault())
					return new SolidPaint(backgroundColor);

				return null;
			}
		}

		/// <inheritdoc/>
		IShape IView.Clip => Clip;

		/// <inheritdoc/>
		IShadow IView.Shadow => Shadow;

		/// <summary>Bindable property for <see cref="Shadow"/>.</summary>
		[BindableProperty<Shadow>]
		public static readonly BindableProperty ShadowProperty =
 			BindableProperty<Shadow?>.CreateCompatible(nameof(Shadow), typeof(VisualElement), defaultValue: null,
				propertyChanging: (bindable, oldvalue, newvalue) =>
				{
					if (oldvalue != null)
						(bindable as VisualElement)?.StopNotifyingShadowChanges();
				},
				propertyChanged: (bindable, oldvalue, newvalue) =>
				{
					if (newvalue != null)
						(bindable as VisualElement)?.NotifyShadowChanges();
				});

		/// <summary>
		/// Gets or sets the shadow effect cast by the element. This is a bindable property.
		/// </summary>
		[TypeConverter(typeof(ShadowTypeConverter))]
		public Shadow Shadow
		{
			get { return GetValue((BindableProperty<Shadow>)ShadowProperty); }
			set { SetValue((BindableProperty<Shadow?>)ShadowProperty, value); }
		}

		/// <summary>Bindable property for <see cref="ZIndex"/>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty ZIndexProperty =
			BindableProperty<int>.CreateCompatible(nameof(ZIndex), typeof(VisualElement), default(int),
				propertyChanged: ZIndexPropertyChanged);

		static void ZIndexPropertyChanged(BindableObject bindable, int oldValue, int newValue)
		{
			if (bindable is VisualElement { Parent: Layout layout } child)
			{
				layout.OnChildZIndexChanged(child, oldValue, newValue);
			}

			if (bindable is IView view)
			{
				view.Handler?.Invoke(nameof(IView.ZIndex));
			}
		}

		/// <summary>
		/// Gets or sets the front-to-back z-index of an element within a layout. This is a bindable property.
		/// </summary>
		/// <remarks>An element with a higher <see cref="ZIndex"/> value will be shown on top of an element with a lower <see cref="ZIndex"/> value.</remarks>
		public int ZIndex
		{
			get { return GetValue((BindableProperty<int>)ZIndexProperty); }
			set { SetValue((BindableProperty<int>)ZIndexProperty, value); }
		}

		/// <summary>
		/// Gets the size that this element computed during the measure pass of the layout process.
		/// </summary>
		public Size DesiredSize { get; protected set; }

		/// <summary>
		/// Positions child objects and determines a size for an element.
		/// </summary>
		/// <param name="bounds">The final size that the parent computes for the child in layout, provided as a <see cref="Rect"/> value.</param>
		/// <remarks>
		/// Parent objects that implement custom layout for their child elements should call this method from their layout override implementations to form a recursive layout update.
		/// Prior to .NET 9, this method simply called <see cref="Layout"/>. If you need to revert to the old behavior, just call <see cref="Layout"/>.
		/// </remarks>
		public void Arrange(Rect bounds)
		{
			ArrangeOverride(bounds);
		}

		/// <inheritdoc/>
		Size IView.Arrange(Rect bounds)
		{
			using var _ = DiagnosticInstrumentation.StartLayoutArrange(this);
			return ArrangeOverride(bounds);
		}

		/// <summary>
		/// Allows subclasses to implement custom Arrange logic during a controls layout pass.
		/// </summary>
		/// <param name="bounds">The new bounds of the element.</param>
		/// <returns>The resulting size of this element's frame by the platform.</returns>
		/// <remarks>Subclasses will still want to call <see cref="ArrangeOverride"/> on the base class or call <see cref="IViewHandler.PlatformArrange"/> on the <see cref="Handler"/> .</remarks>
		protected virtual Size ArrangeOverride(Rect bounds)
		{
			Frame = this.ComputeFrame(bounds);
			Handler?.PlatformArrange(Frame);
			return Frame.Size;
		}

		/// <summary>
		/// Updates the bounds of the element during the layout cycle.
		/// </summary>
		/// <param name="bounds">The new bounds of the element.</param>
		/// <remarks>Calling this method will trigger a layout cycle for the sub-tree of this element.</remarks>
		[Obsolete("Use ArrangeOverride instead. This method will be removed in a future version.")]
		public void Layout(Rect bounds)
		{
			if (Handler is null)
			{
				Bounds = bounds;
				return;
			}

			// This forces any call to Layout to use the newer Arrange passes
			// This should make it so legacy code that calls Layout will still work, but will use the new Measure and Arrange passes.
			Arrange(bounds);
		}

		/// <inheritdoc/>
		void IView.InvalidateMeasure()
		{
			InvalidateMeasureOverride();
		}

		/// <summary>
		/// Provides a way to allow subclasses (e.g., Layout) to override <see cref="InvalidateMeasure"/>
		/// </summary>
		protected virtual void InvalidateMeasureOverride() => Handler?.Invoke(nameof(IView.InvalidateMeasure));

		/// <inheritdoc/>
		void IView.InvalidateArrange()
		{
		}

		/// <inheritdoc/>
		Size IView.Measure(double widthConstraint, double heightConstraint)
		{
			using var _ = DiagnosticInstrumentation.StartLayoutMeasure(this);
			DesiredSize = MeasureOverride(widthConstraint, heightConstraint);
			return DesiredSize;
		}

		/// <summary>
		/// Allows subclasses to implement custom Measure logic during a controls measure pass.
		/// </summary>
		/// <param name="widthConstraint">The width constraint to request.</param>
		/// <param name="heightConstraint">The height constraint to request.</param>
		/// <returns>The requested size that an element wants in order to be displayed on the device.</returns>
		protected virtual Size MeasureOverride(double widthConstraint, double heightConstraint)
		{
			return this.ComputeDesiredSize(widthConstraint, heightConstraint);
		}

		/// <inheritdoc/>
		bool IView.IsFocused
		{
			get => GetValue((BindableProperty<bool>)IsFocusedProperty);
			set => SetValue(IsFocusedPropertyKey, BooleanBoxes.Box(value), SetterSpecificity.FromHandler);
		}

		/// <inheritdoc/>
		FlowDirection IView.FlowDirection => FlowDirection;

		/// <inheritdoc/>
		Primitives.LayoutAlignment IView.HorizontalLayoutAlignment => default;

		/// <inheritdoc/>
		Primitives.LayoutAlignment IView.VerticalLayoutAlignment => default;

		/// <inheritdoc/>
		Visibility IView.Visibility => _isVisibleCumulative.ToVisibility();

		bool IViewLocalVisibility.IsLocallyVisible => IsVisible;

		/// <inheritdoc/>
		Semantics? IView.Semantics => UpdateSemantics();

		private protected virtual Semantics? UpdateSemantics() =>
			_semantics = SemanticProperties.UpdateSemantics(this, _semantics);

		static double EnsurePositive(double value)
		{
			if (value < 0)
			{
				return 0;
			}

			return value;
		}

		private protected override void UpdateHandlerValue(string property, bool valueChanged)
		{
			// The HeightProperty and WidthProperty are not designed to propagate back to the handler.
			// Instead, we use WidthRequestProperty and HeightRequestProperty to propagate changes to the handler.
			// HeightProperty and WidthProperty are readonly and only update when the VisualElement.Frame property is set
			// during an arrange pass, which indicates the actual width and height of the platform element.
			// Changes to WidthRequestProperty and HeightRequestProperty will propagate to the handler via the `OnRequestChanged` method.
			if (valueChanged && this.Batched && (property == HeightProperty.PropertyName || property == WidthProperty.PropertyName))
				return;

			// While the animation engine applies one frame to this element, transform updates are coalesced
			// (see VisualElement.Animations.cs). Only the engine sets this; every other write is unchanged.
			if (valueChanged && _animationFrameDepth > 0 && DeferTransformUpdate(property))
				return;

			base.UpdateHandlerValue(property, valueChanged);
		}

		/// <inheritdoc/>
		double IView.Width
		{
			get
			{
				if (!IsSet(WidthRequestProperty))
				{
					return Primitives.Dimension.Unset;
				}

				// Access once up front to avoid multiple GetValue calls
				var value = WidthRequest;

				if (value == -1)
				{
					return Primitives.Dimension.Unset;
				}

				value = EnsurePositive(value);
				return value;
			}
		}

		/// <inheritdoc/>
		double IView.Height
		{
			get
			{
				if (!IsSet(HeightRequestProperty))
				{
					return Primitives.Dimension.Unset;
				}

				// Access once up front to avoid multiple GetValue calls
				var value = HeightRequest;

				if (value == -1)
				{
					return Primitives.Dimension.Unset;
				}

				value = EnsurePositive(value);
				return value;
			}
		}

		/// <inheritdoc/>
		double IView.MinimumWidth
		{
			get
			{
				if (!IsSet(MinimumWidthRequestProperty))
				{
					return Primitives.Dimension.Unset;
				}

				// Access once up front to avoid multiple GetValue calls
				var value = MinimumWidthRequest;
				value = EnsurePositive(value);
				return value;
			}
		}

		/// <inheritdoc/>
		double IView.MinimumHeight
		{
			get
			{
				if (!IsSet(MinimumHeightRequestProperty))
				{
					return Primitives.Dimension.Unset;
				}

				// Access once up front to avoid multiple GetValue calls
				var value = MinimumHeightRequest;
				value = EnsurePositive(value);
				return value;
			}
		}

		/// <inheritdoc/>
		double IView.MaximumWidth
		{
			get
			{
				// Access once up front to avoid multiple GetValue calls
				var value = MaximumWidthRequest;
				value = EnsurePositive(value);
				return value;
			}
		}

		/// <inheritdoc/>
		double IView.MaximumHeight
		{
			get
			{
				// Access once up front to avoid multiple GetValue calls
				var value = MaximumHeightRequest;
				value = EnsurePositive(value);
				return value;
			}
		}

		/// <inheritdoc/>
		Thickness IView.Margin => Thickness.Zero;

		/// <inheritdoc/>
		IElementHandler? IElement.Handler
		{
			get => base.Handler;
			set
			{
				if (value != null && value is not IViewHandler)
					throw new InvalidOperationException("Handler must be of type IViewHandler");

				base.Handler = value;
			}
		}

		void NotifyShadowChanges()
		{
			var shadow = Shadow;

			if (shadow is not null)
			{
				shadow.Parent = this;
				_shadowChanged ??= (sender, e) => OnPropertyChanged(nameof(Shadow));
				_shadowProxy ??= new();
				TrackWeakEventProxy(_shadowProxy);
				_shadowProxy.Subscribe(shadow, _shadowChanged);
			}
		}

		void StopNotifyingShadowChanges()
		{
			var shadow = Shadow;

			if (shadow is not null)
			{
				SetInheritedBindingContext(shadow, null);
				_shadowProxy?.Unsubscribe();

				if (shadow.Parent == this)
				{
					shadow.Parent = null;
				}
			}
		}

		void OnShadowChanged(object? sender, PropertyChangedEventArgs e)
		{
			OnPropertyChanged(nameof(Shadow));
		}

		void PropagateBindingContextToBrush()
		{
			if (Background != null)
				SetInheritedBindingContext(Background, BindingContext);
		}

		void PropagateBindingContextToShadow()
		{
			if (Shadow != null)
				SetInheritedBindingContext(Shadow, BindingContext);
		}

		/// <summary>
		/// Indicates if an element is connected to the main object tree.
		/// </summary>
		public bool IsLoaded
		{
			get
			{
#if PLATFORM
				bool isLoaded = (Handler as IPlatformViewHandler)?.PlatformView?.IsLoaded() == true;
#else
				bool isLoaded = Window != null;
#endif

				return isLoaded;
			}
		}

		/// <summary>
		/// Occurs when an element has been constructed and added to the platform visual tree.
		/// </summary>
		/// <remarks>This event may occur before the element has been measured so should not be relied on for size information.</remarks>
		public event EventHandler? Loaded
		{
			add
			{
				bool loadedAlreadyFired = _isLoadedFired;

				_loaded += value;
				UpdatePlatformUnloadedLoadedWiring(Window);

				// The first time UpdatePlatformUnloadedLoadedWiring is called it will handle
				// invoking _loaded
				// This is only to make sure that new subscribers get invoked when the element is already loaded
				// and a previous subscriber has already invoked the UpdatePlatformUnloadedLoadedWiring path
				if (loadedAlreadyFired && _isLoadedFired)
				{
					value?.Invoke(this, EventArgs.Empty);
				}

			}
			remove
			{
				_loaded -= value;
				UpdatePlatformUnloadedLoadedWiring(Window);
			}
		}

		/// <summary>
		/// Occurs when an element is no longer connected to the platform visual tree.
		/// </summary>
		public event EventHandler? Unloaded
		{
			add
			{
				_unloaded += value;
				UpdatePlatformUnloadedLoadedWiring(Window);
			}
			remove
			{
				_unloaded -= value;
				UpdatePlatformUnloadedLoadedWiring(Window);
			}
		}

		/// <inheritdoc/>
		event EventHandler? IControlsVisualElement.WindowChanged
		{
			add => _windowChanged += value;
			remove => _windowChanged -= value;
		}

		/// <inheritdoc/>
		event EventHandler? IControlsVisualElement.PlatformContainerViewChanged
		{
			add => _platformContainerViewChanged += value;
			remove => _platformContainerViewChanged -= value;
		}

		void SendLoaded() => SendLoaded(true);
		void SendLoaded(bool updateWiring)
		{
			if (_isLoadedFired)
				return;

			_isLoadedFired = true;
			_loaded?.Invoke(this, EventArgs.Empty);

			// If the user is also watching unloaded we need to verify
			// unloaded is still correctly being watched for.

			if (updateWiring)
			{
				UpdatePlatformUnloadedLoadedWiring(Window);
			}
		}

		void SendUnloaded() => SendUnloaded(true);
		void SendUnloaded(bool updateWiring)
		{
			if (!_isLoadedFired)
				return;

			_isLoadedFired = false;
			_unloaded?.Invoke(this, EventArgs.Empty);

			// If the user is also watching loaded we need to verify
			// loaded is still correctly being watched for.
			if (updateWiring)
				UpdatePlatformUnloadedLoadedWiring(Window);
		}

		static void OnWindowChanged(BindableObject bindable, object? oldValue, object? newValue)
		{
			if (bindable is not VisualElement visualElement)
				return;

			var newWindow = (Window?)newValue;
			var oldWindow = (Window?)oldValue;

			visualElement.UpdatePlatformUnloadedLoadedWiring(newWindow, oldWindow);
			visualElement.InvalidateStateTriggers(newValue != null);
			visualElement._windowChanged?.Invoke(visualElement, EventArgs.Empty);
		}

		void OnWindowHandlerChanged(object? sender, EventArgs e)
		{
			UpdatePlatformUnloadedLoadedWiring(Window);
		}

		// We only want to wire up to platform loaded events
		// if the user is watching for them. Otherwise
		// this will get wired up for every single VE that's on 
		// the screen
		void UpdatePlatformUnloadedLoadedWiring(Window? newWindow, Window? oldWindow = null)
		{
			// If I'm not attached to a window and I haven't started watching any platform events
			// then it's not useful to wire anything up. We will just wait until
			// This VE gets connected to the xplat Window before wiring up any events.
			// Exception: if a handler with a MauiContext is present (e.g., added to a native view via
			// ToPlatform), we still wire up so the Loaded/Unloaded events can fire correctly.
			if (!_watchingPlatformLoaded && newWindow is null && Handler?.MauiContext is null)
				return;

			if (_unloaded is null && _loaded is null)
			{
				if (newWindow is not null && _subscribedToWindowHandlerChanged)
					newWindow.HandlerChanged -= OnWindowHandlerChanged;

#if PLATFORM
				_loadedUnloadedToken?.Dispose();
				_loadedUnloadedToken = null;
#endif

				_watchingPlatformLoaded = false;
				return;
			}
			else if (oldWindow is not null)
			{
				if (_subscribedToWindowHandlerChanged)
					oldWindow.HandlerChanged -= OnWindowHandlerChanged;
				_watchingPlatformLoaded = false;

				if (newWindow is null)
				{
					// This will take care of cleaning up any pending unloaded events
					HandlePlatformUnloadedLoaded();
					return;
				}
			}

			if (!_watchingPlatformLoaded)
			{
				if (newWindow is not null)
				{
					newWindow.HandlerChanged += OnWindowHandlerChanged;
					_subscribedToWindowHandlerChanged = true;
				}

				_watchingPlatformLoaded = true;
			}

			HandlePlatformUnloadedLoaded();
		}

		partial void HandlePlatformUnloadedLoaded();

#if IOS || MACCATALYST
		/// <summary>
		/// Re-evaluates the platform loaded/unloaded state for this element.
		/// Called by handlers when the platform view enters the window asynchronously
		/// (e.g., UINavigationController.ViewDidAppear under UITabBarController)
		/// and the initial KVO-based loaded watcher may not have fired.
		/// </summary>
		internal void RefreshPlatformLoadedStatus() => HandlePlatformUnloadedLoaded();

		internal static void RefreshPlatformLoadedStatusForSubtree(IVisualTreeElement element)
		{
			if (element is VisualElement { _watchingPlatformLoaded: true } visualElement)
				visualElement.HandlePlatformUnloadedLoaded();

			var children = element.GetVisualChildren();
			var count = children.Count;
			if (count == 0)
				return;

			if (count == 1)
			{
				var child = children[0];
				RefreshPlatformLoadedStatusForSubtree(child);
				RefreshNewVisualChildren(element, new ReadOnlySpan<IVisualTreeElement>(in child));
				return;
			}

			// A synchronous Loaded callback can remove a child and shift its siblings.
			var snapshot = ArrayPool<IVisualTreeElement>.Shared.Rent(count);
			try
			{
				for (int i = 0; i < count; i++)
					snapshot[i] = children[i];

				for (int i = 0; i < count; i++)
					RefreshPlatformLoadedStatusForSubtree(snapshot[i]);

				RefreshNewVisualChildren(element, snapshot.AsSpan(0, count));
			}
			finally
			{
				ArrayPool<IVisualTreeElement>.Shared.Return(snapshot, clearArray: true);
			}
		}

		static void RefreshNewVisualChildren(IVisualTreeElement element, ReadOnlySpan<IVisualTreeElement> visited)
		{
			var children = element.GetVisualChildren();
			if (children.Count == visited.Length)
			{
				int i = 0;
				while (i < children.Count && ReferenceEquals(children[i], visited[i]))
					i++;
				if (i == children.Count)
					return;
			}

			// A newly attached sibling may not have received Loaded yet. Rescan after each callback
			// since it can insert, remove, or replace another sibling anywhere in the list.
			var refreshed = new HashSet<IVisualTreeElement>(ReferenceEqualityComparer.Instance);
			foreach (var child in visited)
				refreshed.Add(child);

			for (int i = 0; i < children.Count; i++)
			{
				var child = children[i];
				if (!refreshed.Add(child))
					continue;

				RefreshPlatformLoadedStatusForSubtree(child);
				children = element.GetVisualChildren();
				i = -1;
			}
		}
#endif

		internal IView? ParentView => ((this as IView)?.Parent as IView);
#nullable disable

		public class FocusRequestArgs : EventArgs
		{
			public bool Focus { get; set; }

			public bool Result { get; set; }
		}


		public class VisibilityConverter : TypeConverter
		{
			public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType)
				=> sourceType == typeof(string);

			public override bool CanConvertTo(ITypeDescriptorContext context, Type destinationType)
				=> true;

			public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
			{
				// IMPORTANT! Update VisibilityDesignTypeConverter.IsValid if making changes here
				var strValue = value?.ToString()?.Trim();

				if (!string.IsNullOrEmpty(strValue))
				{
					if (strValue.Equals(bool.TrueString, StringComparison.OrdinalIgnoreCase))
						return true;
					if (strValue.Equals("visible", StringComparison.OrdinalIgnoreCase))
						return true;
					if (strValue.Equals(bool.FalseString, StringComparison.OrdinalIgnoreCase))
						return false;
					if (strValue.Equals("hidden", StringComparison.OrdinalIgnoreCase))
						return false;
					if (strValue.Equals("collapse", StringComparison.OrdinalIgnoreCase))
						return false;
				}
				throw new InvalidOperationException(string.Format("Cannot convert \"{0}\" into {1}.", strValue, typeof(bool)));
			}

			public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType)
			{
				if (value is not bool visibility)
					throw new NotSupportedException();
				return visibility.ToString();
			}
		}

		private protected virtual string GetDebuggerDisplay()
		{
			var debugText = DebuggerDisplayHelpers.GetDebugText(nameof(BindingContext), BindingContext, nameof(Bounds), Bounds);
			return $"{GetType().FullName}: {debugText}";
		}
	}
}
