#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;

using static System.String;

namespace Microsoft.Maui.Controls.Internals
{
	internal interface IPlatformBindingListener : INotifyPropertyChanged
	{
		void Detach();
	}

	/// <summary>Internal API for Microsoft.Maui.Controls platform use.</summary>
	/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>	
	internal static class PlatformBindingHelpers
	{
		[RequiresUnreferencedCode(TrimmerConstants.StringPathBindingWarning, Url = TrimmerConstants.ExpressionBasedBindingsDocsUrl)]
		public static void SetBinding<TPlatformView>(TPlatformView target, string targetProperty, BindingBase bindingBase, string updateSourceEventName = null) where TPlatformView : class
		{
			var binding = bindingBase as Binding;
			//This will allow setting bindings from Xaml by reusing the MarkupExtension
			if (IsNullOrEmpty(updateSourceEventName) && binding != null && !IsNullOrEmpty(binding.UpdateSourceEventName))
				updateSourceEventName = binding.UpdateSourceEventName;
			INotifyPropertyChanged eventWrapper = null;
			if (!IsNullOrEmpty(updateSourceEventName))
				eventWrapper = new EventWrapper<TPlatformView>(target, targetProperty, updateSourceEventName);

			SetBinding(target, targetProperty, bindingBase, eventWrapper);
		}

		[RequiresUnreferencedCode(TrimmerConstants.StringPathBindingWarning, Url = TrimmerConstants.ExpressionBasedBindingsDocsUrl)]
		public static void SetBinding<TPlatformView>(TPlatformView target, string targetProperty, BindingBase bindingBase, INotifyPropertyChanged propertyChanged) where TPlatformView : class
		{
			if (target == null)
				throw new ArgumentNullException(nameof(target));
			if (IsNullOrEmpty(targetProperty))
				throw new ArgumentNullException(nameof(targetProperty));

			propertyChanged = propertyChanged ?? target as INotifyPropertyChanged;
			var binding = bindingBase as Binding;
			var proxy = BindableObjectProxy<TPlatformView>.BindableObjectProxies.GetValue(target, (TPlatformView key) => new BindableObjectProxy<TPlatformView>(key));
			BindableProperty bindableProperty;
			var isRebinding = proxy.StringBindings.TryGetValue(targetProperty, out var previousBinding);
			object currentNativeValue;
			BindableObjectProxy<TPlatformView>.NativeBindingDefaultValue defaultValue;
			try
			{
				currentNativeValue = isRebinding
					? target.GetType().GetProperty(targetProperty)?.GetMethod.Invoke(target, Array.Empty<object>())
					: null;
				if (isRebinding)
				{
					previousBinding.Detach();
					proxy.RemoveBinding(previousBinding.BindableProperty);
					bindableProperty = previousBinding.BindableProperty;
					defaultValue = previousBinding.DefaultValue;
					defaultValue.Value = currentNativeValue;
					proxy.StringBindings.Remove(targetProperty);

					// Reset only the proxy cache; property-change callbacks would write intermediate values to the native view.
					var context = proxy.GetContext(bindableProperty);
					context.Values = default;
					context.Values.SetValue(SetterSpecificity.DefaultValue, currentNativeValue);
				}
				else
				{
					var targetPropertyInfo = target.GetType().GetProperty(targetProperty);
					var propertyType = targetPropertyInfo?.PropertyType;
					var initialValue = targetPropertyInfo?.GetMethod.Invoke(target, Array.Empty<object>());
					defaultValue = new BindableObjectProxy<TPlatformView>.NativeBindingDefaultValue(initialValue);
					bindableProperty = CreateBindableProperty(targetProperty, propertyType, defaultValue);
				}
			}
			catch
			{
				DetachListener(propertyChanged);
				throw;
			}

			PropertyChangedEventHandler propertyChangedHandler = null;
			if (binding != null && binding.Mode != BindingMode.OneWay && propertyChanged != null)
			{
				// Native KVO does not retain its observers, so keep each listener alive with the binding proxy.
				propertyChangedHandler = (sender, e) =>
				{
					if (e.PropertyName != targetProperty)
						return;
					SetValueFromNative(sender as TPlatformView, targetProperty, bindableProperty);
				};
			}

			var registration = new BindableObjectProxy<TPlatformView>.NativeBindingRegistration(bindableProperty, propertyChanged, propertyChangedHandler, defaultValue);
			try
			{
				if (propertyChangedHandler != null)
					propertyChanged.PropertyChanged += propertyChangedHandler;

				if (!isRebinding && binding != null && binding.Mode != BindingMode.OneWay)
				{
					SetValueFromNative(target, targetProperty, bindableProperty);
				}

				proxy.SetBinding(bindableProperty, bindingBase);
				proxy.StringBindings[targetProperty] = registration;
			}
			catch
			{
				proxy.StringBindings.Remove(targetProperty);

				if (propertyChangedHandler != null)
				{
					try
					{
						propertyChanged.PropertyChanged -= propertyChangedHandler;
					}
					catch (Exception cleanupException)
					{
						MauiLogger<BindableObject>.Log(LogLevel.Error, cleanupException, "Failed to unsubscribe from native property changes after binding setup failed.");
					}
				}

				DetachListener(propertyChanged);

				try
				{
					proxy.RemoveBinding(bindableProperty);
				}
				catch (Exception cleanupException)
				{
					MauiLogger<BindableObject>.Log(LogLevel.Error, cleanupException, "Failed to remove native binding after binding setup failed.");
				}

				throw;
			}

			static BindableProperty CreateBindableProperty(string targetProperty, Type propertyType, BindableObjectProxy<TPlatformView>.NativeBindingDefaultValue defaultValue)
			{
				propertyType = propertyType ?? typeof(object);
				defaultValue.Value = defaultValue.Value ?? (propertyType.IsValueType ? Activator.CreateInstance(propertyType) : null);
				return BindableProperty.Create(
					targetProperty,
					propertyType,
					typeof(BindableObjectProxy<TPlatformView>),
					defaultValue: defaultValue.Value,
					defaultBindingMode: BindingMode.Default,
					propertyChanged: (bindable, oldValue, newValue) =>
					{
						TPlatformView platformView;
						if ((bindable as BindableObjectProxy<TPlatformView>).TargetReference.TryGetTarget(out platformView))
							SetPlatformValue(platformView, targetProperty, newValue);
					},
					defaultValueCreator: _ => defaultValue.Value
				);
			}

			static void SetPlatformValue(TPlatformView target, string targetProperty, object newValue)
			{
				var mi = target.GetType().GetProperty(targetProperty)?.SetMethod;
				if (mi == null)
					throw new InvalidOperationException(Format("Native Binding on {0}.{1} failed due to missing or inaccessible property", target.GetType(), targetProperty));
				mi.Invoke(target, new[] { newValue });
			}

			static void SetValueFromNative(TPlatformView target, string targetProperty, BindableProperty bindableProperty)
			{
				BindableObjectProxy<TPlatformView> proxy;
				if (!BindableObjectProxy<TPlatformView>.BindableObjectProxies.TryGetValue(target, out proxy))
					return;
				SetValueFromRenderer(proxy, bindableProperty, target.GetType().GetProperty(targetProperty)?.GetMethod.Invoke(target, Array.Empty<object>()));
			}

			static void SetValueFromRenderer(BindableObject bindable, BindableProperty property, object value)
			{
				bindable.SetValue(property, value);
			}

			static void DetachListener(INotifyPropertyChanged propertyChanged)
			{
				if (propertyChanged is not IPlatformBindingListener listener)
					return;

				try
				{
					listener.Detach();
				}
				catch (Exception cleanupException)
				{
					MauiLogger<BindableObject>.Log(LogLevel.Error, cleanupException, "Failed to detach native property listener after binding setup failed.");
				}
			}
		}

