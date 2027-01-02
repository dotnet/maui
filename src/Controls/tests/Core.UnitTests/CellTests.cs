using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class CellTests : BaseTestFixture
	{
		readonly ITestOutputHelper _output;

		public CellTests(ITestOutputHelper output) => _output = output;

		internal class TestCell : Cell
		{
			public bool OnAppearingSent { get; set; }
			public bool OnDisappearingSent { get; set; }

			protected override void OnAppearing()
			{
				base.OnAppearing();
				OnAppearingSent = true;
			}

			protected override void OnDisappearing()
			{
				base.OnDisappearing();
				OnDisappearingSent = true;
			}
		}

		[Fact]
		public async Task RetainedContextActionsDoNotKeepCellAlive()
		{
			var reference = CreateCellReference(out var actions);

			Assert.False(await reference.WaitForCollect());
			GC.KeepAlive(actions);
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static WeakReference CreateCellReference(out System.Collections.Generic.IList<MenuItem> actions)
		{
			var cell = new TestCell();
			actions = cell.ContextActions;
			return new WeakReference(cell);
		}

		[Fact]
		public void ContextActionsStillUpdateLiveCellAfterCollection()
		{
			var cell = new TestCell { BindingContext = new object() };
			var actions = cell.ContextActions;
			GC.Collect();

			var item = new MenuItem();
			actions.Add(item);

			Assert.Same(cell, item.Parent);
			Assert.Same(cell.BindingContext, item.BindingContext);
		}

		[Fact]
		public void Selected()
		{
			var cell = new TestCell();

			bool tapped = false;
			cell.Tapped += (sender, args) => tapped = true;

			cell.OnTapped();
			Assert.True(tapped);
		}

		[Fact]
		public void AppearingEvent()
		{
			var cell = new TestCell();

			bool emitted = false;
			cell.Appearing += (sender, args) => emitted = true;

			cell.SendAppearing();
			Assert.True(emitted);
			Assert.True(cell.OnAppearingSent);
			Assert.False(cell.OnDisappearingSent);
		}

		[Fact]
		public void DisappearingEvent()
		{
			var cell = new TestCell();

			bool emitted = false;
			cell.Disappearing += (sender, args) => emitted = true;

			cell.SendDisappearing();
			Assert.True(emitted);
			Assert.False(cell.OnAppearingSent);
			Assert.True(cell.OnDisappearingSent);
		}

		[Fact]
		public void TestBindingContextPropagationOnImageCell()
		{
			var context = new object();
			var cell = new ImageCell();
			cell.BindingContext = context;
			var source = new FileImageSource();
			cell.ImageSource = source;
			Assert.Same(context, source.BindingContext);

			cell = new ImageCell();
			source = new FileImageSource();
			cell.ImageSource = source;
			cell.BindingContext = context;
			Assert.Same(context, source.BindingContext);
		}

		[Fact]
		public void HasContextActions()
		{
			bool changed = false;

			var cell = new TextCell();
			cell.PropertyChanged += (sender, args) =>
			{
				if (args.PropertyName == "HasContextActions")
					changed = true;
			};

			Assert.False(cell.HasContextActions);
			Assert.False(changed);

			var collection = cell.ContextActions;

			Assert.False(cell.HasContextActions);
			Assert.False(changed);

			collection.Add(new MenuItem());

			Assert.True(cell.HasContextActions);
			Assert.True(changed);
		}

		[Fact]
		public void MenuItemsGetBindingContext()
		{
			var cell = new TextCell
			{
				ContextActions = {
					new MenuItem ()
				}
			};

			object bc = new object();

			cell.BindingContext = bc;
			Assert.Same(cell.ContextActions[0].BindingContext, bc);

			cell = new TextCell { BindingContext = new object() };
			cell.ContextActions.Add(new MenuItem());

			Assert.Same(cell.ContextActions[0].BindingContext, cell.BindingContext);
		}

		[Fact]
		public void RenderHeightINPCFromParent()
		{
			var lv = new ListView();
			var cell = new TextCell();
			cell.Parent = lv;

			int changing = 0, changed = 0;
			cell.PropertyChanging += (sender, args) =>
			{
				if (args.PropertyName == "RenderHeight")
					changing++;
			};

			cell.PropertyChanged += (sender, args) =>
			{
				if (args.PropertyName == "RenderHeight")
					changed++;
			};

			lv.RowHeight = 5;

			Assert.Equal(5, cell.RenderHeight);

			Assert.Equal(1, changing);
			Assert.Equal(1, changed);
		}

		[Theory]
		[InlineData(100)]
		[InlineData(1000)]
		[InlineData(10000)]
		public void AttachingAndDetachingCellsDoesNotCopyParentInvocationList(int count)
		{
			MeasureCellParenting(count);
			var (attach, notify, detach) = MeasureCellParenting(count);

			_output.WriteLine($"Cells: {count}; attach: {attach.Bytes} B, {attach.Milliseconds:F3} ms; RowHeight: {notify.Bytes} B, {notify.Milliseconds:F3} ms; detach: {detach.Bytes} B, {detach.Milliseconds:F3} ms");
			Assert.True(attach.Bytes + detach.Bytes <= 1024L * count,
				$"{count} cells allocated {attach.Bytes + detach.Bytes} bytes when attaching and detaching.");
		}

		[Fact]
		public void ParentChangesPropagateToViewAndContextActions()
		{
			var label = new Label();
			var cell = new ViewCell { View = label };
			cell.ContextActions.Add(new MenuItem { Text = "Delete" });
			var parent = new ListView { FlowDirection = FlowDirection.RightToLeft };

			cell.Parent = parent;
			Assert.Equal(FlowDirection.RightToLeft, ((IFlowDirectionController)label).EffectiveFlowDirection.ToFlowDirection());

			parent.FlowDirection = FlowDirection.LeftToRight;
			Assert.Equal(FlowDirection.LeftToRight, ((IFlowDirectionController)label).EffectiveFlowDirection.ToFlowDirection());

			cell.Parent = new TableView { FlowDirection = FlowDirection.RightToLeft };
			Assert.Equal(FlowDirection.RightToLeft, ((IFlowDirectionController)label).EffectiveFlowDirection.ToFlowDirection());
		}

		[Fact]
		public void PropagatingParentChangesDoesNotAllocateVisualChildrenList()
		{
			IPropertyPropagationController cell = new TextCell { Parent = new ListView() };
			cell.PropagatePropertyChanged(null);

			var before = GC.GetAllocatedBytesForCurrentThread();
			for (var i = 0; i < 100; i++)
				cell.PropagatePropertyChanged(null);
			var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
		}

		[Fact]
		public void RowHeightNotificationsPreserveSubscriptionOrderWhenCellMovesDuringRaise()
		{
			var parent = new ListView { RowHeight = 20 };
			var newParent = new TableView { RowHeight = 30 };
			var cell = new TextCell();
			var calls = new List<string>();
			for (var i = 0; i < 16; i++)
				_ = new TextCell { Parent = parent };

			parent.PropertyChanging += (sender, args) =>
			{
				if (args.PropertyName != nameof(ListView.RowHeight))
					return;

				Assert.Same(parent, sender);
				calls.Add($"before {parent.RowHeight}");
				if (ReferenceEquals(cell.Parent, parent))
				{
					cell.Parent = newParent;
					newParent.RowHeight = 35;
				}
			};
			cell.Parent = parent;
			cell.PropertyChanging += (sender, args) =>
			{
				if (args.PropertyName == nameof(Cell.RenderHeight))
				{
					Assert.Same(cell, sender);
					calls.Add($"changing {cell.RenderHeight}");
				}
			};
			cell.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Cell.RenderHeight))
					calls.Add($"changed {cell.RenderHeight}");
			};
			parent.PropertyChanging += (_, args) =>
			{
				if (args.PropertyName == nameof(ListView.RowHeight))
					calls.Add("after");
			};

			parent.RowHeight = 40;
			Assert.Equal(new[] { "before 20", "changing 30", "changed 35", "changing 35", "after" }, calls);

			calls.Clear();
			parent.RowHeight = 60;
			newParent.RowHeight = 50;
			Assert.Equal(new[] { "before 40", "after", "changing 35", "changed 50" }, calls);
		}

		[Fact]
		public void DetachedCellIsNotRetainedByParentWithManyCells()
		{
			var parent = new ListView();
			for (var i = 0; i < 16; i++)
				_ = new TextCell { Parent = parent };

			var detached = AttachNotifyAndDetachCell(parent);
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
			Assert.False(detached.IsAlive);
			GC.KeepAlive(parent);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference AttachNotifyAndDetachCell(ListView parent)
		{
			var cell = new TextCell { Parent = parent };
			int changing = 0;
			cell.PropertyChanging += (_, args) =>
			{
				if (args.PropertyName == nameof(Cell.RenderHeight))
					changing++;
			};
			parent.RowHeight = 40;
			Assert.Equal(1, changing);
			cell.Parent = null;
			return new WeakReference(cell);
		}

		[Fact]
		public void ReparentedCellDoesNotRetainItsOldParent()
		{
			var cell = new TextCell();
			var oldParent = AttachAndMoveCell(cell, new TableView());
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
			Assert.False(oldParent.IsAlive);
			GC.KeepAlive(cell);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference AttachAndMoveCell(Cell cell, TableView newParent)
		{
			var oldParent = new ListView();
			cell.Parent = oldParent;
			cell.Parent = newParent;
			Assert.Same(newParent, cell.Parent);
			return new WeakReference(oldParent);
		}

		static ((long Bytes, double Milliseconds) Attach, (long Bytes, double Milliseconds) Notify, (long Bytes, double Milliseconds) Detach) MeasureCellParenting(int count)
		{
			var parent = new ListView();
			var cells = new Cell[count];
			for (var i = 0; i < cells.Length; i++)
				cells[i] = new TextCell();

			var attach = Measure(() =>
			{
				foreach (var cell in cells)
					cell.Parent = parent;
			});
			var notify = Measure(() => parent.RowHeight = 48);
			var detach = Measure(() =>
			{
				foreach (var cell in cells)
					cell.Parent = null;
			});
			return (attach, notify, detach);

			static (long, double) Measure(Action action)
			{
				var start = Stopwatch.GetTimestamp();
				var bytes = GC.GetAllocatedBytesForCurrentThread();
				action();
				return (GC.GetAllocatedBytesForCurrentThread() - bytes, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
			}
		}

		[Fact]
		public async Task ForceUpdateSizeCallsAreRateLimited()
		{
			var lv = new ListView { HasUnevenRows = true };
			var cell = new ViewCell { Parent = lv };

			int numberOfCalls = 0;
			cell.ForceUpdateSizeRequested += (object sender, System.EventArgs e) => { numberOfCalls++; };

			cell.ForceUpdateSize();
			cell.ForceUpdateSize();
			cell.ForceUpdateSize();
			cell.ForceUpdateSize();

			await System.Threading.Tasks.Task.Delay(TimeSpan.FromMilliseconds(150));

			Assert.Equal(1, numberOfCalls);
		}

		[Fact]
		public async Task ForceUpdateSizeWillNotBeCalledIfParentIsNotAListViewWithUnevenRows()
		{
			var lv = new ListView { HasUnevenRows = false };
			var cell = new ViewCell { Parent = lv };

			int numberOfCalls = 0;
			cell.ForceUpdateSizeRequested += (object sender, System.EventArgs e) => { numberOfCalls++; };

			cell.ForceUpdateSize();

			await System.Threading.Tasks.Task.Delay(TimeSpan.FromMilliseconds(16));

			Assert.Equal(0, numberOfCalls);
		}
	}
}
