using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Android.Text;
using Android.Text.Method;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using AColor = Android.Graphics.Color;
using SearchView = AndroidX.AppCompat.Widget.SearchView;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SearchBarHandlerTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task Material3SearchBarSubclassCanPreserveLegacyBulkMapping(bool replace) =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new SearchBarStub();
				var replacement = new SearchBarStub();
				var handler = new LegacyMappingMaterial3SearchBarHandler();
				ISearchBar notified = null;
				var mapper = new PropertyMapper<ISearchBar, SearchBarHandler2>
				{
					["Detach"] = (current, _) =>
					{
						if (replace)
							current.SetVirtualView(replacement);
						else
							((IElementHandler)current).DisconnectHandler();
					},
					["Notify"] = (_, view) => notified = view,
				};

				InitializeViewHandler(searchBar, handler);
				try
				{
					mapper.UpdateProperties(handler, searchBar);

					Assert.Same(searchBar, notified);
					Assert.Same(replace ? replacement : null, ((IElementHandler)handler).VirtualView);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		sealed class LegacyMappingMaterial3SearchBarHandler : SearchBarHandler2
		{
			protected override bool CancelBulkMappingOnAttachmentChange => false;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task Material2CancelButtonFollowsQueryEditorRatherThanFirstEditor(bool useFactoryView) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var context = new ContextThemeWrapper(MauiContext.Context, Resource.Style.MauiSearchBarTwoEditorTheme);
				using var searchView = useFactoryView ? new SearchView(context) : new MauiSearchView(context);
				var auxiliary = Assert.IsAssignableFrom<EditText>(searchView.FindViewById(Resource.Id.auxiliary_search_editor));
				var query = Assert.IsAssignableFrom<EditText>(searchView.FindViewById(Resource.Id.search_src_text));
				var cancel = Assert.IsAssignableFrom<ImageView>(searchView.GetCancelButton());
				Assert.Same(auxiliary, searchView.GetFirstChildOfType<EditText>());
				var searchBar = new SearchBarVisibilityStub { IsFocused = true };

				query.Text = string.Empty;
				auxiliary.Text = "auxiliary";
				searchView.UpdateCancelButtonVisibility(searchBar);
				Assert.Equal(ViewStates.Gone, cancel.Visibility);

				query.Text = "query";
				auxiliary.Text = string.Empty;
				searchView.UpdateCancelButtonVisibility(searchBar);
				Assert.Equal(ViewStates.Visible, cancel.Visibility);
			});

		[Theory]
		[InlineData(false, false, ViewStates.Visible)]
		[InlineData(true, false, ViewStates.Invisible)]
		[InlineData(false, true, ViewStates.Gone)]
		public Task DisconnectingMaterial2SearchBarReleasesNativeCancelButton(
			bool appChangesVisibility, bool appClearsQuery, ViewStates expectedVisibility) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new MauiSearchView(MauiContext.Context);
				var searchBar = new SearchBarVisibilityStub { Text = "query", ClearButtonVisibility = ClearButtonVisibility.Never };
				native.SetQuery(searchBar.Text, false);
				var cancelButton = Assert.IsAssignableFrom<ImageView>(native.GetCancelButton());
				cancelButton.Visibility = ViewStates.Visible;

				var previousFactory = SearchBarHandler.PlatformViewFactory;
				var skipVisibilityMapping = false;
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				mapper.ModifyMapping(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility), (current, view, previous) =>
				{
					if (!skipVisibilityMapping)
						previous?.Invoke(current, view);
				});
				var handler = new SearchBarHandler(mapper);
				try
				{
					SearchBarHandler.PlatformViewFactory = _ => native;
					InitializeViewHandler(searchBar, handler);
					Assert.Equal(ViewStates.Gone, cancelButton.Visibility);
					Assert.True(native.PreserveMappedCancelButtonVisibility);

					if (appChangesVisibility)
						cancelButton.Visibility = ViewStates.Invisible;
					if (appClearsQuery)
					{
						// Leave the last mapped snapshot intact when the native query changes.
						skipVisibilityMapping = true;
						native.SetQuery(string.Empty, false);
						Assert.Equal(string.Empty, native.Query);
						Assert.Equal(ViewStates.Gone, cancelButton.Visibility);
					}

					((IElementHandler)handler).DisconnectHandler();

					Assert.Equal(expectedVisibility, cancelButton.Visibility);
					Assert.False(native.PreserveMappedCancelButtonVisibility);
				}
				finally
				{
					SearchBarHandler.PlatformViewFactory = previousFactory;
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task DisconnectingMaterial3SearchBarRestoresRetainedEndIconVisibility() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new MauiMaterialSearchBarTextInputLayout(MauiContext.Context);
				using var editor = new MauiMaterialSearchBarTextInputEditText(native.Context) { Text = "query" };
				native.AddView(editor);
				native.EndIconVisible = true;
				var searchBar = new SearchBarVisibilityStub
				{
					Text = "query",
					ClearButtonVisibility = ClearButtonVisibility.PlatformDefault,
				};
				var previousFactory = SearchBarHandler2.PlatformViewFactory;
				var handler = new SearchBarHandler2();
				try
				{
					SearchBarHandler2.PlatformViewFactory = _ => native;
					InitializeViewHandler(searchBar, handler);
					Assert.Same(native, handler.PlatformView);
					Assert.True(native.EndIconVisible);

					searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
					handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
					Assert.False(native.EndIconVisible);

					((IElementHandler)handler).DisconnectHandler();

					Assert.True(native.EndIconVisible);
				}
				finally
				{
					SearchBarHandler2.PlatformViewFactory = previousFactory;
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task ReusedMaterial2HandlerRestoresFocusFromTheNativeQueryEditor() =>
			InvokeOnMainThreadAsync(async () =>
			{
				using var context = new ContextThemeWrapper(MauiContext.Context, Resource.Style.MauiSearchBarTwoEditorTheme);
				var mauiContext = new MauiContext(MauiContext.Services, context);
				var original = new SearchBarVisibilityStub { Text = "original" };
				var replacement = new SearchBarVisibilityStub { Text = "replacement" };
				var handler = new SearchBarHandler();
				InitializeViewHandler(original, handler, mauiContext);
				var native = handler.PlatformView;
				var query = Assert.IsAssignableFrom<EditText>(native.FindViewById(Resource.Id.search_src_text));
				var auxiliary = Assert.IsAssignableFrom<EditText>(native.FindViewById(Resource.Id.auxiliary_search_editor));
				Assert.Same(auxiliary, handler.QueryEditor);

				await native.AttachAndRun(async () =>
				{
					Assert.True(query.RequestFocus());
					await AssertEventually(() => original.IsFocused && IsClearButtonVisible(handler));
					Assert.False(auxiliary.HasFocus);
					Assert.False(replacement.IsFocused);

					handler.SetVirtualView(replacement);

					Assert.True(query.HasFocus);
					Assert.True(replacement.IsFocused);
					Assert.True(IsClearButtonVisible(handler));
				});
			});

		[Fact]
		public Task ReusedMaterial2HandlerRestoresFocusForFactorySearchView() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var original = new SearchBarVisibilityStub { Text = "search" };
				var replacement = new SearchBarVisibilityStub { Text = original.Text };
				var handler = new SearchBarHandler();
				using var native = new SearchView(MauiContext.Context);
				native.SetIconifiedByDefault(false);

				var previousFactory = SearchBarHandler.PlatformViewFactory;
				try
				{
					SearchBarHandler.PlatformViewFactory = _ => native;
					InitializeViewHandler(original, handler);
				}
				finally
				{
					SearchBarHandler.PlatformViewFactory = previousFactory;
				}

				var editor = Assert.IsAssignableFrom<EditText>(native.FindViewById(Resource.Id.search_src_text));
				await native.AttachAndRun(async () =>
				{
					Assert.True(editor.RequestFocus());
					await AssertEventually(() => original.IsFocused && IsClearButtonVisible(handler));
					Assert.False(replacement.IsFocused);

					handler.SetVirtualView(replacement);

					Assert.Same(native, handler.PlatformView);
					Assert.True(editor.HasFocus);
					Assert.True(replacement.IsFocused);
					Assert.True(IsClearButtonVisible(handler));
				});
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task InitialHandlerSynchronizesFocusForFactoryEditor(bool material3) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var searchBar = new SearchBarVisibilityStub { Text = "search" };
				using var nativeSearchView = material3 ? null : new SearchView(MauiContext.Context);
				using var nativeMaterialLayout = material3 ? new MauiMaterialSearchBarTextInputLayout(MauiContext.Context) : null;
				if (nativeSearchView is not null)
				{
					nativeSearchView.SetIconifiedByDefault(false);
					nativeSearchView.SetQuery(searchBar.Text, false);
				}
				else
				{
					var input = new MauiMaterialSearchBarTextInputEditText(MauiContext.Context) { Text = searchBar.Text };
					nativeMaterialLayout!.AddView(input);
				}

				var native = (View)nativeSearchView ?? nativeMaterialLayout;
				var editor = Assert.IsAssignableFrom<EditText>(nativeMaterialLayout?.EditText ??
					nativeSearchView?.FindViewById<EditText>(Resource.Id.search_src_text));
				editor.FocusableInTouchMode = true;
				using var layout = new LinearLayout(MauiContext.Context) { Orientation = Orientation.Vertical };
				using var focusTarget = new Button(MauiContext.Context) { FocusableInTouchMode = true };
				layout.AddView(focusTarget);
				layout.AddView(native);
				await layout.AttachAndRun(async () =>
				{
					Assert.False(searchBar.IsFocused);
					Assert.True(focusTarget.RequestFocus(), "The initial native focus target could not take focus.");
					await AssertEventually(() => focusTarget.HasFocus && !editor.HasFocus);
					Assert.True(editor.RequestFocus(), "The factory query editor could not take native focus.");
					await AssertEventually(() => editor.HasFocus);
					Assert.False(searchBar.IsFocused);

					var previousMaterial2Factory = SearchBarHandler.PlatformViewFactory;
					var previousMaterial3Factory = SearchBarHandler2.PlatformViewFactory;
					IViewHandler handler = material3 ? new SearchBarHandler2() : new SearchBarHandler();
					try
					{
						if (nativeMaterialLayout is not null)
							SearchBarHandler2.PlatformViewFactory = _ => nativeMaterialLayout;
						else
							SearchBarHandler.PlatformViewFactory = _ => nativeSearchView!;
						// The native layout already owns measurement and arrangement of this view.
						handler.SetMauiContext(MauiContext);
						searchBar.Handler = handler;
						handler.SetVirtualView(searchBar);

						Assert.Same(native, handler.PlatformView);
						Assert.True(editor.HasFocus, "Handler initialization cleared native editor focus.");
						Assert.True(searchBar.IsFocused, "The SearchBar did not acquire the editor's existing focus.");
						Assert.True(IsClearButtonVisible(handler), "The focused, populated SearchBar did not show its clear button.");
					}
					finally
					{
						SearchBarHandler.PlatformViewFactory = previousMaterial2Factory;
						SearchBarHandler2.PlatformViewFactory = previousMaterial3Factory;
						((IElementHandler)handler).DisconnectHandler();
					}
				});
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task SearchViewPreservesDefaultCancelButtonVisibility(bool useMauiSearchView) =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new SearchBarVisibilityStub { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
				var handler = new SearchBarHandler();
				using SearchView native = useMauiSearchView ? new MauiSearchView(MauiContext.Context) : new SearchView(MauiContext.Context);
				native.SetIconifiedByDefault(false);

				var previousFactory = SearchBarHandler.PlatformViewFactory;
				try
				{
					SearchBarHandler.PlatformViewFactory = _ => native;
					InitializeViewHandler(searchBar, handler);
				}
				finally
				{
					SearchBarHandler.PlatformViewFactory = previousFactory;
				}

				var cancel = Assert.IsAssignableFrom<ImageView>(native.GetCancelButton());
				cancel.Visibility = ViewStates.Invisible;
				handler.UpdateValue(nameof(ISearchBar.Text));
				Assert.Equal(ViewStates.Invisible, cancel.Visibility);

				searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
				Assert.Equal(ViewStates.Gone, cancel.Visibility);

				searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
				Assert.Equal(ViewStates.Invisible, cancel.Visibility);

				searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
				Assert.Equal(ViewStates.Gone, cancel.Visibility);
				cancel.Visibility = ViewStates.Visible;
				searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
				Assert.Equal(ViewStates.Visible, cancel.Visibility);

				handler.SetVirtualView(new SearchBarStub { Text = searchBar.Text });
				cancel.Visibility = ViewStates.Gone;
				handler.UpdateValue(nameof(ISearchBar.Text));
				Assert.Equal(ViewStates.Gone, cancel.Visibility);

				handler.SetVirtualView(searchBar);
				cancel.Visibility = ViewStates.Visible;
				searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
				Assert.Equal(ViewStates.Gone, cancel.Visibility);

				searchBar.Text = string.Empty;
				handler.UpdateValue(nameof(ISearchBar.Text));
				searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
				Assert.Equal(ViewStates.Gone, cancel.Visibility);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task FactorySearchViewRestoresDetachedCancelButtonVisibility(bool remapBeforeRestoring) =>
			InvokeOnMainThreadAsync(() =>
			{
				const string visibilityProperty = nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility);
				var searchBar = new SearchBarVisibilityStub { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
				var handler = new SearchBarHandler();
				using var native = new SearchView(MauiContext.Context);
				native.SetIconifiedByDefault(false);
				var previousFactory = SearchBarHandler.PlatformViewFactory;
				try
				{
					SearchBarHandler.PlatformViewFactory = _ => native;
					InitializeViewHandler(searchBar, handler);
				}
				finally
				{
					SearchBarHandler.PlatformViewFactory = previousFactory;
				}

				try
				{
					var cancel = Assert.IsAssignableFrom<ImageView>(native.GetCancelButton());
					var parent = Assert.IsAssignableFrom<ViewGroup>(cancel.Parent);
					var index = parent.IndexOfChild(cancel);
					Assert.Equal(ViewStates.Visible, cancel.Visibility);

					searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
					handler.UpdateValue(visibilityProperty);
					Assert.Equal(ViewStates.Gone, cancel.Visibility);

					parent.RemoveView(cancel);
					try
					{
						Assert.Null(native.GetCancelButton());
						if (remapBeforeRestoring)
							handler.UpdateValue(visibilityProperty);
						else
						{
							searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
							handler.UpdateValue(visibilityProperty);
						}

						Assert.Equal(ViewStates.Visible, cancel.Visibility);
					}
					finally
					{
						parent.AddView(cancel, index);
					}

					searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
					handler.UpdateValue(visibilityProperty);
					Assert.Equal(ViewStates.Visible, cancel.Visibility);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact(DisplayName = "ReadOnly SearchBar Is Still Focusable")]
		public async Task ReadOnlySearchBarIsFocusable()
		{
			var searchBar = new SearchBarStub() { IsReadOnly = true };

			var focusable = await GetValueAsync(searchBar, handler =>
			{
				var editText = GetNativeSearchBar(handler).GetChildrenOfType<EditText>().First();
				return editText.Focusable && editText.FocusableInTouchMode;
			});

			Assert.True(focusable);
		}

		[Theory(DisplayName = "Updating Input Properties Keeps SearchBar ReadOnly")]
		[InlineData(nameof(ISearchBar.Keyboard), false)]
		[InlineData(nameof(ISearchBar.IsTextPredictionEnabled), false)]
		[InlineData(nameof(ISearchBar.IsTextPredictionEnabled), true)]
		[InlineData(nameof(ISearchBar.IsSpellCheckEnabled), false)]
		public async Task UpdatingInputPropertiesKeepsSearchBarReadOnly(string propertyName, bool isTextPredictionEnabled)
		{
			var searchBar = new SearchBarStub() { IsReadOnly = true };

			var (isReadOnly, keyListener) = await GetValueAsync(searchBar, handler =>
			{
				searchBar.Keyboard = Keyboard.Numeric;
				searchBar.IsTextPredictionEnabled = isTextPredictionEnabled;
				searchBar.IsSpellCheckEnabled = false;
				handler.UpdateValue(propertyName);

				var editText = GetNativeSearchBar(handler).GetChildrenOfType<EditText>().First();
				return (GetNativeIsReadOnly(handler), editText.KeyListener);
			});

			Assert.True(isReadOnly);
			// Setting even a TYPE_NULL InputType installs a key listener, which lets hardware keys type into the text
			Assert.Null(keyListener);
		}

		[Theory(DisplayName = "Updating IsReadOnly Keeps The Selection")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task UpdatingIsReadOnlyKeepsSelection(bool isReadOnly)
		{
			var searchBar = new SearchBarStub() { Text = "abcdef" };

			var selection = await GetValueAsync(searchBar, handler =>
			{
				var editText = GetNativeSearchBar(handler).GetChildrenOfType<EditText>().First();
				editText.SetSelection(1, 4);

				searchBar.IsReadOnly = isReadOnly;
				handler.UpdateValue(nameof(ISearchBar.IsReadOnly));

				return (editText.SelectionStart, editText.SelectionEnd);
			});

			Assert.Equal((1, 4), selection);
		}

		[Theory(DisplayName = "Turning Off IsReadOnly Restores Editing")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TurningOffIsReadOnlyRestoresEditing(bool material3)
		{
			// The input properties change while the SearchBar is read-only and must apply once it's editable again
			var searchBar = new SearchBarStub() { Text = "123456", IsReadOnly = true };
			var expected = new SearchBarStub() { Text = "123456", Keyboard = Keyboard.Numeric, IsTextPredictionEnabled = false, IsSpellCheckEnabled = false };

			var (keyListener, isTextEditor, inputType, expectedInputType, text, selection) = await InvokeOnMainThreadAsync(() =>
			{
				var expectedInputType = GetQueryEditText(CreateSearchBarHandler(expected, material3)).InputType;

				var handler = CreateSearchBarHandler(searchBar, material3);
				var editText = GetQueryEditText(handler);
				editText.SetSelection(1, 4);

				searchBar.Keyboard = Keyboard.Numeric;
				handler.UpdateValue(nameof(ISearchBar.Keyboard));
				searchBar.IsTextPredictionEnabled = false;
				handler.UpdateValue(nameof(ISearchBar.IsTextPredictionEnabled));
				searchBar.IsSpellCheckEnabled = false;
				handler.UpdateValue(nameof(ISearchBar.IsSpellCheckEnabled));

				searchBar.IsReadOnly = false;
				handler.UpdateValue(nameof(ISearchBar.IsReadOnly));

				return (editText.KeyListener, editText.OnCheckIsTextEditor(), editText.InputType, expectedInputType, editText.Text, (editText.SelectionStart, editText.SelectionEnd));
			});

			Assert.NotNull(keyListener);
			Assert.True(isTextEditor);
			Assert.Equal(expectedInputType, inputType);
			Assert.Equal("123456", text);
			Assert.Equal((1, 4), selection);
		}

		IViewHandler CreateSearchBarHandler(ISearchBar searchBar, bool material3) =>
			material3 ? CreateHandler<SearchBarHandler2>(searchBar) : CreateHandler<SearchBarHandler>(searchBar);

		[Fact]
		public Task Material2FocusCallbackRepairsClearButtonForReplacement() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var original = new FocusReplacingSearchBarStub
				{
					Text = "search",
					ClearButtonVisibility = ClearButtonVisibility.PlatformDefault,
				};
				var replacement = new SearchBarVisibilityStub
				{
					Text = original.Text,
					ClearButtonVisibility = ClearButtonVisibility.Never,
				};
				using var native = new SearchView(MauiContext.Context);
				native.SetIconifiedByDefault(false);
				var handler = CreateMaterial2HandlerWithFactoryView(native, original);
				var editor = Assert.IsAssignableFrom<EditText>(native.FindViewById(Resource.Id.search_src_text));
				using var layout = new LinearLayout(MauiContext.Context) { Orientation = Orientation.Vertical };
				using var focusTarget = new Button(MauiContext.Context) { FocusableInTouchMode = true };
				layout.AddView(focusTarget);
				layout.AddView(native);
				try
				{
					await layout.AttachAndRun(async () =>
					{
						Assert.True(focusTarget.RequestFocus());
						await AssertEventually(() => focusTarget.HasFocus && !editor.HasFocus);
						Assert.True(IsClearButtonVisible(handler));
						original.OnFocused = () => handler.SetVirtualView(replacement);

						Assert.True(editor.RequestFocus());
						Assert.Same(native, handler.PlatformView);
						Assert.Same(replacement, handler.VirtualView);
						Assert.True(replacement.IsFocused);

						var posted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
						Assert.True(native.Post(() => posted.SetResult(true)));
						await posted.Task.WaitAsync(TimeSpan.FromSeconds(5));
						Assert.False(IsClearButtonVisible(handler));
					});
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task UnattachedMaterial2FactoryViewDoesNotRetainDisconnectedSearchBar() =>
			InvokeOnMainThreadAsync(async () =>
			{
				using var native = new SearchView(MauiContext.Context);
				native.SetIconifiedByDefault(false);
				var reference = DisconnectAfterUnattachedFocus(native);
				await AssertionExtensions.WaitForGC(reference);
				Assert.False(native.IsAttachedToWindow);
				Assert.False(reference.IsAlive);
				GC.KeepAlive(native);
			});

		[MethodImpl(MethodImplOptions.NoInlining)]
		WeakReference DisconnectAfterUnattachedFocus(SearchView native)
		{
			var searchBar = new SearchBarVisibilityStub { Text = "search" };
			var handler = CreateMaterial2HandlerWithFactoryView(native, searchBar);
			try
			{
				var editor = Assert.IsAssignableFrom<EditText>(native.FindViewById(Resource.Id.search_src_text));
				editor.FocusableInTouchMode = true;
				var width = View.MeasureSpec.MakeMeasureSpec(320, MeasureSpecMode.Exactly);
				var height = View.MeasureSpec.MakeMeasureSpec(64, MeasureSpecMode.Exactly);
				native.Measure(width, height);
				native.Layout(0, 0, native.MeasuredWidth, native.MeasuredHeight);
				Assert.False(native.IsAttachedToWindow);
				Assert.False(searchBar.IsFocused);
				Assert.True(editor.RequestFocus(), "The detached factory query editor could not take native focus.");
				Assert.True(editor.HasFocus, "The detached factory query editor did not receive native focus.");
				Assert.True(searchBar.IsFocused, "The handler did not observe the detached editor's focus change.");
				return new WeakReference(searchBar);
			}
			finally
			{
				((IElementHandler)handler).DisconnectHandler();
			}
		}

		SearchBarHandler CreateMaterial2HandlerWithFactoryView(SearchView native, ISearchBar searchBar)
		{
			var previousFactory = SearchBarHandler.PlatformViewFactory;
			var handler = new SearchBarHandler();
			try
			{
				SearchBarHandler.PlatformViewFactory = _ => native;
				InitializeViewHandler(searchBar, handler);
				return handler;
			}
			finally
			{
				SearchBarHandler.PlatformViewFactory = previousFactory;
			}
		}

		[Fact]
		public Task Material3FocusCallbackUsesAttachedSearchBarReadOnlyPolicy() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var original = new FocusReplacingSearchBarStub { Text = "search", IsReadOnly = true };
				var replacement = new FocusReplacingSearchBarStub { Text = original.Text };
				var handler = CreateSearchBarHandler(original, material3: true);
				var editor = GetQueryEditText(handler);
				using var layout = new LinearLayout(MauiContext.Context) { Orientation = Orientation.Vertical };
				using var focusTarget = new Button(MauiContext.Context) { FocusableInTouchMode = true };
				layout.AddView(focusTarget);
				layout.AddView(Assert.IsAssignableFrom<View>(handler.PlatformView));

				await layout.AttachAndRun(async () =>
				{
					Assert.True(focusTarget.RequestFocus());
					await AssertEventually(() => focusTarget.HasFocus && !editor.HasFocus);
					original.OnFocused = () =>
					{
						handler.SetVirtualView(replacement);
						original.TrackReadOnlyReads = replacement.TrackReadOnlyReads = true;
					};

					Assert.True(editor.RequestFocus());
					Assert.True(original.TrackReadOnlyReads);
					Assert.Same(replacement, handler.VirtualView);
					Assert.True(replacement.IsFocused);
					Assert.Equal(0, original.ReadOnlyReads);
					Assert.Equal(1, replacement.ReadOnlyReads);
				});
			});

		sealed class FocusReplacingSearchBarStub : SearchBarVisibilityStub, IView, ITextInput
		{
			internal Action OnFocused { get; set; }
			internal bool TrackReadOnlyReads { get; set; }
			internal int ReadOnlyReads { get; private set; }

			bool IView.IsFocused
			{
				get => IsFocused;
				set
				{
					IsFocused = value;
					if (value)
						OnFocused?.Invoke();
				}
			}

			bool ITextInput.IsReadOnly
			{
				get
				{
					if (TrackReadOnlyReads)
						ReadOnlyReads++;
					return IsReadOnly;
				}
			}
		}

		static EditText GetQueryEditText(IViewHandler handler) =>
			handler is SearchBarHandler2 handler2 ? handler2.QueryEditor! : ((SearchView)handler.PlatformView).GetChildrenOfType<EditText>().First();

		static bool IsClearButtonVisible(IViewHandler handler) =>
			handler is SearchBarHandler2 handler2
				? handler2.PlatformView.EndIconVisible
				: Assert.IsAssignableFrom<ImageView>(((SearchView)handler.PlatformView).GetCancelButton()).Visibility == ViewStates.Visible;

		[Fact(DisplayName = "Deferred Selection Update After Disconnect Does Not Crash (Issue 37425)")]
		public async Task DeferredSelectionUpdateAfterDisconnectDoesNotCrash()
		{
			var searchBar = new SearchBarStub { Text = "Hello World" };

			await AttachAndRun(searchBar, async handler =>
			{
				var queryEditor = handler.QueryEditor;
				Assert.NotNull(queryEditor);
				Assert.True(queryEditor.IsAttachedToWindow);

				var cursorPosition = searchBar.CursorPosition;
				var selectionLength = searchBar.SelectionLength;
				queryEditor.SetSelection(2, 5);

				// Queue and disconnect in the same UI-thread turn, before the callback can run.
				handler.OnQueryEditorSelectionChanged();
				((IElementHandler)handler).DisconnectHandler();
				Assert.Null(((IElementHandler)handler).VirtualView);

				// A marker on the same queue ensures the deferred callback has been processed.
				var completionSource = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				Assert.True(queryEditor.Post(() => completionSource.SetResult(true)));
				await completionSource.Task.WaitAsync(TimeSpan.FromSeconds(5));

				Assert.Equal(cursorPosition, searchBar.CursorPosition);
				Assert.Equal(selectionLength, searchBar.SelectionLength);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LegacySearchBarShowsClearButtonWithTextWithoutFocus(bool material3)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new SearchBarStub { Text = "search" };
				var handler = CreateSearchBarHandler(searchBar, material3);
				Assert.False(searchBar.IsFocused);
				Assert.True(IsClearButtonVisible(handler));
			});
		}

		[Theory]
		[InlineData(false, false, nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility))]
		[InlineData(false, true, nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility))]
		[InlineData(true, false, nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility))]
		[InlineData(true, true, nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility))]
		[InlineData(false, true, nameof(ISearchBar.IsReadOnly))]
		[InlineData(true, true, nameof(ISearchBar.IsReadOnly))]
		[InlineData(false, true, nameof(ISearchBar.Keyboard))]
		[InlineData(true, true, nameof(ISearchBar.Keyboard))]
		[InlineData(false, true, null)]
		[InlineData(true, true, null)]
		public Task PrependedVisibilityMapperHandlesAttachmentChanges(bool material3, bool disconnect, string property) =>
			InvokeOnMainThreadAsync(() =>
			{
				const string key = nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility);
				var original = new Controls.SearchBar { Text = "search", ClearButtonVisibility = ClearButtonVisibility.PlatformDefault };
				var replacement = new Controls.SearchBar { Text = original.Text, ClearButtonVisibility = ClearButtonVisibility.Never };
				bool changeAttachment = false;

				IViewHandler handler;
				if (material3)
				{
					var previousMapper = SearchBarHandler2.Mapper;
					var mapper = new PropertyMapper<ISearchBar, SearchBarHandler2>(previousMapper);
					mapper.PrependToMapping(key, (current, _) => ChangeAttachment(current));
					try
					{
						SearchBarHandler2.Mapper = mapper;
						handler = new SearchBarHandler2();
					}
					finally
					{
						SearchBarHandler2.Mapper = previousMapper;
					}
				}
				else
				{
					var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
					mapper.PrependToMapping(key, (current, _) => ChangeAttachment(current));
					handler = new SearchBarHandler(mapper);
				}

				InitializeViewHandler(original, handler);
				if (handler is SearchBarHandler2 materialHandler)
					materialHandler.PlatformView.EndIconVisible = true;
				else
					Assert.IsAssignableFrom<ImageView>(((SearchView)handler.PlatformView).GetCancelButton()).Visibility = ViewStates.Visible;
				Assert.True(IsClearButtonVisible(handler));

				changeAttachment = true;
				if (property is null)
					handler.SetVirtualView(replacement);
				else
					handler.UpdateValue(property);

				if (disconnect)
				{
					Assert.Null(handler.PlatformView);
					Assert.Null(handler.VirtualView);
				}
				else
				{
					Assert.Same(replacement, handler.VirtualView);
					Assert.False(IsClearButtonVisible(handler));
				}

				void ChangeAttachment(IViewHandler current)
				{
					if (!changeAttachment)
						return;

					changeAttachment = false;
					if (disconnect)
						current.DisconnectHandler();
					else
						current.SetVirtualView(replacement);
				}
			});

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public Task Material2QueryWritePreservesReplacementSelection(bool useControlsMapper, bool truncateQuery) =>
			InvokeOnMainThreadAsync(() =>
			{
				const string originalText = "original query";
				var updatedText = truncateQuery ? "orig" : "updated query";
				ISearchBar searchBar = useControlsMapper
					? new Controls.SearchBar { Text = originalText }
					: new SearchBarVisibilityStub { Text = originalText };
				ISearchBar replacement = useControlsMapper
					? new Controls.SearchBar { Text = updatedText }
					: new SearchBarVisibilityStub { Text = updatedText };
				var replaceOnMapping = false;
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper)
				{
					[nameof(ISearchBar.Text)] = useControlsMapper
						? (handler, view) => Controls.SearchBar.MapText(handler, Assert.IsType<Controls.SearchBar>(view))
						: SearchBarHandler.MapText,
				};
				mapper.AppendToMapping(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility), (handler, view) =>
				{
					if (!replaceOnMapping || !ReferenceEquals(view, searchBar))
						return;

					replaceOnMapping = false;
					handler.SetVirtualView(replacement);
					replacement.CursorPosition = 1;
					replacement.SelectionLength = 2;
					handler.UpdateValue(nameof(ISearchBar.CursorPosition));
					handler.UpdateValue(nameof(ISearchBar.SelectionLength));
				});
				var handler = new SearchBarHandler(mapper);
				InitializeViewHandler(searchBar, handler);
				var editor = Assert.IsAssignableFrom<EditText>(handler.QueryEditor);
				Assert.False(editor.HasFocus);

				replaceOnMapping = true;
				if (truncateQuery)
				{
					Assert.IsType<SearchBarVisibilityStub>(searchBar).MaxLength = updatedText.Length;
					handler.UpdateValue(nameof(ISearchBar.MaxLength));
				}
				else
					searchBar.Text = updatedText;

				Assert.Same(replacement, handler.VirtualView);
				Assert.Same(editor, handler.QueryEditor);
				Assert.Equal(updatedText, editor.Text);
				Assert.Equal((1, 3), (editor.SelectionStart, editor.SelectionEnd));
			});

		[Fact]
		public async Task Material2LayoutPreservesAppendedClearButtonVisibility()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new SearchBarVisibilityStub { Text = "search" };
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				var calls = 0;
				mapper.AppendToMapping(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility), (handler, _) =>
				{
					calls++;
					Assert.IsAssignableFrom<ImageView>(handler.PlatformView.GetCancelButton()).Visibility = ViewStates.Visible;
				});
				var handler = new SearchBarHandler(mapper);
				InitializeViewHandler(searchBar, handler);

				var native = handler.PlatformView;
				var button = Assert.IsAssignableFrom<ImageView>(native.GetCancelButton());
				Assert.False(searchBar.IsFocused);
				Assert.Equal(ViewStates.Visible, button.Visibility);
				var callsBeforeLayout = calls;
				var spec = View.MeasureSpec.MakeMeasureSpec(300, MeasureSpecMode.Exactly);
				native.Measure(spec, spec);
				native.Layout(0, 0, 300, 300);
				Assert.Equal(ViewStates.Visible, button.Visibility);
				Assert.Equal(callsBeforeLayout, calls);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ReusedHandlerSynchronizesTheClearButtonWithNativeFocus(bool material3, bool useFreshHandler)
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var searchBar = new SearchBarVisibilityStub { Text = "original" };
				var replacement = new SearchBarVisibilityStub { Text = "replacement" };
				var handler = CreateSearchBarHandler(searchBar, material3);
				var editor = GetQueryEditText(handler);
				using var layout = new LinearLayout(MauiContext.Context) { Orientation = Orientation.Vertical };
				using var focusTarget = new Button(MauiContext.Context) { FocusableInTouchMode = true };
				layout.AddView(focusTarget, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 150));
				layout.AddView(Assert.IsAssignableFrom<View>(handler.PlatformView),
					new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 150));

				await layout.AttachAndRun(async () =>
				{
					Assert.True(editor.RequestFocus());
					await AssertEventually(() => searchBar.IsFocused && IsClearButtonVisible(handler));
					Assert.False(replacement.IsFocused);

					handler.SetVirtualView(replacement);

					Assert.True(editor.HasFocus);
					Assert.True(replacement.IsFocused);
					Assert.True(IsClearButtonVisible(handler));

					Assert.True(focusTarget.RequestFocus());
					await AssertEventually(() => !editor.HasFocus && !replacement.IsFocused && !IsClearButtonVisible(handler));
					Assert.True(searchBar.IsFocused);

					if (useFreshHandler)
					{
						var freshHandler = CreateSearchBarHandler(searchBar, material3);
						Assert.False(GetQueryEditText(freshHandler).HasFocus);
						Assert.False(searchBar.IsFocused);
						Assert.False(IsClearButtonVisible(freshHandler));
						return;
					}

					handler.SetVirtualView(searchBar);

					Assert.True(focusTarget.HasFocus);
					Assert.False(editor.HasFocus);
					Assert.False(searchBar.IsFocused);
					Assert.False(IsClearButtonVisible(handler));
				});
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReusedUnfocusedHandlerKeepsTheClearButtonHidden(bool material3)
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var searchBar = new SearchBarVisibilityStub { Text = "original" };
				var replacement = new SearchBarVisibilityStub { Text = "replacement" };
				var handler = CreateSearchBarHandler(searchBar, material3);
				var editor = GetQueryEditText(handler);
				using var layout = new LinearLayout(MauiContext.Context) { Orientation = Orientation.Vertical };
				using var focusTarget = new Button(MauiContext.Context) { FocusableInTouchMode = true };
				layout.AddView(focusTarget, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 150));
				layout.AddView(Assert.IsAssignableFrom<View>(handler.PlatformView),
					new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 150));

				await layout.AttachAndRun(async () =>
				{
					Assert.True(focusTarget.RequestFocus());
					await AssertEventually(() => focusTarget.HasFocus && !editor.HasFocus &&
						!searchBar.IsFocused && !IsClearButtonVisible(handler));

					handler.SetVirtualView(replacement);

					Assert.Same(editor, GetQueryEditText(handler));
					Assert.Equal("replacement", editor.Text);
					Assert.True(focusTarget.HasFocus);
					Assert.False(editor.HasFocus);
					Assert.False(replacement.IsFocused);
					Assert.False(IsClearButtonVisible(handler));
				});
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ClearButtonVisibilityDoesNotCopyLongNativeQuery(bool material3) =>
			InvokeOnMainThreadAsync(async () =>
			{
				const int iterations = 32;
				var query = new string('x', 4096);
				var searchBar = new SearchBarVisibilityStub { Text = query };
				var handler = CreateSearchBarHandler(searchBar, material3);
				var editor = GetQueryEditText(handler);
				await ((View)handler.PlatformView).AttachAndRun(async () =>
				{
					Assert.True(editor.RequestFocus());
					await AssertEventually(() => searchBar.IsFocused && IsClearButtonVisible(handler));
					Assert.Equal(query.Length, editor.Length());
					const string key = nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility);

					for (int i = 0; i < iterations; i++)
						handler.UpdateValue(key);

					var before = GC.GetAllocatedBytesForCurrentThread();
					for (int i = 0; i < iterations; i++)
						handler.UpdateValue(key);
					var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

					Assert.True(allocated < iterations * query.Length,
						$"Visibility remapped {iterations} times and allocated {allocated} bytes.");
				});
			});

		[Theory]
		[InlineData(false, ClearButtonVisibility.Never)]
		[InlineData(false, ClearButtonVisibility.WhileEditing)]
		[InlineData(true, ClearButtonVisibility.Never)]
		[InlineData(true, ClearButtonVisibility.WhileEditing)]
		public async Task ClearButtonVisibilityFollowsRuntimeChanges(bool material3, ClearButtonVisibility visibility)
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var searchBar = new Controls.SearchBar { Text = "search", ClearButtonVisibility = visibility };
				var handler = CreateSearchBarHandler(searchBar, material3);
				var editor = GetQueryEditText(handler);
				using var layout = new LinearLayout(MauiContext.Context) { Orientation = Orientation.Vertical };
				using var focusTarget = new Button(MauiContext.Context) { FocusableInTouchMode = true };
				layout.AddView(focusTarget, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 150));
				layout.AddView(Assert.IsAssignableFrom<View>(handler.PlatformView),
					new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 150));

				await layout.AttachAndRun(async () =>
				{
					Assert.True(focusTarget.RequestFocus());
					await AssertEventually(() => !searchBar.IsFocused && !IsClearButtonVisible(handler));

					Assert.True(editor.RequestFocus());
					await AssertEventually(() => searchBar.IsFocused &&
						IsClearButtonVisible(handler) == (visibility == ClearButtonVisibility.WhileEditing));

					searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
					Assert.False(IsClearButtonVisible(handler));

					editor.Text = "typed";
					await AssertEventually(() => searchBar.Text == "typed" && !IsClearButtonVisible(handler));

					searchBar.ClearButtonVisibility = ClearButtonVisibility.WhileEditing;
					Assert.True(IsClearButtonVisible(handler));
					Assert.Equal("typed", editor.Text);

					Assert.True(focusTarget.RequestFocus());
					await AssertEventually(() => !searchBar.IsFocused && !IsClearButtonVisible(handler));

					Assert.True(editor.RequestFocus());
					await AssertEventually(() => searchBar.IsFocused && IsClearButtonVisible(handler));

					searchBar.Text = string.Empty;
					Assert.False(IsClearButtonVisible(handler));
					searchBar.Text = null;
					Assert.False(IsClearButtonVisible(handler));
					searchBar.Text = " ";
					Assert.True(IsClearButtonVisible(handler));

					searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
					searchBar.Text = "again";
					Assert.False(IsClearButtonVisible(handler));

					Assert.True(focusTarget.RequestFocus());
					await AssertEventually(() => !searchBar.IsFocused);
					searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
					Assert.True(IsClearButtonVisible(handler));
					searchBar.Text = string.Empty;
					Assert.False(IsClearButtonVisible(handler));
				});
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task Material3FocusPreservesNativeEndIconVisibility(bool hasVisibilityProperty) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var visibilityStub = hasVisibilityProperty
					? new SearchBarVisibilityStub { ClearButtonVisibility = ClearButtonVisibility.PlatformDefault }
					: null;
				SearchBarStub searchBar = visibilityStub ?? new SearchBarStub();
				searchBar.Text = "search";
				var handler = Assert.IsType<SearchBarHandler2>(CreateSearchBarHandler(searchBar, material3: true));
				var native = handler.PlatformView;
				var editor = GetQueryEditText(handler);
				using var layout = new LinearLayout(MauiContext.Context) { Orientation = Orientation.Vertical };
				using var focusTarget = new Button(MauiContext.Context) { FocusableInTouchMode = true };
				layout.AddView(focusTarget);
				layout.AddView(native);

				await layout.AttachAndRun(async () =>
				{
					Assert.True(focusTarget.RequestFocus());
					await AssertEventually(() => focusTarget.HasFocus);
					native.EndIconVisible = false;

					Assert.True(editor.RequestFocus());
					await AssertEventually(() => searchBar.IsFocused);
					Assert.False(native.EndIconVisible);

					if (visibilityStub is not null)
					{
						const string visibilityKey = nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility);
						visibilityStub.ClearButtonVisibility = ClearButtonVisibility.WhileEditing;
						handler.UpdateValue(visibilityKey);
						Assert.True(native.EndIconVisible);
						visibilityStub.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
						handler.UpdateValue(visibilityKey);
						Assert.False(native.EndIconVisible);

						visibilityStub.ClearButtonVisibility = ClearButtonVisibility.Never;
						handler.UpdateValue(visibilityKey);
						native.EndIconVisible = true;
						handler.UpdateValue(visibilityKey);
						Assert.False(native.EndIconVisible);
						visibilityStub.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
						handler.UpdateValue(visibilityKey);
						Assert.True(native.EndIconVisible);
						native.EndIconVisible = false;
					}

					Assert.True(focusTarget.RequestFocus());
					await AssertEventually(() => !searchBar.IsFocused);
					Assert.False(native.EndIconVisible);

					editor.Text = "changed";
					await AssertEventually(() => searchBar.Text == "changed" && native.EndIconVisible);
				});
			});

		// Regression tests for https://github.com/dotnet/maui/issues/30779
		// SearchBar.CursorPosition and SelectionLength were not updated when the user typed

		[Fact(DisplayName = "CursorPosition Updates After SetQuery (Issue 30779)")]
		public async Task CursorPositionUpdatesAfterSetQuery()
		{
			var searchBar = new SearchBarStub();

			await AttachAndRun(searchBar, async (handler) =>
			{
				// Simulate user typing by calling the native SetQuery method
				var searchView = GetNativeSearchBar(handler);
				searchView.SetQuery("Hello", false);

				// The fix uses Post() to defer cursor reads (SearchView timing quirk: setQuery()
				// calls setText() before setSelection()). Wait for the deferred update.
				await AssertEventually(() => searchBar.CursorPosition == 5);
			});

			// After SetQuery("Hello"), cursor should be at position 5 (end of text),
			// not stuck at 0 as it was before the fix
			Assert.Equal(5, searchBar.CursorPosition);
		}

		[Fact(DisplayName = "SelectionLength Updates When Text Is Selected Natively (Issue 30779)")]
		public async Task SelectionLengthUpdatesWhenTextIsSelectedNatively()
		{
			var searchBar = new SearchBarStub { Text = "Hello World" };

			await AttachAndRun(searchBar, async (handler) =>
			{
				var control = GetNativeSearchBar(handler);
				var editText = control.GetChildrenOfType<EditText>().FirstOrDefault();

				// Simulate a native selection gesture: set native selection then trigger
				// the handler's selection-change reader (mirrors what touch/key listeners do).
				editText?.SetSelection(0, 5);
				handler.OnQueryEditorSelectionChanged();

				// The fix uses Post() to defer cursor reads; wait for the deferred update.
				await AssertEventually(() => searchBar.SelectionLength == 5);
			});

			// Selection of 5 characters starting at position 0 should be reflected in the VirtualView
			Assert.Equal(0, searchBar.CursorPosition);
			Assert.Equal(5, searchBar.SelectionLength);
		}

		[Fact(DisplayName = "CursorPosition Set Programmatically Updates Native Cursor (Issue 30779)")]
		public async Task CursorPositionSetProgrammaticallyUpdatesNativeCursor()
		{
			var searchBar = new SearchBarStub { Text = "Hello World" };

			await AttachAndRun(searchBar, async (handler) =>
			{
				var control = GetNativeSearchBar(handler);
				var editText = control.GetChildrenOfType<EditText>().FirstOrDefault();

				// Set cursor position via MAUI property (programmatic MAUI → native direction).
				// UpdateCursorSelection uses Post() when EditText is focused, deferring SetSelection
				// to the next UI cycle — use AssertEventually to wait for it.
				searchBar.CursorPosition = 3;
				SearchBarHandler.MapCursorPosition(handler, searchBar);

				await AssertEventually(() => editText?.SelectionStart == 3);
			});
		}

		[Fact(DisplayName = "SelectionLength Updates When Text Is Selected Via Keyboard (Issue 30779)")]
		public async Task SelectionLengthUpdatesWhenTextIsSelectedViaKeyboard()
		{
			var searchBar = new SearchBarStub { Text = "Hello World" };

			await AttachAndRun(searchBar, async (handler) =>
			{
				var control = GetNativeSearchBar(handler);
				var editText = control.GetChildrenOfType<EditText>().FirstOrDefault();

				// Simulate Shift+Arrow keyboard selection:
				// 1. Set the native selection as if the user had selected with Shift+Arrow
				editText?.SetSelection(0, 5);

				// 2. Dispatch a DpadRight KEY_UP which triggers QueryEditorKeyListener.
				//    The listener checks IsNavigationKey() — arrow/Home/End/PageUp/Down are
				//    the keys that actually fire OnQueryEditorSelectionChanged(). Modifier-only
				//    keys like ShiftLeft are intentionally ignored by the listener.
				//    Using only KEY_UP (no preceding KEY_DOWN) means the EditText won't
				//    modify the selection; our listener just reads the current state.
				if (editText != null)
				{
					var keyEvent = new KeyEvent(KeyEventActions.Up, Keycode.DpadRight);
					editText.DispatchKeyEvent(keyEvent);
				}

				// QueryEditorKeyListener.OnKey fires on ACTION_UP and schedules a Post() read.
				await AssertEventually(() => searchBar.SelectionLength == 5);
			});

			Assert.Equal(0, searchBar.CursorPosition);
			Assert.Equal(5, searchBar.SelectionLength);
		}

		[Fact(DisplayName = "ReturnType Initializes Correctly")]
		public async Task ReturnTypeInitializesCorrectly()
		{
			var xplatReturnType = ReturnType.Next;
			var entry = new SearchBarStub()
			{
				Text = "Test",
				ReturnType = xplatReturnType
			};

			ImeAction expectedValue = ImeAction.Next;

			var values = await GetValueAsync(entry, (handler) =>
			{
				return new
				{
					ViewValue = entry.ReturnType,
					PlatformViewValue = GetNativeReturnType(handler)
				};
			});

			Assert.Equal(xplatReturnType, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue);
		}

		[Fact(DisplayName = "PlaceholderColor Initializes Correctly")]
		public async Task PlaceholderColorInitializesCorrectly()
		{
			var searchBar = new SearchBarStub()
			{
				Placeholder = "Test",
				PlaceholderColor = Colors.Yellow
			};

			await ValidatePropertyInitValue(searchBar, () => searchBar.PlaceholderColor, GetNativePlaceholderColor, searchBar.PlaceholderColor);
		}

		[Fact(DisplayName = "Horizontal TextAlignment Initializes Correctly")]
		public async Task HorizontalTextAlignmentInitializesCorrectly()
		{
			var xplatHorizontalTextAlignment = TextAlignment.End;

			var searchBarStub = new SearchBarStub()
			{
				Text = "Test",
				HorizontalTextAlignment = xplatHorizontalTextAlignment
			};

			global::Android.Views.TextAlignment expectedValue = global::Android.Views.TextAlignment.ViewEnd;

			var values = await GetValueAsync(searchBarStub, (handler) =>
			{
				return new
				{
					ViewValue = searchBarStub.HorizontalTextAlignment,
					PlatformViewValue = GetNativeHorizontalTextAlignment(handler)
				};
			});

			Assert.Equal(xplatHorizontalTextAlignment, values.ViewValue);
			values.PlatformViewValue.AssertHasFlag(expectedValue);
		}

		[Fact(DisplayName = "Vertical TextAlignment Initializes Correctly")]
		public async Task VerticalTextAlignmentInitializesCorrectly()
		{
			var xplatVerticalTextAlignment = TextAlignment.End;

			var searchBarStub = new SearchBarStub()
			{
				Text = "Test",
				VerticalTextAlignment = xplatVerticalTextAlignment
			};

			global::Android.Views.GravityFlags expectedValue = global::Android.Views.GravityFlags.Bottom;

			var values = await GetValueAsync(searchBarStub, (handler) =>
			{
				return new
				{
					ViewValue = searchBarStub.VerticalTextAlignment,
					PlatformViewValue = GetNativeVerticalTextAlignment(handler)
				};
			});

			Assert.Equal(xplatVerticalTextAlignment, values.ViewValue);
			values.PlatformViewValue.AssertHasFlag(expectedValue);
		}

		[Fact(DisplayName = "CharacterSpacing Initializes Correctly")]
		public async Task CharacterSpacingInitializesCorrectly()
		{
			var xplatCharacterSpacing = 4;

			var searchBar = new SearchBarStub()
			{
				CharacterSpacing = xplatCharacterSpacing,
				Text = "Test"
			};

			float expectedValue = searchBar.CharacterSpacing.ToEm();

			var values = await GetValueAsync(searchBar, (handler) =>
			{
				return new
				{
					ViewValue = searchBar.CharacterSpacing,
					PlatformViewValue = GetNativeCharacterSpacing(handler)
				};
			});

			Assert.Equal(xplatCharacterSpacing, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue, EmCoefficientPrecision);
		}

		[Fact]
		public async Task SearchViewHasEditTextChild()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new SearchView(MauiContext.Context);

				var editText = view.GetFirstChildOfType<EditText>();

				Assert.NotNull(editText);
			});
		}

		[Fact]
		public async Task SearchBarTakesFullWidthByDefault()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var layout = new LayoutStub()
				{
					Width = 500
				};

				var searchbar = new SearchBarStub
				{
					Text = "My Search Term",
				};

				layout.Add(searchbar);

				var layoutHandler = CreateHandler(layout);
				await layoutHandler.PlatformView.AttachAndRun(() =>
				{
					var layoutSize = layout.Measure(double.PositiveInfinity, double.PositiveInfinity);
					var rect = new Rect(0, 0, layoutSize.Width, layoutSize.Height);
					var searchbarSize = searchbar.Measure(rect.Width, rect.Height);

					Assert.Equal(layoutSize.Width, searchbarSize.Width);
				});
			});
		}

		double GetInputFieldHeight(SearchBarHandler searchBarHandler)
		{
			var control = GetNativeSearchBar(searchBarHandler);
			var editText = control.GetChildrenOfType<EditText>().FirstOrDefault();
			return MauiContext.Context.FromPixels((double)editText.MeasuredHeight);
		}


		static SearchView GetNativeSearchBar(SearchBarHandler searchBarHandler) =>
			searchBarHandler.PlatformView;

		string GetNativeText(SearchBarHandler searchBarHandler) =>
			GetNativeSearchBar(searchBarHandler).Query;

		ImeAction GetNativeReturnType(SearchBarHandler searchBarHandler) =>
			// Mask out ImeFlags (e.g., NoFullscreen) so only the action bits are compared.
			// ImeOptions may contain 0x02000000 (NoFullscreen) OR'd with the action value
			// since PR #35197 sets that flag to prevent full-screen extract mode in landscape.
			(ImeAction)((int)GetNativeSearchBar(searchBarHandler).ImeOptions & (int)ImeAction.ImeMaskAction);

		static void SetNativeText(SearchBarHandler searchBarHandler, string text) =>
			GetNativeSearchBar(searchBarHandler).SetQuery(text, false);


		static int GetCursorStartPosition(SearchBarHandler searchBarHandler)
		{
			var control = GetNativeSearchBar(searchBarHandler);
			var editText = control.GetChildrenOfType<EditText>().FirstOrDefault();
			return editText.SelectionStart;
		}

		static void UpdateCursorStartPosition(SearchBarHandler searchBarHandler, int position)
		{
			var control = GetNativeSearchBar(searchBarHandler);
			var editText = control.GetChildrenOfType<EditText>().FirstOrDefault();
			editText.SetSelection(position);
		}

		Color GetNativeTextColor(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().FirstOrDefault();

			if (editText != null)
			{
				int currentTextColorInt = editText.CurrentTextColor;
				AColor currentTextColor = new AColor(currentTextColorInt);
				return currentTextColor.ToColor();
			}

			return Colors.Transparent;
		}

		global::Android.Views.TextAlignment GetNativeHorizontalTextAlignment(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().First();
			return editText.TextAlignment;
		}

		global::Android.Views.GravityFlags GetNativeVerticalTextAlignment(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().First();
			return editText.Gravity;
		}

		string GetNativePlaceholder(SearchBarHandler searchBarHandler) =>
			GetNativeSearchBar(searchBarHandler).QueryHint;

		Color GetNativePlaceholderColor(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().FirstOrDefault();

			if (editText != null)
			{
				int currentHintTextColor = editText.CurrentHintTextColor;
				AColor currentPlaceholderColorr = new AColor(currentHintTextColor);
				return currentPlaceholderColorr.ToColor();
			}

			return Colors.Transparent;
		}

		double GetNativeCharacterSpacing(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().FirstOrDefault();

			if (editText != null)
			{
				return editText.LetterSpacing;
			}

			return -1;
		}

		global::Android.Views.TextAlignment GetNativeTextAlignment(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().First();
			return editText.TextAlignment;
		}

		bool GetNativeIsReadOnly(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().First();

			if (editText is null)
				return false;

			return !editText.OnCheckIsTextEditor();
		}

		bool GetNativeIsNumericKeyboard(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().First();

			if (editText is null)
				return false;

			var inputTypes = editText.InputType;

			return editText.KeyListener is NumberKeyListener
				&& (inputTypes.HasFlag(InputTypes.NumberFlagDecimal) && inputTypes.HasFlag(InputTypes.ClassNumber) && inputTypes.HasFlag(InputTypes.NumberFlagSigned));
		}

		bool GetNativeIsChatKeyboard(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().First();

			if (editText is null)
				return false;

			var inputTypes = editText.InputType;

			return inputTypes.HasFlag(InputTypes.ClassText) && inputTypes.HasFlag(InputTypes.TextFlagCapSentences) && inputTypes.HasFlag(InputTypes.TextFlagAutoComplete);
		}

		bool GetNativeIsEmailKeyboard(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().First();

			if (editText is null)
				return false;

			var inputTypes = editText.InputType;

			return (inputTypes.HasFlag(InputTypes.ClassText) && inputTypes.HasFlag(InputTypes.TextVariationEmailAddress));
		}

		bool GetNativeIsTelephoneKeyboard(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().First();

			if (editText is null)
				return false;

			var inputTypes = editText.InputType;

			return inputTypes.HasFlag(InputTypes.ClassPhone);
		}

		bool GetNativeIsUrlKeyboard(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().First();

			if (editText is null)
				return false;

			var inputTypes = editText.InputType;

			return inputTypes.HasFlag(InputTypes.ClassText) && inputTypes.HasFlag(InputTypes.TextVariationUri);
		}

		bool GetNativeIsTextKeyboard(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().First();

			if (editText is null)
				return false;

			var inputTypes = editText.InputType;

			return inputTypes.HasFlag(InputTypes.ClassText) && inputTypes.HasFlag(InputTypes.TextFlagCapSentences) && inputTypes.HasFlag(InputTypes.TextFlagAutoComplete);
		}

		bool GetNativeIsTextPredictionEnabled(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().First();

			if (editText is null)
				return false;

			var inputTypes = editText.InputType;

			return inputTypes.HasFlag(InputTypes.TextFlagAutoCorrect);
		}

		bool GetNativeIsSpellCheckEnabled(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var editText = searchView.GetChildrenOfType<EditText>().First();

			if (editText is null)
				return false;

			var inputTypes = editText.InputType;

			return !inputTypes.HasFlag(InputTypes.TextFlagNoSuggestions);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task SoftInputCanBeShownAgainAfterHiding(bool material3) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var searchBar = new SearchBarStub();
				var handler = CreateSearchBarHandler(searchBar, material3);
				var platformView = (View)handler.PlatformView;
				var queryEditor = GetQueryEditText(handler);

				await platformView.AttachAndRun(async () =>
				{
					// Reacquire focus through the handler without replacing SearchView's query focus listener.
					platformView.ClearFocus();
					handler.Invoke(nameof(IView.Focus), new FocusRequest());
					await AssertEventually(() => searchBar.IsFocused && queryEditor.IsFocused, timeout: 3000);
					queryEditor.ShowSoftInput();
					await queryEditor.WaitForKeyboardToShow(timeout: 3000);

					for (var i = 0; i < 2; i++)
					{
						await searchBar.HideSoftInputAsync(default);
						await queryEditor.WaitForKeyboardToHide(timeout: 3000);
						Assert.True(searchBar.IsFocused);

						Assert.True(await searchBar.ShowSoftInputAsync(default));
						await queryEditor.WaitForKeyboardToShow(timeout: 3000);
					}

					await queryEditor.HideKeyboardForView(timeout: 3000);
				});
			});
	}
}
