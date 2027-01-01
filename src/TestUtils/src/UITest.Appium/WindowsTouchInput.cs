using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using OpenQA.Selenium.Appium;

namespace UITest.Appium;

internal static class WindowsTouchInput
{
	static readonly object InjectionLock = new();
	static bool _initialized;

	internal static void TouchAndHold(AppiumDriver driver, float x, float y)
		=> PerformGesture(driver, new PointF(x, y), new PointF(x, y), TimeSpan.FromSeconds(2));

	internal static void Swipe(AppiumDriver driver, Point start, Point end, TimeSpan duration)
		=> PerformGesture(driver, start, end, duration);

	static void PerformGesture(AppiumDriver driver, PointF start, PointF end, TimeSpan duration)
	{
		if (!OperatingSystem.IsWindows())
			throw new PlatformNotSupportedException("WinCore touch injection requires the test runner on the same Windows desktop as Appium.");

		if (duration <= TimeSpan.Zero)
			throw new ArgumentOutOfRangeException(nameof(duration), "The touch gesture duration must be positive.");

		// WinCore reports physical pixels; a DPI-unaware runner must not scale injected touch positions.
		var previousDpiContext = SetThreadDpiAwarenessContext((nint)(-4));
		if (previousDpiContext == 0)
			throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not set the touch-injection thread's DPI awareness.");
		try
		{
			InjectGesture(driver, start, end, duration);
		}
		finally
		{
			if (SetThreadDpiAwarenessContext(previousDpiContext) == 0)
				throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not restore the touch-injection thread's DPI awareness.");
		}
	}

	static void InjectGesture(AppiumDriver driver, PointF start, PointF end, TimeSpan duration)
	{
		var handle = checked((nint)Convert.ToInt64(driver.CurrentWindowHandle, 16));
		if (!IsWindow(handle))
			throw new InvalidOperationException("The WinCore window is not available on the test runner's Windows desktop.");

		var origin = driver.Manage().Window.Position;
		var startPoint = new Point(checked(origin.X + (int)start.X), checked(origin.Y + (int)start.Y));
		var endPoint = new Point(checked(origin.X + (int)end.X), checked(origin.Y + (int)end.Y));

		lock (InjectionLock)
		{
			if (!_initialized)
			{
				const uint TouchFeedbackNone = 3;
				if (!InitializeTouchInjection(1, TouchFeedbackNone))
					throw new Win32Exception(Marshal.GetLastWin32Error(), "InitializeTouchInjection failed.");
				_initialized = true;
			}

			var contact = new PointerTouchInfo
			{
				PointerInfo = new PointerInfo
				{
					PointerType = 2, // PT_TOUCH
					PointerId = 0,
					PixelLocation = startPoint,
					PointerFlags = PointerFlags.Down | PointerFlags.InRange | PointerFlags.InContact
				},
				TouchMask = 1, // TOUCH_MASK_CONTACTAREA
			};
			SetContactLocation(ref contact, startPoint);

			Inject(ref contact);
			bool completed = false;
			try
			{
				var timer = Stopwatch.StartNew();
				while (true)
				{
					// Windows requires update frames even when the contact is stationary.
					Thread.Sleep(20);
					var progress = Math.Min(1, timer.Elapsed.TotalMilliseconds / duration.TotalMilliseconds);
					SetContactLocation(ref contact, new Point(
						checked((int)Math.Round(startPoint.X + ((double)endPoint.X - startPoint.X) * progress)),
						checked((int)Math.Round(startPoint.Y + ((double)endPoint.Y - startPoint.Y) * progress))));
					contact.PointerInfo.PointerFlags = PointerFlags.Update | PointerFlags.InRange | PointerFlags.InContact;
					Inject(ref contact);
					if (progress >= 1)
						break;
				}
				completed = true;
			}
			finally
			{
				Thread.Sleep(20);
				contact.PointerInfo.PointerFlags = completed ? PointerFlags.Up : PointerFlags.Up | PointerFlags.Canceled;
				Inject(ref contact);
			}
		}
	}

	static void SetContactLocation(ref PointerTouchInfo contact, Point point)
	{
		contact.PointerInfo.PixelLocation = point;
		contact.Contact = new NativeRect { Left = point.X - 2, Top = point.Y - 2, Right = point.X + 2, Bottom = point.Y + 2 };
	}

	static void Inject(ref PointerTouchInfo contact)
	{
		if (!InjectTouchInput(1, ref contact))
		{
			var error = Marshal.GetLastWin32Error();
			throw new Win32Exception(error, $"InjectTouchInput failed ({error}): {new Win32Exception(error).Message}");
		}
	}

	[DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool InitializeTouchInjection(uint maxCount, uint mode);

	[DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool InjectTouchInput(uint count, ref PointerTouchInfo contacts);

	[DllImport("user32.dll", ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool IsWindow(nint handle);

	[DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
	static extern nint SetThreadDpiAwarenessContext(nint dpiContext);

	[Flags]
	enum PointerFlags : uint
	{
		InRange = 0x00000002,
		InContact = 0x00000004,
		Canceled = 0x00008000,
		Down = 0x00010000,
		Update = 0x00020000,
		Up = 0x00040000
	}

	[StructLayout(LayoutKind.Sequential)]
	struct PointerInfo
	{
		public uint PointerType;
		public uint PointerId;
		public uint FrameId;
		public PointerFlags PointerFlags;
		public nint SourceDevice;
		public nint WindowTarget;
		public Point PixelLocation;
		public Point HimetricLocation;
		public Point PixelLocationRaw;
		public Point HimetricLocationRaw;
		public uint Time;
		public uint HistoryCount;
		public int InputData;
		public uint KeyStates;
		public ulong PerformanceCount;
		public uint ButtonChangeType;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct PointerTouchInfo
	{
		public PointerInfo PointerInfo;
		public uint TouchFlags;
		public uint TouchMask;
		public NativeRect Contact;
		public NativeRect ContactRaw;
		public uint Orientation;
		public uint Pressure;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct NativeRect
	{
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}
}