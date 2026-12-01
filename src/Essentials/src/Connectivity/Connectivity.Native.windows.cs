using System;
using Windows.Win32;
using Windows.Win32.Networking.NetworkListManager;
using Windows.Win32.System.Com;

namespace Microsoft.Maui.Networking
{
	internal static class ConnectivityNativeHelper
	{
		internal static unsafe NLM_CONNECTIVITY GetConnectivity()
		{
			var classId = new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B");
			INetworkListManager* networkList = null;
			IEnumNetworks* networks = null;

			try
			{
				PInvoke.CoCreateInstance(classId, null, CLSCTX.CLSCTX_ALL, out networkList).ThrowOnFailure();
				networks = networkList->GetNetworks(NLM_ENUM_NETWORK.NLM_ENUM_NETWORK_CONNECTED);

				while (true)
				{
					INetwork* network = null;
					uint fetched = 0;
					try
					{
						networks->Next(1, &network, &fetched);
						if (fetched == 0)
							return NLM_CONNECTIVITY.NLM_CONNECTIVITY_DISCONNECTED;

						// Preserve the Windows 10 workaround's first-connected-network behavior.
						if (network->IsConnected)
							return network->GetConnectivity();
					}
					finally
					{
						if (network != null)
							network->Release();
					}
				}
			}
			finally
			{
				if (networks != null)
					networks->Release();
				if (networkList != null)
					networkList->Release();
			}
		}
	}
}
