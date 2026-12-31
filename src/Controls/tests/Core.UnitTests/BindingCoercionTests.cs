#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class BindingCoercionTests : BaseTestFixture
	{
		public enum BindingKind
		{
			Reflection,
			TypedHandlers,
			// Binding.Create, which creates a TypedBinding at runtime.
			Generated,
			// What the binding source generator and compiled XAML bindings create for a SetBinding call.
			Slim,
			SlimWithSource,
			SlimWithConverter,
		}

		public enum TargetKind
		{
			Slider,
			Coerced,
			TypedCoerced,
		}

		public static IEnumerable<object[]> TwoWayCases()
		{
			foreach (var kind in Enum.GetValues<BindingKind>())
				foreach (var targetKind in new[] { TargetKind.Slider, TargetKind.Coerced, TargetKind.TypedCoerced })
				{
					// A slim binding only updates a BindableProperty<T>.
					if (kind < BindingKind.Slim || targetKind != TargetKind.Coerced)
						yield return new object[] { kind, targetKind };
				}
		}

		[Theory]
		[MemberData(nameof(TwoWayCases))]
		public void TwoWayWritesBackWhenCoercionLeavesTargetUnchanged(BindingKind kind, TargetKind targetKind)
		{
			var model = new Model();
			var (target, property) = CreateTarget(targetKind);
			var binding = CreateBinding(kind, model);
			if (kind != BindingKind.SlimWithSource)
				target.BindingContext = model;
			target.SetBinding(property, binding);
			var targetChanges = 0;
			target.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == property.PropertyName)
					targetChanges++;
			};

			model.UpdateAmount(5);
			Assert.Equal(1d, (double)target.GetValue(property));
			Assert.Equal(1d, model.Amount);
			Assert.Equal(new[] { 1d }, model.Writes);
			Assert.Equal(1, targetChanges);

			// A value that coercion leaves as it is isn't written back.
			model.UpdateAmount(1);
			Assert.Equal(new[] { 1d }, model.Writes);
			Assert.Equal(1, targetChanges);

			model.UpdateAmount(7);
			Assert.Equal(1d, (double)target.GetValue(property));
			Assert.Equal(1, targetChanges);
			Assert.Equal(1d, model.Amount);
			Assert.Equal(new[] { 1d, 1d }, model.Writes);
		}

		// Slider.Value doesn't validate its values.
		public static IEnumerable<object[]> ValidatingCases()
		{
			foreach (var testCase in TwoWayCases())
			{
				if ((TargetKind)testCase[1] != TargetKind.Slider)
					yield return testCase;
			}
		}

		[Theory]
		[MemberData(nameof(ValidatingCases))]
		public void TwoWayDoesNotWriteBackValueThatValidationRejects(BindingKind kind, TargetKind targetKind)
		{
			var model = new Model();
			var (target, property) = CreateTarget(targetKind);
			if (kind != BindingKind.SlimWithSource)
				target.BindingContext = model;
			target.SetBinding(property, CreateBinding(kind, model));
			model.UpdateAmount(5);
			Assert.Equal(new[] { 1d }, model.Writes);

			model.UpdateAmount(Rejected);

			Assert.Equal(1d, (double)target.GetValue(property));
			Assert.Equal(Rejected, model.Amount);
			Assert.Equal(new[] { 1d }, model.Writes);
		}

		[Theory]
		[InlineData(BindingMode.OneWay)]
		[InlineData(BindingMode.OneTime)]
		public void SourceOnlyBindingDoesNotWriteBackWhenCoercionLeavesTargetUnchanged(BindingMode mode)
		{
			var model = new Model();
			model.UpdateAmount(-5);
			var target = new CoercedTarget { BindingContext = model };
			target.SetBinding(CoercedTarget.ValueProperty, new Binding(nameof(Model.Amount), mode));

			Assert.Equal(-5d, model.Amount);
			model.UpdateAmount(-7);

			Assert.Equal(0d, (double)target.GetValue(CoercedTarget.ValueProperty));
			Assert.Equal(-7d, model.Amount);
			Assert.Empty(model.Writes);
		}

		[Theory]
		[InlineData(BindingKind.Reflection, TargetKind.Coerced, false)]
		[InlineData(BindingKind.Reflection, TargetKind.Coerced, true)]
		[InlineData(BindingKind.TypedHandlers, TargetKind.Coerced, false)]
		[InlineData(BindingKind.TypedHandlers, TargetKind.TypedCoerced, false)]
		[InlineData(BindingKind.SlimWithSource, TargetKind.TypedCoerced, false)]
		public void QueuedCoercionWritesBackOnlyToItsOriginalSource(BindingKind kind, TargetKind targetKind, bool replaceSource)
		{
			var model = new Model();
			var replacement = new Model();
			replacement.UpdateAmount(1);
			var (target, property) = CreateTarget(targetKind);
			target.BindingContext = model;
			target.SetBinding(property, CreateBinding(kind, model));
			var targetChanges = 0;
			target.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != property.PropertyName)
					return;

				if (++targetChanges == 1)
				{
					model.UpdateAmount(7);
					if (replaceSource)
						target.BindingContext = replacement;
				}
			};

			model.UpdateAmount(5);

			Assert.Equal(1, targetChanges);
			Assert.Equal(1d, (double)target.GetValue(property));
			Assert.Equal(replaceSource ? 7d : 1d, model.Amount);
			Assert.Equal(replaceSource ? new[] { 1d } : new[] { 1d, 1d }, model.Writes);
			Assert.Empty(replacement.Writes);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RejectedMinimumDateIsNotRetriedAfterTheMaximumChanges(bool queueAcceptedWrite)
		{
			var start = new DateTime(2026, 1, 1);
			var picker = new DatePicker { MaximumDate = start.AddDays(5), Date = start.AddDays(3) };
			var model = new DateModel { Minimum = start };
			picker.SetBinding(DatePicker.MinimumDateProperty, new Binding(nameof(DateModel.Minimum), BindingMode.TwoWay, source: model));
			var accepted = start.AddDays(2);
			var rejected = start.AddDays(6);
			picker.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(DatePicker.MinimumDate) && picker.MinimumDate == accepted)
				{
					if (queueAcceptedWrite)
						model.Minimum = accepted.AddHours(12);
					model.Minimum = rejected;
					picker.MaximumDate = rejected;
				}
			};

			model.Minimum = accepted;

			Assert.Equal(accepted, picker.MinimumDate);
			Assert.Equal(start.AddDays(3), picker.Date);
			Assert.Equal(rejected, model.Minimum);
		}

		[Theory]
		[InlineData(BindingKind.Slim, 5d, 1d)]
		[InlineData(BindingKind.SlimWithConverter, 5d, 1d)]
		[InlineData(BindingKind.Slim, 0.5d, 0.5d)]
		[InlineData(BindingKind.SlimWithConverter, 0.5d, 0.5d)]
		public void DeferredSourceEchoRefreshesWithoutRepeatingCoercionWriteBack(BindingKind kind, double retainedAmount, double expectedValue)
		{
			var model = new Model { RetainedAmount = retainedAmount };
			var slider = new Slider { Maximum = 1, BindingContext = model };
			slider.SetBinding(Slider.ValueProperty, CreateBinding(kind, model));

			model.UpdateAmount(5);

			Assert.Equal(expectedValue, slider.Value);
			Assert.Equal(retainedAmount, model.Amount);
			Assert.Equal(new[] { 1d }, model.Writes);
		}

		[Theory]
		[InlineData(BindingKind.Reflection)]
		[InlineData(BindingKind.TypedHandlers)]
		[InlineData(BindingKind.SlimWithSource)]
		public void DeferredRefreshDoesNotApplyAReplacementBinding(BindingKind kind)
		{
			var model = new Model();
			var replacement = new Model();
			var slider = new Slider { Maximum = 1, BindingContext = model };
			slider.SetBinding(Slider.ValueProperty, CreateBinding(kind, model));
			slider.ValueChanged += (_, _) =>
			{
				model.UpdateAmount(7);
				slider.RemoveBinding(Slider.ValueProperty);
				slider.SetBinding(Slider.ValueProperty, new Binding(nameof(Model.Amount), BindingMode.OneWayToSource, source: replacement));
			};

			model.UpdateAmount(5);

			Assert.Equal(1d, slider.Value);
			Assert.Equal(7d, model.Amount);
			Assert.Equal(new[] { 1d }, replacement.Writes);
		}

		[Theory]
		[InlineData(TargetKind.Slider)]
		[InlineData(TargetKind.Coerced)]
		public void ReentrantRoundTripWritesBackOnlyOnce(TargetKind kind)
		{
			var model = new Model();
			model.UpdateAmount(0.25);
			var (target, property) = CreateTarget(kind);
			target.BindingContext = model;
			target.SetBinding(property, CreateBinding(BindingKind.Reflection, model));
			model.Writes.Clear();
			target.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == property.PropertyName && (double)target.GetValue(property) == 0.75)
					target.SetValue(property, 0.25, SetterSpecificity.FromHandler);
			};

			model.UpdateAmount(0.75);

			Assert.Equal(0.25, (double)target.GetValue(property));
			Assert.Equal(0.25, model.Amount);
			Assert.Equal(new[] { 0.75, 0.25 }, model.Writes);
		}

		[Fact]
		public void MissingDictionaryEntryIsNotCreatedByCoercedFallback()
		{
			var model = new Dictionary<string, double>();
			var slider = new Slider { Minimum = 1, Maximum = 2, BindingContext = model };
			slider.SetBinding(Slider.ValueProperty, new Binding("[missing]", BindingMode.TwoWay) { FallbackValue = 0d });

			Assert.Equal(1d, slider.Value);
			Assert.Empty(model);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public void CoercedTargetNullValueKeepsTheSourceUnchanged(bool typed, bool converterReturnsNull)
		{
			var model = new NullableModel { Amount = converterReturnsNull ? 0d : null };
			var slider = new Slider { Minimum = 1, Maximum = 2, BindingContext = model };
			var converter = converterReturnsNull ? new NullConverter() : null;
			BindingBase binding = typed
				? new TypedBinding<NullableModel, double?>(static m => (m.Amount, true), static (m, value) => m.Amount = value, null)
					{ Mode = BindingMode.TwoWay, Converter = converter }
				: new Binding(nameof(NullableModel.Amount), BindingMode.TwoWay, converter);
			binding.TargetNullValue = 0d;
			slider.SetBinding(Slider.ValueProperty, binding);

			Assert.Equal(1d, slider.Value);
			Assert.Equal(converterReturnsNull ? 0d : (double?)null, model.Amount);
		}

		const double Rejected = 100;

		static (BindableObject, BindableProperty) CreateTarget(TargetKind kind) => kind switch
		{
			TargetKind.Slider => (new Slider { Maximum = 1 }, Slider.ValueProperty),
			TargetKind.Coerced => (new CoercedTarget(), CoercedTarget.ValueProperty),
			TargetKind.TypedCoerced => (new CoercedTarget(), CoercedTarget.TypedValueProperty),
			_ => throw new ArgumentOutOfRangeException(nameof(kind)),
		};

		static IBinding CreateBinding(BindingKind kind, Model model) => kind switch
		{
			BindingKind.Reflection => new Binding(nameof(Model.Amount), BindingMode.TwoWay),
			BindingKind.TypedHandlers => new TypedBinding<Model, double>(
				static model => (model.Amount, true),
				static (model, value) => model.Amount = value,
				new[] { Tuple.Create<Func<Model, object>, string>(static model => model, nameof(Model.Amount)) })
			{ Mode = BindingMode.TwoWay },
			BindingKind.Generated => Assert.IsType<TypedBinding<Model, double>>(Binding.Create(static (Model model) => model.Amount, BindingMode.TwoWay)),
			BindingKind.Slim => new TwoWayBindingSlim<Model, double>(static model => model.Amount, static (model, value) => model.Amount = value, 1,
				static (Model model, ref TypedBindingListeners listeners) => listeners.Listen(model, nameof(Model.Amount))),
			BindingKind.SlimWithSource => new SourcedBindingSlim(CreateBinding(BindingKind.Slim, model), model),
			BindingKind.SlimWithConverter => new ConverterBindingSlim<Model, double, double>(BindingMode.TwoWay, new PassThroughConverter(), null,
				static model => model.Amount, static (model, value) => model.Amount = value, 1,
				static (Model model, ref TypedBindingListeners listeners) => listeners.Listen(model, nameof(Model.Amount))),
			_ => throw new ArgumentOutOfRangeException(nameof(kind)),
		};

		sealed class PassThroughConverter : IValueConverter
		{
			public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value;
			public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value;
		}

		sealed class NullConverter : IValueConverter
		{
			public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
			public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value;
		}

		sealed class NullableModel
		{
			public double? Amount { get; set; }
		}

		sealed class DateModel : INotifyPropertyChanged
		{
			DateTime? _minimum;

			public DateTime? Minimum
			{
				get => _minimum;
				set
				{
					if (_minimum == value)
						return;
					_minimum = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Minimum)));
				}
			}

			public event PropertyChangedEventHandler? PropertyChanged;
		}

		sealed class CoercedTarget : BindableObject
		{
			public static readonly BindableProperty ValueProperty = BindableProperty.Create(
				"Value", typeof(double), typeof(CoercedTarget), 0d,
				validateValue: static (_, value) => (double)value != Rejected,
				coerceValue: static (_, value) => Math.Clamp((double)value, 0d, 1d));

			public static readonly BindableProperty<double> TypedValueProperty = BindableProperty<double>.Create(
				"TypedValue", typeof(CoercedTarget),
				validateValue: static (_, value) => value != Rejected,
				coerceValue: static (_, value) => Math.Clamp(value, 0d, 1d));
		}

		internal sealed class Model : INotifyPropertyChanged
		{
			double _amount;
			public List<double> Writes { get; } = new();
			public double? RetainedAmount { get; set; }

			public double Amount
			{
				get => _amount;
				set
				{
					Writes.Add(value);
					UpdateAmount(RetainedAmount ?? value);
				}
			}

			public event PropertyChangedEventHandler? PropertyChanged;

			public void UpdateAmount(double value)
			{
				_amount = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Amount)));
			}
		}
	}
}
