using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class SearchBarUnitTests : VisualElementCommandSourceTests<SearchBar>
	{
		[Fact]
		public void TestConstructor()
		{
			SearchBar searchBar = new SearchBar();

			Assert.Null(searchBar.Placeholder);
			Assert.Null(searchBar.Text);
		}

		[Fact]
		public void ClearButtonVisibilitySupportsBinding()
		{
			var source = new SearchBar();
			var target = new SearchBar { BindingContext = source };
			target.SetBinding(SearchBar.ClearButtonVisibilityProperty, nameof(SearchBar.ClearButtonVisibility));

			Assert.Equal(ClearButtonVisibility.WhileEditing, target.ClearButtonVisibility);
			source.ClearButtonVisibility = ClearButtonVisibility.Never;
			Assert.Equal(ClearButtonVisibility.Never, target.ClearButtonVisibility);
			source.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
			Assert.Equal(ClearButtonVisibility.PlatformDefault, target.ClearButtonVisibility);
			source.ClearButtonVisibility = ClearButtonVisibility.WhileEditing;
			Assert.Equal(ClearButtonVisibility.WhileEditing, target.ClearButtonVisibility);
		}

		[Fact]
		public void PlatformDefaultAllowsTheUnfocusedNativeCancelButton()
		{
			var searchBar = new SearchBar { Text = "search" };
			Assert.False(searchBar.AllowsCancelButton());

			searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
			Assert.True(searchBar.AllowsCancelButton());

			searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
			Assert.False(searchBar.AllowsCancelButton());
		}

		[Fact]
		public void TestContentsChanged()
		{
			SearchBar searchBar = new SearchBar();

			bool thrown = false;

			searchBar.TextChanged += (sender, e) => thrown = true;

			searchBar.Text = "Foo";

			Assert.True(thrown);
		}

		[Fact]
		public void TestSearchButtonPressed()
		{
			SearchBar searchBar = new SearchBar();

			bool thrown = false;
			searchBar.SearchButtonPressed += (sender, e) => thrown = true;

			((ISearchBarController)searchBar).OnSearchButtonPressed();

			Assert.True(thrown);
		}

		[Fact]
		public void TestSearchCommandParameter()
		{
			var searchBar = new SearchBar();

			object param = "Testing";
			object result = null;
			searchBar.SearchCommand = new Command(p => { result = p; });
			searchBar.SearchCommandParameter = param;

			((ISearchBarController)searchBar).OnSearchButtonPressed();

			Assert.Equal(param, result);
		}

		[Theory]
		[InlineData(null, "Text Changed")]
		[InlineData("Initial Text", null)]
		[InlineData("Initial Text", "Text Changed")]
		public void SearchBarTextChangedEventArgs(string initialText, string finalText)
		{
			var searchBar = new SearchBar
			{
				Text = initialText
			};

			SearchBar searchBarFromSender = null;
			string oldText = null;
			string newText = null;

			searchBar.TextChanged += (s, e) =>
			{
				searchBarFromSender = (SearchBar)s;
				oldText = e.OldTextValue;
				newText = e.NewTextValue;
			};

			searchBar.Text = finalText;

			Assert.Equal(searchBar, searchBarFromSender);
			Assert.Equal(initialText, oldText);
			Assert.Equal(finalText, newText);
		}

		class MyCommand : ICommand
		{
			public bool CanExecute(object parameter)
			{
				return true;
			}

			public void Execute(object parameter)
			{
			}

			public event EventHandler CanExecuteChanged;
		}

		[Fact]
		public void DoesNotCrashWithNonCommandICommand()
		{
			var searchBar = new SearchBar();
			searchBar.SearchCommand = new MyCommand();
		}

		protected override BindableProperty IsEnabledProperty => SearchBar.IsEnabledProperty;

		protected override BindableProperty CommandProperty => SearchBar.SearchCommandProperty;

		protected override BindableProperty CommandParameterProperty => SearchBar.SearchCommandParameterProperty;

		protected override SearchBar CreateSource() => new SearchBar();

		protected override void Activate(SearchBar source) => ((ISearchBarController)source).OnSearchButtonPressed();
	}
}
