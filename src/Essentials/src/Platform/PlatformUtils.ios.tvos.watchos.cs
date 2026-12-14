using System;
using System.Runtime.InteropServices;
using System.Text;
using Foundation;
using ObjCRuntime;

namespace Microsoft.Maui.ApplicationModel
{
	static class PlatformUtils
	{
#if __IOS__
		[DllImport(Constants.SystemLibrary, EntryPoint = "sysctlbyname")]
#else
		[DllImport(Constants.libSystemLibrary, EntryPoint = "sysctlbyname")]
#endif
		static unsafe extern int SysctlByName([MarshalAs(UnmanagedType.LPStr)] string property, byte[] output, ref nuint oldLen, IntPtr newp, nuint newlen);

		internal static string GetSystemLibraryProperty(string property)
		{
			nuint propertyLength = 0;
			// SAFETY: A null output buffer only queries the required length.
			if (unsafe(SysctlByName(property, null!, ref propertyLength, IntPtr.Zero, 0)) != 0 || propertyLength == 0)
			{
				throw new InvalidOperationException("Unable to read length of property.");
			}

			var value = new byte[checked((int)propertyLength)];
			// SAFETY: The managed buffer is pinned for the call and propertyLength matches its size.
			if (unsafe(SysctlByName(property, value, ref propertyLength, IntPtr.Zero, 0)) != 0)
			{
				throw new InvalidOperationException("Unable to read property.");
			}

			var length = Array.IndexOf(value, (byte)0, 0, checked((int)propertyLength));
			return Encoding.UTF8.GetString(value, 0, length >= 0 ? length : checked((int)propertyLength));
		}

		internal static void BeginInvokeOnMainThread(Action action)
		{
			NSRunLoop.Main.BeginInvokeOnMainThread(action);
		}
	}
}
