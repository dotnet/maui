using System;
using System.Collections.Generic;
using ObjCRuntime;
using UIKit;
using PlatformView = UIKit.UIView;
#if MACCATALYST
using NativeDatePicker = UIKit.UIDatePicker;
using NativeTimePicker = UIKit.UIDatePicker;
#else
using NativeDatePicker = Microsoft.Maui.Platform.MauiDatePicker;
using NativeTimePicker = Microsoft.Maui.Platform.MauiTimePicker;
#endif

namespace Microsoft.Maui.Handlers
{
	public partial class LayoutHandler : ViewHandler<ILayout, LayoutView>
	{
		const int MaxDecorativeProbeDepth = 32;
		int _childInsertionVersion;
		ILayout? _populatingLayout;
		int _populationVersion;

		protected override LayoutView CreatePlatformView()
		{
			if (VirtualView == null)
			{
				throw new InvalidOperationException($"{nameof(VirtualView)} must be set to create a LayoutViewGroup");
			}

			return new()
			{
				CrossPlatformLayout = VirtualView
			};
		}

		public override void SetVirtualView(IView view)
		{
			base.SetVirtualView(view);
			if (!ReferenceEquals(((IElementHandler)this).VirtualView, view))
				return;

			var platformView = PlatformView ?? throw new InvalidOperationException($"{nameof(PlatformView)} should have been set by base class.");
			var layout = VirtualView ?? throw new InvalidOperationException($"{nameof(VirtualView)} should have been set by base class.");
			var context = MauiContext ?? throw new InvalidOperationException($"{nameof(MauiContext)} should have been set by base class.");

			platformView.View = view;
			platformView.CrossPlatformLayout = layout;

			var previousPopulation = _populatingLayout;
			_populatingLayout = RuntimeFeature.IsAccessibilityContentHierarchyEnabled ? layout : null;
			try
			{
				int version;
				do
				{
					version = _populationVersion;
					platformView.ClearSubviews();
					if (!StillOwnsLayout(platformView, layout, context))
						return;

					foreach (var child in layout.OrderByZIndex())
					{
						var childPlatformView = child.ToPlatform(context);
						if (!StillOwnsLayout(platformView, layout, context))
							return;
						if (version != _populationVersion)
							break;

						// The sorted snapshot can still contain a child removed or attached by its mapper.
						if (!ReferenceEquals(childPlatformView.Superview, platformView)
							&& (ReferenceEquals(child.Parent, layout) || layout.Contains(child)))
						{
							_childInsertionVersion++;
							platformView.AddSubview(childPlatformView);
							if (!StillOwnsLayout(platformView, layout, context))
								return;
							if (version != _populationVersion)
								break;
						}
					}
				} while (version != _populationVersion);
			}
			finally
			{
				_populatingLayout = previousPopulation;
			}

			platformView.InvalidateAncestorsMeasures();
			Platform.SemanticExtensions.RefreshAncestorContentRoles(platformView);
		}

		public void Add(IView child) => InsertChild(child, index: null);

		public void Remove(IView child)
		{
			var platformView = PlatformView ?? throw new InvalidOperationException($"{nameof(PlatformView)} should have been set by base class.");
			var layout = VirtualView ?? throw new InvalidOperationException($"{nameof(VirtualView)} should have been set by base class.");
			var context = MauiContext;
			var owner = layout.Handler;

			bool needsRoleRefresh = true;
			if (child?.ToPlatform() is PlatformView childView)
			{
				bool useContentHierarchy = RuntimeFeature.IsAccessibilityContentHierarchyEnabled;
				bool wasOwnedByLayout = useContentHierarchy && ReferenceEquals(child.Parent, layout);
				needsRoleRefresh = !useContentHierarchy
					|| GetType() != typeof(LayoutHandler) || platformView.GetType() != typeof(LayoutView)
					|| !IsStockDecorativeCandidate(child, childView)
					|| Platform.SemanticExtensions.ChildCanChangeContentRole(platformView, childView);
				// The role probe can invoke a native accessibility provider.
				if (!StillOwnsLayout(platformView, layout, context) || !ReferenceEquals(layout.Handler, owner))
					return;

				// The provider can reinsert the child without changing its native superview.
				if (childView.Handle != IntPtr.Zero && ReferenceEquals(childView.Superview, platformView)
					&& !(useContentHierarchy && !wasOwnedByLayout && ReferenceEquals(child.Parent, layout) && layout.Contains(child)))
					childView.RemoveFromSuperview();
			}

			if (!StillOwnsLayout(platformView, layout, context) || !ReferenceEquals(layout.Handler, owner))
				return;

			platformView.InvalidateAncestorsMeasures();
			if (needsRoleRefresh)
				Platform.SemanticExtensions.RefreshAncestorContentRoles(platformView);
		}

		public void Clear()
		{
			PlatformView.ClearSubviews();
			PlatformView.InvalidateAncestorsMeasures();
			Platform.SemanticExtensions.RefreshAncestorContentRoles(PlatformView);
		}

		public void Insert(int index, IView child) => InsertChild(child, index);

