#nullable enable
using System;
using System.Collections.Generic;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Tracks the ancestor chain of a RelativeSource AncestorType binding target, so the binding is re-applied when the
	/// ancestry changes. Shared by <see cref="BindingExpression"/> and <see cref="Internals.TypedBindingBase"/>.
	/// </summary>
	/// <remarks>
	/// XAML and DataTemplates build trees bottom-up: an ancestor binding is first applied to a parentless element, and
	/// then its chain grows one level at a time. While the new ancestors can't be the source, the chain is extended
	/// without re-walking or re-subscribing to its existing elements. The binding still reapplies the unresolved
	/// value on attachment. The weak references are reused across re-applications.
	/// </remarks>
	internal sealed class RelativeSourceAncestryChain
	{
		readonly EventHandler _onParentSet;
		readonly EventHandler _onBindingContextChanged;
		readonly List<WeakReference<Element>> _elements = new();
		int _count;
		bool _includeBindingContext;
		bool _rootIsSource;

		public RelativeSourceAncestryChain(EventHandler onParentSet, EventHandler onBindingContextChanged)
		{
			_onParentSet = onParentSet;
			_onBindingContextChanged = onBindingContextChanged;
		}

		public int Count => _count;

		public void Subscribe(List<Element> chain, bool includeBindingContext, bool rootIsSource)
		{
			Clear();
			_includeBindingContext = includeBindingContext;
			_rootIsSource = rootIsSource;
			for (int i = 0; i < chain.Count; i++)
			{
				// Don't care about a successfully resolved source's parents.
				Add(chain[i], subscribeToParentSet: i != chain.Count - 1 || !rootIsSource);
			}
		}

		public void Clear(int beginningWith = 0)
		{
			for (int i = _count - 1; i >= beginningWith; i--)
			{
				var weakElement = _elements[i];
				if (weakElement.TryGetTarget(out var element))
				{
					element.ParentSet -= _onParentSet;
					if (_includeBindingContext)
						element.BindingContextChanged -= _onBindingContextChanged;
				}
				weakElement.SetTarget(null!);
			}

			if (beginningWith < _count)
			{
				_count = beginningWith;
				// The top element lost its parent: the chain no longer ends at the resolved source.
				_rootIsSource = false;
			}
		}

		// Returns -1 if the element is not in the chain or the chain is no longer valid.
		public int IndexOf(Element element)
		{
			for (int i = 0; i < _count; i++)
			{
				if (!_elements[i].TryGetTarget(out var chainMember))
					return -1;
				if (ReferenceEquals(element, chainMember))
					return i;
			}
			return -1;
		}

		/// <summary>
		/// Called when the top element of an unresolved chain gets a parent. Extends the chain with the new ancestors
		/// if none of them can be the binding source. The caller still applies the binding with a null source.
		/// Returns false when the caller must resolve the source and rebuild the chain.
		/// </summary>
		public bool TryExtend(Element element, RelativeBindingSource relativeSource)
		{
			if (_rootIsSource || _count == 0 || !_elements[_count - 1].TryGetTarget(out var top) || !ReferenceEquals(top, element))
				return false;

			var start = _count;
			for (var parent = element.RealParent; parent is not null and not Application; parent = parent.RealParent)
			{
				if (relativeSource.CouldBeAncestorSource(parent))
				{
					Clear(start);
					return false;
				}
				Add(parent, subscribeToParentSet: true);
			}
			return true;
		}

		void Add(Element element, bool subscribeToParentSet)
		{
			if (subscribeToParentSet)
				element.ParentSet += _onParentSet;
			if (_includeBindingContext)
				element.BindingContextChanged += _onBindingContextChanged;

			if (_count < _elements.Count)
				_elements[_count].SetTarget(element);
			else
				_elements.Add(new WeakReference<Element>(element));
			_count++;
		}
	}
}
