#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Threading;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Converters;

namespace Microsoft.Maui.Controls
{
	/// <summary>A BindableProperty is a backing store for properties allowing bindings on <see cref="Microsoft.Maui.Controls.BindableObject"/>.</summary>
	[DebuggerDisplay("{PropertyName}")]
	[System.ComponentModel.TypeConverter(typeof(BindablePropertyConverter))]
	public class BindableProperty
	{
		internal const DynamicallyAccessedMemberTypes DeclaringTypeMembers = DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicMethods;
		internal const DynamicallyAccessedMemberTypes ReturnTypeMembers = DynamicallyAccessedMemberTypes.PublicParameterlessConstructor;

		/// <summary>
		/// Represents a delegate that is called when a bindable property value has changed.
		/// </summary>
		/// <param name="bindable">The <see cref="BindableObject"/> instance that owns the property.</param>
		/// <param name="oldValue">The previous value of the property.</param>
		/// <param name="newValue">The new value of the property.</param>
		/// <remarks>
		/// This delegate does not provide information about which specific <see cref="BindableProperty"/> 
		/// triggered the change. If multiple properties share the same callback and need to be distinguished,
		/// consider using separate callbacks or the <see cref="INotifyPropertyChanged.PropertyChanged"/> event.
		/// </remarks>
		public delegate void BindingPropertyChangedDelegate(BindableObject bindable, object oldValue, object newValue);

		/// <summary>
		/// Represents a strongly-typed delegate that is called when a bindable property value has changed.
		/// </summary>
		/// <typeparam name="TPropertyType">The type of the property value.</typeparam>
		/// <param name="bindable">The <see cref="BindableObject"/> instance that owns the property.</param>
		/// <param name="oldValue">The previous value of the property.</param>
		/// <param name="newValue">The new value of the property.</param>
		/// <remarks>
		/// This delegate does not provide information about which specific <see cref="BindableProperty"/> 
		/// triggered the change. See <see cref="BindingPropertyChangedDelegate"/> for workaround strategies.
		/// </remarks>
		public delegate void BindingPropertyChangedDelegate<in TPropertyType>(BindableObject bindable, TPropertyType oldValue, TPropertyType newValue);

		/// <summary>
		/// Represents a delegate that is called when a bindable property value is about to change.
		/// </summary>
		/// <param name="bindable">The <see cref="BindableObject"/> instance that owns the property.</param>
		/// <param name="oldValue">The current value of the property before the change.</param>
		/// <param name="newValue">The new value that the property will be set to.</param>
		/// <remarks>
		/// <para>
		/// This delegate is invoked before a property value is changed on a <see cref="BindableObject"/>.
		/// Like <see cref="BindingPropertyChangedDelegate"/>, this delegate does not include information 
		/// about which specific <see cref="BindableProperty"/> is changing when multiple properties share the same callback.
		/// </para>
		/// </remarks>
		public delegate void BindingPropertyChangingDelegate(BindableObject bindable, object oldValue, object newValue);

		/// <summary>
		/// Represents a strongly-typed delegate that is called when a bindable property value is about to change.
		/// </summary>
		/// <typeparam name="TPropertyType">The type of the property value.</typeparam>
		/// <param name="bindable">The <see cref="BindableObject"/> instance that owns the property.</param>
		/// <param name="oldValue">The current value of the property before the change.</param>
		/// <param name="newValue">The new value that the property will be set to.</param>
		/// <remarks>
		/// <para>
		/// This strongly-typed delegate is invoked before a property value is changed on a <see cref="BindableObject"/>.
		/// Like <see cref="BindingPropertyChangedDelegate{TPropertyType}"/>, this delegate does not include information 
		/// about which specific <see cref="BindableProperty"/> is changing when multiple properties share the same callback.
		/// </para>
		/// </remarks>
		public delegate void BindingPropertyChangingDelegate<in TPropertyType>(BindableObject bindable, TPropertyType oldValue, TPropertyType newValue);

		/// <summary>
		/// Represents a delegate that is called to coerce a property value to a valid range or state.
		/// </summary>
		/// <param name="bindable">The <see cref="BindableObject"/> instance that owns the property.</param>
		/// <param name="value">The value to be coerced.</param>
		/// <returns>The coerced value.</returns>
		public delegate object CoerceValueDelegate(BindableObject bindable, object value);

		/// <summary>
		/// Represents a strongly-typed delegate that is called to coerce a property value to a valid range or state.
		/// </summary>
		/// <typeparam name="TPropertyType">The type of the property value.</typeparam>
		/// <param name="bindable">The <see cref="BindableObject"/> instance that owns the property.</param>
		/// <param name="value">The value to be coerced.</param>
		/// <returns>The coerced value.</returns>
		public delegate TPropertyType CoerceValueDelegate<TPropertyType>(BindableObject bindable, TPropertyType value);

