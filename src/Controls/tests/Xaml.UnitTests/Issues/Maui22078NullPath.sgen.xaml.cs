#nullable enable
using System;
using System.Collections.Generic;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public class Maui22078NullPathModel
{
	int _marginReads;

	public Maui22078ViewModel Child { get; set; } = null!;

	public Maui22078ViewModel Secondary { get; set; } = null!;

	public bool UsePrimary { get; set; }

	public Func<string> Callback { get; set; } = null!;

	public Func<string, string> ArgumentCallback { get; set; } = null!;

	public Maui22078NullPathModel ArgumentOwner => DelegateOwner!;

	public string[] TextItems { get; set; } = null!;

	public Counter[] Counts { get; } = [new()];

	public record struct Counter
	{
		public int Value { get; private set; }

		public string Increment() => (++Value).ToString();
	}

	public InvalidOperationException? ArgumentFailure { get; set; }

	public int ArgumentReads { get; private set; }

	public int IndexArgument
	{
		get
		{
			ArgumentReads++;
			return ArgumentFailure is { } failure ? throw failure : 0;
		}
	}

	public string Argument => IndexArgument.ToString();

	public string ReadMany(params string[] values) => values[0];

	public Maui22078NullPathModel? DelegateOwner { get; set; }

	public object SelectedItem => Child;

	public IList<Thickness> FirstMargins { get; } = new[] { new Thickness(1) };

	public IList<Thickness> SecondMargins { get; } = new[] { new Thickness(2) };

	public IList<Thickness> Margins => _marginReads++ % 2 == 0 ? FirstMargins : SecondMargins;

	public Maui22078ViewModel[] Items { get; } = [null!];

	public string Format(string value) => $"formatted {value}";

	public Maui22078ViewModel Pick(string _) => Child;

	public Maui22078ViewModel ReadItem() => Child;
}

public static class Maui22078NullPathExtensions
{
	public static Maui22078ViewModel Identity(Maui22078ViewModel child)
		=> child?.ThrowFromGetter == true ? throw new NullReferenceException("static helper") : child!;

	public static string Caption(this Maui22078ViewModel? child) => child?.Value ?? "none";

	public static string Caption(this object? _) => "wrong overload";

	extension(Maui22078ViewModel? child)
	{
		public string Summary => child?.Value ?? "none";
	}
}

public partial class Maui22078NullPath : ContentPage
{
	public Maui22078NullPath() => InitializeComponent();

	[Collection("Issue")]
	public class Tests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void CompiledGettersFallBackWhenAReceiverIsNull(bool methodBinding)
		{
			var page = new Maui22078NullPath();
			var label = methodBinding ? page.MethodLabel : page.ExpressionLabel;

			label.BindingContext = new Maui22078NullPathModel();
			Assert.Equal(methodBinding ? "missing" : null, label.Text);

			label.BindingContext = new Maui22078NullPathModel { Child = new Maui22078ViewModel() };
			Assert.Equal(methodBinding ? "formatted value" : "value", label.Text);
			var ex = Assert.Throws<NullReferenceException>(() =>
				label.BindingContext = new Maui22078NullPathModel { Child = new Maui22078ViewModel { ThrowFromGetter = true } });
			Assert.Equal("boom", ex.Message);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void IndexedAndCompoundGettersFallBackWhenAReceiverIsNull(bool indexed)
		{
			var page = new Maui22078NullPath();
			var label = indexed ? page.IndexedLabel : page.CompoundLabel;
			var source = new Maui22078NullPathModel { Child = new() };
			source.Items[0] = source.Child;
			label.BindingContext = source;
			Assert.Equal(indexed ? "value" : "2", label.Text);

			label.BindingContext = new Maui22078NullPathModel();
			Assert.Null(label.Text);

			source.Child.ThrowFromGetter = true;
			var ex = Assert.Throws<NullReferenceException>(() => label.BindingContext = source);
			Assert.Equal("boom", ex.Message);
		}

