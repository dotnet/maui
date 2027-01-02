using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen;

static class XamlDiagnosticHelpers
{
	public static bool IsSuppressed(string? noWarn, string diagnosticId)
	{
		if (string.IsNullOrEmpty(noWarn))
			return false;

		foreach (var id in noWarn!.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
		{
			var code = id.Trim();
			if (code.Equals(diagnosticId, StringComparison.OrdinalIgnoreCase) ||
				(diagnosticId.StartsWith("MAUIX", StringComparison.OrdinalIgnoreCase) &&
				 code == diagnosticId.Substring("MAUIX".Length)) ||
				(diagnosticId.Equals(Descriptors.ObsoleteFontSize.Id, StringComparison.OrdinalIgnoreCase) &&
				 (code.Equals("XC0618", StringComparison.OrdinalIgnoreCase) || code == "0618" || code == "618")))
				return true;
		}
		return false;
	}

	static readonly SourceInfo EmptySourceInfo = new(null, null, 0, 0, null);

	public static Location CreateConversionLocation(ProjectItem projectItem, IXmlLineInfo lineInfo, string value, CancellationToken cancellationToken)
	{
		var filePath = projectItem.AdditionalText.Path;
		var sourceText = projectItem.AdditionalText.GetText(cancellationToken);
		var lineIndex = lineInfo.LineNumber - 1;
		var column = lineInfo.LinePosition - 1;
		if (sourceText is null || lineIndex < 0 || lineIndex >= sourceText.Lines.Count
			|| column < 0 || column > sourceText.Lines[lineIndex].Span.Length)
			return Location.Create(filePath, default, default);

		var line = sourceText.Lines[lineIndex];
		var start = line.Start + column;
		var span = lineInfo is ValueNode { AttributeNameLength: > 0 } attribute
			&& TryGetAttributeValueSpan(sourceText, start + attribute.AttributeNameLength, out var valueSpan)
			? valueSpan
			: new TextSpan(start, Math.Min(value.Length, line.End - start));
		return Location.Create(filePath, span, sourceText.Lines.GetLinePositionSpan(span));
	}

	static bool TryGetAttributeValueSpan(SourceText text, int position, out TextSpan span)
	{
		span = default;
		SkipWhitespace();
		if (position >= text.Length || text[position++] != '=')
			return false;

		SkipWhitespace();
		if (position >= text.Length || text[position] is not ('\'' or '"'))
			return false;

		// The XML reader decodes entities and normalizes whitespace; use the raw quoted text for the range.
		var quote = text[position++];
		var start = position;
		while (position < text.Length && text[position] != quote)
			position++;
		if (position == text.Length)
			return false;

		span = TextSpan.FromBounds(start, position);
		return true;

		void SkipWhitespace()
		{
			while (position < text.Length && text[position] is ' ' or '\t' or '\r' or '\n')
				position++;
		}
	}

	public static Diagnostic CreateXamlParserDiagnostic(ProjectItem? projectItem, SourceText? sourceText, Exception exception)
	{
		var (lineInfo, errorMessage) = GetExceptionInfo(exception);
		var sourceInfo = GetSourceInfo(projectItem, sourceText, lineInfo);
		var location = sourceInfo.Location;
		var message = FormatMessage(errorMessage, sourceInfo);

		return Diagnostic.Create(Descriptors.XamlParserError, location, message);
	}

	static (IXmlLineInfo lineInfo, string errorMessage) GetExceptionInfo(Exception exception)
	{
		if (exception is XamlParseException xpe)
			return (xpe.XmlInfo ?? new XmlLineInfo(), xpe.UnformattedMessage);

		if (exception is XmlException xmlEx)
			return (new XmlLineInfo(xmlEx.LineNumber, xmlEx.LinePosition), StripLineInfoFromXmlExceptionMessage(xmlEx.Message));

		if (exception.InnerException is XmlException innerXmlEx)
			return (new XmlLineInfo(innerXmlEx.LineNumber, innerXmlEx.LinePosition), StripLineInfoFromXmlExceptionMessage(innerXmlEx.Message));

		return (ExtractLineInfoFromMessage(exception.Message), StripLineInfoFromXmlExceptionMessage(exception.Message));
	}

	static SourceInfo GetSourceInfo(ProjectItem? projectItem, SourceText? sourceText, IXmlLineInfo lineInfo)
	{
		var filePath = projectItem?.AdditionalText.Path ?? projectItem?.RelativePath;
		if (filePath is null)
			return EmptySourceInfo;

		if (sourceText is null)
			return new SourceInfo(Location.Create(filePath, new TextSpan(), new LinePositionSpan()), filePath, lineInfo.LineNumber, lineInfo.LinePosition, null);

		if (TryGetLineInfoLocation(filePath, sourceText, lineInfo, out var location, out var lineNumber, out var columnNumber, out var excerpt))
			return new SourceInfo(location, filePath, lineNumber, columnNumber, excerpt);

		return new SourceInfo(Location.Create(filePath, new TextSpan(), new LinePositionSpan()), filePath, 0, 0, null);
	}

	static bool TryGetLineInfoLocation(string filePath, SourceText sourceText, IXmlLineInfo lineInfo, out Location location, out int lineNumber, out int columnNumber, out string? excerpt)
	{
		location = Location.None;
		lineNumber = lineInfo.LineNumber;
		columnNumber = lineInfo.LinePosition;
		excerpt = null;

		if (lineNumber <= 0 || lineNumber > sourceText.Lines.Count)
			return false;

		var lineIndex = lineNumber - 1;
		var line = sourceText.Lines[lineIndex];
		var lineText = sourceText.ToString(line.Span);
		var columnIndex = Math.Max(0, Math.Min(columnNumber - 1, lineText.Length));
		var excerptSpan = GetBestLineExcerpt(lineText, columnIndex);
		excerpt = excerptSpan.length > 0 ? lineText.Substring(excerptSpan.start, excerptSpan.length).Trim() : lineText.Trim();
		if (string.IsNullOrWhiteSpace(excerpt))
			excerpt = null;

		var startColumn = Math.Max(0, Math.Min(excerptSpan.start, lineText.Length));
		var length = Math.Max(1, Math.Min(Math.Max(excerptSpan.length, 1), Math.Max(1, lineText.Length - startColumn)));
		location = CreateLocation(filePath, sourceText, lineIndex, startColumn, length);
		columnNumber = startColumn + 1;
		return true;
	}

	static (int start, int length) GetBestLineExcerpt(string lineText, int columnIndex)
	{
		foreach (Match match in Regex.Matches(lineText, @"[\w:.-]+\s*=\s*(?:""[^""]*""|'[^']*')"))
		{
			if (columnIndex >= match.Index && columnIndex <= match.Index + match.Length)
				return (match.Index, match.Length);
		}

		var trimmed = lineText.Trim();
		if (trimmed.Length == 0)
			return (Math.Min(columnIndex, lineText.Length), 0);

		var start = lineText.IndexOf(trimmed, StringComparison.Ordinal);
		if (trimmed.Length > 160)
		{
			var relativeColumn = Math.Max(0, columnIndex - start);
			start += Math.Max(0, Math.Min(relativeColumn, trimmed.Length - 160));
			return (start, 160);
		}

		return (start, trimmed.Length);
	}

	static Location CreateLocation(string filePath, SourceText sourceText, int lineIndex, int startColumn, int length)
	{
		var line = sourceText.Lines[lineIndex];
		var lineLength = line.Span.Length;
		startColumn = Math.Max(0, Math.Min(startColumn, lineLength));
		length = Math.Max(1, Math.Min(length, Math.Max(1, lineLength - startColumn)));
		var span = new TextSpan(line.Start + startColumn, length);
		var endColumn = Math.Min(lineLength, startColumn + length);
		return Location.Create(filePath, span, new LinePositionSpan(new LinePosition(lineIndex, startColumn), new LinePosition(lineIndex, endColumn)));
	}

	static string FormatMessage(string errorMessage, SourceInfo sourceInfo)
	{
		var message = errorMessage;
		if (!string.IsNullOrWhiteSpace(sourceInfo.FilePath))
			message += $" File: {sourceInfo.FilePath}";
		if (sourceInfo.LineNumber > 0)
			message += $"; Line: {sourceInfo.LineNumber}";
		if (sourceInfo.ColumnNumber > 0)
			message += $"; Column: {sourceInfo.ColumnNumber}";
		if (!string.IsNullOrWhiteSpace(sourceInfo.Excerpt))
			message += $"; Source: {sourceInfo.Excerpt}";
		return message;
	}

	static string StripLineInfoFromXmlExceptionMessage(string message)
	{
		var lineIndex = message.LastIndexOf(" Line ", StringComparison.Ordinal);
		if (lineIndex > 0)
			return message.Substring(0, lineIndex).TrimEnd('.', ' ');
		return message;
	}

	static IXmlLineInfo ExtractLineInfoFromMessage(string message)
	{
		var lineIndex = message.LastIndexOf(" Line ", StringComparison.Ordinal);
		if (lineIndex > 0)
		{
			var lineInfoPart = message.Substring(lineIndex + 6);
			var parts = lineInfoPart.Split(new[] { ", position " }, StringSplitOptions.None);
			if (parts.Length == 2)
			{
				var lineStr = parts[0].Trim();
				var posStr = parts[1].TrimEnd('.', ' ');
				if (int.TryParse(lineStr, out var lineNumber) && int.TryParse(posStr, out var linePosition))
					return new XmlLineInfo(lineNumber, linePosition);
			}
		}
		return new XmlLineInfo();
	}

	readonly record struct SourceInfo(Location? Location, string? FilePath, int LineNumber, int ColumnNumber, string? Excerpt);
}
