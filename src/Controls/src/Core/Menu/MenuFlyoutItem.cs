using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Represents a MenuFlyoutItem.
	/// </summary>
	[ElementHandler<MenuFlyoutItemHandler>]
	public partial class MenuFlyoutItem : MenuItem, IMenuFlyoutItem, IDestructiveMenuElement
	{
		/// <summary>
		/// Initializes a new MenuFlyoutItem instance.
		/// </summary>
		public MenuFlyoutItem()
		{
			var collection = new ObservableCollection<KeyboardAccelerator>();
			var owner = new WeakReference<MenuFlyoutItem>(this);
			collection.CollectionChanged += (_, _) =>
			{
				if (owner.TryGetTarget(out var item))
					item.OnPropertyChanged(nameof(KeyboardAccelerators));
			};
			KeyboardAccelerators = collection;
		}

		/// <summary>
		/// Gets the list of KeyboardAccelerators for the MenuFlyoutItem.
		/// </summary>
		public IList<KeyboardAccelerator> KeyboardAccelerators { get; }

#if PLATFORM
		IReadOnlyList<IKeyboardAccelerator>? IMenuFlyoutItem.KeyboardAccelerators => KeyboardAccelerators.AsReadOnly();
#else
		IReadOnlyList<IKeyboardAccelerator>? IMenuFlyoutItem.KeyboardAccelerators => new List<IKeyboardAccelerator>(KeyboardAccelerators);
#endif
	}
}
