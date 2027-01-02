#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Represents a flyout menu item in a <see cref="Shell"/> application.
	/// </summary>
	[EditorBrowsable(EditorBrowsableState.Always)]
	public class FlyoutItem : ShellItem
	{
		/// <summary>The style class for flyout item labels.</summary>
		public const string LabelStyle = "FlyoutItemLabelStyle";
		/// <summary>The style class for flyout item images.</summary>
		public const string ImageStyle = "FlyoutItemImageStyle";
		/// <summary>The style class for flyout item layouts.</summary>
		public const string LayoutStyle = "FlyoutItemLayoutStyle";

		/// <summary>Initializes a new instance of the <see cref="FlyoutItem"/> class.</summary>
		public FlyoutItem()
		{

		}

		/// <summary>Bindable property for attached property <c>IsVisible</c>. This is a bindable property.</summary>
		[BindableProperty<bool>]
		public static readonly new BindableProperty IsVisibleProperty = BaseShellItem.IsVisibleProperty;
		/// <summary>Gets the value of the attached <c>IsVisible</c> property for the specified <paramref name="obj"/>.</summary>
		/// <param name="obj">The object from which to read the property value.</param>
		/// <returns><see langword="true"/> if the object is visible; otherwise, <see langword="false"/>.</returns>
		public static bool GetIsVisible(BindableObject obj) => obj.GetValue((BindableProperty<bool>)IsVisibleProperty);
		/// <summary>Sets the value of the attached <c>IsVisible</c> property on the specified <paramref name="obj"/>.</summary>
		/// <param name="obj">The object on which to set the property value.</param>
		/// <param name="isVisible">The visibility value to set.</param>
		public static void SetIsVisible(BindableObject obj, bool isVisible) => obj.SetValue((BindableProperty<bool>)IsVisibleProperty, isVisible);
	}

	/// <summary>
	/// Represents the bottom tab bar in a <see cref="Shell"/> application.
	/// </summary>
	[EditorBrowsable(EditorBrowsableState.Always)]
	public class TabBar : ShellItem
	{
		/// <summary>Initializes a new instance of the <see cref="TabBar"/> class.</summary>
		public TabBar()
		{
		}
	}


	/// <summary>
	/// Represents a top-level navigation item in a <see cref="Shell"/>. Contains one or more <see cref="ShellSection"/> items.
	/// </summary>
	[ContentProperty(nameof(Items))]
	[EditorBrowsable(EditorBrowsableState.Never)]
	[TypeConverter(typeof(ShellItemConverter))]
	[DebuggerTypeProxy(typeof(ShellItemDebugView))]
#if IOS || MACCATALYST
	[ShellItemHandler]
#elif ANDROID || WINDOWS || TIZEN
	[ElementHandler<Handlers.ShellItemHandler>]
