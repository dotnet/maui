using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	class MockBehavior<T> : Behavior<T> where T : BindableObject
	{
		public static int AttachCount { get; set; }
		public bool attached;
		public bool detached;

		protected override void OnAttachedTo(BindableObject bindable)
		{
			base.OnAttachedTo(bindable);
			attached = true;
			AttachCount++;
			AssociatedObject = bindable;
		}

		protected override void OnDetachingFrom(BindableObject bindable)
		{
			AttachCount--;
			detached = true;
			base.OnDetachingFrom(bindable);
			AssociatedObject = null;
		}

		public BindableObject AssociatedObject { get; set; }
	}


	public class BehaviorTest : BaseTestFixture
	{
		[Fact, Category(TestCategory.Memory)]
		public async Task SharedBehaviorPrunesCollectedTargetsOnAttach()
		{
			var behavior = new EmptyBehavior();
			var style = new Style(typeof(Label)) { Behaviors = { behavior } };
			var reference = CreateStyledLabel(style, 100);
			Assert.False(await reference.WaitForCollect());
			reference = CreateStyledLabel(style, 32);
			Assert.False(await reference.WaitForCollect());

			var label = new Label { Style = style };
			var targets = typeof(Behavior).GetField("_attachedTo", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(behavior);
			var count = (int)targets.GetType().GetProperty("Count").GetValue(targets);
			Assert.InRange(count, 1, 33);
			Assert.Same(label, behavior.AssociatedElement);
			GC.KeepAlive(style);
			GC.KeepAlive(label);
		}

		sealed class EmptyBehavior : Behavior<Label>
		{
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateStyledLabel(Style style, int count)
		{
			WeakReference reference = null;
			for (int i = 0; i < count; i++)
				reference = new(new Label { Style = style });
			return reference;
		}

		[Fact]
		public void AttachAndDetach()
		{
			var behavior = new MockBehavior<MockBindable>();
			var bindable = new MockBindable();

			Assert.False(behavior.attached);
			Assert.False(behavior.detached);
			Assert.Null(behavior.AssociatedObject);

			((IAttachedObject)behavior).AttachTo(bindable);

			Assert.True(behavior.attached);
			Assert.False(behavior.detached);
			Assert.Same(bindable, behavior.AssociatedObject);

			((IAttachedObject)behavior).DetachFrom(bindable);

			Assert.True(behavior.attached);
			Assert.True(behavior.detached);
			Assert.Null(behavior.AssociatedObject);
		}

		[Fact]
		public void AttachToTypeCompatibleWithTargetType()
		{
			var behavior = new MockBehavior<MockBindable>();
			var bindable = new View();

			Assert.Throws<InvalidOperationException>(() => ((IAttachedObject)behavior).AttachTo(bindable));
		}

		[Fact]
		public void BehaviorsInCollectionAreAttachedWhenCollectionIsAttached()
		{
			var behavior = new MockBehavior<MockBindable>();
			var collection = new AttachedCollection<Behavior>();
			var bindable = new MockBindable();
			collection.Add(behavior);
			Assert.Null(behavior.AssociatedObject);

			((IAttachedObject)collection).AttachTo(bindable);
			Assert.Same(bindable, behavior.AssociatedObject);

			((IAttachedObject)collection).DetachFrom(bindable);
			Assert.Null(behavior.AssociatedObject);
		}

		[Fact]
		public void OwnerTrackedCollectionAttachesAndDetachesWithoutAllocating()
		{
			var item = new CountingAttachedObject();
			var collection = new AttachedCollection<CountingAttachedObject>(static () => Array.Empty<BindableObject>()) { item };
			var bindable = new MockBindable();
			collection.AttachTo(bindable);
			collection.DetachFrom(bindable);

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
			{
				collection.AttachTo(bindable);
				collection.DetachFrom(bindable);
			}
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			Assert.Equal(101, item.AttachCount);
			Assert.Equal(101, item.DetachCount);
			GC.KeepAlive(bindable);
		}

		[Fact]
		public void ClearingBehaviorsThrowsIfDetachCallbackModifiesTheCollection()
		{
			var bindable = new Label();
			var behaviors = bindable.Behaviors;
			behaviors.Add(new DetachCallbackBehavior(() => behaviors.Add(new EmptyBehavior())));

			Assert.Throws<InvalidOperationException>(behaviors.Clear);
			Assert.Equal(2, behaviors.Count);
			GC.KeepAlive(bindable);
		}

		sealed class CountingAttachedObject : BindableObject, IAttachedObject
		{
			public int AttachCount { get; private set; }
			public int DetachCount { get; private set; }

			void IAttachedObject.AttachTo(BindableObject bindable) => AttachCount++;

			void IAttachedObject.DetachFrom(BindableObject bindable) => DetachCount++;
		}

		sealed class DetachCallbackBehavior(Action onDetach) : Behavior<Label>
		{
			protected override void OnDetachingFrom(Label bindable) => onDetach();
		}

		[Fact]
		public void BehaviorsAddedToAttachedCollectionAreAttached()
		{
			var behavior = new MockBehavior<MockBindable>();
			var collection = new AttachedCollection<Behavior>();
			var bindable = new MockBindable();
			((IAttachedObject)collection).AttachTo(bindable);
			Assert.Null(behavior.AssociatedObject);

			collection.Add(behavior);
			Assert.Same(bindable, behavior.AssociatedObject);

			collection.Remove(behavior);
			Assert.Null(behavior.AssociatedObject);
		}

		[Fact]
		public void TestBehaviorsAttachedDP()
		{
			var behavior = new MockBehavior<MockBindable>();
			var bindable = new MockBindable();
			var collection = bindable.Behaviors;
			Assert.Null(behavior.AssociatedObject);

			collection.Add(behavior);
			Assert.Same(bindable, behavior.AssociatedObject);

			collection.Remove(behavior);
			Assert.Null(behavior.AssociatedObject);
		}
	}
}