		void InsertChild(IView child, int? index)
		{
			var platformView = PlatformView ?? throw new InvalidOperationException($"{nameof(PlatformView)} should have been set by base class.");
			var layout = VirtualView ?? throw new InvalidOperationException($"{nameof(VirtualView)} should have been set by base class.");
			var context = MauiContext ?? throw new InvalidOperationException($"{nameof(MauiContext)} should have been set by base class.");

			bool useContentHierarchy = RuntimeFeature.IsAccessibilityContentHierarchyEnabled;
			int callbackVersion = useContentHierarchy ? Platform.SemanticExtensions.HandlerLifecycleCallbackVersion : 0;
			int imageLoadVersion = useContentHierarchy ? ImageSourcePartExtensions.SourceLoadVersion : 0;
			var childPlatformView = child.ToPlatform(context);
			// A child conversion can synchronously disconnect or reuse this handler, or remove the
			// pending child from the layout. Do not resume the insertion against stale ownership.
			if (!StillOwnsLayout(platformView, layout, context))
				return;

			var targetIndex = layout.GetLayoutHandlerIndex(child);
			if (targetIndex < 0)
				return;

			// Handler lifecycle callbacks can mutate an already attached branch during ToPlatform.
			bool canSkipDecorativeInsertion = useContentHierarchy
				&& callbackVersion == Platform.SemanticExtensions.HandlerLifecycleCallbackVersion
				&& (uint)targetIndex < (uint)layout.Count
				&& (index.HasValue ? targetIndex == index.Value : targetIndex == layout.Count - 1)
				&& ReferenceEquals(layout[targetIndex], child)
				&& GetType() == typeof(LayoutHandler) && childPlatformView.Superview is null
				&& platformView.GetType() == typeof(LayoutView)
				&& IsStockDecorativeCandidate(child, childPlatformView);
			_childInsertionVersion++;
			platformView.InsertSubview(childPlatformView, targetIndex);

			if (child.FlowDirection == FlowDirection.MatchParent)
			{
				childPlatformView.UpdateFlowDirection(child);
			}

			platformView.InvalidateAncestorsMeasures();
			if (!canSkipDecorativeInsertion || imageLoadVersion != ImageSourcePartExtensions.SourceLoadVersion
				|| Platform.SemanticExtensions.ChildCanChangeContentRole(platformView, childPlatformView))
				Platform.SemanticExtensions.RefreshAncestorContentRoles(platformView);
		}

		bool StillOwnsLayout(LayoutView platformView, ILayout layout, IMauiContext? context) =>
			platformView.Handle != IntPtr.Zero
			&& ReferenceEquals(((IElementHandler)this).PlatformView, platformView)
			&& ReferenceEquals(((IElementHandler)this).VirtualView, layout)
			&& ReferenceEquals(MauiContext, context);

		static bool IsStockDecorativeCandidate(IView child, PlatformView childPlatformView)
		{
			Stack<(IView View, PlatformView Native, bool ExcludedByParent)>? pending = null;
			if (!IsStockDecorativeCandidate(child, childPlatformView, false, 0, ref pending))
				return false;

			while (pending is not null && pending.TryPop(out var branch))
			{
				if (!IsStockDecorativeCandidate(branch.View, branch.Native, branch.ExcludedByParent, 0, ref pending))
					return false;
			}

			return true;
		}

