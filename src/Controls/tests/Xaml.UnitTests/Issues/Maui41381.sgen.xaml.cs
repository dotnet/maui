#nullable enable
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public abstract class Maui41381Observable : INotifyPropertyChanged
{
	public event PropertyChangedEventHandler? PropertyChanged;

	protected void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
	{
		field = value;
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
	}
}

public class Maui41381Inner : Maui41381Observable
{
	string? _name;
	public string? Name { get => _name; set => Set(ref _name, value); }
}

public class Maui41381Child : Maui41381Observable
{
	string? _name;
	public string? Name { get => _name; set => Set(ref _name, value); }

	Maui41381Inner? _inner;
	public Maui41381Inner? Inner { get => _inner; set => Set(ref _inner, value); }

	Maui41381Inner _details = new();
	public Maui41381Inner Details { get => _details; set => Set(ref _details, value); }

	Point _location;
	public Point Location { get => _location; set => Set(ref _location, value); }
}

public class Maui41381Root : Maui41381Observable
{
	Maui41381Child? _child;
	public Maui41381Child? Child { get => _child; set => Set(ref _child, value); }
}

public class Maui41381ViewModel : Maui41381Observable
{
	Maui41381Child? _child;
	public Maui41381Child? Child { get => _child; set => Set(ref _child, value); }

	Maui41381Child? _other;
	public Maui41381Child? Other { get => _other; set => Set(ref _other, value); }

	public Maui41381Root Root { get; } = new();

	public ObservableCollection<string>? Items { get; set; } = new();

	string _fallback = "fallback";
	public string Fallback { get => _fallback; set => Set(ref _fallback, value); }
}

public partial class Maui41381 : ContentPage
{
	public Maui41381() => InitializeComponent();

	[Collection("Issue")]
	public class Tests : IDisposable
	{
		public Tests() => DispatcherProvider.SetCurrent(new DispatcherProviderStub());

		public void Dispose() => DispatcherProvider.SetCurrent(null);

		[Fact]
		internal void MembersAfterNullConditionalAreTracked()
		{
			var vm = new Maui41381ViewModel
			{
				Child = new Maui41381Child
				{
					Name = "child",
					Inner = new Maui41381Inner { Name = "inner" },
					Details = new Maui41381Inner { Name = "details" },
				},
			};
			vm.Root.Child = new Maui41381Child { Name = "root child" };
			var page = new Maui41381(XamlInflator.SourceGen) { BindingContext = vm };

			Assert.Equal("child", page.childName.Text);
			Assert.Equal("inner", page.nestedName.Text);
			Assert.Equal("details", page.mixedName.Text);
			Assert.Equal("root child", page.memberThenConditional.Text);
			Assert.Equal("0", page.itemsCount.Text);
			Assert.Equal("child", page.coalesce.Text);

			vm.Child!.Name = "renamed";
			Assert.Equal("renamed", page.childName.Text);
			Assert.Equal("renamed", page.coalesce.Text);

			vm.Child!.Inner!.Name = "inner renamed";
			Assert.Equal("inner renamed", page.nestedName.Text);

			vm.Child!.Inner = new Maui41381Inner { Name = "new inner" };
			Assert.Equal("new inner", page.nestedName.Text);

			vm.Child!.Details.Name = "details renamed";
			Assert.Equal("details renamed", page.mixedName.Text);

			vm.Child!.Details = new Maui41381Inner { Name = "new details" };
			Assert.Equal("new details", page.mixedName.Text);

			vm.Root.Child!.Name = "root renamed";
			Assert.Equal("root renamed", page.memberThenConditional.Text);

			vm.Items!.Add("item");
			Assert.Equal("1", page.itemsCount.Text);

			vm.Child!.Location = new Point(3, 4);
			Assert.Equal("3", page.valueTypeIntermediate.Text);
		}

		[Fact]
		internal void NullIntermediateDoesNotStopTrackingOtherMembers()
		{
			var vm = new Maui41381ViewModel { Child = null };
			var page = new Maui41381(XamlInflator.SourceGen) { BindingContext = vm };

			Assert.Null(page.childName.Text);
			Assert.Equal("fallback", page.coalesce.Text);

			vm.Fallback = "changed";
			Assert.Equal("changed", page.coalesce.Text);

			var child = new Maui41381Child { Name = "late" };
			vm.Child = child;
			Assert.Equal("late", page.childName.Text);
			Assert.Equal("late", page.coalesce.Text);

			child.Name = "late renamed";
			Assert.Equal("late renamed", page.childName.Text);
			Assert.Equal("late renamed", page.coalesce.Text);
		}

		[Fact]
		internal void NullPathDoesNotStopTrackingIndependentPaths()
		{
			var other = new Maui41381Child { Name = "other" };
			var vm = new Maui41381ViewModel { Child = null, Other = other };
			var page = new Maui41381(XamlInflator.SourceGen) { BindingContext = vm };

			Assert.Equal("other", page.childOrOther.Text);
			Assert.Equal("other", page.otherOrChild.Text);
			Assert.Equal("-1", page.valueTypeIntermediate.Text);

			// Child is null: tracking Other.Name must not be blocked by the null Child path.
			other.Name = "other renamed";
			Assert.Equal("other renamed", page.childOrOther.Text);
			Assert.Equal("other renamed", page.otherOrChild.Text);

			var child = new Maui41381Child { Name = "child" };
			vm.Child = child;
			vm.Other = null;
			Assert.Equal("child", page.childOrOther.Text);
			Assert.Equal("child", page.otherOrChild.Text);

			// Other is null: tracking Child.Name must not be blocked by the null Other path.
			child.Name = "child renamed";
			Assert.Equal("child renamed", page.childOrOther.Text);
			Assert.Equal("child renamed", page.otherOrChild.Text);
		}
	}
}
