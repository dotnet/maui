#nullable enable
using System;

namespace Microsoft.Maui
{
	/// <summary>
	/// Represents a font file.
	/// </summary>
	public class FontFile
	{
		/// <summary>
		/// Supported extensions for <see cref="FontFile"/>.
		/// </summary>
		public static readonly string[] Extensions = { ".ttf", ".otf", };

		/// <summary>
		/// The filename for this font.
		/// </summary>
		/// <remarks>This should not include the extension. If you want the filename including the extension use <see cref="FileNameWithExtension()"/>.</remarks>
		public string? FileName { get; set; }

		/// <summary>
		/// The filename extension for this font.
		/// </summary>
		public string? Extension { get; set; }

		/// <summary>
		/// The font PostScript name as read from the font file.
		/// </summary>
		/// <remarks>Some platforms have issues with spaces in the PostScript name. In this property spaces might be stripped.
		/// To get the PostScript name with spaces (if it had any) use <see cref="GetPostScriptNameWithSpaces"/>.</remarks>
		public string? PostScriptName { get; set; }

		/// <summary>
		/// Gets the filename of this font file with the provided extension appended to the end.
		/// </summary>
		/// <param name="extension">The extension to append to the font filename.</param>
		/// <returns>The filename of this font file including the given extension.</returns>
		/// <remarks>The value for <paramref name="extension"/> should include a leading dot (.) character.</remarks>
		public string FileNameWithExtension(string? extension) => $"{FileName}{extension}";

		/// <summary>
		/// Gets the filename of this font file, including the extension.
		/// </summary>
		/// <returns>The filename of this font file, including the extension.</returns>
		/// <remarks>This returns the combination of <see cref="FileName"/> and <see cref="Extension"/>.</remarks>
		public string FileNameWithExtension() => FileNameWithExtension(Extension);

		/// <summary>
		/// Gets the font PostScript name as read from the font file, including any spaces if it had any.
		/// </summary>
		/// <returns>The font PostScript name including spaces.</returns>
		public string GetPostScriptNameWithSpaces() => GetFontName(PostScriptName!);

		/// <summary>
		/// Creates a new instance of a <see cref="FontFile"/> object based on the value in <paramref name="input"/>.
		/// </summary>
		/// <param name="input">Can either be a filename or font family name.</param>
		/// <returns>A new <see cref="FontFile"/> object with all the information that could be deduced through <paramref name="input"/>.</returns>
		/// <exception cref="ArgumentNullException">Thrown if <paramref name="input"/> is <see langword="null"/></exception>
		public static FontFile FromString(string input)
		{
			_ = input ?? throw new ArgumentNullException(nameof(input));

			var hashIndex = input.IndexOfChar('#');
			//UWP names require Spaces. Sometimes people may use those, "CuteFont-Regular#Cute Font" should be "CuteFont-Regular#CuteFont"
			string postScriptName = input;
			if (hashIndex > 0)
			{
				postScriptName = input.Substring(hashIndex + 1);
				if (postScriptName.ContainsChar(' '))
					postScriptName = postScriptName.Replace(" ", "", StringComparison.Ordinal);
			}

			//Get the fontFamily name;
			ReadOnlySpan<char> fontFamilyName = hashIndex > 0 ? input.AsSpan(0, hashIndex) : input.AsSpan();

			string? foundExtension = null;
			foreach (var extension in Extensions)
			{
				if (fontFamilyName.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
				{
					foundExtension = extension;
					fontFamilyName = fontFamilyName.Slice(0, fontFamilyName.Length - foundExtension.Length);
					break;
				}
			}

			return new FontFile
			{
				// fontFamilyName is a prefix of input, so equal lengths means it is the whole input
				FileName = fontFamilyName.Length == input.Length ? input : fontFamilyName.ToString(),
				Extension = foundExtension,
				PostScriptName = postScriptName,
			};
		}

		static string GetFontName(string fontFamily)
		{
			_ = fontFamily ?? throw new ArgumentNullException(nameof(fontFamily));

			if (fontFamily.ContainsChar(' '))
			{
				//We are done, they have spaces, they have it handled.
				return fontFamily;
			}

			var index = fontFamily.AsSpan().LastIndexOf('-');
			var cleansedString = index > 0 ? fontFamily.AsSpan(0, index) : fontFamily.AsSpan();

			// Every character adds at most one separator, so the result is never more than twice as long
			Span<char> result = cleansedString.Length <= 256
				? stackalloc char[cleansedString.Length * 2]
				: new char[cleansedString.Length * 2];
			int length = 0;
			int segmentStart = 0;
			char lastCharacter = ' ';
			bool multipleCaps = false;

			foreach (var c in cleansedString)
			{
				//Always break on these characters
				if (c == '_' || c == '-')
				{
					StartNewSegment(result, ref length, ref segmentStart);
					//Reset everything,
					lastCharacter = ' ';
					multipleCaps = false;
				}
				else
				{
					if (char.IsUpper(c))
					{
						//If the last character is lowercase, we are in a new CamelCase font
						if (char.IsLower(lastCharacter))
						{
							StartNewSegment(result, ref length, ref segmentStart);
							lastCharacter = ' ';
						}
						else if (char.IsUpper(lastCharacter))
						{
							multipleCaps = true;
						}
					}

					//Detect multiple UpperCase letters so we can separate things like PTSansNarrow into "PT Sans Narrow"
					else if (multipleCaps && length - segmentStart > 1)
					{
						// Move the last character of the current segment into a new segment
						result[length] = result[length - 1];
						result[length - 1] = ' ';
						segmentStart = length;
						length++;
						//Reset everything so it doesnt do a space
						multipleCaps = false;
						lastCharacter = ' ';
					}

					result[length++] = c;
					lastCharacter = c;
				}
			}

			//Send what is left, unless it is only whitespace (which also drops the separator before it)
			var lastSegment = result.Slice(segmentStart, length - segmentStart).Trim();
			if (lastSegment.IsEmpty)
			{
				length = segmentStart > 0 ? segmentStart - 1 : 0;
			}
			else
			{
				lastSegment.CopyTo(result.Slice(segmentStart));
				length = segmentStart + lastSegment.Length;
			}

			return result.Slice(0, length).ToString();

			static void StartNewSegment(Span<char> result, ref int length, ref int segmentStart)
			{
				result[length++] = ' ';
				segmentStart = length;
			}
		}
	}
}