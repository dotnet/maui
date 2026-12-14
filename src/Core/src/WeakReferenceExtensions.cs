using System;
using System.Diagnostics.CodeAnalysis;

namespace Microsoft.Maui
{
	static class WeakReferenceExtensions
	{
		/// <summary>
		/// Updates an independently owned weak reference, retaining its wrapper when the target is cleared.
		/// </summary>
		/// <remarks>Do not use during finalizer cleanup; the weak-reference handle may already be finalized.</remarks>
		internal static void SetWeakTarget(ref WeakReference? reference, object? target)
		{
			if (reference is not null)
				reference.Target = target;
			else if (target is not null)
				reference = new WeakReference(target);
		}

		/// <summary>
		/// Updates an independently owned weak reference, retaining its wrapper when the target is cleared.
		/// </summary>
		/// <remarks>Do not use during finalizer cleanup; the weak-reference handle may already be finalized.</remarks>
		internal static void SetWeakTarget<T>(ref WeakReference<T>? reference, T? target)
			where T : class
		{
			if (reference is not null)
				reference.SetTarget(target!);
			else if (target is not null)
				reference = new WeakReference<T>(target);
		}

		internal static bool TryGetTarget<T>(this WeakReference self, [MaybeNullWhen(false), NotNullWhen(true)] out T? target)
			where T : class
		{
			if (self == null)
				throw new ArgumentNullException(nameof(self));

			target = (T?)self.Target;
			return target != null;
		}

		internal static T? GetTargetOrDefault<T>(this WeakReference<T> self)
			where T : class
		{
			if (self == null)
				throw new ArgumentNullException(nameof(self));

			if (self.TryGetTarget(out var target))
				return target;

			return default;
		}
	}
}