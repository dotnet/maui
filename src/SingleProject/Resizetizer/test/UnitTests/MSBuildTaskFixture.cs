#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using Microsoft.Build.Framework;
using Xunit;

namespace Microsoft.Maui.Resizetizer.Tests
{
	public abstract class MSBuildTaskTestFixture<TTask> : BaseTest, IBuildEngine
		where TTask : Microsoft.Build.Framework.ITask
	{
		protected readonly TestLogger? Logger;
		readonly object logEventsLock = new object();

		protected List<BuildErrorEventArgs> LogErrorEvents = new List<BuildErrorEventArgs>();
		protected List<string> LogEventOrder = new List<string>();
		protected List<BuildMessageEventArgs> LogMessageEvents = new List<BuildMessageEventArgs>();
		protected List<CustomBuildEventArgs> LogCustomEvents = new List<CustomBuildEventArgs>();
		protected List<BuildWarningEventArgs> LogWarningEvents = new List<BuildWarningEventArgs>();

		protected MSBuildTaskTestFixture(ITestOutputHelper output)
			: base(output)
		{
		}

		// IBuildEngine

		bool IBuildEngine.ContinueOnError => false;

		int IBuildEngine.LineNumberOfTaskNode => 0;

		int IBuildEngine.ColumnNumberOfTaskNode => 0;

		string IBuildEngine.ProjectFileOfTaskNode => $"Fake{GetType().Name}Project.proj";

		bool IBuildEngine.BuildProjectFile(string projectFileName, string[] targetNames, IDictionary globalProperties, IDictionary targetOutputs) => throw new NotImplementedException();

		void IBuildEngine.LogCustomEvent(CustomBuildEventArgs e)
		{
			lock (logEventsLock)
			{
				LogCustomEvents.Add(e);
				LogEventOrder.Add($"custom:{e.Message}");
			}
			Output?.WriteLine($"CUSTOM : {e.Message}");
		}

		void IBuildEngine.LogErrorEvent(BuildErrorEventArgs e)
		{
			lock (logEventsLock)
			{
				LogErrorEvents.Add(e);
				LogEventOrder.Add($"error:{e.Message}");
			}
			Output?.WriteLine($"ERROR  : {e.Message}");
		}

		void IBuildEngine.LogMessageEvent(BuildMessageEventArgs e)
		{
			lock (logEventsLock)
			{
				LogMessageEvents.Add(e);
				LogEventOrder.Add($"message:{e.Message}");
			}
			Output?.WriteLine($"MESSAGE: {e.Message}");
		}

		void IBuildEngine.LogWarningEvent(BuildWarningEventArgs e)
		{
			lock (logEventsLock)
			{
				LogWarningEvents.Add(e);
				LogEventOrder.Add($"warning:{e.Message}");
			}
			Output?.WriteLine($"WARNING: {e.Message}");
		}
	}
}