		[Fact]
		public void CompoundGetterPreservesAnExceptionBeforeAnUnreachedNullReceiver()
		{
			var page = new Maui22078NullPath();
			var source = new Maui22078NullPathModel();
			source.Items[0] = new Maui22078ViewModel { ThrowFromGetter = true };

			var ex = Assert.Throws<NullReferenceException>(() => page.OrderedLabel.BindingContext = source);
			Assert.Equal("boom", ex.Message);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ExtensionMemberReceivesNull(bool property)
		{
			var page = new Maui22078NullPath();
			var label = property ? page.ExtensionPropertyLabel : page.ExtensionLabel;
			label.BindingContext = new Maui22078NullPathModel();
			Assert.Equal("none", label.Text);

			label.BindingContext = new Maui22078NullPathModel { Child = new() };
			Assert.Equal("value", label.Text);
		}

		[Fact]
		public void NestedConditionalsShortCircuitAndRecover()
		{
			var label = new Maui22078NullPath().NestedConditionalLabel;
			label.BindingContext = new Maui22078NullPathModel();
			Assert.Null(label.Text);
			label.BindingContext = new Maui22078NullPathModel { Child = new() };
			Assert.Null(label.Text);
			label.BindingContext = new Maui22078NullPathModel { Child = new() { Child = new() } };
			Assert.Equal("5", label.Text);
		}

		[Theory]
		[InlineData("coalescing")]
		[InlineData("ternary")]
		[InlineData("cast")]
		[InlineData("switch")]
		public void ComputedReceiversFallBackAndRecover(string expression)
		{
			var page = new Maui22078NullPath();
			var label = expression switch
			{
				"coalescing" => page.CoalescingLabel,
				"ternary" => page.TernaryLabel,
				"cast" => page.CastLabel,
				"switch" => page.SwitchLabel,
				_ => throw new ArgumentOutOfRangeException(nameof(expression)),
			};
			label.BindingContext = new Maui22078NullPathModel { UsePrimary = true };
			Assert.Null(label.Text);

			var child = new Maui22078ViewModel();
			label.BindingContext = new Maui22078NullPathModel { Child = child, UsePrimary = true };
			Assert.Equal("value", label.Text);

			if (expression == "switch")
			{
				label.BindingContext = new Maui22078NullPathModel { Child = child };
				Assert.Null(label.Text);
			}

			child.ThrowFromGetter = true;
			var ex = Assert.Throws<NullReferenceException>(() =>
				label.BindingContext = new Maui22078NullPathModel { Child = child, UsePrimary = true });
			Assert.Equal("boom", ex.Message);
		}

		[Theory]
		[InlineData("direct")]
		[InlineData("parenthesized")]
		[InlineData("conditional")]
		public void DelegateReceiverFallsBackWithoutSwallowingExceptionsFromTheDelegate(string invocation)
		{
			var page = new Maui22078NullPath();
			var label = invocation switch
			{
				"direct" => page.DelegateLabel,
				"parenthesized" => page.ParenthesizedDelegateLabel,
				"conditional" => page.ConditionalDelegateLabel,
				_ => throw new ArgumentOutOfRangeException(nameof(invocation)),
			};
			var source = new Maui22078NullPathModel();
			source.DelegateOwner = source;
			label.BindingContext = source;
			Assert.Null(label.Text);

			source = new Maui22078NullPathModel { Callback = static () => "value" };
			source.DelegateOwner = source;
			label.BindingContext = source;
			Assert.Equal("value", label.Text);

			var failure = new NullReferenceException("delegate body");
			source = new Maui22078NullPathModel { Callback = () => throw failure };
			source.DelegateOwner = source;
			var ex = Assert.Throws<NullReferenceException>(() => label.BindingContext = source);
			Assert.Same(failure, ex);
		}

		[Theory]
		[InlineData("delegate")]
		[InlineData("indexer")]
		[InlineData("params")]
		public void ArgumentIsEvaluatedBeforeCheckingForANullReceiver(string binding)
		{
			var page = new Maui22078NullPath();
			var label = binding switch
			{
				"delegate" => page.ArgumentDelegateLabel,
				"indexer" => page.ArgumentIndexerLabel,
				"params" => page.ArgumentParamsLabel,
				_ => throw new ArgumentOutOfRangeException(nameof(binding)),
			};
			var source = new Maui22078NullPathModel();
			label.BindingContext = source;
			Assert.Null(label.Text);
			Assert.Equal(1, source.ArgumentReads);

			var failure = new InvalidOperationException("argument");
			source = new Maui22078NullPathModel { ArgumentFailure = failure };
			Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => label.BindingContext = source));
		}

