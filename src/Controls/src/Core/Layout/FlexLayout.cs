#nullable disable
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Flex = Microsoft.Maui.Layouts.Flex;

namespace Microsoft.Maui.Controls
{
	/// <summary>A Flexbox-like layout that lays out child elements in optionally wrappable rows or columns of child elements.</summary>
	[ContentProperty(nameof(Children))]
	public class FlexLayout : Layout, IFlexLayout
	{
		Flex.Item _root;

		readonly FlexLayoutManager2 _independentManager;

		/// <summary>Initializes a new <see cref="FlexLayout"/>.</summary>
		/// <remarks>
		/// Set the <c>UseFlexLayout2</c> build property, or the
		/// <c>Microsoft.Maui.RuntimeFeature.IsFlexLayout2Enabled</c> AppContext switch,
		/// before creating layouts to opt in to updated measurement and gap support.
		/// Existing instances retain their selected engine.
		/// </remarks>
		public FlexLayout()
		{
			if (RuntimeFeature.IsFlexLayout2Enabled)
				_independentManager = new FlexLayoutManager2(this, GetWrapBefore);
		}

		internal FlexLayoutManager2 IndependentManager => _independentManager;

		/// <summary>Bindable property for <see cref="RowGap"/>.</summary>
		public static readonly BindableProperty RowGapProperty = BindableProperty.Create(
			nameof(RowGap), typeof(double), typeof(FlexLayout), 0d,
			validateValue: IsValidGap, propertyChanged: OnGapChanged);

		/// <summary>Bindable property for <see cref="ColumnGap"/>.</summary>
		public static readonly BindableProperty ColumnGapProperty = BindableProperty.Create(
			nameof(ColumnGap), typeof(double), typeof(FlexLayout), 0d,
			validateValue: IsValidGap, propertyChanged: OnGapChanged);

		/// <summary>Bindable property for <see cref="JustifyLastLine"/>.</summary>
		public static readonly BindableProperty JustifyLastLineProperty =
			BindableProperty<FlexJustify?>.CreateCompatible(nameof(JustifyLastLine), typeof(FlexLayout), null,
				propertyChanged: static (bindable, _, value) =>
				{
					var layout = (FlexLayout)bindable;
					if (layout.IndependentManager is { } manager)
					{
						manager.JustifyLastLine = value;
						layout.InvalidateMeasure();
					}
				});

		/// <summary>Bindable property for <see cref="MaxItemsPerLine"/>.</summary>
		public static readonly BindableProperty MaxItemsPerLineProperty =
			BindableProperty<int>.CreateCompatible(nameof(MaxItemsPerLine), typeof(FlexLayout), 0,
				validateValue: static (_, value) => value >= 0,
				propertyChanged: static (bindable, _, value) =>
				{
					var layout = (FlexLayout)bindable;
					if (layout.IndependentManager is { } manager)
					{
						manager.MaxItemsPerLine = value;
						layout.InvalidateMeasure();
					}
				});

		/// <summary>Bindable property for the <c>WrapBefore</c> attached property.</summary>
		public static readonly BindableProperty WrapBeforeProperty = BindableProperty.CreateAttached(
			"WrapBefore", typeof(bool), typeof(FlexLayout), false,
			propertyChanged: static (bindable, _, _) => InvalidateIndependentFlexParent(bindable));

		/// <summary>Gets or sets the justification of the final flex line when wrapping produces more than one line.</summary>
		/// <remarks><see langword="null"/> uses <see cref="JustifyContent"/>. Requires the FlexLayout2 engine.</remarks>
		public FlexJustify? JustifyLastLine
		{
			get => GetValue((BindableProperty<FlexJustify?>)JustifyLastLineProperty);
			set => SetValue((BindableProperty<FlexJustify?>)JustifyLastLineProperty, value);
		}

		/// <summary>Gets or sets the maximum number of items on a flex line when wrapping.</summary>
		/// <remarks>Zero means unlimited. Requires the FlexLayout2 engine.</remarks>
		public int MaxItemsPerLine
		{
			get => GetValue((BindableProperty<int>)MaxItemsPerLineProperty);
			set => SetValue((BindableProperty<int>)MaxItemsPerLineProperty, value);
		}

		/// <summary>Gets whether the element starts a new flex line when wrapping.</summary>
		/// <param name="bindable">The child element.</param>
		/// <returns><see langword="true"/> if the child starts a new line; otherwise, <see langword="false"/>.</returns>
		public static bool GetWrapBefore(BindableObject bindable) => (bool)bindable.GetValue(WrapBeforeProperty);

		/// <summary>Sets whether the element starts a new flex line when wrapping with the FlexLayout2 engine.</summary>
		/// <param name="bindable">The child element.</param>
		/// <param name="value">Whether the child starts a new line.</param>
		public static void SetWrapBefore(BindableObject bindable, bool value) =>
			bindable.SetValue(WrapBeforeProperty, BooleanBoxes.Box(value));

