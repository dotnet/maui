using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Internals;

namespace Microsoft.Maui.Controls.Xaml
{
	/// <summary>
	/// Provides a XAML markup extension that creates a <see cref="Binding"/> from a XAML attribute value.
	/// </summary>
	[ContentProperty(nameof(Path))]
	[RequireService([typeof(IXamlTypeResolver), typeof(IXamlDataTypeProvider)])]
	public sealed class BindingExtension : IMarkupExtension<BindingBase>
	{
		/// <summary>
		/// Gets or sets the path to the binding source property.
		/// </summary>
		public string Path { get; set; } = Binding.SelfPath;

		/// <summary>
		/// Gets or sets the binding mode.
		/// </summary>
		public BindingMode Mode { get; set; } = BindingMode.Default;

		/// <summary>
		/// Gets or sets the converter to use when converting between source and target values.
		/// </summary>
		public IValueConverter Converter { get; set; }

		/// <summary>
		/// Gets or sets a parameter to pass to the converter.
		/// </summary>
		public object ConverterParameter { get; set; }

		/// <summary>
		/// Gets or sets the culture information used by the converter.
		/// </summary>
		[TypeConverter(typeof(CultureInfoConverter))]
		public CultureInfo ConverterCulture { get; set; }

		/// <summary>
		/// Gets or sets a format string to use when converting the bound value to a string.
		/// </summary>
		public string StringFormat { get; set; }

		/// <summary>
		/// Gets or sets the source object for the binding.
		/// </summary>
		public object Source { get; set; }

		/// <summary>
		/// Gets or sets the name of the event that triggers the source update in TwoWay bindings.
		/// </summary>
		public string UpdateSourceEventName { get; set; }

		/// <summary>
		/// Gets or sets the value to use when the target property value is <see langword="null"/>.
		/// </summary>
		public object TargetNullValue { get; set; }

		/// <summary>
		/// Gets or sets the value to use when the binding cannot return a value.
		/// </summary>
		public object FallbackValue { get; set; }

		/// <summary>
		/// Gets or sets the name of a method on the binding source that receives the target value in
		/// <see cref="BindingMode.TwoWay"/> and <see cref="BindingMode.OneWayToSource"/> bindings.
		/// </summary>
		/// <remarks>
		/// Use <c>BindBack</c> when the <see cref="Path"/> can't be assigned, for example when it ends in a method call:
		/// <c>{Binding GetName(), BindBack=SetName}</c>. The method must be an accessible instance method of the
		/// <c>x:DataType</c> with one parameter, and it replaces assigning the path. <c>BindBack</c> requires a binding
		/// compiled by the XAML source generator; other bindings report an error.
		/// </remarks>
		public string BindBack { get; set; }

		/// <summary>For internal use only. This API can be changed or removed without notice at any time.</summary>
		[EditorBrowsable(EditorBrowsableState.Never)] public TypedBindingBase TypedBinding { get; set; }

