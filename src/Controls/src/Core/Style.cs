#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Groups property setters that can be shared between multiple visual elements.
	/// </summary>
	[ContentProperty(nameof(Setters))]
	public sealed class Style : IStyle
	{
		internal const string StyleClassPrefix = "Microsoft.Maui.Controls.StyleClass.";

		readonly BindableProperty _basedOnResourceProperty;

		// One entry per element the style is applied to. Behaviors and Triggers attach to the
		// elements recorded here instead of tracking them separately.
		readonly ConditionalWeakTable<BindableObject, AppliedTarget> _targets = new();

		Style _basedOnStyle;

		string _baseResourceKey;

		AttachedCollection<Behavior> _behaviors;

		AttachedCollection<TriggerBase> _triggers;

		// Fields for lazy/trimmable styles
		readonly string _assemblyQualifiedTargetTypeName;
		readonly object _initializerLock = new();
		List<(BindableObject Target, SetterSpecificity Specificity)> _targetsAppliedDuringInitialization;
		bool _isInitialized;
		bool _settersReplacedBeforeInitialization;
		readonly List<Setter> _setters;
		Type _targetType;

		/// <summary>
		/// Initializes a new instance of the <see cref="Style"/> class.
		/// </summary>
		/// <param name="targetType">The type to which the style applies.</param>
		public Style([System.ComponentModel.TypeConverter(typeof(TypeTypeConverter))][Parameter("TargetType")] Type targetType) : this()
		{
			_targetType = targetType ?? throw new ArgumentNullException(nameof(targetType));
		}

		/// <summary>
		/// Creates a style that refers to its target type by name, so that the target type can be trimmed
		/// when the app never uses it. <see cref="TargetType"/> returns <see langword="null"/> in that case.
		/// This constructor is intended for source generator use only.
		/// </summary>
		/// <param name="assemblyQualifiedTargetTypeName">The assembly-qualified type name of the target type.</param>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public Style(string assemblyQualifiedTargetTypeName) : this()
		{
			_assemblyQualifiedTargetTypeName = assemblyQualifiedTargetTypeName ?? throw new ArgumentNullException(nameof(assemblyQualifiedTargetTypeName));
		}

		Style()
		{
			_setters = new List<Setter>();
			// Bound to this instance so implicit and class styles, not only an element's explicit
			// Style, refresh when the resource behind BaseResourceKey changes. The property
			// context can outlive the style, so don't retain the owner from the callback.
			var owner = new WeakReference<Style>(this);
			_basedOnResourceProperty = BindableProperty<Style>.CreateCompatible("BasedOnResource", typeof(Style), default(Style),
				propertyChanged: (bindable, oldValue, newValue) =>
				{
					if (owner.TryGetTarget(out var style))
						style.OnBasedOnResourceChanged(bindable, oldValue, newValue);
				});
			_basedOnResourceProperty.AcceptsNullResourceUpdates = true;
		}

		/// <summary>
		/// Sets the initializer that populates the style's Setters, Behaviors, and Triggers.
		/// This property is intended for source generator use only.
		/// </summary>
		/// <remarks>
		/// The initializer runs every time the style is applied and receives the style and the target
		/// element. It returns whether the target is an instance of the style's target type; the style is
		/// not applied to targets for which it returns <see langword="false"/>. The style argument is
		/// non-null until the first compatible target is seen; the initializer then populates the
		/// collections. Afterwards it is <see langword="null"/> and the initializer only checks the target.
		/// </remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public Func<Style, BindableObject, bool> LazyInitialization { internal get; set; }

		/// <summary>
		/// Gets or sets whether the style can be applied to types derived from <see cref="TargetType"/>.
		/// </summary>
		public bool ApplyToDerivedTypes { get; set; }

		/// <summary>
		/// Gets or sets the style from which this style inherits.
		/// </summary>
		public Style BasedOn
		{
			get { return _basedOnStyle; }
			set
			{
				if (_basedOnStyle == value)
					return;
				if (!ValidateBasedOn(value))
					throw new ArgumentException("BasedOn.TargetType is not compatible with TargetType");
				Style oldValue = _basedOnStyle;
				_basedOnStyle = value;
				BasedOnChanged(oldValue, value);
				if (value != null)
					BaseResourceKey = null;
			}
		}

		/// <summary>
		/// Gets or sets the resource key for the base style.
		/// </summary>
		public string BaseResourceKey
		{
			get { return _baseResourceKey; }
			set
			{
				if (_baseResourceKey == value)
					return;
				_baseResourceKey = value;
				//update all DynamicResources
				foreach (var target in (IEnumerable<KeyValuePair<BindableObject, AppliedTarget>>)_targets)
				{
					target.Key.RemoveDynamicResource(_basedOnResourceProperty);
					if (value != null)
						target.Key.SetDynamicResource(_basedOnResourceProperty, value);
				}
				if (value != null)
					BasedOn = null;
			}
		}

		/// <summary>
		/// Gets the collection of <see cref="Behavior"/> objects attached to this style.
		/// </summary>
		/// <remarks>
		/// When the <c>MauiXamlTrimmableStyles</c> MSBuild property is <c>true</c> (the default when
		/// <c>PublishAot</c> is <c>true</c>), styles declared in XAML and compiled by the XAML source generator
		/// are initialized lazily: the setters, behaviors and triggers declared in XAML are added the first
		/// time the style is applied to an instance of <see cref="TargetType"/> (or a derived type). Until
		/// then, this collection only contains items added from code. Such a style is never applied to
		/// elements that are not instances of <see cref="TargetType"/>; a warning is logged instead.
		/// </remarks>
		public IList<Behavior> Behaviors => _behaviors ??= new AttachedCollection<Behavior>(() => GetAttachedTargets(forTriggers: false));

		/// <summary>
		/// Gets or sets whether, when this style is applied as an implicit style, the implicit style for the same
		/// type defined further up the resource lookup chain (for example in a parent page or in
		/// <see cref="Application.Resources"/>) is also applied, with a lower priority than this style.
		/// </summary>
		/// <remarks>
		/// The outer implicit style can itself set <see cref="CanCascade"/> to keep cascading to the next one.
		/// </remarks>
		public bool CanCascade { get; set; }

		/// <summary>
		/// Gets or sets the class name for the style.
		/// </summary>
		public string Class { get; set; }

		/// <summary>
		/// Gets the collection of <see cref="Setter"/> objects that define the property values for this style.
		/// </summary>
		/// <remarks>
		/// When the <c>MauiXamlTrimmableStyles</c> MSBuild property is <c>true</c> (the default when
		/// <c>PublishAot</c> is <c>true</c>), styles declared in XAML and compiled by the XAML source generator
		/// are initialized lazily: the setters, behaviors and triggers declared in XAML are added the first
		/// time the style is applied to an instance of <see cref="TargetType"/> (or a derived type). Until
		/// then, this collection only contains items added from code. Such a style is never applied to
		/// elements that are not instances of <see cref="TargetType"/>; a warning is logged instead.
		/// </remarks>
		public IList<Setter> Setters => _setters;

		/// <summary>
		/// Gets the collection of <see cref="TriggerBase"/> objects attached to this style.
		/// </summary>
		/// <remarks>
		/// When the <c>MauiXamlTrimmableStyles</c> MSBuild property is <c>true</c> (the default when
		/// <c>PublishAot</c> is <c>true</c>), styles declared in XAML and compiled by the XAML source generator
		/// are initialized lazily: the setters, behaviors and triggers declared in XAML are added the first
		/// time the style is applied to an instance of <see cref="TargetType"/> (or a derived type). Until
		/// then, this collection only contains items added from code. Such a style is never applied to
		/// elements that are not instances of <see cref="TargetType"/>; a warning is logged instead.
		/// </remarks>
		public IList<TriggerBase> Triggers => _triggers ??= new AttachedCollection<TriggerBase>(() => GetAttachedTargets(forTriggers: true));

		/// <summary>
		/// Gets whether this style only applies to instances of its target type, as checked by the
		/// source-generated <see cref="LazyInitialization"/>.
		/// </summary>
		internal bool ChecksTargetType => LazyInitialization is not null;

		/// <summary>
		/// Populates a lazily initialized style for <paramref name="target"/> without applying it.
		/// </summary>
		internal void EnsureInitializedFor(BindableObject target)
		{
			var lazyInitialization = LazyInitialization;
			if (lazyInitialization is not null && !Volatile.Read(ref _isInitialized))
				TryInitialize(lazyInitialization, target, default, out _);
		}

		void IStyle.Apply(BindableObject bindable, SetterSpecificity specificity)
		{
			if (!CanApplyTo(bindable, specificity))
				return;

			// Resolve the base resource before registering the target so the initial lookup does
			// not run OnBasedOnResourceChanged in addition to the ApplyCore below.
			if (BaseResourceKey != null)
				bindable.SetDynamicResource(_basedOnResourceProperty, BaseResourceKey);

			AppliedTarget target;
			lock (_targets)
			{
				target = _targets.GetValue(bindable, static _ => new AppliedTarget());
				target.Specificity = specificity;
			}

			ApplyCore(bindable, target, BasedOn ?? GetBasedOnResource(bindable));
		}

		bool CanApplyTo(BindableObject bindable, SetterSpecificity specificity)
		{
			var lazyInitialization = LazyInitialization;
			if (lazyInitialization is null)
				return true;

			bool isCompatible;
			if (Volatile.Read(ref _isInitialized))
				isCompatible = lazyInitialization(null, bindable);
			else if (!TryInitialize(lazyInitialization, bindable, specificity, out isCompatible))
				return false;

			if (!isCompatible)
				LogTargetTypeMismatch(bindable);

			return isCompatible;
		}

		void LogTargetTypeMismatch(BindableObject bindable)
		{
			var message = $"Style TargetType {TargetTypeFullName} is not compatible with element target type {bindable.GetType()}. The style is not applied.";
			var logger = bindable is Element element
				? element.CreateLogger<Style>()
				: Application.Current?.FindMauiContext()?.CreateLogger<Style>();

			// Elements are often styled before the app has a MauiContext; don't drop the warning then.
			if (logger is null)
				Trace.WriteLine(message);
			else if (logger.IsEnabled(LogLevel.Warning))
				logger.Log(LogLevel.Warning, message);
		}

		// Runs the initializer for the first compatible target. Returns false when the style is applied again
		// from inside its own initializer; that target is applied once initialization completes.
		bool TryInitialize(Func<Style, BindableObject, bool> lazyInitialization, BindableObject bindable, SetterSpecificity specificity, out bool isCompatible)
		{
			List<(BindableObject Target, SetterSpecificity Specificity)> deferredTargets;
			lock (_initializerLock)
			{
				if (_isInitialized)
				{
					isCompatible = lazyInitialization(null, bindable);
					return true;
				}

				if (_targetsAppliedDuringInitialization is not null)
				{
					_targetsAppliedDuringInitialization.Add((bindable, specificity));
					isCompatible = false;
					return false;
				}

				_targetsAppliedDuringInitialization = new();
				var existingSetterCount = Setters.Count;
				var existingTriggerCount = _triggers?.Count ?? 0;
				var existingBehaviorCount = _behaviors?.Count ?? 0;
				try
				{
					isCompatible = lazyInitialization(this, bindable);
				}
				catch
				{
					// Don't leave partial content behind: the next apply runs the initializer again.
					RemoveFrom(Setters, existingSetterCount);
					RemoveFrom(_triggers, existingTriggerCount);
					RemoveFrom(_behaviors, existingBehaviorCount);
					throw;
				}
				finally
				{
					deferredTargets = _targetsAppliedDuringInitialization;
					_targetsAppliedDuringInitialization = null;
				}

				if (isCompatible)
				{
					// XAML-declared items precede items added to the style in code, matching eager initialization.
					// Setters replaced by Hot Reload before initialization already reflect the edited XAML.
					if (_settersReplacedBeforeInitialization)
						RemoveFrom(Setters, existingSetterCount);
					else
						MoveToFront(Setters, existingSetterCount);
					MoveToFront(_triggers, existingTriggerCount);
					MoveToFront(_behaviors, existingBehaviorCount);
					Volatile.Write(ref _isInitialized, true);
				}
			}

			foreach (var (target, targetSpecificity) in deferredTargets)
				((IStyle)this).Apply(target, targetSpecificity);

			return true;
		}

		static void RemoveFrom<T>(IList<T> items, int index)
		{
			if (items is null)
				return;
			for (var i = items.Count - 1; i >= index; i--)
				items.RemoveAt(i);
		}

		// Moves the items added from index existingCount onwards to the front, keeping their order.
		static void MoveToFront<T>(IList<T> items, int existingCount)
		{
			if (items is null)
				return;
			for (var index = 0; index < items.Count - existingCount; index++)
			{
				var item = items[existingCount + index];
				items.RemoveAt(existingCount + index);
				items.Insert(index, item);
			}
		}

		/// <summary>
		/// Gets the type to which this style applies.
		/// </summary>
		public Type TargetType => _targetType ??= ResolveTargetType();

		/// <summary>
		/// Attempts to resolve the target type from the assembly-qualified name.
		/// Returns null if the type was trimmed away.
		/// </summary>
		[UnconditionalSuppressMessage("Trimming", "IL2057:Unrecognized value passed to the parameter 'typeName' of method 'System.Type.GetType(String, Boolean)'",
			Justification = "Lazy styles intentionally allow target types to be trimmed. When a type is trimmed, TargetType returns null and the style is skipped at runtime. This enables the trimmer to remove unused styles.")]
		private Type ResolveTargetType()
		{
			Debug.Assert(_assemblyQualifiedTargetTypeName is not null, "Either _targetType or _assemblyQualifiedTargetTypeName must be set");
			return Type.GetType(_assemblyQualifiedTargetTypeName, throwOnError: false);
		}

		/// <summary>
		/// Gets the full name of the target type (namespace-qualified, without assembly).
		/// </summary>
		internal string TargetTypeFullName
		{
			get
			{
				// If we have the type already, use it (FullName may be null for special/generic types)
				if (_targetType?.FullName is not null)
					return _targetType.FullName;

				// Extract FullName from AQN: "Namespace.TypeName, AssemblyName, ..."
				// FullName is everything before the first comma
				Debug.Assert(_assemblyQualifiedTargetTypeName is not null, "Either _targetType or _assemblyQualifiedTargetTypeName must be set");

				var commaIndex = _assemblyQualifiedTargetTypeName.IndexOf(",", StringComparison.Ordinal);
				return commaIndex > 0
					? _assemblyQualifiedTargetTypeName.Substring(0, commaIndex)
					: _assemblyQualifiedTargetTypeName;
			}
		}

		void IStyle.UnApply(BindableObject bindable) => UnApply(bindable, null, null);

		internal void UnApply(BindableObject bindable, Style changedOwner, Style oldBase, Func<Style, bool> isRetained = null)
		{
			if (isRetained?.Invoke(this) == true)
				return;

			lock (_targets)
			{
				// Nothing was applied to targets this style rejected.
				if (!_targets.TryGetValue(bindable, out _))
					return;
			}

			// The dynamic resource value is already updated, but the old base is still applied.
			UnApplyCore(bindable, this == changedOwner ? oldBase : BasedOn ?? GetBasedOnResource(bindable), changedOwner, oldBase, isRetained);
			bindable.RemoveDynamicResource(_basedOnResourceProperty);
			lock (_targets)
			{
				_targets.Remove(bindable);
			}
		}

		internal bool CanBeAppliedTo(Type targetType)
		{
			// Use FullName comparison to avoid resolving the type (which may have been trimmed)
			if (targetType.FullName is not null && TargetTypeFullName == targetType.FullName)
				return true;
			if (!ApplyToDerivedTypes)
				return false;
			while (targetType != typeof(Element))
			{
				targetType = targetType.BaseType;
				if (targetType is null)
					return false;
				if (targetType.FullName is not null && TargetTypeFullName == targetType.FullName)
					return true;
			}
			return false;
		}

		void BasedOnChanged(Style oldValue, Style newValue)
		{
			foreach (var target in (IEnumerable<KeyValuePair<BindableObject, AppliedTarget>>)_targets)
			{
				UnApplyCore(target.Key, oldValue);
				ApplyCore(target.Key, target.Value, newValue);
				RefreshCssThickness(target.Key);
			}
		}

		Style GetBasedOnResource(BindableObject bindable) => bindable.GetValue((BindableProperty<Style>)_basedOnResourceProperty);

		void OnBasedOnResourceChanged(BindableObject bindable, Style oldValue, Style newValue)
		{
			AppliedTarget target;
			lock (_targets)
			{
				if (!_targets.TryGetValue(bindable, out target))
					return;
			}

			var mergedStyle = MergedStyle.Get(bindable);
			if (mergedStyle?.TryRefreshComposedClassStyles(this, oldValue, newValue) == true)
			{
				RefreshCssThickness(bindable);
				return;
			}

			void RefreshOwner()
			{
				UnApplyCore(bindable, oldValue);
				ApplyCore(bindable, target, newValue);
			}

			void RefreshNestedOwner()
			{
				var specificity = target.Specificity;
				var baseSpecificity = specificity.AsBaseStyle();
				bool keepReplacement = newValue?.HasHigherSpecificity(bindable, baseSpecificity) == true;
				if (!keepReplacement && newValue?.MayAttachTriggers() == true)
				{
					RefreshOwner();
					return;
				}

				// Don't promote this style's triggers above the outer implicit style.
				foreach (var setter in _setters)
					setter.UnApply(bindable, specificity);
				oldValue?.UnApply(bindable, null, null, mergedStyle.ContainsStyle);
				if (newValue is not null && !keepReplacement)
				{
					((IStyle)newValue).UnApply(bindable);
					((IStyle)newValue).Apply(bindable, baseSpecificity);
				}
				foreach (var setter in _setters)
					setter.Apply(bindable, specificity);
			}

			if (mergedStyle?.TryRefreshImplicitSettersAbove(this, RefreshNestedOwner) != true)
			{
				RefreshOwner();
				RefreshCssThickness(bindable);
			}
		}

		static void RefreshCssThickness(BindableObject target)
		{
			if (RuntimeFeature.IsCssEnabled && RuntimeFeature.IsEnhancedCssEnabled && target is Element element)
				StyleSheets.CssCascade.OnImplicitStyleChanged(element);
		}

		sealed class AppliedTarget
		{
			public SetterSpecificity Specificity;

			public bool BehaviorsAttached;
			public bool TriggersAttached;
		}

		IEnumerable<BindableObject> GetAttachedTargets(bool forTriggers)
		{
			List<BindableObject> attachedTargets = null;
			lock (_targets)
			{
				foreach (var target in (IEnumerable<KeyValuePair<BindableObject, AppliedTarget>>)_targets)
				{
					if (forTriggers ? target.Value.TriggersAttached : target.Value.BehaviorsAttached)
						(attachedTargets ??= new()).Add(target.Key);
				}
			}
			return attachedTargets ?? (IEnumerable<BindableObject>)Array.Empty<BindableObject>();
		}

		void ApplyCore(BindableObject bindable, AppliedTarget target, Style basedOn)
		{
			var specificity = target.Specificity;
			if (basedOn != null)
			{
				((IStyle)basedOn).UnApply(bindable);
				((IStyle)basedOn).Apply(bindable, specificity.AsBaseStyle());
			}

			foreach (Setter setter in _setters)
				setter.Apply(bindable, specificity);

			// Behavior callbacks can mutate Triggers before its attachment phase begins.
			target.BehaviorsAttached = true;
			_behaviors?.AttachTo(bindable);
			target.TriggersAttached = true;
			_triggers?.AttachTo(bindable);
		}

		void UnApplyCore(BindableObject bindable, Style basedOn, Style changedOwner = null, Style oldBase = null, Func<Style, bool> isRetained = null)
		{
			AppliedTarget target;
			lock (_targets)
			{
				if (!_targets.TryGetValue(bindable, out target))
					return;
			}

			if (target.TriggersAttached)
			{
				_triggers?.DetachFrom(bindable);
				// Stop exposing this target to trigger mutations before behavior detach callbacks run.
				target.TriggersAttached = false;
			}
			if (target.BehaviorsAttached)
			{
				_behaviors?.DetachFrom(bindable);
				target.BehaviorsAttached = false;
			}

			foreach (Setter setter in _setters)
				setter.UnApply(bindable, target.Specificity);

			basedOn?.UnApply(bindable, changedOwner, oldBase, isRetained);
		}

		/// <summary>
		/// Replaces the setters of this style and reapplies them to every element the style is
		/// currently applied to (including elements reached through a derived style). Used by
		/// XAML Hot Reload so existing consumers observe edited setter values without being
		/// re-resolved. Triggers and behaviors are left untouched.
		/// </summary>
		internal void ReplaceSetters(IEnumerable<Setter> setters)
		{
			var newSetters = new List<Setter>(setters);
			var targets = new List<(BindableObject Target, SetterSpecificity Specificity)>();
			lock (_targets)
			{
				foreach (var target in (IEnumerable<KeyValuePair<BindableObject, AppliedTarget>>)_targets)
					targets.Add((target.Key, target.Value.Specificity));
			}

			foreach (var (target, specificity) in targets)
				foreach (Setter setter in _setters)
					setter.UnApply(target, specificity);

			Setters.Clear();
			foreach (var setter in newSetters)
				Setters.Add(setter);

			if (LazyInitialization is not null)
			{
				lock (_initializerLock)
				{
					if (!_isInitialized)
						_settersReplacedBeforeInitialization = true;
				}
			}

			foreach (var (target, specificity) in targets)
			{
				var mergedStyle = MergedStyle.Get(target);
				if (mergedStyle != null && mergedStyle.ContainsStyle(this))
					mergedStyle.Reapply();
				else
					foreach (Setter setter in _setters)
						setter.Apply(target, specificity);
			}
		}

		internal bool ContainsStyle(Style style, BindableObject target)
			=> ReferenceEquals(this, style) || (BasedOn ?? GetBasedOnResource(target))?.ContainsStyle(style, target) == true;

		internal Style GetEffectiveBase(BindableObject target) => BasedOn ?? GetBasedOnResource(target);

		internal void RestoreImplicitSetterChain(BindableObject target, Func<Style, bool> usesHigherLayer)
		{
			if (usesHigherLayer(this) || !_targets.TryGetValue(target, out var applied))
				return;

			foreach (var setter in _setters)
				setter.UnApply(target, applied.Specificity);
			GetEffectiveBase(target)?.RestoreImplicitSetterChain(target, usesHigherLayer);

			// Implicit inheritance shares one specificity. Rebuild base-first without reattaching triggers.
			var specificity = new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0);
			lock (_targets)
			{
				if (!_targets.TryGetValue(target, out applied))
					return;
				applied.Specificity = specificity;
			}
			foreach (var setter in _setters)
				setter.Apply(target, specificity);
		}

		internal bool RefreshSettersAbove(BindableObject target, Style owner, Action refreshOwner)
		{
			if (this == owner)
			{
				refreshOwner();
				return true;
			}

			var baseStyle = BasedOn ?? GetBasedOnResource(target);
			if (baseStyle is null)
				return false;

			// Implicit inheritance shares setter slots. Clear derived setters first and restore
			// them last without reattaching their triggers or behaviors.
			SetterSpecificity? specificity = _targets.TryGetValue(target, out var applied) ? applied.Specificity : null;
			if (specificity is { } previous)
				foreach (var setter in _setters)
					setter.UnApply(target, previous);

			var refreshed = baseStyle.RefreshSettersAbove(target, owner, refreshOwner);

			if (specificity is { } restored && _targets.TryGetValue(target, out _))
				foreach (var setter in _setters)
					setter.Apply(target, restored);
			return refreshed;
		}

		internal bool MayAttachTriggers()
			=> _triggers is { Count: > 0 }
				|| (LazyInitialization is not null && !Volatile.Read(ref _isInitialized))
				|| BaseResourceKey is not null
				|| BasedOn?.MayAttachTriggers() == true;

		internal void UnApplyClassSetters(BindableObject target, Style owner, Style oldBase, Func<Style, bool> isRetained)
		{
			SetterSpecificity specificity;
			lock (_targets)
			{
				if (!_targets.TryGetValue(target, out var applied))
					return;
				specificity = applied.Specificity;
			}

			foreach (var setter in _setters)
				setter.UnApply(target, specificity);

			if (this == owner)
				// A surviving class clears and restores any retained ancestor in the setter passes.
				oldBase?.UnApply(target, null, null, isRetained);
			else
				(BasedOn ?? GetBasedOnResource(target))?.UnApplyClassSetters(target, owner, oldBase, isRetained);
		}

		internal void ApplyClassSetters(BindableObject target, Style owner, Style newBase)
		{
			SetterSpecificity specificity;
			lock (_targets)
			{
				if (!_targets.TryGetValue(target, out var applied))
					return;
				specificity = applied.Specificity;
			}

			if (this == owner)
			{
				var baseSpecificity = specificity.AsBaseStyle();
				if (newBase is not null && !newBase.HasHigherSpecificity(target, baseSpecificity))
				{
					((IStyle)newBase).UnApply(target);
					((IStyle)newBase).Apply(target, baseSpecificity);
				}
			}
			else
				(BasedOn ?? GetBasedOnResource(target))?.ApplyClassSetters(target, owner, newBase);

			foreach (var setter in _setters)
				setter.Apply(target, specificity);
		}

		bool HasHigherSpecificity(BindableObject target, SetterSpecificity specificity)
		{
			lock (_targets)
				return _targets.TryGetValue(target, out var existing) && existing.Specificity > specificity;
		}

		/// <summary>
		/// Validates that BasedOn.TargetType is compatible with this style's TargetType.
		/// Returns true if validation passes or cannot be performed (types trimmed).
		/// </summary>
		bool ValidateBasedOn(Style value)
		{
			if (value is null)
				return true;

			// If either type was trimmed, we can't validate - allow it and let runtime handle it
			var basedOnTargetType = value.TargetType;
			var thisTargetType = TargetType;

			if (basedOnTargetType is null || thisTargetType is null)
				return true;

			return basedOnTargetType.IsAssignableFrom(thisTargetType);
		}
	}
}