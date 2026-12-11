#nullable enable
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public class ExpressionListenersItem : INotifyPropertyChanged
{
	string _name;

	public ExpressionListenersItem(string name) => _name = name;

	public string Name
	{
		get => _name;
		set { _name = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name))); }
	}

	public event PropertyChangedEventHandler? PropertyChanged;
}

public record struct ExpressionListenersInfo(string Title);

public class ExpressionListenersDevice
{
	readonly ExpressionListenersItem _configuration = new(" (connected)");

	public bool Connected { get; set; } = true;

	public ExpressionListenersItem Configuration => Connected ? _configuration : throw new InvalidOperationException("The device is disconnected.");
}

public class ExpressionListenersDisposedItem : INotifyPropertyChanged
{
	public string Name => "disposed ";

	public event PropertyChangedEventHandler? PropertyChanged
	{
		add => throw new ObjectDisposedException(nameof(ExpressionListenersDisposedItem));
		remove { }
	}
}

public class ExpressionListenersViewModel : INotifyPropertyChanged
{
	ExpressionListenersItem? _first;
	ExpressionListenersItem _second = new("second");
	ExpressionListenersInfo? _info;
	string _name = "name";

	public ExpressionListenersDevice Device { get; } = new();

	public ExpressionListenersDisposedItem Disposed { get; } = new();

	public ExpressionListenersItem? First
	{
		get => _first;
		set { _first = value; OnPropertyChanged(); }
	}

	public ExpressionListenersItem Second
	{
		get => _second;
		set { _second = value; OnPropertyChanged(); }
	}

	public ExpressionListenersInfo? Info
	{
		get => _info;
		set { _info = value; OnPropertyChanged(); }
	}

	public string Name
	{
		get => _name;
		set { _name = value; OnPropertyChanged(); }
	}

	public event PropertyChangedEventHandler? PropertyChanged;

	void OnPropertyChanged([CallerMemberName] string? propertyName = null)
		=> PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public partial class CSharpExpressionListeners : ContentPage
{
	public CSharpExpressionListeners() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : IDisposable
	{
		public Tests() => DispatcherProvider.SetCurrent(new DispatcherProviderStub());

		public void Dispose() => DispatcherProvider.SetCurrent(null);

		[Fact]
		public void NullObjectInOneMemberChainDoesNotStopObservingTheOthers()
		{
			var vm = new ExpressionListenersViewModel();
			var page = new CSharpExpressionListeners(XamlInflator.SourceGen) { BindingContext = vm };
			Assert.Equal("second", page.chainsLabel.Text);

			vm.Second.Name = "changed";
			Assert.Equal("changed", page.chainsLabel.Text);

			vm.Second = new ExpressionListenersItem("replaced");
			Assert.Equal("replaced", page.chainsLabel.Text);

			vm.First = new ExpressionListenersItem("first");
			Assert.Equal("first", page.chainsLabel.Text);

			vm.First.Name = "first changed";
			Assert.Equal("first changed", page.chainsLabel.Text);
		}

		[Fact]
		public void NullableValueWithoutValueDoesNotStopObservingTheOtherChains()
		{
			var vm = new ExpressionListenersViewModel();
			var page = new CSharpExpressionListeners(XamlInflator.SourceGen) { BindingContext = vm };
			Assert.Equal("name", page.nullableLabel.Text);

			vm.Name = "changed";
			Assert.Equal("changed", page.nullableLabel.Text);

			vm.Info = new ExpressionListenersInfo("title");
			Assert.Equal("title", page.nullableLabel.Text);

			vm.Info = null;
			Assert.Equal("changed", page.nullableLabel.Text);
		}

		[Fact]
		public void MemberThatThrowsInOneChainDoesNotStopObservingTheOthers()
		{
			var vm = new ExpressionListenersViewModel { First = new ExpressionListenersItem("first") };
			var page = new CSharpExpressionListeners(XamlInflator.SourceGen) { BindingContext = vm };
			Assert.Equal("first (connected)", page.throwingLabel.Text);

			vm.Device.Connected = false;
			vm.First = null;
			Assert.Equal("second", page.throwingLabel.Text);

			vm.Second.Name = "changed";
			Assert.Equal("changed", page.throwingLabel.Text);
		}

		[Fact]
		public void ObjectWhoseEventAccessorThrowsDoesNotStopObservingTheOthers()
		{
			var vm = new ExpressionListenersViewModel();
			var page = new CSharpExpressionListeners(XamlInflator.SourceGen) { BindingContext = vm };
			Assert.Equal("disposed second", page.throwingSubscriptionLabel.Text);

			vm.Second.Name = "changed";
			Assert.Equal("disposed changed", page.throwingSubscriptionLabel.Text);

			vm.Second = new ExpressionListenersItem("replaced");
			Assert.Equal("disposed replaced", page.throwingSubscriptionLabel.Text);
		}
	}
}
