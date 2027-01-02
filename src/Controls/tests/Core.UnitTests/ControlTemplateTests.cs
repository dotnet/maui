using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	using StackLayout = Microsoft.Maui.Controls.Compatibility.StackLayout;


	public class ControlTemplateTests : BaseTestFixture
	{
		public class ContentControl : StackLayout
		{
			public ContentControl()
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, new Binding("Name", source: RelativeBindingSource.TemplatedParent));

				Children.Add(label);
				Children.Add(new ContentPresenter());
			}
		}

		public class PresenterWrapper : ContentView
		{
			public PresenterWrapper()
			{
				Content = new ContentPresenter();
			}
		}

		public class TestView : ContentView
		{
			public static readonly BindableProperty NameProperty =
				BindableProperty.Create(nameof(Name), typeof(string), typeof(TestView), default(string));

			public string Name
			{
				get { return (string)GetValue(NameProperty); }
				set { SetValue(NameProperty, value); }
			}

			public TestView()
			{
				ControlTemplate = new ControlTemplate(typeof(ContentControl));
			}
		}

		[Fact]
		public void ResettingControlTemplateNullsPresenterContent()
		{
			var testView = new TestView
			{
				ControlTemplate = new ControlTemplate(typeof(PresenterWrapper))
			};

			var label = new Label();
			testView.Content = label;

			var child1 = ((IElementController)testView).LogicalChildren[0];
			var child2 = ((IElementController)child1).LogicalChildren[0];

			var originalPresenter = (ContentPresenter)child2;

			Assert.Equal(label, originalPresenter.Content);

			testView.ControlTemplate = new ControlTemplate(typeof(PresenterWrapper));

			Assert.Null(originalPresenter.Content);
		}

		[Fact]
		public void NestedTemplateBindings()
		{
			var testView = new TestView();

			var child1 = ((IElementController)testView).LogicalChildren[0];
			var child2 = ((IElementController)child1).LogicalChildren[0];

			var label = (Label)child2;

			Assert.Null(label.Text);

			testView.Name = "Bar";
			Assert.Equal("Bar", label.Text);
		}

		[Theory]
		[InlineData("Binding")]
		[InlineData("TypedBinding")]
		[InlineData("TemplateBinding")]
		public async Task RemovedTemplatedParentBindingDoesNotRetainDetachedLabel(string bindingType)
		{
			var root = new VerticalStackLayout();
			var label = DetachLabelWithPendingBinding(root, bindingType);

			var isAlive = await label.WaitForCollect();
			GC.KeepAlive(root);
			Assert.False(isAlive);
		}

		[Theory]
		[InlineData("Binding")]
		[InlineData("TypedBinding")]
		[InlineData("TemplateBinding")]
		public void RemovedTemplatedParentBindingDoesNotApplyWhenAncestorArrives(string bindingType)
		{
			var removed = new Label();
			var active = new Label();
			var root = new VerticalStackLayout { Children = { removed, active } };
			SetTemplatedParentBinding(removed, bindingType);
			SetTemplatedParentBinding(active, bindingType);
			removed.RemoveBinding(Label.TextProperty);

			var host = new ContentView
			{
				StyleId = "templated parent",
				ControlTemplate = new ControlTemplate(() => root)
			};

			Assert.Equal(host.StyleId, active.Text);
			Assert.Null(removed.Text);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference DetachLabelWithPendingBinding(VerticalStackLayout root, string bindingType)
		{
			var label = new Label();
			root.Children.Add(label);
			SetTemplatedParentBinding(label, bindingType);
			root.Children.Remove(label);
			label.RemoveBinding(Label.TextProperty);
			return new WeakReference(label);
		}

		static void SetTemplatedParentBinding(Label label, string bindingType)
		{
			switch (bindingType)
			{
				case "Binding":
					label.SetBinding(Label.TextProperty, new Binding(nameof(ContentView.StyleId), source: RelativeBindingSource.TemplatedParent));
					break;
				case "TypedBinding":
					label.SetBinding(Label.TextProperty, static (ContentView view) => view.StyleId, source: RelativeBindingSource.TemplatedParent);
					break;
				case "TemplateBinding":
					label.SetBinding(Label.TextProperty, new TemplateBinding(nameof(ContentView.StyleId)));
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(bindingType));
			}
		}

		[Fact]
		public void ParentControlTemplateDoesNotClearChildTemplate()
		{
			var parentView = new TestView();
			var childView = new TestView();

			parentView.Content = childView;
			childView.Content = new Button();

			var child1 = ((IElementController)childView).LogicalChildren[0];
			var child2 = ((IElementController)child1).LogicalChildren[1];

			var childPresenter = (ContentPresenter)child2;

			parentView.ControlTemplate = new ControlTemplate(typeof(ContentControl));
			Assert.NotNull(childPresenter.Content);
		}

		[Fact]
		public void NullConstructor()
		{
			Func<object> func = null;
			Assert.Throws<ArgumentNullException>(() => new ControlTemplate(func));
		}

		class TestPage : ContentPage
		{
			public static readonly BindableProperty NameProperty =
				BindableProperty.Create(nameof(Name), typeof(string), typeof(TestPage), null);

			public string Name
			{
				get { return (string)GetValue(NameProperty); }
				set { SetValue(NameProperty, value); }
			}
		}

		class TestContent : ContentView
		{
			public TestContent()
			{
				Content = new Entry();
				Content.SetBinding(Entry.TextProperty, new Binding("Name", BindingMode.TwoWay, source: RelativeBindingSource.TemplatedParent));
			}
		}

		class ViewModel : INotifyPropertyChanged
		{
			string name;

			public string Name
			{
				get { return name; }
				set
				{
					if (name == value)
						return;
					name = value;
					OnPropertyChanged();
				}
			}

			public event PropertyChangedEventHandler PropertyChanged;

			protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
			{
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
			}
		}

		[Fact]
		public void DoubleTwoWayBindingWorks()
		{
			var page = new TestPage();
			var viewModel = new ViewModel
			{
				Name = "Jason"
			};
			page.BindingContext = viewModel;

			page.ControlTemplate = new ControlTemplate(typeof(TestContent));
			page.SetBinding(TestPage.NameProperty, "Name");

			var entry = ((ContentView)((IElementController)page).LogicalChildren[0]).Content as Entry;
			((IElementController)entry).SetValueFromRenderer(Entry.TextProperty, "Bar");
			viewModel.Name = "Raz";

			Assert.Equal("Raz", page.Name);
			Assert.Equal("Raz", entry.Text);
		}
	}
}