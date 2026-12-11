using System.Collections.Generic;
using System.ComponentModel;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.UnitTests.Extensions
{
	[System.ComponentModel.Category(TestCategory.Extensions)]
	public class IPickerExtensionTests
	{
		[Fact]
		public void ClearSelectionMapsTheClearedIndexForNonNotifyingPicker()
		{
			var picker = Substitute.For<IPicker, IPickerClearButton>();
			var handler = Substitute.For<IViewHandler>();
			picker.Handler = handler;
			picker.IsEnabled.Returns(true);
			((IPickerClearButton)picker).IsClearButtonVisible.Returns(true);
			picker.SelectedIndex = 1;

			Assert.True(picker.ClearSelection());

			Received.InOrder(() =>
			{
				picker.SelectedIndex = -1;
				handler.UpdateValue(nameof(IPicker.SelectedIndex));
			});
		}

		[Fact]
		public void ClearSelectionDoesNotRemapAfterReplacingTheHandler()
		{
			var picker = Substitute.For<IPicker, IPickerClearButton>();
			var originalHandler = Substitute.For<IViewHandler>();
			var replacementHandler = Substitute.For<IViewHandler>();
			picker.Handler = originalHandler;
			picker.IsEnabled.Returns(true);
			((IPickerClearButton)picker).IsClearButtonVisible.Returns(true);
			picker.SelectedIndex = 1;
			picker.When(p => p.SelectedIndex = -1).Do(_ => picker.Handler = replacementHandler);

			Assert.True(picker.ClearSelection());

			originalHandler.DidNotReceive().UpdateValue(nameof(IPicker.SelectedIndex));
			replacementHandler.DidNotReceive().UpdateValue(nameof(IPicker.SelectedIndex));
		}

		[Fact]
		public void ClearSelectionStillMapsWhenAPropertyNotificationDoesNotUpdateTheHandler()
		{
			var picker = Substitute.For<IPicker, IPickerClearButton, INotifyPropertyChanged>();
			var handler = Substitute.For<IViewHandler>();
			picker.Handler = handler;
			picker.IsEnabled.Returns(true);
			((IPickerClearButton)picker).IsClearButtonVisible.Returns(true);
			picker.SelectedIndex = 1;
			var notifyingPicker = (INotifyPropertyChanged)picker;
			picker.When(p => p.SelectedIndex = -1).Do(_ =>
				notifyingPicker.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(
					picker, new PropertyChangedEventArgs(nameof(IPicker.SelectedIndex))));

			Assert.True(picker.ClearSelection());

			handler.Received(1).UpdateValue(nameof(IPicker.SelectedIndex));
		}

		[Theory]
		[InlineData("Macaque", "Capuchin", "Saki")]
		[InlineData("Baboon", null, "Tamarin")]
		[InlineData]
		public void GetItemsAsArrayReturnsAllItems(params string[] items)
		{
			var picker = CreateMockPicker(items);
			var result = picker.GetItemsAsArray();
			Assert.Equal(items, result);
		}

		[Theory]
		[InlineData("Macaque", "Capuchin", "Saki")]
		[InlineData("Baboon", null, "Tamarin")]
		[InlineData]
		public void GetItemsAsListReturnsAllItems(params string[] items)
		{
			var picker = CreateMockPicker(items);
			var result = picker.GetItemsAsList();
			Assert.Equal(new List<string>(items), result);
		}

		private static IPicker CreateMockPicker(string[] items)
		{
			var picker = Substitute.For<IPicker>();
			picker.GetCount().Returns(items.Length);
			picker.GetItem(Arg.Any<int>()).Returns(x => items[(int)x[0]]);
			return picker;
		}
	}
}
