using Xunit;
using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class MenuBarOwnerTests : BaseTestFixture
	{
		[Fact, Category(TestCategory.Memory)]
		public async Task CachedCollectionDoesNotRetainOwner()
		{
			var (owner, collection) = CreateCollection();
			await TestHelpers.Collect();
			Assert.False(owner.IsAlive);
			GC.KeepAlive(collection);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static (WeakReference, object) CreateCollection()
		{
			var owner = new ContentPage();
			return (new WeakReference(owner), owner.MenuBarItems);
		}

		[Fact]
		public async Task LiveOwnerStillRespondsToCollectionChanges()
		{
			var owner = new ContentPage();
			var item = new MenuBarItem();
			await TestHelpers.Collect();
			owner.MenuBarItems.Add(item);
			Assert.Same(owner, item.Parent);
			owner.MenuBarItems.Remove(item);
			Assert.Null(item.Parent);
		}
	}
}
