using System;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class NameScopeTests : BaseTestFixture
	{
		[Fact]
		public void EmptyNameScopeDoesNotAllocateLookups()
		{
			long before = GC.GetAllocatedBytesForCurrentThread();
			var scope = new NameScope();
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			// Just the NameScope object itself (header, method table and two null fields).
			Assert.True(allocated <= 32, $"Allocated {allocated} bytes");
			Assert.Null(((INameScope)scope).FindByName("missing"));
			Assert.Null(scope.NameOf(new object()));
			Assert.Throws<ArgumentException>(() => ((INameScope)scope).UnregisterName("missing"));
		}

		[Fact]
		public void RegisterFindAndUnregisterName()
		{
			INameScope scope = new NameScope();
			var element = new Label();

			scope.RegisterName("label", element);

			Assert.Same(element, scope.FindByName("label"));
			Assert.Equal("label", ((NameScope)scope).NameOf(element));
			Assert.Throws<ArgumentException>(() => scope.RegisterName("label", new Label()));

			scope.UnregisterName("label");

			Assert.Null(scope.FindByName("label"));
			Assert.Null(((NameScope)scope).NameOf(element));
		}
	}
}
