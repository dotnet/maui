using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class LazyGestureRecognizersTests : BaseTestFixture
	{
		[Fact]
		public void ViewWithoutGesturesDoesNotCreateCollection()
		{
			var view = new Label { Handler = new HandlerStub() };
			((IWindowController)view).Window = new Window();
			view.BindingContext = new object();

			Assert.False(view.HasAccessibleTapGesture());
			Assert.False(view.HasAccessibleLongPressGesture());
			Assert.Empty(view.GestureRecognizersOrEmpty);
			Assert.Null(view.GestureRecognizersCollectionForTesting);
		}

		[Fact]
		public void PointerOverVisualStateDoesNotCreateCollection()
		{
			var view = new View();
			VisualStateManager.SetVisualStateGroups(view, new VisualStateGroupList
			{
				new VisualStateGroup
				{
					Name = "CommonStates",
					States = { new VisualState { Name = VisualStateManager.CommonStates.PointerOver } }
				}
			});
			view.Handler = new HandlerStub();

			Assert.Single(((IGestureController)view).CompositeGestureRecognizers.OfType<PointerGestureRecognizer>());
			Assert.Null(view.GestureRecognizersCollectionForTesting);
		}

		[Fact]
		public void GestureRecognizersReturnsSameCollection()
		{
			var view = new View();

			var gestureRecognizers = view.GestureRecognizers;

			Assert.Same(gestureRecognizers, view.GestureRecognizers);
			Assert.Same(gestureRecognizers, view.GestureRecognizersOrEmpty);
		}

		[Fact]
		public void GestureAddedToLazyCollectionIsParentedAndComposite()
		{
			var view = new View { BindingContext = "context" };
			var tap = new TapGestureRecognizer();

			view.GestureRecognizers.Add(tap);

			Assert.Same(view, tap.Parent);
			Assert.Equal("context", tap.BindingContext);
			Assert.Contains(tap, ((IGestureController)view).CompositeGestureRecognizers);
			Assert.True(view.HasAccessibleTapGesture());

			view.BindingContext = "other";
			Assert.Equal("other", tap.BindingContext);

			view.GestureRecognizers.Clear();

			Assert.Null(tap.Parent);
			Assert.DoesNotContain(tap, ((IGestureController)view).CompositeGestureRecognizers);
		}

		[Fact]
		public void SecondPinchGestureStillThrows()
		{
			var view = new View();
			view.GestureRecognizers.Add(new PinchGestureRecognizer());

			Assert.Throws<InvalidOperationException>(() => view.GestureRecognizers.Add(new PinchGestureRecognizer()));
		}

		[Fact]
		public void ViewConstructorDoesNotAllocateGestureCollection()
		{
			// Warm up type loading and static initialization
			CreateView();
			CreateView();

			long before = GC.GetAllocatedBytesForCurrentThread();
			CreateView();
			long withoutGestures = GC.GetAllocatedBytesForCurrentThread() - before;

			before = GC.GetAllocatedBytesForCurrentThread();
			_ = CreateView().GestureRecognizers;
			long withGestureCollection = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.True(withGestureCollection > withoutGestures,
				$"Accessing GestureRecognizers should allocate the collection lazily ({withoutGestures} vs {withGestureCollection} bytes)");
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static View CreateView() => new View();
	}
}
