using System;
using System.Globalization;
using System.Threading;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class BindingConverterCultureTests : BaseTestFixture
	{
		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void TwoWayDecimalUsesCurrentCulture(bool typed, bool nullable)
		{
			if (nullable)
				AssertTwoWayRoundTrip<decimal?>(2.75m, 3.5m, typed);
			else
				AssertTwoWayRoundTrip(2.75m, 3.5m, typed);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void TwoWayDateTimeUsesCurrentCulture(bool typed, bool nullable)
		{
			var initial = new DateTime(2026, 3, 5);
			var edited = new DateTime(2026, 7, 9);

			if (nullable)
				AssertTwoWayRoundTrip<DateTime?>(initial, edited, typed);
			else
				AssertTwoWayRoundTrip(initial, edited, typed);
		}

		static void AssertTwoWayRoundTrip<T>(T initial, T edited, bool typed)
		{
			var originalCulture = CultureInfo.CurrentCulture;
			var originalUICulture = CultureInfo.CurrentUICulture;

			try
			{
				var culture = CultureInfo.GetCultureInfo("de-DE");
				CultureInfo.CurrentCulture = culture;
				CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
				var viewModel = new RoundTripViewModel<T> { Value = initial };
				var entry = new Entry { BindingContext = viewModel };
				BindingBase binding = typed
					? new TypedBinding<RoundTripViewModel<T>, T>(vm => (vm.Value, true), (vm, value) => vm.Value = value, null)
					: new Binding(nameof(RoundTripViewModel<T>.Value));

				entry.SetBinding(Entry.TextProperty, binding);

				Assert.Equal(initial, viewModel.Value);
				Assert.Equal(Convert.ToString(initial, culture), entry.Text);

				entry.SetValueFromRenderer(Entry.TextProperty, Convert.ToString(edited, culture));

				Assert.Equal(edited, viewModel.Value);
			}
			finally
			{
				CultureInfo.CurrentCulture = originalCulture;
				CultureInfo.CurrentUICulture = originalUICulture;
			}
		}

		class RoundTripViewModel<T>
		{
			public T Value { get; set; }
		}

		[Fact]
		public void BindingConverterCultureOverridesCurrentUICulture()
		{
			var originalCulture = Thread.CurrentThread.CurrentUICulture;

			try
			{
				Thread.CurrentThread.CurrentUICulture = new CultureInfo("en-US");

				var vm = new MockViewModel { Text = "Text" };
				var bindable = new MockBindable { BindingContext = vm };
				bindable.SetBinding(MockBindable.TextProperty, new Binding("Text", converter: new CultureNameConverter())
				{
					ConverterCulture = new CultureInfo("nl-NL")
				});

				Assert.Equal("nl-NL", bindable.Text);

				bindable.SetValueFromRenderer(MockBindable.TextProperty, "Updated");

				Assert.Equal("nl-NL", vm.Text);
			}
			finally
			{
				Thread.CurrentThread.CurrentUICulture = originalCulture;
			}
		}

		[Fact]
		public void TypedBindingConverterCultureOverridesCurrentUICulture()
		{
			var originalCulture = Thread.CurrentThread.CurrentUICulture;

			try
			{
				Thread.CurrentThread.CurrentUICulture = new CultureInfo("en-US");

				var vm = new MockViewModel { Text = "Text" };
				var bindable = new MockBindable { BindingContext = vm };
				bindable.SetBinding(MockBindable.TextProperty, CreateTypedBinding(new CultureInfo("nl-NL")));

				Assert.Equal("nl-NL", bindable.Text);

				bindable.SetValueFromRenderer(MockBindable.TextProperty, "Updated");

				Assert.Equal("nl-NL", vm.Text);
			}
			finally
			{
				Thread.CurrentThread.CurrentUICulture = originalCulture;
			}
		}

		[Fact]
		public void ClonesPreserveExplicitConverterCulture()
		{
			var culture = new CultureInfo("nl-NL");

			var bindingClone = (Binding)new Binding(".", converter: new CultureNameConverter())
			{
				ConverterCulture = culture
			}.Clone();

			var typedBindingClone = (TypedBinding<MockViewModel, string>)CreateTypedBinding(culture).Clone();

			Assert.Same(culture, bindingClone.ConverterCulture);
			Assert.Same(culture, typedBindingClone.ConverterCulture);
		}

		[Fact]
		public void ClonesKeepUnsetConverterCultureDynamic()
		{
			var originalCulture = Thread.CurrentThread.CurrentUICulture;

			try
			{
				Thread.CurrentThread.CurrentUICulture = new CultureInfo("en-US");

				var bindingClone = (Binding)new Binding(".", converter: new CultureNameConverter()).Clone();
				var typedBindingClone = (TypedBinding<MockViewModel, string>)CreateTypedBinding().Clone();

				Thread.CurrentThread.CurrentUICulture = new CultureInfo("nl-NL");

				Assert.Equal("nl-NL", bindingClone.ConverterCulture.Name);
				Assert.Equal("nl-NL", typedBindingClone.ConverterCulture.Name);
			}
			finally
			{
				Thread.CurrentThread.CurrentUICulture = originalCulture;
			}
		}

		[Theory]
		[InlineData("en-US", "de-DE")]
		[InlineData("tr-TR", "en-US")]
		public void StringFormatWithoutConverterUsesExplicitConverterCulture(string currentCultureName, string converterCultureName)
		{
			var originalCulture = Thread.CurrentThread.CurrentCulture;
			var originalUICulture = Thread.CurrentThread.CurrentUICulture;

			try
			{
				Thread.CurrentThread.CurrentCulture = new CultureInfo(currentCultureName);
				Thread.CurrentThread.CurrentUICulture = new CultureInfo(currentCultureName);
				var converterCulture = new CultureInfo(converterCultureName);
				var viewModel = new NumberViewModel { Value = 1234.5, Other = 2.25 };
				var expected = string.Format(converterCulture, "{0:N1}", viewModel.Value);

				var bindingTarget = new MockBindable { BindingContext = viewModel };
				bindingTarget.SetBinding(MockBindable.TextProperty, new Binding(nameof(NumberViewModel.Value), mode: BindingMode.OneWay, stringFormat: "{0:N1}")
				{
					ConverterCulture = converterCulture
				});
				Assert.Equal(expected, bindingTarget.Text);

				var typedTarget = new MockBindable { BindingContext = viewModel };
				typedTarget.SetBinding(MockBindable.TextProperty, new TypedBinding<NumberViewModel, double>(vm => (vm.Value, true), null, null)
				{
					Mode = BindingMode.OneWay,
					StringFormat = "{0:N1}",
					ConverterCulture = converterCulture
				});
				Assert.Equal(expected, typedTarget.Text);

				var multiTarget = new MockBindable { BindingContext = viewModel };
				multiTarget.SetBinding(MockBindable.TextProperty, new MultiBinding
				{
					Mode = BindingMode.OneWay,
					StringFormat = "{0:N1} / {1:N2}",
					ConverterCulture = converterCulture,
					Bindings = { new Binding(nameof(NumberViewModel.Value)), new Binding(nameof(NumberViewModel.Other)) }
				});
				Assert.Equal(string.Format(converterCulture, "{0:N1} / {1:N2}", viewModel.Value, viewModel.Other), multiTarget.Text);
			}
			finally
			{
				Thread.CurrentThread.CurrentCulture = originalCulture;
				Thread.CurrentThread.CurrentUICulture = originalUICulture;
			}
		}

		[Theory]
		[InlineData(nameof(Binding))]
		[InlineData(nameof(TypedBindingBase))]
		[InlineData(nameof(MultiBinding))]
		public void StringFormatAfterConversionKeepsCurrentCulture(string bindingType)
		{
			var originalCulture = CultureInfo.CurrentCulture;
			var originalUICulture = CultureInfo.CurrentUICulture;

			try
			{
				CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
				CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture;
				var converterCulture = CultureInfo.GetCultureInfo("en-US");
				var converter = new ParsingConverter();
				var target = new MockBindable { BindingContext = new MockViewModel { Text = "1234.5" } };
				const string format = "{0:N1}";
				BindingBase binding = bindingType switch
				{
					nameof(Binding) => new Binding(nameof(MockViewModel.Text), BindingMode.OneWay, converter, stringFormat: format)
					{
						ConverterCulture = converterCulture
					},
					nameof(TypedBindingBase) => new TypedBinding<MockViewModel, string>(vm => (vm.Text, true), null, null)
					{
						Mode = BindingMode.OneWay,
						Converter = converter,
						ConverterCulture = converterCulture,
						StringFormat = format
					},
					nameof(MultiBinding) => new MultiBinding
					{
						Mode = BindingMode.OneWay,
						Converter = converter,
						ConverterCulture = converterCulture,
						StringFormat = format,
						Bindings = { new Binding(nameof(MockViewModel.Text)) }
					},
					_ => throw new ArgumentOutOfRangeException(nameof(bindingType))
				};

				target.SetBinding(MockBindable.TextProperty, binding);

				Assert.Equal("1.234,5", target.Text);
			}
			finally
			{
				CultureInfo.CurrentCulture = originalCulture;
				CultureInfo.CurrentUICulture = originalUICulture;
			}
		}

		[Fact]
		public void StringFormatWithoutConverterCultureKeepsCurrentCulture()
		{
			var originalCulture = Thread.CurrentThread.CurrentCulture;
			var originalUICulture = Thread.CurrentThread.CurrentUICulture;

			try
			{
				Thread.CurrentThread.CurrentCulture = new CultureInfo("en-US");
				Thread.CurrentThread.CurrentUICulture = new CultureInfo("de-DE");
				var viewModel = new NumberViewModel { Value = 1234.5 };
				var target = new MockBindable { BindingContext = viewModel };
				target.SetBinding(MockBindable.TextProperty, new Binding(nameof(NumberViewModel.Value), mode: BindingMode.OneWay, stringFormat: "{0:N1}"));

				Assert.Equal("1,234.5", target.Text);

				var typedTarget = new MockBindable { BindingContext = viewModel };
				typedTarget.SetBinding(MockBindable.TextProperty, new TypedBinding<NumberViewModel, double>(vm => (vm.Value, true), null, null)
				{
					Mode = BindingMode.OneWay,
					StringFormat = "{0:N1}"
				});
				Assert.Equal("1,234.5", typedTarget.Text);

				var multiTarget = new MockBindable { BindingContext = viewModel };
				multiTarget.SetBinding(MockBindable.TextProperty, new MultiBinding
				{
					Mode = BindingMode.OneWay,
					StringFormat = "{0:N1}",
					Bindings = { new Binding(nameof(NumberViewModel.Value)) }
				});
				Assert.Equal("1,234.5", multiTarget.Text);
			}
			finally
			{
				Thread.CurrentThread.CurrentCulture = originalCulture;
				Thread.CurrentThread.CurrentUICulture = originalUICulture;
			}
		}

		[Theory]
		[InlineData(nameof(Binding))]
		[InlineData(nameof(TypedBindingBase))]
		[InlineData(nameof(MultiBinding))]
		public void StringFormatWithoutExplicitCultureDoesNotSupplyAFormatProvider(string bindingType)
		{
			var target = new MockBindable { BindingContext = new ProviderSensitiveValue() };
			const string format = "{0}";
			BindingBase binding = bindingType switch
			{
				nameof(Binding) => new Binding(Binding.SelfPath, BindingMode.OneWay, stringFormat: format),
				nameof(TypedBindingBase) => new TypedBinding<ProviderSensitiveValue, ProviderSensitiveValue>(value => (value, true), null, null)
				{
					Mode = BindingMode.OneWay,
					StringFormat = format
				},
				nameof(MultiBinding) => new MultiBinding
				{
					Mode = BindingMode.OneWay,
					StringFormat = format,
					Bindings = { new Binding(Binding.SelfPath) }
				},
				_ => throw new ArgumentOutOfRangeException(nameof(bindingType))
			};

			target.SetBinding(MockBindable.TextProperty, binding);

			Assert.Equal("implicit provider", target.Text);
		}

		static TypedBinding<MockViewModel, string> CreateTypedBinding(CultureInfo culture = null)
		{
			var binding = new TypedBinding<MockViewModel, string>(
				getter: vm => (vm.Text, true),
				setter: (vm, value) => vm.Text = value,
				handlers: new[]
				{
					new Tuple<Func<MockViewModel, object>, string>(vm => vm, nameof(MockViewModel.Text))
				})
			{
				Converter = new CultureNameConverter()
			};

			if (culture is not null)
				binding.ConverterCulture = culture;

			return binding;
		}

		class CultureNameConverter : IValueConverter
		{
			public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => culture.Name;

			public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => culture.Name;
		}

		class NumberViewModel
		{
			public double Value { get; set; }

			public double Other { get; set; }
		}

		class ProviderSensitiveValue : IFormattable
		{
			public string ToString(string format, IFormatProvider formatProvider) =>
				formatProvider is null ? "implicit provider" : "explicit provider";
		}

		class ParsingConverter : IValueConverter, IMultiValueConverter
		{
			public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
				double.Parse((string)value, culture);

			public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();

			public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
				Convert(values[0], targetType, parameter, culture);

			public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
		}
	}
}
