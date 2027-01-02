#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;

namespace Microsoft.Maui.Controls
{
	[RequiresUnreferencedCode(TrimmerConstants.StringPathBindingWarning, Url = TrimmerConstants.ExpressionBasedBindingsDocsUrl)]
	internal sealed class BindingExpression
	{
		internal const string PropertyNotFoundErrorMessage = "'{0}' property not found on '{1}', target property: '{2}.{3}'";
		internal const string CannotConvertTypeErrorMessage = "'{0}' cannot be converted to type '{1}'";
		internal const string ParseIndexErrorMessage = "'{0}' could not be parsed as an index for a '{1}'";
		internal const string ApplyingRelativeSourceBindingErrorMessage = "Applying relative source binding ('{0}') failed due to {1}";
		internal const string GetterExceptionErrorMessage = "Exception thrown from getter: {0}";
		internal const string SetterExceptionErrorMessage = "Exception thrown from setter: {0}";
		internal const string ReadOnlySourceErrorMessage = "Cannot set value on the source object.";
		internal const string ConverterExceptionErrorMessage = "Exception thrown from converter: {0}";
		internal const string PreserveReflectionBindingExceptionsSwitch = "Microsoft.Maui.Controls.PreserveReflectionBindingExceptions";

		readonly List<BindingExpressionPart> _parts = new List<BindingExpressionPart>();

		BindableProperty _targetProperty;
		WeakReference<object> _weakSource;
		WeakReference<BindableObject> _weakTarget;
		// Cleared wrappers are retained, so their presence no longer indicates an active binding.
		bool _isApplied;
		RelativeSourceAncestryChain _ancestryChain;
		SetterSpecificity _specificity;

		internal BindingExpression(BindingBase binding, string path)
		{
			Binding = binding ?? throw new ArgumentNullException(nameof(binding));
			Path = path ?? throw new ArgumentNullException(nameof(path));

			ParsePath();
		}

		internal BindingBase Binding { get; }

		internal string Path { get; }

		/// <summary>
		///     Applies the binding expression to a previously set source and target.
		/// </summary>
		internal void Apply(bool fromTarget = false)
		{
			if (!_isApplied)
				return;

			if (_weakTarget?.TryGetTarget(out BindableObject target) != true)
			{
				Unapply();
				return;
			}

			if (_weakSource?.TryGetTarget(out var source) == true && _targetProperty != null)
				ApplyCore(source, target, _targetProperty, fromTarget, _specificity);
		}

		internal void ApplyCoercedValue(object source, object owner)
		{
			if (HasSource(source) && _weakTarget.TryGetTarget(out var target))
				ApplyCore(source, target, _targetProperty, true, _specificity, owner);
		}

		bool HasSource(object source)
			=> _weakSource != null && _weakSource.TryGetTarget(out var currentSource) && ReferenceEquals(currentSource, source);

		/// <summary>
		///     Applies the binding expression to a new source or target.
		/// </summary>
		internal void Apply(object sourceObject, BindableObject target, BindableProperty property, SetterSpecificity specificity)
		{
			if (Binding is Binding { Source: var source, DataType: Type dataType })
			{
				// Skip the type-mismatch check when an explicit concrete Source is provided (e.g. Source={x:Reference}).
				// In a DataTemplate, x:DataType describes the item context - not the type of the referenced element.
				// RelativeBindingSource is excluded: a mismatch against its source type must still be reported.
				bool skipTypeMismatchCheck = source is not null && source is not RelativeBindingSource;
				if (!skipTypeMismatchCheck && sourceObject != null && !dataType.IsAssignableFrom(sourceObject.GetType()))
				{
					if (RuntimeFeature.EnableMauiDiagnostics)
						BindingDiagnostics.SendBindingFailure(Binding, "Binding", $"Mismatch between the specified x:DataType ({dataType}) and the current binding context ({sourceObject.GetType()}).");
					sourceObject = null;
				}
			}

			_targetProperty = property;
			_specificity = specificity;

			if (_weakTarget != null && _weakTarget.TryGetTarget(out BindableObject prevTarget) && !ReferenceEquals(prevTarget, target))
				throw new InvalidOperationException("Binding instances cannot be reused");

			if (_weakSource != null && _weakSource.TryGetTarget(out var previousSource) && !ReferenceEquals(previousSource, sourceObject))
				throw new InvalidOperationException("Binding instances cannot be reused");

			WeakReferenceExtensions.SetWeakTarget(ref _weakSource, sourceObject);
			WeakReferenceExtensions.SetWeakTarget(ref _weakTarget, target);
			_isApplied = true;

			ApplyCore(sourceObject, target, property, false, specificity);
		}

		internal void Unapply()
		{
			DisconnectSource();
			WeakReferenceExtensions.SetWeakTarget(ref _weakTarget, null);
			_isApplied = false;

			ClearAncestryChangeSubscriptions();
		}

