using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace MauiApp1;

// Unlike the default double converter, this property accepts "score:N".
// No converter is registered globally or on the property's type.
public sealed class SignalLabel : Label
{
    public static readonly BindableProperty SignalProperty = BindableProperty.Create(
        nameof(Signal), typeof(double), typeof(SignalLabel), 0d,
        propertyChanged: (b, _, v) => ((SignalLabel)b).Text = $"Signal {v}");

    [TypeConverter(typeof(SignalConverter))]
    public double Signal
    {
        get => (double)GetValue(SignalProperty);
        set => SetValue(SignalProperty, value);
    }
}

public sealed class SignalConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) => sourceType == typeof(string);
    public override object ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is string s && s.StartsWith("score:", StringComparison.Ordinal))
            return double.Parse(s[6..], CultureInfo.InvariantCulture);
        throw new FormatException($"Expected score:N, received {value}");
    }
}

public sealed class Probe
{
    public int Passed { get; private set; }
    public int Failed { get; private set; }
    public List<string> Failures { get; } = new();
    public void Equal<T>(string name, T expected, T actual)
    {
        bool ok = EqualityComparer<T>.Default.Equals(expected, actual);
        Record(name, ok, $"{expected}", $"{actual}");
    }
    public void Near(string name, double expected, double actual, double epsilon = .05) =>
        Record(name, double.IsFinite(actual) && Math.Abs(expected - actual) <= epsilon, $"{expected} ± {epsilon}", $"{actual}");
    public void True(string name, bool value) => Equal(name, true, value);
    public void Record(string name, bool ok, string expected, string actual)
    {
        if (ok) Passed++; else { Failed++; Failures.Add($"{name}: expected {expected}; actual {actual}"); }
        Write(new() { ["kind"]="check", ["name"]=name, ["ok"]=ok.ToString(), ["expected"]=expected, ["actual"]=actual });
    }
    public static void Event(string name, string value) =>
        Write(new() { ["kind"]="event", ["name"]=name, ["value"]=value });
    public static void Write(Dictionary<string, string> value) =>
        Android.Util.Log.Info("FEATUREMATRIX", JsonSerializer.Serialize(value, LogJsonContext.Default.DictionaryStringString));
}

// AOT-safe serialization: no reflection serializer is enabled.
[System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, string>))]
internal partial class LogJsonContext : System.Text.Json.Serialization.JsonSerializerContext { }
