using System;
using System.Collections.Generic;
using System.ComponentModel;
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
		public void EqualWindowReplacementIsStoredWithoutNotifications(bool shellItem)
		{
			BindableObject element = shellItem ? new ShellContent() : new Label();
			var property = shellItem ? BaseShellItem.WindowProperty : VisualElement.WindowProperty;
			var controller = (IWindowController)element;
			controller.Window = new EqualWindow();

			var changing = 0;
			var changed = 0;
			var lifecycleChanges = 0;
			element.PropertyChanging += (_, e) => changing += e.PropertyName == property.PropertyName ? 1 : 0;
			element.PropertyChanged += (_, e) => changed += e.PropertyName == property.PropertyName ? 1 : 0;
			if (element is IControlsVisualElement visualElement)
				visualElement.WindowChanged += (_, _) => lifecycleChanges++;

			var replacement = new EqualWindow();
			controller.Window = replacement;

			Assert.Same(replacement, controller.Window);
			Assert.Same(replacement, element.GetValue(property));
			Assert.True(element.IsSet(property));
			Assert.Null(element.GetContext(property));
			Assert.Equal(0, changing);
			Assert.Equal(0, changed);
			Assert.Equal(0, lifecycleChanges);
		}

		[Fact]
		public void EqualWindowReplacementPublishesToContextCreatedDuringComparison()
		{
			var element = new Label();
			var controller = (IWindowController)element;
			var property = VisualElement.WindowProperty;
			var first = new EqualWindow();
			var target = new Label();
			controller.Window = first;
			var replacement = new EqualWindow(() =>
				element.SetBinding(property, new Binding(nameof(Label.BindingContext), BindingMode.OneWayToSource, source: target)));

			controller.Window = replacement;

			Assert.NotNull(element.GetContext(property));
			Assert.Same(replacement, controller.Window);
			Assert.Same(first, target.BindingContext);

			controller.Window = null;
			Assert.Null(controller.Window);
			Assert.Null(target.BindingContext);
		}

		sealed class EqualWindow(Action onCompare = null) : Window
		{
			public override bool Equals(object obj)
			{
				onCompare?.Invoke();
				return obj is EqualWindow;
			}

			public override int GetHashCode() => 0;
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

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		[InlineData(true, false)]
		public void FirstPropagationAfterLateBindingNotifiesWithPreviousWindow(bool shellItem, bool detach)
		{
			BindableObject element = shellItem ? new ShellContent() : new Label();
			var property = shellItem ? BaseShellItem.WindowProperty : VisualElement.WindowProperty;
			var controller = (IWindowController)element;
			var target = new Label();
			var first = new Window();
			var next = detach ? null : new Window();
			controller.Window = first;
			element.SetBinding(property, new Binding(nameof(Label.BindingContext), BindingMode.OneWayToSource, source: target));
			Assert.Same(first, target.BindingContext);

			var notifications = new List<(bool Changing, Window Value)>();
			element.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == property.PropertyName)
					notifications.Add((true, controller.Window));
			};
			element.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == property.PropertyName)
					notifications.Add((false, controller.Window));
			};

			controller.Window = next;
			Assert.Equal(new[] { (true, first), (false, next) }, notifications);
			Assert.Same(next, target.BindingContext);
			Assert.Null(GetWindowContext(element, property).GetClearedValue());
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SameWindowPropagationAfterLateBindingDoesNotNotify(bool shellItem)
		{
			BindableObject element = shellItem ? new ShellContent() : new Label();
			var property = shellItem ? BaseShellItem.WindowProperty : VisualElement.WindowProperty;
			var controller = (IWindowController)element;
			var target = new Label();
			var window = new Window();
			controller.Window = window;
			element.SetBinding(property, new Binding(nameof(Label.BindingContext), BindingMode.OneWayToSource, source: target));

			var notifications = 0;
			element.PropertyChanging += (_, e) => notifications += e.PropertyName == property.PropertyName ? 1 : 0;
			element.PropertyChanged += (_, e) => notifications += e.PropertyName == property.PropertyName ? 1 : 0;
			controller.Window = window;

			Assert.Equal(0, notifications);
			Assert.Same(window, controller.Window);
			Assert.Same(window, target.BindingContext);
			Assert.Null(GetWindowContext(element, property).GetClearedValue());
		}

		[Fact]
		public void RebindingDuringPropertyChangedKeepsThePublishedWindow()
		{
			var element = new Label();
			var controller = (IWindowController)element;
			var property = VisualElement.WindowProperty;
			var firstTarget = new Label();
			var secondTarget = new Label();
			var next = new Window();
			controller.Window = new Window();
			element.SetBinding(property, new Binding(nameof(Label.BindingContext), BindingMode.OneWayToSource, source: firstTarget));

			void Rebind(object sender, PropertyChangedEventArgs e)
			{
				if (e.PropertyName != property.PropertyName)
					return;
				element.PropertyChanged -= Rebind;
				element.SetBinding(property, new Binding(nameof(Label.BindingContext), BindingMode.OneWayToSource, source: secondTarget));
			}

			element.PropertyChanged += Rebind;
			controller.Window = next;
			Assert.Same(next, controller.Window);
			Assert.Same(next, secondTarget.BindingContext);

			controller.Window = null;
			Assert.Null(secondTarget.BindingContext);
			Assert.Null(GetWindowContext(element, property).GetClearedValue());
		}

		[Fact]
		public void ThrowingPropertyChangedStillClearsTheReplacedWindow()
		{
			var element = new Label();
			var controller = (IWindowController)element;
			var property = VisualElement.WindowProperty;
			var target = new Label();
			var next = new Window();
			controller.Window = new Window();
			element.SetBinding(property, new Binding(nameof(Label.BindingContext), BindingMode.OneWayToSource, source: target));

			void ThrowOnChange(object sender, PropertyChangedEventArgs e)
			{
				if (e.PropertyName != property.PropertyName)
					return;
				element.PropertyChanged -= ThrowOnChange;
				throw new InvalidOperationException();
			}

			element.PropertyChanged += ThrowOnChange;
			Assert.Throws<InvalidOperationException>(() => { controller.Window = next; });

			Assert.Same(next, controller.Window);
			Assert.Same(next, target.BindingContext);
			Assert.Null(GetWindowContext(element, property).GetClearedValue());
		}

		[Fact]
		public void DetachingShellClearsLateBoundShellContentWindow()
		{
			var content = new ShellContent { Content = new ContentPage() };
			var shell = new Shell();
			shell.Items.Add(content);
			var window = new Window(shell);
			var target = new Label();
			content.SetBinding(BaseShellItem.WindowProperty,
				new Binding(nameof(Label.BindingContext), BindingMode.OneWayToSource, source: target));
			Assert.Same(window, target.BindingContext);

			window.Page = null;
			Assert.Null(((IWindowController)content).Window);
			Assert.Null(target.BindingContext);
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

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void QueuedPropagationPreservesBindingApplicationState(bool queueFromBinding)
		{
			var label = new Label();
			var controller = (IWindowController)label;
			var target = new Label();
			var first = new Window();
			var queued = new Window();
			var next = new Window();
			var textSource = new TextBindingSource(() => controller.Window = queued);
			label.SetBinding(Label.TextProperty, new Binding(nameof(TextBindingSource.Text), BindingMode.TwoWay, source: textSource));

			label.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName != nameof(VisualElement.Window))
					return;

				if (label.Window is null)
				{
					if (queueFromBinding)
						label.Text = "queue Window";
					else
						controller.Window = queued;
				}
				else if (ReferenceEquals(label.Window, first))
				{
					label.SetBinding(VisualElement.WindowProperty,
						new Binding(nameof(Label.BindingContext), BindingMode.OneWayToSource, source: target));
					Assert.Same(first, target.BindingContext);
				}
			};

			controller.Window = first;
			Assert.Same(queued, label.Window);
			Assert.Same(queueFromBinding ? first : queued, target.BindingContext);

			controller.Window = next;
			Assert.Same(next, target.BindingContext);
		}

		sealed class TextBindingSource(Action changed)
		{
			string _text;

			public string Text
			{
				get => _text;
				set
				{
					_text = value;
					changed();
				}
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void DynamicResourceRegisteredDuringNotificationPreservesOrdering(bool shellItem, bool duringChanging)
		{
			Element element = shellItem ? new ShellContent() : new Label();
			var property = shellItem ? BaseShellItem.WindowProperty : VisualElement.WindowProperty;
			var controller = (IWindowController)element;
			ResourceDictionary resources;
			if (shellItem)
			{
				var shell = new Shell();
				shell.Items.Add((ShellContent)element);
				resources = shell.Resources;
			}
			else
			{
				resources = ((VisualElement)element).Resources;
			}
			var propagated = new Window();
			var resourceWindow = new Window();
			const string key = "window";
			var registered = false;
			void RegisterResource(string propertyName)
			{
				if (registered || propertyName != property.PropertyName)
					return;

				registered = true;
				element.SetDynamicResource(property, key);
			}

			if (duringChanging)
				element.PropertyChanging += (_, e) => RegisterResource(e.PropertyName);
			else
				element.PropertyChanged += (_, e) => RegisterResource(e.PropertyName);

			controller.Window = propagated;
			Assert.True(registered);
			Assert.Same(propagated, element.GetValue(property));

			resources[key] = resourceWindow;
			Assert.Same(duringChanging ? propagated : resourceWindow, element.GetValue(property));
		}

		static BindableObject.BindablePropertyContext<Window> GetWindowContext(BindableObject element, BindableProperty property)
			=> Assert.IsType<BindableObject.BindablePropertyContext<Window>>(element.GetContext(property));

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public void OneTimeBindingInstalledDuringWindowNotificationWaitsForPropagation(bool duringChanging, bool queuePropagation)
		{
			var label = new Label();
			var controller = (IWindowController)label;
			var original = new Window();
			var propagated = new Window();
			var bound = new Window();
			var queued = new Window();
			controller.Window = original;

			var changes = new List<Window>();
			((IControlsVisualElement)label).WindowChanged += (_, _) => changes.Add(label.Window);
			label.Loaded += (_, _) => { };
			var installed = false;
			void InstallBinding(string propertyName)
			{
				if (installed || propertyName != nameof(VisualElement.Window))
					return;

				installed = true;
				if (queuePropagation)
					controller.Window = queued;
				label.SetBinding(VisualElement.WindowProperty,
					new Binding(".", BindingMode.OneTime, source: bound));
				Assert.Same(duringChanging ? original : propagated, label.Window);
			}

			if (duringChanging)
				label.PropertyChanging += (_, e) => InstallBinding(e.PropertyName);
			else
				label.PropertyChanged += (_, e) => InstallBinding(e.PropertyName);

			controller.Window = propagated;

			if (duringChanging)
				Assert.Equal(new[] { propagated }, changes);
			else
				Assert.Equal(new[] { propagated, queuePropagation ? queued : bound }, changes);
			Assert.Same(changes[^1], label.Window);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ThrowingWindowNotificationDiscardsDelayedBindingWrite(bool duringChanging)
		{
			var label = new Label();
			var controller = (IWindowController)label;
			var original = new Window();
			var propagated = new Window();
			var next = new Window();
			var bound = new Window();
			controller.Window = original;

			var installed = false;
			void InstallAndThrow(string propertyName)
			{
				if (installed || propertyName != nameof(VisualElement.Window))
					return;

				installed = true;
				label.SetBinding(VisualElement.WindowProperty, new Binding(".", BindingMode.OneTime, source: bound));
				throw new InvalidOperationException();
			}

			if (duringChanging)
				label.PropertyChanging += (_, e) => InstallAndThrow(e.PropertyName);
			else
				label.PropertyChanged += (_, e) => InstallAndThrow(e.PropertyName);

			Assert.Throws<InvalidOperationException>(() => { controller.Window = propagated; });
			Assert.Same(duringChanging ? original : propagated, label.Window);

			controller.Window = next;
			Assert.Same(next, label.Window);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void BoundWindowKeepsLoadedAndUnloadedNotifications(bool bindAfterAttach)
		{
			var label = new Label();
			var target = new Label();
			var binding = new Binding(nameof(Label.BindingContext), BindingMode.OneWayToSource, source: target);
			if (!bindAfterAttach)
				label.SetBinding(VisualElement.WindowProperty, binding);
			var loaded = 0;
			var unloaded = 0;
			label.Loaded += (_, _) => loaded++;
			label.Unloaded += (_, _) => unloaded++;

			var window = new Window(new ContentPage { Content = label });
			if (bindAfterAttach)
				label.SetBinding(VisualElement.WindowProperty, binding);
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
