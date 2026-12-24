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
			Generated,
		}

		[Theory]
		[InlineData(BindingKind.Reflection, false)]
		[InlineData(BindingKind.Reflection, true)]
		[InlineData(BindingKind.TypedHandlers, false)]
		[InlineData(BindingKind.TypedHandlers, true)]
		[InlineData(BindingKind.Generated, false)]
		[InlineData(BindingKind.Generated, true)]
		public void TwoWayWritesBackWhenCoercionLeavesTargetUnchanged(BindingKind kind, bool useSlider)
		{
			var model = new Model();
			BindableObject target = useSlider ? new Slider { Maximum = 1 } : new CoercedTarget();
			var property = useSlider ? Slider.ValueProperty : CoercedTarget.ValueProperty;
			var binding = CreateBinding(kind);
			if (kind == BindingKind.Generated)
				Assert.IsType<TypedBinding<Model, double>>(binding);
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

			model.UpdateAmount(1);
			Assert.Equal(new[] { 1d }, model.Writes);
			Assert.Equal(1, targetChanges);

			model.UpdateAmount(7);
			Assert.Equal(1d, (double)target.GetValue(property));
			Assert.Equal(1, targetChanges);
			Assert.Equal(1d, model.Amount);
			Assert.Equal(new[] { 1d, 1d }, model.Writes);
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

		static BindingBase CreateBinding(BindingKind kind) => kind switch
		{
			BindingKind.Reflection => new Binding(nameof(Model.Amount), BindingMode.TwoWay),
			BindingKind.TypedHandlers => new TypedBinding<Model, double>(
				static model => (model.Amount, true),
				static (model, value) => model.Amount = value,
				new[] { Tuple.Create<Func<Model, object>, string>(static model => model, nameof(Model.Amount)) })
			{ Mode = BindingMode.TwoWay },
			BindingKind.Generated => Binding.Create(static (Model model) => model.Amount, BindingMode.TwoWay),
			_ => throw new ArgumentOutOfRangeException(nameof(kind)),
		};

		sealed class CoercedTarget : BindableObject
		{
			public static readonly BindableProperty ValueProperty = BindableProperty.Create(
				"Value", typeof(double), typeof(CoercedTarget), 0d,
				coerceValue: static (_, value) => Math.Clamp((double)value, 0d, 1d));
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