		/// <summary>
		/// Represents a delegate that creates a default value for a bindable property.
		/// </summary>
		/// <param name="bindable">The <see cref="BindableObject"/> instance that owns the property.</param>
		/// <returns>The default value for the property.</returns>
		/// <remarks>
		/// This delegate is useful for creating unique default instances for reference types,
		/// avoiding shared references between different bindable object instances.
		/// </remarks>
		public delegate object CreateDefaultValueDelegate(BindableObject bindable);

		/// <summary>
		/// Represents a strongly-typed delegate that creates a default value for a bindable property.
		/// </summary>
		/// <typeparam name="TDeclarer">The type of the declaring object.</typeparam>
		/// <typeparam name="TPropertyType">The type of the property value.</typeparam>
		/// <param name="bindable">The declaring object instance that owns the property.</param>
		/// <returns>The default value for the property.</returns>
		/// <remarks>
		/// This strongly-typed delegate is useful for creating unique default instances for reference types,
		/// avoiding shared references between different bindable object instances.
		/// </remarks>
		public delegate TPropertyType CreateDefaultValueDelegate<in TDeclarer, out TPropertyType>(TDeclarer bindable);

		/// <summary>
		/// Represents a delegate that validates whether a value is acceptable for a bindable property.
		/// </summary>
		/// <param name="bindable">The <see cref="BindableObject"/> instance that owns the property.</param>
		/// <param name="value">The value to validate.</param>
		/// <returns><see langword="true"/> if the value is valid; otherwise, <see langword="false"/>.</returns>
		/// <remarks>
		/// If this delegate returns <see langword="false"/>, an <see cref="ArgumentException"/> will be thrown
		/// when attempting to set the property to the invalid value.
		/// </remarks>
		public delegate bool ValidateValueDelegate(BindableObject bindable, object value);

		/// <summary>
		/// Represents a strongly-typed delegate that validates whether a value is acceptable for a bindable property.
		/// </summary>
		/// <typeparam name="TPropertyType">The type of the property value.</typeparam>
		/// <param name="bindable">The <see cref="BindableObject"/> instance that owns the property.</param>
		/// <param name="value">The strongly-typed value to validate.</param>
		/// <returns><see langword="true"/> if the value is valid; otherwise, <see langword="false"/>.</returns>
		/// <remarks>
		/// If this delegate returns <see langword="false"/>, an <see cref="ArgumentException"/> will be thrown
		/// when attempting to set the property to the invalid value.
		/// </remarks>
		public delegate bool ValidateValueDelegate<in TPropertyType>(BindableObject bindable, TPropertyType value);

		internal static readonly Dictionary<Type, TypeConverter> KnownTypeConverters = new Dictionary<Type, TypeConverter>
		{
			{ typeof(Uri), new UriTypeConverter() },
			{ typeof(Easing), new Maui.Converters.EasingTypeConverter() },
			{ typeof(Maui.Graphics.Color), new ColorTypeConverter() },
			{ typeof(ImageSource), new ImageSourceConverter() },
			{ typeof(DateTime), new DateTimeTypeConverter() },
			{ typeof(TimeSpan), new TimeSpanTypeConverter() }
		};

		internal static readonly Dictionary<Type, IValueConverter> KnownIValueConverters = new Dictionary<Type, IValueConverter>
		{
			{ typeof(string), new ToStringValueConverter() },
		};

		// more or less the encoding of this, without the need to reflect
		// http://msdn.microsoft.com/en-us/library/y5b434w4.aspx
		internal static readonly Dictionary<Type, Type[]> SimpleConvertTypes = new Dictionary<Type, Type[]>
		{
			{ typeof(sbyte), new[] { typeof(string), typeof(short), typeof(int), typeof(long), typeof(float), typeof(double), typeof(decimal) } },
			{ typeof(byte), new[] { typeof(string), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(ulong), typeof(float), typeof(double), typeof(decimal) } },
			{ typeof(short), new[] { typeof(string), typeof(int), typeof(long), typeof(float), typeof(double), typeof(decimal) } },
			{ typeof(ushort), new[] { typeof(string), typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(float), typeof(double), typeof(decimal) } },
			{ typeof(int), new[] { typeof(string), typeof(long), typeof(float), typeof(double), typeof(decimal) } },
			{ typeof(uint), new[] { typeof(string), typeof(long), typeof(ulong), typeof(float), typeof(double), typeof(decimal) } },
			{ typeof(long), new[] { typeof(string), typeof(float), typeof(double), typeof(decimal) } },
			{ typeof(char), new[] { typeof(string), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(float), typeof(double), typeof(decimal) } },
			{ typeof(float), new[] { typeof(string), typeof(double) } },
			{ typeof(ulong), new[] { typeof(string), typeof(float), typeof(double), typeof(decimal) } },
			{ typeof(double), new[] { typeof(string) } },
			{ typeof(bool), new[] { typeof(string) } },
		};

