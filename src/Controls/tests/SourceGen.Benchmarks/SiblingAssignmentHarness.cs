using System.Diagnostics;
using System.Numerics;
using Microsoft.Maui.Controls.SourceGen;

namespace Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;

/// <summary>
/// Same-process, interleaved comparison of the pre-fix brute-force sibling assignment (copied
/// verbatim, plus a call counter) against <see cref="XamlNodeDiff.MinCostAssignment"/>.
/// Run with: dotnet run -c Release -- --sibling-assignment
/// </summary>
static class SiblingAssignmentHarness
{
	const int K = 8;

	public static void Run()
	{
		CheckEquivalence();

		Console.WriteLine();
		Console.WriteLine("Operation counts, 8 old vs n new siblings, every pair cost = 1");
		Console.WriteLine("| n | baseline recursive calls | candidate work bound (2·k·n selection + k²·2^k·k DP steps) |");
		Console.WriteLine("|---|---|---|");
		foreach (int n in new[] { 10, 12, 16, 100, 1_000, 10_000 })
		{
			var cost = Uniform(K, n);
			string baselineCalls;
			if (n <= 12)
			{
				s_calls = 0;
				BaselineMinCostAssignmentBruteForce(cost, K, n);
				baselineCalls = $"{s_calls:N0} (measured; formula {BaselineCallsFormula(n):N0})";
			}
			else
			{
				baselineCalls = $"{BaselineCallsFormula(n):N0} (formula Σ P(n,d), d=0..8)";
			}
			Console.WriteLine($"| {n:N0} | {baselineCalls} | {CandidateCostReads(n):N0} |");
		}

		Console.WriteLine();
		Console.WriteLine("Interleaved timing (contended host), median of 5 alternating rounds");
		Console.WriteLine("| n | baseline | candidate | ratio |");
		Console.WriteLine("|---|---|---|---|");
		foreach (int n in new[] { 10, 12, 14, 100, 1_000, 10_000 })
		{
			var cost = Uniform(K, n);
			bool runBaseline = n <= 14;
			var b = new List<double>();
			var c = new List<double>();
			for (int round = 0; round < 5; round++)
			{
				if (runBaseline)
					b.Add(Time(() => BaselineMinCostAssignmentBruteForce(cost, K, n), 1));
				int reps = 200;
				c.Add(Time(() => XamlNodeDiff.MinCostAssignment(cost, K, n), reps) );
			}
			double bm = runBaseline ? Median(b) : double.NaN;
			double cm = Median(c);
			Console.WriteLine(runBaseline
				? $"| {n:N0} | {Fmt(bm)} | {Fmt(cm)} | {bm / cm:N0}× |"
				: $"| {n:N0} | not run | {Fmt(cm)} | – |");
		}
	}

	static void CheckEquivalence()
	{
		var rng = new Random(1234);
		int trials = 0;
		for (int t = 0; t < 20_000; t++)
		{
			int k = rng.Next(1, K + 1);
			int m = rng.Next(k, Math.Min(k + 6, 13));
			int maxCost = rng.Next(1, 5);
			bool transpose = rng.Next(2) == 0;
			int rows = transpose ? m : k, cols = transpose ? k : m;
			var cost = new int[rows, cols];
			for (int r = 0; r < rows; r++)
				for (int c = 0; c < cols; c++)
					cost[r, c] = rng.Next(0, maxCost);
			var expected = BaselineMinCostAssignmentBruteForce(cost, rows, cols);
			var actual = XamlNodeDiff.MinCostAssignment(cost, rows, cols);
			if (!expected.SequenceEqual(actual))
				throw new InvalidOperationException($"Mismatch at trial {t}: {string.Join(",", expected)} vs {string.Join(",", actual)}");
			trials++;
		}
		Console.WriteLine($"Equivalence: {trials:N0} random matrices (k≤8, m≤12, many ties, both orientations) — identical assignments.");
	}

	static int[,] Uniform(int rows, int cols)
	{
		var cost = new int[rows, cols];
		for (int r = 0; r < rows; r++)
			for (int c = 0; c < cols; c++)
				cost[r, c] = 1;
		return cost;
	}

	static BigInteger BaselineCallsFormula(int n)
	{
		BigInteger total = 0, perm = 1;
		for (int d = 0; d <= K; d++)
		{
			total += perm;
			perm *= n - d;
		}
		return total;
	}

	// Candidate work: k·n cost reads for the top-k selection, plus at most k² candidates × 2^k masks × k primaries.
	static long CandidateCostReads(int n) => 2L * K * n + (long)Math.Min(n, K * K) * (1 << K) * K;

	static double Time(Action action, int reps)
	{
		var sw = Stopwatch.StartNew();
		for (int i = 0; i < reps; i++)
			action();
		return sw.Elapsed.TotalMilliseconds / reps;
	}

	static double Median(List<double> values)
	{
		values.Sort();
		return values[values.Count / 2];
	}

	static string Fmt(double ms) => ms >= 1000 ? $"{ms / 1000:N2} s" : ms >= 1 ? $"{ms:N2} ms" : $"{ms * 1000:N1} µs";

	static long s_calls;

	// Verbatim copy of XamlNodeDiff.MinCostAssignmentBruteForce / FindBestAssignment at 1e667c6845, plus s_calls++.
	static List<(int row, int col)> BaselineMinCostAssignmentBruteForce(int[,] cost, int rows, int cols)
	{
		int matchCount = Math.Min(rows, cols);
		var bestAssignment = new List<(int, int)>();
		int bestTotalCost = int.MaxValue;

		// Generate all matchCount-permutations from the larger set
		if (rows <= cols)
		{
			// Each old row picks a unique column
			var assignment = new int[matchCount];
			var usedCols = new bool[cols];
			FindBestAssignment(cost, assignment, usedCols, 0, matchCount, cols, 0, ref bestTotalCost, ref bestAssignment, true);
		}
		else
		{
			// Each new column picks a unique row
			var assignment = new int[matchCount];
			var usedRows = new bool[rows];
			FindBestAssignment(cost, assignment, usedRows, 0, matchCount, rows, 0, ref bestTotalCost, ref bestAssignment, false);
		}

		return bestAssignment;
	}

	static void FindBestAssignment(
		int[,] cost, int[] assignment, bool[] used,
		int depth, int matchCount, int maxIdx, int currentCost,
		ref int bestCost, ref List<(int, int)> bestAssignment, bool rowsArePrimary)
	{
		s_calls++;
		if (currentCost >= bestCost)
			return; // prune

		if (depth == matchCount)
		{
			bestCost = currentCost;
			bestAssignment = new List<(int, int)>(matchCount);
			for (int i = 0; i < matchCount; i++)
			{
				bestAssignment.Add(rowsArePrimary
					? (i, assignment[i])
					: (assignment[i], i));
			}
			return;
		}

		for (int idx = 0; idx < maxIdx; idx++)
		{
			if (used[idx])
				continue;
			assignment[depth] = idx;
			used[idx] = true;
			int pairCost = rowsArePrimary ? cost[depth, idx] : cost[idx, depth];
			FindBestAssignment(cost, assignment, used, depth + 1, matchCount, maxIdx, currentCost + pairCost, ref bestCost, ref bestAssignment, rowsArePrimary);
			used[idx] = false;
		}
	}
}
