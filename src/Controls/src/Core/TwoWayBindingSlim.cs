#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using static Microsoft.Maui.Controls.Internals.TypedBindingSlimHelpers;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>
	/// A slim compiled binding that updates its target when its source changes, and its source when its target changes.
	/// <see cref="OneWayBindingSlim{TSource, TProperty}"/> describes the slim bindings.
	/// </summary>
	/// <typeparam name="TSource">The type of the binding context, or of the source that a <see cref="SourcedBindingSlim"/> applies the binding to.</typeparam>
	/// <typeparam name="TProperty">The type of the target property.</typeparam>
	/// <remarks>
	/// The binding doesn't write back to the source the value that it is writing to the target. Assigned to a read-only
	/// property, it only writes to its source, as a <see cref="BindingBase"/> does.
	/// </remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public sealed class TwoWayBindingSlim<TSource, TProperty> : IBinding, TypedBindingSlimSubscriptions.IOwner
	{
		readonly Func<TSource, TProperty> _getter;
		readonly Action<TSource, TProperty>? _setter;
		readonly TypedBindingSubscriber<TSource>? _subscriber;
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
		/// <param name="getter">Reads the value from the binding context, and is called as is.</param>
		/// <param name="setter">
		/// Writes the value to the binding context, or <see langword="null"/> when the path can't be written. Without it, the
		/// binding reports every write as a binding failure, as a <see cref="TypedBinding{TSource, TProperty}"/> with
		/// <see cref="TypedBinding{TSource, TProperty}.ReadOnlySetter"/> does.
		/// </param>
		/// <param name="listenerCount">The number of positions that <paramref name="subscriber"/> observes, at most 255.</param>
		/// <param name="subscriber">Observes the objects of the path, or <see langword="null"/> for a binding that doesn't observe them.</param>
		public TwoWayBindingSlim(Func<TSource, TProperty> getter, Action<TSource, TProperty>? setter,
			int listenerCount, TypedBindingSubscriber<TSource>? subscriber)
		{
			ArgumentNullException.ThrowIfNull(getter);
			_getter = getter;
			_setter = setter;
			_listenerCount = CheckListenerCount(listenerCount);
			_subscriber = subscriber;
		}

		/// <summary>Gets <see cref="BindingMode.TwoWay"/>.</summary>
		public BindingMode Mode => BindingMode.TwoWay;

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
			if (!TryGetSource<TSource>(context, out var source))
			{
				_source = default;
				_hasSource = false;
				if (!property.IsReadOnly)
				{
					// The objects of the previous binding context must not update the target.
					ClearSubscriptions(_subscriptions, this, release: false);
					WriteDefaultValue(version);
				}
				return;
			}

			_source = source;
			_hasSource = true;
			if (property.IsReadOnly)
			{
				UpdateSource(_setter, source, target, _context);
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

			if (fromTarget || context.Property.IsReadOnly)
			{
				if (_hasSource && !IsWriting(context))
					UpdateSource(_setter, _source, target, context);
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

		IBinding IBinding.Clone() => new TwoWayBindingSlim<TSource, TProperty>(_getter, _setter, _listenerCount, _subscriber);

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

		void UpdateTarget(TSource source, int version)
		{
			if (_target is not { } target || _context is not { } context || DefersRead(target, context, this))
				return;

			if (TryRead(_getter, source, target, context, out var value))
				WriteTarget(target, context, value, version, fromSource: true);
			else if (version == _version)
				WriteTarget(target, context, GetDefaultValue(target, context), version);
		}

		void WriteDefaultValue(int version)
		{
			if (_target is { } target && _context is { } context)
				WriteTarget(target, context, GetDefaultValue(target, context), version);
		}

		// User code in the getter or a default value creator can apply or unapply the binding, which then holds a newer value.
		void WriteTarget(BindableObject target, BindableObject.BindablePropertyContext<TProperty> context, TProperty value, int version, bool fromSource = false)
		{
			if (version != _version)
				return;

			_writing = value;
			_isWriting = true;
			TProperty original = default!;
			bool checkCoercion = fromSource && _isChecked && ((BindableProperty<TProperty>)context.Property).CoercesTypedValues && target.BeginCoercibleBindingWrite(context, out original);
			try
			{
				Write(target, context, value, _specificity, _isChecked);
			}
			finally
			{
				_isWriting = false;
				_writing = default;
			}

			// User code in a coercion callback can apply or unapply the binding.
			if (checkCoercion && version == _version)
				target.EndCoercibleBindingWrite(context, this, _specificity, original, value);
		}

		// Whether the target holds the value that the binding is writing to it.
		bool IsWriting(BindableObject.BindablePropertyContext<TProperty> context)
			=> _isWriting && EqualityComparer<TProperty>.Default.Equals(context.GetValue(), _writing);
	}
}
