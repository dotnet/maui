using System;
using Xunit;

namespace Microsoft.Maui.UnitTests
{
	public class WeakReferenceExtensionsTests
	{
		[Fact]
		public void NonGenericReferenceRetainsWrapperAcrossRetargetClearAndRebind()
		{
			WeakReference reference = null;
			WeakReferenceExtensions.SetWeakTarget(ref reference, null);
			Assert.Null(reference);

			var first = new object();
			var second = new object();
			WeakReferenceExtensions.SetWeakTarget(ref reference, first);
			var wrapper = reference;
			Assert.Same(first, reference.Target);

			WeakReferenceExtensions.SetWeakTarget(ref reference, second);
			Assert.Same(wrapper, reference);
			Assert.Same(second, reference.Target);

			WeakReferenceExtensions.SetWeakTarget(ref reference, null);
			Assert.Same(wrapper, reference);
			Assert.Null(reference.Target);

			WeakReferenceExtensions.SetWeakTarget(ref reference, first);
			Assert.Same(wrapper, reference);
			Assert.Same(first, reference.Target);
			GC.KeepAlive(second);
		}

		[Fact]
		public void GenericReferenceRetainsWrapperAcrossRetargetClearAndRebind()
		{
			WeakReference<object> reference = null;
			WeakReferenceExtensions.SetWeakTarget(ref reference, null);
			Assert.Null(reference);

			var first = new object();
			var second = new object();
			WeakReferenceExtensions.SetWeakTarget(ref reference, first);
			var wrapper = reference;
			Assert.Same(first, reference.GetTargetOrDefault());

			WeakReferenceExtensions.SetWeakTarget(ref reference, second);
			Assert.Same(wrapper, reference);
			Assert.Same(second, reference.GetTargetOrDefault());

			WeakReferenceExtensions.SetWeakTarget(ref reference, null);
			Assert.Same(wrapper, reference);
			Assert.False(reference.TryGetTarget(out _));

			WeakReferenceExtensions.SetWeakTarget(ref reference, first);
			Assert.Same(wrapper, reference);
			Assert.Same(first, reference.GetTargetOrDefault());
			GC.KeepAlive(second);
		}
	}
}
