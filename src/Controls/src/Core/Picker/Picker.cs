#nullable disable
using System;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml;

using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A view control for picking an element from a list.
	/// </summary>
	/// <remarks>
	/// The Picker displays a list of items for the user to select from. 
	/// Users can select a single item, which is stored in the <see cref="SelectedItem"/> property with its index in <see cref="SelectedIndex"/>.
	/// The visual representation is similar to an <see cref="Entry"/>, but displays a picker interface instead of a keyboard.
	/// </remarks>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
	public partial class Picker : View, IFontElement, ITextElement, ITextAlignmentElement, IElementConfiguration<Picker>, IPicker
	{
		/// <summary>Bindable property for <see cref="TextColor"/>.</summary>
		public static readonly BindableProperty TextColorProperty = TextElement.TextColorProperty;

		/// <summary>Bindable property for <see cref="CharacterSpacing"/>.</summary>
		public static readonly BindableProperty CharacterSpacingProperty = TextElement.CharacterSpacingProperty;

		/// <summary>Bindable property for <see cref="Title"/>.</summary>
		public static readonly BindableProperty TitleProperty =
			BindableProperty.Create(nameof(Title), typeof(string), typeof(Picker), default(string));

		/// <summary>Bindable property for <see cref="TitleColor"/>.</summary>
		public static readonly BindableProperty TitleColorProperty =
			BindableProperty.Create(nameof(TitleColor), typeof(Color), typeof(Picker), default(Color));

		/// <summary>Bindable property for <see cref="SelectedIndex"/>.</summary>
		public static readonly BindableProperty SelectedIndexProperty =
			BindableProperty.Create(nameof(SelectedIndex), typeof(int), typeof(Picker), -1, BindingMode.TwoWay,
									propertyChanged: OnSelectedIndexChanged, coerceValue: CoerceSelectedIndex);

		/// <summary>Bindable property for <see cref="ItemsSource"/>.</summary>
		public static readonly BindableProperty ItemsSourceProperty =
			BindableProperty.Create(nameof(ItemsSource), typeof(IList), typeof(Picker), default(IList),
									propertyChanged: OnItemsSourceChanged);

		/// <summary>Bindable property for <see cref="SelectedItem"/>.</summary>
		public static readonly BindableProperty SelectedItemProperty =
			BindableProperty.Create(nameof(SelectedItem), typeof(object), typeof(Picker), null, BindingMode.TwoWay,
									propertyChanged: OnSelectedItemChanged);

		/// <summary>Bindable property for <see cref="FontFamily"/>.</summary>
		public static readonly BindableProperty FontFamilyProperty = FontElement.FontFamilyProperty;

		/// <summary>Bindable property for <see cref="FontSize"/>.</summary>
		public static readonly BindableProperty FontSizeProperty = FontElement.FontSizeProperty;

		/// <summary>Bindable property for <see cref="FontAttributes"/>.</summary>
		public static readonly BindableProperty FontAttributesProperty = FontElement.FontAttributesProperty;

		/// <summary>Bindable property for <see cref="FontAutoScalingEnabled"/>.</summary>
		public static readonly BindableProperty FontAutoScalingEnabledProperty = FontElement.FontAutoScalingEnabledProperty;

		/// <summary>Bindable property for <see cref="HorizontalTextAlignment"/>.</summary>
		public static readonly BindableProperty HorizontalTextAlignmentProperty = TextAlignmentElement.HorizontalTextAlignmentProperty;

		/// <summary>Bindable property for <see cref="VerticalTextAlignment"/>.</summary>
		public static readonly BindableProperty VerticalTextAlignmentProperty = TextAlignmentElement.VerticalTextAlignmentProperty;

		/// <summary>Bindable property for <see cref="IsOpen"/>.</summary>
		public static readonly BindableProperty IsOpenProperty =
			BindableProperty.Create(nameof(IPicker.IsOpen), typeof(bool), typeof(Picker), default, BindingMode.TwoWay,
				propertyChanged: OnIsOpenPropertyChanged);

		readonly Lazy<PlatformConfigurationRegistry<Picker>> _platformConfigurationRegistry;
		readonly NotifyCollectionChangedEventHandler _itemsSourceCollectionChangedEventHandler;

		/// <summary>Initializes a new instance of the Picker class.</summary>
		public Picker()
		{
			((INotifyCollectionChanged)Items).CollectionChanged += OnItemsCollectionChanged;
			_itemsSourceCollectionChangedEventHandler = CollectionChanged;
			_platformConfigurationRegistry = new Lazy<PlatformConfigurationRegistry<Picker>>(() => new PlatformConfigurationRegistry<Picker>(this));
		}
		/// <summary>Gets a value that indicates whether the font for the searchbar text is bold, italic, or neither. This is a bindable property.</summary>
		public FontAttributes FontAttributes
		{
			get { return (FontAttributes)GetValue(FontAttributesProperty); }
			set { SetValue(FontAttributesProperty, value); }
		}

		/// <summary>Gets or sets the font family for the picker text. This is a bindable property.</summary>
		/// <value>The name of the font family.</value>
		public string FontFamily
		{
			get { return (string)GetValue(FontFamilyProperty); }
			set { SetValue(FontFamilyProperty, value); }
		}

		/// <summary>Gets or sets the size of the font for the text in the picker. This is a bindable property.</summary>
		/// <value>A <see cref="double"/> representing the font size.</value>
		[System.ComponentModel.TypeConverter(typeof(FontSizeConverter))]
		public double FontSize
		{
			get { return (double)GetValue(FontSizeProperty); }
			set { SetValue(FontSizeProperty, value); }
		}

		/// <summary>Gets or sets a value indicating whether font auto-scaling is enabled. This is a bindable property.</summary>
		/// <value><see langword="true"/> if font auto-scaling is enabled; otherwise, <see langword="false"/>.</value>
		public bool FontAutoScalingEnabled
		{
			get => (bool)GetValue(FontAutoScalingEnabledProperty);
			set => SetValue(FontAutoScalingEnabledProperty, value);
		}

		TextTransform ITextElement.TextTransform
		{
			get => TextTransform.Default;
			set { }
		}

		/// <param name="source">The source parameter.</param>
		/// <param name="textTransform">The textTransform parameter.</param>
		public virtual string UpdateFormsText(string source, TextTransform textTransform)
			=> TextTransformUtilities.GetTransformedText(source, textTransform);

		void IFontElement.OnFontFamilyChanged(string oldValue, string newValue) =>
			HandleFontChanged();

		void IFontElement.OnFontSizeChanged(double oldValue, double newValue) =>
			HandleFontChanged();

		double IFontElement.FontSizeDefaultValueCreator() =>
			this.GetDefaultFontSize();

		void IFontElement.OnFontAttributesChanged(FontAttributes oldValue, FontAttributes newValue) =>
			HandleFontChanged();

		void IFontElement.OnFontAutoScalingEnabledChanged(bool oldValue, bool newValue) =>
			HandleFontChanged();

		void HandleFontChanged()
		{
			Handler?.UpdateValue(nameof(ITextStyle.Font));
			InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
		}

		void ITextElement.OnTextTransformChanged(TextTransform oldValue, TextTransform newValue) =>
			InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);

		/// <summary>Gets the list of choices.</summary>
		/// <remarks>This property is read-only, but exposes the IList interface, so items can be added using Add().</remarks>
		public IList<string> Items { get; } = new LockableObservableListWrapper();

		/// <summary>Gets or sets the source list of items to template and display. This is a bindable property.</summary>
		public IList ItemsSource
		{
			get { return (IList)GetValue(ItemsSourceProperty); }
			set { SetValue(ItemsSourceProperty, value); }
		}

		/// <summary>Gets or sets the index of the selected item of the picker. This is a bindable property.</summary>
		/// <remarks>A value of -1 represents no item selected.</remarks>
		public int SelectedIndex
		{
			get { return (int)GetValue(SelectedIndexProperty); }
			set { SetValue(SelectedIndexProperty, value); }
		}

		/// <summary>Gets or sets the selected item. This is a bindable property.</summary>
		public object SelectedItem
		{
			get { return GetValue(SelectedItemProperty); }
			set { SetValue(SelectedItemProperty, value); }
		}

		/// <summary>Gets or sets the text color. This is a bindable property.</summary>
		public Color TextColor
		{
			get { return (Color)GetValue(TextElement.TextColorProperty); }
			set { SetValue(TextElement.TextColorProperty, value); }
		}

		/// <summary>Gets or sets the character spacing for the picker text. This is a bindable property.</summary>
		/// <value>A <see cref="double"/> representing the spacing between characters.</value>
		public double CharacterSpacing
		{
			get { return (double)GetValue(TextElement.CharacterSpacingProperty); }
			set { SetValue(TextElement.CharacterSpacingProperty, value); }
		}

		/// <summary>Gets or sets the title for the Picker. This is a bindable property.</summary>
		/// <remarks>Depending on the platform, the Title is shown as a placeholder, headline, or not showed at all.</remarks>
		public string Title
		{
			get { return (string)GetValue(TitleProperty); }
			set { SetValue(TitleProperty, value); }
		}

		/// <summary>Gets or sets the color of the title text. This is a bindable property.</summary>
		/// <value>The <see cref="Color"/> of the title text.</value>
		public Color TitleColor
		{
			get { return (Color)GetValue(TitleColorProperty); }
			set { SetValue(TitleColorProperty, value); }
		}

		/// <summary>Gets or sets the horizontal text alignment. This is a bindable property.</summary>
		/// <value>A <see cref="TextAlignment"/> value representing the horizontal alignment.</value>
		public TextAlignment HorizontalTextAlignment
		{
			get { return (TextAlignment)GetValue(TextAlignmentElement.HorizontalTextAlignmentProperty); }
			set { SetValue(TextAlignmentElement.HorizontalTextAlignmentProperty, value); }
		}

		/// <summary>Gets or sets the vertical text alignment. This is a bindable property.</summary>
		/// <value>A <see cref="TextAlignment"/> value representing the vertical alignment.</value>
		public TextAlignment VerticalTextAlignment
		{
			get { return (TextAlignment)GetValue(TextAlignmentElement.VerticalTextAlignmentProperty); }
			set { SetValue(TextAlignmentElement.VerticalTextAlignmentProperty, value); }
		}

		BindingBase _itemDisplayBinding;
		/// <summary>Gets or sets a binding that selects the property that will be displayed for each object in the list of items.</summary>
		[DoesNotInheritDataType]
		public BindingBase ItemDisplayBinding
		{
			get { return _itemDisplayBinding; }
			set
			{
				if (_itemDisplayBinding == value)
					return;

				OnPropertyChanging();
				var oldValue = value;
				_itemDisplayBinding = value;
				OnItemDisplayBindingChanged(oldValue, _itemDisplayBinding);
				OnPropertyChanged();
			}
		}

		/// <summary>Gets or sets a value indicating whether the picker is open. This is a bindable property.</summary>
		/// <value><see langword="true"/> if the picker is open; otherwise, <see langword="false"/>.</value>
		public bool IsOpen
		{
			get => (bool)GetValue(IsOpenProperty);
			set => SetValue(IsOpenProperty, value);
		}

		static void OnIsOpenPropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			((Picker)bindable).OnIsOpenPropertyChanged((bool)oldValue, (bool)newValue);
		}

		public event EventHandler SelectedIndexChanged;
		public event EventHandler<PickerOpenedEventArgs> Opened;
		public event EventHandler<PickerClosedEventArgs> Closed;

		static readonly BindableProperty s_displayProperty =
			BindableProperty.Create("Display", typeof(string), typeof(Picker), default(string));

		bool _hasPendingSelectedIndex;
		int _pendingSelectedIndex;
		int _selectionRequestVersion;
		bool _updatingItemForClearedIndex;
		bool _settingSelectedIndexInternally;
		bool _suppressSelectedIndexChanged;

		// While the bindings are re-applied to a new BindingContext, the SelectedItem/SelectedIndex bindings may still
		// point at the previous context, so the selection is reconciled once all of them have been applied (#41308)
		bool _itemsChangedWhileApplyingBindingContext;
		bool _itemsSourceChangedSinceBindingsCompleted;
		bool _equivalentItemsSourceChangedWhileApplyingBindingContext;
#if ANDROID || IOS || MACCATALYST || WINDOWS
		bool _mapEquivalentItemsBeforeItemsSource;
