#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using static Microsoft.Maui.Controls.Internals.TypedBindingSlimHelpers;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>
	/// A slim compiled binding with a value converter, in any mode. <see cref="OneWayBindingSlim{TSource, TProperty}"/>
	/// describes the slim bindings.
	/// </summary>
	/// <typeparam name="TSource">The type of the binding context, or of the source that a <see cref="SourcedBindingSlim"/> applies the binding to.</typeparam>
	/// <typeparam name="TValue">The type of the value of the source, which the getter returns and the setter takes.</typeparam>
	/// <typeparam name="TProperty">The type of the target property.</typeparam>
	/// <remarks>
	/// <para>
	/// The binding converts the values as a <see cref="TypedBinding{TSource, TProperty}"/> with a
	/// converter does: the converter takes the value of the source boxed, the
	/// type of the target property, the parameter and the current UI culture, and its result is converted to the type of the
	/// property as a <see cref="Binding"/> converts it, for example with a type converter from a string. A result of
	/// <see cref="Binding.DoNothing"/>, or one that can't be converted, leaves the target unchanged. Writing back, the
	/// converter takes the value of the target boxed and <typeparamref name="TValue"/>, and its result must be a
	/// <typeparamref name="TValue"/> or convert to one; otherwise the source is unchanged. A null converter passes the value
	/// on.
	/// </para>
	/// <para>
	/// The getter and setter read and write the source unboxed, and the binding writes its target unboxed. Only the
	/// converter boxes. A getter that throws for a missing key or index gives the target the default value of the property,
	/// without calling the converter. Any other exception of the getter, the converter or the setter is reported and
	/// rethrown.
	/// </para>
	/// </remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public sealed class ConverterBindingSlim<TSource, TValue, TProperty> : IBinding, TypedBindingSlimSubscriptions.IOwner
	{
		readonly IValueConverter? _converter;
		readonly object? _converterParameter;
		readonly Func<TSource, TValue>? _getter;
		readonly Action<TSource, TValue>? _setter;
		readonly TypedBindingSubscriber<TSource>? _subscriber;
		readonly BindingMode _mode;
		readonly byte _listenerCount;
		TypedBindingSlimSubscriptions? _subscriptions;

		BindableObject? _target;
		BindableObject.BindablePropertyContext<TProperty>? _context;
		SetterSpecificity _specificity;
		bool _isChecked;

		[AllowNull]
		TSource _source;
		bool _hasSource;

		// The value that the binding is writing to its target, which it doesn't write back to the source.
		[AllowNull]
		TProperty _writing;
		bool _isWriting;

		// Changes on every apply and unapply, which user code can cause while the binding reads its source.
		int _version;

		/// <summary>Creates a binding.</summary>
		/// <param name="mode">The mode of the binding: <see cref="BindingMode.OneWay"/>, <see cref="BindingMode.TwoWay"/>, <see cref="BindingMode.OneTime"/> or <see cref="BindingMode.OneWayToSource"/>.</param>
		/// <param name="converter">Converts the values between the source and the target, or <see langword="null"/> to pass them on.</param>
		/// <param name="converterParameter">The parameter that the converter takes.</param>
		/// <param name="getter">Reads the value from the binding context, and is called as is. A OneWayToSource binding doesn't take it.</param>
		/// <param name="setter">
		/// Writes the value to the binding context, or <see langword="null"/> when the path can't be written. Only a TwoWay or
		/// OneWayToSource binding takes it, and reports every write as a binding failure without it.
		/// </param>
		/// <param name="listenerCount">The number of positions that <paramref name="subscriber"/> observes, at most 255.</param>
		/// <param name="subscriber">Observes the objects of the path. Only a OneWay or TwoWay binding takes it.</param>
		public ConverterBindingSlim(BindingMode mode, IValueConverter? converter, object? converterParameter,
			Func<TSource, TValue>? getter = null, Action<TSource, TValue>? setter = null, int listenerCount = 0,
			TypedBindingSubscriber<TSource>? subscriber = null)
		{
			if (mode is not (BindingMode.OneWay or BindingMode.TwoWay or BindingMode.OneTime or BindingMode.OneWayToSource))
				throw new ArgumentOutOfRangeException(nameof(mode));
			if (mode != BindingMode.OneWayToSource)
			{
				ArgumentNullException.ThrowIfNull(getter);
				_getter = getter;
			}
			if (mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
				_setter = setter;
			if (mode is BindingMode.OneWay or BindingMode.TwoWay)
				_subscriber = subscriber;

			_mode = mode;
			_converter = converter;
			_converterParameter = converterParameter;
			_listenerCount = CheckListenerCount(listenerCount);
		}

		/// <summary>Gets the mode of the binding.</summary>
		public BindingMode Mode => _mode;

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
			var readsSource = ReadsSource(property);
			if (!TryGetSource<TSource>(context, out var source))
			{
				_source = default;
				_hasSource = false;
				if (readsSource)
				{
					// The objects of the previous binding context must not update the target.
					ClearSubscriptions(_subscriptions, this, release: false);
					WriteDefaultValue(version);
				}
				return;
			}

			_source = source;
			_hasSource = true;
			if (!readsSource)
			{
				UpdateSource(source, target, _context, version);
				return;
			}

			if (_subscriber is { } subscriber)
			{
				Walk(_subscriptions ??= new TypedBindingSlimSubscriptions(_listenerCount), subscriber, source, this);
				// User code in an event accessor applied or unapplied the binding.
				if (version != _version)
					return;
			}

			UpdateTarget(source, version);
		}

		void IBinding.Apply(bool fromTarget)
		{
			if (_target is not { } target || _context is not { } context)
				return;

			if (fromTarget || !ReadsSource(context.Property))
			{
				if (_mode is BindingMode.TwoWay or BindingMode.OneWayToSource && _hasSource && !IsWriting(context))
					UpdateSource(_source, target, context, _version);
			}
			else if (_hasSource)
			{
				UpdateTarget(_source, _version);
			}
			else
			{
				WriteDefaultValue(_version);
			}
		}

		IBinding IBinding.Clone() => new ConverterBindingSlim<TSource, TValue, TProperty>(_mode, _converter, _converterParameter, _getter, _setter, _listenerCount, _subscriber);

		void IBinding.Unapply(bool fromBindingContextChanged)
		{
			_version++;
			_source = default;
			_hasSource = false;

			// The walk of the next binding context keeps the subscriptions to the objects that it still reaches.
			if (!fromBindingContextChanged)
			{
				ClearSubscriptions(_subscriptions, this, release: true);
				_target = null;
				_context = null;
			}
		}

		void TypedBindingSlimSubscriptions.IOwner.OnSourceChanged(object? sender) => OnSourceChanged(_subscriptions, this, sender);

		void TypedBindingSlimSubscriptions.IOwner.Refresh()
		{
			if (_subscriptions is not { IsActive: true } subscriptions || _subscriber is not { } subscriber)
				return;

			var version = _version;
			var source = _source;
			if (MustWalkAgain(subscriptions, _listenerCount, source))
			{
				Walk(subscriptions, subscriber, source, this);
				if (version != _version)
					return;
			}

			UpdateTarget(source, version);
		}

		// A OneWayToSource binding, and a TwoWay binding of a read-only property, only write to the source.
		bool ReadsSource(BindableProperty property)
			=> _getter is not null && !(_mode == BindingMode.TwoWay && property.IsReadOnly);

		void UpdateTarget(TSource source, int version)
		{
			if (_getter is not { } getter || _target is not { } target || _context is not { } context || DefersRead(target, context, this))
				return;

			if (!TryRead(getter, source, target, context, out var value))
			{
				if (version == _version)
					WriteTarget(target, context, GetDefaultValue(target, context), version);
				return;
			}

			if (TypedBindingBase.TryConvertToTarget<TValue, TProperty>(_converter, _converterParameter, value, source, target, context.Property, out var converted))
				WriteTarget(target, context, converted, version, fromSource: true);
		}

		void UpdateSource(TSource source, BindableObject target, BindableObject.BindablePropertyContext<TProperty> context, int version)
		{
			if (_setter is not { } setter)
			{
				ReportReadOnlySource(source, target, context.Property);
				return;
			}

			// User code in the converter or a diagnostic handler can apply the binding to another source or unapply it.
			if (TypedBindingBase.TryConvertToSource<TProperty, TValue>(_converter, _converterParameter, context.GetValue(), source, target, context.Property, out var value)
				&& version == _version)
				Set(setter, source, value, target, context.Property);
		}

		void WriteDefaultValue(int version)
		{
			if (_target is { } target && _context is { } context)
				WriteTarget(target, context, GetDefaultValue(target, context), version);
		}

		// User code in the getter, the converter or a default value creator can apply or unapply the binding, which then holds
		// a newer value.
		void WriteTarget(BindableObject target, BindableObject.BindablePropertyContext<TProperty> context, TProperty value, int version, bool fromSource = false)
		{
			if (version != _version)
				return;

			_writing = value;
			_isWriting = true;
			TProperty original = default!;
			bool checkCoercion = fromSource && _mode == BindingMode.TwoWay && _isChecked &&
				((BindableProperty<TProperty>)context.Property).CoercesTypedValues && target.BeginCoercibleBindingWrite(context, out original);
			try
			{
				Write(target, context, value, _specificity, _isChecked);
			}
			finally
			{
				_isWriting = false;
				_writing = default;
			}

			if (checkCoercion && version == _version)
				target.EndCoercibleBindingWrite(context, this, _specificity, original, value);
		}

		// Whether the target holds the value that the binding is writing to it.
		bool IsWriting(BindableObject.BindablePropertyContext<TProperty> context)
			=> _isWriting && EqualityComparer<TProperty>.Default.Equals(context.GetValue(), _writing);
	}
}
