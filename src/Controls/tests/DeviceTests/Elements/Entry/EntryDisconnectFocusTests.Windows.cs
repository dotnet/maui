using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using FocusState = Microsoft.UI.Xaml.FocusState;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.Entry)]
public class EntryDisconnectFocusTests : ControlsHandlerTestBase
{
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task UnfocusCanUpdateMappedPropertiesDuringDisconnect(bool useTrigger, bool useContainer)
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Entry, EntryHandler>()));
		var entry = new Entry { Text = "1234", WidthRequest = 200, HeightRequest = 60 };
		if (useContainer)
			entry.Clip = new RectangleGeometry { Rect = new Rect(0, 0, 200, 60) };

		var unfocused = 0;
		entry.Unfocused += (_, _) =>
		{
			unfocused++;
			if (!useTrigger)
				entry.Text = "1,234";
		};
		if (useTrigger)
		{
			var trigger = new Trigger(typeof(Entry)) { Property = VisualElement.IsFocusedProperty, Value = false };
			trigger.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.CornflowerBlue });
			entry.Triggers.Add(trigger);
		}

		await CreateHandlerAndAddToWindow<EntryHandler>(entry, async handler =>
		{
			Assert.True(handler.PlatformView.Focus(FocusState.Programmatic));
			await AssertHelpers.AssertEventually(() => entry.IsFocused);
			((IElementHandler)handler).DisconnectHandler();

			Assert.False(entry.IsFocused);
			Assert.Equal(1, unfocused);
			Assert.Null(((IElementHandler)handler).PlatformView);
			Assert.Equal(useTrigger ? "1234" : "1,234", entry.Text);
			if (useTrigger)
				Assert.Equal(Colors.CornflowerBlue, entry.BackgroundColor);
		});
	}

	[Fact]
	public async Task UnfocusedCanClearHandlerDuringDisconnect()
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Entry, EntryHandler>()));
		var entry = new Entry { Text = "1234", WidthRequest = 200, HeightRequest = 60 };
		var unfocused = 0;

		await CreateHandlerAndAddToWindow<EntryHandler>(entry, async handler =>
		{
			Assert.True(handler.PlatformView.Focus(FocusState.Programmatic));
			await AssertHelpers.AssertEventually(() => entry.IsFocused);

			entry.Unfocused += (_, _) =>
			{
				unfocused++;
				entry.Text = "1,234";
				Assert.Equal("1,234", handler.PlatformView.Text);
				entry.Handler = null;
			};

			((IElementHandler)handler).DisconnectHandler();

			Assert.False(entry.IsFocused);
			Assert.Equal(1, unfocused);
			Assert.Null(entry.Handler);
			Assert.Null(((IElementHandler)handler).PlatformView);
			Assert.Null(((IElementHandler)handler).VirtualView);
		});
	}
}