		static bool IsStockDecorativeCandidate(IView child, PlatformView childPlatformView, bool excludedByParent, int depth,
			ref Stack<(IView View, PlatformView Native, bool ExcludedByParent)>? pending)
		{
			// Only unusually deep templates need a worklist; keep the normal path allocation-free.
			if (depth == MaxDecorativeProbeDepth)
			{
				(pending ??= new()).Push((child, childPlatformView, excludedByParent));
				return true;
			}

			if (child.Handler is ViewHandler { UsedPlatformViewFactory: true })
				return false;

			if (childPlatformView is Platform.MauiView { HasMovedToWindowListeners: true }
				or WrapperView { HasMovedToWindowListeners: true })
				return false;

			if (child is IScrollView scrollContent && child.Handler is ScrollViewHandler scrollHandler
				&& scrollHandler.GetType() == typeof(ScrollViewHandler)
				&& ScrollViewHandler.PlatformViewFactory is null && scrollHandler.UsesOnlyFrameworkMappings
				&& scrollHandler.PlatformView is Platform.MauiScrollView { HasMovedToWindowListeners: false } scrollView
				&& scrollView.GetType() == typeof(Platform.MauiScrollView)
				&& (ReferenceEquals(scrollView, childPlatformView)
					|| (childPlatformView.GetType() == typeof(WrapperView)
						&& ReferenceEquals(scrollHandler.ContainerView, childPlatformView)
						&& childPlatformView.Subviews is [var wrappedScrollView] && ReferenceEquals(scrollView, wrappedScrollView)))
				&& (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(childPlatformView)))
			{
				var content = scrollContent.PresentedContent;
				return IsStockDecorativeContent(content, scrollView, depth, ref pending)
					&& HasNoCustomWindowCallbacksInSubviews(scrollView, depth,
						content is not null ? GetNativeRoot(content) : null);
			}

			if (child is IRefreshView refreshContent
				&& child.Handler is RefreshViewHandler refreshHandler && refreshHandler.GetType() == typeof(RefreshViewHandler)
				&& RefreshViewHandler.PlatformViewFactory is null && refreshHandler.UsesOnlyFrameworkMappings
				&& refreshHandler.PlatformView is { HasMovedToWindowListeners: false } refreshView
				&& refreshView.GetType() == typeof(Platform.MauiRefreshView)
				&& (ReferenceEquals(refreshView, childPlatformView)
					|| (childPlatformView.GetType() == typeof(WrapperView)
						&& ReferenceEquals(refreshHandler.ContainerView, childPlatformView)
						&& childPlatformView.Subviews is [var wrappedRefreshView] && ReferenceEquals(refreshView, wrappedRefreshView)))
				&& (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(childPlatformView)))
			{
				var content = (child as IContentView)?.PresentedContent ?? refreshContent.Content;
				return IsStockDecorativeContent(content, refreshView, depth, ref pending)
					&& HasNoCustomWindowCallbacksInSubviews(refreshView, depth,
						content is not null ? GetNativeRoot(content) : null);
			}

			if (child is ILayout layout
				&& child.Handler is LayoutHandler layoutHandler && layoutHandler.GetType() == typeof(LayoutHandler)
				&& LayoutHandler.PlatformViewFactory is null
				&& layoutHandler.UsesOnlyFrameworkMappings
				&& layoutHandler.PlatformView is { HasMovedToWindowListeners: false } nativeLayout
				&& nativeLayout.GetType() == typeof(LayoutView)
				&& (ReferenceEquals(nativeLayout, childPlatformView)
					|| (childPlatformView.GetType() == typeof(WrapperView)
						&& ReferenceEquals(layoutHandler.ContainerView, childPlatformView)
						&& childPlatformView.Subviews is [var wrappedLayout] && ReferenceEquals(nativeLayout, wrappedLayout))))
			{
				var subviews = nativeLayout.Subviews;
				int count = layout.Count;
				if (subviews.Length != count)
					return false;

				bool excludesChildren = excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(childPlatformView)
					|| (!ReferenceEquals(nativeLayout, childPlatformView) && !Platform.SemanticExtensions.IsAccessibleBranch(nativeLayout));
				HashSet<PlatformView>? unmatched = null;
				for (int i = 0; i < count; i++)
				{
					var item = layout[i];
					if (GetNativeRoot(item) is not { } nativeItem
						|| !ReferenceEquals(nativeItem.Superview, nativeLayout))
						return false;

					// When native order differs (for example due to ZIndex), still match each root only once.
					if (unmatched is null && !ReferenceEquals(subviews[i], nativeItem))
					{
						unmatched = new(ReferenceEqualityComparer.Instance);
						for (int j = i; j < count; j++)
							unmatched.Add(subviews[j]);
					}

					if ((unmatched is not null && !unmatched.Remove(nativeItem))
						|| !IsStockDecorativeCandidate(item, nativeItem, excludesChildren, depth + 1, ref pending))
						return false;
				}

				return true;
			}

			if (child is IContentView contentView
				&& child.Handler is ViewHandler contentHandler
				&& ((contentHandler.GetType() == typeof(ContentViewHandler) && ContentViewHandler.PlatformViewFactory is null)
					|| (contentHandler.GetType() == typeof(BorderHandler) && BorderHandler.PlatformViewFactory is null)
					|| (contentHandler.GetType() == typeof(RadioButtonHandler) && RadioButtonHandler.PlatformViewFactory is null))
				&& contentHandler.UsesOnlyFrameworkMappings
				&& contentHandler.PlatformView is Platform.ContentView nativeHost
				&& !nativeHost.HasMovedToWindowListeners
				&& (contentHandler is RadioButtonHandler
					? nativeHost.GetType() == typeof(Platform.SemanticSwitchContentView)
						&& (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(childPlatformView))
					: nativeHost.GetType() == typeof(Platform.ContentView))
				&& (ReferenceEquals(nativeHost, childPlatformView)
					|| (childPlatformView.GetType() == typeof(WrapperView)
						&& ReferenceEquals(contentHandler.ContainerView, childPlatformView)
						&& ReferenceEquals(nativeHost.Superview, childPlatformView)
						&& childPlatformView.Subviews.Length == 1)))
			{
				var content = contentView.PresentedContent;
				var subviews = nativeHost.Subviews;
				return content is null ? subviews.Length == 0
					: (subviews.Length == 1 && GetNativeRoot(content) is { } nativeContent
						&& ReferenceEquals(nativeContent.Superview, nativeHost)
						&& IsStockDecorativeCandidate(content, nativeContent,
							excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(childPlatformView)
								|| (!ReferenceEquals(nativeHost, childPlatformView) && !Platform.SemanticExtensions.IsAccessibleBranch(nativeHost)),
							depth + 1, ref pending));
			}

			if (child is IContentView legacyContent
				&& child.Handler is Platform.IStockDecorativeAccessibilityHandler stockAccessibilityHandler
				&& stockAccessibilityHandler.GetStockAccessibilityContentHost(childPlatformView) is { } legacyHost
				&& legacyHost is not Platform.MauiView { HasMovedToWindowListeners: true }
				&& (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(childPlatformView)))
			{
				var content = legacyContent.PresentedContent;
				return IsStockDecorativeContent(content, legacyHost, depth, ref pending)
					&& HasNoCustomWindowCallbacksInSubviews(legacyHost, depth,
						content is not null ? GetNativeRoot(content) : null);
			}

			return IsStockShape(child, childPlatformView)
				|| (childPlatformView.GetType() == typeof(WrapperView)
					&& child.Handler is ButtonHandler buttonHandler && buttonHandler.GetType() == typeof(ButtonHandler)
					&& ButtonHandler.PlatformViewFactory is null
					&& ReferenceEquals(buttonHandler.ContainerView, childPlatformView)
					&& buttonHandler.UsesOnlyFrameworkMappings
					&& (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(childPlatformView))
					&& childPlatformView.Subviews is [UIButton button]
					&& ReferenceEquals(buttonHandler.PlatformView, button)
					&& IsButtonNativeTreeWithoutWindowCallbacks(button))
				|| (child.Handler is ImageButtonHandler imageButtonHandler && imageButtonHandler.GetType() == typeof(ImageButtonHandler)
					&& ImageButtonHandler.PlatformViewFactory is null && imageButtonHandler.UsesOnlyFrameworkMappings
					&& imageButtonHandler.PlatformView is { } imageButton
					&& childPlatformView.GetType() == typeof(WrapperView)
					&& ReferenceEquals(imageButtonHandler.ContainerView, childPlatformView)
					&& childPlatformView.Subviews is [var wrappedImageButton] && ReferenceEquals(wrappedImageButton, imageButton)
					&& (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(childPlatformView))
					&& IsButtonNativeTreeWithoutWindowCallbacks(imageButton))
				|| (child.Handler is StepperHandler stepperHandler && stepperHandler.GetType() == typeof(StepperHandler)
					&& StepperHandler.PlatformViewFactory is null && stepperHandler.UsesOnlyFrameworkMappings
					&& stepperHandler.PlatformView is { } stepper && stepper.GetType() == typeof(UIStepper)
					&& IsDecorativeControlWithoutWindowCallbacks(stepperHandler, childPlatformView, stepper, excludedByParent, depth))
				|| (child.Handler is ImageHandler imageHandler && imageHandler.GetType() == typeof(ImageHandler)
					&& ImageHandler.PlatformViewFactory is null && imageHandler.UsesOnlyFrameworkMappings
					&& imageHandler.PlatformView is Platform.MauiImageView { HasMovedToWindowListeners: false } image
					&& image.GetType() == typeof(Platform.MauiImageView)
					&& !image.IsFirstResponder && HasNoCustomWindowCallbacksInSubviews(image, depth)
					&& (ReferenceEquals(image, childPlatformView)
						? excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(image)
							|| (child is Platform.IContentViewAccessibility { IsInAccessibleTree: false }
								&& !image.IsAccessibilityElement && image.Subviews.Length == 0)
						: childPlatformView.GetType() == typeof(WrapperView)
							&& ReferenceEquals(imageHandler.ContainerView, childPlatformView)
							&& childPlatformView.Subviews is [var wrappedImage] && ReferenceEquals(wrappedImage, image)
							&& (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(childPlatformView))))
				|| (child.Handler is LabelHandler labelHandler && labelHandler.GetType() == typeof(LabelHandler)
					&& LabelHandler.PlatformViewFactory is null && labelHandler.UsesOnlyFrameworkMappings
					&& labelHandler.PlatformView is { HasMovedToWindowListeners: false } label
					&& label.GetType() == typeof(Platform.MauiLabel)
					&& (ReferenceEquals(label, childPlatformView)
						? excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(childPlatformView)
							|| !childPlatformView.IsAccessibilityElement
						: childPlatformView.GetType() == typeof(WrapperView)
							&& ReferenceEquals(labelHandler.ContainerView, childPlatformView)
							&& (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(childPlatformView))
							&& childPlatformView.Subviews is [var wrappedLabel] && ReferenceEquals(wrappedLabel, label))
					&& HasNoCustomWindowCallbacksInSubviews(label, 0))
				|| (child.Handler is EntryHandler entryHandler && entryHandler.GetType() == typeof(EntryHandler)
					&& EntryHandler.PlatformViewFactory is null && entryHandler.UsesOnlyFrameworkMappings
					&& entryHandler.PlatformView is { HasMovedToWindowListeners: false } entry
					&& entry.GetType() == typeof(Platform.MauiTextField)
					&& IsDecorativeControlWithoutWindowCallbacks(entryHandler, childPlatformView, entry, excludedByParent, depth))
				|| (child.Handler is SearchBarHandler searchBarHandler && searchBarHandler.GetType() == typeof(SearchBarHandler)
					&& SearchBarHandler.PlatformViewFactory is null && searchBarHandler.UsesOnlyFrameworkMappings
					&& searchBarHandler.PlatformView is { } searchBar && searchBar.GetType() == typeof(Platform.MauiSearchBar)
					&& IsDecorativeControlWithoutWindowCallbacks(searchBarHandler, childPlatformView, searchBar, excludedByParent, depth))
				|| (child.Handler is PickerHandler pickerHandler && pickerHandler.GetType() == typeof(PickerHandler)
					&& PickerHandler.PlatformViewFactory is null && pickerHandler.UsesOnlyFrameworkMappings
					&& pickerHandler.PlatformView is { } picker && picker.GetType() == typeof(Platform.MauiPicker)
					&& IsDecorativeControlWithoutWindowCallbacks(pickerHandler, childPlatformView, picker, excludedByParent, depth))
				|| (child.Handler is DatePickerHandler datePickerHandler && datePickerHandler.GetType() == typeof(DatePickerHandler)
					&& DatePickerHandler.PlatformViewFactory is null && datePickerHandler.UsesOnlyFrameworkMappings
					&& datePickerHandler.PlatformView is { } datePicker && datePicker.GetType() == typeof(NativeDatePicker)
					&& IsDecorativeControlWithoutWindowCallbacks(datePickerHandler, childPlatformView, datePicker, excludedByParent, depth))
				|| (child.Handler is TimePickerHandler timePickerHandler && timePickerHandler.GetType() == typeof(TimePickerHandler)
					&& TimePickerHandler.PlatformViewFactory is null && timePickerHandler.UsesOnlyFrameworkMappings
					&& timePickerHandler.PlatformView is { } timePicker && timePicker.GetType() == typeof(NativeTimePicker)
					&& IsDecorativeControlWithoutWindowCallbacks(timePickerHandler, childPlatformView, timePicker, excludedByParent, depth))
				|| (child.Handler is EditorHandler editorHandler && editorHandler.GetType() == typeof(EditorHandler)
					&& EditorHandler.PlatformViewFactory is null && editorHandler.UsesOnlyFrameworkMappings
					&& editorHandler.PlatformView is { HasMovedToWindowListeners: false } editor
					&& editor.GetType() == typeof(Platform.MauiTextView)
					&& IsDecorativeControlWithoutWindowCallbacks(editorHandler, childPlatformView, editor, excludedByParent, depth))
				|| (child.Handler is SwitchHandler switchHandler && switchHandler.GetType() == typeof(SwitchHandler)
					&& SwitchHandler.PlatformViewFactory is null && switchHandler.UsesOnlyFrameworkMappings
					&& switchHandler.PlatformView is { } nativeSwitch
					&& childPlatformView.GetType() == typeof(WrapperView)
					&& ReferenceEquals(switchHandler.ContainerView, childPlatformView)
					&& childPlatformView.Subviews is [var wrappedSwitch] && ReferenceEquals(wrappedSwitch, nativeSwitch)
					&& (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(childPlatformView))
					&& IsSwitchNativeTreeWithoutWindowCallbacks(nativeSwitch, 0))
				|| (child.Handler is CheckBoxHandler checkBoxHandler && checkBoxHandler.GetType() == typeof(CheckBoxHandler)
					&& CheckBoxHandler.PlatformViewFactory is null && checkBoxHandler.UsesOnlyFrameworkMappings
					&& checkBoxHandler.PlatformView is { HasMovedToWindowListeners: false } checkBox
					&& checkBox.GetType() == typeof(Platform.MauiCheckBox)
					&& IsDecorativeControlWithoutWindowCallbacks(checkBoxHandler, childPlatformView, checkBox, excludedByParent, depth))
				|| (child.Handler is SliderHandler sliderHandler && sliderHandler.GetType() == typeof(SliderHandler)
					&& SliderHandler.PlatformViewFactory is null && sliderHandler.UsesOnlyFrameworkMappings
					&& sliderHandler.PlatformView is { } slider && slider.GetType() == typeof(UISlider)
					&& IsDecorativeControlWithoutWindowCallbacks(sliderHandler, childPlatformView, slider, excludedByParent, depth))
				|| (child.Handler is ProgressBarHandler progressHandler && progressHandler.GetType() == typeof(ProgressBarHandler)
					&& ProgressBarHandler.PlatformViewFactory is null && progressHandler.UsesOnlyFrameworkMappings
					&& progressHandler.PlatformView is { } progressView && progressView.GetType() == typeof(UIProgressView)
					&& IsDecorativeControlWithoutWindowCallbacks(progressHandler, childPlatformView, progressView, excludedByParent, depth))
				|| (child.Handler is ActivityIndicatorHandler activityIndicatorHandler
					&& activityIndicatorHandler.GetType() == typeof(ActivityIndicatorHandler)
					&& ActivityIndicatorHandler.PlatformViewFactory is null
					&& activityIndicatorHandler.UsesOnlyFrameworkMappings
					&& activityIndicatorHandler.PlatformView is { HasMovedToWindowListeners: false } indicator
					&& indicator.GetType() == typeof(Platform.MauiActivityIndicator)
					&& !indicator.IsFirstResponder && HasNoCustomWindowCallbacksInSubviews(indicator, depth)
					&& (ReferenceEquals(indicator, childPlatformView)
						|| (childPlatformView.GetType() == typeof(WrapperView)
							&& ReferenceEquals(activityIndicatorHandler.ContainerView, childPlatformView)
							&& ReferenceEquals(indicator.Superview, childPlatformView)
							&& childPlatformView.Subviews.Length == 1))
					&& (excludedByParent || (child.Visibility != Visibility.Visible || child.Opacity <= 0
						? !Platform.SemanticExtensions.IsAccessibleBranch(childPlatformView)
						: ReferenceEquals(indicator, childPlatformView) && indicator.AccessibilityElementsHidden)));
		}

