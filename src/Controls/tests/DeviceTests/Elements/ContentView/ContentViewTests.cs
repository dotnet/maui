using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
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
					handlers.AddHandler<HorizontalStackLayout, LayoutHandler>();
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
#if IOS || MACCATALYST
			bool childLoaded = false;
			IElementHandler childHandlerDuringUnload = null;
			child.Loaded += (_, _) => childLoaded = true;
			child.Unloaded += (_, _) => childHandlerDuringUnload = child.Handler;
#endif

			await AttachAndRun<ContentViewHandler>(contentView, async _ =>
			{
				await AssertEventually(() => root.IsLoaded);
#if IOS || MACCATALYST
				await AssertEventually(() => childLoaded);
#endif
				var outgoingHandler = root.Handler;
				var outgoingChildHandler = child.Handler;
				Assert.NotNull(outgoingHandler);
				Assert.NotNull(outgoingChildHandler);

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
#if IOS || MACCATALYST
				Assert.Same(outgoingChildHandler, childHandlerDuringUnload);
#endif
				await AssertEventually(() => (clearTemplate ? content : replacement).IsLoaded);
				if (clearTemplate)
					Assert.Same(contentView, content.Parent);
			});
		}

#if IOS || MACCATALYST
		[Fact]
		public async Task ReattachingMountedContentCancelsPendingUnload()
		{
			SetupBuilder();
			var content = new Label { Text = "Reused content" };
			var replacement = new Label { Text = "Replacement content" };
			var contentView = new Microsoft.Maui.Controls.ContentView { Content = content };

			await CreateHandlerAsync<CountingLabelHandler>(content);
			await AttachAndRun<ContentViewHandler>(contentView, async _ =>
			{
				await AssertEventually(() => content.IsLoaded);
				var handler = Assert.IsType<CountingLabelHandler>(content.Handler);
				var nativeLabel = Assert.IsType<CountingLabel>(handler.PlatformView);
				int initialObservers = nativeLabel.ObserverCount;
				var switchName = TemplateUtilities.DisconnectRemovedViewsSwitch;
				AppContext.TryGetSwitch(switchName, out var previous);
				try
				{
					AppContext.SetSwitch(switchName, true);
					for (int i = 0; i < 10; i++)
					{
						contentView.Content = replacement;
						contentView.Content = content;
						Assert.Equal(initialObservers, nativeLabel.ObserverCount);
						Assert.Same(handler, content.Handler);
					}

					contentView.Content = replacement;
				}
				finally
				{
					AppContext.SetSwitch(switchName, previous);
				}

				await AssertEventually(() => content.Handler is null);
				Assert.True(nativeLabel.ObserverCount <= initialObservers);
			});
		}

		sealed class CountingLabelHandler : LabelHandler
		{
			protected override MauiLabel CreatePlatformView() => new CountingLabel();
		}

		sealed class CountingLabel : MauiLabel, IUIViewLifeCycleEvents
		{
			EventHandler _movedToWindow;

			public int ObserverCount => _movedToWindow?.GetInvocationList().Length ?? 0;

			event EventHandler IUIViewLifeCycleEvents.MovedToWindow
			{
				add => _movedToWindow += value;
				remove => _movedToWindow -= value;
			}

			public override void MovedToWindow()
			{
				base.MovedToWindow();
				_movedToWindow?.Invoke(this, EventArgs.Empty);
			}
		}
#endif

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

#if !WINDOWS
		// WinUI measures a natively Collapsed element as zero, and the label's native visibility
		// follows its hidden ancestor, so this native measurement cannot apply on Windows.
		[Fact]
		public async Task HiddenContainerMeasuresVisibleLabel()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var label = new Label { Text = "Category: 3" };
				var layout = new HorizontalStackLayout { label };
				var container = new Microsoft.Maui.Controls.ContentView { IsVisible = false, Content = layout };

				CreateHandler<LabelHandler>(label);
				CreateHandler<LayoutHandler>(layout);
				CreateHandler<ContentViewHandler>(container);

				Assert.Equal(Visibility.Collapsed, ((IView)label).Visibility);
				var measure = (ICrossPlatformLayout)container;
				var size = measure.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity);
				Assert.True(size.Width > 0);
				Assert.True(size.Height > 0);

				label.IsVisible = false;
				Assert.Equal(Size.Zero, measure.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity));

				label.IsVisible = true;
				Assert.Equal(size, measure.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity));
				Assert.Equal(Visibility.Collapsed, ((IView)label).Visibility);
			});
		}
#endif
	}
}
