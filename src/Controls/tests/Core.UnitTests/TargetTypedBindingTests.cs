using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	// Intercepted SetBinding calls whose getter returns a value of another type than the target property create a
	// TypedBinding of the type of the property, which converts the value as the runtime would.
	public class TargetTypedBindingTests : BaseTestFixture
	{
		internal sealed class Item : INotifyPropertyChanged
		{
			int _count = 5;
			Color _tint = Colors.Red;

			public int Count
			{
				get => _count;
				set { _count = value; OnPropertyChanged(); }
			}

			public Color Tint
			{
				get => _tint;
				set { _tint = value; OnPropertyChanged(); }
			}

			public event PropertyChangedEventHandler PropertyChanged;

			void OnPropertyChanged([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
		}

		internal sealed class Target : BindableObject
		{
			public static readonly BindableProperty LevelProperty = BindableProperty.Create(nameof(Level), typeof(double), typeof(Target), -1d);

			public double Level => (double)GetValue(LevelProperty);
		}

		static BindingBase AppliedBinding(BindableObject target, BindableProperty property)
			=> target.GetContext(property).Bindings.GetValue();

		[Fact]
		public void NumberIsConvertedToTheTypeOfTheProperty()
		{
			var item = new Item();
			var label = new Label { BindingContext = item };
			var target = new Target { BindingContext = item };

			// Label.Rotation is a property of Controls: its type is checked at runtime. Target.Level is created in this
			// assembly: its type is known.
			label.SetBinding(VisualElement.RotationProperty, static (Item i) => i.Count);
			target.SetBinding(Target.LevelProperty, static (Item i) => i.Count);

			Assert.IsType<TypedBinding<Item, double>>(AppliedBinding(label, VisualElement.RotationProperty));
			Assert.IsType<TypedBinding<Item, double>>(AppliedBinding(target, Target.LevelProperty));
			Assert.Equal(5d, label.Rotation);
			Assert.Equal(5d, target.Level);

			item.Count = 6;
			Assert.Equal(6d, label.Rotation);
			Assert.Equal(6d, target.Level);
		}

		[Fact]
		public void NumberIsFormattedForAStringProperty()
		{
			var item = new Item();
			var label = new Label { BindingContext = item };
			label.SetBinding(Label.TextProperty, static (Item i) => i.Count);

			Assert.IsType<TypedBinding<Item, string>>(AppliedBinding(label, Label.TextProperty));
			Assert.Equal("5", label.Text);

			item.Count = 6;
			Assert.Equal("6", label.Text);
		}

		[Fact]
		public void ColorIsConvertedToABrushAndNullStaysNull()
		{
			var item = new Item();
			var border = new Border { BindingContext = item };
			border.SetBinding(Border.StrokeProperty, static (Item i) => i.Tint);

			Assert.IsType<TypedBinding<Item, Brush>>(AppliedBinding(border, Border.StrokeProperty));
			Assert.Equal(Colors.Red, Assert.IsAssignableFrom<SolidColorBrush>(border.Stroke).Color);

			item.Tint = Colors.Blue;
			Assert.Equal(Colors.Blue, Assert.IsAssignableFrom<SolidColorBrush>(border.Stroke).Color);

			item.Tint = null;
			Assert.Null(border.Stroke);
		}

		[Fact]
		public void CallsThatNeedTheRuntimeKeepTheBindingOfTheTypeOfTheGetter()
		{
			var label = new Label { BindingContext = new Item() };
			label.SetBinding(Label.TextProperty, static (Item i) => i.Count, stringFormat: "#{0}");
			var entry = new Entry { BindingContext = new Item() };
			entry.SetBinding(Entry.TextProperty, static (Item i) => i.Count);

			Assert.IsType<TypedBinding<Item, int>>(AppliedBinding(label, Label.TextProperty));
			Assert.Equal("#5", label.Text);

			// Entry.Text is TwoWay: the runtime parses the text back to the int.
			Assert.IsType<TypedBinding<Item, int>>(AppliedBinding(entry, Entry.TextProperty));
			entry.Text = "8";
			Assert.Equal(8, ((Item)entry.BindingContext).Count);
		}
	}
}
