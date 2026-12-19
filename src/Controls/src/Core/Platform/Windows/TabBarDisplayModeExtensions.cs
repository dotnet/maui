using System.Collections.Generic;
using Microsoft.Maui.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WBinding = Microsoft.UI.Xaml.Data.Binding;
using WBrush = Microsoft.UI.Xaml.Media.Brush;
using WBrushMappingMode = Microsoft.UI.Xaml.Media.BrushMappingMode;
using WColor = Windows.UI.Color;
using WGradientStop = Microsoft.UI.Xaml.Media.GradientStop;
using WGrid = Microsoft.UI.Xaml.Controls.Grid;
using WPoint = Windows.Foundation.Point;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;
using WMatrix = Microsoft.UI.Xaml.Media.Matrix;
using WMatrixTransform = Microsoft.UI.Xaml.Media.MatrixTransform;
using WTransform = Microsoft.UI.Xaml.Media.Transform;

namespace Microsoft.Maui.Controls.Platform
{
	internal static class TabBarDisplayModeExtensions
	{
		const int SidebarIndicatorIndex = 7;
		internal const int TopSelectedTextStart = 7;
		internal const int TopIndicatorIndex = 11;

		static readonly string[] s_sidebarForegroundKeys =
		[
			"NavigationViewItemForeground", "NavigationViewItemForegroundPointerOver", "NavigationViewItemForegroundPressed",
			"NavigationViewItemForegroundSelected", "NavigationViewItemForegroundSelectedPointerOver", "NavigationViewItemForegroundSelectedPressed",
			"NavigationViewItemForegroundDisabled", "NavigationViewSelectionIndicatorForeground"
		];

		static readonly string[] s_topForegroundKeys =
		[
			"TopNavigationViewItemForeground", "TopNavigationViewItemForegroundPointerOver", "TopNavigationViewItemForegroundPressed",
			"NavigationViewItemForeground", "NavigationViewItemForegroundPointerOver", "NavigationViewItemForegroundPressed",
			"TopNavigationViewItemForegroundDisabled", "TopNavigationViewItemForegroundSelected",
			"TopNavigationViewItemForegroundSelectedPointerOver", "TopNavigationViewItemForegroundSelectedPressed",
			"TopNavigationViewItemForegroundSelectedDisabled", "NavigationViewSelectionIndicatorForeground"
		];

		internal static (object? Value, WColor? Color, double? Opacity)[] CaptureTopTextResources(FrameworkElement area)
		{
			var values = new (object? Value, WColor? Color, double? Opacity)[TopIndicatorIndex];
			System.Array.Fill(values, (DependencyProperty.UnsetValue, null, null));
			foreach (var entry in area.Resources)
			{
				int index = System.Array.IndexOf(s_topForegroundKeys, entry.Key as string);
				if (index >= 0 && index < values.Length)
					values[index] = (entry.Value, (entry.Value as WSolidColorBrush)?.Color, (entry.Value as WBrush)?.Opacity);
			}
			return values;
		}

		internal static Dictionary<string, object?>? GetChangedTopTextResources(FrameworkElement area,
			(object? Value, WColor? Color, double? Opacity)[] before,
			(object? Value, WColor? Color, double? Opacity)[]? original)
		{
			var after = CaptureTopTextResources(area);
			Dictionary<string, object?>? changes = null;
			for (int i = 0; i < before.Length; i++)
			{
				string key = s_topForegroundKeys[i];
				if (!ReferenceEquals(before[i].Value, after[i].Value) ||
					before[i].Color != after[i].Color || before[i].Opacity != after[i].Opacity)
					(changes ??= new())[key] = after[i].Value;
				else if (original is not null)
				{
					var saved = original[i];
					if (saved.Color != (saved.Value as WSolidColorBrush)?.Color ||
						saved.Opacity != (saved.Value as WBrush)?.Opacity)
						(changes ??= new())[key] = saved.Value;
				}
				if (original is not null && !ReferenceEquals(original[i].Value, after[i].Value) &&
					(ReferenceEquals(before[i].Value, after[i].Value) || !ReferenceEquals(original[i].Value, DependencyProperty.UnsetValue)))
					SetTopTextResource(area, key, original[i].Value);
			}
			return changes;
		}

