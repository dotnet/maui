#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>Stores the appearance values for a Shell, including colors for background, foreground, tab bar, and title.</summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public class ShellAppearance : IShellAppearanceElement
	{
		Color _backgroundColor;
		Color _disabledColor;
		Color _foregroundColor;
		Color _tabBarBackgroundColor;
		Color _tabBarDisabledColor;
		Color _tabBarForegroundColor;
		Color _tabBarTitleColor;
		Color _tabBarUnselectedColor;
		Color _titleColor;
		Color _unselectedColor;
		Brush _flyoutBackdrop = Brush.Default;
		Brush _background = Brush.Default;
		double _flyoutWidth = -1;
		double _flyoutHeight = -1;
		List<Brush> _backgroundBrushes;

		internal IReadOnlyList<Brush> BackgroundBrushes => _backgroundBrushes;
		internal bool TabBarBackgroundBrushChanged { get; set; }

		/// <summary>Gets the background color of the Shell.</summary>
		public Color BackgroundColor => _backgroundColor;

		/// <summary>Gets the color for disabled items in the Shell.</summary>
		public Color DisabledColor => _disabledColor;

		/// <summary>Gets the foreground color of the Shell.</summary>
		public Color ForegroundColor => _foregroundColor;

		/// <summary>Gets the background color of the tab bar.</summary>
		public Color TabBarBackgroundColor => _tabBarBackgroundColor;

		/// <summary>Gets the color for disabled items in the tab bar.</summary>
		public Color TabBarDisabledColor => _tabBarDisabledColor;

		/// <summary>Gets the foreground color of the tab bar.</summary>
		public Color TabBarForegroundColor => _tabBarForegroundColor;

		/// <summary>Gets the title color of the tab bar.</summary>
		public Color TabBarTitleColor => _tabBarTitleColor;

		/// <summary>Gets the color for unselected items in the tab bar.</summary>
		public Color TabBarUnselectedColor => _tabBarUnselectedColor;

		/// <summary>Gets the title color of the Shell.</summary>
		public Color TitleColor => _titleColor;

		/// <summary>Gets the color for unselected items in the Shell.</summary>
		public Color UnselectedColor => _unselectedColor;

		/// <summary>Gets the backdrop brush for the Shell flyout.</summary>
		public Brush FlyoutBackdrop => _flyoutBackdrop;

		/// <summary>Gets the background brush of the Shell.</summary>
		public Brush Background => _background;
		public double FlyoutWidth => _flyoutWidth;
		public double FlyoutHeight => _flyoutHeight;

		// Color-only fallback for platforms that don't consume the raw brush ladder (Windows, Tizen, iOS < 15).
		Color IShellAppearanceElement.EffectiveTabBarBackgroundColor =>
			TabBarBackgroundColor ?? BackgroundColor;

		// TabBarBackgroundColor > supported Shell.Background brush > Shell.BackgroundColor.
		internal Brush EffectiveTabBarBackground =>
			TabBarBackgroundColor is not null
				? GetTabBarColorBrush(TabBarBackgroundColor)
				: UsesBackgroundForTabBar
					? Background
					: BackgroundColor is not null
						? GetTabBarColorBrush(BackgroundColor)
						: null;

		internal static Brush GetTabBarColorBrush(Color color)
		{
			lock (TabBarColorCache.Sync)
				return TabBarColorCache.Brushes.Get(color);
		}

		// Color.Equals compares packed bytes, but tab bar renderers can observe individual float components.
		static class TabBarColorCache
		{
			internal static readonly System.Threading.Lock Sync = new();
			internal static readonly LRUBrushCache Brushes = new(new ComponentComparer(), 64);

			sealed class ComponentComparer : IEqualityComparer<Color>
			{
				public bool Equals(Color x, Color y) => GetComponents(x) == GetComponents(y);

				public int GetHashCode(Color color) => GetComponents(color).GetHashCode();

				static (int, int, int, int) GetComponents(Color color) =>
					(BitConverter.SingleToInt32Bits(color.Red), BitConverter.SingleToInt32Bits(color.Green),
					 BitConverter.SingleToInt32Bits(color.Blue), BitConverter.SingleToInt32Bits(color.Alpha));
			}
		}

		// True when EffectiveTabBarBackground is the Shell.Background brush rather than a color fallback.
		internal bool UsesBackgroundForTabBar =>
			TabBarBackgroundColor is null &&
			Background is SolidColorBrush or LinearGradientBrush or RadialGradientBrush &&
			!Brush.IsNullOrEmpty(Background);

		Color IShellAppearanceElement.EffectiveTabBarDisabledColor =>
			TabBarDisabledColor ?? DisabledColor;

		Color IShellAppearanceElement.EffectiveTabBarForegroundColor =>
			TabBarForegroundColor ?? ForegroundColor;

		Color IShellAppearanceElement.EffectiveTabBarTitleColor =>
			TabBarTitleColor ?? TitleColor;

		Color IShellAppearanceElement.EffectiveTabBarUnselectedColor =>
			TabBarUnselectedColor ?? UnselectedColor;

		internal ShellAppearance()
		{
		}

		// Explicit crefs replace legacy unqualified inheritdoc entries during mdoc import.
		/// <inheritdoc cref="object.Equals(object)"/>
		/// <summary>Determines whether the specified object is equal to the current <see cref="ShellAppearance"/>.</summary>
		/// <param name="obj">The object to compare with the current object.</param>
		/// <returns><see langword="true"/> if the specified object is equal to the current object; otherwise, <see langword="false"/>.</returns>
		public override bool Equals(object obj)
		{
			if (!(obj is ShellAppearance appearance))
				return false;

			var colors = EqualityComparer<Color>.Default;
			var brushes = EqualityComparer<Brush>.Default;
			return colors.Equals(_backgroundColor, appearance._backgroundColor) &&
				colors.Equals(_disabledColor, appearance._disabledColor) &&
				colors.Equals(_foregroundColor, appearance._foregroundColor) &&
				colors.Equals(_tabBarBackgroundColor, appearance._tabBarBackgroundColor) &&
				colors.Equals(_tabBarDisabledColor, appearance._tabBarDisabledColor) &&
				colors.Equals(_tabBarForegroundColor, appearance._tabBarForegroundColor) &&
				colors.Equals(_tabBarTitleColor, appearance._tabBarTitleColor) &&
				colors.Equals(_tabBarUnselectedColor, appearance._tabBarUnselectedColor) &&
				colors.Equals(_titleColor, appearance._titleColor) &&
				colors.Equals(_unselectedColor, appearance._unselectedColor) &&
				brushes.Equals(_flyoutBackdrop, appearance._flyoutBackdrop) &&
				brushes.Equals(_background, appearance._background) &&
				_flyoutWidth.Equals(appearance._flyoutWidth) &&
				_flyoutHeight.Equals(appearance._flyoutHeight);
		}

		/// <inheritdoc cref="object.GetHashCode"/>
		/// <summary>Serves as the default hash function.</summary>
		/// <returns>A hash code for the current object.</returns>
		public override int GetHashCode()
		{
			var hashCode = -1988429770;
			hashCode = Combine(hashCode, _backgroundColor);
			hashCode = Combine(hashCode, _disabledColor);
			hashCode = Combine(hashCode, _foregroundColor);
			hashCode = Combine(hashCode, _tabBarBackgroundColor);
			hashCode = Combine(hashCode, _tabBarDisabledColor);
			hashCode = Combine(hashCode, _tabBarForegroundColor);
			hashCode = Combine(hashCode, _tabBarTitleColor);
			hashCode = Combine(hashCode, _tabBarUnselectedColor);
			hashCode = Combine(hashCode, _titleColor);
			hashCode = Combine(hashCode, _unselectedColor);
			hashCode = hashCode * -1521134295 + EqualityComparer<Brush>.Default.GetHashCode(_flyoutBackdrop);
			hashCode = hashCode * -1521134295 + EqualityComparer<Brush>.Default.GetHashCode(_background);
			hashCode = hashCode * -1521134295 + _flyoutWidth.GetHashCode();
			hashCode = hashCode * -1521134295 + _flyoutHeight.GetHashCode();
			return hashCode;

			static int Combine(int hashCode, Color color) =>
				hashCode * -1521134295 + EqualityComparer<Color>.Default.GetHashCode(color);
		}

		/// <summary>Ingests appearance values from the specified element into this instance.</summary>
		/// <param name="pivot">The element to read appearance values from.</param>
		/// <returns><see langword="true"/> if any values were ingested; otherwise, <see langword="false"/>.</returns>
		public bool Ingest(Element pivot)
		{
			bool anySet = false;

			anySet |= IngestColor(pivot, Shell.BackgroundColorProperty, ref _backgroundColor);
			anySet |= IngestColor(pivot, Shell.DisabledColorProperty, ref _disabledColor);
			anySet |= IngestColor(pivot, Shell.ForegroundColorProperty, ref _foregroundColor);
			anySet |= IngestColor(pivot, Shell.TabBarBackgroundColorProperty, ref _tabBarBackgroundColor);
			anySet |= IngestColor(pivot, Shell.TabBarDisabledColorProperty, ref _tabBarDisabledColor);
			anySet |= IngestColor(pivot, Shell.TabBarForegroundColorProperty, ref _tabBarForegroundColor);
			anySet |= IngestColor(pivot, Shell.TabBarTitleColorProperty, ref _tabBarTitleColor);
			anySet |= IngestColor(pivot, Shell.TabBarUnselectedColorProperty, ref _tabBarUnselectedColor);
			anySet |= IngestColor(pivot, Shell.TitleColorProperty, ref _titleColor);
			anySet |= IngestColor(pivot, Shell.UnselectedColorProperty, ref _unselectedColor);

			anySet |= IngestBrush(pivot, Shell.FlyoutBackdropProperty, ref _flyoutBackdrop);
			if (IngestBrush(pivot, Shell.BackgroundProperty, ref _background))
			{
				anySet = true;
				if (_background is not null && _background is not ImmutableBrush)
					AddBackgroundBrush(_background);
			}

			anySet |= IngestDouble(pivot, Shell.FlyoutWidthProperty, ref _flyoutWidth);
			anySet |= IngestDouble(pivot, Shell.FlyoutHeightProperty, ref _flyoutHeight);

			return anySet;
		}

		static bool IngestColor(Element pivot, BindableProperty property, ref Color field)
		{
			if (field is null && pivot.TryGetNonDefaultValue(property, out Color color))
			{
				field = color;
				return true;
			}

			return false;
		}

		static bool IngestBrush(Element pivot, BindableProperty property, ref Brush field)
		{
			if (Brush.IsNullOrEmpty(field) && pivot.TryGetNonDefaultValue(property, out Brush brush))
			{
				field = brush;
				return true;
			}

			return false;
		}

		static bool IngestDouble(Element pivot, BindableProperty property, ref double field)
		{
			if (field == -1 && pivot.TryGetNonDefaultValue(property, out double value))
			{
				field = value;
				return true;
			}

			return false;
		}

		void AddBackgroundBrush(Brush brush)
		{
			if (_backgroundBrushes is not null)
			{
				for (int i = 0; i < _backgroundBrushes.Count; i++)
				{
					if (ReferenceEquals(_backgroundBrushes[i], brush))
						return;
				}
			}

			// Empty child brushes can later replace the inherited background.
			(_backgroundBrushes ??= new List<Brush>()).Add(brush);
		}

		/// <summary>Marks the appearance as complete by filling any remaining null values.</summary>
		public void MakeComplete()
		{
		}

		public static bool operator ==(ShellAppearance appearance1, ShellAppearance appearance2)
		{
			return EqualityComparer<ShellAppearance>.Default.Equals(appearance1, appearance2);
		}

		public static bool operator !=(ShellAppearance appearance1, ShellAppearance appearance2)
		{
			return !(appearance1 == appearance2);
		}
	}
}
