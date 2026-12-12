using System;
using System.Runtime.CompilerServices;

namespace Microsoft.Maui.Controls
{
	partial class BindingBase
	{
		/// <summary>
		/// This factory method was added to simplify creating TypedBindingBase instances from lambda getters.
		/// </summary>
		/// <remarks>
		///   <para>Binding paths support accessible instance methods, for example
		///   <c>static (MyViewModel vm) =&gt; vm.ReadName().FirstName</c>. Generic methods are supported when their
		///   type arguments are explicit, accessible, closed types such as <c>vm.Read&lt;Person&gt;()</c>. Methods should be side-effect-free and
		///   return stable objects because the binding may call them multiple times. Their internal dependencies
		///   are not inferred: a <c>PropertyChanged</c> notification on the receiver whose property name is the
		///   method name (for example <c>"ReadName"</c>), null, or empty refreshes the method result. TwoWay bindings can write properties of returned reference objects, but cannot assign
		///   method results or modify returned value-type copies; use the overload with a <c>setter</c> parameter to write a
		///   method-based value back. Arguments may be constants or accessible binding paths rooted at the lambda parameter,
		///   for example <c>vm.Format(vm.Person.Name, vm.Settings.Culture)</c>. Each argument path is observed independently and
		///   changes re-evaluate the method, including replacement of intermediate objects. Synchronous getter paths do not support named arguments,
		///   omitted optional arguments, params parameters, ref arguments, casts of argument paths, or computed argument expressions.</para>
		///   <para>Explicit async getter lambdas support awaits within expressions and an optional final cancellation-token parameter.
		///   A task-returning getter without an explicit await binds the task itself.</para>
		///   <para>When the project uses the updated memory safety rules, the binding source generator rejects (BSG0012) a binding whose generated code would
		///   read or write a member that requires an unsafe context. Wrapping those member accesses in an <c>unsafe(...)</c> expression inside the getter
		///   lambda, for example <c>static (MyViewModel vm) =&gt; unsafe(vm.Address.Street)</c>, accepts the members' safety obligations for every
		///   read, write and value-type copy-back that the generated binding performs on them, including deferred calls made later when the source or
		///   target changes. Only members lexically inside the <c>unsafe(...)</c> expression are covered; an enclosing <c>unsafe</c> block does not extend
		///   to the generated code. Generated setters never write into readonly fields.</para>
		/// </remarks>
		/// <typeparam name="TSource">The source type.</typeparam>
		/// <typeparam name="TProperty">The property type.</typeparam>
		/// <param name="getter">A getter method used to retrieve the source property.</param>
		/// <param name="mode">The binding mode. This property is optional. Default is <see cref="F:Microsoft.Maui.Controls.BindingMode.Default" />.</param>
		/// <param name="converter">The converter. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="converterParameter">A user-defined parameter to pass to the converter. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="stringFormat">A String format. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="source">An object used as the source for this binding. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="fallbackValue">The value to use instead of the default value for the property, if no specified value exists.</param>
		/// <param name="targetNullValue">The value to supply for a bound property when the target of the binding is <see langword="null" />.</param>
		/// <exception cref="ArgumentNullException"></exception>
		[OverloadResolutionPriority(2)] // Preserve an inferred raw getter type, including Task subclasses.
		public static BindingBase Create<TSource, TProperty>(
			Func<TSource, TProperty> getter,
			BindingMode mode = BindingMode.Default,
			IValueConverter? converter = null,
			object? converterParameter = null,
			string? stringFormat = null,
			object? source = null,
			object? fallbackValue = null,
			object? targetNullValue = null)
		{
			if (!RuntimeFeature.AreBindingInterceptorsSupported)
			{
				throw new InvalidOperationException($"Call to Create<{typeof(TSource)}, {typeof(TProperty)}> could not be intercepted because the feature has been disabled. Consider removing the DisableMauiAnalyzers property from your project file or set the _MauiBindingInterceptorsSupport property to true instead.");
			}

			throw new InvalidOperationException($"Call to Create<{typeof(TSource)}, {typeof(TProperty)}>() was not intercepted.");
		}

		/// <summary>
		/// Creates a TypedBindingBase instance from a lambda getter that writes target values back to the source through <paramref name="setter"/>.
		/// </summary>
		/// <remarks>
		///   <para>Like the <c>BindBack</c> function of WinUI <c>x:Bind</c> function bindings, <paramref name="setter"/> makes
		///   a <see cref="BindingMode.TwoWay"/> or <see cref="BindingMode.OneWayToSource"/> binding possible when the getter
		///   path ends in a method call, for example
		///   <c>Binding.Create(static (MyViewModel vm) =&gt; vm.GetName(), setter: static (vm, name) =&gt; vm.SetName(name), mode: BindingMode.TwoWay)</c>.</para>
		///   <para>The getter supports the same expressions as
		///   <see cref="Create{TSource, TProperty}(Func{TSource, TProperty}, BindingMode, IValueConverter?, object?, string?, object?, object?, object?)"/>
		///   and is observed the same way. The binding never assigns the getter's path: whenever it writes a value to the
		///   source, it calls <paramref name="setter"/> with the source object and the target value (after
		///   <see cref="IValueConverter.ConvertBack"/>), even if the path ends in a writable property.</para>
		/// </remarks>
		/// <typeparam name="TSource">The source type.</typeparam>
		/// <typeparam name="TProperty">The property type.</typeparam>
		/// <param name="getter">An getter method used to retrieve the source property.</param>
		/// <param name="setter">A method that writes a target value back to the source object.</param>
		/// <param name="mode">The binding mode. This property is optional. Default is <see cref="F:Microsoft.Maui.Controls.BindingMode.Default" />.</param>
		/// <param name="converter">The converter. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="converterParameter">An user-defined parameter to pass to the converter. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="stringFormat">A String format. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="source">An object used as the source for this binding. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="fallbackValue">The value to use instead of the default value for the property, if no specified value exists.</param>
		/// <param name="targetNullValue">The value to supply for a bound property when the target of the binding is <see langword="null" />.</param>
		/// <exception cref="ArgumentNullException"><paramref name="setter"/> is <see langword="null"/>.</exception>
		[OverloadResolutionPriority(-1)] // Keep positional default literals bound to the existing BindingMode overload.
		public static BindingBase Create<TSource, TProperty>(
			Func<TSource, TProperty> getter,
			Action<TSource, TProperty> setter,
			BindingMode mode = BindingMode.Default,
			IValueConverter? converter = null,
			object? converterParameter = null,
			string? stringFormat = null,
			object? source = null,
			object? fallbackValue = null,
			object? targetNullValue = null)
		{
			if (!RuntimeFeature.AreBindingInterceptorsSupported)
			{
				throw new InvalidOperationException($"Call to Create<{typeof(TSource)}, {typeof(TProperty)}> could not be intercepted because the feature has been disabled. Consider removing the DisableMauiAnalyzers property from your project file or set the _MauiBindingInterceptorsSupport property to true instead.");
			}

			throw new InvalidOperationException($"Call to Create<{typeof(TSource)}, {typeof(TProperty)}>() was not intercepted.");
		}
	}
}
