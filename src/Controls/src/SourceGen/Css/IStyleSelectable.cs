using System.Collections.Generic;

namespace Microsoft.Maui.Controls.StyleSheets;

// The generator links Selector.cs from Controls.Core to validate selectors with the runtime grammar.
// This is the part of Controls.Core's IStyleSelectable that Selector.cs needs; selectors are never matched here.
interface IStyleSelectable
{
	string[] NameAndBases { get; }
	string Id { get; }
	IStyleSelectable Parent { get; }
	IList<string> Classes { get; }
	IEnumerable<IStyleSelectable> Children { get; }
	bool IsCssRoot { get; }
	bool IsInState(CssPseudoClass pseudoClass);
}

enum CssPseudoClass
{
	Hover,
	Focus,
	Disabled,
	Enabled,
}