		void DisconnectSource()
		{
			WeakReferenceExtensions.SetWeakTarget(ref _weakSource, null);
			for (var i = 0; i < _parts.Count - 1; i++)
				_parts[i].Unsubscribe();
		}

		/// <summary>
		///     Applies the binding expression to a previously set source or target.
		/// </summary>
		void ApplyCore(object sourceObject, BindableObject target, BindableProperty property, bool fromTarget, SetterSpecificity specificity, object expectedOwner = null)
		{
			BindingMode mode = Binding.GetRealizedMode(_targetProperty);
			if ((mode == BindingMode.OneWay || mode == BindingMode.OneTime) && fromTarget)
				return;

			bool needsGetter = (mode == BindingMode.TwoWay && !fromTarget) || mode == BindingMode.OneWay || mode == BindingMode.OneTime;
			bool needsSetter = !needsGetter && ((mode == BindingMode.TwoWay && fromTarget) || mode == BindingMode.OneWayToSource);

			object current = sourceObject;
			BindingExpressionPart part = null;
			List<(BindingExpressionPart Part, object Receiver)> structWriteBack = null;

			for (var i = 0; i < _parts.Count; i++)
			{
				part = _parts[i];

				if (!part.IsSelf && current != null)
				{
					// Allow the object instance itself to provide its own TypeInfo 
					var reflectable = current as IReflectableType;
					TypeInfo currentType = reflectable != null ? reflectable.GetTypeInfo() : current.GetType().GetTypeInfo();
					// A failed lookup is remembered per source type, so repeated updates don't walk the type hierarchy again.
					if (part.LastGetter is { } lastGetter
						? !lastGetter.DeclaringType.GetTypeInfo().IsAssignableFrom(currentType)
						: !ReferenceEquals(part.LookupType, currentType))
						SetupPart(currentType, part, reflectable != null);

					if (i < _parts.Count - 1)
					{
						var receiver = current;
						bool found;
						try
						{
							found = part.TryGetValue(receiver, out current);
						}
						catch (Exception ex) when (ReportException(ex, GetterExceptionErrorMessage, current, target, property))
						{
							throw;
						}

						if (needsSetter && (structWriteBack is { Count: > 0 } || part.AttachedProperty?.ReturnType.IsValueType == true))
						{
							if (!found)
							{
								if (current != null && RuntimeFeature.EnableMauiDiagnostics)
									BindingDiagnostics.SendBindingFailure(Binding, receiver, target, property, "Binding", PropertyNotFoundErrorMessage, part.Content, receiver, target.GetType(), property.PropertyName);
								return;
							}

							if (current != null && (part.AttachedProperty?.ReturnType ?? part.LastGetter.ReturnType).IsValueType)
							{
								// Don't mutate a box that the getter may have returned from storage.
								current = RuntimeHelpers.GetObjectValue(current);
								(structWriteBack ??= new()).Add((part, receiver));
							}
							else
							{
								// Changes beyond a reference boundary don't require rewriting the outer struct.
								structWriteBack?.Clear();
							}
						}
					}
				}

				if (!part.IsSelf
					&& current != null
					&& ((needsGetter && part.LastGetter == null)
						|| (needsSetter && part.NextPart == null && part.LastSetter == null)))
				{
					// Report a missing property once until the part is looked up again on another source type.
					if (RuntimeFeature.EnableMauiDiagnostics && !part.MissingPropertyReported)
					{
						part.MissingPropertyReported = true;
						BindingDiagnostics.SendBindingFailure(Binding, current, target, property, "Binding", PropertyNotFoundErrorMessage, part.Content, current, target.GetType(), property.PropertyName);
					}
					break;
				}

				if (part.NextPart != null && (mode == BindingMode.OneWay || mode == BindingMode.TwoWay)
					&& current is INotifyPropertyChanged inpc)
					part.Subscribe(inpc, target, property);
			}

			Debug.Assert(part != null, "There should always be at least the self part in the expression.");

			if (needsGetter)
			{
				bool found;
				object value;
				try
				{
					found = part.TryGetValue(current, out value);
				}
				catch (Exception ex) when (ReportException(ex, GetterExceptionErrorMessage, current, target, property))
				{
					throw;
				}

				bool isSubstitute = true;
				if (found || part.IsSelf)
				{
					try
					{
						value = Binding.GetSourceValue(value, property.ReturnType, out isSubstitute);
					}
					catch (Exception ex) when (ReportException(ex, ConverterExceptionErrorMessage, current, target, property))
					{
						throw;
					}
				}
				else
					value = Binding.FallbackValue ?? property.GetDefaultValue(target);

				// The converter returned Binding.DoNothing: don't update the target
				if (ReferenceEquals(value, MultiBinding.DoNothing))
				{
					(target as DatePicker)?.CancelPendingDateRangeBinding(property, Binding);
					return;
				}

				if (!BindingExpressionHelper.TryConvert(ref value, property, property.ReturnType, true))
				{
					if (RuntimeFeature.EnableMauiDiagnostics)
						BindingDiagnostics.SendBindingFailure(Binding, current, target, property, "Binding", CannotConvertTypeErrorMessage, value, property.ReturnType);
					return;
				}

				var coercibleBinding = !isSubstitute && mode == BindingMode.TwoWay && property.CoercesValues ? Binding : null;
				if (coercibleBinding is not null && target.GetContext(property) is { } context &&
					target.BeginCoercibleBindingWrite(context, out var original))
				{
					// Validated here, so that a value that validation rejects isn't mistaken for a coerced one.
					if (!target.ValidateValue(property, value))
						return;

					target.SetValueCore(property, value, SetValueFlags.ClearDynamicResource, BindableObject.SetValuePrivateFlags.Converted | BindableObject.SetValuePrivateFlags.Validated, specificity);
					// User code in a coercion callback can change the source of the binding.
					if (_weakSource?.TryGetTarget(out var source) == true && ReferenceEquals(source, sourceObject))
						target.EndCoercibleBindingWrite(context, Binding, specificity, original, value);
				}
				else
					target.SetValueCore(property, value, SetValueFlags.ClearDynamicResource, BindableObject.SetValuePrivateFlags.Converted, specificity, refreshOnQueue: coercibleBinding);
			}
			else if (needsSetter && part.LastSetter != null && current != null)
			{
				if (structWriteBack != null)
				{
					foreach (var (writeBackPart, receiver) in structWriteBack)
					{
						if (writeBackPart.LastSetter != null)
							continue;

						if (RuntimeFeature.EnableMauiDiagnostics)
							BindingDiagnostics.SendBindingFailure(Binding, receiver, target, property, "Binding", PropertyNotFoundErrorMessage, writeBackPart.Content, receiver, target.GetType(), property.PropertyName);
						return;
					}
				}

				object value;
				try
				{
					value = Binding.GetTargetValue(target.GetValue(property), part.SetterType);
				}
				catch (Exception ex) when (ReportException(ex, ConverterExceptionErrorMessage, current, target, property))
				{
					throw;
				}

				// The converter returned Binding.DoNothing: don't update the source
				if (ReferenceEquals(value, MultiBinding.DoNothing))
					return;

				if (!BindingExpressionHelper.TryConvert(ref value, property, part.SetterType, false))
				{
					if (RuntimeFeature.EnableMauiDiagnostics)
						BindingDiagnostics.SendBindingFailure(Binding, current, target, property, "Binding", CannotConvertTypeErrorMessage, value, part.SetterType);
					return;
				}

				try
				{
					part.InvokeSetter(current, value);
					for (var i = (structWriteBack?.Count ?? 0) - 1; i >= 0; i--)
					{
						var (writeBackPart, receiver) = structWriteBack[i];
						var modifiedValue = current;
						current = receiver;
						writeBackPart.InvokeSetter(current, modifiedValue);
					}
				}
				catch (Exception ex) when (ReportException(ex, SetterExceptionErrorMessage, current, target, property))
				{
					throw;
				}
			}
		}