		/// <summary>Gets or sets the minimum spacing between adjacent rows, in device-independent units.</summary>
		/// <remarks>
		/// The default is 0. Values must be between 0 and <see cref="float.MaxValue"/>.
		/// This property only affects layouts created with the FlexLayout2 engine enabled.
		/// </remarks>
		public double RowGap
		{
			get => (double)GetValue(RowGapProperty);
			set => SetValue(RowGapProperty, value);
		}

		/// <summary>Gets or sets the minimum spacing between adjacent columns, in device-independent units.</summary>
		/// <remarks>
		/// The default is 0. Values must be between 0 and <see cref="float.MaxValue"/>.
		/// This property only affects layouts created with the FlexLayout2 engine enabled.
		/// </remarks>
		public double ColumnGap
		{
			get => (double)GetValue(ColumnGapProperty);
			set => SetValue(ColumnGapProperty, value);
		}

		static bool IsValidGap(BindableObject bindable, object value)
		{
			var gap = (double)value;
			return gap >= 0 && gap <= float.MaxValue && !double.IsNaN(gap);
		}

		static void OnGapChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var layout = (FlexLayout)bindable;
			if (layout.IndependentManager is not { } manager)
				return;

			manager.RowGap = layout.RowGap;
			manager.ColumnGap = layout.ColumnGap;
			layout.InvalidateMeasure();
		}

		/// <summary>Bindable property for attached property <see cref="Direction"/>.</summary>
		public static readonly BindableProperty DirectionProperty =
			BindableProperty<FlexDirection>.CreateCompatible(nameof(Direction), typeof(FlexLayout), FlexDirection.Row,
									propertyChanged: OnDirectionPropertyChanged);

		/// <summary>Bindable property for attached property <see cref="JustifyContent"/>.</summary>
		public static readonly BindableProperty JustifyContentProperty =
			BindableProperty<FlexJustify>.CreateCompatible(nameof(JustifyContent), typeof(FlexLayout), FlexJustify.Start,
									propertyChanged: OnJustifyContentPropertyChanged);

		/// <summary>Bindable property for attached property <see cref="AlignContent"/>.</summary>
		public static readonly BindableProperty AlignContentProperty =
			BindableProperty<FlexAlignContent>.CreateCompatible(nameof(AlignContent), typeof(FlexLayout), FlexAlignContent.Stretch,
									propertyChanged: OnAlignContentPropertyChanged);

		/// <summary>Bindable property for attached property <see cref="AlignItems"/>.</summary>
		public static readonly BindableProperty AlignItemsProperty =
			BindableProperty<FlexAlignItems>.CreateCompatible(nameof(AlignItems), typeof(FlexLayout), FlexAlignItems.Stretch,
									propertyChanged: OnAlignItemsPropertyChanged);

		/// <summary>Bindable property for attached property <see cref="Position"/>.</summary>
		public static readonly BindableProperty PositionProperty =
			BindableProperty<FlexPosition>.CreateCompatible(nameof(Position), typeof(FlexLayout), FlexPosition.Relative,
									propertyChanged: OnPositionPropertyChanged);

		/// <summary>Bindable property for attached property <see cref="Wrap"/>.</summary>
		public static readonly BindableProperty WrapProperty =
			BindableProperty<FlexWrap>.CreateCompatible(nameof(Wrap), typeof(FlexLayout), FlexWrap.NoWrap,
									propertyChanged: OnWrapPropertyChanged);

		/// <summary>Bindable property for attached property <c>Order</c>.</summary>
		public static readonly BindableProperty OrderProperty =
			BindableProperty<int>.CreateCompatible("Order", typeof(FlexLayout), default(int),
											propertyChanging: static (bindable, _, _) => MarkFlexItemPropertiesDirty(bindable), propertyChanged: OnOrderPropertyChanged);

		/// <summary>Bindable property for attached property <c>Grow</c>.</summary>
		public static readonly BindableProperty GrowProperty =
			BindableProperty<float>.CreateCompatible("Grow", typeof(FlexLayout), default(float),
											propertyChanging: static (bindable, _, _) => MarkFlexItemPropertiesDirty(bindable), propertyChanged: OnGrowPropertyChanged, validateValue: (bindable, value) => value >= 0);

		/// <summary>Bindable property for attached property <c>Shrink</c>.</summary>
		public static readonly BindableProperty ShrinkProperty =
			BindableProperty<float>.CreateCompatible("Shrink", typeof(FlexLayout), 1f,
											propertyChanging: static (bindable, _, _) => MarkFlexItemPropertiesDirty(bindable), propertyChanged: OnShrinkPropertyChanged, validateValue: (bindable, value) => value >= 0);

