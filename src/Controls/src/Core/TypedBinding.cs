#nullable disable
#define DO_NOT_CHECK_FOR_BINDING_REUSE

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls.Internals
{
	//FIXME: need a better name for this, and share with Binding, so we can share more unittests
	/// <summary>Provides the base class for type-safe bindings with compile-time property access.</summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public abstract class TypedBindingBase : BindingBase, TypedBindingSubscriptions.IOwner
	{
		internal const string SwallowCompiledBindingExceptionsSwitch = "Microsoft.Maui.Controls.SwallowCompiledBindingExceptions";

		private protected static bool SwallowCompiledBindingExceptions =>
			AppContext.TryGetSwitch(SwallowCompiledBindingExceptionsSwitch, out var enabled) && enabled;

		IValueConverter _converter;
		object _converterParameter;
		CultureInfo _converterCulture;
		object _source;
		string _updateSourceEventName;

#nullable enable
		/// <summary>Returns whether binding source generators may preconvert a value for this target property.</summary>
		// A binding of the target type can skip conversion of the implicit fallback.
		public static bool CanUseGeneratedConversion(BindableProperty property)
			=> !property.IsStrict && property.DefaultValue is not IWrappedValue
				&& property.DefaultValueCreator is null && !property.HasInstanceDefault;
#nullable disable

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

		/// <summary>Gets or sets the culture information used by the converter.</summary>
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

		// The state and the code of a binding that don't depend on the types of its source and value are here, rather than in
		// TypedBinding<TSource, TProperty>. The runtime compiles the methods of a generic class again for every value type that
		// the class is instantiated with, when they are first called, so this code is compiled once for every binding.
		readonly WeakReference<object> _weakSource = new WeakReference<object>(null);
		readonly WeakReference<BindableObject> _weakTarget = new WeakReference<BindableObject>(null);
		readonly int _listenerCount;

		// The subscriber reports one listener: a notification from the source that it observes doesn't run it again.
		readonly bool _singleListenerSubscriber;

		SetterSpecificity _specificity;
		BindableProperty _targetProperty;
		RelativeSourceAncestryChain _ancestryChain;
		BindingMode _cachedMode;
		private protected BindingMode CachedMode => _cachedMode;
		Type _lastReportedSourceType;
		private protected object _cachedDefaultValue; // cached default value
		private protected bool _hasDefaultValue;
		bool _skipConvert; // true when TProperty matches property.ReturnType
		private protected TypedBindingSubscriptions _subscriptions;
		// Changes when the binding is applied to a source or unapplied. User code that runs while the binding is applied can
		// apply it to another source or unapply it, which supersedes the running apply.
		private protected int _version;

		// Changes whenever an apply reads the source to update the target. A later read supersedes the value that an earlier
		// one read, but doesn't cancel the update of the source that a TwoWay edit makes.
		private protected int _refresh;

		internal readonly struct PendingTargetWrite(TypedBindingBase binding, int version, int refresh)
		{
			internal bool IsCurrent => binding is null || (version == binding._version && refresh == binding._refresh);
			internal bool IsGuarded => binding is not null;
		}

		// The target and property that the binding is being removed from, which user code that runs until then doesn't apply
		// it to again.
		private protected BindableObject _removingTarget;
		private protected BindableProperty _removingProperty;

		internal TypedBindingBase(int listenerCount, bool singleListenerSubscriber)
		{
			_listenerCount = listenerCount;
			_singleListenerSubscriber = singleListenerSubscriber;
		}

		// A clone observes its path as the binding does.
		private protected TypedBindingBase(TypedBindingBase other)
			: this(other._listenerCount, other._singleListenerSubscriber)
		{
		}

		// The x:DataType of the binding, which a diagnostic reports.
		private protected abstract Type SourceType { get; }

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

		// Applies the binding to a new source or target.
		internal override void Apply(object context, BindableObject bindObj, BindableProperty targetProperty, bool fromBindingContextChanged, SetterSpecificity specificity)
		{
			if (_removingTarget is not null && ReferenceEquals(bindObj, _removingTarget) && ReferenceEquals(targetProperty, _removingProperty))
				return;

			_targetProperty = targetProperty;
			this._specificity = specificity;
			var source = Source ?? context;
			var isApplied = IsApplied;

			if (Source != null && isApplied && fromBindingContextChanged)
				return;

			// The mode and the default value depend on the target and its property, which user code can change without
			// unapplying the binding, while it is removed from another target.
			_cachedMode = BindingMode.Default;
			_hasDefaultValue = false;
			_cachedDefaultValue = null;
			_skipConvert = false;

			base.Apply(source, bindObj, targetProperty, fromBindingContextChanged, specificity);

			if (Source is RelativeBindingSource relativeSource)
			{
				var relativeSourceTarget = RelativeSourceTargetOverride ?? bindObj as Element;
				if (relativeSourceTarget is null && bindObj is Behavior behavior)
				{
					// A behavior is not in the element tree: Self is the behavior, and the other modes resolve from
					// the element it is attached to, or to null until it is attached to exactly one element.
					relativeSourceTarget = behavior.AssociatedElement;
					if (relativeSource.Mode == RelativeBindingSourceMode.Self || relativeSourceTarget is null)
					{
						ApplyToResolvedSource(relativeSource.Mode == RelativeBindingSourceMode.Self ? behavior : null, bindObj, targetProperty, false, specificity);
						return;
					}
				}

				if (relativeSourceTarget is not Element)
				{
					var message = bindObj is not null
						? $"Cannot apply relative binding to {bindObj.GetType().FullName} because it is neither an Element nor a Behavior. Use Source={{x:Reference}} or set its BindingContext explicitly."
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

		void ApplyRelativeSourceBinding(RelativeBindingSource relativeSource, Element relativeSourceTarget, BindableObject targetObject, BindableProperty targetProperty, SetterSpecificity specificity, bool ancestryAlreadyUpdated = false)
		{
			Task pending;
			try
			{
				if (ancestryAlreadyUpdated)
				{
					_hasDefaultValue = false;
					_cachedDefaultValue = null;
					_skipConvert = false;
					ApplyToResolvedSource(null, targetObject, targetProperty, false, specificity);
					return;
				}

				pending = relativeSource.Apply(this, relativeSourceTarget, targetObject, targetProperty, specificity);
			}
			catch (Exception ex)
			{
				RelativeBindingSource.ReportFailure(ex, this, relativeSource, targetObject, targetProperty);
				return;
			}

			if (pending is not null)
				RelativeBindingSource.ReportFailure(pending, this, relativeSource, targetObject, targetProperty);
		}

		internal void ApplyToResolvedSource(object source, BindableObject target, BindableProperty targetProperty, bool fromBindingContextChanged, SetterSpecificity specificity)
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
			var version = ++_version;
			CancelPendingValue();
			if (version == _version)
				ApplyCore(source, target, targetProperty, fromBindingContextChanged, specificity);
		}

		internal override object GetSourceValue(object value, Type targetPropertyType, out bool isSubstitute)
		{
			if (Converter != null)
				value = Converter.Convert(value, targetPropertyType, ConverterParameter, ConverterCulture);

			return base.GetSourceValue(value, targetPropertyType, out isSubstitute);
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
#endif
			// The binding is being removed from its target: the outer call completes the removal and reports it once.
			if (_removingTarget is not null && ReferenceEquals(_targetProperty, _removingProperty) && _weakTarget.TryGetTarget(out var current) && ReferenceEquals(current, _removingTarget))
				return;

			var version = ++_version;

			// The binding is removed or replaced: user code that runs until then, in event accessors or diagnostic handlers,
			// doesn't apply it to its target again. It can apply it to another target or property, which the removal then
			// completes.
			var removingTarget = _removingTarget;
			var removingProperty = _removingProperty;
			if (!fromBindingContextChanged)
			{
				_removingTarget = _weakTarget.TryGetTarget(out var target) ? target : null;
				_removingProperty = _targetProperty;
			}

			try
			{
				// As BindingExpression.Unapply does: a relative-source binding's ParentSet/BindingContextChanged handlers on
				// the ancestor chain would otherwise outlive the binding. They are removed before user code in event accessors
				// or cancellation callbacks runs, which can apply the binding to another target.
				ClearAncestryChangeSubscriptions();
				CancelPendingValue();
				if (version != _version)
					return;

				var exception = _subscriptions?.Clear();

				_cachedMode = BindingMode.Default;
				_hasDefaultValue = false;
				_cachedDefaultValue = null;
				_skipConvert = false;
				_lastReportedSourceType = null;

#if (!DO_NOT_CHECK_FOR_BINDING_REUSE)
				_weakSource.SetTarget(null);
				_weakTarget.SetTarget(null);
#endif

				// User code in an event accessor applied the binding again while it was unapplied.
				if (_subscriptions is { } subscriptions && Settle(subscriptions) is { } settleException)
					exception ??= settleException;

				// The binding is unapplied even when an event accessor threw. The next unapply or walk retries the removal.
				if (exception != null)
				{
					if (RuntimeFeature.EnableMauiDiagnostics)
						BindingDiagnostics.SendBindingFailure(this, "Binding", $"Exception thrown while removing a property change handler: {exception.Message}");
				}
				else if (!fromBindingContextChanged && version == _version)
					_subscriptions?.Release();
			}
			finally
			{
				_removingTarget = removingTarget;
				_removingProperty = removingProperty;
			}
		}

		// Reads the source and updates the target, or reads the target and updates the source. Only the parts that read and
		// write the source are in TypedBinding<TSource, TProperty>, which calls the methods below for the rest.
		internal abstract void ApplyCore(object sourceObject, BindableObject target, BindableProperty property, bool fromTarget, SetterSpecificity specificity, bool skipWalk = false);

		internal virtual bool IsAsync => false;

		internal virtual void ValidateMode(BindingMode mode) { }

		internal virtual void CancelPendingValue() { }

		// The part of an apply before the path is read. Returns the mode of the binding, or BindingMode.Default when the apply
		// stops. pathException is the exception that an event accessor threw while the path of a previous source was released.
		private protected BindingMode BeginApply(object sourceObject, bool isTSource, BindableProperty property, bool fromTarget, int version, out Exception pathException)
		{
			pathException = null;
			if (isTSource || sourceObject is null)
			{
				_lastReportedSourceType = null;
			}
			else
			{
				ReportSourceTypeMismatch(sourceObject);
				if (version != _version)
					return BindingMode.Default;
			}

			// Use cached mode if available, otherwise compute and cache it
			var mode = _cachedMode;
			if (mode == BindingMode.Default)
			{
				mode = this.GetRealizedMode(property);
				_cachedMode = mode;
			}

			// The subscriptions of a previous source must not keep applying a null or mismatched source.
			if (!isTSource && _subscriptions is { } previous)
			{
				pathException = ClearSubscriptions(previous);
				if (version != _version)
					return BindingMode.Default;
			}

			if ((mode == BindingMode.OneWay || mode == BindingMode.OneTime) && fromTarget)
				return BindingMode.Default;

			return mode;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		private protected TypedBindingSubscriptions CreateSubscriptions() =>
			_subscriptions = new TypedBindingSubscriptions(_listenerCount, this);

		// Completes a walk of the path that TryBeginWalk started, when it returned true, and the applies and unapplies that
		// user code requested while an event accessor ran. Returns the first exception of the walk.
		private protected Exception CompleteWalk(TypedBindingSubscriptions subscriptions, bool walked, in TypedBindingListeners listeners, Exception pathException)
		{
			if (walked)
			{
				// Releases the rest of the path, also when the walk threw.
				subscriptions.EndWalk(listeners.Walk, listeners.Position);

				// An event accessor that threw doesn't stop the walk, and its position is retried by the next walk.
				if (subscriptions.TakeFailure() is { } failure)
					pathException ??= failure;
			}

			// User code in an event accessor applied or unapplied the binding while the path was walked.
			if (Settle(subscriptions) is { } settleException)
				pathException ??= settleException;

			return pathException;
		}

		// The part of an apply after the source was read: updates the target with the value that the getter returned, or the
		// fallback or default value.
		private protected void UpdateTarget(object value, bool isSubstitute, Exception pathException, object sourceObject, BindableObject target, BindableProperty property, SetterSpecificity specificity, int version, int refresh, bool suppressBindingWriteBack = false, PendingTargetWrite pendingWrite = default)
		{
			if (pathException != null)
				ReportPathException(pathException, sourceObject, target, property);

			// The converter returned Binding.DoNothing: don't update the target
			if (ReferenceEquals(value, MultiBinding.DoNothing))
				return;

			// Skip TryConvert when types match and no converter
			if (!_skipConvert && !BindingExpressionHelper.TryConvert(ref value, property, property.ReturnType, true))
			{
				if (RuntimeFeature.EnableMauiDiagnostics)
					BindingDiagnostics.SendBindingFailure(this, sourceObject, target, property, "Binding", BindingExpression.CannotConvertTypeErrorMessage, value, property.ReturnType);
				return;
			}

			// User code in the getter, the converter or a diagnostic handler applied the binding again.
			if (version != _version || refresh != _refresh)
				return;

			var flags = BindableObject.SetValuePrivateFlags.Converted;
			if (suppressBindingWriteBack)
				flags |= BindableObject.SetValuePrivateFlags.SuppressBindingWriteBack;

			var coercibleBinding = !suppressBindingWriteBack && !isSubstitute && _cachedMode == BindingMode.TwoWay && property.CoercesValues ? this : null;
			if (coercibleBinding is not null && target.GetContext(property) is { } context &&
				target.BeginCoercibleBindingWrite(context, out var original))
			{
				// Validated here, so that a value that validation rejects isn't mistaken for a coerced one.
				if (!target.ValidateValue(property, value))
					return;

				target.SetValueCore(property, value, SetValueFlags.ClearDynamicResource, flags | BindableObject.SetValuePrivateFlags.Validated, specificity);
				// User code in a coercion callback can apply the binding again.
				if (version == _version && refresh == _refresh)
					target.EndCoercibleBindingWrite(context, this, specificity, original, value);
				return;
			}

			target.SetValueCore(property, value, SetValueFlags.ClearDynamicResource, flags, specificity, refreshOnQueue: coercibleBinding, pendingWrite: pendingWrite);
		}

		// The part of an update of the source before the setter runs: converts the value of the target to the type of the
		// source property. Returns false when the source isn't updated.
		private protected bool TryGetValueForSource(object sourceObject, BindableObject target, BindableProperty property, Type sourcePropertyType, int version, out object value)
		{
			try
			{
				value = GetTargetValue(target.GetValue(property), sourcePropertyType);
			}
			catch (Exception ex) when (ReportException(ex, BindingExpression.ConverterExceptionErrorMessage, sourceObject, target, property))
			{
				throw;
			}

			// The converter returned Binding.DoNothing: don't update the source
			if (ReferenceEquals(value, MultiBinding.DoNothing))
				return false;

			if (!BindingExpressionHelper.TryConvert(ref value, property, sourcePropertyType, false))
			{
				if (RuntimeFeature.EnableMauiDiagnostics)
					BindingDiagnostics.SendBindingFailure(this, sourceObject, target, property, "Binding", BindingExpression.CannotConvertTypeErrorMessage, value, sourcePropertyType);
				return false;
			}

			// User code in a converter or a diagnostic handler applied the binding to another source or unapplied it.
			return version == _version;
		}

		// SubscribeToAncestryChanges, ClearAncestryChangeSubscriptions and
		// OnElementParentSet are used with RelativeSource ancestor-type bindings, to detect when
		// there has been an ancestry change requiring re-applying the binding, and to minimize
		// re-applications especially during visual tree building.
		internal void SubscribeToAncestryChanges(List<Element> chain, bool includeBindingContext, bool rootIsSource)
		{
			_ancestryChain ??= new RelativeSourceAncestryChain(OnElementParentSet, OnElementBindingContextChanged);
			_ancestryChain.Subscribe(chain, includeBindingContext, rootIsSource);
		}

		void ClearAncestryChangeSubscriptions()
			=> _ancestryChain?.Clear();

		void OnElementBindingContextChanged(object sender, EventArgs e)
		{
			if (!(sender is Element elem))
				return;

			BindableObject target = null;
			if (_weakTarget?.TryGetTarget(out target) != true)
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
			Apply(null, target, _targetProperty, false, SetterSpecificity.FromBinding);
		}

		void OnElementParentSet(object sender, EventArgs e)
		{
			if (!(sender is Element elem))
				return;

			BindableObject target = null;
			if (_weakTarget?.TryGetTarget(out target) != true)
				return;

			if (_ancestryChain is null)
				return;

			var relativeSource = Source as RelativeBindingSource;
			switch (_ancestryChain.OnParentSet(elem, relativeSource))
			{
				case RelativeSourceAncestryChain.ParentChange.Invalid:
					Unapply();
					break;
				case RelativeSourceAncestryChain.ParentChange.Truncated:
					// Force the binding expression to resolve to null
					// for now, until someone in the chain gets a new
					// non-null parent.
					_weakSource.SetTarget(null);
					var version = ++_version;
					CancelPendingValue();
					if (version == _version)
						ApplyCore(null, target, _targetProperty, false, _specificity);
					break;
				case RelativeSourceAncestryChain.ParentChange.Extended:
					ApplyRelativeSourceBinding(relativeSource, elem, target, _targetProperty, _specificity, ancestryAlreadyUpdated: true);
					break;
				default:
					Unapply();
					Apply(null, target, _targetProperty, false, _specificity);
					break;
			}
		}

		// Returns the exception that an event accessor threw.
		Exception ClearSubscriptions(TypedBindingSubscriptions subscriptions)
		{
			var exception = subscriptions.Clear();

			// User code in an event accessor applied the binding again.
			var settleException = Settle(subscriptions);
			return exception ?? settleException;
		}

		// Completes the applies and unapplies that user code requested while an event accessor ran. Returns the first exception
		// that they threw.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		Exception Settle(TypedBindingSubscriptions subscriptions) =>
			subscriptions.Settle() is { } exception ? OnSettleFailed(subscriptions, exception) : null;

		// A path that didn't settle is reported right away, also when a later apply that user code started supersedes the
		// apply or unapply that settled. A handler of the diagnostic can apply the binding to a source that settles. When it
		// starts the same cycle instead, the binding stops again without reporting it twice.
		[MethodImpl(MethodImplOptions.NoInlining)]
		Exception OnSettleFailed(TypedBindingSubscriptions subscriptions, Exception exception)
		{
			if (exception is not TypedBindingSubscriptions.NotSettledException notSettled)
				return exception;

			if (!subscriptions.ReportingNotSettled)
			{
				subscriptions.ReportingNotSettled = true;
				try
				{
					if (RuntimeFeature.EnableMauiDiagnostics)
						BindingDiagnostics.SendBindingFailure(this, "Binding", notSettled.Message);
				}
				finally
				{
					subscriptions.ReportingNotSettled = false;
				}
			}

			return notSettled.InnerException;
		}

		// A missing key or index of the path applies the fallback value without a diagnostic, as it does in a reflection
		// binding. A NullReferenceException is only a null object of the path when the handlers of the binding find one;
		// otherwise it comes from user code and is reported and thrown like any other exception.
		internal static bool IsPathException(Exception ex) =>
			ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is ArgumentOutOfRangeException;

		// The conversions of a binding with a converter, which ConverterBindingSlim shares. The converter takes the boxed value,
		// the type of the other side, the parameter and the current UI culture, as ConverterCulture defaults to it. Its result
		// is converted as BindingExpressionHelper.TryConvert converts it. A result of Binding.DoNothing, or one that can't be
		// converted, which is reported, doesn't update the other side. An exception of the converter is reported and rethrown.

		/// <summary>Converts a value of the source to the type of the target property.</summary>
		/// <returns><see langword="false"/> when the target isn't updated.</returns>
		internal static bool TryConvertToTarget<TValue, TProperty>(IValueConverter converter, object parameter, TValue value,
			object source, BindableObject target, BindableProperty property, out TProperty result)
		{
			object converted = value;
			if (converter is not null)
			{
				try
				{
					converted = converter.Convert(converted, property.ReturnType, parameter, CultureInfo.CurrentUICulture);
				}
				catch (Exception ex)
				{
					ReportConverterException(ex, source, target, property);
					throw;
				}
			}

			return TryCast(converted, property, property.ReturnType, toTarget: true, source, target, out result);
		}

		/// <summary>Converts a value of the target property back to the type of the source.</summary>
		/// <returns><see langword="false"/> when the source isn't updated.</returns>
		internal static bool TryConvertToSource<TProperty, TValue>(IValueConverter converter, object parameter, TProperty value,
			object source, BindableObject target, BindableProperty property, out TValue result)
		{
			object converted = value;
			if (converter is not null)
			{
				try
				{
					converted = converter.ConvertBack(converted, typeof(TValue), parameter, CultureInfo.CurrentUICulture);
				}
				catch (Exception ex)
				{
					ReportConverterException(ex, source, target, property);
					throw;
				}
			}

			return TryCast(converted, property, typeof(TValue), toTarget: false, source, target, out result);
		}

		static bool TryCast<T>(object value, BindableProperty property, Type type, bool toTarget, object source, BindableObject target, out T result)
		{
			result = default;
			if (ReferenceEquals(value, MultiBinding.DoNothing))
				return false;

			// A value of the type needs no conversion.
			if (value is not T || value.GetType() != type)
			{
				var original = value;
				if (!BindingExpressionHelper.TryConvert(ref value, property, type, toTarget))
				{
					if (RuntimeFeature.EnableMauiDiagnostics)
						BindingDiagnostics.SendBindingFailure(null, source, target, property, "Binding", BindingExpression.CannotConvertTypeErrorMessage, original, type);
					return false;
				}
			}

			// The conversion accepts null for a reference or nullable type.
			result = (T)value;
			return true;
		}

		static void ReportConverterException(Exception exception, object source, BindableObject target, BindableProperty property)
		{
			if (RuntimeFeature.EnableMauiDiagnostics)
				BindingDiagnostics.SendBindingFailure(null, source, target, property, "Binding", BindingExpression.ConverterExceptionErrorMessage, exception.Message);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		private protected void ReportPathException(Exception ex, object sourceObject, BindableObject target, BindableProperty property)
		{
			if (!IsPathException(ex) && !(ex is NullReferenceException && SwallowCompiledBindingExceptions))
				ReportException(ex, BindingExpression.GetterExceptionErrorMessage, sourceObject, target, property);
		}

		// An exception filter that reports an exception thrown by user code and lets it propagate unchanged.
		[MethodImpl(MethodImplOptions.NoInlining)]
		private protected bool ReportException(Exception ex, string message, object sourceObject, BindableObject target, BindableProperty property)
		{
			if (RuntimeFeature.EnableMauiDiagnostics)
				BindingDiagnostics.SendBindingFailure(this, sourceObject, target, property, "Binding", message, ex.Message);
			return false;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		void ReportSourceTypeMismatch(object sourceObject)
		{
			var sourceType = sourceObject.GetType();
			if (_lastReportedSourceType != sourceType)
			{
				_lastReportedSourceType = sourceType;
				if (RuntimeFeature.EnableMauiDiagnostics)
					BindingDiagnostics.SendBindingFailure(this, "Binding", $"Mismatch between the specified x:DataType ({SourceType}) and the current binding context ({sourceType}).");
			}
		}

		// valueType is the type that the getter returns.
		[MethodImpl(MethodImplOptions.NoInlining)]
		private protected object CacheDefaultValue(BindableObject target, BindableProperty property, Type valueType)
		{
			var value = property.GetDefaultValue(target);
			_cachedDefaultValue = value;
			_skipConvert = valueType == property.ReturnType && Converter == null;
			_hasDefaultValue = true;
			return value;
		}

		void TypedBindingSubscriptions.IOwner.OnSourceChanged()
		{
			var subscriptions = _subscriptions;
			if (!subscriptions.IsActive || !_weakTarget.TryGetTarget(out var target) || !_weakSource.TryGetTarget(out var source) || source == null)
				return;

			// A path without intermediate objects would subscribe to the same source again.
			var skipWalk = _singleListenerSubscriber && subscriptions.IsListeningOnlyTo(source);
			ApplyCore(source, target, _targetProperty, false, _specificity, skipWalk);
		}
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
				listenerCount: 1,
				subscriber: (TSource source, ref TypedBindingListeners listeners) => listeners.Listen(source, propertyName))
			{
				Converter = converter,
				ConverterParameter = converterParameter,
				Mode = mode,
				Source = source,
			};
		}
	}

	// Only the code that reads and writes the source is here. The runtime compiles it for every value type that TProperty is,
	// so TypedBindingBase has the rest.
	[EditorBrowsable(EditorBrowsableState.Never)]
	public sealed class TypedBinding<TSource, TProperty> : TypedBindingBase
	{
#nullable enable
		/// <summary>Gets the setter marker used by generated bindings to a read-only source.</summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static Action<TSource, TProperty> ReadOnlySetter => ReadOnlySetterCache.Value;

		static class ReadOnlySetterCache
		{
			internal static readonly Action<TSource, TProperty> Value =
				static (_, _) => throw new InvalidOperationException(BindingExpression.ReadOnlySourceErrorMessage);
		}
#nullable disable

		readonly Func<TSource, (TProperty value, bool success)> _getter;
		readonly Action<TSource, TProperty> _setter;
		readonly Tuple<Func<TSource, object>, string>[] _handlers;
		readonly TypedBindingSubscriber<TSource> _subscriber;
		readonly Func<TSource, CancellationToken, Task<TProperty>> _asyncGetter;
		readonly Func<TSource, AsyncBindingContext, CancellationToken, Task<TProperty>> _contextGetter;
		readonly Func<TSource, TProperty, CancellationToken, Task> _asyncSetter;
		readonly int _asyncListenerCount;
		AsyncBindingOperation<TProperty> _pendingValue;
		AsyncBindingOperation<TProperty> _pendingSetter;
		AsyncBindingContext.OwnerCleanup _contextCleanup;
		int _write;

		/// <summary>Creates an asynchronous binding whose getter tracks dependencies across awaits.</summary>
		/// <param name="asyncGetter">Evaluates the entire expression with a fresh context and cancellation token.</param>
		/// <param name="listenerCount">The initial capacity for observed dependencies.</param>
		/// <param name="subscriber">Reports synchronously observed source dependencies, or null.</param>
		/// <param name="asyncSetter">Writes a target edit. A newer edit, source replacement, or removal cancels the previous write.</param>
		public TypedBinding(Func<TSource, AsyncBindingContext, CancellationToken, Task<TProperty>> asyncGetter, int listenerCount, TypedBindingSubscriber<TSource> subscriber, Func<TSource, TProperty, CancellationToken, Task> asyncSetter = null)
			: this(static _ => (default, false), null, listenerCount, subscriber)
		{
			_contextGetter = asyncGetter ?? throw new ArgumentNullException(nameof(asyncGetter));
			_asyncSetter = asyncSetter;
			_asyncListenerCount = listenerCount;
		}

		/// <summary>Creates a synchronous binding with a cancellation-aware asynchronous source update.</summary>
		/// <param name="getter">Reads the source value.</param>
		/// <param name="listenerCount">The number of synchronously observed source dependencies.</param>
		/// <param name="subscriber">Reports the observed objects and properties, or null.</param>
		/// <param name="asyncSetter">Writes a target edit. A newer edit, source replacement, or removal cancels the previous write.</param>
		public TypedBinding(Func<TSource, (TProperty value, bool success)> getter, int listenerCount, TypedBindingSubscriber<TSource> subscriber, Func<TSource, TProperty, CancellationToken, Task> asyncSetter)
			: this(getter, null, listenerCount, subscriber)
		{
			_asyncSetter = asyncSetter ?? throw new ArgumentNullException(nameof(asyncSetter));
		}

		/// <summary>Creates a one-way binding to an asynchronous leaf value.</summary>
		/// <param name="asyncGetter">Starts the operation. Cancellation is requested when its value is superseded or the binding is removed.</param>
		/// <param name="listenerCount">The maximum number of observed objects in the source path.</param>
		/// <param name="subscriber">Reports the observed objects and properties.</param>
		public TypedBinding(Func<TSource, CancellationToken, Task<TProperty>> asyncGetter, int listenerCount, TypedBindingSubscriber<TSource> subscriber)
			: this(static _ => (default, false), null, listenerCount, subscriber)
		{
			_asyncGetter = asyncGetter ?? throw new ArgumentNullException(nameof(asyncGetter));
			Mode = BindingMode.OneWay;
		}

		// Created with the handlers constructor without handlers: nothing describes the path that the getter reads.
		readonly bool _undescribedPath;

		/// <summary>Creates a binding that observes the objects returned by <paramref name="handlers"/>.</summary>
		/// <param name="getter">Reads the value of the binding path.</param>
		/// <param name="setter">Writes the value of the binding path, or <see langword="null"/> when the path is read-only.</param>
		/// <param name="handlers">
		/// For every observed property, a function that returns the object that owns it, and the name of the property.
		/// The objects are read in order, and a <see langword="null"/> object ends the path.
		/// </param>
		/// <remarks>
		/// When <paramref name="getter"/> or <paramref name="setter"/> throws a <see cref="NullReferenceException"/> and a
		/// handler returns <see langword="null"/>, the path has a <see langword="null"/> object. When
		/// <paramref name="handlers"/> contains no non-null entries, the path is undescribed and the exception is
		/// treated as an unavailable path for compatibility. In either case, the binding applies the fallback value, or
		/// doesn't update the source, without reporting it. Other exceptions are reported and thrown by default. Set the
		/// <c>Microsoft.Maui.Controls.SwallowCompiledBindingExceptions</c> AppContext switch to restore the previous handling.
		/// </remarks>
		public TypedBinding(Func<TSource, (TProperty value, bool success)> getter, Action<TSource, TProperty> setter, Tuple<Func<TSource, object>, string>[] handlers)
			: base(handlers?.Length ?? 0, singleListenerSubscriber: false)
		{
			_getter = getter ?? throw new ArgumentNullException(nameof(getter));
			_setter = setter;

			if (handlers is null or { Length: 0 })
			{
				_undescribedPath = true;
				return;
			}

			_handlers = new Tuple<Func<TSource, object>, string>[handlers.Length];
			Array.Copy(handlers, _handlers, handlers.Length);
		}

		/// <summary>Creates a binding whose observed objects and properties are reported by <paramref name="subscriber"/>.</summary>
		/// <param name="getter">
		/// Reads the value of the binding path. It returns <see langword="false"/> for success when an object of the path is
		/// <see langword="null"/>: every exception it throws is reported and thrown.
		/// </param>
		/// <param name="setter">
		/// Writes the value of the binding path, or <see langword="null"/> when the path is read-only. It doesn't write when an
		/// object of the path is <see langword="null"/>: every exception it throws is reported and thrown.
		/// </param>
		/// <param name="listenerCount">
		/// The number of objects in the path that <paramref name="subscriber"/> reads, counting the source, which is the most
		/// times it calls <see cref="TypedBindingListeners.Listen{T}(T, string)"/>. When it is 1 and the subscriber observes
		/// the source itself, notifications from the source don't run <paramref name="subscriber"/> again.
		/// </param>
		/// <param name="subscriber">Reports the observed objects and properties, or <see langword="null"/> when the binding doesn't observe changes.</param>
		/// <remarks>
		/// A read-only setter generated by an older version of .NET MAUI is indistinguishable from an ordinary delegate
		/// that throws. When a TwoWay or OneWayToSource binding from such a binary attempts a write, its exception is
		/// reported and thrown by default. Rebuild the library with the current generator to restore diagnostic-only
		/// handling for read-only setters, or enable the app-wide <c>Microsoft.Maui.Controls.SwallowCompiledBindingExceptions</c>
		/// AppContext switch to restore the previous handling for all compiled binding exceptions.
		/// </remarks>
		public TypedBinding(Func<TSource, (TProperty value, bool success)> getter, Action<TSource, TProperty> setter, int listenerCount, TypedBindingSubscriber<TSource> subscriber)
			: base(listenerCount, singleListenerSubscriber: listenerCount == 1)
		{
			if (listenerCount < 0)
				throw new ArgumentOutOfRangeException(nameof(listenerCount));

			_getter = getter ?? throw new ArgumentNullException(nameof(getter));
			_setter = setter;
			_subscriber = subscriber;
		}

		TypedBinding(TypedBinding<TSource, TProperty> other)
			: base(other)
		{
			_getter = other._getter;
			_setter = other._setter;
			_handlers = other._handlers;
			_subscriber = other._subscriber;
			_undescribedPath = other._undescribedPath;
			_asyncGetter = other._asyncGetter;
			_contextGetter = other._contextGetter;
			_asyncSetter = other._asyncSetter;
			_asyncListenerCount = other._asyncListenerCount;
			UsesSourceBindingContext = other.UsesSourceBindingContext;
		}

		/// <summary>Indicates that generated write-back targets the explicit source's current binding context.</summary>
		public bool UsesSourceBindingContext { get; init; }

		private protected override Type SourceType => typeof(TSource);

		internal override bool IsAsync => _asyncGetter != null || _contextGetter != null;

		internal override BindingMode GetDefaultBindingMode(BindableProperty property)
			=> IsAsync && _asyncSetter == null ? BindingMode.OneWay : base.GetDefaultBindingMode(property);

		internal override void ValidateMode(BindingMode mode)
		{
			if (IsAsync && _asyncSetter == null && mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
				throw new InvalidOperationException("Asynchronous bindings without a setter support only OneWay and OneTime modes.");
		}

		internal override void CancelPendingValue()
		{
			_write++;
			var setter = _pendingSetter;
			ClearPendingSetter();
			CancelPendingGetter();
			if (setter?.Stop() is { } exception && RuntimeFeature.EnableMauiDiagnostics)
				BindingDiagnostics.SendBindingFailure(this, "Binding", $"Exception thrown while stopping an asynchronous setter: {exception.Message}");
		}

		void CancelPendingGetter()
		{
			var pending = _pendingValue;
			_pendingValue = null;
			if (_contextCleanup is { } cleanup)
				cleanup.Getter = null;
			if (pending?.Stop() is { } exception && RuntimeFeature.EnableMauiDiagnostics)
				BindingDiagnostics.SendBindingFailure(this, "Binding", $"Exception thrown while stopping an asynchronous binding: {exception.Message}");
		}

		internal override BindingBase Clone()
		{
			return new TypedBinding<TSource, TProperty>(this)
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

		// ApplyCore is as slim as it should be:
		// Setting  100000 values						: 17ms.
		// ApplyCore  100000 (w/o INPC, w/o unnapply)	: 20ms.
		internal override void ApplyCore(object sourceObject, BindableObject target, BindableProperty property, bool fromTarget, SetterSpecificity specificity, bool skipWalk = false)
		{
			if (_removingTarget is not null && ReferenceEquals(target, _removingTarget) && ReferenceEquals(property, _removingProperty))
				return;

			var version = _version;
			TSource source;
			bool isTSource;
			if (!typeof(TSource).IsValueType && sourceObject is not null && sourceObject.GetType() == typeof(TSource))
			{
				// The source usually has the exact type of x:DataType, which doesn't need the cast helper that shared generic
				// code calls.
				unsafe
				{
					// SAFETY: TSource is a reference type and sourceObject is non-null with runtime type exactly
					// TSource, so reinterpreting the object reference as TSource is identical to a checked cast.
					source = Unsafe.As<object, TSource>(ref sourceObject);
				}
				isTSource = true;
			}
			else if (sourceObject is TSource typedSource)
			{
				source = typedSource;
				isTSource = true;
			}
			else
			{
				source = default;
				isTSource = false;
			}

			var asyncValue = IsAsync;
			var mode = BeginApply(sourceObject, isTSource, property, fromTarget, version, out var pathException);
			if (mode == BindingMode.Default)
				return;

			if (asyncValue)
				ValidateMode(mode);

			var needsGetter = (mode == BindingMode.TwoWay && !fromTarget) || mode == BindingMode.OneWay || mode == BindingMode.OneTime;
			var refresh = needsGetter ? ++_refresh : _refresh;
			if (needsGetter)
			{
				// INPC raised by a pending setter refreshes the getter without cancelling that write.
				CancelPendingGetter();
				if (version != _version || refresh != _refresh)
					return;
			}

			// Walk the path on every Apply so that intermediate objects that changed are re-subscribed.
			// The walk is idempotent: a position keeps its subscription while it reports the same object,
			// so calling this repeatedly is safe.
			if (isTSource && !skipWalk && (mode == BindingMode.OneWay || mode == BindingMode.TwoWay) && (_subscriber != null || _handlers != null))
			{
				var subscriptions = _subscriptions ?? CreateSubscriptions();
				var walked = subscriptions.TryBeginWalk(out var listeners);
				if (walked)
				{
					try
					{
						if (_subscriber != null)
							_subscriber(source, ref listeners);
						else
							ListenToHandlers(source, ref listeners);
					}
					catch (Exception ex)
					{
						pathException = ex;
					}
				}

				pathException = CompleteWalk(subscriptions, walked, in listeners, pathException);
				if (version != _version)
					return;
			}

			if (needsGetter)
			{
				// A BindableProperty<TProperty> target with nothing to convert or format takes the value unboxed.
				// Async getters need the object path to start work; async setters need its target-update guard.
				if (isTSource && !asyncValue && _asyncSetter == null && Converter == null && FallbackValue == null && TargetNullValue == null && StringFormat == null
					&& property is BindableProperty<TProperty> typedProperty)
				{
					ApplyTyped(source, sourceObject, target, typedProperty, specificity, version, refresh, pathException);
					return;
				}

				// Use cached default value
				var value = FallbackValue ?? (_hasDefaultValue ? _cachedDefaultValue : CacheDefaultValue(target, property, typeof(TProperty)));
				bool isSubstitute = true;

				if (asyncValue)
				{
					var write = _write;
					UpdateTarget(value, true, pathException, sourceObject, target, property, specificity, version, refresh,
						suppressBindingWriteBack: _asyncSetter != null, pendingWrite: new(this, version, refresh));
					// A reentrant edit can invalidate this delivery before the first getter starts. Still
					// establish its dependencies, unless a newer getter has already taken ownership.
					if (isTSource && version == _version
						&& (refresh == _refresh || (_contextGetter != null && _pendingValue == null && write != _write)))
						StartPendingValue(source, sourceObject, target, property, specificity, version, refresh, mode == BindingMode.OneTime);
					return;
				}

				// The getter runs even when observing the path threw: it can return a value without reading the part that threw.
				// The getter usually reads the same path, so only its exception is reported and thrown.
				if (isTSource)
				{
					TProperty retval;
					bool success;
					try
					{
						(retval, success) = _getter(source);
					}
					catch (Exception ex)
					{
						try
						{
							throw;
						}
						catch (Exception) when (HandleGetterException(ex, source, sourceObject, target, property, ref pathException))
						{
							retval = default;
							success = false;
						}
					}

					if (success) //if the getter failed, return the FallbackValue
					{
						try
						{
							value = GetSourceValue(retval, property.ReturnType, out isSubstitute);
						}
						catch (Exception ex) when (SwallowCompiledBindingExceptions
							|| ReportException(ex, BindingExpression.ConverterExceptionErrorMessage, sourceObject, target, property))
						{
							if (!IsPathException(ex) && ex is not NullReferenceException)
								pathException = ex;
						}
					}
				}

				UpdateTarget(value, isSubstitute, pathException, sourceObject, target, property, specificity, version, refresh,
					suppressBindingWriteBack: _asyncSetter != null, pendingWrite: _asyncSetter != null ? new(this, version, refresh) : default);
				return;
			}

			if (pathException != null)
				ReportPathException(pathException, sourceObject, target, property);

			var needsSetter = (mode == BindingMode.TwoWay && fromTarget) || mode == BindingMode.OneWayToSource;
			if (needsSetter && (_setter != null || _asyncSetter != null) && isTSource)
				UpdateSource(source, sourceObject, target, property, version);
		}

		// Typed counterpart of the getter and UpdateTarget. The getter runs once: when it fails, the default value is
		// applied through the object path, as it would be without this shortcut.
		void ApplyTyped(TSource source, object sourceObject, BindableObject target, BindableProperty<TProperty> property, SetterSpecificity specificity, int version, int refresh, Exception pathException)
		{
			// The default is snapshotted on the first apply, before the getter runs, as the object path does.
			var defaultValue = _hasDefaultValue ? _cachedDefaultValue : CacheDefaultValue(target, property, typeof(TProperty));

			TProperty value;
			bool success;
			try
			{
				(value, success) = _getter(source);
			}
			catch (Exception ex)
			{
				try
				{
					throw;
				}
				catch (Exception) when (HandleGetterException(ex, source, sourceObject, target, property, ref pathException))
				{
					value = default;
					success = false;
				}
			}

			if (!success)
			{
				UpdateTarget(defaultValue, true, pathException, sourceObject, target, property, specificity, version, refresh);
				return;
			}

			if (pathException != null)
				ReportPathException(pathException, sourceObject, target, property);

			// The getter returned Binding.DoNothing: don't update the target.
			if (!typeof(TProperty).IsValueType && ReferenceEquals(value, MultiBinding.DoNothing))
				return;

			// User code in the getter or a diagnostic handler applied the binding again.
			if (version != _version || refresh != _refresh)
				return;

			var coercibleBinding = CachedMode == BindingMode.TwoWay && property.CoercesTypedValues ? this : null;
			if (coercibleBinding is not null && target.GetContext(property) is BindableObject.BindablePropertyContext<TProperty> context &&
				target.BeginCoercibleBindingWrite(context, out var original))
			{
				target.SetValueTyped(property, value, SetValueFlags.ClearDynamicResource, specificity);
				// User code in a coercion callback can apply the binding again.
				if (version == _version && refresh == _refresh)
					target.EndCoercibleBindingWrite(context, this, specificity, original, value);
				return;
			}

			target.SetValueTyped(property, value, SetValueFlags.ClearDynamicResource, specificity, refreshOnQueue: coercibleBinding);
		}

		void StartPendingValue(TSource source, object sourceObject, BindableObject target, BindableProperty property, SetterSpecificity specificity, int version, int refresh, bool oneTime)
		{
			if (TryStartPendingValue(source, sourceObject, target, property, specificity, version, refresh, oneTime, retryOnStartupChange: true)
				&& version == _version && refresh == _refresh)
			{
				refresh = ++_refresh;
				CancelPendingGetter();
				if (version == _version && refresh == _refresh)
					TryStartPendingValue(source, sourceObject, target, property, specificity, version, refresh, oneTime, retryOnStartupChange: false);
			}
		}

		bool TryStartPendingValue(TSource source, object sourceObject, BindableObject target, BindableProperty property, SetterSpecificity specificity, int version, int refresh, bool oneTime, bool retryOnStartupChange)
		{
			// Resolve on the applying thread, before starting work on a pool thread.
			var dispatcher = target.Dispatcher;
			var weakBinding = new WeakReference<TypedBinding<TSource, TProperty>>(this);
			var weakTarget = new WeakReference<BindableObject>(target);
			var weakSource = new WeakReference<object>(sourceObject);
			var pending = new AsyncBindingOperation<TProperty>(dispatcher, (operation, result, error) =>
			{
				if (operation.IsStopped || !weakBinding.TryGetTarget(out var binding)
					|| binding._version != version || binding._refresh != refresh
					|| !weakTarget.TryGetTarget(out var currentTarget))
					return;

				weakSource.TryGetTarget(out var currentSource);
				var value = binding.FallbackValue ?? (binding._hasDefaultValue ? binding._cachedDefaultValue : binding.CacheDefaultValue(currentTarget, property, typeof(TProperty)));
				bool isSubstitute = true;
				if (error == null)
				{
					try
					{
						value = binding.GetSourceValue(result, property.ReturnType, out isSubstitute);
					}
					catch (Exception ex)
					{
						error = ex;
					}
				}
				if (error != null && RuntimeFeature.EnableMauiDiagnostics)
					BindingDiagnostics.SendBindingFailure(binding, currentSource, currentTarget, property, "Binding", $"Exception thrown from asynchronous binding: {error.Message}");
				binding.UpdateTarget(value, isSubstitute, null, currentSource, currentTarget, property, specificity, version, refresh,
					suppressBindingWriteBack: binding._asyncSetter != null, pendingWrite: new(binding, version, refresh));
			});
			_pendingValue = pending;
			var startingThread = Environment.CurrentManagedThreadId;
			var startupChanged = false;
			if (_contextGetter != null)
			{
				pending.Context = new AsyncBindingContext(_asyncListenerCount, () => DispatchContextChange(null), error => DispatchContextChange(error), !oneTime);
				if (!oneTime)
					(_contextCleanup ??= new()).Getter = pending.Context;
			}

			void DispatchContextChange(Exception error)
			{
				if (error == null && Volatile.Read(ref startingThread) == Environment.CurrentManagedThreadId)
				{
					startupChanged = true;
					return;
				}

				dispatcher.DispatchIfRequired(() =>
				{
					if (!weakBinding.TryGetTarget(out var binding) || !weakTarget.TryGetTarget(out var currentTarget))
						return;
					weakSource.TryGetTarget(out var currentSource);
					if (error != null)
					{
						if (RuntimeFeature.EnableMauiDiagnostics)
							BindingDiagnostics.SendBindingFailure(binding, currentSource, currentTarget, property, "Binding", $"Exception thrown while observing an asynchronous binding: {error.Message}");
					}
					else if (!pending.IsStopped && binding._version == version
						&& ReferenceEquals(binding._pendingValue, pending) && currentSource != null)
						binding.ApplyCore(currentSource, currentTarget, property, false, specificity);
				});
			}
			Task<TProperty> task = null;
			Exception failure = null;
			try
			{
				if (_contextGetter != null)
					task = _contextGetter(source, pending.Context, pending.Token);
				else if (_asyncGetter != null)
					task = _asyncGetter(source, pending.Token);
			}
			catch (Exception ex) when (IsPathException(ex))
			{
				pending.Complete();
			}
			catch (Exception ex)
			{
				failure = ex;
			}
			finally
			{
				Volatile.Write(ref startingThread, 0);
			}

			// Retry once after the getter returns; getters that always notify must not restart indefinitely.
			if (retryOnStartupChange && startupChanged && version == _version && refresh == _refresh)
			{
				// Invalidate delivery before observing the discarded task, including faults arriving later.
				pending.Complete();
				pending.Observe(task);
				return true;
			}
			if (failure != null)
				pending.Fail(failure);

			try
			{
				pending.Observe(task);
			}
			catch (Exception ex)
			{
				if (!pending.IsStopped)
					pending.Fail(ex);
				else if (RuntimeFeature.EnableMauiDiagnostics)
					BindingDiagnostics.SendBindingFailure(this, "Binding", $"Exception thrown while starting an asynchronous binding: {ex.Message}");
			}
			return false;
		}

		// Only TwoWay and OneWayToSource bindings write to the source, so the other bindings don't compile it.
		[MethodImpl(MethodImplOptions.NoInlining)]
		void UpdateSource(TSource source, object sourceObject, BindableObject target, BindableProperty property, int version)
		{
			var write = ++_write;
			if (_asyncSetter != null && !SupersedePendingWrite(sourceObject, target, property, version, write))
				return;

			TProperty sourceValue;
			if (Converter == null && property is BindableProperty<TProperty> typedProperty)
			{
				// The target already stores TProperty, so it is passed to the setter unboxed.
				sourceValue = target.GetValue(typedProperty);

				// The target holds Binding.DoNothing: don't update the source.
				if (!typeof(TProperty).IsValueType && ReferenceEquals(sourceValue, MultiBinding.DoNothing))
					return;

				// A diagnostic handler applied the binding to another source or unapplied it.
				if (version != _version)
					return;
			}
			else
			{
				if (!TryGetValueForSource(sourceObject, target, property, typeof(TProperty), version, out var value))
					return;

				sourceValue = (TProperty)value;
			}

			if (write != _write)
				return;

			if (_asyncSetter != null)
			{
				StartPendingSetter(source, sourceValue, sourceObject, target, property, version, write);
				return;
			}

			try
			{
				_setter(source, sourceValue);
			}
			catch (Exception ex)
			{
				try
				{
					throw;
				}
				catch (Exception) when (HandleSetterException(ex, source, sourceObject, target, property))
				{
					// An unavailable path does not update the source.
				}
			}
		}

		// Run filters after the original invocation has unwound, while still preserving the accessor
		// exception if a diagnostic subscriber fails.
		[MethodImpl(MethodImplOptions.NoInlining)]
		bool HandleSetterException(Exception ex, TSource source, object sourceObject, BindableObject target, BindableProperty property)
		{
			var swallow = SwallowCompiledBindingExceptions;
			if (IsPathException(ex) || (ex is NullReferenceException && (swallow || IsNullObjectOfPath(ex, source))))
				return true;

			// Pre-marker generators supplied an ordinary delegate, indistinguishable from user code.
			// Keep the old behavior for those binaries only when the compatibility switch is enabled.
			return ReportException(ex, BindingExpression.SetterExceptionErrorMessage, sourceObject, target, property)
				|| swallow || ReferenceEquals(_setter, ReadOnlySetter);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		bool HandleGetterException(Exception ex, TSource source, object sourceObject, BindableObject target, BindableProperty property, ref Exception pathException)
		{
			if (IsPathException(ex))
				return true;

			if (SwallowCompiledBindingExceptions)
			{
				if (ex is not NullReferenceException)
					pathException = ex;
				return true;
			}

			if (IsNullObjectOfPath(ex, source))
				return true;

			return ReportException(ex, BindingExpression.GetterExceptionErrorMessage, sourceObject, target, property);
		}

		// The generated getters and setters check the objects of the path, but hand-written ones, and those of libraries built
		// with older versions of the generators, which also describe the path with handlers, can dereference a null object
		// of the path. When a handler returns null, the NullReferenceException comes from the null object of the path, which
		// applies the fallback value without a diagnostic as it always did. Otherwise user code threw it. A hand-written binding
		// without handlers doesn't describe its path, so its NullReferenceException is a null object of the path, as before.
		[MethodImpl(MethodImplOptions.NoInlining)]
		bool IsNullObjectOfPath(Exception ex, TSource source)
		{
			if (ex is not NullReferenceException)
				return false;

			if (_handlers is not { } handlers)
				return _undescribedPath;

			bool described = false;
			foreach (var handler in handlers)
			{
				if (handler == null)
					continue;

				described = true;
				object part;
				try
				{
					part = handler.Item1(source);
				}
				catch (Exception)
				{
					// The handlers read the objects in order, so a handler only throws when user code throws.
					return false;
				}

				if (part == null)
					return true;
			}

			return !described;
		}

		void ReportSetterException(Exception ex, object sourceObject, BindableObject target, BindableProperty property)
			=> ReportException(ex, BindingExpression.SetterExceptionErrorMessage, sourceObject, target, property);

		bool SupersedePendingWrite(object sourceObject, BindableObject target, BindableProperty property, int version, int write)
		{
			var previous = _pendingSetter;
			ClearPendingSetter();
			if (previous?.Stop() is { } cancellationError)
				ReportSetterException(cancellationError, sourceObject, target, property);
			if (version != _version || write != _write)
				return false;

			++_refresh;
			// Invalidate the previous result without detaching dependencies that can report source changes during the write.
			if (_pendingValue?.Context == null)
				CancelPendingGetter();
			return version == _version && write == _write;
		}

		void ClearPendingSetter()
		{
			_pendingSetter = null;
			if (_contextCleanup is { } cleanup)
				cleanup.Setter = null;
		}

		void StartPendingSetter(TSource source, TProperty value, object sourceObject, BindableObject target, BindableProperty property, int version, int write)
		{
			var weakBinding = new WeakReference<TypedBinding<TSource, TProperty>>(this);
			var weakTarget = new WeakReference<BindableObject>(target);
			var weakSource = new WeakReference<object>(sourceObject);
			var dispatcher = target.Dispatcher;
			var pending = new AsyncBindingOperation<TProperty>(dispatcher, (operation, _, error) =>
			{
				if (operation.IsStopped || !weakBinding.TryGetTarget(out var binding)
					|| binding._version != version || binding._write != write || !ReferenceEquals(binding._pendingSetter, operation)
					|| !weakTarget.TryGetTarget(out var currentTarget))
					return;
				binding.ClearPendingSetter();
				weakSource.TryGetTarget(out var currentSource);
				if (operation.Context?.Stop() is { } detachError)
					binding.ReportSetterException(detachError, currentSource, currentTarget, property);
				if (binding._version != version || binding._write != write)
					return;
				if (error != null)
					binding.ReportSetterException(error, currentSource, currentTarget, property);
				else if (currentSource != null && binding.GetRealizedMode(property) == BindingMode.TwoWay)
					binding.Apply();
			});
			_pendingSetter = pending;
			if (UsesSourceBindingContext && sourceObject is BindableObject owner)
			{
				var projectedSource = new WeakReference<object>(owner.BindingContext);
				pending.Context = new AsyncBindingContext(1, () =>
				{
					if (weakSource.TryGetTarget(out var currentSource) && currentSource is BindableObject currentOwner
						&& projectedSource.TryGetTarget(out var previous)
						&& ReferenceEquals(currentOwner.BindingContext, previous))
						return;

					dispatcher.DispatchIfRequired(() =>
					{
						if (!weakBinding.TryGetTarget(out var binding) || !weakTarget.TryGetTarget(out var currentTarget)
							|| !ReferenceEquals(binding._pendingSetter, pending))
							return;
						binding.ClearPendingSetter();
						binding._write++;
						if (pending.Stop() is { } error)
							binding.ReportSetterException(error, currentSource, currentTarget, property);
					});
				}, error =>
				{
					if (weakBinding.TryGetTarget(out var binding) && weakTarget.TryGetTarget(out var currentTarget))
					{
						weakSource.TryGetTarget(out var currentSource);
						binding.ReportSetterException(error, currentSource, currentTarget, property);
					}
				}, observe: true);
				(_contextCleanup ??= new()).Setter = pending.Context;
				pending.Context.Listen(owner, nameof(BindableObject.BindingContext));
			}
			try
			{
				pending.Observe(_asyncSetter(source, value, pending.Token) ?? Task.CompletedTask);
			}
			catch (Exception ex)
			{
				pending.Fail(ex);
			}
		}

		// A handler is at the position of its index, also when it is null. The walk reaches the position of the first
		// handler that returns null or throws.
		void ListenToHandlers(TSource source, ref TypedBindingListeners listeners)
		{
			var handlers = _handlers;
			var subscriptions = listeners.Subscriptions;
			var walk = listeners.Walk;
			var position = 0;
			for (; position < handlers.Length; position++)
			{
				var handler = handlers[position];
				if (handler == null)
					continue;

				listeners.Position = position;
				var part = handler.Item1(source);
				if (part == null)
					break;

				subscriptions.Listen(walk, position, part, handler.Item2);
			}

			listeners.Position = position;
		}
	}
}
