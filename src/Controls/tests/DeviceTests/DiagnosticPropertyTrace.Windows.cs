#nullable enable
using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Microsoft.UI.Xaml;

namespace Microsoft.Maui.DeviceTests
{
	// DIAGNOSTIC ONLY (draft PR): records who writes a dependency property.
	sealed class DiagnosticPropertyTrace : IDisposable
	{
		readonly DependencyObject _target;
		readonly DependencyProperty _property;
		readonly long _token;
		readonly StringBuilder _log = new();
		int _step;

		public DiagnosticPropertyTrace(DependencyObject target, DependencyProperty property)
		{
			_target = target;
			_property = property;
			_token = target.RegisterPropertyChangedCallback(property, (_, _) => Record("changed"));
		}

		public void Mark(string label) => _log.Append(" | MARK ").Append(label).Append(": ").Append(Describe());

		void Record(string what)
		{
			var frames = new StackTrace(2, false).GetFrames()
				.Select(f => f.GetMethod())
				.Select(m => (Name: m?.DeclaringType?.FullName ?? string.Empty, Text: m is null ? string.Empty : (m.DeclaringType?.Name + "." + m.Name)))
				.Where(m => m.Name.StartsWith("Microsoft.Maui", StringComparison.Ordinal) &&
					m.Name.IndexOf("DeviceTests", StringComparison.Ordinal) < 0)
				.Take(6)
				.Select(m => m.Text);
			_log.Append(" | #").Append(++_step).Append(' ').Append(what).Append(' ').Append(Describe())
				.Append(" by ").Append(string.Join(" < ", frames));
		}

		string Describe()
		{
			var binding = (_target as FrameworkElement)?.GetBindingExpression(_property);
			var local = _target.ReadLocalValue(_property);
			return $"binding={(binding is null ? "none" : "yes")} local={(local == DependencyProperty.UnsetValue ? "unset" : local?.GetType().Name)}";
		}

		public override string ToString() => _log.ToString();

		public void Dispose() => _target.UnregisterPropertyChangedCallback(_property, _token);
	}
}
