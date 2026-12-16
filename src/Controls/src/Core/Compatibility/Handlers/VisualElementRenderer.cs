#if WINDOWS || ANDROID || IOS

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
#if WINDOWS
using PlatformView = Microsoft.UI.Xaml.FrameworkElement;
#elif ANDROID
using Android.Content;
using PlatformView = Android.Views.View;
#elif IOS
using System.Runtime.CompilerServices;
using ContentSemantics = Microsoft.Maui.Platform.SemanticExtensions;
using PlatformView = UIKit.UIView;
#endif

namespace Microsoft.Maui.Controls.Handlers.Compatibility
{
#if WINDOWS
	public abstract partial class VisualElementRenderer<TElement, TPlatformElement> : IPlatformViewHandler
		where TElement : VisualElement
		where TPlatformElement : PlatformView
#else
	public abstract partial class VisualElementRenderer<TElement> : IPlatformViewHandler
		where TElement : Element, IView
#endif
	{
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The mapper is static shared handler metadata and is not retained by renderer instances.")]
		public static IPropertyMapper<TElement, IPlatformViewHandler> VisualElementRendererMapper = new PropertyMapper<TElement, IPlatformViewHandler>(ViewHandler.ViewMapper)
		{
			[nameof(IView.AutomationId)] = MapAutomationId,
			[nameof(IView.Background)] = MapBackground,
			[nameof(IView.IsEnabled)] = MapIsEnabled,
			[nameof(VisualElement.BackgroundColor)] = MapBackgroundColor,
			[AutomationProperties.IsInAccessibleTreeProperty.PropertyName] = MapAutomationPropertiesIsInAccessibleTree,
#if WINDOWS
#pragma warning disable CS0618 // Type or member is obsolete
			[AutomationProperties.NameProperty.PropertyName] = MapAutomationPropertiesName,
			[AutomationProperties.HelpTextProperty.PropertyName] = MapAutomationPropertiesHelpText,
			[AutomationProperties.LabeledByProperty.PropertyName] = MapAutomationPropertiesLabeledBy,
#pragma warning restore CS0618 // Type or member is obsolete
#endif
#if IOS || MACCATALYST
		}.TrackFrameworkMappings();
#else
		};
#endif

		public static CommandMapper<TElement, IPlatformViewHandler> VisualElementRendererCommandMapper = new CommandMapper<TElement, IPlatformViewHandler>(ViewHandler.ViewCommandMapper);

#if IOS || MACCATALYST
		WeakReference<TElement>? _virtualView;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The temporary element is cleared immediately after SetVirtualView completes on iOS and Mac Catalyst.")]
		TElement? _tempElement;
#else
		TElement? _virtualView;
#endif
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The Maui context is required for the compatibility renderer lifetime and is not exposed outside the handler.")]
		IMauiContext? _mauiContext;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The active mapper is handler metadata reset during SetVirtualView and used for renderer property updates.")]
		internal IPropertyMapper _mapper;
		internal readonly CommandMapper? _commandMapper;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The default mapper is handler metadata retained for the renderer lifetime to reset property mapping.")]
		internal readonly IPropertyMapper _defaultMapper;
		protected IMauiContext MauiContext => _mauiContext ?? throw new InvalidOperationException("MauiContext not set");
#if IOS || MACCATALYST
		public TElement? Element => _tempElement ?? (_virtualView is not null && _virtualView.TryGetTarget(out var target) ? target : null);
#else
		public TElement? Element => _virtualView;
#endif
		protected bool AutoPackage { get; set; } = true;

#if ANDROID
		public VisualElementRenderer(Context context) : this(context, VisualElementRendererMapper, VisualElementRendererCommandMapper)
		{
		}
#else
		public VisualElementRenderer() : this(VisualElementRendererMapper, VisualElementRendererCommandMapper)
		{
		}
#endif


#if ANDROID
		protected VisualElementRenderer(Context context, IPropertyMapper mapper, CommandMapper? commandMapper = null)
#else
		protected VisualElementRenderer(IPropertyMapper mapper, CommandMapper? commandMapper = null)
#endif

#if ANDROID
			: base(context)
#elif IOS
			: base(CoreGraphics.CGRect.Empty)
#else
			: base()
#endif
		{
			_ = mapper ?? throw new ArgumentNullException(nameof(mapper));
			_defaultMapper = mapper;
			_mapper = _defaultMapper;
			_commandMapper = commandMapper;
		}

