using System;
#if __IOS__ || MACCATALYST
using System.Collections.Generic;
#endif
#if HANDLER_INSTRUMENTATION
using Microsoft.Maui.Diagnostics;
#endif
#if MACCATALYST
using NativeDatePicker = UIKit.UIDatePicker;
using NativeTimePicker = UIKit.UIDatePicker;
#elif __IOS__
using NativeDatePicker = Microsoft.Maui.Platform.MauiDatePicker;
using NativeTimePicker = Microsoft.Maui.Platform.MauiTimePicker;
#endif

namespace Microsoft.Maui.Handlers
{
	public abstract partial class ElementHandler : IElementHandler, IElementHandlerStateExhibitor
	{
		public static IPropertyMapper<IElement, IElementHandler> ElementMapper = new PropertyMapper<IElement, IElementHandler>()
		{
		}.TrackFrameworkMappings();

		public static CommandMapper<IElement, IElementHandler> ElementCommandMapper = new CommandMapper<IElement, IElementHandler>()
		{
		};

		internal readonly IPropertyMapper _defaultMapper;
		internal readonly CommandMapper? _commandMapper;
		internal IPropertyMapper _mapper;
		ElementHandlerState _handlerState;

		ElementHandlerState IElementHandlerStateExhibitor.State => _handlerState;

		protected ElementHandler(IPropertyMapper mapper, CommandMapper? commandMapper = null)
		{
			_ = mapper ?? throw new ArgumentNullException(nameof(mapper));
			_defaultMapper = mapper;
			_mapper = _defaultMapper;
			_commandMapper = commandMapper;
		}

		public IMauiContext? MauiContext { get; private set; }

		public IServiceProvider? Services => MauiContext?.Services;

		public object? PlatformView { get; private protected set; }

		public IElement? VirtualView { get; private protected set; }

		public virtual void SetMauiContext(IMauiContext mauiContext) =>
			MauiContext = mauiContext;

		public virtual void SetVirtualView(IElement view)
		{
			_ = view ?? throw new ArgumentNullException(nameof(view));

			if (VirtualView == view)
			{
				return;
			}

#if HANDLER_INSTRUMENTATION
			using var setVirtualViewActivity = HandlerInstrumentation.Start("SetVirtualView", this, view);
#endif

			var oldVirtualView = VirtualView;

			bool setupPlatformView = oldVirtualView == null;

			PropertyMapperPassScope.InvalidatePasses(this);
			VirtualView = view;
			if (PlatformView is null)
			{
				_handlerState = ElementHandlerState.Connecting;
#if HANDLER_INSTRUMENTATION
				using (HandlerInstrumentation.Start("CreatePlatformElement", this, view))
#endif
				{
					PlatformView = CreatePlatformElement();
				}
			}
			else
			{
				_handlerState = ElementHandlerState.Reconnecting;
			}

#if HANDLER_INSTRUMENTATION
			using (HandlerInstrumentation.Start("AssignHandler", this, view))
#endif
			{
				if (VirtualView.Handler != this)
				{
					VirtualView.Handler = this;
				}

				// We set the previous virtual view to null after setting it on the incoming virtual view.
				// This makes it easier for the incoming virtual view to have influence
				// on how the exchange of handlers happens.
				// We will just set the handler to null ourselves as a last resort cleanup
				if (oldVirtualView?.Handler != null)
				{
					oldVirtualView.Handler = null;
				}
			}

			if (setupPlatformView)
			{
#if HANDLER_INSTRUMENTATION
				using (HandlerInstrumentation.Start("ConnectHandler", this, view))
#endif
				{
					ConnectHandler(PlatformView);
				}
			}

#if HANDLER_INSTRUMENTATION
			using (HandlerInstrumentation.Start("ResolveMapper", this, view))
#endif
			{
				_mapper = _defaultMapper;

				if (VirtualView is IPropertyMapperView imv)
				{
					var map = imv.GetPropertyMapperOverrides();
					if (map is not null)
					{
						map.Chained = new[] { _defaultMapper };
						_mapper = map;
					}
				}
			}

#if __IOS__ || MACCATALYST
			var contentHost = Platform.SemanticExtensions.RefreshesAfterContentMapping(this) ? GetContentRoleWriteTarget() : null;
			using var contentRoleWrite = new Platform.SemanticExtensions.ContentRoleWriteScope(
				contentHost is not null && !UsesOnlyFrameworkMappings ? contentHost : null, this);
#endif
#if HANDLER_INSTRUMENTATION
			using (HandlerInstrumentation.Start("UpdateProperties", this, view))
#endif
			{
				_mapper.UpdateProperties(this, VirtualView);
			}

			// A mapper can synchronously disconnect or attach another view.
			if (!ReferenceEquals(VirtualView, view) || !_handlerState.HasFlag(ElementHandlerState.MappingProperties))
				return;

			_handlerState = ElementHandlerState.Connected;
#if __IOS__ || MACCATALYST
			if (this is IViewHandler contentHandler && Platform.SemanticExtensions.RefreshesAfterContentMapping(this))
			{
				using var refresh = Platform.SemanticExtensions.BeginContentRoleRefresh();
				// A later mapper can supersede an explicit Content role during initial attachment.
				bool? mappedRole = contentRoleWrite.Role.HasValue && contentHost is { Handle: var handle }
					&& handle != IntPtr.Zero && ReferenceEquals(contentHost, PlatformView) && ReferenceEquals(view, VirtualView)
					? contentHost.IsAccessibilityElement : null;
				var presentedContent = GetPresentedContent(view);
				Platform.SemanticExtensions.RefreshContentSemantics(contentHandler);
				RestoreMappedContentRole(contentHost, view, presentedContent, mappedRole);
				RefreshAncestorContentRoles();
			}
			else
			{
				RefreshAncestorContentRoles();
			}
#endif
		}

