#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	/// <summary>
	/// Exceptions that user code (getters, setters and converters) throws surface the same way from reflection and
	/// compiled bindings, and are reported through <see cref="BindingDiagnostics"/>. A null object in the path isn't an
	/// error. See https://github.com/dotnet/maui/issues/22078.
	/// </summary>
	[Collection("Compiled binding compatibility switches")]
	public class BindingExceptionTests : BaseTestFixture
	{
		public enum Kind
		{
			Reflection,
			CompiledHandlers,
			CompiledSubscriber,
		}

		public static IEnumerable<object[]> Kinds()
		{
			foreach (Kind kind in Enum.GetValues(typeof(Kind)))
				yield return new object[] { kind };
		}

		public static IEnumerable<object[]> KindsAndExceptions()
		{
			foreach (Kind kind in Enum.GetValues(typeof(Kind)))
			{
				yield return new object[] { kind, typeof(NullReferenceException) };
				yield return new object[] { kind, typeof(InvalidOperationException) };
				yield return new object[] { kind, typeof(TargetInvocationException) };
			}
		}

		static readonly BindableProperty TextProperty =
			BindableProperty.Create("Text", typeof(string), typeof(MockBindable), "default");

		readonly bool _diagnostics;
		readonly List<string> _failures = new();
		readonly EventHandler<BindingBaseErrorEventArgs> _onFailure;

		public BindingExceptionTests()
		{
			_diagnostics = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
			_onFailure = (_, e) => _failures.Add(string.Format(CultureInfo.InvariantCulture, e.Message, e.MessageArgs));
			BindingDiagnostics.BindingFailed += _onFailure;
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				BindingDiagnostics.BindingFailed -= _onFailure;
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", _diagnostics);
			}

			base.Dispose(disposing);
		}

		static BindingBase CreateValueBinding(Kind kind, BindingMode mode, IValueConverter? converter = null) => kind switch
		{
			Kind.Reflection => new Binding(nameof(ViewModel.Value), mode, converter),
			Kind.CompiledHandlers => new TypedBinding<ViewModel, string?>(
				vm => (vm.Value, true),
				(vm, value) => vm.Value = value,
				new[] { Tuple.Create<Func<ViewModel, object?>, string>(vm => vm, nameof(ViewModel.Value)) }!)
			{ Mode = mode, Converter = converter },
			Kind.CompiledSubscriber => new TypedBinding<ViewModel, string?>(
				vm => (vm.Value, true),
				(vm, value) => vm.Value = value,
				1,
				(ViewModel vm, ref TypedBindingListeners listeners) => listeners.Listen(vm, nameof(ViewModel.Value)))
			{ Mode = mode, Converter = converter },
			_ => throw new ArgumentOutOfRangeException(nameof(kind)),
		};

		// {Binding Child.Value}, with the null-conditional getter shape that the source generators emit.
		static BindingBase CreateChildValueBinding(Kind kind) => kind switch
		{
			Kind.Reflection => new Binding("Child.Value"),
			Kind.CompiledHandlers => new TypedBinding<ViewModel, string?>(
				vm => (vm.Child?.Value, true),
				(vm, value) =>
				{
					if (vm.Child is { } child)
						child.Value = value;
				},
				new[]
				{
					Tuple.Create<Func<ViewModel, object?>, string>(vm => vm, nameof(ViewModel.Child)),
					Tuple.Create<Func<ViewModel, object?>, string>(vm => vm.Child, nameof(ViewModel.Value)),
				}!),
			Kind.CompiledSubscriber => new TypedBinding<ViewModel, string?>(
				vm => (vm.Child?.Value, true),
				(vm, value) =>
				{
					if (vm.Child is { } child)
						child.Value = value;
				},
				2,
				(ViewModel vm, ref TypedBindingListeners listeners) =>
				{
					listeners.Listen(vm, nameof(ViewModel.Child));
					if (vm.Child is { } child)
						listeners.Listen(child, nameof(ViewModel.Value));
				}),
			_ => throw new ArgumentOutOfRangeException(nameof(kind)),
		};

		static Exception CreateException(Type type) => type == typeof(TargetInvocationException)
			? new TargetInvocationException("boom", new InvalidOperationException("inner"))
			: (Exception)Activator.CreateInstance(type, "boom")!;

		[Theory, MemberData(nameof(KindsAndExceptions))]
		public void GetterExceptionIsThrownAndReported(Kind kind, Type exceptionType)
		{
			var vm = new ViewModel { GetterException = CreateException(exceptionType) };
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, CreateValueBinding(kind, BindingMode.OneWay));

			var ex = Assert.Throws(exceptionType, () => bindable.BindingContext = vm);

			Assert.Same(vm.GetterException, ex);
			Assert.Equal("Exception thrown from getter: boom", Assert.Single(_failures));
		}

		[Theory, MemberData(nameof(Kinds))]
		public void GetterExceptionOnPropertyChangedIsThrownAndReported(Kind kind)
		{
			var vm = new ViewModel { Value = "value" };
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, CreateValueBinding(kind, BindingMode.OneWay));
			bindable.BindingContext = vm;
			Assert.Equal("value", bindable.GetValue(TextProperty));

			vm.GetterException = new NullReferenceException("boom");
			var ex = Assert.Throws<NullReferenceException>(() => vm.Raise(nameof(ViewModel.Value)));

			Assert.Same(vm.GetterException, ex);
			Assert.Equal("Exception thrown from getter: boom", Assert.Single(_failures));
		}

		[Theory, MemberData(nameof(KindsAndExceptions))]
		public void SetterExceptionIsThrownAndReported(Kind kind, Type exceptionType)
		{
			var vm = new ViewModel { Value = "value" };
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, CreateValueBinding(kind, BindingMode.TwoWay));
			bindable.BindingContext = vm;

			vm.SetterException = CreateException(exceptionType);
			var ex = Assert.Throws(exceptionType, () => bindable.SetValue(TextProperty, "changed"));

			Assert.Same(vm.SetterException, ex);
			Assert.Equal("Exception thrown from setter: boom", Assert.Single(_failures));

			vm.SetterException = null;
			bindable.SetValue(TextProperty, "retry");
			Assert.Equal("retry", bindable.GetValue(TextProperty));
			Assert.Equal("retry", vm.Value);
		}

		[Theory]
		[InlineData(Kind.CompiledHandlers)]
		[InlineData(Kind.CompiledSubscriber)]
		public void CompiledBindingExceptionSwitchRestoresPreviousHandling(Kind kind)
		{
			const string switchName = "Microsoft.Maui.Controls.SwallowCompiledBindingExceptions";
			AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, true);
			try
			{
				var vm = new ViewModel { Value = "original", GetterException = new ArgumentException("read") };
				var bindable = new MockBindable();
				bindable.SetBinding(TextProperty, CreateValueBinding(kind, BindingMode.TwoWay));
				bindable.BindingContext = vm;
				Assert.Equal("default", bindable.GetValue(TextProperty));

				vm.GetterException = null;
				vm.SetterException = new ArgumentException("rejected");
				bindable.SetValue(TextProperty, "invalid");
				Assert.Equal("original", vm.Value);
				Assert.Equal(new[] { "Exception thrown from getter: read", "Exception thrown from setter: rejected" }, _failures);
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		[Fact]
		public void ReflectionBindingExceptionSwitchRestoresInvocationWrapper()
		{
			const string switchName = "Microsoft.Maui.Controls.PreserveReflectionBindingExceptions";
			AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, true);
			try
			{
				var getterFailure = new ArgumentException("read");
				var setterFailure = new ArgumentException("write");
				var vm = new ViewModel { GetterException = getterFailure };
				var bindable = new MockBindable();
				bindable.SetBinding(TextProperty, CreateValueBinding(Kind.Reflection, BindingMode.TwoWay));
				Assert.Same(getterFailure, Assert.Throws<TargetInvocationException>(() => bindable.BindingContext = vm).InnerException);

				vm.GetterException = null;
				vm.SetterException = setterFailure;
				Assert.Same(setterFailure, Assert.Throws<TargetInvocationException>(() => bindable.SetValue(TextProperty, "changed")).InnerException);
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReflectionIndexerDoesNotUnwrapUserInvocationException(bool preserve)
		{
			const string switchName = "Microsoft.Maui.Controls.PreserveReflectionBindingExceptions";
			AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, preserve);
			try
			{
				var bindable = new MockBindable();
				bindable.SetBinding(TextProperty, new Binding("[0]") { FallbackValue = "fallback" });
				bindable.BindingContext = new List<string>();
				Assert.Equal("fallback", bindable.GetValue(TextProperty));

				var failure = new TargetInvocationException(new IndexOutOfRangeException());
				Assert.Same(failure, Assert.Throws<TargetInvocationException>(
					() => bindable.BindingContext = new ThrowingIndexer(failure)));
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		sealed class ThrowingIndexer(Exception failure)
		{
			public string this[int index] => throw failure;
		}

		[Fact]
		public void RuntimeMetadataFromReflectableTypePreservesUserInvocationException()
		{
			var failure = CreateException(typeof(TargetInvocationException));
			var vm = new ReflectableViewModel { GetterException = failure };
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, CreateValueBinding(Kind.Reflection, BindingMode.TwoWay));
			Assert.Same(failure, Assert.Throws<TargetInvocationException>(() => bindable.BindingContext = vm));

			vm.GetterException = null;
			vm.SetterException = failure;
			Assert.Same(failure, Assert.Throws<TargetInvocationException>(() => bindable.SetValue(TextProperty, "changed")));
			Assert.Equal(new[] { "Exception thrown from getter: boom", "Exception thrown from setter: boom" }, _failures);
		}

		// The source generators emit this setter for a path that can't be written. Like a reflection binding to a read-only
		// property, the binding reports it and doesn't throw.
		[Fact]
		public void GeneratedReadOnlySetterIsReportedAndNotThrown()
		{
			var vm = new ViewModel { Value = "value" };
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, new TypedBinding<ViewModel, string?>(
				vm => (vm.Value, true),
				TypedBinding<ViewModel, string?>.ReadOnlySetter,
				1,
				(ViewModel vm, ref TypedBindingListeners listeners) => listeners.Listen(vm, nameof(ViewModel.Value)))
			{ Mode = BindingMode.TwoWay });
			bindable.BindingContext = vm;
			_failures.Clear();

			bindable.SetValue(TextProperty, "changed");

			Assert.Equal("value", vm.Value);
			Assert.Equal("Exception thrown from setter: Cannot set value on the source object.", Assert.Single(_failures));
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void UnmarkedReadOnlySetterRequiresCompatibilitySwitch(bool subscriber, bool swallow)
		{
			var vm = new ViewModel { Value = "value" };
			var bindable = new MockBindable();
			Func<ViewModel, (string? value, bool success)> getter = static source => (source.Value, true);
			Action<ViewModel, string?> setter = static (_, _) => throw new InvalidOperationException("Cannot set value on the source object.");
			var binding = subscriber
				? new TypedBinding<ViewModel, string?>(getter, setter, 1,
					(ViewModel source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(ViewModel.Value)))
				: new TypedBinding<ViewModel, string?>(getter, setter,
					new[] { Tuple.Create<Func<ViewModel, object?>, string>(source => source, nameof(ViewModel.Value)) }!);
			binding.Mode = BindingMode.TwoWay;
			bindable.SetBinding(TextProperty, binding);

			const string key = "Microsoft.Maui.Controls.SwallowCompiledBindingExceptions";
			AppContext.TryGetSwitch(key, out var previous);
			try
			{
				AppContext.SetSwitch(key, true);
				bindable.BindingContext = vm;
				_failures.Clear();
				AppContext.SetSwitch(key, swallow);
				if (swallow)
					bindable.SetValue(TextProperty, "changed");
				else
					Assert.Throws<InvalidOperationException>(() => bindable.SetValue(TextProperty, "changed"));
			}
			finally
			{
				AppContext.SetSwitch(key, previous);
			}

			Assert.Equal("value", vm.Value);
			Assert.Equal("Exception thrown from setter: Cannot set value on the source object.", Assert.Single(_failures));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void WritableDelegateThrowingReadOnlyMessageIsThrownAndReported(bool subscriber)
		{
			const string message = "Cannot set value on the source object.";
			Func<ViewModel, (string? value, bool success)> getter = static source => (source.Value, true);
			Action<ViewModel, string?> setter = static (source, value) =>
			{
				if (value == "invalid")
					throw new InvalidOperationException(message);
				source.Value = value;
			};
			var binding = subscriber
				? new TypedBinding<ViewModel, string?>(getter, setter, 1, null)
				: new TypedBinding<ViewModel, string?>(getter, setter, null!);
			binding.Mode = BindingMode.TwoWay;
			var vm = new ViewModel { Value = "original" };
			var bindable = new MockBindable { BindingContext = vm };
			bindable.SetBinding(TextProperty, binding);
			bindable.SetValue(TextProperty, "valid");
			Assert.Equal("valid", vm.Value);

			Assert.Equal(message, Assert.Throws<InvalidOperationException>(() => bindable.SetValue(TextProperty, "invalid")).Message);
			Assert.Equal($"Exception thrown from setter: {message}", Assert.Single(_failures));
		}

		[Theory, MemberData(nameof(Kinds))]
		public void WritableSetterExceptionWithReadOnlyMessageIsThrownAndReported(Kind kind)
		{
			const string message = "Cannot set value on the source object.";
			var failure = new InvalidOperationException(message);
			var vm = new ViewModel { Value = "value" };
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, CreateValueBinding(kind, BindingMode.TwoWay));
			bindable.BindingContext = vm;
			vm.SetterException = failure;

			Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => bindable.SetValue(TextProperty, "changed")));
			Assert.Equal($"Exception thrown from setter: {message}", Assert.Single(_failures));
		}

		[Theory, MemberData(nameof(Kinds))]
		public void ConverterExceptionIsThrownAndReported(Kind kind)
		{
			var converter = new ThrowingConverter { ConvertException = new NullReferenceException("boom") };
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, CreateValueBinding(kind, BindingMode.OneWay, converter));

			var ex = Assert.Throws<NullReferenceException>(() => bindable.BindingContext = new ViewModel { Value = "value" });

			Assert.Same(converter.ConvertException, ex);
			Assert.Equal("Exception thrown from converter: boom", Assert.Single(_failures));
		}

		[Theory, MemberData(nameof(Kinds))]
		public void ConvertBackExceptionIsThrownAndReported(Kind kind)
		{
			var converter = new ThrowingConverter();
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, CreateValueBinding(kind, BindingMode.TwoWay, converter));
			bindable.BindingContext = new ViewModel { Value = "value" };

			converter.ConvertBackException = new InvalidOperationException("boom");
			var ex = Assert.Throws<InvalidOperationException>(() => bindable.SetValue(TextProperty, "changed"));

			Assert.Same(converter.ConvertBackException, ex);
			Assert.Equal("Exception thrown from converter: boom", Assert.Single(_failures));
		}

		[Theory, MemberData(nameof(Kinds))]
		public void NullObjectInPathIsNotAnError(Kind kind)
		{
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, CreateChildValueBinding(kind));

			var vm = new ViewModel();
			bindable.BindingContext = vm;
			Assert.NotEqual("child", bindable.GetValue(TextProperty));

			vm.Child = new ViewModel { Value = "child" };
			Assert.Equal("child", bindable.GetValue(TextProperty));

			vm.Child = null;
			Assert.NotEqual("child", bindable.GetValue(TextProperty));
			Assert.Empty(_failures);
		}

		[Theory, MemberData(nameof(Kinds))]
		public void NullObjectInPathDoesNotWriteTheSource(Kind kind)
		{
			var binding = CreateChildValueBinding(kind);
			binding.Mode = BindingMode.TwoWay;
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, binding);
			bindable.BindingContext = new ViewModel();

			bindable.SetValue(TextProperty, "changed");

			Assert.Equal("changed", bindable.GetValue(TextProperty));
			Assert.Empty(_failures);
		}

		// {Binding Child.Value} written by hand, or generated by an older version of the generators: the getter and setter
		// dereference the objects of the path without checking them.
		static TypedBinding<ViewModel, string?> CreateUncheckedChildValueBinding(bool withHandlers) => new(
			vm => (vm.Child!.Value, true),
			(vm, value) => vm.Child!.Value = value,
			withHandlers
				? new[]
				{
					Tuple.Create<Func<ViewModel, object?>, string>(vm => vm, nameof(ViewModel.Child)),
					Tuple.Create<Func<ViewModel, object?>, string>(vm => vm.Child, nameof(ViewModel.Value)),
				}!
				: null!)
		{ Mode = BindingMode.TwoWay, FallbackValue = "fallback" };

		[Theory, InlineData(true), InlineData(false)]
		public void UncheckedNullObjectInPathIsNotAnError(bool withHandlers)
		{
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, CreateUncheckedChildValueBinding(withHandlers));

			bindable.BindingContext = new ViewModel();
			Assert.Equal("fallback", bindable.GetValue(TextProperty));

			bindable.SetValue(TextProperty, "changed");
			Assert.Equal("changed", bindable.GetValue(TextProperty));
			Assert.Empty(_failures);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void CompiledOneTimeBindingDoesNotRereadMissingReceiver(bool swallow)
		{
			const string switchName = "Microsoft.Maui.Controls.SwallowCompiledBindingExceptions";
			AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, swallow);
			try
			{
				var target = new MockBindable();
				target.SetBinding(TextProperty, Binding.Create(static (AlternatingSource vm) => vm.Child.Value,
					mode: BindingMode.OneTime, fallbackValue: "fallback"));
				var source = new AlternatingSource();
				target.BindingContext = source;
				Assert.Equal("fallback", target.GetValue(TextProperty));
				Assert.Equal(1, source.Reads);
				target.BindingContext = null;
				target.BindingContext = source;
				Assert.Equal("live", target.GetValue(TextProperty));
				Assert.Equal(2, source.Reads);
				Assert.Empty(_failures);
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		public sealed class AlternatingSource
		{
			public int Reads { get; private set; }
			public AlternatingChild Child => Reads++ % 2 == 0 ? null! : new();
			// Declared nullable, so that the generator creates a TypedBinding, which skips the null object of the path.
			public AlternatingChild? MaybeChild => Reads++ % 2 == 0 ? null : new();
		}

		public sealed class AlternatingChild
		{
			public string Value => "live";
			public int Angle => 42;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TargetTypedOneTimeBindingDoesNotRereadMissingReceiver(bool swallow)
		{
			const string switchName = "Microsoft.Maui.Controls.SwallowCompiledBindingExceptions";
			AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, swallow);
			try
			{
				var target = new Label();
#pragma warning disable CS8602 // The binding skips the null object.
				target.SetBinding(VisualElement.RotationProperty, static (AlternatingSource vm) => vm.MaybeChild.Angle, BindingMode.OneTime);
#pragma warning restore CS8602
				var source = new AlternatingSource();
				target.BindingContext = source;
				Assert.Equal(0d, target.Rotation);
				Assert.Equal(1, source.Reads);
				target.BindingContext = null;
				target.BindingContext = source;
				Assert.Equal(42d, target.Rotation);
				Assert.Equal(2, source.Reads);
				Assert.Empty(_failures);
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		[Fact]
		public void CompiledOneWayBindingDoesNotReportMissingMethodArgumentReceiver()
		{
			var target = new MockBindable();
			target.SetBinding(TextProperty, Binding.Create(static (ViewModel vm) => vm.Pick(vm.RequiredChild.Value).Value,
				mode: BindingMode.OneWay, fallbackValue: "fallback"));
			var source = new ViewModel { Value = "live" };

			target.BindingContext = source;
			Assert.Equal("fallback", target.GetValue(TextProperty));
			Assert.Empty(_failures);

			source.Child = new ViewModel { Value = "argument" };
			source.Raise(nameof(ViewModel.RequiredChild));
			Assert.Equal("live", target.GetValue(TextProperty));
			Assert.Empty(_failures);
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		public void OneTimeBindingWithNoHandlerEntriesFallsBackForNullPath(int handlerCount)
		{
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, new TypedBinding<ViewModel, string?>(
				static vm => (vm.Child!.Value, true),
				setter: null!,
				handlers: new Tuple<Func<ViewModel, object>, string>[handlerCount])
			{ Mode = BindingMode.OneTime, FallbackValue = "fallback" });

			bindable.BindingContext = new ViewModel();
			Assert.Equal("fallback", bindable.GetValue(TextProperty));
			Assert.Empty(_failures);

			bindable.BindingContext = new ViewModel { Child = new ViewModel { Value = "child" } };
			Assert.Equal("child", bindable.GetValue(TextProperty));
		}

		[Fact]
		public void UncheckedPathRethrowsNullReferenceExceptionOfUserCode()
		{
			var child = new ViewModel { GetterException = new NullReferenceException("boom") };
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, CreateUncheckedChildValueBinding(withHandlers: true));

			var ex = Assert.Throws<NullReferenceException>(() => bindable.BindingContext = new ViewModel { Child = child });
			Assert.Same(child.GetterException, ex);
			Assert.Equal("Exception thrown from getter: boom", Assert.Single(_failures));

			child.GetterException = null;
			child.SetterException = new NullReferenceException("boom");
			ex = Assert.Throws<NullReferenceException>(() => bindable.SetValue(TextProperty, "changed"));
			Assert.Same(child.SetterException, ex);
			Assert.Equal("Exception thrown from setter: boom", _failures[1]);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void LegacyPathProbeRunsAfterUserCodeUnwinds(bool fromTarget)
		{
			var failure = new NullReferenceException("boom");
			var child = new ViewModel { Value = "original" };
			var root = new ViewModel { Child = child };
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, CreateUncheckedChildValueBinding(withHandlers: true));
			bindable.BindingContext = root;
			child.BeforeValueAccess = () =>
			{
				root._child = null;
				try
				{
					throw failure;
				}
				finally
				{
					root._child = child;
				}
			};

			var actual = Assert.Throws<NullReferenceException>(() =>
			{
				if (fromTarget)
					bindable.SetValue(TextProperty, "changed");
				else
					child.Raise(nameof(ViewModel.Value));
			});
			Assert.Same(failure, actual);
			Assert.Equal($"Exception thrown from {(fromTarget ? "setter" : "getter")}: boom", Assert.Single(_failures));
		}

		[Fact]
		public void DiagnosticFailureDoesNotReplaceAccessorException()
		{
			var failure = new InvalidOperationException("accessor");
			EventHandler<BindingBaseErrorEventArgs> onFailure = (_, _) => throw new InvalidOperationException("diagnostics");
			BindingDiagnostics.BindingFailed += onFailure;
			try
			{
				var vm = new ViewModel { GetterException = failure };
				var bindable = new MockBindable();
				bindable.SetBinding(TextProperty, CreateValueBinding(Kind.CompiledHandlers, BindingMode.TwoWay));

				Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => bindable.BindingContext = vm));
				vm.GetterException = null;
				vm.SetterException = failure;
				Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => bindable.SetValue(TextProperty, "changed")));
			}
			finally
			{
				BindingDiagnostics.BindingFailed -= onFailure;
			}
		}

		sealed class ThrowingConverter : IValueConverter
		{
			public Exception? ConvertException { get; set; }

			public Exception? ConvertBackException { get; set; }

			public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
				ConvertException is { } ex ? throw ex : value;

			public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
				ConvertBackException is { } ex ? throw ex : value;
		}

		sealed class ReflectableViewModel : ViewModel, IReflectableType
		{
			public TypeInfo GetTypeInfo() => typeof(ViewModel).GetTypeInfo();
		}

		public class ViewModel : INotifyPropertyChanged
		{
			string? _value;
			internal ViewModel? _child;

			public event PropertyChangedEventHandler? PropertyChanged;

			public Exception? GetterException { get; set; }

			public Exception? SetterException { get; set; }

			internal Action? BeforeValueAccess { get; set; }

			public string? Value
			{
				get
				{
					BeforeValueAccess?.Invoke();
					return GetterException is { } ex ? throw ex : _value;
				}
				set
				{
					BeforeValueAccess?.Invoke();
					if (SetterException is { } ex)
						throw ex;
					_value = value;
					Raise();
				}
			}

			public ViewModel? Child
			{
				get => _child;
				set
				{
					_child = value;
					Raise();
				}
			}

			public ViewModel Pick(string? _) => this;

			public ViewModel RequiredChild => _child!;

			public void Raise([CallerMemberName] string? propertyName = null) =>
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
		}
	}
}
