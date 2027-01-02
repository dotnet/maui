using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests;

public class AsyncTypedBindingTests : IDisposable
{
	readonly IDispatcherProvider _previousDispatcher = DispatcherProvider.Current;
	readonly QueueDispatcher _dispatcher = new();
	static readonly BindableProperty ValueProperty = BindableProperty.Create("Value", typeof(string), typeof(BindableObject), "default", BindingMode.TwoWay);
	static readonly BindableProperty<string> TypedValueProperty = BindableProperty<string>.Create("Value", typeof(BindableObject), "default", BindingMode.TwoWay);

	[Fact]
	public void GetterOnlyAsyncBindingRealizesOneWayDefaultBeforeRegistration()
	{
		var target = new MockBindable { BindingContext = new Model { Value = Task.FromResult("ready") } };
		var binding = new TypedBinding<Model, string>(
			(source, context, token) => source.Value, 0, null);

		target.SetBinding(ValueProperty, binding);

		Assert.Equal(BindingMode.OneWay, binding.GetRealizedMode(ValueProperty));
		Assert.False(target.IsExcludedFromAnimation(ValueProperty));
	}

	public AsyncTypedBindingTests() => DispatcherProvider.SetCurrent(_dispatcher);
	public void Dispose() => DispatcherProvider.SetCurrent(_previousDispatcher);

