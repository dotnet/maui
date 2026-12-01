using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Controls.Handlers.Items2;

internal sealed partial class DefaultItemFactory(ItemsView owner) : IElementFactory
{
	// WinUI can retain the factory after the owner dies. Keep the recycle pool dependent on the owner.
	readonly WeakReference<ItemsView> _owner = new(owner);
	readonly ConditionalWeakTable<ItemsView, Stack<TextItemContainer>> _recyclePools = new();

	public UIElement GetElement(ElementFactoryGetArgs args)
	{
		if (args.Data is UIElement element)
		{
			return element;
		}

		return _owner.TryGetTarget(out var owner) &&
			_recyclePools.TryGetValue(owner, out var pool) && pool.Count > 0
			? pool.Pop()
			: new TextItemContainer();
	}

	public void RecycleElement(ElementFactoryRecycleArgs args)
	{
		if (args.Element is TextItemContainer textContainer && _owner.TryGetTarget(out var owner))
		{
			_recyclePools.GetOrCreateValue(owner).Push(textContainer);
		}
	}

	sealed partial class TextItemContainer : ItemContainer
	{
		public TextItemContainer()
		{
			var text = new TextBlock();
			text.SetBinding(TextBlock.TextProperty, new Microsoft.UI.Xaml.Data.Binding());
			Child = text;
		}
	}
}
