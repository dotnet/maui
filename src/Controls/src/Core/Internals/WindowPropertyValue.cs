#nullable disable
using System.Collections.Generic;

namespace Microsoft.Maui.Controls.Internals
{
	// Window propagation keeps its value outside the property store until a binding needs a context.
	internal struct WindowPropertyValue
	{
		internal Window Value;
		internal bool IsSet;
		bool _hasContextFallback;
		bool _setting;
		Queue<Window> _pending;

		internal void OnContextCreated(BindableObject.BindablePropertyContext<Window> context)
		{
			_hasContextFallback = IsSet;
			if (IsSet)
			{
				context.SetValue(SetterSpecificity.DefaultValue, null);
				context.SetValue(SetterSpecificity.ManualValueSetter, Value);
			}

			Value = null;
			IsSet = false;
		}

		void ClearContextFallback(BindableObject.BindablePropertyContext<Window> context)
		{
			// A notification can install a binding and demote the new Window back into FromBinding.
			// Only remove the fallback when it isn't the effective value.
			if (!_hasContextFallback || context.GetSpecificity() <= SetterSpecificity.FromBinding)
				return;

			context.Remove(SetterSpecificity.FromBinding);
			_hasContextFallback = false;
		}

		internal void Set(BindableObject owner, BindablePropertyKey key, Window value)
		{
			if (_setting)
			{
				(_pending ??= new()).Enqueue(value);
				return;
			}

			_setting = true;
			try
			{
				SetCore(owner, key, value);
				while (_pending is { Count: > 0 })
					SetCore(owner, key, _pending.Dequeue());
			}
			finally
			{
				_pending = null;
				_setting = false;
			}
		}

		void SetCore(BindableObject owner, BindablePropertyKey key, Window value)
		{
			var property = (BindableProperty<Window>)key.BindableProperty;
			if (owner.GetContext(property) is BindableObject.BindablePropertyContext<Window> stored)
			{
				try
				{
					owner.SetValueTyped(key, value);
				}
				finally
				{
					ClearContextFallback(stored);
				}
				Value = null;
				return;
			}

			var original = Value;
			if (ReferenceEquals(original, value))
			{
				IsSet = true;
				return;
			}

			owner.OnUnstoredPropertyChanging(property, original, value);
			Value = value;
			IsSet = true;

			// A changing notification can install a binding, creating a context with the old value.
			if (owner.GetContext(property) is BindableObject.BindablePropertyContext<Window> context)
			{
				context.SetValue(SetterSpecificity.ManualValueSetter, value);
				ClearContextFallback(context);
				context.Attributes &= ~BindableObject.BindableContextAttributes.IsDefaultValueCreated;
				Value = null;
			}

			owner.OnUnstoredPropertyChanged(property, original, value);
		}
	}
}
