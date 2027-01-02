#nullable disable
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	/// <summary>Provides the base class for all Microsoft.Maui.Controls hierarchal elements.
	/// This class contains all the methods and properties required to represent an element in the Microsoft.Maui.Controls hierarchy.
	/// </summary>
	/// <remarks>
	///		<para>Important categories of visual elements are noted in the following table:</para>
	///		<list type = "table" >
	///			<listheader>
	///				<term > Class </term >
	///				<description > Description </description >
	///			</listheader >
	///			<item>
	///				<term><see cref="VisualElement" /></term>
	///				<description>An <see cref="Element" /> that occupies an area on the screen, has a visual appearance, and can obtain touch input.</description>
	///			</item>
	///			<item>
	///				<term><see cref = "Cell"/></term>
	///				<description> Cells are elements meant to be added to <see cref="ListView"/> or <see cref="TableView"/>.</description>
	///			</item>
	///			<item>
	///				<term><see cref = "Page"/>
	///				</term>
	///				<description> A <see cref= "VisualElement"/> that occupies most or all of the screen and contains a single child.</description>
	///			</item>
	///			<item>
	///			<term><see cref = "Layout"/></term>
	///			<description><see cref= "Layout"/> have a single child of type <see cref="View" />, while subclasses of <see cref = "Layout"/> have a collection of multiple children views, including other layouts.</description>
	///			</item>
	///			<item>
	///				<term> Controls and specialized <see cref="View" /></term>
	///				<description>The lower part of the diagram shows the Microsoft.Maui.Controls classes for universally-available controls, such as <see cref = "Button"/> and <see cref="TableView"/>.</description>
	///			</item>
	///		</list>
	///</remarks>
	public abstract partial class Element : BindableObject, IElementDefinition, INameScope, IElementController, IVisualTreeElement, Maui.IElement, IEffectControlProvider, IToolTipElement, IContextFlyoutElement, IControlsElement, IHandlerDisconnectPolicies
	{
		internal static readonly ReadOnlyCollection<Element> EmptyChildren = new ReadOnlyCollection<Element>(Array.Empty<Element>());

		static readonly object s_resourceNotFoundSentinel = new();

		/// <summary>Bindable property for <see cref="AutomationId"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty AutomationIdProperty = BindableProperty<string>.CreateCompatible(nameof(AutomationId), typeof(Element), null);

		/// <summary>Bindable property for <see cref="ClassId"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty ClassIdProperty = BindableProperty<string>.CreateCompatible(nameof(ClassId), typeof(Element), null);

		IList<BindableObject> _bindableResources;

		// Store child elements directly alongside callbacks, without a delegate per child.
		List<(object Listener, bool IncludeRemovals, bool ResourceScopeAware)> _changeHandlers;

		/// <summary>Style setters on this element that follow the app theme with constant values.</summary>
		internal AppThemeSetterValues AppThemeSetterValues { get; set; }

		DynamicResourceRegistrations _dynamicResources;

		IEffectControlProvider _effectControlProvider;

		TrackableCollection<Effect> _effects;

		Guid? _id;

		WeakReference<Element> _parentOverride;

		WeakEventProxyFinalizer _weakEventProxyFinalizer;

		/// <summary>Unsubscribes <paramref name="proxy"/> from its source once this element has been collected.</summary>
		/// <remarks>Call before subscribing the proxy. Tracking the same proxy again has no effect.</remarks>
		internal void TrackWeakEventProxy(IWeakEventProxy proxy)
			=> WeakEventProxyFinalizer.Track(ref _weakEventProxyFinalizer, proxy);

		/// <summary>Stops tracking a proxy that this element discarded.</summary>
		private protected void UntrackWeakEventProxy(IWeakEventProxy proxy)
			=> WeakEventProxyFinalizer.Untrack(_weakEventProxyFinalizer, proxy);

		string _styleId;

		IReadOnlyList<Element> _logicalChildrenReadonly;

		IList<Element> _internalChildren;

		/// <summary>Gets or sets a value that allows the automation framework to find and interact with this element.</summary>
		/// <value>A value that the automation framework can use to find and interact with this element.</value>
		/// <remarks>This value may only be set once on an element.</remarks>
		public string AutomationId
		{
			get { return GetValue((BindableProperty<string>)AutomationIdProperty); }
			set
			{
				if (AutomationId != null)
					throw new InvalidOperationException($"{nameof(AutomationId)} may only be set one time.");

				SetValue((BindableProperty<string>)AutomationIdProperty, value);
			}
		}

		/// <summary>Gets or sets a value used to identify a collection of semantically similar elements.</summary>
		/// <value>A string that represents the collection the element belongs to.</value>
		/// <remarks>Use the class id property to collect together elements into semantically similar groups for identification in UI testing and in theme engines.</remarks>
		public string ClassId
		{
			get => GetValue((BindableProperty<string>)ClassIdProperty);
			set => SetValue((BindableProperty<string>)ClassIdProperty, value);
		}

		/// <summary>Gets or sets the styles and properties that will be applied to the element during runtime.</summary>
		/// <value>A collection containing the different <see cref="Effect"/> to be applied to the element.</value>
		public IList<Effect> Effects
		{
			get
			{
				if (_effects == null)
				{
					_effects = new TrackableCollection<Effect>();
					_effects.CollectionChanged += EffectsOnCollectionChanged;
					_effects.Clearing += EffectsOnClearing;
				}
				return _effects;
			}
		}

		/// <summary>Gets a value that can be used to uniquely identify an element throughout the run of your application.</summary>
		/// <value>A <see cref="Guid"/> uniquely identifying the element.</value>
		/// <remarks>This value is generated at runtime and is not stable across different runs.</remarks>
		/// <seealso cref="StyleId"/>
		public Guid Id
		{
			get
			{
				if (!_id.HasValue)
					_id = Guid.NewGuid();
				return _id.Value;
			}
		}

		/// <summary>Gets or sets a user defined value to uniquely identify the element.</summary>
		/// <value>A string uniquely identifying the element.</value>
		/// <remarks>Use the <see cref="StyleId"/> property to identify individual elements in your application for identification in UI testing and in theme engines.</remarks>
		public string StyleId
		{
			get { return _styleId; }
			set
			{
				if (_styleId == value)
					return;

				OnPropertyChanging();
				_styleId = value;
				OnPropertyChanged();
			}
		}

		// Leaving this internal for now.
		// If users want to add/remove from this they can use
		// AddLogicalChildren and RemoveLogicalChildren on the respective control
		// if available.
		//
		// Ultimately I don't think we'll need these to be virtual but some controls (layout)
		// are going to take a more focused effort so I'd rather just do that in a
		// separate PR. I don't think there's ever a scenario where a subclass needs
		// to replace the backing store.
		// If everyone just uses AddLogicalChildren and RemoveLogicalChildren
		// and then overrides OnChildAdded/OnChildRemoved
		// that should be sufficient
		internal IReadOnlyList<Element> LogicalChildrenInternal
		{
			get
			{
				if (_logicalChildrenReadonly is null)
				{
					// Leaf elements never get a children list; don't allocate one just to read it.
					var store = LogicalChildrenInternalBackingStore;
					if (store is null)
						return EmptyChildren;

					_logicalChildrenReadonly = new ReadOnlyCollection<Element>(store);
				}

				return _logicalChildrenReadonly;
			}
		}

		/// <summary>
		/// The mutable logical children store. The base implementation returns <see langword="null"/>
		/// until the first child is added; overrides may return a store that always exists.
		/// </summary>
		private protected virtual IList<Element> LogicalChildrenInternalBackingStore => _internalChildren;

		/// <summary>
		/// Like <see cref="LogicalChildrenInternal"/>, but always returns a live view that reflects later
		/// additions. Use it for collections handed out to callers that may hold on to them.
		/// </summary>
		internal IReadOnlyList<Element> LiveLogicalChildrenInternal
		{
			get
			{
				GetOrCreateLogicalChildrenBackingStore();
				return LogicalChildrenInternal;
			}
		}

		IList<Element> GetOrCreateLogicalChildrenBackingStore()
			=> LogicalChildrenInternalBackingStore ?? (_internalChildren = new List<Element>());

		[EditorBrowsable(EditorBrowsableState.Never)]
		[Obsolete("Do not use! This is to be removed! Just used by Hot Reload! To be replaced with IVisualTreeElement!")]
		public ReadOnlyCollection<Element> LogicalChildren =>
			new ReadOnlyCollection<Element>(new TemporaryWrapper(LiveLogicalChildrenInternal));

		/// <inheritdoc/>
		IReadOnlyList<Element> IElementController.LogicalChildren => LiveLogicalChildrenInternal;

		internal List<Element> GetLogicalChildrenList(IReadOnlyList<Element> children)
			=> ReferenceEquals(children, _logicalChildrenReadonly) ? LogicalChildrenInternalBackingStore as List<Element> : null;

		/// <summary>
		/// Inserts an <see cref="Element"/> to the logical children at the specified index.
		/// </summary>
		/// <param name="index">The zero-based index at which <see cref="Element"/> should be inserted.</param>
		/// <param name="element">The <see cref="Element"/> to insert into the logical children.</param>
		public void InsertLogicalChild(int index, Element element)
		{
			if (element is null)
			{
				return;
			}

			GetOrCreateLogicalChildrenBackingStore().Insert(index, element);
			OnLogicalChildrenMutated();
			OnChildAdded(element);
		}

		/// <summary>
		/// Adds an <see cref="Element"/> to the logical children.
		/// </summary>
		/// <param name="element">The <see cref="Element"/> to add to the logical children.</param>
		public void AddLogicalChild(Element element)
		{
			if (element is null)
			{
				return;
			}

			GetOrCreateLogicalChildrenBackingStore().Add(element);
			OnLogicalChildrenMutated();
			OnChildAdded(element);
		}

		/// <summary>
		/// Removes the first occurrence of a specific <see cref="Element"/> from the logical children.
		/// </summary>
		/// <param name="element">The <see cref="Element"/> to remove.</param>
		/// <returns>
		///	true if item was successfully removed from the logical children;
		/// otherwise, false. This method also returns false if <see cref="Element"/> is not found.
		///	</returns>
		public bool RemoveLogicalChild(Element element)
		{
			if (element is null)
			{
				return false;
			}

			if (LogicalChildrenInternalBackingStore is null)
				return false;

			var index = LogicalChildrenInternalBackingStore.IndexOf(element);
			if (index < 0)
				return false;

			RemoveLogicalChild(element, index);

			return true;
		}

		/// <summary>
		///  Removes all child <see cref="Element"/>s.
		/// </summary>
		public void ClearLogicalChildren()
		{
			if (LogicalChildrenInternalBackingStore is null)
				return;

			if (LogicalChildrenInternal == EmptyChildren)
				return;

			// Reverse for-loop, so children can be removed while iterating
			for (int i = LogicalChildrenInternalBackingStore.Count - 1; i >= 0; i--)
			{
				RemoveLogicalChild(LogicalChildrenInternalBackingStore[i], i);
			}
		}

		internal bool RemoveLogicalChild(Element element, int index)
		{
			LogicalChildrenInternalBackingStore.Remove(element);
			OnLogicalChildrenMutated();
			OnChildRemoved(element, index);

			return true;
		}

		// Counts changes to logical children on this thread, so that Layout.Clear can detect
		// reentrant changes without a field on every layout.
		[ThreadStatic]
		static int t_logicalChildrenMutations;

		internal static int LogicalChildrenMutations => t_logicalChildrenMutations;

		static void OnLogicalChildrenMutated() => t_logicalChildrenMutations++;

		internal bool Owned { get; set; }

		internal Element ParentOverride
		{
			get
			{
				if (_parentOverride is null)
				{
					return null;
				}
				if (_parentOverride.TryGetTarget(out var parent))
				{
					return parent;
				}
				else
				{
					MauiLogger<Element>.Log(LogLevel.Warning, $"The ParentOverride on {this} has been Garbage Collected. This should never happen. Please log a bug: https://github.com/dotnet/maui");
				}

				return null;
			}
			set
			{
				if (ParentOverride == value)
					return;

				bool emitChange = Parent != value;

				if (emitChange)
				{
					OnPropertyChanging(nameof(Parent));

					if (value != null)
						OnParentChangingCore(Parent, value);
					else
						OnParentChangingCore(Parent, RealParent);
				}

				if (value == null)
					_parentOverride = null;
				else
					_parentOverride = new WeakReference<Element>(value);

				if (emitChange)
				{
					OnPropertyChanged(nameof(Parent));
					OnParentChangedCore();
				}
			}
		}

		WeakReference<Element> _realParent;
		bool _parentIsNonExclusive;
		Element TryGetRealParent(bool logWarningIfParentHasBeenCollected = true)
		{
			var realParent = _realParent;
			if (realParent is null)
			{
				return null;
			}
			if (realParent.TryGetTarget(out var parent))
			{
				return parent;
			}
			else
			{
				// Clear the weak reference since the target has been garbage collected
				// This prevents repeated checks and warnings on subsequent accesses
				_realParent = null;
				if (logWarningIfParentHasBeenCollected)
				{
					MauiLogger<Element>.Log(LogLevel.Warning, $"The RealParent on {this} has been Garbage Collected. This should never happen. Please log a bug: https://github.com/dotnet/maui");
				}
			}

			return null;
		}

		/// <summary>For internal use by .NET MAUI.</summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public Element RealParent
		{
			get => TryGetRealParent();
			private set
			{
				if (value is null)
					_realParent = null;
				else
					_realParent = new WeakReference<Element>(value);
			}
		}

		/// <inheritdoc/>
		void IElementDefinition.AddResourcesChangedListener(Action<object, ResourcesChangedEventArgs> onchanged, bool includeRemovals)
		{
			AddResourcesChangedListener(onchanged, includeRemovals, resourceScopeAware: false);
		}

		/// <summary>Registers a synchronous listener that consumes lazy resource scopes without retaining them.</summary>
		internal void AddResourceScopeChangedListener(Action<object, ResourcesChangedEventArgs> onchanged, bool includeRemovals = false)
			=> AddResourcesChangedListener(onchanged, includeRemovals, resourceScopeAware: true);

		internal void AddTemplateResourcesChangedListener(ElementTemplate template)
			=> AddResourcesChangedListener(template, includeRemovals: true, resourceScopeAware: false);

		void AddResourcesChangedListener(object listener, bool includeRemovals, bool resourceScopeAware)
		{
			_changeHandlers ??= new List<(object, bool, bool)>(2);
			_changeHandlers.Add((listener, includeRemovals, resourceScopeAware));
		}

		/// <summary>Gets or sets the parent <see cref="Element"/> of this element.</summary>
		/// <value>The <see cref="Element"/> which should be the parent of this element.</value>
		/// <remarks>Most application authors will not need to set the parent element by hand.</remarks>
		public Element Parent
		{
			get { return ParentOverride ?? RealParent; }
			set => SetParent(value);
		}

		// A collection can claim an element already attached to the same parent for inheritance.
		Element IElementDefinition.Parent
		{
			get => Parent;
			set => SetParent(value, promoteToExclusive: true);
		}

		internal void SetParent(Element value, bool isNonExclusive = false, bool promoteToExclusive = false)
		{
			Element realParent = TryGetRealParent(false);

			if (realParent == value)
			{
				if (value != null && promoteToExclusive)
					_parentIsNonExclusive = false;
				return;
			}

			var newLayout = value as Layout;
			var zIndexChild = newLayout is not null && !ReferenceEquals(ParentOverride, newLayout) ? this as VisualElement : null;
			var oldZIndex = zIndexChild?.ZIndex ?? 0;
			OnPropertyChanging(nameof(Parent));

			if (_parentOverride == null)
			{
				OnParentChangingCore(Parent, value);
			}

			if (zIndexChild is not null)
			{
				// Nested parenting may already have reported part of the change to the layout.
				if (ReferenceEquals(RealParent, newLayout))
					newLayout.RecountChildrenWithZIndex();
				else
					newLayout.OnChildZIndexChanged(zIndexChild, oldZIndex, zIndexChild.ZIndex);
			}

			if (realParent is Element element)
			{
				element.RemoveResourcesChangedListener(this);

				if (value != null && !_parentIsNonExclusive && (element is Layout || element is IControlTemplated))
				{
					MauiLogger<Element>.Log(LogLevel.Warning, $"{this} is already a child of {element}. Remove {this} from {element} before adding to {value}.");
				}
			}

			// A child removed during a deferral still has a listener entry, which must be removed
			// before the child is added back or it would be listed twice.
			if (value is not null && ReferenceEquals(t_deferringListenerRemovals, value))
				value.EndDeferringResourcesChangedListenerRemovals();

			RealParent = value;
			_parentIsNonExclusive = value != null && isNonExclusive;
			if (RealParent != null)
			{
				if (RealParent.HasResourceScope())
					OnParentResourceScopeChanged(ResourceScopeChangedEventArgs.Create(RealParent, _resourceKeyResolver ??= ResolveResourceKey));
				RealParent.AddResourcesChangedListener(this, includeRemovals: true, resourceScopeAware: true);
			}

			object context = value?.BindingContext;
			if (value != null)
			{
				value.SetChildInheritedBindingContext(this, context);
			}
			else
			{
				SetInheritedBindingContext(this, null);
			}

			OnParentSet();

			if (_parentOverride == null)
			{
				OnParentChangedCore();
			}

			OnPropertyChanged(nameof(Parent));
		}

		internal bool IsTemplateRoot { get; set; }

		/// <inheritdoc/>
		void IElementDefinition.RemoveResourcesChangedListener(Action<object, ResourcesChangedEventArgs> onchanged)
			=> RemoveResourcesChangedListener(onchanged);

		internal void RemoveTemplateResourcesChangedListener(ElementTemplate template)
			=> RemoveResourcesChangedListener(template);

		void RemoveResourcesChangedListener(object listener)
		{
			if (_changeHandlers == null)
				return;

			if (listener is Element child)
			{
				// While this element defers removals, the entry is left in place: the removed child
				// no longer has this element as its real parent, which is how it is skipped and
				// later removed (see EndDeferringResourcesChangedListenerRemovals).
				if (ReferenceEquals(t_deferringListenerRemovals, this))
				{
					if (ReferenceEquals(child.TryGetRealParent(false), this))
						t_deferredListenerRemovalCount++;
					return;
				}

				// SetParent adds an element to its real parent's listeners only after removing it
				// from the previous real parent, so an element is listed at most once. Searching
				// from both ends therefore removes the same entry as a forward search, and children
				// removed from either end of a layout are found in constant time.
				for (int lo = 0, hi = _changeHandlers.Count - 1; lo <= hi; lo++, hi--)
				{
					if (ReferenceEquals(_changeHandlers[hi].Listener, listener))
					{
						_changeHandlers.RemoveAt(hi);
						return;
					}

					if (ReferenceEquals(_changeHandlers[lo].Listener, listener))
					{
						_changeHandlers.RemoveAt(lo);
						return;
					}
				}

				return;
			}

			for (var i = 0; i < _changeHandlers.Count; i++)
			{
				if (listener is ElementTemplate
					? !ReferenceEquals(_changeHandlers[i].Listener, listener)
					: !Equals(_changeHandlers[i].Listener, listener))
					continue;
				_changeHandlers.RemoveAt(i);
				break;
			}
		}

		// The element whose removals of element listeners are deferred on this thread, if any, and
		// how many have been deferred. Static rather than per instance so that elements carry no
		// extra state for this.
		[ThreadStatic]
		static Element t_deferringListenerRemovals;

		[ThreadStatic]
		static int t_deferredListenerRemovalCount;

		bool HasResourcesChangedListeners
			=> _changeHandlers is { Count: > 0 } handlers
				&& (!ReferenceEquals(t_deferringListenerRemovals, this) || handlers.Count > t_deferredListenerRemovalCount);

		/// <summary>
		/// Removing a child's listener searches the listeners and shifts every listener after it.
		/// While a layout removes many children at once, those removals are deferred instead:
		/// listeners of elements whose real parent is no longer this element are skipped, and
		/// <see cref="EndDeferringResourcesChangedListenerRemovals"/> removes them in a single pass
		/// that keeps the order of the others. Returns <see langword="false"/> when removals cannot
		/// be deferred, in which case the caller must not call the end method.
		/// </summary>
		internal bool TryBeginDeferringResourcesChangedListenerRemovals()
		{
			if (t_deferringListenerRemovals is not null)
				return false;

			if (_changeHandlers is not null)
			{
				// Only listeners removed during the deferral may be stale, or they would be dropped too.
				foreach (var (listener, _, _) in _changeHandlers)
				{
					if (listener is Element element && !ReferenceEquals(element.TryGetRealParent(false), this))
						return false;
				}
			}

			t_deferringListenerRemovals = this;
			t_deferredListenerRemovalCount = 0;
			return true;
		}

		internal void EndDeferringResourcesChangedListenerRemovals()
		{
			if (!ReferenceEquals(t_deferringListenerRemovals, this))
				return;

			var removed = t_deferredListenerRemovalCount;
			t_deferringListenerRemovals = null;
			t_deferredListenerRemovalCount = 0;

			if (removed == 0 || _changeHandlers is not { } handlers)
				return;

			int kept = 0;
			for (int i = 0; i < handlers.Count; i++)
			{
				var handler = handlers[i];
				if (handler.Listener is Element element && !ReferenceEquals(element.TryGetRealParent(false), this))
					continue;
				handlers[kept++] = handler;
			}

			handlers.RemoveRange(kept, handlers.Count - kept);
		}

		/// <summary>For internal use by .NET MAUI.</summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public IEffectControlProvider EffectControlProvider
		{
			get { return _effectControlProvider; }
			set
			{
				if (_effectControlProvider == value)
					return;
				if (_effectControlProvider != null && _effects != null)
				{
					for (int i = 0; i < _effects.Count; i++)
						_effects[i]?.SendDetached();
				}
				_effectControlProvider = value;
				if (_effectControlProvider != null && _effects != null)
				{
					for (int i = 0; i < _effects.Count; i++)
					{
						Effect effect = _effects[i];
						if (effect != null)
							AttachEffect(effect);
					}
				}
			}
		}

		/// <summary>For internal use by .NET MAUI.</summary>
		void IElementController.SetValueFromRenderer(BindableProperty property, object value) => SetValueFromRenderer(property, value);

		/// <summary>For internal use by .NET MAUI.</summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SetValueFromRenderer(BindableProperty property, object value)
		{
			SetValue(property, value, specificity: SetterSpecificity.FromHandler);
		}

		/// <summary>For internal use by .NET MAUI.</summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SetValueFromRenderer(BindablePropertyKey property, object value)
		{
			SetValue(property, value, specificity: SetterSpecificity.FromHandler);
		}

		/// <summary>For internal use by .NET MAUI.</summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public bool EffectIsAttached(string name)
		{
			foreach (var effect in Effects)
			{
				if (effect.ResolveId == name)
					return true;
			}
			return false;
		}

		//this is only used by Xaml inflators, to avoid crash hen VSM applies before parenting. Not added to the public API
		//https://github.com/dotnet/maui/issues/16208
		[EditorBrowsable(EditorBrowsableState.Never)]
		public INameScope transientNamescope;

		/// <summary>Returns the element that has the specified name.</summary>
		/// <param name="name">The name of the element to be found.</param>
		/// <returns>The element that has the specified name, or <see langword="null"/> if no element with the specified name is found.</returns>
		/// <exception cref="InvalidOperationException">Thrown if the element's namescope couldn't be found.</exception>
		/// <remarks>
		/// <para>
		/// This method searches for named elements within the current namescope. The search scope is determined by
		/// traversing up the visual tree from the current element until a namescope is found. Typically, each
		/// page, content view, or data template defines its own namescope.
		/// </para>
		/// <para>
		/// The search is limited to elements that have been registered in the same namescope, which includes:
		/// </para>
		/// <list type="bullet">
		/// <item><description>Elements with x:Name attributes defined in XAML within the same namescope</description></item>
		/// <item><description>Elements manually registered using <see cref="INameScope.RegisterName(string, object)"/></description></item>
		/// <item><description>Child elements and their descendants within the same namescope boundary</description></item>
		/// </list>
		/// <para>
		/// Elements in different namescopes (such as different pages or data templates) are not accessible
		/// from each other through this method.
		/// </para>
		/// </remarks>
		public object FindByName(string name)
		{
			if (!RuntimeFeature.AreNamescopesSupported)
				throw new NotSupportedException("Namescopes are not supported. Please enable the feature switch 'Microsoft.Maui.RuntimeFeature.AreNamescopesSupported' to keep using namescopes.");

			var namescope = GetNameScope() ?? transientNamescope;
			if (namescope == null)
				throw new InvalidOperationException("this element is not in a namescope");
			return namescope.FindByName(name);
		}

		/// <inheritdoc/>
		void INameScope.RegisterName(string name, object scopedElement)
		{
			if (!RuntimeFeature.AreNamescopesSupported)
				throw new NotSupportedException("Namescopes are not supported. Please enable the feature switch 'Microsoft.Maui.RuntimeFeature.AreNamescopesSupported' to keep using namescopes.");

			var namescope = GetNameScope() ?? throw new InvalidOperationException("this element is not in a namescope");
			namescope.RegisterName(name, scopedElement);
		}

		/// <inheritdoc/>
		void INameScope.UnregisterName(string name)
		{
			if (!RuntimeFeature.AreNamescopesSupported)
				throw new NotSupportedException("Namescopes are not supported. Please enable the feature switch 'Microsoft.Maui.RuntimeFeature.AreNamescopesSupported' to keep using namescopes.");

			var namescope = GetNameScope() ?? throw new InvalidOperationException("this element is not in a namescope");
			namescope.UnregisterName(name);
		}

		/// <summary>Raised whenever a child element is added to the element.</summary>
		public event EventHandler<ElementEventArgs> ChildAdded;

		/// <summary>Raised whenever a child element is removed from the element.</summary>
		public event EventHandler<ElementEventArgs> ChildRemoved;

		/// <summary>Raised whenever a child element is added to the element's subtree.</summary>
		public event EventHandler<ElementEventArgs> DescendantAdded;

		/// <summary>Raised whenever a child element is removed from the elements subtree.</summary>
		public event EventHandler<ElementEventArgs> DescendantRemoved;

		/// <summary>Removes a previously set dynamic resource.</summary>
		/// <param name="property">The <see cref="BindableProperty"/> from which to remove the DynamicResource.</param>
		public new void RemoveDynamicResource(BindableProperty property)
		{
			base.RemoveDynamicResource(property);
		}

		/// <summary>Sets the <see cref="BindableProperty"/> property of this element to be updated via the DynamicResource with the provided key.</summary>
		/// <param name="property">The property to be updated.</param>
		/// <param name="key">The key for the requested resource.</param>
		public new void SetDynamicResource(BindableProperty property, string key)
		{
			base.SetDynamicResource(property, key);
		}

		/// <inheritdoc/>
		IReadOnlyList<Maui.IVisualTreeElement> IVisualTreeElement.GetVisualChildren()
			=> LogicalChildrenInternal;

		/// <inheritdoc/>
		IVisualTreeElement IVisualTreeElement.GetVisualParent() => this.Parent;

		/// <summary>Invoked whenever the binding context of the element changes. Implement this method to add class handling for this event.</summary>
		/// <remarks>Implementors must call the base method.</remarks>
		protected override void OnBindingContextChanged()
		{
			var logicalChildren = LogicalChildrenInternal;
			if (logicalChildren.Count > 0)
			{
				if (LogicalChildrenInternalBackingStore is List<Element> children)
				{
					// Same fail-fast List enumeration as PropagateBindingContext, without boxing the
					// enumerator or allocating a method-group delegate.
					var bc = BindingContext;
					foreach (var child in children)
					{
						if (child is not null)
							SetLogicalChildBindingContext(child, bc);
					}
				}
				else
				{
					this.PropagateBindingContext(LogicalChildrenInternal, SetLogicalChildBindingContext);
				}
			}

			if (_bindableResources is not null)
			{
				foreach (BindableObject item in _bindableResources)
				{
					SetInheritedBindingContext(item, BindingContext);
				}
			}

			base.OnBindingContextChanged();
		}

		void SetLogicalChildBindingContext(BindableObject child, object bc)
		{
			SetChildInheritedBindingContext((Element)child, bc);
		}

		/// <summary>Raises the <see cref="ChildAdded"/> event. Implement this method to add class handling for this event.</summary>
		/// <remarks>This method has no default implementation. You should still call the base implementation in case an intermediate class has implemented this method.</remarks>
		/// <param name="child">The element that's been added as a child.</param>
		protected virtual void OnChildAdded(Element child)
		{
			child.SetParent(this);
			OnCssChildrenChanged();

			ChildAdded?.Invoke(this, new ElementEventArgs(child));

			VisualDiagnostics.OnChildAdded(this, child);

			OnDescendantAdded(child);
			RaiseForDescendants(child, added: true);
		}

		/// <summary> Raises the <see cref="ChildRemoved"/> event. Implement this method to add class handling for this event </summary>
		/// <remarks>
		/// This method has no default implementation. You should still call the base implementation in case an intermediate class has implemented this method.
		/// If not debugging, the logical tree index will not have any effect.
		/// </remarks>
		/// <param name="child">The child element that's been removed.</param>
		/// <param name="oldLogicalIndex">The child's element index in the logical tree.</param>
		protected virtual void OnChildRemoved(Element child, int oldLogicalIndex)
		{
			child.SetParent(null);
			OnCssChildrenChanged();

			ChildRemoved?.Invoke(this, new ElementEventArgs(child));

			VisualDiagnostics.OnChildRemoved(this, child, oldLogicalIndex);

			OnDescendantRemoved(child);
			RaiseForDescendants(child, added: false);
		}

		/// <summary>Raises the (internal) <c>ParentSet</c> event. Implement this method in order to add behavior when the element is added to a parent.</summary>
		/// <remarks>Implementors must call the base method.</remarks>
		protected virtual void OnParentSet()
		{
			_parentSet.Invoke(this, EventArgs.Empty);
			ApplyStyleSheets(parentChanged: true);
			(this as IPropertyPropagationController)?.PropagatePropertyChanged(null);
		}

		private protected override void OnBindablePropertySetCompleted(BindableProperty property, bool didChange)
		{
			UpdateHandlerValue(property.PropertyName, didChange);
			if (didChange && HasEnhancedStyleSheets && RuntimeFeature.IsEnhancedCssEnabled && RuntimeFeature.IsCssEnabled
				&& StyleSheets.CssCascade.MayHaveParentValueDependents(this, property))
			{
				// Refresh after delayed setters drain so callback writes share one cascade replay budget.
				NotifyWhenPropertySetSettles(property);
			}
		}

		private protected override void OnPropertySetSettled(BindableProperty property)
		{
			if (RuntimeFeature.IsCssEnabled && RuntimeFeature.IsEnhancedCssEnabled)
				StyleSheets.CssCascade.OnParentValueChanged(this, property);
		}

		/// <summary>Method that is called when a bound property is changed.</summary>
		/// <param name="propertyName">The name of the bound property that changed.</param>
		protected override void OnPropertyChanged([CallerMemberName] string propertyName = null)
		{
			// If OnPropertyChanged is being called from a SetValue call on the BO we want the handler update to happen after
			// the PropertyChanged Delegate on the BP and this OnPropertyChanged has fired.
			// if you look at BO you'll see the order is this
			//
			// OnPropertyChanged(property.PropertyName);
			// property.PropertyChanged?.Invoke(this, original, value);
			//
			// It can cause somewhat confusing behavior if the handler update happens between these two calls
			// And the user has placed reacting code inside the BP.PropertyChanged callback
			//
			// If the OnPropertyChanged is being called from user code, we still want that to propagate to the mapper
			bool waitForHandlerUpdateToFireFromBP = IsRaisingPropertySetNotification(propertyName);

			base.OnPropertyChanged(propertyName);

			if (_effects?.Count > 0)
			{
				var args = ChangedEventArgsFor(propertyName);
				for (int i = 0; i < _effects.Count; i++)
				{
					_effects[i]?.SendOnElementPropertyChanged(args);
				}
			}

			if (!waitForHandlerUpdateToFireFromBP)
			{
				UpdateHandlerValue(propertyName, true);
			}
		}

		private protected virtual void UpdateHandlerValue(string property, bool valueChanged)
		{
			if (valueChanged)
			{
				Handler?.UpdateValue(property);
			}
		}

		internal IEnumerable<Element> Descendants() =>
			Descendants<Element>();

		/// <inheritdoc/>
		IEnumerable<Element> IElementController.Descendants() =>
			Descendants<Element>();

		internal IEnumerable<TElement> Descendants<TElement>()
			where TElement : Element
		{
			var queue = new Queue<Element>(16);
			queue.Enqueue(this);

			while (queue.Count > 0)
			{
				IReadOnlyList<Element> children = queue.Dequeue().LogicalChildrenInternal;
				for (var i = 0; i < children.Count; i++)
				{
					Element child = children[i];
					if (child is not TElement childT)
						continue;

					yield return childT;
					queue.Enqueue(child);
				}
			}
		}

		internal virtual void OnParentResourcesChanged(object sender, ResourcesChangedEventArgs e)
		{
			if (e == ResourcesChangedEventArgs.StyleSheets)
				ApplyStyleSheets();
			else if (e is ResourceScopeChangedEventArgs scopeChanged)
				OnParentResourceScopeChanged(scopeChanged);
			else if (e.IsRemoval)
				OnParentResourcesRemoved(e);
			else
				OnParentResourcesChangedKeys(e.Keys, e.Resolver);
		}

		void OnParentResourcesRemoved(ResourcesChangedEventArgs e)
		{
			IEnumerable<string> keys = e.Keys;
			if (this is IResourcesProvider provider && provider.IsResourcesCreated)
			{
				var localKeys = new HashSet<string>(provider.Resources.MergedResourcesKeys, StringComparer.Ordinal);
				if (localKeys.Count > 0)
				{
					var filteredKeys = keys.Where(key => !localKeys.Contains(key)).ToArray();
					if (filteredKeys.Length == 0)
						return;
					keys = filteredKeys;
				}
			}

			OnResourcesChangedKeys(keys, e.Resolver, isRemoval: true);
		}

		internal virtual void OnParentResourcesChanged(IEnumerable<KeyValuePair<string, object>> values)
		{
			OnResourcesChanged(values);
		}

		/// <summary>
		/// Called when the resources above this element were replaced by a new parent's. Only this element's own
		/// DynamicResource keys are checked, instead of every key of the new ancestor chain.
		/// </summary>
		internal virtual void OnParentResourceScopeChanged(ResourceScopeChangedEventArgs e)
		{
			if (HasResourcesChangedListeners)
				InvokeResourcesChangedHandlers(e);

			AppThemeSetterValues?.OnResourceScopeChanged(e);

			if (_dynamicResources.IsEmpty)
				return;

			string[] keys = null;
			int count = 0;
			HashSet<string> visited = null;
			try
			{
				while (!_dynamicResources.IsEmpty)
				{
					int capacity = count + _dynamicResources.Count;

					if (keys is null || keys.Length < capacity)
					{
						var expanded = ArrayPool<string>.Shared.Rent(capacity);
						if (keys is not null)
						{
							Array.Copy(keys, expanded, count);
							ArrayPool<string>.Shared.Return(keys, clearArray: true);
						}
						keys = expanded;
					}

					int pendingCount = count;
					foreach (var registration in _dynamicResources)
					{
						var key = registration.Key;
						if (key is not null && visited?.Contains(key) != true &&
							Array.IndexOf(keys, key, 0, count) < 0 && e.Reaches(key))
							keys[count++] = key;
					}

					if (count != pendingCount)
						e.SortInMergedResourceKeyOrder(keys, count, pendingCount);

					var version = _dynamicResourceRegistrationVersion;
					var iKey = 0;
					for (; iKey < count && !_dynamicResources.IsEmpty; iKey++)
					{
						OnResourceKeyChanged(keys[iKey], e.Keys, e.Resolver);
						if (version != _dynamicResourceRegistrationVersion)
							break;
					}

					if (iKey == count || _dynamicResources.IsEmpty)
						break;

					// Keep pending keys even if they no longer resolve, so their removals
					// are observed. Only rebuild the unvisited portion of the work.
					visited ??= new HashSet<string>(StringComparer.Ordinal);
					for (var j = 0; j <= iKey; j++)
						visited.Add(keys[j]);
					count -= iKey + 1;
					Array.Copy(keys, iKey + 1, keys, 0, count);
				}
			}
			finally
			{
				if (keys is not null)
					ArrayPool<string>.Shared.Return(keys, clearArray: true);
			}
		}

		/// <summary>
		/// Called when parent resources change, using keys and a resolver to avoid resolving lazy resources.
		/// </summary>
		internal virtual void OnParentResourcesChangedKeys(IEnumerable<string> keys, Func<string, object> resolver)
		{
			OnResourcesChangedKeys(keys, resolver);
		}

		internal override bool OnRemoveDynamicResource(BindableProperty property, SetterSpecificity specificity)
		{
			if (!_dynamicResources.Contains(property))
				return base.OnRemoveDynamicResource(property, specificity);

			_dynamicResources.Remove(property, specificity);
			if (AppThemeSetterValues is not null)
				AppThemeSetterValues.RemoveDynamicResource(this, property, specificity);

			// A lower-specificity registration is still live -- a style's, under the visual
			// state's that is going away. Republish it so the property keeps tracking.
			if (_dynamicResources.TryGetHighest(property, out var restoredSpecificity, out var restoredKey))
			{
				if (this.TryGetResource(restoredKey, out var value))
					OnResourceChanged(property, value, restoredSpecificity);

				base.OnRemoveDynamicResource(property, specificity);
				return false;
			}

			return base.OnRemoveDynamicResource(property, specificity);
		}

		internal virtual void OnResourcesChanged(object sender, ResourcesChangedEventArgs e)
		{
			if (e == ResourcesChangedEventArgs.StyleSheets)
			{
				if (RuntimeFeature.IsCssEnabled && RuntimeFeature.IsEnhancedCssEnabled)
					StyleSheets.CssCascade.OnResourceScopeChanged(this);
				else
					ApplyStyleSheets();
			}
			else
				OnResourcesChangedKeys(e.Keys, e.Resolver, e.IsRemoval);
		}

		internal void OnResourcesChanged(IEnumerable<KeyValuePair<string, object>> values)
		{
			if (values == null)
				return;
			if (HasResourcesChangedListeners)
			{
				ResourcesChangedEventArgs e;
				if (values is BrushResourceBuffer buffer)
				{
					// Listeners that may retain the notification get a copy (see InvokeResourcesChangedHandlers).
					e = buffer.Notification;
				}
				else if (values is Dictionary<string, object> snapshot)
				{
					// Descendants can look up their own keys in the snapshot instead of scanning all of them.
					e = new ResourcesChangedEventArgs(snapshot.Keys, key => snapshot.TryGetValue(key, out var value) ? value : null);
				}
				else
				{
#pragma warning disable CS0618 // Legacy code path for backward compatibility
					e = new ResourcesChangedEventArgs(values);
#pragma warning restore CS0618
				}
				InvokeResourcesChangedHandlers(e);
			}
			AppThemeSetterValues?.OnResourcesChanged(values);
			if (_dynamicResources.IsEmpty)
				return;
			if (values is Dictionary<string, object> dictionary)
			{
				foreach (KeyValuePair<string, object> value in dictionary)
					OnResourceValueChanged(value.Key, value.Value);
			}
			else
			{
				foreach (KeyValuePair<string, object> value in values)
					OnResourceValueChanged(value.Key, value.Value);
			}
		}

		void OnResourceValueChanged(string key, object value)
		{
			// Matches are collected before refreshing because OnResourceChanged can mutate DynamicResources.
			// The first match is kept in locals so the common single-match case does not allocate a list.
			BindableProperty firstProperty = null;
			SetterSpecificity firstSpecificity = default;
			List<(BindableProperty, SetterSpecificity)> otherChangedResources = null;
			foreach (var registration in _dynamicResources)
			{
				// when the DynamicResource bound to a BindableProperty is
				// changing then the BindableProperty needs to be refreshed;
				// A property can carry one registration per specificity (a style's and a
				// visual state's, say); each is refreshed at its own specificity.
				if (registration.Key != key)
					continue;
				if (firstProperty is null)
				{
					firstProperty = registration.Property;
					firstSpecificity = registration.Specificity;
					continue;
				}
				otherChangedResources ??= new List<(BindableProperty, SetterSpecificity)>();
				otherChangedResources.Add((registration.Property, registration.Specificity));
			}
			if (firstProperty is null)
				return;

			OnResourceChanged(firstProperty, value, firstSpecificity);
			if (otherChangedResources != null)
			{
				foreach ((BindableProperty, SetterSpecificity) changedResource in otherChangedResources)
					OnResourceChanged(changedResource.Item1, value, changedResource.Item2);
			}

			TrackBindableResource(value);
		}

		internal void OnResourcesReplaced(ResourceDictionary oldResources, ResourceDictionary newResources)
		{
			object ResolveValue(string key) =>
				newResources is not null && newResources.TryGetValue(key, out var resource) ? resource : null;

			var oldKeys = oldResources?.MergedResourcesKeys.ToArray();
			if (oldKeys?.Length > 0)
			{
				var changedKeys = newResources is null
					? oldKeys
					: oldKeys.Concat(newResources.MergedResourcesKeys).Distinct(StringComparer.Ordinal).ToArray();
				OnResourcesChangedKeys(changedKeys, ResolveValue, isRemoval: true);
			}

			OnResourcesChangedKeys(newResources?.MergedResourcesKeys, ResolveValue);
			if (RuntimeFeature.IsCssEnabled && RuntimeFeature.IsEnhancedCssEnabled
				&& (oldResources?.StyleSheets is { Count: > 0 } || newResources?.StyleSheets is { Count: > 0 }))
				StyleSheets.CssCascade.OnResourceScopeChanged(this);
		}

		Func<string, object> _resourceKeyResolver;

		const int MaxReusableBrushResourceCount = 1024;
		[ThreadStatic]
		static BrushResourceBuffer t_brushResourceBuffer;

		/// <summary>
		/// The values captured for a brush attachment refresh, reused across refreshes on the same thread. Its
		/// notification and resolver are shared, so listeners that may retain them get a copy instead.
		/// </summary>
		sealed class BrushResourceBuffer : Dictionary<string, object>
		{
			ResourcesChangedEventArgs _copy;

			public BrushResourceBuffer() : base(StringComparer.Ordinal)
			{
				Resolver = Resolve;
				Notification = new ResourcesChangedEventArgs(Keys, Resolver);
			}

			public Func<string, object> Resolver { get; }

			public ResourcesChangedEventArgs Notification { get; }

			object Resolve(string key) => TryGetValue(key, out var value) ? value : null;

			/// <summary>Returns <paramref name="e"/>, or a copy if it reads from a buffer that is going to be reused.</summary>
			public static ResourcesChangedEventArgs ToRetainable(ResourcesChangedEventArgs e)
				=> e.Resolver.Target is BrushResourceBuffer buffer ? buffer.Copy(e) : e;

			ResourcesChangedEventArgs Copy(ResourcesChangedEventArgs e)
			{
				// Notifications forwarded with every key share one copy, as they shared the buffer.
				if (ReferenceEquals(e.Keys, Keys) && !e.IsRemoval)
					return _copy ??= CreateCopy(this);

				// A descendant with its own resources forwards only the keys it doesn't shadow.
				var values = new Dictionary<string, object>(StringComparer.Ordinal);
				foreach (var key in e.Keys)
					values[key] = Resolve(key);
				return CreateCopy(values, e.IsRemoval);
			}

			static ResourcesChangedEventArgs CreateCopy(Dictionary<string, object> source, bool isRemoval = false)
			{
				var values = new Dictionary<string, object>(source, source.Comparer);
				return new ResourcesChangedEventArgs(values.Keys, key => values.TryGetValue(key, out var value) ? value : null, isRemoval);
			}

			public void Reset()
			{
				Clear();
				_copy = null;
			}
		}

		internal void RefreshResourcesOnBrushAttachment()
		{
			if (!this.HasResourceScope())
				return;

			if (!HasResourcesChangedListeners && AppThemeSetterValues is null)
			{
				// Implicit-style registrations alone do not require a refresh if none are in scope.
				bool hasMatchingResource = false;
				foreach (var registration in _dynamicResources)
				{
					if (registration.Key is { } key && this.DefinesResourceKey(key))
					{
						hasMatchingResource = true;
						break;
					}
				}
				if (!hasMatchingResource)
					return;
			}

			// Capture all values before callbacks: they can consume keys not yet registered.
			var resources = t_brushResourceBuffer ?? new BrushResourceBuffer();
			t_brushResourceBuffer = null;
			try
			{
				this.CollectMergedResources(resources);
				OnParentResourcesChanged(resources);
			}
			finally
			{
				if (resources.Count <= MaxReusableBrushResourceCount)
				{
					resources.Reset();
					t_brushResourceBuffer ??= resources;
				}
			}
		}

		object ResolveResourceKey(string key)
		{
			// Style class keys need to be merged across the entire parent chain,
			// not just return the first match from TryGetResource.
			if (key.StartsWith(Style.StyleClassPrefix, StringComparison.Ordinal))
				return this.GetMergedStyleClassResource(key);
			return this.TryGetResource(key, out var v) ? v : null;
		}

		/// <summary>
		/// Called when resources change, using keys and a resolver to avoid resolving lazy resources.
		/// Values are looked up on-demand only for resources that are actually bound via DynamicResource.
		/// </summary>
		internal void OnResourcesChangedKeys(IEnumerable<string> keys, Func<string, object> resolver, bool isRemoval = false)
		{
			if (keys == null)
				return;

			// Notify change handlers with keys + resolver (they can resolve on-demand)
			if (HasResourcesChangedListeners)
				InvokeResourcesChangedHandlers(new ResourcesChangedEventArgs(keys, resolver, isRemoval));

			AppThemeSetterValues?.OnResourcesChanged(keys, resolver, isRemoval);

			if (_dynamicResources.IsEmpty)
				return;

			if (isRemoval)
			{
				if (OnImplicitStyleResourcesRemoved(keys))
					NotifyVisualStateChangedListeners(keys, resolver, isRemoval: true);
				return;
			}

			if (keys is Dictionary<string, object>.KeyCollection snapshotKeys && TryOnSnapshotResourceKeysChanged(snapshotKeys, resolver))
				return;

			var dynamicResourceKeys = GetDynamicResourceKeyFilter();
			if (keys is HashSet<string> keySet)
			{
				foreach (string key in keySet)
				{
					if (dynamicResourceKeys is null || dynamicResourceKeys.Contains(key))
						OnResourceKeyChanged(key, keys, resolver);
				}
			}
			else if (keys is List<string> keyList)
			{
				foreach (string key in keyList)
				{
					if (dynamicResourceKeys is null || dynamicResourceKeys.Contains(key))
						OnResourceKeyChanged(key, keys, resolver);
				}
			}
			else
			{
				foreach (string key in keys)
				{
					if (dynamicResourceKeys is null || dynamicResourceKeys.Contains(key))
						OnResourceKeyChanged(key, keys, resolver);
				}
			}
		}

		/// <summary>
		/// Handles a resource snapshot by looking up this element's own keys instead of scanning every snapshot key.
		/// Returns false when the ordered scan is needed, i.e. when more than one registered key changed.
		/// </summary>
		bool TryOnSnapshotResourceKeysChanged(Dictionary<string, object>.KeyCollection keys, Func<string, object> resolver)
		{
			string changedKey = null;
			foreach (var registration in _dynamicResources)
			{
				var key = registration.Key;
				if (key is null || !keys.Contains(key) || string.Equals(key, changedKey, StringComparison.Ordinal))
					continue;
				if (changedKey is not null)
					return false;
				changedKey = key;
			}

			if (changedKey is null)
				return true;

			var version = _dynamicResourceRegistrationVersion;
			OnResourceKeyChanged(changedKey, keys, resolver);
			if (version == _dynamicResourceRegistrationVersion)
				return true;

			// Registrations added by the callback must still see the keys that follow, as the ordered scan would.
			bool reachedChangedKey = false;
			foreach (string key in keys)
			{
				if (!reachedChangedKey)
				{
					reachedChangedKey = string.Equals(key, changedKey, StringComparison.Ordinal);
					continue;
				}
				if (_dynamicResources.IsEmpty)
					break;
				var dynamicResourceKeys = GetDynamicResourceKeyFilter();
				if (dynamicResourceKeys is null || dynamicResourceKeys.Contains(key))
					OnResourceKeyChanged(key, keys, resolver);
			}
			return true;
		}

		// Below this many dynamic-resource properties, scanning them per changed key is cheaper than a set lookup.
		const int DynamicResourceKeyFilterThreshold = 8;

		// A superset of the keys referenced by DynamicResources, so a changed key outside it can skip the
		// O(DynamicResources) scan in OnResourceKeyChanged. Registrations add their key; removals leave it
		// (a stale key only costs a scan). The set is never dropped, so a snapshot held by an in-progress
		// notification still sees registrations added by OnResourceChanged callbacks.
		HashSet<string> _dynamicResourceKeys;

		HashSet<string> GetDynamicResourceKeyFilter()
		{
			if (_dynamicResourceKeys is not null || _dynamicResources.Count < DynamicResourceKeyFilterThreshold)
				return _dynamicResourceKeys;

			var keys = new HashSet<string>(StringComparer.Ordinal);
			foreach (var registration in _dynamicResources)
				keys.Add(registration.Key);

			return _dynamicResourceKeys = keys;
		}

		// Handlers may add or remove listeners while being notified, so invoke a snapshot.
		void InvokeResourcesChangedHandlers(ResourcesChangedEventArgs e)
		{
			int count = _changeHandlers.Count;
			bool hasDeferredRemovals = ReferenceEquals(t_deferringListenerRemovals, this) && t_deferredListenerRemovalCount > 0;
			if (count == 1)
			{
				var (handler, includeRemovals, resourceScopeAware) = _changeHandlers[0];
				if ((!e.IsRemoval || includeRemovals) && (!hasDeferredRemovals || IsCurrentResourceListener(handler)))
					InvokeResourcesChangedListener(handler, NeedsResourceScopeSnapshot(handler, resourceScopeAware) ? ToRetainable(e) : e);
				return;
			}

			var handlers = ArrayPool<(object Listener, bool IncludeRemovals, bool ResourceScopeAware)>.Shared.Rent(count);
			try
			{
				if (hasDeferredRemovals)
				{
					// Exclude removed listeners before invoking any callbacks, which can end the deferral.
					count = 0;
					foreach (var handler in _changeHandlers)
					{
						if (IsCurrentResourceListener(handler.Listener))
							handlers[count++] = handler;
					}
				}
				else
				{
					_changeHandlers.CopyTo(handlers);
				}

				// Retaining listeners share one snapshot, built before any callback can change resources.
				ResourcesChangedEventArgs snapshot = e;
				if (e is ResourceScopeChangedEventArgs || e.Resolver.Target is BrushResourceBuffer)
				{
					for (var i = 0; i < count; i++)
					{
						var (handler, _, resourceScopeAware) = handlers[i];
						if (NeedsResourceScopeSnapshot(handler, resourceScopeAware))
						{
							snapshot = ToRetainable(e);
							break;
						}
					}
				}

				for (var i = 0; i < count; i++)
				{
					var (handler, includeRemovals, resourceScopeAware) = handlers[i];
					if (!e.IsRemoval || includeRemovals)
						InvokeResourcesChangedListener(handler, resourceScopeAware ? e : snapshot);
				}
			}
			finally
			{
				ArrayPool<(object Listener, bool IncludeRemovals, bool ResourceScopeAware)>.Shared.Return(handlers, clearArray: true);
			}
		}

		bool IsCurrentResourceListener(object listener)
			=> listener is not Element child || ReferenceEquals(child.TryGetRealParent(false), this);

		static bool NeedsResourceScopeSnapshot(object listener, bool resourceScopeAware)
			=> !resourceScopeAware && (listener is not ElementTemplate template || template.HasResourcesChangedListeners);

		/// <summary>Returns a notification that stays valid after it was delivered.</summary>
		static ResourcesChangedEventArgs ToRetainable(ResourcesChangedEventArgs e)
			=> e is ResourceScopeChangedEventArgs scope ? scope.ToSnapshot() : BrushResourceBuffer.ToRetainable(e);

		void InvokeResourcesChangedListener(object listener, ResourcesChangedEventArgs e)
		{
			if (listener is Element child)
				child.OnParentResourcesChanged(this, e);
			else if (listener is ElementTemplate template)
				template.OnResourcesChanged(e);
			else
				((Action<object, ResourcesChangedEventArgs>)listener)(this, e);
		}

		void OnResourceKeyChanged(string key, IEnumerable<string> keys, Func<string, object> resolver)
		{
			// Matches are collected before refreshing because OnResourceChanged can mutate DynamicResources.
			// The first match is kept in locals so the common single-match case does not allocate a list.
			BindableProperty firstProperty = null;
			SetterSpecificity firstSpecificity = default;
			List<(BindableProperty, SetterSpecificity)> otherChangedResources = null;
			foreach (var registration in _dynamicResources)
			{
				// when the DynamicResource bound to a BindableProperty is
				// changing then the BindableProperty needs to be refreshed;
				// A property can carry one registration per specificity.
				if (registration.Key != key)
					continue;
				if (firstProperty is null)
				{
					firstProperty = registration.Property;
					firstSpecificity = registration.Specificity;
					continue;
				}
				otherChangedResources ??= new List<(BindableProperty, SetterSpecificity)>();
				otherChangedResources.Add((registration.Property, registration.Specificity));
			}
			if (firstProperty is null)
				return;

			// Only now do we look up the value - on demand
			object value = key.StartsWith(Style.StyleClassPrefix, StringComparison.Ordinal)
				? MergeNotifiedStyleClasses(this.GetMergedStyleClassResource(key), resolver(key))
				: resolver(key);
			if (value == null)
			{
				// Only style bases opt in: existing dynamic resources continue to keep their
				// value when a key stops resolving.
				if ((firstProperty.AcceptsNullResourceUpdates ||
					otherChangedResources?.Exists(static resource => resource.Item1.AcceptsNullResourceUpdates) == true) &&
					this.TryGetResource(key, out var resolved) && resolved is null)
				{
					if (firstProperty.AcceptsNullResourceUpdates)
						OnResourceChanged(firstProperty, null, firstSpecificity);
					if (otherChangedResources is not null)
					{
						foreach (var (property, specificity) in otherChangedResources)
							if (property.AcceptsNullResourceUpdates)
								OnResourceChanged(property, null, specificity);
					}
				}

				if ((firstProperty.ImplicitStyleRemovalOrder > 0 ||
					otherChangedResources?.Exists(static resource => resource.Item1.ImplicitStyleRemovalOrder > 0) == true) &&
					OnImplicitStyleResourcesRemoved(new[] { key }))
					NotifyVisualStateChangedListeners(keys, resolver, isRemoval: false);
				return;
			}

			OnResourceChanged(firstProperty, value, firstSpecificity);
			if (otherChangedResources != null)
			{
				foreach ((BindableProperty, SetterSpecificity) changedResource in otherChangedResources)
					OnResourceChanged(changedResource.Item1, value, changedResource.Item2);
			}

			TrackBindableResource(value);
		}

		void TrackBindableResource(object value)
		{
			if (value is not BindableObject bindableObject || (bindableObject as Element)?.Parent is not null)
				return;

			_bindableResources ??= new List<BindableObject>();
			if (!_bindableResources.Contains(bindableObject))
				_bindableResources.Add(bindableObject);
			SetInheritedBindingContext(bindableObject, BindingContext);
		}

		static object MergeNotifiedStyleClasses(object merged, object notified)
		{
			// MainPage can receive application resource notifications before it has an application parent.
			if (merged is IList<Style> localStyles && notified is IList<Style> notifiedStyles)
			{
				List<Style> combined = null;
				foreach (var style in notifiedStyles)
				{
					if (!(combined ?? localStyles).Contains(style))
					{
						combined ??= new List<Style>(localStyles);
						combined.Add(style);
					}
				}

				return combined ?? localStyles;
			}

			return merged ?? notified;
		}

		void NotifyVisualStateChangedListeners(IEnumerable<string> keys, Func<string, object> resolver, bool isRemoval)
		{
			if (_changeHandlers == null)
				return;

			// State controllers must see the new implicit style before they reapply their state.
			var e = new ResourcesChangedEventArgs(keys, resolver, isRemoval);
			ResourcesChangedEventArgs retainable = null;
			foreach (var (handler, includeRemovals, resourceScopeAware) in _changeHandlers.ToList())
				if (!includeRemovals)
					InvokeResourcesChangedListener(handler, NeedsResourceScopeSnapshot(handler, resourceScopeAware) ? retainable ??= BrushResourceBuffer.ToRetainable(e) : e);
		}

		bool OnImplicitStyleResourcesRemoved(IEnumerable<string> keys)
		{
			var removedKeys = keys as ICollection<string> ?? keys.ToArray();
			List<(BindableProperty Property, SetterSpecificity Specificity, string Key)> changedResources = null;
			foreach (var registration in _dynamicResources)
			{
				if (registration.Property.ImplicitStyleRemovalOrder == 0 || !removedKeys.Contains(registration.Key))
					continue;

				changedResources ??= new List<(BindableProperty, SetterSpecificity, string)>();
				changedResources.Add((registration.Property, registration.Specificity, registration.Key));
			}

			if (changedResources == null)
				return false;

			// Update less-specific styles first so a removed fallback is never applied temporarily.
			changedResources.Sort(static (left, right) => right.Property.ImplicitStyleRemovalOrder.CompareTo(left.Property.ImplicitStyleRemovalOrder));
			var resolvedResources = new Dictionary<string, object>(StringComparer.Ordinal);
			var oldGroups = this is VisualElement
				? GetContext(VisualStateManager.VisualStateGroupsProperty)?.Values.GetSpecificityAndValue().Value
				: null;
			foreach (var resource in changedResources)
			{
				if (_dynamicResources.GetKey(resource.Property, resource.Specificity) != resource.Key)
					continue;

				if (!resolvedResources.TryGetValue(resource.Key, out var resolved))
				{
					resolved = this.TryGetResource(resource.Key, out var value) ? value : s_resourceNotFoundSentinel;
					resolvedResources.Add(resource.Key, resolved);
				}

				if (!ReferenceEquals(resolved, s_resourceNotFoundSentinel))
					OnResourceChanged(resource.Property, resolved, resource.Specificity);
				else
					ClearValue(resource.Property, resource.Specificity);
			}

			return this is VisualElement &&
				!ReferenceEquals(oldGroups, GetContext(VisualStateManager.VisualStateGroupsProperty)?.Values.GetSpecificityAndValue().Value);
		}

		uint _dynamicResourceRegistrationVersion;

		internal void RegisterImplicitStyleResources(DynamicResourceRegistrations.Registration[] levels)
		{
			for (var i = 0; i < levels.Length; i++)
			{
				var level = levels[i];
				_dynamicResources.AddSharedRegistration(levels, i);

				// Unlike a public DynamicResource, this private property cannot have a manual value
				// or binding to track. Allocate its context only if a resource actually resolves.
				OnDynamicResourceRegistered(level.Property, level.Key, level.Specificity);
			}
		}

		internal override void OnSetDynamicResource(BindableProperty property, string key, SetterSpecificity specificity)
		{
			base.OnSetDynamicResource(property, key, specificity);
			// The previous key's theme values must not keep applying if the new key doesn't resolve.
			if (AppThemeSetterValues is not null)
				AppThemeSetterValues.RemoveDynamicResource(this, property, specificity);
			_dynamicResources.Set(property, specificity, key);
			OnDynamicResourceRegistered(property, key, specificity);
		}

		void OnDynamicResourceRegistered(BindableProperty property, string key, SetterSpecificity specificity)
		{
			_dynamicResourceRegistrationVersion++;
			_dynamicResourceKeys?.Add(key);

			object value;
			if (key.StartsWith(Style.StyleClassPrefix, StringComparison.Ordinal))
			{
				value = this.GetMergedStyleClassResource(key);
				if (value is null && !this.TryGetResource(key, out value))
				{
					return;
				}
			}
			else if (!this.TryGetResource(key, out value))
			{
				return;
			}

			OnResourceChanged(property, value, specificity);
		}

		internal event EventHandler ParentSet
		{
			add => _parentSet.Add(value);
			remove => _parentSet.Remove(value);
		}

		// Every RelativeSource ancestor binding in an items layout subscribes to its shared ancestors.
		ScalableEventHandler<EventHandler> _parentSet;

		internal virtual void SetChildInheritedBindingContext(Element child, object context)
		{
			SetInheritedBindingContext(child, context);
		}

		internal IEnumerable<Element> VisibleDescendants()
		{
			var queue = new Queue<Element>(16);
			queue.Enqueue(this);

			while (queue.Count > 0)
			{
				IReadOnlyList<Element> children = queue.Dequeue().LogicalChildrenInternal;
				for (var i = 0; i < children.Count; i++)
				{
					var child = children[i] as VisualElement;
					if (child == null || !child.IsVisible)
						continue;
					yield return child;
					queue.Enqueue(child);
				}
			}
		}

		void AttachEffect(Effect effect)
		{
			if (_effectControlProvider == null)
				return;
			if (effect.IsAttached)
				throw new InvalidOperationException("Cannot attach Effect to multiple sources");

			Effect effectToRegister = effect;
			if (effect is RoutingEffect re && re.Inner != null)
				effectToRegister = re.Inner;

			_effectControlProvider.RegisterEffect(effectToRegister);
			effectToRegister.Element = this;
			effect.SendAttached();
		}

		void EffectsOnClearing(object sender, EventArgs eventArgs)
		{
			for (int i = 0; i < _effects.Count; i++)
			{
				_effects[i]?.ClearEffect();
			}
		}

		void EffectsOnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			switch (e.Action)
			{
				case NotifyCollectionChangedAction.Add:
					foreach (Effect effect in e.NewItems)
					{
						AttachEffect(effect);
					}
					break;
				case NotifyCollectionChangedAction.Move:
					break;
				case NotifyCollectionChangedAction.Remove:
					foreach (Effect effect in e.OldItems)
					{
						effect.ClearEffect();
					}
					break;
				case NotifyCollectionChangedAction.Replace:
					foreach (Effect effect in e.NewItems)
					{
						AttachEffect(effect);
					}
					foreach (Effect effect in e.OldItems)
					{
						effect.ClearEffect();
					}
					break;
				case NotifyCollectionChangedAction.Reset:
					if (e.NewItems != null)
					{
						foreach (Effect effect in e.NewItems)
						{
							AttachEffect(effect);
						}
					}
					if (e.OldItems != null)
					{
						foreach (Effect effect in e.OldItems)
						{
							effect.ClearEffect();
						}
					}
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
		}

		internal INameScope GetNameScope()
		{
			if (!RuntimeFeature.AreNamescopesSupported)
				throw new NotSupportedException("Namescopes are not supported. Please enable the feature switch 'Microsoft.Maui.RuntimeFeature.AreNamescopesSupported' to keep using namescopes.");

			var element = this;
			do
			{
				var ns = NameScope.GetNameScope(element);
				if (ns != null)
					return ns;
			} while ((element = element.RealParent) != null);
			return null;
		}

		// Same breadth-first order and lazy child reads as Descendants(), but uses a cleared pooled
		// buffer instead of allocating an iterator and queue on every child add/remove.
		void RaiseForDescendants(Element root, bool added)
		{
			var queue = ArrayPool<Element>.Shared.Rent(16);
			int head = 0, tail = 0;
			try
			{
				queue[tail++] = root;
				while (head < tail)
				{
					IReadOnlyList<Element> children = queue[head++].LogicalChildrenInternal;
					for (var i = 0; i < children.Count; i++)
					{
						Element child = children[i];
						if (child is null)
							continue;

						if (added)
							OnDescendantAdded(child);
						else
							OnDescendantRemoved(child);

						if (tail == queue.Length)
						{
							var larger = ArrayPool<Element>.Shared.Rent(queue.Length * 2);
							Array.Copy(queue, head, larger, 0, tail - head);
							ArrayPool<Element>.Shared.Return(queue, clearArray: true);
							queue = larger;
							tail -= head;
							head = 0;
						}

						queue[tail++] = child;
					}
				}
			}
			finally
			{
				ArrayPool<Element>.Shared.Return(queue, clearArray: true);
			}
		}

		void OnDescendantAdded(Element child)
		{
			OnDescendantAddedCore(child, null);
		}

		void OnDescendantAddedCore(Element child, ElementEventArgs args)
		{
			if (DescendantAdded is not null)
			{
				args ??= new ElementEventArgs(child);
				DescendantAdded.Invoke(this, args);
			}
			RealParent?.OnDescendantAddedCore(child, args);
		}

		void OnDescendantRemoved(Element child)
		{
			OnDescendantRemovedCore(child, null);
		}

		void OnDescendantRemovedCore(Element child, ElementEventArgs args)
		{
			if (DescendantRemoved is not null)
			{
				args ??= new ElementEventArgs(child);
				DescendantRemoved.Invoke(this, args);
			}
			RealParent?.OnDescendantRemovedCore(child, args);
		}

		void OnResourceChanged(BindableProperty property, object value, SetterSpecificity specificity)
		{
			// A keyed AppThemeBinding is a theme-dependent value, not the property's value (#21693).
			if (AppThemeSetterValues.CanApplyDynamicResource(property, value, out var themeValues))
				AppThemeSetterValues.ApplyDynamicResource(this, property, themeValues, specificity);
			else
			{
				if (AppThemeSetterValues is not null)
					AppThemeSetterValues.RemoveDynamicResource(this, property, specificity);
				SetValueCore(property, value, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearTwoWayBindings, SetValuePrivateFlags.Default, specificity);
			}

			if ((property == View.MarginProperty || property == PaddingElement.PaddingProperty)
				&& RuntimeFeature.IsCssEnabled && RuntimeFeature.IsEnhancedCssEnabled)
				StyleSheets.CssCascade.OnImplicitStyleChanged(this);
		}

		/// <summary>Raised whenever the element's starts to change.</summary>
		public event EventHandler<ParentChangingEventArgs> ParentChanging;

		/// <summary>Raised whenever the element's parent has changed.</summary>
		public event EventHandler ParentChanged;

		/// <summary>When overridden in a derived class, should raise the <see cref="ParentChanging"/> event.</summary>
		/// <remarks>It is the implementor's responsibility to raise the <see cref="ParentChanging"/> event.</remarks>
		/// <param name="args">Provides data for the <see cref="ParentChanging"/> event.</param>
		protected virtual void OnParentChanging(ParentChangingEventArgs args) { }

		/// <summary>When overridden in a derived class, should raise the <see cref="ParentChanged"/> event.</summary>
		/// <remarks>It is the implementor's responsibility to raise the <see cref="ParentChanged"/> event.</remarks>
		protected virtual void OnParentChanged() { }

		private protected virtual void OnParentChangedCore()
		{
			ParentChanged?.Invoke(this, EventArgs.Empty);
			OnParentChanged();
		}

		private protected virtual void OnParentChangingCore(Element oldParent, Element newParent)
		{
			if (oldParent == newParent)
				return;

			var parentChanging = ParentChanging;
			if (parentChanging is null && !MayOverrideOnParentChanging())
				return;

			var args = new ParentChangingEventArgs(oldParent, newParent);
			parentChanging?.Invoke(this, args);
			OnParentChanging(args);
		}

		// No type in this assembly overrides OnParentChanging (ParentLifeCycleTests guards this), so its
		// event args are only needed for subscribers or for types declared elsewhere.
		bool MayOverrideOnParentChanging() => GetType().Assembly != typeof(Element).Assembly;

		IElementHandler _handler;
		EffectsFactory _effectsFactory;

		/// <inheritdoc/>
		Maui.IElement Maui.IElement.Parent => Parent;

		EffectsFactory EffectsFactory => _effectsFactory ??= Handler.MauiContext.Services.GetRequiredService<EffectsFactory>();

		/// <summary>Gets or sets the associated handler for this element.</summary>
		/// <value>An implementation of <see cref="IElementHandler"/>.</value>
		/// <remarks>Maps the element to platform-specific controls and implementations.</remarks>
		/// <seealso href="https://learn.microsoft.com/dotnet/maui/user-interface/handlers/">Conceptual documentation on handlers</seealso>
		public IElementHandler Handler
		{
			get => _handler;
			set => SetHandler(value);
		}

		/// <summary>Raised whenever the element's handler starts to change.</summary>
		public event EventHandler<HandlerChangingEventArgs> HandlerChanging;

		/// <summary>Raised whenever the element's handler has changed.</summary>
		public event EventHandler HandlerChanged;

		/// <summary>When overridden in a derived class, should raise the <see cref="HandlerChanging"/> event.</summary>
		/// <remarks>It is the implementor's responsibility to raise the <see cref="HandlerChanging"/> event.</remarks>
		/// <param name="args">Provides data for the <see cref="HandlerChanging"/> event.</param>
		protected virtual void OnHandlerChanging(HandlerChangingEventArgs args) { }

		/// <summary>When overridden in a derived class, should raise the <see cref="HandlerChanged"/> event.</summary>
		/// <remarks>It is the implementor's responsibility to raise the <see cref="HandlerChanged"/> event.</remarks>
		protected virtual void OnHandlerChanged() { }

		private protected virtual void OnHandlerChangedCore()
		{
			EffectControlProvider = (Handler != null) ? this : null;
			HandlerChanged?.Invoke(this, EventArgs.Empty);

			OnHandlerChanged();
		}

		private protected virtual void OnHandlerChangingCore(HandlerChangingEventArgs args)
		{
			HandlerChanging?.Invoke(this, args);
			OnHandlerChanging(args);
		}

		IElementHandler _previousHandler;
		void SetHandler(IElementHandler newHandler)
		{
			if (newHandler == _handler)
				return;

			try
			{
				// If a handler is getting changed before the end of this method
				// Something is wired up incorrectly
				if (_previousHandler != null)
					throw new InvalidOperationException("Handler is already being set elsewhere");

				_previousHandler = _handler;

				OnHandlerChangingCore(new HandlerChangingEventArgs(_previousHandler, newHandler));

				_handler = newHandler;
				if (_handler is not null)
					RemapForControls();

				// Only call disconnect if the previous handler is still connected to this virtual view.
				// If a handler is being reused for a different VirtualView then the virtual
				// view would have already rolled
				if (_previousHandler?.VirtualView == this)
					_previousHandler?.DisconnectHandler();

				if (_handler?.VirtualView != this)
				{
					_handler?.SetVirtualView(this);
				}

				OnHandlerChangedCore();
			}
			finally
			{
				_previousHandler = null;
			}
		}

		/// <summary>
		/// Registers the specified <paramref name="effect"/> to this element.
		/// </summary>
		/// <param name="effect">The effect to be registered.</param>
		void IEffectControlProvider.RegisterEffect(Effect effect)
		{
			if (effect is RoutingEffect re && re.Inner != null)
			{
				re.Element = this;
				re.Inner.Element = this;
				return;
			}

			var platformEffect = EffectsFactory.CreateEffect(effect);

			if (platformEffect != null)
			{
				platformEffect.Element = this;
				effect.PlatformEffect = platformEffect;
			}
			else
			{
				effect.Element = this;
			}
		}

		/// <inheritdoc/>
		ToolTip IToolTipElement.ToolTip => ToolTipProperties.GetToolTip(this);

		/// <inheritdoc/>
		IFlyout IContextFlyoutElement.ContextFlyout => FlyoutBase.GetContextFlyout(this);

		HandlerDisconnectPolicy IHandlerDisconnectPolicies.DisconnectPolicy
		{
			get => HandlerProperties.GetDisconnectPolicy(this);
			set => HandlerProperties.SetDisconnectPolicy(this, value);
		}

		internal virtual bool TrySetValue(string text) => false;

		class TemporaryWrapper : IList<Element>
		{
			IReadOnlyList<Element> _inner;

			public TemporaryWrapper(IReadOnlyList<Element> inner)
			{
				_inner = inner;
			}

			Element IList<Element>.this[int index] { get => _inner[index]; set => throw new NotSupportedException(); }

			int ICollection<Element>.Count => _inner.Count;

			bool ICollection<Element>.IsReadOnly => true;

			void ICollection<Element>.Add(Element item) => throw new NotSupportedException();

			void ICollection<Element>.Clear() => throw new NotSupportedException();

			bool ICollection<Element>.Contains(Element item) => _inner.IndexOf(item) != -1;

			void ICollection<Element>.CopyTo(Element[] array, int arrayIndex) => throw new NotSupportedException();

			IEnumerator<Element> IEnumerable<Element>.GetEnumerator() => _inner.GetEnumerator();

			System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => _inner.GetEnumerator();

			int IList<Element>.IndexOf(Element item) => _inner.IndexOf(item);

			void IList<Element>.Insert(int index, Element item) => throw new NotSupportedException();

			bool ICollection<Element>.Remove(Element item) => throw new NotSupportedException();

			void IList<Element>.RemoveAt(int index) => throw new NotSupportedException();
		}
	}
}
