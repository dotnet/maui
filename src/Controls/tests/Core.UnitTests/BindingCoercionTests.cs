#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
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
		}

		public enum TargetKind
		{
			Slider,
			Coerced,
			TypedCoerced,
		}

		public static IEnumerable<object[]> TwoWayCases()
		{
			foreach (var kind in new[] { BindingKind.Reflection, BindingKind.TypedHandlers, BindingKind.Generated, BindingKind.Slim })
				foreach (var targetKind in new[] { TargetKind.Slider, TargetKind.Coerced, TargetKind.TypedCoerced })
				{
					// A slim binding only updates a BindableProperty<T>.
					if (kind != BindingKind.Slim || targetKind != TargetKind.Coerced)
						yield return new object[] { kind, targetKind };
				}
		}

		[Theory]
		[MemberData(nameof(TwoWayCases))]
		public void TwoWayWritesBackWhenCoercionLeavesTargetUnchanged(BindingKind kind, TargetKind targetKind)
		{
			var model = new Model();
			var (target, property) = CreateTarget(targetKind);
			var binding = CreateBinding(kind);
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
			target.BindingContext = model;
			target.SetBinding(property, CreateBinding(kind));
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
		[InlineData(false)]
		[InlineData(true)]
		public void QueuedCoercionWritesBackOnlyToItsOriginalSource(bool replaceSource)
		{
			var model = new Model();
			var replacement = new Model();
			replacement.UpdateAmount(1);
			var target = new CoercedTarget { BindingContext = model };
			target.SetBinding(CoercedTarget.ValueProperty, CreateBinding(BindingKind.Reflection));
			var targetChanges = 0;
			target.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != CoercedTarget.ValueProperty.PropertyName)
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
			Assert.Equal(1d, (double)target.GetValue(CoercedTarget.ValueProperty));
			Assert.Equal(replaceSource ? 7d : 1d, model.Amount);
			Assert.Equal(replaceSource ? new[] { 1d } : new[] { 1d, 1d }, model.Writes);
			Assert.Empty(replacement.Writes);
		}

		const double Rejected = 100;

		static (BindableObject, BindableProperty) CreateTarget(TargetKind kind) => kind switch
		{
			TargetKind.Slider => (new Slider { Maximum = 1 }, Slider.ValueProperty),
			TargetKind.Coerced => (new CoercedTarget(), CoercedTarget.ValueProperty),
			TargetKind.TypedCoerced => (new CoercedTarget(), CoercedTarget.TypedValueProperty),
			_ => throw new ArgumentOutOfRangeException(nameof(kind)),
		};

		static IBinding CreateBinding(BindingKind kind) => kind switch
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
			_ => throw new ArgumentOutOfRangeException(nameof(kind)),
		};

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

			public double Amount
			{
				get => _amount;
				set
				{
					Writes.Add(value);
					UpdateAmount(value);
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
