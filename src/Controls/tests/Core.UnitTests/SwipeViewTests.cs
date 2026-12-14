using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using NSubstitute;
using Xunit;
using Xunit.Sdk;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class SwipeViewTests : BaseTestFixture
	{
		[Fact]
		public void TestConstructor()
		{
			var swipeView = new SwipeView();

			Assert.Empty(swipeView.LeftItems);
			Assert.Empty(swipeView.TopItems);
			Assert.Empty(swipeView.RightItems);
			Assert.Empty(swipeView.BottomItems);
		}

		[Fact]
		public void TestSwipeViewBindingContextChangedEvent()
		{
			var swipeView = new SwipeView();
			bool passed = false;
			swipeView.BindingContextChanged += (sender, args) => passed = true;

			swipeView.BindingContext = new object();

			if (!passed)
			{
				throw new XunitException("The BindingContextChanged event was not fired.");
			}
		}

		[Fact]
		public void TestContentBindingContextChangedEvent()
		{
			var content = new Label();
			var swipeView = new SwipeView
			{
				Content = content
			};

			bool passed = false;
			content.BindingContextChanged += (sender, args) => passed = true;

			swipeView.BindingContext = new object();

			if (!passed)
			{
				throw new XunitException("The BindingContextChanged event was not fired.");
			}
		}

		[Fact]
		public void TestTemplatedContentBindingContextChangedEvent()
		{
			var content = new Label();
			var swipeView = new SwipeView();

			swipeView.ControlTemplate = new ControlTemplate(() => content);

			bool passed = false;
			content.BindingContextChanged += (sender, args) => passed = true;

			swipeView.BindingContext = new object();

			if (!passed)
			{
				throw new XunitException("The BindingContextChanged event was not fired.");
			}
		}

		[Fact]
		public void ClearRemovesLogicalChildren()
		{
			var swipeView = new SwipeView();

			swipeView.LeftItems = new SwipeItems
			{
				new SwipeItem(),
				new SwipeItem(),
				new SwipeItem(),
				new SwipeItem(),
				new SwipeItem()
			};

			swipeView.LeftItems.Clear();
			Assert.Empty((swipeView.LeftItems as IVisualTreeElement).GetVisualChildren());
		}

		[Fact]
		public void TestContentBindingContextPropagatesToNewSwipeItems()
		{
			var swipeView = new SwipeView();

			swipeView.LeftItems = new SwipeItems
			{
				new SwipeItem()
			};
			swipeView.RightItems = new SwipeItems
			{
				new SwipeItem()
			};
			swipeView.TopItems = new SwipeItems
			{
				new SwipeItem()
			};
			swipeView.BottomItems = new SwipeItems
			{
				new SwipeItem()
			};

			swipeView.BindingContext = new object();
			Assert.Equal(swipeView.BindingContext, ((BindableObject)swipeView.LeftItems[0]).BindingContext);
			Assert.Equal(swipeView.BindingContext, ((BindableObject)swipeView.RightItems[0]).BindingContext);
			Assert.Equal(swipeView.BindingContext, ((BindableObject)swipeView.TopItems[0]).BindingContext);
			Assert.Equal(swipeView.BindingContext, ((BindableObject)swipeView.BottomItems[0]).BindingContext);
		}

		[Fact]
		public void TestContentBindingContextPropagatesToPassedInSwipeItem()
		{
			var swipeView = new SwipeView();

			swipeView.LeftItems = new SwipeItems(new[] { new SwipeItem() });

			swipeView.BindingContext = new object();
			Assert.Equal(swipeView.BindingContext, ((BindableObject)swipeView.LeftItems[0]).BindingContext);
		}

		[Fact]
		public void TestContentBindingContextPropagatesToAddedSwipeItems()
		{
			var swipeView = new SwipeView();

			swipeView.LeftItems.Add(new SwipeItem());
			swipeView.RightItems.Add(new SwipeItem());
			swipeView.TopItems.Add(new SwipeItem());
			swipeView.BottomItems.Add(new SwipeItem());

			swipeView.BindingContext = new object();
			Assert.Equal(swipeView.BindingContext, ((BindableObject)swipeView.LeftItems[0]).BindingContext);
			Assert.Equal(swipeView.BindingContext, ((BindableObject)swipeView.RightItems[0]).BindingContext);
			Assert.Equal(swipeView.BindingContext, ((BindableObject)swipeView.TopItems[0]).BindingContext);
			Assert.Equal(swipeView.BindingContext, ((BindableObject)swipeView.BottomItems[0]).BindingContext);
		}

		[Fact]
		public void BindingContextTransfersToNewSetOfSwipeItems()
		{
			var bc1 = new object();
			var bc2 = new object();

			var swipeView = new SwipeView();
			var leftItems = swipeView.LeftItems;
			var swipeItem = new SwipeItem();
			leftItems.Add(swipeItem);
			swipeView.BindingContext = bc1;

			Assert.Equal(leftItems.BindingContext, bc1);
			Assert.Equal(swipeItem.BindingContext, bc1);

			Assert.Equal(leftItems, swipeView.LeftItems);
			Assert.Contains(leftItems, (swipeView as IVisualTreeElement).GetVisualChildren());
			Assert.Equal(swipeItem, (leftItems as IVisualTreeElement).GetVisualChildren()[0]);

			var leftItems2 = new SwipeItems();
			leftItems2.Add(swipeItem);
			swipeView.LeftItems = leftItems2;

			// now that this isn't the logical child of SwipeItems the parent should be null
			Assert.Null(leftItems.Parent);

			// The parent on swipeItem should now be leftItems2 because that's been set on SwipeView
			Assert.NotSame(swipeItem.Parent, leftItems);
			Assert.NotSame(leftItems.Parent, swipeView);

			Assert.Equal(swipeItem.Parent, leftItems2);
			Assert.Equal(leftItems2.Parent, swipeView);

			swipeView.BindingContext = bc2;
			Assert.Equal(leftItems2.BindingContext, bc2);
			Assert.Equal(swipeItem.BindingContext, bc2);
		}

		[Fact]
		public void TestDefaultSwipeItems()
		{
			var swipeView = new SwipeView();

			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.Red,
				Text = "Text"
			};

			swipeView.LeftItems = new SwipeItems
			{
				swipeItem
			};

			Assert.Equal(SwipeMode.Reveal, swipeView.LeftItems.Mode);
			Assert.Equal(SwipeBehaviorOnInvoked.Auto, swipeView.LeftItems.SwipeBehaviorOnInvoked);
		}

		[Fact]
		public void TestSwipeItemsExecuteMode()
		{
			var swipeView = new SwipeView();

			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.Red,
				Text = "Text"
			};

			var swipeItems = new SwipeItems
			{
				Mode = SwipeMode.Execute
			};

			swipeItems.Add(swipeItem);

			swipeView.LeftItems = swipeItems;

			Assert.Equal(SwipeMode.Execute, swipeView.LeftItems.Mode);
		}

		[Fact]
		public void TestSwipeItemsSwipeBehaviorOnInvoked()
		{
			var swipeView = new SwipeView();

			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.Red,
				Text = "Text"
			};

			var swipeItems = new SwipeItems
			{
				SwipeBehaviorOnInvoked = SwipeBehaviorOnInvoked.Close
			};

			swipeItems.Add(swipeItem);

			swipeView.LeftItems = swipeItems;

			Assert.Equal(SwipeBehaviorOnInvoked.Close, swipeView.LeftItems.SwipeBehaviorOnInvoked);
		}

		[Fact]
		public void TestLeftItems()
		{
			var swipeView = new SwipeView();

			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.Red,
				Text = "Text"
			};

			swipeView.LeftItems = new SwipeItems
			{
				swipeItem
			};

			Assert.NotEmpty(swipeView.LeftItems);
		}

		[Fact]
		public void TestRightItems()
		{
			var swipeView = new SwipeView();

			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.Red,
				Text = "Text"
			};

			swipeView.RightItems = new SwipeItems
			{
				swipeItem
			};

			Assert.NotEmpty(swipeView.RightItems);
		}

		[Fact]
		public void TestTopItems()
		{
			var swipeView = new SwipeView();

			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.Red,
				Text = "Text"
			};

			swipeView.TopItems = new SwipeItems
			{
				swipeItem
			};

			Assert.NotEmpty(swipeView.TopItems);
		}

		[Fact]
		public void TestBottomItems()
		{
			var swipeView = new SwipeView();

			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.Red,
				Text = "Text"
			};

			swipeView.BottomItems = new SwipeItems
			{
				swipeItem
			};

			Assert.NotEmpty(swipeView.BottomItems);
		}

		[Fact]
		public void TestProgrammaticallyOpen()
		{
			bool isOpen = false;

			var swipeView = new SwipeView();

			swipeView.OpenRequested += (sender, args) =>
			{
				isOpen = true;
			};

			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.Red,
				Text = "Text"
			};

			swipeView.LeftItems = new SwipeItems
			{
				swipeItem
			};

			swipeView.Open(OpenSwipeItem.LeftItems);

			Assert.True(isOpen);
		}

		[Fact]
		public void TestProgrammaticallyClose()
		{
			bool isOpen = false;

			var swipeView = new SwipeView();

			swipeView.OpenRequested += (sender, args) => isOpen = true;
			swipeView.CloseRequested += (sender, args) => isOpen = false;

			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.Red,
				Text = "Text"
			};

			swipeView.LeftItems = new SwipeItems
			{
				swipeItem
			};

			swipeView.Open(OpenSwipeItem.LeftItems);

			swipeView.Close();

			Assert.False(isOpen);
		}

		[Fact]
		public void TestSwipeItemView()
		{
			var swipeView = new SwipeView();

			var swipeItemViewContent = new Grid();
			swipeItemViewContent.BackgroundColor = Colors.Red;

			swipeItemViewContent.Children.Add(new Label
			{
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				Text = "SwipeItemView"
			});

			var swipeItemView = new SwipeItemView
			{
				Content = swipeItemViewContent
			};

			swipeView.LeftItems = new SwipeItems
			{
				swipeItemView
			};

			Assert.NotNull(swipeItemView);
			Assert.NotNull(swipeItemView.Content);
			Assert.NotEmpty(swipeView.LeftItems);
		}

		[Fact]
		public void SwipeItemViewIsNotRetainedByCommand()
		{
			var command = new TestCommand();
			var swipeItemView = CreateSwipeItemViewWeakReference(command);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.False(swipeItemView.IsAlive);
			GC.KeepAlive(command);
		}

		[Fact]
		public void ClearingCommandReEnablesSwipeItemView()
		{
			var swipeItemView = new SwipeItemView
			{
				Command = new Command(() => { }, () => false)
			};

			Assert.False(swipeItemView.IsEnabled);

			swipeItemView.Command = null;

			Assert.True(swipeItemView.IsEnabled);
		}

		[Fact]
		public void SwipeItemViewCommandCanExecuteUpdatesIsEnabled()
		{
			var expectedParameter = new object();
			var canExecute = false;
			var command = new Command(
				_ => { },
				parameter => canExecute && ReferenceEquals(parameter, expectedParameter));
			var swipeItemView = new SwipeItemView
			{
				CommandParameter = expectedParameter,
				Command = command
			};

			Assert.False(swipeItemView.IsEnabled);

			canExecute = true;
			command.ChangeCanExecute();

			Assert.True(swipeItemView.IsEnabled);

			swipeItemView.CommandParameter = new object();

			Assert.False(swipeItemView.IsEnabled);

			swipeItemView.CommandParameter = expectedParameter;

			Assert.True(swipeItemView.IsEnabled);

			swipeItemView.IsEnabled = false;
			command.ChangeCanExecute();

			Assert.False(swipeItemView.IsEnabled);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateSwipeItemViewWeakReference(ICommand command)
		{
			var swipeItemView = new SwipeItemView { Command = command };
			return new WeakReference(swipeItemView);
		}

		sealed class TestCommand : ICommand
		{
			public event EventHandler CanExecuteChanged;

			public bool CanExecute(object parameter) => true;

			public void Execute(object parameter)
			{
			}
		}

		[Fact]
		public void SwipeItemsRemainInLogicalTreeWhenContentIsSet()
		{
			var swipeView = new SwipeView();
			var testCommand = new Command(() => { });
			var viewModel = new TestViewModel { TestCommand = testCommand };

			var rightSwipeItem = new SwipeItem { Text = "Action" };
			rightSwipeItem.SetBinding(SwipeItem.CommandProperty,
				new Binding("TestCommand",
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext,
						ancestorType: typeof(TestViewModel))));

			var leftSwipeItem = new SwipeItem { Text = "Delete" };
			leftSwipeItem.SetBinding(SwipeItem.CommandProperty,
				new Binding("TestCommand",
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext,
						ancestorType: typeof(TestViewModel))));

			var topSwipeItem = new SwipeItem { Text = "Top" };
			topSwipeItem.SetBinding(SwipeItem.CommandProperty,
				new Binding("TestCommand",
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext,
						ancestorType: typeof(TestViewModel))));

			var bottomSwipeItem = new SwipeItem { Text = "Bottom" };
			bottomSwipeItem.SetBinding(SwipeItem.CommandProperty,
				new Binding("TestCommand",
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext,
						ancestorType: typeof(TestViewModel))));

			swipeView.RightItems = new SwipeItems { rightSwipeItem };
			swipeView.LeftItems = new SwipeItems { leftSwipeItem };
			swipeView.TopItems = new SwipeItems { topSwipeItem };
			swipeView.BottomItems = new SwipeItems { bottomSwipeItem };

			swipeView.BindingContext = viewModel;
			swipeView.Content = new Grid();

			// Verify SwipeItems remain in logical tree
			Assert.Contains(swipeView.RightItems, swipeView.LogicalChildrenInternal);
			Assert.Contains(swipeView.LeftItems, swipeView.LogicalChildrenInternal);
			Assert.Contains(swipeView.TopItems, swipeView.LogicalChildrenInternal);
			Assert.Contains(swipeView.BottomItems, swipeView.LogicalChildrenInternal);

			// Verify parent relationships
			Assert.Equal(swipeView, swipeView.RightItems.Parent);
			Assert.Equal(swipeView, swipeView.LeftItems.Parent);
			Assert.Equal(swipeView, swipeView.TopItems.Parent);
			Assert.Equal(swipeView, swipeView.BottomItems.Parent);

			// Verify BindingContext propagation
			Assert.Equal(viewModel, swipeView.RightItems.BindingContext);
			Assert.Equal(viewModel, swipeView.LeftItems.BindingContext);
			Assert.Equal(viewModel, swipeView.TopItems.BindingContext);
			Assert.Equal(viewModel, swipeView.BottomItems.BindingContext);
			Assert.Equal(viewModel, ((BindableObject)swipeView.RightItems[0]).BindingContext);
			Assert.Equal(viewModel, ((BindableObject)swipeView.LeftItems[0]).BindingContext);
			Assert.Equal(viewModel, ((BindableObject)swipeView.TopItems[0]).BindingContext);
			Assert.Equal(viewModel, ((BindableObject)swipeView.BottomItems[0]).BindingContext);

			// Verify RelativeSource bindings resolved correctly
			Assert.Equal(testCommand, rightSwipeItem.Command);
			Assert.Equal(testCommand, leftSwipeItem.Command);
			Assert.Equal(testCommand, topSwipeItem.Command);
			Assert.Equal(testCommand, bottomSwipeItem.Command);
		}

		class TestViewModel
		{
			public Command TestCommand { get; set; }
		}

		static object GetPrivateField(object obj, string fieldName)
		{
			var field = obj.GetType().GetField(fieldName,
				System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
			return field?.GetValue(obj);
		}

		[Fact]
		public void SwipeViewFindsScrollParentDirectlyWhenTreeIsConnected()
		{
			// Non-DataTemplate scenario: SwipeView added to an already-connected ScrollView
			var scrollView = new ScrollView();
			var contentView = new ContentView();
			scrollView.Content = contentView;

			var swipeView = new SwipeView();
			contentView.Content = swipeView;

			// SwipeView should find the ScrollView via direct parent walk
			Assert.Equal(scrollView, GetPrivateField(swipeView, "_scrollParent"));
		}

		[Fact]
		public void SwipeViewFindsScrollParentAfterTemplateParentConnected()
		{
			// DataTemplate scenario: SwipeView inside ContentView (template root with no parent)
			var swipeView = new SwipeView();
			var contentView = new ContentView { Content = swipeView };

			// At this point contentView.Parent is null, simulating an unattached template root.
			Assert.Null(GetPrivateField(swipeView, "_scrollParent"));

			// Connect the template root to a ScrollView (simulating CollectionView adding the item)
			var scrollView = new ScrollView { Content = contentView };

			// SwipeView should now have discovered the ScrollView via deferred discovery
			Assert.Equal(scrollView, GetPrivateField(swipeView, "_scrollParent"));
		}

		[Fact]
		public void SwipeViewResubscribesToScrollParentAfterRemovalAndReaddition()
		{
			var swipeView = new SwipeView();
			var contentView1 = new ContentView { Content = swipeView };
			var scrollView1 = new ScrollView { Content = contentView1 };

			Assert.Equal(scrollView1, GetPrivateField(swipeView, "_scrollParent"));

			// Remove SwipeView from the tree entirely
			contentView1.Content = null;

			Assert.Null(GetPrivateField(swipeView, "_scrollParent"));

			// Re-add SwipeView to a different tree with a different ScrollView
			var contentView2 = new ContentView { Content = swipeView };
			var scrollView2 = new ScrollView { Content = contentView2 };

			// SwipeView should discover the new ScrollView, not remain stuck on the old one
			Assert.Equal(scrollView2, GetPrivateField(swipeView, "_scrollParent"));
		}

		[Fact]
		public void SwipeViewRediscoversScrollParentWhenTemplateRootIsReparented()
		{
			// Simulate virtualization: template root is detached then reattached
			var swipeView = new SwipeView();
			var contentView = new ContentView { Content = swipeView };

			var scrollView1 = new ScrollView { Content = contentView };
			Assert.Equal(scrollView1, GetPrivateField(swipeView, "_scrollParent"));

			// Detach the template root (virtualization removal)
			scrollView1.Content = null;
			Assert.Null(GetPrivateField(swipeView, "_scrollParent"));

			// Reattach to a different ScrollView (virtualization re-use)
			var scrollView2 = new ScrollView { Content = contentView };
			Assert.Equal(scrollView2, GetPrivateField(swipeView, "_scrollParent"));
		}

		// Regression test for https://github.com/dotnet/maui/issues/35481
		// A SwipeItems instance that is cached (e.g. in a static dictionary) and shared
		// across multiple SwipeViews must not keep prior SwipeView instances alive.
		[Fact]
		public void CachedSwipeItemsDoesNotKeepSwipeViewAlive()
		{
			// Simulate the repro: one long-lived SwipeItems cache shared across many SwipeViews.
			var cachedSwipeItems = new SwipeItems { new SwipeItem { Text = "Delete" } };

			// Allocate the SwipeViews in a non-inlined helper so the locals do not remain
			// rooted on the test method's stack frame in Debug builds.
			var swipeViewRefs = CreateSwipeViewsSharingCachedItems(cachedSwipeItems, 20);

			// Mutate the cached SwipeItems after the SwipeViews are no longer referenced.
			// Before the fix, the CollectionChanged/PropertyChanged subscriptions on
			// SwipeItems held a strong reference back to every SwipeView that had ever
			// used this cache, so this mutation would keep them all alive.
			cachedSwipeItems.Add(new SwipeItem { Text = "Archive" });

			ForceFullGC();

			GC.KeepAlive(cachedSwipeItems);

			Assert.All(swipeViewRefs, r => Assert.False(r.IsAlive,
				"SwipeView was kept alive by the cached SwipeItems — issue #35481 regression."));
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static List<WeakReference> CreateSwipeViewsSharingCachedItems(SwipeItems shared, int count)
		{
			var refs = new List<WeakReference>(count);
			for (int i = 0; i < count; i++)
			{
				var sv = new SwipeView { RightItems = shared };
				// Simulate a CollectionView recycling the row: the SwipeView reassigns its
				// RightItems before going out of scope, releasing the Parent back-reference
				// from the cached SwipeItems. Before the fix, the closure-based
				// CollectionChanged/PropertyChanged subscriptions on the cached SwipeItems
				// still held this SwipeView alive even after this reassignment.
				sv.RightItems = new SwipeItems();
				refs.Add(new WeakReference(sv));
			}
			return refs;
		}

		// Regression test for https://github.com/dotnet/maui/issues/35481
		// Replacing RightItems with a new SwipeItems instance must release any back-reference
		// from the previous (cached) SwipeItems to the SwipeView. Without the fix, the cached
		// SwipeItems' CollectionChanged/PropertyChanged delegates kept the SwipeView alive
		// even after it was logically unhooked.
		[Fact]
		public void ReplacingCachedSwipeItemsReleasesPreviousOwnerReference()
		{
			// Cache: held by external code (the user's static dictionary in the repro).
			var cachedRightItems = new SwipeItems { new SwipeItem { Text = "Done" } };

			var swipeViewRef = CreateSwipeViewAssignThenReplace(cachedRightItems);

			// Mutate the cached SwipeItems after the SwipeView is unhooked, just like the repro.
			cachedRightItems.Add(new SwipeItem { Text = "Archive" });

			ForceFullGC();

			GC.KeepAlive(cachedRightItems);

			Assert.False(swipeViewRef.IsAlive,
				"Replaced SwipeView was kept alive by its previously-assigned cached SwipeItems — issue #35481 regression.");
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static WeakReference CreateSwipeViewAssignThenReplace(SwipeItems cachedRightItems)
		{
			var sv = new SwipeView { RightItems = cachedRightItems };
			// Replace the assignment — the previous (cached) SwipeItems is now logically
			// unhooked but kept alive by the caller. It must not retain the SwipeView.
			sv.RightItems = new SwipeItems { new SwipeItem { Text = "Replaced" } };
			return new WeakReference(sv);
		}

		[Fact]
		public void SwipeItemIconColorDefaultsToNull()
		{
			Assert.Null(new SwipeItem().IconColor);
		}

		[Fact]
		public void ImageIconKeepsItsOwnColorsWhenIconColorIsNotSet()
		{
			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.White,
				IconImageSource = "icon.png"
			};

			Assert.Null(((ISwipeItemMenuItem)swipeItem).GetIconTintColor());
		}

		[Fact]
		public void ImageIconIsTintedWhenIconColorIsSet()
		{
			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.White,
				IconImageSource = "icon.png",
				IconColor = Colors.Red
			};

			Assert.Equal(Colors.Red, ((ISwipeItemMenuItem)swipeItem).GetIconTintColor());
		}

		[Fact]
		public void FontIconUsesItsOwnColorWhenIconColorIsNotSet()
		{
			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.White,
				IconImageSource = new FontImageSource { Glyph = "A", Color = Colors.Green }
			};

			Assert.Equal(Colors.Green, ((ISwipeItemMenuItem)swipeItem).GetIconTintColor());
		}

		[Theory]
		// A dark background needs a light glyph, a light background needs a dark one.
		[InlineData(false, "#000000")]
		[InlineData(true, "#FFFFFF")]
		public void ColorlessFontIconContrastsWithTheBackground(bool darkBackground, string expected)
		{
			var swipeItem = new SwipeItem
			{
				BackgroundColor = darkBackground ? Colors.Black : Colors.White,
				IconImageSource = new FontImageSource { Glyph = "A" }
			};

			Assert.Equal(Color.FromArgb(expected), ((ISwipeItemMenuItem)swipeItem).GetIconTintColor());
		}

		[Fact]
		public void IconColorOverridesTheFontImageSourceColor()
		{
			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.White,
				IconImageSource = new FontImageSource { Glyph = "A", Color = Colors.Green },
				IconColor = Colors.Red
			};

			Assert.Equal(Colors.Red, ((ISwipeItemMenuItem)swipeItem).GetIconTintColor());
		}

		[Fact]
		public void SwipeItemTextColorDefaultsToNull()
		{
			Assert.Null(new SwipeItem().TextColor);
		}

		[Fact]
		public void TextColorFallsBackToNullWhenBackgroundIsUnset()
		{
			var swipeItem = new SwipeItem
			{
				Text = "Delete"
			};

			Assert.Null(((ISwipeItemMenuItem)swipeItem).GetTextColor());
		}

		[Fact]
		public void ExplicitTextColorIsRespected()
		{
			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.White,
				Text = "Delete",
				TextColor = Colors.Red
			};

			Assert.Equal(Colors.Red, ((ISwipeItemMenuItem)swipeItem).GetTextColor());
			Assert.Equal(Colors.Red, ((ITextStyle)swipeItem).TextColor);
		}

		[Fact]
		public void TextColorIsNullWhenFontImageSourceHasItsOwnColor()
		{
			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.White,
				Text = "Delete",
				IconImageSource = new FontImageSource { Glyph = "A", Color = Colors.Green }
			};

			Assert.Null(((ISwipeItemMenuItem)swipeItem).GetTextColor());
		}

		[Theory]
		// A dark background needs light text, a light background needs dark text.
		[InlineData(false, "#000000")]
		[InlineData(true, "#FFFFFF")]
		public void TextColorContrastsWithTheBackground(bool darkBackground, string expected)
		{
			var swipeItem = new SwipeItem
			{
				BackgroundColor = darkBackground ? Colors.Black : Colors.White,
				Text = "Delete"
			};

			Assert.Equal(Color.FromArgb(expected), ((ISwipeItemMenuItem)swipeItem).GetTextColor());
		}

		[Fact]
		public void ExplicitTextColorOverridesFontImageSourceColor()
		{
			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.White,
				Text = "Delete",
				IconImageSource = new FontImageSource { Glyph = "A", Color = Colors.Green },
				TextColor = Colors.Red
			};

			Assert.Equal(Colors.Red, ((ISwipeItemMenuItem)swipeItem).GetTextColor());
		}

		// A colorless font icon derives its tint from TextColor, so the TextColor mapper must
		// route through the IconColor mapper chain after initial mapping has completed.
		[Fact]
		public void ChangingTextColorRefreshesIconForColorlessFontIcon()
		{
			var swipeItem = new SwipeItem
			{
				IconImageSource = new FontImageSource { Glyph = "A" }
			};
			var handler = Substitute.For<ISwipeItemMenuItemHandler>();
			handler.VirtualView.Returns((ISwipeItemMenuItem)swipeItem);
			swipeItem.Handler = handler;
			handler.ClearReceivedCalls();

			swipeItem.TextColor = Colors.Red;
			SwipeItemMenuItemHandler.UpdateTextColorIconDependency(handler, (ISwipeItemMenuItem)swipeItem);

			handler.Received(1).UpdateValue(nameof(ITextStyle.TextColor));
			handler.Received(1).UpdateValue(nameof(ISwipeItemMenuItemIconColor.IconColor));
			handler.DidNotReceive().UpdateValue(nameof(IMenuElement.Source));
		}

		// Discriminating test for the IFontImageSource (interface, not concrete FontImageSource) guard:
		// a custom ImageSource implementing IFontImageSource with a null Color must still trigger the
		// cross-key icon refresh. This fails if the guard regresses to the concrete-type check.
		[Fact]
		public void ChangingTextColorRefreshesIconForCustomColorlessFontImageSource()
		{
			var swipeItem = new SwipeItem
			{
				IconImageSource = new CustomFontImageSource()
			};
			var handler = Substitute.For<ISwipeItemMenuItemHandler>();
			handler.VirtualView.Returns((ISwipeItemMenuItem)swipeItem);
			swipeItem.Handler = handler;
			handler.ClearReceivedCalls();

			swipeItem.TextColor = Colors.Red;
			SwipeItemMenuItemHandler.UpdateTextColorIconDependency(handler, (ISwipeItemMenuItem)swipeItem);

			handler.Received(1).UpdateValue(nameof(ISwipeItemMenuItemIconColor.IconColor));
			handler.DidNotReceive().UpdateValue(nameof(IMenuElement.Source));
		}

		[Fact]
		public void ChangingTextColorDoesNotRefreshIconWhenIconColorIsExplicit()
		{
			var swipeItem = new SwipeItem
			{
				IconColor = Colors.Blue,
				IconImageSource = new FontImageSource { Glyph = "A" }
			};
			var handler = Substitute.For<ISwipeItemMenuItemHandler>();
			handler.VirtualView.Returns((ISwipeItemMenuItem)swipeItem);
			swipeItem.Handler = handler;
			handler.ClearReceivedCalls();

			swipeItem.TextColor = Colors.Red;
			SwipeItemMenuItemHandler.UpdateTextColorIconDependency(handler, (ISwipeItemMenuItem)swipeItem);

			handler.Received(1).UpdateValue(nameof(ITextStyle.TextColor));
			handler.DidNotReceive().UpdateValue(nameof(ISwipeItemMenuItemIconColor.IconColor));
			handler.DidNotReceive().UpdateValue(nameof(IMenuElement.Source));
		}

		[Fact]
		public void ChangingTextColorDoesNotRefreshIconWhenFontIconHasItsOwnColor()
		{
			var swipeItem = new SwipeItem
			{
				IconImageSource = new FontImageSource { Glyph = "A", Color = Colors.Green }
			};
			var handler = Substitute.For<ISwipeItemMenuItemHandler>();
			handler.VirtualView.Returns((ISwipeItemMenuItem)swipeItem);
			swipeItem.Handler = handler;
			handler.ClearReceivedCalls();

			swipeItem.TextColor = Colors.Red;
			SwipeItemMenuItemHandler.UpdateTextColorIconDependency(handler, (ISwipeItemMenuItem)swipeItem);

			handler.DidNotReceive().UpdateValue(nameof(ISwipeItemMenuItemIconColor.IconColor));
			handler.DidNotReceive().UpdateValue(nameof(IMenuElement.Source));
		}

		[Fact]
		public void ChangingTextColorDoesNotRefreshIconForNonFontIcon()
		{
			var swipeItem = new SwipeItem
			{
				IconImageSource = "icon.png"
			};
			var handler = Substitute.For<ISwipeItemMenuItemHandler>();
			handler.VirtualView.Returns((ISwipeItemMenuItem)swipeItem);
			swipeItem.Handler = handler;
			handler.ClearReceivedCalls();

			swipeItem.TextColor = Colors.Red;
			SwipeItemMenuItemHandler.UpdateTextColorIconDependency(handler, (ISwipeItemMenuItem)swipeItem);

			handler.DidNotReceive().UpdateValue(nameof(ISwipeItemMenuItemIconColor.IconColor));
			handler.DidNotReceive().UpdateValue(nameof(IMenuElement.Source));
		}

		// Element.OnBindablePropertySetCompleted fires the same-key mapper update automatically, so the
		// property callbacks must not invoke it again (which would reload the icon twice).
		[Fact]
		public void SettingIconColorInvokesIconMapperOnce()
		{
			var swipeItem = new SwipeItem();
			var handler = Substitute.For<IElementHandler>();
			swipeItem.Handler = handler;
			handler.ClearReceivedCalls();

			swipeItem.IconColor = Colors.Red;

			handler.Received(1).UpdateValue(nameof(ISwipeItemMenuItemIconColor.IconColor));
		}

		[Fact]
		public void SettingBackgroundColorInvokesBackgroundMapperOnce()
		{
			var swipeItem = new SwipeItem();
			var handler = Substitute.For<IElementHandler>();
			swipeItem.Handler = handler;
			handler.ClearReceivedCalls();

			swipeItem.BackgroundColor = Colors.Red;

			handler.Received(1).UpdateValue(nameof(ISwipeItemMenuItem.Background));
		}

		[Fact]
		public void BackgroundMapperRefreshesTextColorDependency()
		{
			var handler = Substitute.For<ISwipeItemMenuItemHandler>();

			SwipeItemMenuItemHandler.UpdateBackgroundColorDependencies(handler);

			handler.Received(1).UpdateValue(nameof(ITextStyle.TextColor));
			handler.DidNotReceive().UpdateValue(nameof(IMenuElement.Source));
		}

		[Fact]
		public void InitialIconColorMappingDoesNotReloadSource()
		{
			var swipeItem = new SwipeItem { IconImageSource = "icon.png" };
			var handler = new TestSwipeItemMenuItemHandler(
				(ISwipeItemMenuItem)swipeItem,
				ElementHandlerState.MappingProperties);

			SwipeItemMenuItemHandler.MapIconColor(handler, (ISwipeItemMenuItem)swipeItem);
			Assert.Empty(handler.UpdatedProperties);

			handler.State = ElementHandlerState.Connected;
			SwipeItemMenuItemHandler.MapIconColor(handler, (ISwipeItemMenuItem)swipeItem);
			Assert.Equal(new[] { nameof(IMenuElement.Source) }, handler.UpdatedProperties);
		}

		[Fact]
		public void InitialTextColorMappingDoesNotReloadSource()
		{
			var swipeItem = new SwipeItem
			{
				IconImageSource = new FontImageSource { Glyph = "A" }
			};
			var handler = new TestSwipeItemMenuItemHandler(
				(ISwipeItemMenuItem)swipeItem,
				ElementHandlerState.MappingProperties);

			SwipeItemMenuItemHandler.UpdateTextColorIconDependency(handler, (ISwipeItemMenuItem)swipeItem);
			Assert.Empty(handler.UpdatedProperties);

			handler.State = ElementHandlerState.Connected;
			SwipeItemMenuItemHandler.UpdateTextColorIconDependency(handler, (ISwipeItemMenuItem)swipeItem);
			Assert.Equal(new[] { nameof(ISwipeItemMenuItemIconColor.IconColor) }, handler.UpdatedProperties);
		}

		[Fact]
		public void SettingTextColorInvokesTextColorMapperOnce()
		{
			var swipeItem = new SwipeItem();
			var handler = Substitute.For<IElementHandler>();
			swipeItem.Handler = handler;
			handler.ClearReceivedCalls();

			swipeItem.TextColor = Colors.Red;

			handler.Received(1).UpdateValue(nameof(ITextStyle.TextColor));
		}

		static void ForceFullGC()
		{
			for (int i = 0; i < 5; i++)
			{
				GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
				GC.WaitForPendingFinalizers();
				GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
			}
		}
		[Fact]
		public void SharedContentDoesNotKeepSwipeViewsAlive()
		{
			var sharedContent = new BoxView();
			var swipeViewRefs = CreateSwipeViewsSharingContent(sharedContent, 20);

			ForceFullGC();

			GC.KeepAlive(sharedContent);

			Assert.All(swipeViewRefs, reference => Assert.False(reference.IsAlive,
				"SwipeView was kept alive by shared content."));
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static List<WeakReference> CreateSwipeViewsSharingContent(View sharedContent, int count)
		{
			var references = new List<WeakReference>(count);
			for (int i = 0; i < count; i++)
			{
				var swipeView = new SwipeView { Content = sharedContent };
				references.Add(new WeakReference(swipeView));
			}

			return references;
		}

		// A custom ImageSource that implements IFontImageSource without being the concrete
		// FontImageSource, used to verify the icon-tint guard keys off the interface, not the type.
		sealed class CustomFontImageSource : ImageSource, IFontImageSource
		{
			Color IFontImageSource.Color => null;
			Font IFontImageSource.Font => Font.Default;
			string IFontImageSource.Glyph => "A";
		}

		sealed class TestSwipeItemMenuItemHandler : ISwipeItemMenuItemHandler, IElementHandlerStateExhibitor
		{
			public TestSwipeItemMenuItemHandler(ISwipeItemMenuItem virtualView, ElementHandlerState state)
			{
				VirtualView = virtualView;
				State = state;
			}

			public IMauiContext MauiContext => null;

			public object PlatformView { get; } = new();

			public ImageSourcePartLoader SourceLoader => null;

			public ElementHandlerState State { get; set; }

			public List<string> UpdatedProperties { get; } = new();

			public ISwipeItemMenuItem VirtualView { get; private set; }

			IElement IElementHandler.VirtualView => VirtualView;

			public void DisconnectHandler()
			{
			}

			public void Invoke(string command, object args = null)
			{
			}

			public void SetMauiContext(IMauiContext mauiContext)
			{
			}

			public void SetVirtualView(IElement view)
			{
				VirtualView = (ISwipeItemMenuItem)view;
			}

			public void UpdateValue(string property)
			{
				UpdatedProperties.Add(property);
			}
		}
	}
}
