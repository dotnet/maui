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
		static readonly DependencyProperty SuppressedBindingProperty = DependencyProperty.RegisterAttached(
			"SuppressedBinding", typeof(Binding), typeof(MauiTextBox), new PropertyMetadata(null));

		internal static Binding? GetSuppressedBinding(Binding? binding) =>
			binding?.GetValue(SuppressedBindingProperty) as Binding;

		internal static void SetSuppressedBinding(DependencyObject target, DependencyProperty property, object value, Binding original)
		{
			// Keep the original binding alive only while the native property owns the override.
			var binding = new Binding { Source = value, Mode = BindingMode.OneWay };
			binding.SetValue(SuppressedBindingProperty, original);
			BindingOperations.SetBinding(target, property, binding);
		}

		sealed class DeleteButtonState
		{
			public ButtonPropertyState? IsEnabled;
			public ButtonPropertyState? Visibility;
		}

		static bool IsSameNativeValue(object? value, object? other)
		{
			// WinUI can project the same native value as different managed wrappers.
			return object.Equals(value, other) ||
				(value is WinRT.IWinRTObject first && other is WinRT.IWinRTObject second &&
					first.NativeObject.ThisPtr == second.NativeObject.ThisPtr);
		}

		static bool IsUnsetValue(object value) => IsSameNativeValue(value, DependencyProperty.UnsetValue);

		readonly record struct ButtonPropertyState(object LocalValue, Binding? Binding, object AppliedValue, bool AppliedBinding)
		{
			public static ButtonPropertyState Capture(Button button, DependencyProperty property, Binding? clearedBinding = null)
			{
				var localValue = button.ReadLocalValue(property);
				var binding = (localValue as BindingExpression)?.ParentBinding;
				// After ClearValue, a callback's local write takes precedence over a stale binding lookup.
				if (binding is null && (clearedBinding is null || IsUnsetValue(localValue)))
					binding = button.GetBindingExpression(property)?.ParentBinding;

				if (clearedBinding is not null && IsSameNativeValue(binding, clearedBinding))
				{
					binding = null;
					if (localValue is BindingExpression)
						localValue = DependencyProperty.UnsetValue;
				}

				if (binding is not null)
					localValue = DependencyProperty.UnsetValue;

				// The untyped WinUI property API can return a projected native box for Visibility.
				if (property == UIElement.VisibilityProperty && !IsUnsetValue(localValue))
					localValue = localValue switch
					{
						UI.Xaml.Visibility visibility => visibility,
						int raw => (UI.Xaml.Visibility)raw,
						_ => button.Visibility,
					};

				return new(localValue, binding, DependencyProperty.UnsetValue, false);
			}

			public bool OwnsValue(Button button, DependencyProperty property)
			{
				var binding = button.GetBindingExpression(property);
				if (AppliedBinding && GetSuppressedBinding(binding?.ParentBinding) is not null)
					return true;
				if (binding is not null)
					return Binding is not null && object.Equals(binding.ParentBinding, Binding);

				var localValue = button.ReadLocalValue(property);
				if (IsUnsetValue(localValue))
					// A callback can run before WinUI finishes clearing or replacing the binding.
					return Binding is not null;
				if (AppliedBinding)
					return false;

				if (AppliedValue is UI.Xaml.Visibility visibility)
					return localValue switch
					{
						UI.Xaml.Visibility localVisibility => localVisibility == visibility,
						int raw => raw == (int)visibility,
						_ => button.Visibility == visibility,
					};

				return object.Equals(localValue, AppliedValue);
			}

			public bool IsEffectiveLocalValue(Button button, DependencyProperty property) =>
				!IsUnsetValue(LocalValue) &&
				(property == Control.IsEnabledProperty
					? LocalValue is bool enabled && enabled == button.IsEnabled
					: LocalValue is UI.Xaml.Visibility visibility && visibility == button.Visibility);

			public void Restore(Button button, DependencyProperty property)
			{
				var binding = GetSuppressedBinding(button.GetBindingExpression(property)?.ParentBinding) ?? Binding;
				if (binding is not null)
					button.SetBinding(property, binding);
				else if (IsUnsetValue(LocalValue))
					button.ClearValue(property);
				else if (LocalValue is UI.Xaml.Visibility visibility)
					button.Visibility = visibility;
				else
					button.SetValue(property, LocalValue);
			}
		}

		sealed class DeleteButtonColumnState(object localValue, Binding? binding)
		{
			public object LocalValue { get; } = binding is null ? localValue : DependencyProperty.UnsetValue;
			public Binding? Binding { get; set; } = binding;
			public bool Applied { get; set; }
			public bool AppliedBinding { get; set; }

			public bool OwnsWidth(ColumnDefinition column)
			{
				var local = column.ReadLocalValue(ColumnDefinition.WidthProperty);
				if (AppliedBinding)
					return GetSuppressedBinding((local as BindingExpression)?.ParentBinding) is not null;

				return Applied ? local is UI.Xaml.GridLength width && width.Equals(new UI.Xaml.GridLength(0))
					: local == DependencyProperty.UnsetValue;
			}
		}

		sealed class TextBoxTemplateCache
		{
			public WeakReference<ScrollViewer>? ContentElement { get; set; }
			public int ContentElementSearchCount { get; set; }
			public int SearchDeleteButtonUpdateVersion { get; set; }
			public int ButtonBindingClearVersion { get; set; } = -1;
			public bool HasPendingSearchDeleteButtonUpdate { get; set; }
			public WeakReference<ColumnDefinition>? DeleteButtonColumn { get; set; }
			public WeakReference<Button>? SuppressedDeleteButton { get; set; }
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
				// Let the original clear finish before installing a binding for the same suppression.
				// A replacement button or an enable request must still supersede the pending pass.
				if (cache.ButtonBindingClearVersion == cache.SearchDeleteButtonUpdateVersion &&
					!GetIsDeleteButtonEnabled(searchBox) &&
					cache.SuppressedDeleteButton?.TryGetTarget(out var clearingButton) == true &&
					clearingButton == searchBox.GetDescendantByName<Button>(DeleteButtonElementName))
					return;

				cache.HasPendingSearchDeleteButtonUpdate = true;
				try
				{
					UpdateDeleteButton(searchBox, cache);
				}
				finally
				{
					// A nested pass supersedes the outgoing pass, even after it returns.
					cache.HasPendingSearchDeleteButtonUpdate = false;
				}
			}
			else if (d is FrameworkElement element)
				UpdateDeleteButton(element);
		}

		internal static bool HasPendingSearchDeleteButtonUpdate(AutoSuggestBox searchBox) =>
			s_templateCaches.TryGetValue(searchBox, out var cache) && cache.HasPendingSearchDeleteButtonUpdate;

		internal static bool HasSuppressedSearchDeleteButton(AutoSuggestBox searchBox) =>
			s_templateCaches.TryGetValue(searchBox, out var cache) &&
			(cache.SuppressedDeleteButton?.TryGetTarget(out _) == true ||
				cache.DeleteButtonColumn?.TryGetTarget(out _) == true);

		static void UpdateDeleteButton(FrameworkElement element, TextBoxTemplateCache? cache = null)
		{
			// Reentrant mappings must apply their native state before their app mappings run.
			// Stop an older update when a native write has already triggered a newer pass.
			var version = cache is null ? 0 : ++cache.SearchDeleteButtonUpdateVersion;
			var deleteButton = element.GetDescendantByName<Button>(DeleteButtonElementName);
			if (cache is not null && cache.SuppressedDeleteButton is { } previousButton &&
				(!previousButton.TryGetTarget(out var previous) || previous != deleteButton))
			{
				ReleaseDeleteButton(cache, version);
				if (version != cache.SearchDeleteButtonUpdateVersion)
					return;
			}

			if (deleteButton is null)
			{
				if (cache is not null)
					ReleaseDeleteButtonColumn(cache);
				return;
			}

			var enabled = GetIsDeleteButtonEnabled(element);
			var grid = deleteButton.Parent as Grid;
			var columns = grid?.ColumnDefinitions;
			var index = columns is { Count: > 1 } ? Grid.GetColumn(deleteButton) : -1;
			if (cache is null)
			{
				// Preserve the native TextBox behavior used by Entry.
				if (columns is not null && index >= 0 && index < columns.Count)
				{
					columns[index].Width = enabled ? new(1, UI.Xaml.GridUnitType.Auto) : new(0);
					deleteButton.IsEnabled = enabled;
				}

				return;
			}

			var column = !enabled && grid is not null && columns is not null && index >= 0 && index < columns.Count &&
				IsDedicatedDeleteButtonColumn(grid, deleteButton, index) ? columns[index] : null;
			if (cache.DeleteButtonColumn is { } tracked &&
				(!tracked.TryGetTarget(out var previousColumn) || previousColumn != column))
			{
				ReleaseDeleteButtonColumn(cache);
				if (version != cache.SearchDeleteButtonUpdateVersion)
					return;
			}

			if (column is not null)
			{
				cache.DeleteButtonColumn ??= new(column);
				if (!s_deleteButtonColumns.TryGetValue(column, out var state) || !state.OwnsWidth(column))
				{
					var property = ColumnDefinition.WidthProperty;
					var localValue = column.ReadLocalValue(property);
					var binding = (localValue as BindingExpression)?.ParentBinding;
					s_deleteButtonColumns.Remove(column);
					state = new DeleteButtonColumnState(localValue, binding);
					s_deleteButtonColumns.Add(column, state);
					if (binding is not null)
					{
						column.ClearValue(property);
						if (version != cache.SearchDeleteButtonUpdateVersion)
							return;

						localValue = column.ReadLocalValue(property);
						if (localValue != DependencyProperty.UnsetValue)
						{
							s_deleteButtonColumns.Remove(column);
							state = new DeleteButtonColumnState(localValue, (localValue as BindingExpression)?.ParentBinding);
							s_deleteButtonColumns.Add(column, state);
						}
					}
				}

				if (!state.Applied)
				{
					state.Applied = true;
					var binding = state.Binding;
					state.Binding = null;
					state.AppliedBinding = binding is not null;
					if (binding is not null)
						SetSuppressedBinding(column, ColumnDefinition.WidthProperty, new UI.Xaml.GridLength(0), binding);
					else
						column.Width = new UI.Xaml.GridLength(0);
				}
			}

			if (version != cache.SearchDeleteButtonUpdateVersion)
				return;

			if (enabled)
			{
				ReleaseDeleteButton(cache, version);
			}
			else
			{
				cache.SuppressedDeleteButton ??= new(deleteButton);
				var state = s_searchDeleteButtons.GetOrCreateValue(deleteButton);
				SuppressButtonProperty(deleteButton, Control.IsEnabledProperty, false, ref state.IsEnabled, cache, version);
				if (version != cache.SearchDeleteButtonUpdateVersion)
					return;

				SuppressButtonProperty(deleteButton, UIElement.VisibilityProperty, UI.Xaml.Visibility.Collapsed, ref state.Visibility, cache, version);
			}
		}

		static void ReleaseDeleteButton(TextBoxTemplateCache cache, int version)
		{
			if (cache.SuppressedDeleteButton?.TryGetTarget(out var button) == true &&
				s_searchDeleteButtons.TryGetValue(button, out var state))
			{
				RestoreButtonProperty(button, Control.IsEnabledProperty, ref state.IsEnabled);
				if (version != cache.SearchDeleteButtonUpdateVersion)
					return;

				RestoreButtonProperty(button, UIElement.VisibilityProperty, ref state.Visibility);
				if (version != cache.SearchDeleteButtonUpdateVersion)
					return;

				s_searchDeleteButtons.Remove(button);
			}

			cache.SuppressedDeleteButton = null;
		}

		static void RestoreButtonProperty(Button button, DependencyProperty property, ref ButtonPropertyState? saved)
		{
			if (saved is { } original)
			{
				// A nested update can now recapture this property without losing the other snapshot.
				saved = null;
				if (original.OwnsValue(button, property))
					original.Restore(button, property);
			}
		}

		static object ReadEffectiveButtonValue(Button button, DependencyProperty property) =>
			property == Control.IsEnabledProperty ? (object)button.IsEnabled : button.Visibility;

		static void SuppressButtonProperty(Button button, DependencyProperty property, object value,
			ref ButtonPropertyState? saved, TextBoxTemplateCache cache, int version)
		{
			if (saved is { } original && original.OwnsValue(button, property) && object.Equals(original.AppliedValue, value))
				return;

			if (saved is not { } snapshot || !snapshot.OwnsValue(button, property))
			{
				snapshot = ButtonPropertyState.Capture(button, property);
				saved = snapshot;
				if (snapshot.Binding is { } originalBinding)
				{
					var previousClearVersion = cache.ButtonBindingClearVersion;
					var valueBeforeClear = ReadEffectiveButtonValue(button, property);
					ButtonPropertyState? callbackValue = null;
					var clearNotifications = 0;
					object? callbackEffectiveValue = null;
					// WinUI can finish clearing the expression after a nested callback has written a local value.
					var token = button.RegisterPropertyChangedCallback(property, (_, _) =>
					{
						if (version != cache.SearchDeleteButtonUpdateVersion)
							return;

						clearNotifications++;
						var candidate = ButtonPropertyState.Capture(button, property, originalBinding);
						if (clearNotifications > 1)
							callbackEffectiveValue = candidate.Binding is null ? ReadEffectiveButtonValue(button, property) : null;
						if (candidate.IsEffectiveLocalValue(button, property))
							callbackValue = candidate;
					});
					cache.ButtonBindingClearVersion = version;
					try
					{
						button.ClearValue(property);
					}
					finally
					{
						cache.ButtonBindingClearVersion = previousClearVersion;
						button.UnregisterPropertyChangedCallback(property, token);
					}

					if (version != cache.SearchDeleteButtonUpdateVersion)
						return;

					// Clearing a binding can synchronously install a new value source.
					var replacement = ButtonPropertyState.Capture(button, property, originalBinding);
					if (!IsUnsetValue(replacement.LocalValue) || replacement.Binding is not null)
						snapshot = replacement;
					// The clear notification can expose the effective fallback as a local value.
					// Only keep a transient write if it differs from the fallback after the clear.
					else if (callbackValue is { } captured && !captured.IsEffectiveLocalValue(button, property))
						snapshot = captured;
					// Repeated notifications of the fallback do not replace the original binding.
					// If a callback writes back the pre-clear value, WinUI can retain it as the
					// effective value while still removing the outgoing local binding expression.
					else if (object.Equals(callbackEffectiveValue, valueBeforeClear))
						snapshot = replacement with { LocalValue = valueBeforeClear };
				}
			}

			var applied = snapshot with { AppliedValue = value, AppliedBinding = snapshot.Binding is not null };
			saved = applied;
			if (snapshot.Binding is { } binding)
			{
				try
				{
					SetSuppressedBinding(button, property, value, binding);
				}
				finally
				{
					// The installed binding now owns the original; do not keep a second reference.
					if (saved is { } current && current.Equals(applied))
						saved = current with { Binding = null };
				}
			}
			else if (value is UI.Xaml.Visibility visibility)
				button.Visibility = visibility;
			else
				button.SetValue(property, value);
		}

		static bool IsDedicatedDeleteButtonColumn(Grid grid, Button deleteButton, int index)
		{
			if (Grid.GetColumnSpan(deleteButton) != 1)
				return false;

			var columnCount = grid.ColumnDefinitions.Count;
			// WinUI's spanning background and placeholder can share a dedicated button column,
			// but a spanning editor needs the space in every column it occupies.
			var childCount = VisualTreeHelper.GetChildrenCount(grid);
			for (int i = 0; i < childCount; i++)
			{
				if (VisualTreeHelper.GetChild(grid, i) is not FrameworkElement child || child == deleteButton)
					continue;

				var first = Math.Min(Grid.GetColumn(child), columnCount - 1);
				var span = Math.Min(Grid.GetColumnSpan(child), columnCount - first);
				if (index >= first && index < first + span &&
					(span == 1 || child.Name == ContentElementName || GetContentElement(child) is not null))
					return false;
			}

			return true;
		}

		static void ReleaseDeleteButtonColumn(TextBoxTemplateCache cache)
		{
			var tracked = cache.DeleteButtonColumn;
			cache.DeleteButtonColumn = null;
			if (tracked is null || !tracked.TryGetTarget(out var column) ||
				!s_deleteButtonColumns.TryGetValue(column, out var state))
				return;

			s_deleteButtonColumns.Remove(column);
			if (!state.OwnsWidth(column))
				return;

			var property = ColumnDefinition.WidthProperty;
			var binding = GetSuppressedBinding((column.ReadLocalValue(property) as BindingExpression)?.ParentBinding) ?? state.Binding;
			if (binding is not null)
				BindingOperations.SetBinding(column, property, binding);
			else if (state.LocalValue is UI.Xaml.GridLength width)
				column.Width = width;
			else
				column.ClearValue(property);
		}
	}
}