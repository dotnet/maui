using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using WBinding = Microsoft.UI.Xaml.Data.Binding;
using WBindingMode = Microsoft.UI.Xaml.Data.BindingMode;
using WBorder = Microsoft.UI.Xaml.Controls.Border;
using WGrid = Microsoft.UI.Xaml.Controls.Grid;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Compatibility)]
	public class ListViewTests : ControlsHandlerTestBase
	{
		void SetupBuilder() => EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
		{
#pragma warning disable CS0618 // Register the compatibility controls under test.
			handlers.AddHandler<Controls.ListView, ListViewRenderer>();
			handlers.AddHandler<TableView, TableViewRenderer>();
			handlers.AddHandler<TextCell, TextCellRenderer>();
#pragma warning restore CS0618
		}));

		static CellControl LoadDefaultCellControl() => (CellControl)((Microsoft.UI.Xaml.DataTemplate)
			Microsoft.UI.Xaml.Application.Current.Resources["CellTemplate"]).LoadContent();

		[Fact]
		public Task TableViewCellHeightTracksAppearingWorkerUpdatesAndReload()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(async () =>
			{
#pragma warning disable CS0618 // Exercise the TableView compatibility renderer.
				var cell = new TextCell { Text = "Row", Height = 40 };
				cell.Appearing += (_, _) => cell.Height = 80;
				var table = new TableView
				{
					HasUnevenRows = true,
					Root = new TableRoot { new TableSection { cell } }
				};
				var handler = CreateHandler(table);
				try
				{
					var nativeCell = LoadDefaultCellControl();
					nativeCell.Cell = cell;
					Assert.Equal(80d, nativeCell.Height);
					// Exercise CellControl's height dispatch without the TextCell content's native WinUI bindings.
					((FrameworkElement)nativeCell.Content).DataContext = null;
					await nativeCell.AttachAndRun(async () =>
					{
						await Task.Run(() => cell.Height = 96);
						await AssertEventually(() => nativeCell.Height == 96);
					}, MauiContext);

					Assert.False(nativeCell.IsLoaded);
					cell.Height = 112;
					Assert.Equal(96d, nativeCell.Height);
					await nativeCell.AttachAndRun(() => Assert.Equal(112d, nativeCell.Height), MauiContext);
				}
				finally
				{
					handler.DisconnectHandler();
				}
#pragma warning restore CS0618
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task NativeCellHeightOverrideIsNotOverwritten(bool useDefaultTemplate, bool useLiteral) => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
#pragma warning disable CS0618 // Exercise the TableView compatibility renderer.
			var cell = new TextCell { Text = "Row", Height = 40 };
			var table = new TableView
			{
				HasUnevenRows = true,
				Root = new TableRoot { new TableSection { cell } }
			};
			var handler = CreateHandler(table);
			try
			{
				var nativeCell = useDefaultTemplate ? LoadDefaultCellControl() : new CellControl();
				nativeCell.Cell = cell;
				await nativeCell.AttachAndRun(async () =>
				{
					if (useLiteral)
					{
						Assert.Equal(40d, nativeCell.Height);
						nativeCell.ClearValue(FrameworkElement.HeightProperty);
						nativeCell.Height = 40;
						cell.Height = 60;
						Assert.Equal(40d, nativeCell.Height);
						return;
					}

					var heightSource = new WBorder { Height = 100 };
					nativeCell.SetBinding(FrameworkElement.HeightProperty, new WBinding
					{
						Source = heightSource,
						Path = new PropertyPath(nameof(FrameworkElement.Height)),
						Mode = WBindingMode.OneWay
					});
					await AssertEventually(() => nativeCell.Height == 100);
					cell.Height = 60;
					Assert.NotNull(nativeCell.GetBindingExpression(FrameworkElement.HeightProperty));
					Assert.Equal(100d, nativeCell.Height);
					heightSource.Height = 120;
					await AssertEventually(() => nativeCell.Height == 120);
				}, MauiContext);
			}
			finally
			{
				handler.DisconnectHandler();
			}
#pragma warning restore CS0618
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ListViewCellRestoresItsParentAndHeightOnReload(bool useDefaultTemplate) => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
#pragma warning disable CS0618 // Exercise the ListView compatibility renderer.
			var list = new Microsoft.Maui.Controls.ListView { RowHeight = 80 };
			var handler = Assert.IsAssignableFrom<ListViewRenderer>(CreateHandler(list));
			try
			{
				var platformView = handler.ContainerElement;
				var nativeList = Assert.IsAssignableFrom<Microsoft.UI.Xaml.Controls.ListView>(handler.Control);
				var cell = new TextCell { Parent = list };
				var rowContext = new object();
				BindableObject.SetInheritedBindingContext(cell, rowContext);
				var nativeCell = useDefaultTemplate ? LoadDefaultCellControl() : new CellControl { Height = 100 };
				double expectedHeight = useDefaultTemplate ? 80 : 100;
				nativeCell.Cell = cell;
				nativeList.HeaderTemplate = null;
				nativeList.Header = nativeCell;
				var container = new WGrid { Width = 300, Height = 300, Children = { platformView } };
				await container.AttachAndRun(async () =>
				{
					await AssertEventually(() => nativeCell.IsLoaded);
					Assert.Equal(expectedHeight, nativeCell.Height);

					container.Children.Clear();
					await AssertEventually(() => !nativeCell.IsLoaded && cell.Parent == null);

					container.Children.Add(platformView);
					await AssertEventually(() => nativeCell.IsLoaded);
					Assert.Same(list, cell.Parent);
					Assert.Same(rowContext, cell.BindingContext);
					Assert.Equal(expectedHeight, nativeCell.Height);
				}, MauiContext);
			}
			finally
			{
				((IElementHandler)handler).DisconnectHandler();
			}
#pragma warning restore CS0618
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GroupedListViewOnlyWrapsNativeGroupsWhenEnabled(bool wrapGroups)
		{
			SetupBuilder();
			const string switchName = "Microsoft.Maui.RuntimeFeature.IsWindowsListViewGroupWrappingEnabled";
			AppContext.TryGetSwitch(switchName, out var originalValue);
			var group = new ObservableCollection<string> { "Item" };
#pragma warning disable CS0618 // Exercise the ListView compatibility renderer.
			var list = new Microsoft.Maui.Controls.ListView
			{
				ItemsSource = new ObservableCollection<ObservableCollection<string>> { group },
				IsGroupingEnabled = true
			};
			var page = new ContentPage { Content = list };
			AppContext.SetSwitch(switchName, wrapGroups);
			try
			{
				await CreateHandlerAndAddToWindow<IWindowHandler>(page, _ =>
				{
					var native = ((FrameworkElement)page.Handler.PlatformView)
						.GetFirstDescendant<Microsoft.UI.Xaml.Controls.ListView>();
					Assert.NotNull(native);
					var view = Assert.IsAssignableFrom<ICollectionView>(native.ItemsSource);
					var collectionGroup = WinRT.CastExtensions.As<ICollectionViewGroup>(Assert.Single(view.CollectionGroups));
					if (wrapGroups)
						Assert.Same(group, Assert.IsType<ListViewItemsSource>(collectionGroup.Group).Source);
					else
						Assert.Same(group, collectionGroup.Group);
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, originalValue);
			}
#pragma warning restore CS0618
		}

		[Fact]
		public Task NativeItemsSourceTracksMutationsAndDisposal() => InvokeOnMainThreadAsync(() =>
		{
			var items = new ObservableCollection<string> { "First", "Second" };
			using var source = new ListViewItemsSource(items);
			var native = new CollectionViewSource { Source = source };
			Assert.Equal(2, native.View.Count);
			Assert.Same(items[0], native.View[0]);

			items.Insert(1, "Inserted");
			Assert.Equal(items[1], native.View[1]);
			items[1] = "Replaced";
			Assert.Equal(items[1], native.View[1]);
			items.Move(0, 2);
			Assert.Equal(items[2], native.View[2]);
			items.RemoveAt(1);
			Assert.Equal(2, native.View.Count);
			items.Clear();
			Assert.Empty(native.View);
			items.Add("After reset");
			Assert.Equal(items[0], Assert.Single(native.View));

			source.Dispose();
			Assert.Null(source.Source);
			items.Add("After disposal");
			Assert.Single(native.View);
		});

		[Fact]
		public Task NativeGroupedItemsSourcePreservesContextsAndChildChanges() => InvokeOnMainThreadAsync(() =>
		{
			var first = new ObservableCollection<string> { "First item" };
			var second = new ObservableCollection<string> { "Second item" };
			var groups = new ObservableCollection<ObservableCollection<string>> { first, second };
			using var source = new ListViewItemsSource(groups, grouped: true);
			var native = new CollectionViewSource { IsSourceGrouped = true, Source = source };
			var firstAdapter = Assert.IsType<ListViewItemsSource>(
				WinRT.CastExtensions.As<ICollectionViewGroup>(native.View.CollectionGroups[0]).Group);
			Assert.Same(first, firstAdapter.Source);
			Assert.Equal(2, native.View.Count);

			first.Add("Added item");
			Assert.Equal(3, native.View.Count);
			Assert.Equal(first[1], native.View[1]);
			groups.Move(0, 1);
			Assert.Same(firstAdapter, WinRT.CastExtensions.As<ICollectionViewGroup>(native.View.CollectionGroups[1]).Group);
			Assert.Equal(first[1], native.View[2]);

			groups.Remove(first);
			Assert.Single(native.View);
			first.Add("Removed group mutation");
			Assert.Equal(2, firstAdapter.Count);
			Assert.Single(native.View);

			groups[0] = first;
			Assert.Same(first, Assert.IsType<ListViewItemsSource>(
				WinRT.CastExtensions.As<ICollectionViewGroup>(native.View.CollectionGroups[0]).Group).Source);
			Assert.Equal(3, native.View.Count);
			groups.Clear();
			Assert.Empty(native.View);
			Assert.Empty(native.View.CollectionGroups);
		});

		[Fact]
		public Task BuiltInCellsSupportNativePropertyBindings() => InvokeOnMainThreadAsync(() =>
		{
#pragma warning disable CS0618 // The ListView compatibility renderer still supports these cells.
			var imageCell = new ImageCell { Text = "Image text", Detail = "Image detail", Height = 75 };
			var text = new TextBlock();
			text.SetBinding(TextBlock.TextProperty, new WBinding { Source = imageCell, Path = new PropertyPath("Text") });
			Assert.Equal(imageCell.Text, text.Text);
			imageCell.Text = "Updated image text";
			Assert.Equal(imageCell.Text, text.Text);
			text.SetBinding(FrameworkElement.TagProperty, new WBinding { Source = imageCell, Path = new PropertyPath("RenderHeight") });
			Assert.Equal(imageCell.RenderHeight, Assert.IsType<double>(text.Tag));

			var entryCell = new EntryCell { Text = "Entry text" };
			var entry = new TextBox();
			entry.SetBinding(TextBox.TextProperty, new WBinding
			{
				Source = entryCell,
				Path = new PropertyPath("Text"),
				Mode = WBindingMode.TwoWay,
				UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
			});
			Assert.Equal(entryCell.Text, entry.Text);
			entry.Text = "Edited text";
			Assert.Equal(entry.Text, entryCell.Text);

			var switchCell = new SwitchCell { On = true };
			var toggle = new ToggleSwitch();
			toggle.SetBinding(ToggleSwitch.IsOnProperty, new WBinding
			{
				Source = switchCell,
				Path = new PropertyPath("On"),
				Mode = WBindingMode.TwoWay
			});
			Assert.True(toggle.IsOn);
			toggle.IsOn = false;
			Assert.False(switchCell.On);

			var viewCell = new ViewCell { View = new Label { Text = "Cell content" } };
			var content = new ContentControl();
			content.SetBinding(ContentControl.ContentProperty, new WBinding { Source = viewCell, Path = new PropertyPath("View") });
			Assert.Same(viewCell.View, content.Content);

			var action = new Microsoft.Maui.Controls.MenuItem { Text = "Action" };
			var nativeAction = new Microsoft.UI.Xaml.Controls.MenuFlyoutItem();
			nativeAction.SetBinding(Microsoft.UI.Xaml.Controls.MenuFlyoutItem.TextProperty, new WBinding { Source = action, Path = new PropertyPath("Text") });
			Assert.Equal(action.Text, nativeAction.Text);
			action.Text = "Updated action";
			Assert.Equal(action.Text, nativeAction.Text);
#pragma warning restore CS0618
		});

		[Fact]
		public Task ImageSourceBindingTracksAsynchronousCompletion() => InvokeOnMainThreadAsync(async () =>
		{
			var completion = new TaskCompletionSource<Microsoft.UI.Xaml.Media.ImageSource>();
			var context = new ImageSourceContext(completion.Task);
			var image = new Microsoft.UI.Xaml.Controls.Image();
			image.SetBinding(Microsoft.UI.Xaml.Controls.Image.SourceProperty, new WBinding { Source = context, Path = new PropertyPath("Value") });
			var ring = new Microsoft.UI.Xaml.Controls.ProgressRing { IsActive = false };
			ring.SetBinding(Microsoft.UI.Xaml.Controls.ProgressRing.IsActiveProperty, new WBinding { Source = context, Path = new PropertyPath("IsRunning") });
			Assert.Null(image.Source);
			Assert.True(ring.IsActive);

			context.IsRunning = false;
			Assert.False(ring.IsActive);
			context.IsRunning = true;
			Assert.True(ring.IsActive);

			var bitmap = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
			completion.SetResult(bitmap);
			await AssertEventually(() => ReferenceEquals(bitmap, image.Source) && !ring.IsActive);
		});
	}
}