		[UnconditionalSuppressMessage("Memory", "MEM0001", Justification = "ElementChanged is a legacy public compatibility renderer event kept for API compatibility.")]
		public event EventHandler<ElementChangedEventArgs<TElement>>? ElementChanged;
		[UnconditionalSuppressMessage("Memory", "MEM0001", Justification = "ElementPropertyChanged is a legacy public compatibility renderer event kept for API compatibility.")]
		public event EventHandler<PropertyChangedEventArgs>? ElementPropertyChanged;

		public void SetElement(IView view)
		{
			((IPlatformViewHandler)this).SetVirtualView(view);
		}

		partial void ElementChangedPartial(ElementChangedEventArgs<TElement> e);
		protected virtual void OnElementChanged(ElementChangedEventArgs<TElement> e)
		{
			ElementChanged?.Invoke(this, e);
			ElementChangedPartial(e);
		}

		partial void ElementPropertyChangedPartial(object sender, PropertyChangedEventArgs e);

#if IOS || MACCATALYST
		internal bool HasLegacyRendererCallbacks =>
			ElementChanged is not null || ElementPropertyChanged is not null;

		static readonly ConditionalWeakTable<Type, FrameworkPropertyChangedCallback> s_frameworkPropertyChangedCallbacks = new();
		[ThreadStatic]
		static WeakReference<IViewHandler>? s_rendererMappingAutomationRole;
		[ThreadStatic]
		static bool s_mappedAutomationRole;

		sealed class FrameworkPropertyChangedCallback(bool usesFrameworkCallback, bool usesFrameworkNativeWidget)
		{
			internal bool UsesFrameworkCallback { get; } = usesFrameworkCallback;
			internal bool UsesFrameworkNativeWidget { get; } = usesFrameworkNativeWidget;
		}

		FrameworkPropertyChangedCallback GetFrameworkPropertyChangedCallbacks()
		{
			var rendererType = GetType();
			if (!s_frameworkPropertyChangedCallbacks.TryGetValue(rendererType, out var callback))
				// Inspect virtual dispatch once per type without searching the app's methods by name.
				callback = s_frameworkPropertyChangedCallbacks.GetValue(rendererType, _ =>
					new(new Action<object, PropertyChangedEventArgs>(OnElementPropertyChanged).Method.DeclaringType
						== typeof(VisualElementRenderer<TElement>),
						new Action(UpdateNativeWidget).Method.DeclaringType == typeof(VisualElementRenderer<TElement>)));

			return callback;
		}
#endif