		/// <summary>A sentinel object used to indicate that a BindableProperty value has not been set.</summary>
		public static readonly object UnsetValue = new object();

		private static int _nextInternalId = int.MinValue;
		internal readonly int InternalId;

		BindableProperty(string propertyName, [DynamicallyAccessedMembers(ReturnTypeMembers)] Type returnType, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType, object defaultValue, BindingMode defaultBindingMode = BindingMode.OneWay,
								 ValidateValueDelegate validateValue = null, BindingPropertyChangedDelegate propertyChanged = null, BindingPropertyChangingDelegate propertyChanging = null,
								 CoerceValueDelegate coerceValue = null, BindablePropertyBindingChanging bindingChanging = null, bool isReadOnly = false, CreateDefaultValueDelegate defaultValueCreator = null)
			: this(propertyName, returnType, declaringType, DefaultValueOrInstance(returnType, defaultValue), defaultBindingMode, validateValue, propertyChanged, propertyChanging,
				coerceValue, bindingChanging, isReadOnly, defaultValueCreator, isStrict: false)
		{
		}

		// The default value must already be an instance of a value-type returnType: this constructor never creates one,
		// so returnType needs no trimming annotation.
		private protected BindableProperty(string propertyName, Type returnType, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType, object defaultValue, BindingMode defaultBindingMode,
								 ValidateValueDelegate validateValue, BindingPropertyChangedDelegate propertyChanged, BindingPropertyChangingDelegate propertyChanging,
								 CoerceValueDelegate coerceValue, BindablePropertyBindingChanging bindingChanging, bool isReadOnly, CreateDefaultValueDelegate defaultValueCreator, bool isStrict)
		{
			if (propertyName == null)
				throw new ArgumentNullException(nameof(propertyName));
			if (returnType is null)
				throw new ArgumentNullException(nameof(returnType));
			if (declaringType is null)
				throw new ArgumentNullException(nameof(declaringType));

			InternalId = Interlocked.Increment(ref _nextInternalId);

			// don't use Enum.IsDefined as its redonkulously expensive for what it does
			if (defaultBindingMode != BindingMode.Default && defaultBindingMode != BindingMode.OneWay && defaultBindingMode != BindingMode.OneWayToSource && defaultBindingMode != BindingMode.TwoWay && defaultBindingMode != BindingMode.OneTime)
				throw new ArgumentException($"Not a valid type of BindingMode. Property: {returnType} {declaringType.Name}.{propertyName}. Default binding mode: {defaultBindingMode}", nameof(defaultBindingMode));

			if (defaultValue == null && Nullable.GetUnderlyingType(returnType) == null && returnType.IsValueType)
				throw new ArgumentNullException(nameof(defaultValue));

			if (defaultValue != null && !returnType.IsInstanceOfType(defaultValue))
				throw new ArgumentException($"Default value did not match return type. Property: {returnType} {declaringType.Name}.{propertyName} Default value type: {defaultValue.GetType().Name}, ", nameof(defaultValue));

			if (defaultBindingMode == BindingMode.Default)
				defaultBindingMode = BindingMode.OneWay;

			PropertyName = propertyName;
			ReturnType = returnType;
			DeclaringType = declaringType;
			DefaultValue = defaultValue;
			DefaultBindingMode = defaultBindingMode;
			PropertyChanged = propertyChanged;
			PropertyChanging = propertyChanging;
			ValidateValue = validateValue;
			CoerceValue = coerceValue;
			BindingChanging = bindingChanging;
			IsReadOnly = isReadOnly;
			DefaultValueCreator = defaultValueCreator;
			IsStrict = isStrict;
		}

		static object DefaultValueOrInstance([DynamicallyAccessedMembers(ReturnTypeMembers)] Type returnType, object defaultValue)
			=> defaultValue == null && returnType is not null && returnType.IsValueType && Nullable.GetUnderlyingType(returnType) == null
				? Activator.CreateInstance(returnType)
				: defaultValue;

		/// <summary>Gets the type declaring the BindableProperty</summary>
		/// <remarks>Unused</remarks>
		[DynamicallyAccessedMembers(DeclaringTypeMembers)]
		public Type DeclaringType { get; private set; }

		/// <summary>Gets the default BindingMode.</summary>
		public BindingMode DefaultBindingMode { get; private set; }

