#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>A slim compiled binding that reads an explicit source instead of the binding context of its target.</summary>
	/// <remarks>
	/// <para>
	/// It applies a slim binding, such as <see cref="OneWayBindingSlim{TSource, TProperty}"/>, to its source rather than to the
	/// binding context, as a <see cref="Binding"/> with a <see cref="Binding.Source"/> does. The slim binding reads,
	/// observes and writes the source as it does a binding context. Changes of the binding context don't apply it again.
	/// </para>
	/// <para>
	/// A <see cref="RelativeBindingSource"/> is resolved from the target when the binding is applied: the target itself, its
	/// templated parent, or an ancestor or the binding context of an ancestor, which the binding follows when the ancestry
	/// of the target changes.
	/// </para>
	/// <para>
	/// The binding context of a target doesn't need this class, so a slim binding of the binding context doesn't pay for
	/// explicit sources. The source generators assign the slim binding itself when a source is null at run time, which a
	/// <see cref="Binding"/> also reads as the binding context.
	/// </para>
	/// </remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public sealed class SourcedBindingSlim : IBinding
	{
		readonly IBinding _binding;
		readonly object _source;

		// The target while the binding is applied.
		BindableObject? _target;
		BindableProperty? _property;
		SetterSpecificity _specificity;

		// A relative source's resolved source, and the ancestors that can change it.
		object? _resolvedSource;
		RelativeSourceAncestryChain? _ancestryChain;

		// Changes when the binding is unapplied or resolves its relative source again, which supersedes a pending resolution.
		int _version;

		/// <summary>Creates a binding that applies <paramref name="binding"/> to <paramref name="source"/>.</summary>
		/// <param name="binding">
		/// A slim binding, such as <see cref="OneWayBindingSlim{TSource, TProperty}"/>, whose source type is the type of
		/// <paramref name="source"/>, or of the source that a <see cref="RelativeBindingSource"/> resolves to.
		/// </param>
		/// <param name="source">The source object, or a <see cref="RelativeBindingSource"/> that the target resolves.</param>
		/// <exception cref="ArgumentException"><paramref name="binding"/> isn't a slim binding without a source.</exception>
		public SourcedBindingSlim(IBinding binding, object source)
		{
			ArgumentNullException.ThrowIfNull(binding);
			ArgumentNullException.ThrowIfNull(source);
			if (binding is BindingBase or SourcedBindingSlim)
				throw new ArgumentException($"{nameof(SourcedBindingSlim)} only applies a slim binding without a source.", nameof(binding));

			_binding = binding;
			_source = source;
		}

		/// <summary>Gets the mode of the slim binding.</summary>
		public BindingMode Mode => _binding.Mode;

		// Whether the target resolves the source, which a behavior does again when it is attached or detached.
		internal bool HasRelativeSource => _source is RelativeBindingSource;

		internal IBinding Binding => _binding;

		internal object Source => _source;

		void IBinding.Apply(object? context, BindableObject target, BindableProperty property, bool fromBindingContextChanged, SetterSpecificity specificity)
		{
			// The source doesn't depend on the binding context.
			if (fromBindingContextChanged && _target is not null)
				return;

			_target = target;
			_property = property;
			_specificity = specificity;
			if (_source is RelativeBindingSource relativeSource)
				Resolve(relativeSource, target, property);
			else
				_binding.Apply(_source, target, property, false, specificity);
		}

		void IBinding.Apply(bool fromTarget) => _binding.Apply(fromTarget);

		void IBinding.Unapply(bool fromBindingContextChanged)
		{
			if (fromBindingContextChanged && _target is not null)
				return;

			_version++;
			// The handlers on the ancestors would otherwise outlive the binding.
			_ancestryChain?.Clear();
			_resolvedSource = null;
			_target = null;
			_property = null;
			_binding.Unapply(fromBindingContextChanged);
		}

		IBinding IBinding.Clone() => new SourcedBindingSlim(_binding.Clone(), _source);

		// A behavior isn't in the element tree: Self is the behavior, and the other modes resolve from the element that it is
		// attached to, or to null until it is attached to exactly one element.
		void Resolve(RelativeBindingSource relativeSource, BindableObject target, BindableProperty property)
		{
			var version = ++_version;
			var relativeSourceTarget = target as Element;
			if (relativeSourceTarget is null && target is Behavior behavior)
			{
				relativeSourceTarget = behavior.AssociatedElement;
				if (relativeSource.Mode == RelativeBindingSourceMode.Self || relativeSourceTarget is null)
				{
					ApplyToResolvedSource(relativeSource.Mode == RelativeBindingSourceMode.Self ? behavior : null, version);
					return;
				}
			}

			if (relativeSourceTarget is null)
				throw new InvalidOperationException($"Cannot apply relative binding to {target.GetType().FullName} because it is neither an Element nor a Behavior. Use Source={{x:Reference}} or set its BindingContext explicitly.");

			Task? pending;
			try
			{
				pending = relativeSource.Apply(this, relativeSourceTarget, target, version);
			}
			catch (Exception ex)
			{
				RelativeBindingSource.ReportFailure(ex, null, relativeSource, target, property);
				return;
			}

			if (pending is not null)
				RelativeBindingSource.ReportFailure(pending, null, relativeSource, target, property);
		}

		internal void ApplyToResolvedSource(object? source, int version)
		{
			if (version != _version || _target is not { } target || _property is not { } property)
				return;

			_resolvedSource = source;
			_binding.Apply(source, target, property, false, _specificity);
		}

		internal void SubscribeToAncestryChanges(List<Element> chain, bool includeBindingContext, bool rootIsSource, int version)
		{
			if (version != _version)
				return;

			_ancestryChain ??= new RelativeSourceAncestryChain(OnAncestorParentSet, OnAncestorBindingContextChanged);
			_ancestryChain.Subscribe(chain, includeBindingContext, rootIsSource);
		}

		void OnAncestorBindingContextChanged(object? sender, EventArgs e)
		{
			// Another element of the chain can notify the binding context that the binding already resolved to.
			if (sender is Element element && _target is { } target && _property is { } property && _source is RelativeBindingSource relativeSource
				&& !ReferenceEquals(_resolvedSource, element.BindingContext))
				Resolve(relativeSource, target, property);
		}

		void OnAncestorParentSet(object? sender, EventArgs e)
		{
			if (sender is not Element element || _target is not { } target || _property is not { } property
				|| _source is not RelativeBindingSource relativeSource || _ancestryChain is not { } chain)
				return;

			switch (chain.OnParentSet(element, relativeSource))
			{
				case RelativeSourceAncestryChain.ParentChange.Invalid:
					((IBinding)this).Unapply();
					break;
				case RelativeSourceAncestryChain.ParentChange.Truncated:
				case RelativeSourceAncestryChain.ParentChange.Extended:
					ApplyToResolvedSource(null, ++_version);
					break;
				default:
					Resolve(relativeSource, target, property);
					break;
			}
		}
	}
}
