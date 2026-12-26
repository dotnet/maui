using System;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.UnitTests.Handlers
{
	[Category(TestCategory.Core)]
	public class ReflectionHybridWebViewInvokerTests
	{
		[Fact]
		public async Task RepeatedCallsInvokeTheCachedMethodMetadata()
		{
#pragma warning disable IL2026, IL3050
			var invoker = new ReflectionHybridWebViewInvoker(new InvocationTarget(2), typeof(InvocationTarget));
#pragma warning restore IL2026, IL3050

			var first = await invoker.InvokeMethodAsync(nameof(InvocationTarget.AddAsync), ["40"]);
			var second = await invoker.InvokeMethodAsync(nameof(InvocationTarget.AddAsync), ["40"]);

			Assert.Equal("42", first);
			Assert.Equal("42", second);
		}

		[Fact]
		public async Task TargetAndTypeCanBeReplaced()
		{
#pragma warning disable IL2026, IL3050
			var invoker = new ReflectionHybridWebViewInvoker(new InvocationTarget(2), typeof(InvocationTarget));
#pragma warning restore IL2026, IL3050
			Assert.Equal("42", await invoker.InvokeMethodAsync(nameof(InvocationTarget.AddAsync), ["40"]));

			invoker.InvokeJavaScriptTarget = new ReplacementTarget(3);
			invoker.InvokeJavaScriptType = typeof(ReplacementTarget);

			Assert.Equal("43", await invoker.InvokeMethodAsync(nameof(ReplacementTarget.AddAsync), ["40"]));
		}

		[Fact]
		public async Task ExceptionsFromTheInvokedMethodAreUnwrapped()
		{
#pragma warning disable IL2026, IL3050
			var invoker = new ReflectionHybridWebViewInvoker(new InvocationTarget(0), typeof(InvocationTarget));
#pragma warning restore IL2026, IL3050

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(
				() => invoker.InvokeMethodAsync(nameof(InvocationTarget.Throw), null));

			Assert.Equal("Invocation failed.", exception.Message);
		}

		[Fact]
		public async Task MethodLookupAndArgumentErrorsArePreserved()
		{
#pragma warning disable IL2026, IL3050
			var invoker = new ReflectionHybridWebViewInvoker(new InvocationTarget(0), typeof(InvocationTarget));
#pragma warning restore IL2026, IL3050

			var missing = await Assert.ThrowsAsync<InvalidOperationException>(
				() => invoker.InvokeMethodAsync("Missing", null));
			Assert.Equal($"The method 'Missing' was not found on type '{typeof(InvocationTarget).FullName}'.", missing.Message);

			var count = await Assert.ThrowsAsync<InvalidOperationException>(
				() => invoker.InvokeMethodAsync(nameof(InvocationTarget.AddAsync), []));
			Assert.Equal("Method 'AddAsync' expects 1 parameter(s) but 0 were provided.", count.Message);

			await Assert.ThrowsAsync<AmbiguousMatchException>(
				() => invoker.InvokeMethodAsync(nameof(InvocationTarget.Overloaded), null));
		}

		sealed class InvocationTarget
		{
			readonly int _offset;

			public InvocationTarget(int offset)
			{
				_offset = offset;
			}

			public Task<int> AddAsync(int value) =>
				Task.FromResult(value + _offset);

			public void Throw() =>
				throw new InvalidOperationException("Invocation failed.");

			public void Overloaded()
			{
			}

			public void Overloaded(int value)
			{
			}
		}

		sealed class ReplacementTarget
		{
			readonly int _offset;

			public ReplacementTarget(int offset)
			{
				_offset = offset;
			}

			public Task<int> AddAsync(int value) =>
				Task.FromResult(value + _offset);
		}
	}
}