		public virtual void UpdateValue(string property)
		{
			if (VirtualView == null)
				return;

#if __IOS__ || MACCATALYST
			if (property == nameof(IView.Semantics) && RuntimeFeature.IsAccessibilityContentHierarchyEnabled
				&& this is IViewHandler handler && PlatformView is UIKit.UIView platformView)
			{
				bool canSkipRefresh = UsesOnlyFrameworkMappings;
				int providerVersion = Platform.SemanticExtensions.ContentRoleProviderCallbackVersion;
				bool wasAccessibleLeaf = canSkipRefresh && Platform.SemanticExtensions.IsAccessibleLeaf(handler, platformView);
				bool wasExcludedStockControl = canSkipRefresh && !wasAccessibleLeaf && IsStockControlOutsideAccessibleBranch(handler, platformView);
				Platform.SemanticExtensions.UpdateContentRoleMapping(_mapper, this, VirtualView, property);
				// App mappings and custom providers can change other branches without changing this leaf's role.
				if (!ReferenceEquals(platformView, PlatformView)
					|| providerVersion != Platform.SemanticExtensions.ContentRoleProviderCallbackVersion
					|| !((wasAccessibleLeaf && Platform.SemanticExtensions.IsAccessibleLeaf(handler, platformView))
						|| (wasExcludedStockControl && IsStockControlOutsideAccessibleBranch(handler, platformView)))
					|| Platform.SemanticExtensions.HasCustomContentRoleProvider(platformView.Superview))
					RefreshAncestorContentRoles();
				return;
			}

			if (property == nameof(IView.Opacity) && RuntimeFeature.IsAccessibilityContentHierarchyEnabled
				&& this is IViewHandler opacityHandler && PlatformView is UIKit.UIView opacityView)
			{
				var opacityMapping = _mapper?.GetProperty(property);
				bool isDefaultOpacityMapping = PropertyMapper.IsSameMapping(ViewHandler.DefaultOpacityMapping, opacityMapping);
#if IOS
				isDefaultOpacityMapping |= IsDefaultControlOpacityMapping(opacityView, opacityMapping);
#endif
				if (!isDefaultOpacityMapping
					|| !Platform.SemanticExtensions.UsesDefaultAlphaSetter(opacityView)
					|| (opacityHandler.ContainerView is UIKit.UIView container && !ReferenceEquals(container, opacityView)
						&& !Platform.SemanticExtensions.UsesDefaultAlphaSetter(container)))
				{
					Platform.SemanticExtensions.UpdateContentRoleMapping(_mapper, this, VirtualView, property);
					RefreshAncestorContentRoles();
					return;
				}

				bool wasNonTransparent = Platform.SemanticExtensions.IsNonTransparent(opacityHandler, opacityView);
				bool wasAccessibilityElement = opacityView.IsAccessibilityElement;
				bool wasExcludedLabel = IsExcludedStockLabel(opacityView);
				bool mayCrossZero = !wasNonTransparent || (VirtualView is IView view && (float)view.Opacity <= 0);
				bool wasAccessible = mayCrossZero && wasNonTransparent
					&& Platform.SemanticExtensions.IsAccessibleSubtree(opacityHandler, opacityView);
				Platform.SemanticExtensions.UpdateContentRoleMapping(_mapper, this, VirtualView, property);
				if (PlatformView is UIKit.UIView updatedView)
				{
					if (!ReferenceEquals(opacityView, updatedView))
						RefreshAncestorContentRoles();
					else
					{
						bool isNonTransparent = Platform.SemanticExtensions.IsNonTransparent(opacityHandler, updatedView);
						bool changesAccessibleSubtree = wasNonTransparent != isNonTransparent
							&& (!mayCrossZero || (isNonTransparent
								? Platform.SemanticExtensions.IsAccessibleSubtree(opacityHandler, updatedView)
								: wasAccessible));
						bool isAccessibilityElement = updatedView.IsAccessibilityElement;
						// A stable leaf or excluded stock label hides its provider. Other containers can
						// change their entries at any alpha.
						if (changesAccessibleSubtree
							|| (wasNonTransparent && isNonTransparent && wasAccessibilityElement != isAccessibilityElement)
							|| Platform.SemanticExtensions.HasCustomContentRoleProvider((wasAccessibilityElement && isAccessibilityElement)
								|| (wasExcludedLabel && IsExcludedStockLabel(updatedView))
								? updatedView.Superview : updatedView))
							RefreshAncestorContentRoles();
					}
				}
				return;
			}

			bool runningChanged = property == nameof(IActivityIndicator.IsRunning) && VirtualView is IActivityIndicator;
			if (runningChanged && RuntimeFeature.IsAccessibilityContentHierarchyEnabled
				&& PlatformView is UIKit.UIView indicator && IsDefaultActivityIndicatorRunningMapping(indicator)
				&& (indicator.AccessibilityElementsHidden || indicator.Hidden))
			{
				Platform.SemanticExtensions.UpdateContentRoleMapping(_mapper, this, VirtualView, property);
				if (!ReferenceEquals(indicator, PlatformView) || (!indicator.AccessibilityElementsHidden && !indicator.Hidden)
					|| Platform.SemanticExtensions.HasCustomContentRoleProvider(indicator.Superview))
					RefreshAncestorContentRoles();
				return;
			}

			if (property == nameof(IContentView.Content) && Platform.SemanticExtensions.RefreshesAfterContentMapping(this)
				&& this is IViewHandler contentHandler)
			{
				using var refresh = Platform.SemanticExtensions.BeginContentRoleRefresh();
				var view = VirtualView;
				var native = GetContentRoleWriteTarget();
				using var roleWrite = new Platform.SemanticExtensions.ContentRoleWriteScope(UsesOnlyFrameworkMappings ? null : native);
				Platform.SemanticExtensions.UpdateContentRoleMapping(_mapper, this, view, property);
				bool? mappedRole = roleWrite.Role;
				var presentedContent = GetPresentedContent(view);
				Platform.SemanticExtensions.RefreshContentSemantics(contentHandler);
				RestoreMappedContentRole(native, view, presentedContent, mappedRole);
				RefreshAncestorContentRoles();
				return;
			}

			if (property == Platform.SemanticExtensions.ExcludedWithChildrenPropertyName
				&& RuntimeFeature.IsAccessibilityContentHierarchyEnabled && this is IViewHandler exclusionHandler)
			{
				// The stock exclusion mapper only toggles the subtree's hidden flag.
				if (UsesOnlyFrameworkMappings && CanSkipDecorativeRoleRefresh())
				{
					Platform.SemanticExtensions.UpdateContentRoleMapping(_mapper, this, VirtualView, property);
					return;
				}

				using var refresh = Platform.SemanticExtensions.BeginContentRoleRefresh();
				var owner = VirtualView;
				var native = UsesOnlyFrameworkMappings ? null : GetContentRoleWriteTarget();
				bool? mappedRole;
				using (var roleWrite = new Platform.SemanticExtensions.ContentRoleWriteScope(native))
				{
					Platform.SemanticExtensions.UpdateContentRoleMapping(_mapper, this, owner, property);
					mappedRole = roleWrite.Role;
				}

				if (mappedRole is { } role && ReferenceEquals(native, PlatformView) && ReferenceEquals(owner, VirtualView))
				{
					var presentedContent = GetPresentedContent(owner);
					Platform.SemanticExtensions.RefreshContentSemantics(exclusionHandler);
					if (native is { Handle: var handle } && handle != IntPtr.Zero
						&& ReferenceEquals(native, PlatformView) && ReferenceEquals(owner, VirtualView)
						&& ReferenceEquals(presentedContent, GetPresentedContent(owner)))
						Platform.SemanticExtensions.RestoreContentRole(native, role);
					RefreshAncestorContentRoles();
				}
				else
					Platform.SemanticExtensions.ContentChanged(exclusionHandler, preserveMappedRole: true);
				return;
			}

			if ((runningChanged || property == nameof(IView.Visibility))
				&& RuntimeFeature.IsAccessibilityContentHierarchyEnabled && this is IViewHandler roleHandler)
			{
				var visibilityView = property == nameof(IView.Visibility) ? PlatformView as UIKit.UIView : null;
				// App mappings can affect other branches. During a batched hide, queue the final
				// ancestor refresh instead of probing each subtree beneath its already-hidden parent.
				if (visibilityView is not null
					&& (!PropertyMapper.IsSameMapping(ViewHandler.DefaultVisibilityMapping, _mapper?.GetProperty(property))
						|| !Platform.SemanticExtensions.UsesDefaultHiddenSetter(visibilityView)
						|| (roleHandler.ContainerView is UIKit.UIView wrapper && !ReferenceEquals(wrapper, visibilityView)
							&& !Platform.SemanticExtensions.UsesDefaultHiddenSetter(wrapper))
						|| Platform.SemanticExtensions.CanDeferVisibilityProbe(roleHandler, visibilityView)))
					visibilityView = null;
				bool wasAccessible = visibilityView is not null
					&& Platform.SemanticExtensions.IsAccessibleSubtree(roleHandler, visibilityView);
				Platform.SemanticExtensions.UpdateContentRoleMapping(_mapper, this, VirtualView, property);
				if (visibilityView is null || wasAccessible || !ReferenceEquals(visibilityView, PlatformView)
					|| Platform.SemanticExtensions.IsAccessibleSubtree(roleHandler, visibilityView)
					|| Platform.SemanticExtensions.HasCustomContentRoleProvider(visibilityView.Superview))
					RefreshAncestorContentRoles();
				return;
			}

			if (property == nameof(Platform.IContentViewAccessibility.IsInAccessibleTree)
				&& RuntimeFeature.IsAccessibilityContentHierarchyEnabled && this is IViewHandler automationHandler)
			{
				var native = PlatformView as UIKit.UIView;
				bool skipRefresh = UsesOnlyFrameworkMappings && native is { Handle: var handle } && handle != IntPtr.Zero
					&& (IsStockButton(native) || IsStockSlider(native)
						|| ((IsStockLabel(native) || IsStockEntry(native) || IsStockCheckBox(native) || IsStockEditor(native)
							|| IsStockPicker(native) || IsStockDateOrTimePicker(native) || IsStockProgressBar(native) || IsStockSwitch(native)
							|| IsStockSearchBar(native) || IsStockImage(native) || IsStockActivityIndicator(native))
							&& IsHiddenStockLeaf(automationHandler, native)))
					&& CanSkipDecorativeRoleRefresh();
				Platform.SemanticExtensions.UpdateContentRoleMapping(_mapper, this, VirtualView, property);
				if (!skipRefresh || !ReferenceEquals(native, PlatformView))
					RefreshAncestorContentRoles();
				return;
			}
#endif
			_mapper?.UpdateProperty(this, VirtualView, property);
		}

#if __IOS__ || MACCATALYST
		const int MaxDecorativeExclusionProbeDepth = 16;

