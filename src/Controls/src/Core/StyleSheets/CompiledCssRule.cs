#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace Microsoft.Maui.Controls.StyleSheets
{
	/// <summary>
	/// A CSS rule pre-parsed by the source generator. Used by source-generated code; not intended to be used directly.
	/// </summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public sealed class CompiledCssRule
	{
		/// <summary>Creates a pre-parsed CSS rule.</summary>
		/// <param name="selector">The selector text, as read before the rule's opening brace.</param>
		/// <param name="declarations">The declarations, in source order.</param>
		public CompiledCssRule(string selector, KeyValuePair<string, string>[] declarations)
		{
			Selector = selector ?? throw new ArgumentNullException(nameof(selector));
			Declarations = declarations ?? throw new ArgumentNullException(nameof(declarations));
		}

		/// <summary>Creates a pre-parsed CSS rule nested in an <c>@media</c> rule.</summary>
		/// <param name="selector">The selector text.</param>
		/// <param name="declarations">The declarations, in source order.</param>
		/// <param name="media">The condition of the enclosing <c>@media</c> rule, or <see langword="null"/>.</param>
		public CompiledCssRule(string selector, KeyValuePair<string, string>[] declarations, string media)
			: this(selector, declarations)
		{
			Media = media;
		}

		/// <summary>Gets the condition of the enclosing <c>@media</c> rule, or <see langword="null"/>.</summary>
		public string Media { get; }

		/// <summary>Gets the selector text.</summary>
		public string Selector { get; }

		/// <summary>Gets the declarations, in source order.</summary>
		public KeyValuePair<string, string>[] Declarations { get; }
	}
}
