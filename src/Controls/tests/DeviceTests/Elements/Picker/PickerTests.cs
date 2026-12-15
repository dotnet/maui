using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using ContentView = Microsoft.Maui.Controls.ContentView;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Picker)]
	public partial class PickerTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task ItemsUpdateWithCollectionChanges()
		{
			var items = new ObservableCollection<string>()
			{
				"1",
				"2"
			};

			Picker picker = new Picker()
			{
				ItemsSource = items,
				SelectedIndex = 0
			};

			var handler = await CreateHandlerAsync<PickerHandler>(picker);

			Assert.Equal("1", await GetPlatformControlText(handler.PlatformView));
			await InvokeOnMainThreadAsync(() => items.Remove("1"));
			// When the selected item is removed, selection should be cleared
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
		}

		[Fact]
		public async Task ItemsUpdateWithNewItemSource()
		{
			var newItems = new List<string>()
			{
				"1"
			};

			Picker picker = new Picker()
			{
				ItemsSource = new List<string> { "2" },
				SelectedIndex = 0
			};

			var handler = await CreateHandlerAsync<PickerHandler>(picker);
			Assert.Equal("2", await GetPlatformControlText(handler.PlatformView));
			await InvokeOnMainThreadAsync(() => picker.ItemsSource = newItems);
			Assert.NotEqual("2", await GetPlatformControlText(handler.PlatformView));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, true)]
		[InlineData(true, true, true)]
		[InlineData(true, true, false, false, true)]
		[InlineData(false, true)]
		[InlineData(false, true, true, false, true)]
		[InlineData(true, false, false, false, false, false, false, true)]
		[InlineData(false, false, false, false, false, false, false, true)]
		[InlineData(false, false, false, false, true, false, false, false, false, null, true)]
		[InlineData(true, false, false, false, true, false, false, false, false, null, true)]
		[InlineData(false, false, false, false, false, false, true, false, false, null, true)]
		[InlineData(true, false, false, false, false, false, true, false, false, null, true)]
		[InlineData(false, false, false, false, false, true, true, false, false, null, true)]
		[InlineData(true, false, false, false, false, true, true, false, false, null, true)]
		[InlineData(false, false, false, false, false, false, false, false, true, null, true)]
		[InlineData(false, false, false, false, false, false, false, true, true, null, true)]
		[InlineData(true, false, false, false, false, false, false, false, true, null, true)]
		[InlineData(false, false, false, false, false, false, false, false, false, "TemplatedParent", true)]
#if WINDOWS
		[InlineData(true, true, false, false, true, true)]
		[InlineData(true, true, false, false, false, false, true)]
#endif
#if ANDROID
		[InlineData(true, false, false, false, false, false, false, true, true)]
		[InlineData(false, false, false, true, true, false, false, false, false, null, true)]
		[InlineData(false, false, false, true, false, false, true, false, false, null, true)]
		[InlineData(true, false, false, true, false, false, true, false, false, null, true)]
		[InlineData(false, false, true, true, true)]
		[InlineData(false, true, false, true)]
		[InlineData(true, false, false, false, true, false, false, true)]
		[InlineData(true, false, false, true, false, false, false, true)]
		[InlineData(true, false, false, false, false, false, true, true)]
		[InlineData(true, true, false, true, true)]
		[InlineData(true, true, false, true, false, false, true)]
		[InlineData(false, false, false, false, true, false, false, true)]
		[InlineData(true, true, false, true, false, false, false, false, true)]
		[InlineData(false, false, false, false, false, false, true, true)]
		[InlineData(true, true, false, true, false, false, false, false, false, "TemplatedParent")]
		[InlineData(true, true, false, true, false, false, false, false, false, "MultiBinding")]
		[InlineData(false, false, false, false, false, false, false, true, false, "TemplatedParent")]
		[InlineData(false, false, false, true, false, false, false, false, false, "TemplatedParent", true)]
		[InlineData(false, false, false, false, false, false, false, true, false, "MultiBinding")]
		[InlineData(false, false, false, false, false, false, false, true, true)]
#endif
		public async Task PickerPreservesWritableAncestorSelectionOrderWithStableItems(bool bindIndex, bool wrapIndexMapper = false,
			bool assignItemsSource = false, bool material = false, bool bindItemsSource = false, bool replaceBoundItems = false,
			bool bindSelfItems = false, bool wrapItemsMapper = false, bool bindAncestorItems = false, string otherItemsSource = null,
			bool wrapItemsSourceMapper = false)
		{
			var items = new[] { "A", "B" };
			var picker = bindSelfItems ? new SelfItemsPicker { Options = items } :
				assignItemsSource ? new Picker { ItemsSource = items } :
				bindItemsSource || bindAncestorItems || otherItemsSource is not null ? new Picker() : new Picker { Items = { "A", "B" } };
			if (bindSelfItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfItemsPicker.Options),
					BindingMode.OneWay, source: RelativeBindingSource.Self));
			if (replaceBoundItems)
				picker.SetBinding(Picker.TitleProperty, nameof(AncestorItemContext.Choice));
			var itemsOwner = bindItemsSource ? new ContentView { BindingContext = items } : null;
			if (itemsOwner is not null)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(BindableObject.BindingContext),
					BindingMode.OneWay, source: itemsOwner));
			var previous = new AncestorItemContext { Choice = "A", Index = 0 };
			var next = new AncestorItemContext { Choice = "B", Index = 1 };
			var parent = new PickerOptionsHost { BindingContext = previous, Options = items };
			if (otherItemsSource == "TemplatedParent")
			{
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Options), BindingMode.OneWay,
					source: RelativeBindingSource.TemplatedParent));
				parent.ControlTemplate = new ControlTemplate(() => picker);
			}
			else
			{
				parent.Content = picker;
				if (otherItemsSource == "MultiBinding")
					picker.SetBinding(Picker.ItemsSourceProperty, new MultiBinding
					{
						Mode = BindingMode.OneWay,
						Bindings = [new Binding(nameof(PickerOptionsHost.Options), source: parent)],
						Converter = new FirstValueConverter()
					});
			}
			if (bindAncestorItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Options), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))));
			if (replaceBoundItems)
			{
				picker.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName == nameof(Picker.Title))
					{
						if (picker is SelfItemsPicker selfPicker)
							selfPicker.Options = ["C", "D"];
						else
							itemsOwner.BindingContext = new[] { "C", "D" };
					}
				};
			}
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(AncestorItemContext));
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<AncestorItemContext, int>(
					model => (model.Index, true), (model, index) => model.Index = index, null)
				{
					Mode = BindingMode.TwoWay,
					Source = source
				});
			else
				picker.SetBinding(Picker.SelectedItemProperty, new TypedBinding<AncestorItemContext, string>(
					model => (model.Choice, true), (model, item) => model.Choice = item, null)
				{
					Mode = BindingMode.TwoWay,
					Source = source
				});

#if ANDROID
			if (material)
			{
				await AttachAndRun<PickerHandler2>(picker, async handler =>
				{
					await VerifyOrder(handler, new PropertyMapper<IPicker, PickerHandler2>(handler._mapper));
					await InvokeOnMainThreadAsync(() => Assert.Equal("B", handler.PlatformView.Picker.Text));
				});
				return;
			}
