#nullable disable
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Microsoft.Maui;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	/// <summary>An element that can respond to gestures.</summary>
	public class GestureElement : Element, ISpatialElement, IGestureRecognizers
	{
		GestureRecognizerCollection _gestureRecognizers;

		/// <summary>Creates a new <see cref="Microsoft.Maui.Controls.GestureElement"/> object with default values.</summary>
		public GestureElement() { }

		GestureRecognizerCollection CreateGestureRecognizers()
		{
			var recognizers = new GestureRecognizerCollection();
			recognizers.CollectionChanged += OnGestureRecognizersChanged;
			return recognizers;
		}

		void OnGestureRecognizersChanged(object sender, NotifyCollectionChangedEventArgs args)
		{
			switch (args.Action)
			{
				case NotifyCollectionChangedAction.Add:
					AddItems(args.NewItems);
					break;
				case NotifyCollectionChangedAction.Remove:
					RemoveItems(args.OldItems);
					break;
				case NotifyCollectionChangedAction.Replace:
					AddItems(args.NewItems);
					RemoveItems(args.OldItems);
					break;
				case NotifyCollectionChangedAction.Reset:
					for (int i = 0; i < _gestureRecognizers.Count; i++)
						if (_gestureRecognizers[i] is IElementDefinition item)
							item.Parent = this;
					break;
			}

			OnGestureRecognizersChanged(args);
		}

		void AddItems(IList items)
		{
			for (int i = 0; i < items.Count; i++)
			{
				if (items[i] is IElementDefinition item)
				{
					ValidateGesture(item as IGestureRecognizer);
					item.Parent = this;
				}
			}
		}

		static void RemoveItems(IList items)
		{
			for (int i = 0; i < items.Count; i++)
				if (items[i] is IElementDefinition item)
					item.Parent = null;
		}

		Region ISpatialElement.Region { get; set; }

		/// <summary>Gets the list of recognizers that belong to the element.</summary>
		public IList<IGestureRecognizer> GestureRecognizers => _gestureRecognizers ??= CreateGestureRecognizers();

		internal IList<IGestureRecognizer> GestureRecognizersOrNull => _gestureRecognizers;

		internal virtual void ValidateGesture(IGestureRecognizer gesture) { }

		internal virtual void OnGestureRecognizersChanged(NotifyCollectionChangedEventArgs args) { }

		class GestureRecognizerCollection : ObservableCollection<IGestureRecognizer>
		{
			protected override void ClearItems()
			{
				List<IGestureRecognizer> removed = new List<IGestureRecognizer>(this);
				base.ClearItems();
				base.OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed));
			}
		}
	}
}
