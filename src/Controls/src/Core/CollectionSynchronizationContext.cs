#nullable disable
using System;
using System.Runtime.CompilerServices;

namespace Microsoft.Maui.Controls
{
	internal sealed class CollectionSynchronizationContext
	{
		readonly CollectionSynchronizationCallback _callback;
		readonly ConditionalWeakTable<object, CollectionSynchronizationCallback> _contextCallbacks;

		internal CollectionSynchronizationContext(object context, CollectionSynchronizationCallback callback)
		{
			ContextReference = new WeakReference(context);
			if (context is not null && ReferenceEquals(callback.Target, context) && callback.GetInvocationList().Length == 1)
			{
				// Keep the delegate alive as long as its target is independently reachable.
				_contextCallbacks = new ConditionalWeakTable<object, CollectionSynchronizationCallback>();
				_contextCallbacks.Add(context, callback);
			}
			else
			{
				_callback = callback;
			}
		}

		internal CollectionSynchronizationCallback Callback
		{
			get
			{
				if (_contextCallbacks is null)
				{
					return _callback;
				}

				var context = Context;
				return context is not null && _contextCallbacks.TryGetValue(context, out var callback) ? callback : null;
			}
		}

		internal object Context => ContextReference.Target;

		internal WeakReference ContextReference { get; }
	}
}