#nullable disable
using System;
using System.ComponentModel;

namespace Microsoft.Maui.Controls.Internals
{
	// Providers implementing this marker define only the Device.Styles keys.
	internal interface IDeviceStylesResourcesProvider { }

	[Obsolete]
	[EditorBrowsable(EditorBrowsableState.Never)]
	public interface ISystemResourcesProvider
	{
		IResourceDictionary GetSystemResources();
	}
}