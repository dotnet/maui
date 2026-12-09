// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

#nullable enable

using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload.AiAssisted;

[Collection("XamlHotReloadTests")]
public partial class BindingAndMarkupHotReloadTests : IDisposable
{
	public BindingAndMarkupHotReloadTests() => DispatcherProvider.SetCurrent(new StubDispatcherProvider());

	public void Dispose() => DispatcherProvider.SetCurrent(null);

	const string PageClass = "TestAiAssisted.MainPage";

	const string PageStub = """
		namespace TestAiAssisted;

		public partial class MainPage : global::Microsoft.Maui.Controls.ContentPage
		{
			private partial void InitializeComponent();

			public MainPage()
			{
				InitializeComponent();
			}
		}
		""";

	const string BindingAndMarkupSource = """
		using System;
		using System.ComponentModel;
		using System.Globalization;
		using Microsoft.Maui.Controls;
		using Microsoft.Maui.Controls.Xaml;

		namespace TestAiAssisted;

		public sealed class TestViewModel
		{
			public string Text { get; set; } = "VM";
		}

		public sealed class Row : INotifyPropertyChanged
		{
			string _a = string.Empty;
			string _b = string.Empty;

			public string A
			{
				get => _a;
				set
				{
					if (_a == value)
						return;
					_a = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(A)));
				}
			}

			public string B
			{
				get => _b;
				set
				{
					if (_b == value)
						return;
					_b = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(B)));
				}
			}

			public event PropertyChangedEventHandler? PropertyChanged;
		}

		public sealed class JoinConverter : IMultiValueConverter
		{
			public int ConvertCount { get; private set; }

			public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
			{
				ConvertCount++;
				var result = $"{values.Length}:";
				for (var index = 0; index < values.Length; index++)
				{
					if (index > 0)
						result += "|";
					result += values[index]?.ToString() ?? "<null>";
				}
				return result;
			}

			public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
				new object[targetTypes.Length];
		}

		public sealed class ShoutExtension : IMarkupExtension<string>
		{
			public string Text { get; set; } = string.Empty;

			public string ProvideValue(IServiceProvider serviceProvider) => Text.ToUpperInvariant();

			object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
		}

		public sealed class ReferenceExtension : IMarkupExtension
		{
			public string Name { get; set; } = string.Empty;

			public object ProvideValue(IServiceProvider serviceProvider) => new TestViewModel { Text = Name };
		}
		""";

	static XamlHotReloadTestHarness CreateHarness([CallerMemberName] string scenarioName = "") =>
		new(scenarioName, PageClass, PageStub, BindingAndMarkupSource);

	[Fact]
	public void TextRegistrationFindsBindingWithoutDependingOnPropertyStoreRepresentation()
	{
		var label = new Label { Text = "initial" };
		Assert.Equal(new TextRegistration(null, 0, false), GetTextRegistration(label));

		var binding = new Binding(nameof(Label.Text), source: new Label { Text = "bound" });
		label.SetBinding(Label.TextProperty, binding);
		Assert.Equal(new TextRegistration(binding, 1, false), GetTextRegistration(label));

		label.RemoveBinding(Label.TextProperty);
		Assert.Equal(new TextRegistration(null, 0, false), GetTextRegistration(label));
	}

	static TextRegistration GetTextRegistration(Label label)
	{
		var getContext = typeof(BindableObject).GetMethod("GetContext", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.NotNull(getContext);
		var context = getContext!.Invoke(label, [Label.TextProperty]);
		Assert.NotNull(context);

		var contextType = context!.GetType();
		var attributes = contextType.GetField("Attributes")?.GetValue(context)?.ToString() ?? string.Empty;
		var bindings = GetBindings(context);
		if (bindings is null)
			return new TextRegistration(null, 0, attributes.Contains("IsDynamicResource", StringComparison.Ordinal));

		var bindingCount = (int)bindings.GetType().GetProperty("Count")!.GetValue(bindings)!;
		var getValue = bindings.GetType().GetMethods()
			.Single(method => method.Name == "GetValue" && !method.IsGenericMethod && method.GetParameters().Length == 0);
		var binding = getValue.Invoke(bindings, null) as BindingBase;
		return new TextRegistration(binding, bindingCount, attributes.Contains("IsDynamicResource", StringComparison.Ordinal));
	}

	// Bindings live in the context's lazily allocated rare state; a context that never had a binding has none.
	static object? GetBindings(object context)
	{
		FieldInfo? rareField = null;
		for (var type = context.GetType(); type is not null && rareField is null; type = type.BaseType)
			rareField = type.GetField("_rare", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
		Assert.NotNull(rareField);

		var rare = rareField!.GetValue(context);
		if (rare is null)
			return null;

		var bindingsField = rare.GetType().GetField("Bindings");
		Assert.NotNull(bindingsField);
		return bindingsField!.GetValue(rare);
	}

	readonly record struct TextRegistration(BindingBase? Binding, int BindingCount, bool IsDynamicResource);

	sealed class StubDispatcher : IDispatcher
	{
		public bool IsDispatchRequired => false;

		public bool Dispatch(Action action)
		{
			action();
			return true;
		}

		public bool DispatchDelayed(TimeSpan delay, Action action)
		{
			action();
			return true;
		}

		public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
	}

	sealed class StubDispatcherProvider : IDispatcherProvider
	{
		public IDispatcher GetForCurrentThread() => new StubDispatcher();
	}
}
