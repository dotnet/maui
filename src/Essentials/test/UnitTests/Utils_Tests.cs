using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.Maui.ApplicationModel;
using Xunit;

namespace Tests
{
	public class Utils_Tests
	{
		[Theory]
		[InlineData("9", "9.0", 9, 0)]
		[InlineData("9.0", "9.0", 9, 0)]
		public void ParseVersion(string input, string expected, int major, int minor)
		{
			var version = Utils.ParseVersion(input);
			Assert.Equal(expected, version.ToString());
			Assert.Equal(major, version.Major);
			Assert.Equal(minor, version.Minor);
		}

		[Fact]
		public void DisposedTimeoutTokenSourcesAreNotRetainedByTheCallerToken()
		{
			// A long-lived caller token, e.g. a page's lifetime token passed to Geolocation.GetLocationAsync.
			using var lifetime = new CancellationTokenSource();
			var references = CreateDisposedTimeoutTokenSources(lifetime.Token, 10);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			foreach (var reference in references)
				Assert.False(reference.IsAlive, "Disposed timeout token source should not be alive!");
			GC.KeepAlive(lifetime);
		}

		[Fact]
		public void TimeoutTokenSourceIsCanceledByCallerTokenAndTimeout()
		{
			using var caller = new CancellationTokenSource();
			using var linked = Utils.TimeoutTokenSource(caller.Token, TimeSpan.Zero);
			Assert.False(linked.IsCancellationRequested);
			caller.Cancel();
			Assert.True(linked.IsCancellationRequested);

			using var timed = Utils.TimeoutTokenSource(CancellationToken.None, TimeSpan.FromMilliseconds(1));
			Assert.True(timed.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10)));
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static List<WeakReference> CreateDisposedTimeoutTokenSources(CancellationToken token, int count)
		{
			var references = new List<WeakReference>();
			for (int i = 0; i < count; i++)
			{
				using var source = Utils.TimeoutTokenSource(token, TimeSpan.FromMinutes(5));
				references.Add(new(source));
			}
			return references;
		}
	}
}
