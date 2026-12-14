#nullable disable
using System.Collections.Generic;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	internal sealed class MultiCondition : Condition
	{
		readonly BindableProperty _aggregatedStateProperty;

		public MultiCondition()
		{
			_aggregatedStateProperty = BindableProperty<bool>.CreateCompatible("AggregatedState", typeof(MultiCondition), false, propertyChanged: OnAggregatedStatePropertyChanged);
			Conditions = new TriggerBase.SealedList<Condition>();
		}

		public IList<Condition> Conditions { get; }

		internal override bool GetState(BindableObject bindable)
		{
			return bindable.GetValue((BindableProperty<bool>)_aggregatedStateProperty);
		}

		internal override void OnSealed()
		{
			var conditions = (TriggerBase.SealedList<Condition>)Conditions;
			conditions.IsReadOnly = true;
			foreach (Condition condition in conditions)
				condition.ConditionChanged = OnConditionChanged;
		}

		internal override void SetUp(BindableObject bindable)
		{
			foreach (Condition condition in (TriggerBase.SealedList<Condition>)Conditions)
				condition.SetUp(bindable);
		}

		internal override void TearDown(BindableObject bindable)
		{
			foreach (Condition condition in (TriggerBase.SealedList<Condition>)Conditions)
				condition.TearDown(bindable);
		}

		void OnAggregatedStatePropertyChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			if (oldValue == newValue)
				return;

			ConditionChanged?.Invoke(bindable, oldValue, newValue);
		}

		void OnConditionChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			var oldState = bindable.GetValue((BindableProperty<bool>)_aggregatedStateProperty);
			var newState = true;
			foreach (Condition condition in (TriggerBase.SealedList<Condition>)Conditions)
			{
				if (!condition.GetState(bindable))
				{
					newState = false;
					break;
				}
			}
			if (newState != oldState)
				bindable.SetValue((BindableProperty<bool>)_aggregatedStateProperty, newState);
		}
	}
}