#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>Contains convenience extension methods for <see cref="Microsoft.Maui.Controls.BindableObject"/>.</summary>
	public static partial class BindableObjectExtensions
	{
		internal static void RefreshPropertyValue(this BindableObject self, BindableProperty property, bool value)
			=> RefreshPropertyValue(self, property, Internals.BooleanBoxes.Box(value));

		internal static void RefreshPropertyValue(this BindableObject self, BindableProperty property, object value)
		{
			var ctx = self.GetContext(property);
			if (ctx != null && ctx.Bindings.Count > 0)
			{
				var binding = ctx.Bindings.GetValue();

				// support bound properties
				if (!ctx.Attributes.HasFlag(BindableObject.BindableContextAttributes.IsBeingSet))
					binding.Apply(false);
			}
			else
			{
				// With nothing stored, a value that coerces to the default changes nothing (the set would raise no
				// notification and reach no handler): don't create a context just to hold it. Elements refresh IsEnabled
				// and InputTransparent on every parent change, so this keeps two contexts off most elements.
				if (ctx is null && property.DefaultValueCreator is null && !property.HasInstanceDefault
					&& (property.ValidateValue is null || property.ValidateValue(self, value))
					&& Equals(property.CoerceValue is null ? value : property.CoerceValue(self, value), property.DefaultValue))
					return;

				// support normal/code properties
				self.SetValue(property, value, SetterSpecificity.FromHandler);
			}
		}

		internal static void PropagateBindingContext<T>(this BindableObject self, IEnumerable<T> children)
			=> PropagateBindingContext(self, children, BindableObject.SetInheritedBindingContext);

		internal static void PropagateBindingContext<T>(this BindableObject self, IEnumerable<T> children, Action<BindableObject, object> setChildBindingContext)
		{
			if (children == null)
				return;

			var bc = self.BindingContext;

			foreach (var child in children)
			{
				var bo = child as BindableObject;
				if (bo == null)
					continue;

				setChildBindingContext(bo, bc);
			}
		}

		/// <summary>Creates and applies a binding to a property.</summary>
		/// <param name="self">The <see cref="Microsoft.Maui.Controls.BindableObject"/>.</param>
		/// <param name="targetProperty">The BindableProperty on which to set a binding.</param>
		/// <param name="path">A <see cref="System.String"/> indicating the property path to bind to.</param>
		/// <param name="mode">The <see cref="Microsoft.Maui.Controls.BindingMode"/> for the binding. This parameter is optional. Default is <see cref="Microsoft.Maui.Controls.BindingMode.Default"/>.</param>
		/// <param name="converter">An <see cref="Microsoft.Maui.Controls.IValueConverter"/> for the binding. This parameter is optional. Default is <see langword="null"/>.</param>
		/// <param name="stringFormat">A string used as stringFormat for the binding. This parameter is optional. Default is <see langword="null"/>.</param>
		/// <remarks>The following example shows how to use the extension method to set a binding.</remarks>
		[RequiresUnreferencedCode(TrimmerConstants.StringPathBindingWarning, Url = TrimmerConstants.ExpressionBasedBindingsDocsUrl)]
		public static void SetBinding(this BindableObject self, BindableProperty targetProperty, string path, BindingMode mode = BindingMode.Default, IValueConverter converter = null,
									  string stringFormat = null)
		{
			if (self == null)
				throw new ArgumentNullException(nameof(self));
			if (targetProperty == null)
				throw new ArgumentNullException(nameof(targetProperty));

			var binding = new Binding(path, mode, converter, stringFormat: stringFormat);
			self.SetBinding(targetProperty, binding);
		}

#nullable enable
		/// <summary>
		/// Creates a binding between a property on the source object and a property on the target object.
		/// </summary>
		/// <remarks>
		///   <para>The following example illustrates the setting of a binding using the extension method.</para>
		///   <example>
		///     <code lang="csharp lang-csharp"><![CDATA[
		///      public class PersonViewModel
		///      {
		///          public string Name { get; set; }
		///          public Address? Address { get; set; }
		///          // ...
		///      }
		///      
		///      var vm = new PersonViewModel { Name = "John Doe" };
		///      
		///      var label = new Label();
		///      label.SetBinding(Label.TextProperty, static (PersonViewModel vm) => vm.Name);
		///      label.BindingContext = vm;
		///      
		///      vm.Name = "Jane Doe";
		///      Debug.WriteLine(label.Text); // prints "Jane Doe"
		///  ]]></code>
		///   </example>
		///   <para>The expression must be a path of property, field, indexer, cast, or accessible instance method accesses. The following are examples of valid and invalid expressions:</para>
		///   <example>
		///     <code lang="csharp lang-csharp"><![CDATA[
		///      // Valid: Property access
		///      static (PersonViewModel vm) => vm.Name;
		///      static (PersonViewModel vm) => vm.Address?.Street;
		///      
		///      // Valid: Array and indexer access
		///      static (PersonViewModel vm) => vm.PhoneNumbers[0];
		///      static (PersonViewModel vm) => vm.Config["Font"];
		///      
		///      // Valid: Casts
		///      static (Label label) => (label.BindingContext as PersonViewModel).Name;
		///      static (Label label) => ((PersonViewModel)label.BindingContext).Name;
		///      
		///      // Valid: Parameterless instance method calls, including closed generic methods
		///      static (PersonViewModel vm) => vm.GetAddress();
		///      static (PersonViewModel vm) => vm.GetService<AddressService>().Current;
		///      static (PersonViewModel vm) => vm.Address?.ToString();
		///      static (PersonViewModel vm) => vm.GetAddress().Street;
		///      static (PersonViewModel vm) => vm.Format(vm.Name, "Hello");
		///      
		///      // Invalid: Complex expressions
		///      static (PersonViewModel vm) => vm.Address?.Street + " " + vm.Address?.City;
		///      static (PersonViewModel vm) => $"Name: {vm.Name}";
		///  ]]></code>
		///   </example>
		///   <para>Method-internal dependencies are not inferred. Properties along the path are observed as usual, and a
		///   <c>PropertyChanged</c> notification on a method's receiver whose property name is the method name
		///   (for example <c>OnPropertyChanged(nameof(GetAddress))</c>), null, or empty refreshes its result. Methods may be evaluated multiple times while subscribing, reading, or writing the path,
		///   so they should be side-effect-free and return stable objects. TwoWay bindings can write a writable
		///   property on a returned reference object, but cannot assign a method result or modify a returned
		///   value-type copy; use the overload with a <c>setter</c> parameter to write a method-based value back.
		///   Arguments may be constants or accessible binding paths rooted at the lambda parameter.
		///   Each argument path is observed independently, so changing an argument or replacing an intermediate object
		///   re-evaluates the method. Synchronous getter paths do not support named arguments, omitted optional arguments, params parameters,
		///   ref arguments, casts of argument paths, or computed argument expressions.</para>
		///   <para>Explicit async getter lambdas support awaits within expressions and an optional final cancellation-token parameter.
		///   A task-returning getter without an explicit await binds the task itself.</para>
		///   <para>When the project uses the updated memory safety rules, the binding source generator rejects (BSG0012) a binding whose generated code would
		///   read or write a member that requires an unsafe context. Wrapping those member accesses in an <c>unsafe(...)</c> expression inside the getter
		///   lambda, for example <c>static (PersonViewModel vm) =&gt; unsafe(vm.Address.Street)</c>, accepts the members' safety obligations for every
		///   read, write and value-type copy-back that the generated binding performs on them, including deferred calls made later when the source or
		///   target changes. Only members lexically inside the <c>unsafe(...)</c> expression are covered; an enclosing <c>unsafe</c> block does not extend
		///   to the generated code. Generated setters never write into readonly fields.</para>
		/// </remarks>
		/// <typeparam name="TSource">The source type.</typeparam>
		/// <typeparam name="TProperty">The property type.</typeparam>
		/// <param name="self">The <see cref="Microsoft.Maui.Controls.BindableObject"/>.</param>
		/// <param name="targetProperty">The <see cref="Microsoft.Maui.Controls.BindableProperty"/> on which to set a binding.</param>
		/// <param name="getter">A getter method used to retrieve the source property.</param>
		/// <param name="mode">The binding mode. This property is optional. Default is <see cref="Microsoft.Maui.Controls.BindingMode.Default"/>.</param>
		/// <param name="converter">The converter. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="converterParameter">A user-defined parameter to pass to the converter. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="stringFormat">A String format. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="source">An object used as the source for this binding. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="fallbackValue">The value to use instead of the default value for the property, if no specified value exists.</param>
		/// <param name="targetNullValue">The value to supply for a bound property when the target of the binding is <see langword="null" />.</param>
		/// <exception cref="ArgumentNullException"></exception>
		[OverloadResolutionPriority(2)] // Preserve an inferred raw getter type, including Task subclasses.
		public static void SetBinding<TSource, TProperty>(
			this BindableObject self,
			BindableProperty targetProperty,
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
				throw new InvalidOperationException($"Call to SetBinding<{typeof(TSource)}, {typeof(TProperty)}> could not be intercepted because the feature has been disabled. Consider removing the DisableMauiAnalyzers property from your project file or set the _MauiBindingInterceptorsSupport property to true instead.");
			}

			throw new InvalidOperationException($"Call to SetBinding<{typeof(TSource)}, {typeof(TProperty)}> was not intercepted.");
		}

		/// <summary>
		/// Creates a binding between a property on the source object and a property on the target object, and writes
		/// target values back to the source through <paramref name="setter"/>.
		/// </summary>
		/// <remarks>
		///   <para>Like the <c>BindBack</c> function of WinUI <c>x:Bind</c> function bindings, <paramref name="setter"/> makes
		///   a <see cref="BindingMode.TwoWay"/> or <see cref="BindingMode.OneWayToSource"/> binding possible when the getter
		///   path ends in a method call, whose result cannot be assigned:</para>
		///   <example>
		///     <code lang="csharp lang-csharp"><![CDATA[
		///      public class PersonViewModel : INotifyPropertyChanged
		///      {
		///          string _name = "";
		///          public string GetName() => _name;
		///          public void SetName(string name)
		///          {
		///              _name = name;
		///              PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GetName)));
		///          }
		///          // ...
		///      }
		///
		///      entry.SetBinding(Entry.TextProperty, static (PersonViewModel vm) => vm.GetName(), setter: static (vm, name) => vm.SetName(name));
		///  ]]></code>
		///   </example>
		///   <para>The getter supports the same expressions as <see cref="SetBinding{TSource, TProperty}(BindableObject, BindableProperty, Func{TSource, TProperty}, BindingMode, IValueConverter?, object?, string?, object?, object?, object?)"/>
		///   and is observed the same way. The binding never assigns the getter's path: whenever it writes a value to the
		///   source, it calls <paramref name="setter"/> with the source object and the target value (after
		///   <see cref="IValueConverter.ConvertBack"/>), even if the path ends in a writable property.</para>
		/// </remarks>
		/// <typeparam name="TSource">The source type.</typeparam>
		/// <typeparam name="TProperty">The property type.</typeparam>
		/// <param name="self">The <see cref="Microsoft.Maui.Controls.BindableObject"/>.</param>
		/// <param name="targetProperty">The <see cref="Microsoft.Maui.Controls.BindableProperty"/> on which to set a binding.</param>
		/// <param name="getter">An getter method used to retrieve the source property.</param>
		/// <param name="setter">A method that writes a target value back to the source object.</param>
		/// <param name="mode">The binding mode. This property is optional. Default is <see cref="Microsoft.Maui.Controls.BindingMode.Default"/>.</param>
		/// <param name="converter">The converter. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="converterParameter">An user-defined parameter to pass to the converter. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="stringFormat">A String format. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="source">An object used as the source for this binding. This parameter is optional. Default is <see langword="null" />.</param>
		/// <param name="fallbackValue">The value to use instead of the default value for the property, if no specified value exists.</param>
		/// <param name="targetNullValue">The value to supply for a bound property when the target of the binding is <see langword="null" />.</param>
		/// <exception cref="ArgumentNullException"><paramref name="setter"/> is <see langword="null"/>.</exception>
		[OverloadResolutionPriority(-1)] // Keep positional default literals bound to the existing BindingMode overload.
		public static void SetBinding<TSource, TProperty>(
			this BindableObject self,
			BindableProperty targetProperty,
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
				throw new InvalidOperationException($"Call to SetBinding<{typeof(TSource)}, {typeof(TProperty)}> could not be intercepted because the feature has been disabled. Consider removing the DisableMauiAnalyzers property from your project file or set the _MauiBindingInterceptorsSupport property to true instead.");
			}

			throw new InvalidOperationException($"Call to SetBinding<{typeof(TSource)}, {typeof(TProperty)}> was not intercepted.");
		}