		/// <summary>Gets the default value for the BindableProperty.</summary>
		public object DefaultValue { get; }

		/// <summary>Gets a value indicating if the BindableProperty is created form a BindablePropertyKey.</summary>
		public bool IsReadOnly { get; private set; }

		/// <summary>Gets the property name.</summary>
		public string PropertyName { get; }

		/// <summary>Gets the type of the BindableProperty.</summary>
		public Type ReturnType { get; }

		internal BindablePropertyBindingChanging BindingChanging { get; private set; }

		internal int ImplicitStyleRemovalOrder { get; set; }

		internal bool AcceptsNullResourceUpdates { get; set; }
		internal bool RecoerceAfterPropertyChanging { get; set; }

		internal CoerceValueDelegate CoerceValue { get; private set; }
		internal Func<BindableObject, object, SetterSpecificity, object> CoerceValueForSet { get; private protected set; }
		internal Func<BindableObject, bool> KeepHandlerValueOnShadowedWrite { get; private protected set; }

		internal CreateDefaultValueDelegate DefaultValueCreator { get; private set; }

		/// <summary>
		/// When set, a write to an object that holds no value for this property yet does not run
		/// <see cref="DefaultValueCreator"/>: the default slot holds <see cref="DefaultValue"/> as a placeholder until
		/// something can observe the default (a read while it is the effective value, a clear, a binding or an animation).
		/// </summary>
		/// <remarks>
		/// Only for properties whose creator has no side effects beyond the object it returns, whose propertyChanging and
		/// propertyChanged callbacks accept <see cref="DefaultValue"/> as the old value of the first write, and for which a
		/// change raised by writing a value equal to the (not yet created) default is harmless.
		/// </remarks>
		internal bool DefersDefaultValueCreation { get; private set; }

		internal BindableProperty WithDeferredDefaultValueCreation()
		{
			if (DefaultValueCreator is null)
				throw new InvalidOperationException($"{PropertyName} has no default value creator to defer.");

			DefersDefaultValueCreation = true;
			return this;
		}

		internal BindingPropertyChangedDelegate PropertyChanged { get; private set; }

		internal BindingPropertyChangingDelegate PropertyChanging { get; private set; }

		internal ValidateValueDelegate ValidateValue { get; private set; }

		private PropertyChangedEventArgs _changedEventArgs;
		private PropertyChangingEventArgs _changingEventArgs;

		/// <summary>The <see cref="PropertyChangedEventArgs"/> to raise for this property.</summary>
		/// <remarks>
		/// A <see cref="BindableProperty"/> is registered once and lives for the life of the process, so it is the
		/// natural owner of the args for its own name: one pair per property, created on first use, and bounded by
		/// how many properties exist rather than by any cache policy. Two threads racing to initialize this produce
		/// interchangeable instances and publish them with a single reference store, so the race is harmless.
		/// </remarks>
		internal PropertyChangedEventArgs ChangedEventArgs
			=> _changedEventArgs ??= new PropertyChangedEventArgs(PropertyName);

		/// <summary>The <see cref="PropertyChangingEventArgs"/> to raise for this property.</summary>
		/// <remarks>See <see cref="ChangedEventArgs"/>.</remarks>
		internal PropertyChangingEventArgs ChangingEventArgs
			=> _changingEventArgs ??= new PropertyChangingEventArgs(PropertyName);

		// Not every notification comes from a BindableProperty: a plain CLR property raising OnPropertyChanged(nameof(X))
		// has no property object to hang its args off, and neither does anything in user code. Those names fall back
		// here, to a cache that is bounded so that generated names cannot grow it for the life of the process.
		private static readonly PropertyChangeEventArgsCache<PropertyChangedEventArgs> s_changedArgsCache
			= new(static name => new PropertyChangedEventArgs(name));

		private static readonly PropertyChangeEventArgsCache<PropertyChangingEventArgs> s_changingArgsCache
			= new(static name => new PropertyChangingEventArgs(name));

		private static readonly PropertyChangedEventArgs s_nullNameChangedEventArgs = new(null);
		private static readonly PropertyChangingEventArgs s_nullNameChangingEventArgs = new(null);

		internal static PropertyChangedEventArgs GetCachedPropertyChangedEventArgs(string propertyName)
			=> propertyName is null ? s_nullNameChangedEventArgs : s_changedArgsCache.Get(propertyName);

		internal static PropertyChangingEventArgs GetCachedPropertyChangingEventArgs(string propertyName)
			=> propertyName is null ? s_nullNameChangingEventArgs : s_changingArgsCache.Get(propertyName);

