using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.UnitTests;
using Xunit;
using Xunit.Sdk;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class MockPlatformView
	{
		string _foo;

		public IList<MockPlatformView> SubViews { get; set; }
		public string Foo
		{
			get
			{
				if (FooGetException != null)
				{
					throw FooGetException;
				}
				return _foo;
			}
			set
			{
				_foo = value;
				FooSet?.Invoke(value);
			}
		}

		internal Exception FooGetException { get; set; }
		internal event Action<string> FooSet;

		public int Bar { get; set; }
		public string Baz { get; set; }

		string cantBeNull = "";
		public string CantBeNull
		{
			get { return cantBeNull; }
			set
			{
				if (value == null)
					throw new NullReferenceException();
				cantBeNull = value;
			}
		}

		public void FireBazChanged()
		{
			BazChanged?.Invoke(this, new TappedEventArgs(null));
		}

		public event EventHandler<TappedEventArgs> BazChanged;

		public event EventHandler SelectedColorChanged;

		MockPlatformColor _selectedColor;
		public MockPlatformColor SelectedColor
		{
			get { return _selectedColor; }
			set
			{
				if (_selectedColor == value)
					return;
				_selectedColor = value;
				SelectedColorChanged?.Invoke(this, EventArgs.Empty);
			}
		}

	}

	class MockPlatformViewWrapper : View
	{
		public MockPlatformView PlatformView { get; }

		public MockPlatformViewWrapper(MockPlatformView platformView)
		{
			PlatformView = platformView;
			platformView.TransferbindablePropertiesToWrapper(this);
		}

		protected override void OnBindingContextChanged()
		{
			PlatformView.SetBindingContext(BindingContext, nv => nv.SubViews);
			base.OnBindingContextChanged();
		}
	}

	public class MockPlatformColor
	{

		public MockPlatformColor(Color color)
		{
			FormsColor = color;
		}

		public Color FormsColor
		{
			get;
			set;
		}
	}

	public static class MockPlatformViewExtensions
	{
		public static View ToView(this MockPlatformView platformView)
		{
			return new MockPlatformViewWrapper(platformView);
		}

		public static void SetBinding(this MockPlatformView target, string targetProperty, BindingBase binding, string updateSourceEventName = null)
		{
			PlatformBindingHelpers.SetBinding(target, targetProperty, binding, updateSourceEventName);
		}

		internal static void SetBinding(this MockPlatformView target, string targetProperty, BindingBase binding, INotifyPropertyChanged propertyChanged)
		{
			PlatformBindingHelpers.SetBinding(target, targetProperty, binding, propertyChanged);
		}

		public static void SetBinding(this MockPlatformView target, BindableProperty targetProperty, BindingBase binding)
		{
			PlatformBindingHelpers.SetBinding(target, targetProperty, binding);
		}

		public static void SetValue(this MockPlatformView target, BindableProperty targetProperty, object value)
		{
			PlatformBindingHelpers.SetValue(target, targetProperty, value);
		}

		public static void SetBindingContext(this MockPlatformView target, object bindingContext, Func<MockPlatformView, IEnumerable<MockPlatformView>> getChild = null)
		{
			PlatformBindingHelpers.SetBindingContext(target, bindingContext, getChild);
		}

		internal static void TransferbindablePropertiesToWrapper(this MockPlatformView target, MockPlatformViewWrapper wrapper)
		{
			PlatformBindingHelpers.TransferBindablePropertiesToWrapper(target, wrapper);
		}
	}

	class MockCustomColorConverter : IValueConverter
	{
		public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
		{
			if (value is Color)
				return new MockPlatformColor((Color)value);
			return value;
		}

		public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
		{
			if (value is MockPlatformColor)
				return ((MockPlatformColor)value).FormsColor;
			return value;
		}
	}

	class MockINPC : INotifyPropertyChanged
	{
		public void FireINPC(object sender, string propertyName)
		{
			PropertyChanged?.Invoke(sender, new PropertyChangedEventArgs(propertyName));
		}

		public event PropertyChangedEventHandler PropertyChanged;
	}

	class MockPlatformBindingListener : IPlatformBindingListener
	{
		PropertyChangedEventHandler _propertyChanged;

		public bool IsDetached { get; private set; }
		public int SubscriberCount { get; private set; }

		public void FireINPC(object sender, string propertyName)
		{
			_propertyChanged?.Invoke(sender, new PropertyChangedEventArgs(propertyName));
		}

		public void Detach() => IsDetached = true;

		public event PropertyChangedEventHandler PropertyChanged
		{
			add
			{
				_propertyChanged += value;
				SubscriberCount++;
			}
			remove
			{
				_propertyChanged -= value;
				SubscriberCount--;
			}
		}
	}

	class ThrowingPlatformBindingConverter : IValueConverter
	{
		readonly Exception _exception;

		public ThrowingPlatformBindingConverter(Exception exception)
		{
			_exception = exception;
		}

		public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => throw _exception;

		public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw _exception;
	}

	class MockVMForPlatformBinding : INotifyPropertyChanged
	{
		string fFoo;
		public string FFoo
		{
			get { return fFoo; }
			set
			{
				fFoo = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("FFoo"));
			}
		}

		int bBar;
		public int BBar
		{
			get { return bBar; }
			set
			{
				bBar = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("BBar"));
			}
		}

		Color cColor;
		public Color CColor
		{
			get { return cColor; }
			set
			{
				if (cColor == value)
					return;
				cColor = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("CColor"));
			}
		}

		public event PropertyChangedEventHandler PropertyChanged;
	}

	class MockVMForNativeBindingReplacement
	{
		public string First { get; set; }
		public string Second { get; set; }
	}


	public class PlatformBindingTests : IDisposable
	{

		public PlatformBindingTests()
		{
			DispatcherProvider.SetCurrent(new DispatcherProviderStub());

			//this should collect the ConditionalWeakTable
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		public void Dispose() => DispatcherProvider.SetCurrent(null);

		[Fact]
		public void SetOneWayBinding()
		{
			var platformView = new MockPlatformView();
			Assert.Null(platformView.Foo);
			Assert.Equal(0, platformView.Bar);

			platformView.SetBinding("Foo", new Binding("FFoo", mode: BindingMode.OneWay));
			platformView.SetBinding("Bar", new Binding("BBar", mode: BindingMode.OneWay));
			Assert.Null(platformView.Foo);
			Assert.Equal(0, platformView.Bar);

			platformView.SetBindingContext(new { FFoo = "Foo", BBar = 42 });
			Assert.Equal("Foo", platformView.Foo);
			Assert.Equal(42, platformView.Bar);
		}

		[Fact]
		public void TwoWayBindingsKeepListenersAliveBeforeFirstNotification()
		{
			var platformView = new MockPlatformView();
			var vm = new MockVMForPlatformBinding();
			platformView.SetBindingContext(vm);

			var fooListener = SetTwoWayBindingAndReturnListener(platformView, "Foo", "FFoo");
			var barListener = SetTwoWayBindingAndReturnListener(platformView, "Bar", "BBar");

			GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
			GC.WaitForPendingFinalizers();
			GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);

			Assert.True(fooListener.IsAlive);
			Assert.True(barListener.IsAlive);

			platformView.Foo = "foo";
			((MockINPC)fooListener.Target).FireINPC(platformView, "Foo");
			platformView.Bar = 42;
			((MockINPC)barListener.Target).FireINPC(platformView, "Bar");

			Assert.Equal("foo", vm.FFoo);
			Assert.Equal(42, vm.BBar);
		}

		[Fact]
		public void RebindingTwoWayBindingReleasesPreviousSourceAndListener()
		{
			var platformView = new MockPlatformView();
			var vm = new MockVMForNativeBindingReplacement();
			platformView.SetBindingContext(vm);

			var firstListener = new MockPlatformBindingListener();
			platformView.SetBinding("Foo", new Binding(nameof(vm.First), BindingMode.TwoWay), firstListener);
			var secondListener = new MockPlatformBindingListener();
			platformView.SetBinding("Foo", new Binding(nameof(vm.Second), BindingMode.TwoWay), secondListener);

			Assert.True(firstListener.IsDetached);
			Assert.Equal(0, firstListener.SubscriberCount);

			platformView.Foo = "updated";
			firstListener.FireINPC(platformView, "Foo");
			Assert.Null(vm.Second);

			secondListener.FireINPC(platformView, "Foo");

			Assert.Null(vm.First);
			Assert.Equal("updated", vm.Second);
		}

		[Theory]
		[InlineData("A", 0)]
		[InlineData("B", 1)]
		public void RebindingOneWayBindingOnlyWritesTheReplacementValue(string nativeValue, int expectedWrites)
		{
			var platformView = new MockPlatformView { Foo = "initial" };
			var vm = new MockVMForNativeBindingReplacement { First = "A", Second = "A" };
			platformView.SetBindingContext(vm);
			platformView.SetBinding("Foo", new Binding(nameof(vm.First), BindingMode.OneWay));
			Assert.Equal("A", platformView.Foo);

			platformView.Foo = nativeValue;
			var writes = new List<string>();
			platformView.FooSet += writes.Add;
			platformView.SetBinding("Foo", new Binding(nameof(vm.Second), BindingMode.OneWay));

			Assert.Equal("A", platformView.Foo);
			Assert.Equal(expectedWrites, writes.Count);
			Assert.All(writes, value => Assert.Equal("A", value));
		}

		[Fact]
		public void RebindingToUnresolvedPathUsesCurrentNativeValueAsFallback()
		{
			var platformView = new MockPlatformView { Foo = "A" };
			platformView.SetBindingContext(new { First = "B" });
			platformView.SetBinding("Foo", new Binding("First", BindingMode.OneWay));
			Assert.Equal("B", platformView.Foo);

			platformView.SetBinding("Foo", new Binding("Missing", BindingMode.OneWay));

			Assert.Equal("B", platformView.Foo);
		}

		[Fact]
		public void BindingSetupFailureDetachesNativeListenerAndRethrowsOriginalException()
		{
			var platformView = new MockPlatformView();
			platformView.SetBindingContext(new { First = "value" });
			var listener = new MockPlatformBindingListener();
			var expectedException = new InvalidOperationException("Converter failed.");
			var binding = new Binding("First", BindingMode.TwoWay, new ThrowingPlatformBindingConverter(expectedException));

			var actualException = Assert.Throws<InvalidOperationException>(() =>
				platformView.SetBinding("Foo", binding, listener));

			Assert.Same(expectedException, actualException);
			Assert.True(listener.IsDetached);
			Assert.Equal(0, listener.SubscriberCount);
		}

		[Fact]
		public void ThrowingNativePropertyGetterDetachesNewListenerAndPreservesPreviousBinding()
		{
			var platformView = new MockPlatformView { Foo = "original" };
			var vm = new MockVMForNativeBindingReplacement { First = "first", Second = "second" };
			platformView.SetBindingContext(vm);
			var existingListener = new MockPlatformBindingListener();
			platformView.SetBinding("Foo", new Binding(nameof(vm.First), BindingMode.TwoWay), existingListener);

			var newListener = new MockPlatformBindingListener();
			var expectedException = new InvalidOperationException("Native getter failed.");
			platformView.FooGetException = expectedException;

			var actualException = Assert.Throws<TargetInvocationException>(() =>
				platformView.SetBinding("Foo", new Binding(nameof(vm.Second), BindingMode.TwoWay), newListener));

			Assert.Same(expectedException, actualException.InnerException);
			Assert.True(newListener.IsDetached);
			Assert.Equal(0, newListener.SubscriberCount);
			Assert.False(existingListener.IsDetached);
			Assert.Equal(1, existingListener.SubscriberCount);

			platformView.FooGetException = null;
			platformView.Foo = "updated";
			existingListener.FireINPC(platformView, "Foo");

			Assert.Equal("updated", vm.First);
			Assert.Equal("second", vm.Second);
		}

		[Fact]
		public void RebindingFromTwoWayToOneWayAllowsNewSourceToUpdateNativeValue()
		{
			var platformView = new MockPlatformView();
			var vm = new MockVMForNativeBindingReplacement { First = "A", Second = "A" };
			platformView.SetBindingContext(vm);
			var listener = new MockINPC();
			platformView.SetBinding("Foo", new Binding(nameof(vm.First), BindingMode.TwoWay), listener);

			platformView.Foo = "B";
			listener.FireINPC(platformView, "Foo");
			platformView.SetBinding("Foo", new Binding(nameof(vm.Second), BindingMode.OneWay));

			Assert.Equal("A", platformView.Foo);
		}

		[Fact]
		public void TwoWayBindingListenersAreCollectedWithPlatformView()
		{
			var references = CreatePlatformViewAndListenerReferences();

			GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
			GC.WaitForPendingFinalizers();
			GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);

			Assert.False(references[0].IsAlive);
			Assert.False(references[1].IsAlive);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference SetTwoWayBindingAndReturnListener(MockPlatformView platformView, string targetProperty, string sourceProperty)
		{
			var listener = new MockINPC();
			platformView.SetBinding(targetProperty, new Binding(sourceProperty, BindingMode.TwoWay), listener);
			return new WeakReference(listener);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference[] CreatePlatformViewAndListenerReferences()
		{
			var platformView = new MockPlatformView();
			var listener = new MockINPC();
			platformView.SetBinding("Foo", new Binding("FFoo", BindingMode.TwoWay), listener);
			return new[] { new WeakReference(platformView), new WeakReference(listener) };
		}

		[Fact]
		public void AttachedPropertiesAreTransferredFromTheBackpack()
		{
			var platformView = new MockPlatformView();
			platformView.SetValue(Grid.ColumnProperty, 3);
			platformView.SetBinding(Grid.RowProperty, new Binding("foo"));

			var view = platformView.ToView();
			view.BindingContext = new { foo = 42 };
			Assert.Equal(3, view.GetValue(Grid.ColumnProperty));
			Assert.Equal(42, view.GetValue(Grid.RowProperty));
		}

		[Fact(Skip = "PlatformBindings aren't used")]
		public void Set2WayBindings()
		{
			var platformView = new MockPlatformView();
			Assert.Null(platformView.Foo);
			Assert.Equal(0, platformView.Bar);

			var vm = new MockVMForPlatformBinding();
			platformView.SetBindingContext(vm);
			var inpc = new MockINPC();
			platformView.SetBinding("Foo", new Binding("FFoo", mode: BindingMode.TwoWay), inpc);
			platformView.SetBinding("Bar", new Binding("BBar", mode: BindingMode.TwoWay), inpc);
			Assert.Null(platformView.Foo);
			Assert.Equal(0, platformView.Bar);
			Assert.Null(vm.FFoo);
			Assert.Equal(0, vm.BBar);

			platformView.Foo = "oof";
			inpc.FireINPC(platformView, "Foo");
			platformView.Bar = -42;
			inpc.FireINPC(platformView, "Bar");
			Assert.Equal("oof", platformView.Foo);
			Assert.Equal(-42, platformView.Bar);
			Assert.Equal("oof", vm.FFoo);
			Assert.Equal(-42, vm.BBar);

			vm.FFoo = "foo";
			vm.BBar = 42;
			Assert.Equal("foo", platformView.Foo);
			Assert.Equal(42, platformView.Bar);
			Assert.Equal("foo", vm.FFoo);
			Assert.Equal(42, vm.BBar);
		}

		[Fact(Skip = "PlatformBindings aren't used")]
		public void Set2WayBindingsWithUpdateSourceEvent()
		{
			var platformView = new MockPlatformView();
			Assert.Null(platformView.Baz);

			var vm = new MockVMForPlatformBinding();
			platformView.SetBindingContext(vm);

			platformView.SetBinding("Baz", new Binding("FFoo", mode: BindingMode.TwoWay), "BazChanged");
			Assert.Null(platformView.Baz);
			Assert.Null(vm.FFoo);

			platformView.Baz = "oof";
			platformView.FireBazChanged();
			Assert.Equal("oof", platformView.Baz);
			Assert.Equal("oof", vm.FFoo);

			vm.FFoo = "foo";
			Assert.Equal("foo", platformView.Baz);
			Assert.Equal("foo", vm.FFoo);
		}

		[Fact(Skip = "PlatformBindings aren't used")]
		public void Set2WayBindingsWithUpdateSourceEventInBindingObject()
		{
			var platformView = new MockPlatformView();
			Assert.Null(platformView.Baz);

			var vm = new MockVMForPlatformBinding();
			platformView.SetBindingContext(vm);

			platformView.SetBinding("Baz", new Binding("FFoo", mode: BindingMode.TwoWay) { UpdateSourceEventName = "BazChanged" });
			Assert.Null(platformView.Baz);
			Assert.Null(vm.FFoo);

			platformView.Baz = "oof";
			platformView.FireBazChanged();
			Assert.Equal("oof", platformView.Baz);
			Assert.Equal("oof", vm.FFoo);

			vm.FFoo = "foo";
			Assert.Equal("foo", platformView.Baz);
			Assert.Equal("foo", vm.FFoo);
		}

		[Fact]
		public void PlatformViewsAreCollected()
		{
			WeakReference wr = null;

			int i = 0;
			Action create = null;
			create = () =>
			{
				if (i++ < 1024)
				{
					create();
					return;
				}

				var platformView = new MockPlatformView();
				platformView.SetBinding("fooBar", new Binding("Foo", BindingMode.TwoWay));
				platformView.SetBinding("Baz", new Binding("Qux", BindingMode.TwoWay), "BazChanged");

				wr = new WeakReference(platformView);
				platformView = null;

			};

			create();

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.False(wr.IsAlive);
		}

		[Fact]
		public void ProxiesAreCollected()
		{
			WeakReference wr = null;

			int i = 0;
			Action create = null;
			create = () =>
			{
				if (i++ < 1024)
				{
					create();
					return;
				}

				var platformView = new MockPlatformView();
				platformView.SetBinding("fooBar", new Binding("Foo", BindingMode.TwoWay));
				platformView.SetBinding("Baz", new Binding("Qux", BindingMode.TwoWay), "BazChanged");

				PlatformBindingHelpers.BindableObjectProxy<MockPlatformView> proxy;
				if (!PlatformBindingHelpers.BindableObjectProxy<MockPlatformView>.BindableObjectProxies.TryGetValue(platformView, out proxy))
					throw new XunitException("Proxy should have been collected.");

				wr = new WeakReference(proxy);
				platformView = null;
			};

			create();

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.False(wr.IsAlive);
		}

		[Fact]
		public void SetBindingContextToSubviews()
		{
			var platformView = new MockPlatformView { SubViews = new List<MockPlatformView>() };
			var platformViewChild = new MockPlatformView();

			platformViewChild.SetBinding("Foo", new Binding("FFoo", mode: BindingMode.OneWay));
			platformViewChild.SetBinding("Bar", new Binding("BBar", mode: BindingMode.OneWay));

			platformView.SubViews.Add(platformViewChild);

			var vm = new MockVMForPlatformBinding();
			platformView.SetBindingContext(vm, v => v.SubViews);

			Assert.Null(platformViewChild.Foo);
			Assert.Equal(0, platformViewChild.Bar);

			platformView.SetBindingContext(new { FFoo = "Foo", BBar = 42 }, v => v.SubViews);
			Assert.Equal("Foo", platformViewChild.Foo);
			Assert.Equal(42, platformViewChild.Bar);
		}

		[Fact]
		public void TestConverterDoesNotThrow()
		{
			var platformView = new MockPlatformView();
			Assert.Null(platformView.Foo);
			Assert.Equal(0, platformView.Bar);
			var vm = new MockVMForPlatformBinding();
			var converter = new MockCustomColorConverter();
			platformView.SetBinding("SelectedColor", new Binding("CColor", converter: converter));
			platformView.SetBindingContext(vm);
		}

		[Fact(Skip = "PlatformBindings aren't used")]
		public void TestConverterWorks()
		{
			var platformView = new MockPlatformView();
			Assert.Null(platformView.Foo);
			Assert.Equal(0, platformView.Bar);
			var vm = new MockVMForPlatformBinding();
			vm.CColor = Colors.Red;
			var converter = new MockCustomColorConverter();
			platformView.SetBinding("SelectedColor", new Binding("CColor", converter: converter));
			platformView.SetBindingContext(vm);
			Assert.Equal(vm.CColor, platformView.SelectedColor.FormsColor);
		}

		[Fact(Skip = "PlatformBindings aren't used")]
		public void TestConverter2WayWorks()
		{
			var platformView = new MockPlatformView();
			Assert.Null(platformView.Foo);
			Assert.Equal(0, platformView.Bar);
			var inpc = new MockINPC();
			var vm = new MockVMForPlatformBinding();
			vm.CColor = Colors.Red;
			var converter = new MockCustomColorConverter();
			platformView.SetBinding("SelectedColor", new Binding("CColor", BindingMode.TwoWay, converter), inpc);
			platformView.SetBindingContext(vm);
			Assert.Equal(vm.CColor, platformView.SelectedColor.FormsColor);

			var newFormsColor = Colors.Blue;
			var newColor = new MockPlatformColor(newFormsColor);
			platformView.SelectedColor = newColor;
			inpc.FireINPC(platformView, nameof(platformView.SelectedColor));

			Assert.Equal(newFormsColor, vm.CColor);

		}

		[Fact(Skip = "PlatformBindings aren't used")]
		public void Binding2WayWithConvertersDoNotLoop()
		{
			var platformView = new MockPlatformView();
			int count = 0;

			platformView.SelectedColorChanged += (o, e) =>
			{
				if (++count > 5)
					throw new XunitException("Probable loop detected");
			};

			var vm = new MockVMForPlatformBinding { CColor = Colors.Red };

			platformView.SetBinding("SelectedColor", new Binding("CColor", BindingMode.TwoWay, new MockCustomColorConverter()), "SelectedColorChanged");
			platformView.SetBindingContext(vm);

			Assert.Equal(1, count);
		}

		[Fact(Skip = "PlatformBindings aren't used")]
		public void ThrowsOnMissingProperty()
		{
			var platformView = new MockPlatformView();
			platformView.SetBinding("Qux", new Binding("Foo"));
			Assert.Throws<InvalidOperationException>(() => platformView.SetBindingContext(new { Foo = 42 }));
		}

		[Fact]
		public void ThrowsOnMissingEvent()
		{
			var platformView = new MockPlatformView();
			Assert.Throws<ArgumentException>(() => platformView.SetBinding("Foo", new Binding("Foo", BindingMode.TwoWay), "missingEvent"));
		}

		[Fact]
		public void OneWayToSourceAppliedOnSetBC()
		{
			var platformView = new MockPlatformView { Foo = "foobar" };
			platformView.SetBinding("Foo", new Binding("FFoo", BindingMode.OneWayToSource));
			var vm = new MockVMForPlatformBinding { FFoo = "qux" };
			platformView.SetBindingContext(vm);
			Assert.Equal("foobar", vm.FFoo);
		}

		[Fact(Skip = "PlatformBindings aren't used")]
		public void DoNotApplyNull()
		{
			var native = new MockPlatformView();
			Assert.NotNull(native.CantBeNull);
			native.SetBinding("CantBeNull", new Binding("FFoo", BindingMode.TwoWay));
			Assert.NotNull(native.CantBeNull);
			native.SetBindingContext(new { FFoo = "foo" });
			Assert.Equal("foo", native.CantBeNull);
		}
	}
}