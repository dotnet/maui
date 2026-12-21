using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using NativeGridLength = Microsoft.UI.Xaml.GridLength;
using NativeVisibility = Microsoft.UI.Xaml.Visibility;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SearchBarHandlerTests
	{
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task FocusCallbacksCanDisconnectTheHandler(bool disconnectOnFocus)
		{
			var searchBar = new Controls.SearchBar { Text = "search" };
			await AttachAndRun(searchBar, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var editor = Assert.IsAssignableFrom<TextBox>(handler.PlatformView.GetFirstDescendant<TextBox>());
				if (disconnectOnFocus)
					searchBar.Focused += (_, _) => ((IElementHandler)handler).DisconnectHandler();

				editor.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
				if (!disconnectOnFocus)
				{
					await AssertEventually(() => searchBar.IsFocused);
					searchBar.Unfocused += (_, _) => ((IElementHandler)handler).DisconnectHandler();
					searchBar.Unfocus();
				}

				await AssertEventually(() => ((IViewHandler)handler).VirtualView is null);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task QuerySubmissionDoesNotNotifyAfterAttachmentChanges(bool replace, bool swapBack) =>
			InvokeOnMainThreadAsync(() =>
			{
				const string query = "native";
				var searchBar = new Controls.SearchBar { Text = "virtual" };
				var replacement = new Controls.SearchBar { Text = "replacement" };
				int submissions = 0;
				searchBar.SearchButtonPressed += (_, _) => submissions++;
				replacement.SearchButtonPressed += (_, _) => submissions++;
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				var handler = new SearchBarHandler(mapper);
				var changedAttachment = false;
				mapper.AppendToMapping(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility), (_, view) =>
				{
					if (changedAttachment || !ReferenceEquals(view, searchBar) || view.Text != query)
						return;

					changedAttachment = true;
					if (replace)
					{
						handler.SetVirtualView(replacement);
						if (swapBack)
						{
							searchBar.Text = "restored";
							handler.SetVirtualView(searchBar);
						}
					}
					else
						((IElementHandler)handler).DisconnectHandler();
				});
				InitializeViewHandler(searchBar, handler);
				try
				{
					var platform = handler.PlatformView;
					platform.Text = query;
					Assert.Equal("virtual", searchBar.Text);

					handler.SubmitQuery(platform, platform.Text);

					Assert.True(changedAttachment);
					Assert.Equal(swapBack ? "restored" : query, searchBar.Text);
					Assert.Equal("replacement", replacement.Text);
					Assert.Equal(0, submissions);
					Assert.Same(swapBack ? searchBar : replace ? replacement : null, ((IElementHandler)handler).VirtualView);

					handler.SetVirtualView(replacement);
					handler.SubmitQuery(handler.PlatformView, "next");
					Assert.Equal("next", replacement.Text);
					Assert.Equal(1, submissions);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task LegacySearchBarRetainsDeleteButtonSettingOnHandlerReuse(bool enabled)
		{
			var legacy = new SearchBarStub { Text = "legacy" };
			await AttachAndRun(legacy, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var platformView = handler.PlatformView;
				var deleteButton = Assert.IsAssignableFrom<Button>(platformView.GetDescendantByName<Button>("DeleteButton"));
				MauiTextBox.SetIsDeleteButtonEnabled(platformView, enabled);

				legacy.Text = "updated";
				handler.UpdateValue(nameof(ISearchBar.Text));
				Assert.False(legacy.IsFocused);
				Assert.Equal(enabled, deleteButton.IsEnabled);

				var replacement = new SearchBarVisibilityStub
				{
					Text = "opt-in",
					ClearButtonVisibility = enabled ? ClearButtonVisibility.Never : ClearButtonVisibility.WhileEditing,
				};
				if (!enabled)
				{
					var editor = Assert.IsAssignableFrom<TextBox>(platformView.GetFirstDescendant<TextBox>());
					Assert.True(editor.Focus(FocusState.Programmatic));
					await AssertEventually(() => legacy.IsFocused);
				}

				handler.SetVirtualView(replacement);
				Assert.Equal(!enabled, deleteButton.IsEnabled);
				handler.SetVirtualView(legacy);
				Assert.Equal(enabled, MauiTextBox.GetIsDeleteButtonEnabled(platformView));
				Assert.Equal(enabled, deleteButton.IsEnabled);
			});
		}

		[Fact]
		public async Task SearchTemplateLayoutCanDisconnectTheHandler()
		{
			await AttachAndRun(new SearchBarVisibilityStub(), async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var replacement = (ControlTemplate)XamlReader.Load(
					"""
					<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
						xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="AutoSuggestBox">
						<TextBox x:Name="TextBox" />
					</ControlTemplate>
					""");

				platform.LayoutUpdated += Disconnect;
				try
				{
					platform.Template = replacement;
					await AssertEventually(() => ((IElementHandler)handler).PlatformView is null);
				}
				finally
				{
					platform.LayoutUpdated -= Disconnect;
				}

				void Disconnect(object sender, object args)
				{
					platform.LayoutUpdated -= Disconnect;
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task LegacySearchBarRetainsStyleValueSourceOnHandlerReuse(bool styleEnabled) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var legacy = new SearchBarStub { Text = "legacy" };
				var handler = new SearchBarHandler();
				InitializeViewHandler(legacy, handler);
				var platform = handler.PlatformView;
				var property = MauiTextBox.IsDeleteButtonEnabledProperty;
				platform.Style = new Microsoft.UI.Xaml.Style(typeof(AutoSuggestBox))
				{
					Setters = { new Setter(property, styleEnabled) }
				};

				try
				{
					await platform.AttachAndRun(async () =>
					{
						await AssertEventually(() => platform.IsLoaded);
						Assert.Equal(styleEnabled, MauiTextBox.GetIsDeleteButtonEnabled(platform));
						handler.SetVirtualView(new SearchBarVisibilityStub { Text = legacy.Text, ClearButtonVisibility = ClearButtonVisibility.Never });
						Assert.False(MauiTextBox.GetIsDeleteButtonEnabled(platform));
						handler.SetVirtualView(legacy);
						Assert.Equal(DependencyProperty.UnsetValue, platform.ReadLocalValue(property));
						Assert.Equal(styleEnabled, MauiTextBox.GetIsDeleteButtonEnabled(platform));
					}, MauiContext);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LegacySearchBarRetainsDeleteButtonBindingOnHandlerReuse(bool initiallyEnabled)
		{
			var legacy = new SearchBarStub { Text = "legacy" };
			await AttachAndRun(legacy, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var platformView = handler.PlatformView;
				var property = MauiTextBox.IsDeleteButtonEnabledProperty;
				var source = new Button { IsEnabled = initiallyEnabled };
				platformView.SetBinding(property, new Microsoft.UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new PropertyPath(nameof(Button.IsEnabled)),
					Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay,
				});
				await AssertEventually(() => MauiTextBox.GetIsDeleteButtonEnabled(platformView) == initiallyEnabled);
				Assert.NotNull(platformView.GetBindingExpression(property));

				handler.SetVirtualView(new SearchBarVisibilityStub { Text = "opt-in", ClearButtonVisibility = ClearButtonVisibility.Never });
				Assert.False(MauiTextBox.GetIsDeleteButtonEnabled(platformView));
				Assert.NotSame(source, platformView.GetBindingExpression(property)?.ParentBinding.Source);
				source.IsEnabled = true;
				Assert.False(MauiTextBox.GetIsDeleteButtonEnabled(platformView));
				handler.SetVirtualView(legacy);

				Assert.NotNull(platformView.GetBindingExpression(property));
				await AssertEventually(() => MauiTextBox.GetIsDeleteButtonEnabled(platformView));
				source.IsEnabled = false;
				await AssertEventually(() => !MauiTextBox.GetIsDeleteButtonEnabled(platformView));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SearchBarKeepsReplacementDeleteButtonBinding(bool disconnect)
		{
			var searchBar = new Controls.SearchBar { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var property = MauiTextBox.IsDeleteButtonEnabledProperty;
				var original = new Button { IsEnabled = true };
				var replacement = new Button { IsEnabled = false };
				platform.SetBinding(property, CreateBinding(original));
				await AssertEventually(() => MauiTextBox.GetIsDeleteButtonEnabled(platform));

				searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
				Assert.NotSame(original, platform.GetBindingExpression(property)?.ParentBinding.Source);
				Assert.False(MauiTextBox.GetIsDeleteButtonEnabled(platform));

				platform.SetBinding(property, CreateBinding(replacement));
				Assert.NotNull(platform.GetBindingExpression(property));
				if (disconnect)
					((IElementHandler)handler).DisconnectHandler();
				else
					searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;

				Assert.False(MauiTextBox.GetIsDeleteButtonEnabled(platform));
				replacement.IsEnabled = true;
				await AssertEventually(() => MauiTextBox.GetIsDeleteButtonEnabled(platform));
			});

			static Microsoft.UI.Xaml.Data.Binding CreateBinding(Button source) => new()
			{
				Source = source,
				Path = new PropertyPath(nameof(Button.IsEnabled)),
				Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay,
			};
		}

		[Fact]
		public async Task RestoringDeleteButtonCanConnectAnotherSearchBar()
		{
			var searchBar = new Controls.SearchBar { ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
			await AttachAndRun(searchBar, async handler =>
			{
				var outgoing = handler.PlatformView;
				await AssertEventually(() => outgoing.IsLoaded);
				var property = MauiTextBox.IsDeleteButtonEnabledProperty;
				MauiTextBox.SetIsDeleteButtonEnabled(outgoing, true);
				searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
				Assert.False(MauiTextBox.GetIsDeleteButtonEnabled(outgoing));

				var replacement = new Controls.SearchBar { Text = "replacement" };
				var token = outgoing.RegisterPropertyChangedCallback(property, (_, _) => handler.SetVirtualView(replacement));
				try
				{
					((IElementHandler)handler).DisconnectHandler();
					var current = handler.PlatformView;
					Assert.NotSame(outgoing, current);
					Assert.Same(replacement, handler.VirtualView);
					Assert.Same(handler, replacement.Handler);
					Assert.Null(searchBar.Handler);
					var parent = Assert.IsAssignableFrom<Panel>(outgoing.Parent);
					var focusTarget = new Button();
					parent.Children.Add(focusTarget);
					parent.Children.Add(current);
					try
					{
						Assert.True(focusTarget.Focus(FocusState.Programmatic));
						await AssertEventually(() => current.IsLoaded && !MauiTextBox.GetIsDeleteButtonEnabled(current));
					}
					finally
					{
						parent.Children.Remove(current);
						parent.Children.Remove(focusTarget);
					}
				}
				finally
				{
					outgoing.UnregisterPropertyChangedCallback(property, token);
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task LegacySearchBarRetainsNativeDeleteButtonStyleOnHandlerReuse()
		{
			var legacy = new SearchBarStub { Text = "legacy" };
			await AttachAndRun(legacy, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var editor = Assert.IsAssignableFrom<TextBox>(handler.PlatformView.GetFirstDescendant<TextBox>());
				// The stock TextBox template controls DeleteButton visibility through its own visual states.
				editor.Template = (ControlTemplate)XamlReader.Load(
					"""
					<ControlTemplate
						xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
						xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
						TargetType="TextBox">
						<Grid>
							<ScrollViewer x:Name="ContentElement" />
							<Button x:Name="DeleteButton" />
						</Grid>
					</ControlTemplate>
					""");
				editor.ApplyTemplate();
				var button = Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
				var property = Control.IsEnabledProperty;
				var visibilityProperty = UIElement.VisibilityProperty;
				button.Style = new Microsoft.UI.Xaml.Style(typeof(Button))
				{
					Setters = { new Setter(property, false), new Setter(visibilityProperty, NativeVisibility.Visible) }
				};
				Assert.False(button.IsEnabled);
				Assert.Equal(DependencyProperty.UnsetValue, button.ReadLocalValue(property));
				Assert.Equal(DependencyProperty.UnsetValue, button.ReadLocalValue(visibilityProperty));
				Assert.Equal(NativeVisibility.Visible, button.Visibility);

				handler.SetVirtualView(new SearchBarVisibilityStub { Text = legacy.Text, ClearButtonVisibility = ClearButtonVisibility.Never });
				Assert.Same(button, editor.GetDescendantByName<Button>("DeleteButton"));
				Assert.False(Assert.IsType<bool>(button.ReadLocalValue(property)));
				Assert.Equal(NativeVisibility.Collapsed, button.Visibility);
				handler.SetVirtualView(legacy);

				Assert.Same(button, editor.GetDescendantByName<Button>("DeleteButton"));
				Assert.Equal(DependencyProperty.UnsetValue, button.ReadLocalValue(property));
				Assert.False(button.IsEnabled);
				Assert.Equal(DependencyProperty.UnsetValue, button.ReadLocalValue(visibilityProperty));
				Assert.Equal(NativeVisibility.Visible, button.Visibility);
			});
		}

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		[InlineData(true, false)]
		public async Task ClearingDeleteButtonBindingRestoresLatestBinding(bool disconnect, bool installReplacement)
		{
			var searchBar = new Controls.SearchBar { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var property = MauiTextBox.IsDeleteButtonEnabledProperty;
				var original = new Button { IsEnabled = false };
				var replacement = new Button { IsEnabled = false };
				platform.SetBinding(property, CreateBinding(original));
				await AssertEventually(() => !MauiTextBox.GetIsDeleteButtonEnabled(platform));

				bool installed = false;
				var token = platform.RegisterPropertyChangedCallback(property, (_, _) =>
				{
					if (installed || !MauiTextBox.GetIsDeleteButtonEnabled(platform))
						return;

					installed = true;
					if (installReplacement)
						platform.SetBinding(property, CreateBinding(replacement));
					else
						handler.UpdateValue(nameof(Controls.SearchBar.ClearButtonVisibility));
				});
				try
				{
					searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
					Assert.True(installed);
					Assert.NotSame(original, platform.GetBindingExpression(property)?.ParentBinding.Source);
					Assert.NotSame(replacement, platform.GetBindingExpression(property)?.ParentBinding.Source);
					Assert.False(MauiTextBox.GetIsDeleteButtonEnabled(platform));

					if (disconnect)
						((IElementHandler)handler).DisconnectHandler();
					else
						searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;

					var restored = installReplacement ? replacement : original;
					Assert.Same(restored, platform.GetBindingExpression(property)?.ParentBinding.Source);
					restored.IsEnabled = true;
					await AssertEventually(() => MauiTextBox.GetIsDeleteButtonEnabled(platform));
				}
				finally
				{
					platform.UnregisterPropertyChangedCallback(property, token);
				}
			});

			static Binding CreateBinding(Button source) => new()
			{
				Source = source,
				Path = new PropertyPath(nameof(Button.IsEnabled)),
				Mode = BindingMode.OneWay,
			};
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ClearingDeleteButtonBindingUsesLatestVisibility(bool replace, bool replacementAlreadyFocused)
		{
			var searchBar = new Controls.SearchBar { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
			var replacement = new Controls.SearchBar { Text = searchBar.Text, ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
				var button = ApplyDeleteButtonTestTemplate(editor);
				Assert.Equal(NativeVisibility.Visible, button.Visibility);
				Assert.True(editor.Focus(FocusState.Programmatic));
				await AssertEventually(() => searchBar.IsFocused);
				((IView)replacement).IsFocused = replacementAlreadyFocused;
				var property = MauiTextBox.IsDeleteButtonEnabledProperty;
				var source = new Button { IsEnabled = false };
				platform.SetBinding(property, new Microsoft.UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new PropertyPath(nameof(Button.IsEnabled)),
					Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay,
				});
				await AssertEventually(() => !MauiTextBox.GetIsDeleteButtonEnabled(platform) && button.Visibility == NativeVisibility.Collapsed);
				Assert.NotNull(platform.GetBindingExpression(property));

				bool reentered = false;
				var token = platform.RegisterPropertyChangedCallback(property, (_, _) =>
				{
					if (reentered || !MauiTextBox.GetIsDeleteButtonEnabled(platform))
						return;
					reentered = true;
					if (replace)
						handler.SetVirtualView(replacement);
					else
						searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
				});
				try
				{
					searchBar.ClearButtonVisibility = replace ? ClearButtonVisibility.Never : ClearButtonVisibility.WhileEditing;

					Assert.True(reentered);
					var current = replace ? replacement : searchBar;
					Assert.Same(current, handler.VirtualView);
					Assert.Equal(replace, MauiTextBox.GetIsDeleteButtonEnabled(platform));
					Assert.Equal(replace, button.IsEnabled);
					Assert.Equal(replace ? NativeVisibility.Visible : NativeVisibility.Collapsed, button.Visibility);

					current.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
					Assert.NotNull(platform.GetBindingExpression(property));
					await AssertEventually(() => !MauiTextBox.GetIsDeleteButtonEnabled(platform));
				}
				finally
				{
					platform.UnregisterPropertyChangedCallback(property, token);
				}
			});
		}

		[Fact]
		public async Task LegacySearchBarRetainsNativeDeleteButtonBindingOnHandlerReuse()
		{
			var legacy = new SearchBarStub { Text = "legacy" };
			await AttachAndRun(legacy, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var button = Assert.IsAssignableFrom<Button>(handler.PlatformView.GetDescendantByName<Button>("DeleteButton"));
				var property = Control.IsEnabledProperty;
				var source = new Button { IsEnabled = true };
				button.SetBinding(property, new Microsoft.UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new PropertyPath(nameof(Button.IsEnabled)),
					Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay,
				});
				await AssertEventually(() => button.IsEnabled);
				Assert.NotNull(button.GetBindingExpression(property));

				handler.SetVirtualView(new SearchBarVisibilityStub { Text = "opt-in", ClearButtonVisibility = ClearButtonVisibility.Never });
				Assert.False(button.IsEnabled);
				handler.SetVirtualView(legacy);
				Assert.NotNull(button.GetBindingExpression(property));
				await AssertEventually(() => button.IsEnabled);

				source.IsEnabled = false;
				await AssertEventually(() => !button.IsEnabled);
				source.IsEnabled = true;
				await AssertEventually(() => button.IsEnabled);
			});
		}

		[Fact]
		public async Task ReenablingDeleteButtonRestoresCustomColumnWidth()
		{
			var searchBar = new SearchBarStub { Text = "search" };
			await AttachAndRun(searchBar, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var platformView = handler.PlatformView;
				var deleteButton = Assert.IsAssignableFrom<Button>(platformView.GetDescendantByName<Button>("DeleteButton"));
				var column = Assert.IsAssignableFrom<Grid>(deleteButton.Parent).ColumnDefinitions[Grid.GetColumn(deleteButton)];
				var customWidth = new Microsoft.UI.Xaml.GridLength(32);
				column.Width = customWidth;

				MauiTextBox.SetIsDeleteButtonEnabled(platformView, false);
				MauiTextBox.InvalidateAttachedProperties(platformView);
				Assert.Equal(0d, column.Width.Value);
				MauiTextBox.SetIsDeleteButtonEnabled(platformView, true);
				Assert.Equal(customWidth, column.Width);
			});
		}

		[Fact]
		public async Task ReplacingSearchBarFromWidthCallbackPreservesRestoredDeleteButton()
		{
			var searchBar = new Controls.SearchBar { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
			var replacement = new Controls.SearchBar { Text = "replacement", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
				Assert.True(editor.Focus(FocusState.Programmatic));
				var button = Assert.IsAssignableFrom<Button>(platform.GetDescendantByName<Button>("DeleteButton"));
				await AssertEventually(() => searchBar.IsFocused && button.IsEnabled && button.Visibility == NativeVisibility.Visible);
				var column = Assert.IsAssignableFrom<Grid>(button.Parent).ColumnDefinitions[Grid.GetColumn(button)];
				var customWidth = new Microsoft.UI.Xaml.GridLength(32);
				column.Width = customWidth;

				bool replaced = false;
				var token = column.RegisterPropertyChangedCallback(ColumnDefinition.WidthProperty, (_, _) =>
				{
					if (!replaced && column.Width.Value == 0)
					{
						replaced = true;
						handler.SetVirtualView(replacement);
					}
				});
				try
				{
					searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;

					Assert.True(replaced);
					Assert.Same(replacement, handler.VirtualView);
					Assert.Equal(customWidth, column.Width);
					Assert.True(MauiTextBox.GetIsDeleteButtonEnabled(platform));
					Assert.True(button.IsEnabled);
					Assert.Equal(NativeVisibility.Visible, button.Visibility);
				}
				finally
				{
					column.UnregisterPropertyChangedCallback(ColumnDefinition.WidthProperty, token);
				}
			});
		}

		[Fact]
		public Task ReentrantReplacementRestoresDeleteButtonBeforeAppMapping() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var original = new Controls.SearchBar { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
				var replacement = new Controls.SearchBar { Text = "replacement", ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				var handler = new SearchBarHandler(mapper);
				bool? enabledBeforeAppMapping = null;
				mapper.AppendToMapping(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility), (_, view) =>
				{
					if (!ReferenceEquals(view, replacement) || !MauiTextBox.GetIsDeleteButtonEnabled(handler.PlatformView))
						return;

					var button = Assert.IsAssignableFrom<Button>(handler.PlatformView.GetDescendantByName<Button>("DeleteButton"));
					enabledBeforeAppMapping ??= button.IsEnabled;
					button.IsEnabled = false;
				});

				InitializeViewHandler(original, handler);
				var platform = handler.PlatformView;
				try
				{
					await platform.AttachAndRun(async () =>
					{
						await AssertEventually(() => platform.IsLoaded);
						var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
						Assert.True(editor.Focus(FocusState.Programmatic));
						var button = Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
						await AssertEventually(() => original.IsFocused && button.IsEnabled && button.Visibility == NativeVisibility.Visible);
						button.IsEnabled = true;
						button.Visibility = NativeVisibility.Visible;

						bool replaced = false;
						var property = UIElement.VisibilityProperty;
						var token = button.RegisterPropertyChangedCallback(property, (_, _) =>
						{
							if (replaced || button.Visibility != NativeVisibility.Collapsed)
								return;
							replaced = true;
							handler.SetVirtualView(replacement);
						});
						try
						{
							original.ClearButtonVisibility = ClearButtonVisibility.Never;

							Assert.True(replaced);
							Assert.Same(replacement, handler.VirtualView);
							Assert.Equal(true, enabledBeforeAppMapping);
							Assert.True(MauiTextBox.GetIsDeleteButtonEnabled(platform));
							Assert.False(button.IsEnabled);
						}
						finally
						{
							button.UnregisterPropertyChangedCallback(property, token);
						}
					}, MauiContext);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task EqualVisibilityReplacementFinishesNativeUpdateBeforeAppMapping() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var original = new Controls.SearchBar { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
				var replacement = new Controls.SearchBar { Text = original.Text, ClearButtonVisibility = ClearButtonVisibility.Never };
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				var handler = new SearchBarHandler(mapper);
				bool? enabledBeforeAppMapping = null;
				mapper.AppendToMapping(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility), (_, view) =>
				{
					if (!ReferenceEquals(view, replacement))
						return;

					var button = Assert.IsAssignableFrom<Button>(handler.PlatformView.GetDescendantByName<Button>("DeleteButton"));
					enabledBeforeAppMapping ??= button.IsEnabled;
					button.IsEnabled = true;
					button.Visibility = NativeVisibility.Visible;
				});

				InitializeViewHandler(original, handler);
				var platform = handler.PlatformView;
				try
				{
					await platform.AttachAndRun(async () =>
					{
						await AssertEventually(() => platform.IsLoaded);
						var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
						Assert.True(editor.Focus(FocusState.Programmatic));
						var button = Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
						await AssertEventually(() => original.IsFocused && button.IsEnabled && button.Visibility == NativeVisibility.Visible);
						((IView)replacement).IsFocused = true;
						var column = Assert.IsAssignableFrom<Grid>(button.Parent).ColumnDefinitions[Grid.GetColumn(button)];
						column.Width = new Microsoft.UI.Xaml.GridLength(32);
						bool replaced = false;
						var property = ColumnDefinition.WidthProperty;
						var token = column.RegisterPropertyChangedCallback(property, (_, _) =>
						{
							if (replaced || column.Width.Value != 0)
								return;

							replaced = true;
							handler.SetVirtualView(replacement);
						});
						try
						{
							original.ClearButtonVisibility = ClearButtonVisibility.Never;

							Assert.True(replaced);
							Assert.Same(replacement, handler.VirtualView);
							Assert.Equal(false, enabledBeforeAppMapping);
							Assert.False(MauiTextBox.GetIsDeleteButtonEnabled(platform));
							Assert.True(button.IsEnabled);
							Assert.Equal(NativeVisibility.Visible, button.Visibility);
						}
						finally
						{
							column.UnregisterPropertyChangedCallback(property, token);
						}
					}, MauiContext);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public async Task ReenablingDeleteButtonRestoresColumnWidthBinding()
		{
			var searchBar = new SearchBarStub { Text = "search" };
			await AttachAndRun(searchBar, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var platform = handler.PlatformView;
				var button = Assert.IsAssignableFrom<Button>(platform.GetDescendantByName<Button>("DeleteButton"));
				var column = Assert.IsAssignableFrom<Grid>(button.Parent).ColumnDefinitions[Grid.GetColumn(button)];
				var source = new ColumnDefinition { Width = new Microsoft.UI.Xaml.GridLength(32) };
				BindingOperations.SetBinding(column, ColumnDefinition.WidthProperty, new Microsoft.UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new PropertyPath(nameof(ColumnDefinition.Width)),
				});
				await AssertEventually(() => column.Width.Value == 32);

				MauiTextBox.SetIsDeleteButtonEnabled(platform, false);
				source.Width = new Microsoft.UI.Xaml.GridLength(40);
				Assert.Equal(0d, column.Width.Value);

				MauiTextBox.SetIsDeleteButtonEnabled(platform, true);
				await AssertEventually(() => column.Width.Value == 40);
				source.Width = new Microsoft.UI.Xaml.GridLength(48);
				await AssertEventually(() => column.Width.Value == 48);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SearchBarKeepsReplacementDeleteButtonTemplateBindings(bool disconnect)
		{
			var searchBar = new Controls.SearchBar { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var button = Assert.IsAssignableFrom<Button>(platform.GetDescendantByName<Button>("DeleteButton"));
				var column = Assert.IsAssignableFrom<Grid>(button.Parent).ColumnDefinitions[Grid.GetColumn(button)];
				button.IsEnabled = true;
				button.Visibility = NativeVisibility.Visible;
				column.Width = new Microsoft.UI.Xaml.GridLength(32);

				searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
				Assert.False(button.IsEnabled);
				Assert.Equal(NativeVisibility.Collapsed, button.Visibility);
				Assert.Equal(0d, column.Width.Value);

				var replacement = new Button { IsEnabled = false, Visibility = NativeVisibility.Collapsed };
				var replacementColumn = new ColumnDefinition { Width = new Microsoft.UI.Xaml.GridLength(0) };
				button.SetBinding(Control.IsEnabledProperty, new Microsoft.UI.Xaml.Data.Binding
				{
					Source = replacement,
					Path = new PropertyPath(nameof(Button.IsEnabled)),
					Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay,
				});
				button.SetBinding(UIElement.VisibilityProperty, new Microsoft.UI.Xaml.Data.Binding
				{
					Source = replacement,
					Path = new PropertyPath(nameof(Button.Visibility)),
					Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay,
				});
				BindingOperations.SetBinding(column, ColumnDefinition.WidthProperty, new Microsoft.UI.Xaml.Data.Binding
				{
					Source = replacementColumn,
					Path = new PropertyPath(nameof(ColumnDefinition.Width)),
					Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay,
				});

				if (disconnect)
					((IElementHandler)handler).DisconnectHandler();
				else
					searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
				Assert.False(button.IsEnabled);
				Assert.Equal(NativeVisibility.Collapsed, button.Visibility);
				Assert.Equal(0d, column.Width.Value);

				replacement.IsEnabled = true;
				replacement.Visibility = NativeVisibility.Visible;
				replacementColumn.Width = new Microsoft.UI.Xaml.GridLength(48);
				await AssertEventually(() => button.IsEnabled && button.Visibility == NativeVisibility.Visible && column.Width.Value == 48);
			});
		}

		[Fact]
		public async Task ReplacingSuppressedDeleteButtonBindingsReleasesTheirSources()
		{
			var searchBar = new Controls.SearchBar { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var button = Assert.IsAssignableFrom<Button>(platform.GetDescendantByName<Button>("DeleteButton"));
				var column = Assert.IsAssignableFrom<Grid>(button.Parent).ColumnDefinitions[Grid.GetColumn(button)];
				var (attachedSource, buttonSource, columnSource) = BindOriginalSources(platform, button, column);
				await AssertEventually(() => MauiTextBox.GetIsDeleteButtonEnabled(platform) &&
					button.IsEnabled && button.Visibility == NativeVisibility.Visible && column.Width.Value == 32);

				searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
				await AssertEventually(() => !MauiTextBox.GetIsDeleteButtonEnabled(platform) &&
					!button.IsEnabled && button.Visibility == NativeVisibility.Collapsed && column.Width.Value == 0);
				await AssertionExtensions.Collect();
				Assert.True(attachedSource.IsAlive);
				Assert.True(buttonSource.IsAlive);
				Assert.True(columnSource.IsAlive);

				var replacementButton = new Button { IsEnabled = false, Visibility = NativeVisibility.Collapsed };
				var replacementColumn = new ColumnDefinition { Width = new NativeGridLength(0) };
				Bind(platform, MauiTextBox.IsDeleteButtonEnabledProperty, replacementButton, nameof(Button.IsEnabled));
				Bind(button, Control.IsEnabledProperty, replacementButton, nameof(Button.IsEnabled));
				Bind(button, UIElement.VisibilityProperty, replacementButton, nameof(Button.Visibility));
				Bind(column, ColumnDefinition.WidthProperty, replacementColumn, nameof(ColumnDefinition.Width));

				Assert.Same(replacementButton, platform.GetBindingExpression(MauiTextBox.IsDeleteButtonEnabledProperty)?.ParentBinding.Source);
				Assert.Same(replacementButton, button.GetBindingExpression(Control.IsEnabledProperty)?.ParentBinding.Source);
				Assert.Same(replacementButton, button.GetBindingExpression(UIElement.VisibilityProperty)?.ParentBinding.Source);
				Assert.Same(replacementColumn, Assert.IsAssignableFrom<BindingExpression>(column.ReadLocalValue(ColumnDefinition.WidthProperty)).ParentBinding.Source);

				await AssertionExtensions.WaitForGC(attachedSource, buttonSource, columnSource);
				Assert.Equal(ClearButtonVisibility.Never, searchBar.ClearButtonVisibility);
				Assert.Same(searchBar, handler.VirtualView);
				replacementColumn.Width = new NativeGridLength(48);
				await AssertEventually(() => column.Width.Value == 48);
				replacementButton.Visibility = NativeVisibility.Visible;
				await AssertEventually(() => button.Visibility == NativeVisibility.Visible);
				replacementButton.IsEnabled = true;
				await AssertEventually(() => MauiTextBox.GetIsDeleteButtonEnabled(platform) && button.IsEnabled);
				GC.KeepAlive(platform);
				GC.KeepAlive(button);
				GC.KeepAlive(column);
			});

			[MethodImpl(MethodImplOptions.NoInlining)]
			static (WeakReference, WeakReference, WeakReference) BindOriginalSources(AutoSuggestBox platform,
				Button button, ColumnDefinition column)
			{
				var attachedSource = new Button { DataContext = new object() };
				var buttonSource = new Button { DataContext = new object() };
				var columnSource = new Button { Tag = new NativeGridLength(32), DataContext = new object() };
				Bind(platform, MauiTextBox.IsDeleteButtonEnabledProperty, attachedSource, nameof(Button.IsEnabled));
				Bind(button, Control.IsEnabledProperty, buttonSource, nameof(Button.IsEnabled));
				Bind(button, UIElement.VisibilityProperty, buttonSource, nameof(Button.Visibility));
				Bind(column, ColumnDefinition.WidthProperty, columnSource, nameof(Button.Tag));
				return (new(attachedSource.DataContext), new(buttonSource.DataContext), new(columnSource.DataContext));
			}

			static void Bind(DependencyObject target, DependencyProperty property, object source, string path) =>
				BindingOperations.SetBinding(target, property, new Binding { Source = source, Path = new PropertyPath(path), Mode = BindingMode.OneWay });
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ClearingNativeDeleteButtonBindingsPreservesCallbackValues(bool useBindings, bool disconnect)
		{
			var searchBar = new Controls.SearchBar { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
				editor.Template = (ControlTemplate)XamlReader.Load(
					"""
					<ControlTemplate
						xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
						xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
						TargetType="TextBox">
						<Grid>
							<Grid.ColumnDefinitions>
								<ColumnDefinition Width="*" />
								<ColumnDefinition />
							</Grid.ColumnDefinitions>
							<ScrollViewer x:Name="ContentElement" />
							<Button x:Name="DeleteButton" Grid.Column="1" />
						</Grid>
					</ControlTemplate>
					""");
				editor.ApplyTemplate();
				var button = Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
				var column = Assert.IsAssignableFrom<Grid>(button.Parent).ColumnDefinitions[Grid.GetColumn(button)];
				var enabledProperty = Control.IsEnabledProperty;
				var visibilityProperty = UIElement.VisibilityProperty;
				var widthProperty = ColumnDefinition.WidthProperty;
				var unboundWidth = column.Width;
				var originalButton = new Button { IsEnabled = false, Visibility = NativeVisibility.Collapsed };
				var replacementButton = new Button { IsEnabled = false, Visibility = NativeVisibility.Collapsed };
				var originalColumn = new ColumnDefinition { Width = new NativeGridLength(32) };
				var replacementColumn = new ColumnDefinition { Width = new NativeGridLength(48) };

				button.SetBinding(enabledProperty, CreateBinding(originalButton, nameof(Button.IsEnabled)));
				button.SetBinding(visibilityProperty, CreateBinding(originalButton, nameof(Button.Visibility)));
				BindingOperations.SetBinding(column, widthProperty, CreateBinding(originalColumn, nameof(ColumnDefinition.Width)));
				await AssertEventually(() => !button.IsEnabled && button.Visibility == NativeVisibility.Collapsed && column.Width.Value == 32);

				// Replacement writes must differ from the effective defaults exposed by ClearValue.
				bool enabledReplaced = false, visibilityReplaced = false, widthReplaced = false;
				var enabledToken = button.RegisterPropertyChangedCallback(enabledProperty, (_, _) =>
				{
					if (enabledReplaced || !button.IsEnabled)
						return;
					enabledReplaced = true;
					if (useBindings)
						button.SetBinding(enabledProperty, CreateBinding(replacementButton, nameof(Button.IsEnabled)));
					else
						button.IsEnabled = false;
				});
				var visibilityToken = button.RegisterPropertyChangedCallback(visibilityProperty, (_, _) =>
				{
					if (visibilityReplaced || button.Visibility != NativeVisibility.Visible)
						return;
					visibilityReplaced = true;
					if (useBindings)
						button.SetBinding(visibilityProperty, CreateBinding(replacementButton, nameof(Button.Visibility)));
					else
						button.Visibility = NativeVisibility.Collapsed;
				});
				var widthToken = column.RegisterPropertyChangedCallback(widthProperty, (_, _) =>
				{
					if (widthReplaced || !column.Width.Equals(unboundWidth))
						return;
					widthReplaced = true;
					if (useBindings)
						BindingOperations.SetBinding(column, widthProperty, CreateBinding(replacementColumn, nameof(ColumnDefinition.Width)));
					else
						column.Width = replacementColumn.Width;
				});
				try
				{
					searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
					Assert.True(enabledReplaced);
					Assert.True(visibilityReplaced);
					Assert.True(widthReplaced);
					Assert.False(button.IsEnabled);
					Assert.Equal(NativeVisibility.Collapsed, button.Visibility);
					Assert.Equal(0d, column.Width.Value);
					if (useBindings)
					{
						Assert.NotSame(originalButton, button.GetBindingExpression(enabledProperty)?.ParentBinding.Source);
						Assert.NotSame(originalButton, button.GetBindingExpression(visibilityProperty)?.ParentBinding.Source);
						Assert.NotSame(replacementButton, button.GetBindingExpression(enabledProperty)?.ParentBinding.Source);
						Assert.NotSame(replacementButton, button.GetBindingExpression(visibilityProperty)?.ParentBinding.Source);
					}
					else
					{
						Assert.Null(button.GetBindingExpression(enabledProperty));
						Assert.Null(button.GetBindingExpression(visibilityProperty));
						Assert.False(Assert.IsType<bool>(button.ReadLocalValue(enabledProperty)));
						originalButton.IsEnabled = true;
						originalButton.Visibility = NativeVisibility.Visible;
						handler.UpdateValue(nameof(Controls.SearchBar.ClearButtonVisibility));
						Assert.Null(button.GetBindingExpression(enabledProperty));
						Assert.Null(button.GetBindingExpression(visibilityProperty));
					}

					if (disconnect)
						((IElementHandler)handler).DisconnectHandler();
					else
						searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;

					if (useBindings)
					{
						Assert.Same(replacementButton, button.GetBindingExpression(enabledProperty)?.ParentBinding.Source);
						Assert.Same(replacementButton, button.GetBindingExpression(visibilityProperty)?.ParentBinding.Source);
						Assert.Same(replacementColumn, Assert.IsAssignableFrom<BindingExpression>(column.ReadLocalValue(widthProperty)).ParentBinding.Source);
						await AssertEventually(() => column.Width.Value == 48);
						replacementButton.IsEnabled = true;
						replacementButton.Visibility = NativeVisibility.Visible;
						replacementColumn.Width = new NativeGridLength(64);
						await AssertEventually(() => button.IsEnabled && button.Visibility == NativeVisibility.Visible && column.Width.Value == 64);
					}
					else
					{
						Assert.Null(button.GetBindingExpression(enabledProperty));
						Assert.False(Assert.IsType<bool>(button.ReadLocalValue(enabledProperty)));
						Assert.Null(button.GetBindingExpression(visibilityProperty));
						Assert.NotEqual(DependencyProperty.UnsetValue, button.ReadLocalValue(visibilityProperty));
						Assert.Equal(NativeVisibility.Collapsed, button.Visibility);
						Assert.Equal(replacementColumn.Width, Assert.IsType<NativeGridLength>(column.ReadLocalValue(widthProperty)));
					}
				}
				finally
				{
					button.UnregisterPropertyChangedCallback(enabledProperty, enabledToken);
					button.UnregisterPropertyChangedCallback(visibilityProperty, visibilityToken);
					column.UnregisterPropertyChangedCallback(widthProperty, widthToken);
				}
			});

			static Binding CreateBinding(object source, string path) => new()
			{
				Source = source,
				Path = new PropertyPath(path),
				Mode = BindingMode.OneWay,
			};
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReenteringSuppressionKeepsOriginalDeleteButtonBinding(bool disconnect)
		{
			var searchBar = new Controls.SearchBar { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
				editor.Template = (ControlTemplate)XamlReader.Load(
					"""
					<ControlTemplate
						xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
						xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
						TargetType="TextBox">
						<Grid>
							<ScrollViewer x:Name="ContentElement" />
							<Button x:Name="DeleteButton" />
						</Grid>
					</ControlTemplate>
					""");
				editor.ApplyTemplate();
				var button = Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
				Assert.True(button.IsEnabled);

				var source = new Button { IsEnabled = false };
				var property = Control.IsEnabledProperty;
				button.SetBinding(property, new Binding
				{
					Source = source,
					Path = new PropertyPath(nameof(Button.IsEnabled)),
					Mode = BindingMode.OneWay,
				});
				await AssertEventually(() => !button.IsEnabled);

				bool reentered = false;
				var token = button.RegisterPropertyChangedCallback(property, (_, _) =>
				{
					if (reentered || !button.IsEnabled)
						return;
					reentered = true;
					handler.UpdateValue(nameof(Controls.SearchBar.ClearButtonVisibility));
				});
				try
				{
					searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
					Assert.True(reentered);
					Assert.False(button.IsEnabled);
					Assert.Equal(NativeVisibility.Collapsed, button.Visibility);
					var suppressionBinding = button.GetBindingExpression(property)?.ParentBinding;
					Assert.Same(source, MauiTextBox.GetSuppressedBinding(suppressionBinding)?.Source);

					if (disconnect)
						((IElementHandler)handler).DisconnectHandler();
					else
						searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;

					Assert.Same(source, button.GetBindingExpression(property)?.ParentBinding.Source);
					Assert.False(button.IsEnabled);
					source.IsEnabled = true;
					await AssertEventually(() => button.IsEnabled);
				}
				finally
				{
					button.UnregisterPropertyChangedCallback(property, token);
				}
			});
		}

		[Fact]
		public async Task ReenablingDeleteButtonKeepsReplacementTemplateValues()
		{
			var searchBar = new SearchBarStub { Text = "search" };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var button = Assert.IsAssignableFrom<Button>(platform.GetDescendantByName<Button>("DeleteButton"));
				var column = Assert.IsAssignableFrom<Grid>(button.Parent).ColumnDefinitions[Grid.GetColumn(button)];
				column.Width = new Microsoft.UI.Xaml.GridLength(32);

				MauiTextBox.SetIsDeleteButtonEnabled(platform, false);
				Assert.Equal(0d, column.Width.Value);
				column.Width = new Microsoft.UI.Xaml.GridLength(48);

				MauiTextBox.SetIsDeleteButtonEnabled(platform, true);
				Assert.Equal(48d, column.Width.Value);
			});
		}

		[Fact]
		public async Task RestoringDeleteButtonCanReenterSuppressionWithoutLosingOriginalVisibility()
		{
			var searchBar = new Controls.SearchBar { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
				Assert.True(editor.Focus(FocusState.Programmatic));
				var button = Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
				await AssertEventually(() => searchBar.IsFocused && button.IsEnabled && button.Visibility == NativeVisibility.Visible);
				button.IsEnabled = true;
				button.Visibility = NativeVisibility.Visible;
				var originalVisibility = button.ReadLocalValue(UIElement.VisibilityProperty);
				searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
				Assert.False(button.IsEnabled);
				Assert.Equal(NativeVisibility.Collapsed, button.Visibility);

				bool reentered = false;
				var property = Control.IsEnabledProperty;
				var token = button.RegisterPropertyChangedCallback(property, (_, _) =>
				{
					if (reentered || !button.IsEnabled)
						return;
					reentered = true;
					searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
				});
				try
				{
					searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;

					Assert.True(reentered);
					Assert.False(button.IsEnabled);
					Assert.Equal(NativeVisibility.Collapsed, button.Visibility);

					searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
					Assert.True(button.IsEnabled);
					Assert.Equal(NativeVisibility.Visible, button.Visibility);
					Assert.Equal(originalVisibility, button.ReadLocalValue(UIElement.VisibilityProperty));
				}
				finally
				{
					button.UnregisterPropertyChangedCallback(property, token);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ReplacingLoadedEditorTemplateKeepsDeleteButtonSuppressed(bool alreadyLoadedFactoryView, bool initiallyDisabled)
		{
			var searchBar = new SearchBarVisibilityStub { Text = "search", ClearButtonVisibility = ClearButtonVisibility.Never };
			if (!alreadyLoadedFactoryView)
			{
				await AttachAndRun(searchBar, handler => VerifyReplacement(handler.PlatformView));
				return;
			}

			await InvokeOnMainThreadAsync(async () =>
			{
				var platform = new AutoSuggestBox { Text = searchBar.Text };
				if (initiallyDisabled)
					MauiTextBox.SetIsDeleteButtonEnabled(platform, false);

				await platform.AttachAndRun(async () =>
				{
					await AssertEventually(() => platform.IsLoaded);
					if (initiallyDisabled)
					{
						var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
						var button = ReplaceEditorTemplate(editor);
						Assert.True(button.IsEnabled);
						Assert.Equal(NativeVisibility.Visible, button.Visibility);
						Assert.False(MauiTextBox.GetIsDeleteButtonEnabled(platform));
					}

					var handler = new SearchBarHandler();
					var previousFactory = SearchBarHandler.PlatformViewFactory;
					try
					{
						SearchBarHandler.PlatformViewFactory = _ => platform;
						InitializeViewHandler(searchBar, handler);
					}
					finally
					{
						SearchBarHandler.PlatformViewFactory = previousFactory;
					}

					try
					{
						Assert.Same(platform, handler.PlatformView);
						await VerifyReplacement(platform);
					}
					finally
					{
						((IElementHandler)handler).DisconnectHandler();
					}
				}, MauiContext);
			});

			async Task VerifyReplacement(AutoSuggestBox platform)
			{
				await AssertEventually(() => platform.IsLoaded);
				var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
				var original = Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
				Assert.False(original.IsEnabled);
				Assert.Equal(NativeVisibility.Collapsed, original.Visibility);

				var current = ReplaceEditorTemplate(editor);
				Assert.NotSame(original, current);
				var column = Assert.IsAssignableFrom<Grid>(current.Parent).ColumnDefinitions[1];
				await AssertEventually(() => !current.IsEnabled &&
					current.Visibility == NativeVisibility.Collapsed &&
					column.Width.Value == 0);
				Assert.Equal("search", searchBar.Text);
				if (!alreadyLoadedFactoryView)
					Assert.False(searchBar.IsFocused);
			}

			static Button ReplaceEditorTemplate(TextBox editor)
			{
				editor.Template = (ControlTemplate)XamlReader.Load(
					"""
					<ControlTemplate
						xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
						xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
						TargetType="TextBox">
						<Grid>
							<Grid.ColumnDefinitions>
								<ColumnDefinition Width="*" />
								<ColumnDefinition Width="32" />
							</Grid.ColumnDefinitions>
							<Border Grid.ColumnSpan="2" />
							<ScrollViewer x:Name="ContentElement" />
							<Button x:Name="DeleteButton" Grid.Column="1" />
						</Grid>
					</ControlTemplate>
					""");
				editor.ApplyTemplate();
				return Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
			}
		}

		[Fact]
		public async Task SupersededEditorLayoutKeepsLatestDeleteButtonSuppressed()
		{
			var searchBar = new SearchBarVisibilityStub { Text = "search", ClearButtonVisibility = ClearButtonVisibility.Never };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
				var original = Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
				Assert.False(original.IsEnabled);
				var initialReplacement = CreateTemplate("FirstReplacement");
				var latestReplacement = CreateTemplate("LatestReplacement");
				var latestScheduled = false;

				void SupersedeTemplate(object sender, object args)
				{
					if (editor.GetDescendantByName<Grid>("FirstReplacement") is null)
						return;

					editor.LayoutUpdated -= SupersedeTemplate;
					editor.Template = latestReplacement;
					latestScheduled = true;
				}

				editor.LayoutUpdated += SupersedeTemplate;
				try
				{
					editor.Template = initialReplacement;
					await AssertEventually(() => latestScheduled &&
						editor.GetDescendantByName<Grid>("LatestReplacement")
							?.GetDescendantByName<Button>("DeleteButton") is { IsEnabled: false, Visibility: NativeVisibility.Collapsed });
					var latest = Assert.IsAssignableFrom<Grid>(editor.GetDescendantByName<Grid>("LatestReplacement"));
					Assert.Equal(0d, latest.ColumnDefinitions[1].Width.Value);
				}
				finally
				{
					editor.LayoutUpdated -= SupersedeTemplate;
				}
			});

			static ControlTemplate CreateTemplate(string rootName) => (ControlTemplate)XamlReader.Load(
				$$"""
				<ControlTemplate
					xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
					xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
					TargetType="TextBox">
					<Grid x:Name="{{rootName}}">
						<Grid.ColumnDefinitions>
							<ColumnDefinition Width="*" />
							<ColumnDefinition Width="32" />
						</Grid.ColumnDefinitions>
						<ScrollViewer x:Name="ContentElement" />
						<Button x:Name="DeleteButton" Grid.Column="1" />
					</Grid>
				</ControlTemplate>
				""");
		}

		[Fact]
		public async Task SingleColumnEditorTemplateSuppressesDeleteButtonWithoutCollapsingContent()
		{
			var searchBar = new SearchBarVisibilityStub { Text = "search", ClearButtonVisibility = ClearButtonVisibility.Never };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
				editor.Template = (ControlTemplate)XamlReader.Load(
					"""
					<ControlTemplate
						xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
						xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
						TargetType="TextBox">
						<Grid>
							<Grid.ColumnDefinitions>
								<ColumnDefinition Width="*" />
							</Grid.ColumnDefinitions>
							<ScrollViewer x:Name="ContentElement" />
							<Button x:Name="DeleteButton" IsEnabled="True" Content="Clear" />
						</Grid>
					</ControlTemplate>
					""");
				editor.ApplyTemplate();
				var button = Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
				var column = Assert.Single(Assert.IsAssignableFrom<Grid>(button.Parent).ColumnDefinitions);
				await AssertEventually(() => !button.IsEnabled);
				Assert.Equal(NativeVisibility.Collapsed, button.Visibility);
				Assert.True(column.Width.IsStar);

				var legacy = new SearchBarStub { Text = "legacy" };
				handler.SetVirtualView(legacy);
				Assert.True(button.IsEnabled);
				Assert.Equal(NativeVisibility.Visible, button.Visibility);
				Assert.True(column.Width.IsStar);

				var property = Control.IsEnabledProperty;
				var visibilityProperty = UIElement.VisibilityProperty;
				var source = new Button { IsEnabled = true };
				button.SetBinding(property, new Microsoft.UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new PropertyPath(nameof(Button.IsEnabled)),
					Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay,
				});
				Assert.NotNull(button.GetBindingExpression(property));
				button.SetBinding(visibilityProperty, new Microsoft.UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new PropertyPath(nameof(Button.Visibility)),
					Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay,
				});
				Assert.NotNull(button.GetBindingExpression(visibilityProperty));

				handler.SetVirtualView(searchBar);
				Assert.False(button.IsEnabled);
				Assert.NotSame(source, button.GetBindingExpression(property)?.ParentBinding.Source);
				Assert.Equal(NativeVisibility.Collapsed, button.Visibility);
				Assert.NotSame(source, button.GetBindingExpression(visibilityProperty)?.ParentBinding.Source);
				handler.SetVirtualView(legacy);
				Assert.NotNull(button.GetBindingExpression(property));
				Assert.NotNull(button.GetBindingExpression(visibilityProperty));
				await AssertEventually(() => button.IsEnabled && button.Visibility == NativeVisibility.Visible);
				source.IsEnabled = false;
				source.Visibility = NativeVisibility.Collapsed;
				await AssertEventually(() => !button.IsEnabled && button.Visibility == NativeVisibility.Collapsed);
				Assert.True(column.Width.IsStar);
			});
		}

		[Theory]
		[InlineData(1, false)]
		[InlineData(2, false)]
		[InlineData(2, true)]
		public async Task SharedEditorColumnIsNotCollapsedWhenDeleteButtonIsSuppressed(int span, bool wrapEditor)
		{
			var searchBar = new SearchBarVisibilityStub { Text = "search", ClearButtonVisibility = ClearButtonVisibility.Never };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
				var contentMarkup = wrapEditor
					? $"""<Border Grid.ColumnSpan="{span}"><ScrollViewer x:Name="ContentElement" /></Border>"""
					: $"""<ScrollViewer x:Name="ContentElement" Grid.ColumnSpan="{span}" />""";
				editor.Template = (ControlTemplate)XamlReader.Load(
					$"""
					<ControlTemplate
						xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
						xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
						TargetType="TextBox">
						<Grid>
							<Grid.ColumnDefinitions>
								<ColumnDefinition Width="*" />
								<ColumnDefinition Width="32" />
							</Grid.ColumnDefinitions>
							<Border Grid.ColumnSpan="2" />
							{contentMarkup}
							<Button x:Name="DeleteButton" HorizontalAlignment="Right" Content="Clear" />
						</Grid>
					</ControlTemplate>
					""");
				editor.ApplyTemplate();
				var content = Assert.IsAssignableFrom<ScrollViewer>(editor.GetDescendantByName<ScrollViewer>("ContentElement"));
				var gridChild = wrapEditor ? Assert.IsAssignableFrom<Border>(content.Parent) : (FrameworkElement)content;
				var button = Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
				await AssertEventually(() => !button.IsEnabled);
				Assert.Equal(NativeVisibility.Collapsed, button.Visibility);
				var grid = Assert.IsAssignableFrom<Grid>(button.Parent);
				var column = grid.ColumnDefinitions[0];
				Assert.True(column.Width.IsStar);
				Assert.Equal(32d, grid.ColumnDefinitions[1].Width.Value);

				Grid.SetColumn(gridChild, 1);
				MauiTextBox.InvalidateAttachedProperties(platform);
				Assert.Equal(0d, column.Width.Value);

				Grid.SetColumn(gridChild, 0);
				MauiTextBox.InvalidateAttachedProperties(platform);
				Assert.False(button.IsEnabled);
				Assert.True(column.Width.IsStar);

				handler.SetVirtualView(new SearchBarStub { Text = "legacy" });
				Assert.True(button.IsEnabled);
				Assert.Equal(NativeVisibility.Visible, button.Visibility);
				Assert.True(column.Width.IsStar);
			});
		}

		[Fact]
		public async Task MovingSuppressedDeleteButtonRestoresPreviousColumnWidthBinding()
		{
			var searchBar = new Controls.SearchBar { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
				editor.Template = (ControlTemplate)XamlReader.Load(
					"""
					<ControlTemplate
						xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
						xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
						TargetType="TextBox">
						<Grid>
							<Grid.ColumnDefinitions>
								<ColumnDefinition Width="*" />
								<ColumnDefinition Width="32" />
							</Grid.ColumnDefinitions>
							<ScrollViewer x:Name="ContentElement" />
							<Button x:Name="DeleteButton" Grid.Column="1" />
						</Grid>
					</ControlTemplate>
					""");
				editor.ApplyTemplate();
				var content = Assert.IsAssignableFrom<ScrollViewer>(editor.GetDescendantByName<ScrollViewer>("ContentElement"));
				var button = Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
				var columns = Assert.IsAssignableFrom<Grid>(button.Parent).ColumnDefinitions;
				var source = new ColumnDefinition { Width = new Microsoft.UI.Xaml.GridLength(32) };
				BindingOperations.SetBinding(columns[1], ColumnDefinition.WidthProperty, new Microsoft.UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new PropertyPath(nameof(ColumnDefinition.Width)),
				});
				await AssertEventually(() => columns[1].ReadLocalValue(ColumnDefinition.WidthProperty) is BindingExpression);

				searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
				Assert.Equal(0d, columns[1].Width.Value);

				Grid.SetColumn(content, 1);
				Grid.SetColumn(button, 0);
				MauiTextBox.InvalidateAttachedProperties(platform);

				Assert.Equal(0d, columns[0].Width.Value);
				source.Width = new Microsoft.UI.Xaml.GridLength(48);
				await AssertEventually(() => columns[1].Width.Value == 48);

				searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
				Assert.True(columns[0].Width.IsStar);
				Assert.Equal(48d, columns[1].Width.Value);
			});
		}

		[Fact]
		public async Task ReplacingLoadedSearchTemplateKeepsDeleteButtonSuppressed()
		{
			var searchBar = new Controls.SearchBar { ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var original = ReplaceSearchTemplate(platform);
				var originalButton = Assert.IsAssignableFrom<Button>(original.GetDescendantByName<Button>("DeleteButton"));
				var source = new Button();
				originalButton.SetBinding(Control.IsEnabledProperty, new Binding
				{
					Source = source,
					Path = new PropertyPath(nameof(Button.IsEnabled)),
				});
				originalButton.SetBinding(UIElement.VisibilityProperty, new Binding
				{
					Source = source,
					Path = new PropertyPath(nameof(Button.Visibility)),
				});

				searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
				Assert.False(originalButton.IsEnabled);
				Assert.Equal(NativeVisibility.Collapsed, originalButton.Visibility);
				Assert.NotSame(source, originalButton.GetBindingExpression(Control.IsEnabledProperty)?.ParentBinding.Source);
				Assert.NotSame(source, originalButton.GetBindingExpression(UIElement.VisibilityProperty)?.ParentBinding.Source);

				var editor = ReplaceSearchTemplate(platform);
				Assert.NotSame(original, editor);
				var button = Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
				var column = Assert.IsAssignableFrom<Grid>(button.Parent).ColumnDefinitions[1];
				await AssertEventually(() => !button.IsEnabled && column.Width.Value == 0);
				Assert.False(searchBar.IsFocused);

				Assert.True(originalButton.IsEnabled);
				Assert.Equal(NativeVisibility.Visible, originalButton.Visibility);
				Assert.NotNull(originalButton.GetBindingExpression(Control.IsEnabledProperty));
				Assert.NotNull(originalButton.GetBindingExpression(UIElement.VisibilityProperty));
			});

			static TextBox ReplaceSearchTemplate(AutoSuggestBox platform)
			{
				platform.Template = (ControlTemplate)XamlReader.Load(
					"""
					<ControlTemplate
						xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
						xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
						TargetType="AutoSuggestBox">
						<TextBox x:Name="TextBox">
							<TextBox.Template>
								<ControlTemplate TargetType="TextBox">
									<Grid>
										<Grid.ColumnDefinitions>
											<ColumnDefinition Width="*" />
											<ColumnDefinition Width="32" />
										</Grid.ColumnDefinitions>
										<ScrollViewer x:Name="ContentElement" />
										<Button x:Name="DeleteButton" Grid.Column="1" />
									</Grid>
								</ControlTemplate>
							</TextBox.Template>
						</TextBox>
					</ControlTemplate>
					""");
				platform.ApplyTemplate();
				var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
				editor.ApplyTemplate();
				return editor;
			}
		}

		[Fact]
		public Task InitialHandlerSynchronizesFocusForFactoryAutoSuggestBox() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var searchBar = new SearchBarVisibilityStub { Text = "search" };
				var platform = new AutoSuggestBox { Text = "search" };
				var layout = new StackPanel { Children = { platform } };
				await layout.AttachAndRun(async () =>
				{
					await AssertEventually(() => platform.IsLoaded);
					var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
					Assert.True(editor.Focus(FocusState.Programmatic));
					await AssertEventually(() => editor.FocusState != FocusState.Unfocused);
					Assert.False(searchBar.IsFocused);

					var handler = new SearchBarHandler();
					var previousFactory = SearchBarHandler.PlatformViewFactory;
					try
					{
						SearchBarHandler.PlatformViewFactory = _ => platform;
						InitializeViewHandler(searchBar, handler);
					}
					finally
					{
						SearchBarHandler.PlatformViewFactory = previousFactory;
					}

					Assert.Same(platform, handler.PlatformView);
					Assert.NotEqual(FocusState.Unfocused, editor.FocusState);
					Assert.True(searchBar.IsFocused);
					Assert.True(MauiTextBox.GetIsDeleteButtonEnabled(platform));
				}, MauiContext);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ReusedHandlerSynchronizesTheDeleteButtonWithNativeFocus(bool useFreshHandler) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var searchBar = new SearchBarVisibilityStub { Text = "original" };
				var replacement = new SearchBarVisibilityStub { Text = "replacement" };
				var handler = new SearchBarHandler();
				InitializeViewHandler(searchBar, handler);
				var platform = handler.PlatformView;
				var focusTarget = new Button { Content = "Move focus" };
				var layout = new StackPanel { Children = { focusTarget, platform } };
				await layout.AttachAndRun(async () =>
				{
					await AssertEventually(() => platform.IsLoaded);
					var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
					var deleteButton = ApplyDeleteButtonTestTemplate(editor);
					Assert.True(focusTarget.Focus(FocusState.Programmatic));
					await AssertEventually(() => !searchBar.IsFocused && deleteButton.Visibility == NativeVisibility.Collapsed,
						message: "The unfocused attachment should suppress the replacement template's button.");
					Assert.True(editor.Focus(FocusState.Programmatic));
					await AssertEventually(() => searchBar.IsFocused && deleteButton.IsEnabled &&
						deleteButton.Visibility == NativeVisibility.Visible, message: "Focusing the editor should release MAUI suppression.");
					Assert.False(replacement.IsFocused);

					var wasSuppressed = false;
					var property = MauiTextBox.IsDeleteButtonEnabledProperty;
					var token = platform.RegisterPropertyChangedCallback(property, (_, _) =>
						wasSuppressed |= !MauiTextBox.GetIsDeleteButtonEnabled(platform));
					try
					{
						handler.SetVirtualView(replacement);
					}
					finally
					{
						platform.UnregisterPropertyChangedCallback(property, token);
					}

					Assert.NotEqual(FocusState.Unfocused, editor.FocusState);
					Assert.True(replacement.IsFocused);
					Assert.False(wasSuppressed);
					Assert.True(deleteButton.IsEnabled);
					await AssertEventually(() => deleteButton.Visibility == NativeVisibility.Visible);

					Assert.True(focusTarget.Focus(FocusState.Programmatic));
					await AssertEventually(() => editor.FocusState == FocusState.Unfocused &&
						!replacement.IsFocused && !deleteButton.IsEnabled);
					Assert.Equal(NativeVisibility.Collapsed, deleteButton.Visibility);
					Assert.True(searchBar.IsFocused);

					if (useFreshHandler)
					{
						var freshPlatform = CreateHandler<SearchBarHandler>(searchBar).PlatformView;
						Assert.Equal(FocusState.Unfocused, freshPlatform.FocusState);
						Assert.False(searchBar.IsFocused);

						layout.Children.Add(freshPlatform);
						try
						{
							await AssertEventually(() => freshPlatform.IsLoaded);
							Assert.False(MauiTextBox.GetIsDeleteButtonEnabled(freshPlatform));
						}
						finally
						{
							layout.Children.Remove(freshPlatform);
						}
						return;
					}

					handler.SetVirtualView(searchBar);

					Assert.NotEqual(FocusState.Unfocused, focusTarget.FocusState);
					Assert.Equal(FocusState.Unfocused, editor.FocusState);
					Assert.False(searchBar.IsFocused);
					Assert.False(deleteButton.IsEnabled);
				}, MauiContext);
			});

		static Button ApplyDeleteButtonTestTemplate(TextBox editor)
		{
			// Leave visibility to MAUI rather than the stock TextBox's visual states.
			editor.Template = (ControlTemplate)XamlReader.Load(
				"""
				<ControlTemplate
					xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
					xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
					TargetType="TextBox">
					<Grid>
						<ScrollViewer x:Name="ContentElement" />
						<Button x:Name="DeleteButton" />
					</Grid>
				</ControlTemplate>
				""");
			editor.ApplyTemplate();
			return Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
		}

		[Theory]
		[InlineData(ClearButtonVisibility.WhileEditing)]
		[InlineData(ClearButtonVisibility.Never)]
		public async Task CancelButtonVisibilityFollowsRuntimeChanges(ClearButtonVisibility visibility)
		{
			var searchBar = new Controls.SearchBar { Text = "search", ClearButtonVisibility = visibility };

			await AttachAndRun(searchBar, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);

				var platformView = handler.PlatformView;
				var deleteButton = Assert.IsAssignableFrom<Button>(platformView.GetDescendantByName<Button>("DeleteButton"));
				var grid = Assert.IsAssignableFrom<Grid>(deleteButton.Parent);
				var column = grid.ColumnDefinitions[Grid.GetColumn(deleteButton)];

				var editor = Assert.IsAssignableFrom<TextBox>(platformView.GetFirstDescendant<TextBox>());
				editor.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
				await AssertEventually(() => searchBar.IsFocused);
				Assert.Equal(visibility == ClearButtonVisibility.WhileEditing, deleteButton.IsEnabled);

				searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
				var customWidth = new Microsoft.UI.Xaml.GridLength(32);
				column.Width = customWidth;

				searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
				Assert.False(deleteButton.IsEnabled);
				Assert.Equal(0d, column.Width.Value);

				editor.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
				searchBar.Text = "typed";
				Assert.False(deleteButton.IsEnabled);
				Assert.Equal(0d, column.Width.Value);

				searchBar.ClearButtonVisibility = ClearButtonVisibility.WhileEditing;
				Assert.True(deleteButton.IsEnabled);
				Assert.Equal(customWidth, column.Width);

				searchBar.Text = string.Empty;
				Assert.False(deleteButton.IsEnabled);
				Assert.Equal(0d, column.Width.Value);

				searchBar.Text = null;
				Assert.False(deleteButton.IsEnabled);
				searchBar.Text = "again";
				Assert.True(deleteButton.IsEnabled);

				searchBar.Unfocus();
				await AssertEventually(() => !searchBar.IsFocused);
				Assert.False(deleteButton.IsEnabled);

				searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
				Assert.Equal(customWidth, column.Width);
				searchBar.Text = string.Empty;
				Assert.Equal(customWidth, column.Width);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CancelButtonVisibilityUsesNativeTextWhenItDiffersFromVirtualText(bool remapImmediately)
		{
			var searchBar = new SearchBarVisibilityStub { Text = "virtual", ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
			await AttachAndRun(searchBar, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var platformView = handler.PlatformView;
				var deleteButton = Assert.IsAssignableFrom<Button>(platformView.GetDescendantByName<Button>("DeleteButton"));
				var editor = Assert.IsAssignableFrom<TextBox>(platformView.GetFirstDescendant<TextBox>());
				editor.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
				await AssertEventually(() => searchBar.IsFocused && deleteButton.IsEnabled);

				platformView.Text = string.Empty;
				await VerifyVisibility(false);
				Assert.Equal("virtual", searchBar.Text);

				platformView.Text = "native";
				await VerifyVisibility(true);
				Assert.Equal("virtual", searchBar.Text);

				async Task VerifyVisibility(bool enabled)
				{
					if (remapImmediately)
					{
						handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
						Assert.Equal(enabled, deleteButton.IsEnabled);
					}
					else
					{
						await AssertEventually(() => enabled == deleteButton.IsEnabled);
					}
				}
			});
		}

		[Theory]
		[InlineData(ClearButtonVisibility.Never)]
		[InlineData(ClearButtonVisibility.WhileEditing)]
		public async Task ControlsTextMappingDoesNotRepeatedlyReadBackTheNativeQuery(ClearButtonVisibility visibility)
		{
			var query = new string('a', 8192);
			var searchBar = new Controls.SearchBar { Text = query, ClearButtonVisibility = visibility };

			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				Assert.Equal(query, platform.Text);
				var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
				Assert.True(editor.Focus(FocusState.Programmatic));
				await AssertEventually(() => searchBar.IsFocused &&
					MauiTextBox.GetIsDeleteButtonEnabled(platform) == (visibility == ClearButtonVisibility.WhileEditing));

				const int iterations = 20;
				static long Measure(Action action, int iterations)
				{
					action();
					long before = GC.GetAllocatedBytesForCurrentThread();
					for (int i = 0; i < iterations; i++)
						action();
					return GC.GetAllocatedBytesForCurrentThread() - before;
				}

				long direct = Measure(() => platform.Text = query, iterations);
				long mapped = Measure(() => handler.UpdateValue(nameof(ISearchBar.Text)), iterations);
				// Allow fixed mapper/WinUI overhead, but not a managed copy of the query per update.
				Assert.True(mapped - direct < iterations * query.Length,
					$"Text mapping allocated {mapped} bytes versus {direct} for native writes.");
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task PrependedVisibilityMapperHandlesAttachmentChanges(bool disconnect) =>
			InvokeOnMainThreadAsync(async () =>
			{
				const string key = nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility);
				var original = new SearchBarVisibilityStub { Text = "search", ClearButtonVisibility = ClearButtonVisibility.Never };
				var replacement = new SearchBarVisibilityStub { Text = original.Text, ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				bool changeAttachment = false;
				mapper.PrependToMapping(key, (handler, _) =>
				{
					if (!changeAttachment)
						return;

					changeAttachment = false;
					if (disconnect)
						handler.DisconnectHandler();
					else
						handler.SetVirtualView(replacement);
				});

				var handler = new SearchBarHandler(mapper);
				InitializeViewHandler(original, handler);
				var platform = handler.PlatformView;
				await platform.AttachAndRun(async () =>
				{
					await AssertEventually(() => platform.IsLoaded && !MauiTextBox.GetIsDeleteButtonEnabled(platform));
					changeAttachment = true;
					handler.UpdateValue(key);

					var elementHandler = (IElementHandler)handler;
					if (disconnect)
					{
						Assert.Null(elementHandler.PlatformView);
						Assert.Null(elementHandler.VirtualView);
					}
					else
					{
						Assert.Same(replacement, elementHandler.VirtualView);
						Assert.True(MauiTextBox.GetIsDeleteButtonEnabled(platform));
					}
				}, MauiContext);
			});

		[Fact]
		public Task FocusedVisibilitySeesNativeTextWrittenByItsMapper() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var searchBar = new SearchBarVisibilityStub { Text = "search" };
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				bool writeText = false;
				mapper.PrependToMapping(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility), (handler, _) =>
				{
					if (writeText)
					{
						writeText = false;
						handler.PlatformView.Text = string.Empty;
					}
				});

				var handler = new SearchBarHandler(mapper);
				InitializeViewHandler(searchBar, handler);
				var platform = handler.PlatformView;
				await platform.AttachAndRun(async () =>
				{
					await AssertEventually(() => platform.IsLoaded);
					var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
					Assert.True(editor.Focus(FocusState.Programmatic));
					await AssertEventually(() => searchBar.IsFocused && MauiTextBox.GetIsDeleteButtonEnabled(platform));

					writeText = true;
					handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));

					Assert.Equal(string.Empty, platform.Text);
					Assert.False(MauiTextBox.GetIsDeleteButtonEnabled(platform));
				}, MauiContext);
			});

		[Fact]
		public Task NativeEditorTextChangePropagatesTheQueryAfterVisibilityMapping() =>
			InvokeOnMainThreadAsync(async () =>
			{
				const string typedQuery = "typed query";
				const string clearedQuery = "query to clear";
				var searchBar = new SearchBarVisibilityStub();
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				bool clearQuery = false;
				mapper.PrependToMapping(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility), (handler, _) =>
				{
					if (clearQuery && handler.PlatformView.Text == clearedQuery)
					{
						clearQuery = false;
						handler.PlatformView.Text = string.Empty;
					}
				});

				var handler = new SearchBarHandler(mapper);
				InitializeViewHandler(searchBar, handler);
				var platform = handler.PlatformView;
				await platform.AttachAndRun(async () =>
				{
					await AssertEventually(() => platform.IsLoaded);
					var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
					Assert.True(editor.Focus(FocusState.Programmatic));
					await AssertEventually(() => searchBar.IsFocused);
					var button = Assert.IsAssignableFrom<Button>(platform.GetDescendantByName<Button>("DeleteButton"));

					int userEdits = 0;
					platform.TextChanged += OnTextChanged;
					try
					{
						// Write to WinUI's inner editor, rather than AutoSuggestBox.Text.
						editor.Text = typedQuery;
						await AssertEventually(() => userEdits == 1);
						Assert.Equal(typedQuery, searchBar.Text);
						Assert.True(button.IsEnabled);

						clearQuery = true;
						editor.Text = clearedQuery;
						await AssertEventually(() => userEdits == 2);
						Assert.False(clearQuery);
						Assert.Equal(string.Empty, platform.Text);
						Assert.Equal(platform.Text, searchBar.Text);
						Assert.False(button.IsEnabled);
					}
					finally
					{
						platform.TextChanged -= OnTextChanged;
					}

					void OnTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
					{
						if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
							userEdits++;
					}
				}, MauiContext);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task NativeEditorTextChangeDoesNotUpdateNewAttachment(bool restoreOriginal) =>
			InvokeOnMainThreadAsync(async () =>
			{
				const string typedQuery = "typed query";
				var searchBar = new Controls.SearchBar { Text = "original", TextTransform = TextTransform.Uppercase };
				var replacement = new Controls.SearchBar { Text = "replacement", TextTransform = TextTransform.Uppercase };
				var expectedView = restoreOriginal ? searchBar : replacement;
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				var handler = new SearchBarHandler(mapper);
				bool replace = false;
				mapper.AppendToMapping(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility), (_, view) =>
				{
					if (replace && ReferenceEquals(view, searchBar) && handler.PlatformView.Text == typedQuery)
					{
						replace = false;
						handler.SetVirtualView(replacement);
						if (restoreOriginal)
							handler.SetVirtualView(searchBar);
					}
				});
				InitializeViewHandler(searchBar, handler);
				var platform = handler.PlatformView;
				await platform.AttachAndRun(async () =>
				{
					await AssertEventually(() => platform.IsLoaded);
					var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
					Assert.True(editor.Focus(FocusState.Programmatic));
					await AssertEventually(() => searchBar.IsFocused);

					bool receivedUserEdit = false;
					platform.TextChanged += OnTextChanged;
					try
					{
						replace = true;
						editor.Text = typedQuery;
						await AssertEventually(() => receivedUserEdit && !replace &&
							ReferenceEquals(expectedView, ((IElementHandler)handler).VirtualView));

						Assert.Same(platform, handler.PlatformView);
						Assert.Equal(restoreOriginal ? "ORIGINAL" : "REPLACEMENT", platform.Text);
						Assert.Equal("replacement", replacement.Text);
						Assert.Equal("original", searchBar.Text);
					}
					finally
					{
						platform.TextChanged -= OnTextChanged;
					}

					void OnTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) =>
						receivedUserEdit |= args.Reason == AutoSuggestionBoxTextChangeReason.UserInput;
				}, MauiContext);
			});

		[Fact]
		public async Task CoreTextMappingUpdatesDeleteButtonImmediately()
		{
			var searchBar = new SearchBarVisibilityStub { Text = "search" };
			await AttachAndRun(searchBar, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.IsLoaded);
				var editor = Assert.IsAssignableFrom<TextBox>(platform.GetFirstDescendant<TextBox>());
				var button = Assert.IsAssignableFrom<Button>(platform.GetDescendantByName<Button>("DeleteButton"));
				Assert.True(editor.Focus(Microsoft.UI.Xaml.FocusState.Programmatic));
				await AssertEventually(() => searchBar.IsFocused && button.IsEnabled);

				searchBar.Text = string.Empty;
				handler.UpdateValue(nameof(ISearchBar.Text));
				Assert.False(button.IsEnabled);

				searchBar.Text = "again";
				handler.UpdateValue(nameof(ISearchBar.Text));
				Assert.True(button.IsEnabled);
			});
		}

		[Fact]
		public async Task LegacyProgrammaticTextChangePreservesVisibilityMapping()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var legacy = new SearchBarStub();
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				var calls = 0;
				mapper.AppendToMapping(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility), (_, _) => calls++);
				var handler = new SearchBarHandler(mapper);
				InitializeViewHandler(legacy, handler);
				var platform = handler.PlatformView;
				await platform.AttachAndRun(async () =>
				{
					await AssertEventually(() => platform.IsLoaded);
					var callsBeforeTextChange = calls;
					var programmaticChange = false;
					platform.TextChanged += OnTextChanged;
					try
					{
						platform.Text = "native";
						await AssertEventually(() => programmaticChange);
						Assert.True(calls > callsBeforeTextChange);
						Assert.True(string.IsNullOrEmpty(legacy.Text));
					}
					finally
					{
						platform.TextChanged -= OnTextChanged;
					}

					void OnTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) =>
						programmaticChange |= args.Reason == AutoSuggestionBoxTextChangeReason.ProgrammaticChange;
				}, MauiContext);
			});
		}

		// Regression tests for https://github.com/dotnet/maui/issues/30779
		// SearchBar.CursorPosition and SelectionLength were not updated when the user typed

		[Fact(DisplayName = "CursorPosition Updates After Setting Native Text (Issue 30779)")]
		public async Task CursorPositionUpdatesAfterSettingNativeText()
		{
			var searchBar = new SearchBarStub();
			int virtualViewCursorPosition = -1;

			await AttachAndRun(searchBar, async (handler) =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded());

				// Simulate user typing by setting text on the native AutoSuggestBox
				GetNativeSearchBar(handler).Text = "Hello";

				// Wait for the SelectionChanged event to propagate back to the VirtualView.
				// On Windows the update is synchronous, but AssertEventually is used as a
				// safety net in case of any scheduling differences in the test environment.
				await AssertEventually(() => searchBar.CursorPosition == 5,
					message: "CursorPosition should update to 5 after setting native text to 'Hello'");

				virtualViewCursorPosition = searchBar.CursorPosition;
			});

			// After setting "Hello", cursor should be at position 5 (end of text),
			// not stuck at 0 as it was before the fix
			Assert.Equal(5, virtualViewCursorPosition);
		}

		[Fact(DisplayName = "SelectionLength Updates When Text Is Selected Natively (Issue 30779)")]
		public async Task SelectionLengthUpdatesWhenTextIsSelectedNatively()
		{
			var searchBar = new SearchBarStub { Text = "Hello World" };
			int virtualSelectionLength = -1;
			int virtualCursorPosition = -1;

			await AttachAndRun(searchBar, async (handler) =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded());

				var platformSearchBar = GetNativeSearchBar(handler);
				var textBox = platformSearchBar.GetFirstDescendant<TextBox>();

				// The inner TextBox must exist after the AutoSuggestBox is loaded
				Assert.NotNull(textBox);

				// Programmatically select the word "Hello" (chars 0–5)
				textBox.SelectionStart = 0;
				textBox.SelectionLength = 5;

				// Wait for the SelectionChanged event to propagate back to the VirtualView.
				// On Windows the update is synchronous, but AssertEventually is used as a
				// safety net in case of any scheduling differences in the test environment.
				await AssertEventually(() => searchBar.SelectionLength == 5,
					message: "SelectionLength should update to 5 after selecting text natively");

				virtualSelectionLength = searchBar.SelectionLength;
				virtualCursorPosition = searchBar.CursorPosition;
			});

			// Selection of 5 characters starting at position 0 should be reflected in the VirtualView
			Assert.Equal(0, virtualCursorPosition);
			Assert.Equal(5, virtualSelectionLength);
		}

		[Theory(DisplayName = "CancelButtonColor Initializes Correctly")]
		[InlineData(0xFFFF0000)]
		[InlineData(0xFF00FF00)]
		[InlineData(0xFF0000FF)]
		public async Task CancelButtonColorInitializesCorrectly(uint color)
		{
			var expected = Color.FromUint(color);

			var searchBar = new SearchBarStub()
			{
				Text = "Test",
				CancelButtonColor = expected
			};

			// The cancel button won't exist in the SearchBar until the SearchBar is loaded (and OnApplyTemplate is called)
			// so we need to attach the SearchBar to the running app before we can check the color

			await AttachAndRun(searchBar, async (searchBarHandler) =>
			{
				await ValidatePropertyInitValue(searchBar, () => searchBar.CancelButtonColor, GetNativeCancelButtonColor, expected);
			});
		}

		static AutoSuggestBox GetNativeSearchBar(SearchBarHandler searchBarHandler) =>
			searchBarHandler.PlatformView;

		string GetNativeText(SearchBarHandler searchBarHandler) =>
			GetNativeSearchBar(searchBarHandler).Text;

		static string SetNativeText(SearchBarHandler searchBarHandler, string value) =>
			GetNativeSearchBar(searchBarHandler).Text = value;

		static int GetCursorStartPosition(SearchBarHandler searchBarHandler)
		{
			var platformSearchBar = GetNativeSearchBar(searchBarHandler);

			var textBox = platformSearchBar.GetFirstDescendant<TextBox>();

			if (textBox is not null)
			{
				return textBox.GetCursorPosition();
			}

			return -1;
		}

		static void UpdateCursorStartPosition(SearchBarHandler searchBarHandler, int position)
		{
			var platformSearchBar = GetNativeSearchBar(searchBarHandler);

			var textBox = platformSearchBar.GetFirstDescendant<TextBox>();

			if (textBox is not null)
			{
				textBox.SelectionStart = position;
			}
		}

		Color GetNativeTextColor(SearchBarHandler searchBarHandler)
		{
			var platformSearchBar = GetNativeSearchBar(searchBarHandler);
			var foreground = platformSearchBar.Foreground;

			if (foreground is SolidColorBrush solidColorBrush)
				return solidColorBrush.Color.ToColor();

			return Colors.Transparent;
		}

		string GetNativePlaceholder(SearchBarHandler searchBarHandler) =>
			GetNativeSearchBar(searchBarHandler).PlaceholderText;

		double GetInputFieldHeight(SearchBarHandler searchBarHandler)
		{
			return GetNativeSearchBar(searchBarHandler).ActualHeight;
		}

		bool GetNativeIsTextPredictionEnabled(SearchBarHandler searchBarHandler)
		{
			var platformSearchBar = GetNativeSearchBar(searchBarHandler);

			var textBox = platformSearchBar.GetFirstDescendant<TextBox>();

			if (textBox is not null)
			{
				return textBox.IsTextPredictionEnabled;
			}

			return false;
		}

		bool GetNativeIsSpellCheckEnabled(SearchBarHandler searchBarHandler)
		{
			var platformSearchBar = GetNativeSearchBar(searchBarHandler);

			var textBox = platformSearchBar.GetFirstDescendant<TextBox>();

			if (textBox is not null)
			{
				return textBox.IsSpellCheckEnabled;
			}

			return false;
		}

		Color GetNativeCancelButtonColor(SearchBarHandler searchBarHandler)
		{
			var platformSearchBar = GetNativeSearchBar(searchBarHandler);
			var cancelButton = platformSearchBar.GetDescendantByName<Button>("DeleteButton");

			if (cancelButton is not null)
			{
				var foreground = cancelButton.Foreground;

				if (foreground is SolidColorBrush solidColorBrush)
					return solidColorBrush.Color.ToColor();
			}

			return Colors.Transparent;
		}
	}
}