using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public class Maui22078ViewModel
{
	string _value = "value";

	public bool ThrowFromGetter { get; set; }

	public bool ThrowFromSetter { get; set; }

	public int Count => ThrowFromGetter ? throw new NullReferenceException("boom") : 1;

	public string Caption(int count) => $"value {count}";

	public string Value
	{
		get => ThrowFromGetter ? throw new NullReferenceException("boom") : _value;
		set => _value = ThrowFromSetter ? throw new NullReferenceException("boom") : value;
	}

	public Maui22078ViewModel Child { get; set; }
}

public partial class Maui22078 : ContentPage
{
	public Maui22078() => InitializeComponent();

	// Exceptions that user code throws from a binding surface the same way from compiled (x:DataType) and reflection
	// bindings, and are reported through BindingDiagnostics.
	[Collection("Issue")]
	public class Tests : IDisposable
	{
		readonly bool _diagnostics = RuntimeFeature.EnableMauiDiagnostics;
		readonly List<string> _failures = new();

		public Tests()
		{
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
			BindingDiagnostics.BindingFailed += OnBindingFailed;
		}

		public void Dispose()
		{
			BindingDiagnostics.BindingFailed -= OnBindingFailed;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", _diagnostics);
		}

		void OnBindingFailed(object sender, BindingBaseErrorEventArgs e) =>
			_failures.Add(string.Format(CultureInfo.InvariantCulture, e.Message, e.MessageArgs));

		[Theory]
		[XamlInflatorData]
		internal void GetterExceptionIsThrownAndReported(XamlInflator inflator)
		{
			var page = new Maui22078(inflator);

			var ex = Assert.Throws<NullReferenceException>(() => page.BindingContext = new Maui22078ViewModel { ThrowFromGetter = true });

			Assert.Equal("boom", ex.Message);
			Assert.Contains("Exception thrown from getter: boom", _failures);
		}

		[Theory]
		[XamlInflatorData]
		internal void SetterExceptionIsThrownAndReported(XamlInflator inflator)
		{
			var page = new Maui22078(inflator);
			var vm = new Maui22078ViewModel();
			page.BindingContext = vm;
			Assert.Equal("value", page.ValueEntry.Text);

			vm.ThrowFromSetter = true;
			var ex = Assert.Throws<NullReferenceException>(() => page.ValueEntry.Text = "changed");

			Assert.Equal("boom", ex.Message);
			Assert.Equal("Exception thrown from setter: boom", Assert.Single(_failures));
		}

		[Theory]
		[XamlInflatorData]
		internal void NullObjectInPathIsNotAnError(XamlInflator inflator)
		{
			var page = new Maui22078(inflator);

			page.BindingContext = new Maui22078ViewModel();

			Assert.Equal("value", page.ValueLabel.Text);
			Assert.Null(page.ChildLabel.Text);
			Assert.Empty(_failures);
		}
	}
}