		static bool IsStockDecorativeContent(IView? content, PlatformView nativeHost, int depth,
			ref Stack<(IView View, PlatformView Native, bool ExcludedByParent)>? pending) =>
			content is null
				|| (GetNativeRoot(content) is { } nativeContent
					&& ReferenceEquals(nativeContent.Superview, nativeHost)
					&& IsStockDecorativeCandidate(content, nativeContent, true, depth + 1, ref pending));

		static PlatformView? GetNativeRoot(IView view) =>
			view.Handler is IViewHandler handler
				? handler.ContainerView as PlatformView ?? handler.PlatformView as PlatformView
				: null;

		static bool IsStockShape(IView view, PlatformView nativeView) =>
			view.Handler is ShapeViewHandler { IsStockShapeHandler: true } handler
			&& ShapeViewHandler.PlatformViewFactory is null
			&& handler.UsesOnlyFrameworkMappings
			&& handler.PlatformView is { HasMovedToWindowListeners: false } platformView
			&& platformView.GetType() == typeof(Platform.MauiShapeView)
			&& platformView.Subviews.Length == 0
			&& (ReferenceEquals(platformView, nativeView)
				|| (nativeView.GetType() == typeof(WrapperView)
					&& ReferenceEquals(handler.ContainerView, nativeView)
					&& ReferenceEquals(platformView.Superview, nativeView)
					&& nativeView.Subviews.Length == 1));

