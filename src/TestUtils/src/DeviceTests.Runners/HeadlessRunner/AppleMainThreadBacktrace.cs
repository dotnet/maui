#if IOS || MACCATALYST
#nullable enable
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Microsoft.Maui.TestUtils.DeviceTests.Runners.HeadlessRunner;

/// <summary>
/// Samples the native stack of a blocked main thread. FailFast does not leave an OS crash report for the
/// test app, so this is the only record of what the main thread was doing when a test hung.
/// </summary>
static class AppleMainThreadBacktrace
{
	const int ArmThreadState64 = 6;
	const int ArmThreadState64Count = 68;
	const int MaxFrames = 128;
	const ulong AddressMask = 0x0000_7FFF_FFFF_FFFF;

	public static string Describe(int samples, TimeSpan interval)
	{
		if (RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
			return "TEST_HANG: Main thread sampling is only implemented for arm64.";

		var description = new StringBuilder();
		Span<ulong> frames = stackalloc ulong[MaxFrames];
		for (int sample = 0; sample < samples; sample++)
		{
			if (sample > 0)
				Thread.Sleep(interval);

			int count = Capture(frames, out var error);
			description.AppendLine($"TEST_HANG: Main thread sample {sample + 1} of {samples}:");
			if (error is not null)
			{
				description.AppendLine($"TEST_HANG:   {error}");
				continue;
			}

			for (int i = 0; i < count; i++)
				description.AppendLine($"TEST_HANG:   #{i:D2} {Symbolize(frames[i])}");
		}

		return description.ToString();
	}

	// Allocation-free between suspend and resume: the main thread can hold the allocator or a runtime lock.
	static int Capture(Span<ulong> frames, out string? error)
	{
		error = null;
		var mainThread = pthread_main_thread_np();
		ulong stackTop;
		ulong stackBottom;
		uint machThread;
		unsafe
		{
			// SAFETY: pthread_main_thread_np returns the live main thread, which outlives this process' test run.
			stackTop = (ulong)pthread_get_stackaddr_np(mainThread);
			stackBottom = stackTop - (ulong)pthread_get_stacksize_np(mainThread);
			machThread = pthread_mach_thread_np(mainThread);
		}

		int result;
		unsafe
		{
			// SAFETY: suspending another thread of this process; it is resumed below before anything else runs here.
			result = thread_suspend(machThread);
		}
		if (result != 0)
		{
			error = $"thread_suspend failed with {result}.";
			return 0;
		}

		int count = 0;
		int stateResult = 0;
		try
		{
			Span<ulong> state = stackalloc ulong[ArmThreadState64Count / 2];
			uint stateCount = ArmThreadState64Count;
			unsafe
			{
				// SAFETY: state holds ARM_THREAD_STATE64_COUNT 32-bit words, and stateCount says so.
				fixed (ulong* statePointer = state)
					stateResult = thread_get_state(machThread, ArmThreadState64, statePointer, &stateCount);
			}
			if (stateResult != 0)
				return 0;

			// x0-x28, then fp (x29), lr (x30), sp and pc.
			ulong fp = state[29];
			frames[count++] = state[32] & AddressMask;
			frames[count++] = state[30] & AddressMask;
			while (count < frames.Length && fp >= stackBottom && fp + 16 <= stackTop && (fp & 7) == 0)
			{
				ulong next;
				ulong returnAddress;
				unsafe
				{
					// SAFETY: fp lies inside the suspended main thread's stack bounds, so both words are mapped,
					// and the thread cannot change them while it is suspended.
					next = *(ulong*)fp;
					returnAddress = *(ulong*)(fp + 8);
				}

				if (returnAddress == 0)
					break;
				frames[count++] = returnAddress & AddressMask;
				if (next <= fp)
					break;
				fp = next;
			}
		}
		finally
		{
			unsafe
			{
				// SAFETY: resumes the thread suspended above.
				thread_resume(machThread);
			}
		}

		if (stateResult != 0)
			error = $"thread_get_state failed with {stateResult}.";
		return count;
	}

	static string Symbolize(ulong address)
	{
		DlInfo info;
		int found;
		unsafe
		{
			// SAFETY: dladdr only reads the address and fills the caller's Dl_info.
			found = dladdr((nint)address, &info);
		}
		if (found == 0)
			return $"0x{address:x} (managed or unknown code)";

		string? path;
		string? symbol;
		unsafe
		{
			// SAFETY: dladdr succeeded, so both fields are null or point to NUL-terminated strings owned by dyld.
			path = Marshal.PtrToStringUTF8(info.FileName);
			symbol = Marshal.PtrToStringUTF8(info.SymbolName);
		}
		var image = path is null ? "?" : System.IO.Path.GetFileName(path);
		return symbol is null
			? $"0x{address:x} {image}+0x{address - (ulong)info.FileBase:x}"
			: $"0x{address:x} {image} {symbol}+0x{address - (ulong)info.SymbolAddress:x}";
	}

	[StructLayout(LayoutKind.Sequential)]
	struct DlInfo
	{
		public nint FileName;
		public nint FileBase;
		public nint SymbolName;
		public nint SymbolAddress;
	}

	[DllImport("/usr/lib/libSystem.dylib")]
	static safe extern nint pthread_main_thread_np();

	/// <safety>The thread must be live.</safety>
	[DllImport("/usr/lib/libSystem.dylib")]
	static unsafe extern uint pthread_mach_thread_np(nint thread);

	/// <safety>The thread must be live.</safety>
	[DllImport("/usr/lib/libSystem.dylib")]
	static unsafe extern nint pthread_get_stackaddr_np(nint thread);

	/// <safety>The thread must be live.</safety>
	[DllImport("/usr/lib/libSystem.dylib")]
	static unsafe extern nuint pthread_get_stacksize_np(nint thread);

	/// <safety>The caller must resume the thread and must not block on anything the thread may hold meanwhile.</safety>
	[DllImport("/usr/lib/libSystem.dylib")]
	static unsafe extern int thread_suspend(uint thread);

	/// <safety>The thread must have been suspended by the caller.</safety>
	[DllImport("/usr/lib/libSystem.dylib")]
	static unsafe extern int thread_resume(uint thread);

	/// <safety>state must hold count 32-bit words for the flavor.</safety>
	[DllImport("/usr/lib/libSystem.dylib")]
	static unsafe extern int thread_get_state(uint thread, int flavor, ulong* state, uint* count);

	/// <safety>info must point to a writable Dl_info.</safety>
	[DllImport("/usr/lib/libSystem.dylib")]
	static unsafe extern int dladdr(nint address, DlInfo* info);
}
#endif
