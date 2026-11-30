using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Xml;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls;

/// <summary>A TypeConverter that converts strings to <see cref="BindableProperty"/> instances.</summary>
[Xaml.ProvideCompiled("Microsoft.Maui.Controls.XamlC.BindablePropertyConverter")]
public sealed class BindablePropertyConverter : TypeConverter, IExtendedTypeConverter
{
	public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
		=> sourceType == typeof(string);

	public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
		=> true;

	public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
	{

		var strValue = value?.ToString() ?? string.Empty;

		if (string.IsNullOrWhiteSpace(strValue))
		{
			return null;
		}

		if (strValue.IndexOf(":", StringComparison.Ordinal) != -1)
		{
			MauiLogger<BindablePropertyConverter>.Log(LogLevel.Warning, "Can't resolve properties with xml namespace prefix.");
			return null;
		}
		int dotIndex = strValue.IndexOf('.', StringComparison.Ordinal);
		if (dotIndex < 0 || strValue.AsSpan(dotIndex + 1).Contains('.'))
		{
			MauiLogger<BindablePropertyConverter>.Log(LogLevel.Warning, $"Can't resolve {value}. Accepted syntax is Type.PropertyName.");
			return null;
		}
		string typeName = strValue.Substring(0, dotIndex);
		Type? type = GetControlType(typeName);
		if (type == null)
		{
			MauiLogger<BindablePropertyConverter>.Log(LogLevel.Warning, $"Can't resolve {typeName}.");
			return null;
		}

		return ConvertFrom(type, strValue.Substring(dotIndex + 1), null);
	}

	public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
	{
		if (value is not BindableProperty bp)
		{
			throw new NotSupportedException();
		}

		return $"{bp.DeclaringType.Name}.{bp.PropertyName}";
	}

#nullable disable
	BindableProperty ConvertFrom(Type type, string propertyName, IXmlLineInfo lineinfo)
	{
		var name = propertyName + "Property";
		FieldInfo bpinfo = GetPropertyField(type, name);
		if (bpinfo == null || !typeof(BindableProperty).IsAssignableFrom(bpinfo.FieldType))
		{
			throw new XamlParseException($"Can't resolve {name} on {type.Name}", lineinfo);
		}

		var bp = bpinfo.GetValue(null) as BindableProperty;
		if (bp == null)
		{
			throw new XamlParseException($"Can't resolve {name} on {type.Name}", lineinfo);
		}

		var isObsolete = GetObsoleteAttribute(bpinfo) != null;
		if (bp.PropertyName != propertyName && !isObsolete)
		{
			throw new XamlParseException($"The PropertyName of {type.Name}.{name} is not {propertyName}", lineinfo);
		}

		return bp;
	}

	[UnconditionalSuppressMessage("TrimAnalysis", "IL2045:AttributeRemoval",
		Justification = "ObsoleteAttribute instances are removed by the trimmer in production builds.")]
	static ObsoleteAttribute GetObsoleteAttribute(FieldInfo fieldInfo)
		=> fieldInfo.GetCustomAttribute<ObsoleteAttribute>();

	[UnconditionalSuppressMessage("TrimAnalysis", "IL2057:TypeGetType",
		Justification = "The converter is only used when parsing XAML at runtime. The developer will receive a warning " +
			"saying that parsing XAML at runtime may not work as expected when trimming.")]
#nullable enable
	static Type? GetControlType(string typeName)
		=> Type.GetType("Microsoft.Maui.Controls." + typeName);
#nullable disable

	[UnconditionalSuppressMessage("TrimAnalysis", "IL2070:UnrecognizedReflectionPattern",
		Justification = "The converter is only used when parsing XAML at runtime. The developer will receive a warning " +
			"saying that parsing XAML at runtime may not work as expected when trimming.")]
	static FieldInfo GetPropertyField(Type type, string fieldName)
		=> type.GetField(fieldName, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);