#endif
		bool _itemsSourceReplacedSelection;
		bool _itemsResetWhileApplyingBindingContext;
		bool _itemsChangedBeforeAbortedBindingContext;
		bool _itemsResetBeforeAbortedBindingContext;
		bool _itemsResetAfterIndexRequest;
		bool _deferredCollectionClearedNullSelection;
		bool _reconcileCollectionAfterIndex;
		bool _selectedItemChangedWhileApplyingBindingContext;
		bool _selectedItemChangedBeforeAbortedBindingContext;
		bool _itemSelectedAfterIndexRequest;
		bool _handlerItemsPending;
		bool _suppressedAncestorMultiBindingItemWrite;
		(MultiBinding Binding, bool OnlyContextSources, HashSet<BindingBase> OutgoingAncestors)? _deferredOutputItemWrite;
		(MultiBinding Binding, bool OnlyContextSources, HashSet<BindingBase> OutgoingAncestors)? _deferredOutputIndexWrite;
		HashSet<BindingBase> _replayingOutgoingOutputAncestors;

		internal bool IsRebindingSelection => IsApplyingBindingContext;
		IViewHandler _deferredItemsSourceHandler;
		IViewHandler _deferredSelectedItemHandler;
		bool _replayingItemsSourceMapping;
		bool _mappingItemsBeforeIndexReattached;
		bool _reenteredBindingContext;
		bool _itemBindingApplied;
		BindingBase _reattachedItemBinding;
		BindingBase _reattachedIndexBinding;
		BindingBase _reattachedItemsSourceBinding;
		bool _reattachedIndexBeforeItem;
		bool _indexRequestedAfterItemBinding;
		bool _indexRequestedAfterItemChange;
		bool _manualIndexAfterBindingRequest;
		bool _indexWriteDeferredUntilItemsSourceReattaches;
		int _indexRequestVersion;
		(BindingBase Binding, int Index, SetValueFlags Attributes, SetValuePrivateFlags PrivateAttributes, SetterSpecificity Specificity,
			bool WasPending, bool AppliedImmediately, bool MatchesSelection)? _indexRequest;

		bool ShouldDeferSelectionForBindingContext => IsApplyingBindingContext &&
			(GetContext(ItemsSourceProperty)?.Bindings.GetValue() is not null ||
			 GetContext(SelectedItemProperty)?.Bindings.GetValue() is not null);

		bool ShouldDeferItemsForBindingContext
		{
			get
			{
				if (!IsApplyingBindingContext)
					return false;

				var indexBinding = GetContext(SelectedIndexProperty)?.Bindings.GetValue();
				var itemBinding = GetContext(SelectedItemProperty)?.Bindings.GetValue();
				if (itemBinding is not null)
					return !HasOnlyIndependentSources(itemBinding, this) ||
						(indexBinding is not null && !HasOnlyIndependentSources(indexBinding, this));

				return indexBinding is not null &&
					(GetContext(ItemsSourceProperty)?.Bindings.GetValue() is not null ||
					 indexBinding.GetRealizedMode(SelectedIndexProperty) is not (BindingMode.OneWay or BindingMode.OneTime));
			}
		}

		bool CanReconcileIndependentCollectionInOrder
		{
			get
			{
				if (CanReconcileReattachedSelectionOnItemsSource)
					return true;

				if (_itemsChangedWhileApplyingBindingContext || _indexRequest is { AppliedImmediately: false })
					return false;

				var indexBinding = GetContext(SelectedIndexProperty)?.Bindings.GetValue();
				var itemBinding = GetContext(SelectedItemProperty)?.Bindings.GetValue();
				if (indexBinding is null && IsInputOnlySelectionBinding(SelectedItemProperty))
					return true;

				var itemsBinding = GetContext(ItemsSourceProperty)?.Bindings.GetValue();
				if (itemBinding is null &&
					(itemsBinding is null || HasOnlyIndependentSources(itemsBinding, this) ||
					 (itemsBinding == _reattachedItemsSourceBinding && IsImplicitBinding(itemsBinding))) &&
					CanReconcileWithReattachedOutputIndex(indexBinding))
					return true;

				if (itemsBinding is null && itemBinding is null && CanReconcileWithReattachedIndex(indexBinding) &&
					!HasOutgoingTwoWayTypedAncestorIndexBinding())
					return true;

				if (HasTwoInputOnlySelectionBindings)
					return true;

				bool indexIsUnbound = indexBinding is null;
				if (itemBinding is null && IsInputOnlySelectionBinding(SelectedIndexProperty))
					return true;

				// The explicit index can be updated even before the implicit items source reattaches.
				if (itemBinding is null && _indexRequest is null && !_itemsSourceChangedSinceBindingsCompleted &&
					!_itemsChangedBeforeAbortedBindingContext && IsImplicitBinding(itemsBinding) &&
					(_reattachedItemsSourceBinding is null ||
					 (itemsBinding == _reattachedItemsSourceBinding && itemsBinding.HasAppliedSource(BindingContext))) &&
					CanReconcileWithReattachedIndex(indexBinding) &&
					HasAppliedExplicitSource(indexBinding))
					return true;

				if (itemBinding is null && !_hasPendingSelectedIndex &&
					indexBinding?.GetRealizedMode(SelectedIndexProperty) == BindingMode.TwoWay &&
					((HasExplicitSource(itemsBinding) && HasExplicitSource(indexBinding)) ||
					 (HasSelfSource(itemsBinding) && HasAppliedExplicitSource(indexBinding))))
					return true;

				if (HasExplicitItemsSourceBinding || HasAncestorItemsSourceBinding ||
					(IsIndependentItemsSourceMultiBinding(itemsBinding) && !_itemsSourceChangedSinceBindingsCompleted))
				{
					return ((IsInputOnlySelectionBinding(SelectedIndexProperty) || CanReconcileWithAppliedIndex(indexBinding)) &&
							itemBinding is null) ||
						(indexIsUnbound && CanReconcileWithReattachedItem) ||
						((indexIsUnbound || CanReconcileWithAppliedIndex(indexBinding)) &&
						 itemBinding is MultiBinding multiBinding && HasOnlyIndependentSources(multiBinding, this));
				}

				if (itemBinding is null &&
					(HasSelfSource(itemsBinding) || (HasTemplatedParentSource(itemsBinding) &&
					 !_itemsSourceChangedSinceBindingsCompleted && !_itemsChangedBeforeAbortedBindingContext)) &&
					CanReconcileWithAppliedIndex(indexBinding))
					return true;

				if (itemBinding is null && CanReconcileIndexBeforeImplicitItemsSourceReattaches(itemsBinding, indexBinding))
					return true;

				return _reattachedItemsSourceBinding is not null &&
					_reattachedItemsSourceBinding == GetContext(ItemsSourceProperty)?.Bindings.GetValue() &&
					(indexIsUnbound
						? CanReconcileWithReattachedItem
						: itemBinding is null && CanReconcileWithAppliedIndex(indexBinding));
			}
		}

		bool CanReconcileWithReattachedItem =>
			!_hasPendingSelectedIndex &&
			_reattachedItemBinding?.GetRealizedMode(SelectedItemProperty) == BindingMode.TwoWay &&
			_reattachedItemBinding == GetContext(SelectedItemProperty)?.Bindings.GetValue() &&
			(SelectedItem is not null || SelectedIndex >= 0);

		bool CanReconcileWithAppliedIndex(BindingBase indexBinding) =>
			_indexRequest is { AppliedImmediately: true } request &&
			request.Binding == indexBinding && indexBinding == _reattachedIndexBinding &&
			!_hasPendingSelectedIndex &&
			indexBinding.GetRealizedMode(SelectedIndexProperty) is BindingMode.TwoWay or BindingMode.OneWay or BindingMode.OneTime;

		bool CanReconcileWithReattachedIndex(BindingBase indexBinding) =>
			!_hasPendingSelectedIndex &&
			indexBinding == _reattachedIndexBinding &&
			indexBinding?.GetRealizedMode(SelectedIndexProperty) == BindingMode.TwoWay;

		bool CanReconcileWithReattachedOutputIndex(BindingBase indexBinding) =>
			!_itemsSourceChangedSinceBindingsCompleted && !_itemsChangedBeforeAbortedBindingContext &&
			!_hasPendingSelectedIndex && indexBinding == _reattachedIndexBinding &&
			indexBinding?.GetRealizedMode(SelectedIndexProperty) == BindingMode.OneWayToSource &&
			(HasOnlyIndependentSources(indexBinding, this) ||
			 ((indexBinding is MultiBinding || IsImplicitBinding(indexBinding)) &&
			  HasReattachedSelectionSources(indexBinding, BindingContext)));

		bool CanReconcileIndexBeforeImplicitItemsSourceReattaches(BindingBase itemsBinding, BindingBase indexBinding) =>
			itemsBinding != _reattachedItemsSourceBinding && IsImplicitBinding(itemsBinding) &&
			IsImplicitBinding(indexBinding) && CanReconcileWithReattachedIndex(indexBinding) &&
			CanReconcileWithAppliedIndex(indexBinding) && indexBinding.HasAppliedSource(BindingContext) &&
			!_itemsSourceChangedSinceBindingsCompleted && !_manualIndexAfterBindingRequest && !_itemSelectedAfterIndexRequest;

		private protected override bool TryDeferBindingContextValue(BindableProperty property, object value,
			SetValueFlags attributes, ref SetValuePrivateFlags privateAttributes, SetterSpecificity specificity)
		{
			if (property == SelectedIndexProperty &&
				((specificity == SetterSpecificity.FromHandler && _mappingItemsBeforeIndexReattached) ||
				 (specificity == SetterSpecificity.ManualValueSetter &&
				  (_reenteredBindingContext || (privateAttributes & SetValuePrivateFlags.Converted) == 0))))
				privateAttributes |= GetOutgoingIndexWriteFlags((int)value, checkAppliedSource: specificity == SetterSpecificity.ManualValueSetter);

			if (property == SelectedItemProperty)
			{
				if ((privateAttributes & SetValuePrivateFlags.Converted) != 0)
				{
					if (GetContext(property)?.Bindings.GetSpecificity() == specificity)
					{
						if ((value is not null && HasTwoInputOnlySelectionBindings && GetIndexOfItem(value) < 0 ||
							 !Equals(value, SelectedItem) && CanDeferAncestorItemsForLocalItem) &&
							GetContext(ItemsSourceProperty)?.Bindings.GetValue() is TypedBindingBase
							{ Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.FindAncestorBindingContext } })
						{
							var bindingContext = BindingContext;
							var bindingBeforeRefresh = GetContext(property)?.Bindings.GetValue();
							RefreshTypedAncestorItemsBeforeClamping();
							if (!ReferenceEquals(bindingContext, BindingContext) ||
								bindingBeforeRefresh != GetContext(property)?.Bindings.GetValue())
								return true;
						}

						// A composite may publish its cached value before all its writable ancestor children reattach.
						if (!HasOutgoingTwoWayTypedAncestorItemBinding())
						{
							_itemBindingApplied = true;
							_indexRequestedAfterItemBinding = false;
						}
					}
				}
				else if (specificity == SetterSpecificity.ManualValueSetter && _indexRequest is not null)
					_itemSelectedAfterIndexRequest = true;
			}

			if (property == SelectedItemProperty &&
				(specificity == SetterSpecificity.FromHandler || specificity == SetterSpecificity.ManualValueSetter) &&
				!_itemBindingApplied && GetContext(property)?.Bindings.GetValue() is { } itemBinding &&
				itemBinding != _reattachedItemBinding &&
				!HasReattachedSelectionSources(itemBinding, BindingContext))
			{
				var (implicitWrite, independentWrite) = GetSelectionBindingWrites(itemBinding, property.DefaultBindingMode);
				if (implicitWrite)
				{
					// An app can select an item before its binding has switched contexts.
					privateAttributes |= independentWrite ? SetValuePrivateFlags.SkipImplicitMultiBindingSourceUpdates
						: SetValuePrivateFlags.SkipSourceUpdate;
					if (itemBinding is MultiBinding outputItem &&
						outputItem.GetRealizedMode(property) == BindingMode.OneWayToSource && !Equals(value, SelectedItem))
						_deferredOutputItemWrite = (outputItem, independentWrite,
							independentWrite ? GetOutgoingOutputAncestors(outputItem, null) : null);
					if (itemBinding is MultiBinding && !Equals(value, SelectedItem) && HasOutgoingTwoWayTypedAncestorItemBinding())
						_suppressedAncestorMultiBindingItemWrite = true;
				}
			}

			if (property != SelectedIndexProperty)
				return false;

			if (_settingSelectedIndexInternally)
			{
				if (specificity == SetterSpecificity.FromHandler && (int)value != SelectedIndex &&
					GetContext(SelectedItemProperty)?.Bindings.GetValue() is null &&
					CanReconcileIndexBeforeImplicitItemsSourceReattaches(
						GetContext(ItemsSourceProperty)?.Bindings.GetValue(), GetContext(SelectedIndexProperty)?.Bindings.GetValue()))
				{
					// Normalize the current items now, but don't write their index to a model that may supply a different list.
					privateAttributes |= SetValuePrivateFlags.SkipSourceUpdate;
					_indexWriteDeferredUntilItemsSourceReattaches = true;
				}
				return false;
			}

			var context = GetContext(SelectedIndexProperty);
			var binding = context?.Bindings.GetValue();

			// MultiBinding proxy updates publish a converted target value at manual specificity.
			bool compositeUpdate = specificity == SetterSpecificity.ManualValueSetter &&
				(privateAttributes & SetValuePrivateFlags.Converted) != 0 && binding is MultiBinding;
			if (specificity == SetterSpecificity.ManualValueSetter && !compositeUpdate)
			{
				_deferredCollectionClearedNullSelection = false;
				_manualIndexAfterBindingRequest = _indexRequest is not null;
				if (GetContext(SelectedIndexProperty)?.Bindings.GetValue() is null)
					_indexRequestedAfterItemChange = _selectedItemChangedWhileApplyingBindingContext;
				return false;
			}

			if (!ShouldDeferSelectionForBindingContext)
				return false;

			if (binding is null || (!compositeUpdate && context.Bindings.GetSpecificity() != specificity))
				return false;

			if (compositeUpdate && GetContext(SelectedItemProperty)?.Bindings.GetValue() is null)
				return false;

			// A composite's cached value is not a request from the incoming ancestor.
			if (binding is MultiBinding && HasOutgoingTwoWayTypedAncestorIndexBinding())
				return true;

			// Apply in binding order when the linked selection cannot write to the outgoing
			// context and coercion cannot write an incorrect index back.
			var indexMode = binding.GetRealizedMode(SelectedIndexProperty);
			var index = (int)value;
			var itemsBinding = GetContext(ItemsSourceProperty)?.Bindings.GetValue();
			if (index == SelectedIndex && indexMode == BindingMode.TwoWay &&
				itemsBinding != _reattachedItemsSourceBinding && IsImplicitBinding(itemsBinding) &&
				HasAppliedAncestorElementSource(binding) && CanApplyTwoWayItemBeforeIndex(index, selectionCleared: false))
			{
				// The ancestor is echoing the index just set by the incoming item. Don't replay
				// that index as a separate request if the incoming list later moves the item.
				return false;
			}

			if ((index >= Items.Count && indexMode is BindingMode.OneWay or BindingMode.OneTime &&
				 (GetContext(SelectedItemProperty)?.Bindings.GetValue() is null || HasTwoInputOnlySelectionBindings)) ||
				(index != SelectedIndex && CanDeferAncestorItemsForLocalIndex(binding)))
			{
				var bindingContext = BindingContext;
				RefreshTypedAncestorItemsBeforeClamping();
				// Reloading the items can synchronously rebind selection.
				if (!ReferenceEquals(bindingContext, BindingContext) || binding != context.Bindings.GetValue())
					return true;
			}

			int itemCount = Items.Count;
			bool explicitItemsSource = HasExplicitItemsSourceBinding;
			bool applyImmediately = itemCount > 0 &&
				(GetContext(SelectedItemProperty)?.Bindings.GetValue() is null ||
				 CanApplyInputOnlySelectionInOrder || CanUseRebuiltItemsForSelectionInOrder ||
				 CanApplyIndexWithFixedIndependentItemSource(index, itemCount)) &&
				(indexMode is BindingMode.OneWay or BindingMode.OneTime || (indexMode == BindingMode.TwoWay &&
				 (explicitItemsSource || (index >= -1 && index < itemCount))));
			if (compositeUpdate && !applyImmediately)
				privateAttributes |= SetValuePrivateFlags.SkipSourceUpdate;
			// The final composite apply must not demote its deferred converted value.
			if (!compositeUpdate && binding is MultiBinding &&
				_indexRequest is { AppliedImmediately: false } convertedRequest &&
				ReferenceEquals(convertedRequest.Binding, binding) &&
				convertedRequest.Specificity == SetterSpecificity.ManualValueSetter)
				specificity = convertedRequest.Specificity;

			_indexRequestVersion = unchecked(_indexRequestVersion + 1);
			_indexWriteDeferredUntilItemsSourceReattaches = false;
			_indexRequest = (binding, index, attributes, privateAttributes, specificity,
				itemCount == 0 && index >= 0, applyImmediately,
				!applyImmediately && !_hasPendingSelectedIndex &&
				((_itemsResetWhileApplyingBindingContext && indexMode is (BindingMode.OneWay or BindingMode.OneTime) && index == SelectedIndex) ||
				 (_selectedItemChangedWhileApplyingBindingContext && indexMode == BindingMode.TwoWay &&
				  _reattachedItemBinding is not null &&
				  _reattachedItemBinding == GetContext(SelectedItemProperty)?.Bindings.GetValue())) &&
				index >= 0 && SelectedItem is { } item && GetIndexOfItem(item) == index);
			_itemSelectedAfterIndexRequest = false;
			_manualIndexAfterBindingRequest = false;
			_itemsResetAfterIndexRequest = false;
			_reconcileCollectionAfterIndex = false;
			_indexRequestedAfterItemBinding = _itemBindingApplied;
			_indexRequestedAfterItemChange = _selectedItemChangedWhileApplyingBindingContext;
			return !applyImmediately;
		}

		private protected override void OnBindingContextBindingApplied(BindableProperty property, BindingBase binding)
		{
			if (property == SelectedItemProperty)
			{
				if (binding == GetContext(property)?.Bindings.GetValue() && HasOutgoingTwoWayTypedAncestorItemBinding())
					return;

				_reattachedItemBinding = binding;
				if (_deferredOutputItemWrite is { } deferred && binding == deferred.Binding)
				{
					_deferredOutputItemWrite = null;
					// A source setter may have selected an item before the remaining children reattached.
					var context = BindingContext;
					if (ReplayOutputSelection(property, binding, deferred.OnlyContextSources, deferred.OutgoingAncestors) &&
						(!ReferenceEquals(context, BindingContext) || binding != GetContext(property)?.Bindings.GetValue()))
						return;
				}
				if (SelectedItem is { } item && (CanUseRebuiltItemsForSelectionInOrder || CanSelectReattachedItemFromRebuiltItems))
				{
					var index = GetIndexOfItem(item);
					if (index >= 0)
					{
						if (CanSelectReattachedItemFromRebuiltItems)
							UpdateSelectedIndex(index);
						// An unchanged index does not trigger its mapper.
						if (_handlerItemsPending && index == SelectedIndex)
							UpdateHandlerItems();
						if (!_handlerItemsPending && index == SelectedIndex)
							DispatchDeferredSelectedItemMapping();
					}
				}
			}
			else if (property == SelectedIndexProperty)
			{
				if (binding == GetContext(property)?.Bindings.GetValue() &&
					(HasOutgoingTwoWayTypedAncestorIndexBinding() ||
					 HasOutgoingOutputAncestorIndexBinding()))
					return;

				_reattachedIndexBinding = binding;
				_reattachedIndexBeforeItem = _reattachedItemBinding is null;
				if (_deferredOutputIndexWrite is { } deferred && binding == deferred.Binding)
				{
					_deferredOutputIndexWrite = null;
					ReplayOutputSelection(property, binding, deferred.OnlyContextSources, deferred.OutgoingAncestors);
				}
			}
			else if (property == ItemsSourceProperty)
			{
				_reattachedItemsSourceBinding = binding;
				if (_indexWriteDeferredUntilItemsSourceReattaches && !_itemsSourceChangedSinceBindingsCompleted)
				{
					_indexWriteDeferredUntilItemsSourceReattaches = false;
					if (!_manualIndexAfterBindingRequest && !_itemSelectedAfterIndexRequest &&
						_indexRequest is { AppliedImmediately: true } request && request.Index != SelectedIndex &&
						request.Binding == GetContext(SelectedIndexProperty)?.Bindings.GetValue() &&
						request.Binding.HasAppliedSource(BindingContext) &&
						binding == GetContext(ItemsSourceProperty)?.Bindings.GetValue())
						ApplyBindingFromTarget(request.Binding);
				}

				if (_itemsSourceChangedSinceBindingsCompleted && !HasExplicitSource(binding) && !HasSelfSource(binding) &&
					binding == GetContext(ItemsSourceProperty)?.Bindings.GetValue())
				{
					if (IsImplicitBinding(binding) && HasTwoInputOnlySelectionBindings)
					{
						// Earlier ancestor bindings may have waited to see whether the items were replaced.
						var context = BindingContext;
						bool indexFirst = _reattachedIndexBeforeItem;
						if (indexFirst)
							RefreshReattachedAncestorSelection(SelectedIndexProperty, _reattachedIndexBinding);
						if (ReferenceEquals(context, BindingContext))
							RefreshReattachedAncestorSelection(SelectedItemProperty, _reattachedItemBinding);
						if (!indexFirst && ReferenceEquals(context, BindingContext))
							RefreshReattachedAncestorSelection(SelectedIndexProperty, _reattachedIndexBinding);
					}
					else if (_itemsSourceReplacedSelection && GetContext(SelectedIndexProperty)?.Bindings.GetValue() is null &&
						IsInputOnlySelectionBinding(SelectedItemProperty))
						RefreshReattachedAncestorSelection(SelectedItemProperty, _reattachedItemBinding);
				}
			}
		}

		void RefreshReattachedAncestorSelection(BindableProperty property, BindingBase binding)
		{
			if (binding is not TypedBindingBase
				{ Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.FindAncestorBindingContext } } ||
				GetContext(property) is not { } context || binding != context.Bindings.GetValue())
				return;

			var specificity = context.Bindings.GetSpecificity();
			binding.Unapply(fromBindingContextChanged: true);
			binding.Apply(BindingContext, this, property, fromBindingContextChanged: true, specificity);
		}

		bool ReplayOutputSelection(BindableProperty property, BindingBase binding, bool onlyContextSources,
			HashSet<BindingBase> outgoingAncestors)
		{
			if (binding != GetContext(property)?.Bindings.GetValue() ||
				!HasReattachedSelectionSources(binding, BindingContext, allowIndependentMultiBinding: true))
				return false;

			var previousAncestors = _replayingOutgoingOutputAncestors;
			_replayingOutgoingOutputAncestors = outgoingAncestors;
			try
			{
				ApplyBindingFromTarget(binding, onlyContextSources
					? SetValuePrivateFlags.OnlyContextMultiBindingSourceUpdates : SetValuePrivateFlags.Default);
			}
			finally
			{
				_replayingOutgoingOutputAncestors = previousAncestors;
			}
			return true;
		}

		SetValuePrivateFlags GetOutgoingIndexWriteFlags(int index, bool checkAppliedSource = false)
		{
			if (GetContext(SelectedIndexProperty)?.Bindings.GetValue() is not { } binding ||
				binding == _reattachedIndexBinding || (checkAppliedSource && HasReattachedSelectionSources(binding, BindingContext)))
				return SetValuePrivateFlags.Default;

			var (implicitWrite, independentWrite) = GetSelectionBindingWrites(binding, SelectedIndexProperty.DefaultBindingMode);
			if (implicitWrite && index.Clamp(-1, Items.Count - 1) != SelectedIndex &&
				binding is MultiBinding outputIndex &&
				outputIndex.GetRealizedMode(SelectedIndexProperty) == BindingMode.OneWayToSource)
			{
				// Standalone ancestor output bindings can cache the converted index without writing to the old owner.
				if (outputIndex == GetStandaloneOutputAncestorIndexBinding())
					return SetValuePrivateFlags.SkipImplicitMultiBindingSourceUpdates;

				_deferredOutputIndexWrite = (outputIndex, independentWrite,
					independentWrite ? GetOutgoingOutputAncestors(outputIndex, null) : null);
			}
			return !implicitWrite ? SetValuePrivateFlags.Default :
				independentWrite ? SetValuePrivateFlags.SkipImplicitMultiBindingSourceUpdates : SetValuePrivateFlags.SkipSourceUpdate;
		}

		(bool ImplicitWrite, bool IndependentWrite) GetSelectionBindingWrites(BindingBase binding, BindingMode defaultMode)
		{
			var mode = binding.Mode == BindingMode.Default ? defaultMode : binding.Mode;
			if (mode is not (BindingMode.TwoWay or BindingMode.OneWayToSource))
				return default;

			if (binding is MultiBinding multiBinding)
			{
				bool implicitWrite = false, independentWrite = false;
				for (var i = 0; i < multiBinding.Bindings.Count; i++)
				{
					var writes = GetSelectionBindingWrites(multiBinding.Bindings[i], mode);
					implicitWrite |= writes.ImplicitWrite;
					independentWrite |= writes.IndependentWrite;
				}
				return (implicitWrite, independentWrite);
			}

			return binding.HasOutgoingBindingContextSource(this) ? (true, false) : (false, true);
		}

		HashSet<BindingBase> GetOutgoingOutputAncestors(MultiBinding binding, HashSet<BindingBase> ancestors)
		{
			for (var i = 0; i < binding.Bindings.Count; i++)
			{
				var child = binding.Bindings[i];
				if (child is MultiBinding nested)
					ancestors = GetOutgoingOutputAncestors(nested, ancestors);
				else if (HasAncestorContextSource(child) && child.HasOutgoingBindingContextSource(this))
					(ancestors ??= []).Add(child);
			}

			return ancestors;
		}

		internal bool ShouldReplayOutputSelectionChild(BindingBase binding) =>
			IsImplicitBinding(binding) || _replayingOutgoingOutputAncestors?.Contains(binding) == true;

		static bool HasOnlyIndependentSources(BindingBase binding, Element target)
		{
			if (binding is not MultiBinding multiBinding)
			{
				return HasExplicitSource(binding) || HasAncestorElementSource(binding) || HasSelfSource(binding) ||
					HasTemplatedParentSource(binding) ||
					(HasAncestorContextSource(binding) && !binding.HasOutgoingBindingContextSource(target));
			}

			for (var i = 0; i < multiBinding.Bindings.Count; i++)
				if (!HasOnlyIndependentSources(multiBinding.Bindings[i], target))
					return false;

			return multiBinding.Bindings.Count > 0;
		}

		static bool HasExplicitSource(BindingBase binding) => binding is
			Binding { Source: not (null or RelativeBindingSource) } or TypedBindingBase { Source: not (null or RelativeBindingSource) };

		static bool HasAppliedExplicitSource(BindingBase binding) => binding switch
		{
			Binding { Source: not (null or RelativeBindingSource) } ordinary => ordinary.HasAppliedSource(ordinary.Source),
			TypedBindingBase { Source: not (null or RelativeBindingSource) } typed => typed.HasAppliedSource(typed.Source),
			_ => false
		};

		static bool IsImplicitBinding(BindingBase binding) => binding is
			Binding { Source: null } or TypedBindingBase { Source: null };

		bool HasReattachedSelectionSources(BindingBase binding, object source, bool allowIndependentMultiBinding = false)
		{
			bool hasImplicitSource = false;
			return HasSafeReattachedSelectionSources(binding, source, ref hasImplicitSource) &&
				(hasImplicitSource || (allowIndependentMultiBinding && binding is MultiBinding));
		}

		bool HasSafeReattachedSelectionSources(BindingBase binding, object source, ref bool hasImplicitSource)
		{
			if (binding is not MultiBinding multiBinding)
			{
				if (!IsImplicitBinding(binding))
					return HasOnlyIndependentSources(binding, this);

				hasImplicitSource = true;
				return binding.HasAppliedSource(source);
			}

			var bindings = multiBinding.Bindings;
			for (int i = 0; i < bindings.Count; i++)
				if (!HasSafeReattachedSelectionSources(bindings[i], source, ref hasImplicitSource))
					return false;

			return bindings.Count > 0;
		}

		static bool HasAncestorElementSource(BindingBase binding) => binding is
			Binding { Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.FindAncestor } } or
			TypedBindingBase { Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.FindAncestor } };

		bool HasAppliedAncestorElementSource(BindingBase binding)
		{
			var source = binding switch
			{
				Binding { Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.FindAncestor } relative } => relative,
				TypedBindingBase { Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.FindAncestor } relative } => relative,
				_ => null,
			};
			return source?.ResolveAncestorSource(binding.RelativeSourceTargetOverride ?? this) is { } ancestor &&
				binding.HasAppliedSource(ancestor);
		}

		static bool HasSelfSource(BindingBase binding) => binding is
			Binding { Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.Self } } or
			TypedBindingBase { Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.Self } };

		bool HasAppliedSelfSource(BindingBase binding) =>
			HasSelfSource(binding) && binding.HasAppliedSource(binding.RelativeSourceTargetOverride ?? this);

		static bool HasTemplatedParentSource(BindingBase binding) => binding is
			Binding { Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.TemplatedParent } } or
			TypedBindingBase { Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.TemplatedParent } };

		static bool HasAncestorContextSource(BindingBase binding) => binding is
			Binding { Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.FindAncestorBindingContext } } or
			TypedBindingBase { Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.FindAncestorBindingContext } };

		bool HasExplicitItemsSourceBinding => HasExplicitSource(GetContext(ItemsSourceProperty)?.Bindings.GetValue());

		bool HasAncestorItemsSourceBinding => HasAncestorElementSource(GetContext(ItemsSourceProperty)?.Bindings.GetValue());

		bool IsIndependentItemsSourceMultiBinding(BindingBase binding) =>
			binding is MultiBinding && HasOnlyIndependentSources(binding, this);

		bool HasOnlyAppliedIndependentSources(BindingBase binding)
		{
			if (binding is not MultiBinding multi)
				return HasAppliedIndependentSource(binding);

			for (var i = 0; i < multi.Bindings.Count; i++)
				if (!HasOnlyAppliedIndependentSources(multi.Bindings[i]))
					return false;

			return multi.Bindings.Count > 0;
		}

		bool HasAppliedIndependentSource(BindingBase binding) =>
			HasAppliedExplicitSource(binding) || HasAppliedSelfSource(binding) ||
			HasAppliedAncestorElementSource(binding) || HasAppliedTemplatedParentSource(binding) ||
			(binding is { IsApplied: true } && HasIndependentAncestorContextSource(binding));

		bool CanApplyInputOnlySelectionInOrder =>
			(GetContext(ItemsSourceProperty)?.Bindings.GetValue() is null || HasExplicitItemsSourceBinding ||
			 (!_itemsChangedWhileApplyingBindingContext && _indexRequest is not { AppliedImmediately: false })) &&
			HasTwoInputOnlySelectionBindings;

		bool HasTwoInputOnlySelectionBindings =>
			IsInputOnlySelectionBinding(SelectedItemProperty) && IsInputOnlySelectionBinding(SelectedIndexProperty);

		bool CanApplyTwoWayItemBeforeIndex(int index, bool selectionCleared)
		{
			if (!_itemBindingApplied || _indexRequest is not null || _itemsChangedWhileApplyingBindingContext ||
				GetContext(SelectedItemProperty)?.Bindings.GetValue()?.GetRealizedMode(SelectedItemProperty) != BindingMode.TwoWay)
				return false;

			var itemsBinding = GetContext(ItemsSourceProperty)?.Bindings.GetValue();
			if (IsInputOnlySelectionBinding(SelectedIndexProperty))
				return index >= 0 || itemsBinding is null ||
					(selectionCleared && !_itemsSourceChangedSinceBindingsCompleted && !_itemsChangedBeforeAbortedBindingContext &&
					 HasAppliedExplicitSource(itemsBinding));

			return GetContext(SelectedIndexProperty)?.Bindings.GetValue() is { } indexBinding &&
				indexBinding.GetRealizedMode(SelectedIndexProperty) is BindingMode.TwoWay or BindingMode.OneWayToSource &&
				HasOnlyAppliedIndependentSources(indexBinding) &&
				(itemsBinding is null ||
				 (!_itemsSourceChangedSinceBindingsCompleted && !_itemsChangedBeforeAbortedBindingContext &&
				  (index >= 0
					? HasExplicitSource(itemsBinding) || HasSelfSource(itemsBinding) || HasAppliedAncestorElementSource(itemsBinding) ||
					  HasAppliedTemplatedParentSource(itemsBinding) || HasIndependentAncestorContextSource(itemsBinding) ||
					  CanApplyItemBeforeImplicitItemsSource(itemsBinding, index) ||
					  (itemsBinding is MultiBinding && HasOnlyAppliedIndependentSources(itemsBinding))
					: selectionCleared && HasOnlyAppliedIndependentSources(itemsBinding))));
		}

		bool CanApplyItemBeforeImplicitItemsSource(BindingBase itemsBinding, int index) =>
			IsImplicitBinding(itemsBinding) &&
			((itemsBinding == _reattachedItemsSourceBinding && itemsBinding.HasAppliedSource(BindingContext)) ||
			 // The item already resolves in the current list and the index source cannot be outgoing.
			 (index >= 0 && IsImplicitBinding(GetContext(SelectedItemProperty)?.Bindings.GetValue())));

		bool CanApplyItemBeforeIndependentIndex =>
			_itemBindingApplied && _indexRequest is null && !_itemsChangedWhileApplyingBindingContext &&
			(GetContext(ItemsSourceProperty)?.Bindings.GetValue() is not { } itemsBinding ||
			 (!_itemsSourceChangedSinceBindingsCompleted && !_itemsChangedBeforeAbortedBindingContext &&
			  HasOnlyIndependentSources(itemsBinding, this))) &&
			IsInputOnlySelectionBinding(SelectedItemProperty) &&
			HasOnlyIndependentSources(GetContext(SelectedIndexProperty)?.Bindings.GetValue(), this);

		bool CanApplyIndexWithFixedIndependentItemSource(int index, int itemCount)
		{
			var itemBinding = GetContext(SelectedItemProperty)?.Bindings.GetValue();
			var itemsBinding = GetContext(ItemsSourceProperty)?.Bindings.GetValue();
			return !_itemsChangedWhileApplyingBindingContext && HasOnlyIndependentSources(itemBinding, this) &&
				(itemsBinding is null ||
				 (HasOnlyIndependentSources(itemsBinding, this) &&
				  !_itemsSourceChangedSinceBindingsCompleted &&
				  !_itemsChangedBeforeAbortedBindingContext && index >= -1 && index < itemCount));
		}

		bool IsInputOnlySelectionBinding(BindableProperty property) =>
			GetContext(property)?.Bindings.GetValue()?.GetRealizedMode(property) is BindingMode.OneWay or BindingMode.OneTime;

		bool HasUnboundInputOnlyOrExplicitIndex
		{
			get
			{
				var binding = GetContext(SelectedIndexProperty)?.Bindings.GetValue();
				return binding is null || HasExplicitSource(binding) ||
					binding.GetRealizedMode(SelectedIndexProperty) is BindingMode.OneWay or BindingMode.OneTime;
			}
		}

		void RefreshTypedAncestorItemsBeforeClamping()
		{
			var itemsContext = GetContext(ItemsSourceProperty);
			if (itemsContext?.Bindings.GetValue() is not TypedBindingBase
				{ Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.FindAncestorBindingContext } } binding ||
				!binding.HasOutgoingBindingContextSource(this))
				return;

			// Keep ancestor items in notification order until a selection request needs the incoming options.
			var specificity = itemsContext.Bindings.GetSpecificity();
			binding.Unapply();
			binding.Apply(BindingContext, this, ItemsSourceProperty, fromBindingContextChanged: false, specificity);
		}

		internal bool NeedsEarlyAncestorSourceRefresh(BindableProperty property)
		{
			var itemsSourceBinding = GetContext(ItemsSourceProperty)?.Bindings.GetValue();
			if ((property == SelectedItemProperty || property == SelectedIndexProperty) &&
				!_itemsChangedWhileApplyingBindingContext && !_itemsChangedBeforeAbortedBindingContext &&
				!_itemsSourceChangedSinceBindingsCompleted && !_handlerItemsPending && HasMixedTypedAncestorSelectionWithFixedItems)
				return false;

			if ((property == SelectedItemProperty || property == SelectedIndexProperty) &&
				(itemsSourceBinding is null || HasExplicitSource(itemsSourceBinding) ||
				 (!_itemsSourceChangedSinceBindingsCompleted && (HasSelfSource(itemsSourceBinding) ||
				  HasAncestorElementSource(itemsSourceBinding) || HasTemplatedParentSource(itemsSourceBinding) ||
				  HasIndependentAncestorContextSource(itemsSourceBinding) ||
				  IsIndependentItemsSourceMultiBinding(itemsSourceBinding))) ||
				 (IsImplicitBinding(itemsSourceBinding) && (itemsSourceBinding == _reattachedItemsSourceBinding ||
				  GetContext(property)?.Bindings.GetValue() is TypedBindingBase))) &&
				!_itemsChangedWhileApplyingBindingContext && !_itemsChangedBeforeAbortedBindingContext &&
				!_itemsSourceReplacedSelection &&
				HasTwoInputOnlySelectionBindings)
				return false;

			if (property == ItemsSourceProperty)
			{
				var index = GetContext(SelectedIndexProperty)?.Bindings.GetValue();
				var item = GetContext(SelectedItemProperty)?.Bindings.GetValue();
				if (index is not null)
				{
					if (!IsInputOnlySelectionBinding(SelectedIndexProperty))
						return !CanDeferAncestorItemsForLocalIndex(index);

					if (item is not null)
						return !IsInputOnlySelectionBinding(SelectedItemProperty) ||
							!HasUnchangedSelectionForItemsReload(allowUnselected: itemsSourceBinding is TypedBindingBase);

					return itemsSourceBinding is not TypedBindingBase;
				}

				return item is not null && !IsInputOnlySelectionBinding(SelectedItemProperty) &&
					!CanDeferAncestorItemsForLocalItem;
			}

			if (property == SelectedItemProperty)
			{
				// With stable items and no index binding, the index mapping only follows the item update.
				// If a later binding changes the items, completion refreshes the ancestor selection first.
				bool independentItems = itemsSourceBinding is null || HasOnlyIndependentSources(itemsSourceBinding, this);
				bool ancestorItemsMappingCustomization = HasAncestorElementSource(itemsSourceBinding);
				bool equivalentImplicitReplacement = _equivalentItemsSourceChangedWhileApplyingBindingContext &&
					IsImplicitBinding(itemsSourceBinding) && !_itemsChangedBeforeAbortedBindingContext &&
					!_itemsSourceReplacedSelection &&
					(Handler is null || (!_itemsChangedWhileApplyingBindingContext && !_handlerItemsPending)) &&
					GetContext(SelectedIndexProperty)?.Bindings.GetValue() is null &&
					AsTwoWayTypedAncestorBinding(GetContext(SelectedItemProperty)?.Bindings.GetValue(), SelectedItemProperty) is not null;
				if (equivalentImplicitReplacement ||
					((independentItems || IsImplicitBinding(itemsSourceBinding)) &&
					!_itemsSourceChangedSinceBindingsCompleted &&
					!_itemsChangedWhileApplyingBindingContext && !_itemsChangedBeforeAbortedBindingContext &&
					GetContext(SelectedIndexProperty)?.Bindings.GetValue() is null &&
					GetTwoWayTypedAncestorItemBinding(out _) is not null &&
					(((itemsSourceBinding is null || IsContextIndependentItemsSource(itemsSourceBinding) ||
					   HasAppliedTemplatedParentSource(itemsSourceBinding) ||
					   HasIndependentAncestorContextSource(itemsSourceBinding) ||
					   (itemsSourceBinding is MultiBinding && independentItems && Handler is ElementHandler)) && !_handlerItemsPending) ||
					 CanReconcileEquivalentItemsInOrder(skipIndexMappingCheck: true,
						 allowStableItemsMappingCustomization: independentItems,
						 allowStableItemsSourceMappingCustomization: (HasExplicitSource(itemsSourceBinding) ||
							 HasSelfSource(itemsSourceBinding) || HasTemplatedParentSource(itemsSourceBinding) ||
							 ancestorItemsMappingCustomization) && !_handlerItemsPending))))
					return false;

				bool selectionNeedsRefresh = HasTypedAncestorSource(GetContext(property)?.Bindings.GetValue())
					? _itemsSourceReplacedSelection
					: _itemsSourceChangedSinceBindingsCompleted;
				return !IsInputOnlySelectionBinding(property) ||
					GetContext(SelectedIndexProperty)?.Bindings.GetValue() is not null ||
					(itemsSourceBinding is not null &&
						(_itemsChangedWhileApplyingBindingContext || _itemsChangedBeforeAbortedBindingContext ||
						 (selectionNeedsRefresh &&
						  !HasExplicitSource(itemsSourceBinding) && !HasSelfSource(itemsSourceBinding))));
			}

			if (property != SelectedIndexProperty)
				return false;

			if (!IsInputOnlySelectionBinding(property))
			{
				if (!_itemsChangedWhileApplyingBindingContext && !_itemsChangedBeforeAbortedBindingContext &&
					!_itemsSourceChangedSinceBindingsCompleted && !_handlerItemsPending &&
					(!IsImplicitBinding(itemsSourceBinding) || itemsSourceBinding == _reattachedItemsSourceBinding) &&
					GetStandaloneOutputAncestorIndexBinding() is not null)
					return false;

				// An index over stable items need not refresh early if no item binding writes to the outgoing context.
				// Without an ItemsSource binding, there is no automatic reload to check.
				if (!_itemsSourceChangedSinceBindingsCompleted && !_itemsChangedWhileApplyingBindingContext &&
					!_itemsChangedBeforeAbortedBindingContext &&
					GetTwoWayTypedAncestorIndexBinding(out _) is not null &&
					(itemsSourceBinding is null ||
					 (IsImplicitBinding(itemsSourceBinding) && !_handlerItemsPending) ||
					 (!_handlerItemsPending && (HasExplicitSource(itemsSourceBinding) || HasSelfSource(itemsSourceBinding) ||
					  HasAppliedAncestorElementSource(itemsSourceBinding) ||
					  HasAppliedTemplatedParentSource(itemsSourceBinding) ||
					  HasIndependentAncestorContextSource(itemsSourceBinding) ||
					  IsIndependentItemsSourceMultiBinding(itemsSourceBinding))) ||
					 CanReconcileEquivalentItemsInOrder(skipIndexMappingCheck: true,
						allowStableItemsMappingCustomization: HasExplicitSource(itemsSourceBinding) || HasSelfSource(itemsSourceBinding) ||
							HasAncestorElementSource(itemsSourceBinding) || HasIndependentAncestorContextSource(itemsSourceBinding) ||
							(HasTemplatedParentSource(itemsSourceBinding) && !_handlerItemsPending),
						allowStableItemsSourceMappingCustomization: (HasExplicitSource(itemsSourceBinding) ||
							HasSelfSource(itemsSourceBinding) || HasAncestorElementSource(itemsSourceBinding)) && !_handlerItemsPending)))
					return false;

				return true;
			}

			if (itemsSourceBinding is not null &&
				(_itemsChangedWhileApplyingBindingContext || _itemsChangedBeforeAbortedBindingContext || _itemsSourceReplacedSelection))
				return true;

			var itemBinding = GetContext(SelectedItemProperty)?.Bindings.GetValue();
			return itemBinding is not null && itemBinding.GetRealizedMode(SelectedItemProperty) != BindingMode.OneWayToSource;
		}

		bool CanDeferAncestorItemsForLocalItem =>
			GetContext(SelectedIndexProperty)?.Bindings.GetValue() is null &&
			GetContext(SelectedItemProperty)?.Bindings.GetValue() is { } item &&
			IsImplicitBinding(item) && item.GetRealizedMode(SelectedItemProperty) == BindingMode.TwoWay &&
			CanKeepTypedAncestorItemsSourceNotificationOrder();

		bool CanDeferAncestorItemsForLocalIndex(BindingBase index) =>
			GetContext(SelectedItemProperty)?.Bindings.GetValue() is null &&
			IsImplicitBinding(index) && index.GetRealizedMode(SelectedIndexProperty) == BindingMode.TwoWay &&
			!_itemsChangedWhileApplyingBindingContext && !_itemsChangedBeforeAbortedBindingContext &&
			HasUnchangedSelectionForItemsReload() &&
			CanKeepTypedAncestorItemsSourceNotificationOrder();

		bool CanKeepTypedAncestorItemsSourceNotificationOrder()
		{
			if (Handler is null)
				return true;

			// Keep the stock reload after the context notification. A customized index mapper,
			// including the one Windows calls from its reload, then sees the reattached bindings.
			return !_handlerItemsPending && GetContext(ItemsSourceProperty)?.Bindings.GetValue() is TypedBindingBase
				{ Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.FindAncestorBindingContext } } items &&
				items.GetRealizedMode(ItemsSourceProperty) == BindingMode.OneWay &&
				CanReconcileEquivalentItemsInOrder(skipIndexMappingCheck: true);
		}

		bool HasMixedTypedAncestorSelectionWithFixedItems
		{
			get
			{
				var itemsBinding = GetContext(ItemsSourceProperty)?.Bindings.GetValue();
				var indexBinding = GetContext(SelectedIndexProperty)?.Bindings.GetValue();
				return (itemsBinding is null || IsContextIndependentItemsSource(itemsBinding) ||
					 IsIndependentItemsSourceMultiBinding(itemsBinding) ||
					 HasIndependentAncestorContextSource(itemsBinding) ||
					 HasTemplatedParentSource(itemsBinding) ||
					 IsImplicitBinding(itemsBinding)) &&
					indexBinding?.GetRealizedMode(SelectedIndexProperty) is BindingMode.OneWay or BindingMode.OneTime &&
					HasTypedAncestorIndexWithIndependentInputs(indexBinding) &&
					AsTwoWayTypedAncestorBinding(GetContext(SelectedItemProperty)?.Bindings.GetValue(), SelectedItemProperty) is not null;
			}
		}

		bool HasTypedAncestorIndexWithIndependentInputs(BindingBase binding)
		{
			if (binding is not MultiBinding multi)
				return binding is TypedBindingBase && HasTypedAncestorSource(binding);

			bool hasTypedAncestor = false;
			bool hasOutputAncestor = false;
			for (var i = 0; i < multi.Bindings.Count; i++)
			{
				var child = multi.Bindings[i];
				bool inputOnly = child.Mode is BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime;
				if (child is TypedBindingBase && HasTypedAncestorSource(child))
				{
					if (hasTypedAncestor && (hasOutputAncestor || !inputOnly))
						return false;
					hasTypedAncestor = true;
					hasOutputAncestor = !inputOnly;
				}
				// The enclosing input-only MultiBinding never fans target changes back to an independent child.
				else if (child.Mode == BindingMode.OneWayToSource || !HasOnlyAppliedIndependentSources(child))
					return false;
			}
			return hasTypedAncestor;
		}

		internal bool IsOutputAncestorIndexBinding(BindingBase binding, bool requireStandalone) =>
			binding is not null && (requireStandalone ? ReferenceEquals(GetStandaloneOutputAncestorIndexBinding(), binding) :
				binding is MultiBinding { Mode: BindingMode.OneWayToSource } && HasOnlyOutputAncestorIndexChildren(binding));

		internal bool HasOutputAncestorIndexMultiBinding =>
			IsOutputAncestorIndexBinding(GetContext(SelectedIndexProperty)?.Bindings.GetValue(), requireStandalone: false);

		bool HasOutgoingOutputAncestorIndexBinding() =>
			GetStandaloneOutputAncestorIndexBinding() is { } binding &&
			GetSelectionBindingWrites(binding, BindingMode.OneWayToSource).ImplicitWrite;

		BindingBase GetStandaloneOutputAncestorIndexBinding()
		{
			var binding = GetContext(SelectedIndexProperty)?.Bindings.GetValue();
			if (binding?.GetRealizedMode(SelectedIndexProperty) != BindingMode.OneWayToSource ||
				GetContext(SelectedItemProperty)?.Bindings.GetValue() is not null)
				return null;

			var itemsBinding = GetContext(ItemsSourceProperty)?.Bindings.GetValue();
			if (itemsBinding is not null && !HasOnlyIndependentSources(itemsBinding, this) && !IsImplicitBinding(itemsBinding))
				return null;

			return HasOnlyOutputAncestorIndexChildren(binding) ? binding : null;
		}

		static bool HasOnlyOutputAncestorIndexChildren(BindingBase binding)
		{
			if (binding.Mode is not (BindingMode.OneWayToSource or BindingMode.Default))
				return false;

			if (binding is not MultiBinding multi)
				return binding is TypedBindingBase && HasAncestorContextSource(binding);

			for (var i = 0; i < multi.Bindings.Count; i++)
				if (!HasOnlyOutputAncestorIndexChildren(multi.Bindings[i]))
					return false;

			return multi.Bindings.Count > 0;
		}

		TypedBindingBase GetTwoWayTypedAncestorIndexBinding(out BindingBase binding)
		{
			var itemsBinding = GetContext(ItemsSourceProperty)?.Bindings.GetValue();
			var itemBinding = GetContext(SelectedItemProperty)?.Bindings.GetValue();
			binding = GetContext(SelectedIndexProperty)?.Bindings.GetValue();
			if (binding?.GetRealizedMode(SelectedIndexProperty) != BindingMode.TwoWay ||
				(itemBinding is not null && !((itemsBinding is null || HasAppliedExplicitSource(itemsBinding) ||
					 HasAppliedSelfSource(itemsBinding) || HasAppliedAncestorElementSource(itemsBinding)) &&
				 binding is TypedBindingBase &&
				 itemBinding.GetRealizedMode(SelectedItemProperty) is (BindingMode.TwoWay or BindingMode.OneWay or BindingMode.OneTime) &&
				 HasAppliedIndependentSource(itemBinding))) ||
				(itemsBinding is not null && !HasOnlyIndependentSources(itemsBinding, this) &&
				 !IsImplicitBinding(itemsBinding)))
				return null;

			return GetTwoWayTypedAncestorSelectionBinding(binding, SelectedIndexProperty);
		}

		bool HasOutgoingTwoWayTypedAncestorIndexBinding() =>
			GetTwoWayTypedAncestorIndexBinding(out var binding) is not null &&
			GetSelectionBindingWrites(binding, SelectedIndexProperty.DefaultBindingMode).ImplicitWrite;

		bool HasIndependentAncestorContextSource(BindingBase binding) =>
			HasAncestorContextSource(binding) && !binding.HasOutgoingBindingContextSource(this);

		bool HasAppliedTemplatedParentSource(BindingBase binding) =>
			HasTemplatedParentSource(binding) &&
			TemplateUtilities.FindAttachedTemplatedParent(binding.RelativeSourceTargetOverride ?? this) is { } parent &&
			binding.HasAppliedSource(parent);

		bool HasOutgoingTwoWayTypedAncestorItemBinding() =>
			GetTwoWayTypedAncestorItemBinding(out var binding) is { } ancestor &&
			(binding is MultiBinding
				? GetSelectionBindingWrites(binding, SelectedItemProperty.DefaultBindingMode).ImplicitWrite
				: ancestor.HasOutgoingBindingContextSource(this));

		TypedBindingBase GetTwoWayTypedAncestorItemBinding(out BindingBase binding)
		{
			binding = GetContext(SelectedItemProperty)?.Bindings.GetValue();
			return GetTwoWayTypedAncestorSelectionBinding(binding, SelectedItemProperty);
		}

		TypedBindingBase GetTwoWayTypedAncestorSelectionBinding(BindingBase binding, BindableProperty property)
		{
			if (binding?.GetRealizedMode(property) != BindingMode.TwoWay)
				return null;

			if (binding is not MultiBinding multi)
				return AsTwoWayTypedAncestorBinding(binding, property);

			TypedBindingBase ancestor = null;
			for (var i = 0; i < multi.Bindings.Count; i++)
			{
				var child = multi.Bindings[i];
				if (AsTwoWayTypedAncestorBinding(child, property) is { } candidate)
					ancestor ??= candidate;
				else if (property == SelectedItemProperty &&
					child.GetRealizedMode(property) is (BindingMode.TwoWay or BindingMode.OneWayToSource) &&
					(HasAppliedExplicitSource(child) || HasAppliedSelfSource(child) ||
					 HasAppliedAncestorElementSource(child) || HasAppliedTemplatedParentSource(child)))
					continue;
				else if (child.Mode is not (BindingMode.OneWay or BindingMode.OneTime) ||
					(!IsImplicitBinding(child) && !HasExplicitSource(child) && !HasAncestorContextSource(child) && !HasSelfSource(child) &&
					 !HasAncestorElementSource(child) && !HasAppliedTemplatedParentSource(child) &&
					 !(property == SelectedItemProperty && child is MultiBinding && HasOnlyAppliedIndependentSources(child))))
					return null;
			}

			return ancestor;
		}

		static TypedBindingBase AsTwoWayTypedAncestorBinding(BindingBase binding, BindableProperty property) =>
			binding is TypedBindingBase
			{
				Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.FindAncestorBindingContext }
			} ancestor && ancestor.GetRealizedMode(property) == BindingMode.TwoWay ? ancestor : null;

		static bool HasTypedAncestorSource(BindingBase binding)
		{
			if (binding is MultiBinding multiBinding)
			{
				for (var i = 0; i < multiBinding.Bindings.Count; i++)
					if (HasTypedAncestorSource(multiBinding.Bindings[i]))
						return true;

				return false;
			}

			return binding is TypedBindingBase
				{ Source: RelativeBindingSource { Mode: RelativeBindingSourceMode.FindAncestorBindingContext } };
		}

		bool CanRetainAncestorSelectionSlot(BindingBase binding)
		{
			if (binding is TypedBindingBase)
				return true;
			if (binding is not MultiBinding multiBinding)
				return false;

			bool hasTypedAncestor = false;
			for (var i = 0; i < multiBinding.Bindings.Count; i++)
			{
				var child = multiBinding.Bindings[i];
				if (child.Mode is not (BindingMode.Default or BindingMode.OneWay or BindingMode.OneTime))
					return false;

				if (child is TypedBindingBase && HasTypedAncestorSource(child))
					hasTypedAncestor = true;
				else if (!IsImplicitBinding(child) && !HasExplicitSource(child) && !HasSelfSource(child) &&
					!HasAncestorContextSource(child) &&
					!HasAppliedAncestorElementSource(child) && !HasAppliedTemplatedParentSource(child))
					return false;
			}
			return hasTypedAncestor;
		}

		bool CanMapItemsSourceInBindingOrder =>
			// A native index echo must not select a replacement while an item binding owns the selection.
			(GetContext(SelectedItemProperty)?.Bindings.GetValue() is null ||
			 (SelectedIndex < Items.Count && IsInputOnlySelectionBinding(SelectedItemProperty)) ||
			 HasUnchangedSelectionForItemsReload()) &&
			CanMapIndexInBindingOrder();

		bool HasUnchangedSelectionForItemsReload(bool allowUnselected = false)
		{
			if (_hasPendingSelectedIndex || _indexRequest is { AppliedImmediately: false })
				return false;

			var index = SelectedIndex;
			if (allowUnselected && index == -1)
				return SelectedItem is null;

			return index >= 0 && index < Items.Count && ItemsSource is { } items &&
				SelectedItem is { } item && items.IndexOf(item) == index;
		}

		bool CanMapIndexInBindingOrder()
		{
			var binding = GetContext(SelectedIndexProperty)?.Bindings.GetValue();
			return binding is null || HasExplicitSource(binding) ||
				(binding.GetRealizedMode(SelectedIndexProperty) is BindingMode.OneWay or BindingMode.OneTime &&
				 (SelectedIndex < Items.Count || !IsImplicitBinding(binding) ||
				  GetContext(SelectedItemProperty)?.Bindings.GetValue() is not null)) ||
				CanMapStableTwoWayIndexInBindingOrder(binding);
		}

		bool CanMapStableTwoWayIndexInBindingOrder(BindingBase binding) =>
			binding?.GetRealizedMode(SelectedIndexProperty) == BindingMode.TwoWay &&
			GetContext(SelectedItemProperty)?.Bindings.GetValue() is null && HasUnchangedSelectionForItemsReload();

		bool CanMapStableWritableItemInBindingOrder(BindingBase binding) =>
			binding.GetRealizedMode(SelectedItemProperty) is BindingMode.TwoWay or BindingMode.OneWayToSource &&
			(GetContext(SelectedIndexProperty)?.Bindings.GetValue() is not { } index ||
			 (index.GetRealizedMode(SelectedIndexProperty) is BindingMode.TwoWay or BindingMode.OneWayToSource &&
			  HasAppliedExplicitSource(index)) ||
			 (index.GetRealizedMode(SelectedIndexProperty) is BindingMode.OneWay or BindingMode.OneTime &&
			  (IsImplicitBinding(index) || HasExplicitSource(index) || index is MultiBinding ||
			   HasOnlyAppliedIndependentSources(index)))) &&
			HasUnchangedSelectionForItemsReload();

		bool CanUseRebuiltItemsForSelectionInOrder =>
			_itemsResetWhileApplyingBindingContext && _itemBindingApplied &&
			IsInputOnlySelectionBinding(SelectedItemProperty) &&
			(GetContext(SelectedIndexProperty)?.Bindings.GetValue() is null ||
			 (IsInputOnlySelectionBinding(SelectedIndexProperty) && _indexRequest is not { AppliedImmediately: false }));

		bool CanSelectReattachedItemFromRebuiltItems =>
			_itemsResetWhileApplyingBindingContext && _itemBindingApplied &&
			_reattachedItemBinding?.GetRealizedMode(SelectedItemProperty) == BindingMode.TwoWay &&
			_reattachedItemBinding == GetContext(SelectedItemProperty)?.Bindings.GetValue() &&
			GetContext(SelectedIndexProperty)?.Bindings.GetValue() is null;

		static bool IsIndexBindingOverridden(BindablePropertyContext context, SetterSpecificity specificity)
		{
			var current = context.Values.GetSpecificity();
			return (current == SetterSpecificity.FromHandler ? context.Values.GetClearedSpecificity() : current) > specificity;
		}

		string GetDisplayMember(object item)
		{
			if (ItemDisplayBinding == null)
				return item == null ? string.Empty : item.ToString();

			ItemDisplayBinding.Apply(item, this, s_displayProperty, false, SetterSpecificity.FromBinding);
			ItemDisplayBinding.Unapply();
			return (string)GetValue(s_displayProperty);
		}

		static object CoerceSelectedIndex(BindableObject bindable, object value)
		{
			var picker = (Picker)bindable;
			var selectedIndex = (int)value;

			if (picker.Items == null)
				return -1;

			if (!picker._settingSelectedIndexInternally)
			{
				picker._selectionRequestVersion = unchecked(picker._selectionRequestVersion + 1);
				if (picker.Items.Count == 0)
				{
					if (selectedIndex >= 0)
						picker.SetPendingSelectedIndex(selectedIndex);
					else
						picker.ClearPendingSelectedIndex();

					return -1;
				}

				picker.ClearPendingSelectedIndex();
			}

			var clamped = selectedIndex.Clamp(-1, picker.Items.Count - 1);
			return clamped == selectedIndex ? value : (object)clamped;
		}

		void OnItemDisplayBindingChanged(BindingBase oldValue, BindingBase newValue)
		{
			ResetItems(displayBindingChanged: true);
		}

		void OnItemsCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			// Do not execute when Items is locked because updates to ItemsSource will
			// take care of it
			if (((LockableObservableListWrapper)Items).IsLocked)
				return;

			bool canReconcileReattachedSelection = ItemsSource is null &&
				GetContext(ItemsSourceProperty)?.Bindings.GetValue() is null &&
				e.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Remove or
					NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Reset &&
				CanReconcileReattachedSelectionInOrder;
			if (ShouldDeferItemsForBindingContext &&
				!(GetContext(ItemsSourceProperty)?.Bindings.GetValue() is null &&
				  (canReconcileReattachedSelection || CanReconcileInlineCollectionInOrder())) &&
				!CanReconcileClearedItemsSourceInOrder(e.Action))
			{
				_deferredCollectionClearedNullSelection |= e.Action is NotifyCollectionChangedAction.Reset or NotifyCollectionChangedAction.Remove &&
					Items.Count == 0 && SelectedItem is null && SelectedIndex >= 0;
				_itemsChangedWhileApplyingBindingContext = true;
				_handlerItemsPending = true;
				_reconcileCollectionAfterIndex =
					!_itemsResetAfterIndexRequest && _indexRequest is { AppliedImmediately: true };
				_itemsResetWhileApplyingBindingContext = false;
				return;
			}

			bool completeRequest = canReconcileReattachedSelection && _indexRequest is not null;
			var requestVersion = _indexRequestVersion;
			var bindingContext = completeRequest ? BindingContext : null;
			var previousIndex = SelectedIndex;
			ReconcileSelectionWithInlineItems();
			if (completeRequest)
				FinishOrderedCollectionReconciliation(requestVersion, bindingContext, previousIndex);
			Handler?.UpdateValue(nameof(IPicker.Items));
		}

		bool CanReconcileClearedItemsSourceInOrder(NotifyCollectionChangedAction action) =>
			action == NotifyCollectionChangedAction.Reset && ItemsSource is null && Items.Count == 0 &&
			!_itemsChangedWhileApplyingBindingContext && !_itemsChangedBeforeAbortedBindingContext &&
			_indexRequest is not { AppliedImmediately: false } &&
			(GetContext(SelectedItemProperty)?.Bindings.GetValue() is null || IsInputOnlySelectionBinding(SelectedItemProperty)) &&
			(GetContext(SelectedIndexProperty)?.Bindings.GetValue() is null || IsInputOnlySelectionBinding(SelectedIndexProperty));

		void FinishOrderedCollectionReconciliation(int requestVersion, object bindingContext, int previousIndex)
		{
			if (requestVersion == _indexRequestVersion && _indexRequest is { } request &&
				!_manualIndexAfterBindingRequest && !_itemSelectedAfterIndexRequest && ReferenceEquals(bindingContext, BindingContext) &&
				GetContext(SelectedIndexProperty) is { } indexContext && request.Binding == indexContext.Bindings.GetValue())
			{
				bool twoWay = request.Binding.GetRealizedMode(SelectedIndexProperty) == BindingMode.TwoWay;
				// Only a TwoWay source was updated to the reconciled index.
				if (request.Specificity != SetterSpecificity.FromHandler &&
					indexContext.Values.GetSpecificity() == SetterSpecificity.FromHandler)
					indexContext.Values.SetValue(request.Specificity,
						twoWay ? SelectedIndex : request.Index);
				_indexRequest = null;
				// Reconciliation can leave the effective index unchanged without writing it to the incoming source.
				if (_selectedItemChangedWhileApplyingBindingContext && request.MatchesSelection && twoWay &&
					previousIndex == SelectedIndex && request.Index != previousIndex)
					ApplyBindingFromTarget(request.Binding);
			}
		}

		bool CanReconcileInlineCollectionInOrder()
		{
			if (!_itemsChangedWhileApplyingBindingContext && _indexRequest is not { AppliedImmediately: false } &&
				CanApplyInputOnlySelectionInOrder)
				return true;

			var indexBinding = GetContext(SelectedIndexProperty)?.Bindings.GetValue();
			return indexBinding is null
				? IsInputOnlySelectionBinding(SelectedItemProperty) || CanReconcileWithReattachedItem
				: !_itemsChangedWhileApplyingBindingContext && GetContext(SelectedItemProperty)?.Bindings.GetValue() is null &&
				  _indexRequest is not { AppliedImmediately: false } &&
				  (CanReconcileWithReattachedIndex(indexBinding) ||
				   (GetContext(ItemsSourceProperty)?.Bindings.GetValue() is null && CanReconcileWithReattachedOutputIndex(indexBinding))) &&
				  !HasOutgoingTwoWayTypedAncestorIndexBinding();
		}

		bool CanReconcileReattachedSelectionOnItemsSource =>
			ItemsSource is not null && CanReconcileReattachedSelectionInOrder;

		bool CanReconcileReattachedSelectionInOrder
		{
			get
			{
				if (!IsApplyingBindingContext || _itemsChangedWhileApplyingBindingContext || _itemsChangedBeforeAbortedBindingContext ||
					_itemsResetWhileApplyingBindingContext || _itemsResetBeforeAbortedBindingContext ||
					_selectedItemChangedBeforeAbortedBindingContext ||
					(_selectedItemChangedWhileApplyingBindingContext &&
					 _indexRequest is not { AppliedImmediately: false, MatchesSelection: true }) ||
					_manualIndexAfterBindingRequest || _itemSelectedAfterIndexRequest)
					return false;

				var itemsBinding = GetContext(ItemsSourceProperty)?.Bindings.GetValue();
				bool independentItems = HasOnlyIndependentSources(itemsBinding, this);
				if (itemsBinding is not null && (_itemsSourceChangedSinceBindingsCompleted ||
					(!independentItems &&
					 (!IsImplicitBinding(itemsBinding) || itemsBinding != _reattachedItemsSourceBinding))))
					return false;

				var indexBinding = GetContext(SelectedIndexProperty)?.Bindings.GetValue();
				var indexMode = indexBinding?.GetRealizedMode(SelectedIndexProperty);
				var itemBinding = GetContext(SelectedItemProperty)?.Bindings.GetValue();
				bool reattachedInputOnlyItem = _itemBindingApplied && !_hasPendingSelectedIndex &&
					itemBinding == _reattachedItemBinding && IsInputOnlySelectionBinding(SelectedItemProperty);
				bool outputItemReattached = !_hasPendingSelectedIndex && itemBinding == _reattachedItemBinding &&
					itemBinding?.GetRealizedMode(SelectedItemProperty) == BindingMode.OneWayToSource;
				bool appliedIndependentOutputItem = outputItemReattached && HasAppliedIndependentSource(itemBinding);
				bool appliedIndependentItemWithStableItems = ItemsSource is not null &&
					(itemsBinding is null ||
					 (indexMode is BindingMode.OneWay or BindingMode.OneTime && HasAppliedExplicitSource(itemsBinding))) &&
					!_itemsSourceChangedSinceBindingsCompleted && IsImplicitBinding(indexBinding) &&
					(CanReconcileWithReattachedIndex(indexBinding) ||
					 (indexMode is BindingMode.OneWay or BindingMode.OneTime && CanReconcileWithAppliedIndex(indexBinding))) &&
					indexBinding.HasAppliedSource(BindingContext) &&
					(appliedIndependentOutputItem ||
					 (itemBinding?.GetRealizedMode(SelectedItemProperty) is BindingMode.TwoWay or BindingMode.OneWay or BindingMode.OneTime &&
					  HasAppliedIndependentSource(itemBinding)));
				bool appliedIndependentItem = !_hasPendingSelectedIndex &&
					indexMode is BindingMode.OneWay or BindingMode.OneTime or BindingMode.TwoWay &&
					itemsBinding == _reattachedItemsSourceBinding && IsImplicitBinding(itemsBinding) &&
					itemsBinding.HasAppliedSource(BindingContext) &&
					itemBinding?.GetRealizedMode(SelectedItemProperty) == BindingMode.TwoWay &&
					(HasAppliedExplicitSource(itemBinding) ||
					 (indexMode == BindingMode.TwoWay
						? HasAppliedIndependentSource(itemBinding)
						: itemBinding is TypedBindingBase { IsApplied: true } &&
						  IsImplicitBinding(indexBinding) && indexBinding.HasAppliedSource(BindingContext) &&
						  HasIndependentAncestorContextSource(itemBinding)));
				appliedIndependentItem |= appliedIndependentItemWithStableItems;
				bool reattachedOutputItem = outputItemReattached &&
					(appliedIndependentOutputItem ||
					 HasReattachedSelectionSources(itemBinding, BindingContext, allowIndependentMultiBinding: true));
				return indexBinding == _reattachedIndexBinding &&
					((indexBinding is null && reattachedOutputItem) || indexMode is BindingMode.OneWay or BindingMode.OneTime ||
					 (CanReconcileWithReattachedOutputIndex(indexBinding) &&
					  (reattachedOutputItem || HasAppliedExplicitSource(itemBinding) ||
					   HasReattachedSelectionSources(itemBinding, BindingContext, allowIndependentMultiBinding: true))) ||
					 (indexMode == BindingMode.TwoWay &&
					  (itemsBinding is null || independentItems ||
					   (IsImplicitBinding(itemsBinding) && itemsBinding.HasAppliedSource(BindingContext))) &&
					  ((_indexRequest is null && HasAppliedExplicitSource(indexBinding)) ||
					   HasReattachedSelectionSources(indexBinding, BindingContext, allowIndependentMultiBinding: true)) &&
					  (appliedIndependentItem || appliedIndependentOutputItem ||
					   HasReattachedSelectionSources(itemBinding, BindingContext, allowIndependentMultiBinding: true)))) &&
					(_indexRequest is not { } request || (request.Binding == indexBinding &&
					 (request.AppliedImmediately ? appliedIndependentItemWithStableItems :
					  request.Index == SelectedIndex ||
					  (_selectedItemChangedWhileApplyingBindingContext && request.MatchesSelection)))) &&
					((_itemBindingApplied && CanReconcileWithReattachedItem) || reattachedInputOnlyItem ||
					 reattachedOutputItem || appliedIndependentItem);
			}
		}

		void ReconcileSelectionWithInlineItems()
		{
			if (!TryApplyPendingSelectedIndex(forceClamp: false))
			{
				int index = GetSelectedIndex();
				ClampSelectedIndex(index);
			}
		}

		static void OnItemsSourceChanged(BindableObject bindable, object oldValue, object newValue)
		{
			((Picker)bindable).OnItemsSourceChanged((IList)oldValue, (IList)newValue);
		}

		void OnItemsSourceChanged(IList oldValue, IList newValue)
		{
#if ANDROID || IOS || MACCATALYST || WINDOWS
			_mapEquivalentItemsBeforeItemsSource = false;
#endif
			bool reconcileEquivalentItemsInOrder = false;
			if (IsApplyingBindingContext && !ReferenceEquals(oldValue, newValue))
			{
				bool itemsChangedEarlier = _itemsSourceChangedSinceBindingsCompleted;
				_itemsSourceChangedSinceBindingsCompleted = true;
				var itemBinding = GetContext(SelectedItemProperty)?.Bindings.GetValue();
				var indexBinding = GetContext(SelectedIndexProperty)?.Bindings.GetValue();
				// The reload detects index changes, so a custom index mapper needn't force early refresh.
				_equivalentItemsSourceChangedWhileApplyingBindingContext = !itemsChangedEarlier &&
					!_itemsChangedWhileApplyingBindingContext && !_itemsChangedBeforeAbortedBindingContext &&
					!_handlerItemsPending && indexBinding is null &&
					AsTwoWayTypedAncestorBinding(itemBinding, SelectedItemProperty) is not null &&
					IsImplicitBinding(GetContext(ItemsSourceProperty)?.Bindings.GetValue()) &&
					!_hasPendingSelectedIndex && SelectedItem is { } item && SelectedIndex >= 0 &&
					newValue is not null && newValue.IndexOf(item) == SelectedIndex &&
					CanReconcileEquivalentItemsInOrder(skipIndexMappingCheck: true, allowStableItemsMappingCustomization: true) &&
					HaveEquivalentItems(oldValue, newValue);
				if (_equivalentItemsSourceChangedWhileApplyingBindingContext && Handler is not null)
					reconcileEquivalentItemsInOrder = true;
				if (!_itemsSourceReplacedSelection && HasTypedAncestorSource(itemBinding) &&
					IsInputOnlySelectionBinding(SelectedItemProperty) && indexBinding is null)
				{
					var index = SelectedIndex;
					_itemsSourceReplacedSelection = index < 0 || newValue is null ||
						index >= newValue.Count || newValue.IndexOf(SelectedItem) != index;
				}
				else if (_indexRequest is null && !_hasPendingSelectedIndex &&
					!_itemsChangedWhileApplyingBindingContext && !_itemsChangedBeforeAbortedBindingContext &&
					IsInputOnlySelectionBinding(SelectedIndexProperty) && HasTypedAncestorSource(indexBinding) &&
					(itemBinding is null || (IsInputOnlySelectionBinding(SelectedItemProperty) && HasTypedAncestorSource(itemBinding))) &&
					IsImplicitBinding(GetContext(ItemsSourceProperty)?.Bindings.GetValue()) &&
					CanReconcileEquivalentItemsInOrder(inputOnlySelection: true))
				{
					var index = SelectedIndex;
					reconcileEquivalentItemsInOrder = HaveEquivalentItems(oldValue, newValue) ||
						(CanReconcileEquivalentItemsInOrderForRetainedSlot() &&
						 CanRetainAncestorSelectionSlot(indexBinding) &&
						 (itemBinding is null || CanRetainAncestorSelectionSlot(itemBinding)) &&
						 index >= 0 && oldValue is not null && index < oldValue.Count &&
						 newValue is not null && index < newValue.Count && Equals(oldValue[index], newValue[index]) &&
						 newValue.IndexOf(SelectedItem) == index);
				}
			}

			if (ReferenceEquals(oldValue, _subscribedItemsSourceCollection))
			{
				UnsubscribeFromItemsSourceCollection();
			}

			// Always subscribe — OnHandlerChanged will unsubscribe when Handler is detached
			SubscribeToItemsSourceCollection(newValue as INotifyCollectionChanged);

			if (newValue != null)
			{
				((LockableObservableListWrapper)Items).IsLocked = true;
				ResetItems(itemsSourceChanged: true, reconcileInOrder: reconcileEquivalentItemsInOrder);
			}
			else
			{
				// Unlock, then clear, so OnItemsCollectionChanged executes
				((LockableObservableListWrapper)Items).IsLocked = false;
				((LockableObservableListWrapper)Items).InternalClear();
				_itemsResetAfterIndexRequest = IsApplyingBindingContext;
				_reconcileCollectionAfterIndex = false;
			}
		}

		bool CanReconcileEquivalentItemsInOrderForRetainedSlot()
		{
			// The reload verifies the retained selection; the index mapper is not needed to preserve it.
			return CanReconcileEquivalentItemsInOrder(skipIndexMappingCheck: true);
		}

		static bool IsContextIndependentItemsSource(BindingBase binding) =>
			HasExplicitSource(binding) || HasSelfSource(binding) || HasAncestorElementSource(binding);

		bool CanReconcileEquivalentItemsInOrder(bool inputOnlySelection = false, bool skipIndexMappingCheck = false,
			bool allowStableItemsMappingCustomization = false, bool allowStableItemsSourceMappingCustomization = false)
		{
			var handler = Handler;
#if ANDROID || IOS || MACCATALYST || WINDOWS
			if (handler is null)
				return true;

#if ANDROID
			// Instance dispatch keeps the Material mapper out of apps that never activate the handler.
			if (handler is IMaterialPickerHandler materialHandler)
			{
				// With no writable selection, Material's Items mapper can run in order even when an app wraps it.
				return inputOnlySelection || materialHandler.HasDefaultSelectionMappings(nameof(ItemsSource),
					skipIndexMappingCheck, allowStableItemsMappingCustomization, allowStableItemsSourceMappingCustomization);
			}
#endif
			// Stock mappers retain the index: Android only refreshes text, Apple echoes
			// the current index, and Windows suppresses selection changes during the reload.
			if (handler is not PickerHandler pickerHandler)
				return false;

			var itemsSourceMapping = pickerHandler._mapper.GetProperty(nameof(ItemsSource));
			if (itemsSourceMapping is null)
				return false;

			// For input-only selection, let ItemsSource run the app's Items callback in order
			// and detect whether it actually changes selection.
			if (inputOnlySelection)
				return true;
			if ((!allowStableItemsSourceMappingCustomization && !ReferenceEquals(itemsSourceMapping, s_defaultItemsSourceMapping)) ||
				(!allowStableItemsMappingCustomization &&
				 !ReferenceEquals(pickerHandler._mapper.GetProperty(nameof(IPicker.Items)), PickerHandler.DefaultItemsMapping)))
				return false;

#if WINDOWS
			return skipIndexMappingCheck ||
				ReferenceEquals(pickerHandler._mapper.GetProperty(nameof(IPicker.SelectedIndex)), PickerHandler.DefaultSelectedIndexMapping);
#else
			return true;
#endif
#else
			return handler is null;
#endif
		}

		static bool HaveEquivalentItems(IList oldItems, IList newItems)
		{
			if (oldItems is null || newItems is null || oldItems.Count != newItems.Count)
				return false;

			for (int i = 0; i < oldItems.Count; i++)
				if (!Equals(oldItems[i], newItems[i]))
					return false;

			return true;
		}

		readonly Queue<Action> _pendingIsOpenActions = new Queue<Action>();
		INotifyCollectionChanged _subscribedItemsSourceCollection;
		readonly WeakNotifyCollectionChangedProxy _itemsSourceCollectionChangedProxy = new();

		~Picker() => _itemsSourceCollectionChangedProxy.Unsubscribe();

		void OnIsOpenPropertyChanged(bool oldValue, bool newValue)
		{
			if (Handler?.VirtualView is Picker)
			{
				HandleIsOpenChanged();
			}
			else
			{
				_pendingIsOpenActions.Enqueue(HandleIsOpenChanged);
			}
		}

		protected override void OnHandlerChanged()
		{
			if (!ReferenceEquals(Handler, _deferredItemsSourceHandler))
				_deferredItemsSourceHandler = null;
			if (IsApplyingBindingContext && _handlerItemsPending && Handler is { } handler &&
				(handler is not ElementHandler elementHandler ||
				 elementHandler._mapper.GetProperty(nameof(SelectedItem)) is not null ||
				 propertyMapper?.GetProperty(nameof(SelectedItem)) is not null))
			{
				// The initial pass can use per-view overrides before the native selection is reconciled.
				_deferredSelectedItemHandler = handler;
			}
			else if (!ReferenceEquals(Handler, _deferredSelectedItemHandler))
				_deferredSelectedItemHandler = null;

			if (Handler is null)
			{
				UnsubscribeFromItemsSourceCollection();
			}

			base.OnHandlerChanged();

			if (Handler is not null)
			{
				SubscribeToItemsSourceCollection(ItemsSource as INotifyCollectionChanged);

				// Keep display items in sync if this Picker is detached and later reattached.
				if (ItemsSource is not null)
				{
					ResetItems();
				}
			}

			// Process any pending actions when handler becomes available
			while (_pendingIsOpenActions.Count > 0 && Handler != null)
			{
				var action = _pendingIsOpenActions.Dequeue();
				action.Invoke();
			}
		}

		void HandleIsOpenChanged()
		{
			if (Handler?.VirtualView is not Picker picker)
				return;

			if (picker.IsOpen)
				picker.Opened?.Invoke(picker, PickerOpenedEventArgs.Empty);
			else
				picker.Closed?.Invoke(picker, PickerClosedEventArgs.Empty);
		}

		void SubscribeToItemsSourceCollection(INotifyCollectionChanged collection)
		{
			if (collection is null || ReferenceEquals(collection, _subscribedItemsSourceCollection))
			{
				return;
			}

			UnsubscribeFromItemsSourceCollection();
			_subscribedItemsSourceCollection = collection;
			_itemsSourceCollectionChangedProxy.Subscribe(_subscribedItemsSourceCollection, _itemsSourceCollectionChangedEventHandler);
		}

		void UnsubscribeFromItemsSourceCollection()
		{
			if (_subscribedItemsSourceCollection is null)
			{
				return;
			}

			_itemsSourceCollectionChangedProxy.Unsubscribe();
			_subscribedItemsSourceCollection = null;
		}

		void CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			_equivalentItemsSourceChangedWhileApplyingBindingContext = false;
			bool completeRequest = _indexRequest is not null && CanReconcileReattachedSelectionOnItemsSource;
			var requestVersion = _indexRequestVersion;
			var bindingContext = completeRequest ? BindingContext : null;
			var previousIndex = SelectedIndex;
			if (IsApplyingBindingContext)
				_handlerItemsPending = true;

			switch (e.Action)
			{
				case NotifyCollectionChangedAction.Add:
					AddItems(e);
					break;
				case NotifyCollectionChangedAction.Remove:
					RemoveItems(e);
					break;
				default: //Move, Replace, Reset
					ResyncItemsAndReconcileSelection(e.Action);
					break;
			}

			if (completeRequest && !_itemsChangedWhileApplyingBindingContext)
				FinishOrderedCollectionReconciliation(requestVersion, bindingContext, previousIndex);

			if ((!IsApplyingBindingContext || _handlerItemsPending) &&
				(!ShouldDeferItemsForBindingContext || CanReconcileIndependentCollectionInOrder))
				UpdateHandlerItems();
		}

		void UpdateHandlerItems()
		{
			var handler = Handler;
			var replayItemsSource = handler is not null && ReferenceEquals(handler, _deferredItemsSourceHandler);
			_deferredItemsSourceHandler = null;
			_handlerItemsPending = false;
			handler?.UpdateValue(nameof(IPicker.Items));
			if (replayItemsSource && ReferenceEquals(handler, Handler))
			{
				var wasReplaying = _replayingItemsSourceMapping;
				_replayingItemsSourceMapping = true;
				try
				{
					handler.UpdateValue(nameof(ItemsSource));
				}
				finally
				{
					_replayingItemsSourceMapping = wasReplaying;
				}
			}
		}

		void AddItems(NotifyCollectionChangedEventArgs e)
		{
			int insertIndex = e.NewStartingIndex < 0 ? Items.Count : e.NewStartingIndex;
			int index = insertIndex;

			foreach (object newItem in e.NewItems)
				((LockableObservableListWrapper)Items).InternalInsert(index++, GetDisplayMember(newItem));

			if (DeferItemsUpdateForBindingContext())
				return;

			if (TryApplyPendingSelectedIndex(forceClamp: false))
				return;

			index = GetSelectedIndex();

			if (insertIndex <= index)
			{
				ClampSelectedIndex(index);
			}
		}

		void RemoveItems(NotifyCollectionChangedEventArgs e)
		{
			int removeStart;
			int index;

			if (e.OldStartingIndex < Items.Count)
			{
				removeStart = e.OldStartingIndex;
				index = e.OldStartingIndex + e.OldItems.Count - 1;
			}
			else
			{
				removeStart = Items.Count - e.OldItems.Count;
				index = Items.Count - 1;
			}

			foreach (object _ in e.OldItems)
				((LockableObservableListWrapper)Items).InternalRemoveAt(index--);

			if (DeferItemsUpdateForBindingContext())
			{
				_deferredCollectionClearedNullSelection |= Items.Count == 0 && SelectedItem is null && SelectedIndex >= 0;
				return;
			}

			if (SelectedItem is not null)
			{
				ClampSelectedIndex(ItemsSource?.IndexOf(SelectedItem) ?? -1);
			}
			else
			{
				index = GetSelectedIndex();

				if (removeStart <= index)
				{
					ClampSelectedIndex(index);
				}
			}
		}

		void ResyncItemsAndReconcileSelection(NotifyCollectionChangedAction action)
		{
			if (ItemsSource == null)
				return;

			((LockableObservableListWrapper)Items).InternalClear();

			foreach (object item in ItemsSource)
				((LockableObservableListWrapper)Items).InternalAdd(GetDisplayMember(item));

			if (DeferItemsUpdateForBindingContext())
			{
				// A Reset to empty clears the selection even when the list is repopulated before reconciliation.
				_deferredCollectionClearedNullSelection |= action == NotifyCollectionChangedAction.Reset &&
					Items.Count == 0 && SelectedItem is null && SelectedIndex >= 0;
				return;
			}

			if (!IsApplyingBindingContext || !CanReconcileIndependentCollectionInOrder ||
				CanMapCollectionBeforeReattachedIndex())
				UpdateHandlerItems();

			if (SelectedItem is not null)
			{
				ClampSelectedIndex(ItemsSource.IndexOf(SelectedItem));
			}
			else
			{
				ClampSelectedIndex(SelectedIndex);
			}
		}

		bool CanMapCollectionBeforeReattachedIndex()
		{
#if ANDROID
			if (Handler is not (PickerHandler or IMaterialPickerHandler))
#else
			if (Handler is not PickerHandler)
#endif
				return false;

			// Keep the mapper callback before the index event when the local index is already reattached.
			var itemsBinding = GetContext(ItemsSourceProperty)?.Bindings.GetValue();
			var indexBinding = GetContext(SelectedIndexProperty)?.Bindings.GetValue();
			return (HasExplicitSource(itemsBinding) ||
				(!_itemsSourceChangedSinceBindingsCompleted && HasAppliedSelfSource(itemsBinding))) &&
				GetContext(SelectedItemProperty)?.Bindings.GetValue() is null &&
				IsImplicitBinding(indexBinding) && CanReconcileWithAppliedIndex(indexBinding) &&
				indexBinding.HasAppliedSource(BindingContext);
		}

		int GetSelectedIndex()
		{
			if (SelectedItem is null)
				return SelectedIndex;

			int newIndex = ItemsSource?.IndexOf(SelectedItem) ?? Items?.IndexOf(SelectedItem) ?? -1;

			return newIndex >= 0 ? newIndex : SelectedIndex;
		}

		void ResetItems(bool itemsSourceChanged = false, bool reconcileInOrder = false, bool displayBindingChanged = false)
		{
			if (ItemsSource == null)
				return;

			int previousCount = Items.Count;
			bool compareDisplay = false;
#if ANDROID || IOS || MACCATALYST || WINDOWS
			// A prepended ItemsSource callback can read native items before the stock mapping runs.
			compareDisplay = reconcileInOrder && Handler is PickerHandler legacyHandler &&
				!ReferenceEquals(legacyHandler._mapper.GetProperty(nameof(ItemsSource)), s_defaultItemsSourceMapping);
#endif
			bool displayChanged = RebuildItems(compareDisplay);
#if ANDROID || IOS || MACCATALYST || WINDOWS
			if (compareDisplay && !displayChanged && Handler is PickerHandler equivalentHandler)
				_mapEquivalentItemsBeforeItemsSource =
					!ReferenceEquals(equivalentHandler._mapper.GetProperty(nameof(IPicker.Items)), PickerHandler.DefaultItemsMapping);
#endif

			if (itemsSourceChanged && IsApplyingBindingContext && Items.Count > 0 && SelectedIndex >= Items.Count &&
				!_hasPendingSelectedIndex && _indexRequest is null && !_itemsChangedWhileApplyingBindingContext &&
				(GetContext(SelectedItemProperty)?.Bindings.GetValue() is null || IsInputOnlySelectionBinding(SelectedItemProperty)) &&
				IsInputOnlySelectionBinding(SelectedIndexProperty))
			{
				// Normalize before native reloads and later bindings can read the smaller list.
				_handlerItemsPending = true;
				ClampSelectedIndex(SelectedIndex);
				if (_handlerItemsPending)
					UpdateHandlerItems();
				return;
			}

			bool displayOnlyRefresh = displayBindingChanged && CanReconcileReattachedSelectionInOrder;
			if (displayOnlyRefresh && _selectedItemChangedWhileApplyingBindingContext)
			{
				// Leave the matching index request intact, but don't treat a display-only rebuild as a list reset.
				_handlerItemsPending = true;
				return;
			}

			if (!reconcileInOrder &&
				!displayOnlyRefresh &&
				DeferItemsUpdateForBindingContext(reset: true, itemsSourceChanged: itemsSourceChanged,
				itemsDidNotShrink: previousCount <= Items.Count))
				return;

#if ANDROID
			if (reconcileInOrder && Handler is IMaterialPickerHandler)
			{
				var context = BindingContext;
				var index = SelectedIndex;
				var item = SelectedItem;
				Handler.UpdateValue(nameof(IPicker.Items));
				if (ReferenceEquals(context, BindingContext) && (index != SelectedIndex || !Equals(item, SelectedItem)))
					_itemsSourceReplacedSelection = true;
			}
			else
#endif
			// Stock handlers map an equivalent replacement through ItemsSource.
			if (!reconcileInOrder)
				Handler?.UpdateValue(nameof(IPicker.Items));
			else if (displayChanged)
			{
				var context = BindingContext;
				var index = SelectedIndex;
				UpdateHandlerItems();
				if (ReferenceEquals(context, BindingContext) && index != SelectedIndex)
					_itemsSourceReplacedSelection = true;
			}
			ReconcileSelectionWithItems();
		}

		bool RebuildItems(bool compareDisplay)
		{
			var items = (LockableObservableListWrapper)Items;
			int previousCount = items.Count;
			var previousDisplay = compareDisplay && previousCount > 0 ? ArrayPool<string>.Shared.Rent(previousCount) : null;
			try
			{
				if (previousDisplay is not null)
					items.CopyTo(previousDisplay, 0);

				items.InternalClear();
				foreach (object item in ItemsSource)
					items.InternalAdd(GetDisplayMember(item));

				if (compareDisplay && previousCount != items.Count)
					return true;
				if (previousDisplay is not null)
				{
					for (int i = 0; i < previousCount; i++)
						if (previousDisplay[i] != items[i])
							return true;
				}

				return false;
			}
			finally
			{
				if (previousDisplay is not null)
					ArrayPool<string>.Shared.Return(previousDisplay, clearArray: true);
			}
		}

		bool DeferItemsUpdateForBindingContext(bool reset = false, bool itemsSourceChanged = false, bool itemsDidNotShrink = false)
		{
			if (!ShouldDeferItemsForBindingContext)
				return false;

			bool reconcileReplacement = itemsSourceChanged && itemsDidNotShrink &&
				CanReconcileReplacementBeforeInputOnlySelection;
			if (reset ? CanReconcileItemsBeforeInputOnlyItem || (reconcileReplacement && Handler is null)
				: CanReconcileIndependentCollectionInOrder)
				return false;

			bool updateItemBeforeMapping = itemsSourceChanged && SelectedIndex >= 0 && SelectedIndex < Items.Count &&
				!_hasPendingSelectedIndex && (reconcileReplacement || CanReconcileBeforeInputOnlyItem);
			_itemsChangedWhileApplyingBindingContext = true;
			_handlerItemsPending = true;
			_itemsResetWhileApplyingBindingContext |= reset;
			_itemsResetAfterIndexRequest |= reset;
			// A repeated input-only index need not select a different item when the rebuilt list is edited.
			_reconcileCollectionAfterIndex = !_itemsResetAfterIndexRequest &&
				_indexRequest is { } request && (request.AppliedImmediately ||
				 (request.MatchesSelection && (request.Binding.GetRealizedMode(SelectedIndexProperty) != BindingMode.TwoWay ||
				  request.Binding == _reattachedIndexBinding)));

			// Keep the normal ItemsSource mapping, but don't rely on the handler to echo the unchanged index.
			if (updateItemBeforeMapping)
				UpdateSelectedItem(SelectedIndex);

			return true;
		}

		bool CanReconcileItemsBeforeInputOnlyItem =>
			(SelectedIndex >= Items.Count || (Handler is null && SelectedIndex >= 0)) &&
			CanReconcileBeforeInputOnlyItem;

		bool CanReconcileReplacementBeforeInputOnlySelection =>
			SelectedIndex >= 0 && SelectedIndex < Items.Count && !_hasPendingSelectedIndex &&
			!_itemsChangedWhileApplyingBindingContext && !_itemsChangedBeforeAbortedBindingContext &&
			_indexRequest is null && !_itemBindingApplied && _reattachedIndexBinding is null &&
			HasTwoInputOnlySelectionBindings &&
			IsImplicitBinding(GetContext(SelectedItemProperty)?.Bindings.GetValue()) &&
			IsImplicitBinding(GetContext(SelectedIndexProperty)?.Bindings.GetValue());

		bool CanReconcileBeforeInputOnlyItem =>
			!_itemsChangedWhileApplyingBindingContext && _indexRequest is null && !_itemBindingApplied &&
			GetContext(SelectedIndexProperty)?.Bindings.GetValue() is null &&
			IsInputOnlySelectionBinding(SelectedItemProperty);

		void ReconcileSelectionWithItems()
		{
			if (TryApplyPendingSelectedIndex(forceClamp: true))
				return;

			var index = SelectedIndex;

			// SelectedItem can be set before ItemsSource (e.g. because of the XAML attribute order),
			// when it can't be found yet; select it now that the items are loaded
			if (index < 0 && SelectedItem is not null)
				index = ItemsSource?.IndexOf(SelectedItem) ?? Items.IndexOf(SelectedItem);

			ClampSelectedIndex(index);
		}

		private protected override void OnNestedBindingContextBindingsApplying()
		{
			CarrySelectionChangesToNextBindingPass();
			_reenteredBindingContext = true;
		}

		private protected override void OnBindingContextBindingsAborted() => CarrySelectionChangesToNextBindingPass();

		void CarrySelectionChangesToNextBindingPass()
		{
			// Carry target changes forward, but don't treat previous bindings as reattached to the new context.
			_itemsChangedBeforeAbortedBindingContext |= _itemsChangedWhileApplyingBindingContext;
			_itemsResetBeforeAbortedBindingContext |= _itemsResetWhileApplyingBindingContext;
			_selectedItemChangedBeforeAbortedBindingContext |= _selectedItemChangedWhileApplyingBindingContext;
			ClearBindingContextSelectionRequests();
		}

		void ClearBindingContextSelectionRequests()
		{
			_itemsChangedWhileApplyingBindingContext = false;
			_equivalentItemsSourceChangedWhileApplyingBindingContext = false;
			_itemsResetWhileApplyingBindingContext = false;
			_itemsResetAfterIndexRequest = false;
			_reconcileCollectionAfterIndex = false;
			_selectedItemChangedWhileApplyingBindingContext = false;
			_itemSelectedAfterIndexRequest = false;
			_reenteredBindingContext = false;
			_itemBindingApplied = false;
			_deferredOutputItemWrite = null;
			_deferredOutputIndexWrite = null;
			_reattachedItemBinding = null;
			_reattachedIndexBinding = null;
			_reattachedItemsSourceBinding = null;
			_reattachedIndexBeforeItem = false;
			_indexRequestedAfterItemBinding = false;
			_indexRequestedAfterItemChange = false;
			_manualIndexAfterBindingRequest = false;
			_indexWriteDeferredUntilItemsSourceReattaches = false;
			_indexRequest = null;
		}

		private protected override void OnBindingContextBindingsApplied()
		{
			base.OnBindingContextBindingsApplied();

			var itemsChanged = _itemsChangedWhileApplyingBindingContext || _itemsChangedBeforeAbortedBindingContext;
			var suppressedAncestorMultiBindingItemWrite = _suppressedAncestorMultiBindingItemWrite;
			_suppressedAncestorMultiBindingItemWrite = false;
			if (itemsChanged && GetStandaloneOutputAncestorIndexBinding() is { } outputSelection &&
				GetSelectionBindingWrites(outputSelection, BindingMode.OneWayToSource).ImplicitWrite)
			{
				var context = BindingContext;
				if (outputSelection is MultiBinding multiBinding)
					multiBinding.ReapplyOutgoingChildrenForBindingContextChange(includeNested: true);
				else
					RefreshReattachedAncestorSelection(SelectedIndexProperty, outputSelection);
				if (!ReferenceEquals(context, BindingContext))
					return;
			}

			// A later binding can still edit the items after a selection binding kept its subscription order.
			if ((itemsChanged || _itemsSourceReplacedSelection) &&
				GetTwoWayTypedAncestorItemBinding(out var itemSelection) is { } ancestorItem)
			{
				var context = BindingContext;
				if (itemSelection is MultiBinding multiBinding)
					multiBinding.ReapplyOutgoingChildrenForBindingContextChange(suppressedAncestorMultiBindingItemWrite);
				else if (ancestorItem.HasOutgoingBindingContextSource(this))
					RefreshReattachedAncestorSelection(SelectedItemProperty, ancestorItem);
				if (!ReferenceEquals(context, BindingContext))
					return;
			}
			else if (suppressedAncestorMultiBindingItemWrite &&
				GetContext(SelectedItemProperty)?.Bindings.GetValue() is MultiBinding deferredItemSelection &&
				HasOutgoingTwoWayTypedAncestorItemBinding())
			{
				// The incoming value may equal the proxy's cached value even though the target changed.
				deferredItemSelection.RefreshTargetOnNextAncestorUpdate();
			}

			if ((itemsChanged || _itemsSourceChangedSinceBindingsCompleted) &&
				GetTwoWayTypedAncestorIndexBinding(out var indexSelection) is { } ancestorIndex &&
				GetSelectionBindingWrites(indexSelection, SelectedIndexProperty.DefaultBindingMode).ImplicitWrite)
			{
				var context = GetContext(SelectedIndexProperty);
				var specificity = context.Bindings.GetSpecificity();
				var bindingContext = BindingContext;
				if (indexSelection is MultiBinding multiBinding)
					multiBinding.ReapplyOutgoingChildrenForBindingContextChange();
				else
				{
					ancestorIndex.Unapply();
					ancestorIndex.Apply(bindingContext, this, SelectedIndexProperty, fromBindingContextChanged: false, specificity);
				}
				if (!ReferenceEquals(bindingContext, BindingContext))
					return;
			}

			var itemsReset = _itemsResetWhileApplyingBindingContext || _itemsResetBeforeAbortedBindingContext;
			var collectionClearedNullSelection = _deferredCollectionClearedNullSelection;
			var reconcileCollectionAfterIndex = _reconcileCollectionAfterIndex;
			var itemSupersedesIndex = _itemSelectedAfterIndexRequest &&
				(_itemsResetAfterIndexRequest || _indexRequest is { AppliedImmediately: false });
			var selectedItemChanged = _selectedItemChangedWhileApplyingBindingContext || _selectedItemChangedBeforeAbortedBindingContext;
			var indexRequestedAfterItemChange = _indexRequestedAfterItemChange;
			var indexRequestedAfterItemBinding = _indexRequestedAfterItemBinding;
			var restoringIndexAfterItemsReplacement = _indexWriteDeferredUntilItemsSourceReattaches &&
				_itemsSourceChangedSinceBindingsCompleted;
			var request = _indexRequest;
			if (request is { } currentRequest &&
				!ReferenceEquals(currentRequest.Binding, GetContext(SelectedIndexProperty)?.Bindings.GetValue()))
			{
				request = null;
				indexRequestedAfterItemChange = false;
				indexRequestedAfterItemBinding = false;
			}
			var manualIndexAfterBindingRequest = _manualIndexAfterBindingRequest;
			var itemBindingApplied = _itemBindingApplied;
			bool emptyWithPendingIndex = _hasPendingSelectedIndex && SelectedIndex == -1 && SelectedItem is null && Items.Count == 0;
			bool keepManualPendingIndex = request is null && indexRequestedAfterItemChange && emptyWithPendingIndex &&
				GetContext(SelectedIndexProperty)?.Bindings.GetValue() is null;
			_itemsChangedBeforeAbortedBindingContext = false;
			_itemsSourceChangedSinceBindingsCompleted = false;
			_itemsSourceReplacedSelection = false;
			_itemsResetBeforeAbortedBindingContext = false;
			_deferredCollectionClearedNullSelection = false;
			_selectedItemChangedBeforeAbortedBindingContext = false;
			ClearBindingContextSelectionRequests();

			// Every binding points at the new context now: select what the new context selects, in its items
			if (manualIndexAfterBindingRequest && request is { } superseded &&
				GetContext(SelectedIndexProperty) is { } manualIndexContext &&
				manualIndexContext.Values.GetValue(SetterSpecificity.ManualValueSetter) is not null &&
				(superseded.Specificity == SetterSpecificity.FromHandler || superseded.Specificity == SetterSpecificity.ManualValueSetter ||
				 IsIndexBindingOverridden(manualIndexContext, superseded.Specificity)))
			{
				// Keep the incoming binding as a fallback, without replaying it over the manual selection.
				if (superseded.Specificity != SetterSpecificity.FromHandler && superseded.Specificity != SetterSpecificity.ManualValueSetter)
					manualIndexContext.Values.SetValue(superseded.Specificity, superseded.Index.Clamp(-1, Items.Count - 1));
				request = null;
				keepManualPendingIndex = emptyWithPendingIndex;
			}

			bool reconcileItemAfterDeferredIndex = itemSupersedesIndex && request is { AppliedImmediately: false };
			var deferredIndexFallback = reconcileItemAfterDeferredIndex ? request : null;
			if (itemSupersedesIndex)
				request = null;

			bool keepPendingIndex = (!selectedItemChanged || indexRequestedAfterItemChange) &&
				request is { Index: >= 0 } pending && (Items.Count == 0 ||
					(pending.WasPending && !itemsReset && pending.Index >= Items.Count));
			var itemBinding = itemsChanged && !itemSupersedesIndex && (request is null || request.Value.Index == SelectedIndex)
				? GetContext(SelectedItemProperty)?.Bindings.GetValue()
				: null;
			// An equal incoming null doesn't raise SelectedItemChanged. Do not retain an old null slot
			// if it no longer exists or contains a different item and no index request selects it.
			bool clearReplacedNullItem = request is null && SelectedItem is null && SelectedIndex >= 0 && itemBinding is not null &&
				(itemBinding.GetRealizedMode(SelectedItemProperty) == BindingMode.OneWayToSource
					? collectionClearedNullSelection
					: itemBindingApplied && (collectionClearedNullSelection ||
					  (itemsReset && ItemsSource is { } currentItems &&
					   (SelectedIndex >= currentItems.Count || currentItems[SelectedIndex] is not null))));
			bool useLaterIndex = !reconcileItemAfterDeferredIndex &&
				(indexRequestedAfterItemChange || (itemsChanged && indexRequestedAfterItemBinding)) &&
				(Items.Count > 0 || keepPendingIndex);
			if (!useLaterIndex && (selectedItemChanged || reconcileItemAfterDeferredIndex || clearReplacedNullItem ||
				(SelectedItem is not null && itemBinding is not null &&
				itemBinding.GetRealizedMode(SelectedItemProperty) != BindingMode.OneWayToSource)))
			{
				// The item wins the effective selection, but removing an override must reveal the latest bound index.
				if ((request ?? deferredIndexFallback) is { } fallback && fallback.Specificity != SetterSpecificity.FromHandler &&
					GetContext(SelectedIndexProperty) is { } indexContext)
				{
					var boundIndex = fallback.Index.Clamp(-1, Items.Count - 1);
					if (indexContext.Values.GetSpecificity() <= fallback.Specificity && boundIndex != SelectedIndex)
						indexContext.Values.SetValue(SetterSpecificity.FromHandler, SelectedIndex);
					indexContext.Values.SetValue(fallback.Specificity, boundIndex);
				}

				if (!keepManualPendingIndex)
					UpdateSelectedIndex(clearReplacedNullItem ? -1 : GetIndexOfItem(SelectedItem));
				if (itemsChanged && SelectedIndex == -1 && SelectedItem is not null)
					UpdateSelectedItem(-1);
			}
			else if (request is { } indexRequest)
			{
				var previousIndex = SelectedIndex;
				var wasSuppressing = _suppressSelectedIndexChanged;
				_suppressSelectedIndexChanged |= indexRequest.WasPending && itemsChanged && Items.Count > 0;
				try
				{
					if (keepPendingIndex)
					{
						// Callbacks can replace the request or populate enough items to fulfill it.
						var clearVersion = unchecked(_selectionRequestVersion + 1);
						var clearFlags = indexRequest.PrivateAttributes | SetValuePrivateFlags.SkipSourceUpdate;
						SetValueCore(SelectedIndexProperty, -1, indexRequest.Attributes, clearFlags, indexRequest.Specificity);
						if (_selectionRequestVersion == clearVersion && Items.Count == 0 && SelectedIndex >= 0)
						{
							// The binding fallback was cleared, but an override still provides the effective index.
							clearVersion = unchecked(clearVersion + 1);
							SetValueCore(SelectedIndexProperty, -1, indexRequest.Attributes, clearFlags, SetterSpecificity.FromHandler);
						}
						if (_selectionRequestVersion == clearVersion)
						{
							SetPendingSelectedIndex(indexRequest.Index);
							TryApplyPendingSelectedIndex(forceClamp: false);
						}
					}
					else if (reconcileCollectionAfterIndex)
					{
						// A mutation of the current list follows the selection; it is not a new list for the request.
						var reconciledIndex = SelectedItem is { } item ? GetIndexOfItem(item) : SelectedIndex;
						bool alignWritableRequest = !indexRequest.AppliedImmediately && indexRequest.MatchesSelection &&
							indexRequest.Binding.GetRealizedMode(SelectedIndexProperty) == BindingMode.TwoWay;
						if (!indexRequest.AppliedImmediately && indexRequest.Specificity != SetterSpecificity.FromHandler &&
							GetContext(SelectedIndexProperty) is { } indexContext)
							indexContext.Values.SetValue(indexRequest.Specificity,
								alignWritableRequest ? reconciledIndex : indexRequest.Index.Clamp(-1, Items.Count - 1));
						if (ItemsSource is not null)
							ClampSelectedIndex(reconciledIndex);
						else
							ReconcileSelectionWithInlineItems();
						if (alignWritableRequest && previousIndex == reconciledIndex && indexRequest.Index != reconciledIndex &&
							SelectedIndex == reconciledIndex && indexRequest.Binding == GetContext(SelectedIndexProperty)?.Bindings.GetValue())
							ApplyBindingFromTarget(indexRequest.Binding);
					}
					else if (!indexRequest.AppliedImmediately || itemsChanged)
					{
						var privateAttributes = indexRequest.PrivateAttributes;
						// Restoring the same bound index on a replacement list must not echo it back to the source.
						if (restoringIndexAfterItemsReplacement && indexRequest.Index >= -1 && indexRequest.Index < Items.Count)
							privateAttributes |= SetValuePrivateFlags.SkipSourceUpdate;
						SetValueCore(SelectedIndexProperty, indexRequest.Index, indexRequest.Attributes,
							privateAttributes, indexRequest.Specificity);
					}
				}
				finally
				{
					_suppressSelectedIndexChanged = wasSuppressing;
				}

				if (!keepPendingIndex && !reconcileCollectionAfterIndex &&
					(itemsChanged || useLaterIndex) && SelectedIndex == previousIndex)
				{
					if (previousIndex < Items.Count)
						UpdateSelectedItem(previousIndex);
					else
						ClampSelectedIndex(previousIndex);
				}
			}
			else if (itemsChanged)
			{
				if (itemsReset)
					ReconcileSelectionWithItems();
				else if (ItemsSource is { } itemsSource)
				{
					if (!TryApplyPendingSelectedIndex(forceClamp: false))
						ClampSelectedIndex(SelectedItem is null ? SelectedIndex : itemsSource.IndexOf(SelectedItem));
				}
				else
					ReconcileSelectionWithInlineItems();
			}

			// Some handlers synchronously write SelectedIndex back when reloading the items.
			if (_handlerItemsPending)
				UpdateHandlerItems();
			DispatchDeferredSelectedItemMapping();
		}

		void DispatchDeferredSelectedItemMapping()
		{
			var handler = _deferredSelectedItemHandler;
			_deferredSelectedItemHandler = null;
			if (handler is not null && ReferenceEquals(handler, Handler))
				handler.UpdateValue(nameof(SelectedItem));
		}

		void RefreshPendingItemsBeforeItemsSourceMapping(bool stableTwoWayIndex)
		{
			if (!_handlerItemsPending || Handler is not { } handler)
				return;

			if (!stableTwoWayIndex &&
				(!HasUnboundInputOnlyOrExplicitIndex ||
				 (GetContext(SelectedItemProperty)?.Bindings.GetValue() is { } itemBinding &&
				  !(IsInputOnlySelectionBinding(SelectedItemProperty) && SelectedIndex >= 0 && SelectedIndex < Items.Count) &&
				  !CanMapStableWritableItemInBindingOrder(itemBinding))))
				return;

			var itemsSourceMapping = (handler as ElementHandler)?._mapper.GetProperty(nameof(ItemsSource));
			bool refreshItems = handler is not ElementHandler ||
				(handler is not PickerHandler && itemsSourceMapping is not null);
#if ANDROID
			// Material maps Items, but has no built-in ItemsSource mapping to refresh them.
			refreshItems |= handler is IMaterialPickerHandler;
#endif
#if ANDROID || IOS || MACCATALYST || WINDOWS
			if (handler is PickerHandler)
				refreshItems = !ReferenceEquals(itemsSourceMapping, s_defaultItemsSourceMapping);
#endif
			if (refreshItems)
			{
				_deferredItemsSourceHandler = null;
				UpdateHandlerItems();
			}
		}

