#nullable enable
#if __IOS__ || MACCATALYST
using PlatformView = Microsoft.Maui.Platform.MauiCheckBox;
#elif __ANDROID__
using PlatformView = Google.Android.Material.CheckBox.MaterialCheckBox;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.CheckBox;
#elif (NETSTANDARD || !PLATFORM)
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui.Handlers
{
	/// <summary>Represents a handler for an <see cref="ITriStateCheckbox"/>.</summary>
	public partial interface ITriStateCheckboxHandler : IViewHandler
	{
		new ITriStateCheckbox VirtualView { get; }
		new PlatformView PlatformView { get; }
	}
}
