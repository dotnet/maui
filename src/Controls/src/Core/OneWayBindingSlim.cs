#nullable enable
using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using static Microsoft.Maui.Controls.Internals.TypedBindingSlimHelpers;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>A slim compiled binding that updates its target when its source changes.</summary>
	/// <typeparam name="TSource">The type of the binding context, or of the source that a <see cref="SourcedBindingSlim"/> applies the binding to.</typeparam>
	/// <typeparam name="TProperty">The type of the target property.</typeparam>
	/// <remarks>
	/// <para>
	/// The slim bindings are compiled bindings to a <see cref="BindableProperty{T}"/> of their value type, without converters,
	/// string formats, fallback or target-null values. The source generators create them for compiled bindings that need
	/// nothing else, in the mode that the binding realizes for its property. Each mode has its own sealed class, which holds
	/// only what the mode needs: <see cref="OneTimeBindingSlim{TSource, TProperty}"/>, this class,
	/// <see cref="TwoWayBindingSlim{TSource, TProperty}"/> and <see cref="OneWayToSourceBindingSlim{TSource, TProperty}"/>.
	/// </para>
	/// <para>
	/// Values are read and written unboxed. The storage of the property and how values are written to it are fixed when the
	/// binding is attached to its target, and the binding context is type-checked once when it changes.
	/// </para>
	/// <para>
	/// The getter is called as is, so it handles null objects of its path itself, for example with conditional accesses. A
	/// binding context that isn't a <typeparamref name="TSource"/>, or a getter that throws for a missing key or index, gives
	/// the target the default value of the property. Any other exception of the getter is reported and rethrown.
	/// </para>
	/// <para>The subscriber observes every object of the path, so replacing an intermediate object updates the target.</para>
	/// <para>
	/// A binding reads the binding context of its target. A <see cref="SourcedBindingSlim"/> applies it to an explicit source
	/// instead, such as a referenced element or a <see cref="RelativeBindingSource"/>.
	/// </para>
	/// </remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public sealed class OneWayBindingSlim<TSource, TProperty> : IBinding, TypedBindingSlimSubscriptions.IOwner
	{
		readonly Func<TSource, TProperty> _getter;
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

		// Changes on every apply and unapply, which user code can cause while the binding reads its source.
		int _version;

		/// <summary>Creates a binding.</summary>
		/// <param name="getter">Reads the value from the binding context, and is called as is.</param>
		/// <param name="listenerCount">The number of positions that <paramref name="subscriber"/> observes, at most 255.</param>
		/// <param name="subscriber">Observes the objects of the path, or <see langword="null"/> for a binding that doesn't observe them.</param>
		public OneWayBindingSlim(Func<TSource, TProperty> getter, int listenerCount, TypedBindingSubscriber<TSource>? subscriber)
		{
			ArgumentNullException.ThrowIfNull(getter);
			_getter = getter;
			_listenerCount = CheckListenerCount(listenerCount);
			_subscriber = subscriber;
		}

		/// <summary>Gets <see cref="BindingMode.OneWay"/>.</summary>
		public BindingMode Mode => BindingMode.OneWay;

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
				// The objects of the previous binding context must not update the target.
				ClearSubscriptions(_subscriptions, this, release: false);
				WriteDefaultValue(version);
				return;
			}

			_source = source;
			_hasSource = true;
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

			// The walk of the next binding context keeps the subscriptions to the objects that it still reaches.
			if (!fromBindingContextChanged)
			{
				ClearSubscriptions(_subscriptions, this, release: true);
				_target = null;
				_context = null;
			}
		}

		IBinding IBinding.Clone() => new OneWayBindingSlim<TSource, TProperty>(_getter, _listenerCount, _subscriber);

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
