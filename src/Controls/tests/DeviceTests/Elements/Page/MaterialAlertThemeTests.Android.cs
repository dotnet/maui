using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Android.Content;
using Android.Util;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Diagnostics;
using Microsoft.Maui.Diagnostics;
using Microsoft.Maui.Platform;
using Xunit;
using AButton = Android.Widget.Button;

namespace Microsoft.Maui.DeviceTests;

[Collection(nameof(Material3HandlerResolutionTests))]
public class MaterialAlertThemeTests : ControlsHandlerTestBase
{
	const string Material3Switch = "Microsoft.Maui.RuntimeFeature.IsMaterial3Enabled";

	[Fact(DisplayName = "Material3 alerts and Material3 views of an activity share an unchanged theme wrapper")]
	public async Task Material3AlertsAndViewsShareAnUnchangedThemeWrapper()
	{
		AppContext.TryGetSwitch(Material3Switch, out var originalMaterial3);
		AppContext.SetSwitch(Material3Switch, true);
		try
		{
			var slider = new Slider();
			var page = new ContentPage { Content = new VerticalStackLayout { Children = { slider } } };
			await CreateHandlerAndAddToWindow(page, async () =>
			{
				var activity = page.Handler!.MauiContext!.Context!.GetActivity()!;
				var wrapper = MauiMaterialContextThemeWrapper.Create(activity);
				var colors = ResolveThemeColors(wrapper);
				var sliderWrapper = FindThemeWrapper(((IPlatformViewHandler)slider.Handler!).PlatformView!.Context);
				Assert.Same(sliderWrapper, MauiMaterialContextThemeWrapper.Create(sliderWrapper.BaseContext!));
				var sliderColors = ResolveThemeColors(sliderWrapper);

				foreach (var accept in new[] { false, true })
				{
					using var observer = new DialogObserver(page);
					var result = page.DisplayAlertAsync("Title", "Message", "OK", "Cancel");
					try
					{
						await AssertHelpers.AssertEventually(() => observer.Accept is not null && observer.Cancel is not null,
							timeout: 5000, message: "The native alert did not finish opening.");
						Assert.Same(wrapper, FindThemeWrapper(observer.Accept!.Context));
						Assert.True((accept ? observer.Accept : observer.Cancel)!.PerformClick());
						Assert.Equal(accept, await result.WaitAsync(TimeSpan.FromSeconds(5)));
					}
					finally
					{
						if (!result.IsCompleted && observer.Cancel is not null)
						{
							observer.Cancel.PerformClick();
							await result.WaitAsync(TimeSpan.FromSeconds(5));
						}
					}

					Assert.Same(wrapper, MauiMaterialContextThemeWrapper.Create(activity));
					Assert.Equal(colors, ResolveThemeColors(wrapper));
					Assert.Same(sliderWrapper, MauiMaterialContextThemeWrapper.Create(sliderWrapper.BaseContext!));
					Assert.Equal(sliderColors, ResolveThemeColors(sliderWrapper));
				}
			});
		}
		finally
		{
			AppContext.SetSwitch(Material3Switch, originalMaterial3);
		}
	}

	static MauiMaterialContextThemeWrapper FindThemeWrapper(Context context)
	{
		while (context is not MauiMaterialContextThemeWrapper && context is ContextWrapper wrapper && wrapper.BaseContext is { } baseContext)
		{
			context = baseContext;
		}

		return Assert.IsType<MauiMaterialContextThemeWrapper>(context);
	}

	static string ResolveThemeColors(Context context)
	{
		var attributes = new[]
		{
			global::Android.Resource.Attribute.ColorBackground,
			global::Android.Resource.Attribute.ColorPrimary,
			global::Android.Resource.Attribute.ColorAccent,
			global::Android.Resource.Attribute.TextColorPrimary,
		};

		var values = new List<string>();
		foreach (var attribute in attributes)
		{
			using var value = new TypedValue();
			Assert.True(context.Theme!.ResolveAttribute(attribute, value, true));
			var color = value.Type >= DataType.FirstColorInt && value.Type <= DataType.LastColorInt
				? value.Data
				: context.GetColorStateList(value.ResourceId)!.DefaultColor;
			values.Add(color.ToString("X8", CultureInfo.InvariantCulture));
		}

		return string.Join(",", values);
	}

	sealed class DialogObserver : IObserver<KeyValuePair<string, object>>, IDisposable
	{
		readonly Page _page;
		readonly IDisposable _subscription;

		public DialogObserver(Page page)
		{
			_page = page;
			_subscription = NativeElementDiagnostics.Listener.Subscribe(this);
		}

		public AButton Accept { get; private set; }
		public AButton Cancel { get; private set; }

		public void OnNext(KeyValuePair<string, object> notification)
		{
			if (notification.Key != NativeElementDiagnostics.RegisteredEventName ||
				notification.Value is not object[] { Length: >= 4 } payload ||
				!ReferenceEquals(payload[1], _page) ||
				payload[2] is not AButton button ||
				!Equals(payload[3], NativeElementRoles.DialogAction))
				return;

			if (button.Text == "OK")
				Accept = button;
			else if (button.Text == "Cancel")
				Cancel = button;
		}

		public void Dispose() => _subscription.Dispose();
		public void OnCompleted() { }
		public void OnError(Exception error) { }
	}
}
