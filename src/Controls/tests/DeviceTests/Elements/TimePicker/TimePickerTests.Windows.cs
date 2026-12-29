using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.TimePicker)]
public class TimePickerTests : ControlsHandlerTestBase
{
	[Fact]
	public async Task ProgrammaticOpenWorksAgainAfterNativeDismissal()
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			handlers.AddHandler<Controls.TimePicker, TimePickerHandler>()));

		var timePicker = new Controls.TimePicker
		{
			Time = TimeSpan.FromHours(10),
			WidthRequest = 200,
			HeightRequest = 50
		};

		await CreateHandlerAndAddToWindow<TimePickerHandler>(timePicker, async handler =>
		{
			var platformView = handler.PlatformView;
			int closedCount = 0;
			timePicker.Closed += (_, _) => closedCount++;

			var xamlRoot = platformView.XamlRoot;
			try
			{
				timePicker.IsOpen = true;
				await AssertEventually(() => VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot)
					.Any(popup => popup.Child is TimePickerFlyoutPresenter && popup.IsOpen));

				var popup = Assert.Single(VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot),
					popup => popup.Child is TimePickerFlyoutPresenter && popup.IsOpen);
				var presenter = Assert.IsType<TimePickerFlyoutPresenter>(popup.Child);
				presenter.ApplyTemplate();
				var dismissButton = presenter.GetDescendantByName<Microsoft.UI.Xaml.Controls.Button>("DismissButton");
				Assert.NotNull(dismissButton);
				var peer = new ButtonAutomationPeer(dismissButton);
				Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke)).Invoke();

				await AssertEventually(() => !popup.IsOpen && !timePicker.IsOpen && closedCount > 0);
				Assert.Equal(1, closedCount);

				timePicker.IsOpen = true;
				await AssertEventually(() => VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot)
					.Any(popup => popup.Child is TimePickerFlyoutPresenter && popup.IsOpen));
			}
			finally
			{
				foreach (var openPopup in VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot))
				{
					if (openPopup.Child is TimePickerFlyoutPresenter)
						openPopup.IsOpen = false;
				}
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task NativeOpenRaisesOpenedAfterFocusTransition(bool moveFocusInOpened)
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<VerticalStackLayout, LayoutHandler>();
			handlers.AddHandler<Controls.TimePicker, TimePickerHandler>();
			handlers.AddHandler<Entry, EntryHandler>();
		}));

		var timePicker = new Controls.TimePicker
		{
			Time = TimeSpan.FromHours(10),
			WidthRequest = 200,
			HeightRequest = 50
		};
		var entry = new Entry();
		var layout = new VerticalStackLayout { Children = { timePicker, entry } };

		await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
		{
			var platformView = Assert.IsType<TimePickerHandler>(timePicker.Handler).PlatformView;
			int openedCount = 0;
			bool focusMoved = false;
			Exception focusException = null;
			timePicker.Opened += (_, _) =>
			{
				openedCount++;
				if (moveFocusInOpened)
					focusException = Record.Exception(() => { focusMoved = entry.Focus(); });
			};

			try
			{
				Assert.False(timePicker.IsOpen);
				Assert.True(platformView.Focus(FocusState.Programmatic));
				var button = platformView.GetDescendantByName<Microsoft.UI.Xaml.Controls.Button>("FlyoutButton");
				Assert.NotNull(button);
				var peer = new ButtonAutomationPeer(button);
				Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke)).Invoke();

				await AssertEventually(() => openedCount > 0);
				Assert.Equal(1, openedCount);
				Assert.Null(focusException);

				if (moveFocusInOpened)
				{
					Assert.True(focusMoved);
				}
				else
				{
					Assert.True(timePicker.IsOpen);
					var popup = Assert.Single(VisualTreeHelper.GetOpenPopupsForXamlRoot(platformView.XamlRoot),
						popup => popup.Child is TimePickerFlyoutPresenter);
					timePicker.IsOpen = false;
					await AssertEventually(() => !popup.IsOpen);
				}
			}
			finally
			{
				foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(platformView.XamlRoot))
				{
					if (popup.Child is TimePickerFlyoutPresenter)
						popup.IsOpen = false;
				}
			}
		});
	}
}
