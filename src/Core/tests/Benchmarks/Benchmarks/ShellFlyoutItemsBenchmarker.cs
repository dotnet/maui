using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	static class ShellFlyoutBenchmarkHelpers
	{
		public static ShellItem CreateItem(int i)
		{
			var item = new ShellItem { Route = "item" + i, Title = "Item " + i };
			var section = new ShellSection { Route = "section" + i };
			section.Items.Add(new ShellContent { Route = "content" + i });
			item.Items.Add(section);
			return item;
		}

		public static Shell CreateObservedShell(int n)
		{
			var shell = new Shell();
			for (int i = 0; i < n; i++)
				shell.Items.Add(CreateItem(i));
			_ = shell.FlyoutItems;
			return shell;
		}
	}

	/// <summary>Building a Shell with N flyout items added one by one.</summary>
	[MemoryDiagnoser]
	public class ShellFlyoutBuildBenchmarker
	{
		[Params(10, 100, 500)]
		public int N { get; set; }

		/// <summary>Typical XAML/C# construction: items are added before anything reads the flyout.</summary>
		[Benchmark]
		public object Build()
		{
			var shell = new Shell();
			for (int i = 0; i < N; i++)
				shell.Items.Add(ShellFlyoutBenchmarkHelpers.CreateItem(i));
			return shell.FlyoutItems;
		}

		/// <summary>Items added after the flyout has been read (e.g. at runtime with a handler attached).</summary>
		[Benchmark]
		public object BuildObserved()
		{
			var shell = new Shell();
			_ = shell.FlyoutItems;
			for (int i = 0; i < N; i++)
				shell.Items.Add(ShellFlyoutBenchmarkHelpers.CreateItem(i));
			return shell.FlyoutItems;
		}
	}

	/// <summary>
	/// A single structural change in an observed Shell with N flyout items. Each invocation makes exactly one
	/// change, alternating between the change and its inverse so the Shell stays at N or N + 1 items.
	/// </summary>
	[MemoryDiagnoser]
	public class ShellFlyoutChangeBenchmarker
	{
		[Params(10, 100, 500)]
		public int N { get; set; }

		Shell _shell;
		ShellItem _extra;
		bool _applied;

		[GlobalSetup]
		public void Setup()
		{
			_shell = ShellFlyoutBenchmarkHelpers.CreateObservedShell(N);
			_extra = ShellFlyoutBenchmarkHelpers.CreateItem(N);
			_applied = false;
		}

		[Benchmark]
		public void AddOrRemoveLast()
		{
			if (_applied = !_applied)
				_shell.Items.Add(_extra);
			else
				_shell.Items.Remove(_extra);
		}

		[Benchmark]
		public void InsertOrRemoveFirst()
		{
			if (_applied = !_applied)
				_shell.Items.Insert(0, _extra);
			else
				_shell.Items.Remove(_extra);
		}

		[Benchmark]
		public void ToggleVisibility()
		{
			_applied = !_applied;
			Shell.SetFlyoutItemIsVisible(_shell.Items[N / 2], !_applied);
		}
	}
}
