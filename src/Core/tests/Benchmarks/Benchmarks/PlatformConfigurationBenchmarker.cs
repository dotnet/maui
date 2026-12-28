using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.PlatformConfiguration;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	[MemoryDiagnoser]
	public class PlatformConfigurationBenchmarker
	{
		Label _configuredLabel;

		[GlobalSetup]
		public void Setup()
		{
			_configuredLabel = new Label();
			_configuredLabel.On<Android>();
		}

		[Benchmark]
		public Label ConstructLabel() => new Label();

		[Benchmark]
		public Button ConstructButton() => new Button();

		[Benchmark]
		public TestCell ConstructCell() => new TestCell();

		[Benchmark]
		public IPlatformElementConfiguration<Android, Label> ConstructAndConfigureLabel() => new Label().On<Android>();

		[Benchmark]
		public IPlatformElementConfiguration<Android, Cell> ConstructAndConfigureCell() => new TestCell().On<Android>();

		[Benchmark]
		public IPlatformElementConfiguration<Android, Label> ReadExistingConfiguration() => _configuredLabel.On<Android>();

		public class TestCell : Cell
		{
		}
	}
}
