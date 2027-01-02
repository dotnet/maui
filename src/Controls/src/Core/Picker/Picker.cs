#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Handlers;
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
#if ANDROID
	[PickerHandler]
#else
	[ElementHandler<PickerHandler>]
#endif
	public partial class Picker : View, IFontElement, ITextElement, ITextAlignmentElement, IElementConfiguration<Picker>, IPicker, IPickerClearButton, IPickerSelectionMapping
	{
#if ANDROID
		internal sealed class PickerHandlerAttribute : ElementHandlerAttribute
		{
			[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
			public override Type GetHandlerType()
			{
				if (RuntimeFeature.IsMaterial3Enabled)
					return typeof(PickerHandler2);

				return typeof(PickerHandler);
			}
		}
#endif

		/// <summary>Bindable property for <see cref="IsClearButtonVisible"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsClearButtonVisibleProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsClearButtonVisible), typeof(Picker), false);

		/// <summary>Gets or sets whether a clear button is shown when an item is selected. This is a bindable property.</summary>
		/// <remarks>
		/// Defaults to <see langword="false"/>. Supported on Android, iOS, Mac Catalyst, and Windows.
		/// Clearing resets <see cref="SelectedIndex"/> to -1 without closing an open picker.
		/// When enabled and no item is selected, assigning <see langword="null"/> to
		/// <see cref="SelectedItem"/> does not select a null item in <see cref="ItemsSource"/>.
		/// On Windows, this option is not supported with custom templates that place the
		/// <c>ContentPresenter</c> template part directly inside a <c>RelativePanel</c>.
		/// </remarks>
		public bool IsClearButtonVisible
		{
			get => GetValue((BindableProperty<bool>)IsClearButtonVisibleProperty);
			set => SetValue((BindableProperty<bool>)IsClearButtonVisibleProperty, value);
		}

		/// <summary>Bindable property for <see cref="TextColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TextColorProperty = TextElement.TextColorProperty;

		/// <summary>Bindable property for <see cref="CharacterSpacing"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty CharacterSpacingProperty = TextElement.CharacterSpacingProperty;

		/// <summary>Bindable property for <see cref="Title"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty TitleProperty =
			BindableProperty<string>.CreateCompatible(nameof(Title), typeof(Picker), default(string));

		/// <summary>Bindable property for <see cref="TitleColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TitleColorProperty =
			BindableProperty<Color>.CreateCompatible(nameof(TitleColor), typeof(Picker), default(Color));

		/// <summary>Bindable property for <see cref="PresentationMode"/>.</summary>
		[BindableProperty<PickerPresentationMode>]
		public static readonly BindableProperty PresentationModeProperty =
			BindableProperty<PickerPresentationMode>.CreateCompatible(nameof(PresentationMode), typeof(Picker), PickerPresentationMode.Default,
				validateValue: (bindable, value) => value is PickerPresentationMode.Default or PickerPresentationMode.Menu);

		/// <summary>Gets or sets how choices are presented. This is a bindable property.</summary>
		/// <remarks>
		/// The default preserves the platform's existing presentation. Menu uses a native anchored
		/// menu on iOS and Mac Catalyst, an anchored list on Android, and the existing dropdown on Windows.
		/// Menu contents use native system styling.
		/// On iOS and Mac Catalyst before 17.4, menus can only be opened through user interaction;
		/// programmatic opening with IsOpen or Focus requires 17.4 or later.
		/// </remarks>
		public PickerPresentationMode PresentationMode
		{
			get => GetValue((BindableProperty<PickerPresentationMode>)PresentationModeProperty);
			set => SetValue((BindableProperty<PickerPresentationMode>)PresentationModeProperty, value);
		}

		/// <summary>Bindable property for <see cref="SelectedIndex"/>.</summary>
		[BindableProperty<int>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty SelectedIndexProperty =
			BindableProperty<int>.CreateCompatible(nameof(SelectedIndex), typeof(Picker), -1, BindingMode.TwoWay,
									propertyChanged: OnSelectedIndexChanged, coerceValue: CoerceSelectedIndex);

		/// <summary>Bindable property for <see cref="ItemsSource"/>.</summary>
		[BindableProperty<IList>]
		public static readonly BindableProperty ItemsSourceProperty =
			BindableProperty<IList>.CreateCompatible(nameof(ItemsSource), typeof(Picker), default(IList),
									propertyChanged: OnItemsSourceChanged);

		/// <summary>Bindable property for <see cref="SelectedItem"/>.</summary>
		[BindableProperty<object>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty SelectedItemProperty =
			BindableProperty<object>.CreateCompatible(nameof(SelectedItem), typeof(Picker), null, BindingMode.TwoWay,
									propertyChanged: OnSelectedItemChanged);

		/// <summary>Bindable property for <see cref="FontFamily"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty FontFamilyProperty = FontElement.FontFamilyProperty;

		/// <summary>Bindable property for <see cref="FontSize"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty FontSizeProperty = FontElement.FontSizeProperty;

		/// <summary>Bindable property for <see cref="FontAttributes"/>.</summary>
		[BindableProperty<FontAttributes>]
		public static readonly BindableProperty FontAttributesProperty = FontElement.FontAttributesProperty;

		/// <summary>Bindable property for <see cref="FontAutoScalingEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty FontAutoScalingEnabledProperty = FontElement.FontAutoScalingEnabledProperty;

		/// <summary>Bindable property for <see cref="HorizontalTextAlignment"/>.</summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty HorizontalTextAlignmentProperty = TextAlignmentElement.HorizontalTextAlignmentProperty;

		/// <summary>Bindable property for <see cref="VerticalTextAlignment"/>.</summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty VerticalTextAlignmentProperty = TextAlignmentElement.VerticalTextAlignmentProperty;

		/// <summary>Bindable property for <see cref="IsOpen"/>.</summary>
		[BindableProperty<bool>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty IsOpenProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IPicker.IsOpen), typeof(Picker), default, BindingMode.TwoWay,
				propertyChanged: OnIsOpenPropertyChanged);

		PlatformConfigurationRegistry<Picker> _platformConfigurationRegistry;
		readonly NotifyCollectionChangedEventHandler _itemsSourceCollectionChangedEventHandler;

		/// <summary>Initializes a new instance of the Picker class.</summary>
		public Picker()
		{
			Items = new LockableObservableListWrapper(OnItemsCollectionChanged);
			_itemsSourceCollectionChangedEventHandler = CollectionChanged;
		}
		/// <summary>Gets a value that indicates whether the font for the searchbar text is bold, italic, or neither. This is a bindable property.</summary>
		public FontAttributes FontAttributes
		{
			get { return GetValue((BindableProperty<FontAttributes>)FontAttributesProperty); }
			set { SetValue((BindableProperty<FontAttributes>)FontAttributesProperty, value); }
		}

		/// <summary>Gets or sets the font family for the picker text. This is a bindable property.</summary>
		/// <value>The name of the font family.</value>
		public string FontFamily
		{
			get { return GetValue((BindableProperty<string>)FontFamilyProperty); }
			set { SetValue((BindableProperty<string>)FontFamilyProperty, value); }
		}

		/// <summary>Gets or sets the size of the font for the text in the picker. This is a bindable property.</summary>
		/// <value>A <see cref="double"/> representing the font size.</value>
		[System.ComponentModel.TypeConverter(typeof(FontSizeConverter))]
		public double FontSize
		{
			get { return GetValue((BindableProperty<double>)FontSizeProperty); }
			set { SetValue((BindableProperty<double>)FontSizeProperty, value); }
		}

		/// <summary>Gets or sets a value indicating whether font auto-scaling is enabled. This is a bindable property.</summary>
		/// <value><see langword="true"/> if font auto-scaling is enabled; otherwise, <see langword="false"/>.</value>
		public bool FontAutoScalingEnabled
		{
			get => GetValue((BindableProperty<bool>)FontAutoScalingEnabledProperty);
			set => SetValue((BindableProperty<bool>)FontAutoScalingEnabledProperty, value);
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
		public IList<string> Items { get; }

		/// <summary>Gets or sets the source list of items to template and display. This is a bindable property.</summary>
		public IList ItemsSource
		{
			get { return GetValue((BindableProperty<IList>)ItemsSourceProperty); }
			set { SetValue((BindableProperty<IList>)ItemsSourceProperty, value); }
		}

		/// <summary>Gets or sets the index of the selected item of the picker. This is a bindable property.</summary>
		/// <remarks>A value of -1 represents no item selected.</remarks>
		public int SelectedIndex
		{
			get { return GetValue((BindableProperty<int>)SelectedIndexProperty); }
			set { SetValue((BindableProperty<int>)SelectedIndexProperty, value); }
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
			get { return GetValue((BindableProperty<Color>)TextElement.TextColorProperty); }
			set { SetValue((BindableProperty<Color>)TextElement.TextColorProperty, value); }
		}

		/// <summary>Gets or sets the character spacing for the picker text. This is a bindable property.</summary>
		/// <value>A <see cref="double"/> representing the spacing between characters.</value>
		public double CharacterSpacing
		{
			get { return GetValue((BindableProperty<double>)TextElement.CharacterSpacingProperty); }
			set { SetValue((BindableProperty<double>)TextElement.CharacterSpacingProperty, value); }
		}

		/// <summary>Gets or sets the title for the Picker. This is a bindable property.</summary>
		/// <remarks>Depending on the platform, the Title is shown as a placeholder, headline, or not showed at all.</remarks>
		public string Title
		{
			get { return GetValue((BindableProperty<string>)TitleProperty); }
			set { SetValue((BindableProperty<string>)TitleProperty, value); }
		}

		/// <summary>Gets or sets the color of the title text. This is a bindable property.</summary>
		/// <value>The <see cref="Color"/> of the title text.</value>
		public Color TitleColor
		{
			get { return GetValue((BindableProperty<Color>)TitleColorProperty); }
			set { SetValue((BindableProperty<Color>)TitleColorProperty, value); }
		}

		/// <summary>Gets or sets the horizontal text alignment. This is a bindable property.</summary>
		/// <value>A <see cref="TextAlignment"/> value representing the horizontal alignment.</value>
		public TextAlignment HorizontalTextAlignment
		{
			get { return GetValue((BindableProperty<TextAlignment>)TextAlignmentElement.HorizontalTextAlignmentProperty); }
			set { SetValue((BindableProperty<TextAlignment>)TextAlignmentElement.HorizontalTextAlignmentProperty, value); }
		}

		/// <summary>Gets or sets the vertical text alignment. This is a bindable property.</summary>
		/// <value>A <see cref="TextAlignment"/> value representing the vertical alignment.</value>
		public TextAlignment VerticalTextAlignment
		{
			get { return GetValue((BindableProperty<TextAlignment>)TextAlignmentElement.VerticalTextAlignmentProperty); }
			set { SetValue((BindableProperty<TextAlignment>)TextAlignmentElement.VerticalTextAlignmentProperty, value); }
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
			get => GetValue((BindableProperty<bool>)IsOpenProperty);
			set => SetValue((BindableProperty<bool>)IsOpenProperty, value);
		}

		static void OnIsOpenPropertyChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			((Picker)bindable).OnIsOpenPropertyChanged(oldValue, newValue);
		}

		public event EventHandler SelectedIndexChanged;
		public event EventHandler<PickerOpenedEventArgs> Opened;
		public event EventHandler<PickerClosedEventArgs> Closed;

		[BindableProperty<string>]
		static readonly BindableProperty s_displayProperty =
			BindableProperty<string>.CreateCompatible("Display", typeof(Picker), default(string));

		bool _hasPendingSelectedIndex;
		int _pendingSelectedIndex;
		bool _settingSelectedIndexInternally;
		bool _suppressSelectedIndexChanged;
		int _selectedIndexMappingVersion;

		// The BindingContext is changing: the items and the selection are matched when all the bindings have moved to it
		bool _selectionNeedsReconciling;
		bool _reconcilingSelection;
		int _selectedIndexBeforeReconciling;

		// Without items, the new context's SelectedIndex waits for them. Meanwhile it is -1, also in a TwoWay binding's
		// source, which sets it again: that -1 doesn't cancel the wait.
		bool _keepPendingSelectedIndex;

		string GetDisplayMember(object item)
		{
			if (ItemDisplayBinding == null)
				return item == null ? string.Empty : item.ToString();

			ItemDisplayBinding.Apply(item, this, s_displayProperty, false, SetterSpecificity.FromBinding);
			ItemDisplayBinding.Unapply();
			return GetValue((BindableProperty<string>)s_displayProperty);
		}

		static int CoerceSelectedIndex(BindableObject bindable, int value)
		{
			var picker = (Picker)bindable;
			var selectedIndex = value;

			if (picker.Items == null)
				return -1;

			if (!picker._settingSelectedIndexInternally)
			{
				if (picker.Items.Count == 0)
				{
					if (selectedIndex >= 0)
					{
						picker.SetPendingSelectedIndex(selectedIndex);
						picker._keepPendingSelectedIndex = picker.IsApplyingBindingContext;
					}
					else if (!picker._keepPendingSelectedIndex)
					{
						picker.ClearPendingSelectedIndex();
					}

					return -1;
				}

				picker.ClearPendingSelectedIndex();
			}

			var clamped = selectedIndex.Clamp(-1, picker.Items.Count - 1);
			return clamped == selectedIndex ? value : clamped;
		}

		void OnItemDisplayBindingChanged(BindingBase oldValue, BindingBase newValue)
		{
			ResetItems();
		}

		void OnItemsCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			// Do not execute when Items is locked because updates to ItemsSource will
			// take care of it
			if (((LockableObservableListWrapper)Items).IsLocked)
				return;

			if (DeferSelection(SelectedIndex))
				return;

			if (!TryApplyPendingSelectedIndex(forceClamp: false))
			{
				int index = GetSelectedIndex();
				ClampSelectedIndex(index);
			}

			Handler?.UpdateValue(nameof(IPicker.Items));
		}

		static void OnItemsSourceChanged(BindableObject bindable, object oldValue, object newValue)
		{
			((Picker)bindable).OnItemsSourceChanged((IList)oldValue, (IList)newValue);
		}

		void OnItemsSourceChanged(IList oldValue, IList newValue)
		{
			if (ReferenceEquals(oldValue, _subscribedItemsSourceCollection))
			{
				UnsubscribeFromItemsSourceCollection();
			}

			// Always subscribe — OnHandlerChanged will unsubscribe when Handler is detached
			SubscribeToItemsSourceCollection(newValue as INotifyCollectionChanged);

			if (newValue != null)
			{
				((LockableObservableListWrapper)Items).IsLocked = true;
				ResetItems();
			}
			else
			{
				// Unlock, then clear, so OnItemsCollectionChanged executes
				((LockableObservableListWrapper)Items).IsLocked = false;
				((LockableObservableListWrapper)Items).InternalClear();
			}
		}

		readonly Queue<Action> _pendingIsOpenActions = new Queue<Action>();
		INotifyCollectionChanged _subscribedItemsSourceCollection;
		readonly WeakNotifyCollectionChangedProxy _itemsSourceCollectionChangedProxy = new();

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
			TrackWeakEventProxy(_itemsSourceCollectionChangedProxy);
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
			switch (e.Action)
			{
				case NotifyCollectionChangedAction.Add:
					AddItems(e);
					break;
				case NotifyCollectionChangedAction.Remove:
					RemoveItems(e);
					break;
				default: //Move, Replace, Reset
					ResyncItemsAndReconcileSelection();
					break;
			}

			Handler?.UpdateValue(nameof(IPicker.Items));
		}

		void AddItems(NotifyCollectionChangedEventArgs e)
		{
			int insertIndex = e.NewStartingIndex < 0 ? Items.Count : e.NewStartingIndex;
			int index = insertIndex;

			foreach (object newItem in e.NewItems)
				((LockableObservableListWrapper)Items).InternalInsert(index++, GetDisplayMember(newItem));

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

		void ResyncItemsAndReconcileSelection()
		{
			if (ItemsSource == null)
				return;

			((LockableObservableListWrapper)Items).InternalClear();

			foreach (object item in ItemsSource)
				((LockableObservableListWrapper)Items).InternalAdd(GetDisplayMember(item));

			Handler?.UpdateValue(nameof(IPicker.Items));

			if (SelectedItem is not null)
			{
				ClampSelectedIndex(ItemsSource.IndexOf(SelectedItem));
			}
			else
			{
				ClampSelectedIndex(SelectedIndex);
			}
		}

		int GetSelectedIndex()
		{
			if (SelectedItem is null)
				return SelectedIndex;

			int newIndex = ItemsSource?.IndexOf(SelectedItem) ?? Items?.IndexOf(SelectedItem) ?? -1;

			return newIndex >= 0 ? newIndex : SelectedIndex;
		}

		void ResetItems()
		{
			if (ItemsSource == null)
				return;

			var items = (LockableObservableListWrapper)Items;
			items.InternalClear();

			if (ItemsSource is object[] array)
			{
				foreach (var item in array)
					items.InternalAdd(GetDisplayMember(item));
			}
			else
			{
				foreach (object item in ItemsSource)
					items.InternalAdd(GetDisplayMember(item));
			}

			Handler?.UpdateValue(nameof(IPicker.Items));

			if (DeferSelection(SelectedIndex))
				return;

			if (!TryApplyPendingSelectedIndex(forceClamp: true))
			{
				var index = SelectedIndex;

				// SelectedItem can be set before ItemsSource (e.g. because of the XAML attribute order),
				// when it can't be found yet; select it now that the items are loaded
				if (index < 0 && SelectedItem is not null)
				{
					// Attaching the handler can reset an empty source before the saved item arrives.
					// Clamping -1 would write null back through a TwoWay binding.
					if (Items.Count == 0)
						return;

					index = ItemsSource.IndexOf(SelectedItem);
				}

				ClampSelectedIndex(index);
			}
		}

		static void OnSelectedIndexChanged(object bindable, int oldValue, int newValue)
		{
			var picker = (Picker)bindable;
			if (picker._reconcilingSelection || picker.DeferSelection((int)oldValue))
				return;

			picker.UpdateSelectedItem(picker.SelectedIndex);

			if (!picker._suppressSelectedIndexChanged)
				picker.SelectedIndexChanged?.Invoke(bindable, EventArgs.Empty);
		}

		static void OnSelectedItemChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var picker = (Picker)bindable;
			if (picker.DeferSelection(picker.SelectedIndex))
				return;

			picker.UpdateSelectedIndex(newValue);
		}

		// While the bindings move to a new BindingContext, ItemsSource and the selection come from different contexts.
		// Matching them then writes a wrong selection through the TwoWay bindings into one of the two (#41308).
		bool DeferSelection(int selectedIndex)
		{
			if (!IsApplyingBindingContext)
				return false;

			if (!_selectionNeedsReconciling)
			{
				_selectionNeedsReconciling = true;
				_selectedIndexBeforeReconciling = selectedIndex;
			}

			return true;
		}

		private protected override void OnBindingContextApplied()
		{
			_keepPendingSelectedIndex = false;

			if (!_selectionNeedsReconciling)
				return;

			_selectionNeedsReconciling = false;

			var selectedItem = SelectedItem;
			var selectsByItem = GetIsBound(SelectedItemProperty) && (selectedItem is not null || !GetIsBound(SelectedIndexProperty));

			if (selectsByItem)
			{
				ClearPendingSelectedIndex();

				var index = selectedItem is null ? -1 : ItemsSource?.IndexOf(selectedItem) ?? Items.IndexOf(selectedItem);
				SetReconciledSelectedIndex(index);

				// Without items yet, the selected item stays: it is matched when they come. An item that is not in the
				// items is cleared only when another one was selected, as when it is set later.
				if (index < 0 && Items.Count > 0 && _selectedIndexBeforeReconciling >= 0)
					UpdateSelectedItem(-1);
			}
			else
			{
				if (TryApplyPendingSelectedIndex(forceClamp: true))
					return;

				var waitingIndex = _hasPendingSelectedIndex ? _pendingSelectedIndex : GetIsBound(SelectedIndexProperty) ? SelectedIndex : -1;
				var index = SelectedIndex.Clamp(-1, Items.Count - 1);
				SetReconciledSelectedIndex(index);
				UpdateSelectedItem(index);

				// Clearing the previous context's selected item also cancels the wait for the items
				if (Items.Count == 0 && waitingIndex >= 0)
					SetPendingSelectedIndex(waitingIndex);
			}

			if (SelectedIndex != _selectedIndexBeforeReconciling && !_suppressSelectedIndexChanged)
				SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
		}

		void SetReconciledSelectedIndex(int selectedIndex)
		{
			_reconcilingSelection = true;
			try
			{
				SetSelectedIndexFromHandler(selectedIndex);
			}
			finally
			{
				_reconcilingSelection = false;
			}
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

		void UpdateSelectedIndex(object selectedItem)
		{
			//FIXME use the specificity of the caller

			ClearPendingSelectedIndex();

			if (selectedItem is null && SelectedIndex == -1 && IsClearButtonVisible)
			{
				return;
			}

			var index = ItemsSource != null ? ItemsSource.IndexOf(selectedItem) : Items.IndexOf(selectedItem);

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

		void SetSelectedIndexFromHandler(int selectedIndex)
		{
			var oldSettingSelectedIndexInternally = _settingSelectedIndexInternally;
			_settingSelectedIndexInternally = true;
			try
			{
				SetValue(SelectedIndexProperty, Int32Boxes.Box(selectedIndex), SetterSpecificity.FromHandler);
			}
			finally
			{
				_settingSelectedIndexInternally = oldSettingSelectedIndexInternally;
			}
		}

		void UpdateSelectedItem(int index)
		{
			//FIXME use the specificity of the caller

			if (index == -1)
			{
				SetValue(SelectedItemProperty, null, SetterSpecificity.FromHandler);
				return;
			}

			if (ItemsSource != null)
			{
				var item = index < ItemsSource.Count ? ItemsSource[index] : null;
				SetValue(SelectedItemProperty, item, SetterSpecificity.FromHandler);
				return;
			}

			SetValue(SelectedItemProperty, Items[index], SetterSpecificity.FromHandler);
		}

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, Picker> On<T>() where T : IConfigPlatform
		{
			return (_platformConfigurationRegistry ??= new PlatformConfigurationRegistry<Picker>(this)).On<T>();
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

		int IPickerSelectionMapping.SelectedIndexMappingVersion => _selectedIndexMappingVersion;

		private protected override void UpdateHandlerValue(string property, bool valueChanged)
		{
			if (valueChanged && property == nameof(SelectedIndex) && Handler is not null)
				_selectedIndexMappingVersion++;

			base.UpdateHandlerValue(property, valueChanged);
		}

		int IPicker.SelectedIndex
		{
			get => SelectedIndex;
			set => SetSelectedIndexFromHandler(value);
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