		public void Update(int index, IView child)
		{
			var platformView = PlatformView ?? throw new InvalidOperationException($"{nameof(PlatformView)} should have been set by base class.");
			var layout = VirtualView ?? throw new InvalidOperationException($"{nameof(VirtualView)} should have been set by base class.");
			var context = MauiContext ?? throw new InvalidOperationException($"{nameof(MauiContext)} should have been set by base class.");

			// Replacement indices refer to the final order, not the partially attached native children.
			if (ReferenceEquals(_populatingLayout, layout))
			{
				_populationVersion++;
				return;
			}

			var existing = platformView.Subviews[index];
			var owner = layout.Handler;
			bool useContentHierarchy = RuntimeFeature.IsAccessibilityContentHierarchyEnabled;
			int callbackVersion = useContentHierarchy ? Platform.SemanticExtensions.HandlerLifecycleCallbackVersion : 0;
			int imageLoadVersion = useContentHierarchy ? ImageSourcePartExtensions.SourceLoadVersion : 0;
			int insertionVersion = _childInsertionVersion;
			bool probeRemoval = useContentHierarchy && GetType() == typeof(LayoutHandler)
				&& platformView.GetType() == typeof(LayoutView)
				&& IsReplacementDecoration(existing);
			bool removedDecoration = probeRemoval && !Platform.SemanticExtensions.ChildCanChangeContentRole(platformView, existing);
			if (!StillOwnsLayout(platformView, layout, context) || !ReferenceEquals(layout.Handler, owner))
				return;

			bool stillOwnsExisting = existing.Handle != IntPtr.Zero && ReferenceEquals(existing.Superview, platformView);
			// A provider can reparent or reinsert the old child while leaving the replacement pending.
			IView? retainedChild = null;
			if (!stillOwnsExisting || insertionVersion != _childInsertionVersion)
			{
				if (!layout.Contains(child))
					return;

				for (int i = 0; stillOwnsExisting && i < layout.Count; i++)
				{
					var candidate = layout[i];
					if (ReferenceEquals(GetNativeRoot(candidate), existing))
					{
						retainedChild = candidate;
						break;
					}
				}
			}

			if (stillOwnsExisting && retainedChild is null)
				existing.RemoveFromSuperview();
			if (!StillOwnsLayout(platformView, layout, context))
				return;

			var nativeChild = child.ToPlatform(context);
			if (!StillOwnsLayout(platformView, layout, context))
				return;

			var targetIndex = layout.GetLayoutHandlerIndex(child);
			if (targetIndex < 0)
				return;

			bool addsDecoration = stillOwnsExisting && retainedChild is null && removedDecoration && targetIndex == index
				&& (uint)index < (uint)layout.Count && ReferenceEquals(layout[index], child)
				&& nativeChild.Superview is null && IsReplacementDecoration(nativeChild, child);
			_childInsertionVersion++;
			platformView.InsertSubview(nativeChild, targetIndex);
			if (!StillOwnsLayout(platformView, layout, context))
				return;

			// The nested insertion ordered this child before the pending replacement was attached.
			if (retainedChild is not null && existing.Handle != IntPtr.Zero && ReferenceEquals(existing.Superview, platformView)
				&& ReferenceEquals(GetNativeRoot(retainedChild), existing))
			{
				int retainedIndex = layout.GetLayoutHandlerIndex(retainedChild);
				var subviews = platformView.Subviews;
				if ((uint)retainedIndex < (uint)subviews.Length && !ReferenceEquals(subviews[retainedIndex], existing))
				{
					platformView.InsertSubview(existing, retainedIndex);
					if (!StillOwnsLayout(platformView, layout, context))
						return;
				}
			}

			platformView.SetNeedsLayout();
			platformView.InvalidateAncestorsMeasures();
			if (!addsDecoration || callbackVersion != Platform.SemanticExtensions.HandlerLifecycleCallbackVersion
				|| imageLoadVersion != ImageSourcePartExtensions.SourceLoadVersion
				|| Platform.SemanticExtensions.ChildCanChangeContentRole(platformView, nativeChild))
				Platform.SemanticExtensions.RefreshAncestorContentRoles(platformView);
		}

