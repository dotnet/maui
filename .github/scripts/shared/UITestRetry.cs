using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using System.Text.RegularExpressions;

public static class UITestRetry
{
	public static void RunSetup(Action setup, bool retry, Action<Exception> onRetry)
	{
		var maxAttempts = retry ? 5 : 1;
		for (var attempt = 0; ; attempt++)
		{
			try
			{
				setup();
				return;
			}
			catch (Exception ex)
			{
				if (attempt + 1 >= maxAttempts)
					throw;
				onRetry(ex);
				System.Threading.Thread.Sleep(TimeSpan.FromSeconds((attempt + 1) * (attempt + 1)));
			}
		}
	}

	public static string GetFilter(string originalFilter, IEnumerable<XDocument> reports)
	{
		// Only narrow the pipeline's ORed category groups, not arbitrary user filters.
		if (string.IsNullOrEmpty(originalFilter) ||
			!Regex.IsMatch(originalFilter, @"^TestCategory=[A-Za-z0-9_]+(\|TestCategory=[A-Za-z0-9_]+)*$"))
			throw new InvalidOperationException("The original filter is not an exact category group.");

		var categories = originalFilter.Split('|').Select(term => term.Substring("TestCategory=".Length)).ToArray();
		var originalCategoryFilter = "(" + string.Join(" or ", categories.Select(category => $"cat == {QuoteFilterValue(category)}")) + ")";
		var filters = new HashSet<string>(StringComparer.Ordinal);
		var reportList = reports.ToList();
		var reportCount = 0;
		foreach (var report in reportList)
		{
			reportCount++;
			var run = report.Root;
			var cases = run?.Descendants("test-case").ToList();
			if (run?.Name != "test-run" || (string)run.Attribute("result") != "Failed" ||
				(string)run.Attribute("label") == "Cancelled" || run.Element("failure") != null || cases.Count == 0 ||
				(int?)run.Attribute("total") != cases.Count ||
				cases.Any(test => (string)test.Attribute("label") == "Cancelled") ||
				cases.Any(test => !new[] { "Passed", "Failed", "Skipped", "Inconclusive", "Warning" }.Contains((string)test.Attribute("result"))))
				throw new InvalidOperationException("NUnit did not produce a complete failed test run.");

			var failures = run.Descendants().Where(node =>
				(string)node.Attribute("result") == "Failed" &&
				(node.Name == "test-case" || (node.Name == "test-suite" && (string)node.Attribute("site") != "Child"))).ToList();
			if (failures.Count == 0)
				throw new InvalidOperationException("No failed tests or fixtures were found.");

			foreach (var failure in failures)
			{
				// Feature-matrix fixtures use ordered tests for navigation and shared state.
				var fixture = failure.AncestorsAndSelf("test-suite")
					.FirstOrDefault(suite => (string)suite.Attribute("type") == "TestFixture");
				var fixtureClass = (string)fixture?.Attribute("classname");
				if (fixture != null && string.IsNullOrWhiteSpace(fixtureClass))
					throw new InvalidOperationException("A failed fixture is missing its NUnit classname.");
				var featureMatrix = fixtureClass?.EndsWith("FeatureTests", StringComparison.Ordinal) == true;
				var categoryNodes = featureMatrix ? fixture.DescendantsAndSelf().Concat(fixture.Ancestors()) : failure.AncestorsAndSelf();
				var matches = categoryNodes
					.Elements("properties").Elements("property")
					.Where(property => (string)property.Attribute("name") == "Category")
					.Select(property => (string)property.Attribute("value"))
					.Intersect(categories, StringComparer.OrdinalIgnoreCase).ToList();
				if (matches.Count == 0)
					throw new InvalidOperationException("A failure could not be mapped to the original category group.");

				if (featureMatrix)
				{
					var fixtureName = (string)fixture.Attribute("fullname");
					if (string.IsNullOrWhiteSpace(fixtureName) ||
						reportList.SelectMany(item => item.Descendants("test-suite"))
							.Count(suite => (string)suite.Attribute("type") == "TestFixture" &&
								(string)suite.Attribute("fullname") == fixtureName) != 1)
						throw new InvalidOperationException("A feature-matrix fixture does not have a unique NUnit fullname.");
					filters.Add($"({originalCategoryFilter} and test == {QuoteFilterValue(fixtureName)})");
					continue;
				}

				var categoryFilter = "(" + string.Join(" or ", matches.Select(category => $"cat == {QuoteFilterValue(category)}")) + ")";
				if (failure.Name == "test-case")
				{
					var fullName = (string)failure.Attribute("fullname");
					if (string.IsNullOrWhiteSpace(fullName) ||
						reportList.SelectMany(item => item.Descendants("test-case"))
							.Count(test => (string)test.Attribute("fullname") == fullName) != 1)
						throw new InvalidOperationException("A failed test does not have a unique NUnit fullname.");
					filters.Add($"({categoryFilter} and test == {QuoteFilterValue(fullName)})");
				}
				else
				{
					// A fixture error needs category recovery, not just its failed child tests.
					filters.Add(categoryFilter);
				}
			}
		}

		if (reportCount == 0)
			throw new InvalidOperationException("No NUnit result files were found.");

		return string.Join(" or ", filters);
	}

