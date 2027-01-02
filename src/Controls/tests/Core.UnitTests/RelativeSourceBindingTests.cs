using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class RelativeSourceBindingTests : BaseTestFixture
	{
		[Fact]
		public void RelativeSourceSelfBinding()
		{
			Label label = new Label
			{
				StyleId = "label1"
			};
			label.SetBinding(Label.TextProperty, new Binding(nameof(Label.StyleId))
			{
				Source = RelativeBindingSource.Self
			});
			Assert.Equal(label.Text, label.StyleId);
		}

		[Fact]
		public void RelativeSourceSelfBinding_TypedBinding()
		{
			Label label = new Label
			{
				StyleId = "label1"
			};
			label.SetBinding(Label.TextProperty, static (Label label) => label.StyleId, source: RelativeBindingSource.Self);
			Assert.Equal(label.Text, label.StyleId);

			label.StyleId = "label2";
			Assert.Equal("label2", label.Text);
		}

		[Fact]
		public void RelativeSourceBinding_FindAncestor()
		{
			var stack = new StackLayout
			{
				StyleId = "stack1"
			};
			var label = new Label();
			stack.Children.Add(label);

			label.SetBinding(Label.TextProperty, new Binding("StyleId", source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(StackLayout), 1)));
			Assert.Equal("stack1", label.Text);

			stack.StyleId = "stack2";
			Assert.Equal("stack2", label.Text);
		}

		[Fact]
		public void RelativeSourceBinding_FindAncestor_TypedBinding()
		{
			var stack = new StackLayout
			{
				StyleId = "stack1"
			};
			var label = new Label();
			stack.Children.Add(label);

			label.SetBinding(Label.TextProperty, static (StackLayout stack) => stack.StyleId, source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(StackLayout), 1));
			Assert.Equal("stack1", label.Text);

			stack.StyleId = "stack2";
			Assert.Equal("stack2", label.Text);
		}

		[Fact]
		public void RelativeSourceBinding_FindAncestorBindingContext_TypedBindingDoesNotInvokeGetterWithNullSource()
		{
			var person = new PersonViewModel
			{
				Name = "Person 0"
			};
			var stack = new StackLayout
			{
				BindingContext = person
			};
			var label = new Label();
			stack.Children.Add(label);
			var nullSourceGetterCalls = 0;
			var binding = new TypedBinding<PersonViewModel, string>(
				source =>
				{
					if (source is null)
						nullSourceGetterCalls++;

					return (source?.Name, true);
				},
				null,
				null)
			{
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PersonViewModel), 1)
			};

			label.SetBinding(Label.TextProperty, binding);
			Assert.Equal(person.Name, label.Text);

			stack.Children.Clear();

			Assert.Equal(0, nullSourceGetterCalls);
			Assert.Null(label.Text);
		}

		[Fact]
		public void RelativeSourceBinding_TemplatedParent()
		{
			Label label = null;
			var template = new ControlTemplate(() =>
			{
				label = new Label();
				label.SetBinding(Label.TextProperty, new Binding("StyleId", source: RelativeBindingSource.TemplatedParent));
				return label;
			});

			var frame = new Frame
			{
				StyleId = "frame1",
				ControlTemplate = template
			};
			Assert.Equal("frame1", label?.Text);

			frame.StyleId = "frame2";
			Assert.Equal("frame2", label?.Text);
		}

		[Fact]
		public void RelativeSourceBinding_TemplatedParent_TypedBinding()
		{
			Label label = null;
			var template = new ControlTemplate(() =>
			{
				label = new Label();
				label.SetBinding(Label.TextProperty, static (Frame frame) => frame.StyleId, source: RelativeBindingSource.TemplatedParent);
				return label;
			});

			var frame = new Frame
			{
				StyleId = "frame1",
				ControlTemplate = template
			};
			Assert.Equal("frame1", label?.Text);

			frame.StyleId = "frame2";
			Assert.Equal("frame2", label?.Text);
		}

		[Fact]
		public void RelativeSourceAncestorTypeBinding()
		{
			Grid grid = new Grid();

			StackLayout stack0 = new StackLayout
			{
				BackgroundColor = Colors.Red
			};
			StackLayout stack1 = new StackLayout
			{
				BackgroundColor = Colors.Green
			};
			StackLayout stack2 = new StackLayout
			{
				BackgroundColor = Colors.Blue
			};

			Label label0 = new Label();
			Label label1 = new Label();
			Label label2 = new Label();
			var person0 = new PersonViewModel
			{
				Name = "Person 0",
			};
			var person1 = new PersonViewModel
			{
				Name = "Person 1",
			};
			var person2 = new PersonViewModel
			{
				Name = "Person 2",
			};

			stack2.Children.Add(stack1);
			stack1.Children.Add(stack0);
			stack0.Children.Add(grid);

			label0.SetBinding(Label.TextProperty, new Binding
			{
				Path = nameof(PersonViewModel.Name),
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PersonViewModel), 1)
			});
			label0.SetBinding(Label.TextColorProperty, new Binding
			{
				Path = nameof(StackLayout.BackgroundColor),
				Source = new RelativeBindingSource(
					RelativeBindingSourceMode.FindAncestor, typeof(StackLayout), 1)
			});
			Assert.Null(label0.Text);
			Assert.Equal(Label.TextColorProperty.DefaultValue, label0.TextColor);

			label1.SetBinding(Label.TextProperty, new Binding
			{
				Path = nameof(PersonViewModel.Name),
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PersonViewModel), 2)
			});
			label1.SetBinding(Label.TextColorProperty, new Binding
			{
				Path = nameof(StackLayout.BackgroundColor),
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(StackLayout), 2)
			});
			Assert.Null(label1.Text);
			Assert.Equal(Label.TextColorProperty.DefaultValue, label1.TextColor);

			label2.SetBinding(Label.TextProperty, new Binding
			{
				Path = nameof(PersonViewModel.Name),
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PersonViewModel), 3)
			});
			label2.SetBinding(Label.TextColorProperty, new Binding
			{
				Path = nameof(StackLayout.BackgroundColor),
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(StackLayout), 3)
			});
			Assert.Null(label2.Text);
			Assert.Equal(Label.TextColorProperty.DefaultValue, label2.TextColor);

			grid.Children.Add(label0);
			grid.Children.Add(label1);
			grid.Children.Add(label2);

			//// BindingContext changes

			// stack2
			//		stack1
			//			stack0
			//				grid
			//					label0 (min level 1)	= stack0/null
			//					label1 (min level 2)	= stack1/null
			//					label2 (min level 3)	= stack2/null
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, stack2.BackgroundColor);
			Assert.Null(label0.Text);
			Assert.Null(label1.Text);
			Assert.Null(label2.Text);

			// stack2	(person2)
			//		stack1 (person2*)
			//			stack0 (person2*)
			//				grid (person2*)
			//					label0 (min level 1)	= stack0/person2
			//					label1 (min level 2)	= stack1/null
			//					label2 (min level 3)	= stack2/null
			stack2.BindingContext = person2;
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, stack2.BackgroundColor);
			Assert.Equal(label0.Text, person2.Name);
			Assert.Null(label1.Text);
			Assert.Null(label2.Text);

			// stack2	(person2)
			//		stack1 (person1)
			//			stack0 (person1*)
			//				grid (person1*)
			//					label0 (min level 1)	= stack0/person1
			//					label1 (min level 2)	= stack1/person2
			//					label2 (min level 3)	= stack2/null
			stack1.BindingContext = person1;
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, stack2.BackgroundColor);
			Assert.Equal(label0.Text, person1.Name);
			Assert.Equal(label1.Text, person2.Name);
			Assert.Equal(Label.TextProperty.DefaultValue, label2.Text);

			// stack2	(person2)
			//		stack1 (person1)
			//			stack0 (person0)
			//				grid (person0*)
			//					label0 (min level 1)	= stack0/person0
			//					label1 (min level 2)	= stack1/person1
			//					label2 (min level 3)	= stack2/person2
			stack0.BindingContext = person0;
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, stack2.BackgroundColor);
			Assert.Equal(label0.Text, person0.Name);
			Assert.Equal(label1.Text, person1.Name);
			Assert.Equal(label2.Text, person2.Name);

			// stack2	
			//		stack1 (person1)
			//			stack0 (person0)
			//				grid (person0*)
			//					label0 (min level 1)	= stack0/person0
			//					label1 (min level 2)	= stack1/person1
			//					label2 (min level 3)	= stack2/null
			stack2.BindingContext = null;
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, stack2.BackgroundColor);
			Assert.Equal(label0.Text, person0.Name);
			Assert.Equal(label1.Text, person1.Name);
			Assert.Null(label2.Text);

			// stack2
			//		stack1
			//			stack0 (person0)
			//				grid (person0*)
			//					label0 (min level 1)	= stack0/person0
			//					label1 (min level 2)	= stack1/null
			//					label2 (min level 3)	= stack2/null
			stack1.BindingContext = null;
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, stack2.BackgroundColor);
			Assert.Equal(label0.Text, person0.Name);
			Assert.Null(label1.Text);
			Assert.Null(label2.Text);

			// stack2
			//		stack1
			//			stack0
			//					label0 (min level 1)	= stack0/null
			//					label1 (min level 2)	= stack1/null
			//					label2 (min level 3)	= stack2/null
			stack0.BindingContext = null;
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, stack2.BackgroundColor);
			Assert.Null(label0.Text);
			Assert.Null(label1.Text);
			Assert.Null(label2.Text);

			stack0.BindingContext = person0;
			stack1.BindingContext = person1;
			stack2.BindingContext = person2;

			//// Parent Changes

			// stack2 (person2) 
			// stack1 (person1)
			//		stack0 (person0)
			//				label0 (min level 1)	= stack0/person0
			//				label1 (min level 2)	= stack1/person1
			//				label2 (min level 3)	= null/null
			stack2.Children.Clear();
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, StackLayout.BackgroundColorProperty.DefaultValue);
			Assert.Equal(label0.Text, person0.Name);
			Assert.Equal(label1.Text, person1.Name);
			Assert.Null(label2.Text);

			// stack2 (person2) 
			// stack1 (person1) 
			// stack0 (person0)
			//			label0 (min level 1)	= stack0/person0
			//			label1 (min level 2)	= null/null
			//			label2 (min level 3)	= null/null
			stack1.Children.Clear();
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, StackLayout.BackgroundColorProperty.DefaultValue);
			Assert.Equal(label2.TextColor, StackLayout.BackgroundColorProperty.DefaultValue);
			Assert.Equal(label0.Text, person0.Name);
			Assert.Null(label1.Text);
			Assert.Null(label2.Text);

			// stack2 (person2) 
			// stack1 (person1) 
			// stack0 (person0)
			// grid
			//		label0 (min level 1)	= null/null
			//		label1 (min level 2)	= null/null
			//		label2 (min level 3)	= null/null
			stack0.Children.Clear();
			Assert.Equal(label0.TextColor, StackLayout.BackgroundColorProperty.DefaultValue);
			Assert.Equal(label1.TextColor, StackLayout.BackgroundColorProperty.DefaultValue);
			Assert.Equal(label2.TextColor, StackLayout.BackgroundColorProperty.DefaultValue);
			Assert.Null(label0.Text);
			Assert.Null(label1.Text);
			Assert.Null(label2.Text);
		}

		[Fact]
		public void RelativeSourceAncestorTypeBinding_TypedBinding()
		{
			Grid grid = new Grid();

			StackLayout stack0 = new StackLayout
			{
				BackgroundColor = Colors.Red
			};
			StackLayout stack1 = new StackLayout
			{
				BackgroundColor = Colors.Green
			};
			StackLayout stack2 = new StackLayout
			{
				BackgroundColor = Colors.Blue
			};

			Label label0 = new Label();
			Label label1 = new Label();
			Label label2 = new Label();
			var person0 = new PersonViewModel
			{
				Name = "Person 0",
			};
			var person1 = new PersonViewModel
			{
				Name = "Person 1",
			};
			var person2 = new PersonViewModel
			{
				Name = "Person 2",
			};

			stack2.Children.Add(stack1);
			stack1.Children.Add(stack0);
			stack0.Children.Add(grid);

			label0.SetBinding(Label.TextProperty, static (PersonViewModel vm) => vm.Name, source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PersonViewModel), 1));
			label0.SetBinding(Label.TextColorProperty, static (StackLayout stack) => stack.BackgroundColor, source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(StackLayout), 1));
			Assert.Null(label0.Text);
			Assert.Equal(Label.TextColorProperty.DefaultValue, label0.TextColor);

			label1.SetBinding(Label.TextProperty, static (PersonViewModel vm) => vm.Name, source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PersonViewModel), 2));
			label1.SetBinding(Label.TextColorProperty, static (StackLayout stack) => stack.BackgroundColor, source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(StackLayout), 2));
			Assert.Null(label1.Text);
			Assert.Equal(Label.TextColorProperty.DefaultValue, label1.TextColor);

			label2.SetBinding(Label.TextProperty, static (PersonViewModel vm) => vm.Name, source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PersonViewModel), 3));
			label2.SetBinding(Label.TextColorProperty, static (StackLayout vm) => vm.BackgroundColor, source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(StackLayout), 3));
			Assert.Null(label2.Text);
			Assert.Equal(Label.TextColorProperty.DefaultValue, label2.TextColor);

			grid.Children.Add(label0);
			grid.Children.Add(label1);
			grid.Children.Add(label2);

			//// BindingContext changes

			// stack2
			//		stack1
			//			stack0
			//				grid
			//					label0 (min level 1)	= stack0/null
			//					label1 (min level 2)	= stack1/null
			//					label2 (min level 3)	= stack2/null
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, stack2.BackgroundColor);
			Assert.Null(label0.Text);
			Assert.Null(label1.Text);
			Assert.Null(label2.Text);

			// stack2	(person2)
			//		stack1 (person2*)
			//			stack0 (person2*)
			//				grid (person2*)
			//					label0 (min level 1)	= stack0/person2
			//					label1 (min level 2)	= stack1/null
			//					label2 (min level 3)	= stack2/null
			stack2.BindingContext = person2;
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, stack2.BackgroundColor);
			Assert.Equal(label0.Text, person2.Name);
			Assert.Null(label1.Text);
			Assert.Null(label2.Text);

			// stack2	(person2)
			//		stack1 (person1)
			//			stack0 (person1*)
			//				grid (person1*)
			//					label0 (min level 1)	= stack0/person1
			//					label1 (min level 2)	= stack1/person2
			//					label2 (min level 3)	= stack2/null
			stack1.BindingContext = person1;
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, stack2.BackgroundColor);
			Assert.Equal(label0.Text, person1.Name);
			Assert.Equal(label1.Text, person2.Name);
			Assert.Equal(Label.TextProperty.DefaultValue, label2.Text);

			// stack2	(person2)
			//		stack1 (person1)
			//			stack0 (person0)
			//				grid (person0*)
			//					label0 (min level 1)	= stack0/person0
			//					label1 (min level 2)	= stack1/person1
			//					label2 (min level 3)	= stack2/person2
			stack0.BindingContext = person0;
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, stack2.BackgroundColor);
			Assert.Equal(label0.Text, person0.Name);
			Assert.Equal(label1.Text, person1.Name);
			Assert.Equal(label2.Text, person2.Name);

			// stack2	
			//		stack1 (person1)
			//			stack0 (person0)
			//				grid (person0*)
			//					label0 (min level 1)	= stack0/person0
			//					label1 (min level 2)	= stack1/person1
			//					label2 (min level 3)	= stack2/null
			stack2.BindingContext = null;
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, stack2.BackgroundColor);
			Assert.Equal(label0.Text, person0.Name);
			Assert.Equal(label1.Text, person1.Name);
			Assert.Null(label2.Text);

			// stack2
			//		stack1
			//			stack0 (person0)
			//				grid (person0*)
			//					label0 (min level 1)	= stack0/person0
			//					label1 (min level 2)	= stack1/null
			//					label2 (min level 3)	= stack2/null
			stack1.BindingContext = null;
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, stack2.BackgroundColor);
			Assert.Equal(label0.Text, person0.Name);
			Assert.Null(label1.Text);
			Assert.Null(label2.Text);

			// stack2
			//		stack1
			//			stack0
			//					label0 (min level 1)	= stack0/null
			//					label1 (min level 2)	= stack1/null
			//					label2 (min level 3)	= stack2/null
			stack0.BindingContext = null;
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, stack2.BackgroundColor);
			Assert.Null(label0.Text);
			Assert.Null(label1.Text);
			Assert.Null(label2.Text);

			stack0.BindingContext = person0;
			stack1.BindingContext = person1;
			stack2.BindingContext = person2;

			//// Parent Changes

			// stack2 (person2) 
			// stack1 (person1)
			//		stack0 (person0)
			//				label0 (min level 1)	= stack0/person0
			//				label1 (min level 2)	= stack1/person1
			//				label2 (min level 3)	= null/null
			stack2.Children.Clear();
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, stack1.BackgroundColor);
			Assert.Equal(label2.TextColor, StackLayout.BackgroundColorProperty.DefaultValue);
			Assert.Equal(label0.Text, person0.Name);
			Assert.Equal(label1.Text, person1.Name);
			Assert.Null(label2.Text);

			// stack2 (person2) 
			// stack1 (person1) 
			// stack0 (person0)
			//			label0 (min level 1)	= stack0/person0
			//			label1 (min level 2)	= null/null
			//			label2 (min level 3)	= null/null
			stack1.Children.Clear();
			Assert.Equal(label0.TextColor, stack0.BackgroundColor);
			Assert.Equal(label1.TextColor, StackLayout.BackgroundColorProperty.DefaultValue);
			Assert.Equal(label2.TextColor, StackLayout.BackgroundColorProperty.DefaultValue);
			Assert.Equal(label0.Text, person0.Name);
			Assert.Null(label1.Text);
			Assert.Null(label2.Text);

			// stack2 (person2) 
			// stack1 (person1) 
			// stack0 (person0)
			// grid
			//		label0 (min level 1)	= null/null
			//		label1 (min level 2)	= null/null
			//		label2 (min level 3)	= null/null
			stack0.Children.Clear();
			Assert.Equal(label0.TextColor, StackLayout.BackgroundColorProperty.DefaultValue);
			Assert.Equal(label1.TextColor, StackLayout.BackgroundColorProperty.DefaultValue);
			Assert.Equal(label2.TextColor, StackLayout.BackgroundColorProperty.DefaultValue);
			Assert.Null(label0.Text);
			Assert.Null(label1.Text);
			Assert.Null(label2.Text);
		}

		// More items than ScalableEventHandler.ListThreshold, so the shared ancestors' ParentSet,
		// BindingContextChanged and PropertyChanged handlers are kept in lists.
		[Theory]
		[InlineData(false, RelativeBindingSourceMode.FindAncestor)]
		[InlineData(true, RelativeBindingSourceMode.FindAncestor)]
		[InlineData(false, RelativeBindingSourceMode.FindAncestorBindingContext)]
		[InlineData(true, RelativeBindingSourceMode.FindAncestorBindingContext)]
		public void ManyItemAncestorBindingsFollowTreeChanges(bool typed, RelativeBindingSourceMode mode)
		{
			const int itemCount = 50;
			var findAncestor = mode == RelativeBindingSourceMode.FindAncestor;
			var stack = new VerticalStackLayout();
			BindableLayout.SetItemTemplate(stack, new DataTemplate(() =>
			{
				var label = new Label();
				var source = new RelativeBindingSource(mode, findAncestor ? typeof(ContentPage) : typeof(TitleViewModel));
				if (findAncestor && typed)
					label.SetBinding(Label.TextProperty, static (ContentPage page) => page.Title, source: source);
				else if (findAncestor)
					label.SetBinding(Label.TextProperty, new Binding(nameof(ContentPage.Title), source: source));
				else if (typed)
					label.SetBinding(Label.TextProperty, static (TitleViewModel vm) => vm.Title, source: source);
				else
					label.SetBinding(Label.TextProperty, new Binding(nameof(TitleViewModel.Title), source: source));
				return new Border { Content = new Grid { label } };
			}));
			var items = new List<int>();
			for (var i = 0; i < itemCount; i++)
				items.Add(i);
			BindableLayout.SetItemsSource(stack, items);
			var middle = new Grid { stack };

			var page1 = CreatePage("Page 1", new ScrollView { Content = middle });
			AssertAllLabels("Page 1");

			SetTitle(page1, "Page 1 changed");
			AssertAllLabels("Page 1 changed");

			((ScrollView)page1.Content).Content = null;
			AssertAllLabels(null);

			var page2 = CreatePage("Page 2", new Grid { middle });
			AssertAllLabels("Page 2");

			// Removing items leaves the remaining items' subscriptions on the shared ancestors working.
			for (var i = 0; i < 10; i++)
				stack.RemoveAt(0);
			SetTitle(page2, "After removal");
			Assert.Equal(itemCount - 10, stack.Count);
			AssertAllLabels("After removal");

			if (!findAncestor)
			{
				page2.BindingContext = new TitleViewModel { Title = "New context" };
				AssertAllLabels("New context");
			}

			GC.KeepAlive(page1);
			GC.KeepAlive(page2);

			ContentPage CreatePage(string title, View content)
				=> new ContentPage { Title = title, BindingContext = new TitleViewModel { Title = title }, Content = content };

			void SetTitle(ContentPage page, string title)
			{
				page.Title = title;
				((TitleViewModel)page.BindingContext).Title = title;
			}

			void AssertAllLabels(string expected)
			{
				foreach (Border border in stack)
					Assert.Equal(expected, ((Label)((Grid)border.Content)[0]).Text);
			}
		}

		internal class TitleViewModel : INotifyPropertyChanged
		{
			string _title;

			public string Title
			{
				get => _title;
				set
				{
					_title = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
				}
			}

			public event PropertyChangedEventHandler PropertyChanged;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void AncestorBindingInTreeBuiltBottomUpFollowsReparenting(bool typed)
		{
			var label = new Label();
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(ContentPage));
			if (typed)
				label.SetBinding(Label.TextProperty, static (ContentPage page) => page.Title, source: source);
			else
				label.SetBinding(Label.TextProperty, new Binding(nameof(ContentPage.Title), source: source));

			// As XAML builds trees: the label first, then each of its ancestors.
			var inner = new Grid { label };
			var middle = new Grid { inner };
			var outer = new VerticalStackLayout { middle };
			Assert.Null(label.Text);

			var page1 = new ContentPage { Title = "Page 1", Content = outer };
			Assert.Equal("Page 1", label.Text);

			outer.Remove(middle);
			Assert.Null(label.Text);

			var page2 = new ContentPage { Title = "Page 2", Content = new Grid { middle } };
			Assert.Equal("Page 2", label.Text);

			// The chain still tracks the ancestors that were added to it.
			page1.Title = "Changed";
			page2.Title = "Page 2 changed";
			Assert.Equal("Page 2 changed", label.Text);
		}

		[Theory]
		[InlineData(false, RelativeBindingSourceMode.FindAncestor)]
		[InlineData(true, RelativeBindingSourceMode.FindAncestor)]
		[InlineData(false, RelativeBindingSourceMode.FindAncestorBindingContext)]
		[InlineData(true, RelativeBindingSourceMode.FindAncestorBindingContext)]
		public void UnmatchedAncestorAttachmentRestoresFallback(bool typed, RelativeBindingSourceMode mode)
		{
			var source = new RelativeBindingSource(mode, typeof(StackLayout));
			var label = new Label();
			if (typed)
				label.SetBinding(Label.TextProperty, static (StackLayout stack) => stack.StyleId, BindingMode.TwoWay, source: source, fallbackValue: "empty");
			else
				label.SetBinding(Label.TextProperty, new Binding(nameof(Element.StyleId), BindingMode.TwoWay, source: source) { FallbackValue = "empty" });

			var textChanges = new List<string>();
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Text))
					textChanges.Add(label.Text);
			};

			Assert.Equal("empty", label.Text);
			((IElementController)label).SetValueFromRenderer(Label.TextProperty, "draft");
			Assert.Equal("draft", label.Text);

			var host = new Grid { label };
			Assert.Equal("empty", label.Text);
			Assert.Equal(new[] { "draft", "empty" }, textChanges);

			// A deeper unmatched extension still must not raise a Text change when the value is unchanged.
			_ = new Grid { host };
			Assert.Equal(new[] { "draft", "empty" }, textChanges);
		}

		[Fact]
		public void UnmatchedAncestorAttachmentReevaluatesTypedBindingDefault()
		{
			var property = BindableProperty.Create("ParentAwareValue", typeof(string), typeof(Label),
				defaultValueCreator: static bindable => ((Label)bindable).Parent is null ? "detached" : "attached");
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(StackLayout));
			var label = new Label();
			label.SetBinding(property, static (StackLayout stack) => stack.StyleId, source: source);
			Assert.Equal("detached", label.GetValue(property));

			_ = new Grid { label };
			Assert.Equal("attached", label.GetValue(property));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void DetachedAncestorBindingIgnoresSourceChangesAndTargetEdits(bool typed)
		{
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(StackLayout));
			var label = new Label();
			if (typed)
				label.SetBinding(Label.TextProperty, static (StackLayout stack) => stack.StyleId, BindingMode.TwoWay, source: source);
			else
				label.SetBinding(Label.TextProperty, new Binding(nameof(Element.StyleId), BindingMode.TwoWay, source: source));

			var host = new Grid { label };
			var formerAncestor = new StackLayout { StyleId = "former", Children = { host } };
			Assert.Equal("former", label.Text);

			formerAncestor.Remove(host);
			formerAncestor.StyleId = "detached";
			Assert.Null(label.Text);
			((IElementController)label).SetValueFromRenderer(Label.TextProperty, "detached edit");
			Assert.Equal("detached", formerAncestor.StyleId);

			var newRoot = new Grid { host };
			formerAncestor.StyleId = "changed";
			Assert.Null(label.Text);
			((IElementController)label).SetValueFromRenderer(Label.TextProperty, "unmatched edit");
			Assert.Equal("changed", formerAncestor.StyleId);

			var newAncestor = new StackLayout { StyleId = "new", Children = { newRoot } };
			Assert.Equal("new", label.Text);
			((IElementController)label).SetValueFromRenderer(Label.TextProperty, "new edit");
			Assert.Equal("new edit", newAncestor.StyleId);
		}

		[Fact]
		public void AncestorBindingWithLevelInTreeBuiltBottomUp()
		{
			var label = new Label();
			label.SetBinding(Label.TextProperty, new Binding(nameof(StackLayout.StyleId), source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(StackLayout), ancestorLevel: 2)));

			var inner = new StackLayout { StyleId = "inner" };
			inner.Add(label);
			var grid = new Grid { inner };
			Assert.Null(label.Text);

			var outer = new StackLayout { StyleId = "outer" };
			outer.Add(grid);
			Assert.Equal("outer", label.Text);

			var outermost = new StackLayout { StyleId = "outermost" };
			outermost.Add(outer);
			Assert.Equal("outer", label.Text);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void AncestorBindingContextBindingInTreeBuiltBottomUp(bool typed)
		{
			var unrelatedContext = new object();
			var label = new Label { BindingContext = unrelatedContext };
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PersonViewModel));
			if (typed)
				label.SetBinding(Label.TextProperty, static (PersonViewModel person) => person.Name, source: source);
			else
				label.SetBinding(Label.TextProperty, new Binding(nameof(PersonViewModel.Name), source: source));

			// Block context propagation so only the stack's own notification can reapply the binding.
			var grid = new Grid { BindingContext = unrelatedContext, Children = { new Grid { label } } };
			var stack = new StackLayout { grid };
			Assert.Null(label.Text);

			stack.BindingContext = new PersonViewModel { Name = "Person" };
			Assert.Equal("Person", label.Text);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void OneTimeTemplatedParentEvaluatesAfterFactoryReturns(bool typed)
		{
			var view = new ContentView { StyleId = "before" };
			var label = new Label();
			view.ControlTemplate = new ControlTemplate(() =>
			{
				BindTemplatedParentStyleId(label, typed, BindingMode.OneTime);
				view.StyleId = "ready";
				return label;
			});

			Assert.Equal("ready", label.Text);
			view.StyleId = "after";
			Assert.Equal("ready", label.Text);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TemplatedParentUsesOwnerOfTemplateThatAttachesElement(bool typed)
		{
			var label = new Label();
			var outer = new ContentView { StyleId = "outer" };
			outer.ControlTemplate = new ControlTemplate(() =>
			{
				BindTemplatedParentStyleId(label, typed);
				return new ContentView { StyleId = "inner", ControlTemplate = new ControlTemplate(() => label) };
			});

			Assert.Equal("inner", label.Text);
		}

		static void BindTemplatedParentStyleId(Label label, bool typed, BindingMode mode = BindingMode.Default)
		{
			if (typed)
				label.SetBinding(Label.TextProperty, static (Element element) => element.StyleId, mode, source: RelativeBindingSource.TemplatedParent);
			else
				label.SetBinding(Label.TextProperty, new Binding(nameof(Element.StyleId), mode, source: RelativeBindingSource.TemplatedParent));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TemplatedParentBindingsInNestedTemplatesResolveToTheirTemplatedViews(bool typed)
		{
			Label inOuterTemplate = null, presentedByInner = null, inInnerTemplate = null;
			var innerTemplate = new ControlTemplate(() =>
			{
				inInnerTemplate = new Label();
				BindTemplatedParentStyleId(inInnerTemplate, typed);
				return new VerticalStackLayout { inInnerTemplate, new ContentPresenter() };
			});
			var outerTemplate = new ControlTemplate(() =>
			{
				inOuterTemplate = new Label();
				BindTemplatedParentStyleId(inOuterTemplate, typed);
				presentedByInner = new Label();
				var inner = new ContentView { StyleId = "inner", ControlTemplate = innerTemplate, Content = presentedByInner };
				return new Grid { new VerticalStackLayout { inOuterTemplate, inner } };
			});

			var outer = new ContentView { StyleId = "outer", ControlTemplate = outerTemplate };

			// Bind after attachment so the synchronous walk sees and skips the inner presenter owner.
			Assert.IsType<ContentPresenter>(presentedByInner.RealParent);
			BindTemplatedParentStyleId(presentedByInner, typed);

			Assert.Equal("outer", inOuterTemplate.Text);
			Assert.Equal("outer", presentedByInner.Text);
			Assert.Equal("inner", inInnerTemplate.Text);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RelativeSourceBindingOnRowDefinitionThrowsWithWorkaroundHint(bool typed)
		{
			var row = new RowDefinition();
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(ContentPage));

			var ex = Assert.Throws<InvalidOperationException>(() =>
			{
				if (typed)
					row.SetBinding(RowDefinition.HeightProperty, static (ContentPage page) => page.BindingContext, source: source);
				else
					row.SetBinding(RowDefinition.HeightProperty, new Binding(nameof(ContentPage.BindingContext), source: source));
			});
			Assert.Contains("x:Reference", ex.Message, StringComparison.Ordinal);
		}

		internal class PersonViewModel
		{
			public string Name { get; set; }
		}

		sealed class VolumeViewModel : INotifyPropertyChanged
		{
			double _volume;

			public event PropertyChangedEventHandler PropertyChanged;

			public double Volume
			{
				get => _volume;
				set
				{
					_volume = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Volume)));
				}
			}
		}

		static BindingBase CreateAncestorVolumeBinding(bool typed, BindingMode mode = BindingMode.TwoWay)
		{
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(VolumeViewModel), 1);

			if (typed)
			{
				return new TypedBinding<VolumeViewModel, double>(
					vm => (vm.Volume, true),
					(vm, value) => vm.Volume = value,
					new[] { new Tuple<Func<VolumeViewModel, object>, string>(vm => vm, nameof(VolumeViewModel.Volume)) })
				{
					Mode = mode,
					Source = source
				};
			}

			return new Binding(nameof(VolumeViewModel.Volume), mode, source: source);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TwoWayAncestorBindingFollowsSourceAfterEditWhenRowGetsItsBindingContext(bool typed)
		{
			var viewModel = new VolumeViewModel { Volume = 10 };
			var page = new ContentPage { BindingContext = viewModel };
			var row = new StackLayout();
			var slider = new Slider(0, 100, 0);
			row.Children.Add(slider);
			page.Content = row;
			slider.SetBinding(Slider.ValueProperty, CreateAncestorVolumeBinding(typed));

			row.BindingContext = new object();

			((ISlider)slider).Value = 40;
			Assert.Equal(40, viewModel.Volume);

			viewModel.Volume = 70;
			Assert.Equal(70, slider.Value);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TwoWayAncestorBindingFollowsSourceAfterEditWhenPageGetsBindingContextLate(bool typed)
		{
			var viewModel = new VolumeViewModel { Volume = 10 };
			var page = new ContentPage();
			var slider = new Slider(0, 100, 0);
			page.Content = slider;
			slider.SetBinding(Slider.ValueProperty, CreateAncestorVolumeBinding(typed));

			page.BindingContext = viewModel;
			Assert.Equal(10, slider.Value);

			slider.Value = 40;
			Assert.Equal(40, viewModel.Volume);

			viewModel.Volume = 70;
			Assert.Equal(70, slider.Value);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TwoWayAncestorBindingFollowsSourceAfterValueSetFromCodeInRow(bool typed)
		{
			var viewModel = new VolumeViewModel { Volume = 10 };
			var page = new ContentPage { BindingContext = viewModel };
			var row = new StackLayout();
			var slider = new Slider(0, 100, 0);
			row.Children.Add(slider);
			page.Content = row;
			slider.SetBinding(Slider.ValueProperty, CreateAncestorVolumeBinding(typed));
			row.BindingContext = new object();

			slider.Value = 40;
			viewModel.Volume = 70;

			Assert.Equal(70, slider.Value);
		}

		[Theory]
		[InlineData(false, BindingMode.OneWay)]
		[InlineData(true, BindingMode.OneWay)]
		[InlineData(false, BindingMode.OneTime)]
		[InlineData(true, BindingMode.OneTime)]
		[InlineData(false, BindingMode.OneWayToSource)]
		[InlineData(true, BindingMode.OneWayToSource)]
		public void NonTwoWayAncestorBindingsKeepTheirBehaviorWhenBindingContextChanges(bool typed, BindingMode mode)
		{
			var viewModel = new VolumeViewModel { Volume = 10 };
			var page = new ContentPage { BindingContext = viewModel };
			var row = new StackLayout();
			var slider = new Slider(0, 100, 0);
			row.Children.Add(slider);
			page.Content = row;
			slider.SetBinding(Slider.ValueProperty, CreateAncestorVolumeBinding(typed, mode));

			row.BindingContext = new object();

			switch (mode)
			{
				case BindingMode.OneWay:
					viewModel.Volume = 70;
					Assert.Equal(70, slider.Value);
					break;
				case BindingMode.OneTime:
					viewModel.Volume = 70;
					Assert.Equal(10, slider.Value);
					break;
				case BindingMode.OneWayToSource:
					slider.Value = 40;
					Assert.Equal(40, viewModel.Volume);
					viewModel.Volume = 70;
					Assert.Equal(40, slider.Value);
					break;
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public void AncestorBindingInVisualStateSetterShowsSourceValue(bool typed, bool pageGetsBindingContextLate)
		{
			var viewModel = new VolumeViewModel { Volume = 10 };
			var page = new ContentPage();
			var row = new StackLayout();
			var slider = new Slider(0, 100, 0);
			row.Children.Add(slider);

			var state = new VisualState { Name = "Active" };
			state.Setters.Add(new Setter { Property = Slider.ValueProperty, Value = CreateAncestorVolumeBinding(typed, BindingMode.OneWay) });
			VisualStateManager.SetVisualStateGroups(slider, new VisualStateGroupList
			{
				new VisualStateGroup { Name = "Group", States = { new VisualState { Name = "Inactive" }, state } }
			});

			if (!pageGetsBindingContextLate)
				page.BindingContext = viewModel;

			page.Content = row;
			VisualStateManager.GoToState(slider, "Inactive");
			VisualStateManager.GoToState(slider, "Active");

			if (pageGetsBindingContextLate)
				page.BindingContext = viewModel;

			row.BindingContext = new object();

			Assert.Equal(10, slider.Value);

			viewModel.Volume = 70;

			Assert.Equal(70, slider.Value);
		}

		[Fact]
		public void TypedAncestorBindingToBindingContextDoesNotRefreshItself()
		{
			var page = new ContentPage { BindingContext = new VolumeViewModel { Volume = 10 } };
			var label = new Label();
			page.Content = label;
			var reads = 0;
			var binding = new TypedBinding<VolumeViewModel, DayOfWeek>(
				// Bound the number of reads so the regression fails without hanging the runner.
				vm => (vm.Volume == 10 ? DayOfWeek.Monday : DayOfWeek.Tuesday, ++reads <= 3), null, null)
			{
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(VolumeViewModel), 1)
			};

			label.SetBinding(BindableObject.BindingContextProperty, binding);

			Assert.Equal(DayOfWeek.Monday, label.BindingContext);
			Assert.Equal(1, reads);

			page.BindingContext = new VolumeViewModel { Volume = 20 };

			Assert.Equal(DayOfWeek.Tuesday, label.BindingContext);
			Assert.Equal(2, reads);
		}

		sealed class DayViewModel : INotifyPropertyChanged
		{
			public event PropertyChangedEventHandler PropertyChanged;
			public DayOfWeek Day { get; private set; } = DayOfWeek.Monday;

			public void SelectDay(DayOfWeek day)
			{
				Day = day;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Day)));
			}
		}

		[Fact]
		public void StringPathAncestorBindingToBindingContextDoesNotRefreshItself()
		{
			var model = new DayViewModel();
			var label = new Label();
			var page = new ContentPage { BindingContext = model, Content = label };
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(DayViewModel), 1);
			var active = new VisualState { Name = "Active" };
			active.Setters.Add(new Setter { Property = BindableObject.BindingContextProperty, Value = new Binding(nameof(DayViewModel.Day), source: source) });
			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList
			{
				new VisualStateGroup { Name = "Group", States = { new VisualState { Name = "Inactive" }, active } }
			});
			Assert.True(VisualStateManager.GoToState(label, "Active"));
			Assert.Equal(DayOfWeek.Monday, label.BindingContext);

			var notifications = 0;
			label.BindingContextChanged += (_, _) =>
			{
				// Stop the binding if it loops so the regression fails without hanging.
				if (label.BindingContext is DayOfWeek && ++notifications == 3)
					VisualStateManager.GoToState(label, "Inactive");
			};

			model.SelectDay(DayOfWeek.Tuesday);

			Assert.Equal(1, notifications);
			Assert.Equal(DayOfWeek.Tuesday, label.BindingContext);
			page.BindingContext = new DayViewModel();
			Assert.Equal(DayOfWeek.Monday, label.BindingContext);
		}

		[Fact]
		public void QueuedTypedAncestorBindingValueDoesNotSurviveVisualStateExit()
		{
			var page = new ContentPage { BindingContext = new VolumeViewModel { Volume = 20 } };
			var row = new StackLayout { BindingContext = new object() };
			var slider = new Slider(0, 100, 0);
			row.Children.Add(slider);
			page.Content = row;

			var active = new VisualState { Name = "Active" };
			active.Setters.Add(new Setter { Property = Slider.ValueProperty, Value = CreateAncestorVolumeBinding(true, BindingMode.OneWay) });
			var inactive = new VisualState { Name = "Inactive" };
			VisualStateManager.SetVisualStateGroups(slider, new VisualStateGroupList
			{
				new VisualStateGroup { Name = "Group", States = { inactive, active } }
			});
			Assert.True(VisualStateManager.GoToState(slider, "Inactive"));

			var nearer = new VolumeViewModel { Volume = 30 };
			slider.ValueChanged += (_, args) =>
			{
				if (args.NewValue == 20)
				{
					row.BindingContext = nearer;
					VisualStateManager.GoToState(slider, "Inactive");
				}
			};

			Assert.True(VisualStateManager.GoToState(slider, "Active"));
			Assert.Equal("Inactive", VisualStateManager.GetVisualStateGroups(slider)[0].CurrentState.Name);
			Assert.Same(nearer, row.BindingContext);
			Assert.Equal(0, slider.Value);
		}

		[Fact]
		public void QueuedStringPathAncestorBindingValueDoesNotSurviveVisualStateExit()
		{
			var model = new VolumeViewModel { Volume = 10 };
			var page = new ContentPage { BindingContext = model };
			var row = new StackLayout { BindingContext = new object() };
			var slider = new Slider(0, 100, 0) { BindingContext = new object() };
			row.Children.Add(slider);
			page.Content = row;

			var active = new VisualState { Name = "Active" };
			active.Setters.Add(new Setter { Property = Slider.ValueProperty, Value = CreateAncestorVolumeBinding(false, BindingMode.OneWay) });
			VisualStateManager.SetVisualStateGroups(slider, new VisualStateGroupList
			{
				new VisualStateGroup { Name = "Group", States = { new VisualState { Name = "Inactive" }, active } }
			});
			Assert.True(VisualStateManager.GoToState(slider, "Active"));
			Assert.Equal(10, slider.Value);

			var nearer = new VolumeViewModel { Volume = 30 };
			slider.ValueChanged += (_, args) =>
			{
				if (args.NewValue == 20)
				{
					row.BindingContext = nearer;
					VisualStateManager.GoToState(slider, "Inactive");
				}
			};

			model.Volume = 20;

			Assert.Equal("Inactive", VisualStateManager.GetVisualStateGroups(slider)[0].CurrentState.Name);
			Assert.Same(nearer, row.BindingContext);
			Assert.Equal(0, slider.Value);
		}

		[Fact]
		public void TypedAncestorBindingFindsNearerContextSetDuringValueChanged()
		{
			var page = new ContentPage { BindingContext = new VolumeViewModel { Volume = 10 } };
			var row = new StackLayout { BindingContext = new object() };
			var slider = new Slider(0, 100, 0);
			row.Children.Add(slider);
			page.Content = row;
			slider.SetBinding(Slider.ValueProperty, CreateAncestorVolumeBinding(true));
			Assert.Equal(10, slider.Value);

			var nearer = new VolumeViewModel { Volume = 30 };
			slider.ValueChanged += (_, args) =>
			{
				if (args.NewValue == 20)
					row.BindingContext = nearer;
			};

			page.BindingContext = new VolumeViewModel { Volume = 20 };

			Assert.Equal(30, slider.Value);
			slider.Value = 40;
			Assert.Equal(40, nearer.Volume);
		}

		[Fact]
		public void TypedAncestorBindingRemovedDuringValueChangedDoesNotReapply()
		{
			var page = new ContentPage { BindingContext = new VolumeViewModel { Volume = 10 } };
			var row = new StackLayout { BindingContext = new object() };
			var slider = new Slider(0, 100, 0);
			row.Children.Add(slider);
			page.Content = row;

			var active = new VisualState { Name = "Active" };
			active.Setters.Add(new Setter { Property = Slider.ValueProperty, Value = CreateAncestorVolumeBinding(true, BindingMode.OneWay) });
			var inactive = new VisualState { Name = "Inactive" };
			inactive.Setters.Add(new Setter { Property = Slider.ValueProperty, Value = 30d });
			VisualStateManager.SetVisualStateGroups(slider, new VisualStateGroupList
			{
				new VisualStateGroup { Name = "Group", States = { inactive, active } }
			});
			Assert.True(VisualStateManager.GoToState(slider, "Active"));
			Assert.Equal(10, slider.Value);

			slider.ValueChanged += (_, args) =>
			{
				if (args.NewValue == 20)
					VisualStateManager.GoToState(slider, "Inactive");
			};

			page.BindingContext = new VolumeViewModel { Volume = 20 };
			Assert.Equal(30, slider.Value);

			row.BindingContext = new object();
			Assert.Equal(30, slider.Value);
		}

		[Fact]
		public void RemovedTypedAncestorBindingDoesNotOverrideNextVisualState()
		{
			var page = new ContentPage { BindingContext = new VolumeViewModel { Volume = 10 } };
			var row = new StackLayout { BindingContext = new object() };
			var slider = new Slider(0, 100, 0);
			row.Children.Add(slider);
			page.Content = row;

			var active = new VisualState { Name = "Active" };
			active.Setters.Add(new Setter { Property = Slider.ValueProperty, Value = CreateAncestorVolumeBinding(true, BindingMode.OneWay) });
			var inactive = new VisualState { Name = "Inactive" };
			inactive.Setters.Add(new Setter { Property = Slider.ValueProperty, Value = 20d });
			VisualStateManager.SetVisualStateGroups(slider, new VisualStateGroupList
			{
				new VisualStateGroup { Name = "Group", States = { inactive, active } }
			});

			Assert.True(VisualStateManager.GoToState(slider, "Active"));
			Assert.Equal(10, slider.Value);

			Assert.True(VisualStateManager.GoToState(slider, "Inactive"));
			Assert.Equal(20, slider.Value);

			row.BindingContext = new object();

			Assert.Equal(20, slider.Value);
		}
	}

	public class CustomControl : ContentView
	{
		StackLayout _layout = new StackLayout();
		public CustomControl()
		{
		}

		#region string CustomText bindable property
		public static BindableProperty CustomTextProperty = BindableProperty.Create(
			"CustomText",
			typeof(string),
			typeof(CustomControl),
			null);
		public string CustomText
		{
			get
			{
				return (string)GetValue(CustomTextProperty);
			}
			set
			{
				SetValue(CustomTextProperty, value);
			}
		}
		#endregion
	}

	public class MyCustomControlTemplate : StackLayout
	{
		Label _label = new Label();

		public MyCustomControlTemplate()
		{
			this.Children.Add(_label);

			_label.SetBinding(
				Label.TextProperty,
				new Binding(
					nameof(CustomControl.CustomText),
					source: RelativeBindingSource.TemplatedParent));
		}
	}
}
