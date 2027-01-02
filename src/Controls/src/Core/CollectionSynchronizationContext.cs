#nullable disable
using System;
using System.Runtime;

namespace Microsoft.Maui.Controls
{
	internal sealed class CollectionSynchronizationContext
	{
		static readonly CollectionSynchronizationCallback s_unsynchronized = static (collection, context, access, writeAccess) => access();

		readonly CollectionSynchronizationCallback _callback;

		// Keeps the callback alive only while the context is alive. This registration is itself only reachable while
		// the collection is alive, so an instance-method callback or closure does not root its target (e.g. a transient
		// view-model that owns the context) through a long-lived collection. See https://github.com/dotnet/maui/issues/41962
		DependentHandle _contextToCallback;

		internal CollectionSynchronizationContext(object context, CollectionSynchronizationCallback callback)
		{
			ContextReference = new WeakReference(context);

			// Static methods cannot root anything, and without a context there is no lifetime to tie the callback to.
			if (context is null || callback.Target is null)
				_callback = callback;
			else
				_contextToCallback = new DependentHandle(context, callback);
		}

		~CollectionSynchronizationContext()
		{
			if (_contextToCallback.IsAllocated)
				_contextToCallback.Dispose();
		}

		/// <summary>
		/// The registered callback. Once the context has been collected, or synchronization disabled,
		/// the registration is no longer usable and the collection is accessed directly.
		/// </summary>
		internal CollectionSynchronizationCallback Callback
			=> _callback ?? _contextToCallback.Dependent as CollectionSynchronizationCallback ?? s_unsynchronized;

		internal object Context
		{
			get { return ContextReference?.Target; }
		}

		internal WeakReference ContextReference { get; }

		internal void Release()
		{
			if (_contextToCallback.IsAllocated)
				_contextToCallback.Target = null;
		}
	}
}