		static bool IsReplacementDecoration(PlatformView view, IView? child = null)
		{
			// A stock compatibility renderer is both the old native root and its own handler.
			if (view is Platform.IStockDecorativeAccessibilityHandler stock && view is IViewHandler handler)
				return handler.VirtualView is { } owner && ReferenceEquals(owner.Handler, handler)
					&& (child is null || ReferenceEquals(child, owner))
					&& !view.IsFirstResponder
					&& stock.GetStockAccessibilityContentHost(view) is { IsFirstResponder: false } nativeHost
					&& view.Subviews is [var hosted] && ReferenceEquals(hosted, nativeHost)
					&& IsStockDecorativeCandidate(owner, view);

			return IsDecorativeNativeTreeWithoutWindowCallbacks(view, 0)
				&& (child is null || IsStockDecorativeCandidate(child, view));
		}

		static bool IsDecorativeNativeTreeWithoutWindowCallbacks(PlatformView view, int depth, bool excludedByParent = false)
		{
			var type = view.GetType();
			if (type == typeof(Platform.MauiShapeView))
				return !((Platform.MauiShapeView)view).HasMovedToWindowListeners && view.Subviews.Length == 0;

			// A stock label can be visible but excluded without hiding its branch.
			if (type == typeof(Platform.MauiLabel))
				return !((Platform.MauiLabel)view).HasMovedToWindowListeners
					&& (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(view)
						|| (!view.IsAccessibilityElement
							&& !Platform.SemanticExtensions.HasCustomAccessibilityProvider(view, checkElementRole: false)))
					&& view.Subviews.Length == 0;

			if (type == typeof(Platform.MauiTextField))
				return !((Platform.MauiTextField)view).HasMovedToWindowListeners
					&& !view.IsFirstResponder && (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(view))
					&& HasNoCustomWindowCallbacksInSubviews(view, depth);

			if (type == typeof(Platform.MauiTextView))
				return !((Platform.MauiTextView)view).HasMovedToWindowListeners
					&& !view.IsFirstResponder && (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(view))
					&& HasNoCustomWindowCallbacksInSubviews(view, depth);

			if (IsDecorativeControlCandidateType(type))
				return (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(view))
					&& IsControlWithoutWindowCallbacks(view, depth);

			if (view is Platform.MauiCheckBox checkBox)
				return (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(view))
					&& IsCheckBoxNativeTreeWithoutWindowCallbacks(checkBox, depth);

			if (IsStockScrollingContentHost(type))
				return (excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(view))
					&& IsScrollingContentHostWithoutWindowCallbacks(view, depth);

			if (type == typeof(Platform.MauiImageView))
				return ((Platform.MauiImageView)view).IsStockImageWithoutWindowActions && view.Subviews.Length == 0;

			if (depth == MaxDecorativeProbeDepth)
				return false;

			if (type == typeof(WrapperView) && view is WrapperView { HasMovedToWindowListeners: false } wrapper)
			{
				var wrappedSubviews = wrapper.Subviews;
				if (wrappedSubviews.Length != 1)
					return false;

				var wrapped = wrappedSubviews[0];
				bool excludesWrapped = excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(wrapper);
				if (IsDecorativeControlCandidateType(wrapped.GetType())
					&& excludesWrapped)
					return IsControlWithoutWindowCallbacks(wrapped, depth + 1);

				if (wrapped is UISwitch nativeSwitch && excludesWrapped)
					return IsSwitchNativeTreeWithoutWindowCallbacks(nativeSwitch, depth + 1);

				if (wrapped is Platform.MauiCheckBox wrappedCheckBox && excludesWrapped)
					return IsCheckBoxNativeTreeWithoutWindowCallbacks(wrappedCheckBox, depth + 1);

				if (IsStockScrollingContentHost(wrapped.GetType()))
					return !wrapper.IsFirstResponder
						&& IsDecorativeNativeTreeWithoutWindowCallbacks(wrapped, depth + 1, excludesWrapped);

				if (wrapper.Clip is not null)
					return IsDecorativeNativeTreeWithoutWindowCallbacks(wrapped, depth + 1, excludesWrapped);

				// ButtonHandler needs a wrapper even when it has no clip.
				return excludesWrapped
					&& (wrapped is UIButton button && IsButtonNativeTreeWithoutWindowCallbacks(button)
						|| wrapped.GetType() == typeof(Platform.MauiImageView)
							&& IsDecorativeNativeTreeWithoutWindowCallbacks(wrapped, depth + 1));
			}

			bool isRadioButton = type == typeof(Platform.SemanticSwitchContentView);
			if ((type != typeof(Platform.ContentView) && type != typeof(LayoutView) && !isRadioButton)
				|| ((Platform.MauiView)view).HasMovedToWindowListeners)
				return false;

			bool excludesChildren = excludedByParent
				|| (isRadioButton ? !Platform.SemanticExtensions.IsAccessibleBranch(view) : view.AccessibilityElementsHidden);
			if (isRadioButton && (!excludesChildren || view.IsFirstResponder))
				return false;
			if (!isRadioButton && excludesChildren && (view.IsAccessibilityElement
				|| Platform.SemanticExtensions.HasCustomAccessibilityProvider(view, checkElementRole: false)))
				return false;

			var children = view.Subviews;
			if (type != typeof(LayoutView) && children.Length > 1)
				return false;

			for (int i = 0; i < children.Length; i++)
			{
				if (!IsDecorativeNativeTreeWithoutWindowCallbacks(children[i], depth + 1, excludesChildren))
					return false;
			}

			return true;
		}

