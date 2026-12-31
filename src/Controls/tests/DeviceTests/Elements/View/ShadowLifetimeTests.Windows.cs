using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Xunit;
using Canvas = Microsoft.UI.Xaml.Controls.Canvas;
using VisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;

namespace Microsoft.Maui.DeviceTests;

[Category("Shadow")]
public class ShadowLifetimeTests : ControlsHandlerTestBase
{
	[Fact]
	public async Task ReconnectingDuringInitialMaskRenderAttachesShadowSprite()
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Entry, EntryHandler>()));
		var entry = new Entry
		{
			Text = "Reconnect during shadow creation",
			WidthRequest = 200,
			HeightRequest = 60,
			Clip = new RoundRectangleGeometry { Rect = new Rect(0, 0, 200, 60), CornerRadius = new CornerRadius(8) }
		};
		await CreateHandlerAndAddToWindow<EntryHandler>(entry, async handler =>
		{
			var wrapper = Assert.IsType<WrapperView>(handler.ContainerView);
			var originalChild = handler.PlatformView;
			await AssertHelpers.AssertEventually(() => originalChild.ActualWidth > 0 && originalChild.ActualHeight > 0
				&& ElementCompositionPreview.GetElementVisual(originalChild).Clip is not null);

			entry.Shadow = new Shadow { Brush = Colors.Black, Radius = 5 };
			var canvas = Assert.Single(wrapper.CachedChildren.OfType<Canvas>());
			Assert.Equal(1, VisualTreeHelper.GetChildrenCount(canvas));
			var host = Assert.IsAssignableFrom<UIElement>(VisualTreeHelper.GetChild(canvas, 0));
			Assert.Null(ElementCompositionPreview.GetElementChildVisual(host));

			((IElementHandler)handler).DisconnectHandler();
			handler.SetVirtualView(entry);
			Assert.Same(wrapper, handler.ContainerView);
			Assert.NotSame(originalChild, handler.PlatformView);
			Assert.Same(handler.PlatformView, wrapper.Child);
			Assert.Same(canvas, Assert.Single(wrapper.CachedChildren.OfType<Canvas>()));
			Assert.Equal(1, VisualTreeHelper.GetChildrenCount(canvas));
			Assert.Same(host, VisualTreeHelper.GetChild(canvas, 0));

			await AssertHelpers.AssertEventually(
				() => ElementCompositionPreview.GetElementChildVisual(host) is SpriteVisual { Shadow: DropShadow { Mask: not null } },
				message: "The retained shadow host did not attach a masked sprite after reconnecting.");
		});
	}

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
