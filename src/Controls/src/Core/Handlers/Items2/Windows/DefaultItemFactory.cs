using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Controls.Handlers.Items2;

internal sealed partial class DefaultItemFactory : IElementFactory
{
	readonly Stack<TextItemContainer> _recycledTextContainers = new();

	public UIElement GetElement(ElementFactoryGetArgs args)
	{
		if (args.Data is UIElement element)
		{
			return element;
		}

		return _recycledTextContainers.Count > 0
			? _recycledTextContainers.Pop()
			: new TextItemContainer();
	}

	public void RecycleElement(ElementFactoryRecycleArgs args)
	{
		if (args.Element is TextItemContainer textContainer)
		{
			_recycledTextContainers.Push(textContainer);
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
