#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.TestUtils.DeviceTests.Runners.HeadlessRunner;
#if WINDOWS
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Maui.Dispatching;
#endif
#if IOS || MACCATALYST
using Microsoft.Win32.SafeHandles;
#endif

namespace Microsoft.Maui.TestUtils.DeviceTests.Runners;

class MauiTestApplication : Application
{
	protected override Window CreateWindow(IActivationState? activationState)
	{
		var page = new ContentPage();
#if WINDOWS || IOS || MACCATALYST
		int started = 0;
		page.Loaded += async (_, _) =>
		{
			if (Interlocked.Exchange(ref started, 1) != 0)
				return;

			try
			{
#if MACCATALYST
				ActivateCatalystApplication();
#endif
				var services = IPlatformApplication.Current!.Services;
				var runner = services.GetRequiredService<HeadlessTestRunner>();
#if WINDOWS
				WindowsUiTestFramework.ConfigureDispatcher(action => page.Dispatcher.DispatchAsync(action));
				var errorDirectory = services.GetRequiredService<TestOptions>().TestAssembly
					.GetCustomAttributes<AssemblyMetadataAttribute>()
					.SingleOrDefault(attribute => attribute.Key == "MauiTestResultsDirectory")?.Value;
				if (string.IsNullOrEmpty(errorDirectory))
					errorDirectory = Path.Combine(Environment.CurrentDirectory, "TestResults");
				Directory.CreateDirectory(errorDirectory);
				var fatalLog = Path.Combine(errorDirectory, $"native-unhandled-{Environment.ProcessId}.log");
				global::Microsoft.UI.Xaml.Application.Current.UnhandledException += (_, args) =>
				{
					File.AppendAllText(fatalLog, args.Exception + Environment.NewLine);
					using var output = new StreamWriter(Console.OpenStandardError()) { AutoFlush = true };
					output.WriteLine(args.Exception);
					WriteWindowsProcessDump(errorDirectory);
				};
				AppDomain.CurrentDomain.UnhandledException += (_, args) =>
				{
					File.AppendAllText(fatalLog, args.ExceptionObject + Environment.NewLine);
					WriteWindowsProcessDump(errorDirectory);
				};
#endif
				var directory =
#if IOS || MACCATALYST
					Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
#else
					Environment.CurrentDirectory;
#endif
#if WINDOWS
				var exitCode = await runner.RunWithControllerAsync(
					Path.Combine(directory, "TestResults"),
					WindowsTestActivation.GetArguments(services.GetRequiredService<TestOptions>().TestAssembly));
				ExitWindowsProcess(exitCode);
#else
				var result = await runner.RunAsync(
					Path.Combine(directory, "TestResults"),
					Environment.GetCommandLineArgs()[1..]);
#if IOS || MACCATALYST
				WriteAppleResult(
					$"TEST_RESULT: passed={result.Passed}\n" +
					$"TEST_RESULT: failed={result.Failed}\n" +
					$"TEST_RESULT: skipped={result.Skipped}\n" +
					$"TEST_RESULT: resultsPath={result.ResultsPath}\n" +
					(result.ExitCode != 0 && result.Failed == 0 ? $"TEST_RESULT: error=The test runner exited with code {result.ExitCode}.\n" : string.Empty));
#endif
				Environment.Exit(result.ExitCode);
#endif
			}
			catch (Exception exception)
			{
				Console.Error.WriteLine(exception);
#if IOS || MACCATALYST
				WriteAppleResult($"TEST_RESULT: error={exception}\n");
#endif
#if WINDOWS
				ExitWindowsProcess(1);
#else
				Environment.Exit(1);
#endif
			}
		};
#endif
		return new Window(page);
	}

#if WINDOWS
	const uint GdiObjectSnapshotThreshold = 8000;
	static int _windowsDumpStarted;
	static string? _windowsResourceDumpDirectory;

	/// <summary>
	/// Ends the test process without running native DLL detach. With Windows App SDK 2.7, the process
	/// hangs in DLL detach during <see cref="Environment.Exit(int)"/> until the host kills it with exit
	/// code 0xDEAD. The results have been written by this point, so only the console needs flushing.
	/// </summary>
	static void ExitWindowsProcess(int exitCode)
	{
		Console.Out.Flush();
		Console.Error.Flush();
		unsafe
		{
			// SAFETY: GetCurrentProcess returns a pseudo-handle that needs no lifetime management.
			TerminateProcess(GetCurrentProcess(), unchecked((uint)exitCode));
		}
		Environment.Exit(exitCode);
	}

	internal static void ConfigureWindowsResourceDiagnostics(string directory)
	{
		Volatile.Write(ref _windowsResourceDumpDirectory, directory);
		Console.WriteLine($"Native resource diagnostics: process={Environment.ProcessId}, GDI snapshot threshold={GdiObjectSnapshotThreshold}.");
	}

	internal static void WriteWindowsTrace(string testName, System.Collections.Generic.IEnumerable<string> lines)
	{
		var directory = Volatile.Read(ref _windowsResourceDumpDirectory);
		if (directory is null)
			return;

		try
		{
			File.AppendAllLines(
				Path.Combine(directory, $"cvtrace-{Environment.ProcessId}.log"),
				new[] { $"=== {testName}" }.Concat(lines));
		}
		catch (Exception exception)
		{
			Console.Error.WriteLine($"Could not write the CarouselView trace: {exception.Message}");
		}
	}

	internal static void CaptureWindowsTestFailureDump(string testName)
	{
		var directory = Volatile.Read(ref _windowsResourceDumpDirectory);
		if (directory is null || Volatile.Read(ref _windowsDumpStarted) != 0)
			return;

		Console.Error.WriteLine($"Native test failure: {testName}. Capturing an owned-process snapshot.");
		WriteWindowsProcessDump(directory);
	}