	Type FindTypeForVisualState(IProvideParentValues parentValueProvider, IXmlLineInfo lineInfo)
	{
		var parents = parentValueProvider.ParentObjects.ToList();

		// Skip 0; we would not be making this check if TargetObject were not a Setter
		// Skip 1; we would not be making this check if the immediate parent were not a VisualState

		if (parents.Count <= 2)
		{
			throw new XamlParseException($"Unable to find a TargetType for the Bindable Property. Try prefixing it with the TargetType.", lineInfo);
		}

		// VisualStates must be in a VisualStateGroup
		if (parents[2] is not VisualStateGroup)
		{
			throw new XamlParseException($"Expected {nameof(VisualStateGroup)} but found {parents[2]}.", lineInfo);
		}

		if (parents.Count <= 3)
		{
			throw new XamlParseException($"Unable to find a TargetType for the Bindable Property. Try prefixing it with the TargetType.", lineInfo);
		}

		// Are these Visual States directly on a VisualElement?
		if (parents[3] is VisualElement vsTarget)
		{
			return vsTarget.GetType();
		}

		if (parents[3] is not VisualStateGroupList)
		{
			throw new XamlParseException($"Expected {nameof(VisualStateGroupList)} but found {parents[3]}.", lineInfo);
		}

		if (parents.Count <= 4)
		{
			throw new XamlParseException($"Unable to find a TargetType for the Bindable Property. Try prefixing it with the TargetType.", lineInfo);
		}

		if (parents[4] is VisualElement veTarget)
		{
			return veTarget.GetType();
		}

		if (parents[4] is not Setter)
		{
			throw new XamlParseException($"Expected {nameof(Setter)} but found {parents[4]}.", lineInfo);
		}

		if (parents.Count <= 5)
		{
			throw new XamlParseException($"Unable to find a TargetType for the Bindable Property. Try prefixing it with the TargetType.", lineInfo);
		}

		if (parents[5] is TriggerBase trigger)
		{
			return trigger.TargetType;
		}

		// These must be part of a Style; verify that
		if (parents[5] is Style style)
		{
			return style.TargetType;
		}

		throw new XamlParseException($"Unable to find a TargetType for the Bindable Property. Try prefixing it with the TargetType.", lineInfo);

	}

	object IExtendedTypeConverter.ConvertFromInvariantString(string value, IServiceProvider serviceProvider)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return null;
		}

		if (serviceProvider == null)
		{
			return null;
		}

		if (!(serviceProvider.GetService(typeof(IXamlTypeResolver)) is IXamlTypeResolver typeResolver))
		{
			return null;
		}

		IXmlLineInfo lineinfo = null;
		if (serviceProvider.GetService(typeof(IXmlLineInfoProvider)) is IXmlLineInfoProvider xmlLineInfoProvider)
		{
			lineinfo = xmlLineInfoProvider.XmlLineInfo;
		}

		string[] parts = value.Split('.');
		Type type = null;
		if (parts.Length == 1)
		{
			if (!(serviceProvider.GetService(typeof(IProvideValueTarget)) is IProvideParentValues parentValuesProvider))
			{
				string msg = string.Format("Can't resolve {0}", parts[0]);
				throw new XamlParseException(msg, lineinfo);
			}
			object parent = parentValuesProvider.ParentObjects.Skip(1).FirstOrDefault();
			if (parentValuesProvider.TargetObject is Setter)
			{
				if (parent is Style style)
				{
					type = style.TargetType;
				}
				else if (parent is TriggerBase triggerBase)
				{
					type = triggerBase.TargetType;
				}
				else if (parent is VisualState visualState)
				{
					type = FindTypeForVisualState(parentValuesProvider, lineinfo);
				}
			}
			else if (parentValuesProvider.TargetObject is Trigger)
			{
				type = (parentValuesProvider.TargetObject as Trigger).TargetType;
			}
			else if (parentValuesProvider.TargetObject is PropertyCondition && parent is TriggerBase)
			{
				type = (parent as TriggerBase).TargetType;
			}

			if (type == null)
			{
				throw new XamlParseException($"Can't resolve {parts[0]}", lineinfo);
			}

			return ConvertFrom(type, parts[0], lineinfo);
		}
		if (parts.Length == 2)
		{
			if (!typeResolver.TryResolve(parts[0], out type))
			{
				string msg = string.Format("Can't resolve {0}", parts[0]);
				throw new XamlParseException(msg, lineinfo);
			}
			return ConvertFrom(type, parts[1], lineinfo);
		}
		throw new XamlParseException($"Can't resolve {value}. Syntax is [[prefix:]Type.]PropertyName.", lineinfo);
	}

}