		internal bool UsesOnlyFrameworkMappings => _mapper is PropertyMapper { HasOnlyFrameworkMappings: true };

		private protected virtual bool IsDefaultActivityIndicatorRunningMapping(UIKit.UIView view) => false;

#if IOS
		private protected virtual bool IsDefaultControlOpacityMapping(UIKit.UIView view, Action<IElementHandler, IElement>? mapping) => false;
#endif

		static IView? GetPresentedContent(IElement view) =>
			(view as IContentView)?.PresentedContent ?? (view as IRefreshView)?.Content;

		UIKit.UIView? GetContentRoleWriteTarget() =>
			PlatformView is UIKit.UIView native
				&& native is Platform.ContentView or Platform.MauiRefreshView or Platform.MauiScrollView ? native : null;

		void RestoreMappedContentRole(UIKit.UIView? native, IElement view, IView? presentedContent, bool? mappedRole)
		{
			if (native is { Handle: var handle } && handle != IntPtr.Zero
				&& ReferenceEquals(native, PlatformView) && ReferenceEquals(view, VirtualView)
				&& ReferenceEquals(presentedContent, GetPresentedContent(view)))
				Platform.SemanticExtensions.RestoreContentMappedRole(native, view, mappedRole);
		}

		bool IsExcludedStockLabel(UIKit.UIView view) =>
			IsStockLabel(view) && view.AccessibilityElementsHidden;