		internal static void RestoreTopTextResources(FrameworkElement area, Dictionary<string, object?> resources)
		{
			foreach (var (key, value) in resources)
				SetTopTextResource(area, key, value);
			area.RefreshThemeResources();
		}

		static void SetTopTextResource(FrameworkElement area, string key, object? value)
		{
			if (ReferenceEquals(value, DependencyProperty.UnsetValue))
			{
				bool removed = area.Resources.Remove(key);
				bool local = false;
				foreach (var entry in area.Resources)
				{
					if (Equals(entry.Key, key))
						local = true;
				}
				AdaptiveTabDiagnostics.Write($"TXT.Remove {key} removed={removed} containsKey={area.Resources.ContainsKey(key)} localEntry={local} merged={area.Resources.MergedDictionaries.Count} themes={area.Resources.ThemeDictionaries.Count}");
			}
			else
			{
				AdaptiveTabDiagnostics.Write($"TXT.Set {key}");
				area.Resources[key] = value;
			}
		}

		internal static void SetTopForegroundResource(FrameworkElement area, int index, WBrush? value) =>
			SetTopTextResource(area, s_topForegroundKeys[index], value ?? DependencyProperty.UnsetValue);

		internal static NavigationViewPaneDisplayMode GetTabPaneDisplayMode(TabBarDisplayMode mode, double width, bool visible = true) =>
			!visible ? NavigationViewPaneDisplayMode.LeftMinimal :
			mode == TabBarDisplayMode.Sidebar || (mode == TabBarDisplayMode.Automatic && width >= 840)
				? NavigationViewPaneDisplayMode.Left
				: NavigationViewPaneDisplayMode.Top;

		internal static void UpdateTabSidebarBackground(this MauiNavigationView navigationView, Paint? background,
			SidebarAppearanceSnapshot? appearance)
		{
			if (navigationView.PaneDisplayMode != NavigationViewPaneDisplayMode.Left ||
				navigationView.PaneContentGrid is not { } pane)
				return;

			if (appearance?.IsFor(pane) == true)
				appearance.UpdateBackground(background);
			else
				navigationView.UpdatePaneBackground(background);
		}

		internal static void UpdateTabSidebarForeground(this MauiNavigationView navigationView,
			Paint? selectedText, Paint? unselectedText, Paint? indicator, Paint? disabledText = null,
			bool updateSelected = true, bool updateUnselected = true, bool updateIndicator = true,
			SidebarAppearanceSnapshot? appearance = null)
		{
			if (navigationView.PaneDisplayMode != NavigationViewPaneDisplayMode.Left ||
				navigationView.PaneContentGrid is not { } pane)
				return;

			var snapshot = appearance?.IsFor(pane) == true ? appearance : null;
			if (updateUnselected)
			{
				for (int i = 0; i < 3; i++)
					SetBrush(i, unselectedText);
				SetBrush(6, disabledText ?? unselectedText);
			}
			if (updateSelected)
			{
				for (int i = 3; i < 6; i++)
					SetBrush(i, selectedText);
			}
			if (updateIndicator)
				SetBrush(SidebarIndicatorIndex, indicator);
			pane.RefreshThemeResources();

			void SetBrush(int index, Paint? paint)
			{
				if (snapshot is not null)
					snapshot.UpdateForeground(index, paint);
				else if (paint is null)
					pane.Resources.Remove(s_sidebarForegroundKeys[index]);
				else
					pane.Resources[s_sidebarForegroundKeys[index]] = paint.ToPlatform();
			}
		}

		internal readonly struct LocalValueSnapshot(FrameworkElement target, DependencyProperty property)
		{
			readonly object? _value = target.ReadLocalValue(property);
			readonly WBinding? _binding = target.GetBindingExpression(property)?.ParentBinding;

			internal bool WasBound => _binding is not null;
			internal bool WasUnset => ReferenceEquals(_value, DependencyProperty.UnsetValue);

			internal void Restore(FrameworkElement target, DependencyProperty property)
			{
				if (target.GetBindingExpression(property)?.ParentBinding is { } current &&
					!ReferenceEquals(current, _binding))
					return;
				if (_binding is not null)
					target.SetBinding(property, _binding);
				else if (ReferenceEquals(_value, DependencyProperty.UnsetValue))
					target.ClearValue(property);
				else
					target.SetValue(property, _value);
			}
		}

