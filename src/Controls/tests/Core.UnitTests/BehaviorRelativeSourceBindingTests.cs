using System;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class BehaviorRelativeSourceBindingTests : BaseTestFixture
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		// https://github.com/dotnet/maui/issues/24313
		public void AncestorBindingContextInItemTemplateResolvesFromTheAttachedElement(bool typed)
		{
			var pageVm = new PageViewModel();
			var page = new ContentPage { BindingContext = pageVm };
			var list = new StackLayout();
			page.Content = list;

			// As in a DataTemplate: the behavior is bound before it is attached, and its element is added to the tree later
			var behavior = new CommandBehavior();
			SetCommandBinding(behavior, new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PageViewModel)), typed);
			var itemRoot = new Grid { BindingContext = new ItemViewModel() };
			itemRoot.Behaviors.Add(behavior);

			Assert.Null(behavior.Command);

			list.Children.Add(itemRoot);

			Assert.Same(pageVm.Command, behavior.Command);

			var otherVm = new PageViewModel();
			page.BindingContext = otherVm;

			Assert.Same(otherVm.Command, behavior.Command);
		}

		[Fact]
		public void TheAttachedElementIsTheFirstAncestor()
		{
			var page = new ContentPage { BindingContext = new PageViewModel() };
			var itemRoot = new Grid();
			page.Content = itemRoot;

			var behavior = new CommandBehavior();
			behavior.SetBinding(CommandBehavior.ParameterProperty, new Binding(".", source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(ItemViewModel))));
			behavior.SetBinding(CommandBehavior.ElementProperty, new Binding(".", source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(Layout))));
			itemRoot.Behaviors.Add(behavior);

			Assert.Same(itemRoot, behavior.Element);
			Assert.Null(behavior.Parameter);

			// The element's BindingContext is commonly set after the behavior is attached, e.g. by an ItemsView
			var item = new ItemViewModel();
			itemRoot.BindingContext = item;

			Assert.Same(item, behavior.Parameter);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SelfIsTheBehavior(bool typed)
		{
			var behavior = new CommandBehavior();
			if (typed)
				behavior.SetBinding(CommandBehavior.ParameterProperty, static (CommandBehavior b) => b.Command, source: RelativeBindingSource.Self);
			else
				behavior.SetBinding(CommandBehavior.ParameterProperty, new Binding(nameof(CommandBehavior.Command), source: RelativeBindingSource.Self));

			var command = new Command(() => { });
			behavior.Command = command;

			Assert.Same(command, behavior.Parameter);
		}

		[Fact]
		public void DetachingResetsTheBinding()
		{
			var pageVm = new PageViewModel();
			var page = new ContentPage { BindingContext = pageVm };
			var itemRoot = new Grid();
			page.Content = itemRoot;

			var behavior = new CommandBehavior();
			SetCommandBinding(behavior, new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PageViewModel)), typed: false);
			itemRoot.Behaviors.Add(behavior);
			Assert.Same(pageVm.Command, behavior.Command);

			itemRoot.Behaviors.Remove(behavior);

			Assert.Null(behavior.Command);
		}

		[Fact]
		public void BehaviorAttachedToSeveralElementsHasNoAncestors()
		{
			var page1 = new ContentPage { BindingContext = new PageViewModel(), Content = new Grid() };
			var page2Vm = new PageViewModel();
			var page2 = new ContentPage { BindingContext = page2Vm, Content = new Grid() };

			var behavior = new CommandBehavior();
			SetCommandBinding(behavior, new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PageViewModel)), typed: false);
			((Grid)page1.Content).Behaviors.Add(behavior);
			((Grid)page2.Content).Behaviors.Add(behavior);

			Assert.Null(behavior.Command);

			((Grid)page1.Content).Behaviors.Remove(behavior);

			Assert.Same(page2Vm.Command, behavior.Command);
		}

		[Fact]
		public void BindingContextCanBeBoundToAnAncestorBindingContext()
		{
			var pageVm = new PageViewModel();
			var page = new ContentPage { BindingContext = pageVm };
			var itemRoot = new Grid { BindingContext = new ItemViewModel() };
			page.Content = itemRoot;

			var behavior = new CommandBehavior();
			behavior.SetBinding(BindableObject.BindingContextProperty, new Binding(".", source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PageViewModel))));
			behavior.SetBinding(CommandBehavior.CommandProperty, new Binding(nameof(PageViewModel.Command)));
			itemRoot.Behaviors.Add(behavior);

			Assert.Same(pageVm, behavior.BindingContext);
			Assert.Same(pageVm.Command, behavior.Command);
		}

		[Fact]
		// https://github.com/dotnet/maui/issues/24313
		public void PlatformBehaviorResolvesAncestorBeforeAttachingToThePlatformView()
		{
			var pageVm = new PageViewModel();
			var view = new ContentView();
			var page = new ContentPage { BindingContext = pageVm, Content = new StackLayout { view } };

			var behavior = new CommandPlatformBehavior();
			behavior.SetBinding(CommandPlatformBehavior.CommandProperty, new Binding(nameof(PageViewModel.Command), source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PageViewModel))));
			view.Behaviors.Add(behavior);
			view.Handler = new ContentViewHandlerStub();
			_ = new Window(page);

			Assert.Same(pageVm.Command, behavior.CommandWhenAttached);
		}

		static void SetCommandBinding(CommandBehavior behavior, RelativeBindingSource source, bool typed)
		{
			if (typed)
				behavior.SetBinding(CommandBehavior.CommandProperty, static (PageViewModel vm) => vm.Command, source: source);
			else
				behavior.SetBinding(CommandBehavior.CommandProperty, new Binding(nameof(PageViewModel.Command), source: source));
		}

		internal class PageViewModel
		{
			public ICommand Command { get; } = new Command(() => { });
		}

		internal class ItemViewModel
		{
		}

		internal class CommandBehavior : Behavior<View>
		{
			public static readonly BindableProperty CommandProperty = BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(CommandBehavior));
			public static readonly BindableProperty ParameterProperty = BindableProperty.Create(nameof(Parameter), typeof(object), typeof(CommandBehavior));
			public static readonly BindableProperty ElementProperty = BindableProperty.Create(nameof(Element), typeof(object), typeof(CommandBehavior));

			public ICommand Command
			{
				get => (ICommand)GetValue(CommandProperty);
				set => SetValue(CommandProperty, value);
			}

			public object Parameter
			{
				get => GetValue(ParameterProperty);
				set => SetValue(ParameterProperty, value);
			}

			public object Element
			{
				get => GetValue(ElementProperty);
				set => SetValue(ElementProperty, value);
			}
		}

		internal class CommandPlatformBehavior : PlatformBehavior<ContentView>
		{
			public static readonly BindableProperty CommandProperty = BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(CommandPlatformBehavior));

			public ICommand Command
			{
				get => (ICommand)GetValue(CommandProperty);
				set => SetValue(CommandProperty, value);
			}

			public ICommand CommandWhenAttached { get; private set; }

			protected override void OnAttachedTo(ContentView bindable, object platformView) => CommandWhenAttached = Command;
		}

		internal class ContentViewHandlerStub : ViewHandler<ContentView, object>
		{
			public ContentViewHandlerStub() : base(new PropertyMapper<IView>())
			{
			}

			protected override object CreatePlatformView() => new object();
		}
	}
}