		protected virtual void OnElementPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (Element is TElement element && e.PropertyName != null)
			{
#if IOS || MACCATALYST
				bool contentChange = e.PropertyName == nameof(IContentView.Content) && element is IContentView
					&& RuntimeFeature.IsAccessibilityContentHierarchyEnabled;
				bool exclusionChange = e.PropertyName == AutomationProperties.ExcludedWithChildrenProperty.PropertyName;
#pragma warning disable CS0618 // The built-in FrameRenderer is still supported for compatibility.
				using var frameContent = contentChange ? new FrameRenderer.ContentMappingScope(this, trackRoleWrites: true) : default;
				var frameExclusion = exclusionChange && RuntimeFeature.IsAccessibilityContentHierarchyEnabled
					&& (IElementHandler)this is FrameRenderer renderer ? renderer : null;
#pragma warning restore CS0618
				var exclusionView = frameExclusion?.NativeFrameView;
				bool? exclusionRole;
				using (var roleWrite = exclusionView is not null ? new ContentSemantics.ContentRoleWriteScope(exclusionView) : default)
				{
					if (exclusionChange
						|| (e.PropertyName == AutomationProperties.IsInAccessibleTreeProperty.PropertyName
							&& RuntimeFeature.IsAccessibilityContentHierarchyEnabled)
						|| e.PropertyName == nameof(IView.Visibility) || contentChange)
						ContentSemantics.UpdateContentRoleMapping(_mapper, this, element, e.PropertyName);
					else
						_mapper.UpdateProperty(this, element, e.PropertyName);
					exclusionRole = roleWrite.Role;
				}
				if (RuntimeFeature.IsAccessibilityContentHierarchyEnabled && contentChange)
					frameContent.Complete((IContentView)element);
				if (e.PropertyName == AutomationProperties.IsInAccessibleTreeProperty.PropertyName
					&& s_rendererMappingAutomationRole?.TryGetTarget(out var rendererMappingAutomationRole) == true
					&& ReferenceEquals(rendererMappingAutomationRole, this)
					&& Handle != IntPtr.Zero
					&& ((IElementHandler)this).PlatformView is PlatformView nativeView && nativeView.Handle != IntPtr.Zero)
					s_mappedAutomationRole = nativeView.IsAccessibilityElement;

				if (exclusionChange
					&& RuntimeFeature.IsAccessibilityContentHierarchyEnabled
					&& Handle != IntPtr.Zero && ReferenceEquals(Element, element))
				{
					var content = (element as IContentView)?.PresentedContent;
					ContentSemantics.RefreshContentSemantics(this, preserveMappedRole: frameExclusion is not null && exclusionRole is null);
					if (exclusionRole is { } role && exclusionView is { Handle: var handle } && handle != IntPtr.Zero
						&& ReferenceEquals(frameExclusion?.NativeFrameView, exclusionView) && ReferenceEquals(Element, element)
						&& ReferenceEquals((element as IContentView)?.PresentedContent, content))
						ContentSemantics.RestoreContentRole(exclusionView, role);
				}

				// Frame Content refreshes are handled by the mapping scope.
#pragma warning disable CS0618 // The built-in FrameRenderer is still supported for compatibility.
				if (contentChange && (IElementHandler)this is not FrameRenderer && ReferenceEquals(Element, element))
					ContentSemantics.RefreshContentSemantics(this);
#pragma warning restore CS0618
#else
				_mapper.UpdateProperty(this, element, e.PropertyName);
#endif
			}

			ElementPropertyChanged?.Invoke(sender, e);
			ElementPropertyChangedPartial(sender, e);
		}


		internal static Size GetDesiredSize(IPlatformViewHandler handler, double widthConstraint, double heightConstraint, Size? minimumSize)
		{
			var size = handler.GetDesiredSizeFromHandler(widthConstraint, heightConstraint);

			if (minimumSize != null)
			{
				var minSize = minimumSize.Value;

				if (size.Height < minSize.Height || size.Width < minSize.Width)
				{
					return new Size(
							size.Width < minSize.Width ? minSize.Width : size.Width,
							size.Height < minSize.Height ? minSize.Height : size.Height
						);
				}
			}

			return size;
		}

		Size IViewHandler.GetDesiredSize(double widthConstraint, double heightConstraint)
		{
			var sizeRequest = GetDesiredSize(widthConstraint, heightConstraint);
			var minSize = sizeRequest.Minimum;
			var size = sizeRequest.Request;

			if (size.Height < minSize.Height || size.Width < minSize.Width)
			{
				return new Size(
						size.Width < minSize.Width ? minSize.Width : size.Width,
						size.Height < minSize.Height ? minSize.Height : size.Height
					);
			}

			return size;
		}

#pragma warning disable CS0618 // Type or member is obsolete
		public virtual SizeRequest GetDesiredSize(double widthConstraint, double heightConstraint)
		{
			var minSize = MinimumSize();
			var size = GetDesiredSize(this, widthConstraint, heightConstraint, minSize);
			return new SizeRequest(size, minSize);
		}
#pragma warning restore CS0618 // Type or member is obsolete

		protected virtual Size MinimumSize()
		{
			return new Size();
		}


