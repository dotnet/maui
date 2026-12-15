using Microsoft.Maui.Platform;

namespace Microsoft.Maui.Handlers
{
	/// <summary>
	/// A label handler whose platform view is an <c>AppCompatTextView</c> (<see cref="MauiTextView"/>), as <see cref="LabelHandler"/>
	/// was before .NET 12. It uses the same mappers as <see cref="LabelHandler"/>.
	/// </summary>
	/// <remarks>
	/// <see cref="LabelHandler"/> uses a plain <c>android.widget.TextView</c>, which is enough for ordinary text. Use this handler
	/// for labels that need what AppCompat adds:
	/// the EmojiCompat backport of emoji that are newer than the system font, or the text classifier and selection menu fixes
	/// for selectable text on Android 8.0 and 8.1. To get the AppCompat view for every label, set the <c>UseAppCompatLabel</c> MSBuild property to <c>true</c>.
	/// </remarks>
	public class AppCompatLabelHandler : LabelHandler
	{
		protected override MauiTextView CreatePlatformView()
		{
			return new MauiTextView(Context);
		}
	}
}
