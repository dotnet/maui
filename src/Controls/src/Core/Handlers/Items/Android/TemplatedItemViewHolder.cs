#nullable disable
using System;
using AndroidX.CustomView.PoolingContainer;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using AView = Android.Views.View;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public class TemplatedItemViewHolder : SelectableViewHolder
	{
		readonly ItemContentView _itemContentView;
		readonly DataTemplate _template;
		DataTemplate _selectedTemplate;
		bool _listensForPoolRelease;

		public View View { get; private set; }

		public TemplatedItemViewHolder(ItemContentView itemContentView, DataTemplate template,
			bool isSelectionEnabled = true) : this(itemContentView, template, isSelectionEnabled, tapOnly: false)
		{
		}

		internal TemplatedItemViewHolder(ItemContentView itemContentView, DataTemplate template,
			bool isSelectionEnabled, bool tapOnly) : base(itemContentView, isSelectionEnabled, tapOnly)
		{
			_itemContentView = itemContentView;
			_template = template;
		}

		protected override void OnSelectedChanged()
		{
			base.OnSelectedChanged();

			if (View == null)
			{
				return;
			}

			View.IsItemSelected = IsSelected;
		}

		public void Recycle(ItemsView itemsView)
		{
			if (View == null)
			{
				return;
			}

			itemsView.RemoveLogicalChild(View);
		}

		// The adapter keeps the view of a scrolled-out item parented while its holder is pooled; RecyclerView
		// reports when it releases the holder's view from its pool. Called before the holder first enters the
		// pool that way, so that holders which are never pooled (most of them at startup) don't create a listener.
		internal void ListenForPoolRelease()
		{
			if (_listensForPoolRelease)
			{
				return;
			}

			_listensForPoolRelease = true;
			PoolingContainer.AddPoolingContainerListener(_itemContentView, new PoolReleaseListener(this));
		}

		void OnReleasedFromPool()
		{
			if (View?.Parent is not ItemsView itemsView)
			{
				return;
			}

			// When RecyclerView is detached from the window, it also releases its children and the
			// holders it caches, and it reuses them later without binding them again. Only pooled or
			// discarded holders have no binding adapter.
			if (this.IsAlive() && BindingAdapter is not null)
			{
				return;
			}

			itemsView.RemoveLogicalChild(View);
		}

		public void Bind(object itemBindingContext, ItemsView itemsView,
			Action<Size> reportMeasure = null, Size? size = null)
		{
			var ownerHandler = itemsView.Handler;
			var template = _template.SelectDataTemplate(itemBindingContext, itemsView);

			var templateChanging = template != _selectedTemplate;
			(AView Container, AView Platform) nativeContent;

			if (templateChanging)
			{
				// The view is about to be replaced, so it can't stay behind as a logical child
				if (View?.Parent is ItemsView previousItemsView)
				{
					previousItemsView.RemoveLogicalChild(View);
				}

				// Clean up any content we're still holding on to
				_itemContentView.Recycle();

				// Create the new content
				var content = template.CreateContent();
				View = content as View;

				if (View is null)
				{
					throw new InvalidOperationException($"{template} could not be created from {content}");
				}

				// Set the binding context _before_ we create the renderer; that way, the bound data will be 
				// available during OnElementChanged
				View.BindingContext = itemBindingContext;

				// Make sure the Visual property is available when the renderer is created
				PropertyPropagationExtensions.PropagatePropertyChanged(null, View, itemsView);

				if (AbortIfOwnerChanged())
					return;

				// Actually create the native renderer
				nativeContent = _itemContentView.RealizeContent(View, itemsView, ownerHandler);
				if (AbortIfOwnerChanged(nativeContent))
					return;

				itemsView.TrackTemplatedItemView(View);

				_selectedTemplate = template;

				// The new content isn't selected yet, and its visual states decide whether the item view shows the
				// default selection color.
				InvalidateIsSelected();
			}
			else
			{
				nativeContent = _itemContentView.NativeContent;
			}

			_itemContentView.HandleItemSizingStrategy(reportMeasure, size);

			if (!templateChanging)
			{
				// Same template, new data
				View.BindingContext = itemBindingContext;
			}

			View.SetValue((BindableProperty<bool>)StructuredItemsView.IsItemTemplateRootProperty, true);

			// A view that stayed parented while its holder was pooled only needs the new data
			var parent = View.Parent;
			if (parent != itemsView)
			{
				// A pool shared with another ItemsView can hand over a view that's still a logical child of it
				(parent as ItemsView)?.RemoveLogicalChild(View);
				itemsView.AddLogicalChild(View);
			}
		}

		protected override bool UseDefaultSelectionColor
		{
			get
			{
				if (View != null)
				{
					return !IsUsingVSMForSelectionColor(View);
				}

				return base.UseDefaultSelectionColor;
			}
		}

		bool IsUsingVSMForSelectionColor(View view)
		{
			var groups = VisualStateManager.GetVisualStateGroups(view);
			for (var groupIndex = 0; groupIndex < groups.Count; groupIndex++)
			{
				var group = groups[groupIndex];
				for (var stateIndex = 0; stateIndex < group.States.Count; stateIndex++)
				{
					var state = group.States[stateIndex];
					if (state.Name != VisualStateManager.CommonStates.Selected)
					{
						continue;
					}

					for (var setterIndex = 0; setterIndex < state.Setters.Count; setterIndex++)
					{
						var setter = state.Setters[setterIndex];
						if (setter.Property.PropertyName == VisualElement.BackgroundColorProperty.PropertyName ||
							setter.Property.PropertyName == VisualElement.BackgroundProperty.PropertyName)
						{
							return true;
						}
					}
				}
			}

			return false;
		}

		sealed class PoolReleaseListener : Java.Lang.Object, IPoolingContainerListener
		{
			readonly TemplatedItemViewHolder _holder;

			public PoolReleaseListener(TemplatedItemViewHolder holder)
			{
				_holder = holder;
			}

			public void OnRelease() => _holder.OnReleasedFromPool();
		}
	}
}
