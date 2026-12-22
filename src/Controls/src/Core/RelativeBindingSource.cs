#nullable disable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Specifies a relative source for a binding, such as Self, TemplatedParent, or FindAncestor.
	/// </summary>
	public sealed class RelativeBindingSource
	{
		static RelativeBindingSource _self;
		static RelativeBindingSource _templatedParent;

		/// <summary>
		/// Creates a new <see cref="RelativeBindingSource"/> with the specified mode, ancestor type, and level.
		/// </summary>
		/// <param name="mode">The relative binding source mode.</param>
		/// <param name="ancestorType">The type of ancestor to find. Required for FindAncestor modes.</param>
		/// <param name="ancestorLevel">The level of ancestor to find (1-based). Default is 1.</param>
		public RelativeBindingSource(
			RelativeBindingSourceMode mode,
			Type ancestorType = null,
			int ancestorLevel = 1)
		{
			if ((mode == RelativeBindingSourceMode.FindAncestor ||
				 mode == RelativeBindingSourceMode.FindAncestorBindingContext) &&
				ancestorType == null)
			{
				throw new InvalidOperationException(
					$"{nameof(RelativeBindingSourceMode.FindAncestor)} and " +
					$"{nameof(RelativeBindingSourceMode.FindAncestorBindingContext)} " +
					$"require non-null {nameof(AncestorType)}");
			}

			Mode = mode;
			AncestorType = ancestorType;
			AncestorLevel = ancestorLevel;
		}

		/// <summary>
		/// Gets the relative binding source mode.
		/// </summary>
		public RelativeBindingSourceMode Mode
		{
			get;
		}

		/// <summary>
		/// Gets the ancestor type to find when using FindAncestor or FindAncestorBindingContext modes.
		/// </summary>
		public Type AncestorType
		{
			get;
		}

		/// <summary>
		/// Gets the 1-based level of ancestor to find.
		/// </summary>
		public int AncestorLevel
		{
			get;
		}

		/// <summary>
		/// Gets a <see cref="RelativeBindingSource"/> that binds to the element itself.
		/// </summary>
		public static RelativeBindingSource Self
		{
			get
			{
				return _self ?? (_self = new RelativeBindingSource(RelativeBindingSourceMode.Self));
			}
		}

		/// <summary>
		/// Gets a <see cref="RelativeBindingSource"/> that binds to the templated parent.
		/// </summary>
		public static RelativeBindingSource TemplatedParent
		{
			get
			{
				return _templatedParent ?? (_templatedParent = new RelativeBindingSource(RelativeBindingSourceMode.TemplatedParent));
			}
		}

#nullable enable

		// Applies the binding synchronously when its source can be resolved now, and returns null. Otherwise, returns a
		// task that applies it once the templated parent is in the tree.
		// A behavior's relative source target is the element it is attached to. That element is the behavior's
		// first ancestor, unlike an element's own relative source target.
		internal Task? Apply(BindingExpression expression, Element relativeSourceTarget, BindableObject targetObject, BindableProperty targetProperty, SetterSpecificity specificity)
			=> Apply(new BindingExpressionAdapter(expression, targetObject, targetProperty, specificity), relativeSourceTarget, relativeSourceTargetIsCandidate: targetObject is Behavior);

		internal Task? Apply(TypedBindingBase binding, Element relativeSourceTarget, BindableObject targetObject, BindableProperty targetProperty, SetterSpecificity specificity)
			=> Apply(new TypedBindingAdapter(binding, targetObject, targetProperty, specificity), relativeSourceTarget, relativeSourceTargetIsCandidate: targetObject is Behavior);

		// The version is the one of the slim binding when it resolves its source, which a later resolution supersedes.
		internal Task? Apply(SourcedBindingSlim binding, Element relativeSourceTarget, BindableObject targetObject, int version)
			=> Apply(new SourcedBindingSlimAdapter(binding, version), relativeSourceTarget, relativeSourceTargetIsCandidate: targetObject is Behavior);

		// Reports an exception that resolving the source threw.
		internal static void ReportFailure(Exception exception, BindingBase? binding, RelativeBindingSource relativeSource, BindableObject targetObject, BindableProperty targetProperty)
		{
			if (RuntimeFeature.EnableMauiDiagnostics)
				BindingDiagnostics.SendBindingFailure(binding, relativeSource, targetObject, targetProperty, "Binding", BindingExpression.ApplyingRelativeSourceBindingErrorMessage, relativeSource.Mode, exception.Message);
		}

		// Reports an exception that resolving the templated parent throws once it is in the tree.
#pragma warning disable RECS0165 // Asynchronous methods should return a Task instead of void
		internal static async void ReportFailure(Task pending, BindingBase? binding, RelativeBindingSource relativeSource, BindableObject targetObject, BindableProperty targetProperty)
#pragma warning restore RECS0165 // Asynchronous methods should return a Task instead of void
		{
			try
			{
				await pending;
			}
			catch (Exception ex)
			{
				ReportFailure(ex, binding, relativeSource, targetObject, targetProperty);
			}
		}

		private Task? Apply<TAdapter>(TAdapter bindingAdapter, Element relativeSourceTarget, bool relativeSourceTargetIsCandidate)
			where TAdapter : struct, IBindingAdapter
		{
			switch (Mode)
			{
				case RelativeBindingSourceMode.Self:
					bindingAdapter.Apply(relativeSourceTarget);
					return null;

				case RelativeBindingSourceMode.TemplatedParent:
					if (!TemplateUtilities.TryFindTemplatedParent(relativeSourceTarget, out var templatedParent))
						return ApplyTemplatedParentAsync(bindingAdapter, relativeSourceTarget);
					bindingAdapter.Apply(templatedParent);
					return null;

				case RelativeBindingSourceMode.FindAncestor:
				case RelativeBindingSourceMode.FindAncestorBindingContext:
					ApplyAncestorTypeBinding(bindingAdapter, relativeSourceTarget, relativeSourceTargetIsCandidate);
					return null;

				default:
					throw new InvalidOperationException();
			}
		}

		static async Task ApplyTemplatedParentAsync<TAdapter>(TAdapter bindingAdapter, Element relativeSourceTarget)
			where TAdapter : struct, IBindingAdapter
		{
			var templatedParent = await TemplateUtilities.FindTemplatedParentAsync(relativeSourceTarget);
			bindingAdapter.Apply(templatedParent);
		}

		private void ApplyAncestorTypeBinding<TAdapter>(TAdapter bindingAdapter, Element relativeSourceTarget, bool relativeSourceTargetIsCandidate)
			where TAdapter : struct, IBindingAdapter
		{
			var chain = new List<Element> { relativeSourceTarget };
			var currentLevel = 0;
			object? lastMatchingBctx = null;
			var includeBindingContext = Mode == RelativeBindingSourceMode.FindAncestorBindingContext;
			if (relativeSourceTargetIsCandidate && ElementFitsAncestorTypeAndLevel(relativeSourceTarget, ref currentLevel, ref lastMatchingBctx))
			{
				bindingAdapter.Apply(Mode == RelativeBindingSourceMode.FindAncestor ? relativeSourceTarget : relativeSourceTarget.BindingContext);
				bindingAdapter.SubscribeToAncestryChanges(chain, includeBindingContext, rootIsSource: true);
				return;
			}

			for (var currentElement = relativeSourceTarget.RealParent; currentElement is not null and not Application; currentElement = currentElement.RealParent)
			{
				chain.Add(currentElement);
				if (ElementFitsAncestorTypeAndLevel(currentElement, ref currentLevel, ref lastMatchingBctx))
				{
					bindingAdapter.Apply(Mode == RelativeBindingSourceMode.FindAncestor ? currentElement : currentElement.BindingContext);
					bindingAdapter.SubscribeToAncestryChanges(chain, includeBindingContext, rootIsSource: true);
					return;
				}
			}

			// Couldn't find the desired ancestor type in the chain, but it may be added later,
			// so apply with a null source for now.
			bindingAdapter.Apply(null);
			bindingAdapter.SubscribeToAncestryChanges(chain, includeBindingContext, rootIsSource: false);
		}

		// Whether the element could be the source, ignoring AncestorLevel.
		internal bool CouldBeAncestorSource(Element element)
			=> Mode == RelativeBindingSourceMode.FindAncestor
				? AncestorType!.IsAssignableFrom(element.GetType())
				: element.BindingContext is { } bindingContext && AncestorType!.IsAssignableFrom(bindingContext.GetType());

		private bool ElementFitsAncestorTypeAndLevel(Element element, ref int level, ref object? lastPotentialBctx)
		{
			bool fitsElementType =
				Mode == RelativeBindingSourceMode.FindAncestor &&
				AncestorType!.IsAssignableFrom(element.GetType());

			bool fitsBindingContextType =
				element.BindingContext != null &&
				Mode == RelativeBindingSourceMode.FindAncestorBindingContext &&
				AncestorType!.IsAssignableFrom(element.BindingContext.GetType());

			if (!fitsElementType && !fitsBindingContextType)
				return false;

			if (fitsBindingContextType)
			{
				if (!object.ReferenceEquals(lastPotentialBctx, element.BindingContext))
				{
					lastPotentialBctx = element.BindingContext;
					level++;
				}
			}
			else
			{
				level++;
			}

			return level >= AncestorLevel;
		}

		private interface IBindingAdapter
		{
			void Apply(object? resolvedSource);
			void Unapply();
			void SubscribeToAncestryChanges(List<Element> chain, bool includeBindingContext, bool rootIsSource);
		}

		private struct BindingExpressionAdapter(
			BindingExpression expression,
			BindableObject target,
			BindableProperty property,
			SetterSpecificity specificity)
			: IBindingAdapter
		{
			public void Apply(object? resolvedSource)
				=> expression.Apply(resolvedSource, target, property, specificity);

			public void Unapply()
				=> expression.Unapply();

			public void SubscribeToAncestryChanges(List<Element> chain, bool includeBindingContext, bool rootIsSource)
				=> expression.SubscribeToAncestryChanges(chain, includeBindingContext, rootIsSource);
		}

		private struct TypedBindingAdapter(
			TypedBindingBase binding,
			BindableObject target,
			BindableProperty property,
			SetterSpecificity specificity)
			: IBindingAdapter
		{
			public void Apply(object? resolvedSource)
				=> binding.ApplyToResolvedSource(resolvedSource, target, property, false, specificity);

			public void Unapply()
				=> binding.Unapply();

			public void SubscribeToAncestryChanges(List<Element> chain, bool includeBindingContext, bool rootIsSource)
				=> binding.SubscribeToAncestryChanges(chain, includeBindingContext, rootIsSource);
		}

		private struct SourcedBindingSlimAdapter(SourcedBindingSlim binding, int version) : IBindingAdapter
		{
			public void Apply(object? resolvedSource)
				=> binding.ApplyToResolvedSource(resolvedSource, version);

			public void Unapply()
				=> ((IBinding)binding).Unapply();

			public void SubscribeToAncestryChanges(List<Element> chain, bool includeBindingContext, bool rootIsSource)
				=> binding.SubscribeToAncestryChanges(chain, includeBindingContext, rootIsSource, version);
		}
	}
}
