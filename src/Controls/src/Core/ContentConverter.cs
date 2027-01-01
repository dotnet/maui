#nullable disable
using System;
using System.Globalization;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	internal class ContentConverter : IValueConverter
	{
		public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
		{
			var presenter = parameter as ContentPresenter;

			if (value is View view)
			{
				return ConfigureView(view, presenter);
			}

			if (value is null || ReferenceEquals(value, MultiBinding.DoNothing) || ReferenceEquals(value, BindableProperty.UnsetValue))
			{
				return value;
			}

			return ConvertToLabel(value.ToString(), presenter);
		}

		public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
		{
			throw new NotImplementedException();
		}

		static View ConfigureView(View view, ContentPresenter presenter)
		{
			if (view is ITextElement && HasTemplateAncestor(presenter, typeof(ITextElement)))
			{
				BindTextProperties(view);
			}

			if (view is IFontElement && HasTemplateAncestor(presenter, typeof(IFontElement)))
			{
				BindFontProperties(view);
			}

			return view;
		}

		static ContentLabel ConvertToLabel(string textContent, ContentPresenter presenter)
		{
			// Use ContentLabel instead of Label to avoid interference from global styles
			var label = new ContentLabel
			{
				Text = textContent
			};

			if (HasTemplateAncestor(presenter, typeof(ITextElement)))
			{
				BindTextProperties(label);
			}

			if (HasTemplateAncestor(presenter, typeof(IFontElement)))
			{
				BindFontProperties(label);
			}

			return label;
		}

		static void BindTextProperties(BindableObject content)
		{
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(ITextElement));
			if (ShouldSetBinding(content, TextElement.TextColorProperty))
			{
				content.SetBinding(TextElement.TextColorProperty, static (ITextElement te) => te.TextColor, source: source);
			}

			if (ShouldSetBinding(content, TextElement.CharacterSpacingProperty))
			{
				content.SetBinding(TextElement.CharacterSpacingProperty, static (ITextElement te) => te.CharacterSpacing, source: source);
			}

			if (ShouldSetBinding(content, TextElement.TextTransformProperty))
			{
				content.SetBinding(TextElement.TextTransformProperty, static (ITextElement te) => te.TextTransform, source: source);
			}
		}

		static void BindFontProperties(BindableObject content)
		{
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(IFontElement));
			if (ShouldSetBinding(content, FontElement.FontAttributesProperty))
			{
				content.SetBinding(FontElement.FontAttributesProperty, static (IFontElement fe) => fe.FontAttributes, source: source);
			}

			if (ShouldSetBinding(content, FontElement.FontSizeProperty))
			{
				content.SetBinding(FontElement.FontSizeProperty, static (IFontElement fe) => fe.FontSize, source: source);
			}

			if (ShouldSetBinding(content, FontElement.FontFamilyProperty))
			{
				content.SetBinding(FontElement.FontFamilyProperty, static (IFontElement fe) => fe.FontFamily, source: source);
			}

			if (ShouldSetBinding(content, FontElement.FontAutoScalingEnabledProperty))
			{
				// Keep generated template content in sync with the parent's font scaling setting.
				content.SetBinding(FontElement.FontAutoScalingEnabledProperty, static (IFontElement fe) => fe.FontAutoScalingEnabled, source: source);
			}
		}

		static bool ShouldSetBinding(BindableObject content, BindableProperty property)
		{
			return !content.IsSet(property) && !content.GetIsBound(property);
		}

		static bool HasTemplateAncestor(ContentPresenter presenter, Type type)
		{
			var parent = presenter?.Parent;

			while (parent != null)
			{
				if (type.IsAssignableFrom(parent.GetType()))
				{
					return true;
				}

				if (parent is ContentView)
				{
					break;
				}

				parent = parent.Parent;
			}

			return false;
		}

		// Internal label type used by ContentPresenter to avoid interference from global Label styles.
		// MAUI resolves implicit styles by looking up Type.FullName as the key in ResourceDictionary,
		// starting from the element's own Resources and walking up the visual tree (see MergedStyle.RegisterImplicitStyles).
		// By storing an empty Style keyed to typeof(ContentLabel).FullName in the element's own Resources,
		// the lookup finds it locally and short-circuits — the global Label style (even with ApplyToDerivedTypes)
		// is never reached. This keeps properties like TextColor unset, so ShouldSetBinding returns true
		// and the binding to the templated parent (e.g. RadioButton.TextColor) can be established.
		class ContentLabel : Label
		{
			static readonly Style s_style = new Style(typeof(ContentLabel));
			public ContentLabel()
			{
				Resources = new ResourceDictionary { { typeof(ContentLabel).FullName, s_style } };
			}
		}
	}
}
