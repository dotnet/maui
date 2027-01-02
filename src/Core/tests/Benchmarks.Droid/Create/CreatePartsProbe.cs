using System.Diagnostics;
using System.Globalization;
using System.Text;
using Android.Content;
using Android.Widget;
using Google.Android.Material.CheckBox;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;

namespace Benchmarks.Droid;

/// <summary>
/// Times individual native constructions on the item creation path, to attribute the costs
/// <see cref="CreateProbe"/> measures per stage.
/// </summary>
static class CreatePartsProbe
{
	sealed class ManagedFrameLayout(Context context) : FrameLayout(context)
	{
	}

	sealed class Listener : Java.Lang.Object, AndroidX.CustomView.PoolingContainer.IPoolingContainerListener
	{
		public void OnRelease()
		{
		}
	}

	public static void Run(Context context, StringBuilder csv, int count)
	{
		var template = new DataTemplate(static () => new Label());
		var cachedWrapper = MauiMaterialContextThemeWrapper.Create(context);
		var keep = new List<IDisposable>();
		void Time(string name, Func<IDisposable> create)
		{
			for (var i = 0; i < 8; i++)
				keep.Add(create());
			var managed = GC.GetAllocatedBytesForCurrentThread();
			var grefs = Java.Interop.JniEnvironment.Runtime.GlobalReferenceCount;
			var start = Stopwatch.GetTimestamp();
			for (var i = 0; i < count; i++)
				keep.Add(create());
			var us = Stopwatch.GetElapsedTime(start).TotalMicroseconds / count;
			var grefDelta = (double)(Java.Interop.JniEnvironment.Runtime.GlobalReferenceCount - grefs) / count;
			var bytes = (double)(GC.GetAllocatedBytesForCurrentThread() - managed) / count;
			csv.Append(CultureInfo.InvariantCulture, $"{name},{us:F1},{bytes:F0},{grefDelta:F2}\n");
			foreach (var item in keep)
				item.Dispose();
			keep.Clear();
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		Time("Java.Lang.Integer", () => new Java.Lang.Integer(1));
		Time("PoolingContainerListener (managed Java subclass)", () => new Listener());
		Time("FrameLayout (bound type)", () => new FrameLayout(context));
		Time("FrameLayout subclass (managed)", () => new ManagedFrameLayout(context));
		Time("ContentViewGroup", () => new ContentViewGroup(context));
		Time("ItemContentView", () => new ItemContentView(context));
		var themeId = context.Resources!.GetIdentifier("collectionViewTheme", "style", context.PackageName);
		var recyclerContext = new Android.Views.ContextThemeWrapper(context, themeId);
		var probe = new ItemContentView(recyclerContext);
		Android.Util.Log.Info("MAUI", $"create-parts: ItemContentView in RecyclerView context: vertical scrollbar {probe.VerticalScrollBarEnabled}, horizontal {probe.HorizontalScrollBarEnabled}; in activity context: {new ItemContentView(context).VerticalScrollBarEnabled}");
		Time("ItemContentView (RecyclerView context)", () => new ItemContentView(recyclerContext));
		Time("TextView (RecyclerView context)", () => new TextView(recyclerContext));
		Time("ItemContentView + TemplatedItemViewHolder", () => new TemplatedItemViewHolder(new ItemContentView(context), template));
		Time("TextView", () => new TextView(context));
		Time("MauiTextView", () => new MauiTextView(context));
		Time("MauiMaterialContextThemeWrapper.Create", () => MauiMaterialContextThemeWrapper.Create(context));
		Time("MaterialCheckBox(new wrapper)", () => new MaterialCheckBox(MauiMaterialContextThemeWrapper.Create(context)));
		Time("MaterialCheckBox(cached wrapper)", () => new MaterialCheckBox(cachedWrapper));
		Time("MauiDrawable", () => new MauiDrawable(context));
		Time("MauiDatePicker", () => new MauiDatePicker(context));
		Time("DatePickerDialog", () => new Android.App.DatePickerDialog(context, (Android.App.DatePickerDialog.IOnDateSetListener?)null, 2026, 11, 24));
		Time("MauiTimePicker", () => new MauiTimePicker(context));
	}
}