		bool CanSkipDecorativeRoleRefresh() =>
			this is IViewHandler handler && PlatformView is UIKit.UIView native
			&& IsDecorativeStockBranch(this, native, 0)
			&& IsDecorativeStockRoot(handler, native)
			&& !Platform.SemanticExtensions.HasCustomContentRoleProvider(native.Superview);

		static bool IsDecorativeStockBranch(ElementHandler handler, UIKit.UIView native, int depth, bool ancestorExcluded = false)
		{
			// Leave unusually deep or customized trees to the normal bounded accessibility scan.
			if (depth >= MaxDecorativeExclusionProbeDepth || !handler.UsesOnlyFrameworkMappings || native.Handle == IntPtr.Zero)
				return false;

			if (handler is ShapeViewHandler)
				return IsDecorativeStockShape(handler, native)
					&& !Platform.SemanticExtensions.HasCustomAccessibilityProvider(native);

			if (handler.IsStockLabel(native) && handler is IViewHandler labelHandler
				&& (ancestorExcluded || IsHiddenStockLeaf(labelHandler, native)
					|| !Platform.SemanticExtensions.IsNonTransparent(labelHandler, native)
					|| (handler.VirtualView is Platform.IContentViewAccessibility { IsInAccessibleTree: false }
						&& !native.IsAccessibilityElement)))
				return native.Subviews.Length == 0
					&& !Platform.SemanticExtensions.HasCustomAccessibilityProvider(native, checkElementRole: false);

			var handlerType = handler.GetType();
			if (handler.IsStockImage(native) && handler is IViewHandler image
				&& native is Platform.MauiImageView { HasMovedToWindowListeners: false })
			{
				// AccessibilityElementsHidden is being toggled, so it cannot prove the image stays hidden.
				return (native.Hidden || ((IViewHandler)image).ContainerView is Platform.WrapperView { Hidden: true })
					&& native.Subviews.Length == 0
					&& !Platform.SemanticExtensions.HasCustomAccessibilityProvider(native, checkElementRole: false);
			}

			if (handler.IsStockActivityIndicator(native) && handler is IViewHandler indicator
				&& native is Platform.MauiActivityIndicator { HasMovedToWindowListeners: false })
			{
				return IsHiddenStockLeaf(indicator, native)
					&& !Platform.SemanticExtensions.HasCustomAccessibilityProvider(native, checkElementRole: false);
			}

			if (handler is ButtonHandler button && handler.IsStockButton(native))
			{
				// A stock accessible Button ends its hidden Frame's own scan before providers are queried.
				if (ancestorExcluded && Platform.SemanticExtensions.IsAccessibleLeaf(button, native))
					return true;

				return (native.Hidden || ((IViewHandler)button).ContainerView is Platform.WrapperView { Hidden: true })
					&& !Platform.SemanticExtensions.HasCustomAccessibilityProvider(native, checkElementRole: false);
			}

			if (handler.IsStockSlider(native) && handler is IViewHandler slider)
			{
				return IsHiddenStockLeaf(slider, native)
					&& !Platform.SemanticExtensions.HasCustomAccessibilityProvider(native, checkElementRole: false);
			}

			if (handler.IsStockStepper(native) && handler is IViewHandler stepper)
			{
				return IsHiddenStockLeaf(stepper, native)
					&& !Platform.SemanticExtensions.HasCustomStepperAccessibilityProvider(native);
			}

			if (handler.IsStockProgressBar(native) && handler is IViewHandler progressBar)
			{
				return IsHiddenStockLeaf(progressBar, native)
					&& !Platform.SemanticExtensions.HasCustomAccessibilityProvider(native, checkElementRole: false);
			}

			if (handler.IsStockSwitch(native) && handler is IViewHandler toggle)
			{
				return IsHiddenStockLeaf(toggle, native)
					&& !Platform.SemanticExtensions.HasCustomAccessibilityProvider(native, checkElementRole: false);
			}

			if (handler.IsStockEntry(native) && handler is IViewHandler entry)
			{
				return IsHiddenStockLeaf(entry, native)
					&& !Platform.SemanticExtensions.HasCustomAccessibilityProvider(native, checkElementRole: false);
			}

			if (handler.IsStockSearchBar(native) && handler is IViewHandler searchBar)
			{
				return IsHiddenStockLeaf(searchBar, native)
					&& native is Platform.MauiSearchBar { HasMovedToWindowListeners: false }
					&& !Platform.SemanticExtensions.HasCustomAccessibilityProvider(native, checkElementRole: false);
			}

			if (native is Platform.MauiTextView textView && handler.IsStockEditor(textView) && handler is IViewHandler editor)
			{
				return IsHiddenStockLeaf(editor, textView)
					&& !Platform.SemanticExtensions.HasCustomTextViewAccessibilityProvider(textView);
			}

			if (handler is IViewHandler pickerHandler
				&& (handler.IsStockPicker(native) || handler.IsStockDateOrTimePicker(native))
				&& native is not Platform.NoCaretField { HasMovedToWindowListeners: true })
			{
				return IsHiddenStockLeaf(pickerHandler, native)
					&& !Platform.SemanticExtensions.HasCustomAccessibilityProvider(native, checkElementRole: false);
			}

			if (handler.IsStockCheckBox(native) && handler is IViewHandler checkBox)
			{
				return IsHiddenStockLeaf(checkBox, native)
					&& !Platform.SemanticExtensions.HasCustomAccessibilityProvider(native, checkElementRole: false);
			}

			if (handlerType == typeof(LayoutHandler) && handler is LayoutHandler { UsedPlatformViewFactory: false }
				&& native.GetType() == typeof(Platform.LayoutView) && !native.IsAccessibilityElement
				&& handler.VirtualView is ILayout layout)
			{
				var subviews = native.Subviews;
				if (subviews.Length != layout.Count || Platform.SemanticExtensions.HasCustomAccessibilityProvider(native))
					return false;

				HashSet<UIKit.UIView>? unmatched = null;
				for (int i = 0; i < layout.Count; i++)
				{
					if (layout[i].Handler is not IViewHandler child || child.PlatformView is not UIKit.UIView childView)
						return false;

					var childRoot = child.ContainerView as UIKit.UIView ?? childView;
					// ZIndex can change native order. Still prove that each native root is covered once.
					if (unmatched is null && !ReferenceEquals(subviews[i], childRoot))
					{
						unmatched = new(ReferenceEqualityComparer.Instance);
						for (int j = i; j < subviews.Length; j++)
							unmatched.Add(subviews[j]);
					}

					if ((unmatched is not null && !unmatched.Remove(childRoot))
						|| !IsDecorativeStockChild(child, native, depth + 1, ancestorExcluded))
						return false;
				}

				return true;
			}

			if (handler is not ViewHandler { UsedPlatformViewFactory: false }
				|| (handlerType != typeof(BorderHandler) && handlerType != typeof(ContentViewHandler))
				|| native.GetType() != typeof(Platform.ContentView) || native.IsAccessibilityElement
				|| handler.VirtualView is not IContentView content || content.Semantics is not null
				|| content is Platform.IContentViewAccessibility { HasAccessibleGesture: true }
					or Platform.IContentViewAccessibility { IsInAccessibleTree: true })
				return false;

			if (Platform.SemanticExtensions.HasCustomAccessibilityProvider(native))
				return false;

			var presented = content.PresentedContent;
			int subviewCount = native.Subviews.Length;
			return presented is null ? subviewCount == 0
				: subviewCount == 1 && IsDecorativeStockChild(presented.Handler, native, depth + 1, ancestorExcluded);
		}

