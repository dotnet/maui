using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.ContentView)]
	public partial class ContentViewTests : ControlsHandlerTestBase
	{
		void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Label, LabelHandler>();
					handlers.AddHandler<Entry, EntryHandler>();
					handlers.AddHandler<IContentView, ContentViewHandler>();
					handlers.AddHandler<Grid, LayoutHandler>();
					handlers.AddHandler<VerticalStackLayout, LayoutHandler>();
#if IOS || MACCATALYST
					handlers.AddHandler<FocusableContentView, FocusableContentViewHandler>();
#endif
				});
			});
		}

		[Fact("ContentView updating it's ControlTemplate works")]
		public async Task ControlTemplateUpdates()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var child = new Label { Text = "Content 1" };
				var contentView = new Microsoft.Maui.Controls.ContentView();
				var header = new Label { Text = "Header" };
				var footer = new Label { Text = "Footer" };
				var presenter = new ContentPresenter();
				var grid = new Grid();
				var contentViewHandler = CreateHandler<ContentViewHandler>(contentView);
				contentView.Content = child;
				Assert.True(GetChildCount(contentViewHandler) == 1);
				Assert.True(GetContentChildCount(contentViewHandler) == 0);
				grid.Children.Add(header);
				grid.Children.Add(presenter);
				grid.Children.Add(footer);
				var dataTemplate = new ControlTemplate(() => grid);
				contentView.ControlTemplate = dataTemplate;
				Assert.True(GetChildCount(contentViewHandler) == 1);
				Assert.True(GetContentChildCount(contentViewHandler) == 3);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task RemovingMountedTemplateDisconnectsTreeAfterUnloaded(bool clearTemplate)
		{
			SetupBuilder();

			var child = new Label { Text = "Outgoing template child" };
			var root = new VerticalStackLayout { Children = { child } };
			var content = new Label { Text = "Untemplated content" };
			var replacement = new Label { Text = "Replacement template" };
			var contentView = new Microsoft.Maui.Controls.ContentView
			{
				Content = content,
				ControlTemplate = new ControlTemplate(() => root),
			};
			IElementHandler handlerDuringUnload = null;
			root.Unloaded += (_, _) => handlerDuringUnload = root.Handler;

			await AttachAndRun<ContentViewHandler>(contentView, async _ =>
			{
				await AssertEventually(() => root.IsLoaded);
				var outgoingHandler = root.Handler;
				Assert.NotNull(outgoingHandler);
				Assert.NotNull(child.Handler);

				var switchName = TemplateUtilities.DisconnectRemovedViewsSwitch;
				AppContext.TryGetSwitch(switchName, out var previous);
				try
				{
					AppContext.SetSwitch(switchName, true);
					contentView.ControlTemplate = clearTemplate ? null : new ControlTemplate(() => replacement);
				}
				finally
				{
					AppContext.SetSwitch(switchName, previous);
				}

				await AssertEventually(() => root.Handler is null && child.Handler is null,
					message: "The outgoing template tree did not disconnect.");
				Assert.Same(outgoingHandler, handlerDuringUnload);
				await AssertEventually(() => (clearTemplate ? content : replacement).IsLoaded);
				if (clearTemplate)
					Assert.Same(contentView, content.Parent);
			});
		}

		[Fact]
		public async Task PropagateContextCorrectly()
		{
			SetupBuilder();

			var bindingContext = new object();

			var child = new Label { Text = "Content 1" };

			var contentView = new Microsoft.Maui.Controls.ContentView
			{
				BindingContext = bindingContext
			};

			var contentViewHandler = await CreateHandlerAsync<ContentViewHandler>(contentView);

			await InvokeOnMainThreadAsync(() =>
			{
				contentView.Content = child;
				Assert.Equal(1, GetChildCount(contentViewHandler));
				Assert.True(GetContentChildCount(contentViewHandler) == 0);
				Assert.True(child.BindingContext == bindingContext);
			});
		}
	}
}
