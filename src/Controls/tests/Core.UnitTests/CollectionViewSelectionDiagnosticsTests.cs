using System.Collections.Generic;
using Maui.Controls.Sample;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests;

public class CollectionViewSelectionDiagnosticsTests
{
	[Fact]
	public void ChangingOnlySelectionModeNotifiesSelectionDiagnostics()
	{
		var apple = new CollectionViewViewModel.CollectionViewTestItem("Apple", 0);
		var banana = new CollectionViewViewModel.CollectionViewTestItem("Banana", 1);
		var viewModel = new CollectionViewViewModel
		{
			SelectedItem = apple,
			SelectedItems = { apple, banana },
			SelectionMode = SelectionMode.Single
		};
		var changedProperties = new List<string>();
		viewModel.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

		Assert.Equal(1, viewModel.SelectedItemsCount);
		Assert.Equal("Apple", viewModel.SelectedItemText);

		viewModel.SelectionMode = SelectionMode.Multiple;

		Assert.Contains(nameof(CollectionViewViewModel.SelectedItemsCount), changedProperties);
		Assert.Contains(nameof(CollectionViewViewModel.SelectedItemText), changedProperties);
		Assert.Equal(2, viewModel.SelectedItemsCount);
		Assert.Equal("Apple, Banana", viewModel.SelectedItemText);
	}
}
