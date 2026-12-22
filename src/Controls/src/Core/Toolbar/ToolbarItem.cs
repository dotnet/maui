#nullable disable
using System;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls;

/// <summary>
/// An item in a toolbar or displayed on a Page.
/// </summary>
public class ToolbarItem : MenuItem
{
	[BindableProperty<ToolbarItemOrder>]
	static readonly BindableProperty OrderProperty = BindableProperty<ToolbarItemOrder>.CreateCompatible(nameof(Order), typeof(ToolbarItem), ToolbarItemOrder.Default, validateValue: (bo, o) =>
	{
		var order = o;
		return order == ToolbarItemOrder.Default || order == ToolbarItemOrder.Primary || order == ToolbarItemOrder.Secondary;
	});

	[BindableProperty<int>]
	static readonly BindableProperty PriorityProperty = BindableProperty<int>.CreateCompatible(nameof(Priority), typeof(ToolbarItem), 0);

	/// <summary>Bindable property for <see cref="IsVisible"/>.</summary>
	[BindableProperty<bool>]
	public static readonly BindableProperty IsVisibleProperty = BindableProperty<bool>.CreateCompatible(
		nameof(IsVisible), typeof(ToolbarItem), true);

	/// <summary>Bindable property for <see cref="BadgeText"/>.</summary>
	[BindableProperty<string>]
	public static readonly BindableProperty BadgeTextProperty = BindableProperty<string>.CreateCompatible(
		nameof(BadgeText), typeof(ToolbarItem), default(string));

	/// <summary>Bindable property for <see cref="BadgeColor"/>.</summary>
	[BindableProperty<Color>]
	public static readonly BindableProperty BadgeColorProperty = BindableProperty<Color>.CreateCompatible(
		nameof(BadgeColor), typeof(ToolbarItem), default(Color));

	/// <summary>Bindable property for <see cref="BadgeTextColor"/>.</summary>
	[BindableProperty<Color>]
	public static readonly BindableProperty BadgeTextColorProperty = BindableProperty<Color>.CreateCompatible(
		nameof(BadgeTextColor), typeof(ToolbarItem), default(Color));

	/// <summary>
	/// Constructs and initializes a new instance of the ToolbarItem class.
	/// </summary>
	public ToolbarItem()
	{
		InstallToolbarItemSupport();
	}

	/// <summary>
	/// Constructs and initializes a new instance of the ToolbarItem class.
	/// </summary>
	/// <param name="name">The name to use for this toolbar item.</param>
	/// <param name="icon">The icon to use for this toolbar item.</param>
	/// <param name="activated">The action to invoke when this toolbar item is activated.</param>
	/// <param name="order">Determines if this toolbar item is visible on the <see cref="Toolbar"/> directly or in a collapsed menu.</param>
	/// <param name="priority">Determines the order of this toolbar item.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="activated"/> is <see langword="null"/>.</exception>
	public ToolbarItem(string name, string icon, Action activated, ToolbarItemOrder order = ToolbarItemOrder.Default, int priority = 0)
	{
		if (activated is null)
		{
			throw new ArgumentNullException(nameof(activated));
		}

		InstallToolbarItemSupport();
		Text = name;
		IconImageSource = icon;
		Clicked += (s, e) => activated();
		Order = order;
		Priority = priority;
	}

	static void InstallToolbarItemSupport()
	{
		ToolbarTracker.ItemsCollector ??= static tracker => tracker.CollectToolbarItems();
#if ANDROID
		Platform.ToolbarExtensions.MenuItemsUpdater ??= Platform.ToolbarExtensions.UpdateMenuItemsCore;
#endif
	}

	/// <summary>
	/// Gets or sets a value that indicates on which of the primary, secondary, or default toolbar surfaces to display this ToolbarItem element.
	/// This is a bindable property.
	/// </summary>
	public ToolbarItemOrder Order
	{
		get { return GetValue((BindableProperty<ToolbarItemOrder>)OrderProperty); }
		set { SetValue((BindableProperty<ToolbarItemOrder>)OrderProperty, value); }
	}

	/// <summary>
	/// Gets or sets the priority of this ToolbarItem element. This is a bindable property.
	/// </summary>
	public int Priority
	{
		get { return GetValue((BindableProperty<int>)PriorityProperty); }
		set { SetValue((BindableProperty<int>)PriorityProperty, value); }
	}

