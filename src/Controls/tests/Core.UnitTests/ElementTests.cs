using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class TestElement
		: Element
	{
		/// <summary>Bindable property for <see cref="ClassId"/>.</summary>
		public static readonly BindableProperty TrackPropertyChangedDelegateProperty = BindableProperty.Create(nameof(TestElement), typeof(int), typeof(Element), 0, propertyChanged: OnTrackPropertyChangedDelegate);


		public TestElement()
		{
			internalChildren.CollectionChanged += OnChildrenChanged;
		}

		void OnChildrenChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			if (e.NewItems != null)
			{
				foreach (Element element in e.NewItems)
					OnChildAdded(element);
			}

			if (e.OldItems != null)
			{
				foreach (Element element in e.OldItems)
					OnChildRemoved(element, -1);
			}
		}

		public IList<Element> Children
		{
			get { return internalChildren; }
		}

		private protected override IList<Element> LogicalChildrenInternalBackingStore
			=> internalChildren;

		readonly ObservableCollection<Element> internalChildren = new ObservableCollection<Element>();


		public int TrackPropertyChangedDelegate
		{
			get => (int)GetValue(TrackPropertyChangedDelegateProperty);
			set => SetValue(TrackPropertyChangedDelegateProperty, value);
		}

		public event EventHandler TrackPropertyChanged;
		public int TrackPropertyChangedDelegateCount { get; private set; }
		public int TrackPropertyChangedOnPropertyChangedCount { get; private set; }
		public int TrackPropertyChangedUpdateHandlerValueCount { get; private set; }
		public int RemapForControlsCount { get; private set; }

		public void RaiseTrackPropertyChanged() => OnPropertyChanged(TrackPropertyChangedDelegateProperty.PropertyName);

		private static void OnTrackPropertyChangedDelegate(BindableObject bindable, object oldValue, object newValue)
		{
			((TestElement)bindable).TrackPropertyChangedDelegateCount++;
			((TestElement)bindable).TrackPropertyChanged?.Invoke(bindable, EventArgs.Empty);
		}

		protected override void OnPropertyChanged([CallerMemberName] string propertyName = null)
		{
			if (propertyName == TrackPropertyChangedDelegateProperty.PropertyName)
			{
				TrackPropertyChangedOnPropertyChangedCount++;
				TrackPropertyChanged?.Invoke(this, EventArgs.Empty);
			}

			base.OnPropertyChanged(propertyName);
		}

		private protected override void UpdateHandlerValue(string propertyName, bool valueChanged)
		{
			if (propertyName == TrackPropertyChangedDelegateProperty.PropertyName)
			{
				TrackPropertyChangedUpdateHandlerValueCount++;
				TrackPropertyChanged?.Invoke(this, EventArgs.Empty);
			}

			base.UpdateHandlerValue(propertyName, valueChanged);
		}

		internal override void RemapForControls()
		{
			RemapForControlsCount++;
			base.RemapForControls();
		}
	}

	sealed class TestElementHandler : IElementHandler
	{
		readonly TestElement _element;

		public TestElementHandler(TestElement element)
		{
			_element = element;
		}

		public int RemapCountWhenAttached { get; private set; }
		public object PlatformView => null;
		public IElement VirtualView { get; private set; }
		public IMauiContext MauiContext { get; private set; }

		public void SetMauiContext(IMauiContext mauiContext) => MauiContext = mauiContext;

		public void SetVirtualView(IElement view)
		{
			RemapCountWhenAttached = _element.RemapForControlsCount;
			VirtualView = view;
		}

		public void UpdateValue(string property)
		{
		}

		public void Invoke(string command, object args = null)
		{
		}

		public void DisconnectHandler()
		{
		}
	}

	public class ElementTests
		: BaseTestFixture
	{
		sealed class TrackingElementHandler : ElementHandler<TestElement, object>
		{
			static readonly IPropertyMapper<TestElement, TrackingElementHandler> Mapper =
				new PropertyMapper<TestElement, TrackingElementHandler>(ElementMapper)
				{
					[TestElement.TrackPropertyChangedDelegateProperty.PropertyName] = (handler, _) => handler.UpdateCount++
				};

			public TrackingElementHandler() : base(Mapper)
			{
			}

			public int UpdateCount { get; set; }

			protected override object CreatePlatformElement() => new object();
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void NotificationExceptionDoesNotSuppressLaterHandlerUpdate(bool throwInPropertyCallback)
		{
			var element = new TestElement();
			var handler = new TrackingElementHandler();
			handler.SetVirtualView(element);
			handler.UpdateCount = 0;
			bool shouldThrow = true;
			element.PropertyChanged += (_, e) =>
			{
				if (shouldThrow && !throwInPropertyCallback && e.PropertyName == TestElement.TrackPropertyChangedDelegateProperty.PropertyName)
					throw new InvalidOperationException("The PropertyChanged handler failed.");
			};
			element.TrackPropertyChanged += (_, _) =>
			{
				if (shouldThrow && throwInPropertyCallback && element.TrackPropertyChangedDelegateCount > 0)
					throw new InvalidOperationException("The bindable property callback failed.");
			};

			Assert.Throws<InvalidOperationException>(() => element.TrackPropertyChangedDelegate = 1);
			Assert.Equal(0, handler.UpdateCount);

			shouldThrow = false;
			element.RaiseTrackPropertyChanged();

			Assert.Equal(1, handler.UpdateCount);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void NestedClearPreservesHandlerNotificationBehavior(bool throwDuringClear)
		{
			var element = new TestElement();
			var handler = new TrackingElementHandler();
			handler.SetVirtualView(element);
			handler.UpdateCount = 0;
			bool handlingOuterNotification = false;
			bool clearing = false;
			int clearUpdates = throwDuringClear ? 0 : 1;
			int reentrantNotificationUpdates = throwDuringClear ? 0 : 1;
			element.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != TestElement.TrackPropertyChangedDelegateProperty.PropertyName)
					return;

				if (clearing && throwDuringClear)
					throw new InvalidOperationException("The nested notification failed.");

				if (handlingOuterNotification)
					return;

				handlingOuterNotification = true;
				clearing = true;
				if (throwDuringClear)
					Assert.Throws<InvalidOperationException>(() => element.ClearValue(TestElement.TrackPropertyChangedDelegateProperty));
				else
					element.ClearValue(TestElement.TrackPropertyChangedDelegateProperty);
				clearing = false;

				Assert.Equal(clearUpdates, handler.UpdateCount);
				element.RaiseTrackPropertyChanged();
				Assert.Equal(clearUpdates + reentrantNotificationUpdates, handler.UpdateCount);
			};

			element.TrackPropertyChangedDelegate = 1;
			Assert.Equal(clearUpdates + reentrantNotificationUpdates + 1, handler.UpdateCount);

			element.RaiseTrackPropertyChanged();
			Assert.Equal(clearUpdates + reentrantNotificationUpdates + 2, handler.UpdateCount);
		}

		[Fact]
		public void ValidateHandleUpdatesHappenAfterPropertyChangedDelegate()
		{
			var element = new TestElement();

			element.TrackPropertyChanged += (_, _) =>
			{
				Assert.True(element.TrackPropertyChangedUpdateHandlerValueCount <= element.TrackPropertyChangedOnPropertyChangedCount);
				Assert.True(element.TrackPropertyChangedUpdateHandlerValueCount <= element.TrackPropertyChangedDelegateCount);
			};

			element.TrackPropertyChangedDelegate = 1;
		}

		[Fact]
		public void ValidateChangingBindablePropertyDuringOnPropertyChangedStillPropagatesHandlerUpdateLater()
		{
			var element = new TestElement();


			element.PropertyChanged += (_, _) =>
			{
				if (element.TrackPropertyChangedDelegate == 1)
					element.TrackPropertyChangedDelegate = 2;
			};

			element.TrackPropertyChanged += (_, _) =>
			{
				Assert.True(element.TrackPropertyChangedUpdateHandlerValueCount <= element.TrackPropertyChangedOnPropertyChangedCount);
				Assert.True(element.TrackPropertyChangedUpdateHandlerValueCount <= element.TrackPropertyChangedDelegateCount);
			};

			element.TrackPropertyChangedDelegate = 1;
			Assert.Equal(2, element.TrackPropertyChangedUpdateHandlerValueCount);
		}

		[Fact]
		public void RemapsControlsBeforeAttachingNonElementHandler()
		{
			var element = new TestElement();
			var handler = new TestElementHandler(element);

			element.Handler = handler;

			Assert.Equal(1, handler.RemapCountWhenAttached);
		}

		[Fact]
		public void DescendantAddedLevel1()
		{
			var root = new TestElement();

			var child = new TestElement();

			bool added = false;
			root.DescendantAdded += (sender, args) =>
			{
				Assert.Same(root, sender);
				Assert.Same(child, args.Element);
				added = true;
			};

			root.Children.Add(child);
			Assert.True(added);
		}

		[Fact]
		public void DescendantAddedLevel2()
		{
			var root = new TestElement();

			var child = new TestElement();
			root.Children.Add(child);

			var child2 = new TestElement();

			bool added = false;
			root.DescendantAdded += (sender, args) =>
			{
				Assert.Same(root, sender);
				Assert.Same(child2, args.Element);
				added = true;
			};

			child.Children.Add(child2);
			Assert.True(added);
		}

		[Fact]
		public void DescendantAddedExistingChildren()
		{
			var root = new TestElement();

			var tier2 = new TestElement();

			var child = new TestElement
			{
				Children = {
					tier2
				}
			};

			bool tier1added = false;
			bool tier2added = false;
			root.DescendantAdded += (sender, args) =>
			{
				Assert.Same(root, sender);

				if (!tier1added)
					tier1added = ReferenceEquals(child, args.Element);
				if (!tier2added)
					tier2added = ReferenceEquals(tier2, args.Element);
			};

			root.Children.Add(child);

			Assert.True(tier1added);
			Assert.True(tier2added);
		}

		[Fact]
		public void DescendantEventsFollowDescendantsOrderForLargeSubtrees()
		{
			var root = new TestElement();
			var child = new TestElement();
			for (var i = 0; i < 20; i++)
			{
				var branch = new TestElement();
				branch.Children.Add(new TestElement());
				branch.Children.Add(new TestElement());
				child.Children.Add(branch);
			}

			var expected = new List<Element> { child };
			expected.AddRange(child.Descendants());
			Assert.Equal(61, expected.Count);

			var added = new List<Element>();
			var removed = new List<Element>();
			root.DescendantAdded += (sender, args) => added.Add(args.Element);
			root.DescendantRemoved += (sender, args) => removed.Add(args.Element);

			root.Children.Add(child);
			root.Children.Remove(child);

			Assert.Equal(expected, added);
			Assert.Equal(expected, removed);
		}

		[Fact]
		public void DescendantRemovedLevel1()
		{
			var root = new TestElement();

			var child = new TestElement();
			root.Children.Add(child);

			bool removed = false;
			root.DescendantRemoved += (sender, args) =>
			{
				Assert.Same(root, sender);
				Assert.Same(child, args.Element);
				removed = true;
			};

			root.Children.Remove(child);
			Assert.True(removed);
		}

		[Fact]
		public void DescendantRemovedLevel2()
		{
			var root = new TestElement();

			var child = new TestElement();
			root.Children.Add(child);

			var child2 = new TestElement();
			child.Children.Add(child2);

			bool removed = false;
			root.DescendantRemoved += (sender, args) =>
			{
				Assert.Same(root, sender);
				Assert.Same(child2, args.Element);
				removed = true;
			};

			child.Children.Remove(child2);
			Assert.True(removed);
		}

		[Fact]
		public void DescendantRemovedWithChildren()
		{
			var root = new TestElement();

			var tier2 = new TestElement();

			var child = new TestElement
			{
				Children = {
					tier2
				}
			};

			root.Children.Add(child);

			bool tier1removed = false;
			bool tier2removed = false;
			root.DescendantRemoved += (sender, args) =>
			{
				Assert.Same(root, sender);

				if (!tier1removed)
					tier1removed = ReferenceEquals(child, args.Element);
				if (!tier2removed)
					tier2removed = ReferenceEquals(tier2, args.Element);
			};

			root.Children.Remove(child);

			Assert.True(tier1removed);
			Assert.True(tier2removed);
		}

		[Fact]
		public void ChildAdded()
		{
			var root = new TestElement();

			var child = new TestElement();

			bool added = false;
			root.ChildAdded += (sender, args) =>
			{
				Assert.Same(root, sender);
				Assert.Same(child, args.Element);
				added = true;
			};

			root.Children.Add(child);
			Assert.True(added);
		}

		[Fact]
		public void ChildRemoved()
		{
			var root = new TestElement();

			var child = new TestElement();
			root.Children.Add(child);

			bool removed = false;
			root.ChildRemoved += (sender, args) =>
			{
				Assert.Same(root, sender);
				Assert.Same(child, args.Element);
				removed = true;
			};

			root.Children.Remove(child);
			Assert.True(removed);
		}

		[Fact]
		public void RealParent_ReturnsNullAfterParentGarbageCollected()
		{
			var child = new TestElement();
			WeakReference parentRef;

			// Create parent in separate scope to enable GC
			void CreateParent()
			{
				var parent = new TestElement();
				parentRef = new WeakReference(parent);
				parent.Children.Add(child);
				// parent goes out of scope here
			}

			CreateParent();

			// Force garbage collection
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			// Verify parent was collected
			Assert.False(parentRef.IsAlive);

			// RealParent should return null and not throw
			Assert.Null(child.RealParent);
		}

		[Fact]
		public void SetParent_DoesNotLogWarningWhenParentGarbageCollected()
		{
			var child = new TestElement();
			WeakReference parentRef;

			// Create parent in separate scope
			void CreateParent()
			{
				var parent = new TestElement();
				parentRef = new WeakReference(parent);
				parent.Children.Add(child);
			}

			CreateParent();

			// Force garbage collection
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			// Setting parent should not log warnings internally
			var newParent = new TestElement();
			newParent.Children.Add(child);

			Assert.Same(newParent, child.RealParent);
		}

		[Fact]
		public void LeafElementExposesSharedEmptyLogicalChildrenUntilChildIsAdded()
		{
			var parent = new BoxView();

			Assert.Same(Element.EmptyChildren, parent.LogicalChildrenInternal);
			Assert.Same(Element.EmptyChildren, ((IVisualTreeElement)parent).GetVisualChildren());

			var child = new Label();
			parent.AddLogicalChild(child);

			Assert.Equal(new Element[] { child }, parent.LogicalChildrenInternal);
			Assert.Same(parent, child.Parent);

			var children = parent.LogicalChildrenInternal;
			Assert.True(parent.RemoveLogicalChild(child));
			Assert.Empty(children);
			Assert.Null(child.Parent);
		}

		[Fact]
		public void LeafElementInsertAndClearLogicalChildren()
		{
			var parent = new BoxView();
			var first = new Label();
			var second = new Label();

			Assert.False(parent.RemoveLogicalChild(first));
			parent.ClearLogicalChildren();

			parent.InsertLogicalChild(0, second);
			parent.InsertLogicalChild(0, first);
			Assert.Equal(new Element[] { first, second }, parent.LogicalChildrenInternal);

			parent.ClearLogicalChildren();
			Assert.Empty(parent.LogicalChildrenInternal);
		}

		[Fact]
		public void RealParent_ReturnsNull_WhenNoParentSet()
		{
			var element = new TestElement();
			Assert.Null(element.RealParent);
		}

		[Fact]
		public void RealParent_IsThreadSafe_WhenAccessedConcurrently()
		{
			var element = new TestElement();
			var parent = new TestElement();
			parent.Children.Add(element);

			// Act - Create multiple threads accessing and modifying RealParent concurrently
			const int ThreadCount = 10;
			var threads = new System.Threading.Thread[ThreadCount];
			var exceptions = new List<Exception>();
			var threadBarrier = new System.Threading.Barrier(ThreadCount);

			for (int i = 0; i < ThreadCount; i++)
			{
				threads[i] = new System.Threading.Thread(() =>
				{
					try
					{
						// Synchronize threads to increase chance of concurrent access
						threadBarrier.SignalAndWait();

						// Some threads read the parent
						element.RealParent?.ToString();

						// Clear reference to parent so GC can collect it
						parent = null;

						// Force garbage collection on some threads
						GC.Collect();
						GC.WaitForPendingFinalizers();
						GC.Collect();

						// Try to access the parent again after potential collection
						element.RealParent?.ToString();
					}
					catch (Exception ex)
					{
						lock (exceptions)
						{
							exceptions.Add(ex);
						}
					}
				});
				threads[i].Start();
			}

			// Wait for all threads to complete
			foreach (var thread in threads)
			{
				thread.Join();
			}

			// Assert - No exceptions should be thrown during concurrent access
			Assert.Empty(exceptions);
		}
	}
}