		// An exception filter that reports an exception thrown by user code and lets it propagate unchanged.
		[MethodImpl(MethodImplOptions.NoInlining)]
		bool ReportException(Exception ex, string message, object source, BindableObject target, BindableProperty property)
		{
			if (RuntimeFeature.EnableMauiDiagnostics)
				BindingDiagnostics.SendBindingFailure(Binding, source, target, property, "Binding", message, ex.Message);
			return false;
		}

		void ParsePath()
		{
			ReadOnlySpan<char> p = Path.AsSpan().Trim();

			var last = new BindingExpressionPart(this, ".");
			_parts.Add(last);

			if (p[0] == '.')
			{
				if (p.Length == 1)
					return;

				p = p.Slice(1);
			}

			// Attached property parts, e.g. "(Grid.Row)", contain dots that don't separate parts.
			if (p.IndexOf('(') < 0)
			{
				foreach (Range range in p.Split('.'))
					AddPart(p[range], ref last);
				return;
			}

			int start = 0;
			for (var i = 0; i < p.Length; i++)
			{
				var c = p[i];
				if (c == '(' && p.Slice(start, i - start).Trim().IsEmpty)
				{
					int close = p.Slice(i + 1).IndexOf(')');
					if (close < 0)
						throw new FormatException("Attached property part did not contain matching parentheses");
					i += close + 1;
				}
				else if (c == '.')
				{
					AddPart(p.Slice(start, i - start), ref last);
					start = i + 1;
				}
			}
			AddPart(p.Slice(start), ref last);
		}