#endif
			await AttachAndRun<PickerHandler>(picker, async handler =>
			{
				await VerifyOrder(handler, new PropertyMapper<IPicker, IPickerHandler>(handler._mapper));
				Assert.Equal(replaceBoundItems ? "D" : "B", await GetPlatformControlText(handler.PlatformView));
			});

			Task VerifyOrder<THandler>(ElementHandler handler, PropertyMapper<IPicker, THandler> mapper) where THandler : IElementHandler =>
				InvokeOnMainThreadAsync(() =>
				{
					Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
					observed.Clear();
					if (wrapIndexMapper || wrapItemsMapper || wrapItemsSourceMapper)
					{
						var handlerMapper = handler._mapper;
						var calls = 0;
						var mappingKey = wrapIndexMapper ? nameof(IPicker.SelectedIndex) :
							wrapItemsSourceMapper ? nameof(Picker.ItemsSource) : nameof(IPicker.Items);
						mapper.AppendToMapping(mappingKey, (_, _) => calls++);
						if (wrapItemsMapper && wrapItemsSourceMapper)
							mapper.AppendToMapping(nameof(IPicker.Items), (_, _) => calls++);
						handler._mapper = mapper;
						try
						{
							parent.BindingContext = next;
						}
						finally
						{
							handler._mapper = handlerMapper;
						}
						if (wrapIndexMapper || replaceBoundItems)
							Assert.True(calls > 0);
						else
							Assert.Equal(0, calls);
					}
					else
						parent.BindingContext = next;
					var expected = replaceBoundItems ? (1, (object)"D") : (0, (object)"A");
					Assert.Equal(expected, Assert.Single(observed));
					Assert.Equal((1, (object)(replaceBoundItems ? "D" : "B")), (picker.SelectedIndex, picker.SelectedItem));
					Assert.Equal(("A", 0), (previous.Choice, previous.Index));
					Assert.Equal(("B", 1), (next.Choice, next.Index));
				});
		}

		[Theory]
		[InlineData("Subclass")]
		[InlineData("Composite")]
		[InlineData("CompositeSelf")]
		[InlineData("Equivalent")]
		[InlineData("EquivalentWrapped")]
		[InlineData("EquivalentWrapped", false, true)]
#if WINDOWS
		[InlineData("EquivalentIndexWrapped")]
		[InlineData("EquivalentIndexWrapped", false, false, true)]
#endif
#if ANDROID
		[InlineData("Composite", true)]
		[InlineData("Equivalent", true)]
		[InlineData("EquivalentWrapped", true)]
		[InlineData("EquivalentWrapped", true, true)]
		[InlineData("EquivalentIndexWrapped", true)]
		[InlineData("EquivalentItemsSourceWrapped", true)]
		[InlineData("Subclass", true)]
#endif
		public async Task WritableAncestorItemPreservesContextObserverOrderWithStableItems(string scenario, bool material = false,
			bool clearSelectionFromItemsMapper = false, bool clearSelectionFromIndexMapper = false)
		{
			string[] items = ["A", "B"];
			var previous = new AncestorItemContext { Choice = "A", Items = items };
			var next = new AncestorItemContext { Choice = "B", Items = ["A", "B"] };
			var picker = scenario == "CompositeSelf" ? new SelfItemsPicker { Options = items } : new Picker();
			var parent = new PickerOptionsHost { BindingContext = previous, Options = items, Content = picker };
			picker.SetBinding(Picker.ItemsSourceProperty, scenario switch
			{
				"Equivalent" or "EquivalentWrapped" or "EquivalentIndexWrapped" or "EquivalentItemsSourceWrapped" =>
					new Binding(nameof(AncestorItemContext.Items), BindingMode.OneWay),
				"CompositeSelf" => new Binding(nameof(SelfItemsPicker.Options), BindingMode.OneWay, source: RelativeBindingSource.Self),
				"Subclass" => new Binding(nameof(PickerOptionsHost.Options), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))),
				_ => new Binding(nameof(PickerOptionsHost.Options), BindingMode.OneWay, source: parent)
			});
			var observed = new List<(int, object)>();
			var steps = new List<string>();
			picker.BindingContextChanged += (_, _) =>
			{
				observed.Add((picker.SelectedIndex, picker.SelectedItem));
				steps.Add("context");
			};
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(AncestorItemContext));
			TypedBinding<AncestorItemContext, string> BindItem() => new(
				model => (model.Choice, true), (model, item) => model.Choice = item, null)
			{ Mode = BindingMode.TwoWay, Source = source };
			picker.SetBinding(Picker.SelectedItemProperty, scenario is "Composite" or "CompositeSelf"
				? new MultiBinding { Mode = BindingMode.TwoWay, Bindings = [BindItem(), BindItem()], Converter = new WritableFirstValueConverter() }
				: BindItem());

#if ANDROID
			if (material)
			{
				await AttachAndRun<PickerHandler2>(picker, async handler =>
				{
					await VerifyOrder(handler, new PropertyMapper<IPicker, PickerHandler2>(handler._mapper));
					await InvokeOnMainThreadAsync(() => Assert.Equal("B", handler.PlatformView.Picker.Text));
				});
				return;
			}
#endif
			if (scenario == "Subclass")
				await AttachAndRun<StockPickerHandlerSubclass>(picker, VerifyLegacyOrder);
			else
				await AttachAndRun<PickerHandler>(picker, VerifyLegacyOrder);

			async Task VerifyLegacyOrder(PickerHandler handler)
			{
				await VerifyOrder(handler, new PropertyMapper<IPicker, IPickerHandler>(handler._mapper));
				Assert.Equal("B", await GetPlatformControlText(handler.PlatformView));
			}

			Task VerifyOrder<THandler>(ElementHandler handler, PropertyMapper<IPicker, THandler> mapper) where THandler : IElementHandler =>
				InvokeOnMainThreadAsync(() =>
				{
					Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
					observed.Clear();
					steps.Clear();
					var original = handler._mapper;
					var calls = 0;
					var clearedSelection = false;
					if (scenario == "EquivalentIndexWrapped")
					{
						mapper.AppendToMapping(nameof(IPicker.SelectedIndex), (_, view) =>
						{
							calls++;
							if (clearSelectionFromIndexMapper && view.SelectedIndex == 0)
							{
								clearedSelection = true;
								view.SelectedIndex = -1;
								Assert.Equal("A", previous.Choice);
							}
						});
						handler._mapper = mapper;
					}
					else if (scenario == "EquivalentItemsSourceWrapped")
					{
						mapper.AppendToMapping(nameof(Picker.ItemsSource), (_, view) =>
						{
							calls++;
							view.SelectedIndex = -1;
						});
						handler._mapper = mapper;
					}
					else if (scenario is "Subclass" or "EquivalentWrapped")
					{
						mapper.AppendToMapping(scenario == "Subclass" ? nameof(Picker.ItemsSource) : nameof(IPicker.Items),
							(_, view) =>
							{
								calls++;
								steps.Add("mapper");
								if (clearSelectionFromItemsMapper)
								{
									view.SelectedIndex = -1;
									Assert.Equal(-1, view.SelectedIndex);
									Assert.Equal("A", previous.Choice);
									Assert.Equal("B", next.Choice);
								}
							});
						handler._mapper = mapper;
					}

					try
					{
						parent.BindingContext = next;
					}
					finally
					{
						handler._mapper = original;
					}

					if (scenario == "EquivalentIndexWrapped")
					{
						Assert.True(calls > 0);
						Assert.Equal(clearSelectionFromIndexMapper, clearedSelection);
					}
					else
						Assert.Equal(scenario is "EquivalentWrapped" or "EquivalentItemsSourceWrapped" ? 1 : 0, calls);
					Assert.Equal(scenario == "EquivalentWrapped" ? new[] { "mapper", "context" } : new[] { "context" }, steps);
					if (scenario is "Equivalent" or "EquivalentWrapped" or "EquivalentIndexWrapped" or "EquivalentItemsSourceWrapped")
						Assert.Same(next.Items, picker.ItemsSource);
					Assert.Equal(clearSelectionFromItemsMapper || clearSelectionFromIndexMapper || scenario == "EquivalentItemsSourceWrapped"
						? (1, (object)"B") : (0, (object)"A"), Assert.Single(observed));
					Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
					Assert.Equal("A", previous.Choice);
					Assert.Equal("B", next.Choice);
				});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(false, false, false, true)]
#if ANDROID
		[InlineData(true, true, true)]