		internal sealed class PaneSnapshot(MauiNavigationView view, bool restoreLocalMode = true)
		{
			readonly LocalValueSnapshot _mode = new(view, NavigationView.PaneDisplayModeProperty);
			LocalValueSnapshot _toggle = new(view, NavigationView.IsPaneToggleButtonVisibleProperty);
			readonly LocalValueSnapshot _open = new(view, NavigationView.IsPaneOpenProperty);
			bool _overrodeToggle;

			internal void RestoreMode()
			{
				AdaptiveTabDiagnostics.Write($"PANE.RestoreMode restoreLocal={restoreLocalMode} wasBound={_mode.WasBound} before={view.PaneDisplayMode} {AdaptiveTabDiagnostics.Describe(view, NavigationView.PaneDisplayModeProperty)}");
				if (restoreLocalMode)
				{
					_mode.Restore(view, NavigationView.PaneDisplayModeProperty);
					AdaptiveTabDiagnostics.Write($"PANE.Restored after={view.PaneDisplayMode} pin={view.PinPaneDisplayModeTo} {AdaptiveTabDiagnostics.Describe(view, NavigationView.PaneDisplayModeProperty)}");
				}
				else
					view.PaneDisplayMode = NavigationViewPaneDisplayMode.Top;
			}

			internal void HideToggle()
			{
				var property = NavigationView.IsPaneToggleButtonVisibleProperty;
				if (view.GetBindingExpression(property) is not null)
					_toggle = new(view, property);

				_overrodeToggle = true;
				view.IsPaneToggleButtonVisible = false;
			}

			internal void RestoreToggle()
			{
				var property = NavigationView.IsPaneToggleButtonVisibleProperty;
				if (!_overrodeToggle || Equals(view.ReadLocalValue(property), false) ||
					(!view.IsPaneToggleButtonVisible && view.GetBindingExpression(property) is not null))
					_toggle.Restore(view, property);
			}

			internal void RestoreOpen(bool closeForNavigation = false)
			{
				if (closeForNavigation && !_open.WasBound && !_open.WasUnset &&
					view.GetBindingExpression(NavigationView.IsPaneOpenProperty) is null)
					view.IsPaneOpen = false;
				else
					_open.Restore(view, NavigationView.IsPaneOpenProperty);
			}
		}

