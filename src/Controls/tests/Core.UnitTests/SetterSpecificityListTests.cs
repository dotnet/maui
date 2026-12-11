using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class SetterSpecificityListTests
	{
		[Fact]
		public void NoValues()
		{
			var list = new SetterSpecificityList<object>();

			var pair = list.GetSpecificityAndValue();
			Assert.Null(pair.Value);
			Assert.Equal(default, pair.Key);
		}

		[Fact]
		public void OverridesValueWithSameSpecificity()
		{
			var list = new SetterSpecificityList<object>();
			list.SetValue(SetterSpecificity.ManualValueSetter, "initial");

			list.SetValue(SetterSpecificity.ManualValueSetter, "new");
			Assert.Equal(1, list.Count);

			var pair = list.GetSpecificityAndValue();
			Assert.Equal("new", pair.Value);
			Assert.Equal(SetterSpecificity.ManualValueSetter, pair.Key);
		}

		[Fact]
		public async Task RemovingValueDoesNotLeak()
		{
			var list = new SetterSpecificityList<object>();
			list.SetValue(SetterSpecificity.DefaultValue, nameof(SetterSpecificity.DefaultValue));
			list.SetValue(SetterSpecificity.FromHandler, nameof(SetterSpecificity.FromHandler));
			var weakReference = SetNewValue(ref list, SetterSpecificity.FromBinding);

			Assert.Equal(3, list.Count);
			list.Remove(SetterSpecificity.FromBinding);
			Assert.Equal(2, list.Count);

			Assert.False(await weakReference.WaitForCollect());
			GC.KeepAlive(list);
		}

		[Fact]
		public async Task RemovingLastValueDoesNotLeak()
		{
			var list = new SetterSpecificityList<object>();
			var weakReference = SetNewValue(ref list, SetterSpecificity.ManualValueSetter);

			Assert.Equal(1, list.Count);
			list.Remove(SetterSpecificity.ManualValueSetter);
			Assert.Equal(0, list.Count);

			Assert.False(await weakReference.WaitForCollect());
			GC.KeepAlive(list);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference SetNewValue(ref SetterSpecificityList<object> list, SetterSpecificity specificity)
		{
			var o = new object();
			list.SetValue(specificity, o);
			return new WeakReference(o);
		}

		[Fact]
		public void GetValueForSpecificity()
		{
			var list = new SetterSpecificityList<object>();
			list.SetValue(SetterSpecificity.DefaultValue, nameof(SetterSpecificity.DefaultValue));
			list.SetValue(SetterSpecificity.ManualValueSetter, nameof(SetterSpecificity.ManualValueSetter));

			var foundValue = list.GetValue(SetterSpecificity.DefaultValue);
			Assert.Equal(nameof(SetterSpecificity.DefaultValue), foundValue);
		}

		[Fact]
		public void NullWhenNoValuesMatchSpecificity()
		{
			var list = new SetterSpecificityList<object>();
			list.SetValue(SetterSpecificity.DefaultValue, nameof(SetterSpecificity.DefaultValue));
			list.SetValue(SetterSpecificity.ManualValueSetter, nameof(SetterSpecificity.ManualValueSetter));

			var foundValue = list.GetValue(SetterSpecificity.FromHandler);
			Assert.Null(foundValue);
		}

		[Fact]
		public void OneValue()
		{
			var list = new SetterSpecificityList<object>();
			list.SetValue(SetterSpecificity.ManualValueSetter, nameof(SetterSpecificity.ManualValueSetter));

			var pair = list.GetSpecificityAndValue();
			Assert.Equal(nameof(SetterSpecificity.ManualValueSetter), pair.Value);
			Assert.Equal(SetterSpecificity.ManualValueSetter, pair.Key);

			// Add a "default" value
			list.SetValue(SetterSpecificity.DefaultValue, nameof(SetterSpecificity.DefaultValue));
			pair = list.GetSpecificityAndValue();
			Assert.Equal(nameof(SetterSpecificity.ManualValueSetter), pair.Value);
			Assert.Equal(SetterSpecificity.ManualValueSetter, pair.Key);
			Assert.Equal(nameof(SetterSpecificity.ManualValueSetter), list.GetValue());
			Assert.Equal(SetterSpecificity.ManualValueSetter, list.GetSpecificity());
		}

		[Fact]
		public void TwoValues()
		{
			var list = new SetterSpecificityList<object>();
			list.SetValue(SetterSpecificity.DefaultValue, nameof(SetterSpecificity.DefaultValue));
			list.SetValue(SetterSpecificity.ManualValueSetter, nameof(SetterSpecificity.ManualValueSetter));

			var pair = list.GetSpecificityAndValue();
			Assert.Equal(nameof(SetterSpecificity.ManualValueSetter), pair.Value);
			Assert.Equal(SetterSpecificity.ManualValueSetter, pair.Key);

			// Remove a value
			list.Remove(SetterSpecificity.ManualValueSetter);
			pair = list.GetSpecificityAndValue();
			Assert.Equal(nameof(SetterSpecificity.DefaultValue), pair.Value);
			Assert.Equal(SetterSpecificity.DefaultValue, pair.Key);
			Assert.Equal(nameof(SetterSpecificity.DefaultValue), list.GetValue());
			Assert.Equal(SetterSpecificity.DefaultValue, list.GetSpecificity());
		}

		[Fact]
		public void ThreeValues()
		{
			var list = new SetterSpecificityList<object>();
			list.SetValue(SetterSpecificity.DefaultValue, nameof(SetterSpecificity.DefaultValue));
			list.SetValue(SetterSpecificity.FromBinding, nameof(SetterSpecificity.FromBinding));
			list.SetValue(SetterSpecificity.ManualValueSetter, nameof(SetterSpecificity.ManualValueSetter));

			var pair = list.GetSpecificityAndValue();
			Assert.Equal(nameof(SetterSpecificity.ManualValueSetter), pair.Value);
			Assert.Equal(SetterSpecificity.ManualValueSetter, pair.Key);

			// Remove a value
			list.Remove(SetterSpecificity.ManualValueSetter);
			pair = list.GetSpecificityAndValue();
			Assert.Equal(nameof(SetterSpecificity.FromBinding), pair.Value);
			Assert.Equal(SetterSpecificity.FromBinding, pair.Key);
			Assert.Equal(nameof(SetterSpecificity.FromBinding), list.GetValue());
			Assert.Equal(SetterSpecificity.FromBinding, list.GetSpecificity());
		}

		[Fact]
		public void ManyValues()
		{
			var list = new SetterSpecificityList<object>();
			list.SetValue(SetterSpecificity.DefaultValue, nameof(SetterSpecificity.DefaultValue));
			list.SetValue(SetterSpecificity.FromBinding, nameof(SetterSpecificity.FromBinding));
			list.SetValue(SetterSpecificity.DynamicResourceSetter, nameof(SetterSpecificity.DynamicResourceSetter));
			list.SetValue(SetterSpecificity.ManualValueSetter, nameof(SetterSpecificity.ManualValueSetter));
			list.SetValue(SetterSpecificity.Trigger, nameof(SetterSpecificity.Trigger));

			var pair = list.GetSpecificityAndValue();
			Assert.Equal(nameof(SetterSpecificity.Trigger), pair.Value);
			Assert.Equal(SetterSpecificity.Trigger, pair.Key);

			// Remove a value
			list.Remove(SetterSpecificity.ManualValueSetter);
			pair = list.GetSpecificityAndValue();
			Assert.Equal(nameof(SetterSpecificity.Trigger), pair.Value);
			Assert.Equal(SetterSpecificity.Trigger, pair.Key);
			Assert.Equal(nameof(SetterSpecificity.Trigger), list.GetValue());
			Assert.Equal(SetterSpecificity.Trigger, list.GetSpecificity());
		}

		[Fact]
		public void GetClearedValue()
		{
			var list = new SetterSpecificityList<object>();
			list.SetValue(SetterSpecificity.DefaultValue, nameof(SetterSpecificity.DefaultValue));
			Assert.Equal(default, list.GetClearedValue());
			Assert.Equal(default, list.GetClearedSpecificity());
			list.SetValue(SetterSpecificity.ManualValueSetter, nameof(SetterSpecificity.ManualValueSetter));
			Assert.Equal(nameof(SetterSpecificity.DefaultValue), list.GetClearedValue());
			Assert.Equal(SetterSpecificity.DefaultValue, list.GetClearedSpecificity());
		}

		[Fact]
		public void GetClearedValueForSpecificity()
		{
			var list = new SetterSpecificityList<object>();
			list.SetValue(SetterSpecificity.DefaultValue, nameof(SetterSpecificity.DefaultValue));
			Assert.Equal(default, list.GetClearedValue(SetterSpecificity.DefaultValue));
			list.SetValue(SetterSpecificity.ManualValueSetter, nameof(SetterSpecificity.ManualValueSetter));
			Assert.Equal(nameof(SetterSpecificity.DefaultValue), list.GetClearedValue(SetterSpecificity.ManualValueSetter));
			Assert.Equal(nameof(SetterSpecificity.ManualValueSetter), list.GetClearedValue(SetterSpecificity.FromHandler));
		}
	}
}
