#nullable enable
using System;

namespace Microsoft.Maui.Controls.Handlers.Items2;

/// <summary>
/// Remembers the automation Name, HelpText and HeadingLevel last written to one item container,
/// so a rebind only writes the properties whose values change.
/// </summary>
/// <remarks>
/// The writes must reproduce the old sequence: clear all three properties, apply the view's
/// <see cref="Semantics"/>, then fall back to <c>BindingContext.ToString()</c> for the name when
/// there is no description. That sequence always leaves Name set to <see cref="GetName"/>, leaves
/// HelpText and HeadingLevel cleared when the view has no semantics and otherwise sets them to the
/// hint and heading level. The tracked state is only valid while nothing else writes these
/// properties on the container.
/// </remarks>
internal struct ItemContainerAutomationState
{
	[Flags]
	internal enum Changes
	{
		None = 0,
		Name = 1 << 0,
		HelpText = 1 << 1,
		HeadingLevel = 1 << 2,
		All = Name | HelpText | HeadingLevel,
	}

	bool _initialized;
	string? _name;
	// When false, HelpText and HeadingLevel are cleared and _hint/_headingLevel are ignored.
	bool _hasSemantics;
	string? _hint;
	SemanticHeadingLevel _headingLevel;

	/// <summary>
	/// Returns the automation name the container must expose for <paramref name="view"/>:
	/// its description, or the text of its binding context when there is no description.
	/// </summary>
	internal static string GetName(View view, Semantics? semantics)
	{
		var description = semantics?.Description;
		return string.IsNullOrWhiteSpace(description)
			? view.BindingContext?.ToString() ?? string.Empty
			: description!;
	}

	/// <summary>
	/// Records the values the container must expose and returns the properties that differ from
	/// the values written last. Every property is returned for the first update.
	/// </summary>
	internal Changes Update(string name, Semantics? semantics)
	{
		var changes = Changes.None;
		var hasSemantics = semantics is not null;
		var hint = semantics?.Hint;
		var headingLevel = semantics?.HeadingLevel ?? default;

		if (!_initialized)
		{
			changes = Changes.All;
		}
		else
		{
			if (!string.Equals(_name, name, StringComparison.Ordinal))
				changes |= Changes.Name;

			if (_hasSemantics != hasSemantics)
			{
				changes |= Changes.HelpText | Changes.HeadingLevel;
			}
			else if (hasSemantics)
			{
				if (!string.Equals(_hint, hint, StringComparison.Ordinal))
					changes |= Changes.HelpText;

				if (_headingLevel != headingLevel)
					changes |= Changes.HeadingLevel;
			}
		}

		_initialized = true;
		_name = name;
		_hasSemantics = hasSemantics;
		_hint = hint;
		_headingLevel = headingLevel;
		return changes;
	}
}
