using System.ComponentModel;
using System.Threading.Tasks;
using Android.Views;
using Android.Views.InputMethods;
using AndroidX.AppCompat.Widget;
using Google.Android.Material.TextField;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class EntryTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task TextTransformMappingKeepsFeedbackForPendingText(bool material3) =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry { Text = "original", UseMaterial3TextMappings = material3 };
				var nativeEntry = material3
					? Assert.IsAssignableFrom<AppCompatEditText>(CreateHandler<EntryHandler2>(entry).PlatformView.EditText)
					: GetPlatformControl(CreateHandler<EntryHandler>(entry));

				entry.BatchBegin();
				entry.TextTransform = TextTransform.Uppercase;
				entry.Text = "new";
				Assert.Equal("original", nativeEntry.Text);
				entry.BatchCommit();

				Assert.Equal("NEW", entry.Text);
				Assert.Equal("NEW", nativeEntry.Text);
			});

		static AppCompatEditText GetPlatformControl(EntryHandler handler) =>
			handler.PlatformView;

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task SelectionCallbackStopsWhenPendingMappingDisconnectsEntry(bool material3) =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry
				{
					Text = "original",
					TestMapper = new()
					{
						[nameof(Entry.Opacity)] = (handler, view) =>
						{
							if (view.Opacity == 0.5)
								handler.DisconnectHandler();
						}
					}
				};
				var nativeEntry = CreateBatchingEntryControl(entry, material3);
				nativeEntry.SetSelection(0);
				Assert.Equal(0, entry.CursorPosition);

				entry.BatchBegin();
				entry.Opacity = 0.5;
				Assert.NotNull(entry.Handler);
				nativeEntry.SetSelection(1);
				Assert.Null(entry.Handler);
				entry.BatchCommit();

				Assert.Equal(0, entry.CursorPosition);
			});

		AppCompatEditText CreateBatchingEntryControl(BatchingEntry entry, bool material3) =>
			material3
				? Assert.IsAssignableFrom<AppCompatEditText>(CreateHandler<EntryHandler2>(entry).PlatformView.EditText)
				: GetPlatformControl(CreateHandler<EntryHandler>(entry));

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task AttachmentCallbackReappliesReturnType(bool material3) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var entry = new BatchingEntry { ReturnType = ReturnType.Done, UseMaterial3TextMappings = material3 };
				var nativeView = CreateBatchingEntryPlatformView(entry, material3);
				var nativeEntry = nativeView is MauiMaterialTextInputLayout layout
					? Assert.IsAssignableFrom<AppCompatEditText>(layout.EditText)
					: Assert.IsType<MauiAppCompatEditText>(nativeView);
				nativeEntry.ImeOptions = ImeAction.Search;

				await nativeView.AttachAndRun(() =>
					Assert.Equal(ImeAction.Done, nativeEntry.ImeOptions & ImeAction.ImeMaskAction));
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task AttachmentStopsWhenPendingMappingDisconnectsEntry(bool material3) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var entry = new BatchingEntry
				{
					UseMaterial3TextMappings = material3,
					TestMapper = new()
					{
						[nameof(Entry.Opacity)] = (handler, view) =>
						{
							if (view.Opacity == 0.5)
								handler.DisconnectHandler();
						}
					}
				};
				var nativeEntry = CreateBatchingEntryPlatformView(entry, material3);
				using var parent = new global::Android.Widget.FrameLayout(nativeEntry.Context!);

				await parent.AttachAndRun(() =>
				{
					Assert.True(parent.IsAttachedToWindow);
					Assert.False(nativeEntry.IsAttachedToWindow);
					entry.BatchBegin();
					try
					{
						entry.Opacity = 0.5;
						Assert.NotNull(entry.Handler);
						parent.AddView(nativeEntry);
						Assert.Null(entry.Handler);
					}
					finally
					{
						parent.RemoveView(nativeEntry);
						entry.BatchCommit();
					}
				});
			});

		global::Android.Views.View CreateBatchingEntryPlatformView(BatchingEntry entry, bool material3) =>
			material3 ? CreateHandler<EntryHandler2>(entry).PlatformView : CreateHandler<EntryHandler>(entry).PlatformView;

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ClearButtonCallbackStopsWhenPendingMappingDisconnectsEntry(bool material3)
		{
			var entry = new BatchingEntry
			{
				Text = "original",
				ClearButtonVisibility = ClearButtonVisibility.WhileEditing,
				UseMaterial3TextMappings = material3,
				TestMapper = new()
				{
					[nameof(Entry.Opacity)] = (handler, view) =>
					{
						if (view.Opacity == 0.5)
							handler.DisconnectHandler();
					}
				}
			};

			return material3
				? AttachAndRun<EntryHandler2>(entry, async handler =>
				{
					var layout = handler.PlatformView;
					var input = Assert.IsAssignableFrom<AppCompatEditText>(layout.EditText);
					input.RequestFocus();
					await input.WaitForFocused();
					Assert.Equal(TextInputLayout.EndIconClearText, layout.EndIconMode);
					var iconId = layout.Resources!.GetIdentifier("text_input_end_icon", "id", layout.Context!.PackageName);
					var icon = Assert.IsAssignableFrom<global::Android.Views.View>(layout.FindViewById(iconId));
					CheckCallback(input, () => icon.PerformClick());
				})
				: AttachAndRun<EntryHandler>(entry, async handler =>
				{
					var input = handler.PlatformView;
					input.RequestFocus();
					await input.WaitForFocused();
					Assert.NotNull(input.GetCompoundDrawables()[2]);
					var now = global::Android.OS.SystemClock.UptimeMillis();
					using var touch = MotionEvent.Obtain(now, now, MotionEventActions.Down, 0, 0, 0);
					CheckCallback(input, () => input.DispatchTouchEvent(touch));
				});

			void CheckCallback(AppCompatEditText input, System.Action callback)
			{
				entry.BatchBegin();
				entry.Opacity = 0.5;
				Assert.NotNull(entry.Handler);
				callback();
				Assert.Null(entry.Handler);
				entry.BatchCommit();
				Assert.Equal("original", entry.Text);
				Assert.Equal("original", input.Text);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task FocusCallbackStopsWhenPendingMappingDisconnectsEntry(bool material3)
		{
			var entry = new BatchingEntry
			{
				Text = "original",
				ClearButtonVisibility = ClearButtonVisibility.WhileEditing,
				TestMapper = new()
				{
					[nameof(Entry.Opacity)] = (handler, view) =>
					{
						if (view.Opacity == 0.5)
							handler.DisconnectHandler();
					}
				}
			};

			return material3
				? AttachAndRun<EntryHandler2>(entry, handler =>
					ClearFocusAsync(Assert.IsAssignableFrom<AppCompatEditText>(handler.PlatformView.EditText)))
				: AttachAndRun<EntryHandler>(entry, handler => ClearFocusAsync(handler.PlatformView));

			async Task ClearFocusAsync(AppCompatEditText nativeEntry)
			{
				nativeEntry.RequestFocus();
				await nativeEntry.WaitForFocused();
				Assert.True(entry.IsFocused);

				entry.BatchBegin();
				entry.Opacity = 0.5;
				Assert.NotNull(entry.Handler);
				nativeEntry.ClearFocus();
				Assert.Null(entry.Handler);
				entry.BatchCommit();
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task EditorActionStopsWhenPendingMappingDisconnectsEntry(bool material3) =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry
				{
					ReturnType = ReturnType.Done,
					UseMaterial3TextMappings = material3,
					TestMapper = new()
					{
						[nameof(Entry.Opacity)] = (handler, view) =>
						{
							if (view.Opacity == 0.5)
								handler.DisconnectHandler();
						}
					}
				};
				var nativeEntry = material3
					? Assert.IsAssignableFrom<AppCompatEditText>(CreateHandler<EntryHandler2>(entry).PlatformView.EditText)
					: GetPlatformControl(CreateHandler<EntryHandler>(entry));
				var completed = false;
				entry.Completed += (_, _) => completed = true;

				entry.BatchBegin();
				entry.Opacity = 0.5;
				Assert.NotNull(entry.Handler);
				nativeEntry.OnEditorAction(ImeAction.Done);
				Assert.Null(entry.Handler);
				entry.BatchCommit();
				Assert.False(completed);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task NativeEntrySelectionWinsOverPendingSelection(bool material3) =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry { Text = "abcdef", UseMaterial3TextMappings = material3 };
				var nativeEntry = CreateBatchingEntryControl(entry, material3);
				Assert.False(nativeEntry.IsFocused);

				entry.BatchBegin();
				entry.CursorPosition = 2;
				entry.SelectionLength = 1;
				nativeEntry.SetSelection(4, 6);
				entry.BatchCommit();

				Assert.Equal(4, entry.CursorPosition);
				Assert.Equal(2, entry.SelectionLength);
				Assert.Equal(4, nativeEntry.SelectionStart);
				Assert.Equal(6, nativeEntry.SelectionEnd);

				nativeEntry.SetSelection(1, 3);
				Assert.Equal(1, entry.CursorPosition);
				Assert.Equal(2, entry.SelectionLength);
				Assert.Equal(1, nativeEntry.SelectionStart);
				Assert.Equal(3, nativeEntry.SelectionEnd);
			});

		[Theory]
		[InlineData(false, 1, 3, 3)]
		[InlineData(true, 1, 3, 3)]
		[InlineData(false, 4, 6, 4)]
		[InlineData(true, 4, 6, 4)]
		public Task NativeEntrySelectionIsRestoredAfterPendingTextMapping(bool material3, int start, int end, int expectedEnd) =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry { Text = "abcdef", UseMaterial3TextMappings = material3 };
				var nativeEntry = CreateBatchingEntryControl(entry, material3);
				nativeEntry.SetSelection(0);

				entry.BatchBegin();
				entry.Text = "wxyz";
				entry.CursorPosition = 2;
				entry.SelectionLength = 1;
				Assert.Equal("abcdef", nativeEntry.Text);
				nativeEntry.SetSelection(start, end);
				Assert.Equal("wxyz", nativeEntry.Text);
				entry.BatchCommit();

				Assert.Equal("wxyz", entry.Text);
				Assert.Equal(start, entry.CursorPosition);
				Assert.Equal(expectedEnd - start, entry.SelectionLength);
				Assert.Equal(start, nativeEntry.SelectionStart);
				Assert.Equal(expectedEnd, nativeEntry.SelectionEnd);
			});

		[Theory]
		[InlineData(false, "old", 3, 12, "abcdef")]
		[InlineData(true, "old", 3, 12, "abcdef")]
		[InlineData(false, "original", 20, 3, "new")]
		[InlineData(true, "original", 20, 3, "new")]
		public Task RepeatedMaxLengthMapsBeforePendingEntryText(bool material3, string initialText, int initialLength, int finalLength, string newText) =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry { Text = initialText, MaxLength = initialLength, UseMaterial3TextMappings = material3 };
				var nativeEntry = material3
					? Assert.IsAssignableFrom<AppCompatEditText>(CreateHandler<EntryHandler2>(entry).PlatformView.EditText)
					: GetPlatformControl(CreateHandler<EntryHandler>(entry));

				entry.BatchBegin();
				entry.MaxLength = 10;
				entry.Text = newText;
				entry.MaxLength = finalLength;
				Assert.Equal(initialText, nativeEntry.Text);
				entry.BatchCommit();

				Assert.Equal(newText, entry.Text);
				Assert.Equal(newText, nativeEntry.Text);

				if (newText.Length > 3)
				{
					entry.BatchBegin();
					entry.MaxLength = 3;
					Assert.Equal(newText, nativeEntry.Text);
					entry.BatchCommit();

					Assert.Equal("abc", entry.Text);
					Assert.Equal("abc", nativeEntry.Text);
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task TextMappingStopsWhenPendingMaxLengthDisconnectsEntry(bool material3) =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry
				{
					Text = "old",
					UseMaterial3TextMappings = material3,
					TestMapper = new()
					{
						[nameof(Entry.MaxLength)] = (handler, view) =>
						{
							if (view.MaxLength == 12)
								handler.DisconnectHandler();
						}
					}
				};
				var nativeEntry = CreateBatchingEntryControl(entry, material3);

				entry.BatchBegin();
				entry.MaxLength = 10;
				entry.Text = "abcdef";
				entry.MaxLength = 12;
				Assert.NotNull(entry.Handler);
				entry.BatchCommit();

				Assert.Null(entry.Handler);
				Assert.Equal("old", nativeEntry.Text);
				Assert.Equal("abcdef", entry.Text);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task KeyboardMappingStopsWhenPendingMaxLengthDisconnectsEntry(bool material3) =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry
				{
					Text = "old",
					UseMaterial3TextMappings = material3,
					TestMapper = new()
					{
						[nameof(Entry.MaxLength)] = (handler, view) =>
						{
							if (view.MaxLength == 12)
								handler.DisconnectHandler();
						}
					}
				};
				var nativeEntry = CreateBatchingEntryControl(entry, material3);

				entry.BatchBegin();
				entry.Keyboard = Keyboard.Chat;
				entry.MaxLength = 12;
				entry.Text = "abcdef";
				Assert.NotNull(entry.Handler);
				entry.BatchCommit();

				Assert.Null(entry.Handler);
				Assert.Equal("old", nativeEntry.Text);
				Assert.Equal("abcdef", entry.Text);
			});

		static Task<string> GetPlatformText(EntryHandler handler)
		{
			return InvokeOnMainThreadAsync(() => GetPlatformControl(handler).Text);
		}

		static void SetPlatformText(EntryHandler entryHandler, string text) =>
			GetPlatformControl(entryHandler).SetTextKeepState(text);

		static int GetPlatformCursorPosition(EntryHandler entryHandler)
		{
			var editText = GetPlatformControl(entryHandler);

			if (editText != null)
				return editText.SelectionEnd;

			return -1;
		}

		static int GetPlatformSelectionLength(EntryHandler entryHandler)
		{
			var editText = GetPlatformControl(entryHandler);
			return editText?.GetSelectedTextLength() ?? -1;
		}
		Task<float> GetPlatformOpacity(EntryHandler entryHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(entryHandler);
				return nativeView.Alpha;
			});
		}

		Task<bool> GetPlatformIsVisible(EntryHandler entryHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(entryHandler);
				return nativeView.Visibility == global::Android.Views.ViewStates.Visible;
			});
		}

		[Fact]
		public async Task CursorPositionPreservedWhenTextTransformPresent()
		{
			var entry = new Entry
			{
				Text = "TET",
				TextTransform = TextTransform.Uppercase
			};

			await SetValueAsync<int, EntryHandler>(entry, 2, (h, s) => h.PlatformView.SetSelection(2));

			Assert.Equal(2, entry.CursorPosition);

			await SetValueAsync<string, EntryHandler>(entry, "TEsT", SetPlatformText);

			Assert.Equal(2, entry.CursorPosition);
		}

		// A read-only EditText has no InputType flags (TYPE_NULL): only a password Entry ignores TextTransform.
		[Theory]
		[InlineData(true, "EfGh")]
		[InlineData(false, "EFGH")]
		public async Task ReadOnlyEntryIgnoresTextTransformOnlyWhenItIsAPassword(bool isPassword, string expectedText)
		{
			var entry = new Entry
			{
				Text = "AbCd",
				IsPassword = isPassword,
				IsReadOnly = true,
				TextTransform = TextTransform.Uppercase
			};

			var platformText = await GetValueAsync<string, EntryHandler>(entry, handler =>
			{
				entry.Text = "EfGh";
				return GetPlatformControl(handler).Text;
			});

			Assert.Equal(expectedText, platformText);
			Assert.Equal(expectedText, entry.Text);
		}

		[Fact]
		public async Task ClearButtonFollowsIsReadOnly()
		{
			var entry = new Entry
			{
				Text = "Test",
				ClearButtonVisibility = ClearButtonVisibility.WhileEditing
			};

			await AttachAndRun<EntryHandler>(entry, async handler =>
			{
				handler.PlatformView.RequestFocus();
				await handler.PlatformView.WaitForFocused();
				Assert.NotNull(handler.PlatformView.GetCompoundDrawables()[2]);

				entry.IsReadOnly = true;
				Assert.Null(handler.PlatformView.GetCompoundDrawables()[2]);

				entry.IsReadOnly = false;
				Assert.NotNull(handler.PlatformView.GetCompoundDrawables()[2]);
			});
		}

		[Fact]
		public Task Material3TextMappingPreservesPendingEntrySelection() =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry { Text = "a" };
				var handler = CreateHandler<EntryHandler2>(entry);
				var nativeEntry = Assert.IsAssignableFrom<AppCompatEditText>(handler.PlatformView.EditText);

				CommitTextAndSelectionBatch(entry, () => Assert.Equal("a", nativeEntry.Text));

				Assert.Equal("abcdef", nativeEntry.Text);
				Assert.Equal(2, nativeEntry.SelectionStart);
				Assert.Equal(2, nativeEntry.GetSelectedTextLength());
			});

		[Fact]
		public Task Material3MaxLengthMappingPreservesPendingEntryText() =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry { Text = "original" };
				var handler = CreateHandler<EntryHandler2>(entry);
				var nativeEntry = Assert.IsAssignableFrom<AppCompatEditText>(handler.PlatformView.EditText);

				CommitMaxLengthAndTextBatch(entry, () => nativeEntry.Text);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task Material3TextMappingKeepsFeedbackForUnqueuedSelectionProperties(bool queueCursorPosition) =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry { Text = "original" };
				var nativeEntry = Assert.IsAssignableFrom<AppCompatEditText>(CreateHandler<EntryHandler2>(entry).PlatformView.EditText);
				nativeEntry.SetSelection(1, 3);
				Assert.Equal(1, entry.CursorPosition);
				Assert.Equal(2, entry.SelectionLength);

				entry.BatchBegin();
				entry.Text = "abcdef";
				if (queueCursorPosition)
					entry.CursorPosition = 2;
				entry.BatchCommit();

				Assert.Equal(queueCursorPosition ? 2 : 6, nativeEntry.SelectionStart);
				Assert.Equal(nativeEntry.SelectionStart, entry.CursorPosition);
				Assert.Equal(0, nativeEntry.GetSelectedTextLength());
				Assert.Equal(0, entry.SelectionLength);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task TransformedNativeTextPreservesCursorWithAutomaticBatching(bool material3) =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry
				{
					AutomaticBatching = true,
					UseMaterial3TextMappings = material3,
					Text = "TET",
					TextTransform = TextTransform.Uppercase
				};
				var nativeEntry = material3
					? Assert.IsAssignableFrom<AppCompatEditText>(CreateHandler<EntryHandler2>(entry).PlatformView.EditText)
					: GetPlatformControl(CreateHandler<EntryHandler>(entry));

				nativeEntry.SetSelection(2);
				// TextChanged runs before the Text notification reaches the mapper.
				entry.TextChanged += (_, _) => entry.TextColor = Graphics.Colors.Red;
				using var inserted = new Java.Lang.String("s");
				nativeEntry.EditableText.Replace(2, 2, inserted);

				Assert.Equal("TEST", nativeEntry.Text);
				Assert.Equal("TEST", entry.Text);
				Assert.Equal(3, nativeEntry.SelectionStart);
				Assert.Equal(3, nativeEntry.SelectionEnd);
			});

		[Fact]
		public async Task Material3ClearButtonFollowsIsReadOnly()
		{
			var entry = new Entry
			{
				Text = "Test",
				ClearButtonVisibility = ClearButtonVisibility.WhileEditing
			};

			await AttachAndRun<EntryHandler2>(entry, async handler =>
			{
				var editText = handler.PlatformView.EditText!;
				editText.RequestFocus();
				await editText.WaitForFocused();
				Assert.Equal(TextInputLayout.EndIconClearText, handler.PlatformView.EndIconMode);

				entry.IsReadOnly = true;
				Assert.Equal(TextInputLayout.EndIconNone, handler.PlatformView.EndIconMode);

				entry.IsReadOnly = false;
				Assert.Equal(TextInputLayout.EndIconClearText, handler.PlatformView.EndIconMode);
			});
		}

		[Fact]
		[Category(TestCategory.Entry)]
		public async Task UpdateTextWithTextLongerThanMaxLength()
		{
			string longText = "A text longer than 4 characters";
			var entry = new Entry
			{
				MaxLength = 4,
			};

			await SetValueAsync<string, EntryHandler>(entry, longText, SetPlatformText);

			Assert.Equal(longText[..4], entry.Text);
		}

		[Fact]
		[Description("The ScaleX property of a Entry should match with native ScaleX")]
		public async Task ScaleXConsistent()
		{
			var entry = new Entry() { ScaleX = 0.45f };
			var expected = entry.ScaleX;
			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			var platformEntry = GetPlatformControl(handler);
			var platformScaleX = await InvokeOnMainThreadAsync(() => platformEntry.ScaleX);
			Assert.Equal(expected, platformScaleX);
		}

		[Fact]
		[Description("The ScaleY property of a Entry should match with native ScaleY")]
		public async Task ScaleYConsistent()
		{
			var entry = new Entry() { ScaleY = 1.23f };
			var expected = entry.ScaleY;
			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			var platformEntry = GetPlatformControl(handler);
			var platformScaleY = await InvokeOnMainThreadAsync(() => platformEntry.ScaleY);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The Scale property of a Entry should match with native Scale")]
		public async Task ScaleConsistent()
		{
			var entry = new Entry() { Scale = 2.0f };
			var expected = entry.Scale;
			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			var platformEntry = GetPlatformControl(handler);
			var platformScaleX = await InvokeOnMainThreadAsync(() => platformEntry.ScaleX);
			var platformScaleY = await InvokeOnMainThreadAsync(() => platformEntry.ScaleY);
			Assert.Equal(expected, platformScaleX);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The RotationX property of a Entry should match with native RotationX")]
		public async Task RotationXConsistent()
		{
			var entry = new Entry() { RotationX = 33.0 };
			var expected = entry.RotationX;
			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			var platformEntry = GetPlatformControl(handler);
			var platformRotationX = await InvokeOnMainThreadAsync(() => platformEntry.RotationX);
			Assert.Equal(expected, platformRotationX);
		}

		[Fact]
		[Description("The RotationY property of a Entry should match with native RotationY")]
		public async Task RotationYConsistent()
		{
			var entry = new Entry() { RotationY = 87.0 };
			var expected = entry.RotationY;
			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			var platformEntry = GetPlatformControl(handler);
			var platformRotationY = await InvokeOnMainThreadAsync(() => platformEntry.RotationY);
			Assert.Equal(expected, platformRotationY);
		}

		[Fact]
		[Description("The Rotation property of a Entry should match with native Rotation")]
		public async Task RotationConsistent()
		{
			var editor = new Entry() { Rotation = 23.0 };
			var expected = editor.Rotation;
			var handler = await CreateHandlerAsync<EntryHandler>(editor);
			var platformEntry = GetPlatformControl(handler);
			var platformRotation = await InvokeOnMainThreadAsync(() => platformEntry.Rotation);
			Assert.Equal(expected, platformRotation);
		}

		[Fact]
		[Description("The SelectionLength property should handle right-to-left text selection correctly and not return negative values")]
		public async Task SelectionLengthRightToLeft()
		{
			var entry = new Entry()
			{
				Text = "Hello World"
			};

			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			var platformControl = GetPlatformControl(handler);

			await InvokeOnMainThreadAsync(() =>
			{
				platformControl.SetSelection(5, 0);
				int platformSelectionLength = GetPlatformSelectionLength(handler);
				Assert.True(platformSelectionLength >= 0,
					$"Platform selection length should never be negative, but got: {platformSelectionLength}");
				Assert.Equal(5, platformSelectionLength);

				// The virtual view should also show positive selection length
				Assert.True(entry.SelectionLength >= 0,
					$"Virtual view selection length should never be negative, but got: {entry.SelectionLength}");
				Assert.Equal(5, entry.SelectionLength);
			});
		}

		//src/Compatibility/Core/tests/Android/TranslationTests.cs
		[Fact]
		[Description("The Translation property of a Entry should match with native Translation")]
		public async Task EntryTranslationConsistent()
		{
			var entry = new Entry()
			{
				Text = "Entry Test",
				TranslationX = 50,
				TranslationY = -20
			};

			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			var nativeView = GetPlatformControl(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				AssertTranslationMatches(nativeView, entry.TranslationX, entry.TranslationY);
			});
		}

		[Fact]
		[Category(TestCategory.Entry)]
		public async Task KeyboardPasswordDoesNotForcePasswordVisibilityWhenIsPasswordFalse()
		{
			var entry = new Entry
			{
				Keyboard = Keyboard.Password,
				IsPassword = false,
				Text = "Password"
			};

			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			var platformEntry = GetPlatformControl(handler);

			await InvokeOnMainThreadAsync(() =>
			{
				Assert.False(platformEntry.InputType.HasFlag(global::Android.Text.InputTypes.TextVariationPassword));
				Assert.False(platformEntry.InputType.HasFlag(global::Android.Text.InputTypes.NumberVariationPassword));
			});
		}

		[Fact]
		[Category(TestCategory.Entry)]
		public async Task KeyboardPasswordRespectsIsPasswordToggle()
		{
			var entry = new Entry
			{
				Keyboard = Keyboard.Password,
				IsPassword = false,
				Text = "Password"
			};

			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			var platformEntry = GetPlatformControl(handler);

			await InvokeOnMainThreadAsync(() =>
			{
				Assert.False(platformEntry.InputType.HasFlag(global::Android.Text.InputTypes.TextVariationPassword));

				entry.IsPassword = true;
				handler.UpdateValue(nameof(IEntry.IsPassword));

				Assert.True(platformEntry.InputType.HasFlag(global::Android.Text.InputTypes.TextVariationPassword));

				entry.IsPassword = false;
				handler.UpdateValue(nameof(IEntry.IsPassword));

				Assert.False(platformEntry.InputType.HasFlag(global::Android.Text.InputTypes.TextVariationPassword));
				Assert.False(platformEntry.InputType.HasFlag(global::Android.Text.InputTypes.NumberVariationPassword));
			});
		}

		[Fact]
		[Category(TestCategory.Entry)]
		public async Task KeyboardUrlPreservesUrlInputTypeWhenIsPasswordFalse()
		{
			var entry = new Entry
			{
				Keyboard = Keyboard.Url,
				IsPassword = false,
				Text = "https://dot.net"
			};

			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			var platformEntry = GetPlatformControl(handler);

			await InvokeOnMainThreadAsync(() =>
			{
				Assert.True(platformEntry.InputType.HasFlag(global::Android.Text.InputTypes.ClassText));
				Assert.True(platformEntry.InputType.HasFlag(global::Android.Text.InputTypes.TextVariationUri));
				Assert.False(platformEntry.InputType.HasFlag(global::Android.Text.InputTypes.TextVariationPassword));
			});
		}
	}
}
