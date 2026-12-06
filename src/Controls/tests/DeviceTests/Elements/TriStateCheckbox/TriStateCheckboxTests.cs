#if ANDROID || WINDOWS
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Xunit;
#if ANDROID
using Microsoft.Maui.Platform;
using NativeCheckBox = Google.Android.Material.CheckBox.MaterialCheckBox;
#elif WINDOWS
using NativeCheckBox = Microsoft.UI.Xaml.Controls.CheckBox;
#endif

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.CheckBox)]
	public class TriStateCheckboxTests : ControlsHandlerTestBase
	{
		class StateHolder
		{
			public bool? State { get; set; }
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		[InlineData(null)]
		public Task NativeStateChangesUpdateManagedStateAndBinding(bool? state) =>
			InvokeOnMainThreadAsync(() =>
			{
				var source = new StateHolder { State = state != true };
				var checkbox = new TriStateCheckbox { BindingContext = source };
				checkbox.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));
				var values = new List<bool?>();
				int executions = 0;
				checkbox.Command = new Command(() => executions++);
				checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				try
				{
					SetNativeState(handler.PlatformView, state);

					Assert.Equal(state, checkbox.IsChecked);
					Assert.Equal(state, source.State);
					Assert.Equal(state, GetNativeState(handler.PlatformView));
					Assert.Equal(new[] { state }, values);
					Assert.Equal(1, executions);
					Assert.True(checkbox.GetIsBound(TriStateCheckbox.IsCheckedProperty));
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task NativeMixedStateIsNormalizedWhenThreeStateIsDisabled(bool initialState) =>
			InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox { TriState = false, IsChecked = initialState };
				var values = new List<bool?>();
				checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				try
				{
					SetNativeState(handler.PlatformView, null);

					Assert.False(checkbox.IsChecked);
					Assert.False(GetNativeState(handler.PlatformView));
					Assert.Equal(initialState ? new bool?[] { false } : [], values);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task ManagedChangesAndNativeActivationNotifyOncePerTransition() =>
			InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox();
				var values = new List<bool?>();
				int executions = 0;
				checkbox.Command = new Command(() => executions++);
				checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				try
				{
					Assert.Empty(values);
					Assert.Equal(0, executions);
					checkbox.IsChecked = true;
					checkbox.IsChecked = null;
					checkbox.IsChecked = false;
					ActivateNative(handler.PlatformView);
					Assert.True(checkbox.IsChecked);
					ActivateNative(handler.PlatformView);
					Assert.Null(checkbox.IsChecked);
					ActivateNative(handler.PlatformView);

					Assert.False(checkbox.IsChecked);
					Assert.False(GetNativeState(handler.PlatformView));
					Assert.Equal(new bool?[] { true, null, false, true, null, false }, values);
					Assert.Equal(6, executions);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task NativeChangePreservesReentrantManagedAssignment() =>
			InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox();
				var values = new List<bool?>();
				checkbox.CheckedChanged += (_, e) =>
				{
					values.Add(e.Value);
					if (e.Value == true)
					{
						checkbox.IsChecked = null;
					}
				};
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				try
				{
					SetNativeState(handler.PlatformView, true);

					Assert.Null(checkbox.IsChecked);
					Assert.Null(GetNativeState(handler.PlatformView));
					Assert.Equal(new bool?[] { true, null }, values);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task NativeChangeCanDisconnectOrReconnectHandlerSynchronously(bool fromCommand, bool reconnect) =>
			InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox();
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				var elementHandler = (IElementHandler)handler;
				var platformView = handler.PlatformView;
				var replacement = reconnect ? new TriStateCheckbox() : null;

				void DisconnectOrReconnect()
				{
					elementHandler.DisconnectHandler();
					if (replacement is not null)
						handler.SetVirtualView(replacement);
				}

				if (fromCommand)
					checkbox.Command = new Command(DisconnectOrReconnect);
				else
					checkbox.CheckedChanged += (_, _) => DisconnectOrReconnect();

				try
				{
					SetNativeState(platformView, true);

					Assert.True(checkbox.IsChecked);
					Assert.Same(replacement, elementHandler.VirtualView);
					if (replacement is null)
					{
						Assert.Null(elementHandler.PlatformView);
					}
					else
					{
						Assert.NotSame(platformView, handler.PlatformView);
						Assert.False(replacement.IsChecked);
						Assert.False(GetNativeState(handler.PlatformView));
					}
				}
				finally
				{
					elementHandler.DisconnectHandler();
				}
			});

		[Fact]
		public Task DisconnectedNativeViewCannotUpdateReconnectedControl() =>
			InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox();
				var values = new List<bool?>();
				checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				var disconnectedView = handler.PlatformView;
				try
				{
					((IElementHandler)handler).DisconnectHandler();
					SetNativeState(disconnectedView, true);
					Assert.False(checkbox.IsChecked);
					Assert.Empty(values);

					handler.SetVirtualView(checkbox);
					Assert.False(GetNativeState(handler.PlatformView));
					Assert.Empty(values);
					SetNativeState(handler.PlatformView, true);
					SetNativeState(disconnectedView, false);

					Assert.True(checkbox.IsChecked);
					Assert.Equal(new bool?[] { true }, values);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		static void SetNativeState(NativeCheckBox checkbox, bool? state)
		{
#if ANDROID
			checkbox.CheckedState = state switch
			{
				true => NativeCheckBox.StateChecked,
				false => NativeCheckBox.StateUnchecked,
				null => NativeCheckBox.StateIndeterminate,
			};
#elif WINDOWS
			checkbox.IsChecked = state;
#endif
		}

		static bool? GetNativeState(NativeCheckBox checkbox)
		{
#if ANDROID
			return checkbox.CheckedState switch
			{
				NativeCheckBox.StateChecked => true,
				NativeCheckBox.StateIndeterminate => null,
				_ => false,
			};
#elif WINDOWS
			return checkbox.IsChecked;
#endif
		}

		static void ActivateNative(NativeCheckBox checkbox)
		{
#if ANDROID
			Assert.True(checkbox.PerformClick());
#elif WINDOWS
			var peer = new Microsoft.UI.Xaml.Automation.Peers.CheckBoxAutomationPeer(checkbox);
			((Microsoft.UI.Xaml.Automation.Provider.IToggleProvider)peer).Toggle();
#endif
		}

#if ANDROID
		[Fact]
		public Task FactoryViewCyclesAndIgnoresNativeToggleWhileDisabled() =>
			InvokeOnMainThreadAsync(() =>
			{
				var source = new StateHolder { State = true };
				var checkbox = new TriStateCheckbox { BindingContext = source };
				checkbox.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));
				var values = new List<bool?>();
				int executions = 0;
				checkbox.Command = new Command(() => executions++);
				checkbox.CheckedChanged += (_, e) => values.Add(e.Value);

				using var native = new CustomAndroidCheckBox(MauiMaterialContextThemeWrapper.Create(MauiContext.Context!));
				var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				TriStateCheckboxHandler handler;
				try
				{
					handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
				}

				try
				{
					Assert.Same(native, handler.PlatformView);
					int clicks = 0;
					native.Click += (_, _) => clicks++;
					ActivateNative(native);
					Assert.Null(checkbox.IsChecked);
					Assert.Null(GetNativeState(native));
					Assert.Null(source.State);
					checkbox.IsEnabled = false;
					Assert.False(native.Enabled);
					native.Toggle();
					Assert.Null(checkbox.IsChecked);
					Assert.Null(GetNativeState(native));
					Assert.Null(source.State);
					Assert.Equal(new bool?[] { null }, values);
					Assert.Equal(1, executions);
					checkbox.IsEnabled = true;
					ActivateNative(native);
					ActivateNative(native);
					Assert.True(checkbox.IsChecked);
					Assert.True(GetNativeState(native));
					Assert.True(source.State);
					Assert.Equal(new bool?[] { null, false, true }, values);
					Assert.Equal(3, executions);
					Assert.Equal(3, clicks);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		class CustomAndroidCheckBox(global::Android.Content.Context context) : MauiTriStateCheckBox(context);

#endif

#if WINDOWS
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ClearingTintRestoresNativeResourcesAndKeepsAppReplacements(bool retint) =>
			InvokeOnMainThreadAsync(() =>
			{
				const string fill = "CheckBoxCheckBackgroundFillIndeterminate";
				const string pressedFill = "CheckBoxCheckBackgroundFillIndeterminatePressed";
				const string disabledFill = "CheckBoxCheckBackgroundFillIndeterminateDisabled";
				var original = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Red);
				var replacement = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Green);
				var native = new NativeCheckBox();
				native.Resources[fill] = original;
				var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
				TriStateCheckboxHandler.PlatformViewFactory = _ => native;
				var checkbox = new TriStateCheckbox();
				TriStateCheckboxHandler handler;
				try
				{
					handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				}
				finally
				{
					TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
				}

				try
				{
					Assert.Same(original, native.Resources[fill]);
					checkbox.Color = Graphics.Colors.Blue;
					Assert.NotSame(original, native.Resources[fill]);
					Assert.True(native.Resources.ContainsKey(pressedFill));
					native.Resources[pressedFill] = replacement;
					if (retint)
					{
						checkbox.Color = Graphics.Colors.Yellow;
						Assert.NotSame(replacement, native.Resources[pressedFill]);
					}
					checkbox.Color = null;
					Assert.Same(original, native.Resources[fill]);
					Assert.Same(replacement, native.Resources[pressedFill]);
					Assert.False(native.Resources.ContainsKey(disabledFill));
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
#endif
	}
}
#endif
