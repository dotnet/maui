#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	[ElementHandler(typeof(MenuBarHandler))]
	public partial class MenuBar : Element, IMenuBar
	{
		/// <summary>Bindable property for <see cref="IsEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsEnabledProperty = BindableProperty<bool>.CreateCompatible(nameof(IsEnabled), typeof(MenuBar), true);

		public bool IsEnabled
		{
			get { return GetValue((BindableProperty<bool>)IsEnabledProperty); }
			set { SetValue((BindableProperty<bool>)IsEnabledProperty, value); }
		}

		readonly ObservableCollection<IMenuBarItem> _menus = new ObservableCollection<IMenuBarItem>();

		public IMenuBarItem this[int index]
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

		public void Add(IMenuBarItem item)
		{
			var index = _menus.Count;
			_menus.Add(item);
			NotifyHandler(nameof(IMenuBarHandler.Add), index, item);
		}

		internal void SyncMenuBarItemsFromPages(IList<MenuBarItem> menuBarItems)
		{
			for (int i = 0; i < menuBarItems.Count; i++)
			{
				var menuBarItem = menuBarItems[i];
				if (this.Count > i && this[i] == menuBarItem)
					continue;

				if (this.Contains(menuBarItem))
					Remove(menuBarItem);

				Insert(i, menuBarItem);
			}

			while (this.Count > menuBarItems.Count)
				RemoveAt(this.Count - 1);
		}

		public void Clear()
		{
			for (int i = _menus.Count - 1; i >= 0; i--)
				RemoveAt(i);
		}

		public bool Contains(IMenuBarItem item)
		{
			return _menus.Contains(item);
		}

		public void CopyTo(IMenuBarItem[] array, int arrayIndex)
		{
			_menus.CopyTo(array, arrayIndex);
		}

		public IEnumerator<IMenuBarItem> GetEnumerator()
		{
			return _menus.GetEnumerator();
		}

		public int IndexOf(IMenuBarItem item)
		{
			return _menus.IndexOf(item);
		}

		public void Insert(int index, IMenuBarItem item)
		{
			_menus.Insert(index, item);
			NotifyHandler(nameof(IMenuBarHandler.Insert), index, item);
		}

		public bool Remove(IMenuBarItem item)
		{
			var index = _menus.IndexOf(item);
			var result = _menus.Remove(item);
			NotifyHandler(nameof(IMenuBarHandler.Remove), index, item);

			if (item is Element e)
				e.Parent = null;

			return result;
		}

		public void RemoveAt(int index)
		{
			var item = _menus[index];

			if (index < 0)
				return;

			_menus.RemoveAt(index);
			NotifyHandler(nameof(IMenuBarHandler.Remove), index, item);

			if (item is Element e && e.Parent == this)
				e.Parent = null;
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return _menus.GetEnumerator();
		}

		void NotifyHandler(string action, int index, IMenuBarItem view)
		{
			Handler?.Invoke(action, new Maui.Handlers.MenuBarHandlerUpdate(index, view));
		}

		// iOS and Mac Catalyst build the platform menu bar once from the current values,
		// so changing the title of an item in it has to rebuild it.
		internal static void UpdateWindowMenuBar(Element element)
		{
			if (element.FindParentOfType<MenuBarItem>(includeThis: true) is not null)
				element.FindParentOfType<Window>()?.Handler?.UpdateValue(nameof(IMenuBarElement.MenuBar));
		}
	}
}