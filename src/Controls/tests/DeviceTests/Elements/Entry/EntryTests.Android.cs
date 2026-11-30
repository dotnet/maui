using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Tasks;
using Android.Text;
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
		static AppCompatEditText GetPlatformControl(EntryHandler handler) =>
			handler.PlatformView;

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

		[Theory]
		[InlineData(TextTransform.Uppercase, "ABCD", "b")]
		[InlineData(TextTransform.Lowercase, "abcd", "B")]
		public async Task CaseOnlyPlatformEditRestoresTransformedTextWithoutNotification(TextTransform transform, string expected, string input)
		{
			var entry = new Entry { TextTransform = transform, Text = expected };

			await AttachAndRun<EntryHandler>(entry, handler =>
			{
				var changes = 0;
				entry.TextChanged += (_, _) => changes++;
				var platformEntry = GetPlatformControl(handler);

				// Replacing the second character leaves the caret after the edit, not at the end.
				platformEntry.SetSelection(2);
				platformEntry.EditableText.Replace(1, 2, input);

				Assert.Equal(expected, platformEntry.Text);
				Assert.Equal(expected, entry.Text);
				Assert.Equal(2, GetPlatformCursorPosition(handler));
				Assert.Equal(0, GetPlatformSelectionLength(handler));
				Assert.Equal(2, entry.CursorPosition);
				Assert.Equal(0, entry.SelectionLength);
				Assert.Equal(0, changes);
			});
		}

		[Fact]
		public Task RejectedNativeTextCorrectionDoesNotRetryUntilNextEdit()
		{
			var entry = new Entry { TextTransform = TextTransform.Uppercase };

			return AttachAndRun<EntryHandler>(entry, handler =>
			{
				var platformEntry = GetPlatformControl(handler);
				var changes = new List<string>();
				entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);

				using var firstRejectedText = new Java.Lang.String("Ab");
				using var secondRejectedText = new Java.Lang.String("ab");
				using var filter = new BoundedUppercaseCorrectionFilter(firstRejectedText, secondRejectedText);
				var originalFilters = platformEntry.GetFilters();
				platformEntry.SetFilters([.. originalFilters, filter]);
				try
				{
					var editable = platformEntry.EditableText;
					editable.Replace(0, editable.Length(), "aB");

					// The initial Text mapping and the guarded correction each get one write.
					Assert.Equal(2, filter.CorrectionAttempts);
					Assert.Equal("ab", platformEntry.Text);
					Assert.Equal("AB", entry.Text);
					Assert.Equal("AB", Assert.Single(changes));

					editable.Replace(0, 1, "A");

					Assert.Equal(3, filter.CorrectionAttempts);
					Assert.Equal("AB", platformEntry.Text);
					Assert.Equal("AB", entry.Text);
					Assert.Equal("AB", Assert.Single(changes));
				}
				finally
				{
					platformEntry.SetFilters(originalFilters);
				}
			});
		}

		sealed class BoundedUppercaseCorrectionFilter(Java.Lang.ICharSequence firstRejectedText, Java.Lang.ICharSequence secondRejectedText)
			: Java.Lang.Object, IInputFilter
		{
			public int CorrectionAttempts { get; private set; }

			public Java.Lang.ICharSequence? FilterFormatted(Java.Lang.ICharSequence? source, int start, int end, ISpanned? dest, int dstart, int dend)
			{
				if (source?.ToString().Substring(start, end - start) != "AB")
					return null;

				// Each rejection changes the raw text and produces an echo. Accept later writes to bound recursion.
				return ++CorrectionAttempts switch
				{
					1 => firstRejectedText,
					2 => secondRejectedText,
					_ => null
				};
			}
		}

		[Fact]
		public Task EntryHandlerWithReplacementTextListenerPreservesRawInput() =>
			AssertNativeEditWithBinding<ReplacementTextListenerEntryHandler>("aB");

		[Fact]
		public Task EntryHandlerSubclassWithStockListenersRaisesOneTransformedChange() =>
			AssertNativeEditWithBinding<StockTextListenerEntryHandler>("AB");

		[Fact]
		public Task EntryHandlerSuppressingTextMappingPreservesRawInput() =>
			AssertNativeEditWithBinding<SuppressTextMappingEntryHandler>("aB", "aB");

		async Task AssertNativeEditWithBinding<THandler>(string expected, string expectedPlatform = "AB")
			where THandler : EntryHandler, new()
		{
			var entry = new Entry { TextTransform = TextTransform.Uppercase };
			var source = new Entry();
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));

			await AttachAndRun<THandler>(entry, handler =>
			{
				var changes = new List<string>();
				entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);
				if (handler is SuppressTextMappingEntryHandler customHandler)
					customHandler.SuppressTextMapping = true;

				var text = handler.PlatformView.EditableText;
				text.Replace(0, text.Length(), "aB");

				Assert.Equal(expectedPlatform, handler.PlatformView.Text);
				Assert.Equal(expected, entry.Text);
				Assert.Equal(expected, source.Text);
				Assert.Equal(expected, Assert.Single(changes));
			});
		}

		sealed class StockTextListenerEntryHandler : EntryHandler
		{
		}

		[Fact]
		public Task NativeTextEditUsesCustomTextTransform()
		{
			var entry = new TurkishEntry { TextTransform = TextTransform.Uppercase };
			var source = new Entry();
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), BindingMode.TwoWay, source: source));
			return AttachAndRun<EntryHandler>(entry, handler =>
				AssertNativeEdit(entry, source, handler.PlatformView, "i", "\u0130"));
		}

		sealed class TurkishEntry : Entry, ITextElement
		{
			string ITextElement.UpdateFormsText(string original, TextTransform transform) =>
				transform == TextTransform.Uppercase
					? (original ?? string.Empty).ToUpper(CultureInfo.GetCultureInfo("tr-TR"))
					: UpdateFormsText(original, transform);
		}

		static void AssertNativeEdit(Entry entry, Entry source, global::Android.Widget.EditText platformEntry, string input, string expected)
		{
			var changes = new List<string>();
			entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);
			var text = platformEntry.EditableText;
			text.Replace(0, text.Length(), input);

			Assert.Equal(expected, platformEntry.Text);
			Assert.Equal(expected, entry.Text);
			Assert.Equal(expected, source.Text);
			Assert.Equal(expected, Assert.Single(changes));
		}

		sealed class SuppressTextMappingEntryHandler : EntryHandler
		{
			public bool SuppressTextMapping { get; set; }

			public override void UpdateValue(string property)
			{
				if (!SuppressTextMapping || property != nameof(IEntry.Text))
					base.UpdateValue(property);
			}
		}

		sealed class ReplacementTextListenerEntryHandler : EntryHandler
		{
			bool _forwardingText;

			protected override void ConnectHandler(MauiAppCompatEditText platformView) =>
				platformView.TextChanged += OnTextChanged;

			protected override void DisconnectHandler(MauiAppCompatEditText platformView) =>
				platformView.TextChanged -= OnTextChanged;

			void OnTextChanged(object sender, Android.Text.TextChangedEventArgs args)
			{
				if (_forwardingText)
					return;

				_forwardingText = true;
				try
				{
					VirtualView?.UpdateText(PlatformView.Text);
				}
				finally
				{
					_forwardingText = false;
				}
			}
		}