		void AddPart(ReadOnlySpan<char> part, ref BindingExpressionPart last)
		{
			part = part.Trim();
			if (part.IsEmpty)
				throw new FormatException("Path contains an empty part");

			BindingExpressionPart indexer = null;

			// Skip the "(Type.Property)" of an attached property part when looking for its indexer.
			int searchFrom = part[0] == '(' ? part.IndexOf(')') + 1 : 0;
			int lbIndex = part.Slice(searchFrom).IndexOf('[');
			if (lbIndex != -1)
			{
				lbIndex += searchFrom;
				int rbIndex = part.Length - 1;
				if (part[rbIndex] != ']')
					throw new FormatException("Indexer did not contain closing bracket");

				int argLength = rbIndex - lbIndex - 1;
				if (argLength == 0)
					throw new FormatException("Indexer did not contain arguments");

				string argString = part.Slice(lbIndex + 1, argLength).ToString();
				indexer = new BindingExpressionPart(this, argString, true);

				part = part.Slice(0, lbIndex).Trim();
			}
			if (part.Length > 0)
			{
				// A single-part path without surrounding whitespace can reuse the original string
				var next = new BindingExpressionPart(this, part.Length == Path.Length ? Path : part.ToString());
				last.NextPart = next;
				_parts.Add(next);
				last = next;
			}
			if (indexer != null)
			{
				last.NextPart = indexer;
				_parts.Add(indexer);
				last = indexer;
			}
		}

		PropertyInfo GetIndexer(TypeInfo sourceType, string indexerName, string content)
		{
			if (int.TryParse(content, out _))
			{ //try to find an indexer taking an int
				foreach (var pi in sourceType.DeclaredProperties)
				{
					if (pi.Name != indexerName)
						continue;
					if (pi.CanRead && pi.GetMethod.GetParameters()[0].ParameterType == typeof(int))
						return pi;
					if (pi.CanWrite && pi.SetMethod.ReturnType == typeof(int))
						return pi;
				}
			}


			//property isn't an int, or there wasn't any int indexer
			foreach (var pi in sourceType.DeclaredProperties)
			{
				if (pi.Name != indexerName)
					continue;
				if (pi.CanRead && pi.GetMethod.GetParameters()[0].ParameterType == typeof(string))
					return pi;
				if (pi.CanWrite && pi.SetMethod.ReturnType == typeof(string))
					return pi;
			}

			//try to find an indexer taking an enum that matches the content
			foreach (var pi in sourceType.DeclaredProperties)
			{
				if (pi.Name != indexerName)
					continue;
				var paramType = pi.CanRead ? pi.GetMethod.GetParameters()[0].ParameterType : null;
				if (paramType != null && paramType.IsEnum && Enum.IsDefined(paramType, content))
					return pi;
			}

			//try to fallback to an object indexer
			foreach (var pi in sourceType.DeclaredProperties)
			{
				if (pi.Name != indexerName)
					continue;
				if (pi.CanRead && pi.GetMethod.GetParameters()[0].ParameterType == typeof(object))
					return pi;
				if (pi.CanWrite && pi.SetMethod.ReturnType == typeof(object))
					return pi;
			}

			//defined on a base class ?
			if (sourceType.BaseType is Type baseT && GetIndexer(baseT.GetTypeInfo(), indexerName, content) is PropertyInfo p)
				return p;

			//defined on an interface ?
			foreach (var face in sourceType.ImplementedInterfaces)
			{
				if (GetIndexer(face.GetTypeInfo(), indexerName, content) is PropertyInfo pi)
					return pi;
			}

			return null;
		}

		PropertyInfo GetProperty(TypeInfo sourceType, string propertyName)
		{
			// First, check the type and its base classes
			TypeInfo type = sourceType;
			do
			{
				var property = type.GetDeclaredProperty(propertyName);
				if (property != null)
					return property;
			} while ((type = type.BaseType?.GetTypeInfo()) != null);

			// If not found, check implemented interfaces (for interface-inherited properties like IReadOnlyList<T>.Count)
			foreach (var iface in sourceType.ImplementedInterfaces)
			{
				var property = GetProperty(iface.GetTypeInfo(), propertyName);
				if (property != null)
					return property;
			}

			return null;
		}


