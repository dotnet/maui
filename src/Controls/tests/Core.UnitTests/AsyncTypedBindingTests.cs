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

	public AsyncTypedBindingTests() => DispatcherProvider.SetCurrent(_dispatcher);
	public void Dispose() => DispatcherProvider.SetCurrent(_previousDispatcher);

	static void Listen(Model source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Model.Value));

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
	public void ObservableDeliveryAndConversionUseTheTargetDispatcher()
	{
		var target = new MockBindable { BindingContext = new Model() };
		var currentDispatcher = new QueueDispatcher();
		DispatcherProvider.SetCurrent(currentDispatcher);
		var values = new Values();
		var converter = new Converter();
		target.SetBinding(ValueProperty, new TypedBinding<Model, string>(observableGetter: _ => values, 0, null)
		{
			Converter = converter,
			FallbackValue = "pending",
		});

		values.Next("ready");
		currentDispatcher.Drain();
		Assert.Equal("pending", target.GetValue(ValueProperty));
		Assert.Equal(0, converter.Calls);

		_dispatcher.Drain();
		Assert.Equal("converted ready", target.GetValue(ValueProperty));
		Assert.Equal(1, converter.Calls);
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

	[Fact]
	public void ObservableRebindDisposesAndRejectsLateAndQueuedValues()
	{
		var old = new Values();
		var current = new Values();
		var model = new Model { Stream = old };
		var binding = new TypedBinding<Model, string>(observableGetter: source => source.Stream, 1, Listen);
		var target = new MockBindable { BindingContext = model };
		target.SetBinding(ValueProperty, binding);
		old.Next("queued");
		target.BindingContext = new Model { Stream = current };
		Assert.Equal(1, old.Disposals);
		old.Next("late");
		current.Next("current");
		Assert.Equal("default", target.GetValue(ValueProperty));
		_dispatcher.Drain();
		Assert.Equal("current", target.GetValue(ValueProperty));
		target.RemoveBinding(ValueProperty);
		Assert.Equal(1, current.Disposals);
		current.Next("removed");
		_dispatcher.Drain();
		Assert.Equal("current", target.GetValue(ValueProperty));
	}

	[Fact]
	public void ObservableDisposalCanMoveBindingToAnotherTarget()
	{
		var old = new Values();
		var current = new Values { Initial = "current" };
		var replacement = new Values { Initial = "replacement" };
		var model = new Model { Stream = current };
		var first = new MockBindable { BindingContext = new Model { Stream = old } };
		var second = new MockBindable { BindingContext = model };
		var binding = new TypedBinding<Model, string>(observableGetter: source => source.Stream, 1,
			static (Model source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Model.Stream)));
		old.OnDispose = () => second.SetBinding(ValueProperty, binding);
		first.SetBinding(ValueProperty, binding);

		first.RemoveBinding(ValueProperty);
		_dispatcher.Drain();
		Assert.Equal("current", second.GetValue(ValueProperty));

		model.Stream = replacement;
		model.Raise(nameof(Model.Stream));
		_dispatcher.Drain();
		Assert.Equal(1, current.Disposals);
		Assert.Equal("replacement", second.GetValue(ValueProperty));
	}

	[Fact]
	public void OneTimeDisposesEvenWhenSubscribePublishesSynchronously()
	{
		var values = new Values { Initial = "first" };
		var binding = new TypedBinding<Model, string>(observableGetter: _ => values, 0, null) { Mode = BindingMode.OneTime };
		var target = new MockBindable { BindingContext = new Model() };
		target.SetBinding(ValueProperty, binding);
		Assert.Equal(1, values.Disposals);
		values.Next("second");
		_dispatcher.Drain();
		Assert.Equal("first", target.GetValue(ValueProperty));
	}

	[Fact]
	public void CompletedStreamKeepsLastValueAndIgnoresLaterNotifications()
	{
		var values = new Values();
		var target = new MockBindable { BindingContext = new Model() };
		target.SetBinding(ValueProperty, new TypedBinding<Model, string>(observableGetter: _ => values, 0, null));
		values.Next("last");
		values.Observer.OnCompleted();
		values.Next("invalid");
		_dispatcher.Drain();
		Assert.Equal("last", target.GetValue(ValueProperty));
		Assert.Equal(1, values.Disposals);
	}

	[Theory]
	[InlineData(false, "new")]
	[InlineData(true, "fallback")]
	public void ObservableNotificationsKeepOrderAcrossDispatcherModes(bool fail, string last)
	{
		var values = new Values();
		var target = new MockBindable { BindingContext = new Model() };
		target.SetBinding(ValueProperty, new TypedBinding<Model, string>(observableGetter: _ => values, 0, null)
		{
			FallbackValue = "fallback",
		});
		var delivered = new List<string>();
		target.PropertyChanged += (_, args) =>
		{
			if (args.PropertyName == ValueProperty.PropertyName)
				delivered.Add((string)target.GetValue(ValueProperty));
		};

		values.Next("old");
		_dispatcher.IsDispatchRequired = false;
		if (fail)
			values.Observer.OnError(new InvalidOperationException("stream failed"));
		else
			values.Next("new");
		_dispatcher.Drain();

		Assert.Equal(new[] { "old", last }, delivered);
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

	[Theory]
	[InlineData(false, FailureKind.MissingPath)]
	[InlineData(true, FailureKind.MissingPath)]
	[InlineData(false, FailureKind.Asynchronous)]
	[InlineData(true, FailureKind.Asynchronous)]
	[InlineData(false, FailureKind.Getter)]
	[InlineData(true, FailureKind.Getter)]
	public void MissingPathsUseFallbackWhileAsyncFailuresReportDiagnostics(bool observable, FailureKind failureKind)
	{
		var values = new Values();
		var error = failureKind == FailureKind.Getter
			? (Exception)new InvalidOperationException("getter failure")
			: new NullReferenceException("async failure");
		var binding = observable
			? new TypedBinding<Model, string>(observableGetter: _ => failureKind == FailureKind.Asynchronous ? values : throw error, 0, null)
			: new TypedBinding<Model, string>(asyncGetter: (_, _) => failureKind == FailureKind.Asynchronous ? Task.FromException<string>(error) : throw error, 0, null);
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
			if (observable && failureKind == FailureKind.Asynchronous)
				values.Observer.OnError(error);
			_dispatcher.Drain();
			Assert.Equal("fallback", target.GetValue(ValueProperty));
			Assert.Equal(failureKind == FailureKind.MissingPath ? null : $"Exception thrown from asynchronous binding: {error.Message}", message);
			if (observable && failureKind == FailureKind.Asynchronous)
				Assert.Equal(1, values.Disposals);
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
	public void ClonesHaveIndependentSubscriptions()
	{
		var first = new Values();
		var second = new Values();
		var binding = new TypedBinding<Model, string>(observableGetter: model => model.Stream, 0, null);
		var clone = binding.Clone();
		var left = new MockBindable { BindingContext = new Model { Stream = first } };
		var right = new MockBindable { BindingContext = new Model { Stream = second } };
		left.SetBinding(ValueProperty, binding);
		right.SetBinding(ValueProperty, clone);
		left.RemoveBinding(ValueProperty);
		second.Next("second");
		_dispatcher.Drain();
		Assert.Equal(1, first.Disposals);
		Assert.Equal(0, second.Disposals);
		Assert.Equal("second", right.GetValue(ValueProperty));
		right.RemoveBinding(ValueProperty);
		Assert.Equal(1, second.Disposals);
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
		var target = new MockBindable { BindingContext = new Model() };
		Assert.Throws<InvalidOperationException>(() => target.SetBinding(ValueProperty, binding));
	}

	sealed class Model : INotifyPropertyChanged
	{
		public string Name { get; set; }
		public Task<string> Value { get; set; }
		public IObservable<string> Stream { get; set; }
		public event PropertyChangedEventHandler PropertyChanged;
		public void Raise(string propertyName = nameof(Value)) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
	}

	sealed class Values : IObservable<string>, IDisposable
	{
		public IObserver<string> Observer;
		public int Disposals;
		public string Initial;
		public Action OnDispose;
		public IDisposable Subscribe(IObserver<string> observer)
		{
			Observer = observer;
			if (Initial != null)
				observer.OnNext(Initial);
			return this;
		}
		public void Next(string value) => Observer.OnNext(value);
		public void Dispose()
		{
			Disposals++;
			OnDispose?.Invoke();
		}
	}

	sealed class Converter : IValueConverter
	{
		public int Calls;
		public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
		{
			Calls++;
			return value == null ? null : $"converted {value}";
		}
		public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
	}

	sealed class QueueDispatcher : IDispatcherProvider, IDispatcher
	{
		readonly ConcurrentQueue<Action> _queue = new();
		readonly SemaphoreSlim _delivery = new(0);
		public IDispatcher GetForCurrentThread() => this;
		public bool IsDispatchRequired { get; set; } = true;
		public bool Dispatch(Action action) { _queue.Enqueue(action); _delivery.Release(); return true; }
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
