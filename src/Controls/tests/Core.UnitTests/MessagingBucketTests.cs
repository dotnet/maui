using Xunit;
using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class MessagingBucketTests : BaseTestFixture
	{
		[Fact, Category(TestCategory.Memory)]
		public async Task NewMessagePrunesCollectedSubscribersAcrossKeys()
		{
			IMessagingCenter center = new MessagingCenter();
			var collected = SubscribeTemporary(center);
			int calls = 0;
			center.Subscribe<object>(this, "live", _ => calls++);
			await TestHelpers.Collect();
			Assert.False(collected.IsAlive);

			center.Subscribe<object>(this, "next", static _ => { });
			center.Send(new object(), "live");
			Assert.Equal(1, calls);
			var buckets = (IDictionary)typeof(MessagingCenter)
				.GetField("_subscriptions", BindingFlags.NonPublic | BindingFlags.Instance)
				.GetValue(center);
			Assert.Equal(2, buckets.Count);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference SubscribeTemporary(IMessagingCenter center)
		{
			var subscriber = new object();
			center.Subscribe<object>(subscriber, "temporary", static _ => { });
			return new WeakReference(subscriber);
		}
	}
}