#endif
		public async Task AttachedPickerPreservesFixedItemsAncestorSelectionObserverOrder(bool outputIndex, bool wrapIndexMapper = false,
			bool clearSelectionFromMapper = false, bool bindSelfItems = false)
		{
			var previous = new AncestorItemContext { Choice = "A", Index = outputIndex ? -1 : 0 };
			var next = new AncestorItemContext { Choice = "B", Index = clearSelectionFromMapper ? -2 : outputIndex ? -1 : 1 };
			var picker = bindSelfItems ? new SelfItemsPicker { Options = ["A", "B"] } : new Picker { Items = { "A", "B" } };
			if (bindSelfItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfItemsPicker.Options),
					BindingMode.OneWay, source: RelativeBindingSource.Self));
			if (outputIndex)
				picker.SelectedIndex = 1;
			var parent = new ContentView { Content = picker, BindingContext = previous };
			await AttachAndRun<PickerHandler>(picker, handler => InvokeOnMainThreadAsync(() =>
			{
				var observed = new List<(int, object, int)>();
				picker.BindingContextChanged += (_, _) =>
				{
					observed.Add((picker.SelectedIndex, picker.SelectedItem, next.Index));
					if (clearSelectionFromMapper)
						((IPicker)picker).SelectedIndex = 0;
				};
				var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(AncestorItemContext));
				if (!outputIndex)
					picker.SetBinding(Picker.SelectedItemProperty, new TypedBinding<AncestorItemContext, string>(
						model => (model.Choice, true), (model, item) => model.Choice = item, null)
					{ Mode = BindingMode.TwoWay, Source = source });
				picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<AncestorItemContext, int>(
					model => (model.Index, true), (model, index) => model.Index = index, null)
				{ Mode = outputIndex ? BindingMode.OneWayToSource : BindingMode.OneWay, Source = source });
				if (wrapIndexMapper)
				{
					var original = handler._mapper;
					var mapper = new PropertyMapper<IPicker, IPickerHandler>(original);
					mapper.AppendToMapping(nameof(IPicker.SelectedIndex), (_, view) =>
					{
						if (clearSelectionFromMapper && view.SelectedIndex == 0)
							view.SelectedIndex = -1;
					});
					handler._mapper = mapper;
					try
					{
						parent.BindingContext = next;
					}
					finally
					{
						handler._mapper = original;
					}
				}
				else
					parent.BindingContext = next;

				var expected = outputIndex ? (1, (object)"B", clearSelectionFromMapper ? -2 : -1) : (0, (object)"A", 1);
				Assert.Equal(expected, Assert.Single(observed));
				Assert.Equal(clearSelectionFromMapper ? (-1, (object)null, -1) : (1, (object)"B", 1),
					(picker.SelectedIndex, picker.SelectedItem, next.Index));
				Assert.Equal("A", previous.Choice);
				Assert.Equal(outputIndex ? 1 : 0, previous.Index);
			}));
		}

		public sealed class StockPickerHandlerSubclass : PickerHandler { }

		sealed class WritableFirstValueConverter : IMultiValueConverter
		{
			public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) => values[0];

			public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => [value, value];
		}

		sealed class AncestorItemContext
		{
			public string Choice { get; set; }
			public int Index { get; set; }
			public string[] Items { get; init; }
		}

		sealed class SelfItemsPicker : Picker
		{
			IList<string> _options;

			public IList<string> Options
			{
				get => _options;
				set
				{
					_options = value;
					OnPropertyChanged();
				}
			}
		}

		sealed class PickerOptionsHost : ContentView
		{
			public string[] Options { get; init; }
			public int FixedIndex => 0;
		}

		sealed class FirstValueConverter : IMultiValueConverter
		{
			public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) => values[0];

			public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
				throw new NotSupportedException();
		}

		[Theory]
		[InlineData(true, true, false, false, false, false)]
		[InlineData(true, true, false, true, false, false)]
		[InlineData(true, true, false, true, false, true, true)]
		[InlineData(true)]
		[InlineData(false)]
		[InlineData(false, false, false, true, false, true, false, true)]
#if ANDROID
		[InlineData(true, true)]
		[InlineData(true, true, false, false, false, true, true)]
		[InlineData(true, true, false, false, false, false, false, false, true)]
#elif WINDOWS
		[InlineData(true, false, true)]
		[InlineData(true, false, true, true)]
		[InlineData(true, false, true, true, true)]
		[InlineData(false, false, true, false, false, true, false, true, true)]
		[InlineData(false, false, true, false, true, true, false, true)]
		[InlineData(false, false, true, false, false, true, false, true, false, true)]
#endif
		public async Task TypedAncestorIndexPreservesNotificationOrderWithEquivalentItems(bool equivalentItems,
			bool customItemsMapping = false, bool customSelectedIndexMapping = false, bool bindItem = false,
			bool customIndexChangesSelection = false, bool customItemsChangesSelection = true, bool useConcreteSetter = false,
			bool replacementKeepsSelection = false, bool instanceMapperOnly = false, bool customIndexChangesNativeSelection = false)
		{
			var picker = new Picker();
			var parent = new ContentView
			{
				BindingContext = new AncestorIndexContext(["A", "B"], 0),
				Content = picker
			};
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(AncestorIndexContext.Items), BindingMode.OneWay);
			var observed = new List<(int Index, object Item)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			if (bindItem)
				picker.SetBinding(Picker.SelectedItemProperty, new TypedBinding<AncestorIndexContext, string>(
					model => (model.Item, true), null, null)
				{
					Mode = BindingMode.OneWay,
					Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(AncestorIndexContext))
				});
			picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<AncestorIndexContext, int>(
				model => (model.Index, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(AncestorIndexContext))
			});

			await AttachAndRun<PickerHandler>(picker, async handler =>
			{
				await InvokeOnMainThreadAsync(() =>
				{
					Assert.Equal("A", picker.SelectedItem);
					observed.Clear();
					var next = equivalentItems
						? new AncestorIndexContext(["A", "B"], 1)
						: new AncestorIndexContext([replacementKeepsSelection ? "A" : "C", "D"], 1);
					if (customItemsMapping || customSelectedIndexMapping)
					{
						var stockMapper = PickerHandler.Mapper;
						var handlerMapper = handler._mapper;
						var mappingKey = customSelectedIndexMapping ? nameof(IPicker.SelectedIndex) : nameof(IPicker.Items);
						var stockMapping = stockMapper.GetProperty(mappingKey);
						int echoes = 0;
						var mapper = new PropertyMapper<IPicker, IPickerHandler>(stockMapper);
						if (instanceMapperOnly)
							mapper.AppendToMapping(mappingKey, (_, _) => echoes++);
						else
						{
							mapper[mappingKey] = (h, view) =>
							{
								stockMapping(h, view);
								echoes++;
#if WINDOWS
								if (customIndexChangesNativeSelection && echoes == 1)
								{
									handler.UpdatingItemSource = true;
									try
									{
										handler.PlatformView.SelectedIndex = -1;
									}
									finally
									{
										handler.UpdatingItemSource = false;
									}
								}
#endif
								if ((customItemsMapping && customItemsChangesSelection) || (customIndexChangesSelection && echoes == 1))
								{
									if (useConcreteSetter)
										picker.SelectedIndex = -1;
									else
										view.SelectedIndex = -1;
								}
							};
						}

						if (!instanceMapperOnly)
							PickerHandler.Mapper = mapper;
						handler._mapper = mapper;
						try
						{
							parent.BindingContext = next;
						}
						finally
						{
							handler._mapper = handlerMapper;
							if (!instanceMapperOnly)
								PickerHandler.Mapper = stockMapper;
						}
						Assert.True(echoes > 0);
					}
					else
						parent.BindingContext = next;

					var expected = (equivalentItems || replacementKeepsSelection) && !(customItemsMapping && customItemsChangesSelection) &&
						!customIndexChangesSelection && !customIndexChangesNativeSelection ? (0, (object)"A") :
						(1, (object)(equivalentItems ? "B" : "D"));
					Assert.Equal(expected, Assert.Single(observed));
					Assert.Equal(1, picker.SelectedIndex);
#if WINDOWS
					Assert.Equal(1, handler.PlatformView.SelectedIndex);
#endif
				});
				Assert.Equal(equivalentItems ? "B" : "D", await GetPlatformControlText(handler.PlatformView));
			});
		}

		[Fact]
		public async Task TypedAncestorIndexWithExplicitSelectedItemPreservesNotificationOrderWithStockHandler()
		{
			var previous = new AncestorItemContext { Index = 0 };
			var next = new AncestorItemContext { Index = 1 };
			var itemOwner = new AncestorItemContext { Choice = "A" };
			var picker = new Picker { Items = { "A", "B" } };
			var parent = new ContentView { Content = picker, BindingContext = previous };
			picker.SetBinding(Picker.SelectedItemProperty,
				new Binding(nameof(AncestorItemContext.Choice), BindingMode.TwoWay, source: itemOwner));

			await AttachAndRun<PickerHandler>(picker, _ => InvokeOnMainThreadAsync(() =>
			{
				var observed = new List<(int Index, object Item, string Choice)>();
				picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem, itemOwner.Choice));
				picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<AncestorItemContext, int>(
					model => (model.Index, true), (model, index) => model.Index = index, null)
				{
					Mode = BindingMode.TwoWay,
					Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(AncestorItemContext))
				});

				parent.BindingContext = next;

				Assert.Equal((0, (object)"A", "A"), Assert.Single(observed));
				Assert.Equal((1, (object)"B", "B"), (picker.SelectedIndex, picker.SelectedItem, itemOwner.Choice));
				Assert.Equal(0, previous.Index);
				Assert.Equal(1, next.Index);
			}));
		}