#if IOS
		protected virtual void SetBackgroundColor(Color? color)
#else
		protected virtual void UpdateBackgroundColor()
#endif
		{
			if (Element is TElement element)
				ViewHandler.MapBackground(this, element);
		}

#if IOS
		protected virtual void SetBackground(Brush brush)
#else
		protected virtual void UpdateBackground()
#endif
		{
			if (Element is TElement element)
				ViewHandler.MapBackground(this, element);
		}


		protected virtual void SetAutomationId(string id)
		{
			if (Element is TElement element)
				ViewHandler.MapAutomationId(this, element);
		}

		protected virtual void SetIsEnabled()
		{
			if (Element is TElement element)
				ViewHandler.MapIsEnabled(this, element);
		}

#if WINDOWS
		protected virtual void SetAutomationPropertiesAccessibilityView()
#else
		protected virtual void SetImportantForAccessibility()
#endif
		{
			if (Element is TElement element)
				VisualElement.MapAutomationPropertiesIsInAccessibleTree(this, element);
		}


		bool IViewHandler.HasContainer { get => true; set { } }

		object? IViewHandler.ContainerView => this;

		IView? IViewHandler.VirtualView => Element;

		Maui.IElement? IElementHandler.VirtualView => Element;

		IMauiContext? IElementHandler.MauiContext => _mauiContext;

		PlatformView? IPlatformViewHandler.PlatformView
		{
			get => ((Element?.Handler)?.PlatformView as PlatformView) ?? this;
		}

		PlatformView? IPlatformViewHandler.ContainerView => this;

		void IViewHandler.PlatformArrange(Rect rect) =>
			this.PlatformArrangeHandler(rect);

		void IElementHandler.SetMauiContext(IMauiContext mauiContext)
		{
			_mauiContext = mauiContext;
		}

		internal static void SetVirtualView(
			Maui.IElement view,
			IPlatformViewHandler nativeViewHandler,
			Action<ElementChangedEventArgs<TElement>> onElementChanged,
			ref TElement? currentVirtualView,
			ref IPropertyMapper _mapper,
			IPropertyMapper _defaultMapper,
			bool autoPackage)
		{
			if (currentVirtualView == view)
				return;

			var oldElement = currentVirtualView;
			currentVirtualView = view as TElement;
			onElementChanged?.Invoke(new ElementChangedEventArgs<TElement>(oldElement, currentVirtualView));

			_ = view ?? throw new ArgumentNullException(nameof(view));

			if (oldElement?.Handler != null)
				oldElement.Handler = null;

			currentVirtualView = (TElement)view;

			if (currentVirtualView.Handler != nativeViewHandler)
				currentVirtualView.Handler = nativeViewHandler;

			_mapper = _defaultMapper;

			if (currentVirtualView is IPropertyMapperView imv)
			{
				var map = imv.GetPropertyMapperOverrides();
				if (map is not null)
				{
					map.Chained = new[] { _defaultMapper };
					_mapper = map;
				}
			}

			if (autoPackage)
			{
				ProcessAutoPackage(view);
			}

			_mapper.UpdateProperties(nativeViewHandler, currentVirtualView);
		}

		static partial void ProcessAutoPackage(Maui.IElement element);

#if IOS || MACCATALYST
		void IElementHandler.SetVirtualView(Maui.IElement view)
		{
			if (ReferenceEquals(Element, view))
				return;

			PropertyMapperPassScope.InvalidatePasses(this);
#pragma warning disable CS0618 // The built-in FrameRenderer is still supported for compatibility.
			using var frameContent = new FrameRenderer.ContentMappingScope(this, trackRoleWrites: true, bulk: true);
#pragma warning restore CS0618
			// _tempElement is used here, because the Element property is accessed before SetVirtualView() returns
			_tempElement = Element;
			SetVirtualView(view, this, OnElementChanged, ref _tempElement, ref _mapper, _defaultMapper, AutoPackage);
			// A nested attachment can have committed its own weak reference already.
			if (!ReferenceEquals(_tempElement, view))
				return;

			// We use _virtualView as a WeakReference, and clear _tempElement
			_virtualView = _tempElement is null ? null : new(_tempElement);
			_tempElement = null;

			if (RuntimeFeature.IsAccessibilityContentHierarchyEnabled
				&& ReferenceEquals(Element, view)
				&& Handle != IntPtr.Zero
				&& ((IElementHandler)this).PlatformView is PlatformView platformView)
			{
				using var refresh = ContentSemantics.BeginContentRoleRefresh();
				if (!frameContent.Complete(Element as IContentView))
					ContentSemantics.RefreshContentSemantics(this);
				if (platformView.Handle != IntPtr.Zero)
					ContentSemantics.RefreshAncestorContentRoles(platformView);
			}
		}
