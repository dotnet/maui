using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	using StackLayout = Microsoft.Maui.Controls.Compatibility.StackLayout;

	public class BindableLayoutTests : BaseTestFixture
	{
		[Fact]
		public void TracksEmpty()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>();
			BindableLayout.SetItemsSource(layout, itemsSource);

			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact]
		public void TracksAdd()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>();
			BindableLayout.SetItemsSource(layout, itemsSource);

			itemsSource.Add(1);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact]
		public void TracksInsert()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>() { 0, 1, 2, 3, 4 };
			BindableLayout.SetItemsSource(layout, itemsSource);

			itemsSource.Insert(2, 5);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact]
		public void TracksRemove()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>() { 0, 1 };
			BindableLayout.SetItemsSource(layout, itemsSource);

			itemsSource.RemoveAt(0);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));

			itemsSource.Remove(1);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact]
		public void TracksRemoveAll()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableRangeCollection<int>(Enumerable.Range(0, 10));
			BindableLayout.SetItemsSource(layout, itemsSource);

			itemsSource.RemoveAll();
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact]
		public void TracksReplace()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>() { 0, 1, 2 };
			BindableLayout.SetItemsSource(layout, itemsSource);

			itemsSource[0] = 3;
			itemsSource[1] = 4;
			itemsSource[2] = 5;
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact]
		public void TracksMove()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>() { 0, 1 };
			BindableLayout.SetItemsSource(layout, itemsSource);

			itemsSource.Move(0, 1);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));

			itemsSource.Move(1, 0);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact]
		public void TracksMultiItemChanges()
		{
			var layout = new StackLayout { IsPlatformEnabled = true };
			var itemsSource = new RaisingList { 0, 1, 2, 3, 4 };
			BindableLayout.SetItemsSource(layout, itemsSource);

			itemsSource.InsertRange(2, 10, 11);
			itemsSource.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, new[] { 10, 11 }, 2));
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));

			itemsSource.RemoveRange(2, 2);
			itemsSource.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, new[] { 10, 11 }, 2));
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));

			// Moving two items forward: they are removed, then inserted at NewStartingIndex - (count - 1).
			itemsSource.RemoveRange(0, 2);
			itemsSource.InsertRange(2, 0, 1);
			itemsSource.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, new[] { 0, 1 }, 3, 0));
			Assert.Equal(new[] { 2, 3, 0, 1, 4 }, itemsSource.Cast<int>());
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Theory]
		[InlineData(NotifyCollectionChangedAction.Add)]
		[InlineData(NotifyCollectionChangedAction.Remove)]
		public void ChangesWithoutIndexResetChildren(NotifyCollectionChangedAction action)
		{
			var layout = new StackLayout { IsPlatformEnabled = true };
			var itemsSource = new RaisingList { 0, 1, 2 };
			BindableLayout.SetItemsSource(layout, itemsSource);

			NotifyCollectionChangedEventArgs args;
			switch (action)
			{
				case NotifyCollectionChangedAction.Add:
					itemsSource.Add(3);
					args = new NotifyCollectionChangedEventArgs(action, 3);
					break;
				default:
					itemsSource.RemoveAt(0);
					args = new NotifyCollectionChangedEventArgs(action, 0);
					break;
			}

			itemsSource.Raise(args);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact]
		public void MovingTheOnlyItemKeepsTheItemAndNotTheEmptyView()
		{
			var layout = new StackLayout { IsPlatformEnabled = true };
			var emptyView = new Label();
			BindableLayout.SetEmptyView(layout, emptyView);
			var itemsSource = new ObservableCollection<int> { 0 };
			BindableLayout.SetItemsSource(layout, itemsSource);

			itemsSource.Move(0, 0);

			Assert.Single(layout.Children);
			Assert.NotSame(emptyView, layout[0]);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact]
		public void TracksClear()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>() { 0, 1 };
			BindableLayout.SetItemsSource(layout, itemsSource);

			itemsSource.Clear();
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact]
		public void TracksNull()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>(Enumerable.Range(0, 10));
			BindableLayout.SetItemsSource(layout, itemsSource);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));

			itemsSource = null;
			BindableLayout.SetItemsSource(layout, itemsSource);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact]
		public void ItemTemplateIsSet()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>(Enumerable.Range(0, 10));
			BindableLayout.SetItemsSource(layout, itemsSource);

			BindableLayout.SetItemTemplate(layout, new DataTemplateBoxView());

			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
			Assert.Equal(itemsSource.Count, layout.Children.Cast<BoxView>().Count());
		}

		[Fact]
		public void ItemTemplateSelectorIsSet()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>(Enumerable.Range(0, 10));
			BindableLayout.SetItemsSource(layout, itemsSource);
			BindableLayout.SetItemTemplateSelector(layout, new DataTemplateSelectorFrame());

			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
			Assert.Equal(itemsSource.Count, layout.Children.Cast<Frame>().Count());
		}

		[Fact]
		public void ChangingTemplateRecreatesChildren()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>(Enumerable.Range(0, 10));
			BindableLayout.SetItemsSource(layout, itemsSource);

			BindableLayout.SetItemTemplate(layout, new DataTemplate(() => new Label()));
			Assert.All(layout.Children, c => Assert.IsType<Label>(c));

			BindableLayout.SetItemTemplate(layout, new DataTemplate(() => new Button()));
			Assert.All(layout.Children, c => Assert.IsType<Button>(c));
		}

		[Fact]
		public void ChangingItemMaintainingTemplateUpdatesBindingContextOnly()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>(Enumerable.Range(0, 10));
			BindableLayout.SetItemsSource(layout, itemsSource);
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() =>
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, ".");
				return label;
			}));

			var firstChild = layout.Children[0] as Label;
			Assert.NotNull(firstChild);
			Assert.Equal("0", firstChild.Text);

			itemsSource[0] = 42;
			var firstChildAfterChange = layout.Children[0] as Label;
			Assert.NotNull(firstChildAfterChange);
			Assert.Equal("42", firstChildAfterChange.Text);
			Assert.Same(firstChild, firstChildAfterChange);
		}

		[Fact]
		public void ChangingItemsMaintainingTemplateUpdatesBindingContextOnly()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new List<int>(Enumerable.Range(0, 10));
			BindableLayout.SetItemsSource(layout, itemsSource);
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() =>
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, ".");
				return label;
			}));

			var children = layout.Children.Cast<Label>().ToList();
			BindableLayout.SetItemsSource(layout, new List<int>(Enumerable.Range(10, 10)));

			var childrenAfterChange = layout.Children.Cast<Label>().ToList();
			for (var i = 0; i < children.Count; i++)
			{
				Assert.Same(children[i], childrenAfterChange[i]);
				Assert.Equal((i + 10).ToString(), childrenAfterChange[i].Text);
			}
		}

		[Fact]
		public void ChangingItemsRemovesExceedingChildren()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new List<int>(Enumerable.Range(0, 10));
			BindableLayout.SetItemsSource(layout, itemsSource);
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() => new Label()));

			var children = layout.Children.ToList();
			BindableLayout.SetItemsSource(layout, new List<int>(Enumerable.Range(0, 5)));

			var childrenAfterChange = layout.Children.ToList();
			Assert.Equal(5, childrenAfterChange.Count);

			for (int i = 0; i < 5; i++)
			{
				Assert.Same(children[i], childrenAfterChange[i]);
			}

			for (int i = 5; i < 10; i++)
			{
				Assert.Null(children[i].BindingContext);
			}
		}

		[Fact]
		public void ContainerIsPassedInSelectTemplate()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>(Enumerable.Range(0, 10));
			BindableLayout.SetItemsSource(layout, itemsSource);

			int containerPassedCount = 0;
			BindableLayout.SetItemTemplateSelector(layout, new MyDataTemplateSelectorTest((item, container) =>
			{
				if (container == layout)
					++containerPassedCount;
				return null;
			}));

			Assert.Equal(containerPassedCount, itemsSource.Count);
		}

		[Fact]
		public void ItemTemplateTakesPrecendenceOverItemTemplateSelector()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>(Enumerable.Range(0, 10));
			BindableLayout.SetItemsSource(layout, itemsSource);
			BindableLayout.SetItemTemplate(layout, new DataTemplateBoxView());
			BindableLayout.SetItemTemplateSelector(layout, new DataTemplateSelectorFrame());

			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
			Assert.Equal(itemsSource.Count, layout.Children.Cast<BoxView>().Count());
		}

		[Fact]
		public void ItemsSourceTakePrecendenceOverLayoutChildren()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			layout.Children.Add(new Label());
			layout.Children.Add(new Label());
			layout.Children.Add(new Label());

			var itemsSource = new ObservableCollection<int>(Enumerable.Range(0, 10));
			BindableLayout.SetItemsSource(layout, itemsSource);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact, Category(TestCategory.Memory)]
		public async Task LayoutIsGarbageCollectedAfterItsRemoved()
		{
			var pageRoot = new Grid();
			var page = new ContentPage() { Content = pageRoot };

			WeakReference CreateReference()
			{
				var layout = new StackLayout { IsPlatformEnabled = true };

				var itemsSource = new ObservableCollection<int>(Enumerable.Range(0, 10));
				BindableLayout.SetItemsSource(layout, itemsSource);
				pageRoot.Children.Add(layout);
				var reference = new WeakReference(layout);
				pageRoot.Children.Remove(layout);
				return reference;
			}

			var weakReference = CreateReference();

			await TestHelpers.Collect();

			Assert.False(weakReference.IsAlive);

			// Ensure that the ContentPage isn't collected during the test
			GC.KeepAlive(page);
		}

		[Fact]
		public void ThrowsExceptionOnUsingDataTemplateSelectorForItemTemplate()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>(Enumerable.Range(0, 10));
			BindableLayout.SetItemsSource(layout, itemsSource);

			Assert.Throws<NotSupportedException>(() => BindableLayout.SetItemTemplate(layout, new DataTemplateSelectorFrame()));
		}

		[Fact]
		public void DontTrackAfterItemsSourceChanged()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>(Enumerable.Range(0, 10));
			BindableLayout.SetItemsSource(layout, itemsSource);
			BindableLayout.SetItemsSource(layout, new ObservableCollection<int>(Enumerable.Range(0, 10)));

			bool wasCalled = false;
			layout.ChildAdded += (_, __) => wasCalled = true;
			itemsSource.Add(11);
			Assert.False(wasCalled);
		}

		[Fact]
		public void WorksWithNullItems()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int?>(Enumerable.Range(0, 10).Cast<int?>());
			itemsSource.Add(null);
			BindableLayout.SetItemsSource(layout, itemsSource);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact]
		public void WorksWithDuplicateItems()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>(Enumerable.Range(0, 10));
			foreach (int item in itemsSource.ToList())
			{
				itemsSource.Add(item);
			}

			BindableLayout.SetItemsSource(layout, itemsSource);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));

			itemsSource.Remove(0);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact]
		public void RemovesEmptyViewWhenAddingTheFirstItem()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>();

			var emptyView = new Label();
			BindableLayout.SetEmptyView(layout, emptyView);

			BindableLayout.SetItemsSource(layout, itemsSource);
			Assert.Single(layout.Children);
			Assert.Equal(emptyView, layout[0]);

			itemsSource.Add(0);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));
		}

		[Fact]
		public void AddsEmptyViewWhenRemovingRemainingItem()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			var itemsSource = new ObservableCollection<int>(Enumerable.Range(0, 1));

			var emptyView = new Label();
			BindableLayout.SetEmptyView(layout, emptyView);

			BindableLayout.SetItemsSource(layout, itemsSource);
			Assert.True(IsLayoutWithItemsSource(itemsSource, layout));

			itemsSource.RemoveAt(0);
			Assert.Single(layout.Children);
			Assert.Equal(emptyView, layout[0]);
		}

		[Fact]
		public void ValidateBindableProperties()
		{
			var layout = new StackLayout
			{
				IsPlatformEnabled = true,
			};

			// EmptyView
			object emptyView = new object();
			BindableLayout.SetEmptyView(layout, emptyView);

			Assert.Equal(emptyView, BindableLayout.GetEmptyView(layout));
			Assert.Equal(emptyView, layout.GetValue(BindableLayout.EmptyViewProperty));

			// EmptyViewTemplateProperty
			DataTemplate emptyViewTemplate = new DataTemplate(typeof(Label));
			BindableLayout.SetEmptyViewTemplate(layout, emptyViewTemplate);

			Assert.Equal(emptyViewTemplate, BindableLayout.GetEmptyViewTemplate(layout));
			Assert.Equal(emptyViewTemplate, layout.GetValue(BindableLayout.EmptyViewTemplateProperty));


			// ItemsSourceProperty
			IEnumerable itemsSource = Array.Empty<object>();
			BindableLayout.SetItemsSource(layout, itemsSource);

			Assert.Equal(itemsSource, BindableLayout.GetItemsSource(layout));
			Assert.Equal(itemsSource, layout.GetValue(BindableLayout.ItemsSourceProperty));

			// ItemTemplateProperty
			DataTemplate itemTemplate = new DataTemplate(typeof(Label));
			BindableLayout.SetItemTemplate(layout, itemTemplate);

			Assert.Equal(itemTemplate, BindableLayout.GetItemTemplate(layout));
			Assert.Equal(itemTemplate, layout.GetValue(BindableLayout.ItemTemplateProperty));


			// ItemTemplateSelectorProperty
			var itemTemplateSelector = new DataTemplateSelectorFrame();
			BindableLayout.SetItemTemplateSelector(layout, itemTemplateSelector);

			Assert.Equal(itemTemplateSelector, BindableLayout.GetItemTemplateSelector(layout));
			Assert.Equal(itemTemplateSelector, layout.GetValue(BindableLayout.ItemTemplateSelectorProperty));
		}

		[Fact]
		public async Task ItemViewBindingContextIsSetToNullOnClear()
		{
			var list = new ObservableCollection<string> { "Foo" };

			var layout = new StackLayout { IsPlatformEnabled = true };
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() => new Label()));
			BindableLayout.SetItemsSource(layout, list);

			// Verify that the item view is bound to collection item
			var itemView = layout.Children.FirstOrDefault() as Label;
			Assert.NotNull(itemView);
			Assert.Equal(list[0], itemView.BindingContext);

			// Clear collection by setting it to null
			BindableLayout.SetItemsSource(layout, null);

			// Verify item view binding context is null
			Assert.Null(itemView.BindingContext);
		}

		[Fact]
		public async Task ItemViewBindingContextIsSetToNullOnRemove()
		{
			var list = new ObservableCollection<string> { "Foo" };

			var layout = new StackLayout { IsPlatformEnabled = true };
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() => new Label()));
			BindableLayout.SetItemsSource(layout, list);

			// Verify that the item view is bound to collection item
			var itemView = layout.Children.FirstOrDefault() as Label;
			Assert.NotNull(itemView);
			Assert.Equal(list[0], itemView.BindingContext);

			// Remove the item
			list.RemoveAt(0);

			// Verify item view binding context is null
			Assert.Null(itemView.BindingContext);
		}

		[Fact]
		public async Task EmptyViewTemplateContentInheritsLayoutBindingContext()
		{
			var list = new ObservableCollection<string>();

			var bindingContext = "Foo";

			var layout = new StackLayout { IsPlatformEnabled = true, BindingContext = bindingContext };
			BindableLayout.SetEmptyViewTemplate(layout, new DataTemplate(() => new Label()));
			BindableLayout.SetItemsSource(layout, list);

			// Verify that the empty view is bound to layout's binding context
			var emptyView = layout.Children.FirstOrDefault() as Label;
			Assert.NotNull(emptyView);
			Assert.Equal(bindingContext, emptyView.BindingContext);

			// Change binding context on layout
			layout.BindingContext = bindingContext = "Bar";

			// Verify empty view inherited the binding context
			Assert.Equal(bindingContext, emptyView.BindingContext);
		}

		[Fact]
		public void EmptyViewTemplateSelectorUsesEmptyViewAndLayout()
		{
			var firstEmptyView = new object();
			var secondEmptyView = new object();
			var firstTemplate = new DataTemplate(() => new Label { Text = "First" });
			var secondTemplate = new DataTemplate(() => new Button { Text = "Second" });
			var layout = new VerticalStackLayout { BindingContext = "Layout context" };
			var items = new ObservableCollection<string>();
			BindableLayout.SetItemsSource(layout, items);
			BindableLayout.SetEmptyView(layout, firstEmptyView);
			BindableLayout.SetEmptyViewTemplate(layout, new MyDataTemplateSelectorTest((item, container) =>
			{
				Assert.Same(layout, container);
				return item == firstEmptyView ? firstTemplate : secondTemplate;
			}));

			var firstView = Assert.IsType<Label>(Assert.Single(layout.Children));
			Assert.Equal("First", firstView.Text);
			Assert.Equal(layout.BindingContext, firstView.BindingContext);

			items.Add("item");
			BindableLayout.SetEmptyView(layout, secondEmptyView);
			Assert.IsType<Label>(Assert.Single(layout.Children));

			items.Clear();
			var secondView = Assert.IsType<Button>(Assert.Single(layout.Children));
			Assert.Equal("Second", secondView.Text);
			Assert.Equal(layout.BindingContext, secondView.BindingContext);

			BindableLayout.SetEmptyView(layout, firstEmptyView);
			Assert.IsType<Label>(Assert.Single(layout.Children));
		}

		[Fact]
		public void EmptyViewTemplateSelectorReceivesNullEmptyView()
		{
			var layout = new StackLayout { IsPlatformEnabled = true, BindingContext = "Layout context" };
			var nullTemplate = new DataTemplate(() => new Label { Text = "Null" });
			var valueTemplate = new DataTemplate(() => new Button());
			object selectedItem = new object();
			BindableLayout.SetEmptyViewTemplate(layout, new MyDataTemplateSelectorTest((item, container) =>
			{
				Assert.Same(layout, container);
				selectedItem = item;
				return item == null ? nullTemplate : valueTemplate;
			}));

			Assert.Null(selectedItem);
			var emptyView = Assert.IsType<Label>(Assert.Single(layout.Children));
			Assert.Equal("Null", emptyView.Text);
			Assert.Equal(layout.BindingContext, emptyView.BindingContext);

			BindableLayout.SetEmptyView(layout, "value");
			Assert.Equal("value", selectedItem);
			Assert.IsType<Button>(Assert.Single(layout.Children));

			BindableLayout.SetEmptyView(layout, null);
			Assert.Null(selectedItem);
			Assert.IsType<Label>(Assert.Single(layout.Children));
		}

		[Fact]
		public async Task DoesNotLeak()
		{
			var list = new ObservableCollection<string> { "Foo", "Bar", "Baz" };
			var (controllerRef, proxyRef) = CreateBindableLayout(list);

			Assert.False(await controllerRef.WaitForCollect(), "BindableLayoutController should not be alive!");
			Assert.False(await proxyRef.WaitForCollect(), "WeakCollectionChangedProxy should not be alive!");
			GC.KeepAlive(list);
		}

		[Fact, Category(TestCategory.Memory)]
		public void ControllerIsCollectedWithoutWaitingForFinalization()
		{
			var list = new ObservableCollection<string> { "Foo", "Bar", "Baz" };
			var controllerRef = CreateBindableLayoutController(list);

			// A long weak reference stays alive while its target waits in the finalization queue, so this fails
			// if the controller is finalizable: it would keep its items source, templates and empty view alive
			// for another collection.
			GC.Collect();

			Assert.False(controllerRef.IsAlive, "BindableLayoutController survived a collection because it is finalizable.");
			GC.KeepAlive(list);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateBindableLayoutController(ObservableCollection<string> list)
		{
			var layout = new StackLayout { IsPlatformEnabled = true };
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() => new Label()));
			BindableLayout.SetItemsSource(layout, list);
			Assert.Equal(list.Count, layout.Children.Count);

			return new WeakReference(BindableLayout.GetBindableLayoutController(layout), trackResurrection: true);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static (WeakReference controllerRef, WeakReference proxyRef) CreateBindableLayout(ObservableCollection<string> list)
		{
			var layout = new StackLayout { IsPlatformEnabled = true };
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() => new Label()));
			BindableLayout.SetItemsSource(layout, list);

			var controller = BindableLayout.GetBindableLayoutController(layout);

			// BindableLayoutController._collectionChangedProxy
			var flags = BindingFlags.NonPublic | BindingFlags.Instance;
			var proxy = controller.GetType().GetField("_collectionChangedProxy", flags).GetValue(controller);
			Assert.NotNull(proxy);

			return (new WeakReference(controller), new WeakReference(proxy));
		}

		[Fact("BindableLayout Still Updates after a GC")]
		public async Task UpdatesAfterGC()
		{
			var list = new ObservableCollection<string> { "Foo", "Bar" };
			var layout = new StackLayout { IsPlatformEnabled = true };
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() => new Label()));
			BindableLayout.SetItemsSource(layout, list);

			Assert.Equal(2, layout.Children.Count);

			await TestHelpers.Collect();

			list.Add("Baz");
			Assert.Equal(3, layout.Children.Count);
		}

		[Fact("BindableLayout disconnects handlers when removing views")]
		public void DisconnectsHandlersWhenRemovingViews()
		{
			var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<ContentPage>(static _ => new HandlerStub()))
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<Button>(static _ => new HandlerStub()))
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<VerticalStackLayout>(static _ => new BindableLayoutHandlerStub()))
				.Build();

			MauiContext mauiContext = new MauiContext(mauiApp.Services);

			var bindableLayout = new VerticalStackLayout();
			var items = new ObservableCollection<int>(Enumerable.Range(0, 10));
			BindableLayout.SetItemsSource(bindableLayout, items);
			BindableLayout.SetItemTemplate(bindableLayout, new DataTemplate(() => new Button()));
			BindableLayout.SetEmptyView(bindableLayout, new Button());

			bindableLayout.ToHandler(mauiContext);

			// Ensure we have the handlers on all elements
			Assert.All(bindableLayout.Children, c => Assert.NotNull(c.Handler));

			// Test removal of an item
			var lastChildIndex = items.Count - 1;
			var lastChild = bindableLayout[lastChildIndex];
			items.RemoveAt(lastChildIndex);
			Assert.Null(lastChild.Handler);

			// Test removal of all items
			var children = bindableLayout.Children.ToList();
			items.Clear();
			Assert.All(children, c => Assert.Null(c.Handler));

			// Test removal of empty view
			var emptyView = bindableLayout.FirstOrDefault() as Button;
			Assert.NotNull(emptyView);
			Assert.NotNull(emptyView.Handler);
			items.Add(1000);
			Assert.Null(emptyView.Handler);

			// Test replacing the items source with an empty enumerable
			lastChildIndex = 0;
			lastChild = bindableLayout[lastChildIndex];
			BindableLayout.SetItemsSource(bindableLayout, Enumerable.Empty<int>());
			Assert.Null(lastChild.Handler);
			Assert.NotNull(emptyView.Handler);
		}

		class BindableLayoutHandlerStub : HandlerStub
		{
			public static CommandMapper<IView, IViewHandler> CommandMapper = new()
			{
				[nameof(ILayoutHandler.Add)] = MapCreatePlatformHandler,
				[nameof(ILayoutHandler.Insert)] = MapCreatePlatformHandler,
			};

			static void MapCreatePlatformHandler(IViewHandler handler, IView view, object arg)
			{
				if (arg is LayoutHandlerUpdate args)
				{
					args.View.ToHandler(handler.MauiContext!);
				}
			}

			public BindableLayoutHandlerStub() : base(new PropertyMapper<IView>(), CommandMapper)
			{
			}

			public override void SetVirtualView(IView view)
			{
				base.SetVirtualView(view);
				var bindableLayout = (IBindableLayout)view;
				foreach (var child in bindableLayout.Children.OfType<IView>())
				{
					child.ToHandler(MauiContext!);
				}
			}
		}

		// Checks if for every item in the items source there's a corresponding view
		static bool IsLayoutWithItemsSource(IEnumerable itemsSource, Compatibility.Layout layout)
		{
			if (itemsSource == null)
			{
				return layout.InternalChildren.Count == 0;
			}

			int i = 0;
			foreach (object item in itemsSource)
			{
				if (BindableLayout.GetItemTemplate(layout) is DataTemplate dataTemplate ||
					BindableLayout.GetItemTemplateSelector(layout) is DataTemplateSelector dataTemplateSelector)
				{
					if (!Equals(item, layout.InternalChildren[i].BindingContext))
					{
						return false;
					}
				}
				else
				{
					if (!Equals(item?.ToString(), ((Label)layout.InternalChildren[i]).Text))
					{
						return false;
					}
				}

				++i;
			}

			return layout.InternalChildren.Count == i;
		}

		class DataTemplateBoxView : DataTemplate
		{
			public DataTemplateBoxView() : base(() => new BoxView())
			{
			}
		}

		class DataTemplateFrame : DataTemplate
		{
			public DataTemplateFrame() : base(() => new Frame())
			{
			}
		}

		class DataTemplateSelectorFrame : DataTemplateSelector
		{
			DataTemplateFrame dt = new DataTemplateFrame();

			protected override DataTemplate OnSelectTemplate(object item, BindableObject container)
			{
				return dt;
			}
		}

		class ObservableRangeCollection<T> : ObservableCollection<T>
		{
			public ObservableRangeCollection(IEnumerable<T> collection)
				: base(collection)
			{
			}

			public void RemoveAll()
			{
				CheckReentrancy();

				var changedItems = new List<T>(Items);
				foreach (var i in changedItems)
					Items.Remove(i);

				OnPropertyChanged(new PropertyChangedEventArgs("Count"));
				OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, changedItems, 0));
			}
		}

		// A list that raises only the collection change events a test passes to Raise.
		class RaisingList : List<int>, INotifyCollectionChanged
		{
			public event NotifyCollectionChangedEventHandler CollectionChanged;

			public void InsertRange(int index, params int[] items) => base.InsertRange(index, items);

			public void Raise(NotifyCollectionChangedEventArgs args) => CollectionChanged?.Invoke(this, args);
		}

		class MyDataTemplateSelectorTest : DataTemplateSelector
		{
			readonly Func<object, BindableObject, DataTemplate> _func;

			public MyDataTemplateSelectorTest(Func<object, BindableObject, DataTemplate> func)
				=> _func = func;

			protected override DataTemplate OnSelectTemplate(object item, BindableObject container)
				=> _func(item, container);
		}
	}
}