	internal static void CaptureWindowsResourcePressureDump()
	{
		var directory = Volatile.Read(ref _windowsResourceDumpDirectory);
		if (directory is null || Volatile.Read(ref _windowsDumpStarted) != 0)
			return;

		try
		{
			using var process = Process.GetCurrentProcess();
			uint gdiObjects;
			unsafe
			{
				// SAFETY: queries a counter for the current process handle, which the using declaration keeps open.
				gdiObjects = GetGuiResources(process.Handle, 0);
			}
			var error = Marshal.GetLastPInvokeError();
			if (gdiObjects == 0 && error != 0)
				throw new Win32Exception(error);
			if (gdiObjects >= GdiObjectSnapshotThreshold)
			{
				Console.Error.WriteLine($"Native resource pressure: process={process.Id}, GDI objects={gdiObjects}. Capturing an owned-process snapshot.");
				WriteWindowsProcessDump(directory);
			}
		}
		catch (Win32Exception exception)
		{
			Volatile.Write(ref _windowsResourceDumpDirectory, null);
			Console.Error.WriteLine($"Could not inspect native GDI resource usage: {exception}");
		}
	}

	/// <summary>Captures a snapshot of a hung test even if an earlier failure already captured one.</summary>
	internal static void CaptureWindowsHangDump(string testName)
	{
		var directory = Volatile.Read(ref _windowsResourceDumpDirectory);
		if (directory is null)
			return;

		Console.Error.WriteLine($"Native test hang: {testName}. Capturing an owned-process snapshot.");
		WriteWindowsProcessDump(directory, "-hang");
	}

	static void WriteWindowsProcessDump(string directory) =>
		WriteWindowsProcessDump(directory, string.Empty);

	static void WriteWindowsProcessDump(string directory, string suffix)
	{
		if (suffix.Length == 0 && Interlocked.Exchange(ref _windowsDumpStarted, 1) != 0)
			return;

		var path = Path.Combine(directory, $"native-process-{Environment.ProcessId}{suffix}.dmp");
		try
		{
			// DbgHelp must run off the faulting UI thread; never mark the exception handled.
			Task.Factory.StartNew(() =>
			{
				var pending = path + ".pending";
				using (var process = Process.GetCurrentProcess())
				using (var dump = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
				{
					const MiniDumpType flags = MiniDumpType.WithFullMemory | MiniDumpType.WithHandleData |
						MiniDumpType.WithFullMemoryInfo | MiniDumpType.WithThreadInfo;
					bool written;
					unsafe
					{
						// SAFETY: the process and file handles are owned by the enclosing using blocks, and the optional
						// exception, user-stream and callback pointers are all null.
						written = MiniDumpWriteDump(process.Handle, process.Id, dump.SafeFileHandle, flags,
							IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
					}
					if (!written)
					{
						var error = Marshal.GetLastPInvokeError();
						throw new Win32Exception(error, $"MiniDumpWriteDump failed with 0x{error:X8}.");
					}
				}
				File.Move(pending, path);
			}, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)
				.WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
			Console.Error.WriteLine($"Native process dump: {path}");
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception or TimeoutException)
		{
			Console.Error.WriteLine($"Could not capture native process dump '{path}': {exception}");
		}
	}

	[Flags]
	enum MiniDumpType : uint
	{
		WithFullMemory = 0x00000002,
		WithHandleData = 0x00000004,
		WithFullMemoryInfo = 0x00000800,
		WithThreadInfo = 0x00001000
	}

	[DllImport("dbghelp.dll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	static unsafe extern bool MiniDumpWriteDump(IntPtr process, int processId,
		Microsoft.Win32.SafeHandles.SafeFileHandle file, MiniDumpType dumpType,
		IntPtr exceptionParameters, IntPtr userStreams, IntPtr callback);

	[DllImport("user32.dll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	static unsafe extern uint GetGuiResources(IntPtr process, uint flags);

	[DllImport("kernel32.dll")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	static unsafe extern IntPtr GetCurrentProcess();

	[DllImport("kernel32.dll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	static unsafe extern bool TerminateProcess(IntPtr process, uint exitCode);
#endif

#if MACCATALYST
	// dotnet test starts the app executable directly rather than through LaunchServices, so the app is not
	// activated and its window stays inactive. UIKit animations (for example animated scrolls) then do not
	// complete reliably, so activate the app like 'open' (and XHarness) did.
	static void ActivateCatalystApplication()
	{
		// SAFETY: NSApplication is a valid class, sharedApplication returns the process-lifetime singleton (or nil,
		// which is checked), and both signatures match the selectors' Objective-C types.
		unsafe
		{
			var application = IntPtr_objc_msgSend(ObjCRuntime.Class.GetHandle("NSApplication"), ObjCRuntime.Selector.GetHandle("sharedApplication"));
			if (application != IntPtr.Zero)
				void_objc_msgSend_bool(application, ObjCRuntime.Selector.GetHandle("activateIgnoringOtherApps:"), true);
		}
	}

	[System.Runtime.InteropServices.DllImport(ObjCRuntime.Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
	static unsafe extern IntPtr IntPtr_objc_msgSend(IntPtr receiver, IntPtr selector);

	[System.Runtime.InteropServices.DllImport(ObjCRuntime.Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
	static unsafe extern void void_objc_msgSend_bool(IntPtr receiver, IntPtr selector, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.I1)] bool value);
#endif

#if IOS || MACCATALYST
	static void WriteAppleResult(string result)
	{
		// Avoid the NSLog prefix so the native proxy can read its result records.
		using var output = new StreamWriter(new FileStream(
			new SafeFileHandle((nint)1, ownsHandle: false), FileAccess.Write));
		output.Write(result);
	}
#endif
}
