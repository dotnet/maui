#nullable disable
#define DO_NOT_CHECK_FOR_BINDING_REUSE

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls.Internals
{
	//FIXME: need a better name for this, and share with Binding, so we can share more unittests
	/// <summary>Provides the base class for type-safe bindings with compile-time property access.</summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public abstract class TypedBindingBase : BindingBase
	{
		IValueConverter _converter;
		object _converterParameter;
		CultureInfo _converterCulture;
		object _source;
		string _updateSourceEventName;

		/// <summary>Gets or sets the converter used to convert values between source and target.</summary>
		public IValueConverter Converter
		{
			get { return _converter; }
			set
			{
				ThrowIfApplied();
				_converter = value;
			}
		}

		/// <summary>Gets or sets the parameter passed to the converter.</summary>
		public object ConverterParameter
		{
			get { return _converterParameter; }
			set
			{
				ThrowIfApplied();
				_converterParameter = value;
			}
		}

		/// <summary>
		/// Gets or sets the culture used by the converter. When there is no converter,
		/// an explicitly set culture is used by <see cref="BindingBase.StringFormat"/>.
		/// </summary>
		[TypeConverter(typeof(CultureInfoConverter))]
		public CultureInfo ConverterCulture
		{
			get { return _converterCulture ?? CultureInfo.CurrentUICulture; }
			set
			{
				ThrowIfApplied();
				_converterCulture = value;
			}
		}

		internal CultureInfo ConverterCultureValue => _converterCulture;

		internal override CultureInfo StringFormatCulture => _converter is null ? _converterCulture : null;

		/// <summary>Gets or sets the source object for the binding.</summary>
		public object Source
		{
			get { return _source; }
			set
			{
				ThrowIfApplied();
				_source = value;
			}
		}

		public string UpdateSourceEventName
		{
			internal get { return _updateSourceEventName; }
			set
			{
				ThrowIfApplied();
				_updateSourceEventName = value;
			}
		}

		internal TypedBindingBase()
		{
		}

		internal abstract void ApplyToResolvedSource(object sourceObject, BindableObject target, BindableProperty property, bool fromTarget, SetterSpecificity specificity);
		internal abstract void ApplyCoercedValue(object source, object owner, object sourceValue);
		internal abstract void SubscribeToAncestryChanges(BindableObject target, List<Element> chain, bool includeBindingContext, bool rootIsSource);
	}

	internal class TypedBinding
	{
		/// <summary>
		/// <para>This factory method was added to simplify creating typed bindings for a property that
		/// isn't nested which is the most common scenario.</para>
		/// <para>This factory method must be used carefully. As the name implies, it is only applicable
		/// when the getter and setter access a property directly on the source object. Whenever the
		/// property is nested two or more levels deep, create the binding manually and construct the
		/// handlers array for that usecase.</para>
		/// </summary>
		/// <typeparam name="TSource">The type of the source object.</typeparam>
		/// <typeparam name="TProperty">The type of the property.</typeparam>
		/// <param name="propertyName">The name of the property.</param>
		/// <param name="getter">The getter function to retrieve the property value from the source object.</param>
		/// <param name="setter">The optional setter action to set the property value on the source object.</param>
		/// <param name="mode">The binding mode.</param>
		/// <param name="converter">The value converter.</param>
		/// <param name="converterParameter">The converter parameter.</param>
		/// <param name="source">The source object.</param>
		/// <returns>The typed binding.</returns>
		internal static TypedBinding<TSource, TProperty> ForSingleNestingLevel<TSource, TProperty>(
			string propertyName,
			Func<TSource, TProperty> getter,
			Action<TSource, TProperty> setter = null,
			BindingMode mode = BindingMode.Default,
			IValueConverter converter = null,
			object converterParameter = null,
			object source = null)
		{
			return new TypedBinding<TSource, TProperty>(
				getter: source => (getter(source), true),
				setter,
				handlers: new Tuple<Func<TSource, object>, string>[]
				{
					new(static source => source, propertyName),
				})
			{
				Converter = converter,
				ConverterParameter = converterParameter,
				Mode = mode,
				Source = source,
			};
		}
	}

	[EditorBrowsable(EditorBrowsableState.Never)]
	public sealed class TypedBinding<TSource, TProperty> : TypedBindingBase
	{
		readonly Func<TSource, (TProperty value, bool success)> _getter;
		readonly Action<TSource, TProperty> _setter;
		readonly PropertyChangedProxy[] _handlers;

		public TypedBinding(Func<TSource, (TProperty value, bool success)> getter, Action<TSource, TProperty> setter, Tuple<Func<TSource, object>, string>[] handlers)
		{
			_getter = getter ?? throw new ArgumentNullException(nameof(getter));
			_setter = setter;

			if (handlers == null)
				return;

			_handlers = new PropertyChangedProxy[handlers.Length];
			for (var i = 0; i < handlers.Length; i++)
			{
				_handlers[i] = handlers[i] switch
				{
					null => null,
					AlternatePropertyChangedHandler alternate => new AlternatePropertyChangedProxy(alternate, this),
					var handler => new PropertyChangedProxy(handler.Item1, handler.Item2, this),
				};
			}
		}

		/// <summary>Creates a generated binding handler that listens for two property names on the same source.</summary>
		public static Tuple<Func<TSource, object>, string> CreatePropertyChangedHandler(
			Func<TSource, object> partGetter, string propertyName, string alternatePropertyName)
			=> propertyName == alternatePropertyName
				? new Tuple<Func<TSource, object>, string>(partGetter, propertyName)
				: new AlternatePropertyChangedHandler(partGetter, propertyName, alternatePropertyName);

		sealed class AlternatePropertyChangedHandler(Func<TSource, object> partGetter, string propertyName, string alternatePropertyName)
			: Tuple<Func<TSource, object>, string>(partGetter, propertyName)
		{
			public string AlternatePropertyName { get; } = alternatePropertyName;
		}

		readonly WeakReference<object> _weakSource = new WeakReference<object>(null);
		readonly WeakReference<BindableObject> _weakTarget = new WeakReference<BindableObject>(null);
		SetterSpecificity _specificity;
		BindableProperty _targetProperty;
		List<WeakReference<Element>> _ancestryChain;
		bool _isBindingContextRelativeSource;
		BindingMode _cachedMode;
		Type _lastReportedSourceType;
		object _cachedDefaultValue; // cached default value
		bool _hasDefaultValue;
		bool _skipConvert; // true when TProperty matches property.ReturnType

		// Applies the binding to a previously set source and target.
		internal override void Apply(bool fromTarget = false)
		{
			base.Apply(fromTarget);

			BindableObject target;
#if DO_NOT_CHECK_FOR_BINDING_REUSE
			if (!_weakTarget.TryGetTarget(out target))
				return;
#else
			if (!_weakTarget.TryGetTarget(out target) || target == null) {
				Unapply();
				return;
			}
#endif
			object source;
			if (_weakSource.TryGetTarget(out source) && source != null)
				ApplyCore(source, target, _targetProperty, fromTarget, _specificity);
		}

		internal override void ApplyCoercedValue(object source, object owner, object sourceValue)
		{
			if (HasSource(source) && _weakTarget.TryGetTarget(out var target))
				ApplyCore(source, target, _targetProperty, true, _specificity, owner, sourceValue);
		}

		bool HasSource(object source)
			=> _weakSource.TryGetTarget(out var currentSource) && ReferenceEquals(currentSource, source);

		object GetCoercionOwner(object source, out bool throughStruct)
		{
			throughStruct = false;
			if (_handlers != null)
			{
				for (int i = _handlers.Length - 1; i >= 0; i--)
				{
					var owner = _handlers[i]?.PartGetter((TSource)source);
					// A boxed struct is a copy. Use the reference that owns the copy-back storage.
					if (owner == null || !owner.GetType().IsValueType)
						return owner;

					throughStruct = true;
				}
			}

			// A direct binding can have no path handlers.
			return source;
		}

		// Applies the binding to a new source or target.
		internal override void Apply(object context, BindableObject bindObj, BindableProperty targetProperty, bool fromBindingContextChanged, SetterSpecificity specificity)
		{
			_targetProperty = targetProperty;
			this._specificity = specificity;
			var source = Source ?? Context ?? context;
			var isApplied = IsApplied;

			if (Source != null && isApplied && fromBindingContextChanged)
				return;

			base.Apply(source, bindObj, targetProperty, fromBindingContextChanged, specificity);

			if (Source is RelativeBindingSource relativeSource)
			{
				var relativeSourceTarget = RelativeSourceTargetOverride ?? bindObj as Element;
				if (relativeSourceTarget is not Element)
				{
					var message = bindObj is not null
						? $"Cannot apply relative binding to {bindObj.GetType().FullName} because it is not a superclass of Element."
						: "Cannot apply relative binding when the target object is null.";

					throw new InvalidOperationException(message);
				}

				ApplyRelativeSourceBinding(relativeSource, relativeSourceTarget, bindObj, targetProperty, specificity);
			}
			else
			{
				ApplyToResolvedSource(source, bindObj, targetProperty, false, specificity);
			}
		}

#pragma warning disable RECS0165 // Asynchronous methods should return a Task instead of void
		async void ApplyRelativeSourceBinding(
			RelativeBindingSource relativeSource, Element relativeSourceTarget, BindableObject targetObject, BindableProperty targetProperty, SetterSpecificity specificity)
#pragma warning restore RECS0165 // Asynchronous methods should return a Task instead of void
		{
			try
			{
				await relativeSource.Apply(this, relativeSourceTarget, targetObject, targetProperty, specificity);
			}
			catch (Exception ex)
			{
				BindingDiagnostics.SendBindingFailure(this, relativeSource, targetObject, targetProperty, "Binding", BindingExpression.ApplyingRelativeSourceBindingErrorMessage, relativeSource.Mode, ex.Message);
			}
		}

		internal override BindingBase Clone()
		{
			Tuple<Func<TSource, object>, string>[] handlers = _handlers == null ? null : new Tuple<Func<TSource, object>, string>[_handlers.Length];
			if (handlers != null)
			{
				for (var i = 0; i < _handlers.Length; i++)
				{
					handlers[i] = _handlers[i]?.CreateHandler();
				}
			}
			return new TypedBinding<TSource, TProperty>(_getter, _setter, handlers)
			{
				Mode = Mode,
				Converter = Converter,
				ConverterParameter = ConverterParameter,
				ConverterCulture = ConverterCultureValue,
				StringFormat = StringFormat,
				Source = Source,
				UpdateSourceEventName = UpdateSourceEventName,
			};
		}

		internal override void ApplyToResolvedSource(object source, BindableObject target, BindableProperty targetProperty, bool fromBindingContextChanged, SetterSpecificity specificity)
		{
#if (!DO_NOT_CHECK_FOR_BINDING_REUSE)
			BindableObject prevTarget;
			if (_weakTarget.TryGetTarget(out prevTarget) && !ReferenceEquals(prevTarget, target))
				throw new InvalidOperationException("Binding instances cannot be reused");

			object previousSource;
			if (_weakSource.TryGetTarget(out previousSource) && !ReferenceEquals(previousSource, source))
				throw new InvalidOperationException("Binding instances cannot be reused");
#endif
			_weakTarget.SetTarget(target);
			_weakSource.SetTarget(source);

			ApplyCore(source, target, targetProperty, fromBindingContextChanged, specificity);
		}

		internal override object GetSourceValue(object value, Type targetPropertyType)
		{
			if (Converter != null)
				value = Converter.Convert(value, targetPropertyType, ConverterParameter, ConverterCulture);

			return base.GetSourceValue(value, targetPropertyType);
		}

		internal override object GetTargetValue(object value, Type sourcePropertyType)
		{
			if (Converter != null)
				value = Converter.ConvertBack(value, sourcePropertyType, ConverterParameter, ConverterCulture);

			//return base.GetTargetValue(value, sourcePropertyType);
			return value;
		}

		internal override void Unapply(bool fromBindingContextChanged = false)
		{
			if (Source != null && fromBindingContextChanged && IsApplied)
				return;

#if (!DO_NOT_CHECK_FOR_BINDING_REUSE)
			base.Unapply(fromBindingContextChanged:fromBindingContextChanged);
#else
			CancelPendingTemplatedParentLookup();
#endif
			if (_handlers != null)
				Unsubscribe();

			_cachedMode = BindingMode.Default;
			_hasDefaultValue = false;
			_cachedDefaultValue = null;
			_skipConvert = false;
			_lastReportedSourceType = null;

#if DO_NOT_CHECK_FOR_BINDING_REUSE
			if (_ancestryChain is not { Count: > 0 })
				return;
#endif

			ClearAncestryChangeSubscriptions();
			_weakSource.SetTarget(null);
			_weakTarget.SetTarget(null);
		}

		// ApplyCore is as slim as it should be:
		// Setting  100000 values						: 17ms.
		// ApplyCore  100000 (w/o INPC, w/o unnapply)	: 20ms.
		internal void ApplyCore(object sourceObject, BindableObject target, BindableProperty property, bool fromTarget, SetterSpecificity specificity, object expectedOwner = null, object expectedSourceValue = null)
		{
			var isTSource = sourceObject is TSource;
			if (!isTSource && sourceObject is not null)
			{
				var sourceType = sourceObject.GetType();
				if (_lastReportedSourceType != sourceType)
				{
					BindingDiagnostics.SendBindingFailure(this, "Binding", $"Mismatch between the specified x:DataType ({typeof(TSource)}) and the current binding context ({sourceType}).");
					_lastReportedSourceType = sourceType;
				}
			}
			else
			{
				_lastReportedSourceType = null;
			}

			// Use cached mode if available, otherwise compute and cache it
			var mode = _cachedMode;
			if (mode == BindingMode.Default)
			{
				mode = this.GetRealizedMode(property);
				_cachedMode = mode;
			}

			if ((mode == BindingMode.OneWay || mode == BindingMode.OneTime) && fromTarget)
				return;

			var needsGetter = (mode == BindingMode.TwoWay && !fromTarget) || mode == BindingMode.OneWay || mode == BindingMode.OneTime;

			// Subscribe on every Apply so that intermediate objects that changed are re-subscribed.
			// Subscribe() is idempotent: it diffs old vs new subscription targets and only
			// updates what changed, so calling this repeatedly is safe.
			var owner = expectedOwner ?? sourceObject;
			if (expectedOwner == null && isTSource && (mode == BindingMode.OneWay || mode == BindingMode.TwoWay) && _handlers != null)
			{
				// The last handler resolves the object that owns the bound property.
				owner = Subscribe((TSource)sourceObject, sourceObject, target, property);
			}

			if (needsGetter)
			{
				BindableObject.BindingWriteBack writeBack = default;
				var coercionOwner = owner;
				// Use cached default value
				object value;
				if (FallbackValue != null)
				{
					value = FallbackValue;
				}
				else if (_hasDefaultValue)
				{
					value = _cachedDefaultValue;
				}
				else
				{
					value = property.GetDefaultValue(target);
					_cachedDefaultValue = value;
					_skipConvert = typeof(TProperty) == property.ReturnType && Converter == null;
					_hasDefaultValue = true;
				}

				if (isTSource)
				{
					try
					{
						bool canWriteBack = mode == BindingMode.TwoWay && property.CoerceValue != null && _setter != null;
						if (canWriteBack)
							coercionOwner = GetCoercionOwner(sourceObject, out _);
						(var retval, bool success) = _getter((TSource)sourceObject);
						if (success) //if the getter failed, return the FallbackValue
						{
							object sourceValue = retval;
							value = GetSourceValue(sourceValue, property.ReturnType);
							if (canWriteBack && coercionOwner != null)
								writeBack = new(this, sourceObject, coercionOwner, sourceValue: sourceValue);
						}
					}
					catch (Exception ex) when (ex is NullReferenceException || ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is ArgumentOutOfRangeException)
					{
					}
					catch (Exception ex)
					{
						BindingDiagnostics.SendBindingFailure(this, sourceObject, target, property, "Binding", $"Exception thrown from getter: {ex.Message}");
					}
				}
				// The converter returned Binding.DoNothing: don't update the target
				if (ReferenceEquals(value, MultiBinding.DoNothing))
				{
					(target as DatePicker)?.CancelPendingDateRangeBinding(property, this);
					return;
				}

				// Skip TryConvert when types match and no converter
				if (!_skipConvert && !BindingExpressionHelper.TryConvert(ref value, property, property.ReturnType, true))
				{
					BindingDiagnostics.SendBindingFailure(this, sourceObject, target, property, "Binding", BindingExpression.CannotConvertTypeErrorMessage, value, property.ReturnType);
					return;
				}
				bool sourceChanged = target.IsApplyingBindingWriteback(property) && IsReplacementWritebackOwner(coercionOwner);
				target.SetValueFromBinding(property, value, specificity, writeBack, sourceChanged,
					queuedBinding: _ancestryChain is { Count: > 0 } ||
						(target is DatePicker picker && picker.IsCollectingDateRangeBinding(property)) ? this : null);
				return;
			}

			var needsSetter = (mode == BindingMode.TwoWay && fromTarget) || mode == BindingMode.OneWayToSource;
			if (needsSetter && _setter != null && isTSource)
			{
				if (expectedOwner != null && !IsCoercionPathCurrent())
					return;

				var value = GetTargetValue(target.GetValue(property), typeof(TProperty));

				// The converter returned Binding.DoNothing: don't update the source
				if (ReferenceEquals(value, MultiBinding.DoNothing))
					return;

				if (!BindingExpressionHelper.TryConvert(ref value, property, typeof(TProperty), false))
				{
					BindingDiagnostics.SendBindingFailure(this, sourceObject, target, property, "Binding", BindingExpression.CannotConvertTypeErrorMessage, value, typeof(TProperty));
					return;
				}

				bool trackOwner = mode == BindingMode.TwoWay && property.CoerceValue != null &&
					target.IsApplyingBindingWriteback(property) &&
					(_handlers is { Length: > 1 } || Source is RelativeBindingSource);
				try
				{
					if (expectedOwner != null &&
						(!IsCoercionPathCurrent() ||
							!HasSource(sourceObject) || !ReferenceEquals(target.GetContext(property)?.Bindings.GetValue(), this)))
						return;

					if (trackOwner)
						BeginSourceWriteback(owner?.GetType().IsValueType == true ? GetCoercionOwner(sourceObject, out _) : owner);
					try
					{
						_setter((TSource)sourceObject, (TProperty)value);
					}
					finally
					{
						if (trackOwner)
							EndSourceWriteback();
					}
				}
				catch (Exception ex) when (ex is NullReferenceException || ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is ArgumentOutOfRangeException)
				{
					// Ignore exceptions that are thrown when the source object is null or the property
					// cannot be found. This can happen when the source object is a collection and the
					// property is not found in the collection item.
				}
				catch (Exception ex)
				{
					BindingDiagnostics.SendBindingFailure(this, sourceObject, target, property, "Binding", $"Exception thrown from setter: {ex.Message}");
				}
			}

			bool IsCoercionPathCurrent()
			{
				try
				{
					if (!ReferenceEquals(GetCoercionOwner(sourceObject, out var throughStruct), expectedOwner))
						return false;

					if (!throughStruct)
						return true;

					// The same reference can now hold a struct with a different bound value.
					var (currentValue, success) = _getter((TSource)sourceObject);
					return success && EqualityComparer<TProperty>.Default.Equals(
						currentValue, expectedSourceValue == null ? default : (TProperty)expectedSourceValue);
				}
				catch (Exception ex) when (ex is NullReferenceException || ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is ArgumentOutOfRangeException)
				{
					// The path no longer resolves to the owner that supplied the value.
					return false;
				}
			}
		}

		// SubscribeToAncestryChanges, ClearAncestryChangeSubscriptions, FindAncestryIndex, and
		// OnElementParentSet are used with RelativeSource ancestor-type bindings, to detect when
		// there has been an ancestry change requiring re-applying the binding, and to minimize
		// re-applications especially during visual tree building.
		internal override void SubscribeToAncestryChanges(BindableObject target, List<Element> chain, bool includeBindingContext, bool rootIsSource)
		{
			ClearAncestryChangeSubscriptions();
			if (chain == null)
				return;
			_isBindingContextRelativeSource = includeBindingContext;
			_ancestryChain = new List<WeakReference<Element>>();
			var picker = includeBindingContext && target is DatePicker datePicker && DatePicker.IsDateRangeBindingProperty(_targetProperty)
				? datePicker : null;
			EventHandler groupedRefresh = picker == null ? null : OnElementBindingContextChanged;
			EventHandler groupedParentRefresh = picker == null ? null : OnElementParentSet;
			for (int i = 0; i < chain.Count; i++)
			{
				var elem = chain[i];
				// Don't observe a successfully resolved source's parents.
				bool observeParent = i != chain.Count - 1 || !rootIsSource;
				if (picker != null)
					picker.AddAncestorBinding(elem, groupedRefresh, observeParent ? groupedParentRefresh : null);
				else
				{
					if (observeParent)
						elem.ParentSet += OnElementParentSet;
					if (_isBindingContextRelativeSource)
						elem.BindingContextChanged += OnElementBindingContextChanged;
				}
				_ancestryChain.Add(new WeakReference<Element>(elem));
			}
		}

		void ClearAncestryChangeSubscriptions(int beginningWith = 0)
		{
			if (_ancestryChain == null || _ancestryChain.Count == 0)
				return;
			var picker = _isBindingContextRelativeSource && _weakTarget.TryGetTarget(out var target)
				&& target is DatePicker datePicker && DatePicker.IsDateRangeBindingProperty(_targetProperty) ? datePicker : null;
			EventHandler groupedRefresh = picker == null ? null : OnElementBindingContextChanged;
			EventHandler groupedParentRefresh = picker == null ? null : OnElementParentSet;
			int count = _ancestryChain.Count;
			for (int i = beginningWith; i < count; i++)
			{
				Element elem;
				var weakElement = _ancestryChain.Last();
				if (weakElement.TryGetTarget(out elem))
				{
					if (picker != null)
						picker.RemoveAncestorBinding(elem, groupedRefresh, groupedParentRefresh);
					else
					{
						elem.ParentSet -= OnElementParentSet;
						if (_isBindingContextRelativeSource)
							elem.BindingContextChanged -= OnElementBindingContextChanged;
					}
				}
				_ancestryChain.RemoveAt(_ancestryChain.Count - 1);
			}
		}

		// Returns -1 if the member is not in the chain or the
		// chain is no longer valid.
		int FindAncestryIndex(Element elem)
		{
			for (int i = 0; i < _ancestryChain.Count; i++)
			{
				WeakReference<Element> weak = _ancestryChain[i];
				Element chainMember = null;
				if (!weak.TryGetTarget(out chainMember))
					return -1;
				else if (object.Equals(elem, chainMember))
					return i;
			}
			return -1;
		}

		void OnElementBindingContextChanged(object sender, EventArgs e)
		{
			if (!(sender is Element elem))
				return;

			BindableObject target = null;
			if (_weakTarget?.TryGetTarget(out target) != true)
				return;

			// A binding that sets its own target's context must not refresh in response to that write.
			if (ReferenceEquals(elem, target) && _targetProperty == BindableObject.BindingContextProperty)
				return;

			object currentSource = null;
			if (_weakSource?.TryGetTarget(out currentSource) == true)
			{
				// make sure that this isn't just a repeat notice
				// from someone else in the chain about our already-resolved 
				// binding source
				if (object.ReferenceEquals(currentSource, elem.BindingContext))
					return;
			}

			Unapply();
			Apply(null, target, _targetProperty, false, _specificity);
		}

		void OnElementParentSet(object sender, EventArgs e)
		{
			if (!(sender is Element elem))
				return;

			BindableObject target = null;
			if (_weakTarget?.TryGetTarget(out target) != true)
				return;

			if (elem.Parent == null)
			{
				// Remove anything further up in the chain
				// than the element with the null parent
				int index = FindAncestryIndex(elem);
				if (index == -1)
				{
					Unapply();
					return;
				}
				if (index + 1 < _ancestryChain.Count)
					ClearAncestryChangeSubscriptions(index + 1);

				// Force the binding expression to resolve to null
				// for now, until someone in the chain gets a new
				// non-null parent.
				ApplyCore(null, target, _targetProperty, false, _specificity);
			}
			else
			{
				Unapply();
				Apply(null, target, _targetProperty, false, _specificity);
			}
		}

		class PropertyChangedProxy
		{
			public Func<TSource, object> PartGetter { get; }
			public BindingExpression.WeakPropertyChangedProxy Listener { get; }
			readonly BindingBase _binding;
			readonly string _propertyName;
			PropertyChangedEventHandler handler;

			~PropertyChangedProxy() => Listener?.Unsubscribe();

			public void SetPart(INotifyPropertyChanged part, BindableObject target, BindableProperty property)
			{
				if (Listener.TryGetSource(out var source) && ReferenceEquals(part, source))
					return;

				Listener.Unsubscribe();
				if (part != null)
					Listener.Subscribe(part, handler, target, property);
			}

			public PropertyChangedProxy(Func<TSource, object> partGetter, string propertyName, BindingBase binding)
			{
				PartGetter = partGetter;
				_propertyName = propertyName;
				_binding = binding;
				Listener = new BindingExpression.WeakPropertyChangedProxy();
				//avoid GC collection, keep a ref to the OnPropertyChanged handler
				handler = new PropertyChangedEventHandler(OnPropertyChanged);
				//cache the Apply delegate to avoid allocation on every property change
				_applyAction = () => _binding.Apply(false);
			}

			readonly Action _applyAction;

			public Tuple<Func<TSource, object>, string> CreateHandler() =>
				this is AlternatePropertyChangedProxy alternate
					? alternate.Handler
					: new Tuple<Func<TSource, object>, string>(PartGetter, _propertyName);

			void OnPropertyChanged(object sender, PropertyChangedEventArgs e)
			{
				if (!string.IsNullOrEmpty(e.PropertyName) &&
					string.CompareOrdinal(e.PropertyName, _propertyName) != 0 &&
					(this is not AlternatePropertyChangedProxy alternate ||
						string.CompareOrdinal(e.PropertyName, alternate.Handler.AlternatePropertyName) != 0))
				{
					return;
				}

				if (Listener.IsGrouped)
				{
					_applyAction();
					return;
				}

				// Note: sender is typically a ViewModel (INotifyPropertyChanged), not a BindableObject,
				// so (sender as BindableObject)?.Dispatcher usually returns null.
				// DispatchIfRequired handles null dispatcher via EnsureDispatcher fallback.
				IDispatcher dispatcher = (sender as BindableObject)?.Dispatcher;
				dispatcher.DispatchIfRequired(_applyAction);
			}
		}

		sealed class AlternatePropertyChangedProxy(AlternatePropertyChangedHandler handler, BindingBase binding)
			: PropertyChangedProxy(handler.Item1, handler.Item2, binding)
		{
			public AlternatePropertyChangedHandler Handler { get; } = handler;
		}

		object Subscribe(TSource sourceObject, object owner, BindableObject target, BindableProperty property)
		{
			for (var i = 0; i < _handlers.Length; i++)
			{
				if (_handlers[i] == null)
					continue;
				var part = _handlers[i].PartGetter(sourceObject);
				if (part == null)
				{
					// Later getters in an ordered path may dereference the missing part.
					Unsubscribe(i);
					return null;
				}
				_handlers[i].SetPart(part as INotifyPropertyChanged, target, property);
				owner = part;
			}
			return owner;
		}

		void Unsubscribe(int startIndex = 0)
		{
			for (var i = startIndex; i < _handlers.Length; i++)
				_handlers[i]?.Listener.Unsubscribe();
		}
	}
}
