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
			["ReentrantSetFromPropertyChanged"] = (e, p, set, snap) =>
			{
				bool once = true;
				e.PropertyChanged += (_, a) => { if (a.PropertyName == p.PropertyName && once) { once = false; set(0.9); } };
				set(0.5); snap(); set(0.4); snap();
			},
		};

		public static IEnumerable<object[]> ScenarioNames()
		{
			foreach (var name in Scenarios.Keys)
				yield return new object[] { name };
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
		public void TypedSetMatchesObjectSet(string scenarioName)
		{
			var scenario = Scenarios[scenarioName];

			var legacy = Trace(Pair.LegacyProperty, (e, v) => e.SetValue(Pair.LegacyProperty, v), scenario);
			var typedViaObject = Trace(Pair.TypedProperty, (e, v) => e.SetValue((BindableProperty)Pair.TypedProperty, (object)v), scenario);
			var typed = Trace(Pair.TypedProperty, (e, v) => e.SetValue(Pair.TypedProperty, v), scenario);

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
