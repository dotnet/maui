#nullable disable
using System;
using System.Diagnostics;
using Microsoft.Maui.Controls.Internals;
namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A selectable items view that supports grouping of items.
	/// </summary>
	/// <remarks>
	/// <see cref="GroupableItemsView"/> extends <see cref="SelectableItemsView"/> to add support for displaying items in groups.
	/// When <see cref="IsGrouped"/> is <see langword="true"/>, items are organized into sections with optional headers and footers.
	/// Use <see cref="GroupHeaderTemplate"/> and <see cref="GroupFooterTemplate"/> to customize the appearance of group sections.
	/// </remarks>
	public class GroupableItemsView : SelectableItemsView
	{
		/// <summary>Bindable property for <see cref="IsGrouped"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsGroupedProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsGrouped), typeof(GroupableItemsView), false);

		/// <summary>
		/// Gets or sets a value indicating whether items should be displayed in groups.
		/// </summary>
		/// <value><see langword="true"/> if items are grouped; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
		/// <remarks>
		/// When enabled, the <see cref="ItemsView.ItemsSource"/> is expected to be a collection of groups,
		/// where each group is itself a collection of items.
		/// </remarks>
		public bool IsGrouped
		{
			get => GetValue((BindableProperty<bool>)IsGroupedProperty);
			set => SetValue((BindableProperty<bool>)IsGroupedProperty, value);
		}

		/// <summary>Bindable property for <see cref="GroupHeaderTemplate"/>.</summary>
		[BindableProperty<DataTemplate>]
		public static readonly BindableProperty GroupHeaderTemplateProperty =
			BindableProperty<DataTemplate>.CreateCompatible(nameof(GroupHeaderTemplate), typeof(GroupableItemsView), default(DataTemplate));

		/// <summary>
		/// Gets or sets the <see cref="DataTemplate"/> used to display the header for each group.
		/// </summary>
		/// <value>A <see cref="DataTemplate"/> that defines the appearance of group headers, or <see langword="null"/> for no headers.</value>
		/// <remarks>
		/// The template's binding context is set to the group object from the <see cref="ItemsView.ItemsSource"/>.
		/// </remarks>
		public DataTemplate GroupHeaderTemplate
		{
			get => GetValue((BindableProperty<DataTemplate>)GroupHeaderTemplateProperty);
			set => SetValue((BindableProperty<DataTemplate>)GroupHeaderTemplateProperty, value);
		}

		/// <summary>Bindable property for <see cref="GroupFooterTemplate"/>.</summary>
		[BindableProperty<DataTemplate>]
		public static readonly BindableProperty GroupFooterTemplateProperty =
			BindableProperty<DataTemplate>.CreateCompatible(nameof(GroupFooterTemplate), typeof(GroupableItemsView), default(DataTemplate));

		/// <summary>
		/// Gets or sets the <see cref="DataTemplate"/> used to display the footer for each group.
		/// </summary>
		/// <value>A <see cref="DataTemplate"/> that defines the appearance of group footers, or <see langword="null"/> for no footers.</value>
		/// <remarks>
		/// The template's binding context is set to the group object from the <see cref="ItemsView.ItemsSource"/>.
		/// </remarks>
		public DataTemplate GroupFooterTemplate
		{
			get => GetValue((BindableProperty<DataTemplate>)GroupFooterTemplateProperty);
			set => SetValue((BindableProperty<DataTemplate>)GroupFooterTemplateProperty, value);
		}

		internal override void ScrollToFirstItem(bool animate)
		{
			if (!IsGrouped)
			{
				base.ScrollToFirstItem(animate);
				return;
			}

			// The first item of the first group that has any.
			if (ItemsSource is System.Collections.IEnumerable groups)
			{
				var index = 0;
				foreach (var group in groups)
				{
					if (CountItems(group as System.Collections.IEnumerable) > 0)
					{
						ScrollTo(0, index, ScrollToPosition.Start, animate);
						return;
					}

					index++;
				}
			}
		}

		internal override void ScrollToLastItem(bool animate)
		{
			if (!IsGrouped)
			{
				base.ScrollToLastItem(animate);
				return;
			}

			// The last item of the last group that has any.
			var groupIndex = -1;
			var itemIndex = -1;
			var index = 0;
			if (ItemsSource is System.Collections.IEnumerable groups)
			{
				foreach (var group in groups)
				{
					var count = CountItems(group as System.Collections.IEnumerable);
					if (count > 0)
					{
						groupIndex = index;
						itemIndex = count - 1;
					}

					index++;
				}
			}

			if (groupIndex >= 0)
			{
				ScrollTo(itemIndex, groupIndex, ScrollToPosition.End, animate);
			}
		}

#nullable enable
		/// <summary>Scrolls the specified group's header to the start of the visible area, as far as the scroll range permits.</summary>
		/// <param name="groupIndex">The zero-based index of the group in <see cref="ItemsView.ItemsSource"/>.</param>
		/// <param name="animate"><see langword="true"/> to animate the scroll; otherwise, jump immediately.</param>
		/// <remarks>
		/// Call on the UI thread after the view has been laid out. Empty groups can be scrolled to if their headers render.
		/// No scrolling occurs if the header is unavailable or the handler does not support group header scrolling.
		/// On Windows, rendering group headers also requires an item template.
		/// </remarks>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="groupIndex"/> is negative.</exception>
		public void ScrollToGroup(int groupIndex, bool animate = true)
		{
			if (groupIndex < 0)
				throw new ArgumentOutOfRangeException(nameof(groupIndex));

			ScrollToGroupHeader(groupIndex, null, animate);
		}

		/// <summary>Scrolls the specified group's header to the start of the visible area, as far as the scroll range permits.</summary>
		/// <param name="group">The group object from <see cref="ItemsView.ItemsSource"/>, not an item or a header title.</param>
		/// <param name="animate"><see langword="true"/> to animate the scroll; otherwise, jump immediately.</param>
		/// <remarks>
		/// Call on the UI thread after the view has been laid out. If multiple groups compare equal, specify an index
		/// with <see cref="ScrollToGroup(int, bool)"/> to select a specific occurrence.
		/// No scrolling occurs if the header is unavailable or the handler does not support group header scrolling.
		/// On Windows, rendering group headers also requires an item template.
		/// </remarks>
		/// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
		public void ScrollToGroup(object group, bool animate = true)
		{
			if (group is null)
				throw new ArgumentNullException(nameof(group));

			ScrollToGroupHeader(null, group, animate);
		}

		void ScrollToGroupHeader(int? groupIndex, object? group, bool animate)
		{
			if (!IsGrouped || ItemsSource is null || GroupHeaderTemplate is null ||
				Handler is not IGroupHeaderScrollHandler scrollHandler ||
				!scrollHandler.TryScrollToGroupHeader(groupIndex, group, animate))
			{
				Debug.WriteLine("Unable to scroll to the requested group header.");
			}
		}
	}

	internal interface IGroupHeaderScrollHandler
	{
		bool TryScrollToGroupHeader(int? groupIndex, object? group, bool animate);
	}
}
