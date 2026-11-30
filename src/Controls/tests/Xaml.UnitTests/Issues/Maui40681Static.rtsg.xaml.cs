using System.Collections;
using System.Collections.Generic;
using Microsoft.Maui.Controls.Core.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public class Maui40681BaseItems : IEnumerable
{
	public virtual IEnumerator GetEnumerator() => System.Linq.Enumerable.Empty<object>().GetEnumerator();
}

public class Maui40681ListItems : Maui40681BaseItems, IList
{
	readonly List<object> _items = new() { "one", "two" };

	public object this[int index] { get => _items[index]; set => _items[index] = value; }
	public bool IsFixedSize => false;
	public bool IsReadOnly => false;
	public int Count => _items.Count;
	public bool IsSynchronized => false;
	public object SyncRoot => this;
	public int Add(object value) { _items.Add(value); return _items.Count - 1; }
	public void Clear() => _items.Clear();
	public bool Contains(object value) => _items.Contains(value);
	public void CopyTo(System.Array array, int index) => ((ICollection)_items).CopyTo(array, index);
	public override IEnumerator GetEnumerator() => _items.GetEnumerator();
	public int IndexOf(object value) => _items.IndexOf(value);
	public void Insert(int index, object value) => _items.Insert(index, value);
	public void Remove(object value) => _items.Remove(value);
	public void RemoveAt(int index) => _items.RemoveAt(index);
}

public static class Maui40681Values
{
	public static Maui40681BaseItems Items { get; } = new Maui40681ListItems();
}

public partial class Maui40681Static : ContentPage
{
	public Maui40681Static() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : BaseTestFixture
	{
		[Theory]
		[InlineData(XamlInflator.Runtime)]
		[InlineData(XamlInflator.SourceGen)]
		internal void CollectionValueFromMarkupIsStillAssigned(XamlInflator inflator)
		{
			var page = new Maui40681Static(inflator);

			Assert.Same(Maui40681Values.Items, page.staticItemsPicker.ItemsSource);
		}
	}
}