		// Properties that this property depends on - when getting this property's value,
		// if the dependency has a pending binding, return the default value instead.
		// This is used to fix timing issues where one property binding resolves before another.
		// See https://github.com/dotnet/maui/issues/31939
		internal BindableProperty[] Dependencies { get; private set; }

		/// <summary>
		/// Registers a dependency on another BindableProperty. When this property's value is retrieved,
		/// if the dependency has a binding that hasn't resolved yet (value is null), return null.
		/// </summary>
		internal void DependsOn(params BindableProperty[] dependencies)
		{
			Dependencies = dependencies;
		}

		/// <summary>Creates a new instance of the BindableProperty class.</summary>
		/// <param name="propertyName">The name of the BindableProperty.</param>
		/// <param name="returnType">The type of the property.</param>
		/// <param name="declaringType">The type of the declaring object.</param>
		/// <param name="defaultValue">The default value for the property.</param>
		/// <param name="defaultBindingMode">The BindingMode to use on SetBinding() if no BindingMode is given. This parameter is optional. Default is BindingMode.OneWay.</param>
		/// <param name="validateValue">A delegate to be run when a value is set. This parameter is optional. Default is null.</param>
		/// <param name="propertyChanged">A delegate to be run when the value has changed. This parameter is optional. Default is null.</param>
		/// <param name="propertyChanging">A delegate to be run when the value will change. This parameter is optional. Default is null.</param>
		/// <param name="coerceValue">A delegate used to coerce the range of a value. This parameter is optional. Default is null.</param>
		/// <param name="defaultValueCreator">A Func used to initialize default value for reference types.</param>
		/// <returns>A newly created BindableProperty.</returns>
		/// <remarks>
		/// <para>
		/// When using the <paramref name="propertyChanged"/> callback, note that if multiple <see cref="BindableProperty"/> 
		/// instances share the same <see cref="BindingPropertyChangedDelegate"/>, the callback cannot determine which 
		/// specific property triggered the change. Consider using separate callback methods for properties that require 
		/// different handling, or use alternative approaches such as monitoring the <see cref="INotifyPropertyChanged.PropertyChanged"/> 
		/// event which includes the property name.
		/// </para>
		/// </remarks>
		// Always returns an untyped property. Returning BindableProperty<T> for common primitive return types was measured
		// twice and rejected: see docs/design/TypedBindableProperties.md ("Rejected alternatives").
		public static BindableProperty Create(string propertyName, [DynamicallyAccessedMembers(ReturnTypeMembers)] Type returnType, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType, object defaultValue = null, BindingMode defaultBindingMode = BindingMode.OneWay,
											  ValidateValueDelegate validateValue = null, BindingPropertyChangedDelegate propertyChanged = null, BindingPropertyChangingDelegate propertyChanging = null,
											  CoerceValueDelegate coerceValue = null, CreateDefaultValueDelegate defaultValueCreator = null)
		{
			return new BindableProperty(propertyName, returnType, declaringType, defaultValue, defaultBindingMode, validateValue, propertyChanged, propertyChanging, coerceValue,
				defaultValueCreator: defaultValueCreator);
		}

		/// <summary>Creates a new instance of the BindableProperty class for an attached property.</summary>
		/// <param name="propertyName">The name of the BindableProperty.</param>
		/// <param name="returnType">The type of the property.</param>
		/// <param name="declaringType">The type of the declaring object.</param>
		/// <param name="defaultValue">The default value for the property.</param>
		/// <param name="defaultBindingMode">The BindingMode to use on SetBinding() if no BindingMode is given. This parameter is optional. Default is BindingMode.OneWay.</param>
		/// <param name="validateValue">A delegate to be run when a value is set. This parameter is optional. Default is null.</param>
		/// <param name="propertyChanged">A delegate to be run when the value has changed. This parameter is optional. Default is null.</param>
		/// <param name="propertyChanging">A delegate to be run when the value will change. This parameter is optional. Default is null.</param>
		/// <param name="coerceValue">A delegate used to coerce the range of a value. This parameter is optional. Default is null.</param>
		/// <param name="defaultValueCreator">A Func used to initialize default value for reference types.</param>
		/// <returns>A newly created attached BindableProperty.</returns>
		/// <remarks>
		/// <para>
		/// When using the <paramref name="propertyChanged"/> callback, note that if multiple attached <see cref="BindableProperty"/> 
		/// instances share the same <see cref="BindingPropertyChangedDelegate"/>, the callback cannot determine which 
		/// specific property triggered the change. Consider using separate callback methods for properties that require 
		/// different handling.
		/// </para>
		/// </remarks>
		public static BindableProperty CreateAttached(string propertyName, [DynamicallyAccessedMembers(ReturnTypeMembers)] Type returnType, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType, object defaultValue, BindingMode defaultBindingMode = BindingMode.OneWay,
													  ValidateValueDelegate validateValue = null, BindingPropertyChangedDelegate propertyChanged = null, BindingPropertyChangingDelegate propertyChanging = null,
													  CoerceValueDelegate coerceValue = null, CreateDefaultValueDelegate defaultValueCreator = null)
		{
			return CreateAttached(propertyName, returnType, declaringType, defaultValue, defaultBindingMode, validateValue, propertyChanged, propertyChanging, coerceValue, null, false, defaultValueCreator);
		}

