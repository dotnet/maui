using Xunit;
using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class MenuOwnerTests : BaseTestFixture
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
			var owner = new MenuFlyoutItem();
			return (new WeakReference(owner), owner.KeyboardAccelerators);
		}

		[Fact]
		public async Task LiveOwnerStillRespondsToCollectionChanges()
		{
			var owner = new MenuFlyoutItem();
			var item = new KeyboardAccelerator { Key = "A" };
			int changes = 0;
			owner.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(MenuFlyoutItem.KeyboardAccelerators))
					changes++;
			};
			await TestHelpers.Collect();
			owner.KeyboardAccelerators.Add(item);
			Assert.Equal(1, changes);
			owner.KeyboardAccelerators.Remove(item);
			Assert.Equal(2, changes);
		}
	}
}
