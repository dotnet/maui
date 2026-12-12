#nullable disable
using System;
using System.ComponentModel;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls
{
	/// <summary>A utility class to interact with the current Device/Platform.</summary>
	[Obsolete("The Device class is obsolete. Use the Microsoft.Maui.Devices, Microsoft.Maui.ApplicationModel and IDispatcher APIs instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
	public static class Device
	{
		// this is just for those cases where the runtime needs to pre-load renderers
		[Obsolete("DefaultRendererAssembly is no longer used. See https://github.com/dotnet/maui/issues/30927", error: true)]
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static Assembly DefaultRendererAssembly { get; set; }

		/// <summary>The string "iOS", representing the iOS operating system.</summary>
		[Obsolete("Use Microsoft.Maui.Devices.DevicePlatform.iOS instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public const string iOS = "iOS";
		/// <summary>The string "Android", representing the Android operating system.</summary>
		[Obsolete("Use Microsoft.Maui.Devices.DevicePlatform.Android instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public const string Android = "Android";
		/// <summary>The string "UWP", representing the UWP operating system.</summary>
		[Obsolete("Use Microsoft.Maui.Devices.DevicePlatform.WinUI instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public const string UWP = "WinUI";
		/// <summary>The string "macOS", representing the macOS operating system.</summary>
		[Obsolete("Use Microsoft.Maui.Devices.DevicePlatform.macOS instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		internal const string macOS = "macOS";
		/// <summary>The string "GTK", representing the Linux operating system.</summary>
		[Obsolete("Use Microsoft.Maui.Devices.DevicePlatform.GTK instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		internal const string GTK = "GTK";
		/// <summary>The string "Tizen", representing the Tizen operating system.</summary>
		[Obsolete("Use Microsoft.Maui.Devices.DevicePlatform.Tizen instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public const string Tizen = "Tizen";
		[Obsolete("Use Microsoft.Maui.Devices.DevicePlatform.WinUI instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public const string WinUI = "WinUI";
		/// <summary>The string "WPF", representing the Windows Presentation Foundation framework.</summary>
		[Obsolete("Use Microsoft.Maui.Devices.DevicePlatform.WPF instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		internal const string WPF = "WPF";
		[Obsolete("Use Microsoft.Maui.Devices.DevicePlatform.MacCatalyst instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public const string MacCatalyst = "MacCatalyst";
		[Obsolete("Use Microsoft.Maui.Devices.DevicePlatform.tvOS instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public const string tvOS = "tvOS";

		/// <summary>Gets the kind of device that Microsoft.Maui.Controls is currently working on.</summary>
		[Obsolete("Use Microsoft.Maui.Devices.DeviceInfo.Idiom instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public static TargetIdiom Idiom
		{
			get
			{
				var idiom = DeviceInfo.Idiom;
				if (idiom == DeviceIdiom.Tablet)
					return TargetIdiom.Tablet;
				if (idiom == DeviceIdiom.Phone)
					return TargetIdiom.Phone;
				if (idiom == DeviceIdiom.Desktop)
					return TargetIdiom.Desktop;
				if (idiom == DeviceIdiom.TV)
					return TargetIdiom.TV;
				if (idiom == DeviceIdiom.Watch)
					return TargetIdiom.Watch;
				return TargetIdiom.Unsupported;
			}
		}

		/// <summary>Gets the kind of device that Microsoft.Maui.Controls is currently working on.</summary>
		[Obsolete("Use Microsoft.Maui.Devices.DeviceInfo.Platform instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public static string RuntimePlatform => DeviceInfo.Platform.ToString();

		/// <summary>Gets the flow direction on the device.</summary>
		/// <remarks>The following contains a few important points about flow direction from
		/// The default value of
		/// All</remarks>
		[Obsolete("Use Microsoft.Maui.ApplicationModel.AppInfo.RequestedLayoutDirection instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public static FlowDirection FlowDirection =>
			AppInfo.RequestedLayoutDirection == LayoutDirection.RightToLeft
				? FlowDirection.RightToLeft
				: FlowDirection.LeftToRight;

		/// <summary>Internal API for Microsoft.Maui.Controls platform use.</summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[Obsolete("Use BindableObject.Dispatcher.IsDispatchRequired instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public static bool IsInvokeRequired =>
			Application.Current.FindDispatcher().IsDispatchRequired;

		/// <summary>Invokes an Action on the device main (UI) thread.</summary>
		/// <param name="action">The Action to invoke</param>
		/// <remarks>This example shows how to set the Text of Label on the main thread, e.g. in response to an async event.</remarks>
		[Obsolete("Use BindableObject.Dispatcher.Dispatch() instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public static void BeginInvokeOnMainThread(Action action) =>
			Application.Current.FindDispatcher().Dispatch(action);

		/// <summary>Invokes an async function on the main thread and returns the result.</summary>
		/// <typeparam name="T">The return type of the function.</typeparam>
		/// <param name="func">The function to invoke.</param>
		/// <returns>A task containing the result of the function.</returns>
		[Obsolete("Use BindableObject.Dispatcher.DispatchAsync() instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public static Task<T> InvokeOnMainThreadAsync<T>(Func<T> func) =>
			Application.Current.FindDispatcher().DispatchAsync(func);

		/// <summary>Invokes an action on the main thread asynchronously.</summary>
		/// <param name="action">The action to invoke.</param>
		/// <returns>A task representing the async operation.</returns>
		[Obsolete("Use BindableObject.Dispatcher.DispatchAsync() instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public static Task InvokeOnMainThreadAsync(Action action) =>
			Application.Current.FindDispatcher().DispatchAsync(action);

		/// <summary>Invokes an async task-returning function on the main thread and returns the result.</summary>
		/// <typeparam name="T">The return type of the task.</typeparam>
		/// <param name="funcTask">The async function to invoke.</param>
		/// <returns>A task containing the result of the async function.</returns>
		[Obsolete("Use BindableObject.Dispatcher.DispatchAsync() instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public static Task<T> InvokeOnMainThreadAsync<T>(Func<Task<T>> funcTask) =>
			Application.Current.FindDispatcher().DispatchAsync(funcTask);

		/// <summary>Invokes an async task-returning function on the main thread.</summary>
		/// <param name="funcTask">The async function to invoke.</param>
		/// <returns>A task representing the async operation.</returns>
		[Obsolete("Use BindableObject.Dispatcher.DispatchAsync() instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public static Task InvokeOnMainThreadAsync(Func<Task> funcTask) =>
			Application.Current.FindDispatcher().DispatchAsync(funcTask);

		/// <summary>Returns the current <see cref="System.Threading.SynchronizationContext"/> from the main thread.</summary>
		/// <returns>The current <see cref="System.Threading.SynchronizationContext"/> from the main thread.</returns>
		[Obsolete("Use BindableObject.Dispatcher.GetSynchronizationContextAsync() instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public static Task<SynchronizationContext> GetMainThreadSynchronizationContextAsync() =>
			Application.Current.FindDispatcher().GetSynchronizationContextAsync();

		/// <summary>Returns the named font size for the specified element type.</summary>
		/// <param name="size">The named size to retrieve.</param>
		/// <param name="targetElement">The element to get the named size for.</param>
		/// <returns>The font size value.</returns>
		[Obsolete("Named font sizes are obsolete. Use explicit font sizes instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public static double GetNamedSize(NamedSize size, Element targetElement)
		{
			return GetNamedSize(size, targetElement.GetType());
		}

		/// <summary>Returns the named font size for the specified element type.</summary>
		/// <param name="size">The named size to retrieve.</param>
		/// <param name="targetElementType">The element type to get the named size for.</param>
		/// <returns>The font size value.</returns>
		[Obsolete("Named font sizes are obsolete. Use explicit font sizes instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public static double GetNamedSize(NamedSize size, Type targetElementType)
		{
			return GetNamedSize(size, targetElementType, false);
		}

		/// <summary>Starts a recurring timer using the device clock capabilities.</summary>
		/// <param name="interval">The interval between invocations of the callback.</param>
		/// <param name="callback">The action to run when the timer elapses.</param>
		/// <remarks>While the callback returns
		/// If you want the code inside the timer to interact on the UI thread (e.g. setting text of a Label or showing an alert), it should be done within a</remarks>
		[Obsolete("Use BindableObject.Dispatcher.StartTimer() or BindableObject.Dispatcher.DispatchDelayed() instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public static void StartTimer(TimeSpan interval, Func<bool> callback)
		{
			_ = callback ?? throw new ArgumentNullException(nameof(callback));

			var dispatcher = Application.Current.FindDispatcher();

			dispatcher.StartTimer(interval, callback);
		}

		/// <summary>Returns the named font size for the specified element type.</summary>
		/// <param name="size">The named size to retrieve.</param>
		/// <param name="targetElementType">The element type to get the named size for.</param>
		/// <param name="useOldSizes">Whether to use legacy font sizes.</param>
		/// <returns>The font size value.</returns>
		[Obsolete("Named font sizes are obsolete. Use explicit font sizes instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static double GetNamedSize(NamedSize size, Type targetElementType, bool useOldSizes) =>
			DependencyService.Get<IFontNamedSizeService>()?.GetNamedSize(size, targetElementType, useOldSizes) ??
			throw new NotImplementedException("The current platform does not implement the IFontNamedSizeService dependency service.");

		[Obsolete("Device.Styles is obsolete. Define styles explicitly instead. See https://github.com/dotnet/maui/issues/30927", error: true)]
		public static class Styles
		{
			public static readonly string TitleStyleKey = "TitleStyle";

			public static readonly string SubtitleStyleKey = "SubtitleStyle";

			public static readonly string BodyStyleKey = "BodyStyle";

			public static readonly string ListItemTextStyleKey = "ListItemTextStyle";

			public static readonly string ListItemDetailTextStyleKey = "ListItemDetailTextStyle";

			public static readonly string CaptionStyleKey = "CaptionStyle";

			public static readonly Style TitleStyle = new Style(typeof(Label)) { BaseResourceKey = TitleStyleKey };

			public static readonly Style SubtitleStyle = new Style(typeof(Label)) { BaseResourceKey = SubtitleStyleKey };

			public static readonly Style BodyStyle = new Style(typeof(Label)) { BaseResourceKey = BodyStyleKey };

			public static readonly Style ListItemTextStyle = new Style(typeof(Label)) { BaseResourceKey = ListItemTextStyleKey };

			public static readonly Style ListItemDetailTextStyle = new Style(typeof(Label)) { BaseResourceKey = ListItemDetailTextStyleKey };

			public static readonly Style CaptionStyle = new Style(typeof(Label)) { BaseResourceKey = CaptionStyleKey };
		}
	}
}