#if ANDROID
		[Fact]
		public async Task SelectedItemMappingSeesRefreshedNativeSelection()
		{
			var picker = new Picker
			{
				BindingContext = new AncestorIndexContext(["A"], 0)
			};
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(AncestorIndexContext.Items), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(AncestorIndexContext.Item), BindingMode.TwoWay);

			await AttachAndRun<PickerHandler>(picker, handler => InvokeOnMainThreadAsync(() =>
			{
				Assert.Equal("A", handler.PlatformView.Text);
				var originalMapper = handler._mapper;
				var mapper = new PropertyMapper<IPicker, IPickerHandler>(originalMapper);
				var observed = new List<string>();
				mapper.AppendToMapping(nameof(Picker.SelectedItem), (_, _) => observed.Add(handler.PlatformView.Text));
				handler._mapper = mapper;
				try
				{
					picker.BindingContext = new AncestorIndexContext(["B", "C"], 1);

					Assert.Equal("C", Assert.Single(observed));
					Assert.Equal((1, (object)"C"), (picker.SelectedIndex, picker.SelectedItem));
					Assert.Equal("C", handler.PlatformView.Text);
				}
				finally
				{
					handler._mapper = originalMapper;
				}
			}));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task SelectedItemMappingRefreshesAfterHandlerAttachesDuringRebinding(bool perViewMapper) => InvokeOnMainThreadAsync(() =>
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(AncestorIndexContext.Items), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(AncestorIndexContext.Title));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(AncestorIndexContext.Item), BindingMode.TwoWay);
			picker.BindingContext = new AncestorIndexContext(["A"], 0) { Title = "First" };
			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));

			var mapper = perViewMapper ? null : new PropertyMapper<IPicker, IPickerHandler>(PickerHandler.Mapper);
			var handler = new PickerHandler(mapper);
			string mappedText = null;
			if (perViewMapper)
				picker.GetRendererOverrides<Picker>().AppendToMapping(nameof(Picker.SelectedItem), (_, _) => mappedText = handler.PlatformView.Text);
			else
				mapper.AppendToMapping(nameof(Picker.SelectedItem), (h, _) => mappedText = h.PlatformView.Text);
			handler.SetMauiContext(MauiContext);
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					if (perViewMapper)
						handler.SetVirtualView(picker);
					else
						picker.Handler = handler;
				}
			};
			try
			{
				picker.BindingContext = new AncestorIndexContext(["B", "A"], 1) { Title = "Second" };

				Assert.Same(handler, picker.Handler);
				Assert.Equal((1, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
				Assert.Equal("A", handler.PlatformView.Text);
				Assert.Equal("A", mappedText);
			}
			finally
			{
				picker.Handler = null;
			}
		});
#endif

		sealed class NamedOption(int id, string name, string description = null)
		{
			public int Id { get; } = id;
			public string Name { get; } = name;
			public string Description { get; } = description;

			public override bool Equals(object obj) => obj is NamedOption option && option.Id == Id;
			public override int GetHashCode() => Id;
		}

		sealed record NamedOptionContext(NamedOption[] Items, int Index);

		[Theory]
		[InlineData("After", "Other")]
		[InlineData("Before", "Renamed")]
		[InlineData("Before", "Other")]
		public async Task PrependedItemsSourceMappingSeesUpdatedEquivalentItems(string selectedName, string unselectedName)
		{
			var picker = new Picker { ItemDisplayBinding = new Binding(nameof(NamedOption.Name)) };
			var parent = new ContentView
			{
				Content = picker,
				BindingContext = new NamedOptionContext([new(1, "Before"), new(2, "Other", "Old description")], 0)
			};
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(NamedOptionContext.Items), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<NamedOptionContext, int>(
				model => (model.Index, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(NamedOptionContext))
			});

			await AttachAndRun<PickerHandler>(picker, handler => InvokeOnMainThreadAsync(() =>
			{
				string MappedText()
				{
#if WINDOWS
					return (string)handler.PlatformView.SelectedItem;
#else
					return handler.PlatformView.Text;
#endif
				}
				Assert.Equal("Before", MappedText());
				var originalMapper = handler._mapper;
				var mapper = new PropertyMapper<IPicker, IPickerHandler>(originalMapper);
				var observed = new List<(string, string, string)>();
				var unselectedSnapshot = picker.Items[1];
				var descriptionSnapshot = ((NamedOption)picker.ItemsSource[1]).Description;
				var itemsCalls = 0;
				mapper.AppendToMapping(nameof(IPicker.Items), (_, view) =>
				{
					itemsCalls++;
					unselectedSnapshot = view.Items[1];
					descriptionSnapshot = ((NamedOption)picker.ItemsSource[1]).Description;
				});
				mapper.PrependToMapping(nameof(Picker.ItemsSource), (_, _) =>
					observed.Add((MappedText(), unselectedSnapshot, descriptionSnapshot)));
				handler._mapper = mapper;
				try
				{
					parent.BindingContext = new NamedOptionContext(
						[new(1, selectedName), new(2, unselectedName, "New description")], 0);
					Assert.Equal((selectedName, unselectedName, "New description"), Assert.Single(observed));
					Assert.Equal(selectedName, MappedText());
					if (selectedName == "Before" && unselectedName == "Other")
						Assert.Equal(1, itemsCalls);
				}
				finally
				{
					handler._mapper = originalMapper;
				}
			}));
		}

#if ANDROID || IOS || MACCATALYST
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, true)]
		[InlineData(true, false, false)]
		[InlineData(false, false, true, true)]
		public async Task PrependedItemsSourceMappingSeesRefreshedItems(bool bindItem, bool wrapItemsMapper = false, bool bindIndex = true,
			bool explicitIndex = false)
		{
			var picker = new Picker { BindingContext = new AncestorIndexContext(["A"], 0) };
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(AncestorIndexContext.Items), BindingMode.OneWay);
			if (bindItem)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(AncestorIndexContext.Item), BindingMode.OneWay);
			if (explicitIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, new Binding(nameof(AncestorItemContext.Index),
					BindingMode.TwoWay, source: new AncestorItemContext { Index = 0 }));
			else if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(AncestorIndexContext.Index), BindingMode.OneWay);

			await AttachAndRun<PickerHandler>(picker, handler => InvokeOnMainThreadAsync(() =>
			{
				Assert.Equal("A", handler.PlatformView.Text);
				var originalMapper = handler._mapper;
				var mapper = new PropertyMapper<IPicker, IPickerHandler>(originalMapper);
				var observed = new List<string>();
				var itemsCalls = 0;
				if (wrapItemsMapper)
					mapper.AppendToMapping(nameof(IPicker.Items), (_, _) => itemsCalls++);
				mapper.PrependToMapping(nameof(Picker.ItemsSource), (_, _) => observed.Add(handler.PlatformView.Text));
				handler._mapper = mapper;
				try
				{
					picker.BindingContext = new AncestorIndexContext(["B"], 0);
					Assert.Equal("B", Assert.Single(observed));
					Assert.Equal("B", handler.PlatformView.Text);
					if (wrapItemsMapper)
						Assert.True(itemsCalls > 0);
				}
				finally
				{
					handler._mapper = originalMapper;
				}
			}));
		}
