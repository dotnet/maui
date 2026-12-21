using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;

namespace Microsoft.Maui.Platform
{
	public static class CheckBoxExtensions
	{
		public static void UpdateIsChecked(this CheckBox platformCheckBox, ICheckBox check)
		{
			platformCheckBox.IsChecked = check.IsChecked;
		}

		public static void UpdateForeground(this CheckBox platformCheckBox, ICheckBox check)
		{
			var tintBrush = check.Foreground?.ToPlatform();

			if (tintBrush is null)
			{
				platformCheckBox.Resources.RemoveKeys(_tintColorResourceKeys);
			}
			else
			{
				platformCheckBox.Resources.SetValueForAllKey(_tintColorResourceKeys, tintBrush);
			}

			// The unchecked content presenter binds to Foreground; only set the legacy tint without content.
			if (platformCheckBox.Content is null)
			{
				platformCheckBox.Foreground = tintBrush;
			}

			platformCheckBox.RefreshThemeResources();
		}

		static readonly ConditionalWeakTable<CheckBox, StateBrushOverride> s_backgroundOverrides = new();

		internal static void UpdateBackgroundStateResources(this CheckBox platformCheckBox, Paint? paint)
		{
			var resources = platformCheckBox.Resources;
			s_backgroundOverrides.TryGetValue(platformCheckBox, out var state);
			if (state is not null && (paint is null || !ReferenceEquals(state.Resources, resources)))
			{
				s_backgroundOverrides.Remove(platformCheckBox);
				state.RestoreResources();
				state = null;
			}
			else if (state is null && paint is null)
			{
				return;
			}

			if (paint is not null)
			{
				if (state is null)
				{
					state = new StateBrushOverride(resources);
					s_backgroundOverrides.Add(platformCheckBox, state);
				}

				state.Apply(paint, _backgroundResourceKeys);
			}

			platformCheckBox.RefreshThemeResources();
		}

		static readonly string[] _backgroundResourceKeys =
		{
			"CheckBoxBackgroundUnchecked",
			"CheckBoxBackgroundUncheckedPointerOver",
			"CheckBoxBackgroundUncheckedPressed",
			"CheckBoxBackgroundUncheckedDisabled",
			"CheckBoxBackgroundChecked",
			"CheckBoxBackgroundCheckedPointerOver",
			"CheckBoxBackgroundCheckedPressed",
			"CheckBoxBackgroundCheckedDisabled",
			"CheckBoxBackgroundIndeterminate",
			"CheckBoxBackgroundIndeterminatePointerOver",
			"CheckBoxBackgroundIndeterminatePressed",
			"CheckBoxBackgroundIndeterminateDisabled",
		};

		// ResourceKeys controlling the stroke and the checked fill color of the CheckBox.
		// https://docs.microsoft.com/en-us/windows/winui/api/microsoft.ui.xaml.controls.checkbox?view=winui-3.0#control-style-and-template
		static readonly string[] _tintColorResourceKeys =
		{
			"CheckBoxCheckBackgroundFillChecked",
			"CheckBoxCheckBackgroundFillCheckedPointerOver",
			"CheckBoxCheckBackgroundFillCheckedPressed",
			"CheckBoxCheckBackgroundFillCheckedDisabled",
			"CheckBoxCheckBackgroundStrokeUnchecked",
			"CheckBoxCheckBackgroundStrokeUncheckedPointerOver",
			"CheckBoxCheckBackgroundStrokeUncheckedPressed",
			"CheckBoxCheckBackgroundStrokeUncheckedDisabled",
			"CheckBoxCheckBackgroundStrokeChecked",
			"CheckBoxCheckBackgroundStrokeCheckedPointerOver",
			"CheckBoxCheckBackgroundStrokeCheckedPressed",
			"CheckBoxCheckBackgroundStrokeCheckedDisabled",
			"CheckBoxCheckBackgroundStrokeIndeterminate",
			"CheckBoxCheckBackgroundStrokeIndeterminatePointerOver",
			"CheckBoxCheckBackgroundStrokeIndeterminatePressed",
			"CheckBoxCheckBackgroundStrokeIndeterminateDisabled",
		};