		internal readonly struct AppliedValue(object? value)
		{
			readonly object? _value = value;
			readonly double? _opacity = (value as WBrush)?.Opacity;
			readonly object? _transform = CaptureTransform((value as WBrush)?.Transform);
			readonly object? _relativeTransform = CaptureTransform((value as WBrush)?.RelativeTransform);
			readonly WColor? _color = (value as WSolidColorBrush)?.Color;
			readonly Microsoft.UI.Xaml.Media.GradientSpreadMethod? _spreadMethod = GetSpreadMethod(value);
			readonly (double Offset, WColor Color)[]? _gradientStops = CaptureGradientStops(value);
			readonly (WPoint Start, WPoint End, double RadiusX, double RadiusY, WBrushMappingMode MappingMode)? _gradientGeometry =
				GetGradientGeometry(value);

			internal bool Matches(object? current) =>
				ReferenceEquals(_value, current) && _opacity == (current as WBrush)?.Opacity &&
				TransformMatches(_transform, (current as WBrush)?.Transform) &&
				TransformMatches(_relativeTransform, (current as WBrush)?.RelativeTransform) &&
				_color == (current as WSolidColorBrush)?.Color &&
				_spreadMethod == GetSpreadMethod(current) &&
				System.Nullable.Equals(_gradientGeometry, GetGradientGeometry(current)) && GradientStopsMatch(current);

			internal string Explain(object? current) =>
				$"ref={ReferenceEquals(_value, current)} op={_opacity}/{(current as WBrush)?.Opacity} " +
				$"tr={TransformMatches(_transform, (current as WBrush)?.Transform)} rtr={TransformMatches(_relativeTransform, (current as WBrush)?.RelativeTransform)} " +
				$"col={_color == (current as WSolidColorBrush)?.Color} spread={_spreadMethod == GetSpreadMethod(current)} " +
				$"geo={System.Nullable.Equals(_gradientGeometry, GetGradientGeometry(current))} stops={GradientStopsMatch(current)}";

			// A brush's default transforms are native MatrixTransforms that get a new managed wrapper on
			// every read, so compare matrix transforms by value. This still detects in-place matrix edits.
			static object? CaptureTransform(WTransform? transform) =>
				transform is WMatrixTransform matrix ? matrix.Matrix : transform;

			static bool TransformMatches(object? captured, WTransform? current) =>
				captured is WMatrix matrix
					? current is WMatrixTransform currentMatrix && currentMatrix.Matrix.Equals(matrix)
					: ReferenceEquals(captured, current);

			static Microsoft.UI.Xaml.Media.GradientSpreadMethod? GetSpreadMethod(object? value) => value switch
			{
				Microsoft.UI.Xaml.Media.LinearGradientBrush linear => linear.SpreadMethod,
				Microsoft.UI.Xaml.Media.RadialGradientBrush radial => radial.SpreadMethod,
				_ => null,
			};

			static (WPoint Start, WPoint End, double RadiusX, double RadiusY, WBrushMappingMode MappingMode)? GetGradientGeometry(object? value) => value switch
			{
				Microsoft.UI.Xaml.Media.LinearGradientBrush linear =>
					(linear.StartPoint, linear.EndPoint, 0, 0, linear.MappingMode),
				Microsoft.UI.Xaml.Media.RadialGradientBrush radial =>
					(radial.Center, radial.GradientOrigin, radial.RadiusX, radial.RadiusY, radial.MappingMode),
				_ => null,
			};

			static IList<WGradientStop>? GetGradientStops(object? value) => value switch
			{
				Microsoft.UI.Xaml.Media.LinearGradientBrush linear => linear.GradientStops,
				Microsoft.UI.Xaml.Media.RadialGradientBrush radial => radial.GradientStops,
				_ => null,
			};

			static (double Offset, WColor Color)[]? CaptureGradientStops(object? value)
			{
				if (GetGradientStops(value) is not { } stops)
					return null;

				var result = new (double, WColor)[stops.Count];
				for (int i = 0; i < result.Length; i++)
				{
					var stop = stops[i];
					result[i] = (stop.Offset, stop.Color);
				}
				return result;
			}

			bool GradientStopsMatch(object? current)
			{
				var stops = GetGradientStops(current);
				if (_gradientStops is not { } saved)
					return stops is null;
				if (stops is null || saved.Length != stops.Count)
					return false;

				for (int i = 0; i < saved.Length; i++)
				{
					var stop = stops[i];
					if (saved[i] != (stop.Offset, stop.Color))
						return false;
				}
				return true;
			}
		}

		internal sealed class BackgroundSnapshot(FrameworkElement target, DependencyProperty property)
		{
			object? _localBackground = target.ReadLocalValue(property);
			WBinding? _backgroundBinding = target.GetBindingExpression(property)?.ParentBinding;
			AppliedValue _appliedValue;
			bool _hasAppliedValue;

			void PreserveLiveValue()
			{
				var current = target.ReadLocalValue(property);
				var binding = target.GetBindingExpression(property)?.ParentBinding;
				if (!_hasAppliedValue || !_appliedValue.Matches(current) || binding is not null)
				{
					_localBackground = current;
					_backgroundBinding = binding;
				}
			}

			internal void SetOverride(WBrush? value)
			{
				PreserveLiveValue();
				AdaptiveTabDiagnostics.Write($"BG.SetOverride {AdaptiveTabDiagnostics.Describe(target, property)} savedBinding={_backgroundBinding is not null} value#{(value is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value))}");
				// Background changes can synchronously exit Sidebar and restore the snapshot.
				_appliedValue = new((object?)value ?? DependencyProperty.UnsetValue);
				_hasAppliedValue = true;
				target.UpdateProperty(property, value);
			}