		void SetupPart(TypeInfo sourceType, BindingExpressionPart part, bool usesCustomReflection)
		{
			part.Arguments = null;
			part.LastGetter = null;
			part.LastSetter = null;
			part.UsesCustomReflection = usesCustomReflection;
			// Read the switch once per resolved accessor: AppContext.TryGetSwitch takes a lock and costs more than the reflective call itself.
			part.PreserveInvocationExceptions = AppContext.TryGetSwitch(PreserveReflectionBindingExceptionsSwitch, out var preserve) && preserve;
			// Custom reflection can return a different set of properties for the same TypeInfo, so its lookups aren't reused.
			part.LookupType = usesCustomReflection ? null : sourceType;
			part.MissingPropertyReported = false;

			if (part.IsAttached)
			{
				SetupAttachedPart(sourceType, part);
				return;
			}

			PropertyInfo property = null;
			if (part.IsIndexer)
			{
				if (sourceType.IsArray)
				{
					if (!int.TryParse(part.Content, out var index))
					{
						if (RuntimeFeature.EnableMauiDiagnostics)
							BindingDiagnostics.SendBindingFailure(Binding, "Binding", ParseIndexErrorMessage, part.Content, sourceType);
					}
					else
						part.Arguments = new object[] { index };

					part.LastGetter = sourceType.GetDeclaredMethod("Get");
					part.LastSetter = sourceType.GetDeclaredMethod("Set");
					part.SetterType = sourceType.GetElementType();
				}

				string indexerName = "Item";
				var defaultMemberAttribute = (DefaultMemberAttribute)sourceType.GetCustomAttribute(typeof(DefaultMemberAttribute), true);
				if (defaultMemberAttribute != null)
				{
					indexerName = defaultMemberAttribute.MemberName;
				}

				part.IndexerName = indexerName;

				property = GetIndexer(sourceType, indexerName, part.Content);

				if (property != null)
				{
					ParameterInfo parameter = null;
					ParameterInfo[] array = property.GetIndexParameters();

					if (array.Length > 0)
						parameter = array[0];

					if (parameter != null)
					{
						try
						{
							object arg;
							if (parameter.ParameterType.IsEnum)
							{
								// Handle enum types - parse the string to enum
								arg = Enum.Parse(parameter.ParameterType, part.Content);
							}
							else
							{
								arg = Convert.ChangeType(part.Content, parameter.ParameterType, CultureInfo.InvariantCulture);
							}
							part.Arguments = new[] { arg };
						}
						catch (FormatException)
						{
						}
						catch (InvalidCastException)
						{
						}
						catch (OverflowException)
						{
						}
						catch (ArgumentException)
						{
							// Enum.Parse throws ArgumentException for invalid enum values
						}
					}
				}
			}
			else
			{
				property = GetProperty(sourceType, part.Content);
			}
			if (property != null)
			{
				var propertyType = property.PropertyType;

				if (property is { CanRead: true, GetMethod: { IsPublic: true, IsStatic: false } propertyGetMethod })
				{
					part.LastGetter = propertyGetMethod;
				}

				if (property is { CanWrite: true, SetMethod: { IsPublic: true, IsStatic: false } propertySetMethod })
				{
					part.LastSetter = propertySetMethod;
					part.SetterType = propertyType;

					if (Binding.AllowChaining)
					{
						FieldInfo bindablePropertyField = sourceType.GetDeclaredField(part.Content + "Property");
						if (bindablePropertyField != null && typeof(BindableProperty).IsAssignableFrom(bindablePropertyField.FieldType) && sourceType.ImplementedInterfaces.Contains(typeof(IElementController)))
						{
							MethodInfo setValueMethod = typeof(IElementController).GetMethod(nameof(IElementController.SetValueFromRenderer), new[] { typeof(BindableProperty), typeof(object) });
							if (setValueMethod != null)
							{
								part.LastSetter = setValueMethod;
								part.IsBindablePropertySetter = true;
								part.BindablePropertyField = bindablePropertyField.GetValue(null);
							}
						}
					}
				}

				if (part.NextPart != null && propertyType.IsGenericType && propertyType.IsValueType)
				{
					Type genericTypeDefinition = propertyType.GetGenericTypeDefinition();
					if ((genericTypeDefinition == typeof(ValueTuple<>)
						|| genericTypeDefinition == typeof(ValueTuple<,>)
						|| genericTypeDefinition == typeof(ValueTuple<,,>)
						|| genericTypeDefinition == typeof(ValueTuple<,,,>)
						|| genericTypeDefinition == typeof(ValueTuple<,,,,>)
						|| genericTypeDefinition == typeof(ValueTuple<,,,,,>)
						|| genericTypeDefinition == typeof(ValueTuple<,,,,,,>)
						|| genericTypeDefinition == typeof(ValueTuple<,,,,,,,>))
						&& property.GetCustomAttribute(typeof(TupleElementNamesAttribute)) is TupleElementNamesAttribute tupleEltNames)
					{
						//modify the nextPart to access the tuple item via the ITuple indexer
						var nextPart = part.NextPart;
						var name = nextPart.Content;
						var index = tupleEltNames.TransformNames.IndexOf(name);
						if (index >= 0)
						{
							nextPart.IsIndexer = true;
							nextPart.Content = index.ToString();
						}
					}
				}
			}
		}

		static readonly MethodInfo s_getValueMethod = typeof(BindableObject).GetMethod(nameof(BindableObject.GetValue), new[] { typeof(BindableProperty) });
		static readonly MethodInfo s_setValueMethod = typeof(BindableObject).GetMethod(nameof(BindableObject.SetValue), new[] { typeof(BindableProperty), typeof(object) });

		void SetupAttachedPart(TypeInfo sourceType, BindingExpressionPart part)
		{
			part.IsBindablePropertySetter = false;
			if (!typeof(BindableObject).IsAssignableFrom(sourceType))
				return;

			var property = part.AttachedProperty ??= ResolveAttachedProperty(part.AttachedOwnerTypeName, part.AttachedPropertyName);
			if (property is null)
				return;

			part.AttachedPropertyName = property.PropertyName;
			part.Arguments = new object[] { property };
			part.LastGetter = s_getValueMethod;
			if (!property.IsReadOnly)
			{
				part.LastSetter = s_setValueMethod;
				part.SetterType = property.ReturnType;
				part.IsBindablePropertySetter = true;
				part.BindablePropertyField = property;
			}
		}

