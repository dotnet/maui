#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	// Runtime tests for XamlIncrementalHotReloadHandler.UpdateApplication and the HotReloadDiagnostics
	// events it raises: the synchronous HandledTypes classification signal on UpdateRequested, the
	// terminal UpdateSkipped event, InstanceCount/version reporting on UpdateApplied, and the Version
	// correlation carried on UpdateFailed.
	public class XamlIncrementalHotReloadHandlerTests : BaseTestFixture
	{
		const string IncrementalHotReloadSwitch = "Microsoft.Maui.RuntimeFeature.IsIncrementalHotReloadEnabled";
		const string StrongUpdateRequestedSubscriptionsSwitch = "Microsoft.Maui.RuntimeFeature.UseStrongHotReloadUpdateRequestedSubscriptions";

		[Fact]
		public async Task UpdateRequestedDoesNotRootSubscriber()
		{
			var subscriber = SubscribeToUpdateRequested();
			try
			{
				Assert.False(await subscriber.WaitForCollect(), "UpdateRequested should not keep its subscriber alive.");
			}
			finally
			{
				if (subscriber.Target is RequestedSubscriber target)
					HotReloadDiagnostics.UpdateRequested -= target.OnRequested;
			}
		}

		[Fact]
		public async Task UpdateRequestedDeliversToLiveSubscriberAfterCollection()
		{
			var subscriber = new RequestedSubscriber();
			SubscribeToUpdateRequested(subscriber);
			try
			{
				await TestHelpers.Collect();

				HotReloadDiagnostics.OnUpdateRequested([], []);

				Assert.Equal(1, subscriber.Requests);
			}
			finally
			{
				HotReloadDiagnostics.UpdateRequested -= subscriber.OnRequested;
			}
		}

		[Fact]
		public async Task UpdateRequestedCompatibilitySwitchRetainsCapturingHandlerUntilRemoved()
		{
			var previous = AppContext.TryGetSwitch(StrongUpdateRequestedSubscriptionsSwitch, out var enabled) && enabled;
			var requests = new List<HotReloadRequestedEventArgs>();
			AppContext.SetSwitch(StrongUpdateRequestedSubscriptionsSwitch, true);
			WeakReference handler;
			try
			{
				handler = SubscribeCapturingUpdateRequestedHandler(requests);
			}
			finally
			{
				AppContext.SetSwitch(StrongUpdateRequestedSubscriptionsSwitch, previous);
			}

			try
			{
				await TestHelpers.Collect();

				HotReloadDiagnostics.OnUpdateRequested([], []);
				Assert.Single(requests);
			}
			finally
			{
				UnsubscribeCapturingUpdateRequestedHandler(handler);
			}

			HotReloadDiagnostics.OnUpdateRequested([], []);
			Assert.Single(requests);
			Assert.False(await handler.WaitForCollect(), "Removing the subscription should release the handler.");
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference SubscribeCapturingUpdateRequestedHandler(List<HotReloadRequestedEventArgs> requests)
		{
			EventHandler<HotReloadRequestedEventArgs> handler = (_, args) => requests.Add(args);
			HotReloadDiagnostics.UpdateRequested += handler;
			return new WeakReference(handler);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static void UnsubscribeCapturingUpdateRequestedHandler(WeakReference handler)
		{
			if (handler.Target is EventHandler<HotReloadRequestedEventArgs> callback)
				HotReloadDiagnostics.UpdateRequested -= callback;
		}

		[Fact]
		public void UpdateRequestedRemovesLastMulticastMatchAndIsolatesExceptions()
		{
			var calls = new List<int>();
			EventHandler<HotReloadRequestedEventArgs> first = (_, _) => calls.Add(1);
			EventHandler<HotReloadRequestedEventArgs> second = (_, _) => calls.Add(2);
			EventHandler<HotReloadRequestedEventArgs> throwing = (_, _) =>
			{
				calls.Add(3);
				throw new InvalidOperationException("Diagnostic subscriber failed.");
			};
			var pair = first + second;
			HotReloadDiagnostics.UpdateRequested += pair;
			HotReloadDiagnostics.UpdateRequested += throwing;
			HotReloadDiagnostics.UpdateRequested += pair;
			try
			{
				HotReloadDiagnostics.OnUpdateRequested([], []);
				Assert.Equal(new[] { 1, 2, 3, 1, 2 }, calls);

				calls.Clear();
				HotReloadDiagnostics.UpdateRequested -= pair;
				HotReloadDiagnostics.UpdateRequested += first;
				HotReloadDiagnostics.UpdateRequested -= first;
				HotReloadDiagnostics.OnUpdateRequested([], []);
				Assert.Equal(new[] { 1, 2, 3 }, calls);
			}
			finally
			{
				HotReloadDiagnostics.UpdateRequested -= pair;
				HotReloadDiagnostics.UpdateRequested -= pair;
				HotReloadDiagnostics.UpdateRequested -= throwing;
			}
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference SubscribeToUpdateRequested()
		{
			var subscriber = new RequestedSubscriber();
			SubscribeToUpdateRequested(subscriber);
			return new WeakReference(subscriber);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static void SubscribeToUpdateRequested(RequestedSubscriber subscriber)
			=> HotReloadDiagnostics.UpdateRequested += subscriber.OnRequested;

		sealed class RequestedSubscriber
		{
			public int Requests { get; private set; }

			public void OnRequested(object? sender, HotReloadRequestedEventArgs args) => Requests++;
		}

		[Fact]
		public void DisabledHotReloadDoesNotTrackOrUpdateInstances()
		{
			const string switchName = "Microsoft.Maui.RuntimeFeature.IsHotReloadEnabled";
			var previous = !AppContext.TryGetSwitch(switchName, out var enabled) || enabled;
			using var incremental = IncrementalHotReloadEnabled();
			using var diagnostics = new DiagnosticsRecorder();
			var registeredPage = RegisterLiveInstance<HotReloadablePage>();
			var unregisteredPage = new HotReloadablePage();
			try
			{
				AppContext.SetSwitch(switchName, false);

				XamlIncrementalHotReloadHandler.Track(unregisteredPage);
				XamlIncrementalHotReloadHandler.UpdateApplication(new[] { typeof(HotReloadablePage) });

				Assert.DoesNotContain(unregisteredPage, XamlComponentRegistry.GetInstances(typeof(HotReloadablePage)));
				Assert.Equal(0, registeredPage.UpdateComponentCalls);
				Assert.Empty(diagnostics.Requested);
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		readonly List<object> _registeredPages = new();

		public XamlIncrementalHotReloadHandlerTests()
		{
			// The XIHR handler dispatches the UI-thread patch through MainThread.BeginInvokeOnMainThread.
			// In the unit-test (platform-neutral Essentials) harness MainThread has no platform backend, so
			// install a synchronous one that reports "on main thread" and runs callbacks inline.
			MainThread.SetCustomImplementation(() => true, action => action());
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				foreach (var page in _registeredPages)
					XamlComponentRegistry.Unregister(page);
				_registeredPages.Clear();
				AppContext.SetSwitch(IncrementalHotReloadSwitch, false);
				MainThread.ClearCustomImplementation();
			}

			base.Dispose(disposing);
		}

		// Fakes. A source-generated XAML page carries a non-public parameterless UpdateComponent();
		// that is exactly what XamlIncrementalHotReloadHandler reflects for, so these stand in for
		// generated pages without needing the source generator.
#pragma warning disable IDE0051 // invoked by the handler via reflection, not directly
		sealed class HotReloadablePage
		{
			public int UpdateComponentCalls;

			void UpdateComponent() => UpdateComponentCalls++;
		}

		// A generated page with the companion signal type nested in it.
		sealed class SignaledHotReloadablePage
		{
			public int UpdateComponentCalls;

			void UpdateComponent() => UpdateComponentCalls++;

			static class __XamlHotReloadSignal
			{
				internal static string Fingerprint() => "patch";
			}
		}

		static readonly Type SignalType = typeof(SignaledHotReloadablePage).GetNestedType("__XamlHotReloadSignal", System.Reflection.BindingFlags.NonPublic)!;

		// A generated page after a structural change: UpdateComponent() is empty (live instances can't be
		// patched) and the companion reports it.
		sealed class StructurallyChangedPage
		{
			void UpdateComponent()
			{
			}

			static class __XamlHotReloadSignal
			{
				internal static string Fingerprint() => "reload";

				internal static bool RequiresReload() => true;
			}
		}

		static readonly Type StructuralSignalType = typeof(StructurallyChangedPage).GetNestedType("__XamlHotReloadSignal", System.Reflection.BindingFlags.NonPublic)!;

		sealed class ThrowingHotReloadablePage
		{
			public int Attempts;

			void UpdateComponent()
			{
				Attempts++;
				throw new InvalidOperationException("update failed");
			}
		}
#pragma warning restore IDE0051

		// A plain type with no UpdateComponent() — represents a pure-C# (non-XAML) metadata delta.
		sealed class PlainType
		{
		}

		static IDisposable IncrementalHotReloadEnabled()
		{
			var previous = AppContext.TryGetSwitch(IncrementalHotReloadSwitch, out var value) && value;
			AppContext.SetSwitch(IncrementalHotReloadSwitch, true);
			return new Restore(() => AppContext.SetSwitch(IncrementalHotReloadSwitch, previous));
		}

		T RegisterLiveInstance<T>() where T : class, new()
		{
			var page = new T();
			XamlComponentRegistry.Register(page, "0", page);
			_registeredPages.Add(page);
			return page;
		}

		sealed class Restore : IDisposable
		{
			readonly Action _onDispose;
			public Restore(Action onDispose) => _onDispose = onDispose;
			public void Dispose() => _onDispose();
		}

		sealed class DiagnosticsRecorder : IDisposable
		{
			public readonly List<HotReloadRequestedEventArgs> Requested = new();
			public readonly List<HotReloadAppliedEventArgs> Applied = new();
			public readonly List<HotReloadErrorEventArgs> Failed = new();
			public readonly List<HotReloadSkippedEventArgs> Skipped = new();

			readonly EventHandler<HotReloadRequestedEventArgs> _onRequested;
			readonly EventHandler<HotReloadAppliedEventArgs> _onApplied;
			readonly EventHandler<HotReloadErrorEventArgs> _onFailed;
			readonly EventHandler<HotReloadSkippedEventArgs> _onSkipped;

			public DiagnosticsRecorder()
			{
				_onRequested = (_, e) => Requested.Add(e);
				_onApplied = (_, e) => Applied.Add(e);
				_onFailed = (_, e) => Failed.Add(e);
				_onSkipped = (_, e) => Skipped.Add(e);

				HotReloadDiagnostics.UpdateRequested += _onRequested;
				HotReloadDiagnostics.UpdateApplied += _onApplied;
				HotReloadDiagnostics.UpdateFailed += _onFailed;
				HotReloadDiagnostics.UpdateSkipped += _onSkipped;
			}

			public void Dispose()
			{
				HotReloadDiagnostics.UpdateRequested -= _onRequested;
				HotReloadDiagnostics.UpdateApplied -= _onApplied;
				HotReloadDiagnostics.UpdateFailed -= _onFailed;
				HotReloadDiagnostics.UpdateSkipped -= _onSkipped;
			}
		}

		[Fact]
		public void ScopedUpdateRequestedReleasesSubscriberOnDispose()
		{
			var (subscription, subscriber) = SubscribeTransientHandler();
			subscription.Dispose();
			CollectSubscribers();

			Assert.False(subscriber.IsAlive);
			GC.KeepAlive(subscription);
		}

		[Fact]
		public void UpdateRequestedMulticastRemovalPreservesCallbackOrderAfterCollection()
		{
			var calls = new List<string>();
			EventHandler<HotReloadRequestedEventArgs> a = (_, _) => calls.Add("A");
			EventHandler<HotReloadRequestedEventArgs> b = (_, _) => calls.Add("B");
			EventHandler<HotReloadRequestedEventArgs> c = (_, _) => calls.Add("C");
			var pair = a + b;
			HotReloadDiagnostics.UpdateRequested += pair;
			HotReloadDiagnostics.UpdateRequested += c;
			HotReloadDiagnostics.UpdateRequested += a;
			using var reflected = SubscribeCapturingHandlerThroughReflection(calls);
			HotReloadDiagnostics.UpdateRequested += b;
			try
			{
				CollectSubscribers();
				HotReloadDiagnostics.UpdateRequested -= pair;
				HotReloadDiagnostics.OnUpdateRequested(Array.Empty<Type>(), Array.Empty<Type>());

				Assert.Equal(new[] { "C", "A", "reflected", "B" }, calls);
			}
			finally
			{
				HotReloadDiagnostics.UpdateRequested -= b;
				HotReloadDiagnostics.UpdateRequested -= a;
				HotReloadDiagnostics.UpdateRequested -= c;
				HotReloadDiagnostics.UpdateRequested -= pair;
			}
		}

		[Fact]
		public void DisposingScopedUpdateRequestedRemovesOnlyItsOwnRegistration()
		{
			var calls = new List<string>();
			EventHandler<HotReloadRequestedEventArgs> handler = static (_, _) => throw new InvalidOperationException();
			handler += (_, _) => calls.Add("handler");
			using var first = HotReloadDiagnostics.SubscribeUpdateRequested(handler);
			using var middle = HotReloadDiagnostics.SubscribeUpdateRequested((_, _) => calls.Add("middle"));
			using var last = HotReloadDiagnostics.SubscribeUpdateRequested(handler);

			HotReloadDiagnostics.OnUpdateRequested(Array.Empty<Type>(), Array.Empty<Type>());
			Assert.Equal(new[] { "handler", "middle", "handler" }, calls);

			calls.Clear();
			first.Dispose();
			first.Dispose();
			HotReloadDiagnostics.OnUpdateRequested(Array.Empty<Type>(), Array.Empty<Type>());
			Assert.Equal(new[] { "middle", "handler" }, calls);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static (IDisposable Subscription, WeakReference Subscriber) SubscribeTransientHandler()
		{
			var subscriber = new object();
			return (HotReloadDiagnostics.SubscribeUpdateRequested((_, _) => GC.KeepAlive(subscriber)), new(subscriber));
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static IDisposable SubscribeCapturingHandlerThroughReflection(List<string> calls)
		{
			var updateRequested = typeof(HotReloadDiagnostics).GetEvent(nameof(HotReloadDiagnostics.UpdateRequested))!;
			EventHandler<HotReloadRequestedEventArgs> handler = (_, _) => calls.Add("reflected");
			updateRequested.AddEventHandler(null, handler);
			return TrackRegistration(updateRequested, new(handler));

			static IDisposable TrackRegistration(System.Reflection.EventInfo updateRequested, WeakReference<EventHandler<HotReloadRequestedEventArgs>> weakHandler) =>
				new Restore(() =>
				{
					if (weakHandler.TryGetTarget(out var registered))
						updateRequested.RemoveEventHandler(null, registered);
				});
		}

		static void CollectSubscribers()
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
		}

		[Fact]
		public void FeatureDisabled_RaisesNoEvents()
		{
			// switch defaults to false; do not enable it
			using var recorder = new DiagnosticsRecorder();

			XamlIncrementalHotReloadHandler.UpdateApplication(new[] { typeof(HotReloadablePage) });

			Assert.Empty(recorder.Requested);
			Assert.Empty(recorder.Applied);
			Assert.Empty(recorder.Failed);
			Assert.Empty(recorder.Skipped);
		}

		[Fact]
		public void XamlType_IsReportedInHandledTypes()
		{
			using var _ = IncrementalHotReloadEnabled();
			RegisterLiveInstance<HotReloadablePage>();
			using var recorder = new DiagnosticsRecorder();

			XamlIncrementalHotReloadHandler.UpdateApplication(new[] { typeof(HotReloadablePage) });

			var requested = Assert.Single(recorder.Requested);
			Assert.Contains(typeof(HotReloadablePage), requested.UpdatedTypes);
			Assert.Contains(typeof(HotReloadablePage), requested.HandledTypes);
		}

		[Fact]
		public void MixedDelta_HandledTypesContainsOnlyTheXamlType()
		{
			using var _ = IncrementalHotReloadEnabled();
			RegisterLiveInstance<HotReloadablePage>();
			using var recorder = new DiagnosticsRecorder();

			XamlIncrementalHotReloadHandler.UpdateApplication(new[] { typeof(PlainType), typeof(HotReloadablePage) });

			var requested = Assert.Single(recorder.Requested);
			Assert.Equal(2, requested.UpdatedTypes.Count);
			Assert.Equal(new[] { typeof(HotReloadablePage) }, requested.HandledTypes.ToArray());
		}

		[Fact]
		public void PureCSharpDelta_HasEmptyHandledTypes_AndIsSkipped()
		{
			using var _ = IncrementalHotReloadEnabled();
			using var recorder = new DiagnosticsRecorder();

			XamlIncrementalHotReloadHandler.UpdateApplication(new[] { typeof(PlainType) });

			var requested = Assert.Single(recorder.Requested);
			Assert.Empty(requested.HandledTypes);

			var skipped = Assert.Single(recorder.Skipped);
			Assert.Empty(skipped.HandledTypes);
			Assert.Empty(recorder.Applied);
		}

		[Fact]
		public void RecognizedTypeWithoutLiveInstances_RaisesSkipped_NotApplied()
		{
			using var _ = IncrementalHotReloadEnabled();
			// note: no RegisterLiveInstance — the type is recognized but has nothing to patch
			using var recorder = new DiagnosticsRecorder();

			XamlIncrementalHotReloadHandler.UpdateApplication(new[] { typeof(HotReloadablePage) });

			var requested = Assert.Single(recorder.Requested);
			Assert.Contains(typeof(HotReloadablePage), requested.HandledTypes);

			var skipped = Assert.Single(recorder.Skipped);
			Assert.Contains(typeof(HotReloadablePage), skipped.HandledTypes);
			Assert.Empty(recorder.Applied);
		}

		[Fact]
		public void LiveInstance_IsPatched_AndAppliedReportsInstanceCountAndVersionRange()
		{
			using var _ = IncrementalHotReloadEnabled();
			var page = RegisterLiveInstance<HotReloadablePage>();
			var versionBefore = HotReloadDiagnostics.CurrentVersion;
			using var recorder = new DiagnosticsRecorder();

			XamlIncrementalHotReloadHandler.UpdateApplication(new[] { typeof(HotReloadablePage) });

			Assert.Equal(1, page.UpdateComponentCalls);
			Assert.Empty(recorder.Skipped);

			var applied = Assert.Single(recorder.Applied);
			Assert.Equal(1, applied.InstanceCount);
			Assert.Equal(versionBefore, applied.FromVersion);
			Assert.Equal(versionBefore + 1, applied.ToVersion);
			Assert.Contains(typeof(HotReloadablePage), applied.UpdatedTypes);
		}

		[Fact]
		public void SignaledType_IsPatched_OnlyWhenItsSignalIsUpdated()
		{
			using var _ = IncrementalHotReloadEnabled();
			var page = RegisterLiveInstance<SignaledHotReloadablePage>();
			using var recorder = new DiagnosticsRecorder();

			// C#-only delta: the root is listed, its companion isn't. The pending patch must not be re-applied.
			XamlIncrementalHotReloadHandler.UpdateApplication(new[] { typeof(SignaledHotReloadablePage) });

			Assert.Equal(0, page.UpdateComponentCalls);
			Assert.Empty(Assert.Single(recorder.Requested).HandledTypes);

			XamlIncrementalHotReloadHandler.UpdateApplication(new[] { typeof(SignaledHotReloadablePage), SignalType });

			Assert.Equal(1, page.UpdateComponentCalls);
			Assert.Equal(new[] { typeof(SignaledHotReloadablePage) }, recorder.Requested[1].HandledTypes.ToArray());
		}

		[Fact]
		public void StructuralChange_IsReportedInReloadRequiredTypes_NotHandledTypes()
		{
			using var _ = IncrementalHotReloadEnabled();
			RegisterLiveInstance<StructurallyChangedPage>();
			using var recorder = new DiagnosticsRecorder();

			XamlIncrementalHotReloadHandler.UpdateApplication(new[] { typeof(StructurallyChangedPage), StructuralSignalType });

			Assert.Empty(Assert.Single(recorder.Requested).HandledTypes);
			Assert.Empty(recorder.Applied);
			var skipped = Assert.Single(recorder.Skipped);
			Assert.Empty(skipped.HandledTypes);
			Assert.Equal(new[] { typeof(StructurallyChangedPage) }, skipped.ReloadRequiredTypes.ToArray());

			// Not reported again by a delta that doesn't update its signal (e.g. a later C#-only edit).
			XamlIncrementalHotReloadHandler.UpdateApplication(new[] { typeof(StructurallyChangedPage) });
			Assert.Empty(recorder.Skipped[1].ReloadRequiredTypes);
		}

		[Fact]
		public void StructuralChange_IsReportedOnApplied_AlongsidePatchedTypes()
		{
			using var _ = IncrementalHotReloadEnabled();
			var patched = RegisterLiveInstance<SignaledHotReloadablePage>();
			RegisterLiveInstance<StructurallyChangedPage>();
			using var recorder = new DiagnosticsRecorder();

			XamlIncrementalHotReloadHandler.UpdateApplication(new[] { SignalType, StructuralSignalType });

			Assert.Equal(1, patched.UpdateComponentCalls);
			var applied = Assert.Single(recorder.Applied);
			Assert.Equal(1, applied.InstanceCount);
			Assert.Equal(new[] { typeof(StructurallyChangedPage) }, applied.ReloadRequiredTypes.ToArray());
			Assert.Empty(recorder.Skipped);
		}

		[Fact]
		public void SignalTypeAlone_IsMappedToItsRoot()
		{
			using var _ = IncrementalHotReloadEnabled();
			var page = RegisterLiveInstance<SignaledHotReloadablePage>();
			using var recorder = new DiagnosticsRecorder();

			XamlIncrementalHotReloadHandler.UpdateApplication(new[] { SignalType });

			Assert.Equal(1, page.UpdateComponentCalls);
			Assert.Equal(new[] { typeof(SignaledHotReloadablePage) }, Assert.Single(recorder.Requested).HandledTypes.ToArray());
		}

		[Fact]
		public void FailingUpdateComponent_RaisesUpdateFailed_CorrelatedByVersion()
		{
			using var _ = IncrementalHotReloadEnabled();
			RegisterLiveInstance<ThrowingHotReloadablePage>();
			var versionBefore = HotReloadDiagnostics.CurrentVersion;
			using var recorder = new DiagnosticsRecorder();

			XamlIncrementalHotReloadHandler.UpdateApplication(new[] { typeof(ThrowingHotReloadablePage) });

			var failed = Assert.Single(recorder.Failed);
			Assert.Equal(typeof(ThrowingHotReloadablePage), failed.UpdatedType);
			Assert.IsType<InvalidOperationException>(failed.Exception);
			Assert.Equal(versionBefore + 1, failed.Version);

			// UpdateApplied still fires as the terminal event; the failed instance is not counted.
			var applied = Assert.Single(recorder.Applied);
			Assert.Equal(0, applied.InstanceCount);
			Assert.Equal(failed.Version, applied.ToVersion);
		}
	}
}