#else
		void IElementHandler.SetVirtualView(Maui.IElement view) =>
			SetVirtualView(view, this, OnElementChanged, ref _virtualView, ref _mapper, _defaultMapper, AutoPackage);
#endif

		void IElementHandler.UpdateValue(string property)
		{
			if (Element is IElement element)
			{
#if IOS || MACCATALYST
				bool enabled = RuntimeFeature.IsAccessibilityContentHierarchyEnabled;
				bool isSemantics = enabled && (property == nameof(IView.Semantics)
					|| property == SemanticProperties.DescriptionProperty.PropertyName
					|| property == SemanticProperties.HintProperty.PropertyName
					|| property == SemanticProperties.HeadingLevelProperty.PropertyName);
				bool isOpacity = enabled && property == nameof(IView.Opacity);
				bool canSkipOpacityRefresh = isOpacity && ElementPropertyChanged is null
					&& PropertyMapper.IsSameMapping(ViewHandler.DefaultOpacityMapping, _mapper.GetProperty(property));
#pragma warning disable CS0618 // The built-in FrameRenderer is still supported for compatibility.
				var opacityView = canSkipOpacityRefresh && ((IElementHandler)this) is FrameRenderer frameRenderer
					&& GetType() == typeof(FrameRenderer)
					? frameRenderer.NativeFrameView : null;
#pragma warning restore CS0618
				PlatformView? excludedOpacityLabel = null;
				if (canSkipOpacityRefresh && opacityView is null
					&& Handle != IntPtr.Zero
					&& _mapper is PropertyMapper { HasOnlyFrameworkMappings: true }
					&& ((IElementHandler)this).PlatformView is UIKit.UILabel label && label.GetType() == typeof(UIKit.UILabel)
					&& IsExcludedNativeBranch(label)
					&& element is IView labelView && (float)labelView.Opacity > 0 && Alpha > 0
					&& ContentSemantics.UsesDefaultAlphaSetter(this)
					&& GetFrameworkPropertyChangedCallbacks() is { UsesFrameworkCallback: true, UsesFrameworkNativeWidget: true })
					excludedOpacityLabel = label;
				bool wasWrapperNonTransparent = opacityView is not null && Alpha > 0;
				bool wasNativeNonTransparent = opacityView?.Alpha > 0;
				bool mayBecomeTransparent = opacityView is not null && element is IView view && (float)view.Opacity <= 0;
				bool wasAccessible = mayBecomeTransparent && wasWrapperNonTransparent
					&& ContentSemantics.IsAccessibleSubtree(this, opacityView!);
				bool isVisibility = property is nameof(IView.Visibility) or nameof(VisualElement.IsVisible);
				bool isAutomationRole = property == AutomationProperties.IsInAccessibleTreeProperty.PropertyName;
				var previousView = isSemantics && Handle != IntPtr.Zero ? ((IElementHandler)this).PlatformView as PlatformView : null;
				bool hasStockSemanticsMapping = previousView is not null && ElementPropertyChanged is null
					&& ViewHandler.ViewMapper is PropertyMapper { HasOnlyFrameworkMappings: true }
					&& _mapper is PropertyMapper
					&& ReferenceEquals(_mapper.GetProperty(property), ViewHandler.ViewMapper.GetProperty(property));
				bool canSkipSemanticsRefresh = hasStockSemanticsMapping && GetFrameworkPropertyChangedCallbacks().UsesFrameworkCallback;
				bool wasAccessibleLeaf = canSkipSemanticsRefresh && ContentSemantics.IsAccessibleLeaf(this, previousView!);
				bool wasExcludedLabel = canSkipSemanticsRefresh && _mapper is PropertyMapper { HasOnlyFrameworkMappings: true }
					&& previousView is UIKit.UILabel && previousView.GetType() == typeof(UIKit.UILabel)
					&& IsExcludedNativeBranch(previousView);
				bool wasExcludedFrame = hasStockSemanticsMapping && IsExcludedStockFrame(previousView!);
				bool exclusionChanged = property == AutomationProperties.ExcludedWithChildrenProperty.PropertyName;
				bool contentChanged = property == nameof(IContentView.Content) && element is IContentView;
				bool affectsRole = enabled && (contentChanged || exclusionChanged || isSemantics || isOpacity || isVisibility || isAutomationRole);
				// Avoid a refresh batch on the opacity hot path.
				using var refresh = affectsRole && !isOpacity ? ContentSemantics.BeginContentRoleRefresh() : default;
				if (enabled && isAutomationRole && Handle != IntPtr.Zero
					&& ((IElementHandler)this).PlatformView is PlatformView automationView && automationView.Handle != IntPtr.Zero)
					UpdateRendererAutomationRole(element, property, automationView);
				else
				{
#endif
					OnElementPropertyChanged(element, new PropertyChangedEventArgs(property));
#if IOS || MACCATALYST
				}
				if (!affectsRole || Handle == IntPtr.Zero || !ReferenceEquals(Element, element))
					return;

				if (opacityView is not null && ReferenceEquals(opacityView.Superview, this))
				{
					bool isWrapperNonTransparent = Alpha > 0;
					bool alphaParticipationUnchanged = wasWrapperNonTransparent == isWrapperNonTransparent
						&& wasNativeNonTransparent == (opacityView.Alpha > 0);
					if ((alphaParticipationUnchanged || ((!wasWrapperNonTransparent || mayBecomeTransparent)
						&& !wasAccessible && (!isWrapperNonTransparent || !ContentSemantics.IsAccessibleSubtree(this, opacityView))))
						&& !ContentSemantics.HasCustomContentRoleProvider(this))
						return;
				}

				if (((IElementHandler)this).PlatformView is not PlatformView platformView || platformView.Handle == IntPtr.Zero)
					return;

				if (ReferenceEquals(excludedOpacityLabel, platformView) && IsExcludedNativeBranch(platformView) && Alpha > 0
					&& !ContentSemantics.HasCustomContentRoleProvider(this))
					return;

				if (contentChanged || exclusionChanged || isVisibility || isAutomationRole || isOpacity
					|| (isSemantics && (!ReferenceEquals(previousView, platformView)
						|| !((wasAccessibleLeaf && ContentSemantics.IsAccessibleLeaf(this, platformView))
							|| (wasExcludedLabel && IsExcludedNativeBranch(platformView))
							|| (wasExcludedFrame && IsExcludedStockFrame(platformView)))
						|| ContentSemantics.HasCustomContentRoleProvider(platformView.Superview))))
				{
					ContentSemantics.RefreshAncestorContentRoles(platformView);
				}
#endif
			}
		}