		BindableProperty ResolveAttachedProperty(string ownerTypeName, string propertyName)
		{
			Type ownerType = null;
			if (Binding is Binding { AttachedPropertyOwnerTypes: { } ownerTypes })
				ownerTypes.TryGetValue(ownerTypeName, out ownerType);

			// Without a XAML type resolver, unprefixed owners are looked up among the Microsoft.Maui.Controls types.
			if (ownerType is null && !ownerTypeName.Contains(':', StringComparison.Ordinal))
				ownerType = typeof(BindableObject).Assembly.GetType($"{typeof(BindableObject).Namespace}.{ownerTypeName}");

			return ownerType?.GetField($"{propertyName}Property", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)?.GetValue(null) as BindableProperty;
		}

		// SubscribeToAncestryChanges, ClearAncestryChangeSubscriptions and
		// OnElementParentSet are used with RelativeSource ancestor-type bindings, to detect when
		// there has been an ancestry change requiring re-applying the binding, and to minimize
		// re-applications especially during visual tree building.
		internal void SubscribeToAncestryChanges(BindableObject target, List<Element> chain, bool includeBindingContext, bool rootIsSource)
		{
			_ancestryChain ??= new RelativeSourceAncestryChain(OnElementParentSet, OnElementBindingContextChanged);
			_ancestryChain.Subscribe(chain, includeBindingContext, rootIsSource);
		}

		void ClearAncestryChangeSubscriptions()
			=> _ancestryChain?.Clear();

		void OnElementBindingContextChanged(object sender, EventArgs e)
		{
			if (!(sender is Element elem) ||
				!(this.Binding is Binding binding))
				return;

			BindableObject target = null;
			if (_weakTarget?.TryGetTarget(out target) != true)
				return;

			// A binding that sets its own target's context must not refresh in response to that write.
			if (ReferenceEquals(elem, target) && _targetProperty == BindableObject.BindingContextProperty)
				return;

			object currentSource = null;
			if (_weakSource?.TryGetTarget(out currentSource) == true)
			{
				// make sure that this isn't just a repeat notice
				// from someone else in the chain about our already-resolved 
				// binding source
				if (object.ReferenceEquals(currentSource, elem.BindingContext))
					return;
			}

			binding.Unapply();
			binding.Apply(null, target, _targetProperty, false, _specificity);
		}

		void OnElementParentSet(object sender, EventArgs e)
		{
			if (!(sender is Element elem) ||
				!(this.Binding is Binding binding))
				return;

			BindableObject target = null;
			if (_weakTarget?.TryGetTarget(out target) != true)
				return;

			if (_ancestryChain is null)
				return;

			var relativeSource = binding.Source as RelativeBindingSource;
			switch (_ancestryChain.OnParentSet(elem, relativeSource))
			{
				case RelativeSourceAncestryChain.ParentChange.Invalid:
					binding.Unapply();
					break;
				case RelativeSourceAncestryChain.ParentChange.Truncated:
					// Force the binding expression to resolve to null
					// for now, until someone in the chain gets a new
					// non-null parent.
					DisconnectSource();
					ApplyCore(null, target, _targetProperty, false, _specificity);
					break;
				case RelativeSourceAncestryChain.ParentChange.Extended:
					binding.ApplyRelativeSourceBinding(relativeSource, elem, target, _targetProperty, _specificity, ancestryAlreadyUpdated: true);
					break;
				default:
					binding.Unapply();
					binding.Apply(null, target, _targetProperty, false, _specificity);
					break;
			}
		}

		private sealed class BindingPair
		{
			public BindingPair(BindingExpressionPart part, object source, bool isLast)
			{
				Part = part;
				Source = source;
				IsLast = isLast;
			}

			public bool IsLast { get; set; }

			public BindingExpressionPart Part { get; private set; }

			public object Source { get; private set; }
		}

		internal sealed class WeakPropertyChangedProxy : WeakEventProxy<INotifyPropertyChanged, PropertyChangedEventHandler>
		{
			readonly PropertyChangedEventHandler _propertyChangedHandler;
			EventHandler _bindingContextChangedHandler;

			public WeakPropertyChangedProxy() => _propertyChangedHandler = OnPropertyChanged;

			public WeakPropertyChangedProxy(INotifyPropertyChanged source, PropertyChangedEventHandler listener)
				: this()
			{
				Subscribe(source, listener);
			}

			public override void Subscribe(INotifyPropertyChanged source, PropertyChangedEventHandler listener)
			{
				// Detach from a previous source without clearing the weak references, so resubscribing reuses them.
				if (TryGetSource(out var oldSource))
					DetachFrom(oldSource);

				source.PropertyChanged += _propertyChangedHandler;
				if (source is BindableObject bo)
					bo.BindingContextChanged += _bindingContextChangedHandler ??= OnBCChanged;

				base.Subscribe(source, listener);
			}