#if ANDROID || IOS || MACCATALYST || WINDOWS
		bool HasCustomPickerItemsSourceMapping()
		{
			if (Handler is PickerHandler legacyHandler)
				return !ReferenceEquals(legacyHandler._mapper.GetProperty(nameof(ItemsSource)), s_defaultItemsSourceMapping);
#if ANDROID
			if (Handler is ElementHandler handler && handler is IMaterialPickerHandler)
				return handler._mapper.GetProperty(nameof(ItemsSource)) is not null;
#endif
			return false;
		}
#endif

		private protected override void UpdateHandlerValue(string property, bool valueChanged)
		{
			if (property == nameof(ItemsSource) && valueChanged)
			{
				if (IsApplyingBindingContext && _itemsChangedWhileApplyingBindingContext)
				{
					if (!CanMapItemsSourceInBindingOrder)
					{
						// Defer the whole dispatch, including app callbacks, until selection can be displayed.
						_deferredItemsSourceHandler = Handler;
						return;
					}

					if (Handler is not null && SelectedIndex >= Items.Count &&
						HasExplicitSource(GetContext(SelectedIndexProperty)?.Bindings.GetValue()))
						ClampSelectedIndex(SelectedIndex);

					var binding = GetContext(SelectedIndexProperty)?.Bindings.GetValue();
					bool stableTwoWayIndex = Handler is not null && CanMapStableTwoWayIndexInBindingOrder(binding);
					if (stableTwoWayIndex && binding != _reattachedIndexBinding)
					{
						_deferredItemsSourceHandler = null;
						var wasMapping = _mappingItemsBeforeIndexReattached;
						_mappingItemsBeforeIndexReattached = true;
						try
						{
							RefreshPendingItemsBeforeItemsSourceMapping(stableTwoWayIndex: true);
							base.UpdateHandlerValue(property, valueChanged);
						}
						finally
						{
							_mappingItemsBeforeIndexReattached = wasMapping;
						}
						return;
					}

					RefreshPendingItemsBeforeItemsSourceMapping(stableTwoWayIndex);
				}

				_deferredItemsSourceHandler = null;

#if ANDROID || IOS || MACCATALYST || WINDOWS
				if (_mapEquivalentItemsBeforeItemsSource)
				{
					_mapEquivalentItemsBeforeItemsSource = false;
					var handler = Handler;
					var itemsSource = ItemsSource;
					var context = BindingContext;
					var index = SelectedIndex;
					UpdateHandlerItems();
					if (!ReferenceEquals(handler, Handler) || !ReferenceEquals(itemsSource, ItemsSource) ||
						!ReferenceEquals(context, BindingContext))
						return;

					// Dispatch application ItemsSource callbacks, but don't run the stock Items update twice.
					var wasReplaying = _replayingItemsSourceMapping;
					_replayingItemsSourceMapping = true;
					try
					{
						base.UpdateHandlerValue(property, valueChanged);
					}
					finally
					{
						_replayingItemsSourceMapping = wasReplaying;
					}
					if (ReferenceEquals(context, BindingContext) && index != SelectedIndex)
						_itemsSourceReplacedSelection = true;
					return;
				}
#endif

				if (_replayingItemsSourceMapping)
				{
					_replayingItemsSourceMapping = false;
					try
					{
						base.UpdateHandlerValue(property, valueChanged);
					}
					finally
					{
						_replayingItemsSourceMapping = true;
					}
					return;
				}

#if ANDROID || IOS || MACCATALYST || WINDOWS
				// A custom ItemsSource mapper can change selection without using the handler's index setter.
				if (IsApplyingBindingContext && _itemsSourceChangedSinceBindingsCompleted &&
					!_itemsSourceReplacedSelection && HasCustomPickerItemsSourceMapping() &&
					(GetContext(SelectedItemProperty)?.Bindings.GetValue() is null ||
					 IsInputOnlySelectionBinding(SelectedItemProperty)) &&
					IsInputOnlySelectionBinding(SelectedIndexProperty))
				{
					var bindingContext = BindingContext;
					var index = SelectedIndex;
					base.UpdateHandlerValue(property, valueChanged);
					if (ReferenceEquals(bindingContext, BindingContext) && index != SelectedIndex)
						_itemsSourceReplacedSelection = true;
					return;
				}
#endif
			}

			if (property == nameof(SelectedItem) && valueChanged)
			{
				// The item change can precede both index reconciliation and the native items reload.
				if (IsApplyingBindingContext && _handlerItemsPending && _selectedItemChangedWhileApplyingBindingContext)
				{
					_deferredSelectedItemHandler = Handler;
					return;
				}
				_deferredSelectedItemHandler = null;
			}

			// Selection mappers can depend on the native items, including on customized handlers.
			if (property == nameof(SelectedIndex) && _handlerItemsPending && Handler is not null &&
				((valueChanged && (!IsApplyingBindingContext || !_settingSelectedIndexInternally ||
				 CanReconcileIndependentCollectionInOrder || CanUseRebuiltItemsForSelectionInOrder ||
				 CanSelectReattachedItemFromRebuiltItems)) ||
				 (_indexRequest is { AppliedImmediately: true } && GetContext(SelectedItemProperty)?.Bindings.GetValue() is null)))
			{
				UpdateHandlerItems();
			}

			base.UpdateHandlerValue(property, valueChanged);
		}

		static void OnSelectedIndexChanged(object bindable, object oldValue, object newValue)
		{
			var picker = (Picker)bindable;
			// A PropertyChanged subscriber can request a pending index before this callback clears the old item.
			int pendingIndex = picker._hasPendingSelectedIndex && picker.SelectedIndex == -1 ? picker._pendingSelectedIndex : -1;
			int version = picker._selectionRequestVersion;
			var wasUpdatingItemForClearedIndex = picker._updatingItemForClearedIndex;
			picker._updatingItemForClearedIndex = picker.SelectedIndex == -1;
			try
			{
				picker.UpdateSelectedItem(picker.SelectedIndex);
			}
			finally
			{
				picker._updatingItemForClearedIndex = wasUpdatingItemForClearedIndex;
			}
			if (pendingIndex >= 0 && picker._selectionRequestVersion == version && picker.Items.Count == 0)
				picker.SetPendingSelectedIndex(pendingIndex);

			if (!picker._suppressSelectedIndexChanged)
				picker.SelectedIndexChanged?.Invoke(bindable, EventArgs.Empty);
		}

		static void OnSelectedItemChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var picker = (Picker)bindable;
			if (newValue is null && picker._updatingItemForClearedIndex)
				picker._updatingItemForClearedIndex = false;
			else
				picker._selectionRequestVersion = unchecked(picker._selectionRequestVersion + 1);

			var index = picker.GetIndexOfItem(newValue);
			// An available input-only item can update the index in binding order after the list is rebuilt.
			bool canSelectFromRebuiltItems = newValue is not null && index >= 0 && picker.CanUseRebuiltItemsForSelectionInOrder;
			bool deferSelection = false;
			if (picker.ShouldDeferSelectionForBindingContext)
			{
				bool itemMissing = index == -1 && newValue is not null;
				var itemsContext = picker.GetContext(ItemsSourceProperty);
				// A nested context can queue its list behind the current ItemsSource callback.
				deferSelection = picker._indexRequest is { AppliedImmediately: true }
					? itemMissing && picker.CanSelectBoundItemFromPendingItems(itemsContext, newValue)
					: (picker.GetContext(SelectedIndexProperty)?.Bindings.GetValue() is not null &&
					   !picker.CanApplyInputOnlySelectionInOrder && !picker.CanApplyTwoWayItemBeforeIndex(index, newValue is null) &&
					   !picker.CanApplyItemBeforeIndependentIndex && !canSelectFromRebuiltItems) ||
					  (picker._itemsChangedWhileApplyingBindingContext && !canSelectFromRebuiltItems) ||
					  (itemMissing && itemsContext?.Bindings.GetValue() is not null && !picker.HasExplicitItemsSourceBinding);
			}

			if (deferSelection)
			{
				picker._selectedItemChangedWhileApplyingBindingContext = true;
				picker._indexRequestedAfterItemChange = false;
			}
			else
			{
				if (picker.IsApplyingBindingContext && picker._indexRequest is { AppliedImmediately: true } &&
					picker._itemBindingApplied && !picker._indexRequestedAfterItemBinding)
					picker._itemSelectedAfterIndexRequest = true;
				picker.UpdateSelectedIndex(index);
			}
		}

		bool CanSelectBoundItemFromPendingItems(BindablePropertyContext itemsContext, object item)
		{
			if (itemsContext?.DelayedSetters is not { Count: > 0 } setters || !HasTwoInputOnlySelectionBindings)
				return false;

			var itemContext = GetContext(SelectedItemProperty);
			if (itemContext.Values.GetSpecificity() != itemContext.Bindings.GetSpecificity())
				return false;

			SetValueArgs pending = null;
			foreach (var setter in setters)
				pending = setter;

			return pending?.Value is IList items && items.IndexOf(item) >= 0;
		}

		void ClampSelectedIndex(int selectedIndex)
		{
			var oldIndex = selectedIndex;
			var newIndex = selectedIndex.Clamp(-1, Items.Count - 1);
			//FIXME use the specificity of the caller
			SetSelectedIndexFromHandler(newIndex);
			// If the index has not changed, still need to change the selected item
			if (newIndex == oldIndex)
				UpdateSelectedItem(newIndex);
		}

		int GetIndexOfItem(object item) => ItemsSource?.IndexOf(item) ?? Items.IndexOf(item);

		void UpdateSelectedIndex(int index)
		{
			//FIXME use the specificity of the caller

			ClearPendingSelectedIndex();

			// SelectedItem is usually updated from SelectedIndex, so they're already in sync. Setting SelectedIndex
			// again is not only redundant: when SelectedIndex is being set (e.g. from a SelectedIndexChanged handler),
			// the nested set is queued and replayed later with a stale value, making SelectedIndex and SelectedItem
			// update each other forever (#8874).
			if (index == SelectedIndex)
				return;

			SetSelectedIndexFromHandler(index);
		}

		void SetPendingSelectedIndex(int selectedIndex)
		{
			_hasPendingSelectedIndex = true;
			_pendingSelectedIndex = selectedIndex;
		}

		void ClearPendingSelectedIndex()
		{
			_hasPendingSelectedIndex = false;
			_pendingSelectedIndex = -1;
		}

		bool TryApplyPendingSelectedIndex(bool forceClamp)
		{
			if (!_hasPendingSelectedIndex || Items == null || Items.Count == 0)
				return false;

			var pendingSelectedIndex = _pendingSelectedIndex;
			if (!forceClamp && pendingSelectedIndex >= Items.Count)
				return false;

			ClearPendingSelectedIndex();

			var selectedIndex = pendingSelectedIndex.Clamp(-1, Items.Count - 1);
			var oldSuppressSelectedIndexChanged = _suppressSelectedIndexChanged;
			_suppressSelectedIndexChanged = true;
			try
			{
				var oldSelectedIndex = SelectedIndex;
				SetSelectedIndexFromHandler(selectedIndex);
				if (oldSelectedIndex == selectedIndex)
					UpdateSelectedItem(selectedIndex);
			}
			finally
			{
				_suppressSelectedIndexChanged = oldSuppressSelectedIndexChanged;
			}

			return true;
		}

		void SetSelectedIndexFromHandler(int selectedIndex, SetValuePrivateFlags flags = SetValuePrivateFlags.Default)
		{
			// A context observer can edit the items before the output binding's ancestry callback.
			if (!IsApplyingBindingContext &&
				GetStandaloneOutputAncestorIndexBinding() is TypedBindingBase child && child.HasOutgoingBindingContextSource(this))
				flags |= SetValuePrivateFlags.SkipSourceUpdate;

			var oldSettingSelectedIndexInternally = _settingSelectedIndexInternally;
			_settingSelectedIndexInternally = true;
			try
			{
				SetValueCore(SelectedIndexProperty, selectedIndex, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource,
					flags, SetterSpecificity.FromHandler);
			}
			finally
			{
				_settingSelectedIndexInternally = oldSettingSelectedIndexInternally;
			}
		}

		void UpdateSelectedItem(int index)
		{
			//FIXME use the specificity of the caller

			// The ancestor index callback can run before the writable item's callback.
			var flags = HasMixedTypedAncestorSelectionWithFixedItems && HasOutgoingTwoWayTypedAncestorItemBinding()
				? SetValuePrivateFlags.SkipSourceUpdate : SetValuePrivateFlags.Default;
			var item = index == -1 ? null : ItemsSource is { } source
				? (index < source.Count ? source[index] : null) : Items[index];
			SetValueCore(SelectedItemProperty, item, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource,
				flags, SetterSpecificity.FromHandler);
		}

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, Picker> On<T>() where T : IConfigPlatform
		{
			return _platformConfigurationRegistry.Value.On<T>();
		}

		void ITextElement.OnTextColorPropertyChanged(Color oldValue, Color newValue)
		{
		}

		void ITextElement.OnCharacterSpacingPropertyChanged(double oldValue, double newValue)
		{
			InvalidateMeasure();
		}

		void ITextAlignmentElement.OnHorizontalTextAlignmentPropertyChanged(TextAlignment oldValue, TextAlignment newValue)
		{

		}

		Font ITextStyle.Font => this.ToFont();

		IList<string> IPicker.Items => Items;

		int IPicker.SelectedIndex
		{
			get => SelectedIndex;
			set
			{
				// A handler can initialize directly from the rebuilt list before the selection bindings are reapplied.
				if (IsApplyingBindingContext && _handlerItemsPending &&
					value == SelectedIndex && value >= Items.Count)
					return;

				var previousIndex = SelectedIndex;
				var requestVersion = _indexRequestVersion;
				var bindingContext = BindingContext;
				// A mapper can write back before all bindings have switched to the incoming context.
				var flags = IsApplyingBindingContext
					? GetOutgoingIndexWriteFlags(value, checkAppliedSource: true)
					: SetValuePrivateFlags.Default;
				SetSelectedIndexFromHandler(value, flags);
				if (IsApplyingBindingContext && previousIndex != SelectedIndex &&
					flags == SetValuePrivateFlags.Default && !_indexWriteDeferredUntilItemsSourceReattaches &&
					requestVersion == _indexRequestVersion && ReferenceEquals(bindingContext, BindingContext) &&
					_indexRequest is { AppliedImmediately: true } request &&
					request.Binding == GetContext(SelectedIndexProperty)?.Bindings.GetValue() &&
					(GetContext(SelectedItemProperty)?.Bindings.GetValue() is null ||
					 (_itemBindingApplied && IsInputOnlySelectionBinding(SelectedItemProperty) &&
					  GetIndexOfItem(SelectedItem) == SelectedIndex)))
				{
					// The handler has already updated the incoming selection; don't replay the earlier bound index.
					_indexRequest = null;
				}
#if ANDROID || WINDOWS
				if (IsApplyingBindingContext && _itemsSourceChangedSinceBindingsCompleted && SelectedIndex != previousIndex)
				{
#if ANDROID
					if (Handler is IMaterialPickerHandler && IsInputOnlySelectionBinding(SelectedIndexProperty) &&
						(GetContext(SelectedItemProperty)?.Bindings.GetValue() is null || IsInputOnlySelectionBinding(SelectedItemProperty)))
#else
					if (Handler is PickerHandler && HasTwoInputOnlySelectionBindings)
#endif
						_itemsSourceReplacedSelection = true;
				}
#endif
			}
		}

		int IItemDelegate<string>.GetCount() => Items?.Count ?? ItemsSource?.Count ?? 0;

		string IItemDelegate<string>.GetItem(int index)
		{
			if (index < 0)
				return string.Empty;
			if (index < Items?.Count)
				return GetItem(index);
			if (index < ItemsSource?.Count)
				return GetDisplayMember(ItemsSource[index]);
			return string.Empty;
		}

		string GetItem(int index)
		{
			if (index < Items?.Count)
			{
				var item = Items[index];
				return item ?? string.Empty;
			}

			return string.Empty;
		}

		private protected override string GetDebuggerDisplay()
		{
			var selectedItemText = DebuggerDisplayHelpers.GetDebugText(nameof(SelectedItem), SelectedItem);
			return $"{base.GetDebuggerDisplay()}, Items = {ItemsSource?.Count ?? 0}, {selectedItemText}";
		}
	}
}
