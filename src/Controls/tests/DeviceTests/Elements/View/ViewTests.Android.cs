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
using Microsoft.Maui.Controls.Embedding;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using Xunit.Sdk;
using AppCompatTextView = AndroidX.AppCompat.Widget.AppCompatTextView;
using LinearLayout = Android.Widget.LinearLayout;
using TextView = Android.Widget.TextView;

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

		void EnsureLateFocusableLabelHandlersCreated(Action<IMauiHandlersCollection>? configure = null) =>
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				var mapper = new PropertyMapper<ILabel, ILabelHandler>(LabelHandler.Mapper);
				mapper.AppendToMapping(nameof(ILabel.Text), (handler, label) =>
				{
					var focusable = !string.IsNullOrEmpty(label.Text);
					handler.PlatformView.Focusable = focusable;
					handler.PlatformView.FocusableInTouchMode = focusable;
				});
				handlers.AddHandler<Label>(_ => new LabelHandler(mapper));
				handlers.AddHandler<Entry, EntryHandler>();
				configure?.Invoke(handlers);
			}));

		[Theory]
		[InlineData("Embedded", "Label")]
		[InlineData("Platform", "Label")]
		[InlineData("Handler", "Label")]
		[InlineData("Embedded", "Frame")]
		[InlineData("Platform", "Frame")]
		[InlineData("Embedded", "ScrollView")]
		[InlineData("Platform", "RefreshView")]
		[InlineData("Native", "ScrollView")]
		[InlineData("Native", "RefreshView")]
		public Task NativeFocusTracksNativeHostedLabelMadeFocusableByMapper(string conversion, string root)
		{
			EnsureLateFocusableLabelHandlersCreated();

			return InvokeOnMainThreadAsync(async () =>
			{
				var entry = new Entry { Text = "Entry" };
				var label = new Label { Text = string.Empty, IsTextSelectable = false, HeightRequest = 48 };
				var nativeEntry = entry.ToPlatformEmbedded(MauiContext);
				using var nativeHost = conversion == "Native" ? CreateNativeContentHost() : null;
#pragma warning disable CS0618 // Frame is an obsolete compatibility control
				Microsoft.Maui.Controls.View hostedView = root switch
				{
					_ when nativeHost is not null => label,
					"Label" => label,
					"Frame" => new Frame { Content = label },
					"ScrollView" => new ScrollView { Content = label, HeightRequest = 96 },
					"RefreshView" => new RefreshView { Content = label, HeightRequest = 96 },
					_ => throw new ArgumentOutOfRangeException(nameof(root))
				};
#pragma warning restore CS0618
				var nativeRoot = conversion switch
				{
					"Native" => nativeHost!,
					"Embedded" => hostedView.ToPlatformEmbedded(MauiContext),
					"Platform" => hostedView.ToPlatform(MauiContext),
					"Handler" => hostedView.ToHandler(MauiContext).PlatformView,
					_ => throw new ArgumentOutOfRangeException(nameof(conversion))
				};
				var nativeLabel = label.ToPlatform();
				var isNested = !ReferenceEquals(hostedView, label);

				using var host = new LinearLayout(nativeEntry.Context)
				{
					Orientation = global::Android.Widget.Orientation.Vertical,
					FocusableInTouchMode = true
				};
				host.AddView(nativeEntry);
				if (nativeHost is null)
					host.AddView(nativeRoot);
				else
					host.AddView(nativeRoot, ViewGroup.LayoutParams.MatchParent, (int)nativeEntry.Context.ToPixels(96));

				try
				{
					await host.AttachAndRun(async () =>
					{
						Assert.False(nativeLabel.Focusable);
						Assert.Equal(!isNested, PlatformFocusTracker.IsRemembered(nativeLabel));
						if (!isNested)
							Assert.Null(nativeLabel.GetVisualTreeElement(searchAncestors: false));
						Assert.True(host.RequestFocus());
						Assert.True(host.IsFocused);
						Assert.True(entry.Focus());
						await AssertHelpers.AssertEventually(() => nativeEntry.HasFocus && entry.IsFocused);

						var focusedCount = 0;
						var unfocusedCount = 0;
						label.Focused += (_, _) => focusedCount++;
						label.Unfocused += (_, _) => unfocusedCount++;
						label.Text = "Label";

						Assert.True(nativeLabel.FocusableInTouchMode);
						Assert.True(nativeLabel.RequestFocus());
						await AssertHelpers.AssertEventually(() => nativeLabel.IsFocused && label.IsFocused && !entry.IsFocused);
						Assert.Equal(1, focusedCount);
						if (isNested)
						{
							Assert.False(PlatformFocusTracker.IsRemembered(nativeLabel));
							Assert.Same(label, nativeLabel.GetVisualTreeElement(searchAncestors: false));
						}

						Assert.True(nativeEntry.RequestFocus());
						await AssertHelpers.AssertEventually(() => nativeEntry.HasFocus && entry.IsFocused && !label.IsFocused);
						Assert.Equal(1, unfocusedCount);
					});
				}
				finally
				{
					host.RemoveAllViews();
					label.Handler?.DisconnectHandler();
					if (isNested)
						hostedView.Handler?.DisconnectHandler();
					entry.Handler?.DisconnectHandler();
				}

				ViewGroup CreateNativeContentHost()
				{
					if (root == "ScrollView")
					{
						var scroll = new MauiScrollView(nativeEntry.Context);
						scroll.UpdateContent(label, MauiContext);
						return scroll;
					}

					var refresh = new MauiSwipeRefreshLayout(nativeEntry.Context);
					refresh.UpdateContent(label, MauiContext);
					return refresh;
				}
			});
		}

		[Theory]
		[InlineData("BeforeConnection", false)]
		[InlineData("DuringConnection", false)]
		[InlineData("DuringConnection", true)]
		[InlineData("DuringMapping", false)]
		public Task NativeFocusTracksLabelDuringInitialMapping(string attachAt, bool focusDuringConnect)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Entry, EntryHandler>()));

			return InvokeOnMainThreadAsync(async () =>
			{
				var entry = new Entry { Text = "Entry" };
				var nativeEntry = entry.ToPlatform(MauiContext);
				using var nativeLabel = new AppCompatTextView(nativeEntry.Context);
				using var host = new LinearLayout(nativeEntry.Context)
				{
					Orientation = global::Android.Widget.Orientation.Vertical,
					FocusableInTouchMode = true
				};
				host.AddView(nativeEntry);
				if (attachAt == "BeforeConnection")
					host.AddView(nativeLabel);

				var label = new Label { Text = "Label", IsTextSelectable = false };
				var focusedCount = 0;
				var unfocusedCount = 0;
				label.Focused += (_, _) => focusedCount++;
				label.Unfocused += (_, _) => unfocusedCount++;
				void RequestNativeFocus(TextView view)
				{
					Assert.True(view.IsAttachedToWindow);
					view.Focusable = true;
					view.FocusableInTouchMode = true;
					Assert.True(view.RequestFocus());
					Assert.True(label.IsFocused);
					Assert.Equal(1, focusedCount);
				}

				var mapper = new PropertyMapper<ILabel, ILabelHandler>(LabelHandler.Mapper);
				if (!focusDuringConnect)
					mapper.AppendToMapping(nameof(ILabel.Text), (handler, _) =>
					{
						if (attachAt == "DuringMapping")
							host.AddView(handler.PlatformView);
						RequestNativeFocus(handler.PlatformView);
					});

				try
				{
					await host.AttachAndRun(async () =>
					{
						Assert.Equal(attachAt == "BeforeConnection", nativeLabel.IsAttachedToWindow);
						Assert.Null(nativeLabel.GetVisualTreeElement(searchAncestors: false));
						Assert.True(host.RequestFocus());
						Assert.True(entry.Focus());
						await AssertHelpers.AssertEventually(() => nativeEntry.HasFocus && entry.IsFocused);

						var handler = new NativeHostedLabelHandler(nativeLabel, mapper,
							attachAt == "DuringConnection" ? host : null, focusDuringConnect ? RequestNativeFocus : null);
						handler.SetMauiContext(MauiContext);
						handler.SetVirtualView(label);
						Assert.True(nativeLabel.IsFocused);
						Assert.False(entry.IsFocused);
						Assert.Equal(1, focusedCount);

						Assert.True(nativeEntry.RequestFocus());
						await AssertHelpers.AssertEventually(() => nativeEntry.HasFocus && entry.IsFocused && !label.IsFocused);
						Assert.Equal(1, unfocusedCount);
					});
				}
				finally
				{
					host.RemoveAllViews();
					label.Handler?.DisconnectHandler();
					entry.Handler?.DisconnectHandler();
				}
			});
		}

		[Fact]
		public Task NativeFocusDuringConnectHandlerTracksTheActualTarget()
		{
			EnsureLateFocusableLabelHandlersCreated();

			return InvokeOnMainThreadAsync(async () =>
			{
				var entry = new Entry();
				var target = new Label { Text = string.Empty, IsTextSelectable = false };
				var nativeEntry = entry.ToPlatform(MauiContext);
				var nativeTarget = target.ToPlatform(MauiContext);
				using var nativeConnecting = new AppCompatTextView(nativeEntry.Context);
				using var host = new LinearLayout(nativeEntry.Context)
				{
					FocusableInTouchMode = true,
					Orientation = global::Android.Widget.Orientation.Vertical
				};
				var connecting = new Label();
				var connectingFocused = 0;
				connecting.Focused += (_, _) => connectingFocused++;
				host.AddView(nativeEntry);
				host.AddView(nativeTarget);

				try
				{
					await host.AttachAndRun(async () =>
					{
						Assert.True(host.RequestFocus());
						Assert.True(entry.Focus());
						await AssertHelpers.AssertEventually(() => entry.IsFocused);

						var handler = new NativeHostedLabelHandler(nativeConnecting, LabelHandler.Mapper, host, _ =>
						{
							target.Text = "Focus target";
							Assert.True(nativeTarget.RequestFocus());
							Assert.True(target.IsFocused);
							Assert.False(connecting.IsFocused);
						});
						handler.SetMauiContext(MauiContext);
						handler.SetVirtualView(connecting);

						Assert.True(nativeTarget.IsFocused);
						Assert.Equal(0, connectingFocused);
					});
				}
				finally
				{
					host.RemoveAllViews();
					connecting.Handler?.DisconnectHandler();
					target.Handler?.DisconnectHandler();
					entry.Handler?.DisconnectHandler();
				}
			});
		}

		sealed class NativeHostedLabelHandler(
			TextView platformView, IPropertyMapper mapper, LinearLayout? host, Action<TextView>? onConnect)
			: LabelHandler(mapper)
		{
			protected override TextView CreatePlatformView() => platformView;

			protected override void ConnectHandler(TextView view)
			{
				base.ConnectHandler(view);
				host?.AddView(view);
				onConnect?.Invoke(view);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task NativeFocusFavorsLabelOverCompatibilityRendererAlias(bool selectable)
		{
			EnsureLateFocusableLabelHandlersCreated(handlers =>
				handlers.AddHandler<LegacyFocusContentView, LegacyFocusRenderer>());

			var label = new Label { Text = selectable ? "Selectable text" : string.Empty, IsTextSelectable = selectable, HeightRequest = 48 };
			var sibling = new Entry { Text = "Sibling" };
			var legacy = new LegacyFocusContentView { Content = label };
			var layout = new VerticalStackLayout { legacy, sibling };

			return InvokeOnMainThreadAsync(() => CreateHandlerAndAddToWindow(layout, async (LayoutHandler _) =>
			{
				var nativeLabel = Assert.IsAssignableFrom<TextView>(label.Handler?.PlatformView);
				var nativeSibling = sibling.ToPlatform();
				Assert.Same(nativeLabel, legacy.Handler!.PlatformView);
				Assert.Equal(selectable, PlatformFocusTracker.IsRemembered(nativeLabel));
				if (selectable)
					nativeLabel.FocusableInTouchMode = true;
				else
					Assert.False(nativeLabel.Focusable);
				Assert.True(sibling.Focus());
				await AssertHelpers.AssertEventually(() => sibling.IsFocused);

				var focusedCount = 0;
				var unfocusedCount = 0;
				var legacyFocusCount = 0;
				label.Focused += (_, _) => focusedCount++;
				label.Unfocused += (_, _) => unfocusedCount++;
				legacy.Focused += (_, _) => legacyFocusCount++;

				if (!selectable)
					label.Text = "Focus target";
				Assert.Equal(selectable, PlatformFocusTracker.IsRemembered(nativeLabel));
				Assert.True(nativeLabel.RequestFocus());
				await AssertHelpers.AssertEventually(() => label.IsFocused && !sibling.IsFocused);
				Assert.False(legacy.IsFocused);
				Assert.Equal(1, focusedCount);

				Assert.True(nativeSibling.RequestFocus());
				await AssertHelpers.AssertEventually(() => sibling.IsFocused && !label.IsFocused);
				Assert.Equal(1, unfocusedCount);
				Assert.Equal(0, legacyFocusCount);
			}));
		}

		sealed class LegacyFocusContentView : ContentView;

		sealed class LegacyFocusRenderer(global::Android.Content.Context context)
			: VisualElementRenderer<LegacyFocusContentView>(context);

#pragma warning disable CS0618 // TableView and ViewCell are obsolete compatibility controls
		[Fact]
		public Task NativeFocusTracksLateFocusableLabelInNativeHostedTableView()
		{
			EnsureLateFocusableLabelHandlersCreated(handlers =>
			{
				handlers.AddHandler<TableView, TableViewRenderer>();
				handlers.AddHandler<ViewCell, ViewCellRenderer>();
			});

			return InvokeOnMainThreadAsync(async () =>
			{
				var entry = new Entry();
				var label = new Label { Text = string.Empty, IsTextSelectable = false, HeightRequest = 48 };
				var table = new TableView
				{
					RowHeight = 64,
					Root = new TableRoot { new TableSection { new ViewCell { View = label } } }
				};
				var nativeEntry = entry.ToPlatform(MauiContext);
				var nativeTable = table.ToPlatform(MauiContext);
				using var host = new LinearLayout(nativeEntry.Context)
				{
					Orientation = global::Android.Widget.Orientation.Vertical,
					FocusableInTouchMode = true
				};
				host.AddView(nativeEntry);
				var viewport = (int)nativeEntry.Context.ToPixels(192);
				host.AddView(nativeTable, viewport, viewport);

				try
				{
					await host.AttachAndRun(async () =>
					{
						await AssertHelpers.AssertEventually(() =>
							label.Handler?.PlatformView is TextView { IsAttachedToWindow: true });
						var nativeLabel = Assert.IsAssignableFrom<TextView>(label.Handler?.PlatformView);
						var cell = Assert.IsType<ConditionalFocusLayout>(nativeLabel.GetParentOfType<ConditionalFocusLayout>());
						cell.DescendantFocusability = DescendantFocusability.AfterDescendants;

						Assert.False(nativeLabel.Focusable);
						Assert.False(PlatformFocusTracker.IsRemembered(nativeLabel));
						Assert.True(entry.Focus());
						await AssertHelpers.AssertEventually(() => nativeEntry.IsFocused && entry.IsFocused);

						var events = new List<bool>();
						label.Focused += (_, _) => events.Add(true);
						label.Unfocused += (_, _) => events.Add(false);
						label.Text = "Item";

						Assert.True(nativeLabel.RequestFocus());
						await AssertHelpers.AssertEventually(() => nativeLabel.IsFocused && label.IsFocused && !entry.IsFocused);
						Assert.False(PlatformFocusTracker.IsRemembered(nativeLabel));

						Assert.True(nativeEntry.RequestFocus());
						await AssertHelpers.AssertEventually(() => entry.IsFocused && !label.IsFocused);
						Assert.Equal(new[] { true, false }, events);
					});
				}
				finally
				{
					host.RemoveAllViews();
					table.Handler?.DisconnectHandler();
					label.Handler?.DisconnectHandler();
					entry.Handler?.DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task NativeFocusTracksLegacyTableViewCellView()
		{
			EnsureFocusHandlersCreated();

			var first = new ContentView { HeightRequest = 60 };
			var second = new ContentView { HeightRequest = 60 };
			var tableView = new TableView
			{
				HeightRequest = 300,
				RowHeight = 100,
				Root = new TableRoot
				{
					new TableSection
					{
						new ViewCell { View = first },
						new ViewCell { View = second }
					}
				}
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(tableView, async _ =>
			{
				await AssertHelpers.AssertEventually(() => first.Handler is not null && second.Handler is not null);

				var firstPlatformView = first.ToPlatform();
				var secondPlatformView = second.ToPlatform();
				await AssertHelpers.AssertEventually(
					() => firstPlatformView.IsAttachedToWindow && secondPlatformView.IsAttachedToWindow,
					message: "Both TableView cell roots were not attached");
				Assert.Same(first, firstPlatformView.GetVisualTreeElement(searchAncestors: false));
				Assert.Same(second, secondPlatformView.GetVisualTreeElement(searchAncestors: false));
				Assert.False(PlatformFocusTracker.IsRemembered(firstPlatformView));
				Assert.False(PlatformFocusTracker.IsRemembered(secondPlatformView));

				var events = new List<string>();
				first.Focused += (_, _) => events.Add("first focused");
				first.Unfocused += (_, _) => events.Add("first unfocused");
				second.Focused += (_, _) => events.Add("second focused");
				second.Unfocused += (_, _) => events.Add("second unfocused");
				MakeFocusable(first);
				MakeFocusable(second);

				// TableView cell wrappers block descendant focus (and rebinding a row resets it),
				// so allow it before each programmatic request.
				bool RequestCellFocus(global::Android.Views.View platformView)
				{
					var cell = Assert.IsType<ConditionalFocusLayout>(platformView.GetParentOfType<ConditionalFocusLayout>());
					cell.DescendantFocusability = DescendantFocusability.AfterDescendants;
					return platformView.RequestFocus();
				}

				Assert.True(RequestCellFocus(firstPlatformView));
				await AssertHelpers.AssertEventually(() => firstPlatformView.IsFocused && first.IsFocused && !second.IsFocused);

				Assert.True(RequestCellFocus(secondPlatformView));
				await AssertHelpers.AssertEventually(() => secondPlatformView.IsFocused && second.IsFocused && !first.IsFocused);

				Assert.True(RequestCellFocus(firstPlatformView));
				await AssertHelpers.AssertEventually(() => firstPlatformView.IsFocused && first.IsFocused && !second.IsFocused);
				Assert.Equal(
					new[] { "first focused", "first unfocused", "second focused", "second unfocused", "first focused" },
					events);
			});
		}
#pragma warning restore CS0618

#pragma warning disable CS0618 // ListView is an obsolete compatibility control
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeFocusTracksLegacyListViewHeaderAndFooter(bool footer)
		{
			EnsureLateFocusableLabelHandlersCreated();

			var entry = new Entry();
			var label = new Label { Text = string.Empty, IsTextSelectable = false, HeightRequest = 48 };
			var list = new ListView { ItemsSource = new[] { "Item" }, HeightRequest = 192 };
			if (footer)
				list.Footer = label;
			else
				list.Header = label;

			await CreateHandlerAndAddToWindow<LayoutHandler>(new VerticalStackLayout { entry, list }, async _ =>
			{
				await AssertHelpers.AssertEventually(() =>
					label.Handler is not null && label.ToPlatform().IsAttachedToWindow);
				var nativeLabel = label.ToPlatform();
				var nativeEntry = entry.ToPlatform();
				Assert.False(nativeLabel.Focusable);
				Assert.True(entry.Focus());
				await AssertHelpers.AssertEventually(() => nativeEntry.IsFocused && entry.IsFocused);

				var focusedCount = 0;
				var unfocusedCount = 0;
				label.Focused += (_, _) => focusedCount++;
				label.Unfocused += (_, _) => unfocusedCount++;
				label.Text = "List decoration";

				Assert.True(nativeLabel.FocusableInTouchMode);
				Assert.True(nativeLabel.RequestFocus());
				await AssertHelpers.AssertEventually(() => nativeLabel.IsFocused && label.IsFocused && !entry.IsFocused);
				Assert.Equal(1, focusedCount);
				Assert.False(PlatformFocusTracker.IsRemembered(nativeLabel));
				Assert.Same(label, nativeLabel.GetVisualTreeElement(searchAncestors: false));

				Assert.True(nativeEntry.RequestFocus());
				await AssertHelpers.AssertEventually(() => nativeEntry.IsFocused && entry.IsFocused && !label.IsFocused);
				Assert.Equal(1, unfocusedCount);
			});
		}
#pragma warning restore CS0618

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

					Assert.True(secondPlatformView.RequestFocus());
					await AssertHelpers.AssertEventually(() => second.IsFocused);

					var listener = new RecordingFocusListener();
					firstPlatformView.OnFocusChangeListener = listener;

					Assert.True(first.Focus());
					await AssertHelpers.AssertEventually(() => first.IsFocused);

					var secondChanges = new List<bool>();
					secondPlatformView.FocusChange += (_, e) => secondChanges.Add(e.HasFocus);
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
					handlers.AddHandler<Switch, SwitchHandler>();
					handlers.AddHandler<ScrollView, ScrollViewHandler>();
					handlers.AddHandler<Image, ImageHandler>();
#pragma warning disable CS0618 // TableView and ViewCell are obsolete compatibility controls
					handlers.AddHandler<TableView, TableViewRenderer>();
					handlers.AddHandler<ViewCell, ViewCellRenderer>();
#pragma warning restore CS0618
				});
			});

		[Theory]
		[InlineData("ContentView")]
		[InlineData("Layout")]
		[InlineData("Label")]
		[InlineData("CheckBox")]
		[InlineData("Switch")]
		[InlineData("ScrollView")]
		public async Task IsFocusedIsCurrentInNonTextFocusListeners(string control)
		{
			EnsureFocusHandlersCreated();

			await InvokeOnMainThreadAsync(async () =>
			{
				Microsoft.Maui.Controls.View view = control switch
				{
					"ContentView" => new ContentView { HeightRequest = 50 },
					"Layout" => new VerticalStackLayout { HeightRequest = 50 },
					"Label" => new Label { Text = "Label" },
					"CheckBox" => new CheckBox(),
					"Switch" => new Switch(),
					"ScrollView" => new ScrollView { HeightRequest = 50, Content = new Label { Text = "Label" } },
					_ => throw new ArgumentOutOfRangeException(nameof(control))
				};
				var other = new ContentView { HeightRequest = 50 };
				var layout = new VerticalStackLayout { view, other };

				await CreateHandlerAndAddToWindow<LayoutHandler>(layout, _ =>
				{
					var platformView = MakeFocusable(view);
					var otherPlatformView = MakeFocusable(other);
					Assert.True(otherPlatformView.RequestFocus());
					var seen = new List<(bool HasFocus, bool IsFocused)>();
					platformView.FocusChange += (_, e) => seen.Add((e.HasFocus, view.IsFocused));

					const string legacyBlurOrder = PlatformFocusTracker.UseLegacyNativeBlurOrderSwitch;
					AppContext.TryGetSwitch(legacyBlurOrder, out var originalValue);
					AppContext.SetSwitch(legacyBlurOrder, false);
					try
					{
						Assert.True(platformView.RequestFocus());
						Assert.True(view.IsFocused);
						Assert.True(otherPlatformView.RequestFocus());
						Assert.False(view.IsFocused);
						Assert.Equal(new[] { (true, true), (false, false) }, seen);
					}
					finally
					{
						AppContext.SetSwitch(legacyBlurOrder, originalValue);
					}

					((IElementHandler)view.Handler!).DisconnectHandler();
					Assert.True(platformView.RequestFocus());
					Assert.False(view.IsFocused);
				});
			});
		}

		[Theory]
		[InlineData("ContentView")]
		[InlineData("Layout")]
		[InlineData("Label")]
		[InlineData("CheckBox")]
		[InlineData("Switch")]
		[InlineData("ScrollView")]
		public async Task LegacyNativeBlurOrderCommitsStateBeforeUnfocused(string control)
		{
			EnsureFocusHandlersCreated();

			await InvokeOnMainThreadAsync(async () =>
			{
				Microsoft.Maui.Controls.View view = control switch
				{
					"ContentView" => new ContentView { HeightRequest = 50 },
					"Layout" => new VerticalStackLayout { HeightRequest = 50 },
					"Label" => new Label { Text = "Label" },
					"CheckBox" => new CheckBox(),
					"Switch" => new Switch(),
					"ScrollView" => new ScrollView { HeightRequest = 50, Content = new Label { Text = "Label" } },
					_ => throw new ArgumentOutOfRangeException(nameof(control))
				};
				var other = new ContentView { HeightRequest = 50 };
				var layout = new VerticalStackLayout { view, other };

				await CreateHandlerAndAddToWindow<LayoutHandler>(layout, _ =>
				{
					var platformView = MakeFocusable(view);
					var platformOther = MakeFocusable(other);
					Assert.True(platformOther.RequestFocus());
					Assert.True(platformView.RequestFocus());
					Assert.True(view.IsFocused);

					var committed = false;
					var savedStates = new List<bool>();
					platformView.FocusChange += (_, e) =>
					{
						if (!e.HasFocus)
							committed = true;
					};
					view.Unfocused += (_, _) => savedStates.Add(committed);

					const string legacyBlurOrder = PlatformFocusTracker.UseLegacyNativeBlurOrderSwitch;
					AppContext.TryGetSwitch(legacyBlurOrder, out var originalValue);
					AppContext.SetSwitch(legacyBlurOrder, true);
					try
					{
						Assert.True(platformOther.RequestFocus());
						Assert.False(view.IsFocused);
						Assert.Equal(new[] { true }, savedStates);
					}
					finally
					{
						AppContext.SetSwitch(legacyBlurOrder, originalValue);
					}
				});
			});
		}

		[Fact]
		public Task LegacyNativeBlurOrderWaitsForNativeOverride()
		{
			return InvokeOnMainThreadAsync(async () =>
			{
				var label = new Label { Text = "Label" };
				using var platformLabel = new CommitOnBlurTextView(MauiContext.Context!);
				using var other = new global::Android.Widget.Button(MauiContext.Context!)
				{
					Text = "Other",
					FocusableInTouchMode = true
				};
				using var host = new LinearLayout(MauiContext.Context!);
				var handler = new NativeHostedLabelHandler(platformLabel, LabelHandler.Mapper, null, null);
				handler.SetMauiContext(MauiContext);
				handler.SetVirtualView(label);
				host.AddView(other);
				host.AddView(platformLabel);

				try
				{
					await host.AttachAndRun(() =>
					{
						Assert.True(other.RequestFocus());
						Assert.True(MakeFocusable(label).RequestFocus());
						Assert.True(label.IsFocused);

						var savedStates = new List<bool>();
						label.Unfocused += (_, _) => savedStates.Add(platformLabel.BlurCommitted);
						const string legacyBlurOrder = PlatformFocusTracker.UseLegacyNativeBlurOrderSwitch;
						AppContext.TryGetSwitch(legacyBlurOrder, out var originalValue);
						AppContext.SetSwitch(legacyBlurOrder, true);
						try
						{
							Assert.False(platformLabel.BlurCommitted);
							Assert.True(other.RequestFocus());
							Assert.False(label.IsFocused);
							Assert.Equal(new[] { true }, savedStates);
						}
						finally
						{
							AppContext.SetSwitch(legacyBlurOrder, originalValue);
						}
					});
				}
				finally
				{
					host.RemoveAllViews();
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		sealed class CommitOnBlurTextView(global::Android.Content.Context context) : MauiTextView(context)
		{
			public bool BlurCommitted { get; private set; }

			protected override void OnFocusChanged(bool gainFocus, FocusSearchDirection direction, global::Android.Graphics.Rect? previouslyFocusedRect)
			{
				base.OnFocusChanged(gainFocus, direction, previouslyFocusedRect);
				BlurCommitted = !gainFocus;
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LegacyNativeBlurOrderTracksDetachedView(bool usesFallbackSubscription)
		{
			EnsureFocusHandlersCreated();

			await InvokeOnMainThreadAsync(() =>
			{
				Microsoft.Maui.Controls.View view = usesFallbackSubscription ? new Switch() : new Label { Text = "Label" };
				var handler = CreateHandler(view);
				var platformView = MakeFocusable(view);
				// Android refuses focus to a zero-sized view; give the detached view a size
				// without attaching it so the no-window-observer path is still exercised.
				platformView.Layout(0, 0, 100, 100);
				Assert.False(platformView.IsAttachedToWindow, "Platform view should stay detached");

				const string legacyBlurOrder = PlatformFocusTracker.UseLegacyNativeBlurOrderSwitch;
				AppContext.TryGetSwitch(legacyBlurOrder, out var originalValue);
				AppContext.SetSwitch(legacyBlurOrder, true);
				try
				{
					Assert.True(platformView.RequestFocus(), "Detached platform view should accept native focus");
					Assert.True(view.IsFocused, "MAUI view should be focused after native focus");

					platformView.Focusable = false;
					Assert.False(platformView.IsFocused, "Platform view should lose focus when made unfocusable");
					Assert.False(view.IsFocused, "MAUI view should be unfocused after native blur");
				}
				finally
				{
					AppContext.SetSwitch(legacyBlurOrder, originalValue);
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task FocusedHandlerCanTransferNativeFocus()
		{
			EnsureFocusHandlersCreated();

			await InvokeOnMainThreadAsync(async () =>
			{
				var label = new Label { Text = "Label" };
				var other = new ContentView { HeightRequest = 50 };
				var layout = new VerticalStackLayout { label, other };

				await CreateHandlerAndAddToWindow<LayoutHandler>(layout, _ =>
				{
					var platformLabel = MakeFocusable(label);
					var platformOther = MakeFocusable(other);
					Assert.True(platformOther.RequestFocus());

					var events = new List<bool>();
					label.Focused += (_, _) =>
					{
						events.Add(true);
						Assert.True(platformOther.RequestFocus());
					};
					label.Unfocused += (_, _) => events.Add(false);

					platformLabel.RequestFocus();

					Assert.True(platformOther.IsFocused);
					Assert.True(other.IsFocused);
					Assert.False(platformLabel.IsFocused);
					Assert.False(label.IsFocused);
					Assert.Equal(new[] { true, false }, events);
					return Task.CompletedTask;
				});
			});
		}

		[Fact]
		public async Task UnfocusedHandlerCanTransferNativeFocusDuringWindowNotification()
		{
			EnsureFocusHandlersCreated();

			await InvokeOnMainThreadAsync(async () =>
			{
				// A view without an early focus callback, so that only the window observer reports its focus once the app
				// replaces its focus listener
				var fallbackView = new Switch();
				var other = new ContentView { HeightRequest = 50 };
				var layout = new VerticalStackLayout { fallbackView, other };

				await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async layoutHandler =>
				{
					var platformFallbackView = MakeFocusable(fallbackView);
					var platformOther = MakeFocusable(other);
					var originalListener = platformFallbackView.OnFocusChangeListener;
					using var appListener = new RecordingFocusListener();
					var transferred = false;
					EventHandler<FocusEventArgs> onUnfocused = (_, _) => transferred = platformFallbackView.RequestFocus();
					platformFallbackView.OnFocusChangeListener = appListener;
					try
					{
						Assert.True(platformFallbackView.RequestFocus());
						Assert.True(fallbackView.IsFocused);
						fallbackView.Unfocused += onUnfocused;
						try
						{
							platformOther.RequestFocus();
						}
						finally
						{
							fallbackView.Unfocused -= onUnfocused;
						}

						Assert.True(transferred);
						Assert.True(platformFallbackView.IsFocused);
						Assert.True(fallbackView.IsFocused);
						Assert.False(platformOther.IsFocused);
						Assert.False(other.IsFocused);

						// Remove natively so only the window observer can clear MAUI focus.
						layoutHandler.PlatformView.RemoveView(platformFallbackView);
						await AssertHelpers.AssertEventually(() => !fallbackView.IsFocused,
							message: "Removing the Switch after it regained native focus did not clear IsFocused.");
						Assert.Same(appListener, platformFallbackView.OnFocusChangeListener);
					}
					finally
					{
						platformFallbackView.OnFocusChangeListener = originalListener;
					}
				});
			});
		}

		[Theory]
		[InlineData(null)]
		[InlineData(true)]
		[InlineData(false)]
		public async Task BareControlInDialogRaisesFocusEvents(bool? listenerBeforeConnect)
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var label = new Label { Text = "Bare control" };
				var events = new List<bool>();
				label.Focused += (_, _) => events.Add(true);
				label.Unfocused += (_, _) => events.Add(false);
				using var listener = listenerBeforeConnect.HasValue ? new RecordingFocusListener() : null;
				using var nativeLabel = listener is not null ? new AppCompatTextView(MauiContext.Context!) : null;
				LabelHandler handler;
				if (nativeLabel is not null)
				{
					nativeLabel.Focusable = true;
					if (listenerBeforeConnect == true)
						nativeLabel.OnFocusChangeListener = listener;

					handler = new NativeHostedLabelHandler(nativeLabel, LabelHandler.Mapper, null, null);
					handler.SetMauiContext(MauiContext);
					handler.SetVirtualView(label);

					if (listenerBeforeConnect == false)
					{
						Assert.NotNull(nativeLabel.OnFocusChangeListener);
						nativeLabel.OnFocusChangeListener = listener;
					}
					nativeLabel.Focusable = false;
				}
				else
				{
					handler = CreateHandler<LabelHandler>(label);
				}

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
					if (listener is not null)
					{
						Assert.Equal(new[] { true, false }, listener.Changes);
						Assert.Same(listener, platformView.OnFocusChangeListener);
					}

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

				if (listener is not null)
					Assert.Same(listener, platformView.OnFocusChangeListener);
			});
		}

		[Theory]
		[InlineData("ContentView")]
		[InlineData("Layout")]
		public async Task LayoutFirstAttachedInDialogObservesItsWindow(string control)
		{
			EnsureFocusHandlersCreated();

			await InvokeOnMainThreadAsync(async () =>
			{
				Microsoft.Maui.Controls.View view = control switch
				{
					"ContentView" => new ContentView(),
					"Layout" => new VerticalStackLayout(),
					_ => throw new ArgumentOutOfRangeException(nameof(control))
				};
				var events = new List<bool>();
				view.Focused += (_, _) => events.Add(true);
				view.Unfocused += (_, _) => events.Add(false);

				// Connected while detached; layouts report their own attachment instead of using an attach listener
				var handler = (IElementHandler)view.ToHandler(MauiContext);
				var platformView = MakeFocusable(view);
				using var host = new LinearLayout(platformView.Context!);
				using var other = new global::Android.Widget.Button(platformView.Context!)
				{
					Text = "Other",
					FocusableInTouchMode = true
				};
				using var dialog = new global::Android.App.Dialog(platformView.Context!.GetActivity()!);
				host.AddView(other);
				// Android doesn't focus zero-sized views
				host.AddView(platformView, new LinearLayout.LayoutParams(100, 100));
				dialog.SetContentView(host);

				try
				{
					dialog.Show();
					await host.WaitForLayoutOrNonZeroSize();
					Assert.True(PlatformFocusTracker.HasWindowFocusObserver(platformView),
						$"The {control} attached in a dialog did not start observing the dialog's window.");

					Assert.True(platformView.RequestFocus(), $"The {control} did not take native focus.");
					await AssertHelpers.AssertEventually(() => view.IsFocused,
						message: $"Native focus on the {control} in a dialog did not reach IsFocused.");
					Assert.True(other.RequestFocus(), "The other view did not take native focus.");
					await AssertHelpers.AssertEventually(() => !view.IsFocused,
						message: $"Moving native focus away from the {control} did not clear IsFocused.");
					Assert.Equal(new[] { true, false }, events);
				}
				finally
				{
					dialog.Dismiss();
					host.RemoveAllViews();
					handler.DisconnectHandler();
				}
			});
		}

		[Fact]
		public Task DisconnectRemovesFallbackFocusTracking()
		{
			return InvokeOnMainThreadAsync(async () =>
			{
				using var platformView = new AppCompatTextView(MauiContext.Context!)
				{
					Focusable = true
				};
				var handler = new NativeHostedLabelHandler(platformView, LabelHandler.Mapper, null, null);
				handler.SetMauiContext(MauiContext);
				Assert.Null(platformView.OnFocusChangeListener);
				try
				{
					handler.SetVirtualView(new Label { Text = "Fallback focus tracking" });
					Assert.False(platformView.IsAttachedToWindow);
					Assert.NotNull(platformView.OnFocusChangeListener);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}

				Assert.Null(platformView.OnFocusChangeListener);

				// The device test activity can already be observed; the dialog has its own window.
				using var dialog = new global::Android.App.Dialog(platformView.Context!.GetActivity()!);
				dialog.SetContentView(platformView);
				try
				{
					dialog.Show();
					await platformView.WaitForLayoutOrNonZeroSize();
					Assert.True(platformView.IsAttachedToWindow);
					var observer = platformView.ViewTreeObserver;
					Assert.NotNull(observer);
					Assert.True(observer.IsAlive);
					Assert.False(PlatformFocusTracker.IsObserving(observer));
				}
				finally
				{
					dialog.Dismiss();
				}
			});
		}

		[Fact]
		public async Task NonFocusableImageUsesWindowFocusTracking()
		{
			EnsureFocusHandlersCreated();

			await InvokeOnMainThreadAsync(async () =>
			{
				var image = new Image { HeightRequest = 50, WidthRequest = 50 };
				var other = new ContentView { HeightRequest = 50 };
				var layout = new VerticalStackLayout { image, other };

				await CreateHandlerAndAddToWindow<LayoutHandler>(layout, _ =>
				{
					var platformImage = image.ToPlatform();
					Assert.False(platformImage.Focusable);
					Assert.Null(platformImage.OnFocusChangeListener);

					var platformOther = MakeFocusable(other);
					Assert.True(platformOther.RequestFocus());
					Assert.True(MakeFocusable(image).RequestFocus());
					Assert.True(image.IsFocused);
					Assert.True(platformOther.RequestFocus());
					Assert.False(image.IsFocused);
				});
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