#endif

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task PrependedItemsSourceMappingSeesSnapshotFromItemsMapping(bool bindIndex)
		{
			var picker = new Picker { BindingContext = new AncestorIndexContext(["A"], 0) };
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(AncestorIndexContext.Items), BindingMode.OneWay);
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(AncestorIndexContext.Index), BindingMode.OneWay);

			await AttachAndRun<PickerHandler>(picker, handler => InvokeOnMainThreadAsync(() =>
			{
				var originalMapper = handler._mapper;
				var mapper = new PropertyMapper<IPicker, IPickerHandler>(originalMapper);
				var snapshot = Assert.Single(picker.Items);
				var observed = new List<string>();
				mapper.AppendToMapping(nameof(IPicker.Items), (_, view) => snapshot = Assert.Single(view.Items));
				mapper.PrependToMapping(nameof(Picker.ItemsSource), (_, _) => observed.Add(snapshot));
				handler._mapper = mapper;
				try
				{
					picker.BindingContext = new AncestorIndexContext(["B"], 0);
					Assert.Equal("B", Assert.Single(observed));
				}
				finally
				{
					handler._mapper = originalMapper;
				}
			}));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, true)]
		[InlineData(true, true, true)]
		[InlineData(true, true, true, BindingMode.TwoWay)]
		[InlineData(true, false, true, BindingMode.TwoWay)]
		[InlineData(true, false, false, BindingMode.OneWay, true)]
		[InlineData(true, true, false, BindingMode.OneWay, true)]
#if ANDROID
		[InlineData(true, false, true, BindingMode.OneWayToSource)]
		[InlineData(true, false, false, BindingMode.OneWay, false, RelativeBindingSourceMode.Self)]
		[InlineData(true, false, false, BindingMode.OneWay, false, RelativeBindingSourceMode.FindAncestor)]
		[InlineData(true, false, false, BindingMode.OneWay, false, RelativeBindingSourceMode.TemplatedParent)]
		[InlineData(true, true, false, BindingMode.OneWay, false, RelativeBindingSourceMode.Self)]
		[InlineData(true, true, false, BindingMode.OneWay, false, RelativeBindingSourceMode.FindAncestor)]
		[InlineData(true, true, false, BindingMode.OneWay, false, RelativeBindingSourceMode.TemplatedParent)]
		[InlineData(true, false, false, BindingMode.OneWay, false, null, true)]
		[InlineData(true, false, false, BindingMode.OneWay, true, null, true)]
#endif
		public async Task PrependedItemsSourceMappingRefreshesPendingItemsForStableWritableSelection(bool bindItem,
			bool outputOnlyItem = false, bool explicitInputIndex = false, BindingMode explicitIndexMode = BindingMode.OneWay,
			bool implicitInputIndex = false, RelativeBindingSourceMode? relativeInputIndex = null, bool compositeInputIndex = false)
		{
			var previous = new PendingItemsContext(["A"], 0);
			Picker picker = relativeInputIndex == RelativeBindingSourceMode.Self ? new FixedIndexPicker() : new Picker();
			PickerOptionsHost indexHost = null;
			if (relativeInputIndex == RelativeBindingSourceMode.FindAncestor)
				indexHost = new PickerOptionsHost { Content = picker };
			else if (relativeInputIndex == RelativeBindingSourceMode.TemplatedParent)
				indexHost = new PickerOptionsHost { ControlTemplate = new ControlTemplate(() => picker) };
			picker.BindingContext = previous;
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PendingItemsContext.Items), BindingMode.OneWay);
			if (bindItem)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PendingItemsContext.Item),
					outputOnlyItem ? BindingMode.OneWayToSource : BindingMode.TwoWay);
			else
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PendingItemsContext.Index), BindingMode.TwoWay);
			if (explicitInputIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, new Binding(nameof(PendingItemsContext.Index),
					explicitIndexMode, source: previous));
			else if (compositeInputIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, new MultiBinding
				{
					Bindings = [new Binding(nameof(PendingItemsContext.Index), BindingMode.OneWay,
						source: implicitInputIndex ? null : previous)],
					Converter = new FirstValueConverter(),
					Mode = BindingMode.OneWay
				});
			else if (implicitInputIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PendingItemsContext.Index), BindingMode.OneWay);
			else if (relativeInputIndex is { } mode)
			{
				var source = mode == RelativeBindingSourceMode.FindAncestor
					? new RelativeBindingSource(mode, typeof(PickerOptionsHost))
					: new RelativeBindingSource(mode);
				picker.SetBinding(Picker.SelectedIndexProperty, new Binding(nameof(FixedIndexPicker.FixedIndex),
					BindingMode.OneWay, source: source));
			}
			else if (outputOnlyItem)
				picker.SelectedIndex = 0;

			await AttachAndRun<PickerHandler>(picker, handler => InvokeOnMainThreadAsync(() =>
			{
				Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
				var previousWrites = previous.IndexWrites;
				var originalMapper = handler._mapper;
				var mapper = new PropertyMapper<IPicker, IPickerHandler>(originalMapper);
				var snapshotCount = picker.Items.Count;
				var observed = new List<int>();
				mapper.AppendToMapping(nameof(IPicker.Items), (_, view) => snapshotCount = view.Items.Count);
				mapper.PrependToMapping(nameof(Picker.ItemsSource), (_, _) => observed.Add(snapshotCount));
				handler._mapper = mapper;
				try
				{
					var next = new PendingItemsContext(["A", "B"], outputOnlyItem && !implicitInputIndex ? -1 : 0);
					picker.BindingContext = next;

					Assert.Equal(2, Assert.Single(observed));
					Assert.Equal(2, snapshotCount);
					Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
					Assert.Equal(previousWrites, previous.IndexWrites);
					if (outputOnlyItem)
						Assert.Equal("A", next.Item);
					else
						Assert.Equal(0, next.IndexWrites);
				}
				finally
				{
					handler._mapper = originalMapper;
				}
			}));
			GC.KeepAlive(indexHost);
		}

		sealed class FixedIndexPicker : Picker
		{
			public int FixedIndex => 0;
		}

#if ANDROID
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, false)]
		[InlineData(false, true, true)]
		public async Task MaterialItemsSourceMappingSeesRefreshedItems(bool bindItem, bool bindIndex = true, bool explicitIndexSource = false)
		{
			var picker = new Picker { BindingContext = new AncestorIndexContext(["A"], 0) };
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(AncestorIndexContext.Items), BindingMode.OneWay);
			if (bindItem)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(AncestorIndexContext.Item), BindingMode.OneWay);
			if (explicitIndexSource)
				picker.SetBinding(Picker.SelectedIndexProperty, new Binding(nameof(AncestorItemContext.Index), BindingMode.TwoWay,
					source: new AncestorItemContext { Index = 0 }));
			else if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(AncestorIndexContext.Index), BindingMode.OneWay);

			await AttachAndRun<PickerHandler2>(picker, handler => InvokeOnMainThreadAsync(() =>
			{
				Assert.Equal("A", handler.PlatformView.Picker.Text);
				var originalMapper = handler._mapper;
				var mapper = new PropertyMapper<IPicker, PickerHandler2>(originalMapper);
				var observed = new List<string>();
				mapper.AppendToMapping(nameof(Picker.ItemsSource), (_, _) => observed.Add(handler.PlatformView.Picker.Text));
				handler._mapper = mapper;
				try
				{
					picker.BindingContext = new AncestorIndexContext(["B"], 0);
					Assert.Equal("B", Assert.Single(observed));
				}
				finally
				{
					handler._mapper = originalMapper;
				}
			}));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task MaterialPickerRetainsAncestorItemsSourceOrderWithCustomIndexMapping(bool bindIndex)
		{
			var previous = new PendingItemsContext(["A", "B"], 0);
			var next = new PendingItemsContext(["A", "C"], 0);
			var picker = new Picker();
			var parent = new ContentView { BindingContext = previous, Content = picker };
			var observed = new List<System.Collections.IList>();
			picker.BindingContextChanged += (_, _) => observed.Add(picker.ItemsSource);
			picker.SetBinding(Picker.ItemsSourceProperty, new TypedBinding<PendingItemsContext, string[]>(
				model => (model.Items, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PendingItemsContext))
			});
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PendingItemsContext.Index), BindingMode.TwoWay);
			else
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PendingItemsContext.Item), BindingMode.TwoWay);

			await AttachAndRun<PickerHandler2>(picker, handler => InvokeOnMainThreadAsync(() =>
			{
				Assert.Equal("A", picker.SelectedItem);
				observed.Clear();
				int indexMappingCalls = 0;
				var originalMapper = handler._mapper;
				var mapper = new PropertyMapper<IPicker, PickerHandler2>(originalMapper);
				mapper.AppendToMapping(nameof(IPicker.SelectedIndex), (_, _) => indexMappingCalls++);
				handler._mapper = mapper;
				try
				{
					parent.BindingContext = next;
				}
				finally
				{
					handler._mapper = originalMapper;
				}

				Assert.Same(previous.Items, Assert.Single(observed));
				Assert.Same(next.Items, picker.ItemsSource);
				Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
				Assert.Equal(0, indexMappingCalls);
			}));
		}
