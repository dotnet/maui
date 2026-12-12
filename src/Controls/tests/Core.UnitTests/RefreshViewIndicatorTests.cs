using System;
using System.Collections.Generic;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class RefreshViewIndicatorTests : BaseTestFixture
	{
		[Fact]
		public void NoIndicatorIsCreatedByDefault()
		{
			var refreshView = new RefreshView { Content = new ScrollView() };

			Assert.Null(refreshView.IndicatorTemplate);
			Assert.Null(refreshView.IndicatorView);
			Assert.Null(refreshView.IndicatorContext);
			Assert.Single(refreshView.LogicalChildrenInternal);
		}

		[Fact]
		public void TemplateCreatesIndicatorBoundToContext()
		{
			var refreshView = new RefreshView { Content = new ScrollView() };

			refreshView.IndicatorTemplate = new DataTemplate(() => new Label());

			var indicator = Assert.IsType<Label>(refreshView.IndicatorView);
			Assert.NotNull(refreshView.IndicatorContext);
			Assert.Same(refreshView.IndicatorContext, indicator.BindingContext);
			Assert.Same(refreshView, indicator.Parent);
			Assert.Contains(indicator, refreshView.LogicalChildrenInternal);
		}

		[Fact]
		public void ClearingTemplateRemovesIndicator()
		{
			var refreshView = new RefreshView { Content = new ScrollView() };
			refreshView.IndicatorTemplate = new DataTemplate(() => new Label());
			var indicator = refreshView.IndicatorView;

			refreshView.IndicatorTemplate = null;

			Assert.Null(refreshView.IndicatorView);
			Assert.Null(indicator.Parent);
			Assert.DoesNotContain(indicator, refreshView.LogicalChildrenInternal);
			Assert.Single(refreshView.LogicalChildrenInternal);
		}

		[Fact]
		public void ReplacingTemplateReplacesIndicator()
		{
			var refreshView = new RefreshView();
			refreshView.IndicatorTemplate = new DataTemplate(() => new Label());
			var first = refreshView.IndicatorView;

			refreshView.IndicatorTemplate = new DataTemplate(() => new Button());

			Assert.IsType<Button>(refreshView.IndicatorView);
			Assert.Null(first.Parent);
			Assert.Single(refreshView.LogicalChildrenInternal);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void IndicatorIsNotFixedWhenRefreshViewIsFixed(bool fixBeforeTemplate)
		{
			var content = new ScrollView();
			var refreshView = new RefreshView { Content = content };
			if (fixBeforeTemplate)
				refreshView.ComputedConstraint = LayoutConstraint.Fixed;
			refreshView.IndicatorTemplate = new DataTemplate(() => new Label());
			if (!fixBeforeTemplate)
				refreshView.ComputedConstraint = LayoutConstraint.Fixed;

			Assert.Equal(LayoutConstraint.Fixed, content.ComputedConstraint);
			Assert.Equal(LayoutConstraint.None, refreshView.IndicatorView.ComputedConstraint);
		}

		[Fact]
		public void IndicatorSurvivesContentChange()
		{
			var refreshView = new RefreshView { Content = new ScrollView() };
			refreshView.IndicatorTemplate = new DataTemplate(() => new Label());
			var indicator = refreshView.IndicatorView;

			refreshView.Content = new CollectionView();

			Assert.Same(indicator, refreshView.IndicatorView);
			Assert.Contains(indicator, refreshView.LogicalChildrenInternal);
		}

		[Fact]
		public void IndicatorSurvivesControlTemplate()
		{
			var refreshView = new RefreshView { Content = new ScrollView() };
			refreshView.IndicatorTemplate = new DataTemplate(() => new Label());
			var indicator = refreshView.IndicatorView;

			refreshView.ControlTemplate = new ControlTemplate(() => new Grid { new ContentPresenter() });

			Assert.Contains(indicator, refreshView.LogicalChildrenInternal);
			Assert.Same(refreshView, indicator.Parent);
		}

		[Fact]
		public void ControlTemplateChangeKeepsPresentersInsideIndicator()
		{
			var refreshView = new RefreshView { ControlTemplate = new ControlTemplate(() => new Grid { new ContentPresenter() }) };
			var presented = new Label();
			refreshView.IndicatorTemplate = new DataTemplate(() => new Grid { new ContentPresenter { Content = presented } });
			var presenter = (ContentPresenter)((Grid)refreshView.IndicatorView).Children[0];

			refreshView.ControlTemplate = new ControlTemplate(() => new Grid { new ContentPresenter() });

			Assert.Same(presented, presenter.Content);
		}

		[Fact]
		public void ControlTemplateWithoutIndicatorRemovesAllPreviousChildren()
		{
			var refreshView = new RefreshView();
			var oldChild = new Label();
			refreshView.ControlTemplate = new ControlTemplate(() => oldChild);

			refreshView.ControlTemplate = new ControlTemplate(() => new Grid());

			Assert.DoesNotContain(oldChild, refreshView.LogicalChildrenInternal);
			Assert.Single(refreshView.LogicalChildrenInternal);
		}

		[Fact]
		public void IndicatorCanBindToRefreshViewBindingContext()
		{
			var refreshView = new RefreshView { BindingContext = new { Title = "Loading" } };
			refreshView.IndicatorTemplate = new DataTemplate(() =>
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, new Binding("BindingContext.Title", source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(RefreshView))));
				return label;
			});

			Assert.Equal("Loading", ((Label)refreshView.IndicatorView).Text);
		}

		[Theory]
		[InlineData(RefreshIndicatorState.Idle, 0.5, true, true, true, RefreshIndicatorState.Refreshing)]
		[InlineData(RefreshIndicatorState.Pulling, 0.5, false, false, true, RefreshIndicatorState.Idle)]
		[InlineData(RefreshIndicatorState.Idle, 0.0, false, true, true, RefreshIndicatorState.Idle)]
		[InlineData(RefreshIndicatorState.Idle, double.NaN, false, true, true, RefreshIndicatorState.Idle)]
		[InlineData(RefreshIndicatorState.Idle, 0.5, false, true, true, RefreshIndicatorState.Pulling)]
		[InlineData(RefreshIndicatorState.Pulling, 1.0, false, true, true, RefreshIndicatorState.Armed)]
		[InlineData(RefreshIndicatorState.Pulling, 1.5, false, true, false, RefreshIndicatorState.Pulling)]
		[InlineData(RefreshIndicatorState.Armed, 0.8, false, true, true, RefreshIndicatorState.Pulling)]
		[InlineData(RefreshIndicatorState.Refreshing, 1.0, false, true, true, RefreshIndicatorState.Completing)]
		[InlineData(RefreshIndicatorState.Completing, 0.2, false, true, true, RefreshIndicatorState.Completing)]
		[InlineData(RefreshIndicatorState.Completing, 0.2, false, false, true, RefreshIndicatorState.Idle)]
		public void StateMapping(RefreshIndicatorState previous, double progress, bool refreshing, bool active, bool supportsArmed, RefreshIndicatorState expected)
		{
			Assert.Equal(expected, RefreshIndicatorContext.GetState(previous, progress, refreshing, active, supportsArmed));
		}

		[Fact]
		public void ProgressIsClampedAndPinnedWhileRefreshing()
		{
			var context = CreateContext();

			context.Update(2.5, isRefreshing: false, isActive: true, supportsArmed: true);
			Assert.Equal(1d, context.Progress);

			context.Update(-1, isRefreshing: false, isActive: true, supportsArmed: true);
			Assert.Equal(0d, context.Progress);
			Assert.Equal(RefreshIndicatorState.Idle, context.State);

			context.Update(0.3, isRefreshing: true, isActive: true, supportsArmed: true);
			Assert.Equal(1d, context.Progress);
			Assert.Equal(RefreshIndicatorState.Refreshing, context.State);
		}

		[Fact]
		public void PropertyChangedOnlyRaisedForChanges()
		{
			var context = CreateContext();
			var changes = new List<string>();
			context.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

			context.Update(0.5, false, true, true);
			context.Update(0.5, false, true, true);
			context.Update(0.6, false, true, true);

			Assert.Equal(new[] { "State", "Progress", "Progress" }, changes);
		}

		[Fact]
		public void PullNotificationsDoNotAllocate()
		{
			var context = CreateContext();
			var notifications = 0;
			context.PropertyChanged += (_, _) => notifications++;

			// Alternate between Pulling and Armed so both properties change on every sample.
			UpdatePull(context, 1_000);
			notifications = 0;
			var before = GC.GetAllocatedBytesForCurrentThread();
			UpdatePull(context, 1_000);
			var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(2_000, notifications);
			Assert.Equal(0L, allocated);

			static void UpdatePull(RefreshIndicatorContext context, int count)
			{
				for (int i = 0; i < count; i++)
					context.Update(i % 2 == 0 ? 0.5 : 1, false, true, true);
			}
		}

		[Fact]
		public void PlatformUpdatesFlowToContextAndResetOnRemoval()
		{
			var refreshView = new RefreshView();
			refreshView.IndicatorTemplate = new DataTemplate(() => new Label());
			var context = refreshView.IndicatorContext;

			refreshView.OnPlatformIndicatorChanged(0.4, false, true, true);
			Assert.Equal(RefreshIndicatorState.Pulling, context.State);
			Assert.Equal(0.4, context.Progress);

			refreshView.IndicatorTemplate = null;
			Assert.Equal(RefreshIndicatorState.Idle, context.State);
			Assert.Equal(0d, context.Progress);
		}

		static RefreshIndicatorContext CreateContext()
		{
			var refreshView = new RefreshView { IndicatorTemplate = new DataTemplate(() => new Label()) };
			return refreshView.IndicatorContext;
		}
	}
}
