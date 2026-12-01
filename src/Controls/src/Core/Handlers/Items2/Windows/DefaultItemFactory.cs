using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Controls.Handlers.Items2;

internal sealed class DefaultItemFactory : IElementFactory
{
	const string DetachKey = "Detach";
	readonly RecyclePool _recyclePool = new();

	public UIElement GetElement(ElementFactoryGetArgs args) =>
		args.Data as UIElement ?? _recyclePool.TryGetElement(string.Empty) ?? new TextItemContainer();

	public void RecycleElement(ElementFactoryRecycleArgs args)
	{
		var element = args.Element;

		if (args.Parent is { } parent)
		{
			_recyclePool.PutElement(element, DetachKey, parent);
			_recyclePool.TryGetElement(DetachKey);
		}

		if (element is TextItemContainer)
		{
			_recyclePool.PutElement(element, string.Empty);
		}
	}

	sealed class TextItemContainer : ItemContainer
	{
		public TextItemContainer()
		{
			var text = new TextBlock();
			text.SetBinding(TextBlock.TextProperty, new Microsoft.UI.Xaml.Data.Binding());
			Child = text;
		}
	}
}