			internal void Subscribe(INotifyPropertyChanged source, PropertyChangedEventHandler listener, BindableObject target, BindableProperty property)
			{
				if (target is DatePicker picker && DatePicker.IsDateRangeBindingProperty(property))
				{
					base.Subscribe(source, listener);
					_dateRangeGroup = picker.GetDateRangeBindingGroup(source);
					_dateRangeGroup.Add(this, source);
				}
				else
				{
					Subscribe(source, listener);
				}
			}

			internal bool IsGrouped => _dateRangeGroup != null;

			public override void Unsubscribe()
			{
				if (_dateRangeGroup is { } group)
				{
					_dateRangeGroup = null;
					group.Remove(this);
					base.Unsubscribe();
					return;
				}

				if (TryGetSource(out var source))
					DetachFrom(source);

				base.Unsubscribe();
			}

			/// <summary>Unsubscribes, keeping the weak references for the next <see cref="Subscribe"/>.</summary>
			/// <remarks>Do not use during finalizer cleanup; use <see cref="Unsubscribe"/> instead.</remarks>
			public void Detach()
			{
				if (TryGetSource(out var source))
					DetachFrom(source);

				ClearTargets();
			}

			void DetachFrom(INotifyPropertyChanged source)
			{
				source.PropertyChanged -= _propertyChangedHandler;
				if (source is BindableObject bo && _bindingContextChangedHandler is not null)
					bo.BindingContextChanged -= _bindingContextChangedHandler;
			}

			void OnPropertyChanged(object sender, PropertyChangedEventArgs e)
			{
				if (TryGetHandler(out var handler))
					handler(sender, e);
				else
					Unsubscribe();
			}

			void OnBCChanged(object sender, EventArgs e)
			{
				OnPropertyChanged(sender, BindableObject.BindingContextProperty.ChangedEventArgs);
			}

			// One weak subscription per source allows all three range bindings to see the same notification.
			internal sealed class DateRangeBindingGroup(DatePicker target)
			{
				readonly List<WeakPropertyChangedProxy> _listeners = new();
				readonly WeakPropertyChangedProxy _proxy = new();
				PropertyChangedEventHandler _handler;

				internal void Add(WeakPropertyChangedProxy listener, INotifyPropertyChanged source)
				{
					lock (_listeners)
					{
						_listeners.Add(listener);
						if (_listeners.Count == 1)
							_proxy.Subscribe(source, _handler ??= OnPropertyChanged);
					}
				}

				internal void Remove(WeakPropertyChangedProxy listener)
				{
					lock (_listeners)
					{
						_listeners.Remove(listener);
						if (_listeners.Count == 0)
							_proxy.Unsubscribe();
					}
				}

				void OnPropertyChanged(object sender, PropertyChangedEventArgs args)
				{
					target.Dispatcher.DispatchIfRequired(() =>
					{
						WeakPropertyChangedProxy[] listeners;
						lock (_listeners)
							listeners = _listeners.ToArray();

						target.ApplyDateRangeBindings(() =>
						{
							foreach (var listener in listeners)
							{
								if (ReferenceEquals(listener._dateRangeGroup, this))
									listener.OnPropertyChanged(sender, args);
							}
						});
					});
				}
			}
		}

		private sealed class BindingExpressionPart
		{
			[ThreadStatic]
			static object[] s_singleSetterArgument;
			[ThreadStatic]
			static object[] s_pairSetterArguments;

			readonly BindingExpression _expression;
			// Cached so source change notifications don't allocate a delegate each time.
			Action _applyAction;
			// The proxy holds the handler weakly, so this field keeps it alive while the part is.
			PropertyChangedEventHandler _changeHandler;
			WeakPropertyChangedProxy _listener;
			// Unsubscribes _listener once this part is collected; created only for parts that subscribe.
			WeakEventProxyFinalizer _listenerFinalizer;

			public BindingExpressionPart(BindingExpression expression, string content, bool isIndexer = false)
			{
				_expression = expression;
				IsSelf = content == Maui.Controls.Binding.SelfPath;
				Content = content;
				IsIndexer = isIndexer;

				if (!isIndexer && content.Length > 2 && content[0] == '(' && content[^1] == ')')
				{
					var member = content.AsSpan(1, content.Length - 2).Trim();
					var lastDot = member.LastIndexOf('.');
					if (lastDot <= 0 || lastDot == member.Length - 1)
						throw new FormatException($"Attached property part '{content}' must be of the form '(Type.Property)'");

					IsAttached = true;
					AttachedOwnerTypeName = member.Slice(0, lastDot).Trim().ToString();
					AttachedPropertyName = member.Slice(lastDot + 1).Trim().ToString();
				}
			}

