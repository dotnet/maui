using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Shapes;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests.Shapes
{
	public class TransformGroupTests : BaseTestFixture
	{
		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference AssignSharedChildrenAndDrop(TransformCollection sharedChildren)
		{
			var group = new TransformGroup { Children = sharedChildren };
			return new WeakReference(group);
		}

		[Fact]
		public async Task SharedChildrenWithTransformDoesNotRetainGroup()
		{
			var sharedTransform = new ScaleTransform();
			var sharedChildren = new TransformCollection { sharedTransform };
			var weakGroup = AssignSharedChildrenAndDrop(sharedChildren);

			Assert.False(await weakGroup.WaitForCollect(),
				"TransformGroup should not be retained by a shared TransformCollection or its transforms.");
			GC.KeepAlive(sharedTransform);
			GC.KeepAlive(sharedChildren);
		}

		[Fact]
		public async Task ReplacingChildrenUnsubscribesFromOldChildPropertyChanged()
		{
			var sharedTransform = new ScaleTransform { ScaleX = 1.0, ScaleY = 1.0 };
			var weakGroup = AddTransformAndReplaceChildren(sharedTransform);

			Assert.False(await weakGroup.WaitForCollect(),
				"TransformGroup should be collected after Children replacement. " +
				"Shared child transform is keeping it alive via stale PropertyChanged subscription.");
			GC.KeepAlive(sharedTransform);
		}

		[Fact]
		public void ReplacingChildrenSubscribesToNewChildPropertyChanged()
		{
			var group = new TransformGroup();
			var newCollection = new TransformCollection();
			var childTransform = new ScaleTransform { ScaleX = 1.0, ScaleY = 1.0 };
			newCollection.Add(childTransform);

			group.Children = newCollection;

			var matrixBefore = group.Value;
			childTransform.ScaleX = 2.0;
			var matrixAfter = group.Value;

			Assert.NotEqual(matrixBefore, matrixAfter);
		}

		[Fact]
		public async Task SharedTransformDoesNotRetainMultipleGroups()
		{
			var sharedTransform = new ScaleTransform { ScaleX = 1.0, ScaleY = 1.0 };
			var weakRefs = new WeakReference[10];

			for (int i = 0; i < 10; i++)
			{
				weakRefs[i] = AddTransformAndReplaceChildren(sharedTransform);
			}

			for (int i = 0; i < weakRefs.Length; i++)
			{
				Assert.False(await weakRefs[i].WaitForCollect(),
					$"TransformGroup #{i} should be collected. Shared transform is retaining it.");
			}

			GC.KeepAlive(sharedTransform);
		}

		[Fact]
		public async Task ClearingChildrenUnsubscribesAllTransforms()
		{
			var sharedTransform = new ScaleTransform { ScaleX = 1.0, ScaleY = 1.0 };
			var weakGroup = AddTransformAndClearChildren(sharedTransform);

			Assert.False(await weakGroup.WaitForCollect(),
				"TransformGroup should be collected after Children.Clear(). " +
				"Shared child transform is keeping it alive via stale PropertyChanged subscription.");
			GC.KeepAlive(sharedTransform);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference AddTransformAndReplaceChildren(Transform transform)
		{
			var group = new TransformGroup();
			group.Children.Add(transform);
			group.Children = new TransformCollection();
			return new WeakReference(group);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference AddTransformAndClearChildren(Transform transform)
		{
			var group = new TransformGroup();
			group.Children.Add(transform);
			group.Children.Clear();
			return new WeakReference(group);
		}
	}
}