#nullable disable
using System;
using System.Buffers;
using System.Collections;
using System.Collections.Specialized;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	// TODO ezhart 2021-07-16 This interface is just here to give Layout and Compatibility.Layout common ground for BindableLayout
	// once we have the IContainer changes in, we may be able to drop this in favor of simply Core.ILayout
	// See also IndicatorView.cs 
	public interface IBindableLayout
	{
		public IList Children { get; }
	}

	/// <summary>Provides attached properties for enabling data binding on layout elements.</summary>
	public static class BindableLayout
	{
		/// <summary>Bindable property for attached property <c>ItemsSource</c>.</summary>
		[BindableProperty<IEnumerable>]
		public static readonly BindableProperty ItemsSourceProperty =
			BindableProperty<IEnumerable>.CreateCompatible("ItemsSource", typeof(IBindableLayout), default(IEnumerable),
				propertyChanged: (b, o, n) => { GetBindableLayoutController(b).ItemsSource = n; });

		/// <summary>Bindable property for attached property <c>ItemTemplate</c>.</summary>
		[BindableProperty<DataTemplate>]
		public static readonly BindableProperty ItemTemplateProperty =
			BindableProperty<DataTemplate>.CreateCompatible("ItemTemplate", typeof(IBindableLayout), default(DataTemplate),
				propertyChanged: (b, o, n) => { GetBindableLayoutController(b).ItemTemplate = n; });

		/// <summary>Bindable property for attached property <c>ItemTemplateSelector</c>.</summary>
		[BindableProperty<DataTemplateSelector>]
		public static readonly BindableProperty ItemTemplateSelectorProperty =
			BindableProperty<DataTemplateSelector>.CreateCompatible("ItemTemplateSelector", typeof(IBindableLayout), default(DataTemplateSelector),
				propertyChanged: (b, o, n) => { GetBindableLayoutController(b).ItemTemplateSelector = n; });

		[BindableProperty<BindableLayoutController>]
		static readonly BindableProperty BindableLayoutControllerProperty =
			 BindableProperty<BindableLayoutController>.CreateCompatible("BindableLayoutController", typeof(IBindableLayout), default(BindableLayoutController),
				 defaultValueCreator: (b) => new BindableLayoutController((IBindableLayout)b),
				 propertyChanged: (b, o, n) => OnControllerChanged(b, o, n));

		/// <summary>Bindable property for attached property <c>EmptyView</c>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty EmptyViewProperty =
			BindableProperty<object>.CreateCompatible("EmptyView", typeof(IBindableLayout), null, propertyChanged: (b, o, n) => { GetBindableLayoutController(b).EmptyView = n; });

		/// <summary>Bindable property for attached property <c>EmptyViewTemplate</c>.</summary>
		[BindableProperty<DataTemplate>]
		public static readonly BindableProperty EmptyViewTemplateProperty =
			BindableProperty<DataTemplate>.CreateCompatible("EmptyViewTemplate", typeof(IBindableLayout), null, propertyChanged: (b, o, n) => { GetBindableLayoutController(b).EmptyViewTemplate = n; });

		/// <summary>Sets the items source for the bindable layout.</summary>
		/// <param name="b">The bindable object to set the items source on.</param>
		/// <param name="value">The enumerable collection to use as items source.</param>
		public static void SetItemsSource(BindableObject b, IEnumerable value)
		{
			b.SetValue((BindableProperty<IEnumerable>)ItemsSourceProperty, value);
		}

		/// <summary>Gets the items source for the bindable layout.</summary>
		/// <param name="b">The bindable object to get the items source from.</param>
		/// <returns>The enumerable collection used as items source.</returns>
		public static IEnumerable GetItemsSource(BindableObject b)
		{
			return b.GetValue((BindableProperty<IEnumerable>)ItemsSourceProperty);
		}

		/// <summary>Sets the data template for items in the bindable layout.</summary>
		/// <param name="b">The bindable object to set the template on.</param>
		/// <param name="value">The data template to use for items.</param>
		public static void SetItemTemplate(BindableObject b, DataTemplate value)
		{
			b.SetValue((BindableProperty<DataTemplate>)ItemTemplateProperty, value);
		}

		/// <summary>Gets the data template for items in the bindable layout.</summary>
		/// <param name="b">The bindable object to get the template from.</param>
		/// <returns>The data template used for items.</returns>
		public static DataTemplate GetItemTemplate(BindableObject b)
		{
			return b.GetValue((BindableProperty<DataTemplate>)ItemTemplateProperty);
		}

		/// <summary>Sets the template selector for items in the bindable layout.</summary>
		/// <param name="b">The bindable object to set the template selector on.</param>
		/// <param name="value">The data template selector to use.</param>
		public static void SetItemTemplateSelector(BindableObject b, DataTemplateSelector value)
		{
			b.SetValue((BindableProperty<DataTemplateSelector>)ItemTemplateSelectorProperty, value);
		}

		/// <summary>Gets the template selector for items in the bindable layout.</summary>
		/// <param name="b">The bindable object to get the template selector from.</param>
		/// <returns>The data template selector used for items.</returns>
		public static DataTemplateSelector GetItemTemplateSelector(BindableObject b)
		{
			return b.GetValue((BindableProperty<DataTemplateSelector>)ItemTemplateSelectorProperty);
		}

		/// <summary>Gets the view displayed when the items source is empty.</summary>
		/// <param name="b">The bindable object to get the empty view from.</param>
		/// <returns>The view or content displayed when items source is empty.</returns>
		public static object GetEmptyView(BindableObject b)
		{
			return b.GetValue(EmptyViewProperty);
		}

		/// <summary>Sets the view displayed when the items source is empty.</summary>
		/// <param name="b">The bindable object to set the empty view on.</param>
		/// <param name="value">The view or content to display when items source is empty.</param>
		public static void SetEmptyView(BindableObject b, object value)
		{
			b.SetValue(EmptyViewProperty, value);
		}

		/// <summary>Gets the template used to create the empty view.</summary>
		/// <param name="b">The bindable object to get the empty view template from.</param>
		/// <returns>The data template used for the empty view.</returns>
		public static DataTemplate GetEmptyViewTemplate(BindableObject b)
		{
			return b.GetValue((BindableProperty<DataTemplate>)EmptyViewTemplateProperty);
		}

		/// <summary>Sets the template used to create the empty view.</summary>
		/// <param name="b">The bindable object to set the empty view template on.</param>
		/// <param name="value">The data template or selector to use for the empty view. A selector receives the empty view as its item, which may be null.</param>
		public static void SetEmptyViewTemplate(BindableObject b, DataTemplate value)
		{
			b.SetValue((BindableProperty<DataTemplate>)EmptyViewTemplateProperty, value);
		}

		internal static BindableLayoutController GetBindableLayoutController(BindableObject b)
		{
			return b.GetValue((BindableProperty<BindableLayoutController>)BindableLayoutControllerProperty);
		}

		static void SetBindableLayoutController(BindableObject b, BindableLayoutController value)
		{
			b.SetValue((BindableProperty<BindableLayoutController>)BindableLayoutControllerProperty, value);
		}

		static void OnControllerChanged(BindableObject b, BindableLayoutController oldC, BindableLayoutController newC)
		{
			if (oldC != null)
			{
				oldC.ItemsSource = null;
			}

			if (newC == null)
			{
				return;
			}

			newC.StartBatchUpdate();
			newC.ItemsSource = GetItemsSource(b);
			newC.ItemTemplate = GetItemTemplate(b);
			newC.ItemTemplateSelector = GetItemTemplateSelector(b);
			newC.EmptyView = GetEmptyView(b);
			newC.EmptyViewTemplate = GetEmptyViewTemplate(b);
			newC.EndBatchUpdate();
		}

		internal static void Add(this IBindableLayout layout, object item)
		{
			if (layout is Maui.ILayout mauiLayout && item is IView view)
			{
				mauiLayout.Add(view);
			}
			else
			{
				_ = layout.Children.Add(item);
			}
		}

		internal static void Replace(this IBindableLayout layout, object item, int index)
		{
			if (layout is Maui.ILayout mauiLayout && item is IView view)
			{
				mauiLayout[index] = view;
			}
			else
			{
				layout.Children[index] = item;
			}
		}

		internal static void Insert(this IBindableLayout layout, object item, int index)
		{
			if (layout is Maui.ILayout mauiLayout && item is IView view)
			{
				mauiLayout.Insert(index, view);
			}
			else
			{
				layout.Children.Insert(index, item);
			}
		}

		internal static void Remove(this IBindableLayout layout, object item)
		{
			if (layout is Maui.ILayout mauiLayout && item is IView view)
			{
				_ = mauiLayout.Remove(view);
			}
			else
			{
				layout.Children.Remove(item);
			}
		}

		internal static void RemoveAt(this IBindableLayout layout, int index)
		{
			if (layout is Maui.ILayout mauiLayout)
			{
				mauiLayout.RemoveAt(index);
			}
			else
			{
				layout.Children.RemoveAt(index);
			}
		}

		internal static void Clear(this IBindableLayout layout)
		{
			if (layout is Maui.ILayout mauiLayout)
			{
				mauiLayout.Clear();
			}
			else
			{
				layout.Children.Clear();
			}
		}
	}

	class BindableLayoutController
	{
		[BindableProperty<DataTemplate>]
		static readonly BindableProperty BindableLayoutTemplateProperty = BindableProperty<DataTemplate>.CreateCompatible("BindableLayoutTemplate", typeof(BindableLayoutController), default(DataTemplate));

		/// <summary>
		/// Gets the template reference used to generate a view in the <see cref="BindableLayout"/>.
		/// </summary>
		static DataTemplate GetBindableLayoutTemplate(BindableObject b)
		{
			return b.GetValue((BindableProperty<DataTemplate>)BindableLayoutTemplateProperty);
		}

		/// <summary>
		/// Sets the template reference used to generate a view in the <see cref="BindableLayout"/>.
		/// </summary>
		static void SetBindableLayoutTemplate(BindableObject b, DataTemplate value)
		{
			b.SetValue((BindableProperty<DataTemplate>)BindableLayoutTemplateProperty, value);
		}

		static readonly DataTemplate DefaultItemTemplate = new DataTemplate(() =>
		{
			var label = new Label { HorizontalTextAlignment = TextAlignment.Center };
			label.SetBinding(Label.TextProperty, static (object o) => o);
			return label;
		});

		readonly WeakReference<IBindableLayout> _layoutWeakReference;
		// Created on the first INotifyCollectionChanged items source, so a controller that never observes one allocates neither.
		WeakNotifyCollectionChangedProxy _collectionChangedProxy;
		NotifyCollectionChangedEventHandler _collectionChangedEventHandler;
		// Unsubscribes _collectionChangedProxy once this controller is collected. It references only the proxy,
		// so the controller itself is not finalizable and does not keep its items source and views alive for an extra GC.
		WeakEventProxyFinalizer _proxyFinalizer;
		IEnumerable _itemsSource;
		DataTemplate _itemTemplate;
		DataTemplateSelector _itemTemplateSelector;
		bool _isBatchUpdate;
		object _emptyView;
		DataTemplate _emptyViewTemplate;
		View _currentEmptyView;

		public IEnumerable ItemsSource { get => _itemsSource; set => SetItemsSource(value); }
		public DataTemplate ItemTemplate { get => _itemTemplate; set => SetItemTemplate(value); }
		public DataTemplateSelector ItemTemplateSelector { get => _itemTemplateSelector; set => SetItemTemplateSelector(value); }

		public object EmptyView { get => _emptyView; set => SetEmptyView(value); }
		public DataTemplate EmptyViewTemplate { get => _emptyViewTemplate; set => SetEmptyViewTemplate(value); }

		public BindableLayoutController(IBindableLayout layout)
		{
			_layoutWeakReference = new WeakReference<IBindableLayout>(layout);
		}

		internal void StartBatchUpdate()
		{
			_isBatchUpdate = true;
		}

		internal void EndBatchUpdate()
		{
			_isBatchUpdate = false;
			CreateChildren();
		}

		void SetItemsSource(IEnumerable itemsSource)
		{
			if (_itemsSource is INotifyCollectionChanged)
			{
				_collectionChangedProxy?.Unsubscribe();
			}

			_itemsSource = itemsSource;

			if (_itemsSource is INotifyCollectionChanged c)
			{
				if (_collectionChangedProxy is null)
				{
					_collectionChangedEventHandler = ItemsSourceCollectionChanged;
					_collectionChangedProxy = new WeakNotifyCollectionChangedProxy();
					WeakEventProxyFinalizer.Track(ref _proxyFinalizer, _collectionChangedProxy);
				}

				_collectionChangedProxy.Subscribe(c, _collectionChangedEventHandler);
			}

			if (!_isBatchUpdate)
			{
				CreateChildren();
			}
		}

		void SetItemTemplate(DataTemplate itemTemplate)
		{
			if (itemTemplate is DataTemplateSelector)
			{
				throw new NotSupportedException($"You are using an instance of {nameof(DataTemplateSelector)} to set the {nameof(BindableLayout)}.{BindableLayout.ItemTemplateProperty.PropertyName} property. Use {nameof(BindableLayout)}.{BindableLayout.ItemTemplateSelectorProperty.PropertyName} property instead to set an item template selector");
			}

			_itemTemplate = itemTemplate;

			if (!_isBatchUpdate)
			{
				CreateChildren();
			}
		}

		void SetItemTemplateSelector(DataTemplateSelector itemTemplateSelector)
		{
			_itemTemplateSelector = itemTemplateSelector;

			if (!_isBatchUpdate)
			{
				CreateChildren();
			}
		}

		void SetEmptyView(object emptyView)
		{
			_emptyView = emptyView;

			_currentEmptyView = CreateEmptyView(_emptyView, _emptyViewTemplate);

			if (!_isBatchUpdate)
			{
				UpdateEmptyView();
			}
		}

		void SetEmptyViewTemplate(DataTemplate emptyViewTemplate)
		{
			_emptyViewTemplate = emptyViewTemplate;

			_currentEmptyView = CreateEmptyView(_emptyView, _emptyViewTemplate);

			if (!_isBatchUpdate)
			{
				UpdateEmptyView();
			}
		}

		void UpdateEmptyView()
		{
			if (!_layoutWeakReference.TryGetTarget(out IBindableLayout layout))
			{
				return;
			}

			TryAddEmptyView(layout, out _);
		}

		void CreateChildren()
		{
			if (!_layoutWeakReference.TryGetTarget(out IBindableLayout layout))
			{
				return;
			}

			if (TryAddEmptyView(layout, out IEnumerator enumerator))
			{
				return;
			}

			var layoutChildren = layout.Children;
			var childrenCount = layoutChildren.Count;

			// if we have the empty view, remove it before generating children
			if (childrenCount == 1 && layoutChildren[0] == _currentEmptyView)
			{
				layout.RemoveAt(0);
				_currentEmptyView.DisconnectHandlers();
				childrenCount = 0;
			}

			// Add or replace items
			var index = 0;
			do
			{
				var item = enumerator.Current;
				if (index < childrenCount)
				{
					ReplaceChild(item, layout, layoutChildren, index);
				}
				else
				{
					layout.Add(CreateItemView(item, SelectTemplate(item, layout)));
				}

				++index;
			} while (enumerator.MoveNext());

			// Remove exceeding items
			while (index <= --childrenCount)
			{
				IView child = (IView)layoutChildren[childrenCount]!;
				layout.RemoveAt(childrenCount);

				// Disconnect platform view so when we clear binding context it doesn't run mappers
				child.DisconnectHandlers();

				// It's our responsibility to clear the BindingContext for the children
				// Given that we've set them manually in CreateItemView
				ClearBindingContext(child);
			}
		}

		bool TryAddEmptyView(IBindableLayout layout, out IEnumerator enumerator)
		{
			enumerator = _itemsSource?.GetEnumerator();

			if (enumerator == null || !enumerator.MoveNext())
			{
				var layoutChildren = layout.Children;

				// We may have a single child that is either the old empty view or a generated item
				if (layoutChildren.Count == 1)
				{
					var maybeEmptyView = (IView)layoutChildren[0]!;

					// If the current empty view is already in place we have nothing to do
					if (maybeEmptyView == _currentEmptyView)
					{
						return true;
					}

					// We may have a single child that is either the old empty view or a generated item
					// So remove it to make room for the new empty view
					layout.RemoveAt(0);

					// Disconnect platform view so when we clear binding context it doesn't run mappers
					maybeEmptyView.DisconnectHandlers();
					// If this is a generated item, we need to clear the BindingContext
					ClearBindingContext(maybeEmptyView);
				}
				else if (layoutChildren.Count > 1)
				{
					// If we have more than one child it means we have generated items only
					// So clear them all to make room for the new empty view
					ClearChildren(layout);
				}

				// If an empty view is set, add it
				if (_currentEmptyView != null)
				{
					layout.Add(_currentEmptyView);
				}

				return true;
			}

			return false;
		}

		void ClearChildren(IBindableLayout layout)
		{
			var children = layout.Children;
			var count = children.Count;
			var removedChildren = ArrayPool<IView>.Shared.Rent(count);
			var removedCount = 0;

			try
			{
				for (var i = 0; i < count; i++)
				{
					if (children[i] is IView view)
					{
						removedChildren[removedCount++] = view;
					}
				}

				layout.Clear();

				for (var i = 0; i < removedCount; i++)
				{
					var child = removedChildren[i];

					// Disconnect platform view so when we clear binding context it doesn't run mappers
					child.DisconnectHandlers();

					// It's our responsibility to clear the manually-set BindingContext for the generated children
					if (child is BindableObject bindable)
					{
						bindable.ClearValue(BindableObject.BindingContextProperty);
					}
				}
			}
			finally
			{
				Array.Clear(removedChildren, 0, removedCount);
				ArrayPool<IView>.Shared.Return(removedChildren);
			}
		}

		DataTemplate SelectTemplate(object item, IBindableLayout layout)
		{
			return _itemTemplate ?? _itemTemplateSelector?.SelectTemplate(item, layout as BindableObject) ?? DefaultItemTemplate;
		}

		View CreateEmptyView(object emptyView, DataTemplate dataTemplate)
		{
			if (!_layoutWeakReference.TryGetTarget(out IBindableLayout layout))
			{
				return null;
			}

			if (dataTemplate != null)
			{
				var view = (View)dataTemplate.CreateContent(emptyView, layout as BindableObject);
				return view;
			}

			if (emptyView is View emptyLayout)
			{
				return emptyLayout;
			}

			return new Label { Text = emptyView?.ToString(), HorizontalTextAlignment = TextAlignment.Center };
		}

		void ItemsSourceCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			if (!_layoutWeakReference.TryGetTarget(out IBindableLayout layout))
			{
				return;
			}

			if (e.Action == NotifyCollectionChangedAction.Replace)
			{
				var index = e.OldStartingIndex;
				var layoutChildren = layout.Children;
				foreach (var item in e.NewItems!)
				{
					ReplaceChild(item, layout, layoutChildren, index);
					++index;
				}
				return;
			}

			// Mirrors NotifyCollectionChangedEventArgsExtensions.Apply without allocating closures and delegates per change.
			switch (e.Action)
			{
				case NotifyCollectionChangedAction.Add:
					if (e.NewStartingIndex < 0)
					{
						goto case NotifyCollectionChangedAction.Reset;
					}

					for (var i = 0; i < e.NewItems.Count; i++)
					{
						InsertItem(layout, e.NewItems[i], i + e.NewStartingIndex);
					}

					break;

				case NotifyCollectionChangedAction.Move:
					if (e.NewStartingIndex < 0 || e.OldStartingIndex < 0)
					{
						goto case NotifyCollectionChangedAction.Reset;
					}

					for (var i = 0; i < e.OldItems.Count; i++)
					{
						RemoveItemAt(layout, e.OldStartingIndex);
					}

					var insertIndex = e.NewStartingIndex;
					if (e.OldStartingIndex < e.NewStartingIndex)
					{
						insertIndex -= e.OldItems.Count - 1;
					}

					for (var i = 0; i < e.OldItems.Count; i++)
					{
						InsertItem(layout, e.OldItems[i], insertIndex + i);
					}

					break;

				case NotifyCollectionChangedAction.Remove:
					if (e.OldStartingIndex < 0)
					{
						goto case NotifyCollectionChangedAction.Reset;
					}

					for (var i = 0; i < e.OldItems.Count; i++)
					{
						RemoveItemAt(layout, e.OldStartingIndex);
					}

					break;

				case NotifyCollectionChangedAction.Reset:
					CreateChildren();
					break;
			}
		}

		void InsertItem(IBindableLayout layout, object item, int index)
		{
			var layoutChildren = layout.Children;
			if (layoutChildren.Count == 1 && layoutChildren[0] == _currentEmptyView)
			{
				layout.RemoveAt(0);
				_currentEmptyView.DisconnectHandlers();
			}

			layout.Insert(CreateItemView(item, SelectTemplate(item, layout)), index);
		}

		void RemoveItemAt(IBindableLayout layout, int index)
		{
			var child = (IView)layout.Children[index]!;
			layout.RemoveAt(index);

			// Disconnect platform view so when we clear binding context it doesn't run mappers
			child.DisconnectHandlers();
			// It's our responsibility to clear the BindingContext for the children
			// Given that we've set them manually in CreateItemView
			ClearBindingContext(child);

			// If we removed the last item, we need to insert the empty view
			if (layout.Children.Count == 0 && _currentEmptyView != null)
			{
				layout.Add(_currentEmptyView);
			}
		}

		void ReplaceChild(object item, IBindableLayout layout, IList layoutChildren, int index)
		{
			var template = SelectTemplate(item, layout);
			var child = (IView)layoutChildren[index]!;
			if (child is BindableObject bindable && GetBindableLayoutTemplate(bindable) == template)
			{
				bindable.BindingContext = item;
			}
			else
			{
				// It's our responsibility to clear the BindingContext for the children
				// Given that we've set them manually in CreateItemView
				layout.Replace(CreateItemView(item, template), index);
				child.DisconnectHandlers();
				ClearBindingContext(child);
			}
		}

		static View CreateItemView(object item, DataTemplate dataTemplate)
		{
			var view = (View)dataTemplate.CreateContent();
			SetBindableLayoutTemplate(view, dataTemplate);
			view.BindingContext = item;
			return view;
		}


		static void ClearBindingContext(IView child)
		{
			if (child is BindableObject bindable && bindable.IsSet(BindableLayoutTemplateProperty))
			{
				bindable.ClearValue(BindableObject.BindingContextProperty);
			}
		}
	}
}