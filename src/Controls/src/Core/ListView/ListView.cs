#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>An <see cref="Microsoft.Maui.Controls.ItemsView{T}"/> that displays a collection of data as a vertical list.</summary>
	[Obsolete("ListView is deprecated. Please use CollectionView instead.")]
#if WINDOWS || IOS || MACCATALYST || TIZEN || ANDROID
#pragma warning disable CS0618 // Type or member is obsolete
	[ElementHandler(typeof(Handlers.Compatibility.ListViewRenderer))]
#pragma warning restore CS0618 // Type or member is obsolete
#endif
	public class ListView : ItemsView<Cell>, IListViewController, IElementConfiguration<ListView>, IVisualTreeElement
	{
		// The ListViewRenderer has some odd behavior with LogicalChildren
		// https://github.com/xamarin/Xamarin.Forms/pull/12057
		// Ideally we'd fix the ListViewRenderer so we don't have this separation
		readonly List<Element> _visualChildren = new List<Element>();
		IReadOnlyList<IVisualTreeElement> IVisualTreeElement.GetVisualChildren() => _visualChildren;

		/// <summary>Bindable property for <see cref="IsPullToRefreshEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsPullToRefreshEnabledProperty = BindableProperty<bool>.CreateCompatible(nameof(IsPullToRefreshEnabled), typeof(ListView), false);

		/// <summary>Bindable property for <see cref="IsRefreshing"/>.</summary>
		[BindableProperty<bool>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty IsRefreshingProperty = BindableProperty<bool>.CreateCompatible(nameof(IsRefreshing), typeof(ListView), false, BindingMode.TwoWay);

		/// <summary>Bindable property for <see cref="RefreshCommand"/>.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty RefreshCommandProperty = BindableProperty<ICommand>.CreateCompatible(nameof(RefreshCommand), typeof(ListView), null, propertyChanged: OnRefreshCommandChanged);

		/// <summary>Bindable property for <see cref="Header"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty HeaderProperty = BindableProperty<object>.CreateCompatible(nameof(Header), typeof(ListView), null, propertyChanged: OnHeaderChanged);

		/// <summary>Bindable property for <see cref="HeaderTemplate"/>.</summary>
		[BindableProperty<DataTemplate>]
		public static readonly BindableProperty HeaderTemplateProperty = BindableProperty<DataTemplate>.CreateCompatible(nameof(HeaderTemplate), typeof(ListView), null, propertyChanged: OnHeaderTemplateChanged,
			validateValue: ValidateHeaderFooterTemplate);

		/// <summary>Bindable property for <see cref="Footer"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty FooterProperty = BindableProperty<object>.CreateCompatible(nameof(Footer), typeof(ListView), null, propertyChanged: OnFooterChanged);

		/// <summary>Bindable property for <see cref="FooterTemplate"/>.</summary>
		[BindableProperty<DataTemplate>]
		public static readonly BindableProperty FooterTemplateProperty = BindableProperty<DataTemplate>.CreateCompatible(nameof(FooterTemplate), typeof(ListView), null, propertyChanged: OnFooterTemplateChanged,
			validateValue: ValidateHeaderFooterTemplate);

		/// <summary>Bindable property for <see cref="SelectedItem"/>.</summary>
		[BindableProperty<object>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty SelectedItemProperty = BindableProperty<object>.CreateCompatible(nameof(SelectedItem), typeof(ListView), null, BindingMode.OneWayToSource,
			propertyChanged: OnSelectedItemChanged);

		/// <summary>Bindable property for <see cref="SelectionMode"/>.</summary>
		[BindableProperty<ListViewSelectionMode>]
		public static readonly BindableProperty SelectionModeProperty = BindableProperty<ListViewSelectionMode>.CreateCompatible(nameof(SelectionMode), typeof(ListView), ListViewSelectionMode.Single);

		/// <summary>Bindable property for <see cref="HasUnevenRows"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty HasUnevenRowsProperty = BindableProperty<bool>.CreateCompatible(nameof(HasUnevenRows), typeof(ListView), false);

		/// <summary>Bindable property for <see cref="RowHeight"/>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty RowHeightProperty = BindableProperty<int>.CreateCompatible(nameof(RowHeight), typeof(ListView), -1);

		/// <summary>Bindable property for <see cref="GroupHeaderTemplate"/>.</summary>
		[BindableProperty<DataTemplate>]
		public static readonly BindableProperty GroupHeaderTemplateProperty = BindableProperty<DataTemplate>.CreateCompatible(nameof(GroupHeaderTemplate), typeof(ListView), null,
			propertyChanged: OnGroupHeaderTemplateChanged);

		/// <summary>Bindable property for <see cref="IsGroupingEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsGroupingEnabledProperty = BindableProperty<bool>.CreateCompatible(nameof(IsGroupingEnabled), typeof(ListView), false);

		/// <summary>Bindable property for <see cref="SeparatorVisibility"/>.</summary>
		[BindableProperty<SeparatorVisibility>]
		public static readonly BindableProperty SeparatorVisibilityProperty = BindableProperty<SeparatorVisibility>.CreateCompatible(nameof(SeparatorVisibility), typeof(ListView), SeparatorVisibility.Default);

		/// <summary>Bindable property for <see cref="SeparatorColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty SeparatorColorProperty = BindableProperty<Color>.CreateCompatible(nameof(SeparatorColor), typeof(ListView), null);

		/// <summary>Bindable property for <see cref="RefreshControlColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty RefreshControlColorProperty = BindableProperty<Color>.CreateCompatible(nameof(RefreshControlColor), typeof(ListView), null);

		/// <summary>Bindable property for <see cref="HorizontalScrollBarVisibility"/>.</summary>
		[BindableProperty<ScrollBarVisibility>]
		public static readonly BindableProperty HorizontalScrollBarVisibilityProperty = BindableProperty<ScrollBarVisibility>.CreateCompatible(nameof(HorizontalScrollBarVisibility), typeof(ListView), ScrollBarVisibility.Default);

		/// <summary>Bindable property for <see cref="VerticalScrollBarVisibility"/>.</summary>
		[BindableProperty<ScrollBarVisibility>]
		public static readonly BindableProperty VerticalScrollBarVisibilityProperty = BindableProperty<ScrollBarVisibility>.CreateCompatible(nameof(VerticalScrollBarVisibility), typeof(ListView), ScrollBarVisibility.Default);

		static readonly ToStringValueConverter _toStringValueConverter = new ToStringValueConverter();

		readonly Lazy<PlatformConfigurationRegistry<ListView>> _platformConfigurationRegistry;

		BindingBase _groupDisplayBinding;

		BindingBase _groupShortNameBinding;
		Element _headerElement;
		Element _footerElement;

		ScrollToRequestedEventArgs _pendingScroll;
		int _previousGroupSelected = -1;
		int _previousRowSelected = -1;

		WeakCommandSubscription _refreshCommandSubscription;

		/// <summary>
		///     Controls whether anything happens in BeginRefresh(), is set based on RefreshCommand.CanExecute
		/// </summary>
		bool _refreshAllowed = true;

		/// <summary>
		/// Initializes a new instance of the <see cref="ListView"/> class.
		/// </summary>
		public ListView()
		{
#pragma warning disable CS0618 // Type or member is obsolete
			VerticalOptions = HorizontalOptions = LayoutOptions.FillAndExpand;
#pragma warning restore CS0618 // Type or member is obsolete

			TemplatedItems.IsGroupingEnabledProperty = IsGroupingEnabledProperty;
			TemplatedItems.GroupHeaderTemplateProperty = GroupHeaderTemplateProperty;
			_platformConfigurationRegistry = new Lazy<PlatformConfigurationRegistry<ListView>>(() => new PlatformConfigurationRegistry<ListView>(this));
		}

		/// <summary>Creates and initializes a new instance of the <see cref="Microsoft.Maui.Controls.ListView"/> class.</summary>
		public ListView([Parameter("CachingStrategy")] ListViewCachingStrategy cachingStrategy) : this()
		{
			// Unknown => UnitTest "platform"
			if (DeviceInfo.Platform == DevicePlatform.Unknown ||
				DeviceInfo.Platform == DevicePlatform.Android ||
				DeviceInfo.Platform == DevicePlatform.iOS ||
				DeviceInfo.Platform == DevicePlatform.macOS)
				CachingStrategy = cachingStrategy;
		}

		/// <summary>Gets or sets the string, binding, or view that will be displayed at the bottom of the list view. This is a bindable property.</summary>
		public object Footer
		{
			get { return GetValue(FooterProperty); }
			set { SetValue(FooterProperty, value); }
		}

		/// <summary>Gets or sets a data template to use to format a data object for display at the bottom of the list view. This is a bindable property.</summary>
		public DataTemplate FooterTemplate
		{
			get { return GetValue((BindableProperty<DataTemplate>)FooterTemplateProperty); }
			set { SetValue((BindableProperty<DataTemplate>)FooterTemplateProperty, value); }
		}

		protected override void OnBindingContextChanged()
		{
			base.OnBindingContextChanged();

			object bc = BindingContext;

			if (Header is Element header)
				SetChildInheritedBindingContext(header, bc);

			if (Footer is Element footer)
				SetChildInheritedBindingContext(footer, bc);
		}

		/// <summary>Gets or sets the binding to use for displaying the group header.</summary>
		/// <remarks>This binding can be used to simply set a the text of the group headers without defining a full template and uses the default visuals
		/// of the platform to display it. The binding is applied to the
		/// This property is mutually exclusive with</remarks>
		[DoesNotInheritDataType]
		public BindingBase GroupDisplayBinding
		{
			get { return _groupDisplayBinding; }
			set
			{
				if (_groupDisplayBinding == value)
					return;

				OnPropertyChanging();
				BindingBase oldValue = value;
				_groupDisplayBinding = value;
				OnGroupDisplayBindingChanged(this, oldValue, _groupDisplayBinding);
				TemplatedItems.GroupDisplayBinding = value;
				OnPropertyChanged();
			}
		}

		/// <summary>Gets or sets a <see cref="Microsoft.Maui.Controls.DataTemplate"/> for group headers.</summary>
		/// <remarks>Use this property to define a template for a
		/// GroupHeaderTemplate is mutually exclusive with
		/// Empty groups will still display a group header.</remarks>
		public DataTemplate GroupHeaderTemplate
		{
			get { return GetValue((BindableProperty<DataTemplate>)GroupHeaderTemplateProperty); }
			set { SetValue((BindableProperty<DataTemplate>)GroupHeaderTemplateProperty, value); }
		}

		/// <summary>Gets or sets a binding for the name to display in grouped jump lists.</summary>
		/// <remarks>When grouping items in a
		/// Note: On Android, there is no displayed jump list.</remarks>
		[DoesNotInheritDataType]
		public BindingBase GroupShortNameBinding
		{
			get { return _groupShortNameBinding; }
			set
			{
				if (_groupShortNameBinding == value)
					return;

				OnPropertyChanging();
				_groupShortNameBinding = value;
				TemplatedItems.GroupShortNameBinding = value;
				OnPropertyChanged();
			}
		}

		/// <summary>Gets or sets a Boolean value that indicates whether this <see cref="Microsoft.Maui.Controls.ListView"/> element has uneven rows.</summary>
		public bool HasUnevenRows
		{
			get { return GetValue((BindableProperty<bool>)HasUnevenRowsProperty); }
			set { SetValue((BindableProperty<bool>)HasUnevenRowsProperty, value); }
		}

		/// <summary>Gets or sets the string, binding, or view that will be displayed at the top of the list view. This is a bindable property.</summary>
		public object Header
		{
			get { return GetValue(HeaderProperty); }
			set { SetValue(HeaderProperty, value); }
		}

		/// <summary>Gets or sets a data template to use to format a data object for display at the top of the list view. This is a bindable property.</summary>
		public DataTemplate HeaderTemplate
		{
			get { return GetValue((BindableProperty<DataTemplate>)HeaderTemplateProperty); }
			set { SetValue((BindableProperty<DataTemplate>)HeaderTemplateProperty, value); }
		}

		/// <summary>Gets or sets whether or not grouping is enabled for <see cref="Microsoft.Maui.Controls.ListView"/>.</summary>
		public bool IsGroupingEnabled
		{
			get { return GetValue((BindableProperty<bool>)IsGroupingEnabledProperty); }
			set { SetValue((BindableProperty<bool>)IsGroupingEnabledProperty, value); }
		}

		/// <summary>Gets or sets a value that tells whether the user can swipe down to cause the application to refresh. This is a bindable property.</summary>
		public bool IsPullToRefreshEnabled
		{
			get { return GetValue((BindableProperty<bool>)IsPullToRefreshEnabledProperty); }
			set { SetValue((BindableProperty<bool>)IsPullToRefreshEnabledProperty, value); }
		}

		/// <summary>Gets or sets a value that tells whether the list view is currently refreshing. This is a bindable property.</summary>
		public bool IsRefreshing
		{
			get { return GetValue((BindableProperty<bool>)IsRefreshingProperty); }
			set { SetValue((BindableProperty<bool>)IsRefreshingProperty, value); }
		}

		/// <summary>Gets or sets the command that is run when the list view enters the refreshing state. This is a bindable property.</summary>
		public ICommand RefreshCommand
		{
			get { return GetValue((BindableProperty<ICommand>)RefreshCommandProperty); }
			set { SetValue((BindableProperty<ICommand>)RefreshCommandProperty, value); }
		}

		/// <summary>Gets or sets a value that represents the height of a row. This is a bindable property.</summary>
		public int RowHeight
		{
			get { return GetValue((BindableProperty<int>)RowHeightProperty); }
			set { SetValue((BindableProperty<int>)RowHeightProperty, value); }
		}

		/// <summary>Gets or sets the currently selected item from the <see cref="Microsoft.Maui.Controls.ItemsView{T}.ItemsSource"/>.</summary>
		public object SelectedItem
		{
			get { return GetValue(SelectedItemProperty); }
			set { SetValue(SelectedItemProperty, value); }
		}

		/// <summary>Gets or sets a value that controls whether and how many items can be selected. This is a bindable property.</summary>
		public ListViewSelectionMode SelectionMode
		{
			get { return GetValue((BindableProperty<ListViewSelectionMode>)SelectionModeProperty); }
			set { SetValue((BindableProperty<ListViewSelectionMode>)SelectionModeProperty, value); }
		}

		/// <summary>Gets or sets the color of the bar that separates list items.</summary>
		/// <remarks>The default value is <c>Color.Default</c>. This property has no effect if <see cref="Microsoft.Maui.Controls.ListView.SeparatorVisibility"/> is <see langword="false"/>.</remarks>
		public Color SeparatorColor
		{
			get { return GetValue((BindableProperty<Color>)SeparatorColorProperty); }
			set { SetValue((BindableProperty<Color>)SeparatorColorProperty, value); }
		}

		/// <summary>
		/// Gets or sets the color of the refresh control.
		/// </summary>
		public Color RefreshControlColor
		{
			get { return GetValue((BindableProperty<Color>)RefreshControlColorProperty); }
			set { SetValue((BindableProperty<Color>)RefreshControlColorProperty, value); }
		}

		/// <summary>Gets or sets a value that tells whether separators are visible between items. This is a bindable property.</summary>
		public SeparatorVisibility SeparatorVisibility
		{
			get { return GetValue((BindableProperty<SeparatorVisibility>)SeparatorVisibilityProperty); }
			set { SetValue((BindableProperty<SeparatorVisibility>)SeparatorVisibilityProperty, value); }
		}

		/// <summary>
		/// Gets or sets the horizontal scroll bar visibility.
		/// </summary>
		public ScrollBarVisibility HorizontalScrollBarVisibility
		{
			get { return GetValue((BindableProperty<ScrollBarVisibility>)HorizontalScrollBarVisibilityProperty); }
			set { SetValue((BindableProperty<ScrollBarVisibility>)HorizontalScrollBarVisibilityProperty, value); }
		}
		/// <summary>
		/// Gets or sets the vertical scroll bar visibility.
		/// </summary>
		public ScrollBarVisibility VerticalScrollBarVisibility
		{
			get { return GetValue((BindableProperty<ScrollBarVisibility>)VerticalScrollBarVisibilityProperty); }
			set { SetValue((BindableProperty<ScrollBarVisibility>)VerticalScrollBarVisibilityProperty, value); }
		}

		/// <summary>Internal API for Microsoft.Maui.Controls platform use.</summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		public ListViewCachingStrategy CachingStrategy { get; private set; }

		/// <summary>Internal API for Microsoft.Maui.Controls platform use.</summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public bool RefreshAllowed
		{
			set
			{
				if (_refreshAllowed == value)
					return;

				_refreshAllowed = value;
				OnPropertyChanged();
			}
			get { return _refreshAllowed; }
		}

		/// <summary>Internal API for Microsoft.Maui.Controls platform use.</summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public Element FooterElement
		{
			get { return _footerElement; }
		}

		/// <summary>Internal API for Microsoft.Maui.Controls platform use.</summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public Element HeaderElement
		{
			get { return _headerElement; }
		}

		/// <summary>Internal API for Microsoft.Maui.Controls platform use.</summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		/// <param name="cell">Internal parameter for platform use.</param>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendCellAppearing(Cell cell)
			=> ItemAppearing?.Invoke(this, new ItemVisibilityEventArgs(cell.BindingContext, TemplatedItems.GetGlobalIndexOfItem(cell?.BindingContext)));

		/// <summary>Internal API for Microsoft.Maui.Controls platform use.</summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		/// <param name="cell">Internal parameter for platform use.</param>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendCellDisappearing(Cell cell)
			=> ItemDisappearing?.Invoke(this, new ItemVisibilityEventArgs(cell.BindingContext, TemplatedItems.GetGlobalIndexOfItem(cell?.BindingContext)));

		/// <param name="args">The event arguments.</param>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendScrolled(ScrolledEventArgs args)
			=> Scrolled?.Invoke(this, args);

		/// <summary>
		/// Whether <see cref="Scrolled"/> has subscribers. <see cref="SendScrolled"/> only raises that event,
		/// so platform code can skip building <see cref="ScrolledEventArgs"/> when this is <see langword="false"/>.
		/// </summary>
		internal bool HasScrolledObservers => Scrolled is not null;

		/// <summary>Internal API for Microsoft.Maui.Controls platform use.</summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendRefreshing()
		{
			BeginRefresh();
		}

		/// <summary>Enters the refreshing state by setting the <see cref="Microsoft.Maui.Controls.ListView.IsRefreshing"/> property to <see langword="true"/>.</summary>
		public void BeginRefresh()
		{
			if (!RefreshAllowed)
				return;

			SetValue(IsRefreshingProperty, BooleanBoxes.TrueBox, SetterSpecificity.FromHandler);
			OnRefreshing(EventArgs.Empty);

			ICommand command = RefreshCommand;
			command?.Execute(null);
		}

		/// <summary>Exits the refreshing state by setting the <see cref="Microsoft.Maui.Controls.ListView.IsRefreshing"/> property to <see langword="false"/>.</summary>
		public void EndRefresh()
		{
			SetValue(IsRefreshingProperty, BooleanBoxes.FalseBox, SetterSpecificity.FromHandler);
		}

		public event EventHandler<ItemVisibilityEventArgs> ItemAppearing;

		public event EventHandler<ItemVisibilityEventArgs> ItemDisappearing;

		public event EventHandler<SelectedItemChangedEventArgs> ItemSelected;

		public event EventHandler<ItemTappedEventArgs> ItemTapped;

		public event EventHandler<ScrolledEventArgs> Scrolled;

		public event EventHandler Refreshing;

		/// <summary>
		/// Scrolls to the specified item with the specified scroll position and animation setting.
		/// </summary>
		public void ScrollTo(object item, ScrollToPosition position, bool animated)
		{
			if (!Enum.IsDefined(typeof(ScrollToPosition), position))
				throw new ArgumentException("position is not a valid ScrollToPosition", nameof(position));

			var args = new ScrollToRequestedEventArgs(item, position, animated);
			if (IsPlatformEnabled)
				OnScrollToRequested(args);
			else
				_pendingScroll = args;
		}

		/// <summary>
		/// Scrolls to the specified item and group with the specified scroll position and animation setting.
		/// </summary>
		public void ScrollTo(object item, object group, ScrollToPosition position, bool animated)
		{
			if (!IsGroupingEnabled)
				throw new InvalidOperationException("Grouping is not enabled");
			if (!Enum.IsDefined(typeof(ScrollToPosition), position))
				throw new ArgumentException("position is not a valid ScrollToPosition", nameof(position));

			var args = new ScrollToRequestedEventArgs(item, group, position, animated);
			if (IsPlatformEnabled)
				OnScrollToRequested(args);
			else
				_pendingScroll = args;
		}

		protected override Cell CreateDefault(object item)
		{
#pragma warning disable CS0618 // Type or member is obsolete
			TextCell textCell = new TextCell();
			textCell.SetBinding(TextCell.TextProperty, static (object cell) => cell, BindingMode.OneWay, _toStringValueConverter);
#pragma warning restore CS0618 // Type or member is obsolete
			return textCell;
		}

		[Obsolete("Use MeasureOverride instead")]
		protected override SizeRequest OnMeasure(double widthConstraint, double heightConstraint)
		{
			var minimumSize = new Size(40, 40);
			Size request;

			var scaled = DeviceDisplay.MainDisplayInfo.GetScaledScreenSize();
			double width = Math.Min(scaled.Width, scaled.Height);

			var list = ItemsSource as IList;
			if (list != null && HasUnevenRows == false && RowHeight > 0 && !IsGroupingEnabled)
			{
				// we can calculate this
				request = new Size(width, list.Count * RowHeight);
			}
			else
			{
				// probably not worth it
				request = new Size(width, Math.Max(scaled.Width, scaled.Height));
			}

			return new SizeRequest(request, minimumSize);
		}

		protected override void SetupContent(Cell content, int index)
		{
			base.SetupContent(content, index);
#pragma warning disable CS0618 // Type or member is obsolete
			if (content is ViewCell viewCell && viewCell.View != null && HasUnevenRows)
				viewCell.View.ComputedConstraint = LayoutConstraint.None;
#pragma warning restore CS0618 // Type or member is obsolete

			if (content != null)
			{
				_visualChildren.Add(content);
				content.Parent = this;
				VisualDiagnostics.OnChildAdded(this, content);
			}
		}

		protected override void UnhookContent(Cell content)
		{
			base.UnhookContent(content);

			if (content == null)
				return;
			var index = _visualChildren.IndexOf(content);
			if (index == -1)
				return;
			_visualChildren.RemoveAt(index);
			content.Parent = null;
			VisualDiagnostics.OnChildRemoved(this, content, index);

		}

		/// <summary>Internal API for Microsoft.Maui.Controls platform use.</summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		/// <param name="item">Internal parameter for platform use.</param>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public Cell CreateDefaultCell(object item)
		{
			return CreateDefault(item);
		}

		/// <summary>Internal API for Microsoft.Maui.Controls platform use.</summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		/// <param name="cell">Internal parameter for platform use.</param>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public string GetDisplayTextFromGroup(object cell)
		{
			int groupIndex = TemplatedItems.GetGlobalIndexOfGroup(cell);

			if (groupIndex == -1)
				return cell.ToString();

			var group = TemplatedItems.GetGroup(groupIndex);

			string displayBinding = null;

			if (GroupDisplayBinding != null)
				displayBinding = group.Name;

			if (GroupShortNameBinding != null)
				displayBinding = group.ShortName;

			// TODO: what if they set both? should it default to the ShortName, like it will here?
			// ShortNames binding did not appear to be functional before.
			return displayBinding;
		}

		/// <summary>
		/// Notifies that a row was tapped at the specified group and item index.
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void NotifyRowTapped(int groupIndex, int inGroupIndex, Cell cell = null)
		{
			var group = TemplatedItems.GetGroup(groupIndex);

			bool changed = _previousGroupSelected != groupIndex || _previousRowSelected != inGroupIndex;

			_previousRowSelected = inGroupIndex;
			_previousGroupSelected = groupIndex;

			// A11y: Keyboards and screen readers can deselect items, allowing -1 to be possible
			if (cell == null && inGroupIndex >= 0)
			{
				cell = group[inGroupIndex];
			}

			// Set SelectedItem before any events so we don't override any changes they may have made.
			if (SelectionMode != ListViewSelectionMode.None)
				SetValueCore(SelectedItemProperty, cell?.BindingContext, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource | (changed ? SetValueFlags.RaiseOnEqual : 0), SetValuePrivateFlags.Default, SetterSpecificity.FromHandler);

			cell?.OnTapped();

			ItemTapped?.Invoke(this, new ItemTappedEventArgs(ItemsSource.Cast<object>().ElementAt(groupIndex), cell?.BindingContext, TemplatedItems.GetGlobalIndexOfItem(cell?.BindingContext)));
		}

		/// <summary>
		/// Notifies that a row was tapped at the specified group and item index with context menu request state.
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void NotifyRowTapped(int groupIndex, int inGroupIndex, Cell cell, bool isContextMenuRequested)
		{
			var group = TemplatedItems.GetGroup(groupIndex);

			bool changed = _previousGroupSelected != groupIndex || _previousRowSelected != inGroupIndex;

			_previousRowSelected = inGroupIndex;
			_previousGroupSelected = groupIndex;

			// A11y: Keyboards and screen readers can deselect items, allowing -1 to be possible
			if (cell == null && inGroupIndex >= 0 && group.Count > inGroupIndex)
			{
				cell = group[inGroupIndex];
			}

			// Set SelectedItem before any events so we don't override any changes they may have made.
			if (SelectionMode != ListViewSelectionMode.None)
				SetValueCore(SelectedItemProperty, cell?.BindingContext, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource | (changed ? SetValueFlags.RaiseOnEqual : 0), SetValuePrivateFlags.Default, SetterSpecificity.FromHandler);

			if (isContextMenuRequested || cell == null)
			{
				return;
			}

			cell.OnTapped();

			var itemSource = ItemsSource?.Cast<object>().ToList();
			object tappedGroup = null;
			if (itemSource?.Count > groupIndex)
			{
				tappedGroup = itemSource.ElementAt(groupIndex);
			}

			ItemTapped?.Invoke(this,
				new ItemTappedEventArgs(tappedGroup, cell.BindingContext,
					TemplatedItems.GetGlobalIndexOfItem(cell?.BindingContext)));
		}

		/// <summary>
		/// Notifies that a row was tapped at the specified index.
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void NotifyRowTapped(int index, Cell cell = null)
		{
			if (IsGroupingEnabled)
			{
				int leftOver;
				int groupIndex = TemplatedItems.GetGroupIndexFromGlobal(index, out leftOver);

				NotifyRowTapped(groupIndex, leftOver - 1, cell);
			}
			else
				NotifyRowTapped(0, index, cell);
		}

		/// <summary>
		/// Notifies that a row was tapped at the specified index with context menu request state.
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void NotifyRowTapped(int index, Cell cell, bool isContextmenuRequested)
		{
			if (IsGroupingEnabled)
			{
				int leftOver;
				int groupIndex = TemplatedItems.GetGroupIndexFromGlobal(index, out leftOver);

				NotifyRowTapped(groupIndex, leftOver - 1, cell, isContextmenuRequested);
			}
			else
				NotifyRowTapped(0, index, cell, isContextmenuRequested);
		}

		internal override void OnIsPlatformEnabledChanged()
		{
			base.OnIsPlatformEnabledChanged();

			if (IsPlatformEnabled && _pendingScroll != null)
			{
				OnScrollToRequested(_pendingScroll);
				_pendingScroll = null;
			}
		}

		[EditorBrowsable(EditorBrowsableState.Never)]
		public event EventHandler<ScrollToRequestedEventArgs> ScrollToRequested;

		void OnCommandCanExecuteChanged(object sender, EventArgs eventArgs)
		{
			RefreshAllowed = RefreshCommand != null && RefreshCommand.CanExecute(null);
		}

		static void OnFooterChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var lv = (ListView)bindable;
			lv.OnHeaderOrFooterChanged(ref lv._footerElement, "FooterElement", newValue, lv.FooterTemplate, false);
		}

		static void OnFooterTemplateChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var lv = (ListView)bindable;
			lv.OnHeaderOrFooterChanged(ref lv._footerElement, "FooterElement", lv.Footer, (DataTemplate)newValue, true);
		}

		static void OnGroupDisplayBindingChanged(BindableObject bindable, BindingBase oldValue, BindingBase newValue)
		{
			var lv = (ListView)bindable;
			if (newValue != null && lv.GroupHeaderTemplate != null)
			{
				lv.GroupHeaderTemplate = null;
				MauiLogger<ListView>.Log(LogLevel.Warning, "GroupHeaderTemplate and GroupDisplayBinding cannot be set at the same time, setting GroupHeaderTemplate to null");
			}
		}

		static void OnGroupHeaderTemplateChanged(BindableObject bindable, object oldvalue, object newValue)
		{
			var lv = (ListView)bindable;
			if (newValue != null && lv.GroupDisplayBinding != null)
			{
				lv.GroupDisplayBinding = null;
				MauiLogger<ListView>.Log(LogLevel.Warning, "GroupHeaderTemplate and GroupDisplayBinding cannot be set at the same time, setting GroupDisplayBinding to null");
			}
		}

		static void OnHeaderChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var lv = (ListView)bindable;
			lv.OnHeaderOrFooterChanged(ref lv._headerElement, "HeaderElement", newValue, lv.HeaderTemplate, false);
		}

		void OnHeaderOrFooterChanged(ref Element storage, string property, object dataObject, DataTemplate template, bool templateChanged)
		{
			if (dataObject == null)
			{
				if (!templateChanged)
				{
					OnPropertyChanging(property);
					storage = null;
					OnPropertyChanged(property);
				}

				return;
			}

			if (template == null)
			{
				var view = dataObject as Element;
				if (view == null || view is Page)
					view = new Label { Text = dataObject.ToString() };

				view.Parent = this;
				OnPropertyChanging(property);
				storage = view;
				OnPropertyChanged(property);
			}
			else if (storage == null || templateChanged)
			{
				OnPropertyChanging(property);
				storage = template.CreateContent() as Element;
				if (storage != null)
				{
					storage.BindingContext = dataObject;
					storage.Parent = this;
				}
				OnPropertyChanged(property);
			}
			else
			{
				storage.BindingContext = dataObject;
			}
		}

		static void OnHeaderTemplateChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var lv = (ListView)bindable;
			lv.OnHeaderOrFooterChanged(ref lv._headerElement, "HeaderElement", lv.Header, (DataTemplate)newValue, true);
		}

		static void OnRefreshCommandChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var lv = (ListView)bindable;
			var oldCommand = (ICommand)oldValue;
			var command = (ICommand)newValue;

			lv.OnRefreshCommandChanged(oldCommand, command);
		}

		void OnRefreshCommandChanged(ICommand oldCommand, ICommand newCommand)
		{
			if (oldCommand != null)
			{
				_refreshCommandSubscription?.Dispose();
				_refreshCommandSubscription = null;
			}

			if (newCommand != null)
			{
				_refreshCommandSubscription = new WeakCommandSubscription(this, newCommand, OnCommandCanExecuteChanged);
				RefreshAllowed = newCommand.CanExecute(null);
			}
			else
			{
				RefreshAllowed = true;
			}
		}

		void OnRefreshing(EventArgs e)
			=> Refreshing?.Invoke(this, e);

		void OnScrollToRequested(ScrollToRequestedEventArgs e)
			=> ScrollToRequested?.Invoke(this, e);

		static void OnSelectedItemChanged(BindableObject bindable, object oldValue, object newValue)
			=> ((ListView)bindable).ItemSelected?.Invoke(bindable, new SelectedItemChangedEventArgs(newValue, ((ListView)bindable).TemplatedItems.GetGlobalIndexOfItem(newValue)));

		static bool ValidateHeaderFooterTemplate(BindableObject bindable, object value)
		{
			if (value == null)
				return true;
			var template = (DataTemplate)value;
			return template.CreateContent() is View;
		}

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, ListView> On<T>() where T : IConfigPlatform
		{
			return _platformConfigurationRegistry.Value.On<T>();
		}

		protected override bool ValidateItemTemplate(DataTemplate template)
		{
			var isRetainStrategy = CachingStrategy == ListViewCachingStrategy.RetainElement;
			var isDataTemplateSelector = ItemTemplate is DataTemplateSelector;
			if (isRetainStrategy && isDataTemplateSelector)
				return false;

			return true;
		}
	}
}
