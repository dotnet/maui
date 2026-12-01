using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Maui.Devices;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class BindablePropertyUnitTests : BaseTestFixture
	{
		[Fact]
		public void Create()
		{
			const BindingMode mode = BindingMode.OneWayToSource;
			const string dvalue = "default";
			BindableProperty.CoerceValueDelegate coerce = (bindable, value) => value;
			BindableProperty.ValidateValueDelegate validate = (b, v) => true;
			BindableProperty.BindingPropertyChangedDelegate changed = (b, ov, nv) => { };
			BindableProperty.BindingPropertyChangingDelegate changing = (b, ov, nv) => { };

			var prop = BindableProperty.Create(nameof(Button.Text), typeof(string), typeof(Button), dvalue, mode, validate, changed, changing, coerce);
			Assert.Equal("Text", prop.PropertyName);
			Assert.Equal(typeof(Button), prop.DeclaringType);
			Assert.Equal(typeof(string), prop.ReturnType);
			Assert.Equal(dvalue, prop.DefaultValue);
			Assert.Equal(mode, prop.DefaultBindingMode);
		}

		[Fact]
		public void CreateWithDefaultMode()
		{
			const BindingMode mode = BindingMode.Default;
			var prop = BindableProperty.Create(nameof(Button.Text), typeof(string), typeof(Button), null, defaultBindingMode: mode);
			Assert.Equal(BindingMode.OneWay, prop.DefaultBindingMode);
		}

		[Fact]
		public void CreateCasted()
		{
			var prop = BindableProperty.Create(nameof(Cell.IsEnabled), typeof(bool), typeof(Cell), true);

			Assert.Equal("IsEnabled", prop.PropertyName);
			Assert.Equal(typeof(Cell), prop.DeclaringType);
			Assert.Equal(typeof(bool), prop.ReturnType);
		}

		[Fact]
		public void CreateNonGeneric()
		{
			const BindingMode mode = BindingMode.OneWayToSource;
			const string dvalue = "default";
			BindableProperty.CoerceValueDelegate coerce = (bindable, value) => value;
			BindableProperty.ValidateValueDelegate validate = (b, v) => true;
			BindableProperty.BindingPropertyChangedDelegate changed = (b, ov, nv) => { };
			BindableProperty.BindingPropertyChangingDelegate changing = (b, ov, nv) => { };

			var prop = BindableProperty.Create("Text", typeof(string), typeof(Button), dvalue, mode, validate, changed, changing, coerce);
			Assert.Equal("Text", prop.PropertyName);
			Assert.Equal(typeof(Button), prop.DeclaringType);
			Assert.Equal(typeof(string), prop.ReturnType);
			Assert.Equal(dvalue, prop.DefaultValue);
			Assert.Equal(mode, prop.DefaultBindingMode);
		}

		class GenericView<T> : View
		{
			public string Text
			{
				get;
				set;
			}
		}

		[Fact]
		public void CreateForGeneric()
		{
			const BindingMode mode = BindingMode.OneWayToSource;
			const string dvalue = "default";
			BindableProperty.CoerceValueDelegate coerce = (bindable, value) => value;
			BindableProperty.ValidateValueDelegate validate = (b, v) => true;
			BindableProperty.BindingPropertyChangedDelegate changed = (b, ov, nv) => { };
			BindableProperty.BindingPropertyChangingDelegate changing = (b, ov, nv) => { };

			var prop = BindableProperty.Create("Text", typeof(string), typeof(GenericView<>), dvalue, mode, validate, changed, changing, coerce);
			Assert.Equal("Text", prop.PropertyName);
			Assert.Equal(typeof(GenericView<>), prop.DeclaringType);
			Assert.Equal(typeof(string), prop.ReturnType);
			Assert.Equal(dvalue, prop.DefaultValue);
			Assert.Equal(mode, prop.DefaultBindingMode);
		}

		[Fact]
		public void ChangingBeforeChanged()
		{
			bool changingfired = false;
			bool changedfired = false;
			BindableProperty.BindingPropertyChangedDelegate changed = (b, ov, nv) =>
			{
				Assert.True(changingfired);
				changedfired = true;
			};
			BindableProperty.BindingPropertyChangingDelegate changing = (b, ov, nv) =>
			{
				Assert.False(changedfired);
				changingfired = true;
			};

			var prop = BindableProperty.Create(nameof(Button.Text), typeof(string), typeof(Button), "Foo", propertyChanging: changing, propertyChanged: changed);

			Assert.False(changingfired);
			Assert.False(changedfired);

			(new View()).SetValue(prop, "Bar");

			Assert.True(changingfired);
			Assert.True(changedfired);
		}

		[Fact]
		public void NullableProperty()
		{
			var prop = BindableProperty.Create("foo", typeof(DateTime?), typeof(MockBindable), null);
			Assert.Equal(typeof(DateTime?), prop.ReturnType);

			var bindable = new MockBindable();
			Assert.Null(bindable.GetValue(prop));

			var now = DateTime.Now;
			bindable.SetValue(prop, now);
			Assert.Equal(now, bindable.GetValue(prop));

			bindable.SetValue(prop, null);
			Assert.Null(bindable.GetValue(prop));
		}

		[Fact]
		public void ValueTypePropertyDefaultValue()
		{
			// Create BindableProperty without explicit default value
			var prop = BindableProperty.Create("foo", typeof(int), typeof(MockBindable));
			Assert.Equal(typeof(int), prop.ReturnType);

			Assert.Equal(0, prop.DefaultValue);

			var bindable = new MockBindable();
			Assert.Equal(0, bindable.GetValue(prop));

			bindable.SetValue(prop, 1);
			Assert.Equal(1, bindable.GetValue(prop));
		}

		enum TestEnum
		{
			One, Two, Three
		}

		[Fact]
		public void EnumPropertyDefaultValue()
		{
			// Create BindableProperty without explicit default value
			var prop = BindableProperty.Create("foo", typeof(TestEnum), typeof(MockBindable));
			Assert.Equal(typeof(TestEnum), prop.ReturnType);

			Assert.Equal(default(TestEnum), prop.DefaultValue);

			var bindable = new MockBindable();
			Assert.Equal(default(TestEnum), bindable.GetValue(prop));

			bindable.SetValue(prop, TestEnum.Two);
			Assert.Equal(TestEnum.Two, bindable.GetValue(prop));
		}

		struct TestStruct
		{
			public int IntValue;
		}

		[Fact]
		public void StructPropertyDefaultValue()
		{
			// Create BindableProperty without explicit default value
			var prop = BindableProperty.Create("foo", typeof(TestStruct), typeof(MockBindable));
			Assert.Equal(typeof(TestStruct), prop.ReturnType);

			Assert.Equal(default(int), ((TestStruct)prop.DefaultValue).IntValue);

			var bindable = new MockBindable();
			Assert.Equal(default(int), ((TestStruct)bindable.GetValue(prop)).IntValue);

			var propStruct = new TestStruct { IntValue = 1 };

			bindable.SetValue(prop, propStruct);
			Assert.Equal(1, ((TestStruct)bindable.GetValue(prop)).IntValue);
		}

		struct StructWithConstructor
		{
			public StructWithConstructor() => Value = 42;
			public int Value;
		}

		[Fact]
		public void ImplicitDefaultInvokesValueTypeConstructor()
		{
			var property = BindableProperty.Create("Value", typeof(StructWithConstructor), typeof(MockBindable));
			Assert.Equal(42, Assert.IsType<StructWithConstructor>(property.DefaultValue).Value);

			var explicitDefault = BindableProperty.Create("Value", typeof(StructWithConstructor), typeof(MockBindable), default(StructWithConstructor));
			Assert.Equal(0, Assert.IsType<StructWithConstructor>(explicitDefault.DefaultValue).Value);
		}

		sealed class ReferenceValue
		{
		}

		sealed class ReferenceValueType : BindableProperty.ReferenceType
		{
			internal int ConstructorTypeReads;

			internal ReferenceValueType(Type type = null) : base(type ?? typeof(ReferenceValue))
			{
			}

			[DynamicallyAccessedMembers(BindableProperty.ReturnTypeMembers)]
			internal override Type TypeWithConstructor
			{
				get
				{
					ConstructorTypeReads++;
					return typeof(ReferenceValue);
				}
			}
		}

		[Fact]
		public void ReferencePropertyOperationsDoNotRequestConstructorPreservation()
		{
			var type = new ReferenceValueType();
			int changes = 0;
			var property = BindableProperty.CreateReference("Value", type, typeof(MockBindable),
				propertyChanged: (_, _, _) => changes++);
			var bindable = new MockBindable();
			Assert.Null(bindable.GetValue(property));

			var value = new ReferenceValue();
			bindable.SetValue(property, value);
			Assert.Same(value, bindable.GetValue(property));
			Assert.Equal(1, changes);
			bindable.ClearValue(property);
			Assert.Null(bindable.GetValue(property));
			Assert.Equal(2, changes);
			Assert.Equal(0, type.ConstructorTypeReads);

			Assert.Equal(typeof(ReferenceValue), property.ReturnType);
			Assert.Equal(1, type.ConstructorTypeReads);
		}

		[Fact]
		public void ReferencePropertyValidatesTypeAndDefault()
		{
			Assert.Throws<ArgumentException>(() => new ReferenceValueType(typeof(int)));
			Assert.Throws<ArgumentException>(() => BindableProperty.CreateReference("Value", new ReferenceValueType(), typeof(MockBindable), "wrong type"));
		}

		[Fact]
		public void AttachedSamplePreservesReferenceTypeMetadata()
		{
			var type = new ReferenceValueType();
			var value = new ReferenceValue();
			var source = BindableProperty.CreateReference("Value", type, typeof(MockBindable), value);
			var sample = BindableProperty.CreateAttached("Sample", source, typeof(MockBindable));
			Assert.Same(value, sample.DefaultValue);
			Assert.Equal(typeof(ReferenceValue), sample.ReturnTypeCore);
			Assert.Equal(0, type.ConstructorTypeReads);
			Assert.Equal(typeof(ReferenceValue), sample.ReturnType);
			Assert.Equal(1, type.ConstructorTypeReads);
		}

		[Theory]
		[InlineData("iOS", "iOS Header")]
		[InlineData("Android", "Android Header")]
		[InlineData("WinUI", "WinUI Header")]
		public void CollectionViewHeaderUnwrapsOnPlatformView(string platformName, string expectedText)
		{
			var platform = platformName switch
			{
				"iOS" => DevicePlatform.iOS,
				"Android" => DevicePlatform.Android,
				"WinUI" => DevicePlatform.WinUI,
				_ => throw new ArgumentOutOfRangeException(nameof(platformName))
			};

			DeviceInfo.SetCurrent(new MockDeviceInfo { Platform = platform });

			var header = new OnPlatform<View>();
			header.Platforms.Add(new On { Platform = new[] { "iOS" }, Value = new Label { Text = "iOS Header" } });
			header.Platforms.Add(new On { Platform = new[] { "Android" }, Value = new Label { Text = "Android Header" } });
			header.Platforms.Add(new On { Platform = new[] { "WinUI" }, Value = new Label { Text = "WinUI Header" } });

			var collectionView = new CollectionView
			{
				Header = header
			};

			var resolvedHeader = Assert.IsType<Label>(collectionView.Header);
			Assert.Equal(expectedText, resolvedHeader.Text);
		}

	}
}
