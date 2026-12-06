using System;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;

namespace Microsoft.Maui.Platform
{
	public static class MauiTextBox
	{
		const string ContentElementName = "ContentElement";
		const string PlaceholderTextContentPresenterName = "PlaceholderTextContentPresenter";
		const string DeleteButtonElementName = "DeleteButton";
		static readonly ConditionalWeakTable<FrameworkElement, TextBoxTemplateCache> s_templateCaches = new();
		static readonly ConditionalWeakTable<ColumnDefinition, DeleteButtonColumnState> s_deleteButtonColumns = new();
		static readonly ConditionalWeakTable<Button, DeleteButtonState> s_searchDeleteButtons = new();

		sealed record DeleteButtonState(ButtonPropertyState IsEnabled, ButtonPropertyState Visibility);

		readonly record struct ButtonPropertyState(object LocalValue, Binding? Binding)
		{
			public static ButtonPropertyState Capture(Button button, DependencyProperty property) =>
				new(button.ReadLocalValue(property), button.GetBindingExpression(property)?.ParentBinding);

			public void Restore(Button button, DependencyProperty property)
			{
				if (Binding is not null)
					button.SetBinding(property, Binding);
				else if (LocalValue == DependencyProperty.UnsetValue)
					button.ClearValue(property);
				else
					button.SetValue(property, LocalValue);
			}
		}

		sealed class DeleteButtonColumnState(object localValue, Binding? binding)
		{
			public object LocalValue { get; } = localValue;
			public Binding? Binding { get; } = binding;
		}

		sealed class TextBoxTemplateCache
		{
			public WeakReference<ScrollViewer>? ContentElement { get; set; }
			public int ContentElementSearchCount { get; set; }
			public bool UpdatingSearchDeleteButton { get; set; }
			public bool SearchDeleteButtonUpdatePending { get; set; }
		}

		public static void InvalidateAttachedProperties(DependencyObject obj)
		{
			OnVerticalTextAlignmentPropertyChanged(obj);
			OnIsDeleteButtonEnabledPropertyChanged(obj);
		}

		// VerticalTextAlignment

		public static VerticalAlignment GetVerticalTextAlignment(DependencyObject obj) =>
			(VerticalAlignment)obj.GetValue(VerticalTextAlignmentProperty);

		public static void SetVerticalTextAlignment(DependencyObject obj, VerticalAlignment value) =>
			obj.SetValue(VerticalTextAlignmentProperty, value);

		public static readonly DependencyProperty VerticalTextAlignmentProperty = DependencyProperty.RegisterAttached(
			"VerticalTextAlignment", typeof(VerticalAlignment), typeof(MauiTextBox),
			new PropertyMetadata(VerticalAlignment.Center, OnVerticalTextAlignmentPropertyChanged));

		static void OnVerticalTextAlignmentPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs? e = null)
		{
			if (d is not FrameworkElement element)
			{
				return;
			}

			var verticalAlignment = GetVerticalTextAlignment(d);

			var scrollViewer = GetContentElement(element);
			scrollViewer?.VerticalAlignment = verticalAlignment;

			var placeholder = element.GetDescendantByName<TextBlock>(PlaceholderTextContentPresenterName);
			placeholder?.VerticalAlignment = verticalAlignment;
		}

		static ScrollViewer? GetContentElement(FrameworkElement element)
		{
			s_templateCaches.TryGetValue(element, out var cache);
			if (cache?.ContentElement?.TryGetTarget(out var contentElement) == true &&
				IsDescendantOf(contentElement, element))
			{
				return contentElement;
			}

			contentElement = element.GetDescendantByName<ScrollViewer>(ContentElementName);
			if (cache is null && contentElement is not null)
				cache = s_templateCaches.GetOrCreateValue(element);

			if (cache is not null)
			{
				cache.ContentElement = contentElement is null ? null : new(contentElement);
				cache.ContentElementSearchCount++;
			}

			return contentElement;
		}

		internal static int GetContentElementSearchCount(FrameworkElement element) =>
			s_templateCaches.TryGetValue(element, out var cache) ? cache.ContentElementSearchCount : 0;

		static bool IsDescendantOf(DependencyObject element, DependencyObject ancestor)
		{
			var current = VisualTreeHelper.GetParent(element);
			while (current is not null)
			{
				if (current == ancestor)
					return true;

				current = VisualTreeHelper.GetParent(current);
			}

			return false;
		}

		public static bool GetIsDeleteButtonEnabled(DependencyObject obj) =>
			(bool)obj.GetValue(IsDeleteButtonEnabledProperty);

		public static void SetIsDeleteButtonEnabled(DependencyObject obj, bool value) =>
			obj.SetValue(IsDeleteButtonEnabledProperty, value);

		public static readonly DependencyProperty IsDeleteButtonEnabledProperty = DependencyProperty.RegisterAttached(
			"IsDeleteButtonEnabled", typeof(bool), typeof(MauiTextBox),
			new PropertyMetadata(true, OnIsDeleteButtonEnabledPropertyChanged));

		internal static void OnIsDeleteButtonEnabledPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs? e = null)
		{
			if (d is AutoSuggestBox searchBox)
			{
				var cache = s_templateCaches.GetOrCreateValue(searchBox);
				cache.SearchDeleteButtonUpdatePending = true;
				if (cache.UpdatingSearchDeleteButton)
					return;

				// Native property writes can reenter via application callbacks. Finish each pass
				// before applying the latest value so snapshots are never captured mid-restore.
				cache.UpdatingSearchDeleteButton = true;
				try
				{
					do
					{
						cache.SearchDeleteButtonUpdatePending = false;
						UpdateDeleteButton(searchBox);
					}
					while (cache.SearchDeleteButtonUpdatePending);
				}
				finally
				{
					cache.UpdatingSearchDeleteButton = false;
				}

				return;
			}

			if (d is FrameworkElement element)
				UpdateDeleteButton(element);
		}

		static void UpdateDeleteButton(FrameworkElement element)
		{
			if (element.GetDescendantByName<Button>(DeleteButtonElementName) is not Button deleteButton)
			{
				return;
			}

			var enabled = GetIsDeleteButtonEnabled(element);
			var grid = deleteButton.Parent as Grid;
			var columns = grid?.ColumnDefinitions;
			var index = columns is { Count: > 1 } ? Grid.GetColumn(deleteButton) : -1;
			if (element is not AutoSuggestBox)
			{
				// Preserve the native TextBox behavior used by Entry.
				if (columns is not null && index >= 0 && index < columns.Count)
				{
					columns[index].Width = enabled ? new(1, UI.Xaml.GridUnitType.Auto) : new(0);
					deleteButton.IsEnabled = enabled;
				}

				return;
			}

			if (grid is not null && columns is not null && index >= 0 && index < columns.Count)
			{
				var column = columns[index];
				if (enabled || !IsDedicatedDeleteButtonColumn(grid, deleteButton, index))
				{
					if (s_deleteButtonColumns.TryGetValue(column, out var saved))
					{
						s_deleteButtonColumns.Remove(column);
						RestoreColumnWidth(column, saved);
					}
				}
				else
				{
					if (!s_deleteButtonColumns.TryGetValue(column, out _))
					{
						var property = ColumnDefinition.WidthProperty;
						var localValue = column.ReadLocalValue(property);
						var binding = (localValue as BindingExpression)?.ParentBinding;
						s_deleteButtonColumns.Add(column, new DeleteButtonColumnState(
							localValue, binding));
						if (binding is not null)
							column.ClearValue(property);
					}

					column.Width = new UI.Xaml.GridLength(0);
				}
			}

			if (enabled != GetIsDeleteButtonEnabled(element))
				return;

			if (enabled)
			{
				if (s_searchDeleteButtons.TryGetValue(deleteButton, out var savedButton))
				{
					s_searchDeleteButtons.Remove(deleteButton);
					savedButton.IsEnabled.Restore(deleteButton, Control.IsEnabledProperty);
					savedButton.Visibility.Restore(deleteButton, UIElement.VisibilityProperty);
				}
			}
			else
			{
				if (!s_searchDeleteButtons.TryGetValue(deleteButton, out _))
				{
					var isEnabled = ButtonPropertyState.Capture(deleteButton, Control.IsEnabledProperty);
					var visibility = ButtonPropertyState.Capture(deleteButton, UIElement.VisibilityProperty);
					s_searchDeleteButtons.Add(deleteButton, new(isEnabled, visibility));
					if (isEnabled.Binding is not null)
						deleteButton.ClearValue(Control.IsEnabledProperty);
					if (visibility.Binding is not null)
						deleteButton.ClearValue(UIElement.VisibilityProperty);
				}

				deleteButton.Visibility = UI.Xaml.Visibility.Collapsed;
				deleteButton.IsEnabled = false;
			}
		}

		static bool IsDedicatedDeleteButtonColumn(Grid grid, Button deleteButton, int index)
		{
			if (Grid.GetColumnSpan(deleteButton) != 1)
				return false;

			var columnCount = grid.ColumnDefinitions.Count;
			var children = grid.Children;
			// WinUI's spanning background and placeholder can share a dedicated button column,
			// but a spanning editor needs the space in every column it occupies.
			for (int i = 0; i < children.Count; i++)
			{
				var child = children[i];
				if (child == deleteButton)
					continue;

				var first = Math.Min(Grid.GetColumn(child), columnCount - 1);
				var span = Math.Min(Grid.GetColumnSpan(child), columnCount - first);
				if (index >= first && index < first + span &&
					(span == 1 || child is FrameworkElement element &&
						(element.Name == ContentElementName || GetContentElement(element) is not null)))
					return false;
			}

			return true;
		}

		static void RestoreColumnWidth(ColumnDefinition column, DeleteButtonColumnState state)
		{
			var property = ColumnDefinition.WidthProperty;
			if (state.Binding is not null)
				BindingOperations.SetBinding(column, property, state.Binding);
			else if (state.LocalValue is UI.Xaml.GridLength width)
				column.Width = width;
			else
				column.ClearValue(property);
		}
	}
}