using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.Widget;
using Google.Android.Material.CheckBox;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CheckBoxHandlerTests
	{
		[Fact]
		public Task NativeCheckedChangeSubscribersSurviveHandlerDisconnect()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var checkBox = new CheckBoxStub();
				var handler = CreateHandler(checkBox);
				var native = GetNativeCheckBox(handler);
				int notifications = 0;
				EventHandler<CompoundButton.CheckedChangeEventArgs> listener =
					(_, _) => notifications++;

				native.CheckedChange += listener;
				native.Checked = true;
				Assert.True(checkBox.IsChecked);
				Assert.Equal(1, notifications);

				((MaterialCheckBox)native).CheckedState = MaterialCheckBox.StateIndeterminate;
				Assert.True(checkBox.IsChecked);
				Assert.Equal(1, notifications);

				native.CheckedChange -= listener;
				native.Checked = false;
				Assert.False(checkBox.IsChecked);
				Assert.Equal(1, notifications);

				native.CheckedChange += listener;
				((IElementHandler)handler).DisconnectHandler();
				native.Checked = true;
				Assert.False(checkBox.IsChecked);
				Assert.Equal(2, notifications);
				native.CheckedChange -= listener;
			});
		}

		[Fact]
		public Task ReplacingNativeCheckedChangeListenerKeepsMauiInSync()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var checkBox = new CheckBoxStub();
				var handler = CreateHandler(checkBox);
				var native = GetNativeCheckBox(handler);
				int replacedNotifications = 0;
				var notifications = new List<(bool NativeIsChecked, bool MauiIsChecked)>();
				using var replaced = new NativeCheckedChangeListener(_ => replacedNotifications++);
				using var listener = new NativeCheckedChangeListener(isChecked => notifications.Add((isChecked, checkBox.IsChecked)));

				try
				{
					native.SetOnCheckedChangeListener(replaced);
					native.SetOnCheckedChangeListener(listener);
					native.Checked = true;
					Assert.True(checkBox.IsChecked);
					Assert.Equal((true, true), Assert.Single(notifications));

					((IElementHandler)handler).DisconnectHandler();
					native.Checked = false;
					Assert.True(checkBox.IsChecked);
					Assert.Equal(new[] { (true, true), (false, true) }, notifications);
					Assert.Equal(0, replacedNotifications);
				}
				finally
				{
					native.SetOnCheckedChangeListener(null);
				}
			});
		}

		sealed class NativeCheckedChangeListener(Action<bool> callback) : Java.Lang.Object, CompoundButton.IOnCheckedChangeListener
		{
			void CompoundButton.IOnCheckedChangeListener.OnCheckedChanged(CompoundButton buttonView, bool isChecked) =>
				callback(isChecked);
		}

		[Fact]
		public Task NativeCaptionSurvivesUnsetContentAndIsRestoredWhenCleared()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var checkBox = new CheckBoxStub();
				var handler = new NativeCaptionCheckBoxHandler();
				handler.SetMauiContext(MauiContext);
				handler.SetVirtualView(checkBox);
				var native = GetNativeCheckBox(handler);
				Assert.Equal("Native caption", native.Text);
				var nativeSize = native.TextSize;

				checkBox.Content = "MAUI caption";
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				Assert.Equal("MAUI caption", native.Text);

				checkBox.Content = new LabelStub { Text = "View content" };
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				Assert.Equal(string.Empty, native.Text);

				checkBox.Content = null;
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				Assert.Equal("Native caption", native.Text);
				Assert.Equal(nativeSize, native.TextSize);
			});
		}

		sealed class NativeCaptionCheckBoxHandler : CheckBoxHandler
		{
			protected override AppCompatCheckBox CreatePlatformView()
			{
				var native = base.CreatePlatformView();
				native.Text = "Native caption";
				native.SetTextSize(global::Android.Util.ComplexUnitType.Px, 50);
				return native;
			}
		}

		[Fact]
		public Task NativeEchoOfIsCheckedIsNotWrittenBack()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var checkBox = new CountingCheckBoxStub();
				var handler = CreateHandler(checkBox);
				var native = GetNativeCheckBox(handler);

				checkBox.SetIsCheckedWithoutCounting(true);
				handler.UpdateValue(nameof(ICheckBox.IsChecked));
				Assert.True(native.Checked);
				Assert.Equal(0, checkBox.IsCheckedWrites);

				native.Checked = false;
				Assert.False(checkBox.IsChecked);
				Assert.Equal(1, checkBox.IsCheckedWrites);
			});
		}

		sealed class CountingCheckBoxStub : StubBase, ICheckBox
		{
			bool _isChecked;

			public int IsCheckedWrites { get; private set; }

			public bool IsChecked
			{
				get => _isChecked;
				set
				{
					IsCheckedWrites++;
					_isChecked = value;
				}
			}

			public Paint Foreground { get; set; }

			public void SetIsCheckedWithoutCounting(bool value) => _isChecked = value;
		}

		[Fact]
		public Task ReusedCheckBoxAppliesMinimumSizeToTheWholeContentRow()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler(new CheckBoxStub { Content = new LabelStub { Text = "First row" } });
				var host = handler.ContainerView;
				return host.AttachAndRun(() =>
				{
					var content = new LabelStub { Text = "Second row" };
					handler.SetVirtualView(new CheckBoxStub { Content = content, MinimumWidth = 180, MinimumHeight = 75 });

					var width = (int)host.Context.ToPixels(180);
					var height = (int)host.Context.ToPixels(75);
					host.Measure(View.MeasureSpec.MakeMeasureSpec(width, MeasureSpecMode.AtMost),
						View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified));
					host.Layout(0, 0, host.MeasuredWidth, host.MeasuredHeight);

					var glyph = GetNativeCheckBox(handler);
					var child = Assert.IsAssignableFrom<View>(content.Handler.PlatformView);
					Assert.Same(host, handler.ContainerView);
					Assert.Equal(width, host.MeasuredWidth);
					Assert.Equal(height, host.MeasuredHeight);
					Assert.True(child.Width > 0);
					Assert.True(glyph.Width < width);
					Assert.True(glyph.Height < height);
				});
			});
		}

		[Fact]
		public Task MinimumWidthAppliesToTheWholeContentRow()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var content = new LabelStub { Text = "Content" };
				var checkBox = new CheckBoxStub { Content = content, MinimumWidth = 180, MinimumHeight = 75 };
				var handler = CreateHandler(checkBox);
				var host = handler.ContainerView;
				// AttachAndRun sets a test minimum on the root it attaches.
				var root = new global::Android.Widget.FrameLayout(host.Context);
				root.AddView(host);
				return root.AttachAndRun(() =>
				{
					var width = (int)host.Context.ToPixels(180);
					var height = (int)host.Context.ToPixels(75);
					Assert.Equal(width, host.MinimumWidth);
					Assert.Equal(height, host.MinimumHeight);
					var unbounded = View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified);
					host.Measure(View.MeasureSpec.MakeMeasureSpec(width, MeasureSpecMode.AtMost), unbounded);
					host.Layout(0, 0, host.MeasuredWidth, host.MeasuredHeight);

					var glyph = GetNativeCheckBox(handler);
					var child = Assert.IsAssignableFrom<View>(content.Handler.PlatformView);
					Assert.Equal(width, host.MeasuredWidth);
					Assert.Equal(height, host.MeasuredHeight);
					Assert.True(child.Width > 0);
					Assert.True(glyph.Width < width);

					checkBox.Content = null;
					handler.UpdateValue(nameof(ICheckBoxContent.Content));
					Assert.Equal(width, glyph.MinimumWidth);
					Assert.Equal(height, glyph.MinimumHeight);
				});
			});
		}

		[Theory]
		[InlineData(FlowDirection.MatchParent)]
		[InlineData(FlowDirection.RightToLeft)]
		public Task RightToLeftContentIsPlacedBesideGlyph(FlowDirection flowDirection)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var content = new LabelStub { Text = "Content" };
				var handler = CreateHandler(new CheckBoxStub { Content = content, FlowDirection = flowDirection });
				var host = handler.ContainerView;
				host.LayoutDirection = flowDirection == FlowDirection.MatchParent ? LayoutDirection.Rtl : LayoutDirection.Ltr;
				return host.AttachAndRun(() =>
				{
					var width = (int)host.Context.ToPixels(220);
					var height = (int)host.Context.ToPixels(60);
					host.Measure(View.MeasureSpec.MakeMeasureSpec(width, MeasureSpecMode.Exactly),
						View.MeasureSpec.MakeMeasureSpec(height, MeasureSpecMode.Exactly));
					host.Layout(0, 0, width, height);

					var glyph = GetNativeCheckBox(handler);
					var child = Assert.IsAssignableFrom<View>(content.Handler.PlatformView);
					Assert.Equal(LayoutDirection.Rtl, glyph.LayoutDirection);
					Assert.True(child.Width > 0);
					Assert.True(child.Right < glyph.Left);
				});
			});
		}

		[Theory]
		[InlineData(Visibility.Hidden, ViewStates.Invisible)]
		[InlineData(Visibility.Collapsed, ViewStates.Gone)]
		public Task ShowingCheckBoxPreservesContentVisibility(Visibility visibility, ViewStates nativeVisibility)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var content = new LabelStub { Text = "Hidden content", Visibility = visibility };
				var checkBox = new CheckBoxStub { Content = content };
				var handler = CreateHandler(checkBox);
				var child = Assert.IsAssignableFrom<View>(content.Handler.PlatformView);
				Assert.Equal(nativeVisibility, child.Visibility);

				checkBox.Visibility = Visibility.Collapsed;
				handler.UpdateValue(nameof(IView.Visibility));
				Assert.Equal(ViewStates.Gone, handler.ContainerView.Visibility);

				checkBox.Visibility = Visibility.Visible;
				handler.UpdateValue(nameof(IView.Visibility));
				Assert.Equal(ViewStates.Visible, handler.ContainerView.Visibility);
				Assert.Equal(ViewStates.Visible, GetNativeCheckBox(handler).Visibility);
				Assert.Equal(nativeVisibility, child.Visibility);
			});
		}

		[Fact(DisplayName = "Disabled unchecked color is used when pressed state is present")]
		public void DisabledUncheckedColorIsUsedWhenPressed()
		{
			const int disabledUnchecked = unchecked((int)0xFF123456);
			const int fallback = unchecked((int)0xFF654321);
			using var colorStateList = PlatformInterop.GetCheckBoxColorStateList(
				unchecked((int)0xFF111111),
				unchecked((int)0xFF222222),
				unchecked((int)0xFF333333),
				disabledUnchecked);

			var color = colorStateList.GetColorForState(
				new[]
				{
					-global::Android.Resource.Attribute.StateEnabled,
					-global::Android.Resource.Attribute.StateChecked,
					global::Android.Resource.Attribute.StatePressed
				},
				new global::Android.Graphics.Color(fallback));

			Assert.Equal(disabledUnchecked, color);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task RepeatedForegroundMappingReusesNativeTint(bool useSolidColor)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var checkBox = new CheckBoxStub { Foreground = useSolidColor ? new SolidPaint(Colors.Red) : null };
				var handler = CreateHandler(checkBox);
				var native = GetNativeCheckBox(handler);
				var property = nameof(ICheckBox.Foreground);
				handler.UpdateValue(property);
				var tint = native.ButtonTintList;
				Assert.NotNull(tint);

				int replacements = 0;
				var previousTint = tint;
				long before = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < 100; i++)
				{
					handler.UpdateValue(property);
					var currentTint = native.ButtonTintList;
					if (!ReferenceEquals(previousTint, currentTint))
						replacements++;
					previousTint = currentTint;
				}
				long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

				Assert.True(replacements == 0, $"Repeated foreground mapping replaced the tint {replacements} times ({allocated:N0} bytes allocated in 100 updates).");

				checkBox.Foreground = new SolidPaint(Colors.Blue);
				handler.UpdateValue(property);
				Assert.Equal(Colors.Blue.ToPlatform().ToArgb(), native.ButtonTintList.DefaultColor);

				checkBox.Foreground = useSolidColor ? new SolidPaint(Colors.Red) : null;
				handler.UpdateValue(property);
				Assert.Equal(tint.DefaultColor, native.ButtonTintList.DefaultColor);
			});
		}

		[Theory(DisplayName = "Color (Foreground) Updates Correctly")]
		[InlineData(0xFFFF0000)]
		[InlineData(0xFF0000FF)]
		public async Task ColorUpdatesCorrectly(uint color)
		{
			var layout = new LayoutStub();

			var checkBox = new CheckBoxStub
			{
				Foreground = new SolidPaint(Colors.Black),
				IsChecked = true
			};

			var button = new ButtonStub
			{
				Text = "Change Foreground"
			};

			layout.Add(checkBox);
			layout.Add(button);

			var clicked = false;

			var expected = Color.FromUint(color);

			button.Clicked += delegate
			{
				checkBox.Foreground = new SolidPaint(expected);
				clicked = true;
			};

			await PerformClick(button);

			Assert.True(clicked);

			await ValidateHasColor(checkBox, expected);
		}

		[Fact]
		public async Task ForegroundIsAppliedAndClearedWithoutSurfacingColorStateLists()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var checkBox = new CheckBoxStub { IsChecked = true };
				CheckBoxHandler handler = null;
				int[] checkedState = [global::Android.Resource.Attribute.StateEnabled, global::Android.Resource.Attribute.StateChecked];
				int initialTint = 0, foregroundTint = 0, clearedTint = 0;
				var readTints = new System.Collections.Generic.List<global::Android.Content.Res.ColorStateList>();

				var colorStateLists = SurfacedPeers.CreatedBy<global::Android.Content.Res.ColorStateList>(() =>
				{
					handler = CreateHandler<CheckBoxHandler>(checkBox);
					initialTint = GetTint();

					checkBox.Foreground = new SolidPaint(Colors.Red);
					handler.UpdateValue(nameof(ICheckBox.Foreground));
					foregroundTint = GetTint();

					checkBox.Foreground = null;
					handler.UpdateValue(nameof(ICheckBox.Foreground));
					clearedTint = GetTint();
				});

				// Only the test's own reads of the tint surface it
				foreach (var tint in readTints)
					colorStateLists.Remove(tint);

				Assert.Empty(colorStateLists);
				Assert.Equal(Colors.Red.ToPlatform().ToArgb(), foregroundTint);
				Assert.Equal(initialTint, clearedTint);

				int GetTint()
				{
					var tint = global::AndroidX.Core.Widget.CompoundButtonCompat.GetButtonTintList(handler.PlatformView);
					readTints.Add(tint);
					return tint.GetColorForState(checkedState, global::Android.Graphics.Color.Transparent);
				}
			});
		}

		AppCompatCheckBox GetNativeCheckBox(CheckBoxHandler checkBoxHandler) =>
			(AppCompatCheckBox)checkBoxHandler.PlatformView;

		bool GetNativeIsChecked(CheckBoxHandler checkBoxHandler) =>
			GetNativeCheckBox(checkBoxHandler).Checked;

		Task ValidateColor(ICheckBox checkBoxStub, Color color, Action action = null) =>
			ValidateHasColor(checkBoxStub, color, action);

		AppCompatButton GetNativeButton(ButtonHandler buttonHandler) =>
			buttonHandler.PlatformView;

		Task PerformClick(IButton button)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				GetNativeButton(CreateHandler<ButtonHandler>(button)).PerformClick();
			});
		}
	}
}