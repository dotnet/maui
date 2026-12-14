using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class BindableObjectApplyBindingsTests
	{
		[Fact]
		public void BindingContextChangeDoesNotApplyBindingsOnNewlyCreatedContexts()
		{
			var bindable = new MockBindable();
			var addedProperty = BindableProperty.Create("Added", typeof(object), typeof(MockBindable), null);
			var conversionCount = 0;
			var triggerProperty = BindableProperty.Create(
				"Trigger",
				typeof(object),
				typeof(MockBindable),
				null,
				propertyChanged: (target, oldValue, newValue) =>
				{
					if (newValue is not null)
					{
						target.SetBinding(addedProperty, new Binding(".",
							converter: new CountingConverter(() => conversionCount++)));
					}
				});

			bindable.SetBinding(triggerProperty, new Binding("."));
			bindable.BindingContext = "context";

			Assert.Equal("context", bindable.GetValue(addedProperty));
			Assert.Equal(1, conversionCount);
		}

		[Fact]
		public void BindingAddedToExistingContextIsObservedLaterInSnapshot()
		{
			var bindable = new MockBindable();
			var conversionCount = 0;
			var existingProperty = BindableProperty.Create("Existing", typeof(object), typeof(MockBindable), null);
			var triggerProperty = BindableProperty.Create(
				"Trigger",
				typeof(object),
				typeof(MockBindable),
				null,
				propertyChanged: (target, oldValue, newValue) =>
				{
					if (newValue is not null)
					{
						target.SetBinding(existingProperty, new Binding(".",
							converter: new CountingConverter(() => conversionCount++)));
					}
				});

			bindable.SetBinding(triggerProperty, new Binding("."));
			bindable.SetValue(existingProperty, "initial");
			bindable.BindingContext = "context";

			Assert.Equal("context", bindable.GetValue(existingProperty));
			Assert.Equal(2, conversionCount);
		}

		[Fact]
		public void BindingRemovedFromExistingContextIsNotAppliedLaterInSnapshot()
		{
			var bindable = new MockBindable();
			var conversionCount = 0;
			var existingProperty = BindableProperty.Create("Existing", typeof(object), typeof(MockBindable), null);
			var triggerProperty = BindableProperty.Create(
				"Trigger",
				typeof(object),
				typeof(MockBindable),
				null,
				propertyChanged: (target, oldValue, newValue) =>
				{
					if (newValue is not null)
						target.RemoveBinding(existingProperty);
				});

			bindable.SetBinding(triggerProperty, new Binding("."));
			bindable.SetBinding(existingProperty, new Binding(".",
				converter: new CountingConverter(() => conversionCount++)));
			conversionCount = 0;

			bindable.BindingContext = "context";

			Assert.Equal(0, conversionCount);
		}

		[Fact]
		public void BindingContextChangePreservesPropertyContextInsertionOrder()
		{
			var bindable = new MockBindable();
			var conversions = new List<string>();
			var firstProperty = BindableProperty.Create("First", typeof(object), typeof(MockBindable), null);
			var secondProperty = BindableProperty.Create("Second", typeof(object), typeof(MockBindable), null);

			bindable.SetBinding(firstProperty, new Binding(".",
				converter: new CountingConverter(() => conversions.Add("first"))));
			bindable.SetBinding(secondProperty, new Binding(".",
				converter: new CountingConverter(() => conversions.Add("second"))));
			conversions.Clear();

			bindable.BindingContext = "context";

			Assert.Equal(new[] { "first", "second" }, conversions);
		}

		[Fact]
		public void ReentrantBindingContextChangeUsesIndependentInlineSnapshots()
		{
			var bindable = new MockBindable();
			var firstProperty = BindableProperty.Create(
				"First",
				typeof(object),
				typeof(MockBindable),
				null,
				propertyChanged: (target, oldValue, newValue) =>
				{
					if (Equals(newValue, "outer"))
						BindableObject.SetInheritedBindingContext(target, "inner");
				});
			var secondProperty = BindableProperty.Create("Second", typeof(object), typeof(MockBindable), null);

			bindable.SetBinding(firstProperty, new Binding("."));
			bindable.SetBinding(secondProperty, new Binding("."));

			BindableObject.SetInheritedBindingContext(bindable, "outer");

			Assert.Equal("inner", bindable.GetValue(firstProperty));
			Assert.Equal("inner", bindable.GetValue(secondProperty));
		}

		[Fact]
		public void ReentrantBindingContextChangeUsesIndependentPooledSnapshots()
		{
			var bindable = new MockBindable();
			var firstProperty = BindableProperty.Create(
				"First",
				typeof(object),
				typeof(MockBindable),
				null,
				propertyChanged: (target, oldValue, newValue) =>
				{
					if (Equals(newValue, "outer"))
						BindableObject.SetInheritedBindingContext(target, "inner");
				});
			var additionalProperties = new List<BindableProperty>();

			bindable.SetBinding(firstProperty, new Binding("."));
			for (var i = 0; i < 40; i++)
			{
				var property = BindableProperty.Create($"Additional{i}", typeof(object), typeof(MockBindable), null);
				bindable.SetBinding(property, new Binding("."));
				additionalProperties.Add(property);
			}

			BindableObject.SetInheritedBindingContext(bindable, "outer");

			Assert.Equal("inner", bindable.GetValue(firstProperty));
			Assert.All(additionalProperties, property => Assert.Equal("inner", bindable.GetValue(property)));
		}

		[Fact]
		public void PooledSnapshotDoesNotRetainContextsAfterException()
		{
			var contextReference = ApplyBindingsWithExceptionAndDrop();

			for (var iteration = 0; iteration < 3; iteration++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
			}

			Assert.False(contextReference.IsAlive);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference ApplyBindingsWithExceptionAndDrop()
		{
			var bindable = new MockBindable();
			for (var i = 0; i < 40; i++)
			{
				var property = BindableProperty.Create($"Property{i}", typeof(object), typeof(MockBindable), null);
				bindable.SetBinding(property, new Binding("."));
			}

			var throwFromConverter = false;
			var throwingProperty = BindableProperty.Create("Throwing", typeof(object), typeof(MockBindable), null);
			bindable.SetBinding(throwingProperty, new Binding(".",
				converter: new ThrowingConverter(() => throwFromConverter)));

			var context = new object();
			var contextReference = new WeakReference(context);
			throwFromConverter = true;

			Assert.Throws<InvalidOperationException>(() =>
				BindableObject.SetInheritedBindingContext(bindable, context));

			return contextReference;
		}

		sealed class CountingConverter : IValueConverter
		{
			readonly Action _onConvert;

			public CountingConverter(Action onConvert)
			{
				_onConvert = onConvert;
			}

			public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
			{
				_onConvert();
				return value;
			}

			public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
			{
				throw new NotSupportedException();
			}
		}

		sealed class ThrowingConverter : IValueConverter
		{
			readonly Func<bool> _shouldThrow;

			public ThrowingConverter(Func<bool> shouldThrow)
			{
				_shouldThrow = shouldThrow;
			}

			public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
			{
				if (_shouldThrow())
					throw new InvalidOperationException("Expected test exception.");

				return value;
			}

			public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
			{
				throw new NotSupportedException();
			}
		}
	}
}
