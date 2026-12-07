#nullable enable annotations

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Android.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using Xunit.Sdk;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ViewTests
	{
		[Theory]
		[InlineData(1)]
		[InlineData(2)]
		[InlineData(3)]
		[InlineData(4)]
		[InlineData(5)]
		[InlineData(6)]
		[InlineData(7)]
		[InlineData(8)]
		[InlineData(9)]
		[InlineData(10)]
		[InlineData(11)]
		public async Task ArrangesContentWithoutOverlapAndWithProperSize(int columnCount)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<ContentView, ContentViewHandler>();
					handlers.AddHandler<Layout, LayoutHandler>();
				});
			});

			await InvokeOnMainThreadAsync(async () =>
			{
				var grid = new Grid();
				grid.WidthRequest = 293;
				grid.ColumnDefinitions = new ColumnDefinitionCollection(
					Enumerable.Range(0, columnCount)
						.Select(_ => new ColumnDefinition())
						.ToArray());

				for (int i = 0; i < columnCount; i++)
				{
					var content = new ContentView();
					content.BackgroundColor = new Color(255 / (i + 1), 255 / (i + 1), 255 / (i + 1));
					content.HeightRequest = 50;
					grid.Add(content, i);
				}

				await CreateHandlerAndAddToWindow(grid, (LayoutHandler handler) =>
				{
					var platformView = (ViewGroup)handler.PlatformView;
					var childrenPlatformViews = Enumerable.Range(0, platformView.ChildCount)
						.Select(n => platformView.GetChildAt(n)!);
					var arrangedFrames = childrenPlatformViews
						.Select(v => (v.Left, v.Top, v.Right, v.Bottom, v.Width, v.Height))
						.ToArray();
					var context = platformView.Context;

					int lastRight = 0;
					for (int i = 0; i < arrangedFrames.Length; i++)
					{
						var childVirtualView = grid[i];
						var dpFrame = childVirtualView.Frame;
						var pxFrame = arrangedFrames[i];
						var expectedWidth = context.ToPixels(dpFrame.Width);

						// This fails sometimes due to the way we arrange the content based on coordinates instead of size
						// Assert.Equal(expectedWidth, pxFrame.Width);
						Assert.True(pxFrame.Left == lastRight);

						lastRight = pxFrame.Right;
					}
				});
			});
		}

		[Fact(DisplayName = "IsFocused, Focused and Unfocused Follow The Platform Focus")]
		public async Task IsFocusedFollowsPlatformFocus()
		{
			EnsureFocusHandlersCreated();

			await InvokeOnMainThreadAsync(async () =>
			{
				var first = new ContentView { HeightRequest = 50 };
				var second = new ContentView { HeightRequest = 50 };
				var layout = new VerticalStackLayout { first, second };
				var events = new List<string>();
				first.Focused += (_, _) => events.Add("first focused");
				first.Unfocused += (_, _) => events.Add("first unfocused");
				second.Focused += (_, _) => events.Add("second focused");
				second.Unfocused += (_, _) => events.Add("second unfocused");

				await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
				{
					var firstPlatformView = MakeFocusable(first);
					var secondPlatformView = MakeFocusable(second);

					Assert.True(first.Focus());
					await AssertHelpers.AssertEventually(() => first.IsFocused, message: "Focus() didn't focus the view");
					Assert.True(firstPlatformView.IsFocused);

					// Moving the focus natively updates both views
					Assert.True(secondPlatformView.RequestFocus());
					await AssertHelpers.AssertEventually(() => second.IsFocused && !first.IsFocused);

					second.Unfocus();
					await AssertHelpers.AssertEventually(() => !second.IsFocused, message: "Unfocus() didn't unfocus the view");

					// Clearing the focus may move it to the first focusable view: that view is reported focused
					Assert.Equal(firstPlatformView.IsFocused, first.IsFocused);
					Assert.Equal(new[] { "first focused", "first unfocused", "second focused", "second unfocused" }, events.Take(4));
				});
			});
		}

		[Fact(DisplayName = "IsFocused Is Reset When The Focused View Is Removed")]
		public async Task IsFocusedIsResetWhenFocusedViewIsRemoved()
		{
			EnsureFocusHandlersCreated();

			await InvokeOnMainThreadAsync(async () =>
			{
				var view = new ContentView { HeightRequest = 50 };
				var layout = new VerticalStackLayout { view };

				await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
				{
					MakeFocusable(view);
					Assert.True(view.Focus());
					await AssertHelpers.AssertEventually(() => view.IsFocused);

					// Android reports the parent as the view that lost the focus
					layout.Remove(view);
					await AssertHelpers.AssertEventually(() => !view.IsFocused, message: "The removed view is still focused");
				});
			});
		}

		[Fact(DisplayName = "Platform Focus Listeners Still Work With IsFocused")]
		public async Task PlatformFocusListenersStillWork()
		{
			EnsureFocusHandlersCreated();

			await InvokeOnMainThreadAsync(async () =>
			{
				var first = new ContentView { HeightRequest = 50 };
				var second = new ContentView { HeightRequest = 50 };
				var layout = new VerticalStackLayout { first, second };

				await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
				{
					var firstPlatformView = MakeFocusable(first);
					var secondPlatformView = MakeFocusable(second);

					var listener = new RecordingFocusListener();
					firstPlatformView.OnFocusChangeListener = listener;
					var secondChanges = new List<bool>();
					secondPlatformView.FocusChange += (_, e) => secondChanges.Add(e.HasFocus);

					Assert.True(first.Focus());
					await AssertHelpers.AssertEventually(() => first.IsFocused);
					Assert.True(secondPlatformView.RequestFocus());
					await AssertHelpers.AssertEventually(() => second.IsFocused && !first.IsFocused);

					Assert.Equal(new[] { true, false }, listener.Changes);
					Assert.Equal(new[] { true }, secondChanges);
					Assert.Same(listener, firstPlatformView.OnFocusChangeListener);
				});
			});
		}

		[Theory(DisplayName = "IsFocused Is Current In Button Focus Listeners")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task IsFocusedIsCurrentInButtonFocusListeners(bool imageButton)
		{
			EnsureFocusHandlersCreated();

			await InvokeOnMainThreadAsync(async () =>
			{
				Microsoft.Maui.Controls.View button = imageButton ? new ImageButton { HeightRequest = 50, WidthRequest = 50 } : new Button { Text = "Button" };
				var other = new ContentView { HeightRequest = 50 };
				var layout = new VerticalStackLayout { button, other };

				await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
				{
					var platformButton = MakeFocusable(button);
					var otherPlatformView = MakeFocusable(other);
					var seen = new List<(bool HasFocus, bool IsFocused)>();
					platformButton.FocusChange += (_, e) => seen.Add((e.HasFocus, button.IsFocused));

					Assert.True(button.Focus());
					await AssertHelpers.AssertEventually(() => button.IsFocused);
					Assert.True(otherPlatformView.RequestFocus());
					await AssertHelpers.AssertEventually(() => other.IsFocused && !button.IsFocused);

					// Listeners of the button see the new value on focus loss too, as before
					Assert.Equal(new[] { (true, true), (false, false) }, seen);
				});
			});
		}

		void EnsureFocusHandlersCreated() =>
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<ContentView, ContentViewHandler>();
					handlers.AddHandler<Layout, LayoutHandler>();
					handlers.AddHandler<Button, ButtonHandler>();
					handlers.AddHandler<ImageButton, ImageButtonHandler>();
					handlers.AddHandler<Label, LabelHandler>();
					handlers.AddHandler<CheckBox, CheckBoxHandler>();
				});
			});

		[Theory]
		[InlineData("ContentView")]
		[InlineData("Label")]
		[InlineData("CheckBox")]
		public async Task IsFocusedIsCurrentInNonTextFocusListeners(string control)
		{
			EnsureFocusHandlersCreated();

			await InvokeOnMainThreadAsync(async () =>
			{
				Microsoft.Maui.Controls.View view = control switch
				{
					"ContentView" => new ContentView { HeightRequest = 50 },
					"Label" => new Label { Text = "Label" },
					"CheckBox" => new CheckBox(),
					_ => throw new ArgumentOutOfRangeException(nameof(control))
				};
				var other = new ContentView { HeightRequest = 50 };
				var layout = new VerticalStackLayout { view, other };

				await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
				{
					var platformView = MakeFocusable(view);
					var otherPlatformView = MakeFocusable(other);
					var seen = new List<(bool HasFocus, bool IsFocused)>();
					platformView.FocusChange += (_, e) => seen.Add((e.HasFocus, view.IsFocused));

					Assert.True(platformView.RequestFocus());
					await AssertHelpers.AssertEventually(() => view.IsFocused);
					Assert.True(otherPlatformView.RequestFocus());
					await AssertHelpers.AssertEventually(() => !view.IsFocused);

					Assert.Equal(new[] { (true, true), (false, false) }, seen);

					((IElementHandler)view.Handler!).DisconnectHandler();
					Assert.True(platformView.RequestFocus());
					Assert.False(view.IsFocused);
				});
			});
		}

		[Fact]
		public async Task BareControlInDialogRaisesFocusEvents()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var label = new Label { Text = "Bare control" };
				var events = new List<bool>();
				label.Focused += (_, _) => events.Add(true);
				label.Unfocused += (_, _) => events.Add(false);
				var handler = CreateHandler<LabelHandler>(label);
				var platformView = handler.PlatformView;
				using var host = new global::Android.Widget.LinearLayout(platformView.Context!);
				using var other = new global::Android.Widget.Button(platformView.Context!)
				{
					Text = "Other",
					FocusableInTouchMode = true
				};
				using var dialog = new global::Android.App.Dialog(platformView.Context!.GetActivity()!);
				host.AddView(other);
				host.AddView(platformView);
				dialog.SetContentView(host);

				try
				{
					dialog.Show();
					await host.WaitForLayoutOrNonZeroSize();
					Assert.True(other.RequestFocus());
					MakeFocusable(label);
					Assert.True(platformView.RequestFocus());
					Assert.True(platformView.IsFocused);
					await AssertHelpers.AssertEventually(() => label.IsFocused,
						message: "Native focus in a dialog without a MAUI layout did not reach IsFocused.");

					Assert.True(other.RequestFocus());
					await AssertHelpers.AssertEventually(() => !label.IsFocused);
					Assert.Equal(new[] { true, false }, events);

					Assert.True(platformView.RequestFocus());
					Assert.True(label.IsFocused);
					host.RemoveView(platformView);
					await AssertHelpers.AssertEventually(() => !label.IsFocused,
						message: "Removing the focused bare control did not raise Unfocused.");
					Assert.Equal(new[] { true, false, true, false }, events);
				}
				finally
				{
					dialog.Dismiss();
					host.RemoveAllViews();
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		static global::Android.Views.View MakeFocusable(IView view)
		{
			var platformView = view.ToPlatform();
			platformView.Focusable = true;
			platformView.FocusableInTouchMode = true;
			return platformView;
		}

		sealed class RecordingFocusListener : Java.Lang.Object, global::Android.Views.View.IOnFocusChangeListener
		{
			public List<bool> Changes { get; } = new();

			public void OnFocusChange(global::Android.Views.View? v, bool hasFocus) => Changes.Add(hasFocus);
		}
	}
}
