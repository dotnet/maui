#nullable disable
using System;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using UIKit;

namespace Microsoft.Maui.Controls
{
	public partial class Layout
	{
		LargeTitleScrollCoordinator _largeTitleScrollCoordinator;

		private protected override void OnHandlerChangingCore(HandlerChangingEventArgs args)
		{
			_largeTitleScrollCoordinator?.Reset();
			base.OnHandlerChangingCore(args);
		}

		private protected override void OnParentChangingCore(Element oldParent, Element newParent)
		{
			if (oldParent != newParent)
				_largeTitleScrollCoordinator?.Reset();
			base.OnParentChangingCore(oldParent, newParent);
		}

		private protected override void UpdateHandlerValue(string property, bool valueChanged)
		{
			if (!valueChanged && property == nameof(SafeAreaEdges) &&
				OperatingSystem.IsIOSVersionAtLeast(26) && !OperatingSystem.IsMacCatalyst())
			{
				var root = this;
				while (root.RealParent is Layout parent)
					root = parent;

				if (IsSetExplicitly(SafeAreaEdgesProperty))
				{
					// An explicit default can opt out even though the effective value did not change.
					if (root._largeTitleScrollCoordinator?.IncludesRegisteredLayout(this) == true)
					{
						valueChanged = true;
						if (root != this && root.Handler?.PlatformView is UIView rootView)
							rootView.SetNeedsLayout();
					}
				}
				else if (root.Parent is ContentPage page && IsPresentedPageContent(page, root) &&
					root.Handler?.PlatformView is UIView pageContentView)
				{
					// Clearing the default can opt back in, even without an existing registration.
					pageContentView.SetNeedsLayout();
				}
			}

			base.UpdateHandlerValue(property, valueChanged);
		}

		static bool IsPresentedPageContent(ContentPage page, Layout root)
		{
			var presented = ((IContentView)page).PresentedContent;
			if (presented == root)
				return true;

			if (presented is not Element templateRoot || page.Content != root ||
				root.RealParent is not ContentPresenter presenter || presenter.Content != root)
				return false;

			for (Element ancestor = presenter; ancestor is not null && ancestor != page; ancestor = ancestor.RealParent)
			{
				if (ancestor == templateRoot)
					return true;
			}

			return false;
		}

		Size ArrangeWithLargeTitleScroll(Rect bounds)
		{
			var previous = _largeTitleScrollCoordinator?.SuspendArrange() ?? default;
			try
			{
				PrepareLargeTitleScroll(bounds);
				var size = LayoutManager.ArrangeChildren(bounds);
				_largeTitleScrollCoordinator?.CompleteArrange(this);
				return size;
			}
			finally
			{
				_largeTitleScrollCoordinator?.RestoreArrange(previous);
			}
		}

		void PrepareLargeTitleScroll(Rect bounds)
		{
			IView scrollHost = null;
			var count = 0;
			var owner = LargeTitleScrollCoordinator.GetEligibleOwner(this, bounds);
			if (owner is not null)
				Collect(this, true, ref scrollHost, ref count);

			if (count != 1 || LargeTitleScrollCoordinator.GetSupportedScrollView(scrollHost) is not { } scrollView ||
				(owner.GetContentScrollView(NSDirectionalRectEdge.Top) is { } selected && selected != scrollView) ||
				LargeTitleScrollCoordinator.HasAppInsetOverride(_largeTitleScrollCoordinator, scrollView) ||
				(_largeTitleScrollCoordinator?.IsRegisteredHost(scrollHost as Element) != true &&
					HasAppOwnedListInset(scrollHost, scrollView)))
			{
				_largeTitleScrollCoordinator?.ResetRegistration();
				return;
			}

			(_largeTitleScrollCoordinator ??= new()).Prepare(this, bounds, scrollHost, owner);
		}

		static bool HasAppOwnedListInset(IView host, UIScrollView scrollView)
		{
#pragma warning disable CS0618 // Compatibility list controls remain supported.
			if (host is not ListView)
#pragma warning restore CS0618
				return false;

			var behavior = scrollView.ContentInsetAdjustmentBehavior;
			if (behavior == UIScrollViewContentInsetAdjustmentBehavior.Never)
				return false;

			var controller = (host.Handler as IPlatformViewHandler)?.ViewController;
			var alreadyContained = controller?.ParentViewController is not null;
			// Check the controller too: UIKit may not have calculated the adjusted inset before the first arrange.
			return (alreadyContained && controller.AdditionalSafeAreaInsets.Top != 0) ||
				((behavior is UIScrollViewContentInsetAdjustmentBehavior.Always or UIScrollViewContentInsetAdjustmentBehavior.ScrollableAxes ||
					(alreadyContained && behavior == UIScrollViewContentInsetAdjustmentBehavior.Automatic)) &&
					scrollView.AdjustedContentInset.Top != scrollView.ContentInset.Top);
		}

