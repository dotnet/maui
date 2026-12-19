#nullable disable
using System;
using System.Runtime.CompilerServices;
using Android.Content;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Controls.Internals;
using AView = Android.Views.View;
using Object = Java.Lang.Object;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public class EmptyViewAdapter : RecyclerView.Adapter
	{
		internal const string UseLegacyVerticalEmptyViewAllocationSwitch =
			"Microsoft.Maui.Controls.Android.UseLegacyVerticalEmptyViewAllocation";

		readonly bool _useLegacyVerticalEmptyViewAllocation;
		double? _headerHeight;
		int? _headerTemplateHeight;
		int? _headerWidth;
		int _headerViewType;
		object _headerView;
		DataTemplate _headerViewTemplate;

		double? _footerHeight;
		int? _footerTemplateHeight;
		int? _footerWidth;
		int _footerViewType;
		object _footerView;
		DataTemplate _footerViewTemplate;

		int _emptyItemViewType;
		object _emptyView;
		DataTemplate _emptyViewTemplate;
		bool _emptyViewLayoutPending;
		bool _customSideReportPending;

		// The view types are negative and never reused, so they can't match the view types of the items adapter,
		// whose view holders RecyclerView reuses from the same pool when it swaps between the two adapters
		int _lastViewType = -1;

		public object Header
		{
			get => _headerView;
			set
			{
				_headerView = value;
				_headerViewType = NextViewType();
				_headerHeight = null;
				_headerTemplateHeight = null;
				_headerWidth = null;
			}
		}

		public DataTemplate HeaderTemplate
		{
			get => _headerViewTemplate;
			set
			{
				_headerViewTemplate = value;
				_headerViewType = NextViewType();
				_headerHeight = null;
				_headerTemplateHeight = null;
				_headerWidth = null;
			}
		}

		public object Footer
		{
			get => _footerView;
			set
			{
				_footerView = value;
				_footerViewType = NextViewType();
				_footerHeight = null;
				_footerTemplateHeight = null;
				_footerWidth = null;
			}
		}

		public DataTemplate FooterTemplate
		{
			get => _footerViewTemplate;
			set
			{
				_footerViewTemplate = value;
				_footerViewType = NextViewType();
				_footerHeight = null;
				_footerTemplateHeight = null;
				_footerWidth = null;
			}
		}


		public object EmptyView
		{
			get => _emptyView;
			set
			{
				_emptyView = value;

				// Change _itemViewType to force OnCreateViewHolder to run again and use this new EmptyView
				_emptyItemViewType = NextViewType();
			}
		}

		public DataTemplate EmptyViewTemplate
		{
			get => _emptyViewTemplate;
			set
			{
				_emptyViewTemplate = value;

				// Change _itemViewType to force OnCreateViewHolder to run again and use this new template
				_emptyItemViewType = NextViewType();
			}
		}

		protected readonly ItemsView ItemsView;
		public override int ItemCount => 1 + ((Header != null || HeaderTemplate != null) ? 1 : 0) + ((Footer != null || FooterTemplate != null) ? 1 : 0);

		internal double RecyclerViewHeight { get; set; }

		internal double RecyclerViewWidth { get; set; }

		public EmptyViewAdapter(ItemsView itemsView)
		{
			ItemsView = itemsView;
			_useLegacyVerticalEmptyViewAllocation =
				AppContext.TryGetSwitch(UseLegacyVerticalEmptyViewAllocationSwitch, out bool enabled) && enabled;

			_headerViewType = NextViewType();
			_emptyItemViewType = NextViewType();
			_footerViewType = NextViewType();
		}

		// -1 is RecyclerView.InvalidType, so the first view type is -2
		int NextViewType() => --_lastViewType;

		sealed class CustomSideObserver : Object, RecyclerView.IOnChildAttachStateChangeListener, AView.IOnLayoutChangeListener
		{
			static readonly ConditionalWeakTable<RecyclerView, CustomSideObserver> ObservedParents = new();
			static readonly CustomSideObserver Instance = new();

			internal static void Observe(RecyclerView parent) =>
				ObservedParents.GetValue(parent, static recyclerView =>
				{
					recyclerView.AddOnChildAttachStateChangeListener(Instance);
					// The header may already be attached when RecyclerView creates the EmptyView.
					for (int i = 0; i < recyclerView.ChildCount; i++)
						Instance.OnChildViewAttachedToWindow(recyclerView.GetChildAt(i));

					return Instance;
				});

			public void OnChildViewAttachedToWindow(AView view)
			{
				if (view is not (SideItemContentView or SideTextView) &&
					FindAttachedHolder(view, out var adapter, out var parent) is { } holder &&
					adapter.IsCurrentSideHolder(parent, holder, holder.BindingAdapterPosition))
				{
					view.AddOnLayoutChangeListener(this);
					// Reused holders can otherwise skip layout when their previous bounds still fit.
					view.ForceLayout();
				}
			}

			public void OnChildViewDetachedFromWindow(AView view) => view.RemoveOnLayoutChangeListener(this);

			public void OnLayoutChange(AView view, int left, int top, int right, int bottom,
				int oldLeft, int oldTop, int oldRight, int oldBottom) => ReportAttachedSideSize(view);
		}

		public override void OnViewRecycled(Object holder)
		{
			if (holder is TemplatedItemViewHolder templatedItemViewHolder)
			{
				templatedItemViewHolder.Recycle(ItemsView);
			}
			else if (holder is SimpleViewHolder emptyViewHolder)
			{
				if (emptyViewHolder.ItemView is SideItemContentView side)
				{
					if (GetType() == typeof(EmptyViewAdapter))
						side.Recycle();
					else
						side.SuspendDirectSide();
				}

				emptyViewHolder.Recycle(ItemsView);
			}

			base.OnViewRecycled(holder);
		}

		public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
		{
			if (IsHeader(position))
			{
				BindSideHolder(holder, Header);
				return;
			}

			if (IsFooter(position))
			{
				BindSideHolder(holder, Footer);
				return;
			}

			if (IsEmpty(position))
			{
				if (holder is SimpleViewHolder emptyViewHolder && emptyViewHolder.View != null)
				{
					if (emptyViewHolder.ItemView is EmptyViewContentView { View: null } emptyContent)
						emptyContent.RealizeContent(emptyViewHolder.View, ItemsView);

					// For templated empty views, this will happen on bind. But if we just have a plain-old View,
					// we need to add it as a "child" of the ItemsView here so that stuff like Visual and FlowDirection
					// propagate to the controls in the EmptyView
					if (emptyViewHolder.View.Parent != ItemsView)
						ItemsView.AddLogicalChild(emptyViewHolder.View);
				}
				else if (holder is TemplatedItemViewHolder templatedItemViewHolder && EmptyViewTemplate != null)
				{
					// Use EmptyView as the binding context for the template
					templatedItemViewHolder.Bind(EmptyView, ItemsView);
				}
			}
		}

		void BindSideHolder(RecyclerView.ViewHolder holder, object content)
		{
			if (holder is SimpleViewHolder simple && holder.ItemView is SideItemContentView side)
			{
				RestoreDirectSide(side, simple);
			}

			if (holder is TemplatedItemViewHolder templated)
			{
				BindTemplatedItemViewHolder(templated, content);
			}
		}

		void RestoreDirectSide(SideItemContentView side, SimpleViewHolder holder)
		{
			if (side.View is null)
				side.RealizeContent(holder.View, ItemsView);
			else if (!side.ResumeDirectSide())
				return;

			var children = ItemsView.LogicalChildrenInternal;
			for (int i = 0; i < children.Count; i++)
			{
				if (ReferenceEquals(children[i], holder.View))
					return;
			}

			ItemsView.AddLogicalChild(holder.View);
		}

		public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
		{
			var context = parent.Context;

			if (viewType == _headerViewType)
			{
				return CreateHeaderFooterViewHolder(Header, HeaderTemplate, context);
			}

			if (viewType == _footerViewType)
			{
				return CreateHeaderFooterViewHolder(Footer, FooterTemplate, context);
			}

			if (viewType == _emptyItemViewType)
			{
				return CreateEmptyViewHolder(EmptyView, EmptyViewTemplate, parent);
			}

			return CreateEmptyViewHolder(EmptyView, EmptyViewTemplate, parent);
		}

		public override int GetItemViewType(int position)
		{
			if (IsHeader(position))
			{
				return _headerViewType;
			}

			if (IsFooter(position))
			{
				return _footerViewType;
			}

			if (IsEmpty(position))
			{
				return _emptyItemViewType;
			}

			return base.GetItemViewType(position);
		}

		protected RecyclerView.ViewHolder CreateHeaderFooterViewHolder(object content, DataTemplate template, Context context)
		{
			if (template != null)
			{
				var itemContentView = new SideItemContentView(context);
				return new TemplatedItemViewHolder(itemContentView, template, isSelectionEnabled: false);
			}

			if (content is View formsView)
			{
				// Propagate the binding context, visual, etc. from the ItemsView to the header/footer
				var itemContentView = new SideItemContentView(context);
				itemContentView.RealizeContent(formsView, ItemsView);
				ItemsView.AddLogicalChild(formsView);

				return new SimpleViewHolder(itemContentView, formsView);
			}

			// No template, Footer is not a Forms View, so just display Footer.ToString
			return new SimpleViewHolder(new SideTextView(context)
			{
				Text = content?.ToString(),
				Gravity = GravityFlags.Center
			}, null);
		}

		protected RecyclerView.ViewHolder CreateEmptyViewHolder(object content, DataTemplate template, ViewGroup parent)
		{
			if (GetType() != typeof(EmptyViewAdapter) && parent is RecyclerView recyclerView)
				CustomSideObserver.Observe(recyclerView);

			var context = parent.Context;
			RecyclerView.ViewHolder holder = null;
			double MeasureWidth() => GetWidth(parent, holder);

			if (template == null)
			{
				if (content is not View formsView)
				{
					// No template, EmptyView is not a Forms View, so just display EmptyView.ToString
					holder = SimpleViewHolder.FromText(content?.ToString(), context, MeasureWidth, () => GetHeight(parent), ItemsView, isEmptyView: true);
				}
				else
				{
					holder = SimpleViewHolder.FromFormsView(formsView, context, MeasureWidth, () => GetHeight(parent), ItemsView, isEmptyView: true);
				}
			}
			else
			{
				var itemContentView = new EmptyViewContentView(context, MeasureWidth, () => GetHeight(parent));
				holder = new TemplatedItemViewHolder(itemContentView, template, isSelectionEnabled: false);
			}

			return holder;
		}

		protected void BindTemplatedItemViewHolder(TemplatedItemViewHolder templatedItemViewHolder, object context)
		{
			templatedItemViewHolder.Bind(context, ItemsView);
		}

		bool IsHeader(int position)
		{
			if (Header == null && HeaderTemplate == null)
				return false;

			return position == 0;
		}

		bool IsFooter(int position)
		{
			if (Footer == null && FooterTemplate == null)
				return false;

			return position == ItemCount - 1;
		}

		bool IsEmpty(int position)
		{
			if (EmptyView == null && EmptyViewTemplate == null)
				return false;

			return (Header == null && HeaderTemplate == null) ? position == 0 : position == 1;
		}

		int GetHeight(ViewGroup parent)
		{
			int height = (int)RecyclerViewHeight;

			if (height <= 0)
				height = parent.MeasuredHeight;

			// In a horizontal layout the header and footer sit beside the EmptyView, not above/below it,
			// so their heights must not reduce the EmptyView height.
			if (!IsVerticalItemsLayout())
			{
				return height;
			}

			if ((HeaderTemplate is not null && !_headerTemplateHeight.HasValue) ||
				(FooterTemplate is not null && !_footerTemplateHeight.HasValue))
			{
				TryScheduleCustomSideSizeReport(parent);
			}

			// Selectors need the actual item and container; use only their realized measurement.
			if ((HeaderTemplate is DataTemplateSelector && !_headerTemplateHeight.HasValue) ||
				(FooterTemplate is DataTemplateSelector && !_footerTemplateHeight.HasValue))
			{
				return 0;
			}

			// Preserve the first allocation for plain templates without binding an undisplayed view.
			var headerHeight = _headerTemplateHeight.HasValue ? 0 : (_headerHeight ??= MeasureHeight(HeaderTemplate ?? Header, HeaderTemplate is not null));
			var footerHeight = _footerTemplateHeight.HasValue ? 0 : (_footerHeight ??= MeasureHeight(FooterTemplate ?? Footer, FooterTemplate is not null));
			if (double.IsNaN(headerHeight) || double.IsNaN(footerHeight))
			{
				// A template can get its height from binding. Leave room to realize it.
				return 0;
			}

			var headerFooterHeight = parent.Context.ToPixels(headerHeight + footerHeight) +
				_headerTemplateHeight.GetValueOrDefault() + _footerTemplateHeight.GetValueOrDefault();
			return Math.Abs((int)(height - headerFooterHeight));
		}

		int GetWidth(ViewGroup parent, RecyclerView.ViewHolder holder)
		{
			int width = (int)RecyclerViewWidth;

			if (width <= 0)
				width = parent.MeasuredWidth;

			// In a vertical layout the header and footer stack above/below the EmptyView, so the full width is available.
			if (IsVerticalItemsLayout())
			{
				return width;
			}

			// Leave room for the layout manager to realize an unmeasured side item, even if it comes after the EmptyView.
			if ((IsHeader(0) && !_headerWidth.HasValue) || (IsFooter(ItemCount - 1) && !_footerWidth.HasValue))
			{
				TryScheduleCustomSideSizeReport(parent);
				return 0;
			}

			var consumed = _headerWidth.GetValueOrDefault() + _footerWidth.GetValueOrDefault();
			if (parent is RecyclerView recyclerView)
				consumed += GetTotalItemSpacing(recyclerView, holder);
			return Math.Max(0, width - consumed);
		}

		internal void TryScheduleCustomSideSizeReport(ViewGroup viewGroup)
		{
			if (_customSideReportPending || GetType() == typeof(EmptyViewAdapter) || viewGroup is not RecyclerView parent)
				return;

			ScheduleCustomSideSizeReport(parent);
		}

		void ScheduleCustomSideSizeReport(RecyclerView parent)
		{
			// A rebind can leave a custom holder's bounds unchanged. Look for it after the current layout pass.
			_customSideReportPending = true;
			parent.Post(() =>
			{
				_customSideReportPending = false;
				if (parent.GetLayoutManager() is not { } layoutManager)
					return;

				for (int i = 0, count = layoutManager.ChildCount; i < count; i++)
				{
					var view = layoutManager.GetChildAt(i);
					if (parent.GetChildViewHolder(view) is { } holder && holder.BindingAdapter == this)
					{
						ReportSideSize(parent, holder);
					}
				}
			});
		}

		int GetTotalItemSpacing(RecyclerView parent, RecyclerView.ViewHolder holder)
		{
			int halfGap = 0;
			int count = parent.ItemDecorationCount;
			for (int i = 0; i < count; i++)
			{
				if (parent.GetItemDecorationAt(i) is SpacingItemDecoration spacing)
				{
					halfGap += spacing.HorizontalOffset;
				}
			}

			int itemCount = ItemCount;
			int gaps = itemCount - 1;
			if (halfGap != 0 && parent.GetAdapter() is { } root && root != this && holder?.BindingAdapter == this)
			{
				int absolutePosition = holder.AbsoluteAdapterPosition;
				int localPosition = holder.BindingAdapterPosition;
				int firstPosition = absolutePosition - localPosition;
				int rootItemCount = root.ItemCount;
				if (localPosition >= 0 && localPosition < itemCount && firstPosition >= 0 && firstPosition + itemCount <= rootItemCount)
				{
					// Include a gap at each adjacent adapter boundary, but not gaps between sibling items.
					if (firstPosition > 0)
						gaps++;
					if (firstPosition + itemCount < rootItemCount)
						gaps++;
				}
			}

			return 2 * halfGap * gaps;
		}

		internal void ReportSideSize(RecyclerView parent, RecyclerView.ViewHolder holder)
		{
			int position = holder.BindingAdapterPosition;
			bool isHeader = IsHeader(position);
			if (holder.BindingAdapter != this || !IsCurrentSideHolder(parent, holder, position))
				return;

			bool vertical = IsVerticalItemsLayout();
			if (vertical && (isHeader ? HeaderTemplate : FooterTemplate) is null)
				return;

			ref int? sideWidth = ref (isHeader ? ref _headerWidth : ref _footerWidth);
			ref int? templateHeight = ref (isHeader ? ref _headerTemplateHeight : ref _footerTemplateHeight);
			ref int? sideSize = ref (vertical ? ref templateHeight : ref sideWidth);
			int size = vertical ? holder.ItemView.MeasuredHeight : holder.ItemView.MeasuredWidth;
			if (sideSize == size)
				return;

			sideSize = size;

			if (!_emptyViewLayoutPending)
			{
				ScheduleEmptyViewLayout(parent);
			}
		}

		void ScheduleEmptyViewLayout(RecyclerView parent)
		{
			// A footer can be measured after the EmptyView. Request its next measure outside the current pass.
			_emptyViewLayoutPending = true;
			parent.Post(() =>
			{
				_emptyViewLayoutPending = false;
				InvalidateEmptyView(parent);
			});
		}

		internal static void InvalidateHorizontalEmptyViews(RecyclerView parent)
		{
			if (parent.GetAdapter() is EmptyViewAdapter adapter)
			{
				if (!adapter.IsVerticalItemsLayout())
					adapter.InvalidateEmptyView(parent);
				return;
			}

			for (int i = 0, count = parent.ChildCount; i < count; i++)
			{
				var child = parent.GetChildAt(i);
				if (parent.GetChildViewHolder(child) is { BindingAdapter: EmptyViewAdapter nested } holder &&
					nested.IsEmpty(holder.BindingAdapterPosition) && !nested.IsVerticalItemsLayout())
				{
					child.RequestLayout();
				}
			}
		}

		void InvalidateEmptyView(RecyclerView parent)
		{
			if ((EmptyView is null && EmptyViewTemplate is null) || parent.GetAdapter() is not { } root)
				return;

			int emptyPosition = IsHeader(0) ? 1 : 0;
			if (root == this)
			{
				parent.FindViewHolderForAdapterPosition(emptyPosition)?.ItemView.RequestLayout();
				return;
			}

			for (int i = 0, count = parent.ChildCount; i < count; i++)
			{
				var child = parent.GetChildAt(i);
				if (parent.GetChildViewHolder(child) is { } holder && holder.BindingAdapter == this &&
					holder.BindingAdapterPosition == emptyPosition)
				{
					child.RequestLayout();
					return;
				}
			}
		}

		double MeasureHeight(object item, bool isTemplate)
		{
			if (item is DataTemplate template and not DataTemplateSelector)
				item = template.CreateContent() as IView;

			if (item is IView viewToMeasure)
			{
				if (viewToMeasure.Handler is null)
				{
					TemplateHelpers.GetHandler(viewToMeasure as View, ItemsView.FindMauiContext());
				}

				double height = viewToMeasure.Measure(double.PositiveInfinity, double.PositiveInfinity).Height;
				// The compatibility switch retains the unbound estimate for plain vertical templates,
				// even when this leaves no space to realize a footer below the EmptyView.
				// An explicit, unbound height constrains the root even when descendants have bindings.
				if (!isTemplate || _useLegacyVerticalEmptyViewAllocation || height > 0 ||
					(viewToMeasure is VisualElement { HeightRequest: 0 } fixedHeight && !fixedHeight.GetIsBound(VisualElement.HeightRequestProperty)) ||
					(viewToMeasure is Element element && !HasPotentialSizingBindings(element, !ItemsView.IsEnabled)))
				{
					return height;
				}

				return double.NaN;
			}

			if (item is string text)
			{
				Label label = new Label { Text = text };
				TemplateHelpers.GetHandler(label, ItemsView.FindMauiContext());

				return label.Measure(double.PositiveInfinity, double.PositiveInfinity).Height;
			}

			return isTemplate ? double.NaN : 0;
		}

		static bool HasPotentialSizingBindings(Element element, bool inheritsDisabled)
		{
			// The speculative template has not yet inherited its parent's disabled state.
			if (inheritsDisabled && element is VisualElement { IsEnabled: true } visual &&
				(HasPotentialSizingDisabledState(visual) || HasPotentialSizingTrigger(visual, inheritedIsEnabledOnly: true)))
			{
				return true;
			}

			// A leaf subclass can change its height when its bound IsEnabled is coerced on attachment.
			if (inheritsDisabled && element is Layout { Count: 0, IsEnabled: true } &&
				element is Grid or VerticalStackLayout or HorizontalStackLayout &&
				element.GetType() != typeof(Grid) && element.GetType() != typeof(VerticalStackLayout) &&
				element.GetType() != typeof(HorizontalStackLayout) &&
				element.GetIsBound(VisualElement.IsEnabledProperty))
			{
				return true;
			}

			bool hasStatesOrTriggers = element is Layout layout && HasStatesOrTriggers(layout);
			// Row definitions are not logical children of their Grid.
			if (element is Grid gridWithDefinitions && HasPotentialSizingRowBindings(gridWithDefinitions, hasStatesOrTriggers))
				return true;

			// IsEnabled can affect sizing indirectly through visual-state or trigger setters.
			bool hasBoundPaintOnlyIsEnabled = false;
			if (hasStatesOrTriggers && element.GetIsBound(VisualElement.IsEnabledProperty))
			{
				if (element is not Layout { Count: 0 } leaf ||
					(leaf.GetType() != typeof(Grid) && leaf.GetType() != typeof(VerticalStackLayout) &&
						leaf.GetType() != typeof(HorizontalStackLayout)) ||
					!HasOnlyPaintVisualStates(leaf))
					return true;

				hasBoundPaintOnlyIsEnabled = true;
			}

			bool hasBindings = element switch
			{
				// Keep the broader exemptions limited to plain, childless Grid templates.
				Grid { Count: 0 } grid when element.GetType() == typeof(Grid) && !hasStatesOrTriggers &&
					grid.GetIsBound(View.MarginProperty) && grid.Margin.IsEmpty && HasNoGridDefinitions(grid) =>
					element.HasBindingsOtherThan(static (property, binding) => IsDefinitionlessLeafGridNonSizingBinding(property, binding) ||
						(property == View.MarginProperty &&
							binding is Binding { Path: ".", Source: Thickness { IsEmpty: true }, Converter: null })),
				Grid { Count: 0 } grid when element.GetType() == typeof(Grid) && !hasStatesOrTriggers =>
					element.HasBindingsOtherThan(HasNoGridDefinitions(grid)
						? IsDefinitionlessLeafGridNonSizingBinding
						: HasOnlyUnboundAutoRows(grid)
							? grid.RowDefinitions.Count == 1 && !grid.RowDefinitions[0].GetIsBound(RowDefinition.HeightProperty)
								? static (property, binding) => IsAutoRowLeafGridNonSizingBinding(property, binding) ||
									(property == Grid.RowSpacingProperty && IsLiteralGridSpacingBinding(binding))
								: IsAutoRowLeafGridNonSizingBinding
							: IsPlainLeafGridNonSizingBinding),
				Grid { Count: 0 } grid when element.GetType() == typeof(Grid) =>
					element.HasBindingsOtherThan(HasPotentialSizingTrigger(grid)
						? static (property, binding) =>
							(((property != VisualElement.ZIndexProperty && property != Element.AutomationIdProperty) ||
								HasExplicitSource(binding)) &&
								IsLeafGridNonSizingBinding(property, binding)) ||
							(IsPresentationProperty(property) && HasExplicitSource(binding))
						: static (property, binding) => IsLeafGridNonSizingBinding(property, binding) ||
							IsPresentationProperty(property)),
				Grid { Count: 0 } grid when !hasStatesOrTriggers && !inheritsDisabled && HasNoGridDefinitions(grid) =>
					element.HasBindingsOtherThan(static (property, binding) =>
						IsLiteralElementIdBinding(property, binding) ||
						(property == VisualElement.ZIndexProperty || property == Element.AutomationIdProperty ||
							property == VisualElement.BackgroundProperty || IsTransformProperty(property)) &&
							HasExplicitSource(binding) ||
						IsExplicitSourceLeafGridBinding(property, binding) ||
						(IsSemanticTextProperty(property) && binding is Binding
						{
							Path: ".", Source: string, Converter: null, StringFormat: null,
							Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime
						}) ||
						(property == VisualElement.WidthRequestProperty && HasExplicitSource(binding))),
				Grid { Count: 0 } => element.HasBindingsOtherThan(hasStatesOrTriggers
					? IsExplicitSourceLeafGridBinding
					: static (property, binding) => ((property == VisualElement.ZIndexProperty ||
						property == Element.AutomationIdProperty) && HasExplicitSource(binding)) ||
						IsExplicitSourceLeafGridBinding(property, binding)),
				StackBase { Count: 0 } stack when !hasStatesOrTriggers &&
					(element.GetType() == typeof(VerticalStackLayout) || element.GetType() == typeof(HorizontalStackLayout)) =>
					element.HasBindingsOtherThan(stack.GetIsBound(View.MarginProperty) && stack.Margin.IsEmpty
						? static (property, binding) => IsStockLeafStackNonSizingBinding(property, binding) ||
							IsLiteralZeroMarginBinding(property, binding)
						: IsStockLeafStackNonSizingBinding),
				VerticalStackLayout { Count: 0, HeightRequest: -1 } when !hasStatesOrTriggers && !inheritsDisabled =>
					element.HasBindingsOtherThan(static (property, binding) =>
						IsNonSizingLeafStackBinding(property, binding) ||
						((property == Element.ClassIdProperty || property == VisualElement.BackgroundProperty || IsTransformProperty(property)) &&
							HasExplicitSource(binding))),
				StackBase { Count: 0 } when !hasStatesOrTriggers &&
					(element is VerticalStackLayout || element.GetType() == typeof(HorizontalStackLayout)) =>
					element.HasBindingsOtherThan(IsNonSizingLeafStackBinding),
				// A subclass can change its sizing in response to inheriting a disabled state.
				HorizontalStackLayout { Count: 0, HeightRequest: -1 } when !hasStatesOrTriggers && !inheritsDisabled =>
					element.HasBindingsOtherThan(static (property, binding) =>
						IsLiteralElementIdBinding(property, binding) ||
						((IsPresentationProperty(property) || property == VisualElement.IsEnabledProperty ||
							property == VisualElement.BackgroundProperty || IsTransformProperty(property)) &&
							HasExplicitSource(binding))),
				StackBase when hasBoundPaintOnlyIsEnabled =>
					element.HasBindingsOtherThan(static (property, binding) =>
						(property == VisualElement.IsEnabledProperty && IsPlainContextBinding(binding)) ||
						((IsPresentationProperty(property) || property == Element.AutomationIdProperty) &&
							HasExplicitSource(binding))),
				HorizontalStackLayout { Count: 0, HeightRequest: 0 } when !hasStatesOrTriggers =>
					element.HasBindingsOtherThan(static (property, binding) =>
						(IsPresentationProperty(property) || property == VisualElement.IsEnabledProperty ||
							property == VisualElement.HeightRequestProperty) && HasExplicitSource(binding)),
				// Retain the existing AutomationId exemption for leaf vertical stacks with states or triggers.
				VerticalStackLayout { Count: 0 } when element.GetType() == typeof(VerticalStackLayout) =>
					element.HasBindingsOtherThan(static (property, binding) =>
						(IsPresentationProperty(property) || property == VisualElement.IsEnabledProperty ||
							property == Element.AutomationIdProperty) && HasExplicitSource(binding)),
				StackBase { Count: 0 } => element.HasBindingsOtherThan(static (property, binding) =>
					(IsPresentationProperty(property) || property == VisualElement.IsEnabledProperty) && HasExplicitSource(binding)),
				Grid { Count: 1, HeightRequest: -1 } grid when element.GetType() == typeof(Grid) &&
					!hasStatesOrTriggers && !inheritsDisabled && HasOnlyEmptyGridChildren(grid) =>
					element.HasBindingsOtherThan(static (property, binding) =>
						IsPlainContainerNonSizingBinding(property, binding) ||
						IsContextBoundClassId(property, binding) ||
						(property == Element.AutomationIdProperty && IsPlainContextBinding(binding)) ||
						(property == VisualElement.OpacityProperty && IsPlainContextBinding(binding)) ||
						((IsSemanticTextProperty(property) || property == SemanticProperties.HeadingLevelProperty) &&
							HasExplicitSource(binding))),
				StackBase { Count: > 0, IsEnabled: true } container when !hasStatesOrTriggers && !inheritsDisabled &&
					(container.GetType() == typeof(VerticalStackLayout) || container.GetType() == typeof(HorizontalStackLayout)) &&
					HasOnlyEmptyGridChildren(container) =>
					element.HasBindingsOtherThan(static (property, binding) =>
						IsPlainContainerNonSizingBinding(property, binding) ||
						((IsSemanticTextProperty(property) || property == SemanticProperties.HeadingLevelProperty) &&
							HasExplicitSource(binding))),
				// For stacks, exclude child grids with rows that could size themselves through bindings.
				Layout { Count: 1 } container when !hasStatesOrTriggers &&
					container[0] is Grid { Count: 0 } child && child.GetType() == typeof(Grid) && !HasStatesOrTriggers(child) &&
					(element.GetType() == typeof(Grid) ||
						((element.GetType() == typeof(HorizontalStackLayout) || element.GetType() == typeof(VerticalStackLayout)) &&
							(!child.IsSet(Grid.RowDefinitionsProperty) || child.RowDefinitions.Count == 0))) =>
					element.HasBindingsOtherThan(container is Grid autoGrid && !inheritsDisabled &&
						HasOnlyUnboundAutoRows(autoGrid) && autoGrid.RowDefinitions.Count == 1 && HasNoGridDefinitions(child)
						? static (property, binding) => IsSingleEmptyGridChildNonSizingBinding(property, binding) ||
							(property == Element.ClassIdProperty && HasExplicitSource(binding))
						: IsSingleEmptyGridChildNonSizingBinding),
				Layout { Count: > 1 } container when !hasStatesOrTriggers &&
					(element.GetType() == typeof(Grid) || element.GetType() == typeof(VerticalStackLayout) ||
						element.GetType() == typeof(HorizontalStackLayout)) &&
					HasOnlyEmptyGridChildren(container) =>
					element.HasBindingsOtherThan(container is Grid && !inheritsDisabled
						? static (property, binding) => (property == VisualElement.OpacityProperty && IsPlainContextBinding(binding)) ||
							(IsPresentationOrTransformProperty(property) ||
							property == Element.AutomationIdProperty || property == Element.ClassIdProperty ||
							property == VisualElement.ZIndexProperty || IsSemanticTextProperty(property)) &&
							HasExplicitSource(binding)
						: static (property, binding) => (IsPresentationProperty(property) || IsTransformProperty(property) ||
							property == Element.AutomationIdProperty || property == VisualElement.ZIndexProperty) &&
							HasExplicitSource(binding)),
				Grid when !hasStatesOrTriggers =>
					element.HasBindingsOtherThan(static (property, binding) =>
						(IsPresentationProperty(property) || property == Element.AutomationIdProperty ||
							property == VisualElement.ZIndexProperty) && HasExplicitSource(binding)),
				StackBase when !hasStatesOrTriggers &&
					(element.GetType() == typeof(HorizontalStackLayout) || element.GetType() == typeof(VerticalStackLayout)) =>
					element.HasBindingsOtherThan(static (property, binding) =>
						(IsPresentationProperty(property) || property == Element.AutomationIdProperty ||
							property == VisualElement.ZIndexProperty) && HasExplicitSource(binding)),
				VerticalStackLayout { Count: 1, HeightRequest: -1 } stack when !hasStatesOrTriggers && !inheritsDisabled &&
					HasOnlyEmptyGridChildren(stack) =>
					element.HasBindingsOtherThan(static (property, binding) =>
						(IsPresentationProperty(property) || IsTransformProperty(property) ||
							property == Element.AutomationIdProperty || property == VisualElement.ZIndexProperty) &&
						HasExplicitSource(binding)),
				VerticalStackLayout when !hasStatesOrTriggers => element.HasBindingsOtherThan(static (property, binding) =>
					(IsPresentationProperty(property) || property == Element.AutomationIdProperty ||
						property == VisualElement.ZIndexProperty) && HasExplicitSource(binding)),
				Grid or VerticalStackLayout when element is Grid || element.GetType() == typeof(VerticalStackLayout) =>
					element.HasBindingsOtherThan(static (property, binding) =>
						IsPresentationProperty(property) && HasExplicitSource(binding)),
				ContentView { Content: null, ControlTemplate: null } contentView
					when element.GetType() == typeof(ContentView) && !HasStatesOrTriggers(contentView) =>
					element.HasBindingsOtherThan(contentView.GetIsBound(View.MarginProperty) && contentView.Margin.IsEmpty
						? static (property, binding) => IsStockLeafContentViewNonSizingBinding(property, binding) ||
							IsLiteralZeroMarginBinding(property, binding)
						: IsStockLeafContentViewNonSizingBinding),
				// InputTransparent and IsEnabled can cascade; keep their exemptions limited to plain children.
				ContentView { Content: Grid { Count: 0 } child, ControlTemplate: null } contentView
					when element.GetType() == typeof(ContentView) && child.GetType() == typeof(Grid) &&
						(!child.IsSet(Grid.RowDefinitionsProperty) || child.RowDefinitions.Count == 0) &&
						!HasStatesOrTriggers(contentView) && !HasStatesOrTriggers(child) =>
					element.HasBindingsOtherThan(!inheritsDisabled && contentView.IsEnabled && HasNoGridDefinitions(child)
						? static (property, binding) => IsPlainContainerNonSizingBinding(property, binding) ||
							((IsSemanticTextProperty(property) || property == SemanticProperties.HeadingLevelProperty) &&
								HasExplicitSource(binding))
						: static (property, binding) => IsExplicitSourceContainerPresentationBinding(property, binding) ||
							(IsSemanticTextProperty(property) && HasExplicitSource(binding))),
				ContentView { Content: StackBase { Count: 0 } child, ControlTemplate: null } contentView
					when element.GetType() == typeof(ContentView) &&
						(child.GetType() == typeof(VerticalStackLayout) || child.GetType() == typeof(HorizontalStackLayout)) &&
						!HasStatesOrTriggers(contentView) && !HasStatesOrTriggers(child) =>
					element.HasBindingsOtherThan(!inheritsDisabled && contentView.IsEnabled
						? contentView.Margin.IsEmpty
							? static (property, binding) => IsEnabledEmptyStackContentViewNonSizingBinding(property, binding) ||
								IsLiteralZeroMarginBinding(property, binding)
							: IsEnabledEmptyStackContentViewNonSizingBinding
						: IsEmptyStackContentViewNonSizingBinding),
				// A subclass can react to inheriting a disabled state when attached.
				ContentView { Content: null, ControlTemplate: null, HeightRequest: -1 } contentView
					when !HasStatesOrTriggers(contentView) =>
					element.HasBindingsOtherThan(inheritsDisabled
						? IsNonSizingLeafContentViewBinding
						: static (property, binding) => IsNonSizingLeafContentViewBinding(property, binding) ||
							IsLiteralWidthRequestBinding(property, binding) ||
							((property == Element.ClassIdProperty || property == VisualElement.IsEnabledProperty ||
								property == VisualElement.BackgroundProperty || IsTransformProperty(property) ||
								IsSemanticTextProperty(property) || property == SemanticProperties.HeadingLevelProperty) &&
								HasExplicitSource(binding))),
				ContentView { Content: null, ControlTemplate: null, HeightRequest: 0 } contentView
					when !HasStatesOrTriggers(contentView) =>
					element.HasBindingsOtherThan(static (property, binding) =>
						(IsPresentationProperty(property) || property == VisualElement.HeightRequestProperty) &&
						HasExplicitSource(binding)),
				_ => element.HasBindingsOtherThan(),
			};
			if (hasBindings)
				return true;

			var children = element.LogicalChildrenInternal;
			for (int i = 0; i < children.Count; i++)
			{
				if (HasPotentialSizingBindings(children[i], inheritsDisabled))
					return true;
			}

			return false;
		}

		static bool HasOnlyEmptyGridChildren(Layout layout)
		{
			// Definitions have their own bindings and are not visited by the logical-child scan.
			if (layout is Grid grid && !HasNoGridDefinitions(grid))
				return false;

			for (int i = 0; i < layout.Count; i++)
			{
				if (layout[i] is not Grid { Count: 0 } child || child.GetType() != typeof(Grid) ||
					!HasNoGridDefinitions(child) || HasStatesOrTriggers(child))
					return false;
			}

			return true;
		}

		static bool HasNoGridDefinitions(Grid grid) =>
			(!grid.IsSet(Grid.RowDefinitionsProperty) || grid.RowDefinitions.Count == 0) &&
			(!grid.IsSet(Grid.ColumnDefinitionsProperty) || grid.ColumnDefinitions.Count == 0);

		static bool HasPotentialSizingRowBindings(Grid grid, bool hasStatesOrTriggers)
		{
			if (!grid.IsSet(Grid.RowDefinitionsProperty))
				return false;

			bool allowConstantZero = grid.Count == 0 && grid.GetType() == typeof(Grid) && !hasStatesOrTriggers;
			var rows = grid.RowDefinitions;
			for (int i = 0; i < rows.Count; i++)
			{
				var row = rows[i];
				// Unlike a context-bound row, a resolved literal zero cannot start consuming height on attachment.
				if (row.GetIsBound(RowDefinition.HeightProperty) &&
					(!allowConstantZero || row.Height is not { IsAbsolute: true, Value: 0 } ||
						row.HasBindingsOtherThan(static (property, binding) =>
							property == RowDefinition.HeightProperty &&
							binding is Binding
							{
								Path: ".", Source: GridLength { IsAbsolute: true, Value: 0 }, Converter: null,
								Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime, StringFormat: null
							})))
					return true;
			}

			return false;
		}

		static bool HasOnlyUnboundAutoRows(Grid grid)
		{
			if (grid.IsSet(Grid.ColumnDefinitionsProperty) && grid.ColumnDefinitions.Count > 0 ||
				!grid.IsSet(Grid.RowDefinitionsProperty) || grid.RowDefinitions.Count == 0)
			{
				return false;
			}

			var rows = grid.RowDefinitions;
			for (int i = 0; i < rows.Count; i++)
			{
				if (rows[i].Height.GridUnitType != GridUnitType.Auto)
					return false;
			}

			return true;
		}

		static bool IsLeafGridNonSizingBinding(BindableProperty property, BindingBase binding) =>
			property == VisualElement.IsEnabledProperty ||
			property == VisualElement.ZIndexProperty ||
			property == Element.AutomationIdProperty ||
			(property == VisualElement.HeightRequestProperty && HasExplicitSource(binding));

		static bool IsPlainLeafGridNonSizingBinding(BindableProperty property, BindingBase binding) =>
			IsLeafGridNonSizingBinding(property, binding) || IsPresentationProperty(property) ||
			((property == VisualElement.BackgroundProperty || IsTransformProperty(property)) && HasExplicitSource(binding)) ||
			(IsSemanticTextProperty(property) && binding is Binding
			{
				Source: null, Converter: null, StringFormat: null,
				Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime
			}) ||
			(property == VisualElement.IsVisibleProperty && binding is Binding
			{
				Path: ".", Source: bool, Converter: null, StringFormat: null,
				Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime
			});

		static bool IsAutoRowLeafGridNonSizingBinding(BindableProperty property, BindingBase binding) =>
			IsPlainLeafGridNonSizingBinding(property, binding) ||
			IsContextBoundClassId(property, binding) ||
			((property == VisualElement.WidthRequestProperty || property == Element.ClassIdProperty ||
				IsSemanticTextProperty(property) || property == SemanticProperties.HeadingLevelProperty) &&
				HasExplicitSource(binding));

		// With only one implicit row and column, there are no gaps for spacing to affect.
		static bool IsDefinitionlessLeafGridNonSizingBinding(BindableProperty property, BindingBase binding) =>
			IsPlainLeafGridNonSizingBinding(property, binding) ||
			((property == VisualElement.WidthRequestProperty || IsSemanticTextProperty(property) ||
				property == SemanticProperties.HeadingLevelProperty || property == BindableObject.BindingContextProperty ||
				property == Element.ClassIdProperty || property == VisualElement.AnchorXProperty ||
				property == VisualElement.AnchorYProperty) &&
				HasExplicitSource(binding)) ||
			IsContextBoundClassId(property, binding) ||
			((property == VisualElement.RotationProperty || property == VisualElement.RotationXProperty ||
				property == VisualElement.RotationYProperty ||
				property == SemanticProperties.HeadingLevelProperty ||
				property == VisualElement.AnchorXProperty || property == VisualElement.AnchorYProperty) &&
				IsPlainContextBinding(binding)) ||
			(property == VisualElement.MinimumHeightRequestProperty && binding is Binding
			{
				Path: ".", Source: double and 0d, Converter: null, StringFormat: null,
				Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime
			}) ||
			IsLiteralZeroPaddingBinding(property, binding) ||
			(property == VisualElement.FlowDirectionProperty &&
				binding is Binding
				{
					Path: ".", Source: FlowDirection.LeftToRight or FlowDirection.RightToLeft, Converter: null, StringFormat: null,
					Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime
				}) ||
			((property == Grid.RowSpacingProperty || property == Grid.ColumnSpacingProperty) &&
				IsLiteralGridSpacingBinding(binding));

		static bool IsLiteralGridSpacingBinding(BindingBase binding) => binding is Binding
		{
			Path: ".", Source: double, Converter: null, StringFormat: null,
			Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime
		};

		static bool IsContextBoundClassId(BindableProperty property, BindingBase binding) =>
			property == Element.ClassIdProperty && IsPlainContextBinding(binding);

		static bool IsPlainContextBinding(BindingBase binding) =>
			binding is Binding
			{
				Source: null, Converter: null, StringFormat: null,
				Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime
			};

		static bool IsExplicitSourceLeafGridBinding(BindableProperty property, BindingBase binding) =>
			(IsPresentationProperty(property) || property == VisualElement.HeightRequestProperty ||
				property == VisualElement.IsEnabledProperty) && HasExplicitSource(binding);

		static bool IsNonSizingLeafStackBinding(BindableProperty property, BindingBase binding) =>
			(IsPresentationProperty(property) || property == VisualElement.IsEnabledProperty ||
				property == Element.AutomationIdProperty || property == VisualElement.ZIndexProperty ||
				property == VisualElement.HeightRequestProperty) && HasExplicitSource(binding);

		static bool IsLiteralElementIdBinding(BindableProperty property, BindingBase binding) =>
			(property == Element.ClassIdProperty || property == Element.AutomationIdProperty) &&
			binding is Binding
			{
				Path: ".", Source: string, Converter: null, StringFormat: null,
				Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime
			};

		static bool IsLiteralZeroMarginBinding(BindableProperty property, BindingBase binding) =>
			property == View.MarginProperty &&
			binding is Binding
			{
				Path: ".", Source: Thickness { IsEmpty: true }, Converter: null, StringFormat: null,
				Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime
			};

		static bool IsLiteralWidthRequestBinding(BindableProperty property, BindingBase binding) =>
			property == VisualElement.WidthRequestProperty &&
			binding is Binding
			{
				Path: ".", Source: double width, Converter: null, StringFormat: null,
				Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime
			} && double.IsFinite(width);

		static bool IsSingleEmptyGridChildNonSizingBinding(BindableProperty property, BindingBase binding) =>
			(IsPresentationProperty(property) || IsTransformProperty(property) ||
				property == Element.AutomationIdProperty || property == VisualElement.ZIndexProperty) &&
			HasExplicitSource(binding);

		static bool IsStockLeafStackNonSizingBinding(BindableProperty property, BindingBase binding) =>
			((IsPresentationProperty(property) || property == Element.AutomationIdProperty ||
				property == Element.ClassIdProperty || IsSemanticTextProperty(property) ||
				property == SemanticProperties.HeadingLevelProperty || property == VisualElement.ZIndexProperty ||
				property == VisualElement.TranslationXProperty || property == VisualElement.RotationProperty) &&
				IsPlainContextBinding(binding)) ||
			IsNonSizingLeafStackBinding(property, binding) ||
			((property == VisualElement.WidthRequestProperty || property == VisualElement.BackgroundProperty ||
				property == Element.ClassIdProperty ||
				IsSemanticTextProperty(property) || property == SemanticProperties.HeadingLevelProperty ||
				property == BindableObject.BindingContextProperty || IsTransformProperty(property)) &&
				HasExplicitSource(binding)) ||
			IsLiteralAnchorBinding(property, binding) ||
			IsLiteralZeroPaddingBinding(property, binding);

		static bool IsLiteralZeroPaddingBinding(BindableProperty property, BindingBase binding) =>
			property == Layout.PaddingProperty &&
			binding is Binding
			{
				Path: ".", Source: Thickness { IsEmpty: true }, Converter: null, StringFormat: null,
				Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime
			};

		static bool IsEmptyStackContentViewNonSizingBinding(BindableProperty property, BindingBase binding) =>
			(property == VisualElement.BackgroundColorProperty && IsPlainContextBinding(binding)) ||
			((property == VisualElement.OpacityProperty || property == VisualElement.BackgroundColorProperty ||
				property == VisualElement.BackgroundProperty ||
				IsTransformProperty(property) || property == Element.ClassIdProperty ||
				property == Element.AutomationIdProperty || IsSemanticTextProperty(property) ||
				property == SemanticProperties.HeadingLevelProperty) && HasExplicitSource(binding));

		static bool IsEnabledEmptyStackContentViewNonSizingBinding(BindableProperty property, BindingBase binding) =>
			IsEmptyStackContentViewNonSizingBinding(property, binding) ||
			(property == VisualElement.OpacityProperty && IsPlainContextBinding(binding)) ||
			IsLiteralWidthRequestBinding(property, binding) ||
			((property == BindableObject.BindingContextProperty || property == VisualElement.ZIndexProperty) &&
				HasExplicitSource(binding)) ||
			(property == VisualElement.IsEnabledProperty &&
				binding is Binding
				{
					Path: ".", Source: true, Converter: null, StringFormat: null,
					Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime
				}) ||
			(property == VisualElement.InputTransparentProperty &&
				binding is Binding
				{
					Path: ".", Source: false, Converter: null, StringFormat: null,
					Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime
				});

		static bool IsPlainContainerNonSizingBinding(BindableProperty property, BindingBase binding) =>
			IsExplicitSourceContainerPresentationBinding(property, binding) ||
			((property == VisualElement.IsEnabledProperty || property == Element.ClassIdProperty) && HasExplicitSource(binding));

		static bool IsExplicitSourceContainerPresentationBinding(BindableProperty property, BindingBase binding) =>
			(IsPresentationOrTransformProperty(property) || property == Element.AutomationIdProperty ||
				property == VisualElement.ZIndexProperty) && HasExplicitSource(binding);

		static bool IsSemanticTextProperty(BindableProperty property) =>
			property == SemanticProperties.DescriptionProperty || property == SemanticProperties.HintProperty;

		static bool IsStockLeafContentViewNonSizingBinding(BindableProperty property, BindingBase binding) =>
			((IsPresentationProperty(property) || property == Element.AutomationIdProperty ||
				property == Element.ClassIdProperty ||
				IsSemanticTextProperty(property) || property == VisualElement.ZIndexProperty ||
				property == SemanticProperties.HeadingLevelProperty) &&
				IsPlainContextBinding(binding)) ||
			(IsPresentationOrTransformProperty(property) || property == Element.AutomationIdProperty ||
				property == Element.ClassIdProperty || property == VisualElement.ZIndexProperty ||
				property == VisualElement.IsEnabledProperty || property == VisualElement.HeightRequestProperty ||
				property == VisualElement.WidthRequestProperty || IsSemanticTextProperty(property) ||
				property == SemanticProperties.HeadingLevelProperty ||
				property == BindableObject.BindingContextProperty) && HasExplicitSource(binding) ||
			IsLiteralAnchorBinding(property, binding);

		static bool IsLiteralAnchorBinding(BindableProperty property, BindingBase binding) =>
			(property == VisualElement.AnchorXProperty || property == VisualElement.AnchorYProperty) &&
			binding is Binding
			{
				Path: ".", Source: double anchor, Converter: null, StringFormat: null,
				Mode: BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime
			} && double.IsFinite(anchor);

		static bool IsNonSizingLeafContentViewBinding(BindableProperty property, BindingBase binding) =>
			(IsPresentationProperty(property) || property == Element.AutomationIdProperty ||
				property == VisualElement.ZIndexProperty) && HasExplicitSource(binding);

		static bool HasPotentialSizingTrigger(VisualElement element, bool inheritedIsEnabledOnly = false)
		{
			if (!element.IsSet(VisualElement.TriggersProperty))
				return false;

			var triggers = element.Triggers;
			for (int i = 0; i < triggers.Count; i++)
			{
				var trigger = triggers[i];
				if (inheritedIsEnabledOnly &&
					(trigger is not Trigger propertyTrigger || propertyTrigger.Property != VisualElement.IsEnabledProperty))
					continue;

				// With multiple triggers, setters can affect another trigger's condition.
				if (!inheritedIsEnabledOnly && triggers.Count == 1 && trigger is Trigger singleTrigger &&
					!IsPresentationProperty(singleTrigger.Property) && singleTrigger.Property != VisualElement.ZIndexProperty &&
					singleTrigger.Property != Element.AutomationIdProperty)
					continue;

				if (trigger.EnterActions.Count > 0 || trigger.ExitActions.Count > 0)
					return true;

				var setters = trigger.Setters;
				for (int j = 0; setters is not null && j < setters.Count; j++)
				{
					if (!IsPresentationProperty(setters[j].Property))
						return true;
				}
			}

			return false;
		}

		static bool IsPresentationProperty(BindableProperty property) =>
			property == VisualElement.OpacityProperty ||
			property == VisualElement.InputTransparentProperty ||
			property == VisualElement.BackgroundColorProperty;

		static bool IsPresentationOrTransformProperty(BindableProperty property) =>
			IsPresentationProperty(property) ||
			property == VisualElement.BackgroundProperty ||
			IsTransformProperty(property);

		static bool IsTransformProperty(BindableProperty property) =>
			property == VisualElement.TranslationXProperty ||
			property == VisualElement.TranslationYProperty ||
			property == VisualElement.RotationProperty ||
			property == VisualElement.RotationXProperty ||
			property == VisualElement.RotationYProperty ||
			property == VisualElement.ScaleProperty ||
			property == VisualElement.ScaleXProperty ||
			property == VisualElement.ScaleYProperty;

		static bool HasPotentialSizingDisabledState(VisualElement element)
		{
			if (!element.HasVisualStateGroups())
				return false;

			var groups = VisualStateManager.GetVisualStateGroups(element);
			for (int i = 0; i < groups.Count; i++)
			{
				var group = groups[i];
				var states = group.States;
				for (int j = 0; j < states.Count; j++)
				{
					var state = states[j];
					if (state.Name == VisualStateManager.CommonStates.Disabled)
					{
						return state != group.CurrentState &&
							(HasPotentialSizingSetters(state) || HasPotentialSizingSetters(group.CurrentState));
					}
				}
			}

			return false;

			static bool HasPotentialSizingSetters(VisualState state)
			{
				var setters = state?.Setters;
				for (int i = 0; setters is not null && i < setters.Count; i++)
				{
					if (!IsPresentationProperty(setters[i].Property))
						return true;
				}

				return false;
			}
		}

		static bool HasOnlyPaintVisualStates(VisualElement element)
		{
			if ((element.IsSet(VisualElement.TriggersProperty) && element.Triggers.Count > 0) ||
				!element.HasVisualStateGroups())
				return false;

			var groups = VisualStateManager.GetVisualStateGroups(element);
			// A state transition can remove the old state's setters as well as apply the new ones.
			for (int i = 0; i < groups.Count; i++)
			{
				var states = groups[i].States;
				for (int j = 0; j < states.Count; j++)
				{
					var setters = states[j].Setters;
					for (int k = 0; k < setters.Count; k++)
					{
						var setter = setters[k];
						if (!string.IsNullOrEmpty(setter.TargetName) ||
							!(setter.Property == VisualElement.BackgroundColorProperty && setter.Value is Graphics.Color ||
								setter.Property == VisualElement.OpacityProperty && setter.Value is double ||
								setter.Property == VisualElement.InputTransparentProperty && setter.Value is bool ||
								setter.Property == VisualElement.BackgroundProperty &&
									setter.Value is SolidColorBrush brush && brush.GetType() == typeof(SolidColorBrush)))
							return false;
					}
				}
			}

			return true;
		}

		static bool HasStatesOrTriggers(VisualElement element) =>
			element.HasVisualStateGroups() ||
			(element.IsSet(VisualElement.TriggersProperty) && element.Triggers.Count > 0);

		static bool HasExplicitSource(BindingBase binding) => binding is
			Binding { Source: not null and not RelativeBindingSource } or
			TypedBindingBase { Source: not null and not RelativeBindingSource };

		sealed class SideItemContentView(Context context) : ItemContentView(context)
		{
			bool _directSideSuspended;

			internal void SuspendDirectSide()
			{
				if (_directSideSuspended)
					return;

				// A derived adapter can access the native child before calling base.OnBindViewHolder, or skip it entirely.
				SetMeasureInvalidationSubscription(false);
				InvalidateCachedSize();
				ForceLayout();
				_directSideSuspended = true;
			}

			internal bool ResumeDirectSide()
			{
				if (!_directSideSuspended)
					return false;

				SetMeasureInvalidationSubscription(true);
				_directSideSuspended = false;
				return true;
			}

			protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
			{
				// A custom binder can skip the adapter's base OnBindViewHolder after recycling.
				if ((Content is null || _directSideSuspended) &&
					FindAttachedHolder(this, out var adapter, out var parent) is SimpleViewHolder holder &&
					adapter.IsCurrentSideHolder(parent, holder, holder.BindingAdapterPosition))
				{
					adapter.RestoreDirectSide(this, holder);
				}

				base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
				ReportAttachedSideSize(this);
			}
		}

		sealed class SideTextView(Context context) : TextView(context)
		{
			protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
			{
				base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
				ReportAttachedSideSize(this);
			}
		}

		static void ReportAttachedSideSize(AView view)
		{
			if (FindAttachedHolder(view, out var adapter, out var parent) is { } holder)
			{
				adapter.ReportSideSize(parent, holder);
			}
		}

		static RecyclerView.ViewHolder FindAttachedHolder(AView view, out EmptyViewAdapter adapter, out RecyclerView parent)
		{
			adapter = null;
			parent = view.Parent as RecyclerView;
			if (parent is null || parent.GetChildViewHolder(view) is not { } holder ||
				holder.BindingAdapter is not EmptyViewAdapter emptyAdapter)
			{
				return null;
			}

			adapter = emptyAdapter;
			return holder;
		}

		bool IsCurrentSideHolder(RecyclerView parent, RecyclerView.ViewHolder holder, int position)
		{
			if ((!IsHeader(position) && !IsFooter(position)) || parent.GetAdapter() is not { } root)
				return false;

			if (root == this)
				return holder.ItemViewType == GetItemViewType(position);

			// A composing adapter can offset positions and remap the holder's view type.
			int absolutePosition = holder.AbsoluteAdapterPosition;
			return absolutePosition >= 0 && absolutePosition < root.ItemCount &&
				holder.ItemViewType == root.GetItemViewType(absolutePosition);
		}

		bool IsVerticalItemsLayout()
		{
			if (ItemsView is CollectionView collectionView)
			{
				switch (collectionView.ItemsLayout)
				{
					case LinearItemsLayout linearLayout:
						{
							return linearLayout.Orientation == ItemsLayoutOrientation.Vertical;
						}
					case GridItemsLayout gridItemsLayout:
						{
							return gridItemsLayout.Orientation == ItemsLayoutOrientation.Vertical;
						}
				}
			}
			// Default
			return true;
		}
	}
}