#endif

		[Theory]
		[InlineData(false, true)]
#if ANDROID
		[InlineData(true, false)]
#endif
		public async Task ForwardingIndexMapperPreservesMixedAncestorSelectionObserverOrder(bool material, bool assignedItems)
		{
			var previous = new AncestorItemContext { Choice = "A", Index = 0 };
			var next = new AncestorItemContext { Choice = "B", Index = 1 };
			var picker = assignedItems ? new Picker { ItemsSource = new[] { "A", "B" } } : new Picker { Items = { "A", "B" } };
			var parent = new ContentView { Content = picker, BindingContext = previous };
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(AncestorItemContext));
			picker.SetBinding(Picker.SelectedItemProperty, new TypedBinding<AncestorItemContext, string>(
				model => (model.Choice, true), (model, item) => model.Choice = item, null)
			{ Mode = BindingMode.TwoWay, Source = source });
			picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<AncestorItemContext, int>(
				model => (model.Index, true), null, null)
			{ Mode = BindingMode.OneWay, Source = source });

			Task AssertOrder(ElementHandler handler) => InvokeOnMainThreadAsync(() =>
			{
				Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
				observed.Clear();
				var originalMapper = handler._mapper;
				var mapper = new PropertyMapper<IPicker, IViewHandler>(originalMapper);
				int indexCalls = 0;
				mapper.AppendToMapping(nameof(IPicker.SelectedIndex), (_, _) => indexCalls++);
				handler._mapper = mapper;
				try
				{
					parent.BindingContext = next;
					Assert.Equal((0, (object)"A"), Assert.Single(observed));
					Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
					Assert.Equal("A", previous.Choice);
					Assert.Equal("B", next.Choice);
					Assert.True(indexCalls > 0);
				}
				finally
				{
					handler._mapper = originalMapper;
				}
			});

#if ANDROID
			if (material)
			{
				await AttachAndRun<PickerHandler2>(picker, handler => AssertOrder(handler));
				return;
			}
#endif
			await AttachAndRun<PickerHandler>(picker, handler => AssertOrder(handler));
		}

		sealed class AncestorIndexContext(string[] items, int index)
		{
			public string[] Items { get; } = items;
			public int Index { get; } = index;
			public string Item => Items[Index];
			public string Title { get; init; }
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		[InlineData(false, true, true)]
		[InlineData(true, false, true)]
#if WINDOWS
		[InlineData(false, true, false, true)]
#endif
		public async Task TypedAncestorItemsSourceRetainsNotificationOrderWithStockHandler(bool changesSelection,
			bool customizeIndexMapping = false, bool bindIndex = false, bool mapperChangesSelection = false)
		{
			var previous = new PendingItemsContext(["A", "B"], 0);
			var next = new PendingItemsContext(["A", "C"], changesSelection ? 1 : 0);
			var picker = new Picker();
			var parent = new ContentView { BindingContext = previous, Content = picker };
			int indexMappingCalls = 0;
			var observed = new List<(System.Collections.IList Items, int IndexMappingCalls)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.ItemsSource, indexMappingCalls));
			picker.SetBinding(Picker.ItemsSourceProperty, new TypedBinding<PendingItemsContext, string[]>(
				model => (model.Items, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PendingItemsContext))
			});
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PendingItemsContext.Index), BindingMode.TwoWay);
			else
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PendingItemsContext.Item), BindingMode.TwoWay);

			await AttachAndRun<PickerHandler>(picker, handler => InvokeOnMainThreadAsync(() =>
			{
				Assert.Equal("A", picker.SelectedItem);
				observed.Clear();
				var previousWrites = previous.IndexWrites;
				var originalMapper = handler._mapper;
				if (customizeIndexMapping)
				{
					var mapper = new PropertyMapper<IPicker, IPickerHandler>(originalMapper);
					mapper.AppendToMapping(nameof(IPicker.SelectedIndex), (_, view) =>
					{
						indexMappingCalls++;
						if (mapperChangesSelection && view.SelectedIndex == 0)
							view.SelectedIndex = 1;
					});
					handler._mapper = mapper;
				}
				try
				{
					parent.BindingContext = next;
				}
				finally
				{
					handler._mapper = originalMapper;
				}

				var snapshot = Assert.Single(observed);
				if (customizeIndexMapping)
					Assert.Equal(0, snapshot.IndexMappingCalls);
				Assert.Same(changesSelection ? next.Items : previous.Items, snapshot.Items);
				Assert.Same(next.Items, picker.ItemsSource);
				var finalIndex = changesSelection || mapperChangesSelection ? 1 : 0;
				Assert.Equal(next.Items[finalIndex], picker.SelectedItem);
				Assert.Equal(finalIndex, picker.SelectedIndex);
				Assert.Equal(previousWrites, previous.IndexWrites);
				Assert.Equal("A", previous.Item);
				Assert.Equal(next.Items[finalIndex], next.Item);
#if WINDOWS
				Assert.Equal(picker.SelectedIndex, handler.PlatformView.SelectedIndex);
#else
				Assert.Equal(picker.SelectedItem, handler.PlatformView.Text);
#endif
			}));
		}

		sealed class PendingItemsContext(string[] items, int index)
		{
			public string[] Items { get; } = items;
			public int IndexWrites { get; private set; }
			public string Item
			{
				get => index >= 0 ? Items[index] : null;
				set => Index = Array.IndexOf(Items, value);
			}

			public int Index
			{
				get => index;
				set
				{
					index = value;
					IndexWrites++;
				}
			}
		}

		public sealed class InheritedPickerHandler : PickerHandler
		{
		}

		[Theory]
		[InlineData(false)]
		[InlineData(false, nameof(Picker.ItemsSource))]
		[InlineData(false, nameof(Picker.ItemsSource), true)]
		[InlineData(false, nameof(Picker.ItemsSource), false, true)]
		[InlineData(false, nameof(Picker.ItemsSource), true, true)]
		[InlineData(false, nameof(Picker.ItemsSource), false, false, true)]
		[InlineData(false, nameof(Picker.ItemsSource), true, false, true)]
		[InlineData(false, nameof(Picker.ItemsSource), true, true, false, true)]
#if ANDROID
		[InlineData(true)]
		[InlineData(true, nameof(IPicker.SelectedIndex), false, false, false, false, true)]
		[InlineData(true, nameof(IPicker.SelectedIndex), false, true, false, false, true)]
		[InlineData(true, nameof(IPicker.Items))]
		[InlineData(true, nameof(Picker.ItemsSource))]
		[InlineData(true, nameof(IPicker.Items), true)]
		[InlineData(true, nameof(Picker.ItemsSource), true)]
		[InlineData(true, null, false, true)]
		[InlineData(true, nameof(IPicker.Items), false, true)]
		[InlineData(true, nameof(IPicker.Items), true, true)]
		[InlineData(true, nameof(IPicker.Items), true, true, false, true)]
		[InlineData(true, nameof(Picker.ItemsSource), true, true, false, true)]
#endif
		public async Task PickerHandlersPreserveAncestorIndexOrderWithEquivalentItems(bool material, string customMapping = null,
			bool changesSelection = false, bool bindItem = false, bool alsoAppendItems = false, bool clearSelectedItem = false,
			bool replacementKeepsSelection = false)
		{
			var picker = new Picker();
			var parent = new ContentView
			{
				BindingContext = new AncestorIndexContext(["A", "B"], 0),
				Content = picker
			};
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(AncestorIndexContext.Items), BindingMode.OneWay);
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(AncestorIndexContext));
			if (bindItem)
				picker.SetBinding(Picker.SelectedItemProperty, new TypedBinding<AncestorIndexContext, string>(
					model => (model.Item, true), null, null) { Mode = BindingMode.OneWay, Source = source });
			picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<AncestorIndexContext, int>(
				model => (model.Index, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = source
			});

			void ChangeContext()
			{
				Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
				observed.Clear();
				parent.BindingContext = new AncestorIndexContext(["A", replacementKeepsSelection ? "D" : "B"], 1);
				Assert.Equal(changesSelection ? (1, (object)"B") : (0, (object)"A"), Assert.Single(observed));
				Assert.Equal((1, (object)(replacementKeepsSelection ? "D" : "B")), (picker.SelectedIndex, picker.SelectedItem));
			}