		[Fact]
		public void GuardedArrayAccessPreservesMutableElement()
		{
			var label = new Maui22078NullPath().MutableIndexedLabel;
			var source = new Maui22078NullPathModel();
			label.BindingContext = source;
			Assert.Equal("1", label.Text);
			Assert.Equal(1, source.Counts[0].Value);
			Assert.Equal(1, source.ArgumentReads);
		}

		[Theory]
		[InlineData("conditional")]
		[InlineData("instance")]
		[InlineData("static")]
		public void ConditionalAndMethodReceiversFallBackAndRecover(string binding)
		{
			var page = new Maui22078NullPath();
			var conditional = binding == "conditional";
			var label = binding switch
			{
				"conditional" => page.ConditionalLabel,
				"instance" => page.MethodReceiverLabel,
				"static" => page.StaticMethodReceiverLabel,
				_ => throw new ArgumentOutOfRangeException(nameof(binding)),
			};
			label.BindingContext = new Maui22078NullPathModel { Child = conditional ? new() : null! };
			Assert.Null(label.Text);

			var receiver = new Maui22078ViewModel();
			var source = new Maui22078NullPathModel { Child = conditional ? new() { Child = receiver } : receiver };
			label.BindingContext = source;
			Assert.Equal("value", label.Text);

			var failing = new Maui22078ViewModel { ThrowFromGetter = true };
			var ex = Assert.Throws<NullReferenceException>(() =>
				label.BindingContext = new Maui22078NullPathModel { Child = conditional ? new() { Child = failing } : failing });
			Assert.Equal(binding == "static" ? "static helper" : "boom", ex.Message);
		}

		[Theory]
		[InlineData("expression")]
		[InlineData("markup")]
		[InlineData("indexed")]
		[InlineData("conditional")]
		public void CompiledSettersSkipNullReceiversAndRecover(string binding)
		{
			var page = new Maui22078NullPath();
			var entry = binding switch
			{
				"expression" => page.ExpressionEntry,
				"markup" => page.MethodEntry,
				"indexed" => page.IndexedEntry,
				"conditional" => page.ConditionalEntry,
				_ => throw new ArgumentOutOfRangeException(nameof(binding)),
			};
			var child = new Maui22078ViewModel();
			var outer = binding == "conditional" ? new Maui22078ViewModel { Child = child } : child;
			var source = new Maui22078NullPathModel { Child = outer };
			source.Items[0] = child;
			entry.BindingContext = source;
			Assert.Equal("value", entry.Text);

			if (binding == "conditional")
				outer.Child = null!;
			else
				source.Child = null!;
			source.Items[0] = null!;
			entry.Text = "ignored";
			Assert.Equal("value", child.Value);

			source.Child = outer;
			if (binding == "conditional")
				outer.Child = child;
			source.Items[0] = child;
			entry.Text = "written";
			Assert.Equal("written", child.Value);
		}

		[Fact]
		public void StructWritebackReevaluatesTheCollection()
		{
			var slider = new Maui22078NullPath().MarginSlider;
			slider.Maximum = 10;
			var source = new Maui22078NullPathModel();
			slider.BindingContext = source;
			source.FirstMargins[0] = new Thickness(1);
			source.SecondMargins[0] = new Thickness(2);

			slider.Value = 3;

			Assert.Contains((source.FirstMargins[0], source.SecondMargins[0]), new[]
			{
				(new Thickness(1), new Thickness(1, 3, 1, 1)),
				(new Thickness(2, 3, 2, 2), new Thickness(2)),
			});
		}
	}
}
