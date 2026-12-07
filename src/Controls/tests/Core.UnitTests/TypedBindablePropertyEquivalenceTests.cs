using System;
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	// Runs the same scenario through SetValue<T> (typed fast/slow paths), the object SetValue on the same typed property
	// (typed storage reached through the object pipeline) and the object SetValue on an equivalent legacy property,
	// and requires identical observable traces: values, IsSet, PropertyChanging/PropertyChanged and callbacks.
	public class TypedBindablePropertyEquivalenceTests : BaseTestFixture
	{
		class Pair : View
		{
			public readonly List<string> Log = new();

			public static readonly BindableProperty<double> TypedProperty = BindableProperty<double>.Create("Typed", typeof(Pair), 1.0,
				propertyChanging: (b, o, n) => ((Pair)b).Log.Add($"cb- {o}->{n}"),
				propertyChanged: (b, o, n) => ((Pair)b).Log.Add($"cb+ {o}->{n}"));

			public static readonly BindableProperty LegacyProperty = BindableProperty.Create("Legacy", typeof(double), typeof(Pair), 1.0,
				propertyChanging: (b, o, n) => ((Pair)b).Log.Add($"cb- {o}->{n}"),
				propertyChanged: (b, o, n) => ((Pair)b).Log.Add($"cb+ {o}->{n}"));

			public static readonly BindableProperty<double?> TypedNullableProperty = BindableProperty<double?>.Create("TypedNullable", typeof(Pair),
				propertyChanged: (b, o, n) => ((Pair)b).Log.Add($"cb+ {o?.ToString() ?? "null"}->{n?.ToString() ?? "null"}"));

			public static readonly BindableProperty LegacyNullableProperty = BindableProperty.Create("LegacyNullable", typeof(double?), typeof(Pair), null,
				propertyChanged: (b, o, n) => ((Pair)b).Log.Add($"cb+ {o?.ToString() ?? "null"}->{n?.ToString() ?? "null"}"));

			// Coercion (clamps to 0.8), validation (rejects 0.45) and a default value creator, with callbacks that read the
			// effective value while they run.
			public static readonly BindableProperty<double> TypedCoercedProperty = BindableProperty<double>.Create("TypedCoerced", typeof(Pair), 0.0,
				validateValue: (b, v) => v != 0.45,
				coerceValue: (b, v) => v > 0.8 ? 0.8 : v,
				defaultValueCreator: b => { ((Pair)b).Log.Add("create"); return 1.0; },
				propertyChanging: (b, o, n) => ((Pair)b).Log.Add($"cb- {o}->{n} now={b.GetValue(TypedCoercedProperty)}"),
				propertyChanged: (b, o, n) => ((Pair)b).Log.Add($"cb+ {o}->{n} now={b.GetValue(TypedCoercedProperty)}"));

			public static readonly BindableProperty LegacyCoercedProperty = BindableProperty.Create("LegacyCoerced", typeof(double), typeof(Pair), 0.0,
				validateValue: (b, v) => (double)v != 0.45,
				coerceValue: (b, v) => (double)v > 0.8 ? 0.8 : v,
				defaultValueCreator: b => { ((Pair)b).Log.Add("create"); return 1.0; },
				propertyChanging: (b, o, n) => ((Pair)b).Log.Add($"cb- {o}->{n} now={b.GetValue(LegacyCoercedProperty)}"),
				propertyChanged: (b, o, n) => ((Pair)b).Log.Add($"cb+ {o}->{n} now={b.GetValue(LegacyCoercedProperty)}"));

			public static readonly BindableProperty<string> TypedStringProperty = BindableProperty<string>.Create("TypedString", typeof(Pair), "a",
				propertyChanged: (b, o, n) => ((Pair)b).Log.Add($"cb+ {o ?? "null"}->{n ?? "null"}"));

			public static readonly BindableProperty LegacyStringProperty = BindableProperty.Create("LegacyString", typeof(string), typeof(Pair), "a",
				propertyChanged: (b, o, n) => ((Pair)b).Log.Add($"cb+ {o ?? "null"}->{n ?? "null"}"));

			public static readonly BindableProperty<BindingBase> TypedBindingValueProperty = BindableProperty<BindingBase>.Create("TypedBindingValue", typeof(Pair));
		}

		class Source : INotifyPropertyChanged
		{
			double _number;
			public double Number
			{
				get => _number;
				set { _number = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Number))); }
			}

			public event PropertyChangedEventHandler PropertyChanged;
		}

		delegate void Scenario(Pair element, BindableProperty property, Action<double> set, Action snapshot);

		static Setter Set(BindableProperty property, double value) => new Setter { Property = property, Value = value };

		static readonly Dictionary<string, Scenario> Scenarios = new()
		{
			["Plain"] = (e, p, set, snap) => { snap(); set(0.5); snap(); },
			["SameValueTwice"] = (e, p, set, snap) => { set(0.5); set(0.5); snap(); },
			["SetDefaultValue"] = (e, p, set, snap) => { set(1.0); snap(); },
			["ClearAfterSet"] = (e, p, set, snap) => { set(0.5); e.ClearValue(p); snap(); set(0.25); snap(); },
			["ExplicitStyle"] = (e, p, set, snap) =>
			{
				e.Style = new Style(typeof(Pair)) { Setters = { Set(p, 0.3) } };
				snap(); set(0.6); snap(); e.ClearValue(p); snap(); set(0.7); e.Style = null; snap();
			},
			["BasedOnStyle"] = (e, p, set, snap) =>
			{
				var baseStyle = new Style(typeof(Pair)) { Setters = { Set(p, 0.2) } };
				e.Style = new Style(typeof(Pair)) { BasedOn = baseStyle, Setters = { new Setter { Property = VisualElement.IsEnabledProperty, Value = false } } };
				snap(); set(0.7); snap(); e.ClearValue(p); snap();
			},
			["ImplicitStyle"] = (e, p, set, snap) =>
			{
				var parent = new ContentView();
				parent.Resources.Add(new Style(typeof(Pair)) { Setters = { Set(p, 0.35) } });
				parent.Content = e;
				snap(); set(0.65); snap(); e.ClearValue(p); snap(); set(0.45); parent.Content = null; snap();
			},
			["TriggerOutranksManual"] = (e, p, set, snap) =>
			{
				e.Triggers.Add(new Trigger(typeof(Pair)) { Property = VisualElement.IsEnabledProperty, Value = false, Setters = { Set(p, 0.1) } });
				e.IsEnabled = false; snap(); set(0.5); snap(); set(0.55); snap(); e.IsEnabled = true; snap(); set(0.6); snap();
			},
			// Four specificities at once: values below the two highest are removed and promoted again in every order.
			["StyleManualTriggerAndHandler"] = (e, p, set, snap) =>
			{
				e.Style = new Style(typeof(Pair)) { Setters = { Set(p, 0.3) } };
				e.Triggers.Add(new Trigger(typeof(Pair)) { Property = VisualElement.IsEnabledProperty, Value = false, Setters = { Set(p, 0.1) } });
				set(0.5); e.IsEnabled = false; snap();
				e.ClearValue(p); snap();
				set(0.55); e.Style = null; snap();
				e.Style = new Style(typeof(Pair)) { Setters = { Set(p, 0.35) } }; e.IsEnabled = true; snap();
				((IElementController)e).SetValueFromRenderer(p, 0.4); snap();
				e.ClearValue(p); snap(); e.Style = null; snap();
			},
			// Write back what an object read returned, as handler refreshes do: the same instance for a typed property.
			["WriteBackReadValue"] = (e, p, set, snap) =>
			{
				set(0.5); var read = e.GetValue(p); e.SetValue(p, read); snap(); e.SetValue(p, read); set(0.6); e.SetValue(p, read); snap();
				e.Style = new Style(typeof(Pair)) { Setters = { Set(p, 0.3) } }; e.ClearValue(p); read = e.GetValue(p); e.SetValue(p, read); snap();
			},
			["FromHandlerThenManual"] = (e, p, set, snap) =>
			{
				((IElementController)e).SetValueFromRenderer(p, 0.4); snap(); set(0.8); snap(); set(0.85); e.ClearValue(p); snap();
			},
			["ManualThenFromHandler"] = (e, p, set, snap) =>
			{
				set(0.8); ((IElementController)e).SetValueFromRenderer(p, 0.4); snap(); set(0.9); snap(); set(0.4); snap();
			},
			["OneWayBindingThenManual"] = (e, p, set, snap) =>
			{
				var source = new Source { Number = 0.25 };
				e.SetBinding(p, new Binding(nameof(Source.Number), source: source));
				snap(); set(0.6); snap(); source.Number = 0.75; snap(); e.RemoveBinding(p); snap();
			},
			["DynamicResourceThenManual"] = (e, p, set, snap) =>
			{
				e.Resources = new ResourceDictionary { { "k", 0.3 } };
				e.SetDynamicResource(p, "k");
				snap(); set(0.6); snap(); e.Resources["k"] = 0.1; snap(); set(0.2); snap();
			},
			["ManualThenDynamicResource"] = (e, p, set, snap) =>
			{
				set(0.6);
				e.Resources = new ResourceDictionary { { "k", 0.3 } };
				e.SetDynamicResource(p, "k");
				snap(); e.Resources["k"] = 0.1; snap(); set(0.2); snap();
			},
			["ReentrantSetFromPropertyChanging"] = (e, p, set, snap) =>
			{
				bool once = true;
				e.PropertyChanging += (_, a) => { if (a.PropertyName == p.PropertyName && once) { once = false; set(0.7); } };
				set(0.5); snap(); set(0.4); snap();
			},
			["ClearFromPropertyChanged"] = (e, p, set, snap) =>
			{
				bool once = true;
				e.PropertyChanged += (_, a) => { if (a.PropertyName == p.PropertyName && once) { once = false; e.ClearValue(p); } };
				set(0.5); snap(); set(0.3); snap();
			},
			["CoercedAndRejectedValues"] = (e, p, set, snap) =>
			{
				set(0.9); snap(); set(0.95); snap(); set(0.45); snap(); set(double.NaN); snap(); set(double.NaN); snap(); set(-0.0); snap(); set(0.0); snap();
			},
			["ReentrantSetFromPropertyChanged"] = (e, p, set, snap) =>
			{
				bool once = true;
				e.PropertyChanged += (_, a) => { if (a.PropertyName == p.PropertyName && once) { once = false; set(0.9); } };
				set(0.5); snap(); set(0.4); snap();
			},
		};

		static readonly Dictionary<string, (BindableProperty Legacy, BindableProperty<double> Typed)> Kinds = new()
		{
			["Callbacks"] = (Pair.LegacyProperty, Pair.TypedProperty),
			["CoerceValidateCreator"] = (Pair.LegacyCoercedProperty, Pair.TypedCoercedProperty),
		};

		public static IEnumerable<object[]> ScenarioNames()
		{
			foreach (var kind in Kinds.Keys)
				foreach (var name in Scenarios.Keys)
					yield return new object[] { kind, name };
		}

		static List<string> Trace(BindableProperty property, Action<Pair, double> set, Scenario scenario)
		{
			var element = new Pair();
			element.PropertyChanging += (_, a) => { if (a.PropertyName == property.PropertyName) element.Log.Add("changing"); };
			element.PropertyChanged += (_, a) => { if (a.PropertyName == property.PropertyName) element.Log.Add("changed"); };
			scenario(element, property, v => set(element, v), () => element.Log.Add($"value={element.GetValue(property)} isSet={element.IsSet(property)}"));
			return element.Log;
		}

		[Theory]
		[MemberData(nameof(ScenarioNames))]
		public void TypedSetMatchesObjectSet(string kind, string scenarioName)
		{
			var scenario = Scenarios[scenarioName];
			var (legacyProperty, typedProperty) = Kinds[kind];

			var legacy = Trace(legacyProperty, (e, v) => e.SetValue(legacyProperty, v), scenario);
			var typedViaObject = Trace(typedProperty, (e, v) => e.SetValue((BindableProperty)typedProperty, (object)v), scenario);
			var typed = Trace(typedProperty, (e, v) => e.SetValue(typedProperty, v), scenario);

			Assert.Equal(legacy, typedViaObject);
			Assert.Equal(legacy, typed);
		}

		[Fact]
		public void NullableTypedSetMatchesObjectSet()
		{
			static List<string> Run(Pair e, Action<double?> set, BindableProperty p)
			{
				void Snap() => e.Log.Add($"value={e.GetValue(p) ?? "null"} isSet={e.IsSet(p)}");
				Snap(); set(null); Snap(); set(2.0); Snap(); set(null); Snap(); e.ClearValue(p); Snap();
				return e.Log;
			}

			var legacy = new Pair();
			var typed = new Pair();
			Assert.Equal(
				Run(legacy, v => legacy.SetValue(Pair.LegacyNullableProperty, v), Pair.LegacyNullableProperty),
				Run(typed, v => typed.SetValue(Pair.TypedNullableProperty, v), Pair.TypedNullableProperty));
		}

		[Fact]
		public void NegativeZeroIsPreservedLikeLegacy()
		{
			var legacy = new Pair();
			var typed = new Pair();
			legacy.SetValue(Pair.LegacyProperty, -0.0);
			typed.SetValue(Pair.TypedProperty, -0.0);

			long expected = BitConverter.DoubleToInt64Bits((double)legacy.GetValue(Pair.LegacyProperty));
			Assert.Equal(expected, BitConverter.DoubleToInt64Bits(typed.GetValue(Pair.TypedProperty)));
			Assert.Equal(expected, BitConverter.DoubleToInt64Bits((double)typed.GetValue((BindableProperty)Pair.TypedProperty)));
		}

		[Fact]
		public void StringTypedSetMatchesObjectSet()
		{
			static List<string> Run(Pair e, Action<string> set, BindableProperty p)
			{
				e.PropertyChanged += (_, a) => { if (a.PropertyName == p.PropertyName) e.Log.Add("changed"); };
				void Snap() => e.Log.Add($"value={e.GetValue(p) ?? "null"} isSet={e.IsSet(p)}");
				var equalButDistinct = new string('b', 1);
				Snap(); set("a"); Snap(); set("b"); set(equalButDistinct); Snap(); set(null); set(null); Snap(); e.ClearValue(p); Snap();
				return e.Log;
			}

			var legacy = new Pair();
			var typed = new Pair();
			Assert.Equal(
				Run(legacy, v => legacy.SetValue(Pair.LegacyStringProperty, v), Pair.LegacyStringProperty),
				Run(typed, v => typed.SetValue(Pair.TypedStringProperty, v), Pair.TypedStringProperty));
		}

		[Fact]
		public void BindingTypedPropertyStoresTheBindingInsteadOfBindingToIt()
		{
			var element = new Pair();
			var binding = new Binding("Anything");

			element.SetValue(Pair.TypedBindingValueProperty, binding);

			Assert.Same(binding, element.GetValue(Pair.TypedBindingValueProperty));
			Assert.Same(binding, element.GetValue((BindableProperty)Pair.TypedBindingValueProperty));
		}
	}
}
