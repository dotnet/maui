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
		bool _guardingNewContext;
		Queue<(Window Value, bool ApplyingBinding)> _pending;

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

			// A binding can create the context and write to it before the in-flight Window is published.
			if (_setting)
			{
				context.Attributes |= BindableObject.BindableContextAttributes.IsBeingSet;
				_guardingNewContext = true;

				// Move earlier reentrant propagations before binding writes can join the queue.
				if (_pending is { Count: > 0 } pending)
				{
					var delayed = context.DelayedSetters = new Queue<BindableObject.SetValueArgs>();
					while (pending.Count > 0)
					{
						var (value, applyingBinding) = pending.Dequeue();
						delayed.Enqueue(new BindableObject.SetValueArgs(context.Property, context, value, applyingBinding,
							SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource, SetterSpecificity.ManualValueSetter,
							coerceOnReplay: false, styleRequest: null));
					}
				}
			}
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
				if (owner.HasContext(key.BindableProperty))
					owner.SetValueTyped(key, value);
				else
					(_pending ??= new()).Enqueue((value, owner.IsApplyingBinding));
				return;
			}

			_setting = true;
			try
			{
				SetCore(owner, key, value, owner.IsApplyingBinding);
				while (_pending is { Count: > 0 })
				{
					var (pendingValue, applyingBinding) = _pending.Dequeue();
					SetCore(owner, key, pendingValue, applyingBinding);
				}
			}
			finally
			{
				_pending = null;
				_setting = false;
			}
		}

		void SetCore(BindableObject owner, BindablePropertyKey key, Window value, bool applyingBinding)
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
			bool published = false;
			try
			{
				// An overridden Equals can create a context; compare inside the guard.
				bool changed = !object.Equals(value, original);
				if (changed)
					owner.OnUnstoredPropertyChanging(property, original, value);
				if (_guardingNewContext)
				{
					var context = (BindableObject.BindablePropertyContext<Window>)owner.GetContext(property);
					context.SetValue(SetterSpecificity.ManualValueSetter, value);
					ClearContextFallback(context);
					context.Attributes &= ~BindableObject.BindableContextAttributes.IsDefaultValueCreated;
					if ((context.Attributes & BindableObject.BindableContextAttributes.IsDynamicResource) != 0)
						owner.RemoveDynamicResource(property);
				}
				else
				{
					Value = value;
					IsSet = true;
				}

				if (changed)
					owner.OnUnstoredPropertyChanged(property, original, value, applyingBinding);
				published = true;
			}
			finally
			{
				if (_guardingNewContext)
				{
					_guardingNewContext = false;
					owner.FinishUnstoredPropertySet(owner.GetContext(property), published);
				}
			}
		}
	}
}
