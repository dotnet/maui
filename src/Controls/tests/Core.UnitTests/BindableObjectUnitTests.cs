using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using Microsoft.Maui.Controls.Internals;
using Xunit;
using Xunit.Sdk;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	using StackLayout = Microsoft.Maui.Controls.Compatibility.StackLayout;

	[System.ComponentModel.TypeConverter(typeof(ToBarConverter))]
	internal class Bar
	{

	}

	internal class Baz
	{

	}

	internal class MockBindable
		: VisualElement
	{
		public static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(MockBindable.Text), typeof(string), typeof(MockBindable), "default", BindingMode.TwoWay);
		public static readonly BindableProperty OtherProperty = BindableProperty.Create(nameof(MockBindable.Other), typeof(bool), typeof(MockBindable), false);

		public string Text
		{
			get { return (string)GetValue(TextProperty); }
			set { SetValue(TextProperty, value); }
		}

		public bool Other
		{
			get { return (bool)GetValue(OtherProperty); }
			set { SetValue(OtherProperty, value); }
		}

		public string Foo { get; set; }

		public int TargetInt { get; set; }

		public static readonly BindableProperty BarProperty =
			BindableProperty.Create(nameof(MockBindable.Bar), typeof(Bar), typeof(MockBindable), default(Bar));

		public Bar Bar
		{
			get { return (Bar)GetValue(BarProperty); }
			set { SetValue(BarProperty, value); }
		}

		public static readonly BindableProperty BazProperty =
			BindableProperty.Create(nameof(MockBindable.Baz), typeof(Baz), typeof(MockBindable), default(Baz));

		[System.ComponentModel.TypeConverter(typeof(ToBazConverter))]
		public Baz Baz
		{
			get { return (Baz)GetValue(BazProperty); }
			set { SetValue(BazProperty, value); }
		}

		public static readonly BindableProperty QuxProperty =
			BindableProperty.Create(nameof(MockBindable.Qux), typeof(Baz), typeof(MockBindable), default(Baz));

		public Baz Qux
		{
			get { return (Baz)GetValue(QuxProperty); }
			set { SetValue(QuxProperty, value); }
		}
	}

	internal class ToBarConverter : TypeConverter
	{
	}

	internal class ToBazConverter : TypeConverter
	{
	}


	public class BindableObjectUnitTests : BaseTestFixture
	{
		sealed class ThrowOnFirstTextSetViewModel : MockViewModel
		{
			bool _throwOnFirstSet = true;

			public ThrowOnFirstTextSetViewModel(string text)
				: base(text)
			{
			}

			public override string Text
			{
				get => base.Text;
				set
				{
					if (_throwOnFirstSet && value == "throws")
					{
						_throwOnFirstSet = false;
						throw new InvalidOperationException("The source setter failed.");
					}

					base.Text = value;
				}
			}
		}

		[Fact]
		public void TriggerSpecificityIsNotAllocatedWithoutTriggers()
		{
			var mock = new MockBindable();
			Assert.Null(mock._triggerSpecificity);

			mock.BindingContext = new object();
			mock.Text = "updated";
			Assert.Equal("updated", mock.Text);
			Assert.Null(mock._triggerSpecificity);

			mock.ClearValue(MockBindable.TextProperty);
			Assert.Equal("default", mock.Text);
			Assert.Empty(mock.Triggers);
			Assert.Null(mock._triggerSpecificity);
		}

		[Fact]
		public void BindingContext()
		{
			var mock = new MockBindable();
			Assert.Null(mock.BindingContext);

			object obj = new object();
			mock.BindingContext = obj;
			Assert.Same(obj, mock.BindingContext);
		}

		[Fact]
		public void BindingContextChangedEvent()
		{
			var mock = new MockBindable();
			bool passed = false;
			mock.BindingContextChanged += (sender, args) => passed = true;

			mock.BindingContext = new object();

			if (!passed)
			{
				throw new XunitException("The BindingContextChanged event was not fired.");
			}
		}

		[Fact]
		public void BindingContextChangedOnce()
		{
			var count = 0;

			var mock = new MockBindable();
			mock.BindingContextChanged += (sender, args) => ++count;

			mock.BindingContext = new object();
			Assert.Equal(1, count);
		}

		class MockVMEquals
		{
			public string Key { get; set; }
			public string Text { get; set; }
			public override bool Equals(object obj)
			{
				var other = obj as MockVMEquals;
				if (other == null)
					return false;
				return Key == other.Key;
			}

			public override int GetHashCode()
			{
				return base.GetHashCode();
			}
		}

		[Fact]
		//https://bugzilla.xamarin.com/show_bug.cgi?id=59507
		public void BindingContextChangedCompareReferences()
		{
			var mock = new MockBindable();
			mock.BindingContext = new MockVMEquals { Key = "Foo", Text = "Foo" };

			// Can't use Assert.Raises here because the event is just EventHandler, no EventArgs

			bool passed = false;

			mock.BindingContextChanged += (sender, args) => passed = true;

			mock.BindingContext = new MockVMEquals { Key = "Foo", Text = "Bar" };

			if (!passed)
			{
				throw new XunitException("The BindingContextChanged event was not fired.");
			}
		}

		[Fact]
		public void ParentAndChildBindingContextChanged()
		{
			int parentCount = 0, childCount = 0;

			var didNotChange = " BindingContext did not change.";
			var changedMoreThanOnce = " BindingContext changed more than once.";
			var changedWhenNoChange = " BindingContext was changed when there was no change in context.";

			var parent = new MockBindable();
			parent.BindingContextChanged += (sender, args) => { ++parentCount; };

			var child = new MockBindable();
			child.BindingContextChanged += (sender, args) => { ++childCount; };

			child.Parent = parent;
			Assert.Equal(0, parentCount); // "Parent BindingContext was changed while parenting a child."
			Assert.Equal(0, childCount); // "Child" + changedWhenNoChange

			child.BindingContext = new object(); // set manually

			Assert.True(childCount >= 1, "Child" + didNotChange);
			Assert.True(childCount == 1, "Child" + changedMoreThanOnce);
			Assert.True(parentCount == 0, "Parent" + changedWhenNoChange);

			parent.BindingContext = new object();
			Assert.True(parentCount >= 1, "Parent" + didNotChange);
			Assert.True(parentCount == 1, "Parent" + changedMoreThanOnce);
			Assert.True(childCount == 1, "Child" + changedWhenNoChange);

			child.BindingContext = new object();
			Assert.True(childCount >= 2, "Child" + didNotChange);
			Assert.True(childCount == 2, "Child" + changedMoreThanOnce);
			Assert.True(parentCount == 1, "Parent" + changedWhenNoChange);
		}

		[Fact]
		public void ParentSetOnNullChildBindingContext()
		{
			var parent = new MockBindable();

			var child = new MockBindable();
			child.BindingContextChanged += (sender, args) => { throw new XunitException("Child BindingContext was changed when there was no change in context."); };

			child.Parent = parent; // this should not trigger binding context change on child since there is no change
			parent.BindingContext = new object();
			parent.BindingContext = new object();
		}

		[Fact]
		public void ParentSetOnNonNullChildBindingContext()
		{
			var count = 0;

			var parent = new MockBindable();
			parent.BindingContextChanged += (sender, args) => { ++count; };

			var child = new MockBindable();
			child.BindingContextChanged += (sender, args) => { ++count; };

			child.BindingContext = new object(); // set manually
			Assert.Equal(1, count);

			child.Parent = parent; // this should not trigger binding context change because child binding was set manually
			Assert.Equal(1, count);

			parent.BindingContext = new object();
			Assert.Equal(2, count);

			child.BindingContext = new object();
			Assert.Equal(3, count);
		}

		[Fact("When the BindingContext changes, any bindings should be immediately applied.")]
		public void BindingContextChangedBindingsApplied()
		{
			var mock = new MockBindable();
			mock.SetBinding(MockBindable.TextProperty, new Binding("."));
			mock.BindingContext = "Test";

			Assert.Equal("Test", mock.GetValue(MockBindable.TextProperty));

			mock.BindingContext = "Testing";

			Assert.Equal("Testing", mock.GetValue(MockBindable.TextProperty)); // "Bindings were not reapplied to the new binding context"
		}

		[Fact("When the BindingContext changes, the new context needs to listen for updates.")]
		public void BindingContextChangedBindingsListening()
		{
			var mock = new MockBindable();
			mock.SetBinding(MockBindable.TextProperty, new Binding("Text"));

			var vm = new MockViewModel();
			mock.BindingContext = vm;

			mock.BindingContext = (vm = new MockViewModel());

			vm.Text = "test";

			Assert.Equal("test", mock.GetValue(MockBindable.TextProperty)); // "The new ViewModel was not being listened to after being set"
		}

		[Fact("When an INPC implementer is unset as the BindingContext, its changes shouldn't be listened to any further.")]
		public void BindingContextUnsetStopsListening()
		{
			var mock = new MockBindable();
			mock.SetBinding(MockBindable.TextProperty, new Binding("Text"));

			var vm = new MockViewModel();
			mock.BindingContext = vm;

			mock.BindingContext = null;

			vm.Text = "test";

			Assert.Null(mock.GetValue(Entry.TextProperty)); // "ViewModel was still being listened to after set to null"
		}

		[Fact]
		public void PropertyChanging()
		{
			var mock = new MockBindable();
			bool passed = false; // delegate void PropertyChangingEventHandler, so we can't use Assert.Raises

			mock.PropertyChanging += (sender, args) =>
			{
				Assert.Equal(MockBindable.TextProperty.PropertyName, args.PropertyName);
				Assert.Equal(MockBindable.TextProperty.DefaultValue, mock.GetValue(MockBindable.TextProperty));
				passed = true;
			};

			mock.SetValue(MockBindable.TextProperty, "foo");

			if (!passed)
			{
				throw new XunitException("The PropertyChanging event was not fired.");
			}
		}

		[Fact]
		public void PropertyChangingSameValue()
		{
			const string value = "foo";

			var mock = new MockBindable();
			mock.SetValue(MockBindable.TextProperty, value);
			mock.PropertyChanging += (s, e) => { throw new XunitException("Property should not have triggered a change event."); };

			mock.SetValue(MockBindable.TextProperty, value);
		}

		[Fact]
		public void PropertyChangingDefaultValue()
		{
			var prop = BindableProperty.Create(nameof(MockBindable.Foo), typeof(string), typeof(MockBindable), "DefaultValue");

			var mock = new MockBindable();
			mock.PropertyChanging += (s, e) => { throw new XunitException("Property should not have triggered a change event."); };
			mock.SetValue(prop, prop.DefaultValue);
		}

		[Fact]
		public void PropertyChanged()
		{
			const string value = "foo";
			bool passed = false;

			var mock = new MockBindable();
			mock.PropertyChanged += (sender, args) =>
			{
				Assert.Equal(MockBindable.TextProperty.PropertyName, args.PropertyName);
				Assert.Equal(value, mock.GetValue(MockBindable.TextProperty));
				passed = true;
			};

			mock.SetValue(MockBindable.TextProperty, value);

			if (!passed)
			{
				throw new XunitException("The PropertyChanged event was not fired.");
			}
		}

		[Fact]
		public void PropertyChangedExceptionDoesNotPreventLaterWriteToSameProperty()
		{
			var mock = new MockBindable();
			bool throwOnFirstChange = true;
			mock.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(MockBindable.Text) && throwOnFirstChange)
				{
					throwOnFirstChange = false;
					throw new InvalidOperationException("The PropertyChanged handler failed.");
				}
			};

			Assert.Throws<InvalidOperationException>(() => mock.Text = "throws");

			mock.Text = "after";

			Assert.Equal("after", mock.Text);
		}

		[Fact]
		public void TargetNotificationExceptionDoesNotPreventLaterOneWayBindingUpdate()
		{
			var mock = new MockBindable();
			var vm = new MockViewModel("initial");
			mock.SetBinding(MockBindable.TextProperty, new Binding(nameof(MockViewModel.Text), BindingMode.OneWay));
			mock.BindingContext = vm;
			Assert.Equal("initial", mock.Text);

			var notifications = new List<string>();
			mock.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != nameof(MockBindable.Text))
					return;

				notifications.Add(mock.Text);
				if (notifications.Count == 1)
					throw new InvalidOperationException("The target PropertyChanged handler failed.");
			};

			Assert.Throws<InvalidOperationException>(() => vm.Text = "throws");
			vm.Text = "after";

			Assert.Equal("after", mock.Text);
			Assert.Equal(new[] { "throws", "after" }, notifications);
		}

		[Fact]
		public void TwoWaySourceSetterExceptionDoesNotPreventWritebackForAnotherProperty()
		{
			var mock = new MockBindable();
			var vm = new ThrowOnFirstTextSetViewModel("initial");
			mock.SetBinding(MockBindable.TextProperty, new Binding(nameof(MockViewModel.Text), BindingMode.TwoWay));
			mock.SetBinding(MockBindable.OtherProperty, new Binding(nameof(MockViewModel.Boolean), BindingMode.TwoWay));
			mock.BindingContext = vm;

			Assert.Equal("initial", mock.Text);
			var exception = Assert.Throws<System.Reflection.TargetInvocationException>(() => mock.Text = "throws");
			Assert.IsType<InvalidOperationException>(exception.InnerException);

			mock.Other = true;

			Assert.True(vm.Boolean);
		}

		[Fact]
		public void PropertyChangedExceptionDiscardsQueuedWrites()
		{
			var mock = new MockBindable();
			var notifications = new List<string>();
			mock.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != nameof(MockBindable.Text))
					return;

				notifications.Add(mock.Text);
				if (mock.Text == "throws")
				{
					mock.Text = "abandoned";
					throw new InvalidOperationException("The PropertyChanged handler failed.");
				}
			};

			Assert.Throws<InvalidOperationException>(() => mock.Text = "throws");
			mock.Text = "fresh";

			Assert.Equal("fresh", mock.Text);
			Assert.Equal(new[] { "throws", "fresh" }, notifications);
		}

		[Fact]
		public void ExceptionWhileDrainingDiscardsRemainingQueuedWrites()
		{
			var mock = new MockBindable();
			var notifications = new List<string>();
			mock.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != nameof(MockBindable.Text))
					return;

				notifications.Add(mock.Text);
				if (mock.Text == "initial")
				{
					mock.Text = "throws";
					mock.Text = "abandoned";
				}
				else if (mock.Text == "throws")
				{
					throw new InvalidOperationException("The delayed write failed.");
				}
			};

			Assert.Throws<InvalidOperationException>(() => mock.Text = "initial");
			mock.Text = "fresh";

			Assert.Equal("fresh", mock.Text);
			Assert.Equal(new[] { "initial", "throws", "fresh" }, notifications);
		}

		[Fact]
		public void PropertyChangedSameValue()
		{
			const string value = "foo";

			var mock = new MockBindable();
			mock.SetValue(MockBindable.TextProperty, value);
			mock.PropertyChanged += (s, e) => { throw new XunitException("Property should not have triggered a change event."); };

			mock.SetValue(MockBindable.TextProperty, value);
		}

		[Fact]
		public void PropertyChangedDefaultValue()
		{
			var prop = BindableProperty.Create(nameof(MockBindable.Foo), typeof(string), typeof(MockBindable), "DefaultValue");

			var mock = new MockBindable();
			mock.PropertyChanged += (s, e) => { throw new XunitException("Property should not have triggered a change event."); };

			mock.SetValue(prop, prop.DefaultValue);
		}

		[Fact]
		public void GetSetValue()
		{
			const string value = "foo";
			var mock = new MockBindable();
			mock.SetValue(MockBindable.TextProperty, value);

			Assert.Equal(value, mock.GetValue(MockBindable.TextProperty));
		}

		[Fact]
		public void GetValueDefault()
		{
			var nulldefault = BindableProperty.Create(nameof(MockBindable.Foo), typeof(string), typeof(MockBindable), null);
			TestGetValueDefault(nulldefault);

			var foodefault = BindableProperty.Create(nameof(MockBindable.Foo), typeof(string), typeof(MockBindable), "Foo");
			TestGetValueDefault(foodefault);
		}

		void TestGetValueDefault(BindableProperty property)
		{
			var mock = new MockBindable();
			object value = mock.GetValue(property);
			Assert.Equal(property.DefaultValue, value);
		}

		[Fact]
		public void SetValueInvalid()
		{
			var mock = new MockBindable();
			Assert.Throws<ArgumentNullException>(() => mock.SetValue((BindableProperty)null, "null"));
		}

		[Fact]
		public void GetValueInvalid()
		{
			var mock = new MockBindable();
			Assert.Throws<ArgumentNullException>(() => mock.GetValue(null));
		}

		[Fact]
		public void ClearValueInvalid()
		{
			var mock = new MockBindable();
			Assert.Throws<ArgumentNullException>(() => mock.ClearValue((BindableProperty)null));
		}

		[Fact]
		public void ClearValue()
		{
			const string value = "foo";
			var mock = new MockBindable();
			mock.SetValue(MockBindable.TextProperty, value);
			Assert.Equal(value, mock.GetValue(MockBindable.TextProperty));

			mock.ClearValue(MockBindable.TextProperty);
			TestGetValueDefault(MockBindable.TextProperty);
		}

		[Fact]
		public void ClearValueTriggersINPC()
		{
			var bindable = new MockBindable();
			bool changingfired = false;
			bool changedfired = false;
			bool changingdelegatefired = false;
			bool changeddelegatefired = false;
			var property = BindableProperty.Create("Foo", typeof(string), typeof(MockBindable), "foo",
				propertyChanged: (b, o, n) => changeddelegatefired = true,
				propertyChanging: (b, o, n) => changingdelegatefired = true
			);
			bindable.PropertyChanged += (sender, e) => { changedfired |= e.PropertyName == "Foo"; };
			bindable.PropertyChanging += (sender, e) => { changingfired |= e.PropertyName == "Foo"; };

			bindable.SetValue(property, "foobar");
			changingfired = changedfired = changeddelegatefired = changingdelegatefired = false;

			bindable.ClearValue(property);
			Assert.True(changingfired);
			Assert.True(changedfired);
			Assert.True(changingdelegatefired);
			Assert.True(changeddelegatefired);
		}

		[Fact]
		public void ClearValueDoesNotTriggersINPCOnSameValues()
		{
			var bindable = new MockBindable();
			bool changingfired = false;
			bool changedfired = false;
			bool changingdelegatefired = false;
			bool changeddelegatefired = false;
			var property = BindableProperty.Create("Foo", typeof(string), typeof(MockBindable), "foo",
				propertyChanged: (b, o, n) => changeddelegatefired = true,
				propertyChanging: (b, o, n) => changingdelegatefired = true
			);
			bindable.PropertyChanged += (sender, e) => { changedfired |= e.PropertyName == "Foo"; };
			bindable.PropertyChanging += (sender, e) => { changingfired |= e.PropertyName == "Foo"; };

			bindable.SetValue(property, "foobar");
			bindable.SetValue(property, "foo");
			changingfired = changedfired = changeddelegatefired = changingdelegatefired = false;

			bindable.ClearValue(property);
			Assert.False(changingfired);
			Assert.False(changedfired);
			Assert.False(changingdelegatefired);
			Assert.False(changeddelegatefired);
		}

		[Fact]
		public void SetBindingInvalid()
		{
			var mock = new MockBindable();
			Assert.Throws<ArgumentNullException>(() => mock.SetBinding(null, new Binding(".")));
			Assert.Throws<ArgumentNullException>(() => mock.SetBinding(MockBindable.TextProperty, null));
		}

		[Fact]
		public void RemoveUnaddedBinding()
		{
			var mock = new MockBindable();
			mock.RemoveBinding(MockBindable.TextProperty);
		}

		[Fact]
		public void RemoveBindingInvalid()
		{
			var mock = new MockBindable();
			Assert.Throws<ArgumentNullException>(() => mock.RemoveBinding(null));
		}

		[Fact]
		public void RemovedBindingDoesNotUpdate()
		{
			const string newvalue = "New Value";
			var viewmodel = new MockViewModel
			{
				Text = "Foo"
			};

			var binding = new Binding("Text");

			var bindable = new MockBindable();
			bindable.BindingContext = viewmodel;
			bindable.SetBinding(MockBindable.TextProperty, binding);

			string original = (string)bindable.GetValue(MockBindable.TextProperty);

			bindable.RemoveBinding(MockBindable.TextProperty);

			viewmodel.Text = newvalue;
			Assert.Equal(original, bindable.GetValue(MockBindable.TextProperty)); // "Property updated from a removed binding"
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RefreshBindingFromContextSkipsExplicitSource(bool typed)
		{
			var item = new StringBuilder("Row");
			var source = new StringBuilder("Explicit source");
			var converter = new CountingToStringConverter();
			var explicitLabel = new Label { BindingContext = item };
			var contextLabel = new Label { BindingContext = item };
			BindingBase explicitBinding = typed
				? new TypedBinding<StringBuilder, StringBuilder>(value => (value, true), null, null)
				{
					Source = source,
					Converter = converter,
					Mode = BindingMode.OneWay,
				}
				: new Binding(Binding.SelfPath, BindingMode.OneWay, converter: converter, source: source);

			explicitLabel.SetBinding(Label.TextProperty, explicitBinding);
			contextLabel.SetBinding(Label.TextProperty, new Binding(Binding.SelfPath, converter: new CountingToStringConverter()));
			Assert.Equal("Explicit source", explicitLabel.Text);
			Assert.Equal("Row", contextLabel.Text);
			var conversions = converter.Conversions;

			source.Append(" changed");
			item.Append(" changed");
			explicitLabel.RefreshBindingFromContext(Label.TextProperty);
			contextLabel.RefreshBindingFromContext(Label.TextProperty);

			Assert.Equal(conversions, converter.Conversions);
			Assert.Equal("Explicit source", explicitLabel.Text);
			Assert.Equal("Row changed", contextLabel.Text);
		}

		sealed class CountingToStringConverter : IValueConverter
		{
			public int Conversions { get; private set; }

			public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
			{
				Conversions++;
				return value.ToString();
			}

			public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
				=> throw new NotSupportedException();
		}

		[Fact]
		public void CoerceValue()
		{
			var property = BindableProperty.Create(nameof(MockBindable.Foo), typeof(string), typeof(MockBindable), null,
				coerceValue: (bo, o) => ((string)o).ToUpperInvariant());

			const string value = "value";
			var mock = new MockBindable();
			mock.SetValue(property, value);
			Assert.Equal(value.ToUpperInvariant(), mock.GetValue(property));
		}

		[Fact]
		public void InvalidValueNotApplied()
		{
			var property = BindableProperty.Create(nameof(MockBindable.Foo), typeof(string), typeof(MockBindable), null,
				validateValue: (b, v) => false);

			var mock = new MockBindable();
			mock.SetValue(property, null);
			Assert.Equal(property.DefaultValue, mock.GetValue(property));
		}

		[Fact]
		public void BindablePropertyChanged()
		{
			bool changed = false;

			string oldv = "bar";
			string newv = "foo";

			var property = BindableProperty.Create(nameof(MockBindable.Foo), typeof(string), typeof(MockBindable), oldv,
				propertyChanged: (b, ov, nv) =>
				{
					Assert.Same(oldv, ov);
					Assert.Same(newv, nv);
					changed = true;
				});

			var mock = new MockBindable();
			mock.SetValue(property, newv);

			Assert.True(changed, "PropertyChanged was not called");
		}

		[Fact]
		public void RecursiveChange()
		{
			bool changedA1 = false, changedA2 = false, changedB1 = false, changedB2 = false;

			var mock = new MockBindable();
			mock.PropertyChanged += (sender, args) =>
			{
				if (!changedA1)
				{
					Assert.Equal("1", mock.GetValue(MockBindable.TextProperty));
					Assert.False(changedA2);
					Assert.False(changedB1);
					Assert.False(changedB2);
					mock.SetValue(MockBindable.TextProperty, "2");
					changedA1 = true;
				}
				else
				{
					Assert.Equal("2", mock.GetValue(MockBindable.TextProperty));
					Assert.False(changedA2);
					Assert.True(changedB1);
					Assert.False(changedB2);
					changedA2 = true;
				}
			};
			mock.PropertyChanged += (sender, args) =>
			{
				if (!changedB1)
				{
					Assert.Equal("1", mock.GetValue(MockBindable.TextProperty));
					Assert.True(changedA1);
					Assert.False(changedA2);
					Assert.False(changedB2);
					changedB1 = true;
				}
				else
				{
					Assert.Equal("2", mock.GetValue(MockBindable.TextProperty));
					Assert.True(changedA1);
					Assert.True(changedA2);
					Assert.False(changedB2);
					changedB2 = true;
				}
			};
			mock.SetValue(MockBindable.TextProperty, "1");
			Assert.Equal("2", mock.GetValue(MockBindable.TextProperty));
			Assert.True(changedA1);
			Assert.True(changedA2);
			Assert.True(changedB1);
			Assert.True(changedB2);
		}

		[Fact]
		public void RaiseOnEqual()
		{
			string foo = "foo";
			var mock = new MockBindable();
			mock.SetValue(MockBindable.TextProperty, foo);

			bool changing = false;
			mock.PropertyChanging += (o, e) =>
			{
				Assert.Equal(e.PropertyName, MockBindable.TextProperty.PropertyName);
				changing = true;
			};

			bool changed = false;
			mock.PropertyChanged += (o, e) =>
			{
				Assert.Equal(e.PropertyName, MockBindable.TextProperty.PropertyName);
				changed = true;
			};

			mock.SetValueCore(MockBindable.TextProperty, foo,
				SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource | SetValueFlags.RaiseOnEqual,
				BindableObject.SetValuePrivateFlags.Default,
				SetterSpecificity.ManualValueSetter);

			Assert.True(changing, "PropertyChanging event did not fire");
			Assert.True(changed, "PropertyChanged event did not fire");
		}

		[Fact]
		public void DoesNotRaiseOnSilent()
		{
			const string OldValue = "foo";
			const string NewValue = "foo too";

			var mock = new MockBindable();
			mock.SetValue(MockBindable.TextProperty, OldValue);

			bool changing = false;
			mock.PropertyChanging += (o, e) =>
			{
				changing = true;
			};

			bool changed = false;
			mock.PropertyChanged += (o, e) =>
			{
				changed = true;
			};

			mock.SetValueCore(MockBindable.TextProperty, NewValue,
				SetValueFlags.None,
				BindableObject.SetValuePrivateFlags.Silent,
				SetterSpecificity.ManualValueSetter);

			Assert.False(changing, "PropertyChanging event fired.");
			Assert.False(changed, "PropertyChanged event fired");
			Assert.Equal(NewValue, mock.Text);
			Assert.Equal(NewValue, mock.GetValue(MockBindable.TextProperty));
		}

		[Fact]
		public void DoesNotRaiseOnSilentEvenWithRaiseOnEqual()
		{
			const string OldValue = "foo";
			const string NewValue = "foo too";

			var mock = new MockBindable();
			mock.SetValue(MockBindable.TextProperty, OldValue);

			bool changing = false;
			mock.PropertyChanging += (o, e) =>
			{
				changing = true;
			};

			bool changed = false;
			mock.PropertyChanged += (o, e) =>
			{
				changed = true;
			};

			mock.SetValueCore(MockBindable.TextProperty, NewValue,
				SetValueFlags.RaiseOnEqual,
				BindableObject.SetValuePrivateFlags.Silent,
				SetterSpecificity.ManualValueSetter);

			Assert.False(changing, "PropertyChanging event fired.");
			Assert.False(changed, "PropertyChanged event fired");
			Assert.Equal(NewValue, mock.Text);
			Assert.Equal(NewValue, mock.GetValue(MockBindable.TextProperty));
		}

		[Fact]
		public void BindingContextGetter()
		{
			var label = new Label();
			var view = new StackLayout { Children = { label } };

			view.BindingContext = new { item0 = "Foo", item1 = "Bar" };
			label.SetBinding(BindableObject.BindingContextProperty, "item0");
			label.SetBinding(Label.TextProperty, Binding.SelfPath);

			Assert.Same(label.BindingContext, label.GetValue(BindableObject.BindingContextProperty));
		}

		[Fact]
		public void BoundBindingContextUpdate()
		{
			var label = new Label();
			var view = new StackLayout { Children = { label } };
			var vm = new MockViewModel { Text = "FooBar" };

			view.BindingContext = vm;
			label.SetBinding(BindableObject.BindingContextProperty, "Text");
			label.SetBinding(Label.TextProperty, Binding.SelfPath);

			Assert.Equal("FooBar", label.BindingContext);

			vm.Text = "Baz";
			Assert.Equal("Baz", label.BindingContext);
		}

		[Fact]
		public void BoundBindingContextChange()
		{
			var label = new Label();
			var view = new StackLayout { Children = { label } };

			view.BindingContext = new MockViewModel { Text = "FooBar" };
			;
			label.SetBinding(BindableObject.BindingContextProperty, "Text");
			label.SetBinding(Label.TextProperty, Binding.SelfPath);

			Assert.Equal("FooBar", label.BindingContext);

			view.BindingContext = new MockViewModel { Text = "Baz" };
			;
			Assert.Equal("Baz", label.BindingContext);
		}

		[Fact]
		public void TestReadOnlyProperties()
		{
			var bindablePropertyKey = BindableProperty.CreateReadOnly(nameof(MockBindable.Foo), typeof(string), typeof(MockBindable), "DefaultValue");
			var bindableProperty = bindablePropertyKey.BindableProperty;

			var bindable = new MockBindable();
			Assert.Equal("DefaultValue", bindable.GetValue(bindableProperty));

			bindable.SetValue(bindablePropertyKey, "Bar");
			Assert.Equal("Bar", bindable.GetValue(bindableProperty));

			bindable.SetValue(bindableProperty, "Baz");
			Assert.Equal("Bar", bindable.GetValue(bindableProperty));

			bindable.ClearValue(bindableProperty);
			Assert.Equal("Bar", bindable.GetValue(bindableProperty));

			bindable.ClearValue(bindablePropertyKey);
			Assert.Equal("DefaultValue", bindable.GetValue(bindableProperty));
		}

		[Fact]
		public void TestBindingTwoWayOnReadOnly()
		{
			var bindablePropertyKey = BindableProperty.CreateReadOnly(nameof(MockBindable.Foo), typeof(string), typeof(MockBindable), "DefaultValue", BindingMode.OneWayToSource);
			var bindableProperty = bindablePropertyKey.BindableProperty;

			var bindable = new MockBindable();
			var vm = new MockViewModel();

			bindable.SetBinding(bindableProperty, new Binding("Text", BindingMode.TwoWay));
			bindable.BindingContext = vm;

			Assert.Equal("DefaultValue", bindable.GetValue(bindableProperty));
		}

		[Fact]
		public void TestBindingOneWayOnReadOnly()
		{
			var bindablePropertyKey = BindableProperty.CreateReadOnly(nameof(MockBindable.Foo), typeof(string), typeof(MockBindable), "DefaultValue", BindingMode.OneWayToSource);
			var bindableProperty = bindablePropertyKey.BindableProperty;

			var bindable = new MockBindable();
			var vm = new MockViewModel();

			bindable.SetBinding(bindableProperty, new Binding("Text", BindingMode.OneWay));
			bindable.BindingContext = vm;

			Assert.Equal("DefaultValue", bindable.GetValue(bindableProperty));
		}

		[Fact]
		public void DefaultValueCreator()
		{
			int invoked = 0;
			object defaultValue = new object();
			var bindableProperty = BindableProperty.Create("Foo", typeof(object), typeof(MockBindable), defaultValue, defaultValueCreator: o =>
			{
				invoked++;
				return new object();
			});
			var bindable = new MockBindable();

			Assert.Same(defaultValue, bindableProperty.DefaultValue);
			var newvalue = bindable.GetValue(bindableProperty);
			Assert.NotSame(defaultValue, newvalue);
			Assert.NotNull(newvalue);
			Assert.Equal(1, invoked);
		}

		[Fact]
		public void DefaultValueCreatorIsInvokedOnlyAtFirstTime()
		{
			int invoked = 0;
			var bindableProperty = BindableProperty.Create("Foo", typeof(object), typeof(MockBindable), null, defaultValueCreator: o =>
			{
				invoked++;
				return new object();
			});
			var bindable = new MockBindable();

			var value0 = bindable.GetValue(bindableProperty);
			var value1 = bindable.GetValue(bindableProperty);
			Assert.NotNull(value0);
			Assert.NotNull(value1);
			Assert.Same(value0, value1);
			Assert.Equal(1, invoked);
		}

		[Fact]
		public void DefaultValueCreatorNotSharedAccrossInstances()
		{
			int invoked = 0;
			var bindableProperty = BindableProperty.Create("Foo", typeof(object), typeof(MockBindable), null, defaultValueCreator: o =>
			{
				invoked++;
				return new object();
			});
			var bindable0 = new MockBindable();
			var bindable1 = new MockBindable();
			var value0 = bindable0.GetValue(bindableProperty);
			var value1 = bindable1.GetValue(bindableProperty);

			Assert.NotSame(value0, value1);
			Assert.Equal(2, invoked);
		}

		//NOTE: We changed this behavior
		[Fact]
		public void DefaultValueCreatorNotInvokedAfterClearValue()
		{
			int invoked = 0;
			var bindableProperty = BindableProperty.Create("Foo", typeof(object), typeof(MockBindable), null, defaultValueCreator: o =>
			{
				invoked++;
				return new object();
			});
			var bindable = new MockBindable();

			Assert.Equal(0, invoked);

			var value0 = bindable.GetValue(bindableProperty);
			Assert.NotNull(value0);
			Assert.Equal(1, invoked);
			bindable.ClearValue(bindableProperty);

			var value1 = bindable.GetValue(bindableProperty);
			Assert.NotNull(value1);
			Assert.Equal(1, invoked);
			Assert.Same(value0, value1);
		}

		[Fact]
		public void DefaultValueCreatorOnlyInvokedOnGetValue()
		{
			int invoked = 0;
			var bindableProperty = BindableProperty.Create("Foo", typeof(object), typeof(MockBindable), null, defaultValueCreator: o =>
			{
				invoked++;
				return new object();
			});
			var bindable = new MockBindable();

			Assert.Equal(0, invoked);

			var newvalue = bindable.GetValue(bindableProperty);
			Assert.NotNull(newvalue);
			Assert.Equal(1, invoked);
		}

		[Fact]
		public void DefaultValueCreatorDoesNotTriggerINPC()
		{
			int invoked = 0;
			int propertychanged = 0;
			int changedfired = 0;
			var bindableProperty = BindableProperty.Create("Foo", typeof(object), typeof(MockBindable), null,
				propertyChanged: (bindable, oldvalue, newvalue) =>
				{
					propertychanged++;
				},
				defaultValueCreator: o =>
				{
					invoked++;
					return new object();
				});

			var bp = new MockBindable();
			bp.PropertyChanged += (sender, e) =>
			{
				if (e.PropertyName == "Foo")
					changedfired++;
			};
			var value0 = bp.GetValue(bindableProperty);
			Assert.NotNull(value0);
			Assert.Equal(1, invoked);
			Assert.Equal(0, propertychanged);
			Assert.Equal(0, changedfired);

		}

		[Fact]
		public void IsSetIsFalseWhenPropNotSet()
		{
			string defaultValue = "default";
			var bindableProperty = BindableProperty.Create("Foo", typeof(string), typeof(MockBindable), defaultValue);
			var bindable = new MockBindable();

			Assert.Equal(defaultValue, bindableProperty.DefaultValue);

			var isSet = bindable.IsSet(bindableProperty);
			Assert.False(isSet);
		}

		[Fact]
		public void IsSetIsTrueWhenPropSet()
		{
			string defaultValue = "default";
			string newValue = "new value";

			var bindableProperty = BindableProperty.Create("Foo", typeof(string), typeof(MockBindable), defaultValue);
			var bindable = new MockBindable();

			Assert.Equal(defaultValue, bindableProperty.DefaultValue);

			bindable.SetValue(bindableProperty, newValue);

			var isSet = bindable.IsSet(bindableProperty);
			Assert.True(isSet);
		}

		[Fact]
		public void IsSetIsFalseWhenPropCleared()
		{
			string defaultValue = "default";
			string newValue = "new value";

			var bindableProperty = BindableProperty.Create("Foo", typeof(string), typeof(MockBindable), defaultValue);
			var bindable = new MockBindable();

			bindable.SetValue(bindableProperty, newValue);
			bindable.ClearValue(bindableProperty);

			Assert.False(bindable.IsSet(bindableProperty));
		}

		[Fact]
		public void IsSetIsTrueWhenPropSetToDefault()
		{
			string defaultValue = "default";

			var bindableProperty = BindableProperty.Create("Foo", typeof(string), typeof(MockBindable), defaultValue);
			var bindable = new MockBindable();

			Assert.Equal(defaultValue, bindableProperty.DefaultValue);

			bindable.SetValue(bindableProperty, defaultValue);

			var isSet = bindable.IsSet(bindableProperty);
			Assert.True(isSet);
		}

		[Fact]
		public void IsSetIsTrueWhenPropSetByDefaultValueCreator()
		{
			string defaultValue = "default";
			string defaultValueC = "defaultVC";

			var bindableProperty = BindableProperty.Create("Foo", typeof(string), typeof(MockBindable), defaultValue, defaultValueCreator: o =>
			{
				return defaultValueC;
			});
			var bindable = new MockBindable();

			Assert.Equal(defaultValue, bindableProperty.DefaultValue);

			var created = bindable.GetValue(bindableProperty);
			Assert.Equal(defaultValueC, created);

			var isSet = bindable.IsSet(bindableProperty);
			Assert.True(isSet);
		}

		[Fact]
		public void StyleValueIsOverridenByValue()
		{
			var label = new Label();
			label.SetValue(Label.TextProperty, "Foo", new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));
			Assert.Equal("Foo", label.Text);

			label.SetValue(Label.TextProperty, "Bar");
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void StyleBindingIsOverridenByValue()
		{
			var label = new Label();
			label.SetBinding(Label.TextProperty, new Binding("foo"), new SetterSpecificity(0, 0, 0, 1, SetterSpecificity.StyleLocal, 0, 0, 0));
			label.BindingContext = new { foo = "Foo" };
			Assert.Equal("Foo", label.Text);

			label.SetValue(Label.TextProperty, "Bar");
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void StyleDynResourceIsOverridenByValue()
		{
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "foo", new SetterSpecificity(0, 0, 1, 0, SetterSpecificity.StyleLocal, 0, 0, 0));
			label.Resources = new ResourceDictionary {
				{"foo", "Foo"}
			};
			Assert.Equal("Foo", label.Text);

			label.SetValue(Label.TextProperty, "Bar");
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void StyleValueIsOverridenByBinding()
		{
			var label = new Label();
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetValue(Label.TextProperty, "Foo", new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));
			Assert.Equal("Foo", label.Text);

			label.SetBinding(Label.TextProperty, "bar");
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void StyleBindingIsOverridenByBinding()
		{
			var label = new Label();
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetBinding(Label.TextProperty, new Binding("foo"), new SetterSpecificity(0, 0, 0, 1, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Foo", label.Text);

			label.SetBinding(Label.TextProperty, "bar");
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void StyleDynResourceIsOverridenByBinding()
		{
			var label = new Label();
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetDynamicResource(Label.TextProperty, "foo", new SetterSpecificity(0, 0, 1, 0, SetterSpecificity.StyleLocal, 0, 0, 0));
			label.Resources = new ResourceDictionary {
				{"foo", "Foo"},
			};
			Assert.Equal("Foo", label.Text);

			label.SetBinding(Label.TextProperty, "bar");
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void StyleValueIsOverridenByDynResource()
		{
			var label = new Label
			{
				Resources = new ResourceDictionary {
					{"foo", "Foo"},
					{"bar", "Bar"}
				}
			};
			label.SetValue(Label.TextProperty, "Foo", new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));
			Assert.Equal("Foo", label.Text);

			label.SetDynamicResource(Label.TextProperty, "bar");
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void StyleBindingIsOverridenByDynResource()
		{
			var label = new Label();
			label.Resources = new ResourceDictionary {
				{"foo", "Foo"},
				{"bar", "Bar"}
			};
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetBinding(Label.TextProperty, new Binding("foo"), new SetterSpecificity(0, 0, 0, 1, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Foo", label.Text);

			label.SetDynamicResource(Label.TextProperty, "bar");
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void StyleDynResourceIsOverridenByDynResource()
		{
			var label = new Label();
			label.Resources = new ResourceDictionary {
				{"foo", "Foo"},
				{"bar", "Bar"}
			};
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetDynamicResource(Label.TextProperty, "foo", new SetterSpecificity(0, 0, 1, 0, SetterSpecificity.StyleLocal, 0, 0, 0));

			Assert.Equal("Foo", label.Text);

			label.SetDynamicResource(Label.TextProperty, "bar");
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void ValueIsPreservedOnStyleValue()
		{
			var label = new Label();
			label.SetValue(Label.TextProperty, "Foo");
			Assert.Equal("Foo", label.Text);

			label.SetValue(Label.TextProperty, "Bar", new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));
			Assert.Equal("Foo", label.Text);
		}
		[Fact]
		public void BindingIsPreservedOnStyleValue()
		{
			var label = new Label();
			label.SetBinding(Label.TextProperty, new Binding("foo"));
			label.BindingContext = new { foo = "Foo" };
			Assert.Equal("Foo", label.Text);

			label.SetValue(Label.TextProperty, "Bar", new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));
			Assert.Equal("Foo", label.Text);
		}
		[Fact]
		public void DynResourceIsPreservedOnStyleValue()
		{
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "foo");
			label.Resources = new ResourceDictionary {
				{"foo", "Foo"}
			};
			Assert.Equal("Foo", label.Text);

			label.SetValue(Label.TextProperty, "Bar", new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));
			Assert.Equal("Foo", label.Text);
		}

		[Fact]
		public void ValueIsPreservedOnStyleBinding()
		{
			var label = new Label();
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetValue(Label.TextProperty, "Foo");
			Assert.Equal("Foo", label.Text);

			label.SetBinding(Label.TextProperty, new Binding("bar"), new SetterSpecificity(0, 0, 0, 1, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Foo", label.Text);
		}

		[Fact]
		public void BindingIsPreservedOnStyleBinding()
		{
			var label = new Label();
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetBinding(Label.TextProperty, new Binding("foo"));
			Assert.Equal("Foo", label.Text);

			label.SetBinding(Label.TextProperty, new Binding("bar"), new SetterSpecificity(0, 0, 0, 1, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Foo", label.Text);
		}

		[Fact]
		public void DynResourceIsPreservedOnStyleBinding()
		{
			var label = new Label();
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetDynamicResource(Label.TextProperty, "foo");
			label.Resources = new ResourceDictionary {
				{"foo", "Foo"},
			};
			Assert.Equal("Foo", label.Text);

			label.SetBinding(Label.TextProperty, new Binding("bar"), new SetterSpecificity(0, 0, 0, 1, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Foo", label.Text);
		}

		[Fact]
		public void ValueIsPreservedOnStyleDynResource()
		{
			var label = new Label();
			label.Resources = new ResourceDictionary {
				{"foo", "Foo"},
				{"bar", "Bar"}
			};
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetValue(Label.TextProperty, "Foo");
			Assert.Equal("Foo", label.Text);

			label.SetDynamicResource(Label.TextProperty, "bar", new SetterSpecificity(0, 0, 1, 0, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Foo", label.Text);
		}

		[Fact]
		public void BindingIsPreservedOnStyleDynResource()
		{
			var label = new Label();
			label.Resources = new ResourceDictionary {
				{"foo", "Foo"},
				{"bar", "Bar"}
			};
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetBinding(Label.TextProperty, new Binding("foo"));
			Assert.Equal("Foo", label.Text);

			label.SetDynamicResource(Label.TextProperty, "bar", new SetterSpecificity(0, 0, 1, 0, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Foo", label.Text);
		}

		[Fact]
		public void DynResourceIsPreservedOnStyleDynResource()
		{
			var label = new Label();
			label.Resources = new ResourceDictionary {
				{"foo", "Foo"},
				{"bar", "Bar"}
			};
			label.SetDynamicResource(Label.TextProperty, "foo");

			Assert.Equal("Foo", label.Text);

			label.SetDynamicResource(Label.TextProperty, "bar", new SetterSpecificity(0, 0, 1, 0, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Foo", label.Text);
		}

		[Fact]
		public void StyleValueIsOverridenByStyleValue()
		{
			var label = new Label();
			label.SetValue(Label.TextProperty, "Foo", new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));
			Assert.Equal("Foo", label.Text);

			label.SetValue(Label.TextProperty, "Bar", new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		//TODO we need to test this, and others, with a real style, to make sure the specificity is correctly set
		public void StyleBindingIsOverridenByStyleValue()
		{
			var label = new Label();
			label.SetBinding(Label.TextProperty, new Binding("foo"), new SetterSpecificity(0, 0, 0, 1, SetterSpecificity.StyleImplicit, 0, 0, 0));
			label.BindingContext = new { foo = "Foo" };
			Assert.Equal("Foo", label.Text);

			label.SetValue(Label.TextProperty, "Bar", new SetterSpecificity(0, 1, 0, 0, SetterSpecificity.StyleImplicit, 0, 0, 0));
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		//TODO we need to test this, and others, with a real style, to make sure the specificity is correctly set
		public void StyleDynResourceIsOverridenByStyleValue()
		{
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "foo", new SetterSpecificity(0, 0, 1, 0, SetterSpecificity.StyleImplicit, 0, 0, 0));
			label.Resources = new ResourceDictionary {
				{"foo", "Foo"}
			};
			Assert.Equal("Foo", label.Text);

			label.SetValue(Label.TextProperty, "Bar", new SetterSpecificity(0, 1, 0, 0, SetterSpecificity.StyleImplicit, 0, 0, 0));
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void StyleValueIsOverridenByStyleBinding()
		{
			var label = new Label();
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetValue(Label.TextProperty, "Foo", new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));
			Assert.Equal("Foo", label.Text);

			label.SetBinding(Label.TextProperty, new Binding("bar"), new SetterSpecificity(0, 0, 0, 1, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void StyleBindingIsOverridenByStyleBinding()
		{
			var label = new Label();
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetBinding(Label.TextProperty, new Binding("foo"), new SetterSpecificity(0, 0, 0, 1, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Foo", label.Text);

			label.SetBinding(Label.TextProperty, new Binding("bar"), new SetterSpecificity(0, 0, 0, 1, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void StyleDynResourceNotOverridenByStyleBinding()
		{
			var label = new Label();
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetDynamicResource(Label.TextProperty, "foo", new SetterSpecificity(0, 0, 1, 0, SetterSpecificity.StyleLocal, 0, 0, 0));
			label.Resources = new ResourceDictionary {
				{"foo", "Foo"},
			};
			Assert.Equal("Foo", label.Text);

			label.SetBinding(Label.TextProperty, new Binding("bar"), new SetterSpecificity(0, 0, 0, 1, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Foo", label.Text);
		}

		[Fact]
		public void StyleValueIsOverridenByStyleDynResource()
		{
			var label = new Label();
			label.Resources = new ResourceDictionary {
				{"foo", "Foo"},
				{"bar", "Bar"}
			};
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetValue(Label.TextProperty, "Foo", new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));
			Assert.Equal("Foo", label.Text);

			label.SetDynamicResource(Label.TextProperty, "bar", new SetterSpecificity(0, 0, 1, 0, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void StyleBindingIsOverridenByStyleDynResource()
		{
			var label = new Label();
			label.Resources = new ResourceDictionary {
				{"foo", "Foo"},
				{"bar", "Bar"}
			};
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetBinding(Label.TextProperty, new Binding("foo"), new SetterSpecificity(0, 0, 0, 1, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Foo", label.Text);

			label.SetDynamicResource(Label.TextProperty, "bar", new SetterSpecificity(0, 0, 1, 0, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void StyleDynResourceIsOverridenByStyleDynResource()
		{
			var label = new Label();
			label.Resources = new ResourceDictionary {
				{"foo", "Foo"},
				{"bar", "Bar"}
			};
			label.BindingContext = new { foo = "Foo", bar = "Bar" };
			label.SetDynamicResource(Label.TextProperty, "foo", new SetterSpecificity(0, 0, 1, 0, SetterSpecificity.StyleLocal, 0, 0, 0));

			Assert.Equal("Foo", label.Text);

			label.SetDynamicResource(Label.TextProperty, "bar", new SetterSpecificity(0, 0, 1, 0, SetterSpecificity.StyleLocal, 0, 0, 0));
			Assert.Equal("Bar", label.Text);
		}

		[Fact]
		public void SetValueCoreImplicitelyCastBasicType()
		{
			var prop = BindableProperty.Create("Foo", typeof(int), typeof(MockBindable), 0);
			var bindable = new MockBindable();

			bindable.SetValue(prop, (object)(short)42);
			Assert.Equal(42, bindable.GetValue(prop));

			bindable.SetValue(prop, (object)(long)-42);
			Assert.NotEqual(-42, bindable.GetValue(prop));
		}

		[TypeConverter(typeof(CastFromStringTypeConverter))]
		class CastFromString
		{
			public string Result { get; private set; }
			public static implicit operator CastFromString(string source)
			{
				var o = new CastFromString();
				o.Result = source;
				return o;
			}

			private sealed class CastFromStringTypeConverter : TypeConverter
			{
				public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType)
					=> sourceType == typeof(string);

				public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
					=> value switch
					{
						string s => (CastFromString)s,
						_ => throw new NotSupportedException(),
					};

				public override bool CanConvertTo(ITypeDescriptorContext context, Type destinationType) => false;
				public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType) => throw new NotSupportedException();
			}
		}

		[Fact]
		public void SetValueCoreInvokesOpImplicitOnPropertyType()
		{
			var prop = BindableProperty.Create("Foo", typeof(CastFromString), typeof(MockBindable), null);
			var bindable = new MockBindable();

			Assert.Null(bindable.GetValue(prop));
			bindable.SetValue(prop, "foo");

			Assert.Equal("foo", ((CastFromString)bindable.GetValue(prop)).Result);
		}

		[TypeConverter(typeof(CastToStringTypeConverter))]
		class CastToString
		{
			string Result { get; set; }

			public CastToString(string result)
			{
				Result = result;
			}

			public static implicit operator string(CastToString source)
			{
				return source.Result;
			}

			public override string ToString()
			{
				throw new InvalidOperationException();
			}

			private sealed class CastToStringTypeConverter : TypeConverter
			{
				public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType) => false;
				public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value) => throw new NotSupportedException();

				public override bool CanConvertTo(ITypeDescriptorContext context, Type sourceType)
					=> sourceType == typeof(CastToString);
				public override object ConvertTo(ITypeDescriptorContext context, System.Globalization.CultureInfo culture, object value, Type destinationType)
					=> value switch
					{
						CastToString cts when destinationType == typeof(string) => (string)cts,
						_ => throw new NotSupportedException(),
					};
			}
		}

		[Fact]
		public void SetValueCoreInvokesOpImplicitOnValue()
		{
			var prop = BindableProperty.Create("Foo", typeof(string), typeof(MockBindable), null);
			var bindable = new MockBindable();

			Assert.Null(bindable.GetValue(prop));
			bindable.SetValue(prop, new CastToString("foo"));

			Assert.Equal("foo", bindable.GetValue(prop));
		}

		[Fact]
		public void DefaultValueCreatorCalledForChangeDelegates()
		{
			int changedOld = -1;
			int changedNew = -1;

			int changingOld = -1;
			int changingNew = -1;
			var prop = BindableProperty.Create("Foo", typeof(int), typeof(MockBindable), 0, defaultValueCreator: b => 10,
												propertyChanged: (b, value, newValue) =>
												{
													changedOld = (int)value;
													changedNew = (int)newValue;
												},
												propertyChanging: (b, value, newValue) =>
												{
													changingOld = (int)value;
													changingNew = (int)newValue;
												});

			var bindable = new MockBindable();


			var defaultValue = (int)bindable.GetValue(prop);

			Assert.Equal(10, defaultValue);

			bindable.SetValue(prop, 5);

			bindable.ClearValue(prop);

			Assert.Equal(5, changedOld);
			Assert.Equal(5, changingOld);
			Assert.Equal(10, changedNew);
			Assert.Equal(10, changingNew);
		}

		[Fact]
		public void GetValuesDefaults()
		{
			var prop = BindableProperty.Create("Foo", typeof(int), typeof(MockBindable), 0);
			var prop1 = BindableProperty.Create("Foo1", typeof(int), typeof(MockBindable), 1);
			var prop2 = BindableProperty.Create("Foo2", typeof(int), typeof(MockBindable), 2);
			var bindable = new MockBindable();

			object[] values = new object[] { bindable.GetValue(prop), bindable.GetValue(prop1), bindable.GetValue(prop2) };
			Assert.True(values.Length == 3);
			Assert.Equal(0, values[0]);
			Assert.Equal(1, values[1]);
			Assert.Equal(2, values[2]);
		}

		[Fact]
		public void GetValues()
		{
			var prop = BindableProperty.Create("Foo", typeof(int), typeof(MockBindable), 0);
			var prop1 = BindableProperty.Create("Foo1", typeof(int), typeof(MockBindable), 1);
			var prop2 = BindableProperty.Create("Foo2", typeof(int), typeof(MockBindable), 2);
			var bindable = new MockBindable();
			bindable.SetValue(prop, 3);
			bindable.SetValue(prop2, 5);

			object[] values = new object[] { bindable.GetValue(prop), bindable.GetValue(prop1), bindable.GetValue(prop2) };
			Assert.True(values.Length == 3);
			Assert.Equal(3, values[0]);
			Assert.Equal(1, values[1]);
			Assert.Equal(5, values[2]);
		}

		class BindingContextConverter
			: IValueConverter
		{
			public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
			{
				return new MockViewModel { Text = value + "Converted" };
			}

			public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
			{
				throw new NotImplementedException();
			}
		}

		[Fact]
		//https://bugzilla.xamarin.com/show_bug.cgi?id=24485
		public void BindingContextBoundThroughConverter()
		{
			var bindable = new MockBindable();
			bindable.SetValue(BindableObject.BindingContextProperty, "test", SetterSpecificity.FromBinding);
			bindable.SetBinding(BindableObject.BindingContextProperty, new Binding(".", converter: new BindingContextConverter()));
			bindable.SetBinding(MockBindable.TextProperty, "Text");

			Assert.Equal("testConverted", bindable.Text);
		}

		public class VMLocator
		{
			public event EventHandler Invoked;
			public int Count;
			public object VM
			{
				get
				{
					Count++;
					var eh = Invoked;
					if (eh != null)
						eh(this, EventArgs.Empty);
					return new object();
				}
			}
		}

		[Fact]
		//https://bugzilla.xamarin.com/show_bug.cgi?id=27299
		public void BindingOnBindingContextDoesntReapplyBindingContextBinding()
		{
			var bindable = new MockBindable();
			var locator = new VMLocator();
			Assert.Equal(0, locator.Count);
			locator.Invoked += (sender, e) => Assert.True(locator.Count <= 1);
			bindable.SetBinding(BindableObject.BindingContextProperty, new Binding("VM", source: locator));
			Assert.True(locator.Count == 1);
		}

		[Fact]
		//https://github.com/xamarin/Microsoft.Maui.Controls/issues/2019
		public void EventSubscribingOnBindingContextChanged()
		{
			var source = new MockBindable();
			var bindable = new MockBindable();
			var property = BindableProperty.Create("foo", typeof(string), typeof(MockBindable), null);
			bindable.SetBinding(property, new Binding("BindingContext", source: source));
			Assert.Null((string)bindable.GetValue(property));
			BindableObject.SetInheritedBindingContext(source, "bar"); //inherited BC, only trigger BCChanged
			Assert.Equal("bar", (string)bindable.GetValue(property));
		}

		[Fact]
		public void BindingsEditableAfterUnapplied()
		{
			var bindable = new MockBindable();

			var binding = new Binding(".");
			bindable.SetBinding(MockBindable.TextProperty, binding);
			bindable.BindingContext = "foo";

			Assert.Equal(bindable.Text, bindable.BindingContext);

			bindable.RemoveBinding(MockBindable.TextProperty);

			binding.Path = "foo";
		}

		[Fact]
		// https://bugzilla.xamarin.com/show_bug.cgi?id=24054
		public void BindingsAppliedUnappliedWithNullContext()
		{
			var bindable = new MockBindable();

			var binding = new Binding(".");
			bindable.SetBinding(MockBindable.TextProperty, binding);
			bindable.BindingContext = "foo";

			Assert.Equal(bindable.Text, bindable.BindingContext);

			bindable.BindingContext = null;

			Assert.Equal(bindable.Text, bindable.BindingContext);

			bindable.BindingContext = "bar";

			Assert.Equal(bindable.Text, bindable.BindingContext);

			bindable.RemoveBinding(MockBindable.TextProperty);

			binding.Path = "Foo";
		}


		class InfoToString
		{
			public override string ToString() => "converted";
		}

		[Fact]
		//https://github.com/xamarin/Microsoft.Maui.Controls/issues/6281
		public void SetValueToTextInvokesToString()
		{
			var prop = BindableProperty.Create("foo", typeof(string), typeof(MockBindable), null);
			var bindable = new MockBindable();
			bindable.SetValue(prop, new InfoToString());

			Assert.Equal("converted", bindable.GetValue(prop));
		}

		[Fact]
		//https://github.com/xamarin/Microsoft.Maui.Controls/issues/6281
		public void SetBindingToTextInvokesToString()
		{
			var prop = BindableProperty.Create("foo", typeof(string), typeof(MockBindable), null);
			var bindable = new MockBindable() { BindingContext = new { info = new InfoToString() } };
			bindable.SetBinding(prop, "info");

			Assert.Equal("converted", bindable.GetValue(prop));
		}

		[Fact]
		public void SpecificityOfHandlers()
		{
			var prop = BindableProperty.Create("foo", typeof(string), typeof(MockBindable), null);
			var bindable = new MockBindable();

			bindable.SetValue(prop, "manual");
			Assert.Equal("manual", bindable.GetValue(prop));

			bindable.SetValueFromRenderer(prop, "handler");
			Assert.Equal("handler", bindable.GetValue(prop));

			bindable.SetValue(prop, "manual");
			Assert.Equal("manual", bindable.GetValue(prop));
		}

		// Regression test for https://github.com/dotnet/maui/issues/36744
		[Theory]
		[InlineData(0)]
		[InlineData(2)]
		[InlineData(17)]
		[InlineData(30)]
		public void DefaultValueCreatorThatMutatesOtherPropertiesDoesNotCorruptPropertyStore(int existingPropertyCount)
		{
			var mock = new MockBindable36744();
			for (int i = 0; i < existingPropertyCount; i++)
				mock.SetValue(ManyProperties[i], i);

			var triggerValue = mock.GetValue(MockBindable36744.TriggerProperty);
			Assert.NotNull(triggerValue);
			Assert.Same(triggerValue, mock.GetValue(MockBindable36744.TriggerProperty));
			Assert.Equal(1, mock.GetValue(MockBindable36744.P0));
			Assert.Equal(15, mock.GetValue(MockBindable36744.P14));
			for (int i = 0; i < existingPropertyCount; i++)
				Assert.Equal(i, mock.GetValue(ManyProperties[i]));

			var exception = Record.Exception(() => mock.BindingContext = new object());
			Assert.Null(exception);
		}

		[Theory]
		[InlineData(0)]
		[InlineData(17)]
		public void DefaultValueCreatorThatSetsItsOwnPropertyReplacesTheReentrantContext(int existingPropertyCount)
		{
			var bindable = new MockBindable36744();
			for (int i = 0; i < existingPropertyCount; i++)
				bindable.SetValue(ManyProperties[i], i);

			BindableProperty property = null;
			bool settingValue = false;
			property = BindableProperty.Create("Reentrant", typeof(string), typeof(MockBindable36744), null,
				defaultValueCreator: target =>
				{
					if (settingValue)
						return "inner default";

					settingValue = true;
					target.SetValue(property, "inner value");
					Assert.Equal("inner value", target.GetValue(property));
					return "outer default";
				});

			Assert.Equal("outer default", bindable.GetValue(property));
			Assert.Equal("outer default", bindable.GetValue(property));

			var entries = new List<BindableObject.LocalValueEntry>();
			using var enumerator = bindable.GetLocalValueEnumerator();
			while (enumerator.MoveNext())
				if (enumerator.Current.Property == property)
					entries.Add(enumerator.Current);

			Assert.Equal("outer default", Assert.Single(entries).Value);
		}

		[Fact]
		public void BindingAddedToExistingContextWhileApplyingBindingsIsAppliedInSamePass()
		{
			// ApplyBindings snapshots every existing property context before applying any binding, so
			// an unbound context that gets a binding while an earlier binding applies is applied again.
			int conversions = 0;
			var converter = new CountingConverter(() => conversions++);
			var second = BindableProperty.Create("Second", typeof(string), typeof(SingleBindingBindable), null);
			var first = BindableProperty.Create("First", typeof(string), typeof(SingleBindingBindable), null,
				propertyChanged: (bindable, oldValue, newValue) =>
				{
					if ((string)newValue == "go")
						bindable.SetBinding(second, new Binding("Value", converter: converter));
				});

			var target = new SingleBindingBindable();
			target.SetBinding(first, "Value");
			target.SetValue(second, "unbound");

			target.BindingContext = new ValueSource { Value = "go" };

			Assert.Equal(2, conversions);
			Assert.Equal("go", target.GetValue(second));
		}

		class SingleBindingBindable : BindableObject
		{
		}

		class ValueSource
		{
			public string Value { get; set; }
		}

		class CountingConverter(Action onConvert) : IValueConverter
		{
			public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
			{
				onConvert();
				return value;
			}

			public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value;
		}

		static readonly BindableProperty[] ManyProperties = CreateManyProperties(40);

		static BindableProperty[] CreateManyProperties(int count)
		{
			var properties = new BindableProperty[count];
			for (int i = 0; i < count; i++)
				properties[i] = BindableProperty.Create($"Many{i}", typeof(int), typeof(BindableObjectUnitTests), -1);
			return properties;
		}

		[Fact]
		public void ReadingAnUnsetPropertyOnNewBindableObjectsKeepsAllocationsLow()
		{
			static long Measure(int iterations)
			{
				long before = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < iterations; i++)
				{
					var bindable = new MockBindable36744();
					GC.KeepAlive(bindable.BindingContext);
					GC.KeepAlive(bindable);
				}
				return GC.GetAllocatedBytesForCurrentThread() - before;
			}

			const int iterations = 256;
			Measure(iterations);
			// Allow the object itself and some headroom, but not a per-instance dictionary and its arrays.
			Assert.InRange(Measure(iterations), 0, 160L * iterations);
		}

		// The property store scans a few contexts and indexes many; growing past both must keep every context reachable
		// and enumerate them in the order they were stored.
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ManyStoredPropertiesStayReachableInInsertionOrder(bool isElement)
		{
			BindableObject bindable = isElement ? new Label() : new MockBindable36744();
			var baseline = new HashSet<BindableProperty>();
			using (var enumerator = bindable.GetLocalValueEnumerator())
				while (enumerator.MoveNext())
					baseline.Add(enumerator.Current.Property);

			for (int i = 0; i < ManyProperties.Length; i++)
			{
				bindable.SetValue(ManyProperties[i], i);
				for (int j = 0; j <= i; j++)
					Assert.Equal(j, bindable.GetValue(ManyProperties[j]));
				for (int j = i + 1; j < ManyProperties.Length; j++)
					Assert.False(bindable.IsSet(ManyProperties[j]));
			}

			var stored = new List<BindableProperty>();
			using (var enumerator = bindable.GetLocalValueEnumerator())
				while (enumerator.MoveNext())
					if (!baseline.Contains(enumerator.Current.Property))
						stored.Add(enumerator.Current.Property);

			Assert.Equal(ManyProperties, stored);
		}

		[Fact]
		public void MoreThanUShortMaxValuePropertyContextsRemainReachable()
		{
			var bindable = new MockBindable36744();
			var properties = CreateManyProperties(ushort.MaxValue + 2);

			for (int i = 0; i < properties.Length; i++)
				bindable.SetValue(properties[i], i);

			for (int i = 0; i < properties.Length; i++)
				Assert.Equal(i, bindable.GetValue(properties[i]));

			bindable.SetValue(properties[ushort.MaxValue], -2);
			Assert.Equal(-2, bindable.GetValue(properties[ushort.MaxValue]));
		}
	}

	internal class MockBindable36744 : BindableObject
	{
		public static readonly BindableProperty P0 = BindableProperty.Create("P0", typeof(int), typeof(MockBindable36744), 0);
		public static readonly BindableProperty P1 = BindableProperty.Create("P1", typeof(int), typeof(MockBindable36744), 0);
		public static readonly BindableProperty P2 = BindableProperty.Create("P2", typeof(int), typeof(MockBindable36744), 0);
		public static readonly BindableProperty P3 = BindableProperty.Create("P3", typeof(int), typeof(MockBindable36744), 0);
		public static readonly BindableProperty P4 = BindableProperty.Create("P4", typeof(int), typeof(MockBindable36744), 0);
		public static readonly BindableProperty P5 = BindableProperty.Create("P5", typeof(int), typeof(MockBindable36744), 0);
		public static readonly BindableProperty P6 = BindableProperty.Create("P6", typeof(int), typeof(MockBindable36744), 0);
		public static readonly BindableProperty P7 = BindableProperty.Create("P7", typeof(int), typeof(MockBindable36744), 0);
		public static readonly BindableProperty P8 = BindableProperty.Create("P8", typeof(int), typeof(MockBindable36744), 0);
		public static readonly BindableProperty P9 = BindableProperty.Create("P9", typeof(int), typeof(MockBindable36744), 0);
		public static readonly BindableProperty P10 = BindableProperty.Create("P10", typeof(int), typeof(MockBindable36744), 0);
		public static readonly BindableProperty P11 = BindableProperty.Create("P11", typeof(int), typeof(MockBindable36744), 0);
		public static readonly BindableProperty P12 = BindableProperty.Create("P12", typeof(int), typeof(MockBindable36744), 0);
		public static readonly BindableProperty P13 = BindableProperty.Create("P13", typeof(int), typeof(MockBindable36744), 0);
		public static readonly BindableProperty P14 = BindableProperty.Create("P14", typeof(int), typeof(MockBindable36744), 0);

		public static readonly BindableProperty TriggerProperty = BindableProperty.Create(
			"Trigger", typeof(object), typeof(MockBindable36744), null,
			defaultValueCreator: b =>
			{
				var mb = (MockBindable36744)b;
				mb.SetValue(P0, 1);
				mb.SetValue(P1, 2);
				mb.SetValue(P2, 3);
				mb.SetValue(P3, 4);
				mb.SetValue(P4, 5);
				mb.SetValue(P5, 6);
				mb.SetValue(P6, 7);
				mb.SetValue(P7, 8);
				mb.SetValue(P8, 9);
				mb.SetValue(P9, 10);
				mb.SetValue(P10, 11);
				mb.SetValue(P11, 12);
				mb.SetValue(P12, 13);
				mb.SetValue(P13, 14);
				mb.SetValue(P14, 15);
				return new object();
			});
	}
}