		BindingBase IMarkupExtension<BindingBase>.ProvideValue(IServiceProvider serviceProvider)
		{
			if (TypedBinding is null)
			{
				if (BindBack is not null)
					throw new InvalidOperationException($"{nameof(BindBack)} '{BindBack}' requires a binding compiled by the XAML source generator with an x:DataType.");

				return CreateBinding();
			}

			TypedBinding.Mode = Mode;
			TypedBinding.Converter = Converter;
			TypedBinding.ConverterParameter = ConverterParameter;
			TypedBinding.ConverterCulture = ConverterCulture;
			TypedBinding.StringFormat = StringFormat;
			TypedBinding.Source = Source;
			TypedBinding.UpdateSourceEventName = UpdateSourceEventName;
			TypedBinding.FallbackValue = FallbackValue;
			TypedBinding.TargetNullValue = TargetNullValue;
			return TypedBinding;

			[UnconditionalSuppressMessage("TrimAnalysis", "IL2026",
				Justification = "String-path bindings use reflection and require the bound members to be preserved.")]
			BindingBase CreateBinding()
			{
				Type bindingXDataType = null;
				IXamlDataTypeProvider dataTypeProvider = null;
				if (serviceProvider is not null &&
					(serviceProvider.GetService(typeof(IXamlTypeResolver)) is IXamlTypeResolver typeResolver)
					&& (serviceProvider.GetService(typeof(IXamlDataTypeProvider)) is IXamlDataTypeProvider dtProvider)
					&& dtProvider.BindingDataType != null)
				{
					dataTypeProvider = dtProvider;
					typeResolver.TryResolve(dataTypeProvider.BindingDataType, out bindingXDataType);
				}
				// Runtime inflation still creates a string-path Binding. This path is intentionally
				// not trim-safe for AOT (it is reflection-based and carries trim warnings).
				// SourceGen TypedBinding generation is the trim-safe path.
				return new Binding(Path, Mode, Converter, ConverterParameter, StringFormat, Source)
				{
					ConverterCulture = ConverterCulture,
					UpdateSourceEventName = UpdateSourceEventName,
					FallbackValue = FallbackValue,
					TargetNullValue = TargetNullValue,
					// When Source is set to any explicit source, the DataType from
					// IXamlDataTypeProvider may reflect the DataTemplate item type (inherited from an
					// ancestor DataTemplate) rather than the explicit source type. Assigning that
					// mismatched DataType causes BindingExpression.Apply to null-out the binding
					// source.
					//
					// - Source=null           → DataType applies (BindingContext IS described by x:DataType)
					// - Source={x:Reference}  → DataType must be null (see https://github.com/dotnet/maui/issues/33291)
					// - Source={RelativeSource AncestorType=...}
					//     • x:DataType was set *directly* on the Binding itself: the developer explicitly
					//       typed the binding source, so preserve DataType for the type-mismatch check.
					//     • x:DataType was *inherited* from a DataTemplate ancestor: the type describes
					//       the template item, not the ancestor — set DataType to null to avoid false
					//       mismatch failures (see https://github.com/dotnet/maui/issues/35564).
					DataType = Source is null || (Source is RelativeBindingSource
						&& dataTypeProvider is IXamlDataTypeProviderWithBindingNodeInfo { IsDataTypeOnBindingNode: true })
						? bindingXDataType
						: null,
					AttachedPropertyOwnerTypes = ResolveAttachedPropertyOwnerTypes(Path, serviceProvider?.GetService(typeof(IXamlTypeResolver)) as IXamlTypeResolver),
				};
			}
		}

		// Resolves the owner types of "(prefix:Type.Property)" path parts with the XAML namespaces in scope.
		static Dictionary<string, Type> ResolveAttachedPropertyOwnerTypes(string path, IXamlTypeResolver typeResolver)
		{
			if (typeResolver is null || path is null || !path.Contains('(', StringComparison.Ordinal))
				return null;

			Dictionary<string, Type> ownerTypes = null;
			var remaining = path.AsSpan();
			while (remaining.IndexOf('(') is var open and >= 0)
			{
				// Only a part that starts with '(' is an attached property, not e.g. a method call.
				var before = remaining.Slice(0, open).TrimEnd();
				var startsPart = (before.IsEmpty && remaining.Length == path.Length) || (!before.IsEmpty && before[^1] == '.');
				var close = remaining.Slice(open).IndexOf(')');
				if (close < 0)
					break;

				var member = remaining.Slice(open + 1, close - 1);
				remaining = remaining.Slice(open + close + 1);

				var lastDot = member.LastIndexOf('.');
				if (!startsPart || lastDot <= 0)
					continue;

				var typeName = member.Slice(0, lastDot).Trim().ToString();
				if (typeResolver.TryResolve(typeName, out var type))
					(ownerTypes ??= new Dictionary<string, Type>(StringComparer.Ordinal))[typeName] = type;
			}

			return ownerTypes;
		}

		object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider)
		{
			return (this as IMarkupExtension<BindingBase>).ProvideValue(serviceProvider);
		}
	}
}