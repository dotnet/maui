#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A binding that combines multiple source bindings into a single target value using an <see cref="IMultiValueConverter"/>.
	/// </summary>
	[ContentProperty(nameof(Bindings))]
	public sealed class MultiBinding : BindingBase
	{
		IMultiValueConverter _converter;
		CultureInfo _converterCulture;
		object _converterParameter;
		IList<BindingBase> _bindings;
		BindableProperty _targetProperty;
		WeakReference<BindableObject> _weakTarget;
		SetterSpecificity _specificity;
		ProxyElement _proxyObject;
		BindableProperty[] _bpProxies;
		bool _applying;

		/// <summary>
		/// Gets or sets the <see cref="IMultiValueConverter"/> used to combine the source values into a target value.
		/// </summary>
		public IMultiValueConverter Converter
		{
			get { return _converter; }
			set
			{
				ThrowIfApplied();
				_converter = value;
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

		internal override CultureInfo StringFormatCulture => _converter is null ? _converterCulture : null;

		/// <summary>
		/// Gets or sets an optional parameter to pass to the <see cref="Converter"/>.
		/// </summary>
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
		/// Gets or sets the collection of <see cref="BindingBase"/> objects whose values are combined by this multi-binding.
		/// </summary>
		public IList<BindingBase> Bindings
		{
			get => _bindings ?? (_bindings = new List<BindingBase>());
			set
			{
				ThrowIfApplied();
				_bindings = value;
			}
		}

		internal override BindingBase Clone()
		{
			var bindingsclone = new List<BindingBase>(Bindings.Count);
			foreach (var b in Bindings)
				bindingsclone.Add(b.Clone());

			var clone = new MultiBinding()
			{
				Converter = Converter,
				ConverterCulture = _converterCulture,
				ConverterParameter = ConverterParameter,
				Bindings = bindingsclone,
				FallbackValue = FallbackValue,
				Mode = Mode,
				TargetNullValue = TargetNullValue,
				StringFormat = StringFormat,
			};

			if (VisualDiagnostics.IsEnabled && VisualDiagnostics.GetSourceInfo(this) is SourceInfo info)
				VisualDiagnostics.RegisterSourceInfo(clone, info.SourceUri, info.LineNumber, info.LinePosition);

			return clone;
		}

		internal static readonly object DoNothing = new object(); // this object instance must be the same as Binding.DoNothing

		internal override void Apply(bool fromTarget) => Apply(fromTarget, BindableObject.SetValuePrivateFlags.Default);

		internal void Apply(bool fromTarget, BindableObject.SetValuePrivateFlags privateAttributes)
		{
			if (_applying)
				return;

			base.Apply(fromTarget);

			if (this.GetRealizedMode(_targetProperty) == BindingMode.OneTime)
				return;

			if (fromTarget && this.GetRealizedMode(_targetProperty) == BindingMode.OneWay)
				return;

			if (!fromTarget && this.GetRealizedMode(_targetProperty) == BindingMode.OneWayToSource)
				return;

			if (_weakTarget is null || !_weakTarget.TryGetTarget(out var targetObject))
				return;

			if (!fromTarget)
			{
				var value = GetSourceValue(GetValueArray(), _targetProperty.ReturnType);
				if (value != DoNothing)
				{
					_applying = true;
					if (!BindingExpressionHelper.TryConvert(ref value, _targetProperty, _targetProperty.ReturnType, true))
					{
						BindingDiagnostics.SendBindingFailure(this, null, targetObject, _targetProperty, "MultiBinding", BindingExpression.CannotConvertTypeErrorMessage, value, _targetProperty.ReturnType);
						return;
					}
					// ManualValueSetter specificity ensures TwoWay bindings continue updating after ConvertBack.
					// BindingContext is the exception: a ManualValueSetter value there would stop the inherited
					// binding context from flowing in (see BindableObject.SetInheritedBindingContext, #10792).
					var specificity = ReferenceEquals(_targetProperty, BindableObject.BindingContextProperty) ? _specificity : SetterSpecificity.ManualValueSetter;
					targetObject.SetValueCore(_targetProperty, value, SetValueFlags.ClearDynamicResource, BindableObject.SetValuePrivateFlags.Default | BindableObject.SetValuePrivateFlags.Converted, specificity: specificity);
					_applying = false;
				}
			}
			else
			{
				try
				{
					_applying = true;

					//https://docs.microsoft.com/en-us/dotnet/api/system.windows.data.imultivalueconverter.convertback?view=netframework-4.8#remarks
					if (!(GetTargetValue(targetObject.GetValue(_targetProperty), null) is object[] values)) //converter failed
						return;
					bool cacheOutput = IsPickerOutputAncestorIndexBinding(targetObject);
					var sourceFlags = privateAttributes & (BindableObject.SetValuePrivateFlags.SkipImplicitMultiBindingSourceUpdates |
						BindableObject.SetValuePrivateFlags.OnlyContextMultiBindingSourceUpdates);
					for (var i = 0; i < Math.Min(_bpProxies.Length, values.Length); i++)
					{
						if (ReferenceEquals(values[i], DoNothing) || ReferenceEquals(values[i], BindableProperty.UnsetValue))
							continue;
						if (cacheOutput && Bindings[i].HasOutgoingBindingContextSource(_proxyObject))
						{
							// The ancestor callback writes the cached selection after resolving the incoming owner.
							_proxyObject.SetValueCore(_bpProxies[i], values[i],
								SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource,
								BindableObject.SetValuePrivateFlags.SkipSourceUpdate, SetterSpecificity.ManualValueSetter);
						}
						else if (sourceFlags == BindableObject.SetValuePrivateFlags.Default)
							_proxyObject.SetValue(_bpProxies[i], values[i]);
						else if (sourceFlags == BindableObject.SetValuePrivateFlags.SkipImplicitMultiBindingSourceUpdates
							? !Bindings[i].HasOutgoingBindingContextSource(_proxyObject)
							: Bindings[i] is MultiBinding || ShouldReplayOutputChild(targetObject, Bindings[i]))
						{
							var setFlags = SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource;
							// A nested proxy may already cache this value from updating only its independent children.
							if (sourceFlags == BindableObject.SetValuePrivateFlags.OnlyContextMultiBindingSourceUpdates &&
								Bindings[i] is MultiBinding)
								setFlags |= SetValueFlags.RaiseOnEqual;
							_proxyObject.SetValueCore(_bpProxies[i], values[i],
								setFlags, sourceFlags, SetterSpecificity.ManualValueSetter);
						}
					}
				}
				finally
				{
					_applying = false;
				}

				static bool ShouldReplayOutputChild(BindableObject target, BindingBase child)
				{
					while (target is ProxyElement proxy)
						target = proxy.Parent;

					return target is Picker picker && picker.ShouldReplayOutputSelectionChild(child);
				}

			}
		}

		bool IsPickerOutputAncestorIndexBinding(BindableObject target, bool requireStandalone = true)
		{
			BindingBase binding = this;
			var property = _targetProperty;
			while (target is ProxyElement proxy)
			{
				property = proxy.TargetProperty;
				target = proxy.Parent;
				binding = target?.GetContext(property)?.Bindings.GetValue();
			}

			return target is Picker picker && property == Picker.SelectedIndexProperty &&
				picker.IsOutputAncestorIndexBinding(binding, requireStandalone);
		}

		internal override void Apply(object context, BindableObject targetObject, BindableProperty targetProperty, bool fromBindingContextChanged, SetterSpecificity specificity)
		{
			if (_bindings == null)
				throw new InvalidOperationException("Bindings is null");

			if (Converter == null && StringFormat == null)
				throw new InvalidOperationException("Cannot apply MultiBinding because both Converter and StringFormat are null.");

			base.Apply(context, targetObject, targetProperty, fromBindingContextChanged, specificity);

			BindableObject currentTarget = null;
			if (_weakTarget != null)
				_weakTarget.TryGetTarget(out currentTarget);
			if (!ReferenceEquals(currentTarget, targetObject))
			{
				_weakTarget = new WeakReference<BindableObject>(targetObject);
				_proxyObject = new ProxyElement(targetProperty) { Parent = targetObject as Element };
				_targetProperty = targetProperty;

				if (_bpProxies == null)
				{
					_bpProxies = new BindableProperty[Bindings.Count];
					_applying = true;
					var bindingMode = Mode == BindingMode.Default ? targetProperty.DefaultBindingMode : Mode;
					var relativeSourceTarget = targetObject as Element;
					if (targetObject is ProxyElement && IsPickerOutputAncestorIndexBinding(targetObject, requireStandalone: false))
					{
						// Keep the Picker in the ancestor search without adding intermediate proxy contexts.
						while (relativeSourceTarget is ProxyElement { Parent: ProxyElement parent })
							relativeSourceTarget = parent;
					}
					for (var i = 0; i < Bindings.Count; i++)
					{
						var binding = Bindings[i];
						binding.RelativeSourceTargetOverride = relativeSourceTarget;
						var bp = _bpProxies[i] = BindableProperty.Create($"mb-proxy{i}", typeof(object), typeof(MultiBinding), null, bindingMode, propertyChanged: OnBindingChanged);
						_proxyObject.SetBinding(bp, binding);
					}
					_applying = false;
				}
			}
			_specificity = specificity;

			if (ReferenceEquals(_targetProperty, BindableObject.BindingContextProperty))
			{
				// For a BindingContext target, prefer the inherited input over a possibly resolved context (#10792).
				// The target value is computed right below, so don't let each child binding update it on its own.
				// This is restricted to BindingContext: for other targets, child updates must keep flowing so that
				// a value previously written at ManualValueSetter specificity gets replaced by the new context's one.
				var wasApplying = _applying;
				_applying = true;
				try
				{
					_proxyObject.BindingContext = Context ?? context;
				}
				finally
				{
					_applying = wasApplying;
				}
			}
			else
			{
				_proxyObject.BindingContext = context;
			}

			if (this.GetRealizedMode(_targetProperty) == BindingMode.OneWayToSource)
				return;

			var value = GetSourceValue(GetValueArray(), _targetProperty.ReturnType);
			if (value != DoNothing)
			{
				_applying = true;
				if (!BindingExpressionHelper.TryConvert(ref value, _targetProperty, _targetProperty.ReturnType, true))
				{
					BindingDiagnostics.SendBindingFailure(this, context, targetObject, _targetProperty, "MultiBinding", BindingExpression.CannotConvertTypeErrorMessage, value, _targetProperty.ReturnType);
					return;
				}
				targetObject.SetValueCore(_targetProperty, value, SetValueFlags.ClearDynamicResource, BindableObject.SetValuePrivateFlags.Default | BindableObject.SetValuePrivateFlags.Converted, specificity);
				_applying = false;
			}
		}

		internal class ProxyElement(BindableProperty targetProperty) : Element
		{
			internal BindableProperty TargetProperty { get; } = targetProperty;
			internal bool RefreshTargetOnAncestorUpdate { get; set; }

			internal bool ShouldNotifyOnEqualAncestorUpdate(BindableProperty property, object value) =>
				RefreshTargetOnAncestorUpdate && Parent is Picker { IsRebindingSelection: false } &&
				Equals(GetValue(property), value);
		}

		internal void RefreshTargetOnNextAncestorUpdate()
		{
			if (_proxyObject is { } proxy)
				proxy.RefreshTargetOnAncestorUpdate = true;
		}

		internal void ReapplyOutgoingChildrenForBindingContextChange(bool refreshTarget = false, bool includeNested = false)
		{
			if (_applying || _bpProxies is not { } properties || _proxyObject is not { } proxyObject)
				return;

			// Don't run the converter with a mix of outgoing and incoming inputs.
			bool changed = false;
			_applying = true;
			try
			{
				for (var i = 0; i < properties.Length; i++)
				{
					if (!ReferenceEquals(proxyObject, _proxyObject))
						return;

					var property = properties[i];
					var context = proxyObject.GetContext(property);
					if (context?.Bindings.GetValue() is not { } binding)
						continue;
					if (includeNested && binding is MultiBinding nested)
					{
						nested.ReapplyOutgoingChildrenForBindingContextChange(includeNested: true);
						continue;
					}
					if (!binding.HasOutgoingBindingContextSource(proxyObject))
						continue;

					var previous = proxyObject.GetValue(property);
					var specificity = context.Bindings.GetSpecificity();
					binding.Unapply(fromBindingContextChanged: true);
					binding.Apply(proxyObject.BindingContext, proxyObject, property, fromBindingContextChanged: true, specificity);
					changed |= !Equals(previous, proxyObject.GetValue(property));
				}
			}
			finally
			{
				_applying = false;
			}

			if ((changed || refreshTarget) && ReferenceEquals(proxyObject, _proxyObject))
				Apply(fromTarget: false);
		}

		object[] GetValueArray()
		{
			var valuearray = new object[_bpProxies.Length];
			for (var i = 0; i < _bpProxies.Length; i++)
				valuearray[i] = _proxyObject.GetValue(_bpProxies[i]);
			return valuearray;
		}

		internal override object GetSourceValue(object value, Type targetPropertyType)
		{
			var valuearray = value as object[];
			if (valuearray != null && Converter != null)
				value = Converter.Convert(valuearray, targetPropertyType, ConverterParameter, ConverterCulture);

			if (valuearray != null && Converter == null && StringFormat != null && BindingBase.TryFormat(StringFormat, valuearray, StringFormatCulture, out var formatted))
				return formatted;

			if (ReferenceEquals(BindableProperty.UnsetValue, value))
				return FallbackValue;

			return base.GetSourceValue(value, targetPropertyType);
		}

		internal override object GetTargetValue(object value, Type sourcePropertyType)
		{
			if (Converter != null)
			{
				var values = GetValueArray();
				var types = new Type[_bpProxies.Length];
				for (var i = 0; i < _bpProxies.Length; i++)
					types[i] = values[i]?.GetType() ?? typeof(object);
				return Converter.ConvertBack(value, types, ConverterParameter, ConverterCulture);
			}

			return base.GetTargetValue(value, sourcePropertyType);
		}

		void OnBindingChanged(BindableObject bindable, object oldValue, object newValue)
		{
			if (!_applying)
			{
				if (_proxyObject is { RefreshTargetOnAncestorUpdate: true } proxy && ReferenceEquals(proxy, bindable))
					proxy.RefreshTargetOnAncestorUpdate = false;
				Apply(fromTarget: false);
			}
		}

		internal void RefreshBindingsFromContext()
		{
			if (_applying || _proxyObject is null || _bpProxies is null)
				return;

			var proxy = _proxyObject;
			var properties = _bpProxies;
			_applying = true;
			try
			{
				// Keep the cached proxy values of bindings that must not be reapplied.
				for (int i = 0; i < properties.Length; i++)
				{
					if (!ReferenceEquals(proxy, _proxyObject))
						return;

					proxy.RefreshBindingFromContext(properties[i]);
				}
			}
			finally
			{
				_applying = false;
			}

			if (ReferenceEquals(proxy, _proxyObject))
				Apply(fromTarget: false);
		}

		internal override void Unapply(bool fromBindingContextChanged = false)
		{
			if (!fromBindingContextChanged)
			{
				if (_bpProxies != null && _proxyObject != null)
					foreach (var proxybp in _bpProxies)
						_proxyObject.RemoveBinding(proxybp);

				_bpProxies = null;
				_proxyObject = null;
				_weakTarget = null;
			}

			base.Unapply(fromBindingContextChanged: fromBindingContextChanged);
		}
	}
}
