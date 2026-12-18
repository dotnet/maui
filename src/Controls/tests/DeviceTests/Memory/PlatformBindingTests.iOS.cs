using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Compatibility.Platform.iOS;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests.Memory
{
	[Category(TestCategory.Memory)]
	public class PlatformBindingTests : TestBase
	{
		[Fact]
		public Task NativeTwoWayBindingsKeepObserversAliveAndUnregisterOnRebind() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var view = new BindingView();
				var source = new BindingSource { First = "first", Second = "second", Replacement = "replacement" };
				view.SetBindingContext(source);

				try
				{
					BindTwoWay(view, nameof(view.First), nameof(source.First));
					BindTwoWay(view, nameof(view.Second), nameof(source.Second));
					Assert.Equal(2, view.Observers.Count);

					AssertObserversSurviveCollection(view);
					view.First = "native first";
					Assert.Equal("native first", source.First);
					Assert.Equal("second", source.Second);
					view.Second = "native second";
					Assert.Equal("native first", source.First);
					Assert.Equal("native second", source.Second);

					AssertObserversSurviveCollection(view);
					var original = view.Observers[0];
					var other = view.Observers[1];
					BindTwoWay(view, nameof(view.First), nameof(source.Replacement));
					Assert.Collection(view.Observers,
						observer => Assert.Same(other, observer),
						observer => Assert.NotSame(original, observer));

					AssertObserversSurviveCollection(view);
					view.First = "native replacement";
					view.Second = "other native update";
					Assert.Equal("native first", source.First);
					Assert.Equal("native replacement", source.Replacement);
					Assert.Equal("other native update", source.Second);
				}
				finally
				{
					view.RemoveRemainingObservers();
				}
			});

		[MethodImpl(MethodImplOptions.NoInlining)]
		static void BindTwoWay(BindingView view, string targetProperty, string sourceProperty) =>
			view.SetBinding(targetProperty, new Binding(sourceProperty, BindingMode.TwoWay));

		[MethodImpl(MethodImplOptions.NoInlining)]
		static void AssertObserversSurviveCollection(BindingView view)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.All(view.Observers, observer => Assert.True(observer.Target.TryGetTarget(out _), observer.Key));
		}

		sealed class BindingSource
		{
			public string First { get; set; }
			public string Second { get; set; }
			public string Replacement { get; set; }
		}

		sealed class BindingView : UIView
		{
			string _first = "first";
			string _second = "second";

			internal List<Observation> Observers { get; } = new();

			[Export("first")]
			public string First
			{
				get => _first;
				set => SetObservedValue("first", ref _first, value);
			}

			[Export("second")]
			public string Second
			{
				get => _second;
				set => SetObservedValue("second", ref _second, value);
			}

			void SetObservedValue(string key, ref string field, string value)
			{
				if (field == value)
					return;

				using var nativeKey = new NSString(key);
				WillChangeValue(nativeKey);
				field = value;
				DidChangeValue(nativeKey);
			}

			public override void AddObserver(NSObject observer, NSString keyPath, NSKeyValueObservingOptions options, IntPtr context)
			{
				base.AddObserver(observer, keyPath, options, context);
				Observers.Add(new Observation(keyPath.ToString(), new WeakReference<NSObject>(observer)));
			}

			public override void RemoveObserver(NSObject observer, NSString keyPath)
			{
				base.RemoveObserver(observer, keyPath);
				Observers.RemoveAll(item => item.Key == keyPath.ToString() &&
					item.Target.TryGetTarget(out var target) && ReferenceEquals(target, observer));
			}

			internal void RemoveRemainingObservers()
			{
				foreach (var item in Observers)
				{
					if (item.Target.TryGetTarget(out var observer))
					{
						using var key = new NSString(item.Key);
						base.RemoveObserver(observer, key);
					}
				}
			}
		}

		sealed record Observation(string Key, WeakReference<NSObject> Target);
	}
}
