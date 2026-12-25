using System;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	[Category("MainThread")]
	public class MainThread_Tests
	{
		[Fact]
		public async Task BeginInvokeFromWorkerRunsOnMainThread()
		{
			var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			await Task.Run(() => MainThread.BeginInvokeOnMainThread(() => completion.SetResult(MainThread.IsMainThread)));
			Assert.True(await completion.Task.WaitAsync(TimeSpan.FromSeconds(10)));
		}

		[Fact]
		public Task IsOnMainThread()
		{
			return Utils.OnMainThread(() =>
			{
				Assert.True(MainThread.IsMainThread);
			});
		}

		[Fact]
		public Task IsNotOnMainThread()
		{
			return Task.Run(() =>
			{
				Assert.False(MainThread.IsMainThread);
			});
		}
	}
}