		internal static bool IsDecorativeStockChild(IElementHandler? child, UIKit.UIView parent, int depth = 0, bool ancestorExcluded = false)
		{
			return child is ElementHandler handler && child is IViewHandler viewHandler
				&& handler.PlatformView is UIKit.UIView native
				&& ReferenceEquals((viewHandler.ContainerView as UIKit.UIView ?? native).Superview, parent)
				&& IsDecorativeStockRoot(viewHandler, native)
				&& IsDecorativeStockBranch(handler, native, depth, ancestorExcluded);
		}

		static bool IsDecorativeStockRoot(IViewHandler handler, UIKit.UIView native)
		{
			var root = handler.ContainerView as UIKit.UIView ?? native;
			return ReferenceEquals(root, native)
				|| (root.GetType() == typeof(Platform.WrapperView) && root.Handle != IntPtr.Zero && !root.IsAccessibilityElement
					&& root.Subviews is [var wrapped] && ReferenceEquals(wrapped, native)
					&& !Platform.SemanticExtensions.HasCustomAccessibilityProvider(root));
		}

		static bool IsHiddenStockLeaf(IViewHandler handler, UIKit.UIView native) =>
			native.Hidden || (handler.ContainerView is Platform.WrapperView wrapper
				&& wrapper.GetType() == typeof(Platform.WrapperView) && wrapper.Handle != IntPtr.Zero && wrapper.Hidden);

