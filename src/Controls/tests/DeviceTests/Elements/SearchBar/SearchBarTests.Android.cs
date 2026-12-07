using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Android.Views.InputMethods;
using Android.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using SearchView = AndroidX.AppCompat.Widget.SearchView;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SearchBarTests
	{
		[Fact]
		public Task Material3NativeSearchBarSelectionWinsOverPendingCursorPosition() =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new BatchingSearchBar { Text = "abcdef" };
				var nativeEditor = Assert.IsAssignableFrom<EditText>(CreateHandler<SearchBarHandler2>(searchBar).PlatformView.EditText);
				Assert.False(nativeEditor.HasFocus);
				nativeEditor.SetSelection(0);

				searchBar.BatchBegin();
				searchBar.CursorPosition = 2;
				Assert.Equal(0, nativeEditor.SelectionStart);
				nativeEditor.SetSelection(4);
				searchBar.BatchCommit();

				Assert.Equal(4, searchBar.CursorPosition);
				Assert.Equal(4, nativeEditor.SelectionStart);

				nativeEditor.SetSelection(1, 3);
				Assert.Equal(1, searchBar.CursorPosition);
				Assert.Equal(2, searchBar.SelectionLength);
			});

		[Fact]
		public Task Material3EditorActionStopsWhenPendingMappingDisconnectsSearchBar() =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new BatchingSearchBar
				{
					ReturnType = ReturnType.Done,
					TestMapper = new()
					{
						[nameof(SearchBar.Opacity)] = (handler, view) =>
						{
							if (view.Opacity == 0.5)
								handler.DisconnectHandler();
						}
					}
				};
				var handler = CreateHandler<SearchBarHandler2>(searchBar);
				var queryEditor = Assert.IsAssignableFrom<EditText>(handler.PlatformView.EditText);
				var submitted = false;
				searchBar.SearchButtonPressed += (_, _) => submitted = true;

				searchBar.BatchBegin();
				searchBar.Opacity = 0.5;
				Assert.Same(handler, searchBar.Handler);
				queryEditor.OnEditorAction(ImeAction.Done);
				Assert.Null(searchBar.Handler);
				searchBar.BatchCommit();
				Assert.False(submitted);
			});

		[Fact]
		public Task MaxLengthOnlyBatchTruncatesSearchBarText() =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new BatchingSearchBar { Text = "original" };
				var nativeSearchBar = GetPlatformControl(CreateHandler<SearchBarHandler>(searchBar));
				AssertMaxLengthOnlyBatchTruncatesText(searchBar, () => nativeSearchBar.Query);
			});

		[Fact]
		public Task Material3FocusLossStopsWhenPendingMappingDisconnectsSearchBar()
		{
			var searchBar = new BatchingSearchBar
			{
				TestMapper = new()
				{
					[nameof(SearchBar.Opacity)] = (handler, view) =>
					{
						if (view.Opacity == 0.5)
							handler.DisconnectHandler();
					}
				}
			};

			return AttachAndRun<SearchBarHandler2>(searchBar, async handler =>
			{
				var nativeEditor = Assert.IsAssignableFrom<EditText>(handler.PlatformView.EditText);
				nativeEditor.RequestFocus();
				await nativeEditor.WaitForFocused();
				Assert.True(searchBar.IsFocused);

				searchBar.BatchBegin();
				searchBar.Opacity = 0.5;
				Assert.Same(handler, searchBar.Handler);
				nativeEditor.ClearFocus();
				Assert.Null(searchBar.Handler);
				searchBar.BatchCommit();
			});
		}

		[Fact]
		public Task Material3SelectionCallbackStopsWhenPendingMappingDisconnectsSearchBar() =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new BatchingSearchBar
				{
					Text = "original",
					TestMapper = new()
					{
						[nameof(SearchBar.Opacity)] = (handler, view) =>
						{
							if (view.Opacity == 0.5)
								handler.DisconnectHandler();
						}
					}
				};
				var handler = CreateHandler<SearchBarHandler2>(searchBar);
				var nativeSearchBar = Assert.IsAssignableFrom<EditText>(handler.PlatformView.EditText);
				nativeSearchBar.SetSelection(0);
				Assert.Equal(0, searchBar.CursorPosition);

				searchBar.BatchBegin();
				searchBar.Opacity = 0.5;
				Assert.Same(handler, searchBar.Handler);
				nativeSearchBar.SetSelection(1);
				Assert.Null(searchBar.Handler);
				searchBar.BatchCommit();

				Assert.Equal(0, searchBar.CursorPosition);
			});

		[Fact]
		public Task Material3TextCallbackStopsWhenPendingMappingDisconnectsSearchBar() =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new BatchingSearchBar
				{
					Text = "original",
					TestMapper = new()
					{
						[nameof(SearchBar.Opacity)] = (handler, view) =>
						{
							if (view.Opacity == 0.5)
								handler.DisconnectHandler();
						}
					}
				};
				var handler = CreateHandler<SearchBarHandler2>(searchBar);
				var nativeSearchBar = Assert.IsAssignableFrom<EditText>(handler.PlatformView.EditText);
				nativeSearchBar.SetSelection(0);

				searchBar.BatchBegin();
				searchBar.Opacity = 0.5;
				Assert.Same(handler, searchBar.Handler);
				using var replacement = new Java.Lang.String("n");
				nativeSearchBar.EditableText.Replace(1, 2, replacement);

				Assert.Null(searchBar.Handler);
				Assert.Equal("oniginal", searchBar.Text);
				searchBar.BatchCommit();
			});

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task Material3MappingKeepsFeedbackForUnqueuedSearchBarSelection(bool batchText) =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new BatchingSearchBar
				{
					Text = "original",
					TestMapper = new()
					{
						[nameof(SearchBar.Text)] = static (handler, view) => SearchBar.MapText((SearchBarHandler2)handler, view),
						// Collapse the native selection without a managed clamping write.
						[nameof(SearchBar.CursorPosition)] = static (handler, view) =>
						{
							var materialHandler = (SearchBarHandler2)handler;
							if (materialHandler.PlatformView.EditText is EditText editText &&
								editText.SelectionStart != view.CursorPosition)
							{
								SearchBarHandler2.MapCursorPosition(materialHandler, view);
								editText.SetSelection(view.CursorPosition);
							}
						}
					}
				};
				var nativeSearchBar = Assert.IsAssignableFrom<EditText>(CreateHandler<SearchBarHandler2>(searchBar).PlatformView.EditText);
				Assert.False(nativeSearchBar.HasFocus);
				nativeSearchBar.SetSelection(1, 3);
				Assert.Equal(1, searchBar.CursorPosition);
				Assert.Equal(2, searchBar.SelectionLength);

				searchBar.BatchBegin();
				if (batchText)
					searchBar.Text = "abcdef";
				else
					searchBar.CursorPosition = 4;
				searchBar.BatchCommit();

				int expectedCursorPosition = batchText ? 6 : 4;
				Assert.Equal(expectedCursorPosition, nativeSearchBar.SelectionStart);
				Assert.Equal(0, nativeSearchBar.GetSelectedTextLength());
				Assert.Equal(expectedCursorPosition, searchBar.CursorPosition);
				Assert.Equal(0, searchBar.SelectionLength);
			});

		[Fact]
		public Task Material3TextMappingKeepsSelectionLengthFeedbackWithPendingCursor() =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new BatchingSearchBar
				{
					Text = "original",
					TestMapper = new()
					{
						[nameof(SearchBar.Text)] = static (handler, view) => SearchBar.MapText((SearchBarHandler2)handler, view)
					}
				};
				var nativeSearchBar = Assert.IsAssignableFrom<EditText>(CreateHandler<SearchBarHandler2>(searchBar).PlatformView.EditText);
				Assert.False(nativeSearchBar.HasFocus);
				nativeSearchBar.SetSelection(1, 3);
				Assert.Equal(1, searchBar.CursorPosition);
				Assert.Equal(2, searchBar.SelectionLength);

				searchBar.BatchBegin();
				searchBar.Text = "abcdef";
				searchBar.CursorPosition = 2;
				searchBar.BatchCommit();

				Assert.Equal(2, nativeSearchBar.SelectionStart);
				Assert.Equal(0, nativeSearchBar.GetSelectedTextLength());
				Assert.Equal(2, searchBar.CursorPosition);
				Assert.Equal(0, searchBar.SelectionLength);
			});

		[Fact]
		public Task Material3TextMappingPreservesPendingSearchBarSelection() =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new BatchingSearchBar
				{
					Text = "a",
					TestMapper = new()
					{
						// Exercise the Controls mapping without changing the process-wide Material3 switch.
						[nameof(SearchBar.Text)] = static (handler, view) => SearchBar.MapText((SearchBarHandler2)handler, view)
					}
				};
				var nativeSearchBar = Assert.IsAssignableFrom<EditText>(CreateHandler<SearchBarHandler2>(searchBar).PlatformView.EditText);
				Assert.False(nativeSearchBar.HasFocus);

				searchBar.BatchBegin();
				searchBar.Text = "abcdef";
				searchBar.CursorPosition = 2;
				searchBar.SelectionLength = 2;
				Assert.Equal("a", nativeSearchBar.Text);
				searchBar.BatchCommit();

				Assert.Equal("abcdef", nativeSearchBar.Text);
				Assert.Equal(2, searchBar.CursorPosition);
				Assert.Equal(2, searchBar.SelectionLength);
				Assert.Equal(2, nativeSearchBar.SelectionStart);
				Assert.Equal(2, nativeSearchBar.GetSelectedTextLength());
			});

		[Fact]
		public Task Material3KeyboardStopsWhenPendingMaxLengthDisconnectsSearchBar() =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new BatchingSearchBar
				{
					Text = "old",
					TestMapper = new()
					{
						[nameof(SearchBar.MaxLength)] = (handler, view) =>
						{
							if (view.MaxLength == 12)
								handler.DisconnectHandler();
						}
					}
				};
				var nativeSearchBar = Assert.IsAssignableFrom<EditText>(CreateHandler<SearchBarHandler2>(searchBar).PlatformView.EditText);

				searchBar.BatchBegin();
				searchBar.Keyboard = Keyboard.Chat;
				searchBar.MaxLength = 12;
				searchBar.Text = "abcdef";
				searchBar.BatchCommit();

				Assert.Null(searchBar.Handler);
				Assert.Equal("old", nativeSearchBar.Text);
			});

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task MaxLengthMappingPreservesPendingSearchBarText(bool material3, bool repeatMaxLength) =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = repeatMaxLength
					? new BatchingSearchBar { Text = "old", MaxLength = 3 }
					: new BatchingSearchBar { Text = "original" };
				if (material3)
				{
					var editText = Assert.IsAssignableFrom<EditText>(CreateHandler<SearchBarHandler2>(searchBar).PlatformView.EditText);
					AssertPendingTextSurvivesMaxLengthBatch(searchBar, repeatMaxLength, () => editText.Text, text => editText.Text = text);
				}
				else
				{
					var nativeSearchBar = GetPlatformControl(CreateHandler<SearchBarHandler>(searchBar));
					AssertPendingTextSurvivesMaxLengthBatch(searchBar, repeatMaxLength, () => nativeSearchBar.Query, text => nativeSearchBar.SetQuery(text, false));
				}
			});

		[Fact]
		public Task PostedLegacySearchBarSelectionPreservesPendingAppSelection()
		{
			var searchBar = new BatchingSearchBar();
			return AttachAndRun<SearchBarHandler>(searchBar, async handler =>
			{
				var nativeSearchBar = handler.PlatformView;
				var queryEditor = Assert.IsAssignableFrom<EditText>(handler.QueryEditor);
				queryEditor.RequestFocus();
				await queryEditor.WaitForFocused();
				nativeSearchBar.SetQuery("abcdefg", false);
				Assert.Equal("abcdefg", searchBar.Text);

				searchBar.BatchBegin();
				try
				{
					searchBar.CursorPosition = 2;
					searchBar.SelectionLength = 2;
					Assert.NotEqual(2, queryEditor.SelectionStart);
					await WaitForPostedSelectionWork(queryEditor);

					Assert.Equal(2, searchBar.CursorPosition);
					Assert.Equal(2, searchBar.SelectionLength);
				}
				finally
				{
					searchBar.BatchCommit();
				}

				await WaitForPostedSelectionWork(queryEditor);
				Assert.Equal(2, queryEditor.SelectionStart);
				Assert.Equal(4, queryEditor.SelectionEnd);
			});
		}

		[Fact]
		public Task PostedLegacySearchBarSelectionUpdatesUnqueuedSelectionLength()
		{
			var searchBar = new BatchingSearchBar { Text = "abcdefg" };
			return AttachAndRun<SearchBarHandler>(searchBar, async handler =>
			{
				var queryEditor = Assert.IsAssignableFrom<EditText>(handler.QueryEditor);
				queryEditor.RequestFocus();
				await queryEditor.WaitForFocused();
				queryEditor.SetSelection(1, 3);
				handler.OnQueryEditorSelectionChanged();
				await WaitForPostedSelectionWork(queryEditor);
				Assert.Equal(1, searchBar.CursorPosition);
				Assert.Equal(2, searchBar.SelectionLength);

				searchBar.BatchBegin();
				try
				{
					searchBar.CursorPosition = 2;
					queryEditor.SetSelection(4);
					handler.OnQueryEditorSelectionChanged();
					await WaitForPostedSelectionWork(queryEditor);
					Assert.Equal(2, searchBar.CursorPosition);
					Assert.Equal(0, searchBar.SelectionLength);
				}
				finally
				{
					searchBar.BatchCommit();
				}

				await WaitForPostedSelectionWork(queryEditor);
				Assert.Equal(2, queryEditor.SelectionStart);
				Assert.Equal(2, queryEditor.SelectionEnd);
				Assert.Equal(2, searchBar.CursorPosition);
				Assert.Equal(0, searchBar.SelectionLength);
			});
		}

		static Task WaitForPostedSelectionWork(EditText queryEditor)
		{
			var postedWork = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			Assert.True(queryEditor.Post(() => postedWork.SetResult()));
			return postedWork.Task.WaitAsync(TimeSpan.FromSeconds(5));
		}

		static SearchView GetPlatformControl(SearchBarHandler handler) =>
			handler.PlatformView;

		static Task<string> GetPlatformText(SearchBarHandler handler)
		{
			return InvokeOnMainThreadAsync(() => GetPlatformControl(handler).Query);
		}

		static int GetPlatformSelectionLength(SearchBarHandler searchBarHandler)
		{
			var control = GetPlatformControl(searchBarHandler);
			var editText = control.GetChildrenOfType<EditText>().FirstOrDefault();
			return editText.SelectionEnd - editText.SelectionStart;
		}

		static int GetPlatformCursorPosition(SearchBarHandler searchBarHandler)
		{
			var control = GetPlatformControl(searchBarHandler);
			var editText = control.GetChildrenOfType<EditText>().FirstOrDefault();
			return editText.SelectionStart;
		}

		Task<float> GetPlatformOpacity(SearchBarHandler searchBarHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(searchBarHandler);
				return nativeView.Alpha;
			});
		}

		[Fact]
		[Description("The ScaleX property of a SearchBar should match with native ScaleX")]
		public async Task ScaleXConsistent()
		{
			var searchBar = new SearchBar() { ScaleX = 0.45f };
			var expected = searchBar.ScaleX;
			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var platformSearchBar = GetPlatformControl(handler);
			var platformScaleX = await InvokeOnMainThreadAsync(() => platformSearchBar.ScaleX);
			Assert.Equal(expected, platformScaleX);
		}

		[Fact]
		[Description("The ScaleY property of a SearchBar should match with native ScaleY")]
		public async Task ScaleYConsistent()
		{
			var searchBar = new SearchBar() { ScaleY = 1.23f };
			var expected = searchBar.ScaleY;
			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var platformSearchBar = GetPlatformControl(handler);
			var platformScaleY = await InvokeOnMainThreadAsync(() => platformSearchBar.ScaleY);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The Scale property of a SearchBar should match with native Scale")]
		public async Task ScaleConsistent()
		{
			var searchBar = new SearchBar() { Scale = 2.0f };
			var expected = searchBar.Scale;
			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var platformSearchBar = GetPlatformControl(handler);
			var platformScaleX = await InvokeOnMainThreadAsync(() => platformSearchBar.ScaleX);
			var platformScaleY = await InvokeOnMainThreadAsync(() => platformSearchBar.ScaleY);
			Assert.Equal(expected, platformScaleX);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The RotationX property of a SearchBar should match with native RotationX")]
		public async Task RotationXConsistent()
		{
			var searchBar = new SearchBar() { RotationX = 33.0 };
			var expected = searchBar.RotationX;
			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var platformSearchBar = GetPlatformControl(handler);
			var platformRotationX = await InvokeOnMainThreadAsync(() => platformSearchBar.RotationX);
			Assert.Equal(expected, platformRotationX);
		}

		[Fact]
		[Description("The RotationY property of a SearchBar should match with native RotationY")]
		public async Task RotationYConsistent()
		{
			var searchBar = new SearchBar() { RotationY = 87.0 };
			var expected = searchBar.RotationY;
			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var platformSearchBar = GetPlatformControl(handler);
			var platformRotationY = await InvokeOnMainThreadAsync(() => platformSearchBar.RotationY);
			Assert.Equal(expected, platformRotationY);
		}

		[Fact]
		[Description("The Rotation property of a SearchBar should match with native Rotation")]
		public async Task RotationConsistent()
		{
			var searchBar = new SearchBar() { Rotation = 23.0 };
			var expected = searchBar.Rotation;
			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var platformSearchBar = GetPlatformControl(handler);
			var platformRotation = await InvokeOnMainThreadAsync(() => platformSearchBar.Rotation);
			Assert.Equal(expected, platformRotation);
		}

		[Fact]
		[Description("The IsEnabled of a SearchBar should match with native IsEnabled")]
		public async Task VerifySearchBarIsEnabledProperty()
		{
			var searchBar = new SearchBar
			{
				IsEnabled = false
			};
			var expectedValue = searchBar.IsEnabled;

			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var nativeView = GetPlatformControl(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				var isEnabled = nativeView.Enabled;

				Assert.Equal(expectedValue, isEnabled);
			});
		}

		Task<bool> GetPlatformIsVisible(SearchBarHandler searchBarHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(searchBarHandler);
				return nativeView.Visibility == global::Android.Views.ViewStates.Visible;
			});
		}

		//src/Compatibility/Core/tests/Android/TranslationTests.cs
		[Fact]
		[Description("The Translation property of a SearchBar should match with native Translation")]
		public async Task SearchBarTranslationConsistent()
		{
			var searchBar = new SearchBar()
			{
				Text = "SearchBar Test",
				TranslationX = 50,
				TranslationY = -20
			};

			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var nativeView = GetPlatformControl(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				AssertTranslationMatches(nativeView, searchBar.TranslationX, searchBar.TranslationY);
			});
		}
	}
}