#if IOS || MACCATALYST
		bool IsExcludedNativeBranch(PlatformView view) =>
			ReferenceEquals(view.Superview, this)
			&& (!ContentSemantics.IsAccessibleBranch(view) || !ContentSemantics.IsAccessibleBranch(this));

		bool IsExcludedStockFrame(PlatformView native)
		{
			if (this is not Microsoft.Maui.Platform.IStockDecorativeAccessibilityHandler stock
				|| !ReferenceEquals(stock.GetStockAccessibilityContentHost(this), native)
				|| !IsExcludedNativeBranch(native))
				return false;

			// Even a hidden Frame maps its own semantics. Its scan can invoke a custom provider.
			if (native.AccessibilityElementsHidden)
				return true;

			if (ContentSemantics.HasCustomAccessibilityProvider(native, checkElementRole: false))
				return false;

			var children = native.Subviews;
			if (children is [])
				return true;

			if (children is not [var child])
				return false;

			return ((child.GetType() == typeof(Microsoft.Maui.Platform.MauiShapeView)
					|| child.GetType() == typeof(Microsoft.Maui.Platform.MauiLabel))
				&& !ContentSemantics.HasCustomAccessibilityProvider(child, checkElementRole: false)
				&& child.Subviews.Length == 0)
				|| ElementHandler.IsDecorativeStockChild(
					(Element as IContentView)?.PresentedContent?.Handler, native, ancestorExcluded: true);
		}

		void UpdateRendererAutomationRole(IElement element, string property, PlatformView platformView)
		{
			var previousRenderer = s_rendererMappingAutomationRole;
			bool previousRole = s_mappedAutomationRole;
			s_rendererMappingAutomationRole = new(this);
			s_mappedAutomationRole = platformView.IsAccessibilityElement;
			try
			{
				OnElementPropertyChanged(element, new PropertyChangedEventArgs(property));
				if (Handle != IntPtr.Zero && platformView.Handle != IntPtr.Zero
					&& ReferenceEquals(Element, element) && ReferenceEquals(((IElementHandler)this).PlatformView, platformView))
					ContentSemantics.SaveRendererAutomationRole(this, platformView, s_mappedAutomationRole);
			}
			finally
			{
				s_rendererMappingAutomationRole = previousRenderer;
				s_mappedAutomationRole = previousRole;
			}
		}
