using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Maui9156Layout
{
	public static readonly BindableProperty TagProperty =
		BindableProperty.CreateAttached("Tag", typeof(string), typeof(Maui9156Layout), null,
			defaultValueCreator: static bindable => bindable is Label { ClassId: "throw" }
				? throw new NullReferenceException("attached getter failed")
				: null);

	public static string GetTag(BindableObject bindable) => (string)bindable.GetValue(TagProperty);
	public static void SetTag(BindableObject bindable, string value) => bindable.SetValue(TagProperty, value);
}

public class Maui9156ViewModel
{
	public Label Item { get; set; }
}

public partial class Maui9156 : ContentPage
{
	public Maui9156() => InitializeComponent();

	[Collection("Issue")]
	public class Tests : IDisposable
	{
		public Tests() => DispatcherProvider.SetCurrent(new DispatcherProviderStub());
		public void Dispose() => DispatcherProvider.SetCurrent(null);

		[Theory]
		[XamlInflatorData]
		internal void BindingToAttachedPropertyOfReferencedElement(XamlInflator inflator)
		{
			var page = new Maui9156(inflator);

			Assert.Equal("1", page.rowLabel.Text);
			Grid.SetRow(page.label0, 3);
			Assert.Equal("3", page.rowLabel.Text);
		}

		[Theory]
		[XamlInflatorData]
		internal void BindingToPrefixedAttachedProperty(XamlInflator inflator)
		{
			var page = new Maui9156(inflator);

			Assert.Equal("initial", page.tagLabel.Text);
			Maui9156Layout.SetTag(page.label0, "changed");
			Assert.Equal("changed", page.tagLabel.Text);
			Assert.Equal("changed", page.tagEntry.Text);
		}

		[Theory]
		[XamlInflatorData]
		internal void TwoWayBindingToAttachedPropertyUpdatesSource(XamlInflator inflator)
		{
			var page = new Maui9156(inflator);

			page.tagEntry.Text = "typed";
			Assert.Equal("typed", Maui9156Layout.GetTag(page.label0));
			Assert.Equal("typed", page.tagLabel.Text);
		}

		[Theory]
		[XamlInflatorData]
		internal void BindingToAttachedPropertyInPath(XamlInflator inflator)
		{
			var item = new Label();
			Grid.SetRow(item, 2);
			var page = new Maui9156(inflator) { BindingContext = new Maui9156ViewModel { Item = item } };

			Assert.Equal("2", page.nestedLabel.Text);
			Grid.SetRow(item, 5);
			Assert.Equal("5", page.nestedLabel.Text);
		}

		[Theory]
		[XamlInflatorData]
		internal void BindingThroughAttachedStructProperty(XamlInflator inflator)
		{
			var page = new Maui9156(inflator);
			page.BindingContext = new Maui9156ViewModel();

			var item = new Label();
			AbsoluteLayout.SetLayoutBounds(item, new Graphics.Rect(2, 0, 10, 10));
			page.BindingContext = new Maui9156ViewModel { Item = item };
			Assert.Equal("2", page.boundsXLabel.Text);

			AbsoluteLayout.SetLayoutBounds(item, new Graphics.Rect(5, 0, 10, 10));
			Assert.Equal("5", page.boundsXLabel.Text);
		}

		[Theory]
		[XamlInflatorData]
		internal void BindingUsesRegisteredAttachedPropertyName(XamlInflator inflator)
		{
			var page = new Maui9156(inflator);

			Assert.Equal(bool.TrueString, page.headerIconsLabel.Text);
			PlatformConfiguration.WindowsSpecific.TabbedPage.SetHeaderIconsEnabled(page.label0, false);
			Assert.Equal(bool.FalseString, page.headerIconsLabel.Text);
		}

		[Theory]
		[XamlInflatorData]
		internal void AttachedPropertyGetterExceptionIsThrownAndReported(XamlInflator inflator)
		{
			var page = new Maui9156(inflator);
			var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
			var failures = new List<string>();

			void OnBindingFailed(object sender, BindingBaseErrorEventArgs e) =>
				failures.Add(string.Format(CultureInfo.InvariantCulture, e.Message, e.MessageArgs));

			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
			BindingDiagnostics.BindingFailed += OnBindingFailed;
			try
			{
				var ex = Assert.Throws<NullReferenceException>(() =>
					page.BindingContext = new Maui9156ViewModel { Item = new Label { ClassId = "throw" } });

				Assert.Equal("attached getter failed", ex.Message);
				Assert.Contains("Exception thrown from getter: attached getter failed", failures);
			}
			finally
			{
				BindingDiagnostics.BindingFailed -= OnBindingFailed;
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
			}
		}

		[Theory]
		[XamlInflatorData]
		internal void ReflectionBindingToAttachedPropertyInPath(XamlInflator inflator)
		{
			var item = new Label();
			Grid.SetRow(item, 2);
			var page = new Maui9156(inflator) { BindingContext = new Maui9156ViewModel { Item = item } };

			Assert.IsType<Binding>(page.untypedRowLabel.GetContext(Label.TextProperty).Bindings.GetValue());
			Assert.Equal("2", page.untypedRowLabel.Text);
			Grid.SetRow(item, 5);
			Assert.Equal("5", page.untypedRowLabel.Text);
		}

		[Theory]
		[XamlInflatorData]
		internal void PrefixedAttachedPropertyWithoutDataType(XamlInflator inflator)
		{
			var page = new Maui9156(inflator);

			Assert.Equal("initial", page.untypedTagLabel.Text);
			Maui9156Layout.SetTag(page.label0, "changed");
			Assert.Equal("changed", page.untypedTagLabel.Text);
		}

		[Theory]
		[XamlInflatorData]
		internal void SourceGenCompilesAttachedPropertyBindings(XamlInflator inflator)
		{
			var page = new Maui9156(inflator);

			foreach (var (bindable, property) in new (BindableObject, BindableProperty)[]
			{
				(page.rowLabel, Label.TextProperty),
				(page.tagLabel, Label.TextProperty),
				(page.tagEntry, Entry.TextProperty),
				(page.nestedLabel, Label.TextProperty),
				(page.boundsXLabel, Label.TextProperty),
				(page.headerIconsLabel, Label.TextProperty),
				(page.nestedTagLabel, Label.TextProperty),
				(page.untypedTagLabel, Label.TextProperty),
			})
			{
				var binding = bindable.GetContext(property).Bindings.GetValue();
				if (inflator is XamlInflator.Runtime)
					Assert.IsType<Binding>(binding);
				else
					// A compiled binding: a TypedBinding, or a slim binding to a typed property.
					Assert.IsNotType<Binding>(binding);
			}
		}
	}
}
