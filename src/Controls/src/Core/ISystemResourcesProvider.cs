#nullable disable
using System;
using System.ComponentModel;

namespace Microsoft.Maui.Controls.Internals
{
	// Providers implementing this marker define only the Device.Styles keys.
	internal interface IDeviceStylesResourcesProvider { }

	[Obsolete("ISystemResourcesProvider is retained for binary compatibility only. See https://github.com/dotnet/maui/issues/30927", error: true)]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public interface ISystemResourcesProvider
	{
		IResourceDictionary GetSystemResources();
	}

	interface IPlatformSystemResourcesProvider
	{
		IResourceDictionary GetSystemResources();
	}
}