		/// <summary>Creates a new instance of the BindableProperty class for attached read-only properties.</summary>
		/// <param name="propertyName">The name of the BindableProperty.</param>
		/// <param name="returnType">The type of the property.</param>
		/// <param name="declaringType">The type of the declaring object.</param>
		/// <param name="defaultValue">The default value for the property.</param>
		/// <param name="defaultBindingMode">The BindingMode to use on SetBinding() if no BindingMode is given. This parameter is optional. Default is BindingMode.OneWay.</param>
		/// <param name="validateValue">A delegate to be run when a value is set. This parameter is optional. Default is null.</param>
		/// <param name="propertyChanged">A delegate to be run when the value has changed. This parameter is optional. Default is null.</param>
		/// <param name="propertyChanging">A delegate to be run when the value will change. This parameter is optional. Default is null.</param>
		/// <param name="coerceValue">A delegate used to coerce the range of a value. This parameter is optional. Default is null.</param>
		/// <param name="defaultValueCreator">A Func used to initialize default value for reference types.</param>
		/// <returns>A newly created attached read-only BindableProperty.</returns>
		/// <remarks>
		/// <para>Attached properties are bindable properties that are bound to an object other than their parent. Often, they are used for child items in tables and grids, where data about the location of an item is maintained by its parent, but must be accessed from the child item itself.</para>
		/// <para>
		/// When using the <paramref name="propertyChanged"/> callback, note that if multiple attached <see cref="BindableProperty"/> 
		/// instances share the same <see cref="BindingPropertyChangedDelegate"/>, the callback cannot determine which 
		/// specific property triggered the change. Consider using separate callback methods for properties that require 
		/// different handling.
		/// </para>
		/// </remarks>
		public static BindablePropertyKey CreateAttachedReadOnly(string propertyName, [DynamicallyAccessedMembers(ReturnTypeMembers)] Type returnType, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType, object defaultValue, BindingMode defaultBindingMode = BindingMode.OneWayToSource,
																 ValidateValueDelegate validateValue = null, BindingPropertyChangedDelegate propertyChanged = null, BindingPropertyChangingDelegate propertyChanging = null,
																 CoerceValueDelegate coerceValue = null, CreateDefaultValueDelegate defaultValueCreator = null)
		{
			return
				new BindablePropertyKey(CreateAttached(propertyName, returnType, declaringType, defaultValue, defaultBindingMode, validateValue, propertyChanged, propertyChanging, coerceValue, null, true,
					defaultValueCreator));
		}

		/// <summary>Creates a new instance of the BindablePropertyKey class.</summary>
		/// <param name="propertyName">The name of the BindableProperty.</param>
		/// <param name="returnType">The type of the property.</param>
		/// <param name="declaringType">The type of the declaring object.</param>
		/// <param name="defaultValue">The default value for the property.</param>
		/// <param name="defaultBindingMode">The BindingMode to use on SetBinding() if no BindingMode is given. This parameter is optional. Default is BindingMode.OneWay.</param>
		/// <param name="validateValue">A delegate to be run when a value is set. This parameter is optional. Default is null.</param>
		/// <param name="propertyChanged">A delegate to be run when the value has changed. This parameter is optional. Default is null.</param>
		/// <param name="propertyChanging">A delegate to be run when the value will change. This parameter is optional. Default is null.</param>
		/// <param name="coerceValue">A delegate used to coerce the range of a value. This parameter is optional. Default is null.</param>
		/// <param name="defaultValueCreator">A Func used to initialize default value for reference types.</param>
		/// <remarks>
		/// <para>
		/// When using the <paramref name="propertyChanged"/> callback, note that if multiple <see cref="BindableProperty"/> 
		/// instances share the same <see cref="BindingPropertyChangedDelegate"/>, the callback cannot determine which 
		/// specific property triggered the change. Consider using separate callback methods for properties that require 
		/// different handling.
		/// </para>
		/// </remarks>
		public static BindablePropertyKey CreateReadOnly(string propertyName, [DynamicallyAccessedMembers(ReturnTypeMembers)] Type returnType, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType, object defaultValue, BindingMode defaultBindingMode = BindingMode.OneWayToSource,
														 ValidateValueDelegate validateValue = null, BindingPropertyChangedDelegate propertyChanged = null, BindingPropertyChangingDelegate propertyChanging = null,
														 CoerceValueDelegate coerceValue = null, CreateDefaultValueDelegate defaultValueCreator = null)
		{
			return
				new BindablePropertyKey(new BindableProperty(propertyName, returnType, declaringType, defaultValue, defaultBindingMode, validateValue, propertyChanged, propertyChanging, coerceValue,
					isReadOnly: true, defaultValueCreator: defaultValueCreator));
		}