		internal void AdjustLargeTitleScrollBounds(IView child, ref Rect bounds) =>
			_largeTitleScrollCoordinator?.AdjustBounds(child, ref bounds);

		internal bool IsLargeTitleScrollHost(Element element) =>
			_largeTitleScrollCoordinator?.IsRegisteredHost(element) == true;

		// Layouts between the root and the scroller must have no other participating children,
		// because they are stretched under the bar. Opacity alone does not invalidate layout.
		static void Collect(IView view, bool isRoot, ref IView host, ref int count)
		{
			if (view.Visibility != Visibility.Visible)
				return;

			if (LargeTitleScrollCoordinator.IsLargeTitleScroller(view))
			{
				count++;
				host = view;
				if (!CanExtendUnderNavigationBar(view))
					count += 2;
			}
			else if (view is Layout layout)
			{
				var participants = 0;
				IView branch = null;
				var before = count;
				for (var i = 0; i < layout.Count; i++)
				{
					var child = layout[i];
					if (child.Visibility != Visibility.Collapsed)
					{
						participants++;
						branch = child;
					}

					Collect(child, false, ref host, ref count);
				}

				if (!isRoot && count != before &&
					(participants != 1 || layout is ISafeAreaView2 { HasExplicitSafeAreaEdges: true } ||
					 !CanExtendUnderNavigationBar(layout) || layout.Padding.Top != 0 || !FillsVerticalAllocation(layout, branch)))
					count += 2;
			}
		}

		static bool FillsVerticalAllocation(Layout layout, IView child)
		{
			// Only stretch wrappers whose layout manager passes the added height on to the branch.
			var managerType = layout.LayoutManager.GetType();
			if (layout is Grid grid && managerType == typeof(GridLayoutManager))
			{
				var rows = grid.RowDefinitions;
				if (rows.Count == 0)
					return true; // An implicit Grid row is star-sized.
				if (grid.GetRow(child) != 0 || grid.GetRowSpan(child) < rows.Count)
					return false;

				// A sole child spanning a star row does not contribute to any auto row's height.
				var hasStar = false;
				for (var i = 0; i < rows.Count; i++)
				{
					var height = rows[i].Height;
					if (height.IsAuto)
						continue;
					if (!height.IsStar || height.Value <= 0 || !double.IsFinite(height.Value))
						return false;
					hasStar = true;
				}

				return hasStar;
			}

			if (layout is AbsoluteLayout absolute && managerType == typeof(AbsoluteLayoutManager))
			{
				var bounds = absolute.GetLayoutBounds(child);
				var flags = absolute.GetLayoutFlags(child);
				return (flags & AbsoluteLayoutFlags.HeightProportional) != 0 && bounds.Height == 1 &&
					((flags & AbsoluteLayoutFlags.YProportional) != 0 || bounds.Y == 0);
			}

			return managerType == typeof(HorizontalStackLayoutManager) ||
				(managerType == typeof(StackLayoutManager) && layout is StackLayout { Orientation: StackOrientation.Horizontal });
		}

		static bool CanExtendUnderNavigationBar(IView view) =>
			view.Margin.Top == 0 && view.VerticalLayoutAlignment == Primitives.LayoutAlignment.Fill &&
			!Primitives.Dimension.IsExplicitSet(view.Height) && double.IsPositiveInfinity(view.MaximumHeight);

		/// <summary>
		/// Maps the abstract InputTransparent property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="layout">The associated <see cref="Layout"/> instance.</param>
		[Obsolete]
		public static void MapInputTransparent(LayoutHandler handler, Layout layout) { }

		/// <summary>
		/// Maps the abstract InputTransparent property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="layout">The associated <see cref="Layout"/> instance.</param>
		[Obsolete]
		public static void MapInputTransparent(ILayoutHandler handler, Layout layout) { }
	}
}