#nullable disable

		public static T GetPropertyIfSet<T>(this BindableObject bindableObject, BindableProperty bindableProperty, T returnIfNotSet)
		{
			if (bindableObject == null)
				return returnIfNotSet;

			if (bindableObject.IsSet(bindableProperty))
				return (T)bindableObject.GetValue(bindableProperty);

			return returnIfNotSet;
		}

		internal static bool TrySetDynamicThemeColor(
			this BindableObject bindableObject,
			string resourceKey,
			BindableProperty bindableProperty,
			out object outerColor)
		{
			if (Application.Current.TryGetResource(resourceKey, out outerColor))
			{
				bindableObject.SetDynamicResource(bindableProperty, resourceKey);
				return true;
			}

			return false;
		}

		internal static void AddRemoveLogicalChildren(this BindableObject bindable, object oldValue, object newValue)
		{
			if (!(bindable is Element owner))
				return;

			if (oldValue is Element oldView)
				owner.RemoveLogicalChild(oldView);

			if (newValue is Element newView)
				owner.AddLogicalChild(newView);
		}

		internal static bool TrySetAppTheme(
			this BindableObject self,
			string lightResourceKey,
			string darkResourceKey,
			BindableProperty bindableProperty,
			Brush defaultDark,
			Brush defaultLight,
			out object outerLight,
			out object outerDark)
		{
			if (!Application.Current.TryGetResource(lightResourceKey, out outerLight))
			{
				outerLight = defaultLight;
			}

			if (!Application.Current.TryGetResource(darkResourceKey, out outerDark))
			{
				outerDark = defaultDark;
			}

			self.SetAppTheme(bindableProperty, outerLight, outerDark);
			return (Brush)outerLight != defaultLight || (Brush)outerDark != defaultDark;
		}

		public static void SetAppTheme<T>(this BindableObject self, BindableProperty targetProperty, T light, T dark) => self.SetBinding(targetProperty, new AppThemeBinding { Light = light, Dark = dark });

		/// <param name="self">The object instance.</param>
		/// <param name="targetProperty">The targetProperty parameter.</param>
		/// <param name="light">The light parameter.</param>
		/// <param name="dark">The dark parameter.</param>
		public static void SetAppThemeColor(this BindableObject self, BindableProperty targetProperty, Color light, Color dark)
			=> SetAppTheme(self, targetProperty, light, dark);
	}
}