	static string QuoteFilterValue(string value)
	{
		return "'" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal) + "'";
	}

	public static XDocument CreateRunSettings(string filter, string testOutputXml = null, string settingsFile = null)
	{
		var settings = settingsFile == null ? new XDocument(new XElement("RunSettings")) : XDocument.Load(settingsFile);
		if (settings.Root?.Name != "RunSettings")
			throw new InvalidOperationException("The runsettings file is missing RunSettings.");
		var nunit = settings.Root.Element("NUnit");
		if (nunit == null)
		{
			nunit = new XElement("NUnit");
			settings.Root.Add(nunit);
		}
		if (filter != null)
			nunit.SetElementValue("Where", filter);
		if (testOutputXml != null)
			nunit.SetElementValue("TestOutputXml", System.IO.Path.GetFullPath(testOutputXml));
		return settings;
	}

	public static bool ApplyNUnitFailures(XDocument trx, IEnumerable<XDocument> reports)
	{
		var runs = reports.Select(report => report.Root).ToList();
		if (runs.Any(run => run?.Name != "test-run"))
			throw new InvalidOperationException("NUnit XML is missing a test-run.");

		var failedRuns = runs.Where(run => (string)run.Attribute("result") == "Failed").ToList();
		if (failedRuns.Count == 0)
			return false;

		XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
		var summary = trx.Root.Element(ns + "ResultSummary");
		if (summary == null)
			throw new InvalidOperationException("TRX is missing ResultSummary.");

		foreach (var run in failedRuns)
			AddNUnitRunError(summary, run);
		return true;
	}

	public static void PreserveAttachments(XDocument trx, string resultsDirectory, string archiveDirectory,
		IEnumerable<string> allowedAttachmentRoots = null)
	{
		ValidateArchiveDestination(archiveDirectory, resultsDirectory);
		XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
		var comparison = System.IO.Path.DirectorySeparatorChar == '\\' ?
			StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
		var roots = (allowedAttachmentRoots ?? Array.Empty<string>()).Concat(new[] { resultsDirectory })
			.Select(root => System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(root))).ToArray();
		if (roots.Any(root => string.Equals(root, System.IO.Path.GetPathRoot(root), comparison)))
			throw new System.IO.InvalidDataException("A filesystem root cannot be used as an attachment source root.");
		var deployment = (string)trx.Root.Element(ns + "TestSettings")?.Element(ns + "Deployment")?.Attribute("runDeploymentRoot");
		var index = 0;
		foreach (var attachment in trx.Descendants(ns + "ResultFile"))
		{
			var path = (string)attachment.Attribute("path");
			if (string.IsNullOrEmpty(path))
				throw new InvalidOperationException("TRX attachment is missing its path.");
			var result = attachment.Ancestors(ns + "UnitTestResult").FirstOrDefault();
			var relativeDirectory = (string)result?.Attribute("relativeResultsDirectory") ?? "";
			var candidates = System.IO.Path.IsPathRooted(path) ? new[] { path } : new[]
			{
				System.IO.Path.Combine(resultsDirectory, deployment ?? "", "In", relativeDirectory, path),
				System.IO.Path.Combine(resultsDirectory, deployment ?? "", relativeDirectory, path),
				System.IO.Path.Combine(resultsDirectory, path)
			};
			string source = null;
			foreach (var candidate in candidates)
			{
				var fullPath = System.IO.Path.GetFullPath(candidate);
				var root = roots.FirstOrDefault(allowedRoot =>
				{
					var relative = System.IO.Path.GetRelativePath(allowedRoot, fullPath);
					return !System.IO.Path.IsPathRooted(relative) && relative != ".." &&
						!relative.StartsWith(".." + System.IO.Path.DirectorySeparatorChar, comparison);
				});
				if (root == null)
					throw new System.IO.InvalidDataException("TRX attachment source is outside the configured attachment roots.");
				for (var current = fullPath; current != null; current = System.IO.Path.GetDirectoryName(current))
				{
					if ((System.IO.File.Exists(current) || System.IO.Directory.Exists(current)) &&
						(System.IO.File.GetAttributes(current) & System.IO.FileAttributes.ReparsePoint) != 0)
						throw new System.IO.InvalidDataException("TRX attachment sources cannot traverse symbolic links or junctions.");
					if (string.Equals(current, root, comparison))
						break;
				}
				if (source == null && System.IO.File.Exists(fullPath))
					source = fullPath;
			}
			if (source == null)
				throw new System.IO.FileNotFoundException("TRX attachment could not be preserved.", path);
			// MTP reports absolute original paths, which the next attempt may overwrite.
			var destination = System.IO.Path.GetFullPath(System.IO.Path.Combine(archiveDirectory,
				(index++).ToString(System.Globalization.CultureInfo.InvariantCulture), System.IO.Path.GetFileName(source)));
			ValidateArchiveDestination(destination, resultsDirectory);
			System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(destination));
			ValidateArchiveDestination(destination, resultsDirectory);
			System.IO.File.Copy(source, destination);
			attachment.SetAttributeValue("path", destination);
		}
	}

	public static void ValidateArchiveDestination(string destination, string resultsDirectory)
	{
		destination = System.IO.Path.GetFullPath(destination);
		var comparison = System.IO.Path.DirectorySeparatorChar == '\\' ?
			StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
		var root = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(resultsDirectory));
		var relative = System.IO.Path.GetRelativePath(root, destination);
		if (System.IO.Path.IsPathRooted(relative) || relative == ".." ||
			relative.StartsWith(".." + System.IO.Path.DirectorySeparatorChar, comparison))
			throw new System.IO.InvalidDataException("TRX attachment destination is outside the result archive.");
		for (var current = destination; current != null; current = System.IO.Path.GetDirectoryName(current))
		{
			if ((System.IO.File.Exists(current) || System.IO.Directory.Exists(current)) &&
				(System.IO.File.GetAttributes(current) & System.IO.FileAttributes.ReparsePoint) != 0)
				throw new System.IO.InvalidDataException("TRX attachment destinations cannot traverse symbolic links or junctions.");
			if (string.Equals(current, root, comparison))
				break;
		}
	}

	static void AddNUnitRunError(XElement summary, XElement failure)
	{
		XNamespace ns = summary.Name.Namespace;
		summary.SetAttributeValue("outcome", "Failed");
		var runInfos = summary.Element(ns + "RunInfos");
		if (runInfos == null)
		{
			runInfos = new XElement(ns + "RunInfos");
			summary.Add(runInfos);
		}

		var messages = failure.Descendants("failure").Elements("message").Select(message => message.Value);
		runInfos.Add(new XElement(ns + "RunInfo",
			new XAttribute("computerName", Environment.MachineName),
			new XAttribute("outcome", "Error"),
			new XAttribute("timestamp", DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture)),
			new XElement(ns + "Text", "NUnit reported failed tests or fixtures. " + string.Join(Environment.NewLine, messages))));
	}

	static string GetAssemblyFullName(XElement test)
	{
		return (string)test.AncestorsAndSelf("test-suite")
			.FirstOrDefault(suite => (string)suite.Attribute("type") == "Assembly")?.Attribute("fullname");
	}

	static bool IsPreservedIgnore(XElement original, XElement retry)
	{
		if (original.Name != "test-case" || retry.Name != "test-case" ||
			(string)original.Attribute("runstate") != "Ignored" ||
			(string)retry.Attribute("runstate") != "Ignored" ||
			(string)retry.Attribute("result") != "Skipped" ||
			(string)retry.Attribute("label") != "Ignored")
			return false;

		var originalReason = original.Elements("properties").Elements("property")
			.Where(property => (string)property.Attribute("name") == "_SKIPREASON")
			.Select(property => (string)property.Attribute("value")).SingleOrDefault();
		var retryReason = retry.Elements("properties").Elements("property")
			.Where(property => (string)property.Attribute("name") == "_SKIPREASON")
			.Select(property => (string)property.Attribute("value")).SingleOrDefault();
		return !string.IsNullOrEmpty(originalReason) && originalReason == retryReason &&
			originalReason == (string)retry.Element("reason")?.Element("message");
	}

	// A parent error from OneTimeSetUp means the test body never ran; a later OneTimeTearDown error can move the fixture site to TearDown.
	static bool NeverRan(XElement original)
	{
		if (original.Name != "test-case" ||
			(string)original.Attribute("site") != "Parent" ||
			(string)original.Attribute("label") != "Error")
			return false;

		var fixture = original.Ancestors("test-suite").FirstOrDefault(parent => (string)parent.Attribute("type") == "TestFixture");
		if (fixture == null || (string)fixture.Attribute("result") != "Failed")
			return false;

		return (string)fixture.Attribute("site") == "SetUp" ||
			((string)original.Element("failure")?.Element("message"))?.StartsWith("OneTimeSetUp:", StringComparison.Ordinal) == true;
	}

	static bool IsRuntimeIgnore(XElement original, XElement retry)
	{
		return original.Name == "test-case" && retry.Name == "test-case" &&
			(string)original.Attribute("runstate") == "Runnable" &&
			(string)retry.Attribute("runstate") == "Runnable" &&
			(string)retry.Attribute("result") == "Skipped" &&
			(string)retry.Attribute("label") == "Ignored" &&
			!string.IsNullOrWhiteSpace((string)retry.Element("reason")?.Element("message"));
	}

	static bool IsRecoveredIgnore(XElement original, XElement retry)
	{
		return NeverRan(original) && (IsPreservedIgnore(original, retry) || IsRuntimeIgnore(original, retry));
	}

	static bool FailureCompletedSuccessfully(XElement failure, IEnumerable<XDocument> retryReports)
	{
		var fullName = (string)failure.Attribute("fullname");
		var type = (string)failure.Attribute("type");
		var assembly = GetAssemblyFullName(failure);
		if (string.IsNullOrEmpty(fullName) || string.IsNullOrEmpty(assembly) ||
			(failure.Name == "test-suite" && string.IsNullOrEmpty(type)))
			return false;

		// NUnit IDs are attempt-specific; match the fully qualified name within its assembly.
		var matches = retryReports.Where(report => report.Root?.Name == "test-run" &&
			new[] { "Passed", "Failed", "Skipped", "Inconclusive", "Warning" }.Contains((string)report.Root.Attribute("result")) &&
			int.TryParse((string)report.Root.Attribute("total"), out var total) && total == report.Descendants("test-case").Count())
			.SelectMany(report => report.Descendants(failure.Name)).Where(suite =>
			(string)suite.Attribute("fullname") == fullName &&
			(string)suite.Attribute("type") == type &&
			GetAssemblyFullName(suite) == assembly).ToList();
		return matches.Count > 0 && matches.All(suite =>
		{
			var cases = suite.DescendantsAndSelf("test-case").ToList();
			if (suite.AncestorsAndSelf().Concat(cases).Any(node => (string)node.Attribute("label") == "Cancelled") ||
				(suite.Name != "test-case" && (!int.TryParse((string)suite.Attribute("total"), out var total) || total != cases.Count)))
				return false;

			// Fixture setup can shadow an Ignore with a parent error.
			if (IsRecoveredIgnore(failure, suite))
				return true;

			var recoveredIgnoredFixture = suite.Name == "test-suite" &&
				(string)suite.Attribute("result") == "Skipped" &&
				(string)suite.Attribute("label") == "Ignored" &&
				(string)suite.Attribute("site") == "Child" &&
				cases.Any(test => (string)test.Attribute("result") == "Skipped") &&
				cases.Where(test => (string)test.Attribute("result") == "Skipped").All(test =>
				{
					var originals = failure.Descendants("test-case")
						.Where(original => (string)original.Attribute("fullname") == (string)test.Attribute("fullname")).ToList();
					return originals.Count == 1 && IsRecoveredIgnore(originals[0], test);
				});
			return ((string)suite.Attribute("result") == "Passed" || recoveredIgnoredFixture) &&
				(recoveredIgnoredFixture || cases.Any(test => (string)test.Attribute("result") == "Passed")) &&
				cases.All(test => (string)test.Attribute("result") == "Passed" || (string)test.Attribute("result") == "Skipped");
		});
	}

	public static void MergeResults(XDocument original, XDocument retry, IEnumerable<XDocument> originalReports, IEnumerable<XDocument> retryReports)
	{
		XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
		var failedIds = new HashSet<string>(original.Root.Element(ns + "Results")?.Elements()
			.Where(result => (string)result.Attribute("outcome") == "Failed")
			.Select(result => (string)result.Attribute("testId")) ?? Enumerable.Empty<string>());
		var recoveredIgnores = originalReports.SelectMany(report => report.Descendants("test-case"))
			.Where(test => (string)test.Attribute("result") == "Failed" &&
				((string)test.Attribute("runstate") == "Ignored" || (string)test.Attribute("runstate") == "Runnable") &&
				FailureCompletedSuccessfully(test, retryReports)).ToList();
		var originalTests = originalReports.SelectMany(report => report.Descendants("test-case")).ToList();
		var retryTests = retryReports.SelectMany(report => report.Descendants("test-case")).ToList();
		var retryNotExecutedIds = new HashSet<string>(retry.Root.Element(ns + "Results")?.Elements()
			.Where(result => (string)result.Attribute("outcome") == "NotExecuted")
			.Select(result => (string)result.Attribute("testId")) ?? Enumerable.Empty<string>());
		var definitions = original.Root.Element(ns + "TestDefinitions")?.Elements(ns + "UnitTest").ToList() ?? new List<XElement>();
		// For parameterized fixtures such as EditorFeatureTests(Windows), MTP's TRX className is only the
		// namespace, so match by test name and class or namespace.
		List<XElement> FindMatches(XElement definition)
		{
			var method = definition.Element(ns + "TestMethod");
			var className = (string)method?.Attribute("className");
			return originalTests.Where(test =>
				(string)test.Attribute("name") == (string)definition.Attribute("name") &&
				GetAssemblyFullName(test) == (string)method?.Attribute("codeBase") &&
				((string)test.Attribute("classname") == className ||
					((string)test.Attribute("classname"))?.StartsWith(className + ".", StringComparison.Ordinal) == true)).ToList();
		}
		var recoveredIgnoredIds = new HashSet<string>(definitions
			.Where(definition =>
			{
				var matches = FindMatches(definition);
				if (matches.Count == 1)
					return recoveredIgnores.Contains(matches[0]);
				if (matches.Count == 0 || !retryNotExecutedIds.Contains((string)definition.Attribute("id")))
					return false;

				// Several fixtures in one namespace can share a method name, so the definition cannot be mapped to one
				// NUnit case. It is still recovered when every same-named case that failed and was skipped on retry is a
				// recovered ignore, and those cases account for every same-named failed definition skipped on retry.
				var skippedFailures = matches.Where(test => (string)test.Attribute("result") == "Failed" &&
					retryTests.Any(retryTest => (string)retryTest.Attribute("fullname") == (string)test.Attribute("fullname") &&
						GetAssemblyFullName(retryTest) == GetAssemblyFullName(test) &&
						(string)retryTest.Attribute("result") == "Skipped")).ToList();
				var skippedDefinitions = definitions.Count(other =>
					retryNotExecutedIds.Contains((string)other.Attribute("id")) &&
					failedIds.Contains((string)other.Attribute("id")) &&
					FindMatches(other).SequenceEqual(matches));
				return skippedFailures.Count > 0 && skippedFailures.Count == skippedDefinitions &&
					skippedFailures.All(recoveredIgnores.Contains);
			})
			.Select(definition => (string)definition.Attribute("id")));
		var unresolvedIds = new HashSet<string>(retry.Root.Element(ns + "Results")?.Elements()
			.Where(result => (string)result.Attribute("outcome") != "Passed" && (string)result.Attribute("outcome") != "Failed" &&
				!((string)result.Attribute("outcome") == "NotExecuted" && recoveredIgnoredIds.Contains((string)result.Attribute("testId"))))
			.Select(result => (string)result.Attribute("testId")).Where(failedIds.Contains) ?? Enumerable.Empty<string>());
		foreach (var section in new[] { "Results", "TestDefinitions", "TestEntries" })
		{
			var destination = original.Root.Element(ns + section);
			var source = retry.Root.Element(ns + section);
			if (destination == null || source == null)
				throw new InvalidOperationException($"TRX is missing {section}.");

			var key = section == "TestDefinitions" ? "id" : "testId";
			var replacements = source.Elements().Where(node => !unresolvedIds.Contains((string)node.Attribute(key))).ToList();
			var replacedIds = new HashSet<string>(replacements.Select(node => (string)node.Attribute(key)));
			destination.Elements().Where(node => replacedIds.Contains((string)node.Attribute(key))).Remove();
			destination.Add(replacements.Select(node => new XElement(node)));
		}

		var results = original.Root.Element(ns + "Results").Elements().ToList();
		var summary = original.Root.Element(ns + "ResultSummary");
		var retrySummary = retry.Root.Element(ns + "ResultSummary");
		if (summary == null || retrySummary == null)
			throw new InvalidOperationException("TRX is missing ResultSummary.");

		var mergedSummary = new XElement(retrySummary);
		var counters = mergedSummary.Element(ns + "Counters");
		if (counters == null)
			throw new InvalidOperationException("TRX is missing result counters.");

		foreach (var counter in counters.Attributes().ToList())
		{
			var count = counter.Name.LocalName == "total" ? results.Count :
				counter.Name.LocalName == "executed" ? results.Count(result => (string)result.Attribute("outcome") != "NotExecuted") :
				results.Count(result => string.Equals((string)result.Attribute("outcome"), counter.Name.LocalName, StringComparison.OrdinalIgnoreCase));
			counter.Value = count.ToString(System.Globalization.CultureInfo.InvariantCulture);
		}

		if (results.Any(result => (string)result.Attribute("outcome") == "Failed"))
			mergedSummary.SetAttributeValue("outcome", "Failed");

		// TRX alone may omit NUnit failures or report their cases as passed.
		foreach (var run in originalReports.Select(report => report.Root).Where(run => (string)run?.Attribute("result") == "Failed"))
		{
			var failures = run.Descendants().Where(node =>
				(string)node.Attribute("result") == "Failed" &&
				(node.Name == "test-case" || (node.Name == "test-suite" && (string)node.Attribute("site") != "Child"))).ToList();
			if (run.Element("failure") != null ||
				(failures.Count == 0 && !run.Descendants("test-case").Any(test => (string)test.Attribute("result") == "Failed")))
				failures.Add(run);

			foreach (var failure in failures.Where(failure => !FailureCompletedSuccessfully(failure, retryReports)))
				AddNUnitRunError(mergedSummary, failure);
		}

		summary.ReplaceWith(mergedSummary);
		original.Root.Element(ns + "Times")?.SetAttributeValue("finish", (string)retry.Root.Element(ns + "Times")?.Attribute("finish"));
	}
}