		static bool IsButtonNativeTreeWithoutWindowCallbacks(UIButton button)
		{
			if (button.GetType() != typeof(UIButton))
				return false;

			// A custom child could change another branch when it moves off-window.
			foreach (var child in button.Subviews)
			{
				var type = child.GetType();
				if (!(type == typeof(UILabel) && ReferenceEquals(child, button.TitleLabel)
					|| type == typeof(UIImageView) && ReferenceEquals(child, button.ImageView))
					|| child.Subviews.Length != 0)
					return false;
			}

			return true;
		}

		static bool IsSwitchNativeTreeWithoutWindowCallbacks(UISwitch view, int depth) =>
			view.GetType() == typeof(UISwitch) && !view.IsFirstResponder
			&& HasNoCustomWindowCallbacksInSubviews(view, depth);

		static bool IsCheckBoxNativeTreeWithoutWindowCallbacks(Platform.MauiCheckBox view, int depth) =>
			view.GetType() == typeof(Platform.MauiCheckBox) && !view.HasMovedToWindowListeners
			&& !view.IsFirstResponder && HasNoCustomWindowCallbacksInSubviews(view, depth);

		static bool IsDecorativeControlWithoutWindowCallbacks(IViewHandler handler, PlatformView root, PlatformView control,
			bool excludedByParent, int depth) =>
			(excludedByParent || !Platform.SemanticExtensions.IsAccessibleBranch(root))
			&& (ReferenceEquals(root, control)
				|| (root.GetType() == typeof(WrapperView) && ReferenceEquals(handler.ContainerView, root)
					&& root.Subviews is [var wrapped] && ReferenceEquals(wrapped, control)))
			&& IsControlWithoutWindowCallbacks(control, depth);

