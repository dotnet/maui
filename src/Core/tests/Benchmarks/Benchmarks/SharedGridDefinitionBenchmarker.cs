using System;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Handlers.Benchmarks;

/// <summary>
/// Measures creating grids that share long-lived row and column definitions (for example static definitions in C# markup)
/// against grids with their own definitions. Each shared definition's SizeChanged handlers live across iterations, so the
/// cost of subscribing reflects how many subscriptions of discarded grids the definitions still hold.
/// </summary>
[MemoryDiagnoser]
public class SharedGridDefinitionBenchmarker
{
	const int GridsPerInvocation = 100;

	RowDefinition _sharedRow;
	ColumnDefinition _sharedColumn;

	[GlobalSetup]
	public void Setup()
	{
		_sharedRow = new RowDefinition(GridLength.Auto);
		_sharedColumn = new ColumnDefinition(GridLength.Star);
	}

	[Benchmark(Baseline = true)]
	public void GridsWithOwnDefinitions()
	{
		for (int i = 0; i < GridsPerInvocation; i++)
		{
			_ = new Grid
			{
				RowDefinitions = { new RowDefinition(GridLength.Auto) },
				ColumnDefinitions = { new ColumnDefinition(GridLength.Star) },
			};
		}

		GC.Collect();
		GC.WaitForPendingFinalizers();
	}

	[Benchmark]
	public void GridsWithSharedDefinitions()
	{
		for (int i = 0; i < GridsPerInvocation; i++)
		{
			_ = new Grid
			{
				RowDefinitions = { _sharedRow },
				ColumnDefinitions = { _sharedColumn },
			};
		}

		// Let discarded grids be collected, as they would be between page navigations.
		GC.Collect();
		GC.WaitForPendingFinalizers();
	}
}
