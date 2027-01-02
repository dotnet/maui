#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls.StyleSheets
{
	sealed class Style
	{
		Style()
		{
		}

		public IDictionary<string, string> Declarations { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
		Dictionary<KeyValuePair<string, string>, object> convertedValues = new Dictionary<KeyValuePair<string, string>, object>();

		// Compiled counterpart of Parse: the source generator read these declarations with Parse's grammar.
		public static Style FromDeclarations(KeyValuePair<string, string>[] declarations)
		{
			if (!RuntimeFeature.IsCssEnabled)
				throw new NotSupportedException(
					"CSS stylesheets are disabled because no MauiCss items were found in the project. " +
					"To enable CSS support, add <MauiCssEnabled>true</MauiCssEnabled> to your project file, " +
					"or add CSS files as MauiCss build items.");

			var style = new Style();
			foreach (var declaration in declarations)
				style.Declarations.Add(declaration.Key, declaration.Value);
			return style;
		}

		public static Style Parse(CssReader reader, char stopChar = '\0')
		{
			if (!RuntimeFeature.IsCssEnabled)
				throw new NotSupportedException(
					"CSS stylesheets are disabled because no MauiCss items were found in the project. " +
					"To enable CSS support, add <MauiCssEnabled>true</MauiCssEnabled> to your project file, " +
					"or add CSS files as MauiCss build items.");

			Style style = new Style();
			string propertyName = null, propertyValue = null;

			int p;
			reader.SkipWhiteSpaces();
			bool readingName = true;
			while ((p = reader.Peek()) > 0)
			{
				switch (unchecked((char)p))
				{
					case ':':
						reader.Read();
						readingName = false;
						reader.SkipWhiteSpaces();
						break;
					case ';':
						reader.Read();
						if (!string.IsNullOrEmpty(propertyName) && !string.IsNullOrEmpty(propertyValue))
							style.Declarations.Add(propertyName, propertyValue);
						propertyName = propertyValue = null;
						readingName = true;
						reader.SkipWhiteSpaces();
						break;
					default:
						if ((char)p == stopChar)
							return style;

						if (readingName)
						{
							propertyName = reader.ReadIdent();
							if (propertyName == null)
								throw new Exception();
						}
						else
							propertyValue = reader.ReadUntil(stopChar, ';', ':');
						break;
				}
			}
			return style;
		}

		public void Apply(VisualElement styleable, Selector.SelectorSpecificity selectorSpecificity = default, bool inheriting = false)
		{
			if (!RuntimeFeature.IsCssEnabled)
				throw new NotSupportedException(
					"CSS stylesheets are disabled because no MauiCss items were found in the project. " +
					"To enable CSS support, add <MauiCssEnabled>true</MauiCssEnabled> to your project file, " +
					"or add CSS files as MauiCss build items.");

			if (styleable == null)
				throw new ArgumentNullException(nameof(styleable));

			foreach (var decl in Declarations)
			{
				var property = ((IStylable)styleable).GetProperty(decl.Key, inheriting);
				if (property == null)
					continue;
				if (string.Equals(decl.Value, "initial", StringComparison.OrdinalIgnoreCase))
					styleable.SetValue(property, property.DefaultValue, new SetterSpecificity(SetterSpecificity.StyleImplicit, (byte)selectorSpecificity.Id, (byte)selectorSpecificity.Class, (byte)selectorSpecificity.Type));
				else
				{
					object value;
					if (!convertedValues.TryGetValue(decl, out value))
						convertedValues[decl] = (value = Convert(styleable, decl.Value, property));
					//FIXME: compute distance
					styleable.SetValue(property, value, new SetterSpecificity(SetterSpecificity.StyleImplicit, (byte)selectorSpecificity.Id, (byte)selectorSpecificity.Class, (byte)selectorSpecificity.Type));
				}
			}

			foreach (var child in ((IVisualTreeElement)styleable).GetVisualChildren())
			{
				var ve = child as VisualElement;
				if (ve == null)
					continue;
				Apply(ve, inheriting: true);
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal static object Convert(object target, object value, BindableProperty property)
		{
			// Functional CSS colors used to ignore the priority marker. Preserve that
			// behavior here without changing cascade precedence or standalone color parsing.
			if (property.ReturnType == typeof(Color) || property.ReturnType == typeof(Brush))
			{
				var declaration = value.AsSpan();
				int marker = declaration.LastIndexOf('!');
				if (marker >= 0 && declaration.Slice(marker + 1).Trim().Equals("important".AsSpan(), StringComparison.OrdinalIgnoreCase))
				{
					var function = declaration.Slice(0, marker).TrimEnd();
					if (function.EndsWith(")".AsSpan()) && function.IndexOf('(') >= 0)
						value = function.ToString();
				}
			}

			var serviceProvider = new StyleSheetServiceProvider(target, property);
			Func<MemberInfo> minforetriever =
				() =>
				{
					MemberInfo minfo = null;
					try
					{
						minfo = property.DeclaringType.GetRuntimeProperty(property.PropertyName);
					}
					catch (AmbiguousMatchException e)
					{
						throw new XamlParseException($"Multiple properties with name '{property.DeclaringType}.{property.PropertyName}' found.", serviceProvider, innerException: e);
					}
					if (minfo != null)
						return minfo;
					try
					{
						return property.DeclaringType.GetRuntimeMethod("Get" + property.PropertyName, new[] { typeof(BindableObject) });
					}
					catch (AmbiguousMatchException e)
					{
						throw new XamlParseException($"Multiple methods with name '{property.DeclaringType}.Get{property.PropertyName}' found.", serviceProvider, innerException: e);
					}
				};
			var ret = value.ConvertTo(property.ReturnType, minforetriever, serviceProvider, out Exception exception);
			if (exception != null)
				throw exception;
			return ret;
		}

		public void UnApply(IStylable styleable)
		{
			throw new NotImplementedException();
		}
	}
}