#if ANDROID
			if (material)
			{
				await AttachAndRun<PickerHandler2>(picker, handler => InvokeOnMainThreadAsync(() =>
				{
					var originalMapper = handler._mapper;
					int customCalls = 0;
					if (customMapping is not null)
					{
						var originalMapping = originalMapper.GetProperty(customMapping);
						handler._mapper = new PropertyMapper<IPicker, PickerHandler2>(originalMapper)
						{
							[customMapping] = (h, view) =>
							{
								customCalls++;
								originalMapping?.Invoke(h, view);
								if (clearSelectedItem)
									((Picker)view).SelectedItem = null;
								else if (changesSelection)
									view.SelectedIndex = -1;
							}
						};
					}

					try
					{
						ChangeContext();
						Assert.Equal(replacementKeepsSelection ? "D" : "B", handler.PlatformView.Picker.Text);
						if (customMapping is not null)
							Assert.Equal(1, customCalls);
					}
					finally
					{
						handler._mapper = originalMapper;
					}
				}));
				return;
			}
#endif
			await AttachAndRun<InheritedPickerHandler>(picker, async handler =>
			{
				await InvokeOnMainThreadAsync(() =>
				{
					var originalMapper = handler._mapper;
					var sharedMapper = PickerHandler.Mapper;
					int calls = 0;
					int itemsCalls = 0;
					if (customMapping is not null)
					{
						var mapper = new PropertyMapper<IPicker, IPickerHandler>(originalMapper);
						mapper.AppendToMapping(customMapping, (_, view) =>
						{
							calls++;
							if (clearSelectedItem)
								((Picker)view).SelectedItem = null;
							else if (changesSelection)
								view.SelectedIndex = -1;
						});
						if (alsoAppendItems)
							mapper.AppendToMapping(nameof(IPicker.Items), (_, _) => itemsCalls++);
						PickerHandler.Mapper = mapper;
						handler._mapper = mapper;
					}

					try
					{
						ChangeContext();
						if (customMapping is not null)
							Assert.Equal(1, calls);
						if (alsoAppendItems)
							Assert.Equal(1, itemsCalls);
					}
					finally
					{
						handler._mapper = originalMapper;
						PickerHandler.Mapper = sharedMapper;
					}
				});
				Assert.Equal("B", await GetPlatformControlText(handler.PlatformView));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task BindingContextChangeRefreshesDisplayedSelection(bool bindSelectionFirst)
		{
			var apple = new PickerSelectionContext("Apple", true);
			var banana = new PickerSelectionContext("Banana", true);
			var none = new PickerSelectionContext("Orange", false);
			var picker = new Picker { ItemDisplayBinding = new Binding(nameof(PickerOption.Text)) };

			void BindSelection() => picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			if (bindSelectionFirst)
				BindSelection();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			if (!bindSelectionFirst)
				BindSelection();

			await AttachAndRun<PickerHandler>(picker, async handler =>
			{
				foreach (var (context, expected, index) in new[]
				{
					(apple, "Apple", 0), (banana, "Banana", 0), (none, (string)null, -1), (apple, "Apple", 0)
				})
				{
					await InvokeOnMainThreadAsync(() => { picker.BindingContext = context; });

					Assert.Same(index < 0 ? null : context.Items[index], picker.SelectedItem);
					Assert.Equal(index, picker.SelectedIndex);
					var displayed = await GetDisplayedSelectionText(handler);
					Assert.Equal(expected ?? string.Empty, displayed ?? string.Empty);
				}

				Task<string> GetDisplayedSelectionText(PickerHandler handler)
				{
#if WINDOWS
					return InvokeOnMainThreadAsync(() =>
					{
						handler.PlatformView.UpdateLayout();
						return handler.PlatformView
							.GetDescendantByName<UI.Xaml.Controls.ContentPresenter>("ContentPresenter")
							?.GetFirstDescendant<UI.Xaml.Controls.TextBlock>()?.Text;
					});
#else
					return GetPlatformControlText(handler.PlatformView);
#endif
				}

				Assert.Same(apple.Items[0], apple.SelectedItem);
				Assert.Same(banana.Items[0], banana.SelectedItem);
				Assert.Null(none.SelectedItem);
				Assert.Equal(0, apple.ChangedSelectionWrites + banana.ChangedSelectionWrites + none.ChangedSelectionWrites);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task BindingContextChangeMapsSelectionBeforeLaterTitleNotification(bool sameIndex)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			picker.SetBinding(Picker.SelectedItemProperty, "Choice", BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, "Caption");
			picker.BindingContext = new { Items = new[] { "A", "B" }, Choice = "A", Caption = "First" };

			await AttachAndRun<PickerHandler>(picker, async handler =>
			{
				await InvokeOnMainThreadAsync(() =>
				{
					Assert.Equal("A", GetNativeSelection());
					string observedSelection = null;
					picker.PropertyChanged += (_, args) =>
					{
						if (args.PropertyName == nameof(Picker.Title))
							observedSelection = GetNativeSelection();
					};

					picker.BindingContext = new { Items = sameIndex ? new[] { "B", "A" } : new[] { "A", "B" }, Choice = "B", Caption = "Second" };

					Assert.Equal("B", observedSelection);

					string GetNativeSelection()
					{
#if WINDOWS
						int index = handler.PlatformView.SelectedIndex;
						return index < 0 ? null : (string)handler.PlatformView.Items[index];
#else
						return handler.PlatformView.Text;
#endif
					}
				});
			});
		}

#if ANDROID
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ForwardingItemsMapperPreservesAncestorIndexOrderWithSharedItems(bool templated)
		{
			string[] items = ["A", "B"];
			var previous = new AncestorItemContext { Index = 0 };
			var next = new AncestorItemContext { Index = 1 };
			var picker = new Picker();
			ContentView parent;
			if (templated)
			{
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Options),
					BindingMode.OneWay, source: RelativeBindingSource.TemplatedParent));
				parent = new PickerOptionsHost { Options = items, BindingContext = previous, ControlTemplate = new ControlTemplate(() => picker) };
			}
			else
			{
				parent = new ContentView { BindingContext = previous, Content = picker };
				picker.SetBinding(Picker.ItemsSourceProperty, new TypedBinding<AncestorItemContext, string[]>(
					_ => (items, true), null, null) { Mode = BindingMode.OneWay });
			}
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<AncestorItemContext, int>(
				model => (model.Index, true), (model, index) => model.Index = index, null)
			{
				Mode = BindingMode.TwoWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(AncestorItemContext))
			});

			await AttachAndRun<PickerHandler>(picker, handler => InvokeOnMainThreadAsync(() =>
			{
				var originalMapper = handler._mapper;
				var mapper = new PropertyMapper<IPicker, IPickerHandler>(originalMapper);
				int reloads = 0;
				mapper.AppendToMapping(nameof(IPicker.Items), (_, _) => reloads++);
				handler._mapper = mapper;
				try
				{
					parent.BindingContext = next;
					Assert.Equal((0, (object)"A"), Assert.Single(observed));
					Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
					Assert.Equal(0, previous.Index);
					Assert.Equal(0, reloads);
				}
				finally
				{
					handler._mapper = originalMapper;
				}
			}));
		}

		[Fact]
		public async Task MaterialItemsSourceRefreshesNativeSelectionBeforeLaterTitleBinding()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(TitleSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(TitleSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(TitleSelectionContext.Choice), BindingMode.OneWay);
			picker.BindingContext = new TitleSelectionContext("First", "A");

			await AttachAndRun<PickerHandler2>(picker, handler => InvokeOnMainThreadAsync(() =>
			{
				Assert.Equal("A", handler.PlatformView.Picker.Text);
				string observedSelection = null;
				picker.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName == nameof(Picker.Title))
						observedSelection = handler.PlatformView.Picker.Text;
				};

				picker.BindingContext = new TitleSelectionContext("Second", "B");

				Assert.Equal("B", observedSelection);
				Assert.Equal("B", handler.PlatformView.Picker.Text);
			}));
		}
