using System;

namespace Microsoft.Maui.Controls
{
	partial class BindingBase
	{
		/// <summary>
		/// This factory method was added to simplify creating TypedBindingBase instances from lambda getters.
		/// </summary>
		/// <typeparam name="TSource">The source type.</typeparam>
		/// <typeparam name="TProperty">The property type.</typeparam>
		/// <param name="getter">An getter method used to retrieve the source property.</param>
		/// <param name="mode">The binding mode. This property is optional. Default is <see cref="F:Microsoft.Maui.Controls.BindingMode.Default" />.</param>
		/// <param name="converter">The converter. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="converterParameter">An user-defined parameter to pass to the converter. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="stringFormat">A String format. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="source">An object used as the source for this binding. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="fallbackValue">The value to use instead of the default value for the property, if no specified value exists.</param>
		/// <param name="targetNullValue">The value to supply for a bound property when the target of the binding is <see langword="null" />.</param>
		/// <exception cref="ArgumentNullException"></exception>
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
		/// Creates a strongly typed binding whose path may access members that require an unsafe context.
		/// </summary>
		/// <remarks>
		/// <para>
		/// Use this method instead of <c>Create</c> only when the path contains a field, property, indexer or accessor
		/// marked <see langword="unsafe"/> under the updated C# memory safety rules. <c>Create</c> rejects such paths
		/// with the BSG0012 error.
		/// </para>
		/// <para>
		/// By calling this method, the caller asserts that every read of every member in the path, and every write
		/// through a setter or indexer when the binding mode updates the source, is safe for the whole lifetime of
		/// the binding. This includes setter copy-back through intermediate value-type members. These accesses can
		/// happen after this method returns, whenever the binding is applied, the source changes or the target pushes
		/// a value back, and on any thread that changes the source or target.
		/// </para>
		/// <para>
		/// With the updated memory safety rules, the call must be inside an <see langword="unsafe"/> block and the
		/// project must allow unsafe code. An <see langword="unsafe"/> modifier on the enclosing member is not enough.
		/// The binding source generator enforces the block requirement with BSG0013. With the legacy memory safety
		/// rules, members marked <see langword="unsafe"/> impose no obligation, and this method behaves like <c>Create</c>.
		/// Like <c>Create</c>, this call must be intercepted by the binding source generator, and the getter must be a
		/// static lambda with a simple path.
		/// </para>
		/// <example>
		/// <code><![CDATA[
		/// unsafe
		/// {
		///     // SAFETY: Reading may be read at any time while the binding is in use.
		///     BindingBase binding = Binding.CreateUnsafe(static (SensorViewModel vm) => vm.Reading);
		/// }
		/// ]]></code>
		/// </example>
		/// </remarks>
		/// <typeparam name="TSource">The source type.</typeparam>
		/// <typeparam name="TProperty">The property type.</typeparam>
		/// <param name="getter">A getter method used to retrieve the source property.</param>
		/// <param name="mode">The binding mode. Default is <see cref="BindingMode.Default"/>.</param>
		/// <param name="converter">The converter. Default is <see langword="null"/>.</param>
		/// <param name="converterParameter">A user-defined parameter to pass to the converter. Default is <see langword="null"/>.</param>
		/// <param name="stringFormat">A string format. Default is <see langword="null"/>.</param>
		/// <param name="source">An object used as the source for this binding. Default is <see langword="null"/>.</param>
		/// <param name="fallbackValue">The value to use instead of the default value for the property, if no specified value exists.</param>
		/// <param name="targetNullValue">The value to supply for a bound property when the target of the binding is <see langword="null"/>.</param>
		/// <returns>The generated strongly typed binding.</returns>
		/// <exception cref="InvalidOperationException">The call was not intercepted by the binding source generator.</exception>
		public static unsafe BindingBase CreateUnsafe<TSource, TProperty>(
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
				throw new InvalidOperationException($"Call to CreateUnsafe<{typeof(TSource)}, {typeof(TProperty)}> could not be intercepted because the feature has been disabled. Consider removing the DisableMauiAnalyzers property from your project file or set the _MauiBindingInterceptorsSupport property to true instead.");
			}

			throw new InvalidOperationException($"Call to CreateUnsafe<{typeof(TSource)}, {typeof(TProperty)}>() was not intercepted.");
		}
	}
}
