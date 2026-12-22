#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	[ElementHandler(typeof(MenuBarItemHandler))]
	public partial class MenuBarItem : BaseMenuItem, IMenuBarItem
	{
		/// <summary>Bindable property for <see cref="Text"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty TextProperty =
			BindableProperty<string>.CreateCompatible(nameof(Text), typeof(MenuBarItem), null,
				propertyChanged: (bindable, oldValue, newValue) => MenuBar.UpdateWindowMenuBar((Element)bindable));

		/// <summary>Bindable property for <see cref="IsEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsEnabledProperty = BindableProperty<bool>.CreateCompatible(nameof(IsEnabled), typeof(MenuBarItem), true);

		[BindableProperty<int>]
		static readonly BindableProperty PriorityProperty = BindableProperty<int>.CreateCompatible(nameof(Priority), typeof(ToolbarItem), 0);
		public MenuBarItem()
		{
			MenuBarTracker.ItemsCollector ??= static tracker => tracker.CollectMenuBarItems();
			LogicalChildrenInternalBackingStore = new CastingList<Element, IMenuElement>(_menus);
		}

		public int Priority
		{
			get { return GetValue((BindableProperty<int>)PriorityProperty); }
			set { SetValue((BindableProperty<int>)PriorityProperty, value); }
		}

		public bool IsEnabled
		{
			get { return GetValue((BindableProperty<bool>)IsEnabledProperty); }
			set { SetValue((BindableProperty<bool>)IsEnabledProperty, value); }
		}

		public string Text
		{
			get => GetValue((BindableProperty<string>)TextProperty);
			set => SetValue((BindableProperty<string>)TextProperty, value);
		}

		readonly List<IMenuElement> _menus = new List<IMenuElement>();

		private protected override IList<Element> LogicalChildrenInternalBackingStore { get; }

		public IMenuElement this[int index]
		{
			get { return _menus[index]; }
			set
			{
				RemoveAt(index);
				Insert(index, value);
			}
		}

		public int Count => _menus.Count;

		public bool IsReadOnly => false;

		public void Add(IMenuElement item)
		{
			var index = _menus.Count;
			AddLogicalChild((Element)item);
			NotifyHandler(nameof(IMenuBarItemHandler.Add), index, item);
		}

		public void Clear()
		{
			for (int i = _menus.Count - 1; i >= 0; i--)
				RemoveAt(i);
		}

		public bool Contains(IMenuElement item)
		{
			return _menus.Contains(item);
		}

		public void CopyTo(IMenuElement[] array, int arrayIndex)
		{
			_menus.CopyTo(array, arrayIndex);
		}

		public IEnumerator<IMenuElement> GetEnumerator()
		{
			return _menus.GetEnumerator();
		}

		public int IndexOf(IMenuElement item)
		{
			return _menus.IndexOf(item);
		}

		public void Insert(int index, IMenuElement item)
		{
			InsertLogicalChild(index, (Element)item);
			NotifyHandler(nameof(IMenuBarItemHandler.Insert), index, item);
		}

		public bool Remove(IMenuElement item)
		{
			var index = _menus.IndexOf(item);
			var result = RemoveLogicalChild((Element)item, index);
			NotifyHandler(nameof(IMenuFlyoutHandler.Remove), index, item);

			return result;
		}

		public void RemoveAt(int index)
		{
			var item = _menus[index];
			RemoveLogicalChild((Element)item, index);
			NotifyHandler(nameof(IMenuFlyoutHandler.Remove), index, item);
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return _menus.GetEnumerator();
		}

		void NotifyHandler(string action, int index, IMenuElement view)
		{
			Handler?.Invoke(action, new Maui.Handlers.MenuBarItemHandlerUpdate(index, view));
		}
	}
}