#if MATERIAL3_TEXT_TESTS
		[Theory]
		[Category("Material3Text")]
		[InlineData(false, "d", "D")]
		[InlineData(true, "i", "\u0130")]
		public Task Material3NonSecureNativeTextEditRaisesOneTransformedChange(bool customTransform, string input, string expected)
		{
			Assert.True(RuntimeFeature.IsMaterial3Enabled);
			return AssertHandler2NativeEdit(customTransform, input, expected);
		}
#else
		[Fact]
		public Task UnmappedEntryHandler2PreservesRawEdit() => AssertHandler2NativeEdit(false, "d", "d");
#endif

		async Task AssertHandler2NativeEdit(bool customTransform, string input, string expected)
		{
			Entry entry = customTransform ? new TurkishEntry() : new Entry();
			entry.TextTransform = TextTransform.Uppercase;
			var source = new Entry();
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), BindingMode.TwoWay, source: source));
			await AttachAndRun<EntryHandler2>(entry, handler =>
			{
				Assert.Equal(RuntimeFeature.IsMaterial3Enabled, Entry.HasMaterial3TextMapping);
				var platformEntry = handler.PlatformView.EditText;
				Assert.NotNull(platformEntry);
				AssertNativeEdit(entry, source, platformEntry, input, expected);
			});
		}

		[Fact]
#if MATERIAL3_TEXT_TESTS
		[Category("Material3Text")]
#endif
		public async Task Material3NativePasswordInputTypePreservesCasing()
		{
#if MATERIAL3_TEXT_TESTS
			Assert.True(RuntimeFeature.IsMaterial3Enabled);
#endif
			const string input = "aB";
			var entry = new Entry { TextTransform = TextTransform.Uppercase };
			var source = new Entry();
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));

			await AttachAndRun<EntryHandler2>(entry, handler =>
			{
				Assert.Same(handler, entry.Handler);
				Assert.Equal(RuntimeFeature.IsMaterial3Enabled, Entry.HasMaterial3TextMapping);
				Assert.False(entry.IsPassword);
				var platformEntry = handler.PlatformView.EditText;
				Assert.NotNull(platformEntry);
				platformEntry.InputType = InputTypes.ClassText | InputTypes.TextVariationPassword;
				var changes = new List<string>();
				entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);

				var text = platformEntry.EditableText;
				text.Replace(0, text.Length(), input);

				Assert.Equal(input, platformEntry.Text);
				Assert.Equal(input, entry.Text);
				Assert.Equal(input, source.Text);
				Assert.Equal(input, Assert.Single(changes));
			});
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