		static bool IsDecorativeStockShape(IElementHandler handler, UIKit.UIView native) =>
			handler is ShapeViewHandler { IsStockShapeHandler: true, UsedPlatformViewFactory: false, UsesOnlyFrameworkMappings: true }
			&& native.GetType() == typeof(Platform.MauiShapeView)
			&& !native.IsAccessibilityElement && native.Subviews.Length == 0;

		bool IsStockControlOutsideAccessibleBranch(IViewHandler handler, UIKit.UIView view) =>
			(IsStockLabel(view) || (this is ButtonHandler { UsedPlatformViewFactory: false }
				&& GetType() == typeof(ButtonHandler) && view.GetType() == typeof(UIKit.UIButton))
				|| (this is ShapeViewHandler { IsStockShapeHandler: true, UsedPlatformViewFactory: false }
					&& view.GetType() == typeof(Platform.MauiShapeView))
				|| (this is LayoutHandler { UsedPlatformViewFactory: false }
					&& GetType() == typeof(LayoutHandler) && view.GetType() == typeof(Platform.LayoutView))
				|| (this is BorderHandler { UsedPlatformViewFactory: false }
					&& GetType() == typeof(BorderHandler) && view.GetType() == typeof(Platform.ContentView))
				|| (this is ContentViewHandler { UsedPlatformViewFactory: false }
					&& GetType() == typeof(ContentViewHandler) && view.GetType() == typeof(Platform.ContentView))
				|| (this is RefreshViewHandler { UsedPlatformViewFactory: false }
					&& GetType() == typeof(RefreshViewHandler) && view.GetType() == typeof(Platform.MauiRefreshView))
				|| (this is ScrollViewHandler { UsedPlatformViewFactory: false }
					&& GetType() == typeof(ScrollViewHandler) && view.GetType() == typeof(Platform.MauiScrollView))
				|| (this is RadioButtonHandler { UsedPlatformViewFactory: false }
					&& GetType() == typeof(RadioButtonHandler) && view.GetType() == typeof(Platform.SemanticSwitchContentView))
				|| (this is ImageButtonHandler { UsedPlatformViewFactory: false }
					&& GetType() == typeof(ImageButtonHandler) && view.GetType() == typeof(UIKit.UIButton))
				|| (this is StepperHandler { UsedPlatformViewFactory: false }
					&& GetType() == typeof(StepperHandler) && view.GetType() == typeof(UIKit.UIStepper))
				|| IsStockCheckBox(view)
				|| IsStockImage(view)
				|| (this is EntryHandler { UsedPlatformViewFactory: false }
					&& GetType() == typeof(EntryHandler) && view.GetType() == typeof(Platform.MauiTextField))
				|| (this is EditorHandler { UsedPlatformViewFactory: false }
					&& GetType() == typeof(EditorHandler) && view.GetType() == typeof(Platform.MauiTextView))
				|| IsStockPicker(view)
				|| IsStockDateOrTimePicker(view)
				|| (this is SliderHandler { UsedPlatformViewFactory: false }
					&& GetType() == typeof(SliderHandler) && view.GetType() == typeof(UIKit.UISlider))
				|| IsStockProgressBar(view)
				|| IsStockActivityIndicator(view)
				|| IsStockSwitch(view)
				|| IsStockSearchBar(view))
			&& (!Platform.SemanticExtensions.IsAccessibleBranch(view)
				|| (handler.ContainerView is Platform.WrapperView container && container.GetType() == typeof(Platform.WrapperView)
					&& ReferenceEquals(view.Superview, container)
					&& !Platform.SemanticExtensions.IsAccessibleBranch(container)));