#endif
	public class ShellItem : ShellGroupItem, IShellItemController, IElementConfiguration<ShellItem>, IPropertyPropagationController, IVisualTreeElement
	{
#if IOS || MACCATALYST
		/// <summary>
		/// Declares the Apple ShellItemHandler only when the <c>UseiOSShellHandler</c> feature switch is enabled. Otherwise the
		/// compatibility Shell renderer manages items itself, and the handler is trimmed.
		/// </summary>
		internal sealed class ShellItemHandlerAttribute : ElementHandlerAttribute
		{
			[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
			public override Type GetHandlerType() =>
				RuntimeFeature.IsiOSShellHandlerEnabled ? typeof(Handlers.ShellItemHandler) : null;
		}
#endif

		#region PropertyKeys

		static readonly BindablePropertyKey ItemsPropertyKey = BindableProperty<ShellSectionCollection>.CreateReadOnlyCompatible(nameof(Items), typeof(ShellItem), null,
				defaultValueCreator: bo => new ShellSectionCollection { Inner = new ElementCollection<ShellSection>(((ShellItem)bo).DeclaredChildren) });

		#endregion PropertyKeys

		#region IShellItemController

		IShellItemController ShellItemController => this;

		bool IShellItemController.ProposeSection(ShellSection shellSection, bool setValue)
		{
			var controller = (IShellController)Parent;

			if (controller == null)
				return false;

			bool accept = controller.ProposeNavigation(ShellNavigationSource.ShellSectionChanged,
				this,
				shellSection,
				shellSection?.CurrentItem,
				shellSection?.Stack,
				true
			);

			if (accept && setValue)
				SetValueFromRenderer(CurrentItemProperty, shellSection);

			return accept;
		}

		internal bool ProposeTabReselection(ShellSection shellSection, bool manageSinglePagePop = false)
		{
			if (shellSection is null || Parent is not Shell shell)
				return false;

			var proposedContent = shellSection.CurrentItem;
			if (!shell.NavigationManager.ProposeTabReselection(this, shellSection, out var proposal) ||
				!ReferenceEquals(Parent, shell))
			{
				return false;
			}

			if (proposal is not { NavigationDelayedOrCancelled: false })
				return true;

			// UIKit can only pop the currently selected stack. Replay the approved target
			// if application code changed the selection, or if UIKit cannot distinguish
			// a one-page reselection from an ordinary Back.
			if (!ReferenceEquals(shell.CurrentItem, this) ||
				!ReferenceEquals(CurrentItem, shellSection) ||
				!ReferenceEquals(shellSection.CurrentItem, proposedContent) ||
				(manageSinglePagePop && shellSection.Stack.Count == 2 && RuntimeFeature.IsAppleShellTabReselectionPopToRootEnabled))
			{
				NavigateToTabReselectionTarget(shell, proposal).FireAndForget(shell.Handler);
				return false;
			}

			return true;
		}

		internal Task SendTabReselectedAsync(ShellSection shellSection)
		{
			if (!RuntimeFeature.IsShellTabReselectionEnabled || shellSection is null || Parent is not Shell shell)
				return Task.CompletedTask;

			var proposedContent = shellSection.CurrentItem;
			if (shell.NavigationManager.ProposeTabReselection(this, shellSection, out var proposal) &&
				proposal is { NavigationDelayedOrCancelled: false } &&
				ReferenceEquals(Parent, shell) &&
				(!ReferenceEquals(shell.CurrentItem, this) || !ReferenceEquals(CurrentItem, shellSection) ||
					!ReferenceEquals(shellSection.CurrentItem, proposedContent) ||
					shellSection.Stack.Count > 1 || shellSection.Navigation.ModalStack.Count > 0))
			{
				return NavigateToTabReselectionTarget(shell, proposal);
			}

			return Task.CompletedTask;
		}

		static Task NavigateToTabReselectionTarget(Shell shell, ShellNavigatingEventArgs proposal) =>
			shell.NavigationManager.GoToAsync(new ShellNavigationParameters
			{
				Animated = proposal.Animate,
				TargetState = proposal.Target,
				DeferredArgs = proposal,
				PopAllPagesNotSpecifiedOnTargetState = true
			});

		// we want the list returned from here to remain point in time accurate
		ReadOnlyCollection<ShellSection> IShellItemController.GetItems() => ((ShellSectionCollection)Items).VisibleItemsReadOnly;

		event NotifyCollectionChangedEventHandler IShellItemController.ItemsCollectionChanged
		{
			add { ((ShellSectionCollection)Items).VisibleItemsChanged += value; }
			remove { ((ShellSectionCollection)Items).VisibleItemsChanged -= value; }
		}

		bool IShellItemController.ShowTabs
		{
			get
			{
				Shell shell = Parent as Shell;
				if (shell == null)
					return true;

				var displayedPage = shell.GetCurrentShellPage();

				bool defaultShowTabs = true;

#if WINDOWS
				// Windows supports nested tabs so we want the tabs to display
				// if the current shell section has multiple contents
				if (ShellItemController.GetItems().Count > 1 ||
					(CurrentItem as IShellSectionController)?.GetItems()?.Count > 1)
				{
					defaultShowTabs = true;
				}
				else
				{
					defaultShowTabs = false;
				}
#else

				if (ShellItemController.GetItems().Count <= 1)
					defaultShowTabs = false;
#endif

				// Get the ShellContent for the current tab
				var shellContent = CurrentItem?.CurrentItem;
				Element currentPage = displayedPage;

				var property = Shell.TabBarIsVisibleProperty;
				var pageSpecificity = displayedPage?.GetContext(property)?.Values.GetSpecificity();
				var pageOverrides = HasTabBarVisibilityOverride(pageSpecificity);
				if (shellContent is not null && shellContent.IsSet(property) &&
					(!pageOverrides || (shellContent.HasDeferredTabBarVisibility && displayedPage == ((IShellContentController)shellContent).Page)))
				{
					currentPage = shellContent;
				}
				else if (pageSpecificity == SetterSpecificity.ShellTabBarPropagation)
				{
					currentPage = displayedPage.Parent;
				}

				return shell.GetEffectiveValue<bool>(property, () => defaultShowTabs, null, currentPage);
			}
		}

		#endregion IShellItemController

		internal static bool HasTabBarVisibilityOverride(SetterSpecificity? specificity) =>
			specificity.HasValue && specificity.Value != SetterSpecificity.DefaultValue &&
			specificity.Value != SetterSpecificity.ShellTabBarPropagation;

		internal void RefreshTabBarVisibility()
		{
			Handler?.UpdateValue(Shell.TabBarIsVisibleProperty.PropertyName);
			OnPropertyChanged(nameof(IShellItemController.ShowTabs));
		}

		#region IPropertyPropagationController
		void IPropertyPropagationController.PropagatePropertyChanged(string propertyName)
		{
			PropertyPropagationExtensions.PropagatePropertyChanged(propertyName, this, ((IVisualTreeElement)this).GetVisualChildren());
		}
		#endregion

		/// <summary>Bindable property for <see cref="CurrentItem"/>.</summary>
		[BindableProperty<ShellSection>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty CurrentItemProperty =
			BindableProperty<ShellSection>.CreateCompatible(nameof(CurrentItem), typeof(ShellItem), null, BindingMode.TwoWay,
				propertyChanged: OnCurrentItemChanged);


		/// <summary>Bindable property for <see cref="Items"/>.</summary>

		[BindableProperty<ShellSectionCollection>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty ItemsProperty = ItemsPropertyKey.BindableProperty;
		PlatformConfigurationRegistry<ShellItem> _platformConfigurationRegistry;

		/// <summary>Initializes a new instance of the <see cref="ShellItem"/> class.</summary>
		public ShellItem()
		{
			((ShellElementCollection)Items).VisibleItemsChangedInternal += (_, args) =>
			{
				if (args.OldItems != null)
				{
					foreach (Element item in args.OldItems)
					{
						OnVisibleChildRemoved(item);
					}
				}

				if (args.NewItems != null)
				{
					foreach (Element item in args.NewItems)
					{
						OnVisibleChildAdded(item);
					}
				}

				SendStructureChanged();
			};

			(Items as INotifyCollectionChanged).CollectionChanged += ItemsCollectionChanged;
		}

		/// <summary>Gets or sets the currently selected <see cref="ShellSection"/>. This is a bindable property.</summary>
		public ShellSection CurrentItem
		{
			get { return GetValue((BindableProperty<ShellSection>)CurrentItemProperty); }
			set { SetValue((BindableProperty<ShellSection>)CurrentItemProperty, value); }
		}

		/// <summary>Gets the collection of <see cref="ShellSection"/> items. This is a bindable property.</summary>
		public IList<ShellSection> Items => (IList<ShellSection>)GetValue(ItemsProperty);
		internal override ShellElementCollection ShellElementCollection => (ShellElementCollection)Items;

		internal bool IsVisibleItem => Parent is Shell shell && shell?.CurrentItem == this;

		internal void SendStructureChanged()
		{
			if (Parent is Shell shell)
			{
				if (IsVisibleItem)
					shell.SendStructureChanged();

				shell.SendFlyoutItemsChanged();
			}
		}

		internal static ShellItem CreateFromShellSection(ShellSection shellSection)
		{
			if (shellSection.Parent != null)
			{
				var current = (ShellItem)shellSection.Parent;

				if (current.Items.Contains(shellSection))
					current.CurrentItem = shellSection;

				return current;
			}

			ShellItem result = null;

			if (shellSection is Tab)
				result = new TabBar();
			else
				result = new ShellItem();

			result.Route = Routing.GenerateImplicitRoute(shellSection.Route);

			result.Items.Add(shellSection);
			result.SetBinding(TitleProperty, static (ShellSection section) => section.Title, BindingMode.OneWay, source: shellSection);
			result.SetBinding(IconProperty, static (ShellSection section) => section.Icon, BindingMode.OneWay, source: shellSection);
			result.SetBinding(FlyoutDisplayOptionsProperty, static (ShellSection section) => section.FlyoutDisplayOptions, BindingMode.OneTime, source: shellSection);
			result.SetBinding(FlyoutIconProperty, static (ShellSection section) => section.FlyoutIcon, BindingMode.OneWay, source: shellSection);

			return result;
		}

		public static implicit operator ShellItem(ShellSection shellSection)
		{
			return CreateFromShellSection(shellSection);
		}

		public static implicit operator ShellItem(ShellContent shellContent) => (ShellSection)shellContent;

		public static implicit operator ShellItem(TemplatedPage page) => (ShellSection)(ShellContent)page;

		[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(MenuShellItem))]
		public static implicit operator ShellItem(MenuItem menuItem) => new MenuShellItem(menuItem);

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, ShellItem> On<T>() where T : IConfigPlatform
		{
			return (_platformConfigurationRegistry ??= new PlatformConfigurationRegistry<ShellItem>(this)).On<T>();
		}

		protected override void OnChildAdded(Element child)
		{
			base.OnChildAdded(child);
			OnVisibleChildAdded(child);
		}

		protected override void OnChildRemoved(Element child, int oldLogicalIndex)
		{
			base.OnChildRemoved(child, oldLogicalIndex);
			OnVisibleChildRemoved(child);
		}

		void OnVisibleChildAdded(Element child)
		{
			if (CurrentItem == null && ((IShellItemController)this).GetItems().Contains(child))
				SetValueFromRenderer(CurrentItemProperty, child);
		}

		void OnVisibleChildRemoved(Element child)
		{
			if (CurrentItem == child)
			{
				if (ShellItemController.GetItems().Count == 0)
				{
					// This also drops the value set by the handler
					ClearValue(CurrentItemProperty);
				}
				else
				{
					SetValueFromRenderer(CurrentItemProperty, ShellItemController.GetItems()[0]);
				}
			}
		}

		static void OnCurrentItemChanged(BindableObject bindable, object oldValue, object newValue)
		{
			if (oldValue is BaseShellItem oldShellItem)
				oldShellItem.SendDisappearing();

			var shellItem = (ShellItem)bindable;

			if (newValue == null)
				return;

			if (shellItem.Parent is Shell)
			{
				if (newValue is BaseShellItem newShellItem)
					newShellItem.SendAppearing();
			}

			if (shellItem.Parent is IShellController shell && shellItem.IsVisibleItem)
			{
				shell.UpdateCurrentState(ShellNavigationSource.ShellSectionChanged);
			}

			//For TabBarItems itemchanged will fall in ShellItem class , we need to set the QueryAttributesProperty here
			ShellContent currentShellContent = shellItem.CurrentItem?.CurrentItem;
			var existing = (ShellRouteParameters)currentShellContent?.GetValue(ShellContent.QueryAttributesProperty);
			if (oldValue is not null && newValue is not null && existing is null)
			{
				currentShellContent?.SetValue((BindableProperty<ShellRouteParameters>)ShellContent.QueryAttributesProperty, new ShellRouteParameters());
			}
			currentShellContent?.ApplyQueryAttributesFromSelection();

			shellItem.SendStructureChanged();

			if (shellItem.IsVisibleItem)
				((IShellController)shellItem?.Parent)?.AppearanceChanged(shellItem, false);
		}

		void ItemsCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			if (e.NewItems != null)
			{
				foreach (Element element in e.NewItems)
					OnChildAdded(element);
			}

			if (e.OldItems != null)
			{
				for (var i = 0; i < e.OldItems.Count; i++)
				{
					var element = (Element)e.OldItems[i];
					OnChildRemoved(element, e.OldStartingIndex + i);
				}
			}
		}

		internal override void SendAppearing()
		{
			base.SendAppearing();
			if (CurrentItem != null && Parent is Shell shell && shell.CurrentItem == this)
			{
				CurrentItem.SendAppearing();
			}
		}

		internal override void SendDisappearing()
		{
			base.SendDisappearing();
			CurrentItem?.SendDisappearing();
		}

		protected override void OnParentSet()
		{
			base.OnParentSet();
			if (this.IsVisibleItem && CurrentItem != null)
				((IShellController)Parent)?.AppearanceChanged(CurrentItem, false);
		}
#nullable enable
		private sealed class ShellItemConverter : TypeConverter
		{
			public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
				=> sourceType == typeof(ShellSection)
					|| sourceType == typeof(ShellContent)
					|| sourceType == typeof(TemplatedPage)
					|| sourceType == typeof(MenuItem);

			public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
				=> false;

			public override object? ConvertFrom(ITypeDescriptorContext? context, System.Globalization.CultureInfo? culture, object value)
				=> value switch
				{
					ShellSection shellSection => (ShellItem)shellSection,
					ShellContent shellContent => (ShellItem)shellContent,
					TemplatedPage page => (ShellItem)page,
					MenuItem menuItem => (ShellItem)menuItem,
					_ => throw new NotSupportedException(),
				};

			public override object? ConvertTo(ITypeDescriptorContext? context, System.Globalization.CultureInfo? culture, object? value, Type destinationType)
				=> throw new NotSupportedException();
		}
#nullable disable
		/// <summary>
		/// Provides a debug view for the <see cref="ShellItem"/> class.
		/// </summary>
		/// <param name="shellItem">The <see cref="ShellItem"/> instance to debug.</param>
		private sealed class ShellItemDebugView(ShellItem shellItem) : BaseShellItemDebugView(shellItem)
		{
			public ShellSection CurrentItem => shellItem.CurrentItem;

			public IList<ShellSection> Items => shellItem.Items;

			public Window Window => shellItem.Window;
		}
	}
}
