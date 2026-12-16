#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using AndroidX.CoordinatorLayout.Widget;
using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;
using AndroidX.RecyclerView.Widget;
using Google.Android.Material.AppBar;
using Google.Android.Material.Badge;
using Google.Android.Material.Navigation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Platform;
using AColor = Android.Graphics.Color;
using ADrawable = Android.Graphics.Drawables.Drawable;
using AView = Android.Views.View;

namespace Microsoft.Maui.Controls.Handlers;

/// <summary>
/// A persistent, scrolling native navigation menu without the item limit of NavigationRailView.
/// </summary>
internal sealed class TabbedNavigationSidebar : IDisposable
{
	static readonly int[] s_enabledCheckedSelected = [global::Android.Resource.Attribute.StateEnabled,
		global::Android.Resource.Attribute.StateChecked, global::Android.Resource.Attribute.StateSelected];
	static readonly int[] s_disabled = [-global::Android.Resource.Attribute.StateEnabled];

	readonly IMauiContext _context;
	readonly Func<ITabbedViewSource?> _getSource;
	readonly Action<int> _selected;
	readonly List<BindableObject?> _badgeSources = new();
	readonly Dictionary<int, int> _iconRequests = new();
	NavigationView? _view;
	RecyclerView? _menuView;
	AView? _content;
	VisualElement? _flowOwner;
	int _originalStartMargin;
	int _originalEndMargin;
	int _generation;
	int _nextIconRequest;
	int _refreshVersion;
	ColorStateList? _defaultTextColors;
	ColorStateList? _defaultIconColors;
	ColorStateList? _iconColors;
	ColorStateList? _textColors;
	CheckedColors? _appliedTextColors;
	CheckedColors? _appliedIconColors;
	bool _hasAppliedForeground;
	ADrawable? _defaultBackground;
	(AColor Background, AColor Foreground, string? DotDescription)? _badgeDefaults;

	internal TabbedNavigationSidebar(IMauiContext context, Func<ITabbedViewSource?> getSource, Action<int> selected)
	{
		_context = context;
		_getSource = getSource;
		_selected = selected;
	}

	internal bool IsAttached => _view?.Parent is not null;

	bool _initialRefreshPending;

	internal void Attach(AView root, Action? initialRefreshCompleted = null)
	{
		var content = root.FindViewById(Resource.Id.navigationlayout_content);
		if (content?.Parent is not CoordinatorLayout parent)
			return;

		if (IsAttached && ReferenceEquals(content, _content))
			return;

		Detach();
		_content = content;
		var context = _context.Context ?? throw new InvalidOperationException("Android context is unavailable.");
		_view = new NavigationView(context)
		{
			LayoutParameters = new CoordinatorLayout.LayoutParams(
				(int)context.ToPixels(240), ViewGroup.LayoutParams.MatchParent)
			{
				Gravity = (int)GravityFlags.Start,
			},
		};
		// Scroll under the shared toolbar rather than covering it.
		((CoordinatorLayout.LayoutParams)_view.LayoutParameters).Behavior = new AppBarLayout.ScrollingViewBehavior();
		_defaultTextColors = _view.ItemTextColor;
		_defaultIconColors = _view.ItemIconTintList;
		_defaultBackground = _view.Background;
		// Tint each drawable separately so explicitly-colored font icons retain their color.
		_view.ItemIconTintList = null;
		_view.NavigationItemSelected += OnNavigationItemSelected;
		if (_getSource()?.Owner is TabBar && _view.GetChildAt(0) is RecyclerView menuView)
		{
			_menuView = menuView;
			ViewCompat.SetAccessibilityDelegate(_view, new SidebarAutomationDelegate(this, ViewCompat.GetAccessibilityDelegate(_view)));
			menuView.ChildViewAttachedToWindow += OnMenuChildAttached;
		}

		if (content.LayoutParameters is ViewGroup.MarginLayoutParams margins)
		{
			_originalStartMargin = margins.MarginStart;
			_originalEndMargin = margins.MarginEnd;
		}

		_flowOwner = _getSource()?.Owner switch
		{
			TabbedPage page => page,
			ShellItem item => item.FindParentOfType<Shell>(),
			_ => null
		};
		if (_flowOwner is not null)
			_flowOwner.PropertyChanged += OnOwnerPropertyChanged;
		parent.AddView(_view);
		UpdateFlowDirection();

		if (initialRefreshCompleted is not null)
		{
			// Stream factories may disconnect the handler. Run them after platform creation returns.
			var view = _view;
			_initialRefreshPending = true;
			if (root.Post(() =>
			{
				if (!ReferenceEquals(view, _view))
					return;

				_initialRefreshPending = false;
				Refresh();
				if (ReferenceEquals(view, _view) && IsAttached)
					initialRefreshCompleted();
			}))
				return;

			_initialRefreshPending = false;
			_context.Services.GetService<ILogger<TabbedNavigationSidebar>>()?
				.LogWarning("Unable to schedule initial sidebar refresh.");
			return;
		}

		Refresh();
	}

