#nullable enable
using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using static Microsoft.Maui.Controls.Internals.TypedBindingSlimHelpers;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>
	/// A slim compiled binding that updates its target when it is applied and when the binding context changes, without
	/// observing the source. <see cref="OneWayBindingSlim{TSource, TProperty}"/> describes the slim bindings.
	/// </summary>
	/// <typeparam name="TSource">The type of the binding context, or of the source that a <see cref="SourcedBindingSlim"/> applies the binding to.</typeparam>
	/// <typeparam name="TProperty">The type of the target property.</typeparam>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public sealed class OneTimeBindingSlim<TSource, TProperty> : IBinding
	{
		readonly Func<TSource, TProperty> _getter;

		BindableObject? _target;
		BindableObject.BindablePropertyContext<TProperty>? _context;
		SetterSpecificity _specificity;
		bool _isChecked;

		[AllowNull]
		TSource _source;
		bool _hasSource;

		// Changes on every apply and unapply, which user code can cause while the binding reads its source.
		int _version;

		/// <summary>Creates a binding.</summary>
		/// <param name="getter">Reads the value from the binding context, and is called as is.</param>
		public OneTimeBindingSlim(Func<TSource, TProperty> getter)
		{
			ArgumentNullException.ThrowIfNull(getter);
			_getter = getter;
		}

		/// <summary>Gets <see cref="BindingMode.OneTime"/>.</summary>
		public BindingMode Mode => BindingMode.OneTime;

		void IBinding.Apply(object? context, BindableObject target, BindableProperty property, bool fromBindingContextChanged, SetterSpecificity specificity)
		{
			if (!IsAttachedTo(_target, _context, target, property))
			{
				_context = Attach<TProperty>(_target, target, property);
				_target = target;
				_isChecked = IsChecked(_context);
			}

			_specificity = specificity;
			var version = ++_version;
			if (TryGetSource<TSource>(context, out var source))
			{
				_source = source;
				_hasSource = true;
				UpdateTarget(source, version);
			}
			else
			{
				_source = default;
				_hasSource = false;
				WriteDefaultValue(version);
			}
		}

		void IBinding.Apply(bool fromTarget)
		{
			if (fromTarget)
				return;

			if (_hasSource)
				UpdateTarget(_source, _version);
			else
				WriteDefaultValue(_version);
		}

		void IBinding.Unapply(bool fromBindingContextChanged)
		{
			_version++;
			_source = default;
			_hasSource = false;
			if (!fromBindingContextChanged)
			{
				_target = null;
				_context = null;
			}
		}

		IBinding IBinding.Clone() => new OneTimeBindingSlim<TSource, TProperty>(_getter);

		void UpdateTarget(TSource source, int version)
		{
			if (_target is not { } target || _context is not { } context || DefersRead(target, context, this))
				return;

			if (TryRead(_getter, source, target, context, out var value))
				WriteTarget(target, context, value, version);
			else if (version == _version)
				WriteTarget(target, context, GetDefaultValue(target, context), version);
		}

		void WriteDefaultValue(int version)
		{
			if (_target is { } target && _context is { } context)
				WriteTarget(target, context, GetDefaultValue(target, context), version);
		}

		// User code in the getter or a default value creator can apply or unapply the binding, which then holds a newer value.
		void WriteTarget(BindableObject target, BindableObject.BindablePropertyContext<TProperty> context, TProperty value, int version)
		{
			if (version == _version)
				Write(target, context, value, _specificity, _isChecked);
		}
	}
}
