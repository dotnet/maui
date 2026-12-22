#nullable enable
using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using static Microsoft.Maui.Controls.Internals.TypedBindingSlimHelpers;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>
	/// A slim compiled binding that updates its source when it is applied and when its target changes, without reading or
	/// observing the source. <see cref="OneWayBindingSlim{TSource, TProperty}"/> describes the slim bindings.
	/// </summary>
	/// <typeparam name="TSource">The type of the binding context, or of the source that a <see cref="SourcedBindingSlim"/> applies the binding to.</typeparam>
	/// <typeparam name="TProperty">The type of the target property.</typeparam>
	/// <remarks>It never writes its target, so it has no specificity, and nothing that it calls applies it again.</remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public sealed class OneWayToSourceBindingSlim<TSource, TProperty> : IBinding
	{
		readonly Action<TSource, TProperty>? _setter;

		BindableObject? _target;
		BindableObject.BindablePropertyContext<TProperty>? _context;

		[AllowNull]
		TSource _source;
		bool _hasSource;

		/// <summary>Creates a binding.</summary>
		/// <param name="setter">
		/// Writes the value to the binding context, or <see langword="null"/> when the path can't be written. Without it, the
		/// binding reports every write as a binding failure.
		/// </param>
		public OneWayToSourceBindingSlim(Action<TSource, TProperty>? setter)
		{
			_setter = setter;
		}

		/// <summary>Gets <see cref="BindingMode.OneWayToSource"/>.</summary>
		public BindingMode Mode => BindingMode.OneWayToSource;

		void IBinding.Apply(object? context, BindableObject target, BindableProperty property, bool fromBindingContextChanged, SetterSpecificity specificity)
		{
			if (!IsAttachedTo(_target, _context, target, property))
			{
				_context = Attach<TProperty>(_target, target, property);
				_target = target;
			}

			if (TryGetSource<TSource>(context, out var source))
			{
				_source = source;
				_hasSource = true;
				UpdateSource(_setter, source, target, _context);
			}
			else
			{
				_source = default;
				_hasSource = false;
			}
		}

		void IBinding.Apply(bool fromTarget)
		{
			if (_hasSource && _target is { } target && _context is { } context)
				UpdateSource(_setter, _source, target, context);
		}

		void IBinding.Unapply(bool fromBindingContextChanged)
		{
			_source = default;
			_hasSource = false;
			if (!fromBindingContextChanged)
			{
				_target = null;
				_context = null;
			}
		}

		IBinding IBinding.Clone() => new OneWayToSourceBindingSlim<TSource, TProperty>(_setter);
	}
}