	static void Listen(Model source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Model.Value));

	[Theory]
	[InlineData(BindingMode.Default)]
	[InlineData(BindingMode.OneTime)]
	public void AsyncGetterCannotWriteReadOnlyTarget(BindingMode mode)
	{
		var target = new Button { BindingContext = new Model() };
		var calls = 0;
		var binding = new TypedBinding<Model, bool>(asyncGetter: (_, _) =>
		{
			calls++;
			return Task.FromResult(true);
		}, 0, null) { Mode = mode };

		target.SetBinding(Button.IsPressedProperty, binding);
		_dispatcher.Drain();

		Assert.False(target.IsPressed);
		Assert.Equal(0, calls);
	}

	[Fact]
	public async Task OneTimeContextGetterDeliversWithoutObservingDependencies()
	{
		var completion = new TaskCompletionSource<Model>();
		var source = new Model();
		var result = new Model { Name = "ready" };
		var reads = 0;
		var binding = new TypedBinding<Model, string>(asyncGetter: async (model, context, _) =>
		{
			reads++;
			context.Listen(model, nameof(Model.Value));
			return context.Listen(await completion.Task, nameof(Model.Name)).Name;
		}, 2, null)
		{ Mode = BindingMode.OneTime, FallbackValue = "pending" };
		var target = new MockBindable { BindingContext = source };
		target.SetBinding(ValueProperty, binding);
		Assert.Equal("pending", target.GetValue(ValueProperty));
		Assert.Equal(0, source.SubscriberCount);
		completion.SetResult(result);
		await _dispatcher.WaitForDelivery();
		_dispatcher.Drain();
		Assert.Equal("ready", target.GetValue(ValueProperty));
		Assert.Equal(0, result.SubscriberCount);

		result.Name = "changed";
		result.Raise(nameof(Model.Name));
		source.Raise();
		_dispatcher.Drain();
		Assert.Equal(1, reads);
		Assert.Equal("ready", target.GetValue(ValueProperty));
	}

	[Fact]
	public async Task CoercedFallbackAndResultDoNotWriteBackThroughAsyncSetter()
	{
		var property = BindableProperty.Create("CoercedValue", typeof(string), typeof(BindableObject),
			"default", BindingMode.TwoWay, coerceValue: (_, value) => ((string)value).ToUpperInvariant());
		var completion = new TaskCompletionSource<string>();
		var writing = new TaskCompletionSource();
		var reads = 0;
		var writes = new List<string>();
		var binding = new TypedBinding<Model, string>(
			asyncGetter: (_, _, _) => { reads++; return completion.Task; }, 0, null,
			asyncSetter: (_, value, _) => { writes.Add(value); return writing.Task; })
		{ FallbackValue = "pending" };
		var target = new MockBindable { BindingContext = new Model() };
		target.SetBinding(property, binding);
		Assert.Equal("PENDING", target.GetValue(property));
		Assert.Equal(1, reads);
		Assert.Empty(writes);

		completion.SetResult("ready");
		await _dispatcher.WaitForDelivery();
		_dispatcher.Drain();
		Assert.Equal("READY", target.GetValue(property));
		Assert.Empty(writes);

		target.SetValue(property, "edit");
		Assert.Equal("EDIT", Assert.Single(writes));
		target.RemoveBinding(property);
		writing.SetResult();
	}

	[Fact]
	public void ReentrantEditDuringCoercedBindingDeliveryReachesSetter()
	{
		var property = BindableProperty.Create("ReentrantCoercedValue", typeof(string), typeof(BindableObject),
			"default", BindingMode.TwoWay, coerceValue: (_, value) => ((string)value).ToUpperInvariant());
		var writes = new List<string>();
		var binding = new TypedBinding<Model, string>(source => (source.Name, true), 0, null,
			(_, value, _) => { writes.Add(value); return Task.CompletedTask; });
		var target = new MockBindable { BindingContext = new Model { Name = "source" } };
		target.PropertyChanged += (_, args) =>
		{
			if (args.PropertyName == property.PropertyName && Equals(target.GetValue(property), "SOURCE"))
				target.SetValue(property, "edited");
		};

		target.SetBinding(property, binding);

		Assert.Equal("EDITED", target.GetValue(property));
		Assert.Equal("EDITED", Assert.Single(writes));
	}

	[Theory]
	[InlineData(BindingMode.OneTime, null)]
	[InlineData(BindingMode.Default, null)]
	[InlineData(BindingMode.OneTime, BindingMode.OneWay)]
	[InlineData(BindingMode.OneWay, BindingMode.OneTime)]
	public void OneTimeMultiBindingRejectsPendingChildWithoutReplacingExistingBinding(BindingMode mode, BindingMode? nestedMode)
	{
		var completion = new TaskCompletionSource<string>();
		var getterCalled = false;
		BindingBase child = new TypedBinding<Model, string>(asyncGetter: (_, _) =>
		{
			getterCalled = true;
			return completion.Task;
		}, 0, null)
		{
			Mode = BindingMode.OneTime,
			FallbackValue = "pending",
		};
		if (nestedMode is { } childMode)
			child = new MultiBinding { Mode = childMode, Bindings = [child], StringFormat = "{0}" };

		var property = BindableProperty.Create("OneTimeValue", typeof(string), typeof(BindableObject), "default", BindingMode.OneTime);
		var target = new MockBindable { BindingContext = new Model { Name = "initial" } };
		target.SetBinding(property, new TypedBinding<Model, string>(source => (source.Name, true), null, 0, null));
		var binding = new MultiBinding
		{
			Mode = mode,
			Bindings = [child],
			StringFormat = "{0}",
		};

		Assert.Throws<InvalidOperationException>(() => target.SetBinding(property, binding));
		Assert.Equal("initial", target.GetValue(property));
		target.BindingContext = new Model { Name = "replacement" };
		Assert.Equal("replacement", target.GetValue(property));
		Assert.False(getterCalled);
	}

	[Theory]
	[InlineData(BindingMode.TwoWay, false)]
	[InlineData(BindingMode.OneWayToSource, true)]
	public void MultiBindingRejectsGetterOnlyAsyncChildWithWriteBackWithoutReplacingExistingBinding(BindingMode childMode, bool nested)
	{
		BindingBase child = new TypedBinding<Model, string>(asyncGetter: (_, _) => Task.FromResult("invalid"), 0, null)
		{
			Mode = childMode,
		};
		if (nested)
			child = new MultiBinding { Bindings = [child], StringFormat = "{0}" };

		var model = new Model { Name = "initial" };
		var target = new MockBindable { BindingContext = model };
		var binding = new TypedBinding<Model, string>(source => (source.Name, true), null, 1,
			static (Model source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Model.Name)))
		{
			Mode = BindingMode.OneWay,
		};
		target.SetBinding(ValueProperty, binding);
		Assert.Equal("initial", target.GetValue(ValueProperty));

		Assert.Throws<InvalidOperationException>(() => target.SetBinding(ValueProperty,
			new MultiBinding { Mode = BindingMode.OneWay, Bindings = [child], StringFormat = "{0}" }));
		model.Name = "changed";
		model.Raise(nameof(Model.Name));
		_dispatcher.Drain();
		Assert.Equal("changed", target.GetValue(ValueProperty));
	}

	[Fact]
	public void OneTimeMultiBindingIgnoresUpdatesFromExplicitOneWayChild()
	{
		var source = new Model { Name = "initial" };
		var target = new MockBindable { BindingContext = source };
		target.SetBinding(ValueProperty, new MultiBinding
		{
			Mode = BindingMode.OneTime,
			Bindings = [new TypedBinding<Model, string>(model => (model.Name, true), null, 1,
				static (Model model, ref TypedBindingListeners listeners) => listeners.Listen(model, nameof(Model.Name))) { Mode = BindingMode.OneWay }],
			StringFormat = "{0}",
		});

		Assert.Equal("initial", target.GetValue(ValueProperty));
		source.Name = "changed";
		source.Raise(nameof(Model.Name));
		_dispatcher.Drain();
		Assert.Equal("initial", target.GetValue(ValueProperty));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task OneWayMultiBindingDeliversDelayedOneTimeChild(bool nested)
	{
		var completion = new TaskCompletionSource<string>();
		BindingBase child = new TypedBinding<Model, string>(asyncGetter: (_, _) => completion.Task, 0, null)
		{
			Mode = BindingMode.OneTime,
			FallbackValue = "pending",
		};
		if (nested)
			child = new MultiBinding { Mode = BindingMode.OneWay, Bindings = [child], StringFormat = "inner {0}" };

		var target = new MockBindable { BindingContext = new Model() };
		target.SetBinding(ValueProperty, new MultiBinding
		{
			Mode = BindingMode.OneWay,
			Bindings = [child],
			StringFormat = "outer {0}",
		});
		Assert.Equal(nested ? "outer inner pending" : "outer pending", target.GetValue(ValueProperty));

		completion.SetResult("ready");
		await _dispatcher.WaitForDelivery();
		_dispatcher.Drain();
		Assert.Equal(nested ? "outer inner ready" : "outer ready", target.GetValue(ValueProperty));
	}

	[Fact]
	public async Task TaskCompletionIsDispatchedAndSupersededWaitIsCancelled()
	{
		var first = new TaskCompletionSource<string>();
		var second = new TaskCompletionSource<string>();
		var model = new Model { Value = first.Task };
		CancellationToken firstToken = default;
		var binding = new TypedBinding<Model, string>(
			asyncGetter: (source, token) =>
			{
				if (source.Value == first.Task)
					firstToken = token;
				return source.Value;
			}, 1, Listen)
		{ FallbackValue = "pending" };
		var target = new MockBindable { BindingContext = model };
		target.SetBinding(ValueProperty, binding);
		Assert.Equal("pending", target.GetValue(ValueProperty));
		model.Value = second.Task;
		model.Raise();
		_dispatcher.Drain();
		Assert.True(firstToken.IsCancellationRequested);

		await Task.Run(() => second.SetResult("latest"), TestContext.Current.CancellationToken);
		await _dispatcher.WaitForDelivery();
		Assert.Equal("pending", target.GetValue(ValueProperty));
		_dispatcher.Drain();
		Assert.Equal("latest", target.GetValue(ValueProperty));

		first.SetResult("stale");
		_dispatcher.Drain();
		Assert.Equal("latest", target.GetValue(ValueProperty));
	}

	[Fact]
	public async Task PendingCompletionRejectedByDispatcherDoesNotUpdateTarget()
	{
		var completion = new TaskCompletionSource<string>();
		var rejected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var binding = new TypedBinding<Model, string>(asyncGetter: (_, _) => completion.Task, 0, null) { FallbackValue = "pending" };
		var target = new MockBindable { BindingContext = new Model() };
		target.SetBinding(ValueProperty, binding);
		_dispatcher.Reject = rejected.SetResult;

		completion.SetResult("ready");
		await rejected.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

		Assert.Equal("pending", target.GetValue(ValueProperty));
		Assert.Equal(0, _dispatcher.PendingCount);
	}

	[Fact]
	public async Task QueuedCompletionCannotResurrectAnUnappliedBinding()
	{
		var task = new TaskCompletionSource<string>();
		CancellationToken token = default;
		var binding = new TypedBinding<Model, string>(
			asyncGetter: (_, cancellationToken) => { token = cancellationToken; return task.Task; }, 0, null);
		var target = new MockBindable { BindingContext = new Model() };
		target.SetBinding(ValueProperty, binding);
		task.SetResult("queued");
		await _dispatcher.WaitForDelivery();
		target.RemoveBinding(ValueProperty);
		Assert.True(token.IsCancellationRequested);
		target.SetValue(ValueProperty, "manual");
		_dispatcher.Drain();
		Assert.Equal("manual", target.GetValue(ValueProperty));
	}

	[Theory]
	[InlineData("result", "[converted result]")]
	[InlineData(null, "(none)")]
	public void CompletedValuesUseConverterFormattingAndTargetNullValue(string result, string expected)
	{
		var converter = new Converter();
		var binding = new TypedBinding<Model, string>(asyncGetter: (_, _) => Task.FromResult(result), 0, null)
		{
			Mode = BindingMode.Default,
			Converter = converter,
			StringFormat = "[{0}]",
			TargetNullValue = "(none)",
		};
		var target = new MockBindable { BindingContext = new Model() };
		target.SetBinding(ValueProperty, binding);
		Assert.Equal(0, converter.Calls);
		_dispatcher.Drain();
		Assert.Equal(expected, target.GetValue(ValueProperty));
		Assert.Equal(1, converter.Calls);
	}

	[Fact]
	public async Task ConverterFailureAfterTaskCompletionReportsDiagnosticAndRecovers()
	{
		var pending = new TaskCompletionSource<string>();
		var model = new Model { Value = pending.Task };
		var converter = new Converter { Error = new InvalidOperationException("conversion failure") };
		var binding = new TypedBinding<Model, string>(asyncGetter: (source, _) => source.Value, 1, Listen)
		{
			Converter = converter,
			FallbackValue = "fallback",
		};
		string message = null;
		EventHandler<BindingBaseErrorEventArgs> onFailure = (_, args) =>
		{
			if (ReferenceEquals(args.Binding, binding))
				message = args.Message;
		};
		var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
		AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
		BindingDiagnostics.BindingFailed += onFailure;
		try
		{
			var target = new MockBindable { BindingContext = model };
			target.SetBinding(ValueProperty, binding);
			pending.SetResult("result");
			await _dispatcher.WaitForDelivery();
			_dispatcher.Drain();
			Assert.Equal("fallback", target.GetValue(ValueProperty));
			Assert.Equal("Exception thrown from asynchronous binding: conversion failure", message);

			converter.Error = null;
			message = null;
			model.Value = Task.FromResult("recovered");
			model.Raise();
			_dispatcher.Drain();
			Assert.Equal("converted recovered", target.GetValue(ValueProperty));
			Assert.Null(message);
		}
		finally
		{
			BindingDiagnostics.BindingFailed -= onFailure;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
		}
	}

	[Theory]
	[InlineData(FailureKind.MissingPath)]
	[InlineData(FailureKind.Asynchronous)]
	[InlineData(FailureKind.Getter)]
	public void MissingPathsUseFallbackWhileAsyncFailuresReportDiagnostics(FailureKind failureKind)
	{
		var error = failureKind == FailureKind.Getter
			? (Exception)new InvalidOperationException("getter failure")
			: new NullReferenceException("async failure");
		var binding = new TypedBinding<Model, string>(
			asyncGetter: (_, _) => failureKind == FailureKind.Asynchronous ? Task.FromException<string>(error) : throw error, 0, null);
		binding.FallbackValue = "fallback";
		string message = null;
		EventHandler<BindingBaseErrorEventArgs> onFailure = (_, args) =>
		{
			if (ReferenceEquals(args.Binding, binding))
				message = args.Message;
		};
		var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
		AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
		BindingDiagnostics.BindingFailed += onFailure;
		try
		{
			var target = new MockBindable { BindingContext = new Model() };
			target.SetBinding(ValueProperty, binding);
			_dispatcher.Drain();
			Assert.Equal("fallback", target.GetValue(ValueProperty));
			Assert.Equal(failureKind == FailureKind.MissingPath ? null : $"Exception thrown from asynchronous binding: {error.Message}", message);
		}
		finally
		{
			BindingDiagnostics.BindingFailed -= onFailure;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
		}
	}

	public enum FailureKind
	{
		MissingPath,
		Asynchronous,
		Getter,
	}

	[Fact]
	public async Task IndependentlyCanceledTaskReportsFailureButRemovingBindingDoesNot()
	{
		var source = new TaskCompletionSource<string>();
		var pending = new TaskCompletionSource<string>();
		var task = source.Task;
		CancellationToken bindingToken = default;
		var binding = new TypedBinding<Model, string>(
			asyncGetter: (_, token) => { bindingToken = token; return task; }, 0, null)
		{ FallbackValue = "fallback" };
		var failures = new List<string>();
		EventHandler<BindingBaseErrorEventArgs> onFailure = (_, args) =>
		{
			if (ReferenceEquals(args.Binding, binding))
				failures.Add(args.Message);
		};
		var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
		AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
		BindingDiagnostics.BindingFailed += onFailure;
		try
		{
			var target = new MockBindable { BindingContext = new Model() };
			target.SetBinding(ValueProperty, binding);
			source.SetCanceled();
			await _dispatcher.WaitForDelivery();
			_dispatcher.Drain();
			Assert.False(bindingToken.IsCancellationRequested);
			Assert.Equal("fallback", target.GetValue(ValueProperty));
			Assert.StartsWith("Exception thrown from asynchronous binding:", Assert.Single(failures), StringComparison.Ordinal);

			task = pending.Task;
			target.BindingContext = new Model();
			var stoppedToken = bindingToken;
			Assert.False(stoppedToken.IsCancellationRequested);
			target.RemoveBinding(ValueProperty);
			Assert.True(stoppedToken.IsCancellationRequested);
			Assert.False(pending.Task.IsCompleted);
			pending.SetCanceled();
			_dispatcher.Drain();
			Assert.Single(failures);
		}
		finally
		{
			BindingDiagnostics.BindingFailed -= onFailure;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
		}
	}

	[Fact]
	public void PendingTaskDoesNotRetainBindingOrTarget()
	{
		var completion = new TaskCompletionSource<string>();
		var (binding, target) = CreatePendingBinding(completion.Task);
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
		Assert.False(binding.IsAlive);
		Assert.False(target.IsAlive);
		GC.KeepAlive(completion);
		completion.SetResult("unused");
		_dispatcher.Drain();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static (WeakReference Binding, WeakReference Target) CreatePendingBinding(Task<string> task)
	{
		var binding = new TypedBinding<Model, string>(asyncGetter: (_, _) => task, 0, null);
		var target = new MockBindable { BindingContext = new Model() };
		target.SetBinding(ValueProperty, binding);
		return (new WeakReference(binding), new WeakReference(target));
	}

	[Theory]
	[InlineData(BindingMode.TwoWay)]
	[InlineData(BindingMode.OneWayToSource)]
	public void AsyncBindingsRejectSourceUpdates(BindingMode mode)
	{
		var binding = new TypedBinding<Model, string>(asyncGetter: (_, _) => Task.FromResult("value"), 0, null) { Mode = mode };
		var target = new MockBindable { BindingContext = new Model { Name = "original" } };
		var original = new TypedBinding<Model, string>(static model => (model.Name, true), null, 0, null);
		target.SetBinding(ValueProperty, original);
		Assert.Equal("original", target.GetValue(ValueProperty));

		Assert.Throws<InvalidOperationException>(() => target.SetBinding(ValueProperty, binding));
		target.BindingContext = new Model { Name = "replacement context" };
		Assert.Equal("replacement context", target.GetValue(ValueProperty));
	}

	[Fact]
	public void ContextObservesIntermediateResultsAndReevaluatesTheEntireGetterOnTheTargetDispatcher()
	{
		var child = new Model { Name = "first" };
		var model = new Model();
		var calls = 0;
		var tokens = new List<CancellationToken>();
		var binding = new TypedBinding<Model, string>(async (source, context, token) =>
		{
			calls++;
			tokens.Add(token);
			var receiver = context.Listen(source, "GetUserDataAsync");
			var result = await Task.FromResult(child);
			return context.Listen(result, nameof(Model.Name)).Name;
		}, 2, null) { Converter = new Converter() };
		var target = new MockBindable { BindingContext = model };
		target.SetBinding(ValueProperty, binding);
		_dispatcher.Drain();
		Assert.Equal("converted first", target.GetValue(ValueProperty));
		Assert.Equal(1, child.SubscriberCount);

		child.Name = "second";
		child.Raise(nameof(Model.Name));
		Assert.Equal(1, calls);
		_dispatcher.Drain();
		Assert.Equal(2, calls);
		Assert.True(tokens[0].IsCancellationRequested);
		Assert.Equal("converted second", target.GetValue(ValueProperty));
		Assert.Equal(1, child.SubscriberCount);

		model.Raise("GetUserDataAsync");
		_dispatcher.Drain();
		Assert.Equal(3, calls);
		target.RemoveBinding(ValueProperty);
		Assert.Equal(0, child.SubscriberCount);
		Assert.Equal(0, model.SubscriberCount);
	}

	[Fact]
	public void ContextGetterCoalescesStartupInvalidationsWithoutReentering()
	{
		_dispatcher.IsDispatchRequired = false;
		var source = new Model { Name = "first" };
		var calls = 0;
		var binding = new TypedBinding<Model, string>((model, context, _) =>
		{
			var name = context.Listen(model, nameof(Model.Name)).Name;
			var call = ++calls;
			if (call == 1)
				model.Name = "changed during startup";
			model.Raise(nameof(Model.Name));
			model.Raise(nameof(Model.Name));
			Assert.Equal(call, calls);
			return Task.FromResult(name);
		}, 1, null);
		var target = new MockBindable { BindingContext = source };
		target.SetBinding(ValueProperty, binding);

		Assert.Equal(2, calls);
		Assert.Equal("changed during startup", target.GetValue(ValueProperty));

		source.Name = "second";
		source.Raise(nameof(Model.Name));

		Assert.Equal(4, calls);
		Assert.Equal("second", target.GetValue(ValueProperty));
	}

	[Fact]
	public void ContextDependencyNotificationUsesCapturedTargetDispatcher()
	{
		var target = new MockBindable();
		var otherDispatcher = new QueueDispatcher();
		DispatcherProvider.SetCurrent(otherDispatcher);
		var model = new MockBindable();
		model.SetValue(ValueProperty, "first");
		target.BindingContext = model;
		Assert.Same(_dispatcher, target.Dispatcher);
		Assert.Same(otherDispatcher, model.Dispatcher);
		var reads = 0;
		target.SetBinding(ValueProperty, new TypedBinding<MockBindable, string>((source, context, token) =>
		{
			reads++;
			return Task.FromResult((string)context.Listen(source, ValueProperty.PropertyName).GetValue(ValueProperty));
		}, 1, null) { Converter = new Converter() });
		_dispatcher.Drain();
		Assert.Equal("converted first", target.GetValue(ValueProperty));
		model.SetValue(ValueProperty, "changed");
		Assert.Equal(1, reads);
		Assert.Equal(0, otherDispatcher.PendingCount);
		_dispatcher.Drain();
		Assert.Equal(2, reads);
		Assert.Equal("converted changed", target.GetValue(ValueProperty));
	}

	[Fact]
	public async Task CancelledContinuationCannotRegisterDependenciesAfterItsAwait()
	{
		var first = new TaskCompletionSource<Model>();
		var second = new TaskCompletionSource<Model>();
		var staleListened = new TaskCompletionSource();
		var model = new Model();
		var stale = new Model { Name = "stale" };
		var current = new Model { Name = "current" };
		var calls = 0;
		var binding = new TypedBinding<Model, string>(async (source, context, token) =>
		{
			context.Listen(source, nameof(Model.Value));
			var invocation = ++calls;
			var result = await (invocation == 1 ? first.Task : second.Task);
			var value = context.Listen(result, nameof(Model.Name)).Name;
			if (invocation == 1)
				staleListened.SetResult();
			return value;
		}, 2, null);
		var target = new MockBindable { BindingContext = model };
		target.SetBinding(ValueProperty, binding);
		model.Raise();
		_dispatcher.Drain();
		Assert.Equal(2, calls);

		first.SetResult(stale);
		await staleListened.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
		Assert.Equal(0, stale.SubscriberCount);
		second.SetResult(current);
		await _dispatcher.WaitForDelivery();
		_dispatcher.Drain();
		Assert.Equal("current", target.GetValue(ValueProperty));
		Assert.Equal(1, current.SubscriberCount);
	}

	[Fact]
	public void ContextRefreshRebindAndRemovalCancelAndRejectQueuedAndLateDependencies()
	{
		var contexts = new List<AsyncBindingContext>();
		var tokens = new List<CancellationToken>();
		var model = new Model();
		var replacement = new Model();
		var binding = new TypedBinding<Model, string>((source, context, token) =>
		{
			contexts.Add(context);
			tokens.Add(token);
			context.Listen(source, nameof(Model.Value));
			return new TaskCompletionSource<string>().Task;
		}, 1, null);
		var target = new MockBindable { BindingContext = model };
		target.SetBinding(ValueProperty, binding);
		model.Raise();
		_dispatcher.Drain();
		Assert.True(tokens[0].IsCancellationRequested);
		model.Raise(); // A notification already queued from the old source must not start another read.
		target.BindingContext = replacement;
		Assert.True(tokens[1].IsCancellationRequested);
		_dispatcher.Drain();
		Assert.Equal(3, contexts.Count);
		target.RemoveBinding(ValueProperty);
		Assert.True(tokens[2].IsCancellationRequested);
		foreach (var context in contexts)
		{
			Assert.Same(model, context.Listen(model, nameof(Model.Name)));
			Assert.Equal(42, context.Listen(42, "unused"));
			Assert.Null(context.Listen<Model>(null, "unused"));
		}
		Assert.Equal(0, model.SubscriberCount);
		Assert.Equal(0, replacement.SubscriberCount);
	}

	[Theory]
	[InlineData(false, BindingMode.Default)]
	[InlineData(true, BindingMode.Default)]
	[InlineData(false, BindingMode.OneWayToSource)]
	[InlineData(true, BindingMode.OneWayToSource)]
	public void AsyncSetterCancelsOlderEditsRebindsAndRemovalAndConvertsBack(bool asyncGetter, BindingMode mode)
	{
		var writes = new List<(Model Source, CancellationToken Token, string Value, TaskCompletionSource Completion)>();
		Task Setter(Model source, string value, CancellationToken token)
		{
			var completion = new TaskCompletionSource();
			writes.Add((source, token, value, completion));
			return completion.Task;
		}
		var source = new Model { Name = "initial" };
		TypedBindingSubscriber<Model> subscriber = static (Model model, ref TypedBindingListeners listeners) => listeners.Listen(model, nameof(Model.Name));
		var binding = asyncGetter
			? new TypedBinding<Model, string>((model, context, token) => Task.FromResult(model.Name), 1, subscriber, Setter)
			: new TypedBinding<Model, string>(model => (model.Name, true), 1, subscriber, Setter);
		binding.Mode = mode;
		binding.Converter = new BackConverter();
		var target = new MockBindable { BindingContext = source };
		target.SetBinding(ValueProperty, binding);
		_dispatcher.Drain();
		target.SetValue(ValueProperty, "first");
		var first = writes[^1];
		target.SetValue(ValueProperty, "second");
		var second = writes[^1];
		Assert.True(first.Token.IsCancellationRequested);
		Assert.False(second.Token.IsCancellationRequested);
		Assert.Equal("back second", second.Value);
		Assert.Same(source, second.Source);

		source.Raise(nameof(Model.Name));
		_dispatcher.Drain();
		Assert.False(second.Token.IsCancellationRequested);
		var replacement = new Model();
		target.BindingContext = replacement;
		Assert.True(second.Token.IsCancellationRequested);
		_dispatcher.Drain();
		target.SetValue(ValueProperty, "third");
		var third = writes[^1];
		Assert.Same(replacement, third.Source);
		target.RemoveBinding(ValueProperty);
		Assert.True(third.Token.IsCancellationRequested);
		foreach (var write in writes)
			write.Completion.SetException(new InvalidOperationException("stale write"));
		_dispatcher.Drain();
	}

	[Fact]
	public void ProjectedSetterIgnoresUnchangedContextOnAllPropertiesNotification()
	{
		var completion = new TaskCompletionSource();
		var owner = new ProjectedOwner { BindingContext = new Model { Name = "initial" } };
		var target = new MockBindable();
		CancellationToken setterToken = default;
		target.SetBinding(ValueProperty, new TypedBinding<ProjectedOwner, string>(
			source => (((Model)source.BindingContext).Name, true), 0, null,
			(_, _, token) => { setterToken = token; return completion.Task; })
		{
			Mode = BindingMode.TwoWay,
			Source = owner,
			UsesSourceBindingContext = true,
		});
		target.SetValue(ValueProperty, "edit");
		Assert.True(setterToken.CanBeCanceled);

		owner.RaiseAllPropertiesChanged();
		_dispatcher.Drain();
		Assert.False(setterToken.IsCancellationRequested);

		owner.BindingContext = new Model();
		_dispatcher.Drain();
		Assert.True(setterToken.IsCancellationRequested);
		completion.SetResult();
	}

	sealed class ProjectedOwner : BindableObject
	{
		public void RaiseAllPropertiesChanged() => OnPropertyChanged(null);
	}

	[Fact]
	public void RejectedDecimalEditCancelsPendingSetterWithoutRefreshingTarget()
	{
		var completion = new TaskCompletionSource();
		var model = new Model();
		var target = new MockBindable { BindingContext = model };
		CancellationToken setterToken = default;
		var writes = 0;
		target.SetBinding(ValueProperty, new TypedBinding<Model, decimal>(_ => (0m, true), 0, null,
			(_, _, token) => { writes++; setterToken = token; return completion.Task; }));

		target.SetValue(ValueProperty, "1");
		var partial = "1" + CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
		target.SetValue(ValueProperty, partial);

		Assert.Equal(1, writes);
		Assert.True(setterToken.IsCancellationRequested);
		completion.SetResult();
		_dispatcher.Drain();
		Assert.Equal(partial, target.GetValue(ValueProperty));
	}

	[Fact]
	public async Task EditDuringInitialFallbackDoesNotPreventContextObservation()
	{
		var completion = new TaskCompletionSource();
		var model = new Model { Name = "initial" };
		var target = new MockBindable { BindingContext = model };
		var edited = false;
		target.PropertyChanged += (_, args) =>
		{
			if (!edited && args.PropertyName == ValueProperty.PropertyName && Equals(target.GetValue(ValueProperty), "pending"))
			{
				edited = true;
				target.SetValue(ValueProperty, "edited");
			}
		};
		var writes = new List<string>();
		var binding = new TypedBinding<Model, string>(
			(source, context, _) => Task.FromResult(context.Listen(source, nameof(Model.Name)).Name), 1, null,
			(_, value, _) => { writes.Add(value); return completion.Task; })
		{
			FallbackValue = "pending",
		};
		target.SetBinding(ValueProperty, binding);

		Assert.Equal("edited", Assert.Single(writes));
		completion.SetException(new InvalidOperationException("setter fault"));
		await _dispatcher.WaitForDelivery();
		_dispatcher.Drain();
		Assert.Equal("edited", target.GetValue(ValueProperty));

		model.Name = "later";
		model.Raise(nameof(Model.Name));
		_dispatcher.Drain();
		Assert.Equal("later", target.GetValue(ValueProperty));
	}

	[Fact]
	public void RemovingRelativeSourceAncestorCancelsPendingSetter()
	{
		var completion = new TaskCompletionSource();
		var parent = new VerticalStackLayout { AutomationId = "initial" };
		var target = new Entry();
		parent.Children.Add(target);
		CancellationToken setterToken = default;
		target.SetBinding(Entry.TextProperty, new TypedBinding<VerticalStackLayout, string>(source => (source.AutomationId, true), 0, null,
			(_, _, token) => { setterToken = token; return completion.Task; })
		{
			Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(VerticalStackLayout)),
		});

		target.Text = "edit";
		Assert.True(setterToken.CanBeCanceled);
		parent.Children.Remove(target);
		Assert.True(setterToken.IsCancellationRequested);
		completion.SetResult();
	}

	[Fact]
	public void SetterCancellationCallbackCanMoveBindingWithoutLosingObservation()
	{
		var model = new Model { Name = "initial" };
		var first = new MockBindable { BindingContext = model };
		var second = new MockBindable { BindingContext = model };
		var completion = new TaskCompletionSource();
		TypedBinding<Model, string> binding = null;
		CancellationTokenRegistration move = default;
		binding = new TypedBinding<Model, string>(source => (source.Name, true), 1,
			static (Model source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Model.Name)),
			(_, _, token) => { move = token.Register(() => second.SetBinding(ValueProperty, binding)); return completion.Task; });
		first.SetBinding(ValueProperty, binding);
		first.SetValue(ValueProperty, "edit");

		first.RemoveBinding(ValueProperty);
		move.Dispose();
		completion.SetResult();
		Assert.Equal("initial", second.GetValue(ValueProperty));
		model.Name = "later";
		model.Raise(nameof(Model.Name));
		_dispatcher.Drain();
		Assert.Equal("later", second.GetValue(ValueProperty));
	}

	[Fact]
	public void SetterCancellationCallbackCanRemoveBindingBeforeNextWrite()
	{
		var target = new MockBindable { BindingContext = new Model { Name = "initial" } };
		var completion = new TaskCompletionSource();
		var writes = new List<string>();
		var removed = false;
		CancellationTokenRegistration registration = default;
		target.SetBinding(ValueProperty, new TypedBinding<Model, string>(model => (model.Name, true), 0, null,
			(_, value, token) =>
			{
				writes.Add(value);
				if (value == "first")
					registration = token.Register(() => { target.RemoveBinding(ValueProperty); removed = true; });
				return completion.Task;
			}));
		target.SetValue(ValueProperty, "first");
		target.SetValue(ValueProperty, "second");
		Assert.True(removed);
		Assert.Equal("first", Assert.Single(writes));
		registration.Dispose();
		completion.SetResult();
	}

	[Fact]
	public async Task AsyncSetterFaultIsReportedOnTargetDispatcherAndStaleFaultIsIgnored()
	{
		var completions = new List<TaskCompletionSource>();
		var binding = new TypedBinding<Model, string>(model => (model.Name, true), 0, null, (model, value, token) =>
		{
			var completion = new TaskCompletionSource();
			completions.Add(completion);
			return completion.Task;
		});
		var failures = new List<string>();
		EventHandler<BindingBaseErrorEventArgs> onFailure = (_, args) =>
		{
			if (ReferenceEquals(args.Binding, binding))
				failures.Add(args.Message);
		};
		var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
		AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
		BindingDiagnostics.BindingFailed += onFailure;
		try
		{
			var target = new MockBindable { BindingContext = new Model() };
			DispatcherProvider.SetCurrent(new QueueDispatcher());
			target.SetBinding(ValueProperty, binding);
			target.SetValue(ValueProperty, "first");
			completions[0].SetException(new InvalidOperationException("stale"));
			await _dispatcher.WaitForDelivery();
			target.SetValue(ValueProperty, "second");
			_dispatcher.Drain();
			Assert.Empty(failures);
			await Task.Run(() => completions[1].SetException(new InvalidOperationException("write failed")), TestContext.Current.CancellationToken);
			await _dispatcher.WaitForDelivery();
			Assert.Empty(failures);
			_dispatcher.Drain();
			Assert.Equal("Exception thrown from setter: write failed", Assert.Single(failures));
		}
		finally
		{
			BindingDiagnostics.BindingFailed -= onFailure;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
		}
	}

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, true)]
	[InlineData(true, false)]
	public async Task ContextGetterObservesNotificationsDuringAndAfterSetter(bool fault, bool notifyDuringWrite)
	{
		var completion = new TaskCompletionSource();
		var writes = 0;
		CancellationToken writeToken = default;
		Task Setter(Model source, string value, CancellationToken token)
		{
			writes++;
			writeToken = token;
			if (notifyDuringWrite)
			{
				source.Name = value.ToUpperInvariant();
				source.Raise(nameof(Model.Name));
			}
			return completion.Task;
		}
		var binding = new TypedBinding<Model, string>(
			(source, context, token) => Task.FromResult(context.Listen(source, nameof(Model.Name)).Name), 1, null, Setter);
		var model = new Model { Name = "initial" };
		var target = new MockBindable { BindingContext = model };
		target.SetBinding(ValueProperty, binding);
		_dispatcher.Drain();
		Assert.Equal(0, writes);
		target.SetValue(ValueProperty, "edit");
		_dispatcher.Drain();
		Assert.False(writeToken.IsCancellationRequested);
		Assert.Equal(notifyDuringWrite ? "EDIT" : "edit", target.GetValue(ValueProperty));
		Assert.Equal(1, writes);

		if (fault)
			completion.SetException(new InvalidOperationException("setter fault"));
		else
			completion.SetResult();
		await _dispatcher.WaitForDelivery();
		_dispatcher.Drain();
		Assert.Equal(notifyDuringWrite ? "EDIT" : "edit", target.GetValue(ValueProperty));
		Assert.Equal(1, writes);

		model.Name = "later";
		model.Raise(nameof(Model.Name));
		_dispatcher.Drain();
		Assert.Equal("later", target.GetValue(ValueProperty));
		Assert.Equal(1, writes);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PendingSetterRefreshesCanonicalSourceValueOnlyOnSuccess(bool fault)
	{
		var completion = new TaskCompletionSource();
		var binding = new TypedBinding<Model, string>(source => (source.Name, true), 0, null,
			(source, value, _) =>
			{
				source.Name = value.ToUpperInvariant();
				return completion.Task;
			});
		var model = new Model { Name = "initial" };
		var target = new MockBindable { BindingContext = model };
		target.SetBinding(ValueProperty, binding);
		target.SetValue(ValueProperty, "edit");
		Assert.Equal("EDIT", model.Name);
		Assert.Equal("edit", target.GetValue(ValueProperty));

		if (fault)
			completion.SetException(new InvalidOperationException("setter fault"));
		else
			completion.SetResult();
		await _dispatcher.WaitForDelivery();
		_dispatcher.Drain();
		Assert.Equal(fault ? "edit" : "EDIT", target.GetValue(ValueProperty));
	}

	[Fact]
	public async Task PendingOneWayToSourceSetterDoesNotRefreshOrWriteAgain()
	{
		var completion = new TaskCompletionSource();
		var reads = 0;
		var writes = new List<string>();
		var binding = new TypedBinding<Model, string>(
			source =>
			{
				reads++;
				return (source.Name, true);
			}, 0, null,
			(source, value, _) =>
			{
				writes.Add(value);
				return writes.Count == 1 ? completion.Task : new TaskCompletionSource().Task;
			})
		{ Mode = BindingMode.OneWayToSource };
		var target = new MockBindable { BindingContext = new Model() };
		target.SetValue(ValueProperty, "edit");
		target.SetBinding(ValueProperty, binding);
		Assert.Equal("edit", Assert.Single(writes));
		Assert.Equal(0, reads);

		completion.SetResult();
		await _dispatcher.WaitForDelivery();
		_dispatcher.Drain();
		Assert.Equal("edit", Assert.Single(writes));
		Assert.Equal(0, reads);
	}

	[Fact]
	public async Task SetterDoesNotPublishAnOlderQueuedContextGetterResult()
	{
		var read = new TaskCompletionSource<string>();
		var write = new TaskCompletionSource();
		var source = new Model { Value = read.Task };
		var binding = new TypedBinding<Model, string>(
			(model, context, _) => context.Listen(model, nameof(Model.Value)).Value, 1, null,
			(_, _, _) => write.Task);
		var target = new MockBindable { BindingContext = source };
		target.SetBinding(ValueProperty, binding);

		read.SetResult("stale");
		await _dispatcher.WaitForDelivery();
		target.SetValue(ValueProperty, "edit");
		_dispatcher.Drain();
		Assert.Equal("edit", target.GetValue(ValueProperty));

		target.RemoveBinding(ValueProperty);
		write.SetResult();
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TargetEditFromGetterDeliveryStillStartsAnAsyncSetter(bool typed)
	{
		var completion = new TaskCompletionSource();
		var writes = new List<string>();
		var model = new Model { Name = "initial" };
		BindableProperty property = typed ? TypedValueProperty : ValueProperty;
		var binding = new TypedBinding<Model, string>(source => (source.Name, true), 1,
			static (Model source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Model.Name)),
			(source, value, token) => { writes.Add(value); return completion.Task; });
		var target = new MockBindable { BindingContext = model };
		target.SetBinding(property, binding);
		target.PropertyChanged += (_, args) =>
		{
			if (args.PropertyName == property.PropertyName && Equals(target.GetValue(property), "source"))
				target.SetValue(property, "edited");
		};
		model.Name = "source";
		model.Raise(nameof(Model.Name));
		_dispatcher.Drain();
		Assert.Equal("edited", Assert.Single(writes));
		target.RemoveBinding(property);
		completion.SetResult();
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void SourceRefreshQueuedBehindTargetEditDoesNotStartAnotherSetter(bool typed)
	{
		var completion = new TaskCompletionSource();
		var writes = new List<string>();
		var model = new Model { Name = "initial" };
		BindableProperty property = typed ? TypedValueProperty : ValueProperty;
		var binding = new TypedBinding<Model, string>(source => (source.Name, true), 1,
			static (Model source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Model.Name)),
			(_, value, _) => { writes.Add(value); return completion.Task; });
		var target = new MockBindable { BindingContext = model };
		target.SetBinding(property, binding);
		target.PropertyChanged += (_, args) =>
		{
			if (args.PropertyName == property.PropertyName && Equals(target.GetValue(property), "edited"))
			{
				model.Name = "source";
				model.Raise(nameof(Model.Name));
				_dispatcher.Drain();
			}
		};
		target.SetValue(property, "edited");
		Assert.Equal("source", target.GetValue(property));
		Assert.Equal("edited", Assert.Single(writes));
		target.RemoveBinding(property);
		completion.SetResult();
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void SupersededResultQueuedBehindTargetEditDoesNotOverwriteIt(bool typed, bool asyncGetter)
	{
		_dispatcher.IsDispatchRequired = false;
		var completion = new TaskCompletionSource();
		var writes = new List<string>();
		var model = new Model { Name = "initial" };
		BindableProperty property = typed ? TypedValueProperty : ValueProperty;
		Task Save(Model source, string value, CancellationToken token)
		{
			writes.Add(value);
			return completion.Task;
		}

		var binding = asyncGetter
			? new TypedBinding<Model, string>((source, context, _) =>
				Task.FromResult(context.Listen(source, nameof(Model.Name)).Name), 1, null, Save)
			: new TypedBinding<Model, string>(source => (source.Name, true), 1,
				static (Model source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Model.Name)), Save);
		var target = new MockBindable { BindingContext = model };
		target.SetBinding(property, binding);
		target.PropertyChanging += (_, args) =>
		{
			if (args.PropertyName == property.PropertyName && model.Name == "initial")
			{
				model.Name = "source";
				model.Raise(nameof(Model.Name));
			}
		};

		target.SetValue(property, "edited");

		Assert.Equal("edited", Assert.Single(writes));
		Assert.Equal("edited", target.GetValue(property));
		target.RemoveBinding(property);
		completion.SetResult();
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ThrowingCallbackDuringSuppressedBindingDeliveryDoesNotLeaveTypedPropertyStuck(bool beforeStore)
	{
		var model = new Model { Name = "initial" };
		var target = new MockBindable { BindingContext = model };
		var binding = new TypedBinding<Model, string>(source => (source.Name, true), 1,
			static (Model source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Model.Name)),
			static (_, _, _) => Task.CompletedTask);
		target.SetBinding(TypedValueProperty, binding);
		void ThrowForValue(string propertyName)
		{
			if (propertyName == TypedValueProperty.PropertyName)
				throw new InvalidOperationException("target callback");
		}
		PropertyChangingEventHandler changing = (_, args) => ThrowForValue(args.PropertyName);
		PropertyChangedEventHandler changed = (_, args) => ThrowForValue(args.PropertyName);
		if (beforeStore)
			target.PropertyChanging += changing;
		else
			target.PropertyChanged += changed;
		model.Name = "first";
		model.Raise(nameof(Model.Name));
		Assert.Equal("target callback", Assert.Throws<InvalidOperationException>(_dispatcher.Drain).Message);
		target.PropertyChanging -= changing;
		target.PropertyChanged -= changed;

		model.Name = "second";
		model.Raise(nameof(Model.Name));
		_dispatcher.Drain();
		Assert.Equal("second", target.GetValue(TypedValueProperty));
	}

	[Fact]
	public void SyncGetterWithAsyncSetterDoesNotWriteBackTypedTargetRefresh()
	{
		var writes = new List<string>();
		var completion = new TaskCompletionSource();
		CancellationToken writeToken = default;
		var model = new Model { Name = "initial" };
		var binding = new TypedBinding<Model, string>(source => (source.Name, true), 1,
			static (Model source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Model.Name)),
			(source, value, token) => { writes.Add(value); writeToken = token; return completion.Task; });
		var target = new MockBindable { BindingContext = model };
		target.SetBinding(TypedValueProperty, binding);
		Assert.Equal("initial", target.GetValue(TypedValueProperty));
		Assert.Empty(writes);

		model.Name = "refreshed";
		model.Raise(nameof(Model.Name));
		_dispatcher.Drain();
		Assert.Equal("refreshed", target.GetValue(TypedValueProperty));
		Assert.Empty(writes);

		target.SetValue(TypedValueProperty, "edited");
		Assert.Equal("edited", Assert.Single(writes));
		Assert.True(writeToken.CanBeCanceled);
		model.Name = "server";
		model.Raise(nameof(Model.Name));
		_dispatcher.Drain();
		Assert.Equal("server", target.GetValue(TypedValueProperty));
		Assert.Single(writes);
		Assert.False(writeToken.IsCancellationRequested);
		target.RemoveBinding(TypedValueProperty);
		Assert.True(writeToken.IsCancellationRequested);
		completion.SetResult();
	}

	[Fact]
	public void ContextNotificationRaisedWhileSubscribingIsIgnored()
	{
		var model = new Model { Name = "initial" };
		var target = new MockBindable { BindingContext = model };
		var evaluations = 0;
		model.OnSubscribe = () =>
		{
			model.OnSubscribe = null;
			model.Raise(nameof(Model.Name));
		};
		target.SetBinding(ValueProperty, new TypedBinding<Model, string>((source, context, token) =>
		{
			evaluations++;
			return Task.FromResult(context.Listen(source, nameof(Model.Name)).Name);
		}, 1, null));
		_dispatcher.Drain();
		Assert.Equal(1, evaluations);
		Assert.Equal("initial", target.GetValue(ValueProperty));

		model.Name = "updated";
		model.Raise(nameof(Model.Name));
		_dispatcher.Drain();
		Assert.Equal(2, evaluations);
		Assert.Equal("updated", target.GetValue(ValueProperty));
	}

	[Fact]
	public void ContextReentrantRemovalDuringEventRegistrationDetaches()
	{
		var model = new Model();
		var target = new MockBindable { BindingContext = model };
		var binding = new TypedBinding<Model, string>((source, context, token) =>
		{
			context.Listen(source, nameof(Model.Name));
			return Task.FromResult("unused");
		}, 1, null);
		model.OnSubscribe = () => target.RemoveBinding(ValueProperty);
		target.SetBinding(ValueProperty, binding);
		_dispatcher.Drain();
		Assert.Equal(0, model.SubscriberCount);
		Assert.Equal("default", target.GetValue(ValueProperty));
	}

	[Fact]
	public void ContextEventAccessorFailureIsReportedWithoutLosingOtherDependencies()
	{
		var model = new Model { OnSubscribe = () => throw new InvalidOperationException("event add failed") };
		var child = new Model { Name = "ready" };
		var calls = 0;
		var binding = new TypedBinding<Model, string>((source, context, token) =>
		{
			calls++;
			context.Listen(source, nameof(Model.Name));
			return Task.FromResult(context.Listen(child, nameof(Model.Name)).Name);
		}, 2, null);
		var failures = new List<string>();
		EventHandler<BindingBaseErrorEventArgs> onFailure = (_, args) =>
		{
			if (ReferenceEquals(args.Binding, binding))
				failures.Add(args.Message);
		};
		var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
		AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
		BindingDiagnostics.BindingFailed += onFailure;
		try
		{
			var target = new MockBindable { BindingContext = model };
			target.SetBinding(ValueProperty, binding);
			_dispatcher.Drain();
			Assert.Equal("ready", target.GetValue(ValueProperty));
			Assert.Equal("Exception thrown while observing an asynchronous binding: event add failed", Assert.Single(failures));
			model.OnSubscribe = null;
			child.Name = "changed";
			child.Raise(nameof(Model.Name));
			_dispatcher.Drain();
			Assert.Equal(2, calls);
			Assert.Equal("changed", target.GetValue(ValueProperty));
			target.RemoveBinding(ValueProperty);
			Assert.Equal(0, model.SubscriberCount);
			Assert.Equal(0, child.SubscriberCount);
		}
		finally
		{
			BindingDiagnostics.BindingFailed -= onFailure;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
		}
	}

	[Theory]
	[InlineData("getter")]
	[InlineData("context")]
	[InlineData("one-time")]
	[InlineData("setter")]
	public void AbandonedBindingsCancelTheirWaitWithoutCompletingTheSharedTask(string kind)
	{
		var completion = new TaskCompletionSource<string>();
		var model = new Model();
		var (binding, target, token) = CreatePendingWait(model, completion.Task, kind);
		Assert.True(token.CanBeCanceled);
		Assert.False(token.IsCancellationRequested);
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
		Assert.False(binding.IsAlive);
		Assert.False(target.IsAlive);
		Assert.True(token.IsCancellationRequested);
		Assert.False(completion.Task.IsCompleted);
		GC.KeepAlive(model);
		GC.KeepAlive(completion);
		completion.SetResult("unused");
		_dispatcher.Drain();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static (WeakReference Binding, WeakReference Target, CancellationToken Token) CreatePendingWait(Model model, Task<string> task, string kind)
	{
		CancellationToken token = default;
		Task<string> Read(CancellationToken currentToken)
		{
			token = currentToken;
			return task;
		}
		var binding = kind switch
		{
			"setter" => new TypedBinding<Model, string>(source => (source.Name, true), 0, null, (_, _, ct) => Read(ct)),
			"getter" => new TypedBinding<Model, string>((_, ct) => Read(ct), 0, null),
			_ => new TypedBinding<Model, string>((source, context, ct) =>
			{
				context.Listen(source, nameof(Model.Name));
				return Read(ct);
			}, 1, null),
		};
		if (kind == "one-time")
			binding.Mode = BindingMode.OneTime;
		var target = new MockBindable { BindingContext = model };
		target.SetBinding(ValueProperty, binding);
		if (kind == "setter")
			target.SetValue(ValueProperty, "edit");
		return (new WeakReference(binding), new WeakReference(target), token);
	}

	[Fact]
	public void AbandonedPendingContextGettersUnsubscribeFromLiveSource()
	{
		var completion = new TaskCompletionSource<string>();
		var model = new Model();
		var baseline = model.SubscriberCount;
		var owners = CreateAbandonedPendingContextGetters(model, completion.Task);

		GC.Collect();
		GC.WaitForPendingFinalizers();
		Assert.All(owners, owner =>
		{
			Assert.False(owner.Binding.IsAlive);
			Assert.False(owner.Target.IsAlive);
		});
		Assert.False(completion.Task.IsCompleted);
		Assert.Equal(baseline, model.SubscriberCount);
		GC.KeepAlive(model);
		GC.KeepAlive(completion);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static (WeakReference Binding, WeakReference Target)[] CreateAbandonedPendingContextGetters(Model model, Task<string> task)
	{
		var before = model.SubscriberCount;
		var targets = new MockBindable[3];
		var owners = new (WeakReference Binding, WeakReference Target)[targets.Length];
		for (var i = 0; i < targets.Length; i++)
		{
			var target = targets[i] = new MockBindable { BindingContext = model };
			var binding = new TypedBinding<Model, string>((source, context, _) =>
			{
				context.Listen(source, nameof(Model.Name));
				return task;
			}, 1, null);
			target.SetBinding(ValueProperty, binding);
			owners[i] = (new WeakReference(binding), new WeakReference(target));
		}
		Assert.Equal(before + targets.Length, model.SubscriberCount);
		GC.KeepAlive(targets);
		return owners;
	}

	[Fact]
	public void AbandonedPendingProjectedSetterUnsubscribesFromLiveSource()
	{
		var completion = new TaskCompletionSource();
		var source = new ProjectedOwner { BindingContext = new Model { Name = "initial" } };
		var baseline = source.GetPropertyChangedInvocationList().Length;
		var (binding, target) = CreateAbandonedPendingProjectedSetter(source, completion.Task);

		GC.Collect();
		GC.WaitForPendingFinalizers();
		Assert.False(binding.IsAlive);
		Assert.False(target.IsAlive);
		Assert.False(completion.Task.IsCompleted);
		Assert.Equal(baseline, source.GetPropertyChangedInvocationList().Length);
		GC.KeepAlive(source);
		GC.KeepAlive(completion);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static (WeakReference Binding, WeakReference Target) CreateAbandonedPendingProjectedSetter(ProjectedOwner source, Task task)
	{
		var before = source.GetPropertyChangedInvocationList().Length;
		var binding = new TypedBinding<ProjectedOwner, string>(
			owner => (((Model)owner.BindingContext).Name, true), 0, null,
			(_, _, _) => task)
		{
			Mode = BindingMode.TwoWay,
			Source = source,
			UsesSourceBindingContext = true,
		};
		var target = new MockBindable();
		target.SetBinding(ValueProperty, binding);
		target.SetValue(ValueProperty, "edit");
		Assert.Equal(before + 1, source.GetPropertyChangedInvocationList().Length);
		return (new WeakReference(binding), new WeakReference(target));
	}

	[Fact]
	public void RemovedGetterObservesLateProducerFaultWithoutReportingIt()
	{
		var model = new Model();
		var target = new MockBindable { BindingContext = model };
		var binding = new TypedBinding<Model, string>((source, _, _) => source.Value, 0, null);
		var error = new InvalidOperationException("discarded getter fault");
		var unobserved = false;
		var reported = false;
		EventHandler<UnobservedTaskExceptionEventArgs> onUnobserved = (_, args) =>
		{
			if (args.Exception.InnerException == error)
			{
				unobserved = true;
				args.SetObserved();
			}
		};
		EventHandler<BindingBaseErrorEventArgs> onFailure = (_, args) => reported |= ReferenceEquals(args.Binding, binding);
		var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
		AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
		TaskScheduler.UnobservedTaskException += onUnobserved;
		BindingDiagnostics.BindingFailed += onFailure;
		try
		{
			var producer = FaultProducerAfterRemovingGetter(target, model, binding, error);
			GC.Collect();
			GC.WaitForPendingFinalizers();
			Assert.False(producer.IsAlive);
			Assert.False(unobserved);
			_dispatcher.Drain();
			Assert.False(reported);
			Assert.Equal("default", target.GetValue(ValueProperty));
		}
		finally
		{
			BindingDiagnostics.BindingFailed -= onFailure;
			TaskScheduler.UnobservedTaskException -= onUnobserved;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static WeakReference FaultProducerAfterRemovingGetter(MockBindable target, Model model, BindingBase binding, Exception error)
	{
		var completion = new TaskCompletionSource<string>();
		model.Value = completion.Task;
		var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var previous = SynchronizationContext.Current;
		SynchronizationContext.SetSynchronizationContext(new ObservationContext(stopped));
		try
		{
			target.SetBinding(ValueProperty, binding);
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previous);
		}
		target.RemoveBinding(ValueProperty);
		// Fault only after Observe has finished its cancellation path.
		stopped.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
		Assert.False(completion.Task.IsCompleted);
		completion.SetException(error);
		model.Value = null;
		return new WeakReference(completion.Task);
	}

	sealed class ObservationContext(TaskCompletionSource stopped) : SynchronizationContext
	{
		public override void OperationCompleted() => stopped.SetResult();
	}

	[Fact]
	public async Task AbandonedContextGettersUnsubscribeFromLiveSource()
	{
		var model = new Model();
		var baseline = model.SubscriberCount;
		for (var i = 0; i < 3; i++)
			await CompleteContextGetter(model);

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
		Assert.Equal(baseline, model.SubscriberCount);
		GC.KeepAlive(model);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	async Task CompleteContextGetter(Model model)
	{
		var task = new TaskCompletionSource<string>();
		var binding = new TypedBinding<Model, string>((source, context, token) =>
		{
			context.Listen(source, nameof(Model.Name));
			return task.Task;
		}, 1, null);
		var target = new MockBindable { BindingContext = model };
		var before = model.SubscriberCount;
		target.SetBinding(ValueProperty, binding);
		Assert.Equal(before + 1, model.SubscriberCount);
		task.SetResult("ready");
		await _dispatcher.WaitForDelivery();
		_dispatcher.Drain();
		Assert.Equal("ready", target.GetValue(ValueProperty));
	}

	sealed class BackConverter : IValueConverter
	{
		public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value;
		public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => $"back {value}";
	}

	sealed class Model : INotifyPropertyChanged
	{
		public string Name { get; set; }
		public Task<string> Value { get; set; }
		PropertyChangedEventHandler _propertyChanged;
		public Action OnSubscribe;
		public int SubscriberCount => _propertyChanged?.GetInvocationList().Length ?? 0;
		public event PropertyChangedEventHandler PropertyChanged
		{
			add { _propertyChanged += value; OnSubscribe?.Invoke(); }
			remove { _propertyChanged -= value; }
		}
		public void Raise(string propertyName = nameof(Value)) => _propertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
	}

	sealed class Converter : IValueConverter
	{
		public int Calls;
		public InvalidOperationException Error;
		public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
		{
			Calls++;
			if (Error != null)
				throw Error;
			return value == null ? null : $"converted {value}";
		}
		public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
	}

	sealed class QueueDispatcher : IDispatcherProvider, IDispatcher
	{
		readonly ConcurrentQueue<Action> _queue = new();
		readonly SemaphoreSlim _delivery = new(0);
		public int PendingCount => _queue.Count;
		public IDispatcher GetForCurrentThread() => this;
		public bool IsDispatchRequired { get; set; } = true;
		public Action Reject { get; set; }
		public bool Dispatch(Action action)
		{
			if (Reject is { } reject)
			{
				reject();
				return false;
			}
			_queue.Enqueue(action);
			_delivery.Release();
			return true;
		}
		public bool DispatchDelayed(TimeSpan delay, Action action) => throw new NotSupportedException();
		public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
		public async Task WaitForDelivery() => Assert.True(await _delivery.WaitAsync(TimeSpan.FromSeconds(10)));
		public void Drain()
		{
			while (_queue.TryDequeue(out var action))
			{
				_delivery.Wait(0);
				action();
			}
		}
	}
}
