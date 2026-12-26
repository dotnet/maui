
using System.Text.Json;

namespace Microsoft.Maui.IntegrationTests
{
	[Trait("Category", "Samples")]
	public class SampleTests : BaseBuildTest
	{
		public SampleTests(IntegrationTestFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

		public static IEnumerable<object[]> SampleTestMatrix
		{
			get
			{
				// Parse individual project files from `Microsoft.Maui.Samples.slnf` to generate a set of test cases
				var sampleSln = Path.Combine(TestEnvironment.GetMauiDirectory(), "eng", "Microsoft.Maui.Samples.slnf");
				var slnFile = JsonSerializer.Deserialize<SolutionFile>(File.ReadAllText(sampleSln));
				foreach (var projectFile in slnFile?.solution.projects ?? new List<string> { sampleSln })
				{
					foreach (var config in new[] { "Debug", "Release" })
					{
						yield return new object[] { projectFile, config };
					}
				}
			}
		}

		[Theory]
		[MemberData(nameof(SampleTestMatrix))]
		public void Build(string relativeProj, string config)
		{
			SetTestIdentifier(relativeProj, config);
			var projectFile = Path.GetFullPath(Path.Combine(TestEnvironment.GetMauiDirectory(), relativeProj));
			var binlog = Path.Combine(LogDirectory, Path.Combine("sample.binlog"));
			var sampleProps = new[]
			{
				// Select the samples' NuGet references instead of their in-tree project references.
				"UseWorkload=true",
				$"MauiVersion={MauiPackageVersion}",
				$"RestoreConfigFile={TestNuGetConfig}",
				// Surface warnings as build errors
				"TreatWarningsAsErrors=true",
				// Detailed trimmer warnings, if present
				"TrimmerSingleWarn=false",
			};
			Assert.True(DotnetInternal.Build(projectFile, config, properties: sampleProps, binlogPath: binlog, output: _output),
					$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");
		}

	}


	public class SolutionFile
	{
		public SolutionElement solution { get; set; } = new SolutionElement();
	}

	public class SolutionElement
	{
		public string path { get; set; } = "";
		public List<string> projects { get; set; } = new List<string>();
	}
}
