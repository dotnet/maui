#nullable disable
using System.Runtime.CompilerServices;

namespace Microsoft.Maui.Controls.StyleSheets
{
	sealed class CssFontAttributes
	{
		static readonly ConditionalWeakTable<BindableObject, CssFontAttributes> s_attributes = new();

		SetterSpecificityList<FontAttributes> _styles;
		SetterSpecificityList<FontAttributes> _weights;
		SetterSpecificity _applied;

		public static void Apply(BindableObject target, BindableProperty property, SetterSpecificity specificity, FontAttributes attributes, bool isWeight)
		{
			var values = s_attributes.GetValue(target, static _ => new CssFontAttributes());
			ref var declarations = ref (isWeight ? ref values._weights : ref values._styles);
			declarations.SetValue(specificity, attributes);
			values.Update(target, property);
		}

		public static void Clear(BindableObject target, BindableProperty property, SetterSpecificity specificity, bool isWeight)
		{
			if (!s_attributes.TryGetValue(target, out var values))
				return;
			ref var declarations = ref (isWeight ? ref values._weights : ref values._styles);
			declarations.Remove(specificity);
			values.Update(target, property);
		}

		void Update(BindableObject target, BindableProperty property)
		{
			var style = _styles.GetSpecificityAndValue();
			var weight = _weights.GetSpecificityAndValue();
			var specificity = style.Key > weight.Key ? style.Key : weight.Key;
			var attributes = _weights.Count == 0 ? style.Value
				: (style.Value & ~FontAttributes.Bold) | (weight.Value & FontAttributes.Bold);

			// Font style and weight have separate CSS cascades but one MAUI value.
			var previous = _applied;
			_applied = specificity;
			if (!specificity.IsDefault)
				target.SetValue(property, attributes, specificity);
			if (!previous.IsDefault && previous != specificity)
				target.ClearValue(property, previous);
		}
	}
}