		bool IsStockLabel(UIKit.UIView view) =>
			this is LabelHandler { UsedPlatformViewFactory: false } && GetType() == typeof(LabelHandler)
				&& view.GetType() == typeof(Platform.MauiLabel);

		bool IsStockButton(UIKit.UIView view) =>
			this is ButtonHandler { UsedPlatformViewFactory: false } && GetType() == typeof(ButtonHandler)
				&& view.GetType() == typeof(UIKit.UIButton);

		bool IsStockSlider(UIKit.UIView view) =>
			this is SliderHandler { UsedPlatformViewFactory: false } && GetType() == typeof(SliderHandler)
				&& view.GetType() == typeof(UIKit.UISlider);

		bool IsStockStepper(UIKit.UIView view) =>
			this is StepperHandler { UsedPlatformViewFactory: false } && GetType() == typeof(StepperHandler)
				&& view.GetType() == typeof(UIKit.UIStepper);

		bool IsStockEntry(UIKit.UIView view) =>
			this is EntryHandler { UsedPlatformViewFactory: false } && GetType() == typeof(EntryHandler)
				&& view.GetType() == typeof(Platform.MauiTextField);

		bool IsStockEditor(UIKit.UIView view) =>
			this is EditorHandler { UsedPlatformViewFactory: false } && GetType() == typeof(EditorHandler)
				&& view.GetType() == typeof(Platform.MauiTextView);

		bool IsStockSearchBar(UIKit.UIView view) =>
			this is SearchBarHandler { UsedPlatformViewFactory: false } && GetType() == typeof(SearchBarHandler)
				&& view.GetType() == typeof(Platform.MauiSearchBar);

		bool IsStockProgressBar(UIKit.UIView view) =>
			this is ProgressBarHandler { UsedPlatformViewFactory: false } && GetType() == typeof(ProgressBarHandler)
				&& view.GetType() == typeof(UIKit.UIProgressView);

		bool IsStockImage(UIKit.UIView view) =>
			this is ImageHandler { UsedPlatformViewFactory: false } && GetType() == typeof(ImageHandler)
				&& view.GetType() == typeof(Platform.MauiImageView);

