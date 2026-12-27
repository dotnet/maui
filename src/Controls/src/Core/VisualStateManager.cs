#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Manages visual states for controls (Normal, Focused, Disabled, etc.) and transitions between them.
	/// </summary>
	public static class VisualStateManager
	{
		public class CommonStates
		{
			public const string Normal = "Normal";
			public const string Disabled = "Disabled";
			public const string Focused = "Focused";
			public const string Selected = "Selected";
			public const string PointerOver = "PointerOver";
			internal const string Unfocused = "Unfocused";
		}

		/// <summary>Bindable property for attached property <c>VisualStateGroups</c>.</summary>
		[BindableProperty<VisualStateGroupList>]
		public static readonly BindableProperty VisualStateGroupsProperty =
			BindableProperty<VisualStateGroupList>.CreateCompatible("VisualStateGroups", typeof(VisualElement),
				defaultValue: null, propertyChanged: VisualStateGroupsPropertyChanged,
				defaultValueCreator: bindable => new VisualStateGroupList(true) { VisualElement = (VisualElement)bindable }).WithDeferredDefaultValueCreation();

		static void VisualStateGroupsPropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			if (oldValue is VisualStateGroupList { VisualElement: { } } oldVisualStateGroupList)
			{
				foreach (var group in oldVisualStateGroupList)
				{
					oldVisualStateGroupList.OnGroupRemoving(group);
				}
				oldVisualStateGroupList.VisualElement = null;
			}

			var visualElement = (VisualElement)bindable;

			if (newValue != null)
				((VisualStateGroupList)newValue).VisualElement = visualElement;

			visualElement.ChangeVisualState();

			UpdateStateTriggers(visualElement);

			// Attach state triggers from the incoming groups if the element is already in a Window.
			// Normally triggers are attached via VisualElement.InvalidateStateTriggers(true) when the
			// element joins a Window, but that event has already fired before this replacement occurs.
			if (newValue != null && visualElement.Window != null)
			{
				visualElement.InvalidateStateTriggers(true);
			}
		}

		/// <summary>
		/// Gets the collection of <see cref="VisualStateGroup"/> objects associated with the specified <paramref name="visualElement"/>.
		/// </summary>
		/// <param name="visualElement">The visual element to get visual state groups from.</param>
		/// <returns>The collection of visual state groups.</returns>
		public static VisualStateGroupList GetVisualStateGroups(VisualElement visualElement)
			=> visualElement.GetValue((BindableProperty<VisualStateGroupList>)VisualStateGroupsProperty);

		/// <summary>
		/// Sets the collection of <see cref="VisualStateGroup"/> objects for the specified <paramref name="visualElement"/>.
		/// </summary>
		/// <param name="visualElement">The visual element to set visual state groups on.</param>
		/// <param name="value">The collection of visual state groups to set.</param>
		public static void SetVisualStateGroups(VisualElement visualElement, VisualStateGroupList value)
			=> visualElement.SetValue((BindableProperty<VisualStateGroupList>)VisualStateGroupsProperty, value);

		/// <summary>
		/// Transitions the <paramref name="visualElement"/> to the specified visual state.
		/// </summary>
		/// <param name="visualElement">The visual element to transition.</param>
		/// <param name="name">The name of the visual state to transition to.</param>
		/// <returns><see langword="true"/> if the transition was successful; otherwise, <see langword="false"/>.</returns>
		public static bool GoToState(VisualElement visualElement, string name)
			=> GoToState(visualElement, name, force: false);

		internal static bool GoToState(VisualElement visualElement, string name, bool force)
		{
			var context = visualElement.GetContext(VisualStateGroupsProperty);
			if (context is null)
			{
				return false;
			}

			var vsgSpecificityValue = context.Values.GetSpecificityAndValue();
			var groups = (VisualStateGroupList)vsgSpecificityValue.Value;
			if (groups?.IsDefault != false)
			{
				return false;
			}

			var vsgSpecificity = vsgSpecificityValue.Key;
			groups.Specificity = vsgSpecificity;

			var baseSpecificity = vsgSpecificity.CopyStyle(1, 0, 0, 0);

			// Typed iteration: the class's public enumerator is the internal list's, boxed as an interface.
			if (groups.Groups is not { } groupList)
			{
				return false;
			}

			foreach (VisualStateGroup group in groupList)
			{
				// See if this group contains the new state
				var target = group.GetState(name);
				if (target == null)
				{
					continue;
				}

				if (group.CurrentState?.Name == name && !force)
				{
					// We're already in the target state; nothing else to do
					return true;
				}

				// If we've got a new state to transition to, unapply the setters from the current state
				if (group.CurrentState != null)
				{
					// Mirror the apply logic: use the same promoted specificity for system-driven states.
					var unapplySpecificity = IsSystemDrivenState(group.CurrentState.Name)
						? baseSpecificity.WithFullVsmPriority()
						: baseSpecificity;
					group.CurrentState.UnApplySetters(visualElement, unapplySpecificity);
				}

				// Update the current state
				group.CurrentState = target;

				// For system-driven states (Disabled, Focused, Selected, PointerOver, Unfocused),
				// promote implicit VSM to full VSM priority so it can override locally-set values.
				// Normal state and custom developer-defined states keep downgraded priority (#18103, #34363).
				var applySpecificity = IsSystemDrivenState(name)
					? baseSpecificity.WithFullVsmPriority()
					: baseSpecificity;

				// Apply the setters from the new state
				target.ApplySetters(visualElement, applySpecificity);

				return true;
			}

			return false;
		}

		/// <summary>
		/// Returns <see langword="true"/> for states that the MAUI framework drives automatically
		/// (Disabled, Focused, Unfocused, Selected, PointerOver, Pressed).
		/// Only these states promote an implicit-style VSM setter to full VSM priority (fix for #34363),
		/// preventing custom developer-defined states from unexpectedly overriding manually-set values.
		/// </summary>
		static bool IsSystemDrivenState(string stateName) =>
			stateName == CommonStates.Disabled ||
			stateName == CommonStates.Focused ||
			stateName == CommonStates.Unfocused ||
			stateName == CommonStates.Selected ||
			stateName == CommonStates.PointerOver ||
			stateName == ButtonElement.PressedVisualState;

		internal static void UnapplyState(VisualElement visualElement, VisualState state, SetterSpecificity vsgSpecificity)
		{
			var baseSpecificity = vsgSpecificity.CopyStyle(1, 0, 0, 0);
			var unapplySpecificity = IsSystemDrivenState(state.Name)
				? baseSpecificity.WithFullVsmPriority()
				: baseSpecificity;

			state.UnApplySetters(visualElement, unapplySpecificity);
		}

		/// <summary>
		/// Determines whether the specified <paramref name="element"/> has any visual state groups defined.
		/// </summary>
		/// <param name="element">The visual element to check.</param>
		/// <returns><see langword="true"/> if the element has visual state groups; otherwise, <see langword="false"/>.</returns>
		public static bool HasVisualStateGroups(this VisualElement element)
		{
			if (!element.IsSet(VisualStateGroupsProperty))
				return false;

			if (GetVisualStateGroups(element) is VisualStateGroupList vsgl)
				return !vsgl.IsDefault;

			return true;
		}

		/// <summary>
		/// Forces unapply and reapply of the current visual state setters for the specified <paramref name="visualElement"/>.
		/// This method is intended for infrastructure use (e.g., Hot Reload) and should not be used in application code.
		/// </summary>
		/// <param name="visualElement">The visual element whose visual states should be reapplied.</param>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static void InvalidateVisualStates(VisualElement visualElement)
		{
			var context = visualElement.GetContext(VisualStateGroupsProperty);
			if (context is null)
			{
				return;
			}

			var vsgSpecificityValue = context.Values.GetSpecificityAndValue();
			var groups = (VisualStateGroupList)vsgSpecificityValue.Value;
			if (groups?.IsDefault != false)
			{
				return;
			}

			var vsgSpecificity = vsgSpecificityValue.Key;
			// Build a VSM setter specificity that preserves the style origin so setters
			// are unapplied/reapplied at the correct priority level.
			var specificity = vsgSpecificity.CopyStyle(extras: 1, manual: 0, isDynamicResource: 0, isBinding: 0);

			if (groups.Groups is not { } groupList)
			{
				return;
			}

			foreach (VisualStateGroup group in groupList)
			{
				if (group.CurrentState is not { } state)
				{
					continue;
				}

				state.UnApplySetters(visualElement, specificity);
				state.ApplySetters(visualElement, specificity);
			}
		}

		internal static void UpdateStateTriggers(VisualElement visualElement)
		{
			var groups = visualElement.GetValue((BindableProperty<VisualStateGroupList>)VisualStateGroupsProperty);

			if (groups?.Groups is not { } groupList)
			{
				return;
			}

			foreach (VisualStateGroup group in groupList)
			{
				group.VisualElement = visualElement;
				group.UpdateStateTriggers();
			}
		}
	}

	/// <summary>
	/// A list of <see cref="VisualStateGroup"/> objects that enforces unique group and state names.
	/// </summary>
	public class VisualStateGroupList : IList<VisualStateGroup>
	{
		// Created on first mutation: most elements only ever see the empty default list.
		WatchList<VisualStateGroup> _internalList;

		// Typed access, so that foreach uses the struct enumerator.
		internal WatchList<VisualStateGroup> Groups => _internalList;
		internal bool IsDefault { get; private set; }

		// Used to check for duplicate names in large lists; we keep it around because it's cheaper to create it once
		// and clear it than to create one every time we need to validate. Lists cloned for each styled element
		// usually have a handful of names, which are checked without it.
		HashSet<string> _names;

		const int LinearNameCheckLimit = 16;

		WatchList<VisualStateGroup> InternalList => _internalList ??= new WatchList<VisualStateGroup>(ValidateAndNotify, OnGroupAdded, OnGroupRemoving);

		void Validate(IList<VisualStateGroup> groups)
		{
			var groupCount = groups.Count;

			if (groupCount > LinearNameCheckLimit)
			{
				_names ??= new HashSet<string>(StringComparer.Ordinal);
				_names.Clear();

				// Using a for loop to avoid allocating an enumerator
				for (int n = 0; n < groupCount; n++)
				{
					// HashSet will return false if the string is already in the set
					if (!_names.Add(groups[n].Name))
					{
						throw new InvalidOperationException("VisualStateGroup Names must be unique");
					}
				}
			}
			else
			{
				// Starting at the second group: a single group can't have a duplicate name
				for (int n = 1; n < groupCount; n++)
				{
					var name = groups[n].Name;
					for (int m = 0; m < n; m++)
					{
						if (string.Equals(groups[m].Name, name, StringComparison.Ordinal))
						{
							throw new InvalidOperationException("VisualStateGroup Names must be unique");
						}
					}
				}
			}

			// State names must be unique within this group list, so we'll iterate over all the groups
			// and their states and check for duplicate state names; we throw an exception if a duplicate shows up

			var totalStateCount = 0;
			for (int groupIndex = 0; groupIndex < groupCount; groupIndex++)
			{
				totalStateCount += groups[groupIndex].States.Count;
			}

			var useSet = totalStateCount > LinearNameCheckLimit;
			if (useSet)
			{
				_names ??= new HashSet<string>(StringComparer.Ordinal);
				_names.Clear();
			}

			// Using nested for loops to avoid allocating enumerators
			for (int groupIndex = 0; groupIndex < groupCount; groupIndex++)
			{
				// Cache the group lookup and states count; it's ugly, but it speeds things up a lot
				var group = groups[groupIndex];
				group.VisualElement = VisualElement;
				group.UpdateStateTriggers();

				var states = group.States;
				var stateCount = states.Count;

				for (int stateIndex = 0; stateIndex < stateCount; stateIndex++)
				{
					var name = states[stateIndex].Name;
					// HashSet will return false if the string is already in the set
					if (useSet ? !_names.Add(name) : ContainsStateName(groups, groupIndex, stateIndex, name))
					{
						throw new InvalidOperationException("VisualState Names must be unique");
					}
				}
			}
		}

		// Whether a state before the given one (in this group or an earlier group) has the given name.
		static bool ContainsStateName(IList<VisualStateGroup> groups, int groupIndex, int stateIndex, string name)
		{
			for (int g = 0; g <= groupIndex; g++)
			{
				var states = groups[g].States;
				var count = g == groupIndex ? stateIndex : states.Count;
				for (int s = 0; s < count; s++)
				{
					if (string.Equals(states[s].Name, name, StringComparison.Ordinal))
					{
						return true;
					}
				}
			}

			return false;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="VisualStateGroupList"/> class.
		/// </summary>
		public VisualStateGroupList() : this(false)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="VisualStateGroupList"/> class with the specified default state.
		/// </summary>
		/// <param name="isDefault">Indicates whether this list represents the default visual state groups.</param>
		public VisualStateGroupList(bool isDefault)
		{
			IsDefault = isDefault;
		}

		void OnGroupAdded(VisualStateGroup group)
		{
			group.StatesChanged += ValidateAndNotify;
			group.VisualElement = VisualElement;

			if (VisualElement?.Window == null)
			{
				return;
			}

			foreach (var state in group.StateList)
			{
				foreach (var trigger in state.StateTriggerList)
				{
					trigger.SendAttached();
				}
			}
		}

		internal void OnGroupRemoving(VisualStateGroup group)
		{
			foreach (var state in group.StateList)
			{
				foreach (var trigger in state.StateTriggerList)
				{
					trigger.SendDetached();
				}
			}

			if (group.CurrentState is { } currentState)
			{
				if (group.VisualElement is { } visualElement)
				{
					VisualStateManager.UnapplyState(visualElement, currentState, Specificity);
				}

				group.CurrentState = null;
			}

			group.StatesChanged -= ValidateAndNotify;
			group.VisualElement = null;
		}

		void ValidateAndNotify(object sender, EventArgs eventArgs)
		{
			ValidateAndNotify(InternalList);
		}

		void ValidateAndNotify(IList<VisualStateGroup> groups)
		{
			if (groups.Count > 0)
				IsDefault = false;

			Validate(groups);
			OnStatesChanged();
		}

		/// <inheritdoc />
		public IEnumerator<VisualStateGroup> GetEnumerator()
		{
			return _internalList?.GetEnumerator() ?? ((IEnumerable<VisualStateGroup>)Array.Empty<VisualStateGroup>()).GetEnumerator();
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return GetEnumerator();
		}

		/// <inheritdoc />
		public void Add(VisualStateGroup item)
		{
			if (item == null)
			{
				throw new ArgumentNullException(nameof(item));
			}

			// If a group with the same name already exists (e.g., set by an implicit style),
			// remove it so the explicitly-added group takes precedence.
			if (!string.IsNullOrEmpty(item.Name))
			{
				for (int i = Count - 1; i >= 0; i--)
				{
					if (string.Equals(_internalList[i].Name, item.Name, StringComparison.Ordinal))
					{
						RemoveAt(i);
						break;
					}
				}
			}

			InternalList.Add(item);
		}

		/// <inheritdoc />
		public void Clear()
		{
			_internalList?.Clear();
		}

		/// <inheritdoc />
		public bool Contains(VisualStateGroup item)
		{
			return _internalList?.Contains(item) ?? false;
		}

		/// <inheritdoc />
		public void CopyTo(VisualStateGroup[] array, int arrayIndex)
		{
			InternalList.CopyTo(array, arrayIndex);
		}

		/// <inheritdoc />
		public bool Remove(VisualStateGroup item)
		{
			if (item == null)
			{
				throw new ArgumentNullException(nameof(item));
			}

			return _internalList?.Remove(item) ?? false;
		}

		/// <inheritdoc />
		public int Count => _internalList?.Count ?? 0;

		/// <inheritdoc />
		public bool IsReadOnly => false;

		/// <inheritdoc />
		public int IndexOf(VisualStateGroup item)
		{
			return _internalList?.IndexOf(item) ?? -1;
		}

		/// <inheritdoc />
		public void Insert(int index, VisualStateGroup item)
		{
			if (item == null)
			{
				throw new ArgumentNullException(nameof(item));
			}

			InternalList.Insert(index, item);
		}

		/// <inheritdoc />
		public void RemoveAt(int index)
		{
			InternalList.RemoveAt(index);
		}

		public VisualStateGroup this[int index]
		{
			get => InternalList[index];
			set
			{
				if (value == null)
				{
					throw new ArgumentNullException(nameof(value));
				}

				var oldItem = InternalList[index];
				if (ReferenceEquals(oldItem, value))
				{
					return;
				}

				_internalList[index] = value;
			}
		}

		WeakReference<VisualElement> _visualElement;
		internal VisualElement VisualElement
		{
			get
			{
				if (_visualElement == null)
					return null;
				_visualElement.TryGetTarget(out var ve);
				return ve;
			}
			set => WeakReferenceExtensions.SetWeakTarget(ref _visualElement, value);
		}

		internal SetterSpecificity Specificity { get; set; }

		void OnStatesChanged()
		{
			VisualElement?.ChangeVisualState();
		}

		public override bool Equals(object obj) => Equals(obj as VisualStateGroupList);
		bool Equals(VisualStateGroupList other)
		{
			if (other is null)
				return false;
			if (Object.ReferenceEquals(this, other))
				return true;
			if (Count != other.Count)
				return false;
			for (var i = 0; i < Count; i++)
				if (!this[i].Equals(other[i]))
					return false;
			return true;
		}

		public override int GetHashCode()
		{
			unchecked
			{
				var hash = 41;
				for (var i = 0; i < Count; i++)
					hash = (hash * 43) ^ this[i].GetHashCode();
				return hash;
			}
		}

	}

	/// <summary>
	/// Contains a collection of mutually exclusive <see cref="VisualState"/> objects and the setters to apply when transitioning between them.
	/// </summary>
	[RuntimeNameProperty(nameof(Name))]
	[ContentProperty(nameof(States))]
	public sealed class VisualStateGroup
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="VisualStateGroup"/> class.
		/// </summary>
		public VisualStateGroup()
		{
			_states = new WatchList<VisualState>(OnStatesCollectionChanged, OnStateAdded, OnStateRemoving);
		}

		/// <summary>
		/// Gets or sets the type that this visual state group targets.
		/// </summary>
		public Type TargetType { get; set; }

		/// <summary>
		/// Gets or sets the name of the visual state group.
		/// </summary>
		public string Name { get; set; }

		/// <summary>
		/// Gets the collection of <see cref="VisualState"/> objects in this group.
		/// </summary>
		public IList<VisualState> States => _states;

		readonly WatchList<VisualState> _states;

		// Typed access, so that foreach uses the struct enumerator.
		internal WatchList<VisualState> StateList => _states;

		/// <summary>
		/// Gets the currently active <see cref="VisualState"/> in this group.
		/// </summary>
		public VisualState CurrentState { get; internal set; }

		WeakReference<VisualElement> _visualElement;
		internal VisualElement VisualElement
		{
			get
			{
				if (_visualElement == null)
					return null;
				_visualElement.TryGetTarget(out var ve);
				return ve;
			}
			set => WeakReferenceExtensions.SetWeakTarget(ref _visualElement, value);
		}

		internal VisualState GetState(string name)
		{
			foreach (VisualState state in _states)
			{
				if (string.Equals(state.Name, name, StringComparison.Ordinal))
				{
					return state;
				}
			}

			return null;
		}

		internal bool HasStateTriggers()
		{
			foreach (VisualState state in _states)
			{
				if (state.StateTriggerList.Count > 0)
				{
					return true;
				}
			}

			return false;
		}

		internal VisualState GetActiveTrigger()
		{
			VisualState firstState = null;
			StateTriggerBase firstTrigger = null;
			List<StateTriggerBase> conflicts = null;

			for (var stateIndex = 0; stateIndex < _states.Count; stateIndex++)
			{
				var state = _states[stateIndex];
				foreach (var trigger in state.StateTriggerList)
				{
					if (!trigger.IsActive)
						continue;

					if (firstTrigger is null)
					{
						firstTrigger = trigger;
						firstState = state;
						continue;
					}

					conflicts ??= new List<StateTriggerBase> { firstTrigger };
					conflicts.Add(trigger);
				}
			}

			return conflicts is null ? firstState : ResolveStateTriggersConflict(conflicts);
		}

		VisualState ResolveStateTriggersConflict(List<StateTriggerBase> conflicts)
		{
			// Custom triggers take precedence here only if at least two are active.
			StateTriggerBase firstCustomTrigger = null;
			foreach (var conflict in conflicts)
			{
				if (conflict is AdaptiveTrigger)
					continue;

				if (firstCustomTrigger is not null)
					return firstCustomTrigger.VisualState;

				firstCustomTrigger = conflict;
			}

			// First trigger with the largest value, as OrderByDescending(...).FirstOrDefault() would return.
			AdaptiveTrigger latestMinWindowWidthAdaptiveTrigger = null;
			foreach (var conflict in conflicts)
			{
				if (conflict is AdaptiveTrigger trigger && trigger.MinWindowWidth != -1d &&
					(latestMinWindowWidthAdaptiveTrigger is null || trigger.MinWindowWidth > latestMinWindowWidthAdaptiveTrigger.MinWindowWidth))
					latestMinWindowWidthAdaptiveTrigger = trigger;
			}

			if (latestMinWindowWidthAdaptiveTrigger != null)
				return latestMinWindowWidthAdaptiveTrigger.VisualState;

			AdaptiveTrigger latestMinWindowHeightAdaptiveTrigger = null;
			foreach (var conflict in conflicts)
			{
				if (conflict is AdaptiveTrigger trigger && trigger.MinWindowHeight != -1d &&
					(latestMinWindowHeightAdaptiveTrigger is null || trigger.MinWindowHeight > latestMinWindowHeightAdaptiveTrigger.MinWindowHeight))
					latestMinWindowHeightAdaptiveTrigger = trigger;
			}

			if (latestMinWindowHeightAdaptiveTrigger != null)
				return latestMinWindowHeightAdaptiveTrigger.VisualState;

			return default;
		}

		internal VisualStateGroup Clone()
		{
			var clone = new VisualStateGroup { TargetType = TargetType, Name = Name, CurrentState = CurrentState };

			foreach (VisualState state in _states)
			{
				state.VisualStateGroup = clone;
				clone.States.Add(state.Clone());
			}

			if (VisualDiagnostics.IsEnabled && VisualDiagnostics.GetSourceInfo(this) is SourceInfo info)
				VisualDiagnostics.RegisterSourceInfo(clone, info.SourceUri, info.LineNumber, info.LinePosition);

			return clone;
		}

		internal void UpdateStateTriggers()
		{
			if (VisualElement == null)
				return;

			bool hasStateTriggers = HasStateTriggers();

			if (!hasStateTriggers)
				return;

			var newStateTrigger = GetActiveTrigger();

			if (newStateTrigger == null)
				return;

			var oldStateTrigger = CurrentState;

			if (newStateTrigger == oldStateTrigger)
				return;

			VisualStateManager.GoToState(VisualElement, newStateTrigger.Name);
		}

		internal event EventHandler StatesChanged;

		void OnStatesCollectionChanged(List<VisualState> states)
		{
			if (states.Exists(state => string.IsNullOrEmpty(state.Name)))
			{
				throw new InvalidOperationException("State names may not be null or empty");
			}

			foreach (var state in states)
			{
				state.VisualStateGroup = this;
			}

			StatesChanged?.Invoke(this, EventArgs.Empty);
		}

		void OnStateAdded(VisualState state)
		{
			if (VisualElement is not { Window: not null } visualElement ||
				VisualStateManager.GetVisualStateGroups(visualElement) is not VisualStateGroupList groups ||
				!groups.Any(group => ReferenceEquals(group, this)))
			{
				return;
			}

			foreach (var trigger in state.StateTriggerList)
			{
				trigger.SendAttached();
			}
		}

		void OnStateRemoving(VisualState state)
		{
			if (CurrentState == state)
			{
				if (VisualElement is { } visualElement &&
					VisualStateManager.GetVisualStateGroups(visualElement) is VisualStateGroupList groups &&
					groups.Any(group => ReferenceEquals(group, this)))
				{
					VisualStateManager.UnapplyState(visualElement, state, groups.Specificity);
				}

				CurrentState = null;
			}

			foreach (var trigger in state.StateTriggerList)
			{
				trigger.SendDetached();
			}

			state.VisualStateGroup = null;
		}

		public override bool Equals(object obj) => Equals(obj as VisualStateGroup);

		bool Equals(VisualStateGroup other)
		{
			if (other is null)
				return false;
			if (object.ReferenceEquals(this, other))
				return true;
			if (Name != other.Name)
				return false;
			if (TargetType != other.TargetType)
				return false;
			if (States.Count != other.States.Count)
				return false;
			for (var i = 0; i < States.Count; i++)
				if (!States[i].Equals(other.States[i]))
					return false;
			return true;
		}

		public override int GetHashCode()
		{
			unchecked
			{
				var hash = (Name, TargetType).GetHashCode();
				for (var i = 0; i < States.Count; i++)
					hash = (hash * 43) ^ States[i].GetHashCode();
				return hash;
			}
		}
	}

	/// <summary>
	/// Represents a named visual state with setters and triggers that define the appearance of a control.
	/// </summary>
	[RuntimeNameProperty(nameof(Name))]
	public sealed class VisualState
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="VisualState"/> class.
		/// </summary>
		public VisualState()
		{
		}

		/// <summary>
		/// Gets or sets the name of the visual state (e.g., "Normal", "Focused", "Disabled").
		/// </summary>
		public string Name { get; set; }

		// Both collections are created on first access: many states (and their per-element clones) have
		// no setters and almost none have state triggers.
		SetterCollection _setters;
		WatchList<StateTriggerBase> _stateTriggers;

		/// <summary>
		/// Gets the collection of <see cref="Setter"/> objects that define property values for this state.
		/// </summary>
		public IList<Setter> Setters => _setters ??= new SetterCollection();

		// Read-only access that doesn't create the collection.
		internal int SetterCount => _setters?.Count ?? 0;

		/// <summary>
		/// Gets the collection of <see cref="StateTriggerBase"/> objects that activate this state.
		/// </summary>
		public IList<StateTriggerBase> StateTriggers => _stateTriggers ??= new WatchList<StateTriggerBase>(OnStateTriggersChanged, onItemRemoving: OnStateTriggerRemoving);

		static readonly List<StateTriggerBase> s_noStateTriggers = new(0);

		// Read-only access that doesn't create the collection. Iterating the List<T> keeps its struct
		// enumerator, which throws if a trigger callback modifies the collection during iteration.
		internal List<StateTriggerBase> StateTriggerList => _stateTriggers?.UnderlyingList ?? s_noStateTriggers;

		internal void ApplySetters(VisualElement visualElement, SetterSpecificity specificity)
			=> _setters?.ApplyOrUnApply(visualElement, specificity, apply: true);

		internal void UnApplySetters(VisualElement visualElement, SetterSpecificity specificity)
			=> _setters?.ApplyOrUnApply(visualElement, specificity, apply: false);

		sealed class SetterCollection : ObservableCollection<Setter>
		{
			public SetterCollection()
			{
			}

			public SetterCollection(IEnumerable<Setter> setters) : base(setters)
			{
			}

			internal void ApplyOrUnApply(VisualElement visualElement, SetterSpecificity specificity, bool apply)
			{
				// Keep the list's mutation checks without boxing its enumerator.
				if (Items is List<Setter> list)
				{
					foreach (var setter in list)
						UpdateSetter(setter, visualElement, specificity, apply);
				}
				else
				{
					// If the runtime uses different backing storage, preserve its normal enumeration behavior.
					foreach (var setter in this)
						UpdateSetter(setter, visualElement, specificity, apply);
				}

				static void UpdateSetter(Setter setter, VisualElement visualElement, SetterSpecificity specificity, bool apply)
				{
					if (apply)
						setter.Apply(visualElement, specificity);
					else
						setter.UnApply(visualElement, specificity);
				}
			}
		}

		/// <summary>
		/// Gets or sets the type that this visual state targets.
		/// </summary>
		public Type TargetType { get; set; }
		internal VisualStateGroup VisualStateGroup { get; set; }

		internal VisualState Clone()
		{
			var clone = new VisualState { Name = Name, TargetType = TargetType };

			// Copy without raising a collection change per setter.
			if (_setters is { Count: > 0 } setters)
			{
				clone._setters = new SetterCollection(setters);
			}

			if (_stateTriggers is { Count: > 0 } stateTriggers)
			{
				foreach (var stateTrigger in stateTriggers)
				{
					stateTrigger.VisualState = this;
					clone.StateTriggers.Add(stateTrigger);
				}
			}

			if (VisualDiagnostics.IsEnabled && VisualDiagnostics.GetSourceInfo(this) is SourceInfo info)
				VisualDiagnostics.RegisterSourceInfo(clone, info.SourceUri, info.LineNumber, info.LinePosition);

			return clone;
		}

		void OnStateTriggersChanged(List<StateTriggerBase> stateTriggers)
		{
			foreach (var stateTrigger in stateTriggers)
			{
				stateTrigger.VisualState = this;
			}

			VisualStateGroup?.UpdateStateTriggers();
		}

		void OnStateTriggerRemoving(StateTriggerBase stateTrigger)
		{
			stateTrigger.SendDetached();
			stateTrigger.VisualState = null;
		}

		public override bool Equals(object obj) => Equals(obj as VisualState);

		bool Equals(VisualState other)
		{
			if (other is null)
				return false;
			if (object.ReferenceEquals(this, other))
				return true;
			if (Name != other.Name)
				return false;
			if (TargetType != other.TargetType)
				return false;
			if (SetterCount != other.SetterCount)
				return false;
			if (StateTriggerList.Count != other.StateTriggerList.Count)
				return false;
			for (var i = 0; i < SetterCount; i++)
				if (!_setters[i].Equals(other._setters[i]))
					return false;
			for (var i = 0; i < StateTriggerList.Count; i++)
				if (!_stateTriggers[i].Equals(other._stateTriggers[i]))
					return false;
			return true;
		}

		public override int GetHashCode()
		{
			unchecked
			{
				var hash = (Name, TargetType).GetHashCode();
				for (var i = 0; i < SetterCount; i++)
					hash = (hash * 43) ^ _setters[i].GetHashCode();
				for (var i = 0; i < StateTriggerList.Count; i++)
					hash = (hash * 43) ^ _stateTriggers[i].GetHashCode();
				return hash;
			}
		}
	}

	internal static class VisualStateGroupListExtensions
	{
		internal static IList<VisualStateGroup> Clone(this IList<VisualStateGroup> groups)
		{
			var clone = new VisualStateGroupList();

			for (var i = 0; i < groups.Count; i++)
			{
				clone.Add(groups[i].Clone());
			}

			// Preserve specificity when cloning (issue #27202)
			if (groups is VisualStateGroupList sourceList)
			{
				clone.Specificity = sourceList.Specificity;
			}

			if (VisualDiagnostics.IsEnabled && VisualDiagnostics.GetSourceInfo(groups) is SourceInfo info)
				VisualDiagnostics.RegisterSourceInfo(clone, info.SourceUri, info.LineNumber, info.LinePosition);

			return clone;
		}

		internal static bool HasVisualState(this VisualElement element, string name)
		{
			// Read without creating the default (empty) list: every View checks this whenever its visual state changes.
			if (element.GetContext(VisualStateManager.VisualStateGroupsProperty)?.Values.GetSpecificityAndValue().Value is not IList<VisualStateGroup> list)
				return false;

			for (var i = 0; i < list.Count; i++)
			{
				VisualStateGroup group = list[i];
				for (var j = 0; j < group.States.Count; j++)
				{
					if (group.States[j].Name == name)
						return true;
				}
			}

			return false;
		}

		internal static bool IsElementInSelectedState(this VisualElement element)
		{
			return element.IsItemSelected;
		}
	}

	internal class WatchList<T> : IList<T>
	{
		readonly Action<List<T>> _onCollectionChanged;
		readonly Action<T> _onItemAdded;
		readonly Action<T> _onItemRemoving;
		readonly List<T> _internalList;

		public WatchList(Action<List<T>> onCollectionChanged, Action<T> onItemAdded = null, Action<T> onItemRemoving = null)
		{
			_onCollectionChanged = onCollectionChanged;
			_onItemAdded = onItemAdded;
			_onItemRemoving = onItemRemoving;
			_internalList = new List<T>();
		}

		public List<T>.Enumerator GetEnumerator()
		{
			return _internalList.GetEnumerator();
		}

		internal List<T> UnderlyingList => _internalList;

		IEnumerator<T> IEnumerable<T>.GetEnumerator()
		{
			return _internalList.GetEnumerator();
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return ((IEnumerable)_internalList).GetEnumerator();
		}

		public void Add(T item)
		{
			_internalList.Add(item);
			_onCollectionChanged(_internalList);
			_onItemAdded?.Invoke(item);
		}

		public void Clear()
		{
			if (_internalList.Count == 0)
				return;

			if (_onItemRemoving != null)
			{
				foreach (var item in _internalList)
				{
					_onItemRemoving(item);
				}
			}

			_internalList.Clear();
			if (_onItemRemoving != null)
			{
				_onCollectionChanged(_internalList);
			}
		}

		public bool Contains(T item)
		{
			return _internalList.Contains(item);
		}

		public void CopyTo(T[] array, int arrayIndex)
		{
			_internalList.CopyTo(array, arrayIndex);
		}

		public bool Remove(T item)
		{
			var index = _internalList.IndexOf(item);
			if (index < 0)
				return false;

			RemoveAt(index);
			return true;
		}

		public int Count => _internalList.Count;

		public bool IsReadOnly => false;

		public int IndexOf(T item)
		{
			return _internalList.IndexOf(item);
		}

		public void Insert(int index, T item)
		{
			_internalList.Insert(index, item);
			_onCollectionChanged(_internalList);
			_onItemAdded?.Invoke(item);
		}

		public void RemoveAt(int index)
		{
			_onItemRemoving?.Invoke(_internalList[index]);
			_internalList.RemoveAt(index);
			if (_onItemRemoving != null)
			{
				_onCollectionChanged(_internalList);
			}
		}

		public T this[int index]
		{
			get => _internalList[index];
			set
			{
				if (ReferenceEquals(_internalList[index], value))
				{
					return;
				}

				_onItemRemoving?.Invoke(_internalList[index]);
				_internalList[index] = value;
				_onCollectionChanged(_internalList);
				_onItemAdded?.Invoke(value);
			}
		}
	}
}
