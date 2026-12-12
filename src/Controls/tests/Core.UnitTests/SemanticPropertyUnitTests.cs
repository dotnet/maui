using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class SemanticPropertyUnitTests : BaseTestFixture
	{
		[Fact]
		public void HasAccessibleTapGesture_SecondaryTapDoesNotHideLaterPrimaryTap()
		{
			var view = new Border();
			view.GestureRecognizers.Add(new TapGestureRecognizer { Buttons = ButtonsMask.Secondary });
			var primary = new TapGestureRecognizer { Buttons = ButtonsMask.Primary };
			view.GestureRecognizers.Add(primary);

			Assert.False(Platform.SemanticExtensions.HasAccessibleTapGesture(view, out _));
			Assert.True(Platform.SemanticExtensions.HasAccessibleTapGesture(view, out var tap, searchAll: true));
			Assert.Same(primary, tap);
		}

		[Fact]
		public void HasAccessibleTapGesture_SecondaryOnlyIsNotAccessible()
		{
			var view = new Border();
			view.GestureRecognizers.Add(new TapGestureRecognizer { Buttons = ButtonsMask.Secondary });
			view.GestureRecognizers.Add(new TapGestureRecognizer { NumberOfTapsRequired = 2 });

			Assert.False(Platform.SemanticExtensions.HasAccessibleTapGesture(view, out _, searchAll: true));
		}

		[Fact]
		public void CheckingForAccessibleGesturesDoesNotAllocate()
		{
			var view = new Border();
			view.GestureRecognizers.Add(new PanGestureRecognizer());
			Assert.False(Platform.SemanticExtensions.HasAccessibleTapGesture(view));
			Assert.False(Platform.SemanticExtensions.HasAccessibleLongPressGesture(view));

			long initial = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
			{
				Platform.SemanticExtensions.HasAccessibleTapGesture(view);
				Platform.SemanticExtensions.HasAccessibleLongPressGesture(view);
			}
			Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - initial);

			var tap = new TapGestureRecognizer();
			var longPress = new LongPressGestureRecognizer();
			view.GestureRecognizers.Add(tap);
			view.GestureRecognizers.Add(longPress);
			Assert.True(Platform.SemanticExtensions.HasAccessibleTapGesture(view, out var matchedTap));
			Assert.Same(tap, matchedTap);
			Assert.True(Platform.SemanticExtensions.HasAccessibleLongPressGesture(view, out var matchedLongPress));
			Assert.Same(longPress, matchedLongPress);
		}

		[Fact]
		public void FakeBindSemanticProperties_PropertiesPropagate()
		{
			Grid source = new Grid();
			Button dest = new Button();
			SemanticProperties.FakeBindSemanticProperties(source, dest);
			SemanticProperties.SetDescription(source, "test");

			var destDescription = SemanticProperties.GetDescription(dest);
			Assert.Equal("test", destDescription);
		}

		[Fact]
		public void FakeBindSemanticProperties_PropertiesStopPropagating()
		{
			Grid source = new Grid();
			Button dest = new Button();
			var disconnect = SemanticProperties.FakeBindSemanticProperties(source, dest);
			SemanticProperties.SetDescription(source, "test");
			disconnect.Dispose();

			SemanticProperties.SetDescription(source, "second");
			var destDescription = SemanticProperties.GetDescription(dest);
			Assert.Equal("test", destDescription);
		}

		[Fact]
		public void FlyoutItemTitlePropagatesToTemplatesSemanticProperties()
		{
			Shell shell = new Shell();
			FlyoutItem flyoutItem = new FlyoutItem() { Title = "title" };
			shell.Items.Add(flyoutItem);

			var content = (shell as IShellController).GetFlyoutItemDataTemplate(flyoutItem).CreateContent() as BindableObject;
			content.BindingContext = flyoutItem;

			var destDescription = SemanticProperties.GetDescription(content);
			Assert.Equal("title", destDescription);

			flyoutItem.Title = "new title";
			destDescription = SemanticProperties.GetDescription(content);
			Assert.Equal("new title", destDescription);
		}

		[Fact]
		public void FlyoutItemSemanticPropertiesPropagateOverTitle()
		{
			Shell shell = new Shell();
			FlyoutItem flyoutItem = new FlyoutItem() { Title = "title" };
			SemanticProperties.SetDescription(flyoutItem, "semantic title");

			shell.Items.Add(flyoutItem);

			var content = (shell as IShellController).GetFlyoutItemDataTemplate(flyoutItem).CreateContent() as BindableObject;
			content.BindingContext = flyoutItem;

			var destDescription = SemanticProperties.GetDescription(content);
			Assert.Equal("semantic title", destDescription);

			flyoutItem.Title = "new title";
			destDescription = SemanticProperties.GetDescription(content);
			Assert.Equal("semantic title", destDescription);
		}

		[Fact, Category(TestCategory.Memory)]
		public async Task Shell_DefaultFlyoutTemplate_SemanticSubscription()
		{
			var shell = new Shell();
			var item = new ShellItem { Title = "Item" };
			var template = ((IShellController)shell).GetFlyoutItemDataTemplate(item);
			var liveContent = (BindableObject)template.CreateContent();
			liveContent.BindingContext = item;
			var control = CreateDiscardedFlyoutItemContent(template, item, false, false);
			var retaining = CreateDiscardedFlyoutItemContent(template, item, true, false);
			var mitigation = CreateDiscardedFlyoutItemContent(template, item, true, true);

			await TestHelpers.Collect();
			Assert.Equal(0, control.Count(reference => reference.IsAlive));
			Assert.Equal(0, retaining.Count(reference => reference.IsAlive));
			Assert.Equal(0, mitigation.Count(reference => reference.IsAlive));

			SemanticProperties.SetHint(item, "Updated hint");
			Assert.Equal("Updated hint", SemanticProperties.GetHint(liveContent));
			SemanticProperties.SetHint(item, "Another hint");
			Assert.Equal("Another hint", SemanticProperties.GetHint(liveContent));
			GC.KeepAlive(item);
			GC.KeepAlive(template);
			GC.KeepAlive(shell);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference[] CreateDiscardedFlyoutItemContent(DataTemplate template, ShellItem item, bool bindToItem, bool clearBindingContext)
		{
			var references = new WeakReference[20];
			for (int i = 0; i < references.Length; i++)
			{
				var content = (BindableObject)template.CreateContent();
				if (bindToItem)
				{
					content.BindingContext = item;
					SemanticProperties.SetHint(item, $"Hint {i}");
					Assert.Equal($"Hint {i}", SemanticProperties.GetHint(content));
				}
				references[i] = new WeakReference(content);

				if (clearBindingContext)
					content.BindingContext = null;
			}

			return references;
		}

		[Fact]
		public void SemanticPropertyUpdatesBeforePropertyChangePropagates()
		{
			var semanticHandlerStub = new SemanticHandlerStub();
			Button button = new Button();
			button.Handler = semanticHandlerStub;

			SemanticProperties.SetDescription(button, "start");
			SemanticProperties.SetHeadingLevel(button, SemanticHeadingLevel.None);
			SemanticProperties.SetHint(button, "startHint");

			string desc = string.Empty;
			string hint = String.Empty;
			SemanticHeadingLevel semanticHeadingLevel = SemanticHeadingLevel.None;

			button.PropertyChanged += (_, args) =>
			{
				desc = (button as IView).Semantics.Description;
				hint = (button as IView).Semantics.Hint;
				semanticHeadingLevel = (button as IView).Semantics.HeadingLevel;
			};

			SemanticProperties.SetDescription(button, "finish");
			SemanticProperties.SetHeadingLevel(button, SemanticHeadingLevel.Level8);
			SemanticProperties.SetHint(button, "finishHint");

			Assert.Equal("finish", desc);
			Assert.Equal("finishHint", hint);
			Assert.Equal(SemanticHeadingLevel.Level8, semanticHeadingLevel);

			Assert.Equal("finish", semanticHandlerStub.SemanticDescription);
			Assert.Equal("finishHint", semanticHandlerStub.SemanticHint);
			Assert.Equal(SemanticHeadingLevel.Level8, semanticHandlerStub.SemanticHeadingLevel);
		}

		class SemanticHandlerStub : HandlerStub
		{
			public string SemanticDescription { get; private set; }
			public string SemanticHint { get; private set; }
			public SemanticHeadingLevel SemanticHeadingLevel { get; private set; }

			public override void UpdateValue(string property)
			{
				if ((VirtualView as IView).Semantics is Semantics semantics)
				{
					SemanticDescription = semantics.Description;
					SemanticHint = semantics.Hint;
					SemanticHeadingLevel = semantics.HeadingLevel;
				}

				base.UpdateValue(property);
			}
		}
	}
}