		public static void SetBinding<TPlatformView>(TPlatformView target, BindableProperty targetProperty, BindingBase binding) where TPlatformView : class
		{
			if (target == null)
				throw new ArgumentNullException(nameof(target));
			if (targetProperty == null)
				throw new ArgumentNullException(nameof(targetProperty));
			if (binding == null)
				throw new ArgumentNullException(nameof(binding));

			var proxy = BindableObjectProxy<TPlatformView>.BindableObjectProxies.GetValue(target, (TPlatformView key) => new BindableObjectProxy<TPlatformView>(key));
			proxy.BindingsBackpack.Add(new KeyValuePair<BindableProperty, BindingBase>(targetProperty, binding));
		}

		public static void SetValue<TPlatformView>(TPlatformView target, BindableProperty targetProperty, object value) where TPlatformView : class
		{
			if (target == null)
				throw new ArgumentNullException(nameof(target));
			if (targetProperty == null)
				throw new ArgumentNullException(nameof(targetProperty));

			var proxy = BindableObjectProxy<TPlatformView>.BindableObjectProxies.GetValue(target, (TPlatformView key) => new BindableObjectProxy<TPlatformView>(key));
			proxy.ValuesBackpack.Add(new KeyValuePair<BindableProperty, object>(targetProperty, value));
		}

		public static void SetBindingContext<TPlatformView>(TPlatformView target, object bindingContext, Func<TPlatformView, IEnumerable<TPlatformView>> getChild = null) where TPlatformView : class
		{
			if (target == null)
				throw new ArgumentNullException(nameof(target));

			var proxy = BindableObjectProxy<TPlatformView>.BindableObjectProxies.GetValue(target, (TPlatformView key) => new BindableObjectProxy<TPlatformView>(key));
			proxy.BindingContext = bindingContext;
			if (getChild == null)
				return;
			var children = getChild(target);
			if (children == null)
				return;
			foreach (var child in children)
				if (child != null)
					SetBindingContext(child, bindingContext, getChild);
		}

