#nullable disable
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// Represents a composite <see cref="Transform"/> composed of multiple transforms applied in sequence.
	/// </summary>
	[ContentProperty("Children")]
	public sealed class TransformGroup : Transform
	{
		WeakEventProxyDictionary<INotifyPropertyChanged> _subscribedTransforms;
		WeakNotifyCollectionChangedProxy _childrenCollectionChangedProxy;
		WeakEventProxyFinalizer _weakEventProxyFinalizer;
		NotifyCollectionChangedEventHandler _childrenCollectionChanged;
		PropertyChangedEventHandler _transformPropertyChanged;

		/// <summary>Bindable property for <see cref="Children"/>.</summary>
		public static readonly BindableProperty ChildrenProperty =
			BindableProperty<TransformCollection>.CreateCompatible(nameof(Children), typeof(TransformGroup), null, propertyChanged: OnChildrenChanged);

		/// <summary>
		/// Initializes a new instance of the <see cref="TransformGroup"/> class.
		/// </summary>
		public TransformGroup()
		{
			Children = new TransformCollection();
		}

		/// <summary>
		/// Gets or sets the collection of child <see cref="Transform"/> objects. This is a bindable property.
		/// </summary>
		public TransformCollection Children
		{
			set { SetValue((BindableProperty<TransformCollection>)ChildrenProperty, value); }
			get { return GetValue((BindableProperty<TransformCollection>)ChildrenProperty); }
		}

		static void OnChildrenChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var transformGroup = (TransformGroup)bindable;
			transformGroup.UpdateChildren(
			 oldValue as TransformCollection,
			 newValue as TransformCollection);
		}

		void UpdateChildren(TransformCollection oldCollection, TransformCollection newCollection)
		{
			DetachCollection(oldCollection);
			AttachCollection(newCollection);

			UpdateTransformMatrix();
		}

		void AttachCollection(TransformCollection collection)
		{
			if (collection is null)
			{
				return;
			}

			_childrenCollectionChanged ??= OnChildrenCollectionChanged;
			_childrenCollectionChangedProxy ??= new WeakNotifyCollectionChangedProxy();
			WeakEventProxyFinalizer.Track(ref _weakEventProxyFinalizer, _childrenCollectionChangedProxy);
			_childrenCollectionChangedProxy.Subscribe(collection, _childrenCollectionChanged);

			foreach (var transform in collection)
			{
				SubscribeToTransformPropertyChanged(transform);
			}
		}

		void DetachCollection(TransformCollection collection)
		{
			if (collection is null)
			{
				return;
			}

			_childrenCollectionChangedProxy?.Unsubscribe();

			ClearAllTransformSubscriptions();
		}

		void OnChildrenCollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
		{
			if (args.Action == NotifyCollectionChangedAction.Reset)
			{
				ClearAllTransformSubscriptions();

				if (sender is TransformCollection collection)
				{
					foreach (INotifyPropertyChanged item in collection)
					{
						SubscribeToTransformPropertyChanged(item);
					}
				}
			}
			else
			{
				if (args.OldItems is not null)
				{
					foreach (INotifyPropertyChanged item in args.OldItems)
					{
						UnsubscribeFromTransformPropertyChanged(item);
					}
				}

				if (args.NewItems is not null)
				{
					foreach (INotifyPropertyChanged item in args.NewItems)
					{
						SubscribeToTransformPropertyChanged(item);
					}
				}
			}

			UpdateTransformMatrix();
		}

		void SubscribeToTransformPropertyChanged(INotifyPropertyChanged item)
		{
			if (_subscribedTransforms is null)
			{
				_subscribedTransforms = new();
				WeakEventProxyFinalizer.Track(ref _weakEventProxyFinalizer, _subscribedTransforms);
			}

			var subscriptions = _subscribedTransforms.Subscriptions;
			if (subscriptions.TryGetValue(item, out var subscription))
			{
				subscription.Count++;
				return;
			}

			_transformPropertyChanged ??= OnTransformPropertyChanged;
			subscriptions[item] = new RefCountedNotifyPropertyChangedProxy(item, _transformPropertyChanged);
		}

		void UnsubscribeFromTransformPropertyChanged(INotifyPropertyChanged item)
		{
			var subscriptions = _subscribedTransforms?.Subscriptions;
			if (subscriptions is null || !subscriptions.TryGetValue(item, out var subscription))
			{
				return;
			}

			if (subscription.Count > 1)
			{
				subscription.Count--;
				return;
			}

			subscription.Unsubscribe();
			subscriptions.Remove(item);
		}

		void ClearAllTransformSubscriptions()
		{
			if (_subscribedTransforms is null)
			{
				return;
			}

			_subscribedTransforms.Unsubscribe();
			_subscribedTransforms.Subscriptions.Clear();
		}

		void OnTransformPropertyChanged(object sender, PropertyChangedEventArgs args)
		{
			UpdateTransformMatrix();
		}

		void UpdateTransformMatrix()
		{
			var matrix = new Matrix();

			foreach (Transform child in Children)
				matrix = Matrix.Multiply(matrix, child.Value);

			Value = matrix;
		}
	}
}