		static readonly string[] TriStateTintColorResourceKeys =
		[
			.. _tintColorResourceKeys,
			"CheckBoxCheckBackgroundFillIndeterminate",
			"CheckBoxCheckBackgroundFillIndeterminatePointerOver",
			"CheckBoxCheckBackgroundFillIndeterminatePressed",
			"CheckBoxCheckBackgroundFillIndeterminateDisabled",
		];

		static readonly ConditionalWeakTable<CheckBox, TriStateTintOverride> s_triStateTints = new();

		internal static void UpdateTriStateCheckBoxForeground(this CheckBox checkBox, Paint? foreground)
		{
			var brush = foreground?.ToPlatform();
			s_triStateTints.TryGetValue(checkBox, out var tint);
			if (tint is null && brush is null)
				return;

			var property = Control.ForegroundProperty;
			var resources = checkBox.Resources;
			if (tint is not null && (brush is null || !ReferenceEquals(tint.Resources, resources)))
			{
				s_triStateTints.Remove(checkBox);
				tint.RestoreResources();
				tint.RestoreForeground(checkBox);
				// Foreground callbacks can install a new override while the old one is being restored.
				if (s_triStateTints.TryGetValue(checkBox, out _))
					return;
				tint = null;
				resources = checkBox.Resources;
			}

			if (brush is not null && foreground is not null)
			{
				if (tint is null)
				{
					tint = new TriStateTintOverride(resources);
					s_triStateTints.Add(checkBox, tint);
				}

				tint.Apply(foreground, TriStateTintColorResourceKeys);
				if (checkBox.Content is null)
				{
					var localForeground = checkBox.ReadLocalValue(property);
					var binding = checkBox.GetBindingExpression(property)?.ParentBinding;
					if (tint.AppliedBrush is null || binding is not null || !ReferenceEquals(localForeground, tint.AppliedBrush))
					{
						tint.OriginalForeground = binding ?? localForeground;
					}

					tint.AppliedBrush = brush;
					checkBox.Foreground = brush;
				}
				else
				{
					tint.RestoreForeground(checkBox);
				}
			}

			checkBox.RefreshThemeResources();
		}

		sealed class TriStateTintOverride(ResourceDictionary resources) : StateBrushOverride(resources)
		{
			public Brush? AppliedBrush { get; set; }
			public object? OriginalForeground { get; set; }

			public void RestoreForeground(CheckBox checkBox)
			{
				var property = Control.ForegroundProperty;
				var applied = AppliedBrush;
				var original = OriginalForeground;
				AppliedBrush = null;
				OriginalForeground = null;
				if (applied is null || checkBox.GetBindingExpression(property) is not null ||
					!ReferenceEquals(checkBox.ReadLocalValue(property), applied))
				{
					return;
				}

				if (original is Binding binding)
				{
					checkBox.SetBinding(property, binding);
				}
				else if (original == DependencyProperty.UnsetValue)
				{
					checkBox.ClearValue(property);
				}
				else
				{
					checkBox.SetValue(property, original);
				}
			}
		}

		class StateBrushOverride(ResourceDictionary resources)
		{
			readonly Dictionary<string, (Brush Applied, bool HadOriginal, object? Original)> _entries = new();

			public ResourceDictionary Resources { get; } = resources;

			public void Apply(Paint paint, string[] keys)
			{
				foreach (var key in keys)
				{
					var hadOriginal = TryGetLocal(key, out var original);
					if (hadOriginal && _entries.TryGetValue(key, out var entry) && ReferenceEquals(original, entry.Applied))
						(hadOriginal, original) = (entry.HadOriginal, entry.Original);

					// WinUI removes dictionary values by object identity. Sharing a brush
					// across keys can remove a different entry and leave the key occupied.
					var applied = paint.ToPlatform()!;
					Resources[key] = applied;
					_entries[key] = (applied, hadOriginal, original);
				}
			}

			public void RestoreResources()
			{
				foreach (var (key, entry) in _entries)
				{
					if (!TryGetLocal(key, out var value) || !ReferenceEquals(value, entry.Applied))
						continue;

					if (entry.HadOriginal)
						Resources[key] = entry.Original;
					else
						Resources.Remove(key);
				}
			}

			bool TryGetLocal(string key, out object? value)
			{
				// Lookup alone can return merged resources; restoring one as a local value would shadow the theme.
				foreach (var entry in Resources)
				{
					if (key.Equals(entry.Key))
					{
						value = entry.Value;
						return true;
					}
				}

				value = null;
				return false;
			}
		}
	}
}