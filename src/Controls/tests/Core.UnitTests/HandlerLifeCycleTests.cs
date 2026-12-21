using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using Xunit.Sdk;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class HandlerLifeCycleTests : BaseTestFixture
	{
		static IDisposable SetDisconnectRemovedViews(bool enabled = true)
		{
			AppContext.TryGetSwitch(TemplateUtilities.DisconnectRemovedViewsSwitch, out var previous);
			AppContext.SetSwitch(TemplateUtilities.DisconnectRemovedViewsSwitch, enabled);
			return new ActionDisposable(() => AppContext.SetSwitch(TemplateUtilities.DisconnectRemovedViewsSwitch, previous));
		}

		[Fact]
		public void DisconnectTemplatedItemViewsSkipsReparentedViews()
		{
			var collectionView = new CollectionView();
			var newParent = new VerticalStackLayout { Handler = new HandlerStub() };
			var orphaned = new Button { Handler = new HandlerStub() };
			var reparented = new Button { Handler = new HandlerStub() };
			var reparentedHandler = reparented.Handler;

			collectionView.AddLogicalChild(orphaned);
			collectionView.AddLogicalChild(reparented);
			collectionView.TrackTemplatedItemView(orphaned);
			collectionView.TrackTemplatedItemView(reparented);
			collectionView.RemoveLogicalChild(orphaned);
			collectionView.RemoveLogicalChild(reparented);
			newParent.Add(reparented);

			Assert.Null(orphaned.Parent);
			Assert.Same(newParent, reparented.Parent);
			Assert.NotNull(orphaned.Handler.PlatformView);
			Assert.NotNull(reparentedHandler.PlatformView);

			collectionView.DisconnectTemplatedItemViews();

			Assert.Null(orphaned.Handler);
			Assert.Same(reparentedHandler, reparented.Handler);
		}

		[Fact]
		public void ReplacingContentViewContentDisconnectsOldContentTree()
		{
			using var cleanup = SetDisconnectRemovedViews();
			var checkBox = new CheckBox { Handler = new HandlerStub() };
			var oldContent = new ContentView
			{
				Handler = new HandlerStub(),
				Content = new VerticalStackLayout { Handler = new HandlerStub(), Children = { checkBox } }
			};
			var container = new ContentView { Handler = new HandlerStub(), Content = oldContent };
			var newContent = new ContentView { Handler = new HandlerStub() };
			var newContentHandler = newContent.Handler;

			container.Content = newContent;

			Assert.Null(oldContent.Handler);
			Assert.Null(checkBox.Handler);
			Assert.Same(newContentHandler, newContent.Handler);
		}

		[Fact]
		public void ReusingWebViewContentPreservesHandlerWithoutCleanupOptIn()
		{
			using var cleanup = SetDisconnectRemovedViews(false);
			var webView = new WebView { Handler = new HandlerStub() };
			var handler = webView.Handler;
			var container = new ContentView { Content = webView };

			container.Content = new Label();
			Assert.Same(handler, webView.Handler);

			container.Content = webView;
			Assert.Same(handler, webView.Handler);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingPresentedContentDisconnectsOldContentTree(bool clearContent)
		{
			using var cleanup = SetDisconnectRemovedViews();
			var checkBox = new CheckBox { Handler = new HandlerStub() };
			var oldContent = new ContentView
			{
				Handler = new HandlerStub(),
				Content = checkBox
			};
			var presenter = new ContentPresenter { Handler = new HandlerStub() };
			var container = new ContentView
			{
				Handler = new HandlerStub(),
				ControlTemplate = new ControlTemplate(() => presenter),
				Content = oldContent
			};
			var newContent = clearContent ? null : new Label { Handler = new HandlerStub() };
			var newContentHandler = newContent?.Handler;
			Assert.Same(oldContent, presenter.Content);

			container.Content = newContent;

			Assert.Same(presenter, container.LogicalChildrenInternal[0]);
			Assert.Same(newContent, presenter.Content);
			Assert.Null(oldContent.Handler);
			Assert.Null(checkBox.Handler);
			if (newContent is not null)
				Assert.Same(newContentHandler, newContent.Handler);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingTemplatedRadioButtonContentWithTextDisconnectsOldContent(bool replaceView)
		{
			using var cleanup = SetDisconnectRemovedViews();
			var presenter = new ContentPresenter();
			var oldView = new Label { Text = "Old text" };
			var radioButton = new RadioButton
			{
				Content = replaceView ? oldView : "Old text",
				ControlTemplate = new ControlTemplate(() => presenter)
			};
			var oldLabel = Assert.IsAssignableFrom<Label>(presenter.Content);
			Assert.Equal("Old text", oldLabel.Text);
			if (replaceView)
				Assert.Same(oldView, oldLabel);
			oldLabel.Handler = new HandlerStub();

			radioButton.Content = "New text";

			var newLabel = Assert.IsAssignableFrom<Label>(presenter.Content);
			Assert.Equal("New text", newLabel.Text);
			Assert.Null(oldLabel.Handler);
		}

		[Fact]
		public void ChangingControlTemplatePreservesPresentedContentHandler()
		{
			using var cleanup = SetDisconnectRemovedViews();
			var content = new CheckBox { Handler = new HandlerStub() };
			var contentHandler = content.Handler;
			var oldPresenter = new ContentPresenter { Handler = new HandlerStub() };
			var newPresenter = new ContentPresenter { Handler = new HandlerStub() };
			var container = new ContentView
			{
				Handler = new HandlerStub(),
				ControlTemplate = new ControlTemplate(() => oldPresenter),
				Content = content
			};
			Assert.Same(content, oldPresenter.Content);

			container.ControlTemplate = new ControlTemplate(() => newPresenter);

			Assert.Null(oldPresenter.Content);
			Assert.Same(content, newPresenter.Content);
			Assert.Same(newPresenter, content.RealParent);
			Assert.Same(contentHandler, content.Handler);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingPreservedContentAfterSwitchingToTemplateWithoutPresenter(bool radioButton)
		{
			using var cleanup = SetDisconnectRemovedViews();
			var content = new CheckBox { Handler = new HandlerStub() };
			var handler = content.Handler;
			var presenter = new ContentPresenter();
			IContentView container = radioButton
				? new RadioButton { Content = content }
				: new ContentView { Content = content };
			var templated = (IControlTemplated)container;
			templated.ControlTemplate = new ControlTemplate(() => presenter);
			Assert.Same(content, presenter.Content);

			templated.ControlTemplate = new ControlTemplate(() => new Label { Text = "Loading" });
			Assert.Null(content.RealParent);
			Assert.Same(handler, content.Handler);

			switch (container)
			{
				case RadioButton radio:
					radio.Content = new Label();
					break;
				case ContentView contentView:
					contentView.Content = new Label();
					break;
			}

			Assert.Null(content.Handler);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ApplyingTemplatePreservesDirectContentUntilReusedOrReplaced(bool reuse)
		{
			using var cleanup = SetDisconnectRemovedViews();
			var content = new Switch { Handler = new HandlerStub() };
			var handler = content.Handler;
			var owner = new ContentView { Handler = new HandlerStub(), Content = content };
			Assert.Same(owner, content.RealParent);

			owner.ControlTemplate = new ControlTemplate(() => new Label { Text = "Loading" });

			Assert.Null(content.RealParent);
			Assert.Same(handler, content.Handler);

			if (reuse)
			{
				owner.ControlTemplate = null;
				Assert.Same(owner, content.RealParent);
				Assert.Same(handler, content.Handler);
			}
			else
			{
				owner.Content = new Label();
				Assert.Null(content.Handler);
			}
		}

		[Fact]
		public void ChangingControlTemplateDisconnectsPresenterOwnedContent()
		{
			using var cleanup = SetDisconnectRemovedViews();
			var presenterContent = new Button { Handler = new HandlerStub() };
			var presenter = new ContentPresenter();
			presenter.RemoveBinding(ContentPresenter.ContentProperty);
			var container = new ContentView
			{
				Content = new Label(),
				ControlTemplate = new ControlTemplate(() => presenter)
			};
			presenter.Content = presenterContent;
			Assert.Same(presenter, presenterContent.RealParent);

			container.ControlTemplate = new ControlTemplate(() => new Label());

			Assert.Null(presenterContent.Handler);
		}

		[Fact]
		public void ReplacingContentViewContentSkipsReparentedOldContent()
		{
			using var cleanup = SetDisconnectRemovedViews();
			var oldContent = new Button { Handler = new HandlerStub() };
			var oldContentHandler = oldContent.Handler;
			var container = new ContentView { Handler = new HandlerStub(), Content = oldContent };
			var newParent = new VerticalStackLayout { Handler = new HandlerStub() };

			newParent.Add(oldContent);
			container.Content = new Button { Handler = new HandlerStub() };

			Assert.Same(oldContentHandler, oldContent.Handler);
		}

		[Fact]
		public void ReplacingContentViewContentRespectsManualDisconnectPolicy()
		{
			using var cleanup = SetDisconnectRemovedViews();
			var oldContent = new Button { Handler = new HandlerStub() };
			var oldContentHandler = oldContent.Handler;
			HandlerProperties.SetDisconnectPolicy(oldContent, HandlerDisconnectPolicy.Manual);
			var container = new ContentView { Handler = new HandlerStub(), Content = oldContent };

			container.Content = new Button { Handler = new HandlerStub() };

			Assert.Same(oldContentHandler, oldContent.Handler);
		}

		[Fact]
		public void ChangingControlTemplateDisconnectsOldTemplateRoot()
		{
			using var cleanup = SetDisconnectRemovedViews();
			CheckBox oldTemplateCheckBox = null;
			var contentView = new ContentView
			{
				Handler = new HandlerStub(),
				ControlTemplate = new ControlTemplate(() =>
				{
					oldTemplateCheckBox = new CheckBox { Handler = new HandlerStub() };
					return new VerticalStackLayout { Handler = new HandlerStub(), Children = { oldTemplateCheckBox } };
				})
			};
			var oldTemplateRoot = (View)contentView.LogicalChildrenInternal[0];

			contentView.ControlTemplate = new ControlTemplate(() => new Label());

			Assert.Null(oldTemplateRoot.Handler);
			Assert.Null(oldTemplateCheckBox.Handler);
		}

		[Fact]
		public void BasicVisualTreeDisconnects()
		{
			var mauiApp1 = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<ContentPage>(static _ => new HandlerStub()))
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<Button>(static _ => new HandlerStub()))
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<VerticalStackLayout>(static _ => new HandlerStub()))
				.Build();


			MauiContext mauiContext1 = new MauiContext(mauiApp1.Services);

			var page = new ContentPage();
			var button1 = new Button();
			var button2 = new Button();
			var layout1 = new VerticalStackLayout()
			{
				button1,
				button2
			};

			page.Content = layout1;

			page.ToHandler(mauiContext1);
			button1.ToHandler(mauiContext1);
			button2.ToHandler(mauiContext1);
			layout1.ToHandler(mauiContext1);

			page.HandlerChanged += (_, __) =>
			{
				Assert.NotNull(button1.Handler);
				Assert.NotNull(button2.Handler);
				Assert.NotNull(layout1.Handler);

			};

			layout1.HandlerChanged += (_, __) =>
			{
				Assert.Null(page.Handler);
				Assert.NotNull(button1.Handler);
				Assert.NotNull(button2.Handler);
			};

			Assert.NotNull(page.Handler);
			Assert.NotNull(button1.Handler);
			Assert.NotNull(button2.Handler);
			Assert.NotNull(layout1.Handler);


			page.DisconnectHandlers();

			Assert.Null(page.Handler);
			Assert.Null(button1.Handler);
			Assert.Null(button2.Handler);
			Assert.Null(layout1.Handler);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public void DisconnectingPageCleansUpOnlyDetachedPreservedContent(bool reparent, bool manualDisconnect)
		{
			using var cleanup = SetDisconnectRemovedViews();
			var content = new Switch { Handler = new HandlerStub() };
			if (manualDisconnect)
				HandlerProperties.SetDisconnectPolicy(content, HandlerDisconnectPolicy.Manual);

			var handler = content.Handler;
			var presenter = new ContentPresenter();
			var owner = new ContentView
			{
				Handler = new HandlerStub(),
				ControlTemplate = new ControlTemplate(() => presenter),
				Content = content
			};
			var page = new ContentPage { Handler = new HandlerStub(), Content = owner };
			Assert.Same(presenter, content.RealParent);

			owner.ControlTemplate = new ControlTemplate(() => new Label { Text = "Loading" });
			Assert.Null(content.RealParent);
			Assert.Same(handler, content.Handler);
			var newParent = new VerticalStackLayout();
			if (reparent)
				newParent.Add(content);

			page.DisconnectHandlers();

			Assert.Null(owner.Handler);
			Assert.Same(reparent ? newParent : null, content.RealParent);
			Assert.Same(reparent || manualDisconnect ? handler : null, content.Handler);
		}

		[Fact]
		public void DisconnectHandlersReachesPageInsideShell()
		{
			// https://github.com/dotnet/maui/issues/36584
			// ShellItem/ShellSection don't implement IView, so DisconnectHandlers() must
			// keep traversing through them (instead of stopping) to reach the pages/handlers
			// hosted inside a Shell.
			var mauiApp = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<ContentPage>(static _ => new HandlerStub());
					handlers.AddHandler<Button>(static _ => new HandlerStub());
					handlers.AddHandler<Shell>(static _ => new HandlerStub());
				})
				.Build();

			var mauiContext = new MauiContext(mauiApp.Services);

			var button = new Button();
			var page = new ContentPage { Content = button };
			var shellContent = new ShellContent { Content = page };
			var shellSection = new ShellSection();
			shellSection.Items.Add(shellContent);
			var shellItem = new ShellItem();
			shellItem.Items.Add(shellSection);
			var shell = new Shell();
			shell.Items.Add(shellItem);

			shell.ToHandler(mauiContext);
			page.ToHandler(mauiContext);
			button.ToHandler(mauiContext);

			Assert.NotNull(shell.Handler);
			Assert.NotNull(page.Handler);
			Assert.NotNull(button.Handler);

			shell.DisconnectHandlers();

			Assert.Null(shell.Handler);
			Assert.Null(page.Handler);
			Assert.Null(button.Handler);
		}

		[Fact]
		public void InterruptDisconnect()
		{
			var mauiApp1 = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<ContentPage>(static _ => new HandlerStub()))
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<Button>(static _ => new HandlerStub()))
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<VerticalStackLayout>(static _ => new HandlerStub()))
				.Build();


			MauiContext mauiContext1 = new MauiContext(mauiApp1.Services);

			var page = new ContentPage();
			var button1 = new Button();
			var button2 = new Button();
			var layout1 = new VerticalStackLayout()
			{
				button1,
				button2
			};

			var layout2 = new VerticalStackLayout()
			{
				 new Button(),
				 new Button()
			};

			page.Content = new VerticalStackLayout()
			{
				layout1, layout2
			};

			HandlerProperties.SetDisconnectPolicy(layout2, HandlerDisconnectPolicy.Manual);

			page.ToHandler(mauiContext1);
			button1.ToHandler(mauiContext1);
			button2.ToHandler(mauiContext1);
			layout1.ToHandler(mauiContext1);
			layout2.ToHandler(mauiContext1);
			layout2[0].ToHandler(mauiContext1);
			layout2[1].ToHandler(mauiContext1);

			Assert.NotNull(layout2.Handler);
			Assert.NotNull(layout1.Handler);

			page.DisconnectHandlers();

			Assert.NotNull(layout2.Handler);
			Assert.NotNull(layout2[0].Handler);
			Assert.NotNull(layout2[1].Handler);
			Assert.Null(layout1.Handler);
		}


		[Fact]
		public void SettingHandlerToNullDisconnectsHandlerFromVirtualView()
		{
			var mauiApp1 = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<LifeCycleButton>(static _ => new HandlerStub()))
				.Build();

			LifeCycleButton button = new LifeCycleButton();

			MauiContext mauiContext1 = new MauiContext(mauiApp1.Services);
			var handler1 = button.ToHandler(mauiContext1);
			button.Handler = null;
			Assert.NotEqual(button, handler1.VirtualView);
		}

		[Fact]
		public void SettingNewHandlerDisconnectsOldHandler()
		{
			var mauiApp1 = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<LifeCycleButton>(static _ => new HandlerStub()))
				.Build();

			LifeCycleButton button = new LifeCycleButton();

			MauiContext mauiContext1 = new MauiContext(mauiApp1.Services);
			var handler1 = button.ToHandler(mauiContext1);

			var mauiApp2 = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<LifeCycleButton>(static _ => new HandlerStub()))
				.Build();

			MauiContext mauiContext2 = new MauiContext(mauiApp2.Services);

			List<HandlerChangingEventArgs> changingArgs = new List<HandlerChangingEventArgs>();
			button.HandlerChanging += (s, a) =>
			{
				Assert.Equal(handler1, a.OldHandler);
				Assert.NotNull(a.NewHandler);

				changingArgs.Add(a);
			};

			var handler2 = button.ToHandler(mauiContext2);

			Assert.NotEqual(button, handler1.VirtualView);
			Assert.Equal(button, handler2.VirtualView);
			Assert.Single(changingArgs);
		}

		[Fact]
		public void ChangingAndChangedBothFireInitially()
		{
			LifeCycleButton button = new LifeCycleButton();
			bool changing = false;
			bool changed = false;

			button.HandlerChanging += (_, __) => changing = true;
			button.HandlerChanged += (_, __) =>
			{
				if (!changing)
					throw new XunitException("Attached fired before changing");

				changed = true;
			};

			Assert.Equal(0, button.changing);
			Assert.Equal(0, button.changed);
			Assert.False(changing);
			Assert.False(changed);

			button.Handler = new HandlerStub();

			Assert.True(changing);
			Assert.True(changed);
			Assert.Equal(1, button.changing);
			Assert.Equal(1, button.changed);
		}

		[Fact]
		public void ChangingArgsAreSetCorrectly()
		{
			LifeCycleButton button = new LifeCycleButton();

			Assert.Null(button.Handler);
			var firstHandler = new HandlerStub();
			button.Handler = firstHandler;

			Assert.Equal(button.LastHandlerChangingEventArgs.NewHandler, firstHandler);
			Assert.Null(button.LastHandlerChangingEventArgs.OldHandler);

			var secondHandler = new HandlerStub();
			button.Handler = secondHandler;
			Assert.Equal(button.LastHandlerChangingEventArgs.OldHandler, firstHandler);
			Assert.Equal(button.LastHandlerChangingEventArgs.NewHandler, secondHandler);

			button.Handler = null;
			Assert.Equal(button.LastHandlerChangingEventArgs.OldHandler, secondHandler);
			Assert.Null(button.LastHandlerChangingEventArgs.NewHandler);

			Assert.Equal(3, button.changing);
			Assert.Equal(3, button.changed);
		}

		public class LifeCycleButton : Button
		{
			public int changing = 0;
			public int changed = 0;
			public HandlerChangingEventArgs LastHandlerChangingEventArgs { get; set; }

			protected override void OnHandlerChanging(HandlerChangingEventArgs args)
			{
				LastHandlerChangingEventArgs = args;
				changing++;
				base.OnHandlerChanging(args);
			}

			protected override void OnHandlerChanged()
			{
				changed++;
				base.OnHandlerChanged();

				if (changed != changing)
					throw new XunitException("Attaching/Attached fire mismatch");
			}
		}
	}
}