		static bool IsControlWithoutWindowCallbacks(PlatformView control, int depth) =>
			control is not Platform.NoCaretField { HasMovedToWindowListeners: true }
			&& control is not Platform.MauiActivityIndicator { HasMovedToWindowListeners: true }
			&& control is not Platform.MauiSearchBar { HasMovedToWindowListeners: true }
			&& !control.IsFirstResponder && HasNoCustomWindowCallbacksInSubviews(control, depth);

		static bool IsDecorativeControlCandidateType(Type type) =>
			type == typeof(UIProgressView) || type == typeof(UISlider)
			|| type == typeof(UIStepper)
			|| type == typeof(Platform.MauiPicker) || type == typeof(NativeDatePicker) || type == typeof(NativeTimePicker)
			|| type == typeof(Platform.MauiActivityIndicator) || type == typeof(Platform.MauiSearchBar);

		static bool IsStockScrollingContentHost(Type type) =>
			type == typeof(Platform.MauiScrollView) || type == typeof(Platform.MauiRefreshView);

		static bool IsScrollingContentHostWithoutWindowCallbacks(PlatformView view, int depth) =>
			!view.IsFirstResponder && view is not Platform.MauiScrollView { HasMovedToWindowListeners: true }
			&& view is not Platform.MauiView { HasMovedToWindowListeners: true }
			&& HasNoCustomWindowCallbacksInSubviews(view, depth, allowExcludedStockBranches: true);

		static bool HasNoCustomWindowCallbacksInSubviews(PlatformView view, int depth, PlatformView? checkedChild = null,
			bool allowExcludedStockBranches = false)
		{
			if (depth == MaxDecorativeProbeDepth)
				return false;

			// Text inputs can have UIKit-owned descendants and a MAUI placeholder label.
			foreach (var child in view.Subviews)
			{
				if (ReferenceEquals(child, checkedChild))
					continue;

				if (child.IsFirstResponder)
					return false;

				bool usesDefaultCallbacks = view is Platform.MauiTextView editor && child is Platform.MauiLabel label
					&& editor.IsPlaceholderLabel(label) ? !label.HasMovedToWindowListeners
					: Platform.SemanticExtensions.UsesDefaultWindowMoveCallbacks(child);
				if (usesDefaultCallbacks
					? !HasNoCustomWindowCallbacksInSubviews(child, depth + 1, allowExcludedStockBranches: allowExcludedStockBranches)
					: !allowExcludedStockBranches || !IsDecorativeNativeTreeWithoutWindowCallbacks(child, depth + 1, excludedByParent: true))
					return false;
			}

			return true;
		}

		public void UpdateZIndex(IView child)
		{
			_ = PlatformView ?? throw new InvalidOperationException($"{nameof(PlatformView)} should have been set by base class.");
			_ = VirtualView ?? throw new InvalidOperationException($"{nameof(VirtualView)} should have been set by base class.");
			_ = MauiContext ?? throw new InvalidOperationException($"{nameof(MauiContext)} should have been set by base class.");

			EnsureZIndexOrder(child);
		}

		protected override void DisconnectHandler(LayoutView platformView)
		{
			base.DisconnectHandler(platformView);
			platformView.ClearSubviews();
		}

		void EnsureZIndexOrder(IView child)
		{
			if (PlatformView.Subviews.Length == 0)
			{
				return;
			}

			PlatformView nativeChildView = child.ToPlatform(MauiContext!);
			var currentIndex = PlatformView.Subviews.IndexOf(nativeChildView);

			if (currentIndex == -1)
			{
				return;
			}

			var targetIndex = VirtualView.GetLayoutHandlerIndex(child);

			if (currentIndex != targetIndex)
			{
				PlatformView.Subviews.RemoveAt(currentIndex);
				PlatformView.InsertSubview(nativeChildView, targetIndex);
				PlatformView.InvalidateAncestorsMeasures();
			}
		}

		public static partial void MapBackground(ILayoutHandler handler, ILayout layout)
		{
			handler.PlatformView?.UpdateBackground(layout);
		}
	}
}
