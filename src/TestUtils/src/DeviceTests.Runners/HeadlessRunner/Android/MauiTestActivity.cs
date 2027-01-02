#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.Maui.TestUtils.DeviceTests.Runners.HeadlessRunner;

public abstract class MauiTestActivity : MauiAppCompatActivity
{
	bool _joinedTestRun;
	public TaskCompletionSource<NativeTestResult> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	protected override void OnPostResume()
	{
		base.OnPostResume();
		var instrumentation = MauiTestInstrumentation.Current;
		instrumentation.CurrentExecutionContext = this;
		if (_joinedTestRun)
			return;

		_joinedTestRun = true;
		_ = CompleteWithTestRunAsync(instrumentation.StartOrJoinUiTestRun());
	}

	async Task CompleteWithTestRunAsync(Task<NativeTestResult> testRun)
	{
		try
		{
			Completion.TrySetResult(await testRun);
		}
		catch (Exception exception)
		{
			Completion.TrySetException(exception);
		}
		finally
		{
			RunOnUiThread(() =>
			{
				if (!IsDestroyed)
					Finish();
			});
		}
	}
}
