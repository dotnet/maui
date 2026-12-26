#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.UnitTests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TaskExtensionsStaticStateCollection
{
	public const string Name = "TaskExtensionsStaticState";
}

[Collection(TaskExtensionsStaticStateCollection.Name)]
public class TaskExtensionsTests
{
	static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ParameterlessOverloadLogsOriginalFault(bool returnsValue)
	{
		var expected = new InvalidOperationException("task fault");
		var logger = new RecordingLogger();
		using var scope = UsePlatformApplication(logger);
		using var context = UseSynchronizationContext();

		if (returnsValue)
		{
			var source = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
			source.Task.FireAndForget();
			source.SetException(expected);
		}
		else
		{
			var source = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			source.Task.FireAndForget();
			source.SetException(expected);
		}

		Assert.Same(expected, await logger.ExceptionTask.WaitAsync(Timeout));
		await AssertEscapedException(context, expected);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CancellationIsIgnored(bool returnsValue)
	{
		var services = new ThrowingServiceProvider();
		using var scope = UsePlatformApplication(services);
		using var context = UseSynchronizationContext();
		var token = new CancellationToken(true);

		if (returnsValue)
		{
			var source = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
			source.Task.FireAndForget();
			source.SetCanceled(token);
			Task.FromCanceled<int>(token).FireAndForget();
		}
		else
		{
			var source = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			source.Task.FireAndForget();
			source.SetCanceled(token);
			Task.FromCanceled(token).FireAndForget();
		}

		await Task.Yield();
		Assert.Equal(0, services.RequestCount);
		AssertNoEscapedException(context);
	}

	[Fact]
	public async Task CallbackIsNotInvokedForCancellation()
	{
		var callbackInvoked = false;
		using var context = UseSynchronizationContext();
		var taskSource = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var resultSource = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		var token = new CancellationToken(true);

		taskSource.Task.FireAndForget(_ => callbackInvoked = true);
		resultSource.Task.FireAndForget(_ => callbackInvoked = true);
		Task.FromCanceled(token).FireAndForget(_ => callbackInvoked = true);
		Task.FromCanceled<int>(token).FireAndForget(_ => callbackInvoked = true);
		taskSource.SetCanceled(token);
		resultSource.SetCanceled(token);

		await Task.Yield();
		Assert.False(callbackInvoked);
		AssertNoEscapedException(context);
	}

	[Fact]
	public async Task CallbackFailureDoesNotReplaceOriginalFault()
	{
		var expected = new InvalidOperationException("task fault");
		var callbackFailure = new InvalidOperationException("callback fault");
		var callbackStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var context = UseSynchronizationContext();

		Task.FromException(expected).FireAndForget(_ =>
		{
			callbackStarted.TrySetResult(true);
			throw callbackFailure;
		});

		await callbackStarted.Task.WaitAsync(Timeout);
		await AssertEscapedException(context, expected);
	}

	[Fact]
	public async Task LoggingFailureDoesNotReplaceOriginalFault()
	{
		var expected = new InvalidOperationException("task fault");
		var logger = new ThrowingLogger();
		using var context = UseSynchronizationContext();

		Task.FromException(expected).FireAndForget(logger);

		await logger.LogStarted.Task.WaitAsync(Timeout);
		await AssertEscapedException(context, expected);
	}

	[Fact]
	public async Task HandlerLoggerResolutionFailureDoesNotReplaceOriginalFault()
	{
		var expected = new InvalidOperationException("task fault");
		var services = new ThrowingServiceProvider();
		var mauiContext = Substitute.For<IMauiContext>();
		mauiContext.Services.Returns(services);
		var handler = Substitute.For<IElementHandler>();
		handler.MauiContext.Returns(mauiContext);
		using var context = UseSynchronizationContext();

		Task.FromException(expected).FireAndForget(handler);

		await services.Requested.Task.WaitAsync(Timeout);
		await AssertEscapedException(context, expected);
	}

	[Fact]
	public async Task GlobalLoggerResolutionFailureDoesNotReplaceOriginalFault()
	{
		var expected = new InvalidOperationException("task fault");
		var services = new ThrowingServiceProvider();
		using var scope = UsePlatformApplication(services);
		using var context = UseSynchronizationContext();

		Task.FromException(expected).FireAndForget();

		await services.Requested.Task.WaitAsync(Timeout);
		await AssertEscapedException(context, expected);
	}

	[Fact]
	public async Task SuccessfulTaskDoesNotResolveGlobalLogger()
	{
		var services = new ThrowingServiceProvider();
		using var scope = UsePlatformApplication(services);
		using var context = UseSynchronizationContext();

		Task.CompletedTask.FireAndForget();

		await Task.Yield();
		Assert.Equal(0, services.RequestCount);
		AssertNoEscapedException(context);
	}

	static async Task AssertEscapedException(ExceptionRecordingSynchronizationContext context, Exception expected)
	{
#if DEBUG
		var actual = await context.Exception.WaitAsync(Timeout);
		Assert.Same(expected, actual);
#else
		await Task.Yield();
		AssertNoEscapedException(context);
#endif
	}

	static void AssertNoEscapedException(ExceptionRecordingSynchronizationContext context) =>
		Assert.False(context.Exception.IsCompleted);

	static PlatformApplicationScope UsePlatformApplication(ILogger logger) =>
		UsePlatformApplication(new LoggerServiceProvider(logger));

	static PlatformApplicationScope UsePlatformApplication(IServiceProvider services)
	{
		var platformApplication = Substitute.For<IPlatformApplication>();
		platformApplication.Services.Returns(services);
		return new PlatformApplicationScope(platformApplication);
	}

	static SynchronizationContextScope UseSynchronizationContext()
	{
		var context = new ExceptionRecordingSynchronizationContext();
		return new SynchronizationContextScope(context);
	}

	sealed class PlatformApplicationScope : IDisposable
	{
		readonly IPlatformApplication? _original;

		public PlatformApplicationScope(IPlatformApplication current)
		{
			_original = IPlatformApplication.Current;
			IPlatformApplication.Current = current;
		}

		public void Dispose() =>
			IPlatformApplication.Current = _original;
	}

	sealed class SynchronizationContextScope : IDisposable
	{
		readonly SynchronizationContext? _original;
		public ExceptionRecordingSynchronizationContext Context { get; }

		public SynchronizationContextScope(ExceptionRecordingSynchronizationContext context)
		{
			_original = SynchronizationContext.Current;
			Context = context;
			SynchronizationContext.SetSynchronizationContext(context);
		}

		public void Dispose() =>
			SynchronizationContext.SetSynchronizationContext(_original);

		public static implicit operator ExceptionRecordingSynchronizationContext(SynchronizationContextScope scope) =>
			scope.Context;
	}

	sealed class ExceptionRecordingSynchronizationContext : SynchronizationContext
	{
		readonly TaskCompletionSource<Exception> _exception = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task<Exception> Exception => _exception.Task;

		public override void Post(SendOrPostCallback callback, object? state)
		{
			try
			{
				callback(state);
			}
			catch (Exception exception)
			{
				_exception.TrySetResult(exception);
			}
		}
	}

	sealed class LoggerServiceProvider : IServiceProvider
	{
		readonly ILoggerFactory _loggerFactory;

		public LoggerServiceProvider(ILogger logger) =>
			_loggerFactory = new RecordingLoggerFactory(logger);

		public object? GetService(Type serviceType) =>
			serviceType == typeof(ILoggerFactory) ? _loggerFactory : null;
	}

	sealed class RecordingLoggerFactory : ILoggerFactory
	{
		readonly ILogger _logger;

		public RecordingLoggerFactory(ILogger logger) =>
			_logger = logger;

		public void AddProvider(ILoggerProvider provider)
		{
		}

		public ILogger CreateLogger(string categoryName) =>
			_logger;

		public void Dispose()
		{
		}
	}

	sealed class RecordingLogger : ILogger
	{
		readonly TaskCompletionSource<Exception> _exception = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task<Exception> ExceptionTask => _exception.Task;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull =>
			null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(
			LogLevel logLevel,
			EventId eventId,
			TState state,
			Exception? exception,
			Func<TState, Exception?, string> formatter)
		{
			if (logLevel == LogLevel.Error && exception is not null)
				_exception.TrySetResult(exception);
		}
	}

	sealed class ThrowingLogger : ILogger
	{
		public TaskCompletionSource<bool> LogStarted { get; } =
			new(TaskCreationOptions.RunContinuationsAsynchronously);

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull =>
			null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(
			LogLevel logLevel,
			EventId eventId,
			TState state,
			Exception? exception,
			Func<TState, Exception?, string> formatter)
		{
			LogStarted.TrySetResult(true);
			throw new ObjectDisposedException("logger");
		}
	}

	sealed class ThrowingServiceProvider : IServiceProvider
	{
		int _requestCount;

		public int RequestCount => Volatile.Read(ref _requestCount);

		public TaskCompletionSource<bool> Requested { get; } =
			new(TaskCreationOptions.RunContinuationsAsynchronously);

		public object? GetService(Type serviceType)
		{
			Interlocked.Increment(ref _requestCount);
			Requested.TrySetResult(true);
			throw new ObjectDisposedException("service-provider");
		}
	}
}