			internal bool HasOverride => _hasAppliedValue;

			internal void Restore(bool force = false)
			{
				bool wasApplied = _hasAppliedValue;
				_hasAppliedValue = false;
				AdaptiveTabDiagnostics.Write($"BG.Restore force={force} wasApplied={wasApplied} matches={_appliedValue.Matches(target.ReadLocalValue(property))} [{_appliedValue.Explain(target.ReadLocalValue(property))}] {AdaptiveTabDiagnostics.Describe(target, property)} savedBinding={_backgroundBinding is not null} sameBinding={ReferenceEquals(target.GetBindingExpression(property)?.ParentBinding, _backgroundBinding)}");
				if (!force && ((wasApplied && !_appliedValue.Matches(target.ReadLocalValue(property))) ||
					(target.GetBindingExpression(property)?.ParentBinding is { } current &&
						!ReferenceEquals(current, _backgroundBinding))))
					return;

				if (_backgroundBinding is not null)
					target.SetBinding(property, _backgroundBinding);
				else if (ReferenceEquals(_localBackground, DependencyProperty.UnsetValue))
					target.ClearValue(property);
				else
					target.SetValue(property, _localBackground);
			}
		}

		internal sealed class ForegroundSnapshot
		{
			readonly FrameworkElement _target;
			readonly string[] _keys;
			readonly Dictionary<string, object?> _resources = new();
			AppliedValue[]? _appliedResources;
			int _appliedMask;
			int _liveMappingMask;

			internal ForegroundSnapshot(FrameworkElement target, bool top = false)
			{
				_target = target;
				_keys = top ? s_topForegroundKeys : s_sidebarForegroundKeys;
				foreach (var entry in target.Resources)
				{
					if (entry.Key is string key && System.Array.IndexOf(_keys, key) >= 0)
						_resources.Add(key, entry.Value);
				}
			}

			internal void RecordAppliedValues()
			{
				var applied = _appliedResources ??= new AppliedValue[_keys.Length];
				for (int i = 0; i < applied.Length; i++)
				{
					applied[i] = new(GetResource(_keys[i]));
					_appliedMask |= 1 << i;
				}
			}

			internal void SetReplayedResource(int index, WBrush brush)
			{
				// A native notification can restore the snapshot before the write returns.
				(_appliedResources ??= new AppliedValue[_keys.Length])[index] = new(brush);
				_appliedMask |= 1 << index;
				_liveMappingMask &= ~(1 << index);
				try
				{
					_target.Resources[_keys[index]] = brush;
				}
				catch (System.Exception ex)
				{
					string Try(System.Action action)
					{
						try { action(); return "ok"; }
						catch (System.Exception e) { return $"0x{e.HResult:X8}"; }
					}
					var resources = _target.Resources;
					var key = _keys[index];
					bool hadKey = false;
					object? oldValue = null;
					foreach (var entry in resources)
					{
						if (Equals(entry.Key, key)) { hadKey = true; oldValue = entry.Value; }
					}
					AdaptiveTabDiagnostics.Write($"FG.Experiments hadKey={hadKey} oldSame={ReferenceEquals(oldValue, brush)} old={oldValue?.GetType().Name} " +
						$"freshSameKey={Try(() => resources[key] = new WSolidColorBrush(Microsoft.UI.Colors.Red))} " +
						$"sameBrushOtherKey={Try(() => resources["MauiDiagProbeKey"] = brush)} " +
						$"freshOtherKey={Try(() => resources["MauiDiagProbeKey2"] = new WSolidColorBrush(Microsoft.UI.Colors.Red))} " +
						$"removeThenInsert={Try(() => { resources.Remove(key); resources[key] = brush; })} " +
						$"retry={Try(() => resources[key] = brush)}");
					resources.Remove("MauiDiagProbeKey");
					resources.Remove("MauiDiagProbeKey2");
					AdaptiveTabDiagnostics.Write($"FG.SetReplayedResource THREW 0x{ex.HResult:X8} key={_keys[index]} target={_target.GetType().Name} loaded={_target.IsLoaded} count={_target.Resources.Count} brush#{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(brush)} inTree={_target.XamlRoot is not null}");
					throw;
				}
			}