			public void Subscribe(INotifyPropertyChanged handler, BindableObject target, BindableProperty property)
			{
				var listener = _listener;
				if (listener is null)
				{
					_listener = listener = new WeakPropertyChangedProxy();
					WeakEventProxyFinalizer.Track(ref _listenerFinalizer, listener);
				}
				else if (listener.TryGetSource(out var source) && ReferenceEquals(handler, source))
				{
					// Already subscribed
					return;
				}

				// Subscribe detaches the proxy from any previous source.
				listener.Subscribe(handler, _changeHandler ??= PropertyChanged);
			}

			public void Unsubscribe() => _listener?.Detach();

			public object[] Arguments { get; set; }

			public BindableProperty AttachedProperty { get; set; }

			public string AttachedOwnerTypeName { get; }

			public string AttachedPropertyName { get; set; }

			public bool IsAttached { get; }

			public object BindablePropertyField { get; set; }

			public string Content { get; internal set; }

			public string IndexerName { get; set; }

			public bool IsBindablePropertySetter { get; set; }

			public bool IsIndexer { get; internal set; }

			public bool IsSelf { get; }

			public MethodInfo LastGetter { get; set; }

			public MethodInfo LastSetter { get; set; }

			// The source type of the last lookup; null when it used custom reflection.
			public TypeInfo LookupType { get; set; }

			public bool MissingPropertyReported { get; set; }

			public BindingExpressionPart NextPart { get; set; }

			public Type SetterType { get; set; }

			public bool UsesCustomReflection { get; set; }

			public bool PreserveInvocationExceptions { get; set; }

			public void PropertyChanged(object sender, PropertyChangedEventArgs args)
			{
				BindingExpressionPart part = NextPart ?? this;

				string name = args.PropertyName;

				if (!string.IsNullOrEmpty(name))
				{
					if (part.IsIndexer)
					{
						if (name.Contains('[', StringComparison.Ordinal))
						{
							if (!part.MatchesIndexedPropertyName(name))
								return;
						}
						else if (name != part.IndexerName)
							return;
					}
					else if (name != (part.IsAttached ? part.AttachedPropertyName : part.Content))
					{
						return;
					}
				}

				if (_expression._weakTarget is not null && _expression._weakTarget.TryGetTarget(out BindableObject obj))
					obj.Dispatcher.DispatchIfRequired(_applyAction ??= () => _expression.Apply());
				else
					_expression.Apply();
			}

			bool MatchesIndexedPropertyName(ReadOnlySpan<char> name)
			{
				var indexerName = IndexerName.AsSpan();
				return name.Length == indexerName.Length + Content.Length + 2
					&& name[indexerName.Length] == '['
					&& name[^1] == ']'
					&& name.StartsWith(indexerName, StringComparison.Ordinal)
					&& name.Slice(indexerName.Length + 1, Content.Length).SequenceEqual(Content.AsSpan());
			}

			public void InvokeSetter(object source, object value)
			{
				bool pair = IsIndexer || IsBindablePropertySetter;
				ref object[] cached = ref (pair ? ref s_pairSetterArguments : ref s_singleSetterArgument);
				var args = (UsesCustomReflection ? null : cached) ?? new object[pair ? 2 : 1];
				if (pair)
				{
					args[0] = IsIndexer ? Arguments[0] : BindablePropertyField;
					args[1] = value;
				}
				else
				{
					args[0] = value;
				}

				// A custom MethodInfo can keep the arguments after Invoke returns.
				if (UsesCustomReflection)
				{
					Invoke(LastSetter, source, args);
					return;
				}

				// Keep the arguments out of the cache during synchronous re-entrancy.
				cached = null;
				try
				{
					Invoke(LastSetter, source, args);
				}
				finally
				{
					args[0] = null;
					if (pair)
						args[1] = null;
					cached = args;
				}
			}

			public bool TryGetValue(object source, out object value)
			{
				value = source;

				if (LastGetter != null && value != null)
				{
					if (IsIndexer)
					{
						try
						{
							// Reflection bindings already handled the inner exception for indexer reads.
							value = Invoke(LastGetter, value, Arguments, unwrapIndexerGetter: true);
						}
						catch (Exception ex) when (ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is ArgumentOutOfRangeException)
						{
							// A missing key or index applies the fallback value, like a null object in the path.
							value = null;
							return false;
						}
						return true;
					}
					value = Invoke(LastGetter, value, Arguments);
					return true;
				}

				return false;
			}

			// User code throws its own exception rather than a TargetInvocationException, as it does from a compiled binding.
			object Invoke(MethodInfo method, object source, object[] arguments, bool unwrapIndexerGetter = false)
			{
				if (!unwrapIndexerGetter && PreserveInvocationExceptions)
					return method.Invoke(source, arguments);

				if (!UsesCustomReflection)
					return method.Invoke(source, BindingFlags.DoNotWrapExceptions, null, arguments, null);

				try
				{
					return method.Invoke(source, arguments);
				}
				catch (TargetInvocationException ex) when (ex.InnerException is not null)
				{
					// Custom metadata may ignore DoNotWrapExceptions. Request normal invocation and unwrap its outer exception.
					ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
					throw;
				}
			}
		}
	}
}