		public static void TransferBindablePropertiesToWrapper<TPlatformView, TPlatformWrapper>(TPlatformView platformView, TPlatformWrapper wrapper)
			where TPlatformView : class
			where TPlatformWrapper : View
		{
			BindableObjectProxy<TPlatformView> proxy;
			if (!BindableObjectProxy<TPlatformView>.BindableObjectProxies.TryGetValue(platformView, out proxy))
				return;
			proxy.TransferAttachedPropertiesTo(wrapper);
		}

		class EventWrapper<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicEvents)] TTarget> : IPlatformBindingListener where TTarget : class
		{
			readonly WeakReference<TTarget> _target;
			EventInfo _updateSourceEvent;
			Delegate _handlerDelegate;

			string TargetProperty { get; set; }

			public EventWrapper(TTarget target, string targetProperty, string updateSourceEventName)
			{
				_target = new WeakReference<TTarget>(target);
				TargetProperty = targetProperty;
				try
				{
					_updateSourceEvent = typeof(TTarget).GetRuntimeEvent(updateSourceEventName);
					_handlerDelegate = ((EventHandler)OnPropertyChanged).Method.CreateDelegate(_updateSourceEvent.EventHandlerType, this);
				}
				catch (Exception)
				{
					throw new ArgumentException(Format("No declared or accessible event {0} on {1}", updateSourceEventName, target.GetType()), nameof(updateSourceEventName));
				}
				if (_updateSourceEvent != null && _handlerDelegate != null)
					_updateSourceEvent.AddEventHandler(target, _handlerDelegate);
			}

			public void Detach()
			{
				if (_target.TryGetTarget(out var target) && _updateSourceEvent != null && _handlerDelegate != null)
				{
					_updateSourceEvent.RemoveEventHandler(target, _handlerDelegate);
				}

				PropertyChanged = null;
			}

			[Preserve]
			void OnPropertyChanged(object sender, EventArgs e)
			{
				PropertyChanged?.Invoke(sender, new PropertyChangedEventArgs(TargetProperty));
			}

			public event PropertyChangedEventHandler PropertyChanged;
		}

		//This needs to be internal for testing purposes
		internal class BindableObjectProxy<TPlatformView> : BindableObject where TPlatformView : class
		{
			public static ConditionalWeakTable<TPlatformView, BindableObjectProxy<TPlatformView>> BindableObjectProxies { get; } = new ConditionalWeakTable<TPlatformView, BindableObjectProxy<TPlatformView>>();
			public WeakReference<TPlatformView> TargetReference { get; set; }
			public IList<KeyValuePair<BindableProperty, BindingBase>> BindingsBackpack { get; } = new List<KeyValuePair<BindableProperty, BindingBase>>();
			public IList<KeyValuePair<BindableProperty, object>> ValuesBackpack { get; } = new List<KeyValuePair<BindableProperty, object>>();
			public Dictionary<string, NativeBindingRegistration> StringBindings { get; } = new Dictionary<string, NativeBindingRegistration>(StringComparer.Ordinal);

			public BindableObjectProxy(TPlatformView target)
			{
				TargetReference = new WeakReference<TPlatformView>(target);
			}

			public sealed class NativeBindingRegistration
			{
				readonly INotifyPropertyChanged _propertyChanged;
				readonly PropertyChangedEventHandler _propertyChangedHandler;

				public BindableProperty BindableProperty { get; }
				public NativeBindingDefaultValue DefaultValue { get; }

				public NativeBindingRegistration(BindableProperty bindableProperty, INotifyPropertyChanged propertyChanged, PropertyChangedEventHandler propertyChangedHandler, NativeBindingDefaultValue defaultValue)
				{
					BindableProperty = bindableProperty;
					_propertyChanged = propertyChanged;
					_propertyChangedHandler = propertyChangedHandler;
					DefaultValue = defaultValue;
				}

				public void Detach()
				{
					if (_propertyChanged != null && _propertyChangedHandler != null)
					{
						_propertyChanged.PropertyChanged -= _propertyChangedHandler;
					}

					if (_propertyChanged is IPlatformBindingListener listener)
					{
						listener.Detach();
					}
				}
			}

			public sealed class NativeBindingDefaultValue
			{
				public object Value { get; set; }

				public NativeBindingDefaultValue(object value)
				{
					Value = value;
				}
			}

			public void TransferAttachedPropertiesTo(View wrapper)
			{
				foreach (var kvp in BindingsBackpack)
					wrapper.SetBinding(kvp.Key, kvp.Value);
				foreach (var kvp in ValuesBackpack)
					wrapper.SetValue(kvp.Key, kvp.Value);
			}
		}
	}
}