			internal void MarkLiveResourceMapping(int index) => _liveMappingMask |= 1 << index;

			internal bool ReleaseReplayedResource(int index)
			{
				int bit = 1 << index;
				if ((_appliedMask & bit) == 0 || (_liveMappingMask & bit) != 0 || _appliedResources is not { } applied)
					return false;

				string key = _keys[index];
				bool ownsValue = applied[index].Matches(GetResource(key));
				_appliedMask &= ~bit;
				applied[index] = default;
				if (ownsValue)
					RestoreResource(key);
				return true;
			}

			object? GetResource(string key)
			{
				// Lookup also searches merged dictionaries. Only track entries we can restore locally.
				foreach (var entry in _target.Resources)
				{
					if (Equals(entry.Key, key))
						return entry.Value;
				}

				return DependencyProperty.UnsetValue;
			}

			internal void PreserveLiveValues()
			{
				if (_appliedResources is not { } applied)
					return;

				for (int i = 0; i < _keys.Length; i++)
				{
					if ((_appliedMask & (1 << i)) == 0)
						continue;

					string key = _keys[i];
					var current = GetResource(key);
					if (applied[i].Matches(current))
						continue;

					CaptureResource(key, current);
				}
			}

			internal void SetOverride(int index, object? value)
			{
				int bit = 1 << index;
				if (value is null)
				{
					RestoreValue(index);
					_appliedMask &= ~bit;
					if (_appliedResources is { } applied)
						applied[index] = default;
					return;
				}

				string key = _keys[index];
				var current = GetResource(key);
				var overrides = _appliedResources ??= new AppliedValue[_keys.Length];
				if ((_appliedMask & bit) == 0 || !overrides[index].Matches(current))
					CaptureResource(key, current);

				_target.Resources[key] = value;
				overrides[index] = new(GetResource(key));
				_appliedMask |= bit;
			}

			void CaptureResource(string key, object? value)
			{
				if (ReferenceEquals(value, DependencyProperty.UnsetValue))
					_resources.Remove(key);
				else
					_resources[key] = value;
			}

			void RestoreValue(int index)
			{
				string key = _keys[index];
				if ((_appliedMask & (1 << index)) == 0 ||
					_appliedResources is not { } applied || !applied[index].Matches(GetResource(key)))
					return;

				RestoreResource(key);
			}

			void RestoreResource(string key)
			{
				if (_resources.TryGetValue(key, out var resource))
					_target.Resources[key] = resource;
				else
					_target.Resources.Remove(key);
			}

			internal void Restore()
			{
				for (int i = 0; i < _keys.Length; i++)
					RestoreValue(i);
				_target.RefreshThemeResources();
			}
		}

		internal sealed class SidebarAppearanceSnapshot
		{
			readonly WGrid _pane;
			readonly BackgroundSnapshot _background;
			readonly ForegroundSnapshot _foreground;
			int _revision;

			internal SidebarAppearanceSnapshot(WGrid pane)
			{
				_pane = pane;
				_background = new(pane, WGrid.BackgroundProperty);
				_foreground = new(pane);
			}

			internal bool IsFor(WGrid pane) => ReferenceEquals(_pane, pane);

			internal void UpdateBackground(Paint? background)
			{
				_revision++;
				if (background?.ToPlatform() is { } brush)
				{
					ControlExtensions.BackgroundImageRequests.Begin(_pane);
					_background.SetOverride(brush);
				}
				else
					RestoreBackground();
			}

			internal void UpdateForeground(int index, Paint? paint)
			{
				_revision++;
				_foreground.SetOverride(index, paint?.ToPlatform());
			}

			internal bool Restore()
			{
				int revision = _revision;
				RestoreBackground();
				if (revision != _revision)
					return false;
				_foreground.Restore();
				return revision == _revision;
			}

			void RestoreBackground()
			{
				if (!_background.HasOverride)
					return;

				ControlExtensions.BackgroundImageRequests.Begin(_pane);
				_background.Restore();
			}
		}
	}
}