	void OnOwnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == VisualElement.FlowDirectionProperty.PropertyName)
			UpdateFlowDirection();
	}

	void UpdateFlowDirection()
	{
		if (_view is null || _content is null)
			return;

		bool rightToLeft = _flowOwner is not null
			? ((IVisualElementController)_flowOwner).EffectiveFlowDirection.IsRightToLeft()
			: _content.LayoutDirection == LayoutDirection.Rtl;
		_view.LayoutDirection = rightToLeft ? LayoutDirection.Rtl : LayoutDirection.Ltr;
		if (_view.LayoutParameters is CoordinatorLayout.LayoutParams parameters)
		{
			// The page can have a different direction from its shared navigation container.
			parameters.Gravity = (int)(rightToLeft ? GravityFlags.Right : GravityFlags.Left);
			_view.LayoutParameters = parameters;
		}

		if (_content.LayoutParameters is ViewGroup.MarginLayoutParams margins)
		{
			int width = (int)_context.Context.ToPixels(240);
			bool useStartMargin = rightToLeft == (_content.LayoutDirection == LayoutDirection.Rtl);
			margins.MarginStart = _originalStartMargin + (useStartMargin ? width : 0);
			margins.MarginEnd = _originalEndMargin + (useStartMargin ? 0 : width);
			_content.LayoutParameters = margins;
		}
	}

	internal void Detach()
	{
		_initialRefreshPending = false;
		_refreshVersion++;
		_generation++;
		_iconRequests.Clear();
		ClearBadgeSources();
		if (_flowOwner is not null)
			_flowOwner.PropertyChanged -= OnOwnerPropertyChanged;
		_flowOwner = null;
		if (_menuView is { } menuView)
		{
			menuView.ChildViewAttachedToWindow -= OnMenuChildAttached;
			_menuView = null;
		}
		if (_view is not null)
		{
			_view.NavigationItemSelected -= OnNavigationItemSelected;
			if (_view.Parent is ViewGroup parent)
				parent.RemoveView(_view);
			_view.Dispose();
			_view = null;
		}

		if (_content?.LayoutParameters is ViewGroup.MarginLayoutParams margins)
		{
			margins.MarginStart = _originalStartMargin;
			margins.MarginEnd = _originalEndMargin;
			_content.LayoutParameters = margins;
		}
		_content = null;
		_defaultTextColors = null;
		_defaultIconColors = null;
		_defaultBackground = null;
		_badgeDefaults = null;
		_textColors?.Dispose();
		_textColors = null;
		_iconColors?.Dispose();
		_iconColors = null;
		_appliedTextColors = null;
		_appliedIconColors = null;
		_hasAppliedForeground = false;
	}

	void OnMenuChildAttached(object? sender, RecyclerView.ChildViewAttachedToWindowEventArgs e)
	{
		if (e.View is { } row && TryGetTabIndex(row.Id, out _) &&
			ViewCompat.GetAccessibilityDelegate(row) is not SidebarAutomationDelegate)
			ViewCompat.SetAccessibilityDelegate(row, new SidebarAutomationDelegate(this, ViewCompat.GetAccessibilityDelegate(row)));
	}

	// Material only copies positive menu IDs onto the native rows.
	static int MenuId(int index) => index + 1;
	static int TabIndex(int menuId) => menuId - 1;

	bool TryGetTabIndex(int id, out int index)
	{
		index = TabIndex(id);
		return (uint)index < (uint)_badgeSources.Count;
	}

	sealed class SidebarAutomationDelegate(TabbedNavigationSidebar sidebar, AccessibilityDelegateCompat? originalDelegate)
		: AccessibilityDelegateCompatWrapper(originalDelegate)
	{
		public override void OnInitializeAccessibilityNodeInfo(AView? host, AccessibilityNodeInfoCompat? info)
		{
			base.OnInitializeAccessibilityNodeInfo(host, info);
			var source = sidebar._getSource();
			if (source?.Owner is not TabBar tabBar || host?.Context is not { } context || info is null)
				return;

			string? automationId = null;
			if (host is NavigationView)
			{
				automationId = tabBar.AutomationId;
			}
			else if (sidebar.TryGetTabIndex(host.Id, out var index) && sidebar._badgeSources[index] is ShellSection section)
				automationId = ShellItemHandler.GetAutomationId(section);

			if (!string.IsNullOrEmpty(automationId))
				info.ViewIdResourceName = $"{context.PackageName}:id/{automationId}";
		}
	}

	internal void Refresh(NotifyCollectionChangedEventArgs? change = null)
	{
		var source = _getSource();
		if (_view is null || source is null || _initialRefreshPending)
			return;

		int version = ++_refreshVersion;
		var menu = _view.Menu;
		var tabs = source.Tabs;
		int start = _badgeSources.Count;
		// Changes at the tail don't shift any surviving native IDs.
		if (change is { Action: NotifyCollectionChangedAction.Remove, OldItems: { } removed } &&
			change.OldStartingIndex == tabs.Count && start == tabs.Count + removed.Count)
		{
			while (start > tabs.Count)
			{
				int index = --start;
				if (_badgeSources[index] is { } badgeSource)
					badgeSource.PropertyChanged -= OnBadgeSourceChanged;
				_badgeSources.RemoveAt(index);
				int id = MenuId(index);
				_iconRequests.Remove(id);
				if (menu.FindItem(id) is { } item)
					RemoveBadge(item);
				menu.RemoveItem(id);
			}
		}
		else if (change is not { Action: NotifyCollectionChangedAction.Add, NewItems: { } added } ||
			change.NewStartingIndex != start || start + added.Count != tabs.Count)
		{
			_generation++;
			_iconRequests.Clear();
			ClearBadgeSources();
			menu.Clear();
			start = 0;
		}

		for (int i = start; i < tabs.Count; i++)
		{
			var tab = tabs[i];
			var item = menu.Add(0, MenuId(i), i, tab.Title);
			item?.SetCheckable(true);
			item?.SetEnabled(tab.IsEnabled);
			if (source.Owner is TabbedPage page)
				item?.SetVisible(page.Children[i].IsVisible);
			var badgeSource = tab switch
			{
				TabbedPage.PageTabAdapter pageTab => (BindableObject)pageTab.Page,
				ShellSectionTab sectionTab => sectionTab.Section,
				_ => null,
			};
			_badgeSources.Add(badgeSource);
			if (badgeSource is not null)
				badgeSource.PropertyChanged += OnBadgeSourceChanged;

			if (item is not null)
			{
				UpdateBadge(item, badgeSource);
				UpdateIcon(item, tab.Icon as ImageSource, source.Owner);
				if (version != _refreshVersion)
					return;
			}
		}
		menu.SetGroupCheckable(0, true, true);
		SetSelectedTab(source.CurrentTabIndex);
	}

	void ClearBadgeSources()
	{
		foreach (var source in _badgeSources)
		{
			if (source is not null)
				source.PropertyChanged -= OnBadgeSourceChanged;
		}
		_badgeSources.Clear();
	}

	void OnBadgeSourceChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (sender is BindableObject source && e.PropertyName is
			nameof(ShellSection.BadgeText) or nameof(ShellSection.BadgeColor) or nameof(ShellSection.BadgeTextColor))
		{
			int index = _badgeSources.IndexOf(source);
			if (index >= 0 && _view?.Menu.FindItem(MenuId(index)) is { } item)
				UpdateBadge(item, source);
		}
	}

	void UpdateBadge(IMenuItem item, BindableObject? source)
	{
		var (text, background, foreground) = source switch
		{
			Page page => (TabbedPage.GetBadgeText(page), TabbedPage.GetBadgeColor(page), TabbedPage.GetBadgeTextColor(page)),
			ShellSection section => (section.BadgeText, section.BadgeColor, section.BadgeTextColor),
			_ => (null, null, null),
		};
		if (text is null)
		{
			RemoveBadge(item);
			return;
		}

		var actionView = item.ActionView;
		if (actionView is not null and not SidebarBadgeView)
			return;

		var context = _view?.Context ?? throw new InvalidOperationException("Android context is unavailable.");
		bool isDot = text.Length == 0;
		if ((isDot || background is null || foreground is null) && _badgeDefaults is null)
		{
			using var nativeBadge = BadgeDrawable.Create(context);
			_badgeDefaults = (new AColor(nativeBadge.BackgroundColor), new AColor(nativeBadge.BadgeTextColor), nativeBadge.ContentDescription);
		}

		var defaults = _badgeDefaults.GetValueOrDefault();
		var badge = actionView as SidebarBadgeView ?? new SidebarBadgeView(context);
		badge.Update(text, isDot ? defaults.DotDescription : text,
			background?.ToPlatform() ?? defaults.Background, foreground?.ToPlatform() ?? defaults.Foreground);
		if (actionView is null)
			item.SetActionView(badge);
	}

	static void RemoveBadge(IMenuItem item)
	{
		if (item.ActionView is not SidebarBadgeView badge)
			return;

		if (badge.Parent is ViewGroup parent)
			parent.RemoveView(badge);
		item.SetActionView((AView?)null);
		badge.Dispose();
	}

	sealed class SidebarBadgeView : TextView
	{
		readonly GradientDrawable _shape = new();
		string? _text;
		AColor? _background;
		AColor? _foreground;

		internal SidebarBadgeView(global::Android.Content.Context context) : base(context)
		{
			Gravity = GravityFlags.Center;
			TextSize = 12;
			Ellipsize = global::Android.Text.TextUtils.TruncateAt.End;
			SetSingleLine();
			SetMaxWidth((int)context.ToPixels(80));
			LayoutParameters = new FrameLayout.LayoutParams(0, 0);
			Background = _shape;
		}

		internal void Update(string text, string? description, AColor background, AColor foreground)
		{
			bool isDot = text.Length == 0;
			if (_text is null || isDot != (_text.Length == 0))
			{
				int size = (int)Context.ToPixels(isDot ? 8 : 16);
				int padding = isDot ? 0 : (int)Context.ToPixels(4);
				SetPadding(padding, 0, padding, 0);
				SetMinimumWidth(size);
				SetMinimumHeight(size);
				int extent = isDot ? size : ViewGroup.LayoutParams.WrapContent;
				var parameters = LayoutParameters ?? throw new InvalidOperationException("Sidebar badge layout parameters are unavailable.");
				parameters.Width = extent;
				parameters.Height = extent;
				LayoutParameters = parameters;
				_shape.SetCornerRadius(size / 2f);
			}

			if (_text != text)
			{
				_text = text;
				Text = text;
				ContentDescription = description;
			}
			if (_background != background)
			{
				_background = background;
				_shape.SetColor(background);
			}
			if (_foreground != foreground)
			{
				_foreground = foreground;
				SetTextColor(foreground);
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				_shape.Dispose();
			base.Dispose(disposing);
		}
	}

	internal void SetSelectedTab(int index)
	{
		if (_view is null)
			return;

		if (_view.Menu.FindItem(MenuId(index)) is not null)
			_view.SetCheckedItem(MenuId(index));
	}

	internal void UpdateTitle(int index, string title)
	{
		_view?.Menu.FindItem(MenuId(index))?.SetTitle(title);
	}

	internal void UpdateEnabled(int index, bool enabled)
	{
		_view?.Menu.FindItem(MenuId(index))?.SetEnabled(enabled);
	}

	internal void UpdateVisible(int index, bool visible)
	{
		_view?.Menu.FindItem(MenuId(index))?.SetVisible(visible);
	}

	internal void UpdateIcon(int index)
	{
		var source = _getSource();
		var item = _view?.Menu.FindItem(MenuId(index));
		if (source is null || item is null)
			return;

		var tabs = source.Tabs;
		if ((uint)index < (uint)tabs.Count)
			UpdateIcon(item, tabs[index].Icon as ImageSource, source.Owner);
	}

	void UpdateIcon(IMenuItem item, ImageSource? image, Element? owner)
	{
		int generation = _generation;
		int id = item.ItemId;
		int request = _iconRequests[id] = ++_nextIconRequest;
		BottomNavigationViewUtils.SetMenuItemIcon(item, image,
			_context, () => _view is not null && generation == _generation && _iconRequests.TryGetValue(id, out var current) && current == request,
			loaded => TintIcon(loaded, image is FontImageSource { Color: not null }))
			.FireAndForget(owner?.Handler);
	}

	void TintIcon(IMenuItem item, bool hasExplicitColor)
	{
		if (item.Icon is { } icon)
			AndroidX.Core.Graphics.Drawable.DrawableCompat.SetTintList(icon.Mutate(), hasExplicitColor ? null : _iconColors);
	}

	internal void UpdateAppearance(ColorStateList? textColors, ColorStateList? iconColors,
		ADrawable? background)
	{
		UpdateForeground(textColors, iconColors);
		UpdateBackground(background);
	}

	internal void UpdateForeground(ColorStateList? textColors, ColorStateList? iconColors)
	{
		if (_view is null)
			return;

		var source = _getSource();
		var text = GetCheckedColors(textColors ?? _defaultTextColors);
		var icon = GetCheckedColors(iconColors ?? _defaultIconColors, source?.UnselectedTabColor, source?.SelectedTabColor);
		if (!_hasAppliedForeground || _appliedTextColors != text)
		{
			var oldTextColors = _textColors;
			_textColors = text?.ToColorStateList();
			_appliedTextColors = text;
			_view.ItemTextColor = _textColors;
			oldTextColors?.Dispose();
		}

		if (_hasAppliedForeground && _appliedIconColors == icon)
			return;

		_hasAppliedForeground = true;
		var oldIconColors = _iconColors;
		_iconColors = icon?.ToColorStateList();
		_appliedIconColors = icon;
		if (source?.Tabs is { } tabs)
		{
			var menu = _view.Menu;
			for (int i = 0, count = menu.Size(); i < count; i++)
			{
				if (menu.GetItem(i) is not { } item)
					continue;

				int index = TabIndex(item.ItemId);
				if ((uint)index < (uint)tabs.Count)
					TintIcon(item, tabs[index].Icon is FontImageSource { Color: not null });
			}
		}
		oldIconColors?.Dispose();
	}

	internal void UpdateBackground(ADrawable? background)
	{
		if (_view is null)
			return;

		var source = _getSource();
		if (source?.BarBackground is Microsoft.Maui.Controls.Brush brush && !Brush.IsNullOrEmpty(brush))
			_view.UpdateBackground(brush);
		else if (source?.BarBackgroundColor is Graphics.Color color)
			_view.SetBackgroundColor(color.ToPlatform());
		else if (background is ColorChangeRevealDrawable reveal)
			_view.SetBackgroundColor(reveal.EndColor);
		else
		{
			using var state = background?.GetConstantState();
			_view.Background = state?.NewDrawable()?.Mutate() ?? _defaultBackground;
		}
	}

	static CheckedColors? GetCheckedColors(ColorStateList? colors, Graphics.Color? normal = null, Graphics.Color? selected = null)
	{
		if (colors is null)
			return null;

		var fallback = new AColor(colors.DefaultColor);
		int defaultColor = normal?.ToPlatform().ToArgb() ?? fallback.ToArgb();
		int selectedColor = selected?.ToPlatform().ToArgb() ??
			colors.GetColorForState(s_enabledCheckedSelected, fallback);
		int disabledColor = colors.GetColorForState(s_disabled, fallback);
		return new(defaultColor, selectedColor, disabledColor);
	}

	readonly record struct CheckedColors(int Normal, int Selected, int Disabled)
	{
		internal ColorStateList ToColorStateList() =>
#pragma warning disable RS0030 // Native state lists distinguish checked menu items from selected top tabs.
			new([s_disabled, [global::Android.Resource.Attribute.StateChecked], Array.Empty<int>()],
				[Disabled, Selected, Normal]);
#pragma warning restore RS0030
	}

	void OnNavigationItemSelected(object? sender, NavigationView.NavigationItemSelectedEventArgs e)
	{
		var source = _getSource();
		int index = TabIndex(e.MenuItem.ItemId);
		if (source is null || index < 0 || index >= source.Tabs.Count || !source.Tabs[index].IsEnabled)
		{
			e.Handled = false;
			return;
		}

		_selected(index);
		// Shell navigation can be cancelled; never highlight a rejected destination.
		e.Handled = ReferenceEquals(source, _getSource()) && source.CurrentTabIndex == index;
		SetSelectedTab(_getSource()?.CurrentTabIndex ?? -1);
	}

	public void Dispose() => Detach();
}