		/// <summary>Bindable property for attached property <c>AlignSelf</c>.</summary>
		public static readonly BindableProperty AlignSelfProperty =
			BindableProperty<FlexAlignSelf>.CreateCompatible("AlignSelf", typeof(FlexLayout), FlexAlignSelf.Auto,
											propertyChanging: static (bindable, _, _) => MarkFlexItemPropertiesDirty(bindable), propertyChanged: OnAlignSelfPropertyChanged);

		/// <summary>Bindable property for attached property <c>Basis</c>.</summary>
		public static readonly BindableProperty BasisProperty =
			BindableProperty<FlexBasis>.CreateCompatible("Basis", typeof(FlexLayout), FlexBasis.Auto,
											propertyChanging: static (bindable, _, _) => MarkFlexItemPropertiesDirty(bindable), propertyChanged: OnBasisPropertyChanged);

		/// <summary>Gets or sets the flex direction for child elements within this layout.</summary>
		/// <remarks>The following image shows the options for</remarks>
		public FlexDirection Direction
		{
			get => GetValue((BindableProperty<FlexDirection>)DirectionProperty);
			set => SetValue((BindableProperty<FlexDirection>)DirectionProperty, value);
		}

		/// <summary>Gets or sets a value that that describes how child elements are justified when there is extra space around them.</summary>
		/// <remarks>The following image shows options for</remarks>
		public FlexJustify JustifyContent
		{
			get => GetValue((BindableProperty<FlexJustify>)JustifyContentProperty);
			set => SetValue((BindableProperty<FlexJustify>)JustifyContentProperty, value);
		}

		/// <summary>Gets or sets a value that controls how multiple rows or columns of child elements are aligned.</summary>
		/// <remarks>This property behaves similarly to</remarks>
		public FlexAlignContent AlignContent
		{
			get => GetValue((BindableProperty<FlexAlignContent>)AlignContentProperty);
			set => SetValue((BindableProperty<FlexAlignContent>)AlignContentProperty, value);
		}

		/// <summary>Gets or sets a value that controls how child elements are arranged within their row or column.</summary>
		/// <remarks>The following image shows the options for</remarks>
		public FlexAlignItems AlignItems
		{
			get => GetValue((BindableProperty<FlexAlignItems>)AlignItemsProperty);
			set => SetValue((BindableProperty<FlexAlignItems>)AlignItemsProperty, value);
		}

		/// <summary>Gets or sets a value that controls whether the coordinates of child elements are specified in absolute or relative terms. This is a bindable property.</summary>
		public FlexPosition Position
		{
			get => GetValue((BindableProperty<FlexPosition>)PositionProperty);
			set => SetValue((BindableProperty<FlexPosition>)PositionProperty, value);
		}

		/// <summary>Gets or sets a value that controls whether and how child elements within this layout wrap. This is a bindable property.</summary>
		public FlexWrap Wrap
		{
			get => GetValue((BindableProperty<FlexWrap>)WrapProperty);
			set => SetValue((BindableProperty<FlexWrap>)WrapProperty, value);
		}

		/// <summary>Gets the order that this element appears in the flex layout.</summary>
		/// <param name="bindable">The element to get the order for.</param>
		/// <returns>The order value for the element.</returns>
		public static int GetOrder(BindableObject bindable)
			=> bindable.GetValue((BindableProperty<int>)OrderProperty);

		/// <summary>Sets the order that this element appears in the flex layout.</summary>
		/// <param name="bindable">The element to set the order for.</param>
		/// <param name="value">The order value to set.</param>
		public static void SetOrder(BindableObject bindable, int value)
			=> bindable.SetValue((BindableProperty<int>)OrderProperty, value);

		/// <summary>Gets the flex grow factor for the element.</summary>
		/// <param name="bindable">The element to get the grow factor for.</param>
		/// <returns>The grow factor value.</returns>
		public static float GetGrow(BindableObject bindable)
			=> bindable.GetValue((BindableProperty<float>)GrowProperty);

		/// <summary>Sets the flex grow factor for the element.</summary>
		/// <param name="bindable">The element to set the grow factor for.</param>
		/// <param name="value">The grow factor value to set.</param>
		public static void SetGrow(BindableObject bindable, float value)
			=> bindable.SetValue((BindableProperty<float>)GrowProperty, value);

		/// <summary>Gets the flex shrink factor for the element.</summary>
		/// <param name="bindable">The element to get the shrink factor for.</param>
		/// <returns>The shrink factor value.</returns>
		public static float GetShrink(BindableObject bindable)
			=> bindable.GetValue((BindableProperty<float>)ShrinkProperty);

		/// <summary>Sets the flex shrink factor for the element.</summary>
		/// <param name="bindable">The element to set the shrink factor for.</param>
		/// <param name="value">The shrink factor value to set.</param>
		public static void SetShrink(BindableObject bindable, float value)
			=> bindable.SetValue((BindableProperty<float>)ShrinkProperty, value);

