using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Microsoft.Maui.Platform
{
	public static class CheckBoxExtensions
	{
		public static void UpdateIsChecked(this CheckBox platformCheckBox, ICheckBox check)
		{
			platformCheckBox.IsChecked = check is ICheckBox2 checkBox2 ? checkBox2.IsChecked : check.IsChecked;
		}

		public static void UpdateForeground(this CheckBox platformCheckBox, ICheckBox check)
		{
			var tintBrush = check.Foreground?.ToPlatform();

			if (tintBrush == null)
			{
				platformCheckBox.Resources.RemoveKeys(_tintColorResourceKeys);
				platformCheckBox.Foreground = null;
			}
			else
			{
				platformCheckBox.Resources.SetValueForAllKey(_tintColorResourceKeys, tintBrush);
				platformCheckBox.Foreground = tintBrush;
			}

			UpdateIndeterminateFill(platformCheckBox.Resources, tintBrush);
			platformCheckBox.RefreshThemeResources();
		}

		static readonly ConditionalWeakTable<ResourceDictionary, IndeterminateFillOverrides> s_indeterminateFillOverrides = new();

		static void UpdateIndeterminateFill(ResourceDictionary resources, Brush? brush)
		{
			if (!s_indeterminateFillOverrides.TryGetValue(resources, out var overrides))
			{
				if (brush is null)
					return;

				overrides = new IndeterminateFillOverrides();
				s_indeterminateFillOverrides.Add(resources, overrides);
			}

			// Lookup can include merged dictionaries; capture only direct entries.
			var current = new Dictionary<string, object?>();
			foreach (var entry in resources)
			{
				foreach (var key in s_indeterminateFillKeys)
				{
					if (key.Equals(entry.Key))
						current.Add(key, entry.Value);
				}
			}

			foreach (var key in s_indeterminateFillKeys)
			{
				var hasValue = current.TryGetValue(key, out var value);
				var wasOverridden = overrides.Brush is not null && hasValue && ReferenceEquals(overrides.Brush, value);
				if (brush is not null)
				{
					if (!wasOverridden)
					{
						if (hasValue)
							overrides.Originals[key] = value;
						else
							overrides.Originals.Remove(key);
					}

					resources[key] = brush;
				}
				else if (wasOverridden)
				{
					if (overrides.Originals.TryGetValue(key, out var original))
						resources[key] = original;
					else
						resources.Remove(key);
				}
			}

			overrides.Brush = brush;
			if (brush is null)
				s_indeterminateFillOverrides.Remove(resources);
		}

		sealed class IndeterminateFillOverrides
		{
			public Dictionary<string, object?> Originals { get; } = new();
			public Brush? Brush { get; set; }
		}

		static readonly string[] s_indeterminateFillKeys =
		{
			"CheckBoxCheckBackgroundFillIndeterminate",
			"CheckBoxCheckBackgroundFillIndeterminatePointerOver",
			"CheckBoxCheckBackgroundFillIndeterminatePressed",
			"CheckBoxCheckBackgroundFillIndeterminateDisabled",
		};

		// ResourceKeys controlling the stroke and checked fill color of the CheckBox.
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
	}
}