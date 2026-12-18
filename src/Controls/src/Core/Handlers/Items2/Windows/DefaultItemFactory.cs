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
	readonly ConditionalWeakTable<ItemsView, Stack<ItemContainer>> _recyclePools = new();

	// Use plain ItemContainer instances: WinUI cannot apply the implicit ItemContainer style to a
	// managed ItemContainer subclass and fails with 0x800F1000. Track the containers created here
	// so native ItemContainer data items are never pooled.
	static readonly object s_owned = new();
	readonly ConditionalWeakTable<ItemContainer, object> _ownedContainers = new();

	public UIElement GetElement(ElementFactoryGetArgs args)
	{
		if (args.Data is UIElement element)
		{
			return element;
		}

		if (_owner.TryGetTarget(out var owner) &&
			_recyclePools.TryGetValue(owner, out var pool) && pool.Count > 0)
		{
			return pool.Pop();
		}

		var text = new TextBlock();
		text.SetBinding(TextBlock.TextProperty, new Microsoft.UI.Xaml.Data.Binding());
		var container = new ItemContainer { Child = text };
		_ownedContainers.AddOrUpdate(container, s_owned);
		return container;
	}

	public void RecycleElement(ElementFactoryRecycleArgs args)
	{
		if (args.Element is ItemContainer container &&
			_ownedContainers.TryGetValue(container, out _) &&
			_owner.TryGetTarget(out var owner))
		{
			_recyclePools.GetOrCreateValue(owner).Push(container);
		}
	}
}
