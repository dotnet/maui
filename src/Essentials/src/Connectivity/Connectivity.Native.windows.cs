using System;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Networking.NetworkListManager;
using Windows.Win32.System.Com;

namespace Microsoft.Maui.Networking
{
	internal static class ConnectivityNativeHelper
	{
		const int RpcEChangedMode = unchecked((int)0x80010106);

		internal static NLM_CONNECTIVITY GetConnectivity()
		{
			HRESULT initialization;
			// SAFETY: COM reserves the first parameter; it must be null.
			unsafe
			{
				initialization = PInvoke.CoInitializeEx(null, COINIT.COINIT_MULTITHREADED);
			}
			// An existing STA can use the network list manager without changing its apartment.
			if (initialization != (HRESULT)RpcEChangedMode)
				initialization.ThrowOnFailure();

			try
			{
				return GetApartmentConnectivity();
			}
			finally
			{
				// Both S_OK and S_FALSE acquire a COM initialization reference.
				if (initialization.Succeeded)
					PInvoke.CoUninitialize();
			}
		}

		static unsafe NLM_CONNECTIVITY GetApartmentConnectivity()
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