#endif

		[Fact]
		public async Task TitleMappingDoesNotRefreshNativeSelectionBeforeSelectedItemBinding()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(TitleSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(TitleSelectionContext.Caption));
			picker.SetBinding(SemanticProperties.DescriptionProperty, nameof(TitleSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(TitleSelectionContext.Choice), BindingMode.TwoWay);
			picker.BindingContext = new TitleSelectionContext("First", "A");

			await AttachAndRun<PickerHandler>(picker, async handler =>
			{
				await InvokeOnMainThreadAsync(() =>
				{
					Assert.Equal("A", GetNativeSelection());
					string selectionAtDescription = null;
					object managedSelectionAtDescription = null;
					picker.PropertyChanged += (_, args) =>
					{
						if (args.PropertyName == SemanticProperties.DescriptionProperty.PropertyName)
						{
							selectionAtDescription = GetNativeSelection();
							managedSelectionAtDescription = picker.SelectedItem;
						}
					};

					picker.BindingContext = new TitleSelectionContext("Second", "B");

					Assert.Equal("A", managedSelectionAtDescription);
					Assert.Equal(managedSelectionAtDescription, selectionAtDescription);
					Assert.Equal("B", GetNativeSelection());

					string GetNativeSelection()
					{
#if WINDOWS
						int index = handler.PlatformView.SelectedIndex;
						return index < 0 ? null : (string)handler.PlatformView.Items[index];
#else
						return handler.PlatformView.Text;
#endif
					}
				});
			});
		}

		sealed class TitleSelectionContext(string caption, string choice)
		{
			public string Caption { get; } = caption;
			public string Choice { get; set; } = choice;
			public string[] Items { get; } = [choice];
		}

		[Fact]
		public async Task BoundItemsRemovalUpdatesAttachedSelectionBeforeCollectionObservers()
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, new Binding("Items", source: new { Items = items }));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(CollectionSelectionContext.Choice), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(CollectionSelectionContext.Caption));
			var previous = new CollectionSelectionContext("First");
			picker.BindingContext = previous;

			await AttachAndRun<PickerHandler>(picker, async handler =>
			{
				await InvokeOnMainThreadAsync(() =>
				{
					var observed = new List<(string, int, object)>();
					picker.SelectedIndexChanged += (_, _) => observed.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
					items.CollectionChanged += (_, _) => observed.Add(("Items", picker.SelectedIndex, picker.SelectedItem));
					picker.PropertyChanged += (_, args) =>
					{
						if (args.PropertyName == nameof(Picker.Title))
							items.RemoveAt(0);
					};

					picker.BindingContext = new CollectionSelectionContext("Second");

					Assert.Equal(new[] { ("Index", 0, (object)"B"), ("Items", 0, (object)"B") }, observed);
#if WINDOWS
					Assert.Equal(0, handler.PlatformView.SelectedIndex);
#else
					Assert.Equal("B", handler.PlatformView.Text);
#endif
					Assert.Equal("B", previous.Choice);
				});
			});
		}

		sealed class CollectionSelectionContext(string caption)
		{
			public string Caption { get; } = caption;
			public string Choice { get; set; } = "B";
		}

		[Theory]
		[InlineData(false)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		[InlineData(false, false, false, true)]
#if ANDROID
		[InlineData(true)]
		[InlineData(true, true)]
		[InlineData(true, false, true)]
		[InlineData(true, false, false, true)]
#endif
		public async Task ReattachedLocalIndexPreservesItemsMapperOrder(bool material, bool replace = false, bool reset = false,
			bool useSelfItems = false)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var previous = new AncestorItemContext { Index = 1, Choice = "First" };
			var next = new AncestorItemContext { Index = 1, Choice = "Second" };
			var picker = useSelfItems ? new SelfItemsPicker { Options = items } : new Picker();
			picker.BindingContext = previous;
			picker.SetBinding(Picker.ItemsSourceProperty, useSelfItems
				? new Binding(nameof(SelfItemsPicker.Options), BindingMode.OneWay, source: RelativeBindingSource.Self)
				: new Binding("Items", BindingMode.OneWay, source: new { Items = items }));
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(AncestorItemContext.Index), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(AncestorItemContext.Choice));

			Task VerifyOrder(ElementHandler handler) => InvokeOnMainThreadAsync(() =>
			{
				Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
				var observed = new List<(string, int)>();
				var originalMapper = handler._mapper;
				var mapper = new PropertyMapper<IPicker, IViewHandler>(originalMapper);
				mapper.AppendToMapping(nameof(IPicker.Items), (_, view) =>
				{
					if (replace)
						Assert.Equal("C", view.GetItem(1));
					if (reset)
						Assert.Empty(view.Items);
					observed.Add(("Items", view.SelectedIndex));
				});
				picker.SelectedIndexChanged += (_, _) => observed.Add(("Index", picker.SelectedIndex));
				picker.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName == nameof(Picker.Title))
					{
						if (reset)
							items.Clear();
						else if (replace)
							items[1] = "C";
						else
							items.Move(1, 0);
					}
				};
				handler._mapper = mapper;
				try
				{
					picker.BindingContext = next;

					var expectedIndex = replace || reset ? -1 : 0;
					Assert.Equal(new[] { ("Items", 1), ("Index", expectedIndex) }, observed);
					Assert.Equal((expectedIndex, expectedIndex == -1 ? null : (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
					Assert.Equal(1, previous.Index);
					Assert.Equal(expectedIndex, next.Index);
					if (expectedIndex == -1 && handler is PickerHandler legacyHandler)
					{
#if WINDOWS
						Assert.Equal(-1, legacyHandler.PlatformView.SelectedIndex);
#else
						Assert.Empty(legacyHandler.PlatformView.Text ?? string.Empty);
#endif
					}
#if ANDROID
					if (expectedIndex == -1 && handler is PickerHandler2 materialHandler)
						Assert.Empty(materialHandler.PlatformView.Picker.Text ?? string.Empty);
#endif
				}
				finally
				{
					handler._mapper = originalMapper;
				}
			});

#if ANDROID
			if (material)
			{
				await AttachAndRun<PickerHandler2>(picker, handler => VerifyOrder(handler));
				return;
			}
#endif
			await AttachAndRun<PickerHandler>(picker, handler => VerifyOrder(handler));
		}

		sealed class PickerOption(string text)
		{
			public string Text { get; } = text;
		}

		sealed class PickerSelectionContext
		{
			PickerOption _selectedItem;

			public PickerSelectionContext(string label, bool hasSelection)
			{
				Items = new[] { new PickerOption(label) };
				_selectedItem = hasSelection ? Items[0] : null;
			}

			public PickerOption[] Items { get; }
			public int ChangedSelectionWrites { get; private set; }

			public PickerOption SelectedItem
			{
				get => _selectedItem;
				set
				{
					if (_selectedItem != value)
						ChangedSelectionWrites++;
					_selectedItem = value;
				}
			}
		}

		[Fact]
		[Description("The BackgroundColor of a Picker should match with native background color")]
		public async Task PickerBackgroundColorConsistent()
		{
			var expected = Colors.AliceBlue;
			var picker = new Picker()
			{
				BackgroundColor = expected,
				HeightRequest = 100,
				WidthRequest = 200
			};

			await ValidateHasColor(picker, expected, typeof(PickerHandler));
		}

		[Fact]
		[Description("The Opacity property of a Picker should match with native Opacity")]
		public async Task VerifyPickerOpacityProperty()
		{
			var picker = new Picker
			{
				Opacity = 0.35f
			};
			var expectedValue = picker.Opacity;

			var handler = await CreateHandlerAsync<PickerHandler>(picker);
			await InvokeOnMainThreadAsync(async () =>
			{
				var nativeOpacityValue = await GetPlatformOpacity(handler);
				Assert.Equal(expectedValue, nativeOpacityValue);
			});
		}
	}
}