#nullable disable
using System;
using System.Collections.Generic;

namespace Microsoft.Maui.Controls.StyleSheets
{
	interface IStyleSelectable
	{
		string[] NameAndBases { get; }
		string Id { get; }
		IStyleSelectable Parent { get; }
		IList<string> Classes { get; }
		IEnumerable<IStyleSelectable> Children { get; }

		/// <summary>Whether <c>:root</c> matches: the element at the root of a window or of a detached tree.</summary>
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

	interface IStylable
	{
		BindableProperty GetProperty(string key, bool inheriting);
	}
}