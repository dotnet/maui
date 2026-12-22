#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	// A ConverterBindingSlim converts as a TypedBinding with the same converter does. Each test applies both and compares them.
	[Collection("Compiled binding compatibility switches")]
	public class ConverterBindingSlimTests : BaseTestFixture
	{
		static readonly BindableProperty<double> DoubleProperty = BindableProperty<double>.Create("Double", typeof(Target));
		static readonly BindableProperty<object> ObjectProperty = BindableProperty<object>.Create("Object", typeof(Target));
		static readonly BindableProperty<string> TextProperty = BindableProperty<string>.Create("Text", typeof(Target), "default");

		sealed class Target : BindableObject { }

		static IBinding Create<TValue, TProperty>(bool slim, BindingMode mode, Func<Model, TValue> getter, Action<Model, TValue>? setter, string path,
			IValueConverter converter, object? parameter = null)
		{
			if (slim)
			{
				TypedBindingSubscriber<Model> subscriber = (Model model, ref TypedBindingListeners listeners) => listeners.Listen(model, path);
				return new ConverterBindingSlim<Model, TValue, TProperty>(mode, converter, parameter,
					mode == BindingMode.OneWayToSource ? null : getter, setter, 1, subscriber);
			}

			return new TypedBinding<Model, TValue>(model => (getter(model), true), setter,
				new[] { Tuple.Create<Func<Model, object?>, string>(static model => model, path) })
			{ Mode = mode, Converter = converter, ConverterParameter = parameter };
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void PassesTheTargetTypeTheParameterAndTheCurrentUICulture(bool slim)
		{
			var culture = CultureInfo.CurrentUICulture;
			CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");
			try
			{
				var converter = new Converter(value => (int)value! * 2.0, value => (int)(double)value! / 2);
				var model = new Model { Number = 2 };
				var target = new Target { BindingContext = model };
				target.SetBinding(DoubleProperty, Create<int, double>(slim, BindingMode.TwoWay, static m => m.Number, static (m, v) => m.Number = v, nameof(Model.Number), converter, "parameter"));

				Assert.Equal(4.0, target.GetValue(DoubleProperty));
				Assert.Equal((typeof(double), "parameter", "de-DE"), converter.LastConvert);

				target.SetValue(DoubleProperty, 10.0);
				Assert.Equal(5, model.Number);
				Assert.Equal((typeof(int), "parameter", "de-DE"), converter.LastConvertBack);
			}
			finally
			{
				CultureInfo.CurrentUICulture = culture;
			}
		}

		// The runtime converts a result of another type, such as a string, as it converts the value of a Binding.
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void ConvertsTheResultToThePropertyType(bool slim)
		{
			var culture = CultureInfo.CurrentCulture;
			CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
			try
			{
				var converter = new Converter(value => $"{value}.5", value => $"{(double)value!:0}");
				var model = new Model { Number = 1 };
				var target = new Target { BindingContext = model };
				target.SetBinding(DoubleProperty, Create<int, double>(slim, BindingMode.TwoWay, static m => m.Number, static (m, v) => m.Number = v, nameof(Model.Number), converter));

				Assert.Equal(1.5, target.GetValue(DoubleProperty));
				model.Update(3);
				Assert.Equal(3.5, target.GetValue(DoubleProperty));

				target.SetValue(DoubleProperty, 7.0);
				Assert.Equal(7, model.Number);
			}
			finally
			{
				CultureInfo.CurrentCulture = culture;
			}
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void DoNothingLeavesTheTargetAndTheSourceUnchanged(bool slim)
		{
			var converter = new Converter(value => (int)value! < 0 ? Binding.DoNothing : (double)(int)value, value => (double)value! > 100 ? Binding.DoNothing : (int)(double)value);
			var model = new Model { Number = -1 };
			var target = new Target { BindingContext = model };
			target.SetValue(DoubleProperty, 42.0);
			target.SetBinding(DoubleProperty, Create<int, double>(slim, BindingMode.TwoWay, static m => m.Number, static (m, v) => m.Number = v, nameof(Model.Number), converter));

			Assert.Equal(42.0, target.GetValue(DoubleProperty));
			model.Update(2);
			Assert.Equal(2.0, target.GetValue(DoubleProperty));
			model.Update(-5);
			Assert.Equal(2.0, target.GetValue(DoubleProperty));

			target.SetValue(DoubleProperty, 200.0);
			Assert.Equal(-5, model.Number);
			target.SetValue(DoubleProperty, 20.0);
			Assert.Equal(20, model.Number);
		}

		// A single binding gives UnsetValue no meaning: it is a value that a double property can't take, and an object one can.
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void UnsetValueIsConvertedAsAnyOtherValue(bool slim)
		{
			var converter = new Converter(_ => BindableProperty.UnsetValue, _ => BindableProperty.UnsetValue);
			var model = new Model { Number = 1 };
			var target = new Target { BindingContext = model };
			target.SetValue(DoubleProperty, 42.0);

			var failures = CollectFailures(() =>
			{
				target.SetBinding(DoubleProperty, Create<int, double>(slim, BindingMode.OneWay, static m => m.Number, null, nameof(Model.Number), converter));
				target.SetBinding(ObjectProperty, Create<int, object>(slim, BindingMode.OneWay, static m => m.Number, null, nameof(Model.Number), converter));
			});

			Assert.Equal(42.0, target.GetValue(DoubleProperty));
			Assert.Same(BindableProperty.UnsetValue, target.GetValue(ObjectProperty));
			Assert.Equal($"'{BindableProperty.UnsetValue}' cannot be converted to type 'System.Double'", Assert.Single(failures));
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void ResultThatCantBeConvertedIsReportedAndSkipped(bool slim)
		{
			var converter = new Converter(_ => "not a number", _ => "not a number");
			var model = new Model { Number = 1 };
			var target = new Target { BindingContext = model };
			target.SetValue(DoubleProperty, 42.0);

			var failures = CollectFailures(() =>
			{
				target.SetBinding(DoubleProperty, Create<int, double>(slim, BindingMode.OneWayToSource, static m => m.Number, static (m, v) => m.Number = v, nameof(Model.Number), converter));
				target.SetValue(DoubleProperty, 43.0);
			});

			Assert.Equal(1, model.Number);
			Assert.Equal(43.0, target.GetValue(DoubleProperty));
			Assert.Equal(["'not a number' cannot be converted to type 'System.Int32'", "'not a number' cannot be converted to type 'System.Int32'"], failures);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void ConverterExceptionsAreReportedAndThrown(bool slim)
		{
			var converter = new Converter(_ => throw new InvalidOperationException("convert"), _ => throw new InvalidOperationException("back"));
			var model = new Model { Text = "a" };
			var target = new Target();
			target.SetBinding(TextProperty, Create<string, string>(slim, BindingMode.TwoWay, static m => m.Text, static (m, v) => m.Text = v, nameof(Model.Text), converter));

			var exception = Assert.Throws<InvalidOperationException>(() => target.BindingContext = model);
			Assert.Equal("convert", exception.Message);

			exception = Assert.Throws<InvalidOperationException>(() => target.SetValue(TextProperty, "b"));
			Assert.Equal("back", exception.Message);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void ConverterExceptionIsReportedAsAConverterFailure(bool slim)
		{
			var converter = new Converter(_ => throw new InvalidOperationException("convert"), _ => null);
			var target = new Target();
			target.SetBinding(TextProperty, Create<string, string>(slim, BindingMode.OneWay, static m => m.Text, null, nameof(Model.Text), converter));

			var failures = CollectFailures(() => Assert.Throws<InvalidOperationException>(() => target.BindingContext = new Model()));

			Assert.Equal("Exception thrown from converter: convert", Assert.Single(failures));
		}

		// A missing key or index of the path gives the default value without calling the converter.
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void PathExceptionAppliesTheDefaultValue(bool slim)
		{
			var converter = new Converter(value => $"<{value}>", value => value);
			var target = new Target { BindingContext = new Model() };
			target.SetValue(TextProperty, "local");
			target.ClearValue(TextProperty);
			target.SetBinding(TextProperty, Create<string, string>(slim, BindingMode.OneWay, static m => m.Items["missing"], null, nameof(Model.Text), converter));

			Assert.Equal("default", target.GetValue(TextProperty));
			Assert.Null(converter.LastConvert);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void NullConverterResultIsWritten(bool slim)
		{
			var converter = new Converter(_ => null, _ => null);
			var model = new Model { Text = "a" };
			var target = new Target { BindingContext = model };
			target.SetBinding(TextProperty, Create<string, string>(slim, BindingMode.OneWay, static m => m.Text, null, nameof(Model.Text), converter));
			Assert.Null(target.GetValue(TextProperty));

			var failures = CollectFailures(() => target.SetBinding(DoubleProperty, Create<string, double>(slim, BindingMode.OneWay, static m => m.Text, null, nameof(Model.Text), converter)));
			Assert.Equal(0.0, target.GetValue(DoubleProperty));
			Assert.Equal("'' cannot be converted to type 'System.Double'", Assert.Single(failures));
		}

		[Fact]
		public void ValidatesTheMode()
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => new ConverterBindingSlim<Model, int, double>(BindingMode.Default, null, null, static m => m.Number));
			Assert.Throws<ArgumentNullException>(() => new ConverterBindingSlim<Model, int, double>(BindingMode.OneWay, null, null));
			Assert.Equal(BindingMode.OneWayToSource, new ConverterBindingSlim<Model, int, double>(BindingMode.OneWayToSource, null, null).Mode);
		}

		[Fact]
		public void SharesTheConverterInstance()
		{
			Assert.Same(ConverterHelper.GetInstance<StatelessConverter>(), ConverterHelper.GetInstance<StatelessConverter>());
		}

		static List<string> CollectFailures(Action action)
		{
			var failures = new List<string>();
			EventHandler<BindingBaseErrorEventArgs> handler = (_, e) => failures.Add(string.Format(CultureInfo.InvariantCulture, e.Message, e.MessageArgs));
			var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
			BindingDiagnostics.BindingFailed += handler;
			try
			{
				action();
			}
			finally
			{
				BindingDiagnostics.BindingFailed -= handler;
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
			}

			return failures;
		}

		sealed class StatelessConverter : IValueConverter
		{
			public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value;
			public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value;
		}

		sealed class Converter(Func<object?, object?> convert, Func<object?, object?> convertBack) : IValueConverter
		{
			public (Type, object?, string)? LastConvert { get; private set; }
			public (Type, object?, string)? LastConvertBack { get; private set; }

			public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
			{
				LastConvert = (targetType, parameter, culture.Name);
				return convert(value);
			}

			public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
			{
				LastConvertBack = (targetType, parameter, culture.Name);
				return convertBack(value);
			}
		}

		sealed class Model : INotifyPropertyChanged
		{
			public int Number { get; set; }
			public string Text { get; set; } = "";
			public Dictionary<string, string> Items { get; } = new();

			static readonly PropertyChangedEventArgs NumberChanged = new(nameof(Number));

			public event PropertyChangedEventHandler? PropertyChanged;

			public void Update(int number)
			{
				Number = number;
				PropertyChanged?.Invoke(this, NumberChanged);
			}
		}
	}
}
