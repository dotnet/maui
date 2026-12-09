using System;
using System.Globalization;
using System.Threading;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class BindingConverterCultureTests : BaseTestFixture
	{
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
		public void StringFormatUsesExplicitConverterCulture(string currentCultureName, string converterCultureName)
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

				var converter = new NumericConverter();
				var convertedTarget = new MockBindable { BindingContext = viewModel };
				convertedTarget.SetBinding(MockBindable.TextProperty, new Binding(nameof(NumberViewModel.Value), mode: BindingMode.OneWay, converter: converter, stringFormat: "{0:N1}")
				{
					ConverterCulture = converterCulture
				});
				Assert.Equal(expected, convertedTarget.Text);
				Assert.Equal(converterCulture, converter.ConvertCulture);

				var multiTarget = new MockBindable { BindingContext = viewModel };
				multiTarget.SetBinding(MockBindable.TextProperty, new MultiBinding
				{
					Mode = BindingMode.OneWay,
					StringFormat = "{0:N1} / {1:N2}",
					ConverterCulture = converterCulture,
					Bindings = { new Binding(nameof(NumberViewModel.Value)), new Binding(nameof(NumberViewModel.Other)) }
				});
				Assert.Equal(string.Format(converterCulture, "{0:N1} / {1:N2}", viewModel.Value, viewModel.Other), multiTarget.Text);

				var multiConverter = new FirstValueMultiConverter();
				var convertedMultiTarget = new MockBindable { BindingContext = viewModel };
				convertedMultiTarget.SetBinding(MockBindable.TextProperty, new MultiBinding
				{
					Mode = BindingMode.OneWay,
					Converter = multiConverter,
					StringFormat = "{0:N1}",
					ConverterCulture = converterCulture,
					Bindings = { new Binding(nameof(NumberViewModel.Value)) }
				});
				Assert.Equal(expected, convertedMultiTarget.Text);
				Assert.Equal(converterCulture, multiConverter.ConvertCulture);
			}
			finally
			{
				Thread.CurrentThread.CurrentCulture = originalCulture;
				Thread.CurrentThread.CurrentUICulture = originalUICulture;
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

		class NumericConverter : IValueConverter
		{
			public CultureInfo ConvertCulture { get; private set; }

			public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
			{
				ConvertCulture = culture;
				return value;
			}

			public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
		}

		class FirstValueMultiConverter : IMultiValueConverter
		{
			public CultureInfo ConvertCulture { get; private set; }

			public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
			{
				ConvertCulture = culture;
				return values[0];
			}

			public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
		}
	}
}