#endif

		void IElementHandler.Invoke(string command, object? args)
		{
			_commandMapper?.Invoke(this, Element, command, args);
		}

		void IElementHandler.DisconnectHandler()
		{
#if IOS || MACCATALYST
			PropertyMapperPassScope.InvalidatePasses(this);
#endif
			DisconnectHandlerCore();
			if (Element is IElement element && element.Handler == (IPlatformViewHandler)this)
				element.Handler = null;

			_virtualView = null;
#if IOS || MACCATALYST
			_tempElement = null;
#endif
		}

		private protected virtual void DisconnectHandlerCore()
		{

		}

		public static void MapAutomationPropertiesIsInAccessibleTree(IPlatformViewHandler handler, TElement view)
		{
#if WINDOWS
			if (handler is VisualElementRenderer<TElement, TPlatformElement> ver)
				ver.SetAutomationPropertiesAccessibilityView();
#else
			if (handler is VisualElementRenderer<TElement> ver)
				ver.SetImportantForAccessibility();
#endif
		}

		public static void MapAutomationId(IPlatformViewHandler handler, TElement view)
		{
#if WINDOWS
			if (handler is VisualElementRenderer<TElement, TPlatformElement> ver)
#else
			if (handler is VisualElementRenderer<TElement> ver)
#endif
				ver.SetAutomationId(view.AutomationId);
		}

		public static void MapBackgroundColor(IPlatformViewHandler handler, TElement view)
		{
#if WINDOWS
			if (handler is VisualElementRenderer<TElement, TPlatformElement> ver)
#else
			if (handler is VisualElementRenderer<TElement> ver)
#endif
#if IOS
				ver.SetBackgroundColor(view.Background?.ToColor());
#else
				ver.UpdateBackgroundColor();
#endif
		}

		public static void MapBackground(IPlatformViewHandler handler, TElement view)
		{
#if WINDOWS
			if (handler is VisualElementRenderer<TElement, TPlatformElement> ver)
#else
			if (handler is VisualElementRenderer<TElement> ver)
#endif
#if IOS
				ver.SetBackground(view.Background);
#else
				ver.UpdateBackground();
#endif
		}

		public static void MapIsEnabled(IPlatformViewHandler handler, TElement view)
		{
#if WINDOWS
			if (handler is VisualElementRenderer<TElement, TPlatformElement> ver)
#else
			if (handler is VisualElementRenderer<TElement> ver)
#endif
				ver.SetIsEnabled();
		}
	}
}
#endif