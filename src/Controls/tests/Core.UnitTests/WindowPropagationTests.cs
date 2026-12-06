using System;
using System.Collections.Generic;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class WindowPropagationTests : BaseTestFixture
	{
		readonly ITestOutputHelper _output;

		public WindowPropagationTests(ITestOutputHelper output) => _output = output;

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void PropagationAndReadsDoNotCreateContext(bool shellItem)
		{
			BindableObject element = shellItem ? new ShellContent() : new Label();
			var property = shellItem ? BaseShellItem.WindowProperty : VisualElement.WindowProperty;
			var controller = (IWindowController)element;
			var window = new Window();

			controller.Window = window;
			Assert.Same(window, controller.Window);
			Assert.Same(window, element.GetValue(property));
			Assert.True(element.IsSet(property));
			Assert.Null(element.GetContext(property));
			using var enumerator = element.GetLocalValueEnumerator();
			var foundWindow = false;
			while (enumerator.MoveNext())
			{
				if (enumerator.Current.Property == property)
				{
					Assert.Same(window, enumerator.Current.Value);
					foundWindow = true;
				}
			}
			Assert.True(foundWindow);

			controller.Window = null;
			Assert.Null(element.GetValue(property));
			Assert.True(element.IsSet(property));
			Assert.Null(element.GetContext(property));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void LateBindingReceivesCurrentAndFutureWindows(bool shellItem)
		{
			BindableObject element = shellItem ? new ShellContent() : new Label();
			var property = shellItem ? BaseShellItem.WindowProperty : VisualElement.WindowProperty;
			var controller = (IWindowController)element;
			var target = new Label();
			var first = new Window();
			var second = new Window();
			controller.Window = first;

			element.SetBinding(property, new Binding(nameof(Label.BindingContext), BindingMode.OneWayToSource, source: target));
			Assert.Same(first, target.BindingContext);
			Assert.NotNull(element.GetContext(property));
			Assert.Null(GetWindowContext(element, property).GetClearedValue());

			controller.Window = second;
			Assert.Same(second, target.BindingContext);
			Assert.Same(second, element.GetValue(property));
			Assert.Null(GetWindowContext(element, property).GetClearedValue());
			controller.Window = null;
			Assert.Null(element.GetValue(property));
			Assert.Null(target.BindingContext);
			Assert.Null(GetWindowContext(element, property).GetClearedValue());
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void NotificationsKeepOldThenNewValuesAndQueueReentrantChanges(bool shellItem)
		{
			BindableObject element = shellItem ? new ShellContent() : new Label();
			var controller = (IWindowController)element;
			var first = new Window();
			var second = new Window();
			var notifications = new List<(bool Changing, Window Value)>();
			element.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName != nameof(VisualElement.Window))
					return;
				notifications.Add((true, controller.Window));
				if (controller.Window is null)
					controller.Window = second;
			};
			element.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Window))
					notifications.Add((false, controller.Window));
			};

			controller.Window = first;
			Assert.Equal(new[] { (true, (Window)null), (false, first), (true, first), (false, second) }, notifications);
			Assert.Same(second, controller.Window);
		}

		[Fact]
		public void BindingInstalledDuringChangingReceivesNewValue()
		{
			var element = new Label();
			var target = new Label();
			var window = new Window();
			element.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Window))
					element.SetBinding(VisualElement.WindowProperty,
						new Binding(nameof(Label.BindingContext), BindingMode.OneWayToSource, source: target));
			};

			((IWindowController)element).Window = window;
			Assert.Same(window, element.Window);
			Assert.Same(window, target.BindingContext);
			Assert.Null(GetWindowContext(element, VisualElement.WindowProperty).GetClearedValue());
		}

		static BindableObject.BindablePropertyContext<Window> GetWindowContext(BindableObject element, BindableProperty property)
			=> Assert.IsType<BindableObject.BindablePropertyContext<Window>>(element.GetContext(property));

		[Fact]
		public void BoundWindowKeepsLoadedAndUnloadedNotifications()
		{
			var label = new Label();
			var target = new Label();
			label.SetBinding(VisualElement.WindowProperty,
				new Binding(nameof(Label.BindingContext), BindingMode.OneWayToSource, source: target));
			var loaded = 0;
			var unloaded = 0;
			label.Loaded += (_, _) => loaded++;
			label.Unloaded += (_, _) => unloaded++;

			var window = new Window(new ContentPage { Content = label });
			Assert.Same(window, label.Window);
			Assert.Same(window, target.BindingContext);
			Assert.Equal(1, loaded);
			Assert.Equal(0, unloaded);

			window.Page = null;
			Assert.Null(label.Window);
			Assert.Null(target.BindingContext);
			Assert.Equal(1, loaded);
			Assert.Equal(1, unloaded);
		}

		[Fact]
		public void InitialPropagationDoesNotAllocatePropertyContexts()
		{
			var window = new Window();
			var warmup = new Label();
			((IWindowController)warmup).Window = window;
			((IWindowController)warmup).Window = null;
			var labels = new Label[1000];
			for (var i = 0; i < labels.Length; i++)
				labels[i] = new Label();

			var before = GC.GetAllocatedBytesForCurrentThread();
			for (var i = 0; i < labels.Length; i++)
				((IWindowController)labels[i]).Window = window;
			var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			_output.WriteLine($"Initial propagation into 1000 pre-created labels: {allocated} bytes.");

			before = GC.GetAllocatedBytesForCurrentThread();
			for (var i = 0; i < labels.Length; i++)
			{
				var label = new Label();
				((IWindowController)label).Window = window;
				labels[i] = label;
			}
			var constructionAllocated = GC.GetAllocatedBytesForCurrentThread() - before;
			GC.KeepAlive(labels);
			GC.KeepAlive(window);
			_output.WriteLine($"Construction and initial propagation of 1000 labels: {constructionAllocated} bytes.");

			Assert.Equal(0, allocated);
			foreach (var label in labels)
			{
				Assert.Same(window, label.Window);
				Assert.Null(label.GetContext(VisualElement.WindowProperty));
			}
		}
	}
}
