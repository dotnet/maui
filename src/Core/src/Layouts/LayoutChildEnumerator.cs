#nullable enable
using System.Collections.Generic;

namespace Microsoft.Maui.Layouts
{
	internal interface ILayoutChildList
	{
		// Subclasses may reimplement enumeration and must then use the interface fallback.
		List<IView>? ChildList { get; }
	}

	internal ref struct LayoutChildEnumerator
	{
		List<IView>.Enumerator _listEnumerator;
		readonly IEnumerator<IView>? _fallback;

		public LayoutChildEnumerator(ILayout layout)
		{
			if (layout is ILayoutChildList { ChildList: { } children })
			{
				_listEnumerator = children.GetEnumerator();
			}
			else
			{
				_fallback = layout.GetEnumerator();
			}
		}

		public readonly LayoutChildEnumerator GetEnumerator() => this;

		public IView Current => _fallback is null ? _listEnumerator.Current : _fallback.Current;

		public bool MoveNext() => _fallback is null ? _listEnumerator.MoveNext() : _fallback.MoveNext();

		public readonly void Dispose() => _fallback?.Dispose();
	}
}