		/// <summary>Gets the self-alignment override for the element within the flex layout.</summary>
		/// <param name="bindable">The element to get the alignment for.</param>
		/// <returns>The self-alignment value.</returns>
		public static FlexAlignSelf GetAlignSelf(BindableObject bindable)
			=> bindable.GetValue((BindableProperty<FlexAlignSelf>)AlignSelfProperty);

		/// <summary>Sets the self-alignment override for the element within the flex layout.</summary>
		/// <param name="bindable">The element to set the alignment for.</param>
		/// <param name="value">The self-alignment value to set.</param>
		public static void SetAlignSelf(BindableObject bindable, FlexAlignSelf value)
			=> bindable.SetValue((BindableProperty<FlexAlignSelf>)AlignSelfProperty, value);

		/// <summary>Gets the flex basis (initial size) for the element along the main axis.</summary>
		/// <param name="bindable">The element to get the basis for.</param>
		/// <returns>The flex basis value.</returns>
		public static FlexBasis GetBasis(BindableObject bindable)
			=> bindable.GetValue((BindableProperty<FlexBasis>)BasisProperty);

		/// <summary>Sets the flex basis (initial size) for the element along the main axis.</summary>
		/// <param name="bindable">The element to set the basis for.</param>
		/// <param name="value">The flex basis value to set.</param>
		public static void SetBasis(BindableObject bindable, FlexBasis value)
			=> bindable.SetValue((BindableProperty<FlexBasis>)BasisProperty, value);

		static readonly BindableProperty FlexItemProperty =
			BindableProperty<Flex.Item>.CreateCompatible("FlexItem", typeof(FlexLayout), null);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static Flex.Item GetFlexItem(BindableObject bindable)
			=> bindable.GetValue((BindableProperty<Flex.Item>)FlexItemProperty);

		// The Flex.Item values for these attached properties are refreshed lazily from the
		// BindableObject on the next layout pass. Marking the item in both the changing and the
		// changed callbacks keeps it dirty until after the new value is stored, so layouts run by
		// PropertyChanging/PropertyChanged subscribers and reentrant ClearValue calls cannot leave
		// a stale value behind.
		static bool MarkFlexItemPropertiesDirty(BindableObject bindable)
		{
			if (!bindable.IsSet(FlexItemProperty))
				return false;
			GetFlexItem(bindable).NeedsFlexPropertiesUpdate = true;
			return true;
		}

		static void OnOrderPropertyChanged(BindableObject bindable, int oldValue, int newValue)
		{
			if (MarkFlexItemPropertiesDirty(bindable))
				((VisualElement)bindable).InvalidateMeasureInternal(InvalidationTrigger.Undefined);
			else
				InvalidateIndependentFlexParent(bindable);
		}

		static void OnGrowPropertyChanged(BindableObject bindable, float oldValue, float newValue)
		{
			if (MarkFlexItemPropertiesDirty(bindable))
				((VisualElement)bindable).InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
			else
				InvalidateIndependentFlexParent(bindable);
		}

		static void OnShrinkPropertyChanged(BindableObject bindable, float oldValue, float newValue)
		{
			if (MarkFlexItemPropertiesDirty(bindable))
				((VisualElement)bindable).InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
			else
				InvalidateIndependentFlexParent(bindable);
		}

		static void OnAlignSelfPropertyChanged(BindableObject bindable, FlexAlignSelf oldValue, FlexAlignSelf newValue)
		{
			if (MarkFlexItemPropertiesDirty(bindable))
				((VisualElement)bindable).InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
			else
				InvalidateIndependentFlexParent(bindable);
		}

		static void OnBasisPropertyChanged(BindableObject bindable, FlexBasis oldValue, FlexBasis newValue)
		{
			if (MarkFlexItemPropertiesDirty(bindable))
				((VisualElement)bindable).InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
			else
				InvalidateIndependentFlexParent(bindable);
		}

		static void InvalidateIndependentFlexParent(BindableObject bindable)
		{
			if (bindable is VisualElement { Parent: FlexLayout { IndependentManager: not null } parent })
				parent.InvalidateMeasure();
		}

		static void OnDirectionPropertyChanged(BindableObject bindable, FlexDirection oldValue, FlexDirection newValue)
		{
			var flexLayout = bindable as FlexLayout;
			if (flexLayout._root != null)
				flexLayout._root.Direction = (Flex.Direction)newValue;
			else if (flexLayout.IndependentManager == null)
				return;
			flexLayout.InvalidateMeasure();
		}

		static void OnJustifyContentPropertyChanged(BindableObject bindable, FlexJustify oldValue, FlexJustify newValue)
		{
			var flexLayout = bindable as FlexLayout;
			if (flexLayout._root != null)
				flexLayout._root.JustifyContent = (Flex.Justify)newValue;
			else if (flexLayout.IndependentManager == null)
				return;
			flexLayout.InvalidateMeasure();
		}

