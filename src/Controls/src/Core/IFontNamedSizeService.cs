#nullable disable
using System;

namespace Microsoft.Maui.Controls.Internals
{
	[Obsolete("Named font sizes are obsolete. Use explicit font sizes instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
	public interface IFontNamedSizeService
	{
		double GetNamedSize(NamedSize size, Type targetElementType, bool useOldSizes);
	}
}