using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Foundation;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform
{
	internal interface IContentViewAccessibility
	{
		bool HasAccessibleGesture { get; }
		bool? IsInAccessibleTree { get; }
	}

	internal interface IRefreshesContentRolesAfterMapping
	{
	}

	internal interface IStockDecorativeAccessibilityHandler
	{
		UIView? GetStockAccessibilityContentHost(UIView platformView);
	}

	public static partial class SemanticExtensions
	{
		static readonly ConditionalWeakTable<UIView, ContentSemanticsDefaults> s_contentSemanticsDefaults = new();
		static readonly ConditionalWeakTable<UIView, ContentRoleDefault> s_contentRoleDefaults = new();
		static readonly ConditionalWeakTable<UIView, SubviewScanPosition> s_subviewScanPositions = new();
		static readonly Selector s_accessibilityElementsSelector = new("accessibilityElements");
		static readonly Selector s_accessibilityElementCountSelector = new("accessibilityElementCount");
		static readonly Selector s_accessibilityElementAtIndexSelector = new("accessibilityElementAtIndex:");
		static readonly IntPtr s_defaultViewAccessibilityCount = GetMethodImplementation(
			Class.GetHandle("UIView"), s_accessibilityElementCountSelector.Handle);
		static readonly IntPtr s_defaultObjectAccessibilityCount = GetMethodImplementation(
			Class.GetHandle("NSObject"), s_accessibilityElementCountSelector.Handle);
		static readonly IntPtr s_defaultViewAccessibilityElements = GetMethodImplementation(
			Class.GetHandle("UIView"), s_accessibilityElementsSelector.Handle);
		static readonly NSString s_accessibilityElementsKey = new("accessibilityElements");
		static readonly Selector s_isAccessibilityElementSelector = new("isAccessibilityElement");
		static readonly IntPtr s_defaultViewClass = Class.GetHandle("UIView");
		static readonly IntPtr s_defaultViewIsAccessibilityElement = GetMethodImplementation(
			s_defaultViewClass, s_isAccessibilityElementSelector.Handle);
		static readonly Selector s_setAlphaSelector = new("setAlpha:");
		static readonly IntPtr s_defaultViewSetAlpha = GetMethodImplementation(
			Class.GetHandle("UIView"), s_setAlphaSelector.Handle);
		static readonly Selector s_setHiddenSelector = new("setHidden:");
		static readonly IntPtr s_defaultViewSetHidden = GetMethodImplementation(
			Class.GetHandle("UIView"), s_setHiddenSelector.Handle);
		static readonly NSString s_isAccessibilityElementKey = new("isAccessibilityElement");
		static readonly NSString s_subviewsKey = new("subviews");
		const int MaxAccessibleSubviewDepth = 32;
		const int MaxCustomAccessibilityVisits = 512;
		const int MaxIndexedAccessibilityReads = 4096;
		const int MaxRetainedContentRoleHosts = 32;
		[ThreadStatic]
		static ContentRoleRefreshBatch? s_contentRoleRefreshBatch;
		[ThreadStatic]
		static List<UIView>? s_outerContentRoleHosts;
		[ThreadStatic]
		static bool s_collectContentRoleRefreshes;
		[ThreadStatic]
		static UIView? s_mappingExplicitRole;
		[ThreadStatic]
		static IViewHandler? s_mappingExplicitRoleHandler;
		[ThreadStatic]
		static UIView? s_automationMappingView;
		[ThreadStatic]
		static bool s_roleBeforeAutomationCustomization;
		[ThreadStatic]
		static int s_handlerLifecycleCallbackVersion;
		[ThreadStatic]
		static int s_contentRoleProviderCallbackVersion;
		[ThreadStatic]
		static HashSet<IViewHandler>? s_refreshingContentSemantics;
		[ThreadStatic]
		static IViewHandler? s_preservingContentMappedRole;
		[ThreadStatic]
		static UIView? s_contentRoleWriteTarget;
		[ThreadStatic]
		static bool? s_contentRoleWrite;
		[ThreadStatic]
		static IElementHandler? s_bulkContentRoleWriteHandler;

		internal static void RecordContentRoleWrite(UIView target, bool value)
		{
			// A nested Semantics update is replayed separately, not as a Content override.
			if (ReferenceEquals(s_contentRoleWriteTarget, target)
				&& s_roleMappingProperty != nameof(IView.Semantics)
				&& (s_bulkContentRoleWriteHandler is null
					|| (PropertyMapperPassScope.Current is { Keys: { } keys, CurrentKeyIndex: >= 0 } pass
						&& ReferenceEquals(pass.Handler, s_bulkContentRoleWriteHandler)
						&& keys[pass.CurrentKeyIndex] == nameof(IContentView.Content))))
				s_contentRoleWrite = value;
		}

		internal static void ResetContentRoleWrite(ContentView target)
		{
			if (ReferenceEquals(s_contentRoleWriteTarget, target))
				s_contentRoleWrite = null;
		}

		internal readonly struct ContentRoleWriteScope : IDisposable
		{
			readonly UIView? _previousTarget;
			readonly bool? _previousRole;
			readonly IElementHandler? _previousBulkHandler;
			readonly UIView? _target;

			internal ContentRoleWriteScope(UIView? target, IElementHandler? bulkHandler = null)
			{
				_target = target;
				_previousTarget = s_contentRoleWriteTarget;
				_previousRole = s_contentRoleWrite;
				_previousBulkHandler = s_bulkContentRoleWriteHandler;
				if (target is not null)
				{
					s_contentRoleWriteTarget = target;
					s_contentRoleWrite = null;
					s_bulkContentRoleWriteHandler = bulkHandler;
				}
			}

			internal bool? Role => _target is null ? null : s_contentRoleWrite;

			public void Dispose()
			{
				if (_target is not null)
				{
					var role = s_contentRoleWrite;
					s_contentRoleWriteTarget = _previousTarget;
					s_contentRoleWrite = _previousRole;
					s_bulkContentRoleWriteHandler = _previousBulkHandler;
					// The enclosing mapper pass may not be tracking Content writes here.
					if (role is { } value && ReferenceEquals(_target, _previousTarget))
						RecordContentRoleWrite(_target, value);
				}
			}
		}

		internal static int HandlerLifecycleCallbackVersion => s_handlerLifecycleCallbackVersion;

		internal static int ContentRoleProviderCallbackVersion => s_contentRoleProviderCallbackVersion;

		internal static void NotifyHandlerLifecycleCallback() => s_handlerLifecycleCallbackVersion++;

		internal const string ExcludedWithChildrenPropertyName = "ExcludedWithChildren";

		[ThreadStatic]
		static IElementHandler? s_roleMappingHandler;
		[ThreadStatic]
		static string? s_roleMappingProperty;

		internal static bool IsMappingContentRole(IElementHandler handler, string property) =>
			ReferenceEquals(s_roleMappingHandler, handler) && s_roleMappingProperty == property;

		internal static bool IsCoordinatingAutomationRole(IElementHandler handler) =>
			handler is ElementHandler or IRefreshesContentRolesAfterMapping
			&& (IsMappingContentRole(handler, nameof(IContentViewAccessibility.IsInAccessibleTree))
				|| ReferenceEquals(PropertyMapperPassScope.Current?.Handler, handler));

		internal static bool RefreshesAfterContentMapping(IElementHandler handler) =>
			RuntimeFeature.IsAccessibilityContentHierarchyEnabled && handler is Handlers.ElementHandler and IViewHandler
				&& handler.VirtualView is IContentView or IRefreshView;

		internal static void ContentMapped(IViewHandler handler)
		{
			// ElementHandler refreshes after app mappings; keep direct mapper calls working too.
			if (RuntimeFeature.IsAccessibilityContentHierarchyEnabled && (!RefreshesAfterContentMapping(handler)
				|| (!handler.IsMappingProperties() && !IsMappingContentRole(handler, nameof(IContentView.Content)))))
				ContentChanged(handler);
		}

		internal static void UpdateContentRoleMapping(IPropertyMapper? mapper, IElementHandler handler, IElement view, string property)
		{
			var previousHandler = s_roleMappingHandler;
			var previousProperty = s_roleMappingProperty;
			s_roleMappingHandler = handler;
			s_roleMappingProperty = property;
			try
			{
				if (property == nameof(IContentView.Content) && handler.PlatformView is UIView host
					&& s_contentSemanticsDefaults.TryGetValue(host, out var defaults))
					defaults.ContentMappingVersion++;

				mapper?.UpdateProperty(handler, view, property);
			}
			finally
			{
				s_roleMappingHandler = previousHandler;
				s_roleMappingProperty = previousProperty;
			}
		}

		internal static ContentRoleRefreshScope BeginContentRoleRefresh()
		{
			if (s_collectContentRoleRefreshes || !RuntimeFeature.IsAccessibilityContentHierarchyEnabled)
				return default;

			s_collectContentRoleRefreshes = true;
			return new(true);
		}

		internal readonly struct ContentRoleRefreshScope(bool ownsBatch) : IDisposable
		{
			public void Dispose()
			{
				if (!ownsBatch)
					return;

				s_collectContentRoleRefreshes = false;
				var batch = s_contentRoleRefreshBatch;
				s_contentRoleRefreshBatch = null;
				batch?.Flush();
			}
		}

		sealed class ContentRoleRefreshBatch
		{
			HashSet<UIView>? _visited;
			List<UIView>? _hosts;
			HashSet<UIView>? _deferredContent;

			internal void DeferContent(UIView platformView) =>
				(_deferredContent ??= new()).Add(platformView);

			internal void RegisterContentHost(UIView platformView)
			{
				if (_visited?.Contains(platformView) != true)
					return;

				var hosts = _hosts ??= new();
				if (hosts.Contains(platformView))
					return;

				// Descendants already visited won't collect this new host. Insert it after its
				// queued ancestors so the reverse-order flush still refreshes descendants first.
				for (var ancestor = platformView.Superview; ancestor is not null; ancestor = ancestor.Superview)
				{
					int index = hosts.IndexOf(ancestor);
					if (index >= 0)
					{
						hosts.Insert(index + 1, platformView);
						return;
					}
				}

				hosts.Insert(0, platformView);
			}

			internal void Collect(UIView? ancestor)
			{
				int firstHost = _hosts?.Count ?? 0;
				for (; ancestor is not null && (_visited ??= new()).Add(ancestor); ancestor = ancestor.Superview)
				{
					if (s_contentSemanticsDefaults.TryGetValue(ancestor, out var saved))
					{
						if (saved.IsRefreshingMapper)
						{
							saved.NeedsRoleRefresh = true;
							break;
						}
						(_hosts ??= new()).Add(ancestor);
					}
				}

				// Add new hosts outermost first; a previously visited host already has its
				// ancestors ahead of it. Reversing the full list at flush gives inside-out order.
				_hosts?.Reverse(firstHost, _hosts.Count - firstHost);
			}

			public void Flush()
			{
				if (_deferredContent is not null)
				{
					foreach (var platformView in _deferredContent)
					{
						if (IsAccessibleBranch(platformView) && platformView.Superview is { } parent && !HasInaccessibleAncestor(parent))
							Collect(parent);
					}
				}

				// Evaluate content hosts after descendants finish mapping and attaching.
				if (_hosts is not null)
					for (int i = _hosts.Count - 1; i >= 0; i--)
						RefreshContentHost(_hosts[i]);

				if (_deferredContent is not null)
				{
					foreach (var platformView in _deferredContent)
					{
						if (platformView.Superview is { } parent && _visited?.Contains(parent) != true)
							RefreshAncestorContentRoles(platformView, stopAtInaccessibleAncestor: true);
					}
				}
			}
		}

		internal static void UpdateSemantics(this UIBarItem platformView, Semantics? semantics)
		{
			if (semantics == null)
				return;

			platformView.AccessibilityLabel = semantics.Description;
			platformView.AccessibilityHint = semantics.Hint;

			var accessibilityTraits = platformView.AccessibilityTraits;
			var hasHeader = (accessibilityTraits & UIAccessibilityTrait.Header) == UIAccessibilityTrait.Header;

			if (semantics.IsHeading)
			{
				if (!hasHeader)
				{
					platformView.AccessibilityTraits = accessibilityTraits | UIAccessibilityTrait.Header;
				}
			}
			else
			{
				if (hasHeader)
				{
					platformView.AccessibilityTraits = accessibilityTraits & ~UIAccessibilityTrait.Header;
				}
			}
		}

		/// <summary>
		/// Posts a VoiceOver screen changed notification to return focus to the specified view.
		/// This is typically used when an input view is dismissed and focus should return to the original control.
		/// </summary>
		/// <param name="platformView">The platform view that should receive focus.</param>
		/// <remarks>This method must be called on the UI thread.</remarks>
		/// <exception cref="ArgumentNullException"><paramref name="platformView"/> is <see langword="null"/>.</exception>
		public static void PostAccessibilityFocusNotification(this UIView platformView)
		{
			ArgumentNullException.ThrowIfNull(platformView);

			UIAccessibility.PostNotification(UIAccessibilityPostNotification.ScreenChanged, platformView);
		}

		/// <summary>
		/// Posts a VoiceOver screen changed notification for an input view when it becomes visible.
		/// This ensures VoiceOver shifts focus to the input view (e.g., UIPickerView, UIDatePicker) when it appears.
		/// </summary>
		/// <param name="platformView">The platform view that hosts the input view. This receiver is not the notification target.</param>
		/// <param name="inputView">The input view that should receive focus, or <see langword="null"/> if no notification should be posted.</param>
		/// <remarks>
		/// This method must be called on the UI thread. The notification targets <paramref name="inputView"/>;
		/// passing <see langword="null"/> for <paramref name="inputView"/> is a no-op.
		/// </remarks>
		/// <exception cref="ArgumentNullException"><paramref name="platformView"/> is <see langword="null"/>.</exception>
		public static void PostAccessibilityFocusNotification(this UIView platformView, UIView? inputView)
		{
			ArgumentNullException.ThrowIfNull(platformView);

			if (inputView is null)
			{
				return;
			}

			// By the time EditingDidBegin is called, the InputView should be ready
			// If InputView is not in window yet, post with minimal delay
			if (inputView.Window is not null)
			{
				UIAccessibility.PostNotification(UIAccessibilityPostNotification.ScreenChanged, inputView);
			}
			else
			{
				// Use DispatchQueue with minimal delay if not in window yet
				Foundation.NSRunLoop.Main.BeginInvokeOnMainThread(() =>
				{
					if (inputView.Window is not null)
					{
						UIAccessibility.PostNotification(UIAccessibilityPostNotification.ScreenChanged, inputView);
					}
				});
			}
		}

		public static void UpdateSemantics(this UIView platformView, IView view)
		{
			var semantics = view?.Semantics;

			if (view is IContentView contentView && UsesContentSemantics(platformView, view))
			{
				UpdateContentSemantics(platformView, contentView, semantics);
				return;
			}

			// Null semantics (e.g. ClearValue): reverse any previous promotion so the layout
			// stops announcing stale content and its children become navigable again.
			if (semantics is null)
			{
				if (view is ILayout && platformView is not UIControl && platformView.IsAccessibilityElement)
				{
					platformView.IsAccessibilityElement = false;
					platformView.AccessibilityLabel = null;
					platformView.AccessibilityHint = null;
					if (platformView is MauiView clearedMauiView)
					{
						clearedMauiView.SynthesizeAccessibilityLabelFromChildren = false;
					}
				}

				return;
			}

			// For layout containers with a Hint set, decide on an AccessibilityLabel that gives
			// VoiceOver the children's content (matching Android TalkBack behavior).
			// - If the developer explicitly set Description, respect it as the label — don't
			//   second-guess by appending children. This preserves the pre-fix contract for
			//   apps that deliberately set Description as a curated summary.
			// - If only Hint is set (no Description), synthesize a label from the children's
			//   text so VoiceOver reads "[children], [hint]" instead of just "[hint]".
			// We gate on Hint only (not Description) so Description-only layouts retain their
			// existing legacy-path behavior.
			if (view is ILayout layout &&
				!string.IsNullOrWhiteSpace(semantics.Hint))
			{
				if (!string.IsNullOrWhiteSpace(semantics.Description))
				{
					// Explicit Description wins — honor the developer's curated label.
					platformView.AccessibilityLabel = semantics.Description;
					if (platformView is MauiView mauiViewWithDesc)
					{
						mauiViewWithDesc.SynthesizeAccessibilityLabelFromChildren = false;
					}
				}
				else if (platformView is MauiView mauiViewLayout)
				{
					// Defer synthesis to MauiView.AccessibilityLabel's getter so child text changes
					// are picked up on each VoiceOver focus (avoids stale one-shot snapshot).
					mauiViewLayout.SynthesizeAccessibilityLabelFromChildren = true;
					mauiViewLayout.AccessibilityLabel = null;
				}
				else
				{
					// Non-MauiView platform view (rare for ILayout): fall back to one-shot snapshot.
					var synthesizedLabel = SynthesizeAccessibilityLabelFromChildren(layout);
					platformView.AccessibilityLabel = !string.IsNullOrWhiteSpace(synthesizedLabel)
						? synthesizedLabel
						: null;
				}

				platformView.AccessibilityHint = semantics.Hint;

				// Make the container the primary accessibility element so VoiceOver announces
				// "[label], [hint]" as a single focus unit.
				platformView.IsAccessibilityElement = true;

				// If a TapGestureRecognizer was wired up first, GesturePlatformManager may have
				// already set ShouldGroupAccessibilityChildren=true. Clear it now: once the layout
				// is a leaf accessibility element the grouping flag is redundant, and some iOS
				// versions silently drop the parent's accessibilityLabel/hint when both are set.
				platformView.ShouldGroupAccessibilityChildren = false;

				// Safe to early-return: an ILayout MAUI view never produces a UISearchBar/UIControl/
				// UIStepper/UIPageControl platform view, so the internal UpdateSemantics branches for
				// those types are not applicable here. Heading trait is explicitly applied below.
				UpdateSemanticsHeading(platformView, semantics);
				return;
			}

			// If a layout previously had Hint set (triggering the synthesis branch above which
			// promotes the layout to an accessibility element) and the Hint/Description was later
			// cleared, restore the layout to a non-leaf so VoiceOver can navigate into its children
			// again. Layouts default to IsAccessibilityElement=false; the legacy path below only
			// flips it to true and never back to false, so without this reset the layout would
			// remain a silent leaf.
			if (view is ILayout
				&& platformView is not UIControl
				&& string.IsNullOrWhiteSpace(semantics.Hint)
				&& string.IsNullOrWhiteSpace(semantics.Description)
				&& platformView.IsAccessibilityElement)
			{
				platformView.IsAccessibilityElement = false;
				if (platformView is MauiView demotedMauiView)
				{
					demotedMauiView.SynthesizeAccessibilityLabelFromChildren = false;
				}
			}

			UpdateSemantics(platformView, semantics);
		}

		static void UpdateContentSemantics(UIView platformView, IContentView view, Semantics? semantics)
		{
			bool? explicitRole = GetExplicitContentRole(platformView, view);
			if (semantics is null || !HasContentSemantics(semantics))
			{
				if (s_contentSemanticsDefaults.TryGetValue(platformView, out var saved))
				{
					saved.Restore(platformView, explicitRole);
					s_contentSemanticsDefaults.Remove(platformView);
					RecheckMatchingAutomationRole(platformView, view, explicitRole, platformView.IsAccessibilityElement);
				}

				return;
			}

			var defaults = s_contentSemanticsDefaults.GetValue(platformView, static native =>
			{
				s_contentRoleRefreshBatch?.RegisterContentHost(native);
				return new(native);
			});
			defaults.SetContent(view, semantics.IsHeading);
			bool stillOwnsView;
			if (HasSemanticText(semantics) || view is IContentViewAccessibility { HasAccessibleGesture: true })
			{
				platformView.AccessibilityLabel = semantics.Description;
				platformView.AccessibilityHint = semantics.Hint;
				stillOwnsView = ApplyContentRole(platformView, view, defaults, explicitRole);
			}
			else
			{
				// A heading trait alone does not make a container a leaf.
				defaults.RestoreRoleAndText(platformView, explicitRole);
				stillOwnsView = RecheckMatchingAutomationRole(platformView, view, explicitRole, platformView.IsAccessibilityElement);
			}
			if (stillOwnsView)
				UpdateSemanticsHeading(platformView, semantics.IsHeading || defaults.IsHeading);
		}

		static bool ApplyContentRole(UIView platformView, IContentView view, ContentSemanticsDefaults defaults, bool? explicitRole)
		{
			var settings = view as IContentViewAccessibility;
			bool groupChildren = explicitRole != true && !defaults.HasSemanticHeading
				&& !defaults.IsAccessibilityElement && !defaults.IsHeading && settings?.HasAccessibleGesture != true;
			if (groupChildren)
			{
				var handler = view.Handler;
				var mappedVirtualView = handler?.VirtualView;
				var mappedPlatformView = handler?.PlatformView;
				int mappingVersion = defaults.MappingVersion;
				for (int attempt = 0; ; attempt++)
				{
					var presentedContent = view.PresentedContent;
					int contentMappingVersion = defaults.ContentMappingVersion;
					groupChildren = HasAccessibleSubview(platformView);
					// Native providers can tear down the host or run a newer Semantics mapping.
					if (platformView.Handle == IntPtr.Zero || !ReferenceEquals(handler, view.Handler)
						|| !ReferenceEquals(mappedVirtualView, handler?.VirtualView)
						|| !ReferenceEquals(mappedPlatformView, handler?.PlatformView)
						|| !s_contentSemanticsDefaults.TryGetValue(platformView, out var current) || !ReferenceEquals(defaults, current)
						|| defaults.MappingVersion != mappingVersion)
						return false;

					if (defaults.ContentMappingVersion == contentMappingVersion
						&& ReferenceEquals(presentedContent, view.PresentedContent))
						break;

					// A nested Content mapping may skip replaying Semantics while a replay is active.
					// In that case, rescan once rather than committing a result from detached content.
					if (attempt != 0)
						return false;
				}

				explicitRole = GetExplicitContentRole(platformView, view);
				groupChildren &= explicitRole != true && !defaults.HasSemanticHeading && settings?.HasAccessibleGesture != true;
			}

			var isElement = explicitRole ?? !groupChildren;
			if (platformView.IsAccessibilityElement != isElement)
				platformView.IsAccessibilityElement = isElement;
			if (platformView.ShouldGroupAccessibilityChildren != groupChildren)
				platformView.ShouldGroupAccessibilityChildren = groupChildren;

			return RecheckMatchingAutomationRole(platformView, view, explicitRole, isElement);
		}

		static bool RecheckMatchingAutomationRole(UIView platformView, IContentView view, bool? explicitRole, bool isElement)
		{
			// A matching custom mapping may have assigned the fallback or done nothing.
			// Replay it only when the framework role actually diverges.
			if (explicitRole is null && view.Handler is IViewHandler handler
				&& !ReferenceEquals(s_automationMappingView, platformView)
				&& !handler.IsMappingProperties()
				&& s_contentRoleDefaults.TryGetValue(platformView, out var saved)
				&& saved.IsOwnedBy(view) && saved.MatchingFallback is { } previous && previous != isElement)
			{
				var previousReplay = s_recheckingAutomationRole;
				s_recheckingAutomationRole = platformView;
				try
				{
					handler.UpdateValue(nameof(IContentViewAccessibility.IsInAccessibleTree));
				}
				finally
				{
					s_recheckingAutomationRole = previousReplay;
				}
				if (!ReferenceEquals(handler.VirtualView, view) || !ReferenceEquals(handler.PlatformView, platformView)
					|| !ReferenceEquals(view.Handler, handler) || platformView.Handle == IntPtr.Zero)
					return false;

				if (platformView.IsAccessibilityElement && platformView.ShouldGroupAccessibilityChildren)
					platformView.ShouldGroupAccessibilityChildren = false;
			}

			return true;
		}

		internal static void RefreshAncestorContentRoles(UIView platformView, bool stopAtInaccessibleAncestor = false)
		{
			if (platformView.Handle == IntPtr.Zero
				|| !RuntimeFeature.IsAccessibilityContentHierarchyEnabled || ReferenceEquals(s_mappingExplicitRole, platformView)
				|| ReferenceEquals(s_recheckingAutomationRole, platformView)
				|| (s_contentSemanticsDefaults.TryGetValue(platformView, out var current) && current.IsRefreshingMapper))
				return;

			if (stopAtInaccessibleAncestor && !IsAccessibleBranch(platformView))
				return;

			if (s_collectContentRoleRefreshes)
			{
				if (platformView.Superview is { } parent)
				{
					if (stopAtInaccessibleAncestor && HasInaccessibleAncestor(parent))
					{
						// A partial walk would break the batch's inside-out ordering if the branch is re-included.
						(s_contentRoleRefreshBatch ??= new()).DeferContent(platformView);
						return;
					}

					if (s_contentRoleRefreshBatch is null && !HasContentRoleHost(parent))
						return;

					(s_contentRoleRefreshBatch ??= new()).Collect(parent);
				}
				return;
			}

			// Capture the original hosts before a mapper can detach or reparent a native view.
			UIView? firstHost = null;
			UIView? secondHost = null;
			var outerHosts = s_outerContentRoleHosts;
			int start = outerHosts?.Count ?? 0;
			try
			{
				for (var ancestor = platformView.Superview; ancestor is not null; ancestor = ancestor.Superview)
				{
					if (stopAtInaccessibleAncestor && !IsAccessibleBranch(ancestor))
						break;
					if (!s_contentSemanticsDefaults.TryGetValue(ancestor, out _))
						continue;

					if (firstHost is null)
						firstHost = ancestor;
					else if (secondHost is null)
						secondHost = ancestor;
					else
						(outerHosts ??= s_outerContentRoleHosts ??= new()).Add(ancestor);
				}

				if (firstHost is null || !RefreshContentHost(firstHost)
					|| secondHost is null || !RefreshContentHost(secondHost) || outerHosts is null)
					return;

				for (int i = start, end = outerHosts.Count; i < end; i++)
					if (!RefreshContentHost(outerHosts[i]))
						break;
			}
			finally
			{
				// Reentrant refreshes use and release their own suffix of the scratch list.
				if (outerHosts is not null && outerHosts.Count > start)
				{
					outerHosts.RemoveRange(start, outerHosts.Count - start);
					if (start == 0 && outerHosts.Capacity > MaxRetainedContentRoleHosts)
						s_outerContentRoleHosts = null;
				}
			}
		}

		static bool HasContentRoleHost(UIView? ancestor)
		{
			for (; ancestor is not null; ancestor = ancestor.Superview)
				if (s_contentSemanticsDefaults.TryGetValue(ancestor, out _))
					return true;

			return false;
		}

		static bool HasInaccessibleAncestor(UIView? ancestor)
		{
			for (; ancestor is not null; ancestor = ancestor.Superview)
				if (!IsAccessibleBranch(ancestor))
					return true;

			return false;
		}

		static bool RefreshContentHost(UIView ancestor)
		{
			if (ancestor.Handle != IntPtr.Zero
					&& s_contentSemanticsDefaults.TryGetValue(ancestor, out var saved)
					&& saved.TryGetContent(out var view)
					&& view.Handler is IViewHandler handler
					&& ReferenceEquals(handler.PlatformView, ancestor)
					&& ReferenceEquals(handler.VirtualView, view))
			{
				// The active walk will continue past this host after its mapper finishes.
				if (saved.IsRefreshingMapper)
				{
					saved.NeedsRoleRefresh = true;
					return false;
				}

				saved.IsRefreshingMapper = true;
				try
				{
					handler.UpdateValue(nameof(IView.Semantics));
					// Replay once with the final descendant state, preserving app mapper overrides.
					// A mapper which repeatedly mutates the tree must not cause an endless refresh.
					if (saved.NeedsRoleRefresh)
					{
						saved.NeedsRoleRefresh = false;
						handler.UpdateValue(nameof(IView.Semantics));
					}
				}
				finally
				{
					saved.IsRefreshingMapper = false;
					saved.NeedsRoleRefresh = false;
				}
			}

			return true;
		}

		internal static bool UsesContentSemantics(UIView platformView, IView view) =>
			RuntimeFeature.IsAccessibilityContentHierarchyEnabled && IsContentSemanticsHost(platformView, view);

		internal static bool IsContentSemanticsHost(UIView platformView, IView view) =>
			view is IContentView and not ILayout && platformView is not (UIControl or SemanticSwitchContentView);

		static bool HasContentSemantics(Semantics semantics) =>
			semantics.IsHeading || HasSemanticText(semantics);

		static bool HasSemanticText(Semantics semantics) =>
			!string.IsNullOrWhiteSpace(semantics.Description) || !string.IsNullOrWhiteSpace(semantics.Hint);

		internal static bool CanRefreshContentSemantics(IViewHandler handler) =>
			handler.VirtualView is { } view && handler.PlatformView is UIView platformView
				&& UsesContentSemantics(platformView, view)
				&& view.Semantics is { } semantics && HasContentSemantics(semantics);

		internal static bool RefreshContentSemantics(IViewHandler handler, bool preserveMappedRole = false)
		{
			if (!CanRefreshContentSemantics(handler))
				return false;

			// A Semantics mapper can remap Content. Let that Content mapping run, but don't
			// replay the Semantics mapper again while a content-triggered replay is active.
			var refreshing = s_refreshingContentSemantics ??= new(ReferenceEqualityComparer.Instance);
			if (!refreshing.Add(handler))
				return false;

			var previous = s_preservingContentMappedRole;
			s_preservingContentMappedRole = preserveMappedRole ? handler : null;
			try
			{
				handler.UpdateValue(nameof(IView.Semantics));
			}
			finally
			{
				s_preservingContentMappedRole = previous;
				refreshing.Remove(handler);
			}
			return true;
		}

		internal static void ContentChanged(IViewHandler handler, bool preserveMappedRole = false)
		{
			using var refresh = BeginContentRoleRefresh();
			RefreshContentSemantics(handler, preserveMappedRole);
			// Coalesce mapper notifications, but also account for an UpdateValue override's final role.
			if (handler.PlatformView is UIView platformView)
				RefreshAncestorContentRoles(platformView);
		}

		internal static void RestoreContentRole(UIView native, bool role)
		{
			if (native.IsAccessibilityElement != role)
				native.IsAccessibilityElement = role;
			if (role && native.ShouldGroupAccessibilityChildren)
				native.ShouldGroupAccessibilityChildren = false;
		}

		internal static void RestoreContentMappedRole(UIView native, IElement owner, bool? role)
		{
			SaveContentMappedRole(native, owner, role);
			if (role is { } isElement)
				RestoreContentRole(native, isElement);
		}

		internal static void SaveContentMappedRole(UIView native, IElement owner, bool? role)
		{
			if (s_contentSemanticsDefaults.TryGetValue(native, out var saved)
				&& saved.TryGetContent(out var view) && ReferenceEquals(view, owner))
				saved.ContentMappedRole = role;
		}

		static bool? GetExplicitContentRole(UIView platformView, IContentView view)
		{
			bool? role = (view as IContentViewAccessibility)?.IsInAccessibleTree;
			if (view.Handler is { } handler
				&& !ReferenceEquals(s_mappingExplicitRole, platformView)
				&& !ReferenceEquals(s_automationMappingView, platformView)
				&& !handler.IsMappingProperties()
				&& !IsMappingContentRole(handler, nameof(IContentViewAccessibility.IsInAccessibleTree))
				&& s_contentRoleDefaults.TryGetValue(platformView, out var saved)
				&& saved.IsOwnedBy(view)
				&& saved.RequestedRole == role
				&& saved.EffectiveRole is { } effectiveRole)
				return effectiveRole;

			if (role is null && s_contentSemanticsDefaults.TryGetValue(platformView, out var semantics)
				&& (semantics.IsRefreshingMapper || (s_preservingContentMappedRole is not null
					&& ReferenceEquals(s_preservingContentMappedRole, view.Handler)
					&& !IsMappingContentRole(s_preservingContentMappedRole, nameof(IContentView.Content))))
				&& semantics.ContentMappedRole is { } mappedRole
				&& semantics.TryGetContent(out var owner) && ReferenceEquals(owner, view))
				return mappedRole;

			return role;
		}

		[ThreadStatic]
		static UIView? s_recheckingAutomationRole;

		internal static WeakReference<Action<IElementHandler, IElement>>? DefaultAutomationRoleMapping { get; set; }

		internal static void ApplyAutomationRoleMapping(Action<IElementHandler, IElement> mapping, IElementHandler handler, IElement view)
		{
			if (!RuntimeFeature.IsAccessibilityContentHierarchyEnabled || view is not IView content
				|| !ReferenceEquals(handler.VirtualView, view) || handler.PlatformView is not UIView platformView
				|| !IsContentSemanticsHost(platformView, content))
			{
				mapping(handler, view);
				return;
			}

			var previousView = s_automationMappingView;
			var previousRole = s_roleBeforeAutomationCustomization;
			bool nativeRole = platformView.IsAccessibilityElement;
			s_contentRoleDefaults.TryGetValue(platformView, out var previous);
			bool? previousUnsetRole = previous is { RequestedRole: null } && previous.IsOwnedBy(view)
				? previous.EffectiveRole : null;
			s_automationMappingView = platformView;
			s_roleBeforeAutomationCustomization = nativeRole;
			try
			{
				mapping(handler, view);
				if (!ReferenceEquals(handler.VirtualView, view) || !ReferenceEquals(handler.PlatformView, platformView))
					return;

				var requestedRole = (content as IContentViewAccessibility)?.IsInAccessibleTree;
				bool effectiveRole = platformView.IsAccessibilityElement;
				// A remap while the fallback agrees with a known override does not disprove it.
				if (requestedRole is null && effectiveRole == s_roleBeforeAutomationCustomization
					&& previousUnsetRole != effectiveRole)
				{
					s_contentRoleDefaults.Remove(platformView);
					if (DefaultAutomationRoleMapping?.TryGetTarget(out var defaultMapping) != true
						|| !ReferenceEquals(mapping, defaultMapping))
					{
						bool defaultRole = s_contentSemanticsDefaults.TryGetValue(platformView, out var semantics)
							? semantics.IsAccessibilityElement : nativeRole;
						var matching = new ContentRoleDefault(defaultRole);
						matching.SaveMatchingFallback(view, effectiveRole);
						s_contentRoleDefaults.Add(platformView, matching);
					}
					return;
				}

				SaveAutomationRole(platformView, view, requestedRole, effectiveRole, previous?.Value ?? nativeRole);
			}
			finally
			{
				s_automationMappingView = previousView;
				s_roleBeforeAutomationCustomization = previousRole;
			}
		}

		static void SaveAutomationRole(UIView platformView, IElement owner, bool? requestedRole, bool effectiveRole, bool nativeDefault)
		{
			if (!s_contentRoleDefaults.TryGetValue(platformView, out var saved))
			{
				bool defaultRole = s_contentSemanticsDefaults.TryGetValue(platformView, out var semantics)
					? semantics.IsAccessibilityElement : nativeDefault;
				saved = new(defaultRole);
				s_contentRoleDefaults.Add(platformView, saved);
			}

			saved.SaveOverride(owner, requestedRole, effectiveRole);
		}

		internal static void SaveRendererAutomationRole(IViewHandler handler, UIView platformView, bool mappedRole)
		{
			bool effectiveRole = platformView.IsAccessibilityElement;
			if (effectiveRole != mappedRole && handler.VirtualView is IView content
				&& content is IContentViewAccessibility view && IsContentSemanticsHost(platformView, content))
				SaveAutomationRole(platformView, content, view.IsInAccessibleTree, effectiveRole, mappedRole);
		}

		internal static bool MapContentAccessibilityRole(IViewHandler handler, bool? role)
		{
			if (handler.VirtualView is not { } view || handler.PlatformView is not UIView platformView
				|| !UsesContentSemantics(platformView, view))
				return false;

			// A semantics refresh has already applied the fallback for this replay.
			if (!role.HasValue && ReferenceEquals(s_recheckingAutomationRole, platformView))
			{
				s_roleBeforeAutomationCustomization = platformView.IsAccessibilityElement;
				return true;
			}

			if (role.HasValue && !s_contentRoleDefaults.TryGetValue(platformView, out _))
			{
				bool originalRole = s_contentSemanticsDefaults.TryGetValue(platformView, out var saved)
					? saved.IsAccessibilityElement : platformView.IsAccessibilityElement;
				s_contentRoleDefaults.Add(platformView, new(originalRole));
			}

			if (!role.HasValue && s_contentRoleDefaults.TryGetValue(platformView, out var previousRole))
			{
				platformView.IsAccessibilityElement = previousRole.Value;
				s_contentRoleDefaults.Remove(platformView);
			}

			// A Semantics customization can reapply the automation role on the same view.
			var previousHandler = s_mappingExplicitRoleHandler;
			if (!ReferenceEquals(previousHandler, handler))
			{
				// This Semantics update is part of the active automation mapping, not its final state.
				var previousMapping = s_mappingExplicitRole;
				s_mappingExplicitRoleHandler = handler;
				s_mappingExplicitRole = platformView;
				try
				{
					RefreshContentSemantics(handler);
				}
				finally
				{
					s_mappingExplicitRoleHandler = previousHandler;
					s_mappingExplicitRole = previousMapping;
				}
			}

			// A replacement Semantics mapping can map the label and hint without applying the role.
			// A reentrant update can already have mapped a newer role.
			if (!ReferenceEquals(handler.VirtualView, view) || !ReferenceEquals(handler.PlatformView, platformView))
				return true;
			if (role.HasValue && (view is not IContentViewAccessibility current || current.IsInAccessibleTree == role))
				platformView.IsAccessibilityElement = role.Value;

			// Compare appends with the role produced by the framework, not with the role on entry.
			if (ReferenceEquals(s_automationMappingView, platformView))
				s_roleBeforeAutomationCustomization = platformView.IsAccessibilityElement;

			if (!IsCoordinatingAutomationRole(handler))
				RefreshAncestorContentRoles(platformView);
			return true;
		}

		internal static bool IsNonTransparent(IViewHandler handler, UIView platformView) =>
			platformView.Alpha > 0 && (handler.ContainerView is not UIView container || container.Alpha > 0);

		internal static bool UsesDefaultAlphaSetter(UIView view)
		{
			var implementation = GetMethodImplementation(GetObjectClass(view.Handle), s_setAlphaSelector.Handle);
			GC.KeepAlive(view);
			return implementation == s_defaultViewSetAlpha;
		}

		internal static bool UsesDefaultHiddenSetter(UIView view)
		{
			var implementation = GetMethodImplementation(GetObjectClass(view.Handle), s_setHiddenSelector.Handle);
			GC.KeepAlive(view);
			return implementation == s_defaultViewSetHidden;
		}

		internal static bool IsAccessibleLeaf(IViewHandler handler, UIView view) =>
			view.IsAccessibilityElement && IsAccessibleBranch(view)
				&& (handler.ContainerView is not UIView container || ReferenceEquals(container, view)
					|| IsAccessibleBranch(container));

		internal static bool UsesDefaultWindowMoveCallbacks(UIView view)
		{
			var type = GetObjectClass(view.Handle);
			bool matches = type != IntPtr.Zero
				&& GetMethodImplementation(type, WindowMoveCallbacks.WillMove.Handle) == WindowMoveCallbacks.DefaultWillMove
				&& GetMethodImplementation(type, WindowMoveCallbacks.DidMove.Handle) == WindowMoveCallbacks.DefaultDidMove;
			GC.KeepAlive(view);
			return matches;
		}

		static class WindowMoveCallbacks
		{
			internal static readonly Selector WillMove = new("willMoveToWindow:");
			internal static readonly Selector DidMove = new("didMoveToWindow");
			static readonly IntPtr s_viewClass = Class.GetHandle("UIView");
			internal static readonly IntPtr DefaultWillMove = GetMethodImplementation(s_viewClass, WillMove.Handle);
			internal static readonly IntPtr DefaultDidMove = GetMethodImplementation(s_viewClass, DidMove.Handle);
		}

		internal static bool IsAccessibleSubtree(IViewHandler handler, UIView view)
		{
			var scan = new AccessibilityScan();
			return HasAccessibleBranch(handler.ContainerView as UIView ?? view, 0, ref scan) || scan.IsInconclusive;
		}

		internal static bool CanDeferVisibilityProbe(IViewHandler handler, UIView view) =>
			s_collectContentRoleRefreshes && (handler.ContainerView as UIView ?? view).Superview is { Hidden: true };

		internal static bool IsAccessibleBranch(UIView view) =>
			!view.Hidden && view.Alpha > 0 && !view.AccessibilityElementsHidden;

		internal static bool ChildCanChangeContentRole(LayoutView layout, UIView child)
		{
			// Inserting or removing a decorative branch cannot change ordinary traversal.
			// Custom providers can use the child to produce other entries.
			var scan = new AccessibilityScan();
			return !ReferenceEquals(child.Superview, layout) || HasAccessibleBranch(child, 0, ref scan) || scan.IsInconclusive
				|| scan.ProviderInvocationVersion != 0
				|| HasCustomContentRoleProvider(layout);
		}

		internal static bool HasCustomContentRoleProvider(UIView? next)
		{
			for (var ancestor = next; ancestor is not null; ancestor = ancestor.Superview)
			{
				if (!s_contentSemanticsDefaults.TryGetValue(ancestor, out _))
					continue;

				var end = ancestor.Superview;
				for (; next is not null && !ReferenceEquals(next, end); next = next.Superview)
				{
					if (HasCustomAccessibilityProvider(next))
						return true;
				}
			}

			return false;
		}

		internal static bool HasCustomAccessibilityProvider(UIView view, bool checkElementRole = true)
		{
			var type = GetObjectClass(view.Handle);
			GC.KeepAlive(view);
			return (checkElementRole && HasCustomAccessibilityRole(type))
				|| GetMethodImplementation(type, s_accessibilityElementsSelector.Handle) != s_defaultViewAccessibilityElements
				|| GetExplicitAccessibilityElements(view) is not null || HasIndexedAccessibilityProvider(view);
		}

		static bool HasCustomAccessibilityRole(IntPtr type) =>
			type != s_defaultViewClass
				&& GetMethodImplementation(type, s_isAccessibilityElementSelector.Handle) != s_defaultViewIsAccessibilityElement;

		static class TextViewAccessibilityDefaults
		{
			static readonly IntPtr s_type = Class.GetHandle("UITextView");
			internal static readonly IntPtr Elements = GetMethodImplementation(s_type, s_accessibilityElementsSelector.Handle);
			internal static readonly IntPtr Count = GetMethodImplementation(s_type, s_accessibilityElementCountSelector.Handle);
			internal static readonly IntPtr AtIndex = GetMethodImplementation(s_type, s_accessibilityElementAtIndexSelector.Handle);
		}

		internal static bool HasCustomTextViewAccessibilityProvider(MauiTextView view)
		{
			var type = GetObjectClass(view.Handle);
			GC.KeepAlive(view);
			// UITextView can implement its own provider without any app customization.
			return GetMethodImplementation(type, s_accessibilityElementsSelector.Handle) != TextViewAccessibilityDefaults.Elements
				|| GetMethodImplementation(type, s_accessibilityElementCountSelector.Handle) != TextViewAccessibilityDefaults.Count
				|| GetMethodImplementation(type, s_accessibilityElementAtIndexSelector.Handle) != TextViewAccessibilityDefaults.AtIndex
				|| GetExplicitAccessibilityElements(view) is not null;
		}

		static class StepperAccessibilityDefaults
		{
			static readonly IntPtr s_type = Class.GetHandle("UIStepper");
			internal static readonly IntPtr Elements = GetMethodImplementation(s_type, s_accessibilityElementsSelector.Handle);
			internal static readonly IntPtr Count = GetMethodImplementation(s_type, s_accessibilityElementCountSelector.Handle);
			internal static readonly IntPtr AtIndex = GetMethodImplementation(s_type, s_accessibilityElementAtIndexSelector.Handle);
		}

		internal static bool HasCustomStepperAccessibilityProvider(UIView view)
		{
			var type = GetObjectClass(view.Handle);
			GC.KeepAlive(view);
			return GetMethodImplementation(type, s_accessibilityElementsSelector.Handle) != StepperAccessibilityDefaults.Elements
				|| GetMethodImplementation(type, s_accessibilityElementCountSelector.Handle) != StepperAccessibilityDefaults.Count
				|| GetMethodImplementation(type, s_accessibilityElementAtIndexSelector.Handle) != StepperAccessibilityDefaults.AtIndex
				|| GetExplicitAccessibilityElements(view) is not null;
		}

		static bool HasAccessibleSubview(UIView platformView)
		{
			var scan = new AccessibilityScan();
			var found = HasAccessibleSubview(platformView, 0, ref scan);
			if (!scan.TraversalChanged && (found || !scan.RecheckSubviewParticipation))
				return found || scan.IsInconclusive;

			// A provider changed the traversal inputs. Retry from the host once.
			scan = new AccessibilityScan();
			return (platformView.Handle != IntPtr.Zero && HasAccessibleSubview(platformView, 0, ref scan))
				|| scan.IsInconclusive;
		}

		static bool HasAccessibleSubview(UIView platformView, int depth, ref AccessibilityScan scan)
		{
			if (platformView.AccessibilityElementsHidden || scan.HasExpandedProvider(platformView))
				return false;

			// Even an empty explicit array replaces UIKit's subview traversal.
			if (GetExplicitAccessibilityElements(platformView) is { } elements)
				return HasAccessibleElement(platformView, elements, depth, ref scan);
			if (TryGetAccessibleIndexedChildren(platformView, depth, out bool hasAccessibleChild, ref scan))
				return hasAccessibleChild;

			// The typed Subviews getter marshals every child, even when the first one qualifies.
			if (platformView.ValueForKey(s_subviewsKey) is NSArray subviews)
			{
				var count = subviews.Count;
				int providerVersion = scan.ProviderInvocationVersion;
				s_subviewScanPositions.TryGetValue(platformView, out var position);
				nuint index = position is not null && position.Index < count ? position.Index : 0;
				// Start at the last successful index, but re-read native state and wrap
				// around: app mappings can change visibility or reorder any subview.
				for (nuint scanned = 0; scanned < count; scanned++)
				{
					int branchProviderVersion = scan.ProviderInvocationVersion;
					if (subviews.GetItem<UIView>(index) is { } child && HasAccessibleSubviewBranch(platformView, child, depth, ref scan))
					{
						if (position is not null)
							position.Index = index;
						else if (index != 0)
							s_subviewScanPositions.GetValue(platformView, static _ => new()).Index = index;
						return true;
					}

					// Later provider callbacks can change the role of an already checked sibling.
					if (scanned != 0 && branchProviderVersion != scan.ProviderInvocationVersion)
						scan.RecheckSubviewParticipation = true;
					if (++index == count)
						index = 0;
				}

				if (providerVersion != scan.ProviderInvocationVersion && platformView.Handle != IntPtr.Zero
					&& platformView.ValueForKey(s_subviewsKey) is NSArray current
					&& SubviewSnapshotChanged(subviews, current, count))
					scan.InvalidateTraversal();

				return false;
			}

			var children = platformView.Subviews;
			int fallbackProviderVersion = scan.ProviderInvocationVersion;
			for (int i = 0; i < children.Length; i++)
			{
				int branchProviderVersion = scan.ProviderInvocationVersion;
				if (HasAccessibleSubviewBranch(platformView, children[i], depth, ref scan))
					return true;
				if (i != 0 && branchProviderVersion != scan.ProviderInvocationVersion)
					scan.RecheckSubviewParticipation = true;
			}

			if (fallbackProviderVersion != scan.ProviderInvocationVersion && platformView.Handle != IntPtr.Zero
				&& !children.AsSpan().SequenceEqual(platformView.Subviews, ReferenceEqualityComparer.Instance))
				scan.InvalidateTraversal();

			return false;
		}

		static bool SubviewSnapshotChanged(NSArray snapshot, NSArray current, nuint count)
		{
			if (current.Count != count)
				return true;

			if (current.Handle != snapshot.Handle)
			{
				for (nuint i = 0; i < count; i++)
				{
					if (current.GetItem<UIView>(i)?.Handle != snapshot.GetItem<UIView>(i)?.Handle)
						return true;
				}
			}

			return false;
		}

		static bool HasAccessibleSubviewBranch(UIView parent, UIView child, int depth, ref AccessibilityScan scan) =>
			HasAccessibleBranch(child, depth, ref scan) && child.Handle != IntPtr.Zero
				&& ReferenceEquals(child.Superview, parent);

		static bool HasAccessibleBranch(UIView view, int parentDepth, ref AccessibilityScan scan)
		{
			if (view.Handle == IntPtr.Zero || !IsAccessibleBranch(view))
				return false;
			// A custom role getter can mutate traversal regardless of the role it reports.
			bool customRole = HasCustomAccessibilityRole(GetObjectClass(view.Handle));
			if (customRole)
				scan.RecordProviderInvocation();
			if (view.IsAccessibilityElement)
				return view.Handle != IntPtr.Zero && IsAccessibleBranch(view);
			if (customRole && (view.Handle == IntPtr.Zero || !IsAccessibleBranch(view)))
				return false;

			int providerVersion = scan.ProviderInvocationVersion;
			bool found = parentDepth < MaxAccessibleSubviewDepth ? HasAccessibleSubview(view, parentDepth + 1, ref scan)
				: scan.ScanDeep(view);
			// A provider may promote its own view after the initial leaf check.
			if (!found && providerVersion != scan.ProviderInvocationVersion && view.Handle != IntPtr.Zero)
				found = view.IsAccessibilityElement;

			// An accessibility provider can hide or exclude its own branch while being queried.
			return found && view.Handle != IntPtr.Zero && IsAccessibleBranch(view);
		}

		struct AccessibilityScan()
		{
			HashSet<NSObject>? _customProviders;
			HashSet<NSObject>? _deferred;
			Stack<(NSObject Entry, DeepScanPath? Path)>? _pending;
			DeepScanPath? _currentDeepPath;
			int _remainingCustomVisits = MaxCustomAccessibilityVisits;
			int _remainingIndexedReads = MaxIndexedAccessibilityReads;
			bool _scanningDeep;

			public bool HasExpandedProvider(NSObject provider) => _customProviders?.Contains(provider) == true;

			public bool CustomVisitBudgetExhausted => _remainingCustomVisits == 0;

			public bool IsInconclusive { get; set; }

			public bool TraversalChanged { get; private set; }

			public bool RecheckSubviewParticipation { get; set; }

			public void InvalidateTraversal() => IsInconclusive = TraversalChanged = true;

			public int ProviderInvocationVersion { get; private set; }

			public void RecordProviderInvocation()
			{
				ProviderInvocationVersion++;
				s_contentRoleProviderCallbackVersion++;
			}

			public bool BeginCustomProvider(NSObject provider)
			{
				if (_remainingCustomVisits == 0 || !(_customProviders ??= new(ReferenceEqualityComparer.Instance)).Add(provider))
					return false;

				_remainingCustomVisits--;
				RecordProviderInvocation();
				return true;
			}

			public bool TryReadIndexedEntry()
			{
				if (_remainingIndexedReads == 0)
				{
					IsInconclusive = true;
					return false;
				}

				_remainingIndexedReads--;
				return true;
			}

			public bool ScanDeep(NSObject entry)
			{
				if (!(_deferred ??= new(ReferenceEqualityComparer.Instance)).Add(entry))
					return false;

				var pending = _pending ??= new();
				var path = entry is UIView native ? new DeepScanPath(native, native.Superview, _currentDeepPath) : _currentDeepPath;
				pending.Push((entry, path));
				if (_scanningDeep)
					return false;

				// Resolve the deep branch before moving to siblings so the subview cursor can cache it.
				_scanningDeep = true;
				bool found = false;
				while (!found && pending.TryPop(out var next))
				{
					if (next.Path is { } branch && !branch.IsCurrent())
						continue;

					_currentDeepPath = next.Path;
					found = next.Entry is UIView view
						? HasAccessibleSubview(view, MaxAccessibleSubviewDepth, ref this)
						: HasAccessibleObjectChildren(next.Entry, MaxAccessibleSubviewDepth, ref this);
					for (var ancestor = next.Path; found && ancestor is not null; ancestor = ancestor.Parent)
						found = ancestor.IsCurrent();
				}

				_currentDeepPath = null;
				_scanningDeep = false;
				return found;
			}

			sealed class DeepScanPath(UIView view, UIView? superview, DeepScanPath? parent)
			{
				internal DeepScanPath? Parent { get; } = parent;

				internal bool IsCurrent() =>
					view.Handle != IntPtr.Zero && ReferenceEquals(view.Superview, superview) && IsAccessibleBranch(view);
			}
		}

		sealed class SubviewScanPosition
		{
			public nuint Index { get; set; }
		}

		static NSArray? GetExplicitAccessibilityElements(NSObject container) =>
			container.RespondsToSelector(s_accessibilityElementsSelector)
				? container.ValueForKey(s_accessibilityElementsKey) as NSArray : null;

		static bool HasAccessibleElement(NSObject container, NSArray elements, int depth, ref AccessibilityScan scan)
		{
			if (!scan.BeginCustomProvider(container))
			{
				// An unvisited, nonempty provider may still contain an action.
				return scan.CustomVisitBudgetExhausted && !scan.HasExpandedProvider(container) && elements.Count != 0;
			}

			// Charge the provider once, and recheck bounds after callbacks that can mutate the array.
			var count = elements.Count;
			nuint i = 0;
			for (nuint reads = 0; reads < count && elements.Handle != IntPtr.Zero
				&& (reads == 0 || i < elements.Count); reads++)
			{
				var entry = elements.GetItem<NSObject>(i);
				var entryHandle = entry?.Handle;
				int providerVersion = scan.ProviderInvocationVersion;
				bool isAccessible = IsAccessibleEntry(entry, depth, ref scan);

				bool providerInvoked = providerVersion != scan.ProviderInvocationVersion;
				if (isAccessible || providerInvoked)
				{
					var current = container.Handle == IntPtr.Zero ? null : GetExplicitAccessibilityElements(container);
					if (current is null || current.Handle == IntPtr.Zero || current.Handle != elements.Handle)
					{
						// A provider can return a fresh array for the same entries.
						if (isAccessible && current is { Handle: var currentHandle } && currentHandle != IntPtr.Zero
							&& i < current.Count && current.GetItem<NSObject>(i)?.Handle == entryHandle
							&& entry is { Handle: var liveHandle } && liveHandle != IntPtr.Zero && liveHandle == entryHandle)
							return true;

						scan.InvalidateTraversal();
						return false;
					}
				}

				if (isAccessible || providerInvoked || elements is NSMutableArray)
				{
					if (elements.Handle == IntPtr.Zero || i >= elements.Count)
						return false;

					// Retry this position if a callback moved or removed the entry.
					if (elements.GetItem<NSObject>(i)?.Handle != entryHandle)
						continue;
				}

				if (isAccessible && entry is { Handle: var handle } && handle != IntPtr.Zero && handle == entryHandle)
					return true;

				i++;
			}

			if (elements.Handle != IntPtr.Zero)
			{
				var currentCount = elements.Count;
				if (currentCount > count)
					scan.InvalidateTraversal();
				else if (i < currentCount)
					scan.IsInconclusive = true;
			}

			return false;
		}

		static bool IsAccessibleEntry(NSObject? entry, int depth, ref AccessibilityScan scan)
		{
			if (entry is null || scan.HasExpandedProvider(entry))
				return false;

			if (entry is UIView view)
				return HasAccessibleBranch(view, depth, ref scan);

			if (entry is UIAccessibilityElement element ? element.IsAccessibilityElement
				: entry.RespondsToSelector(s_isAccessibilityElementSelector)
					&& entry.ValueForKey(s_isAccessibilityElementKey) is NSNumber { BoolValue: true })
				return true;

			return depth < MaxAccessibleSubviewDepth ? HasAccessibleObjectChildren(entry, depth + 1, ref scan)
				: scan.ScanDeep(entry);
		}

		static bool HasAccessibleObjectChildren(NSObject entry, int depth, ref AccessibilityScan scan) =>
			!scan.HasExpandedProvider(entry)
				&& (GetExplicitAccessibilityElements(entry) is { } children ? HasAccessibleElement(entry, children, depth, ref scan)
					: TryGetAccessibleIndexedChildren(entry, depth, out bool hasAccessibleChild, ref scan) && hasAccessibleChild);

		static bool HasIndexedAccessibilityProvider(NSObject container)
		{
			if (!container.RespondsToSelector(s_accessibilityElementCountSelector)
				|| !container.RespondsToSelector(s_accessibilityElementAtIndexSelector))
				return false;

			// UIKit's inherited default is not an explicit container, even if it returns zero.
			var defaultCount = container is UIView ? s_defaultViewAccessibilityCount : s_defaultObjectAccessibilityCount;
			return GetMethodImplementation(GetObjectClass(container.Handle), s_accessibilityElementCountSelector.Handle) != defaultCount;
		}

		static bool TryGetAccessibleIndexedChildren(NSObject container, int depth, out bool hasAccessibleChild, ref AccessibilityScan scan)
		{
			hasAccessibleChild = false;
			if (container.Handle == IntPtr.Zero)
				return true;
			if (!HasIndexedAccessibilityProvider(container))
				return false;

			var handle = container.Handle;
			if (handle == IntPtr.Zero)
				return true;
			scan.RecordProviderInvocation();
			nint count = SendAccessibilityElementCount(handle, s_accessibilityElementCountSelector.Handle);
			if (container.Handle != handle)
			{
				// Disposal of the managed wrapper does not prove that UIKit released the provider.
				scan.IsInconclusive = true;
				return true;
			}
			if (count <= 0 || count == nint.MaxValue)
			{
				GC.KeepAlive(container);
				return count == 0;
			}

			// Count providers separately from index reads. If a custom provider exceeds the
			// read budget, keep its entries traversable rather than hiding a possible late action.
			if (!scan.BeginCustomProvider(container))
			{
				if (scan.CustomVisitBudgetExhausted && !scan.HasExpandedProvider(container))
					scan.IsInconclusive = true;
			}
			else
			{
				nint i = 0;
				while (i < count && scan.TryReadIndexedEntry())
				{
					int providerVersion = scan.ProviderInvocationVersion;
					var entryHandle = SendAccessibilityElementAtIndex(handle, s_accessibilityElementAtIndexSelector.Handle, i);
					if (container.Handle != handle)
					{
						scan.IsInconclusive = true;
						break;
					}

					var entry = Runtime.GetNSObject(entryHandle);
					bool isAccessible = IsAccessibleEntry(entry, depth, ref scan);
					if (container.Handle != handle)
					{
						scan.IsInconclusive = true;
						break;
					}

					bool recheckEntry = isAccessible || providerVersion != scan.ProviderInvocationVersion;
					if (recheckEntry || i + 1 < count)
					{
						// A nested provider can remove this entry or invalidate the next index.
						var currentCount = SendAccessibilityElementCount(handle, s_accessibilityElementCountSelector.Handle);
						if (container.Handle != handle || currentCount == nint.MaxValue || currentCount < 0)
						{
							scan.IsInconclusive = true;
							break;
						}
						if (i >= currentCount)
							break;
						count = currentCount;
					}

					if (recheckEntry)
					{
						// A provider can replace an entry without changing its count.
						if (!scan.TryReadIndexedEntry())
							break;
						var currentEntry = SendAccessibilityElementAtIndex(handle, s_accessibilityElementAtIndexSelector.Handle, i);
						if (container.Handle != handle)
						{
							scan.IsInconclusive = true;
							break;
						}
						bool sameEntry = currentEntry == entryHandle && entry is not null && entry.Handle == entryHandle;
						GC.KeepAlive(entry);
						if (!sameEntry)
							continue;
					}

					if (isAccessible)
					{
						hasAccessibleChild = true;
						break;
					}

					i++;
				}
			}

			GC.KeepAlive(container);
			return true;
		}

		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "object_getClass")]
		static extern IntPtr GetObjectClass(IntPtr instance);

		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "class_getMethodImplementation")]
		static extern IntPtr GetMethodImplementation(IntPtr type, IntPtr selector);

		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static extern nint SendAccessibilityElementCount(IntPtr instance, IntPtr selector);

		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static extern IntPtr SendAccessibilityElementAtIndex(IntPtr instance, IntPtr selector, nint index);

		sealed class ContentRoleDefault(bool value)
		{
			WeakReference<IElement>? _owner;

			public bool Value { get; } = value;
			public bool? RequestedRole { get; private set; }
			public bool? EffectiveRole { get; private set; }
			public bool? MatchingFallback { get; private set; }

			public bool IsOwnedBy(IElement owner) =>
				_owner?.TryGetTarget(out var target) == true && ReferenceEquals(target, owner);

			public void SaveOverride(IElement owner, bool? requestedRole, bool effectiveRole)
			{
				SaveOwner(owner);
				RequestedRole = requestedRole;
				EffectiveRole = effectiveRole;
				MatchingFallback = null;
			}

			public void SaveMatchingFallback(IElement owner, bool fallback)
			{
				SaveOwner(owner);
				MatchingFallback = fallback;
			}

			void SaveOwner(IElement owner)
			{
				if (_owner is null)
					_owner = new(owner);
				else
					_owner.SetTarget(owner);
			}
		}

		sealed class ContentSemanticsDefaults(UIView platformView)
		{
			WeakReference<IContentView>? _content;
			readonly string? _label = platformView.AccessibilityLabel;
			readonly string? _hint = platformView.AccessibilityHint;
			readonly bool _groupsChildren = platformView.ShouldGroupAccessibilityChildren;
			public bool IsAccessibilityElement { get; } = s_contentRoleDefaults.TryGetValue(platformView, out var role)
				? role.Value : platformView.IsAccessibilityElement;
			public bool IsHeading { get; } = (platformView.AccessibilityTraits & UIAccessibilityTrait.Header) != 0;

			public bool HasSemanticHeading { get; private set; }
			public int MappingVersion { get; private set; }
			public int ContentMappingVersion { get; set; }
			public bool IsRefreshingMapper { get; set; }
			public bool NeedsRoleRefresh { get; set; }
			public bool? ContentMappedRole { get; set; }

			public void SetContent(IContentView view, bool isHeading)
			{
				MappingVersion++;
				HasSemanticHeading = isHeading;
				if (_content is null)
					_content = new(view);
				else if (!_content.TryGetTarget(out var previous) || !ReferenceEquals(previous, view))
				{
					_content.SetTarget(view);
					ContentMappedRole = null;
				}
			}

			public bool TryGetContent([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IContentView? view)
			{
				view = null;
				return _content?.TryGetTarget(out view) == true;
			}

			public void Restore(UIView platformView, bool? explicitRole)
			{
				RestoreRoleAndText(platformView, explicitRole);
				UpdateSemanticsHeading(platformView, IsHeading);
			}

			public void RestoreRoleAndText(UIView platformView, bool? explicitRole)
			{
				platformView.AccessibilityLabel = _label;
				platformView.AccessibilityHint = _hint;
				platformView.ShouldGroupAccessibilityChildren = _groupsChildren;
				platformView.IsAccessibilityElement = explicitRole ?? IsAccessibilityElement;
			}
		}

		internal static void UpdateSemantics(this UIView platformView, Semantics? semantics)
		{
			if (semantics == null)
				return;

			if (platformView is UISearchBar searchBar)
			{
				var textField = searchBar.GetSearchTextField();

				if (textField == null)
					return;

				platformView = textField;
			}

			platformView.AccessibilityLabel = semantics.Description;
			platformView.AccessibilityHint = semantics.Hint;

			if (!string.IsNullOrWhiteSpace(semantics.Hint) || !string.IsNullOrWhiteSpace(semantics.Description))
			{
				// Most UIControl elements automatically have IsAccessibilityElement set to true
				if (platformView is not UIControl)
					platformView.IsAccessibilityElement = true;
				// UIStepper and UIPageControl inherit from UIControl but iOS marks `IsAccessibilityElement` to false
				// because they are composite controls.
				else if (platformView is UIStepper || platformView is UIPageControl)
					platformView.IsAccessibilityElement = true;
			}

			UpdateSemanticsHeading(platformView, semantics);
		}

		static void UpdateSemanticsHeading(UIView platformView, Semantics semantics) =>
			UpdateSemanticsHeading(platformView, semantics.IsHeading);

		static void UpdateSemanticsHeading(UIView platformView, bool isHeading)
		{
			var accessibilityTraits = platformView.AccessibilityTraits;
			var hasHeader = (accessibilityTraits & UIAccessibilityTrait.Header) == UIAccessibilityTrait.Header;

			if (isHeading)
			{
				if (!hasHeader)
				{
					platformView.AccessibilityTraits = accessibilityTraits | UIAccessibilityTrait.Header;
				}
			}
			else
			{
				if (hasHeader)
				{
					platformView.AccessibilityTraits = accessibilityTraits & ~UIAccessibilityTrait.Header;
				}
			}
		}

		/// <summary>
		/// Maximum recursion depth for <see cref="CollectChildrenText"/>. Caps traversal of deeply
		/// nested layouts so pathological hierarchies cannot stall accessibility updates.
		/// </summary>
		const int MaxChildTextRecursionDepth = 10;

		/// <summary>
		/// Synthesizes an accessibility label by collecting text from all IText children in the layout.
		/// Uses the MAUI virtual view tree (not platform subviews) to avoid timing issues.
		/// </summary>
		internal static string? SynthesizeAccessibilityLabelFromChildren(ILayout layout)
		{
			var sb = new StringBuilder();
			CollectChildrenText(layout, sb, depth: 0);
			return sb.Length > 0 ? sb.ToString() : null;
		}

		static void CollectChildrenText(ILayout layout, StringBuilder sb, int depth)
		{
			if (depth >= MaxChildTextRecursionDepth)
			{
				return;
			}

			for (int i = 0; i < layout.Count; i++)
			{
				var child = layout[i];

				// Skip non-visible children: once the parent is a leaf accessibility element,
				// the platform only sees the synthesized string, so hidden text must be filtered here.
				if (child.Visibility != Visibility.Visible)
				{
					continue;
				}

				// Prefer explicit SemanticProperties.Description over raw text
				if (child.Semantics?.Description is string childDesc && !string.IsNullOrWhiteSpace(childDesc))
				{
					if (sb.Length > 0)
					{
						sb.Append(", ");
					}

					sb.Append(childDesc);
				}
				else if (child is IText textElement
					&& child is not ITextInput
					&& !string.IsNullOrWhiteSpace(textElement.Text))
				{
					// Skip ITextInput (Entry/Editor/SearchBar): their .Text is user input which
					// would leak into the layout's accessibility label and never refresh as the
					// user types. Entries/editors are independently focusable anyway.
					if (sb.Length > 0)
					{
						sb.Append(", ");
					}

					sb.Append(textElement.Text);
				}
				else if (child is ILayout childLayout)
				{
					// Recurse into nested layouts to collect text from their children
					CollectChildrenText(childLayout, sb, depth + 1);
				}
			}
		}
	}
}