		static void OnAlignContentPropertyChanged(BindableObject bindable, FlexAlignContent oldValue, FlexAlignContent newValue)
		{
			var flexLayout = bindable as FlexLayout;
			if (flexLayout._root != null)
				flexLayout._root.AlignContent = (Flex.AlignContent)newValue;
			else if (flexLayout.IndependentManager == null)
				return;
			flexLayout.InvalidateMeasure();
		}

		static void OnAlignItemsPropertyChanged(BindableObject bindable, FlexAlignItems oldValue, FlexAlignItems newValue)
		{
			var flexLayout = (FlexLayout)bindable;
			if (flexLayout._root != null)
				flexLayout._root.AlignItems = (Flex.AlignItems)newValue;
			else if (flexLayout.IndependentManager == null)
				return;
			flexLayout.InvalidateMeasure();
		}

		static void OnPositionPropertyChanged(BindableObject bindable, FlexPosition oldValue, FlexPosition newValue)
		{
			var flexLayout = (FlexLayout)bindable;
			if (flexLayout._root != null)
				flexLayout._root.Position = (Flex.Position)newValue;
			else if (flexLayout.IndependentManager == null)
				return;
			else if (GetFlexItem(bindable) is Flex.Item parentItem)
				parentItem.Position = (Flex.Position)newValue;
			flexLayout.InvalidateMeasure();
		}

		static void OnWrapPropertyChanged(BindableObject bindable, FlexWrap oldValue, FlexWrap newValue)
		{
			var flexLayout = bindable as FlexLayout;
			if (flexLayout._root != null)
				flexLayout._root.Wrap = (Flex.Wrap)newValue;
			else if (flexLayout.IndependentManager == null)
				return;
			flexLayout.InvalidateMeasure();
		}

		// Only non-BindableObject children store their attached values here, so create it on first use.
		Dictionary<IView, FlexInfo> _viewInfo;

		FlexInfo GetViewInfo(IView view)
		{
			ArgumentNullException.ThrowIfNull(view, "key");
			return _viewInfo is not null ? _viewInfo[view] : throw new KeyNotFoundException();
		}

		class FlexInfo
		{
			public int Order { get; set; }
			public float Grow { get; set; }
			public float Shrink { get; set; }
			public FlexAlignSelf AlignSelf { get; set; }
			public FlexBasis Basis { get; set; }
			public bool WrapBefore { get; set; }
			public Flex.Item FlexItem { get; set; }
		}