		internal static BindableProperty Create(string propertyName, [DynamicallyAccessedMembers(ReturnTypeMembers)] Type returnType, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType, object defaultValue, BindingMode defaultBindingMode, ValidateValueDelegate validateValue,
												BindingPropertyChangedDelegate propertyChanged, BindingPropertyChangingDelegate propertyChanging, CoerceValueDelegate coerceValue, BindablePropertyBindingChanging bindingChanging,
												CreateDefaultValueDelegate defaultValueCreator = null)
		{
			return new BindableProperty(propertyName, returnType, declaringType, defaultValue, defaultBindingMode, validateValue, propertyChanged, propertyChanging, coerceValue, bindingChanging,
				defaultValueCreator: defaultValueCreator);
		}

		// Same ReturnType and DefaultValue as template: its default is already an instance of a value-type ReturnType.
		internal static BindableProperty CreateAttached(string propertyName, BindableProperty template, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType)
			=> new BindableProperty(propertyName, template.ReturnType, declaringType, template.DefaultValue, BindingMode.OneWay, null, null, null, null, null, false, null, isStrict: false);

		internal static BindableProperty CreateAttached(string propertyName, [DynamicallyAccessedMembers(ReturnTypeMembers)] Type returnType, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType, object defaultValue, BindingMode defaultBindingMode, ValidateValueDelegate validateValue,
														BindingPropertyChangedDelegate propertyChanged, BindingPropertyChangingDelegate propertyChanging, CoerceValueDelegate coerceValue, BindablePropertyBindingChanging bindingChanging,
														bool isReadOnly, CreateDefaultValueDelegate defaultValueCreator = null)
		{
			return new BindableProperty(propertyName, returnType, declaringType, defaultValue, defaultBindingMode, validateValue, propertyChanged, propertyChanging, coerceValue, bindingChanging, isReadOnly,
				defaultValueCreator);
		}

		// Set by a strict BindableProperty<T>: object values must already be instances of T, nothing is converted.
		internal readonly bool IsStrict;

		// BindableProperty<T>: the object pipeline invokes the untyped callbacks, which adapt to the typed ones. The delegates
		// are created here and bound to the overrides, so no instantiation carries the delegate construction.
		private protected void UseTypedCallbacks(bool validate, bool propertyChanged, bool propertyChanging, bool coerce, bool defaultValueCreator)
		{
			if (validate)
				ValidateValue = ValidateTypedValue;
			if (propertyChanged)
				PropertyChanged = OnTypedPropertyChanged;
			if (propertyChanging)
				PropertyChanging = OnTypedPropertyChanging;
			if (coerce)
				CoerceValue = CoerceTypedValue;
			if (defaultValueCreator)
				DefaultValueCreator = CreateTypedDefaultValue;
		}

		private protected virtual bool ValidateTypedValue(BindableObject bindable, object value) => true;
		private protected virtual void OnTypedPropertyChanged(BindableObject bindable, object oldValue, object newValue) { }
		private protected virtual void OnTypedPropertyChanging(BindableObject bindable, object oldValue, object newValue) { }
		private protected virtual object CoerceTypedValue(BindableObject bindable, object value) => value;
		private protected virtual object CreateTypedDefaultValue(BindableObject bindable) => null;

		// Set for properties whose value an object holds itself until something stores one (see
		// BindableProperty{T}.InstanceDefault): the default value then depends on the object.
		internal bool HasInstanceDefault { get; private set; }

		private protected virtual object GetInstanceDefault(BindableObject bindable) => DefaultValue;

		// Whether BindableObject.IsSet reports the value an object holds itself as set, as it did when it was stored.
		internal virtual bool IsInstanceDefaultSet(BindableObject bindable) => false;

		// Every property with an instance default, so tooling that lists local values can report them while unstored.
		static BindableProperty[] s_instanceDefaultProperties = Array.Empty<BindableProperty>();

		internal static BindableProperty[] InstanceDefaultProperties => Volatile.Read(ref s_instanceDefaultProperties);

