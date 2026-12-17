using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

[Category("Shadow")]
public class ShadowLifetimeTests : ControlsHandlerTestBase
{
	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task PendingShadowUpdateIgnoresClearedOrRecreatedShadows(bool clear, bool recreate)
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Entry, EntryHandler>()));
		var entry = new Entry
		{
			Text = "Shadow lifecycle",
			WidthRequest = 200,
			HeightRequest = 60,
			Clip = new RoundRectangleGeometry { Rect = new Rect(0, 0, 200, 60), CornerRadius = new CornerRadius(8) },
			Shadow = new Shadow { Brush = Colors.Black, Radius = 5 }
		};
		await CreateHandlerAndAddToWindow<EntryHandler>(entry, async handler =>
		{
			var wrapper = Assert.IsType<WrapperView>(handler.ContainerView);
			await AssertHelpers.AssertEventually(() => wrapper.HasShadow && handler.PlatformView.ActualWidth > 0);

			var update = typeof(WrapperView).GetMethod("UpdateShadowAsync", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(update);
			var pending = Assert.IsAssignableFrom<Task>(update.Invoke(wrapper, null));
			Assert.False(pending.IsCompleted, "The regression requires a mask render pending across shadow disposal.");
			if (clear)
			{
				entry.Shadow = null;
				Assert.False(wrapper.HasShadow);
			}
			if (recreate)
				entry.Shadow = new Shadow { Brush = Colors.Red, Radius = 8 };

			await pending;
			Assert.Equal(!clear || recreate, wrapper.HasShadow);
		});
	}
}
