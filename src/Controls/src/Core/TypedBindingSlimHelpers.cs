#nullable enable
using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Xaml.Diagnostics;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>
	/// The steps that the slim bindings share. Each binding keeps its own state and calls only the steps that its mode needs.
	/// </summary>
	static class TypedBindingSlimHelpers
	{
		/// <summary>Checks the listener count of a binding, the number of positions that its subscriber observes.</summary>
		public static byte CheckListenerCount(int listenerCount)
		{
			ArgumentOutOfRangeException.ThrowIfNegative(listenerCount);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(listenerCount, byte.MaxValue);
			return (byte)listenerCount;
		}

		/// <summary>Whether the binding is attached to <paramref name="property"/> of <paramref name="target"/>.</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static bool IsAttachedTo<TProperty>(BindableObject? currentTarget, [NotNullWhen(true)] BindableObject.BindablePropertyContext<TProperty>? context,
			BindableObject target, BindableProperty property)
			=> ReferenceEquals(target, currentTarget) && ReferenceEquals(property, context?.Property);

		/// <summary>Returns the typed storage of <paramref name="property"/> on <paramref name="target"/>, which the binding updates.</summary>
		public static BindableObject.BindablePropertyContext<TProperty> Attach<TProperty>(BindableObject? currentTarget, BindableObject target, BindableProperty property)
		{
			if (currentTarget is not null)
				throw new InvalidOperationException("Binding instances cannot be reused");
			if (property is not BindableProperty<TProperty>)
				throw new ArgumentException($"A slim binding of {typeof(TProperty)} values can only be assigned to a {nameof(BindableProperty)}<{typeof(TProperty)}>, not to {property.PropertyName} of {property.ReturnType}.", nameof(property));

			// A binding that is applied without SetBinding, such as Picker.ItemDisplayBinding, can be the first to store the property.
			return (target.GetContext(property) ?? target.GetOrCreateContext(property)) as BindableObject.BindablePropertyContext<TProperty>
				?? throw new InvalidOperationException($"{property.PropertyName} has no typed storage on the target.");
		}

		/// <summary>Whether the property validates or coerces its values, which SetValueFromBinding doesn't do.</summary>
		public static bool IsChecked<TProperty>(BindableObject.BindablePropertyContext<TProperty> context)
			=> !PropertyOf(context).HasUncheckedValues;

		/// <summary>Type-checks a new binding context, and reports one that isn't a <typeparamref name="TSource"/>.</summary>
		public static bool TryGetSource<TSource>(object? context, [MaybeNullWhen(false)] out TSource source)
		{
			if (context is TSource typed)
			{
				source = typed;
				return true;
			}

			if (context is not null)
				ReportFailure($"Mismatch between the specified x:DataType ({typeof(TSource)}) and the current binding context ({context.GetType()}).");
			source = default;
			return false;
		}

		/// <summary>
		/// Whether the property is being set, for example by a TwoWay binding writing back to its source. The binding then reads
		/// its source again when the set settles.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static bool DefersRead(BindableObject target, BindableObject.BindablePropertyContext context, IBinding binding)
		{
			if ((context.Attributes & BindableObject.BindableContextAttributes.IsBeingSet) == 0)
				return false;

			target.RequestBindingRefresh(context, binding);
			return true;
		}

		/// <summary>Calls the getter.</summary>
		/// <returns><see langword="false"/> when a path failure or a swallowed getter exception gives the target its default value.</returns>
		public static bool TryRead<TSource, TValue>(Func<TSource, TValue> getter, TSource source, BindableObject target,
			BindableObject.BindablePropertyContext context, [MaybeNullWhen(false)] out TValue value)
		{
			try
			{
				value = getter(source);
				return true;
			}
			catch (Exception ex) when (TypedBindingBase.IsPathException(ex))
			{
				value = default;
				return false;
			}
			catch (Exception ex)
			{
				var swallow = TypedBindingBase.SwallowCompiledBindingExceptions;
				if (!swallow || ex is not NullReferenceException)
					ReportException(ex, BindingExpression.GetterExceptionErrorMessage, source, target, context.Property);
				if (!swallow)
					throw;

				value = default;
				return false;
			}
		}

		/// <summary>Returns the default value of the property for the target, which a default value creator can compute.</summary>
		public static TProperty GetDefaultValue<TProperty>(BindableObject target, BindableObject.BindablePropertyContext<TProperty> context)
		{
			var property = PropertyOf(context);
			if (property.TypedDefaultValueCreator is { } create)
				return create(target);
			return property.InstanceDefault is { } instanceDefault ? instanceDefault(target) : property.TypedDefaultValue;
		}

		/// <summary>Writes a value to the target.</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static void Write<TProperty>(BindableObject target, BindableObject.BindablePropertyContext<TProperty> context, TProperty value,
			SetterSpecificity specificity, bool isChecked)
		{
			if (isChecked)
				target.SetValueTyped(PropertyOf(context), value, SetValueFlags.ClearDynamicResource, specificity);
			else
				target.SetValueFromBinding(PropertyOf(context), context, value, specificity);
		}

		/// <summary>Writes the value of the target to the source.</summary>
		/// <remarks>Without a setter, every write is reported as a binding failure, as a TypedBinding with ReadOnlySetter does.</remarks>
		public static void UpdateSource<TSource, TProperty>(Action<TSource, TProperty>? setter, TSource source, BindableObject target,
			BindableObject.BindablePropertyContext<TProperty> context)
		{
			if (setter is null)
			{
				ReportReadOnlySource(source, target, context.Property);
				return;
			}

			Set(setter, source, context.GetValue(), target, context.Property);
		}

		/// <summary>Reports a write to the source of a binding without a setter, as a TypedBinding with ReadOnlySetter does.</summary>
		public static void ReportReadOnlySource(object? source, BindableObject target, BindableProperty property)
		{
			if (RuntimeFeature.EnableMauiDiagnostics)
				BindingDiagnostics.SendBindingFailure(null, source, target, property, "Binding", BindingExpression.SetterExceptionErrorMessage, BindingExpression.ReadOnlySourceErrorMessage);
		}

		/// <summary>Calls the setter, and reports and rethrows its exception.</summary>
		public static void Set<TSource, TValue>(Action<TSource, TValue> setter, TSource source, TValue value, BindableObject target, BindableProperty property)
		{
			try
			{
				setter(source, value);
			}
			catch (Exception ex)
			{
				ReportException(ex, BindingExpression.SetterExceptionErrorMessage, source, target, property);
				throw;
			}
		}

		/// <summary>Observes the objects of the path from <paramref name="source"/>.</summary>
		public static void Walk<TSource>(TypedBindingSlimSubscriptions subscriptions, TypedBindingSubscriber<TSource> subscriber, TSource source,
			TypedBindingSlimSubscriptions.IOwner owner)
		{
			Exception? failure = null;
			if (subscriptions.TryBeginWalk(owner, out var listeners))
			{
				try
				{
					subscriber(source, ref listeners);
				}
				catch (Exception ex)
				{
					failure = ex;
				}

				// Releases the rest of the path, also when the subscriber threw.
				subscriptions.EndWalk(ref listeners);
				failure ??= listeners.Failure;
			}

			var settleFailure = subscriptions.Settle(owner);
			if ((failure ?? settleFailure) is { } exception)
				ReportFailure(exception.Message);
		}

		/// <summary>Whether an observed change requires walking the path again before reading the source.</summary>
		/// <remarks>A path that only observes the source itself would find the same object again.</remarks>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static bool MustWalkAgain<TSource>(TypedBindingSlimSubscriptions subscriptions, byte listenerCount, TSource source)
			=> listenerCount != 1 || !subscriptions.IsListeningOnlyTo(source);

		/// <summary>Refreshes the binding on the dispatcher of the object that changed.</summary>
		public static void OnSourceChanged(TypedBindingSlimSubscriptions? subscriptions, TypedBindingSlimSubscriptions.IOwner owner, object? sender)
		{
			if (subscriptions is { IsActive: true })
				((sender as BindableObject)?.Dispatcher).DispatchIfRequired(owner, static owner => owner.Refresh());
		}

		/// <summary>Removes every handler, and lets the finalizer go when <paramref name="release"/> and nothing is left to remove.</summary>
		public static void ClearSubscriptions(TypedBindingSlimSubscriptions? subscriptions, TypedBindingSlimSubscriptions.IOwner owner, bool release)
		{
			if (subscriptions is null)
				return;

			var failure = subscriptions.Clear();
			var settleFailure = subscriptions.Settle(owner);
			if ((failure ?? settleFailure) is { } exception)
				ReportFailure($"Exception thrown while removing a property change handler: {exception.Message}");
			else if (release)
				subscriptions.Release();
		}

		// Attach only accepts the storage of a BindableProperty<TProperty>.
		static BindableProperty<TProperty> PropertyOf<TProperty>(BindableObject.BindablePropertyContext<TProperty> context)
			=> (BindableProperty<TProperty>)context.Property;

		// Reports an exception of user code.
		static void ReportException(Exception exception, string message, object? source, BindableObject target, BindableProperty property)
		{
			if (RuntimeFeature.EnableMauiDiagnostics)
				BindingDiagnostics.SendBindingFailure(null, source, target, property, "Binding", message, exception.Message);
		}

		static void ReportFailure(string message)
		{
			if (RuntimeFeature.EnableMauiDiagnostics)
				BindingDiagnostics.SendBindingFailure(null, "Binding", message);
		}
	}
}