		private protected void RegisterInstanceDefault()
		{
			HasInstanceDefault = true;
			BindableProperty[] current, updated;
			do
			{
				current = Volatile.Read(ref s_instanceDefaultProperties);
				if (Array.IndexOf(current, this) >= 0)
					return;
				updated = new BindableProperty[current.Length + 1];
				current.CopyTo(updated, 0);
				updated[current.Length] = this;
			}
			while (Interlocked.CompareExchange(ref s_instanceDefaultProperties, updated, current) != current);
		}

		private protected virtual bool IsInstanceOfReturnType(object value) => ReturnType.IsInstanceOfType(value);

		/// <summary>
		/// Creates the per-object storage for this property. <see cref="BindableProperty{T}"/> overrides this to store
		/// values unboxed.
		/// </summary>
		/// <param name="bindable">The object the context is for.</param>
		/// <param name="deferDefaultValue">Store <see cref="DefaultValue"/> as a placeholder instead of running
		/// <see cref="DefaultValueCreator"/> (see <see cref="DefersDefaultValueCreation"/>).</param>
		internal virtual BindableObject.BindablePropertyContext CreateContext(BindableObject bindable, bool deferDefaultValue = false)
		{
			var defaultValueCreator = DefaultValueCreator;
			var context = new BindableObject.ObjectBindablePropertyContext { Property = this };
			context.Store.SetValue(SetterSpecificity.DefaultValue, defaultValueCreator != null && !deferDefaultValue ? defaultValueCreator(bindable) : DefaultValue);

			if (defaultValueCreator != null)
				context.Attributes = deferDefaultValue
					? BindableObject.BindableContextAttributes.IsDefaultValueCreated | BindableObject.BindableContextAttributes.IsDefaultValueDeferred
					: BindableObject.BindableContextAttributes.IsDefaultValueCreated;

			return context;
		}

		/// <summary>Stores a value that was already converted, validated and coerced by the object pipeline.</summary>
		internal virtual void SetCoercedValue(BindableObject bindable, BindableObject.BindablePropertyContext context, object value, Internals.SetValueFlags attributes, BindableObject.SetValuePrivateFlags privateAttributes, SetterSpecificity specificity, (BindingBase Binding, object RequestedValue, int SourceVersion) bindingUpdate)
			=> bindable.SetValueCoreAfterCoerce(this, context, value, attributes, privateAttributes, specificity, bindingUpdate: bindingUpdate);

		// Only typed contexts get here: BindableProperty<T> clears its unboxed values.
		internal virtual void ClearTypedValue(BindableObject bindable, BindableObject.BindablePropertyContext context, SetterSpecificity specificity)
			=> throw new InvalidOperationException();

		internal object GetDefaultValue(BindableObject bindable)
		{
			if (DefaultValueCreator != null)
				return DefaultValueCreator(bindable);

			return HasInstanceDefault ? GetInstanceDefault(bindable) : DefaultValue;
		}

		internal bool TryConvert(ref object value)
		{
			Type returnType = ReturnType;

			if (value == null)
				return !returnType.IsValueType || returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Nullable<>);

			Type valueType = value.GetType();

			// already the same type, no need to convert
			if (returnType == valueType)
				return true;

			// A public BindableProperty<T> is strict: no implicit conversions, only instances of T.
			if (IsStrict)
				return IsInstanceOfReturnType(value);

			// Dont support arbitrary IConvertible by limiting which types can use this
			if (SimpleConvertTypes.TryGetValue(valueType, out Type[] convertibleTo) && Array.IndexOf(convertibleTo, returnType) != -1)
			{
				value = Convert.ChangeType(value, returnType);
				return true;
			}

			Type targetType = Nullable.GetUnderlyingType(returnType) ?? returnType;

			if (KnownTypeConverters.TryGetValue(targetType, out TypeConverter typeConverterTo) && typeConverterTo.CanConvertFrom(valueType))
			{
				value = typeConverterTo.ConvertFromInvariantString(Convert.ToString(value, CultureInfo.InvariantCulture));
				return true;
			}
			if (returnType.IsAssignableFrom(valueType) && value is not IWrappedValue)
				return true;

			if (TypeConversionHelper.TryConvert(value, returnType, out var convertedValue))
			{
				value = convertedValue;
				return true;
			}
			if (KnownIValueConverters.TryGetValue(returnType, out IValueConverter valueConverter))
			{
				value = valueConverter.Convert(value, returnType, null, CultureInfo.CurrentUICulture);
				return true;
			}

			return false;
		}

		internal delegate void BindablePropertyBindingChanging(BindableObject bindable, BindingBase oldValue, BindingBase newValue);
	}
}
