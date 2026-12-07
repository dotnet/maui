using System;
using System.Collections.Generic;
using System.Linq;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	static class ShellFlyoutBenchmarkHelpers
	{
		// SHELL_FLYOUT_N=1000,10000 overrides the sizes, because building a 10k-item Shell is slow.
		public static IEnumerable<int> Sizes(params int[] defaults)
		{
			var env = Environment.GetEnvironmentVariable("SHELL_FLYOUT_N");
			return string.IsNullOrEmpty(env) ? defaults : env.Split(',').Select(int.Parse);
		}

		public static ShellItem CreateItem(int i)
		{
			var item = new ShellItem { Route = "item" + i, Title = "Item " + i };
			var section = new ShellSection { Route = "section" + i };
			section.Items.Add(new ShellContent { Route = "content" + i });
			item.Items.Add(section);
			return item;
		}

		// The baseline copy is driven by hand, once per mutation, which matches how the Shell
		// on main called ShellFlyoutItemsManager.CheckIfFlyoutItemsChanged (one call per mutation).
		// The Shell's own (candidate) manager stays unobserved in Baseline_* runs, so it only sets a flag.
		public static BaselineShellFlyoutItemsManager CreateBaseline(Shell shell)
		{
			var baseline = new BaselineShellFlyoutItemsManager(shell);
			_ = baseline.FlyoutItems;
			return baseline;
		}
	}

	/// <summary>
	/// Building a Shell with N flyout items added one by one. On main, every Add regenerated the grouping and
	/// synced it into the FlyoutItems collection with List.Contains/IndexOf (O(N^2) per Add, O(N^3) overall).
	/// </summary>
	[MemoryDiagnoser]
	public class ShellFlyoutBuildBenchmarker
	{
		[ParamsSource(nameof(Sizes))]
		public int N { get; set; }

		public static IEnumerable<int> Sizes => ShellFlyoutBenchmarkHelpers.Sizes(10, 100, 1000);

		[Benchmark(Baseline = true)]
		public object Baseline_Build()
		{
			var shell = new Shell();
			var baseline = ShellFlyoutBenchmarkHelpers.CreateBaseline(shell);
			for (int i = 0; i < N; i++)
			{
				shell.Items.Add(ShellFlyoutBenchmarkHelpers.CreateItem(i));
				baseline.CheckIfFlyoutItemsChanged();
			}
			return baseline.FlyoutItems;
		}

		/// <summary>Typical XAML/C# construction: items are added before anything reads the flyout.</summary>
		[Benchmark]
		public object Candidate_Build()
		{
			var shell = new Shell();
			for (int i = 0; i < N; i++)
				shell.Items.Add(ShellFlyoutBenchmarkHelpers.CreateItem(i));
			return shell.FlyoutItems;
		}

		/// <summary>Items added after the flyout is observed (e.g. at runtime with a handler attached).</summary>
		[Benchmark]
		public object Candidate_BuildObserved()
		{
			var shell = new Shell();
			_ = shell.FlyoutItems;
			for (int i = 0; i < N; i++)
				shell.Items.Add(ShellFlyoutBenchmarkHelpers.CreateItem(i));
			return shell.FlyoutItems;
		}
	}

	/// <summary>A single structural change in an observed Shell that already has N flyout items.</summary>
	[MemoryDiagnoser]
	public class ShellFlyoutChangeBenchmarker
	{
		[ParamsSource(nameof(Sizes))]
		public int N { get; set; }

		public static IEnumerable<int> Sizes => ShellFlyoutBenchmarkHelpers.Sizes(10, 100, 1000, 10000);

		Shell _baselineShell;
		BaselineShellFlyoutItemsManager _baseline;
		Shell _candidateShell;
		Shell _unobservedShell;
		ShellItem _baselineExtra;
		ShellItem _candidateExtra;
		ShellItem _unobservedExtra;

		[GlobalSetup]
		public void Setup()
		{
			_baselineShell = new Shell();
			for (int i = 0; i < N; i++)
				_baselineShell.Items.Add(ShellFlyoutBenchmarkHelpers.CreateItem(i));
			_baseline = ShellFlyoutBenchmarkHelpers.CreateBaseline(_baselineShell);
			_baseline.CheckIfFlyoutItemsChanged();

			_candidateShell = new Shell();
			for (int i = 0; i < N; i++)
				_candidateShell.Items.Add(ShellFlyoutBenchmarkHelpers.CreateItem(i));
			_ = _candidateShell.FlyoutItems;

			// Never observed, so its flyout manager only sets a dirty flag: measures the Shell mutation itself.
			_unobservedShell = new Shell();
			for (int i = 0; i < N; i++)
				_unobservedShell.Items.Add(ShellFlyoutBenchmarkHelpers.CreateItem(i));

			_baselineExtra = ShellFlyoutBenchmarkHelpers.CreateItem(N);
			_candidateExtra = ShellFlyoutBenchmarkHelpers.CreateItem(N);
			_unobservedExtra = ShellFlyoutBenchmarkHelpers.CreateItem(N);
		}

		[Benchmark(Baseline = true)]
		public void Baseline_AddRemoveLast()
		{
			_baselineShell.Items.Add(_baselineExtra);
			_baseline.CheckIfFlyoutItemsChanged();
			_baselineShell.Items.Remove(_baselineExtra);
			_baseline.CheckIfFlyoutItemsChanged();
		}

		[Benchmark]
		public void Candidate_AddRemoveLast()
		{
			_candidateShell.Items.Add(_candidateExtra);
			_candidateShell.Items.Remove(_candidateExtra);
		}

		[Benchmark]
		public void Baseline_InsertRemoveFirst()
		{
			_baselineShell.Items.Insert(0, _baselineExtra);
			_baseline.CheckIfFlyoutItemsChanged();
			_baselineShell.Items.Remove(_baselineExtra);
			_baseline.CheckIfFlyoutItemsChanged();
		}

		[Benchmark]
		public void Candidate_InsertRemoveFirst()
		{
			_candidateShell.Items.Insert(0, _candidateExtra);
			_candidateShell.Items.Remove(_candidateExtra);
		}

		[Benchmark]
		public void Baseline_ToggleVisibility()
		{
			var item = _baselineShell.Items[N / 2];
			Shell.SetFlyoutItemIsVisible(item, false);
			_baseline.CheckIfFlyoutItemsChanged();
			Shell.SetFlyoutItemIsVisible(item, true);
			_baseline.CheckIfFlyoutItemsChanged();
		}

		[Benchmark]
		public void Candidate_ToggleVisibility()
		{
			var item = _candidateShell.Items[N / 2];
			Shell.SetFlyoutItemIsVisible(item, false);
			Shell.SetFlyoutItemIsVisible(item, true);
		}

		[Benchmark]
		public void MutationOnly_AddRemoveLast()
		{
			_unobservedShell.Items.Add(_unobservedExtra);
			_unobservedShell.Items.Remove(_unobservedExtra);
		}

		[Benchmark]
		public void MutationOnly_InsertRemoveFirst()
		{
			_unobservedShell.Items.Insert(0, _unobservedExtra);
			_unobservedShell.Items.Remove(_unobservedExtra);
		}

		[Benchmark]
		public void MutationOnly_ToggleVisibility()
		{
			var item = _unobservedShell.Items[N / 2];
			Shell.SetFlyoutItemIsVisible(item, false);
			Shell.SetFlyoutItemIsVisible(item, true);
		}
	}
}