		bool IsStockActivityIndicator(UIKit.UIView view) =>
			this is ActivityIndicatorHandler { UsedPlatformViewFactory: false } && GetType() == typeof(ActivityIndicatorHandler)
				&& view.GetType() == typeof(Platform.MauiActivityIndicator);

		bool IsStockSwitch(UIKit.UIView view) =>
			this is SwitchHandler { UsedPlatformViewFactory: false } && GetType() == typeof(SwitchHandler)
				&& view.GetType() == typeof(UIKit.UISwitch);

		bool IsStockPicker(UIKit.UIView view) =>
			this is PickerHandler { UsedPlatformViewFactory: false } && GetType() == typeof(PickerHandler)
				&& view.GetType() == typeof(Platform.MauiPicker);

		bool IsStockDateOrTimePicker(UIKit.UIView view) =>
			(this is DatePickerHandler { UsedPlatformViewFactory: false }
				&& GetType() == typeof(DatePickerHandler) && view.GetType() == typeof(NativeDatePicker))
			|| (this is TimePickerHandler { UsedPlatformViewFactory: false }
				&& GetType() == typeof(TimePickerHandler) && view.GetType() == typeof(NativeTimePicker));

		bool IsStockCheckBox(UIKit.UIView view) =>
			this is CheckBoxHandler { UsedPlatformViewFactory: false } && GetType() == typeof(CheckBoxHandler)
				&& view.GetType() == typeof(Platform.MauiCheckBox);

		void RefreshAncestorContentRoles()
		{
			if (this is IViewHandler && PlatformView is UIKit.UIView platformView)
				Platform.SemanticExtensions.RefreshAncestorContentRoles(platformView);
		}
#endif

		public virtual void Invoke(string command, object? args)
		{
			if (VirtualView == null)
				return;

#if __IOS__ || MACCATALYST
			if (RuntimeFeature.IsAccessibilityContentHierarchyEnabled && this is ILayoutHandler
				&& command is nameof(ILayoutHandler.Add) or nameof(ILayoutHandler.Remove)
				or nameof(ILayoutHandler.Insert) or nameof(ILayoutHandler.Update) or nameof(ILayoutHandler.Clear))
			{
				using var refresh = Platform.SemanticExtensions.BeginContentRoleRefresh();
				bool handlesRoleRefresh = CommandRefreshesContentRoles(command);
				_commandMapper?.Invoke(this, VirtualView, command, args);
				if (!handlesRoleRefresh)
					RefreshAncestorContentRoles();
				return;
			}
#endif
			_commandMapper?.Invoke(this, VirtualView, command, args);
		}

#if __IOS__ || MACCATALYST
		private protected virtual bool CommandRefreshesContentRoles(string command) => false;
#endif

		private protected abstract object OnCreatePlatformElement();

		object CreatePlatformElement() =>
			OnCreatePlatformElement();

		private protected abstract void OnConnectHandler(object platformView);

		void ConnectHandler(object platformView) =>
			OnConnectHandler(platformView);

		private protected abstract void OnDisconnectHandler(object platformView);

		void DisconnectHandler(object platformView, ViewExtensions.HandlerDisconnectTraversal? traversal)
		{
			OnDisconnectHandler(platformView);

			var oldVirtualView = VirtualView;
			// Do not clear the handler if the virtual view has already switched to a new one.
			if (oldVirtualView?.Handler == this)
				oldVirtualView.Handler = null;

			VirtualView = null;

			if (oldVirtualView is not null)
				OnDisconnected(oldVirtualView, traversal);
		}

		void IElementHandler.DisconnectHandler()
		{
			PropertyMapperPassScope.InvalidatePasses(this);
			if (PlatformView != null && VirtualView != null)
			{
				var traversal = ViewExtensions.GetDisconnectTraversal(this, VirtualView);
				// Give derived handlers a chance to tear down state that needs the platform view
				// while it is still reachable through the PlatformView property.
				OnDisconnecting();

				// We set the PlatformView to null so no one outside of this handler tries to access
				// PlatformView. PlatformView access should be isolated to the instance passed into
				// DisconnectHandler
				var oldPlatformView = PlatformView;
				PlatformView = null;
				DisconnectHandler(oldPlatformView, traversal);
			}

			_handlerState = ElementHandlerState.Disconnected;
		}

		// Runs while PlatformView is still set, so overrides can use it to unwind platform state.
		private protected virtual void OnDisconnecting()
		{
		}

		// Runs after the virtual view has released this handler.
		private protected virtual void OnDisconnected(IElement oldVirtualView, ViewExtensions.HandlerDisconnectTraversal? traversal)
		{
		}
	}
}
