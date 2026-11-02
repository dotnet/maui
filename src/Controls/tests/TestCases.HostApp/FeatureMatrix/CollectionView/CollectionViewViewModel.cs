using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Maui.Controls.Sample;

public class Grouping<TKey, TItem> : ObservableCollection<TItem>
{
	public TKey Key { get; }

	public Grouping(TKey key, IEnumerable<TItem> items) : base(items)
	{
		Key = key;
	}
}

public enum ItemsSourceType
{
	None,
	ObservableCollectionT,
	ObservableCollectionT2,
	ObservableCollectionT3,
	ObservableCollection25T,
	ObservableCollection5T,
	GroupedListT,
	EmptyGroupedListT,
	EmptyObservableCollectionT,
	GroupedListT2,
	GroupedListT3,
	ObservableCollectionStringT,
	ObservableCollectionModelT,
	ListT,
	ListModelT,
	GroupedListStringT,
	GroupedListModelT,
	EmptyGroupedListModelT,
	EmptyObservableCollectionModelT
}

public class CollectionViewViewModel : INotifyPropertyChanged
{
	private object _emptyView;
	private object _header;
	private object _footer;
	private FlowDirection _flowDirection;
	private DataTemplate _emptyViewTemplate;
	private DataTemplate _headerTemplate;
	private DataTemplate _footerTemplate;
	private DataTemplate _groupHeaderTemplate;
	private DataTemplate _groupFooterTemplate;
	private DataTemplate _itemTemplate;
	private IItemsLayout _itemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical);
	private ItemsSourceType _itemsSourceType = ItemsSourceType.None;
	private bool _isGrouped = false;
	private bool _canReorderItems = false;
	private bool _canMixGroups = false;
	private bool _itemsSourceStringItems = true;
	private ItemSizingStrategy _itemSizingStrategy;
	private ItemsUpdatingScrollMode _itemsUpdatingScrollMode;
	private ObservableCollection<CollectionViewTestItem> _observableCollection;
	private ObservableCollection<CollectionViewTestItem> _observableCollection25;
	private ObservableCollection<CollectionViewTestItem> _observableCollection5;
	private ObservableCollection<CollectionViewTestItem> _emptyObservableCollection;
	private List<Grouping<string, CollectionViewTestItem>> _groupedList;
	private List<Grouping<string, CollectionViewTestItem>> _emptyGroupedList;
	private ObservableCollection<CollectionViewTestItem> _observableCollection3;
	private ObservableCollection<ItemModel> _observableCollection2;
	private List<Grouping<string, CollectionViewTestItem>> _groupedList3;
	private List<Grouping<string, ItemModel>> _groupedList2;
	private ObservableCollection<CollectionViewTestItem> _observableCollectionString;
	private ObservableCollection<CollectionViewTestModelItem> _observableCollectionModel;
	private ObservableCollection<CollectionViewTestModelItem> _emptyObservableCollectionModel;
	private List<Grouping<string, CollectionViewTestItem>> _groupedListString;
	private List<Grouping<string, CollectionViewTestModelItem>> _groupedListModel;
	private List<Grouping<string, CollectionViewTestModelItem>> _emptyGroupedListModel;
	private List<CollectionViewTestItem> _list;
	private List<CollectionViewTestModelItem> _listModel;
	private SelectionMode _selectionMode = SelectionMode.None;
	private object _selectedItem;
	private ObservableCollection<object> _selectedItems = new ObservableCollection<object>();
	private ObservableCollection<object> _previousSelectedItems;
	private ScrollToPosition _scrollToPosition = ScrollToPosition.MakeVisible;
	private string _groupName = "Fruits";
	private int _groupIndex = 0;
	private string _scrollToByIndexOrItem = "Index";
	private string _scrollToItem;
	private int _scrollToIndex = 0;
	private int _selectionChangedEventCount = 0;
	private int _staleSelectedItemsChangedCount;
	private string _previousSelectionText;
	private string _currentSelectionText;
	private int fruitIndex = 0;
	private int groupAIndex = 0;
	private bool _isHeaderStringSelected;
	private bool _isFooterStringSelected;
	private bool _isHeaderGridSelected;
	private bool _isFooterGridSelected;
	private bool _isHeaderTemplateViewSelected;
	private bool _isFooterTemplateViewSelected;
	private bool _isGroupHeaderTemplateViewSelected;
	private bool _isGroupFooterTemplateViewSelected;
	private bool _isEmptyViewStringSelected;
	private bool _isEmptyViewGridSelected;
	private bool _isEmptyViewTemplateSelected;
	private bool _isItemTemplateSelected;
	private readonly bool _useCaptionAsString;

	public bool ShowAddRemoveButtons => ItemsSourceType == ItemsSourceType.ObservableCollectionT3 || ItemsSourceType == ItemsSourceType.GroupedListT3;

	public bool CanReplaceItemsSource =>
		ItemsSourceType is ItemsSourceType.ObservableCollectionStringT
			or ItemsSourceType.ObservableCollectionModelT
			or ItemsSourceType.ListT
			or ItemsSourceType.ListModelT
			or ItemsSourceType.GroupedListStringT
			or ItemsSourceType.GroupedListModelT;

	public event PropertyChangedEventHandler PropertyChanged;

	private readonly string[] _addSequenceFruits =
	{
		"Dragonfruit", "Passionfruit", "Starfruit", "Rambutan", "Durian", "Persimmon"
	};
	private int _addIndex = 0;

	public ICommand AddItemCommand { get; }

	public CollectionViewViewModel(bool isScrollingFeatureTest = false, bool useCaptionAsString = false)
	{
		_useCaptionAsString = useCaptionAsString;
		LoadItems(isScrollingFeatureTest);

		AddItemCommand = new Command(AddItem);

		GroupHeaderTemplate = CreateDefaultGroupHeaderTemplate();

		SetItemTemplate();
		SelectedItems.CollectionChanged += OnSelectedItemsChanged;
	}

	public void ResetItemsSourceProperties()
	{
		ClearSelection();
		_previousSelectedItems = null;
		_staleSelectedItemsChangedCount = 0;

		ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical);
		ItemsSourceType = ItemsSourceType.None;
		IsGrouped = false;
		ItemsSourceStringItems = true;
		fruitIndex = 0;
		groupAIndex = 0;
		_addIndex = 0;
		SelectionMode = SelectionMode.None;

		LoadItems();
		SetItemTemplate();
	}

	
	public void ResetEmptyViewProperties()
	{
		_emptyView = null;
		_emptyViewTemplate = null;
		_header = null;
		_footer = null;
		_itemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical);
		_itemsSourceType = ItemsSourceType.None;
		_isGrouped = false;
		_flowDirection = FlowDirection.MatchParent;

		SetItemTemplate();

		OnPropertyChanged(nameof(ItemsSource));
		OnPropertyChanged(nameof(IsGrouped));
		OnPropertyChanged(nameof(EmptyView));
		OnPropertyChanged(nameof(EmptyViewTemplate));
		OnPropertyChanged(nameof(Header));
		OnPropertyChanged(nameof(Footer));
		OnPropertyChanged(nameof(ItemsLayout));
		OnPropertyChanged(nameof(ItemsSourceType));
		OnPropertyChanged(nameof(FlowDirection));
		OnPropertyChanged(nameof(ShowAddRemoveButtons));
	}

	public object EmptyView
	{
		get => _emptyView;
		set { _emptyView = value; OnPropertyChanged(); }
	}

	public object Header
	{
		get => _header;
		set { _header = value; OnPropertyChanged(); }
	}

	public FlowDirection FlowDirection
	{
		get => _flowDirection;
		set { _flowDirection = value; OnPropertyChanged(); }
	}

	public object Footer
	{
		get => _footer;
		set { _footer = value; OnPropertyChanged(); }
	}

	public DataTemplate EmptyViewTemplate
	{
		get => _emptyViewTemplate;
		set { _emptyViewTemplate = value; OnPropertyChanged(); }
	}

	public DataTemplate HeaderTemplate
	{
		get => _headerTemplate;
		set { _headerTemplate = value; OnPropertyChanged(); }
	}

	public DataTemplate FooterTemplate
	{
		get => _footerTemplate;
		set { _footerTemplate = value; OnPropertyChanged(); }
	}

	public DataTemplate GroupHeaderTemplate
	{
		get => _groupHeaderTemplate;
		set { _groupHeaderTemplate = value; OnPropertyChanged(); }
	}

	public DataTemplate GroupFooterTemplate
	{
		get => _groupFooterTemplate;
		set { _groupFooterTemplate = value; OnPropertyChanged(); }
	}

	public DataTemplate ItemTemplate
	{
		get => _itemTemplate;
		set { _itemTemplate = value; OnPropertyChanged(); }
	}

	public IItemsLayout ItemsLayout
	{
		get => _itemsLayout;
		set
		{
			if (_itemsLayout != value)
			{
				_itemsLayout = value;
				OnPropertyChanged();
			}
		}
	}

	public ItemsSourceType ItemsSourceType
	{
		get => _itemsSourceType;
		set
		{
			if (_itemsSourceType != value)
			{
				_itemsSourceType = value;
				OnPropertyChanged();
				OnPropertyChanged(nameof(ItemsSource));
				OnPropertyChanged(nameof(ItemsSourceItemCount));
				OnPropertyChanged(nameof(ItemsSourceItemOrder));
				OnPropertyChanged(nameof(ShowAddRemoveButtons));
				OnPropertyChanged(nameof(CanReplaceItemsSource));
				SetItemTemplate();
			}
		}
	}

	public bool CanReorderItems
	{
		get => _canReorderItems;
		set
		{
			if (_canReorderItems != value)
			{
				_canReorderItems = value;
				OnPropertyChanged();
			}
		}
	}
	public bool CanMixGroups
	{
		get => _canMixGroups;
		set
		{
			if (_canMixGroups != value)
			{
				_canMixGroups = value;
				OnPropertyChanged();
			}
		}
	}

	public bool IsGrouped
	{
		get => _isGrouped;
		set
		{
			if (_isGrouped != value)
			{
				_isGrouped = value;
				OnPropertyChanged();
			}
		}
	}

	public ScrollToPosition ScrollToPosition
	{
		get => _scrollToPosition;
		set
		{
			if (_scrollToPosition != value)
			{
				_scrollToPosition = value;
				OnPropertyChanged();
			}
		}
	}

	public string GroupName
	{
		get => _groupName;
		set
		{
			if (_groupName != value)
			{
				_groupName = value;
				OnPropertyChanged();
			}
		}
	}

	public int GroupIndex
	{
		get => _groupIndex;
		set
		{
			if (_groupIndex != value)
			{
				_groupIndex = value;
				OnPropertyChanged();
			}
		}
	}

	public string ScrollToByIndexOrItem
	{
		get => _scrollToByIndexOrItem;
		set
		{
			if (_scrollToByIndexOrItem != value)
			{
				_scrollToByIndexOrItem = value;
				OnPropertyChanged();
			}
		}
	}

	public string ScrollToItem
	{
		get => _scrollToItem;
		set
		{
			if (_scrollToItem != value)
			{
				_scrollToItem = value;
				OnPropertyChanged();
			}
		}
	}

	public int ScrollToIndex
	{
		get => _scrollToIndex;
		set
		{
			if (_scrollToIndex != value)
			{
				_scrollToIndex = value;
				OnPropertyChanged();
			}
		}
	}

	public object ItemsSource
	{
		get
		{
			return ItemsSourceType switch
			{
				ItemsSourceType.ObservableCollectionT => _observableCollection,
				ItemsSourceType.ObservableCollection25T => _observableCollection25,
				ItemsSourceType.ObservableCollection5T => _observableCollection5,
				ItemsSourceType.ObservableCollectionT3 => _observableCollection3,
				ItemsSourceType.ObservableCollectionT2 => _observableCollection2,
				ItemsSourceType.GroupedListT => _groupedList,
				ItemsSourceType.GroupedListT2 => _groupedList2,
				ItemsSourceType.EmptyGroupedListT => _emptyGroupedList,
				ItemsSourceType.GroupedListT3 => _groupedList3,
				ItemsSourceType.EmptyObservableCollectionT => _emptyObservableCollection,
				ItemsSourceType.ObservableCollectionStringT => _observableCollectionString,
				ItemsSourceType.ObservableCollectionModelT => _observableCollectionModel,
				ItemsSourceType.GroupedListModelT => _groupedListModel,
				ItemsSourceType.GroupedListStringT => _groupedListString,
				ItemsSourceType.ListT => _list,
				ItemsSourceType.ListModelT => _listModel,
				ItemsSourceType.EmptyGroupedListModelT => _emptyGroupedListModel,
				ItemsSourceType.EmptyObservableCollectionModelT => _emptyObservableCollectionModel,
				ItemsSourceType.None => null,
				_ => null
			};
		}
	}

	public int ItemsSourceItemCount => GetItemsSourceCaptions().Count();

	public string ItemsSourceItemOrder => string.Join("|", GetItemsSourceCaptions());

	private IEnumerable<string> GetItemsSourceCaptions()
	{
		return ItemsSource switch
		{
			IEnumerable<CollectionViewTestItem> items => items.Select(item => item.Caption),
			IEnumerable<CollectionViewTestModelItem> items => items.Select(item => item.Caption),
			IEnumerable<Grouping<string, CollectionViewTestItem>> groups => groups.SelectMany(group => group).Select(item => item.Caption),
			IEnumerable<Grouping<string, CollectionViewTestModelItem>> groups => groups.SelectMany(group => group).Select(item => item.Caption),
			_ => Enumerable.Empty<string>()
		};
	}

	public ItemSizingStrategy ItemSizingStrategy
	{
		get => _itemSizingStrategy;
		set
		{
			if (_itemSizingStrategy != value)
			{
				_itemSizingStrategy = value;
				OnPropertyChanged();
			}
		}
	}

	public ItemsUpdatingScrollMode ItemsUpdatingScrollMode
	{
		get => _itemsUpdatingScrollMode;
		set
		{
			if (_itemsUpdatingScrollMode != value)
			{
				_itemsUpdatingScrollMode = value;
				OnPropertyChanged();
			}
		}
	}

	public SelectionMode SelectionMode
	{
		get => _selectionMode;
		set
		{
			if (_selectionMode != value)
			{
				_selectionMode = value;
				OnPropertyChanged();
				OnPropertyChanged(nameof(SelectedItemsCount));
				OnPropertyChanged(nameof(SelectedItemText));
			}
		}
	}

	public object SelectedItem
	{
		get => _selectedItem;
		set
		{
			if (_selectedItem != value)
			{
				_selectedItem = value;
				OnPropertyChanged();
				OnPropertyChanged(nameof(SelectedItemText));
				OnPropertyChanged(nameof(SelectedItemsCount));
			}
		}
	}

	public ObservableCollection<object> SelectedItems
	{
		get => _selectedItems;
		set
		{
			value ??= new ObservableCollection<object>();

			if (_selectedItems != value)
			{
				if (_selectedItems != null)
					_selectedItems.CollectionChanged -= OnSelectedItemsChanged;

				_selectedItems = value;
				if (_selectedItems != null)
					_selectedItems.CollectionChanged += OnSelectedItemsChanged;

				OnPropertyChanged();
				OnPropertyChanged(nameof(SelectedItemsCount));
				OnPropertyChanged(nameof(SelectedItemText));
			}
		}
	}
	public int SelectedItemsCount
	{
		get
		{
			if (SelectionMode == SelectionMode.Single)
			{
				return SelectedItem != null ? 1 : 0;
			}
			else if (SelectionMode == SelectionMode.Multiple)
			{
				return SelectedItems?.Count ?? 0;
			}
			return 0;

		}
	}
	public string SelectedItemText
	{
		get
		{
			if (SelectionMode == SelectionMode.Single)
			{
				return SelectedItem switch
				{
					CollectionViewTestItem item => item.Caption,
					CollectionViewTestModelItem modelItem => modelItem.Caption,
					_ => "No items selected"
				};
			}
			else if (SelectionMode == SelectionMode.Multiple && SelectedItems?.Count > 0)
			{
				var selectedCaptions = SelectedItems.Select(selectedItem => selectedItem switch
				{
					CollectionViewTestItem item => item.Caption,
					CollectionViewTestModelItem modelItem => modelItem.Caption,
					_ => null
				}).Where(caption => caption is not null);
				return string.Join(", ", selectedCaptions);
			}
			return "No items selected";
		}
	}

	public int SelectionChangedEventCount
	{
		get => _selectionChangedEventCount;
		set
		{
			_selectionChangedEventCount = value;
			OnPropertyChanged();
		}
	}

	public string PreviousSelectionText
	{
		get => _previousSelectionText;
		set { _previousSelectionText = value; OnPropertyChanged(); }
	}

	public string CurrentSelectionText
	{
		get => _currentSelectionText;
		set { _currentSelectionText = value; OnPropertyChanged(); }
	}

	public bool ItemsSourceStringItems
	{
		get => _itemsSourceStringItems;
		set
		{
			if (_itemsSourceStringItems != value)
			{
				_itemsSourceStringItems = value;
				OnPropertyChanged();
				SetItemTemplate();
			}
		}
	}

	public bool IsHeaderStringSelected
	{
		get => _isHeaderStringSelected;
		set
		{
			_isHeaderStringSelected = value;
			OnPropertyChanged();
		}
	}

	public bool IsFooterStringSelected
	{
		get => _isFooterStringSelected;
		set
		{
			_isFooterStringSelected = value;
			OnPropertyChanged();
		}
	}

	public bool IsHeaderGridSelected
	{
		get => _isHeaderGridSelected;
		set
		{
			_isHeaderGridSelected = value;
			OnPropertyChanged();
		}
	}

	public bool IsFooterGridSelected
	{
		get => _isFooterGridSelected;
		set
		{
			_isFooterGridSelected = value;
			OnPropertyChanged();
		}
	}

	public bool IsHeaderTemplateViewSelected
	{
		get => _isHeaderTemplateViewSelected;
		set
		{
			_isHeaderTemplateViewSelected = value;
			OnPropertyChanged();
		}
	}

	public bool IsFooterTemplateViewSelected
	{
		get => _isFooterTemplateViewSelected;
		set
		{
			_isFooterTemplateViewSelected = value;
			OnPropertyChanged();
		}
	}

	public bool IsGroupHeaderTemplateViewSelected
	{
		get => _isGroupHeaderTemplateViewSelected;
		set
		{
			_isGroupHeaderTemplateViewSelected = value;
			OnPropertyChanged();
		}
	}

	public bool IsGroupFooterTemplateViewSelected
	{
		get => _isGroupFooterTemplateViewSelected;
		set
		{
			_isGroupFooterTemplateViewSelected = value;
			OnPropertyChanged();
		}
	}

	public bool IsEmptyViewStringSelected
	{
		get => _isEmptyViewStringSelected;
		set
		{
			_isEmptyViewStringSelected = value;
			OnPropertyChanged();
		}
	}

	public bool IsEmptyViewGridSelected
	{
		get => _isEmptyViewGridSelected;
		set
		{
			_isEmptyViewGridSelected = value;
			OnPropertyChanged();
		}
	}

	public bool IsEmptyViewTemplateSelected
	{
		get => _isEmptyViewTemplateSelected;
		set
		{
			_isEmptyViewTemplateSelected = value;
			OnPropertyChanged();
		}
	}

	public bool IsItemTemplateSelected
	{
		get => _isItemTemplateSelected;
		set
		{
			_isItemTemplateSelected = value;
			OnPropertyChanged();
		}
	}

	public void ResetDynamicProperties()
	{
		ItemsSourceType = ItemsSourceType.None;
		ItemsSourceStringItems = true;
		IsGrouped = false;

		EmptyView = null;
		Header = null;
		Footer = null;
		EmptyViewTemplate = null;
		HeaderTemplate = null;
		FooterTemplate = null;
		GroupHeaderTemplate = CreateDefaultGroupHeaderTemplate();
		GroupFooterTemplate = null;
		IsHeaderStringSelected = false;
		IsFooterStringSelected = false;
		IsHeaderGridSelected = false;
		IsFooterGridSelected = false;
		IsHeaderTemplateViewSelected = false;
		IsFooterTemplateViewSelected = false;
		IsGroupHeaderTemplateViewSelected = false;
		IsGroupFooterTemplateViewSelected = false;
		IsEmptyViewStringSelected = false;
		IsEmptyViewGridSelected = false;
		IsEmptyViewTemplateSelected = false;
		IsItemTemplateSelected = false;

		ItemsSourceType = ItemsSourceType.ObservableCollection5T;
	}

	private static DataTemplate CreateDefaultGroupHeaderTemplate()
	{
		return new DataTemplate(() =>
		{
			var stackLayout = new StackLayout
			{
				BackgroundColor = Colors.LightGray
			};
			var label = new Label
			{
				FontAttributes = FontAttributes.Bold,
				FontSize = 24,
			};
			label.SetBinding(Label.TextProperty, "Key");
			label.SetBinding(Label.AutomationIdProperty, "Key");
			stackLayout.Children.Add(label);
			return stackLayout;
		});
	}

	private void LoadItems(bool isScrollingFeatureTest = false)
	{
		_observableCollection = new ObservableCollection<CollectionViewTestItem>();
		AddItems(_observableCollection, 7, "Fruits");
		AddItems(_observableCollection, 7, "Vegetables");

		_observableCollection25 = new ObservableCollection<CollectionViewTestItem>();
		AddItems(_observableCollection25, 10, "Fruits");
		AddItems(_observableCollection25, 10, "Vegetables");

		_observableCollection5 = new ObservableCollection<CollectionViewTestItem>();
		AddItems(_observableCollection5, 5, "Fruits");

		_observableCollection2 = new ObservableCollection<ItemModel>();
		AddItems(_observableCollection2, 10);

		_observableCollectionModel = new ObservableCollection<CollectionViewTestModelItem>();
		AddItems(_observableCollectionModel, 2, "Group A");
		AddItems(_observableCollectionModel, 1, "Group B");

		_observableCollectionString = new ObservableCollection<CollectionViewTestItem>();
		AddItems(_observableCollectionString, 2, "Fruits");
		AddItems(_observableCollectionString, 2, "Vegetables");

		_list = new List<CollectionViewTestItem>();
		AddItems(_list, 2, "Fruits");
		AddItems(_list, 2, "Vegetables");

		_listModel = new List<CollectionViewTestModelItem>();
		AddItems(_listModel, 2, "Group A");

		_groupedList = new List<Grouping<string, CollectionViewTestItem>>
			{
				new Grouping<string, CollectionViewTestItem>("Fruits", new List<CollectionViewTestItem>()),
				new Grouping<string, CollectionViewTestItem>("Vegetables", new List<CollectionViewTestItem>())
			};
		AddItems(_groupedList[0], isScrollingFeatureTest ? 20 : 4, "Fruits");
		AddItems(_groupedList[1], isScrollingFeatureTest ? 20 : 4, "Vegetables");

		_observableCollection3 = new ObservableCollection<CollectionViewTestItem>();
		AddItems(_observableCollection3, 15, "Fruits");
		AddItems(_observableCollection3, 15, "Vegetables");

		_groupedList3 = new List<Grouping<string, CollectionViewTestItem>>
			{
				new Grouping<string, CollectionViewTestItem>("Fruits", new List<CollectionViewTestItem>()),
				new Grouping<string, CollectionViewTestItem>("Vegetables", new List<CollectionViewTestItem>())

			};
		AddItems(_groupedList3[0], isScrollingFeatureTest ? 25 : 12, "Fruits");
		AddItems(_groupedList3[1], isScrollingFeatureTest ? 25 : 12, "Vegetables");

		_groupedList2 = new List<Grouping<string, ItemModel>>
			{
				new Grouping<string, ItemModel>("Group1", new List<ItemModel>()),
				new Grouping<string, ItemModel>("Group2", new List<ItemModel>())
			};
		AddItems(_groupedList2[0], 3);
		AddItems(_groupedList2[1], 2);

		_groupedListString = new List<Grouping<string, CollectionViewTestItem>>
		{
			new Grouping<string, CollectionViewTestItem>("Fruits", new List<CollectionViewTestItem>()),
			new Grouping<string, CollectionViewTestItem>("Vegetables", new List<CollectionViewTestItem>())
		};
		AddItems(_groupedListString[0], 3, "Fruits");
		AddItems(_groupedListString[1], 3, "Vegetables");

		_groupedListModel = new List<Grouping<string, CollectionViewTestModelItem>>
		{
			new Grouping<string, CollectionViewTestModelItem>("Group A", new List<CollectionViewTestModelItem>()),
			new Grouping<string, CollectionViewTestModelItem>("Group B", new List<CollectionViewTestModelItem>())
		};
		AddItems(_groupedListModel[0], 1, "Group A");
		AddItems(_groupedListModel[1], 1, "Group B");

		_emptyGroupedList = new List<Grouping<string, CollectionViewTestItem>>();
		_emptyGroupedListModel = new List<Grouping<string, CollectionViewTestModelItem>>();
		_emptyObservableCollection = new ObservableCollection<CollectionViewTestItem>();
		_emptyObservableCollectionModel = new ObservableCollection<CollectionViewTestModelItem>();
	}

	private void AddItems(IList<CollectionViewTestItem> list, int count, string category)
	{
		string[] fruits =
		{
			  "Apple", "Banana", "Orange", "Grapes", "Mango",
			  "Pineapple", "Strawberry", "Blueberry", "Peach", "Cherry",
			  "Watermelon", "Papaya", "Kiwi", "Pear", "Plum",
			  "Avocado", "Fig", "Guava", "Lychee", "Pomegranate",
			  "Lime", "Lemon", "Coconut", "Apricot", "Blackberry"
			};

		string[] vegetables =
		{
			   "Carrot", "Broccoli", "Spinach", "Potato", "Tomato",
			   "Cucumber", "Lettuce", "Onion", "Garlic", "Pepper",
			   "Zucchini", "Pumpkin", "Radish", "Beetroot", "Cabbage",
			   "Sweet Potato", "Turnip", "Cauliflower", "Celery", "Asparagus",
			   "Eggplant", "Chili", "Corn", "Peas", "Mushroom"
		   };

		string[] items = category == "Fruits" ? fruits : vegetables;

		for (int n = 0; n < count; n++)
		{
			list.Add(CreateTestItem(items[n % items.Length], n));
		}
	}

	private CollectionViewTestItem CreateTestItem(string caption, int index) =>
		new(caption, index, _useCaptionAsString);

	private void AddItems(IList<CollectionViewTestModelItem> list, int count, string category)
	{
		string[] groupA =
		{
				"dotnet_bot.png",
				"calculator.png",
				"blue.png",
				"bank.png",
			};
		string[] groupB =
		{
				"avatar.png",
				"coffee.png",
				"cover1.jpg",
				"menu_icon.png",
			};
		string[] imageItems = category == "Group A" ? groupA : groupB;

		for (int n = 0; n < count; n++)
		{
			list.Add(new CollectionViewTestModelItem(
				$"{imageItems[n % imageItems.Length]}", imageItems[n % imageItems.Length], n));
		}
	}

	private void AddItems(IList<ItemModel> list, int count)
	{
		string loremParagraph = "Lorem ipsum dolor sit amet, consectetur adipiscing elit. Sed do eiusmod tempor incididunt ut labore et dolore magna aliqua. Ut enim ad minim veniam, quis nostrud exercitation ullamco laboris nisi ut aliquip ex ea commodo consequat. Duis aute irure dolor in reprehenderit in voluptate velit esse cillum dolore eu fugiat nulla pariatur. Excepteur sint occaecat cupidatat non proident, sunt in culpa qui officia deserunt mollit anim id est laborum.";
		string[] sentences = loremParagraph.Split(new[] { ". " }, StringSplitOptions.RemoveEmptyEntries);

		double fixedFontSize = 16;

		for (int i = 0; i < count; i++)
		{
			int sentenceCount = (i % sentences.Length) + 1;
			string text = string.Join(". ", sentences.Take(sentenceCount)) + ".";
			list.Add(new ItemModel(text, fixedFontSize));
		}
	}

	private void AddItem()
	{
		if (_addIndex >= _addSequenceFruits.Length)
			_addIndex = 0;

		var fruitName = _addSequenceFruits[_addIndex++];
		var newItem = CreateTestItem(fruitName, _addIndex - 1);

		if (ItemsSourceType == ItemsSourceType.ObservableCollectionT3)
		{
			_observableCollection3.Insert(0, newItem);
		}
		else if (ItemsSourceType == ItemsSourceType.GroupedListT3 && _groupedList3.Count > 0)
		{
			_groupedList3[0].Insert(0, newItem);
		}

		OnPropertyChanged(nameof(ItemsSource));
		OnPropertyChanged(nameof(ItemsSourceItemCount));
		OnPropertyChanged(nameof(ItemsSourceItemOrder));
	}

	private void SetItemTemplate()
	{
		if (ItemsSourceType == ItemsSourceType.ObservableCollectionT2 || ItemsSourceType == ItemsSourceType.GroupedListT2)
		{

			ItemTemplate = new DataTemplate(() =>
			{
				var stackLayout = new StackLayout
				{
					BackgroundColor = Colors.LightBlue,
					Margin = new Thickness(1),

				};

				var label = new Label
				{
					TextColor = Colors.Black
				};

				label.SetBinding(Label.TextProperty, "Caption");
				label.SetBinding(Label.FontSizeProperty, "FontSize");

				stackLayout.Children.Add(label);

				return stackLayout;
			});
		}
		else if (ItemsSourceStringItems)
		{
			ItemTemplate = new DataTemplate(() =>
			{
				var stackLayout = new StackLayout
				{
					Padding = new Thickness(10),
					HorizontalOptions = LayoutOptions.Center,
					VerticalOptions = LayoutOptions.Center
				};

				var label = new Label
				{
					VerticalOptions = LayoutOptions.Center,
					HorizontalOptions = LayoutOptions.Center
				};
				label.SetBinding(Label.TextProperty, "Caption");
				label.SetBinding(Label.AutomationIdProperty, "Caption");
				stackLayout.Children.Add(label);
				return stackLayout;
			});
		}
		else if (!ItemsSourceStringItems)
		{
			ItemTemplate = CreatePhotoItemTemplate();
		}
		else
		{
			ItemTemplate = new DataTemplate(() =>
			{
				var stackLayout = new StackLayout
				{
					Padding = new Thickness(10),
					HorizontalOptions = LayoutOptions.Center,
					VerticalOptions = LayoutOptions.Center
				};

				var label = new Label
				{
					VerticalOptions = LayoutOptions.Center,
					HorizontalOptions = LayoutOptions.Center
				};
				label.SetBinding(Label.TextProperty, "Caption");
				label.SetBinding(Label.AutomationIdProperty, "Caption");
				stackLayout.Children.Add(label);
				return stackLayout;
			});
		}
	}

	private static DataTemplate CreatePhotoItemTemplate()
	{
		return new DataTemplate(() =>
		{
			var templateLayout = new Grid
			{
				RowDefinitions = new RowDefinitionCollection { new RowDefinition(), new RowDefinition() },
				WidthRequest = 200,
				HeightRequest = 100,
			};

			var image = new Image
			{
				WidthRequest = 100,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				Margin = new Thickness(2, 5, 2, 2),
				AutomationId = "photo"
			};

			image.SetBinding(Image.SourceProperty, new Binding("Image"));

			var caption = new Label
			{
				FontSize = 12,
				HorizontalOptions = LayoutOptions.Fill,
				HorizontalTextAlignment = TextAlignment.Center,
				Margin = new Thickness(2, 0, 2, 2),
				BackgroundColor = Colors.Blue
			};

			caption.SetBinding(Label.TextProperty, new Binding("Caption"));
			caption.SetBinding(Label.AutomationIdProperty, new Binding("Caption"));

			templateLayout.Children.Add(image);
			templateLayout.Children.Add(caption);

			Grid.SetRow(caption, 1);

			return templateLayout;
		});
	}

	public void AddSequentialItem()
	{
		string[] fruits = { "Kiwi", "Guava", "Chikoo", "Raseberry", "Papaya", "Pineapple", "Strawberry", "Blueberry", "Peach", "Cherry" };
		string[] groupA = { "green.png", "groceries.png", "oasis.jpg", "seth.png", "test.jpg", "vegetables.jpg" };
		bool changed = false;

		string nextItem = ItemsSourceType switch
		{
			ItemsSourceType.ObservableCollectionStringT or ItemsSourceType.ListT or ItemsSourceType.GroupedListStringT => fruits[fruitIndex++ % fruits.Length],
			ItemsSourceType.ObservableCollectionModelT or ItemsSourceType.ListModelT or ItemsSourceType.GroupedListModelT => groupA[groupAIndex++ % groupA.Length],
			_ => string.Empty
		};

		switch (ItemsSourceType)
		{
			case ItemsSourceType.ObservableCollectionStringT:
				_observableCollectionString.Add(CreateTestItem(nextItem, _observableCollectionString.Count));
				changed = true;
				break;

			case ItemsSourceType.ObservableCollectionModelT:
				_observableCollectionModel.Add(new CollectionViewTestModelItem(nextItem, nextItem, _observableCollectionModel.Count));
				changed = true;
				break;

			case ItemsSourceType.ListT:
				_list.Add(CreateTestItem(nextItem, _list.Count));
				changed = true;
				break;

			case ItemsSourceType.ListModelT:
				_listModel.Add(new CollectionViewTestModelItem(nextItem, nextItem, _listModel.Count));
				changed = true;
				break;

			case ItemsSourceType.GroupedListStringT:
				if (_groupedListString.Count > 1)
				{
					int targetGroupIndex = _groupedListString[0].Count <= _groupedListString[1].Count ? 0 : 1;
					_groupedListString[targetGroupIndex].Add(CreateTestItem(nextItem, _groupedListString[targetGroupIndex].Count));
					changed = true;
				}
				else if (_groupedListString.Count > 0)
				{
					_groupedListString[0].Add(CreateTestItem(nextItem, _groupedListString[0].Count));
					changed = true;
				}
				break;

			case ItemsSourceType.GroupedListModelT:
				if (_groupedListModel.Count > 1)
				{
					int targetGroupIndex = _groupedListModel[0].Count <= _groupedListModel[1].Count ? 0 : 1;
					_groupedListModel[targetGroupIndex].Add(new CollectionViewTestModelItem(nextItem, nextItem, _groupedListModel[targetGroupIndex].Count));
					changed = true;
				}
				else if (_groupedListModel.Count > 0)
				{
					_groupedListModel[0].Add(new CollectionViewTestModelItem(nextItem, nextItem, _groupedListModel[0].Count));
					changed = true;
				}
				break;
		}

		if (changed)
			NotifyAfterItemsSourceMutation();
	}

	public void RemoveLastItem()
	{
		object deletedItem = null;
		switch (ItemsSourceType)
		{
			case ItemsSourceType.ObservableCollectionStringT:
				if (_observableCollectionString.Count > 0)
				{
					deletedItem = _observableCollectionString[^1];
					_observableCollectionString.RemoveAt(_observableCollectionString.Count - 1);
				}
				break;

			case ItemsSourceType.ObservableCollectionModelT:
				if (_observableCollectionModel.Count > 0)
				{
					deletedItem = _observableCollectionModel[^1];
					_observableCollectionModel.RemoveAt(_observableCollectionModel.Count - 1);
				}
				break;

			case ItemsSourceType.ListT:
				if (_list.Count > 0)
				{
					deletedItem = _list[^1];
					_list.RemoveAt(_list.Count - 1);
				}
				break;

			case ItemsSourceType.ListModelT:
				if (_listModel.Count > 0)
				{
					deletedItem = _listModel[^1];
					_listModel.RemoveAt(_listModel.Count - 1);
				}
				break;

			case ItemsSourceType.GroupedListStringT:
				for (int groupIndex = _groupedListString.Count - 1; groupIndex >= 0; groupIndex--)
				{
					if (_groupedListString[groupIndex].Count > 0)
					{
						deletedItem = _groupedListString[groupIndex][^1];
						_groupedListString[groupIndex].RemoveAt(_groupedListString[groupIndex].Count - 1);
						break;
					}
				}
				break;

			case ItemsSourceType.GroupedListModelT:
				for (int groupIndex = _groupedListModel.Count - 1; groupIndex >= 0; groupIndex--)
				{
					if (_groupedListModel[groupIndex].Count > 0)
					{
						deletedItem = _groupedListModel[groupIndex][^1];
						_groupedListModel[groupIndex].RemoveAt(_groupedListModel[groupIndex].Count - 1);
						break;
					}
				}
				break;
		}

		if (deletedItem != null)
		{
			if (SelectedItems.Contains(deletedItem))
			{
				SelectedItems.Remove(deletedItem);
			}

			if (SelectedItem == deletedItem)
			{
				SelectedItem = null;
			}
		}

		if (deletedItem != null)
			NotifyAfterItemsSourceMutation();
	}

	public void AddItemAtIndex(int index)
	{
		if (index < 0)
			return;

		string[] fruits = { "Kiwi", "Guava", "Chikoo", "Raseberry", "Papaya", "Pineapple", "Strawberry", "Blueberry", "Peach", "Cherry" };
		string[] groupA = { "green.png", "groceries.png", "oasis.jpg", "seth.png", "test.jpg", "vegetables.jpg" };
		bool changed = false;

		string sequentialItem = fruits[index % fruits.Length];
		string sequentialImageItem = groupA[index % groupA.Length];

		switch (ItemsSourceType)
		{
			case ItemsSourceType.ObservableCollectionStringT:
				if (index >= 0 && index <= _observableCollectionString.Count)
				{
					_observableCollectionString.Insert(index, CreateTestItem(sequentialItem, index));
					changed = true;
				}
				break;

			case ItemsSourceType.ObservableCollectionModelT:
				if (index >= 0 && index <= _observableCollectionModel.Count)
				{
					_observableCollectionModel.Insert(index, new CollectionViewTestModelItem(sequentialImageItem, sequentialImageItem, index));
					changed = true;
				}
				break;

			case ItemsSourceType.ListT:
				if (index >= 0 && index <= _list.Count)
				{
					_list.Insert(index, CreateTestItem(sequentialItem, index));
					changed = true;
				}
				break;

			case ItemsSourceType.ListModelT:
				if (index >= 0 && index <= _listModel.Count)
				{
					_listModel.Insert(index, new CollectionViewTestModelItem(sequentialImageItem, sequentialImageItem, index));
					changed = true;
				}
				break;

			case ItemsSourceType.GroupedListStringT:
				if (TryGetGroupedItemLocation(_groupedListString, index, allowEnd: true, out int stringGroupIndex, out int stringItemIndex))
				{
					_groupedListString[stringGroupIndex].Insert(stringItemIndex, CreateTestItem(sequentialItem, index));
					changed = true;
				}
				break;

			case ItemsSourceType.GroupedListModelT:
				if (TryGetGroupedItemLocation(_groupedListModel, index, allowEnd: true, out int modelGroupIndex, out int modelItemIndex))
				{
					_groupedListModel[modelGroupIndex].Insert(modelItemIndex, new CollectionViewTestModelItem(sequentialImageItem, sequentialImageItem, index));
					changed = true;
				}
				break;
		}

		if (changed)
			NotifyAfterItemsSourceMutation();
	}
	public void RemoveItemAtIndex(int index)
	{
		object deletedItem = null;

		switch (ItemsSourceType)
		{
			case ItemsSourceType.ObservableCollectionStringT:
				if (index >= 0 && index < _observableCollectionString.Count)
				{
					deletedItem = _observableCollectionString[index];
					_observableCollectionString.RemoveAt(index);
				}
				break;

			case ItemsSourceType.ObservableCollectionModelT:
				if (index >= 0 && index < _observableCollectionModel.Count)
				{
					deletedItem = _observableCollectionModel[index];
					_observableCollectionModel.RemoveAt(index);
				}
				break;

			case ItemsSourceType.ListT:
				if (index >= 0 && index < _list.Count)
				{
					deletedItem = _list[index];
					_list.RemoveAt(index);
				}
				break;

			case ItemsSourceType.ListModelT:
				if (index >= 0 && index < _listModel.Count)
				{
					deletedItem = _listModel[index];
					_listModel.RemoveAt(index);
				}
				break;

			case ItemsSourceType.GroupedListStringT:
				if (TryGetGroupedItemLocation(_groupedListString, index, allowEnd: false, out int stringGroupIndex, out int stringItemIndex))
				{
					deletedItem = _groupedListString[stringGroupIndex][stringItemIndex];
					_groupedListString[stringGroupIndex].RemoveAt(stringItemIndex);
				}
				break;

			case ItemsSourceType.GroupedListModelT:
				if (TryGetGroupedItemLocation(_groupedListModel, index, allowEnd: false, out int modelGroupIndex, out int modelItemIndex))
				{
					deletedItem = _groupedListModel[modelGroupIndex][modelItemIndex];
					_groupedListModel[modelGroupIndex].RemoveAt(modelItemIndex);
				}
				break;
		}

		if (deletedItem != null)
		{
			if (SelectedItems.Contains(deletedItem))
			{
				SelectedItems.Remove(deletedItem);
			}

			if (SelectedItem == deletedItem)
			{
				SelectedItem = null;
			}
			NotifyAfterItemsSourceMutation();
		}
	}

	private static bool TryGetGroupedItemLocation<TItem>(
		IList<Grouping<string, TItem>> groups,
		int index,
		bool allowEnd,
		out int groupIndex,
		out int itemIndex)
	{
		// Indices are flattened across item collections. Group headers do not consume an index.
		groupIndex = -1;
		itemIndex = -1;

		if (index < 0)
			return false;

		for (int i = 0; i < groups.Count; i++)
		{
			if (index < groups[i].Count || (allowEnd && index == groups[i].Count && i == groups.Count - 1))
			{
				groupIndex = i;
				itemIndex = index;
				return true;
			}

			index -= groups[i].Count;
		}

		return false;
	}

	private void RefreshListItemsSource()
	{
		// List<T> does not raise collection notifications. Replace the list so the
		// ItemsSource binding receives a new value after a mutation.
		switch (ItemsSourceType)
		{
			case ItemsSourceType.ListT:
				_list = new List<CollectionViewTestItem>(_list);
				break;

			case ItemsSourceType.ListModelT:
				_listModel = new List<CollectionViewTestModelItem>(_listModel);
				break;
		}
	}

	private void NotifyItemsSourceChanged()
	{
		if (!IsObservableItemsSource)
			OnPropertyChanged(nameof(ItemsSource));
	}

	private bool IsObservableItemsSource =>
		ItemsSourceType is ItemsSourceType.ObservableCollectionStringT
			or ItemsSourceType.ObservableCollectionModelT
			or ItemsSourceType.GroupedListStringT
			or ItemsSourceType.GroupedListModelT;

	private void NotifyAfterItemsSourceMutation()
	{
		RefreshListItemsSource();
		NotifyItemsSourceChanged();
		OnPropertyChanged(nameof(ItemsSourceItemCount));
		OnPropertyChanged(nameof(ItemsSourceItemOrder));
	}

	public void ReplaceItemsSource()
	{
		ClearSelection();

		switch (ItemsSourceType)
		{
			case ItemsSourceType.ObservableCollectionStringT:
				_observableCollectionString = new ObservableCollection<CollectionViewTestItem>
				{
					CreateTestItem("Updated Item 1", 0),
					CreateTestItem("Updated Item 2", 1),
					CreateTestItem("Updated Item 3", 2),
					CreateTestItem("Updated Item 4", 3)
				};
				break;

			case ItemsSourceType.ObservableCollectionModelT:
				_observableCollectionModel = new ObservableCollection<CollectionViewTestModelItem>
				{
					new CollectionViewTestModelItem("Updated calculator.png", "calculator.png", 0),
					new CollectionViewTestModelItem("Updated avatar.png", "coffee.png", 1),
					new CollectionViewTestModelItem("Updated blue.png", "blue.png", 2),
					new CollectionViewTestModelItem("Updated bank.png", "bank.png", 3)
				};
				break;

			case ItemsSourceType.ListT:
				_list = new List<CollectionViewTestItem>
				{
					CreateTestItem("Updated Item 1", 0),
					CreateTestItem("Updated Item 2", 1),
					CreateTestItem("Updated Item 3", 2),
					CreateTestItem("Updated Item 4", 3)
				};
				break;

			case ItemsSourceType.ListModelT:
				_listModel = new List<CollectionViewTestModelItem>
				{
					new CollectionViewTestModelItem("Updated calculator.png", "calculator.png", 0),
					new CollectionViewTestModelItem("Updated avatar.png", "coffee.png", 1),
					new CollectionViewTestModelItem("Updated blue.png", "blue.png", 2),
					new CollectionViewTestModelItem("Updated bank.png", "bank.png", 3)
				};
				break;

			case ItemsSourceType.GroupedListStringT:
				_groupedListString = new List<Grouping<string, CollectionViewTestItem>>
				{
					new Grouping<string, CollectionViewTestItem>("Updated Fruits", new[]
					{
						CreateTestItem("Updated Item 1", 0),
						CreateTestItem("Updated Item 2", 1)
					}),
					new Grouping<string, CollectionViewTestItem>("Updated Vegetables", new[]
					{
						CreateTestItem("Updated Item 3", 2),
						CreateTestItem("Updated Item 4", 3)
					})
				};
				break;

			case ItemsSourceType.GroupedListModelT:
				_groupedListModel = new List<Grouping<string, CollectionViewTestModelItem>>
				{
					new Grouping<string, CollectionViewTestModelItem>("Updated Group A", new[]
					{
						new CollectionViewTestModelItem("Updated calculator.png", "calculator.png", 0),
						new CollectionViewTestModelItem("Updated avatar.png", "coffee.png", 1)
					}),
					new Grouping<string, CollectionViewTestModelItem>("Updated Group B", new[]
					{
						new CollectionViewTestModelItem("Updated blue.png", "blue.png", 2),
						new CollectionViewTestModelItem("Updated bank.png", "bank.png", 3)
					})
				};
				break;
		}

		OnPropertyChanged(nameof(ItemsSource));
		OnPropertyChanged(nameof(ItemsSourceItemCount));
		OnPropertyChanged(nameof(ItemsSourceItemOrder));
	}

	public void ReplaceSelectedItemsForTest()
	{
		_previousSelectedItems = SelectedItems;
		var replacement = SelectedItems?.Take(1).ToList() ?? new List<object>();
		SelectedItems = new ObservableCollection<object>(replacement);
	}

	public int ClearPreviousSelectedItemsForTest()
	{
		if (_previousSelectedItems is null)
			return 0;

		_staleSelectedItemsChangedCount = 0;
		_previousSelectedItems.Clear();
		return _staleSelectedItemsChangedCount;
	}

	public void MutateCurrentSelectedItemsForTest()
	{
		var item = GetSelectableItems().FirstOrDefault(candidate => !SelectedItems.Contains(candidate));
		if (item is not null)
			SelectedItems.Add(item);
	}

	private IEnumerable<object> GetSelectableItems()
	{
		return ItemsSource switch
		{
			IEnumerable<CollectionViewTestItem> items => items.Cast<object>(),
			IEnumerable<CollectionViewTestModelItem> items => items.Cast<object>(),
			IEnumerable<Grouping<string, CollectionViewTestItem>> groups => groups.SelectMany(group => group).Cast<object>(),
			IEnumerable<Grouping<string, CollectionViewTestModelItem>> groups => groups.SelectMany(group => group).Cast<object>(),
			_ => Enumerable.Empty<object>()
		};
	}

	private void ClearSelection()
	{
		SelectedItem = null;
		SelectedItems?.Clear();
		CurrentSelectionText = "No current items";
		PreviousSelectionText = "No previous items";
	}

	private void OnSelectedItemsChanged(object sender, NotifyCollectionChangedEventArgs e)
	{
		if (!ReferenceEquals(sender, _selectedItems))
			_staleSelectedItemsChangedCount++;

		OnPropertyChanged(nameof(SelectedItemsCount));
		OnPropertyChanged(nameof(SelectedItemText));
	}

	protected void OnPropertyChanged([CallerMemberName] string propertyName = null)
	{
		if (propertyName == nameof(IsGrouped))
		{
			OnPropertyChanged(nameof(ItemsSource));
		}

		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
	}

	public class CustomDataTemplateSelector : DataTemplateSelector
	{
		public DataTemplate Template1 { get; set; }
		public DataTemplate Template2 { get; set; }

		protected override DataTemplate OnSelectTemplate(object item, BindableObject container)
		{
			if (item is CollectionViewTestItem testItem)
			{
				return testItem.Index % 2 == 0 ? Template1 : Template2;
			}

			return Template1;
		}
	}

	public class CollectionViewTestItem
	{
		public string Caption { get; set; }
		public int Index { get; set; }

		public CollectionViewTestItem(string caption, int index, bool useCaptionAsString = true)
		{
			Caption = caption;
			Index = index;
			UseCaptionAsString = useCaptionAsString;
		}

		public bool UseCaptionAsString { get; }

		public override string ToString() => UseCaptionAsString ? Caption : base.ToString();
	}

	public class CollectionViewTestModelItem
	{
		public string Caption { get; set; }
		public string Image { get; set; }
		public int Index { get; set; }

		public CollectionViewTestModelItem(string caption, string image, int index)
		{
			Caption = caption;
			Image = image;
			Index = index;
		}
	}

	public class ItemModel
	{
		public string Caption { get; set; }
		public double FontSize { get; set; }

		public ItemModel(string caption, double fontSize)
		{
			Caption = caption;
			FontSize = fontSize;
		}
	}
}