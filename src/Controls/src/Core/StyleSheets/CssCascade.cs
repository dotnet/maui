#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls.StyleSheets
{
	/// <summary>
	/// Applies stylesheets loaded with enhanced CSS (<c>MauiEnhancedCssEnabled</c>).
	/// </summary>
	/// <remarks>
	/// For each element, the declarations of all matching rules are sorted by the CSS cascade (importance, specificity,
	/// then source order across all stylesheets in scope, including <c>@media</c> rules). Custom properties are computed
	/// per element and inherited by descendants. Each bindable property then gets at most one CSS value, which replaces
	/// the value applied by the previous pass, so values of rules that no longer match (after a class, state, window size
	/// or theme change) are removed.
	/// CSS values have the same priority relative to other MAUI values (local values, XAML styles, visual states) as
	/// with the default CSS support.
	/// </remarks>
	static class CssCascade
	{
		const int MaxCallbackReplays = 4;

		static readonly ConditionalWeakTable<Element, ElementState> s_states = new();
		static readonly ConditionalWeakTable<Element, object> s_parentsWithScopedSiblingRules = new();
		static readonly object s_scopedSiblingRulesMarker = new();
		static readonly ConditionalWeakTable<Element, object> s_parentsWithScopedStateRules = new();
		static readonly object s_scopedStateRulesMarker = new();
		static readonly ConditionalWeakTable<View, ScopedHoverState> s_scopedHover = new();
		static readonly ConditionalWeakTable<Window, MediaState> s_mediaResults = new();
		static readonly ConditionalWeakTable<Element, object> s_parentsWithInheritedValues = new();
		static readonly object s_inheritedValuesMarker = new();
		static readonly BindableProperty[] s_transformProperties =
		[
			VisualElement.TranslationXProperty, VisualElement.TranslationYProperty,
			VisualElement.RotationProperty, VisualElement.RotationXProperty, VisualElement.RotationYProperty,
			VisualElement.ScaleProperty, VisualElement.ScaleXProperty, VisualElement.ScaleYProperty,
		];

		[ThreadStatic]
		static bool s_walking;

		[ThreadStatic]
		static Queue<(Element Element, List<StyleSheet>? Sheets, WalkKind Kind)>? s_pendingWalks;

		[ThreadStatic]
		static Dictionary<Element, (int Count, bool Pending)>? s_stateReplays;

		[ThreadStatic]
		static Dictionary<Element, (int Count, bool Pending)>? s_classReplays;

		[ThreadStatic]
		static Dictionary<Element, (int Count, bool Pending)>? s_thicknessReplays;

		[ThreadStatic]
		static Dictionary<Element, (int Count, bool Pending)>? s_parentValueReplays;

		[ThreadStatic]
		static Dictionary<Element, (int Count, bool Pending)>? s_childrenReplays;

		[ThreadStatic]
		static HashSet<Element>? s_interruptedChildWalks;

		[ThreadStatic]
		static Dictionary<Element, (int Count, bool Pending)>? s_reparentReplays;

		[ThreadStatic]
		static Dictionary<Element, (int Count, bool Pending)>? s_resourceScopeReplays;

		[ThreadStatic]
		static Dictionary<Element, (int Count, bool Pending)>? s_windowReplays;

		enum WalkKind { Subtree, Class, Children, Reparent, ResourceScope, State, ThicknessRefresh, ParentValueRefresh, WindowMedia }

		public static void ApplyInScope(Element element, bool parentChanged)
		{
			// A callback may detach and reattach this element before the walk reaches it again.
			if (parentChanged && s_walking)
				QueueCallbackReplay(element, WalkKind.Reparent, ref s_reparentReplays);
			else
				Apply(element, element.GetStyleSheetsInScope(cascadeOrder: true));
		}

		public static void OnResourceScopeChanged(Element element)
		{
			// Several replacements can arrive before replay. Read the current scope when the replay runs.
			if (s_walking)
				QueueCallbackReplay(element, WalkKind.ResourceScope, ref s_resourceScopeReplays);
			else
				ApplyInScope(element, parentChanged: false);
		}

		/// <summary>Applies <paramref name="sheets"/> in cascade order to <paramref name="element"/> and its descendants.</summary>
		public static void Apply(Element element, List<StyleSheet>? sheets)
		{
			// A property callback can invalidate this subtree before its applied values are recorded.
			if (s_walking)
			{
				(s_pendingWalks ??= new()).Enqueue((element, sheets, WalkKind.Subtree));
				return;
			}

			s_walking = true;
			try
			{
				ApplySubtree(element, sheets);
				while (s_pendingWalks is { Count: > 0 } pending)
				{
					var next = pending.Dequeue();
					if (next.Kind == WalkKind.Subtree)
						ApplySubtree(next.Element, next.Sheets);
					else if (next.Kind == WalkKind.Class)
					{
						if (s_classReplays is { } classReplays)
							classReplays[next.Element] = (classReplays[next.Element].Count, false);
						ApplySubtree(next.Element, next.Element.GetStyleSheetsInScope(cascadeOrder: true));
						RestyleFollowingSiblings(next.Element);
					}
					else if (next.Kind == WalkKind.Children)
					{
						if (s_childrenReplays is { } childrenReplays)
							childrenReplays[next.Element] = (childrenReplays[next.Element].Count, false);
						if (s_interruptedChildWalks?.Remove(next.Element) == true)
							ApplySubtree(next.Element, next.Element.GetStyleSheetsInScope(cascadeOrder: true));
						else
							RestyleSiblingScopes(next.Element, null);
					}
					else if (next.Kind == WalkKind.Reparent)
					{
						if (s_reparentReplays is { } reparentReplays)
							reparentReplays[next.Element] = (reparentReplays[next.Element].Count, false);
						ApplySubtree(next.Element, next.Element.GetStyleSheetsInScope(cascadeOrder: true));
					}
					else if (next.Kind == WalkKind.ResourceScope)
					{
						if (s_resourceScopeReplays is { } resourceScopeReplays)
							resourceScopeReplays[next.Element] = (resourceScopeReplays[next.Element].Count, false);
						ApplySubtree(next.Element, next.Element.GetStyleSheetsInScope(cascadeOrder: true));
					}
					else if (next.Kind == WalkKind.ParentValueRefresh)
					{
						if (s_parentValueReplays is { } parentValueReplays)
							parentValueReplays[next.Element] = (parentValueReplays[next.Element].Count, false);
						ApplySubtree(next.Element, next.Element.GetStyleSheetsInScope(cascadeOrder: true));
					}
					else if (next.Kind == WalkKind.ThicknessRefresh)
					{
						if (s_thicknessReplays is { } thicknessReplays)
							thicknessReplays[next.Element] = (thicknessReplays[next.Element].Count, false);
						if (s_states.TryGetValue(next.Element, out var state) && state.UsesThicknessFallback)
							ApplySubtree(next.Element, state.AppliedSheets);
					}
					else if (next.Kind == WalkKind.WindowMedia)
					{
						if (s_windowReplays is { } windowReplays)
							windowReplays[next.Element] = (windowReplays[next.Element].Count, false);
						var window = (Window)next.Element;
						if (HasWindowMediaChanged(window))
							ApplySubtree(window, window.GetStyleSheetsInScope(cascadeOrder: true));
					}
					else
					{
						if (s_stateReplays is { } replays)
							replays[next.Element] = (replays[next.Element].Count, false);
						RestyleStateDependentElements(next.Element);
					}
				}
			}
			finally
			{
				s_pendingWalks = null;
				s_stateReplays = null;
				s_classReplays = null;
				s_thicknessReplays = null;
				s_parentValueReplays = null;
				s_childrenReplays = null;
				s_interruptedChildWalks = null;
				s_reparentReplays = null;
				s_resourceScopeReplays = null;
				s_windowReplays = null;
				s_walking = false;
			}
		}

		static void ApplySubtree(Element element, List<StyleSheet>? sheets)
		{
			var parentState = element.Parent is { } parent ? GetComputedState(parent) : ElementState.Empty;
			if (Walk(element, sheets, parentState, element is Window window ? StartWindowWalk(window) : new Context(FindWindow(element)))
				&& !parentState.UsesStatePseudoClasses)
			{
				// A stylesheet added to an attached descendant is applied without walking its ancestors.
				for (var ancestor = element.Parent; ancestor != null; ancestor = ancestor.Parent)
				{
					if (s_parentsWithScopedStateRules.TryGetValue(ancestor, out _))
						break;
					if (!s_states.TryGetValue(ancestor, out var state) || !state.UsesStatePseudoClasses)
						s_parentsWithScopedStateRules.GetValue(ancestor, static _ => s_scopedStateRulesMarker);
				}
			}
		}

		/// <summary>Restyles an element when its <c>:hover</c>, <c>:focus</c>, <c>:enabled</c> or <c>:disabled</c> state changes.</summary>
		public static void OnStateChanged(Element element)
		{
			if (s_walking)
			{
				// Check the newly applied scope on replay and bound feedback across elements as well.
				if (ReferenceEquals(element, s_applyingValues) || IsAncestorOfApplyingStateDependentElement(element)
					|| (s_states.TryGetValue(element, out var state) && state.UsesStatePseudoClasses)
					|| s_parentsWithScopedStateRules.TryGetValue(element, out _))
					QueueCallbackReplay(element, WalkKind.State, ref s_stateReplays);
				return;
			}
			RestyleStateDependentElements(element);
		}

		static void QueueCallbackReplay(Element element, WalkKind kind,
			ref Dictionary<Element, (int Count, bool Pending)>? replays)
		{
			replays ??= new(ReferenceEqualityComparer.Instance);
			replays.TryGetValue(element, out var replay);
			if (!replay.Pending && replay.Count < MaxCallbackReplays)
			{
				replays[element] = (replay.Count + 1, true);
				(s_pendingWalks ??= new()).Enqueue((element, null, kind));
			}
		}

		static bool IsAncestorOfApplyingStateDependentElement(Element element)
		{
			// A descendant-local stylesheet may not have published its ancestor markers yet.
			if (s_applyingState?.UsesStatePseudoClasses != true)
				return false;

			for (var ancestor = s_applyingValues?.Parent; ancestor != null; ancestor = ancestor.Parent)
				if (ReferenceEquals(ancestor, element))
					return true;

			return false;
		}

		static void RestyleStateDependentElements(Element element)
		{
			if (s_states.TryGetValue(element, out var state) && state.UsesStatePseudoClasses)
				element.ApplyStyleSheets();
			else if (s_parentsWithScopedStateRules.TryGetValue(element, out _))
				RestyleStateDependentDescendants(element);
		}

		[ThreadStatic]
		static Element? s_applyingValues;

		[ThreadStatic]
		static ElementState? s_applyingState;

		internal static bool MayHaveParentValueDependents(Element parent, BindableProperty property) =>
			parent != s_applyingValues && (s_parentsWithInheritedValues.TryGetValue(parent, out _)
				|| GetApplyingChildDependingOnParentValue(parent, property) != null);

		static Element? GetApplyingChildDependingOnParentValue(Element parent, BindableProperty property) =>
			s_applyingValues is { } child && child.Parent == parent
				&& s_applyingState?.ParentProperties?.Contains(property) == true ? child : null;

		public static void OnParentValueChanged(Element parent, BindableProperty property)
		{
			if (parent == s_applyingValues)
				return;

			// A callback can change the parent before the current child's dependencies are published.
			var pendingChild = GetApplyingChildDependingOnParentValue(parent, property);
			if (pendingChild != null)
				QueueCallbackReplay(pendingChild, WalkKind.ParentValueRefresh, ref s_parentValueReplays);

			if (!s_parentsWithInheritedValues.TryGetValue(parent, out _))
				return;

			var children = ((IVisualTreeElement)parent).GetVisualChildren();
			var hasDependencies = false;
			for (var i = 0; i < children.Count; i++)
			{
				if (children[i] is not Element child || child.Parent != parent
					|| !s_states.TryGetValue(child, out var state) || state.ParentProperties is not { } properties)
					continue;
				hasDependencies = true;
				if (child != pendingChild && properties.Contains(property))
				{
					// Coalesce callback feedback and read the current scope when replaying.
					if (s_walking)
						QueueCallbackReplay(child, WalkKind.ParentValueRefresh, ref s_parentValueReplays);
					else
					{
						Apply(child, state.AppliedSheets);
						if (i >= children.Count || !ReferenceEquals(children[i], child))
						{
							// A callback shifted the live list. Let the subtree walk reconcile it with bounded replays.
							ApplyInScope(parent, parentChanged: false);
							return;
						}
					}
				}
			}
			if (!hasDependencies)
				s_parentsWithInheritedValues.Remove(parent);
		}

		public static void OnImplicitStyleChanged(Element element)
		{
			if (s_walking)
			{
				// The active write may not have published its first thickness fallback yet.
				if (ReferenceEquals(element, s_applyingValues)
					|| (s_states.TryGetValue(element, out var applied) && applied.UsesThicknessFallback))
					QueueCallbackReplay(element, WalkKind.ThicknessRefresh, ref s_thicknessReplays);
			}
			else if (s_states.TryGetValue(element, out var state) && state.UsesThicknessFallback)
				Apply(element, state.AppliedSheets);
		}

		static bool RestyleStateDependentDescendants(Element element)
		{
			var found = false;
			var children = ((IVisualTreeElement)element).GetVisualChildren();
			for (var i = 0; i < children.Count; i++)
			{
				if (children[i] is not Element child)
					continue;
				if (s_states.TryGetValue(child, out var state) && state.UsesStatePseudoClasses)
				{
					child.ApplyStyleSheets();
					found = true;
				}
				else if (s_parentsWithScopedStateRules.TryGetValue(child, out _))
					found |= RestyleStateDependentDescendants(child);

				if (i >= children.Count || !ReferenceEquals(children[i], child))
				{
					ReconcileInterruptedChildWalk(element);
					return true; // Let reconciliation own the scoped-state marker.
				}
			}
			if (!found)
				s_parentsWithScopedStateRules.Remove(element);
			return found;
		}

		static void ReconcileInterruptedChildWalk(Element element)
		{
			// A callback shifted the live list. Reconcile even when no sibling selector is in scope.
			if (s_walking)
			{
				(s_interruptedChildWalks ??= new(ReferenceEqualityComparer.Instance)).Add(element);
				QueueCallbackReplay(element, WalkKind.Children, ref s_childrenReplays);
			}
			else
			{
				ApplyInScope(element, parentChanged: false);
			}
		}

		/// <summary>Restyles an element and its dependent following siblings after a style class change.</summary>
		public static void OnStyleClassChanged(Element element)
		{
			if (s_walking)
			{
				// The active walk may not have recorded descendant-local sibling rules yet.
				// Bound feedback if applying CSS keeps changing style classes.
				QueueCallbackReplay(element, WalkKind.Class, ref s_classReplays);
				return;
			}

			element.ApplyStyleSheets();
			RestyleFollowingSiblings(element);
		}

		static void RestyleFollowingSiblings(Element element)
		{
			if (element.Parent is { } parent)
				RestyleSiblingScopes(parent, element);
		}

		/// <summary>Restyles the children of an element when they change, if sibling selectors are in scope.</summary>
		public static void OnChildrenChanged(Element parent)
		{
			if (s_walking)
			{
				// A callback can change child positions before the active walk records scoped sibling rules.
				QueueCallbackReplay(parent, WalkKind.Children, ref s_childrenReplays);
				return;
			}

			RestyleSiblingScopes(parent, null);
		}

		static void RestyleSiblingScopes(Element parent, Element? changedElement)
		{
			var allChildren = s_states.TryGetValue(parent, out var state) && state.UsesSiblings;
			if (!allChildren && !s_parentsWithScopedSiblingRules.TryGetValue(parent, out _))
				return;

			var children = parent.LogicalChildrenInternal;
			var restyledChild = false;
			var followsChange = changedElement == null;
			for (var i = 0; i < children.Count; i++)
			{
				var child = children[i];
				if (!followsChange)
				{
					followsChange = ReferenceEquals(child, changedElement);
					continue;
				}
				if (allChildren || s_parentsWithScopedSiblingRules.TryGetValue(child, out _)
					|| (s_states.TryGetValue(child, out var childState) && childState.UsesSiblings))
				{
					restyledChild = true;
					child.ApplyStyleSheets();
				}
			}
			if (!restyledChild && changedElement == null)
				s_parentsWithScopedSiblingRules.Remove(parent);
		}

		/// <summary>Restyles a window when the result of an <c>@media</c> condition changes with its size or the app theme.</summary>
		public static void OnWindowChanged(Window window)
		{
			if (!HasWindowMediaChanged(window))
				return;
			if (s_walking)
				QueueCallbackReplay(window, WalkKind.WindowMedia, ref s_windowReplays);
			else
				window.ApplyStyleSheets();
		}

		static bool HasWindowMediaChanged(Window window)
		{
			if (!s_mediaResults.TryGetValue(window, out var state) || state.Results.Count == 0)
				return false;
			if (state.HasPartialTransition)
				return true;
			var context = new Context(window);
			foreach (var (query, previous) in state.Results)
			{
				if (previous != context.Evaluate(query))
					return true;
			}
			return false;
		}

		static Context StartWindowWalk(Window window)
		{
			if (s_mediaResults.TryGetValue(window, out var state))
			{
				state.Results.Clear();
				state.HasPartialTransition = false;
			}
			return new Context(window);
		}

		static Window? FindWindow(Element element)
		{
			for (Element? current = element; current != null; current = current.Parent)
			{
				if (current is Window window)
					return window;
			}
			return null;
		}

		// The state of an ancestor that was never styled is computed without applying anything.
		static ElementState GetComputedState(Element element)
		{
			if (s_states.TryGetValue(element, out var state))
				return state;
			var parentState = element.Parent is { } parent ? GetComputedState(parent) : ElementState.Empty;
			return Compute(element, element.GetStyleSheetsInScope(cascadeOrder: true), parentState, new Context(FindWindow(element)), out _);
		}

		static bool Walk(Element element, List<StyleSheet>? sheets, ElementState parentState, Context context)
		{
			s_states.TryGetValue(element, out var previous);
			var state = Compute(element, sheets, parentState, context, out var candidates);
			var applying = s_applyingValues;
			var applyingState = s_applyingState;
			s_applyingValues = element;
			s_applyingState = state;
			try
			{
				if (element is View view)
					view.SetCssHoverTracking(state.UsesHover || s_scopedHover.TryGetValue(view, out _));
				state.HoverAncestors = UpdateHoverAncestors(element, previous?.HoverAncestors);
				if (element is VisualElement visualElement)
					state.Applied = ApplyValues(visualElement, candidates, parentState, state, previous?.Applied);
			}
			finally
			{
				s_applyingValues = applying;
				s_applyingState = applyingState;
			}
			s_states.AddOrUpdate(element, state);
			if (state.UsesThicknessFallback || state.ParentProperties != null)
				state.AppliedSheets = sheets;
			if (state.ParentProperties != null && element.Parent is { } parent)
				s_parentsWithInheritedValues.GetValue(parent, static _ => s_inheritedValuesMarker);
			// A descendant-local sheet can depend on the position of any ancestor.
			if (state.UsesSiblings && !parentState.UsesSiblings)
				for (var ancestor = element.Parent; ancestor != null; ancestor = ancestor.Parent)
					s_parentsWithScopedSiblingRules.GetValue(ancestor, static _ => s_scopedSiblingRulesMarker);

			var descendantsUseState = false;
			var children = ((IVisualTreeElement)element).GetVisualChildren();
			for (var i = 0; i < children.Count; i++)
			{
				var child = children[i];
				if (child is not Element childElement)
					continue;
				var childSheets = sheets;
				var ownSheets = (child as IResourcesProvider)?.GetStyleSheets();
				if (ownSheets != null && ownSheets.Count > 0)
				{
					childSheets = new List<StyleSheet>((sheets?.Count ?? 0) + ownSheets.Count);
					if (sheets != null)
						childSheets.AddRange(sheets);
					childSheets.AddRange(ownSheets);
				}
				descendantsUseState |= Walk(childElement, childSheets, state, child is Window window ? StartWindowWalk(window) : context);
				if (i >= children.Count || !ReferenceEquals(children[i], child))
					ReconcileInterruptedChildWalk(element);
			}

			// Recompute on a subtree walk so a removed stylesheet or child cannot permanently enable restyling.
			if (descendantsUseState && !state.UsesStatePseudoClasses)
				s_parentsWithScopedStateRules.GetValue(element, static _ => s_scopedStateRulesMarker);
			else if (s_parentsWithScopedStateRules.TryGetValue(element, out _))
				s_parentsWithScopedStateRules.Remove(element);

			return state.UsesStatePseudoClasses || descendantsUseState;
		}

		static List<View>? UpdateHoverAncestors(Element element, List<View>? previous)
		{
			List<View>? current = null;
			var ownSheets = (element as IResourcesProvider)?.GetStyleSheets();
			for (var i = 0; i < (ownSheets?.Count ?? 0); i++)
			{
				if (ownSheets![i].Rules is not { UsesStatePseudoClasses: true } rules)
					continue;
				foreach (var rule in rules.Items)
				{
					if (!rule.UsesHover)
						continue;
					for (var ancestor = element.Parent; ancestor != null; ancestor = ancestor.Parent)
					{
						if (ancestor is not View view || !rule.Selector.CanTrackAncestorHover(view) || current?.Contains(view) == true)
							continue;
						(current ??= new()).Add(view);
						if (previous?.Contains(view) != true)
						{
							s_scopedHover.GetOrCreateValue(view).Count++;
							view.SetCssHoverTracking(true);
						}
					}
				}
			}
			if (previous != null)
			{
				foreach (var view in previous)
				{
					if (current?.Contains(view) == true || !s_scopedHover.TryGetValue(view, out var hover) || --hover.Count != 0)
						continue;
					s_scopedHover.Remove(view);
					if (!s_states.TryGetValue(view, out var state) || !state.UsesHover)
					{
						var applying = s_applyingValues;
						s_applyingValues = view;
						try
						{
							view.SetCssHoverTracking(false);
						}
						finally
						{
							s_applyingValues = applying;
						}
					}
				}
			}
			return current;
		}

		static ElementState Compute(Element element, List<StyleSheet>? sheets, ElementState parentState, Context context, out List<Candidate> candidates)
		{
			candidates = new List<Candidate>();
			var usesState = false;
			var usesHover = false;
			var usesSiblings = false;
			var order = 0;

			for (var i = 0; i < (sheets?.Count ?? 0); i++)
			{
				if (sheets![i].Rules is not { } rules)
					continue;
				usesState |= rules.UsesStatePseudoClasses;
				usesSiblings |= rules.UsesSiblings;
				foreach (var rule in rules.Items)
				{
					if (!usesHover && element is View && rule.UsesHover)
						usesHover = rule.Selector.CanTrackHover(element);
					if (rule.Media != null && !context.Matches(rule.Media))
					{
						order += rule.Declarations.Length;
						continue;
					}
					if (!rule.Selector.Matches(element))
					{
						order += rule.Declarations.Length;
						continue;
					}
					foreach (var declaration in rule.Declarations)
						candidates.Add(new Candidate(declaration.Name, declaration.Value, declaration.Important, rule.Specificity, order++));
				}
			}

			var variables = ComputeVariables(candidates, parentState.Variables);
			ResolveValues(candidates, variables);
			candidates.Sort(static (a, b) => b.CompareTo(a));

			var state = new ElementState(variables, null, usesState, usesSiblings) { UsesHover = usesHover };
			state.Inherited = ComputeInherited(element, candidates, parentState, state);
			return state;
		}

		static Dictionary<string, string>? ComputeVariables(List<Candidate> candidates, Dictionary<string, string>? inherited)
		{
			Dictionary<string, Candidate>? declared = null;
			foreach (var candidate in candidates)
			{
				if (!candidate.Name.StartsWith("--", StringComparison.Ordinal))
					continue;
				declared ??= new Dictionary<string, Candidate>(StringComparer.Ordinal);
				if (!declared.TryGetValue(candidate.Name, out var winner) || candidate.CompareTo(winner) > 0)
					declared[candidate.Name] = candidate;
			}
			if (declared == null)
				return inherited;

			// Declared values may reference each other and inherited values; they are resolved here, so descendants
			// inherit the values computed for this element.
			var raw = inherited == null
				? new Dictionary<string, string>(StringComparer.Ordinal)
				: new Dictionary<string, string>(inherited, StringComparer.Ordinal);
			foreach (var pair in declared)
			{
				var value = pair.Value.Value;
				if (IsKeyword(value, "initial"))
					raw.Remove(pair.Key);
				else if (!IsKeyword(value, "inherit") && !IsKeyword(value, "unset") && !IsKeyword(value, "revert"))
					raw[pair.Key] = value;
			}

			CssVariableResolver.RemoveCyclicDefinitions(raw, declared.Keys);
			var variables = new Dictionary<string, string>(raw, StringComparer.Ordinal);
			foreach (var name in declared.Keys)
			{
				if (!raw.TryGetValue(name, out var value))
					continue;
				var resolved = CssVariableResolver.Resolve(value, raw, name);
				if (resolved == null)
					variables.Remove(name);
				else
					variables[name] = resolved;
			}
			return variables;
		}

		static void ResolveValues(List<Candidate> candidates, Dictionary<string, string>? variables)
		{
			for (var i = candidates.Count - 1; i >= 0; i--)
			{
				var candidate = candidates[i];
				if (candidate.Name.StartsWith("--", StringComparison.Ordinal) || candidate.Value.IndexOf("var(", StringComparison.Ordinal) < 0)
					continue;

				// An unresolved var() without a fallback makes the declaration invalid at computed-value time.
				var value = CssVariableResolver.Resolve(candidate.Value, variables);
				if (string.IsNullOrWhiteSpace(value))
				{
					candidates.RemoveAt(i);
					continue;
				}

				var expanded = new List<CssDeclaration>();
				if (CssShorthands.TryExpand(candidate.Name, value!.Trim(), candidate.Important, expanded))
				{
					candidates.RemoveAt(i);
					foreach (var declaration in expanded)
						candidates.Insert(i, candidate.With(declaration.Name, declaration.Value));
				}
				else
					candidates[i] = candidate.With(candidate.Name, value.Trim());
			}
		}

		// Inherited properties (color, font-*, ...) that aren't declared on the children take the value computed here.
		static Dictionary<string, List<Candidate>>? ComputeInherited(Element element, List<Candidate> sortedCandidates, ElementState parentState, ElementState state)
		{
			var inherited = parentState.Inherited;
			Dictionary<string, List<Candidate>>? declared = null;
			HashSet<string>? inheritParent = null;
			foreach (var candidate in sortedCandidates)
			{
				if (!CssProperties.IsInherited(candidate.Name) || inheritParent?.Contains(candidate.Name) == true)
					continue;

				var usesParent = IsKeyword(candidate.Value, "inherit") || IsKeyword(candidate.Value, "unset") || IsKeyword(candidate.Value, "revert");
				if (usesParent)
					(inheritParent ??= new HashSet<string>(StringComparer.Ordinal)).Add(candidate.Name);

				var forChild = candidate.AsInherited();
				if (element is VisualElement visual
					&& ((IStylable)visual).GetProperty(candidate.Name, inheriting: false) is { } property)
				{
					if (!TryConvert(visual, property, candidate, parentState, state, out var value))
						continue;

					if (!usesParent && !TryValidate(visual, property, candidate, ref value, out _))
						continue;

					// Carry the declaring element's conversion without sharing mutable ordinary values.
					if (usesParent || CssProperties.CanShareConversion(value))
						forChild = candidate.AsInherited(property.ReturnType, value);
				}
				else if (usesParent)
				{
					if ((candidate.Name == "font-style" && inherited?.ContainsKey(candidate.Name) == true)
						|| element.Parent is not IStylable parent
						|| parent.GetProperty(candidate.Name, inheriting: false) is not { } parentProperty)
						continue;

					state.TrackParentProperty(parentProperty);
					var value = ((BindableObject)parent).GetValue(parentProperty);
					if (candidate.Name == "font-style" && value is FontAttributes flags)
						value = flags & FontAttributes.Italic;
					forChild = candidate.AsInherited(parentProperty.ReturnType, value);
				}

				declared ??= new Dictionary<string, List<Candidate>>(StringComparer.Ordinal);
				if (!declared.TryGetValue(candidate.Name, out var values))
					declared[candidate.Name] = values = new List<Candidate>();
				values.Add(forChild);
			}

			if (declared != null && inherited != null)
			{
				foreach (var pair in inherited)
				{
					if (declared.TryGetValue(pair.Key, out var values))
						values.AddRange(pair.Value);
					else
						declared.Add(pair.Key, pair.Value);
				}
			}
			return declared ?? inherited;
		}

		static Dictionary<BindableProperty, AppliedValue>? ApplyValues(VisualElement element, List<Candidate> sortedCandidates,
			ElementState parentState, ElementState state, Dictionary<BindableProperty, AppliedValue>? previous)
		{
			var stylable = (IStylable)element;
			Dictionary<BindableProperty, List<Candidate>>? byProperty = null;
			Dictionary<BindableProperty, double>? transform = null;
			var transformChosen = false;
			var transformOriginChosen = false;

			void Add(BindableProperty property, Candidate candidate)
			{
				byProperty ??= new Dictionary<BindableProperty, List<Candidate>>();
				if (!byProperty.TryGetValue(property, out var list))
					byProperty[property] = list = new List<Candidate>();
				list.Add(candidate);
			}

			foreach (var candidate in sortedCandidates)
			{
				if (candidate.Name.StartsWith("--", StringComparison.Ordinal))
					continue;
				var name = candidate.Name switch
				{
					"margin-left" or "margin-top" or "margin-right" or "margin-bottom" => "margin",
					"padding-left" or "padding-top" or "padding-right" or "padding-bottom" => "padding",
					_ => candidate.Name
				};
				if (name == "transform")
				{
					if (transformChosen)
						continue;
					var text = candidate.Value;
					if (IsKeyword(text, "none") || IsKeyword(text, "initial") || IsKeyword(text, "unset") || IsKeyword(text, "revert"))
					{
						transformChosen = true;
						continue;
					}
					if (IsKeyword(text, "inherit"))
					{
						transformChosen = true;
						if (element.Parent is VisualElement parent)
							foreach (var component in s_transformProperties)
							{
								state.TrackParentProperty(component);
								Add(component, candidate.WithTransformValue(parent.GetValue((BindableProperty<double>)component)));
							}
						continue;
					}

					(transform ??= new()).Clear();
					try
					{
						VisualElement.ParseTransform(text.AsSpan(), transform, static (values, component, value) => values[component] = value, strict: true);
					}
					catch (FormatException e)
					{
						MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: 'transform: {text}' is ignored: {e.Message}");
						continue;
					}
					foreach (var (component, value) in transform)
						Add(component, candidate.WithTransformValue(value));
					transformChosen = true;
				}
				else if (name == "transform-origin")
				{
					if (transformOriginChosen)
						continue;

					Point origin;
					if (IsKeyword(candidate.Value, "inherit") && element.Parent is VisualElement parent)
					{
						state.TrackParentProperty(VisualElement.AnchorXProperty);
						state.TrackParentProperty(VisualElement.AnchorYProperty);
						origin = new Point(parent.AnchorX, parent.AnchorY);
					}
					else if (TryConvert(element, VisualElement.TransformOriginProperty, candidate, parentState, state, out var value)
						&& value is Point converted)
						origin = converted;
					else
						continue;

					Add(VisualElement.AnchorXProperty, candidate.WithTransformValue(origin.X));
					Add(VisualElement.AnchorYProperty, candidate.WithTransformValue(origin.Y));
					transformOriginChosen = true;
				}
				else if (stylable.GetProperty(name, inheriting: false) is { } property)
					Add(property, candidate);
			}
			if (parentState.Inherited != null)
			{
				foreach (var pair in parentState.Inherited)
				{
					if (stylable.GetProperty(pair.Key, inheriting: true) is { } property)
						foreach (var candidate in pair.Value)
							Add(property, candidate);
				}
			}

			Dictionary<BindableProperty, AppliedValue>? applied = null;
			if (byProperty != null)
			{
				foreach (var pair in byProperty)
				{
					var oldValue = previous != null && previous.TryGetValue(pair.Key, out var old) ? old : default;
					if (TryGetValue(element, pair.Key, pair.Value, parentState, state, oldValue, out var value))
						(applied ??= new Dictionary<BindableProperty, AppliedValue>())[pair.Key] = value;
				}
			}

			if (previous != null)
			{
				foreach (var pair in previous)
				{
					if (applied == null || !applied.TryGetValue(pair.Key, out var value) || value.Specificity != pair.Value.Specificity)
						element.ClearValue(pair.Key, pair.Value.Specificity);
				}
			}
			if (applied != null)
			{
				foreach (var pair in applied)
				{
					if (previous != null && previous.TryGetValue(pair.Key, out var old) && old.Specificity == pair.Value.Specificity
						&& (old.ConvertedText != null || pair.Value.ConvertedText != null
							? ReferenceEquals(old.Value, pair.Value.Value)
							: Equals(old.Value, pair.Value.Value)))
						continue;
					element.SetValue(pair.Key, pair.Value.Value, pair.Value.Specificity, pair.Value.WriteFlags);
				}
			}
			return applied;
		}

		static bool TryGetValue(VisualElement element, BindableProperty property, List<Candidate> candidates, ElementState parentState,
			ElementState state, AppliedValue previous, out AppliedValue applied)
		{
			// font-style and font-weight both set FontAttributes.
			if (property == FontElement.FontAttributesProperty)
				return TryGetFontAttributes(element, property, candidates, parentState, state, out applied);
			if (property == View.MarginProperty || property == PaddingElement.PaddingProperty)
				return TryGetThickness(element, property, candidates, parentState, state, previous.Specificity, out applied);

			foreach (var candidate in candidates)
			{
				if (!TryConvert(element, property, candidate, parentState, state, previous, out var value, out var convertedText, out var usesDefault))
					continue;

				if (!TryValidate(element, property, candidate, ref value, out var flags))
					continue;
				applied = new AppliedValue(candidate.GetSpecificity(), value, convertedText, usesDefault, flags);
				return true;
			}
			applied = default;
			return false;
		}

		static bool TryValidate(VisualElement element, BindableProperty property, Candidate candidate, ref object? value, out BindableObject.SetValuePrivateFlags flags)
		{
			flags = BindableObject.SetValuePrivateFlags.Default;
			if (property.ValidateValue == null)
				return true;

			if (!property.TryConvert(ref value))
			{
				MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: '{candidate.Name}: {candidate.Value}' cannot be converted to {property.ReturnType}.");
				return false;
			}
			if (!element.ValidateValue(property, value))
				return false;
			flags = BindableObject.SetValuePrivateFlags.Converted | BindableObject.SetValuePrivateFlags.Validated;
			return true;
		}

		static bool TryGetThickness(VisualElement element, BindableProperty property, List<Candidate> candidates,
			ElementState parentState, ElementState state, SetterSpecificity oldSpecificity, out AppliedValue applied)
		{
			double? left = null, top = null, right = null, bottom = null;
			SetterSpecificity? specificity = null;
			var aggregate = property == View.MarginProperty ? "margin" : "padding";
			var stylable = (IStylable)element;
			foreach (var candidate in candidates)
			{
				if (candidate.Name == aggregate)
				{
					if (!TryConvert(element, property, candidate, parentState, state, out var converted) || converted is not Thickness thickness)
						continue;
					left ??= thickness.Left;
					top ??= thickness.Top;
					right ??= thickness.Right;
					bottom ??= thickness.Bottom;
				}
				else
				{
					if (stylable.GetProperty(candidate.Name, inheriting: false) is not { } sideProperty)
						continue;
					ref var side = ref left;
					if (candidate.Name.EndsWith("-top", StringComparison.Ordinal))
						side = ref top;
					else if (candidate.Name.EndsWith("-right", StringComparison.Ordinal))
						side = ref right;
					else if (candidate.Name.EndsWith("-bottom", StringComparison.Ordinal))
						side = ref bottom;

					if (side.HasValue)
						continue;
					if (IsKeyword(candidate.Value, "inherit") && element.Parent is IStylable parent
						&& parent.GetProperty(aggregate, inheriting: false) is { } parentProperty
						&& ((BindableObject)parent).GetValue(parentProperty) is Thickness parentThickness)
					{
						state.TrackParentProperty(parentProperty);
						side = candidate.Name.EndsWith("-left", StringComparison.Ordinal) ? parentThickness.Left
							: candidate.Name.EndsWith("-top", StringComparison.Ordinal) ? parentThickness.Top
							: candidate.Name.EndsWith("-right", StringComparison.Ordinal) ? parentThickness.Right : parentThickness.Bottom;
					}
					else if (TryConvert(element, sideProperty, candidate, parentState, state, out var converted) && converted is double length)
						side = length;
					else
						continue;
				}

				specificity ??= candidate.GetSpecificity();
				if (left.HasValue && top.HasValue && right.HasValue && bottom.HasValue)
					break;
			}

			if (specificity is not { } winner)
			{
				applied = default;
				return false;
			}

			Thickness fallback = default;
			if (!left.HasValue || !top.HasValue || !right.HasValue || !bottom.HasValue)
			{
				state.UsesThicknessFallback = true;
				fallback = (Thickness)property.GetDefaultValue(element);
				if (element.GetContext(property) is { } context)
				{
					// Fill unspecified sides without baking a higher-priority value into the CSS slot.
					if (context.Values.GetValueBelow(winner, oldSpecificity) is Thickness underlying)
						fallback = underlying;
				}
			}
			applied = new AppliedValue(winner, new Thickness(left ?? fallback.Left, top ?? fallback.Top,
				right ?? fallback.Right, bottom ?? fallback.Bottom));
			return true;
		}

		static bool TryGetFontAttributes(VisualElement element, BindableProperty property, List<Candidate> candidates, ElementState parentState, ElementState state, out AppliedValue applied)
		{
			Candidate? styleWinner = null, weightWinner = null;
			var attributes = FontAttributes.None;
			var legacyWeight = FontAttributes.None;
			foreach (var candidate in candidates)
			{
				var isWeight = candidate.Name == "font-weight";
				if ((isWeight ? weightWinner : styleWinner) != null)
					continue;
				if (!TryConvert(element, property, candidate, parentState, state, out var value) || value is not FontAttributes flags)
					continue;
				if (isWeight)
				{
					weightWinner = candidate;
					attributes |= flags & FontAttributes.Bold;
				}
				else
				{
					styleWinner = candidate;
					attributes |= flags & FontAttributes.Italic;
					legacyWeight = flags & FontAttributes.Bold;
				}
			}
			// Legacy font-style accepts both flags; a font-weight declaration controls Bold when present.
			if (weightWinner == null)
				attributes |= legacyWeight;
			var winner = styleWinner == null ? weightWinner : weightWinner == null || styleWinner.Value.CompareTo(weightWinner.Value) > 0 ? styleWinner : weightWinner;
			applied = winner is { } w ? new AppliedValue(w.GetSpecificity(), attributes) : default;
			return winner != null;
		}

		static bool TryConvert(VisualElement element, BindableProperty property, Candidate candidate, ElementState parentState, ElementState state, out object? value)
			=> TryConvert(element, property, candidate, parentState, state, default, out value, out _, out _);

		static bool TryConvert(VisualElement element, BindableProperty property, Candidate candidate, ElementState parentState, ElementState state,
			AppliedValue previous, out object? value, out string? convertedText, out bool usesDefault)
		{
			convertedText = null;
			usesDefault = false;
			if (candidate.ComputedType is { } computedType)
			{
				value = candidate.ComputedValue;
				return computedType == property.ReturnType;
			}
			if (candidate.TransformValue is double transformValue)
			{
				value = transformValue;
				return true;
			}
			var text = candidate.Value;
			if (IsKeyword(text, "unset") || IsKeyword(text, "revert"))
				text = CssProperties.IsInherited(candidate.Name) ? "inherit" : "initial";

			if (IsKeyword(text, "initial"))
			{
				usesDefault = property.DefaultValueCreator != null;
				value = usesDefault && previous.UsesDefault ? previous.Value : property.GetDefaultValue(element);
				return true;
			}
			if (IsKeyword(text, "inherit"))
			{
				// For legacy font-style, the combined FontAttributes doesn't identify the source of Bold.
				if (candidate.Order >= 0 && candidate.Name != "font-style"
					&& TryGetParentValue(element, candidate.Name, property, state, out value))
					return true;

				if (parentState.Inherited != null && parentState.Inherited.TryGetValue(candidate.Name, out var inherited))
				{
					foreach (var fallback in inherited)
						if (TryConvert(element, property, fallback, ElementState.Empty, state, out value))
							return true;
				}
				if (!TryGetParentValue(element, candidate.Name, property, state, out value))
				{
					usesDefault = property.DefaultValueCreator != null;
					value = usesDefault && previous.UsesDefault ? previous.Value : property.GetDefaultValue(element);
				}
				// A parent's combined FontAttributes doesn't identify which declaration supplied Bold.
				if (candidate.Name == "font-style" && value is FontAttributes flags)
					value = flags & FontAttributes.Italic;
				return true;
			}

			var normalized = CssProperties.NormalizeValue(candidate.Name, property, text);
			if (normalized == null)
			{
				value = null;
				return false;
			}
			// Keep mutable conversions local to this element and stable across deferred walks.
			if (normalized == previous.ConvertedText)
			{
				value = previous.Value;
				convertedText = normalized;
				return true;
			}
			try
			{
				value = CssProperties.Convert(element, normalized, property);
				if (!CssProperties.CanShareConversion(value))
					convertedText = normalized;
				return true;
			}
			catch (Exception e)
			{
				// Like browsers, an invalid value is ignored and the next declaration in the cascade is used.
				MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: '{candidate.Name}: {candidate.Value}' is ignored: {e.Message}");
				value = null;
				return false;
			}
		}

		static bool TryGetParentValue(VisualElement element, string name, BindableProperty property, ElementState state, out object? value)
		{
			if (element.Parent is IStylable parent && parent.GetProperty(name, inheriting: false) is { } parentProperty
				&& parentProperty.ReturnType == property.ReturnType)
			{
				state.TrackParentProperty(parentProperty);
				value = ((BindableObject)parent).GetValue(parentProperty);
				return true;
			}
			value = null;
			return false;
		}

		internal static bool IsKeyword(string value, string keyword) => string.Equals(value, keyword, StringComparison.OrdinalIgnoreCase);

		sealed class MediaState
		{
			public Dictionary<CssMediaQuery, bool> Results { get; } = new();
			public bool HasPartialTransition { get; set; }
		}

		sealed class ScopedHoverState
		{
			public int Count;
		}

		sealed class Context
		{
			readonly Window? _window;

			public Context(Window? window) => _window = window;

			public bool Evaluate(CssMediaQuery query)
			{
				// A CSS property callback can change the theme before this query is first registered.
				// Until the window has a size, and for elements that aren't in a window, @media rules don't apply.
				return _window != null && _window.Width > 0 && _window.Height > 0
					&& query.Matches(_window.Width, _window.Height, Application.Current?.RequestedTheme ?? AppTheme.Unspecified);
			}

			public bool Matches(CssMediaQuery query)
			{
				var matches = Evaluate(query);
				if (_window != null)
				{
					var state = s_mediaResults.GetValue(_window, static _ => new MediaState());
					if (!state.Results.TryGetValue(query, out var previous))
						state.Results.Add(query, matches);
					else if (previous != matches)
						// A partial walk can observe a transition even if the window returns to its old size.
						state.HasPartialTransition = true;
				}
				return matches;
			}
		}

		readonly struct AppliedValue
		{
			public AppliedValue(SetterSpecificity specificity, object? value, string? convertedText = null, bool usesDefault = false,
				BindableObject.SetValuePrivateFlags writeFlags = BindableObject.SetValuePrivateFlags.Default)
			{
				Specificity = specificity;
				Value = value;
				ConvertedText = convertedText;
				UsesDefault = usesDefault;
				WriteFlags = writeFlags;
			}

			public SetterSpecificity Specificity { get; }
			public object? Value { get; }
			public string? ConvertedText { get; }
			public bool UsesDefault { get; }
			public BindableObject.SetValuePrivateFlags WriteFlags { get; }
		}

		readonly struct Candidate
		{
			public Candidate(string name, string value, bool important, Selector.SelectorSpecificity specificity, int order, double? transformValue = null,
				Type? computedType = null, object? computedValue = null)
			{
				Name = name;
				Value = value;
				Important = important;
				Specificity = specificity;
				Order = order;
				TransformValue = transformValue;
				ComputedType = computedType;
				ComputedValue = computedValue;
			}

			public string Name { get; }
			public string Value { get; }
			public bool Important { get; }
			public Selector.SelectorSpecificity Specificity { get; }
			public double? TransformValue { get; }
			public Type? ComputedType { get; }
			public object? ComputedValue { get; }

			/// <summary>The position in the cascade; -1 for a value inherited from an ancestor.</summary>
			public int Order { get; }

			public Candidate With(string name, string value) => new Candidate(name, value, Important, Specificity, Order);

			public Candidate WithTransformValue(double value) => new Candidate(Name, Value, Important, Specificity, Order, value);

			public Candidate AsInherited(Type? computedType = null, object? computedValue = null)
				=> new Candidate(Name, Value, Important, Specificity, -1, computedType: computedType, computedValue: computedValue);

			public int CompareTo(Candidate other)
			{
				if (Important != other.Important)
					return Important ? 1 : -1;
				var specificity = Specificity.CompareTo(other.Specificity);
				return specificity != 0 ? specificity : Order.CompareTo(other.Order);
			}

			// The same priority as with the default CSS support: a style-level value ranked by the selector's specificity.
			public SetterSpecificity GetSpecificity()
				=> new SetterSpecificity(SetterSpecificity.StyleImplicit,
					(byte)Math.Min(byte.MaxValue, Specificity.Id),
					(byte)Math.Min(byte.MaxValue, Specificity.Class),
					// Keep the CSS slot distinct from the implicit XAML style's slot, even for '*'.
					(byte)Math.Clamp(Specificity.Type, 1, byte.MaxValue));
		}

		sealed class ElementState
		{
			public static readonly ElementState Empty = new ElementState(null, null, false, false);

			public ElementState(Dictionary<string, string>? variables, Dictionary<string, List<Candidate>>? inherited, bool usesStatePseudoClasses, bool usesSiblings)
			{
				Variables = variables;
				Inherited = inherited;
				UsesStatePseudoClasses = usesStatePseudoClasses;
				UsesSiblings = usesSiblings;
			}

			/// <summary>Custom properties of the element, with their values computed.</summary>
			public Dictionary<string, string>? Variables { get; }

			/// <summary>Values of inherited properties, for the children.</summary>
			public Dictionary<string, List<Candidate>>? Inherited { get; set; }

			public bool UsesStatePseudoClasses { get; }
			public bool UsesHover { get; init; }
			public List<View>? HoverAncestors { get; set; }
			public bool UsesSiblings { get; }
			public bool UsesThicknessFallback { get; set; }
			public HashSet<BindableProperty>? ParentProperties { get; private set; }
			public List<StyleSheet>? AppliedSheets { get; set; }

			public void TrackParentProperty(BindableProperty property)
				=> (ParentProperties ??= new()).Add(property);

			/// <summary>The values set on the element by the last pass, to replace them on the next one.</summary>
			public Dictionary<BindableProperty, AppliedValue>? Applied { get; set; }
		}
	}
}