		public int GetOrder(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<int>)OrderProperty),
				_ => GetViewInfo(view).Order,
			};
		}

		public void SetOrder(IView view, int order)
		{
			switch (view)
			{
				case BindableObject bo:
					bo.SetValue((BindableProperty<int>)OrderProperty, order);
					break;
				default:
					var orderChanged = GetViewInfo(view).Order != order;
					GetViewInfo(view).Order = order;
					if (orderChanged && IndependentManager != null)
						InvalidateMeasure();
					break;
			}
		}

		public float GetGrow(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<float>)GrowProperty),
				_ => GetViewInfo(view).Grow,
			};
		}

		public void SetGrow(IView view, float grow)
		{
			switch (view)
			{
				case BindableObject bo:
					bo.SetValue((BindableProperty<float>)GrowProperty, grow);
					break;
				default:
					var growChanged = GetViewInfo(view).Grow != grow;
					GetViewInfo(view).Grow = grow;
					if (growChanged && IndependentManager != null)
						InvalidateMeasure();
					break;
			}
		}

		public float GetShrink(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<float>)ShrinkProperty),
				_ => GetViewInfo(view).Shrink,
			};
		}

		public void SetShrink(IView view, float shrink)
		{
			switch (view)
			{
				case BindableObject bo:
					bo.SetValue((BindableProperty<float>)ShrinkProperty, shrink);
					break;
				default:
					var shrinkChanged = GetViewInfo(view).Shrink != shrink;
					GetViewInfo(view).Shrink = shrink;
					if (shrinkChanged && IndependentManager != null)
						InvalidateMeasure();
					break;
			}
		}

		public FlexAlignSelf GetAlignSelf(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<FlexAlignSelf>)AlignSelfProperty),
				_ => GetViewInfo(view).AlignSelf,
			};
		}

		public void SetAlignSelf(IView view, FlexAlignSelf alignSelf)
		{
			switch (view)
			{
				case BindableObject bo:
					bo.SetValue((BindableProperty<FlexAlignSelf>)AlignSelfProperty, alignSelf);
					break;
				default:
					var alignChanged = GetViewInfo(view).AlignSelf != alignSelf;
					GetViewInfo(view).AlignSelf = alignSelf;
					if (alignChanged && IndependentManager != null)
						InvalidateMeasure();
					break;
			}
		}

		public FlexBasis GetBasis(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<FlexBasis>)BasisProperty),
				_ => GetViewInfo(view).Basis,
			};
		}

		public void SetBasis(IView view, FlexBasis basis)
		{
			switch (view)
			{
				case BindableObject bo:
					bo.SetValue((BindableProperty<FlexBasis>)BasisProperty, basis);
					break;
				default:
					var basisChanged = GetViewInfo(view).Basis != basis;
					GetViewInfo(view).Basis = basis;
					if (basisChanged && IndependentManager != null)
						InvalidateMeasure();
					break;
			}
		}

		/// <summary>Gets whether a child starts a new flex line when wrapping.</summary>
		/// <param name="view">A child of this layout.</param>
		/// <returns><see langword="true"/> if the child starts a new line; otherwise, <see langword="false"/>.</returns>
		public bool GetWrapBefore(IView view) =>
			view is BindableObject bindable ? GetWrapBefore(bindable) : GetViewInfo(view).WrapBefore;

		/// <summary>Sets whether a child starts a new flex line when wrapping with the FlexLayout2 engine.</summary>
		/// <param name="view">A child of this layout.</param>
		/// <param name="wrapBefore">Whether the child starts a new line.</param>
		public void SetWrapBefore(IView view, bool wrapBefore)
		{
			if (view is BindableObject bindable)
			{
				SetWrapBefore(bindable, wrapBefore);
				return;
			}

			var info = GetViewInfo(view);
			if (info.WrapBefore != wrapBefore)
			{
				info.WrapBefore = wrapBefore;
				if (IndependentManager is not null)
					InvalidateMeasure();
			}
		}

		internal Flex.Item GetFlexItem(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<Flex.Item>)FlexItemProperty),
				_ => GetViewInfo(view).FlexItem,
			};
		}

		void SetFlexItem(IView view, Flex.Item flexItem)
		{
			switch (view)
			{
				case BindableObject bo:
					bo.SetValue((BindableProperty<Flex.Item>)FlexItemProperty, flexItem);
					break;
				default:
					GetViewInfo(view).FlexItem = flexItem;
					break;
			}
		}

		Thickness GetMargin(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<Thickness>)MarginProperty),
				_ => view.Margin
			};
		}

		double GetWidth(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<double>)WidthRequestProperty),
				_ => view.Width
			};
		}

		double GetHeight(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<double>)HeightRequestProperty),
				_ => view.Height
			};
		}

		bool GetIsVisible(IView view)
		{
			return view switch
			{
				BindableObject bo => bo.GetValue((BindableProperty<bool>)IsVisibleProperty),
				_ => view.Visibility != Visibility.Collapsed
			};
		}

		void InitItemProperties(IView view, Flex.Item item)
		{
			InitFlexProperties(view, item);
			UpdateItemProperties(view, item);
		}

		void InitFlexProperties(IView view, Flex.Item item)
		{
			item.Order = GetOrder(view);
			item.Grow = GetGrow(view);
			item.Shrink = GetShrink(view);
			item.Basis = GetBasis(view).ToFlexBasis();
			item.AlignSelf = (Flex.AlignSelf)GetAlignSelf(view);
			item.NeedsFlexPropertiesUpdate = false;
		}

		void UpdateItemProperties(IView view, Flex.Item item)
		{
			var (mleft, mtop, mright, mbottom) = GetMargin(view);
			item.MarginLeft = (float)mleft;
			item.MarginTop = (float)mtop;
			item.MarginRight = (float)mright;
			item.MarginBottom = (float)mbottom;
			var width = GetWidth(view);
			item.Width = width < 0 ? float.NaN : (float)width;
			var height = GetHeight(view);
			item.Height = height < 0 ? float.NaN : (float)height;
			item.IsVisible = GetIsVisible(view);

			if (view is IPadding viewWithPadding)
			{
				var (pleft, ptop, pright, pbottom) = viewWithPadding.Padding;
				item.PaddingLeft = (float)pleft;
				item.PaddingTop = (float)ptop;
				item.PaddingRight = (float)pright;
				item.PaddingBottom = (float)pbottom;
			}
		}

		// Until we can rewrite the FlexLayout engine to handle measurement properly (without the "in measure mode" hacks)
		// we need to replace the default implementation of CrossPlatformMeasure.
		// And we need to disable the public API analyzer briefly, because it doesn't understand hiding.
		new public Graphics.Size CrossPlatformMeasure(double widthConstraint, double heightConstraint)
		{
			if (IndependentManager != null)
			{
				bool wasMeasuring = InMeasureMode;
				InMeasureMode = true;
				try
				{
					return base.CrossPlatformMeasure(widthConstraint, heightConstraint);
				}
				finally
				{
					InMeasureMode = wasMeasuring;
				}
			}

			if (_root == null)
				return Graphics.Size.Zero;

			var layoutManager = _layoutManager ??= CreateLayoutManager();
			InMeasureMode = true;
			var result = layoutManager.Measure(widthConstraint, heightConstraint);
			InMeasureMode = false;

			return result;
		}

		internal bool InMeasureMode { get; set; }

		void AddFlexItem(int index, IView child)
		{
			if (IndependentManager is { } manager)
			{
				if (child is not BindableObject)
					(_viewInfo ??= new()).Add(child, new FlexInfo { Shrink = 1, Basis = FlexBasis.Auto });
				manager.ChildrenChanged();
				return;
			}

			if (_root == null)
				return;

			if (child is not BindableObject)
			{
				// If this is a pure Core IView, we need to track all the flex properties
				// locally because we don't have attached properties for them
				(_viewInfo ??= new()).Add(child, new FlexInfo());
			}

			var childLayout = child as FlexLayout;
			var item = childLayout?._root ?? new Flex.Item();
			InitItemProperties(child, item);
			bool independentChild = childLayout?.IndependentManager != null;
			if (independentChild)
				item.Position = (Flex.Position)childLayout.Position;
			if (childLayout == null || independentChild)
			{
				item.SelfSizing = (Flex.Item it, ref float w, ref float h, bool inMeasureMode) =>
				{
					Size request;

					if (inMeasureMode)
					{
						var sizeConstraints = item.GetConstraints();

						sizeConstraints.Width = (inMeasureMode && sizeConstraints.Width == 0) ? double.PositiveInfinity : sizeConstraints.Width;
						sizeConstraints.Height = (inMeasureMode && sizeConstraints.Height == 0) ? double.PositiveInfinity : sizeConstraints.Height;

						// Fix for #27520: GetConstraints() returns the whole container size, but an
						// item can never be arranged larger than that container minus its own
						// margins — grow/shrink only redistribute space within those bounds.
						// Measuring with the wider constraint lets wrapping content (e.g. Label
						// text) wrap against a width it will never receive at arrange time, and
						// the overflowing line ends up cut off. Tighten each axis by the item's
						// margins first...
						// (Note: IView.Measure subtracts the margin from this constraint once more
						// before the platform measures. That mirrors the arrange path, where the
						// engine frame is already reduced by the margin and ComputeFrame subtracts
						// it again from the bounds. What matters for wrapping content is that the
						// two paths agree on the final size.)
						if (!double.IsPositiveInfinity(sizeConstraints.Width))
						{
							sizeConstraints.Width = Math.Max(0, sizeConstraints.Width - (it.MarginLeft + it.MarginRight));
						}

						if (!double.IsPositiveInfinity(sizeConstraints.Height))
						{
							sizeConstraints.Height = Math.Max(0, sizeConstraints.Height - (it.MarginTop + it.MarginBottom));
						}

						// ...and when the engine has already fixed the final cross-axis size (the
						// incoming w/h, e.g. a stretched item or an explicit size request), measure
						// with exactly that. Only the cross axis is safe to clamp from w/h: the
						// main-axis value at this point is the pre-flex basis (explicit size or 0),
						// and grow/shrink can still change it before the item is arranged.
						bool mainAxisIsHorizontal = Direction == FlexDirection.Row || Direction == FlexDirection.RowReverse;

						if (!mainAxisIsHorizontal && !float.IsNaN(w) && w > 0 && w < sizeConstraints.Width)
						{
							sizeConstraints.Width = w;
						}

						if (mainAxisIsHorizontal && !float.IsNaN(h) && h > 0 && h < sizeConstraints.Height)
						{
							sizeConstraints.Height = h;
						}

						if (child is Image)
						{
							// This is a hack to get FlexLayout to behave like it did in Forms
							// Forms always did its initial image measure unconstrained, which would return
							// the intrinsic size of the image (no scaling or aspect ratio adjustments)

							sizeConstraints.Width = double.PositiveInfinity;
							sizeConstraints.Height = double.PositiveInfinity;
						}

						request = child.Measure(sizeConstraints.Width, sizeConstraints.Height);
					}
					else
					{
						// Arrange pass, do not ever run a measure here!
						// When WidthRequest/HeightRequest is explicitly set, the Flex.Item already
						// has the correct value from EnsureFlexItemPropertiesUpdated(). Return NaN
						// so layout_item preserves that value instead of overwriting it with a
						// potentially stale DesiredSize from a previous measure pass. This fixes
						// dynamic WidthRequest not updating on Android (see #31109).
						request = child.DesiredSize;
					}
					w = (!inMeasureMode && !float.IsNaN(it.Width)) ? float.NaN : (float)request.Width;
					h = (!inMeasureMode && !float.IsNaN(it.Height)) ? float.NaN : (float)request.Height;
				};
			}

			_root.InsertAt(index, item);
			SetFlexItem(child, item);
		}

		void RemoveFlexItem(IView child)
		{
			if (IndependentManager is { } manager)
			{
				_viewInfo?.Remove(child);
				manager.ChildrenChanged();
				return;
			}

			if (_root == null)
				return;

			var item = GetFlexItem(child);
			_root.Remove(item);

			switch (child)
			{
				case BindableObject bo:
					bo.ClearValue(FlexItemProperty);
					break;
				default:
					_viewInfo?.Remove(child);
					break;
			}
		}

		protected override ILayoutManager CreateLayoutManager()
		{
			if (IndependentManager is { } manager)
				return manager;

			return new FlexLayoutManager(this);
		}

		public Graphics.Rect GetFlexFrame(IView view) =>
			IndependentManager?.GetFrame(view) ?? GetFlexItem(view)?.GetFrame() ?? Graphics.Rect.Zero;

		void EnsureFlexItemPropertiesUpdated()
		{
			for (int n = 0; n < this.Count; n++)
			{
				var child = this[n];
				var flexItem = GetFlexItem(child);

				// Bindable children only need Order, Grow, Shrink, Basis and AlignSelf re-read
				// when one of those attached properties has changed since the last pass.
				if (child is not BindableObject || flexItem.NeedsFlexPropertiesUpdate)
				{
					InitFlexProperties(child, flexItem);
				}

				UpdateItemProperties(child, flexItem);
				EnsureNestedFlexPropertiesUpdated(child, flexItem);
			}
		}

		// A nested FlexLayout's items are laid out as part of the root, so its own Layout()
		// returns early. Refresh only the attached flex properties that changed for its items.
		static void EnsureNestedFlexPropertiesUpdated(IView child, Flex.Item flexItem)
		{
			if (child is not FlexLayout nested || nested._root != flexItem)
				return;

			for (int n = 0; n < nested.Count; n++)
			{
				if (nested[n] is not BindableObject nestedChild)
					continue;

				var nestedItem = GetFlexItem(nestedChild);
				if (nestedItem.NeedsFlexPropertiesUpdate)
				{
					nested.InitFlexProperties((IView)nestedChild, nestedItem);
				}

				EnsureNestedFlexPropertiesUpdated((IView)nestedChild, nestedItem);
			}
		}

		public void Layout(double width, double height)
		{
			if (IndependentManager is { } manager)
			{
				manager.Calculate(width, height, InMeasureMode);
				return;
			}

			if (_root == null)
				return;

			if (_root.Parent != null)   //Layout is only computed at root level
				return;

			EnsureFlexItemPropertiesUpdated();

			_root.Width = !double.IsPositiveInfinity((width)) ? (float)width : 0;
			_root.Height = !double.IsPositiveInfinity((height)) ? (float)height : 0;
			_root.Layout(InMeasureMode);
		}

		protected override void OnParentSet()
		{
			base.OnParentSet();
			if (IndependentManager != null)
				return;

			if (Parent != null && _root == null)
				PopulateLayout();
			else if (Parent == null && _root != null)
				ClearLayout();
		}

		void PopulateLayout()
		{
			InitLayoutProperties(_root = new Flex.Item());
			for (var i = 0; i < Children.Count; i++)
			{
				AddFlexItem(i, Children[i]);
			}
		}

		void ClearLayout()
		{
			foreach (var child in Children)
				RemoveFlexItem(child);
			_root = null;
		}

		void InitLayoutProperties(Flex.Item item)
		{
			item.AlignContent = (Flex.AlignContent)GetValue((BindableProperty<FlexAlignContent>)AlignContentProperty);
			item.AlignItems = (Flex.AlignItems)GetValue((BindableProperty<FlexAlignItems>)AlignItemsProperty);
			item.Direction = (Flex.Direction)GetValue((BindableProperty<FlexDirection>)DirectionProperty);
			item.JustifyContent = (Flex.Justify)GetValue((BindableProperty<FlexJustify>)JustifyContentProperty);
			item.Wrap = (Flex.Wrap)GetValue((BindableProperty<FlexWrap>)WrapProperty);
		}

		protected override void OnAdd(int index, IView view)
		{
			AddFlexItem(index, view);
			base.OnAdd(index, view);
		}

		protected override void OnInsert(int index, IView view)
		{
			AddFlexItem(index, view);
			base.OnInsert(index, view);
		}

		protected override void OnUpdate(int index, IView view, IView oldView)
		{
			RemoveFlexItem(oldView);
			AddFlexItem(index, view);
			base.OnUpdate(index, view, oldView);
		}

		protected override void OnRemove(int index, IView view)
		{
			base.OnRemove(index, view);
			RemoveFlexItem(view);
		}

		protected override void OnClear()
		{
			base.OnClear();
			if (IndependentManager is { } manager)
			{
				_viewInfo?.Clear();
				manager.ChildrenChanged();
				return;
			}

			ClearLayout();
			PopulateLayout();
		}
	}
}
