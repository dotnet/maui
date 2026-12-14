#nullable enable
using System;
using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Microsoft.Maui.Controls.Handlers.Items;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests;

public class ItemsSourceHelperTests
{
	[Theory]
	[InlineData(0, -1, 0)]
	[InlineData(1, 0, 1)]
	[InlineData(10000, 9999, 10000)]
	[InlineData(10000, -1, 10000)]
	public void NonListLookupEnumeratesOnce(int count, int target, int visits)
	{
		var items = new CountingSource();
		for (int i = 0; i < count; i++)
			items.Items.Add(i);

		Assert.Equal(target, ItemsSourceHelper.IndexOf(items, target, count));
		Assert.Equal(count > 0 ? 1 : 0, items.Enumerations);
		Assert.Equal(visits, items.Visits);
		Assert.Equal(count > 0 ? 1 : 0, items.Disposals);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void LookupPreservesEqualityAndFirstMatch(bool useList)
	{
		var items = new CountingSource();
		items.Items.Add(null);
		items.Items.Add(new EqualItem(1));
		items.Items.Add(new EqualItem(1));
		IEnumerable source = useList ? items.Items : items;

		Assert.Equal(0, ItemsSourceHelper.IndexOf(source, null, 3));
		Assert.Equal(1, ItemsSourceHelper.IndexOf(source, new EqualItem(1), 3));
		Assert.Equal(-1, ItemsSourceHelper.IndexOf(source, new EqualItem(2), 3));
	}

	[Fact]
	public void LookupUsesCurrentContentsAfterNotifications()
	{
		var source = new CountingSource();
		source.Items.Add("a");
		source.Items.Add("b");
		Assert.Equal(1, ItemsSourceHelper.IndexOf(source, "b", source.Items.Count));
		source.Items.Insert(0, "c");
		Assert.Equal(2, ItemsSourceHelper.IndexOf(source, "b", source.Items.Count));
		source.Items.Move(2, 0);
		Assert.Equal(0, ItemsSourceHelper.IndexOf(source, "b", source.Items.Count));
		source.Items[0] = "d";
		Assert.Equal(-1, ItemsSourceHelper.IndexOf(source, "b", source.Items.Count));
		Assert.Equal(0, ItemsSourceHelper.IndexOf(source, "d", source.Items.Count));
		source.Items.RemoveAt(0);
		Assert.Equal(0, ItemsSourceHelper.IndexOf(source, "c", source.Items.Count));
		source.Items.Clear();
		Assert.Equal(-1, ItemsSourceHelper.IndexOf(source, null, source.Items.Count));
	}

	[Fact]
	public void ListLookupRetainsIndexedEqualityInsteadOfCustomIndexOf()
	{
		var source = new CustomIndexOfList { null, new EqualItem(1), new EqualItem(1) };
		Assert.Equal(0, ItemsSourceHelper.IndexOf(source, null, 3));
		Assert.Equal(1, ItemsSourceHelper.IndexOf(source, new EqualItem(1), 3));
		Assert.Equal(-1, ItemsSourceHelper.IndexOf(source, new EqualItem(2), 3));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void LookupRespectsStoredCountWhenSourceChanges(bool useList)
	{
		var items = new CountingSource();
		items.Items.Add("a");
		items.Items.Add("b");
		IEnumerable source = useList ? items.Items : items;

		Assert.Equal(-1, ItemsSourceHelper.IndexOf(source, "b", 1));
		Assert.Equal(-1, ItemsSourceHelper.IndexOf(source, null, 0));
		items.Items.RemoveAt(1);
		Assert.Equal(1, ItemsSourceHelper.IndexOf(source, null, 2));
		Assert.Equal(-1, ItemsSourceHelper.IndexOf(source, "b", 2));
	}

	sealed record EqualItem(int Value);

	sealed class CustomIndexOfList : ArrayList
	{
		public override int IndexOf(object? value) => throw new InvalidOperationException();
	}

	sealed class CountingSource : IEnumerable, INotifyCollectionChanged
	{
		public ObservableCollection<object?> Items { get; } = new();
		public int Enumerations { get; private set; }
		public int Visits { get; private set; }
		public int Disposals { get; private set; }

		public event NotifyCollectionChangedEventHandler? CollectionChanged
		{
			add => Items.CollectionChanged += value;
			remove => Items.CollectionChanged -= value;
		}

		public IEnumerator GetEnumerator()
		{
			Enumerations++;
			return Enumerate();
		}

		IEnumerator Enumerate()
		{
			try
			{
				foreach (var item in Items)
				{
					Visits++;
					yield return item;
				}
			}
			finally
			{
				Disposals++;
			}
		}
	}
}
