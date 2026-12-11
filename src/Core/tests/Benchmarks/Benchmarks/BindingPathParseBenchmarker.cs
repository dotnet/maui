using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Benchmarks
{
	[MemoryDiagnoser]
	public class BindingPathParseBenchmarker
	{
		readonly Binding _binding = new Binding();

		[Benchmark]
		public object SimplePath() => new BindingExpression(_binding, "Name");

		[Benchmark]
		public object NestedPath() => new BindingExpression(_binding, "Customer.Address.Street");

		[Benchmark]
		public object IndexerPath() => new BindingExpression(_binding, "Items[2].Children[Key].Name");
	}
}