	/// <summary>
	/// Gets or sets whether this item is displayed in the toolbar or its overflow menu.
	/// The default is <see langword="true"/>. This is a bindable property.
	/// </summary>
	/// <remarks>Hiding the item does not remove it from its owning toolbar items collection.</remarks>
	public bool IsVisible
	{
		get => GetValue((BindableProperty<bool>)IsVisibleProperty);
		set => SetValue((BindableProperty<bool>)IsVisibleProperty, value);
	}

#nullable enable
	/// <summary>Bindable property for <see cref="Group"/>.</summary>
	[BindableProperty<string>]
	public static readonly BindableProperty GroupProperty = BindableProperty<string?>.CreateCompatible(
		nameof(Group), typeof(ToolbarItem), default(string));

	/// <summary>
	/// Gets or sets the group key used to separate adjacent sections in the toolbar overflow menu.
	/// The default is <see langword="null"/>. This is a bindable property.
	/// </summary>
	/// <remarks>
	/// Groups are determined after ordering by <see cref="Priority"/>, using only visible
	/// secondary items. Adjacent items with the same case-sensitive key, including
	/// <see langword="null"/>, form a section. Primary items ignore this property.
	/// </remarks>
	public string? Group
	{
		get => GetValue((BindableProperty<string?>)GroupProperty);
		set => SetValue((BindableProperty<string?>)GroupProperty, value);
	}
#nullable disable

	/// <summary>
	/// Gets or sets the badge text displayed on this toolbar item.
	/// Set to a non-empty string to show a text/count badge, an empty string to show a dot indicator, or <see langword="null"/> to hide the badge.
	/// This is a bindable property.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Badge rendering varies by platform:
	/// </para>
	/// <list type="bullet">
	/// <item><description><b>Android</b>: Uses Material Design <c>BadgeDrawable</c> via <c>BadgeUtils</c>. Supports numeric and text badges on primary toolbar items. Empty string shows a small dot indicator.</description></item>
	/// <item><description><b>iOS/MacCatalyst</b>: Uses the native <c>UIBarButtonItem.badge</c> API introduced in iOS 26. On earlier iOS versions, the badge is silently ignored. Empty string shows a dot indicator.</description></item>
	/// <item><description><b>Windows</b>: Uses WinUI <c>InfoBadge</c> overlaid on the toolbar button. Numeric values display as counts; non-numeric text and empty string display as a dot indicator.</description></item>
	/// </list>
	/// <para>
	/// Badges are only displayed on primary toolbar items (items with <see cref="Order"/> set to <see cref="ToolbarItemOrder.Primary"/> or <see cref="ToolbarItemOrder.Default"/>).
	/// Secondary (overflow) items do not display badges.
	/// </para>
	/// </remarks>
	public string BadgeText
	{
		get => GetValue((BindableProperty<string>)BadgeTextProperty);
		set => SetValue((BindableProperty<string>)BadgeTextProperty, value);
	}

	/// <summary>
	/// Gets or sets the background color of the badge displayed on this toolbar item.
	/// When set to <see langword="null"/>, the platform default badge color is used.
	/// This is a bindable property.
	/// </summary>
	/// <remarks>
	/// This property is only effective when <see cref="BadgeText"/> is not <see langword="null"/>.
	/// </remarks>
	public Color BadgeColor
	{
		get => GetValue((BindableProperty<Color>)BadgeColorProperty);
		set => SetValue((BindableProperty<Color>)BadgeColorProperty, value);
	}

	/// <summary>
	/// Gets or sets the foreground (text) color of the badge displayed on this toolbar item.
	/// When set to <see langword="null"/>, the platform default text color is used (typically white).
	/// This is a bindable property.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Platform support:
	/// </para>
	/// <list type="bullet">
	/// <item><description><b>Android</b>: Maps to <c>BadgeDrawable.BadgeTextColor</c>.</description></item>
	/// <item><description><b>iOS/MacCatalyst 26+</b>: Maps to <c>UIBarButtonItemBadge.ForegroundColor</c>.</description></item>
	/// <item><description><b>Windows</b>: Maps to <c>InfoBadge.Foreground</c>.</description></item>
	/// </list>
	/// </remarks>
	public Color BadgeTextColor
	{
		get => GetValue((BindableProperty<Color>)BadgeTextColorProperty);
		set => SetValue((BindableProperty<Color>)BadgeTextColorProperty, value);
	}
}
