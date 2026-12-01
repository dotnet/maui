#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;

namespace Microsoft.Maui.Controls
{
	internal class ToolbarTracker : MenuItemTracker<ToolbarItem>
	{
		ToolBarItemComparer _toolBarItemComparer;

		// Installed by the ToolbarItem constructor: a page cannot have toolbar items before one exists.
		internal static Func<ToolbarTracker, IList<ToolbarItem>> ItemsCollector { get; set; }

		public override IList<ToolbarItem> ToolbarItems =>
			ItemsCollector is { } collector ? collector(this) : Array.Empty<ToolbarItem>();

		internal IList<ToolbarItem> CollectToolbarItems() => base.ToolbarItems;

		protected override IList<ToolbarItem> GetMenuItems(Page page) =>
			page.ToolbarItems;

		protected override IComparer<ToolbarItem> CreateComparer() =>
			_toolBarItemComparer ??= new ToolBarItemComparer();

		class ToolBarItemComparer : IComparer<ToolbarItem>
		{
			public int Compare(ToolbarItem x, ToolbarItem y) => x.Priority.CompareTo(y.Priority);
		}
	}
}