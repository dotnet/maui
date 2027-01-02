using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AndroidX.AppCompat.Widget;
using AndroidX.Core.View.Accessibility;
using global::Android.Content.Res;
using global::Android.Text;
using global::Android.Text.Method;
using global::Android.Views.InputMethods;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using AColor = Android.Graphics.Color;
using AEditText = Android.Widget.EditText;
using ALinearLayout = Android.Widget.LinearLayout;
using ATextView = Android.Widget.TextView;
using AView = Android.Views.View;
using AViewGroup = Android.Views.ViewGroup;
using FocusSearchDirection = Android.Views.FocusSearchDirection;

namespace Microsoft.Maui.DeviceTests
{
	public partial class EntryHandlerTests
	{
		[Fact]
		public void RecolorReusesUniformStateListAfterColorChanges()
		{
			using var original = PlatformInterop.GetEditTextColorStateList(AColor.Green, AColor.Blue);
			var red = PlatformInterop.CreateEditTextColorStateList(original, AColor.Red);
			Assert.NotNull(red);
			var blue = PlatformInterop.CreateEditTextColorStateList(red, AColor.Blue);
			Assert.NotNull(blue);

			Assert.Same(red, PlatformInterop.CreateEditTextColorStateList(blue, AColor.Red));
			Assert.Null(PlatformInterop.CreateEditTextColorStateList(red, AColor.Red));
			Assert.Equal(AColor.Red, red.GetColorForState([global::Android.Resource.Attribute.StateEnabled], AColor.Transparent));
			Assert.Equal(AColor.Red, red.GetColorForState([], AColor.Transparent));
			Assert.Equal(AColor.Blue, original.GetColorForState([], AColor.Transparent));
		}

		[Fact]
		public void RecolorKeepsCustomStateListWhenEnabledAndDisabledColorsMatch()
		{
			using var custom = new ColorStateList(
				[[global::Android.Resource.Attribute.StateFocused], [global::Android.Resource.Attribute.StateEnabled], []],
				[AColor.Blue.ToArgb(), AColor.Red.ToArgb(), AColor.Red.ToArgb()]);

			Assert.Null(PlatformInterop.CreateEditTextColorStateList(custom, AColor.Red));
		}

		[Theory]
		[InlineData("sk-SK", false, "3,14")]
		[InlineData("sk-SK", true, "3,14")]
		[InlineData("pl-PL", false, "3,14")]
		[InlineData("en-US", false, "3.14")]
		public async Task NumericKeyboardLocalizesPeriodInput(string culture, bool isPassword, string expected)
		{
			var entry = new EntryStub { Keyboard = Keyboard.Numeric, IsPassword = isPassword };

			await GetValueAsync(entry, handler =>
			{
				var previousCulture = CultureInfo.CurrentCulture;
				try
				{
					CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
					handler.PlatformView.SetInputType(entry);
					using var editorInfo = new EditorInfo();
					using var inputConnection = handler.PlatformView.OnCreateInputConnection(editorInfo);
					Assert.NotNull(inputConnection);

					foreach (var text in new[] { "3", ".", "14" })
					{
						using var source = new Java.Lang.String(text);
						Assert.True(inputConnection.CommitText(source, 1));
					}

					Assert.Equal(expected, handler.PlatformView.Text);
					Assert.Equal(expected, entry.Text);
					Assert.Equal(expected.Length, handler.PlatformView.SelectionStart);
					Assert.True(handler.PlatformView.InputType.HasFlag(InputTypes.NumberFlagDecimal));
					Assert.True(handler.PlatformView.InputType.HasFlag(InputTypes.NumberFlagSigned));
					Assert.Equal(isPassword, handler.PlatformView.InputType.HasFlag(InputTypes.NumberVariationPassword));
					return true;
				}
				finally
				{
					CultureInfo.CurrentCulture = previousCulture;
				}
			});
		}

		[Fact(DisplayName = "Numeric keyboard accepts Polish decimal separator")]
		public async Task NumericKeyboardAcceptsPolishDecimalSeparator()
		{
			var entry = new EntryStub
			{
				IsPassword = false,
				Keyboard = Keyboard.Numeric
			};

			var values = await GetValueAsync(entry, handler =>
			{
				var previousCulture = CultureInfo.CurrentCulture;

				try
				{
					CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pl-PL");
					handler.PlatformView.SetInputType(entry);

					using var editorInfo = new EditorInfo();
					var inputConnection = handler.PlatformView.OnCreateInputConnection(editorInfo);

					Assert.NotNull(inputConnection);
					Assert.True(inputConnection.CommitText(new Java.Lang.String("1,5"), 1));

					return new
					{
						handler.PlatformView.Text,
						IsLocalizedDigitsKeyListener = handler.PlatformView.KeyListener is LocalizedDigitsKeyListener,
						handler.PlatformView.InputType
					};
				}
				finally
				{
					CultureInfo.CurrentCulture = previousCulture;
				}
			});

			Assert.Equal("1,5", values.Text);
			Assert.True(values.IsLocalizedDigitsKeyListener);
			Assert.True(values.InputType.HasFlag(InputTypes.ClassNumber));
			Assert.True(values.InputType.HasFlag(InputTypes.NumberFlagDecimal));
			Assert.True(values.InputType.HasFlag(InputTypes.NumberFlagSigned));
			Assert.False(values.InputType.HasFlag(InputTypes.NumberVariationPassword));
		}

		[Fact(DisplayName = "Semantic description initializes accessibility content description")]
		public async Task SemanticDescriptionInitializesAccessibilityContentDescription()
		{
			const string description = "Entry description";
			const string text = "Entry text";
			var entry = new EntryStub { Text = text };
			entry.Semantics.Description = description;

			var values = await GetValueAsync(entry, handler =>
			{
				using var info = AccessibilityNodeInfoCompat.Obtain();
				handler.PlatformView.UpdateSemanticNodeInfo(entry, info);

				return new
				{
					info.ContentDescription,
					info.Text
				};
			});

			Assert.Equal(description, values.ContentDescription);
			Assert.Equal($"{description}, {text}", values.Text);
		}

		[Theory(DisplayName = "Validates Keyboard updates correctly using IsPassword")]
		[InlineData(nameof(Keyboard.Text), false)]
		[InlineData(nameof(Keyboard.Numeric), true)]
		public async Task ValidateNumericKeyboardUpdatesCorrectlyWithIsPassword(string keyboardName, bool expected)
		{
			var layout = new LayoutStub();

			var keyboard = (Keyboard)typeof(Keyboard).GetProperty(keyboardName).GetValue(null);

			var entry = new EntryStub()
			{
				IsPassword = false,
				Keyboard = keyboard,
				Text = "Password"
			};

			var button = new ButtonStub
			{
				Text = "Change IsPassword"
			};

			layout.Add(entry);
			layout.Add(button);

			var clicked = false;

			button.Clicked += delegate
			{
				entry.IsPassword = !entry.IsPassword;
				clicked = true;
			};

			await PerformClick(button); // IsPassword = true
			Assert.True(clicked);

			await PerformClick(button); // IsPassword = false

			await ValidatePropertyInitValue(entry, () => expected, GetNativeIsNumericKeyboard, expected);
		}

		[Fact(DisplayName = "Entry Background Updates Correctly")]
		public async Task BackgroundUpdatesCorrectly()
		{
			var expected = Colors.Red;

			var layout = new LayoutStub();

			var entry = new EntryStub
			{
				Text = "Entry",
				Background = new SolidPaintStub(Colors.Yellow),
			};

			var button = new ButtonStub
			{
				Text = "Change Background"
			};

			layout.Add(entry);
			layout.Add(button);

			var clicked = false;

			button.Clicked += delegate
			{
				entry.Background = new SolidPaintStub(expected);
				clicked = true;
			};

			await PerformClick(button);

			Assert.True(clicked);

			await ValidateHasColor(entry, expected);
		}

		[Theory(DisplayName = "ClearButton Color Initializes Correctly")]
		[InlineData(0xFFFF0000)]
		[InlineData(0xFF00FF00)]
		[InlineData(0xFF0000FF)]
		public async Task ClearButtonColorInitializesCorrectly(uint color)
		{
			var expected = Color.FromUint(color);

			var entry = new EntryStub()
			{
				Text = "Test",
				TextColor = expected,
				ClearButtonVisibility = ClearButtonVisibility.WhileEditing
			};

			entry.Focus();

			await ValidateHasColor(entry, expected);
		}

		[Fact(DisplayName = "ReadOnly Entry Is Still Focusable")]
		public async Task ReadOnlyEntryIsFocusable()
		{
			var entry = new EntryStub() { IsReadOnly = true };

			var focusable = await GetValueAsync(entry, handler =>
				GetNativeEntry(handler).Focusable && GetNativeEntry(handler).FocusableInTouchMode);

			Assert.True(focusable);
		}

		[Theory(DisplayName = "Updating Input Properties Keeps Entry ReadOnly")]
		[InlineData(nameof(IEntry.Keyboard), false)]
		[InlineData(nameof(IEntry.IsPassword), false)]
		[InlineData(nameof(IEntry.IsTextPredictionEnabled), false)]
		[InlineData(nameof(IEntry.IsTextPredictionEnabled), true)]
		[InlineData(nameof(IEntry.IsSpellCheckEnabled), false)]
		public async Task UpdatingInputPropertiesKeepsEntryReadOnly(string propertyName, bool isTextPredictionEnabled)
		{
			var entry = new EntryStub() { IsReadOnly = true };

			var (isReadOnly, keyListener) = await GetValueAsync(entry, handler =>
			{
				entry.Keyboard = Keyboard.Numeric;
				entry.IsPassword = true;
				entry.IsTextPredictionEnabled = isTextPredictionEnabled;
				entry.IsSpellCheckEnabled = false;
				handler.UpdateValue(propertyName);

				return (GetNativeIsReadOnly(handler), GetNativeEntry(handler).KeyListener);
			});

			Assert.True(isReadOnly);
			// Setting even a TYPE_NULL InputType installs a key listener, which lets hardware keys type into the text
			Assert.Null(keyListener);
		}

		[Fact(DisplayName = "ReadOnly Entry Does Not Show Clear Button When Focused")]
		public async Task ReadOnlyEntryDoesNotShowClearButtonWhenFocused()
		{
			var entry = new EntryStub()
			{
				Text = "Test",
				IsReadOnly = true,
				ClearButtonVisibility = ClearButtonVisibility.WhileEditing
			};

			var handler = await CreateHandlerAsync(entry);

			await InvokeOnMainThreadAsync(() => handler.PlatformView.AttachAndRun(async () =>
			{
				handler.PlatformView.RequestFocus();
				await handler.PlatformView.WaitForFocused();

				Assert.Null(handler.PlatformView.GetCompoundDrawables()[2]);
			}));
		}

		[Theory(DisplayName = "Tab Navigation Enters And Leaves A ReadOnly Entry")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TabNavigationEntersAndLeavesReadOnlyEntry(bool material3)
		{
			var entries = new[]
			{
				new EntryStub() { Text = "Before" },
				new EntryStub() { Text = "Read-only", IsReadOnly = true },
				new EntryStub() { Text = "After" },
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var layout = new ALinearLayout(MauiContext.Context) { Orientation = global::Android.Widget.Orientation.Vertical };
				var editTexts = new AEditText[entries.Length];

				for (int i = 0; i < entries.Length; i++)
				{
					AView platformView = material3
						? CreateHandler<EntryHandler2>(entries[i]).PlatformView
						: CreateHandler<EntryHandler>(entries[i]).PlatformView;

					// Android doesn't focus zero-sized views, and nothing lays these out with MAUI here
					layout.AddView(platformView, new ALinearLayout.LayoutParams(AViewGroup.LayoutParams.MatchParent, 150));
					editTexts[i] = platformView as AEditText ?? ((AViewGroup)platformView).GetChildrenOfType<AEditText>().First();
				}

				await layout.AttachAndRun(async () =>
				{
					editTexts[0].RequestFocus();
					await editTexts[0].WaitForFocused();

					// Tab and Shift+Tab move the focus to FocusSearch(Forward) and FocusSearch(Backward)
					Assert.Equal(editTexts[1], editTexts[0].FocusSearch(FocusSearchDirection.Forward));
					Assert.True(editTexts[1].RequestFocus());
					Assert.Equal(editTexts[2], editTexts[1].FocusSearch(FocusSearchDirection.Forward));
					Assert.Equal(editTexts[0], editTexts[1].FocusSearch(FocusSearchDirection.Backward));
				});
			});
		}

		[Fact(DisplayName = "Padding is the same after background changes")]
		public async Task PaddingDoesntChangeAfterBackground()
		{
			var paddingLeft = 0;
			var paddingTop = 0;
			var paddingRight = 0;
			var paddingBottom = 0;

			var entry = new EntryStub();

			entry.PropertyMapperOverrides = new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper)
			{
				["MyCustomization"] = (handler, view) =>
				{
					handler.PlatformView.SetPadding(paddingLeft, paddingTop, paddingRight, paddingBottom);
				}
			};

			var paddingLeftNative = await GetValueAsync(entry, h => h.PlatformView.PaddingLeft);
			var paddingRightNative = await GetValueAsync(entry, h => h.PlatformView.PaddingRight);
			var paddingTopNative = await GetValueAsync(entry, h => h.PlatformView.PaddingTop);
			var paddingBottomNative = await GetValueAsync(entry, h => h.PlatformView.PaddingBottom);
			Assert.Equal(paddingLeft, paddingLeftNative);
			Assert.Equal(paddingTop, paddingTopNative);
			Assert.Equal(paddingRight, paddingRightNative);
			Assert.Equal(paddingBottom, paddingBottomNative);
			entry.Background = new SolidPaint(Colors.Red);
			var paddingLeftNativeAfter = await GetValueAsync(entry, h => h.PlatformView.PaddingLeft);
			var paddingRightNativeAfter = await GetValueAsync(entry, h => h.PlatformView.PaddingRight);
			var paddingTopNativeAfter = await GetValueAsync(entry, h => h.PlatformView.PaddingTop);
			var paddingBottomNativeAfter = await GetValueAsync(entry, h => h.PlatformView.PaddingBottom);
			Assert.Equal(paddingLeft, paddingLeftNative);
			Assert.Equal(paddingTop, paddingTopNativeAfter);
			Assert.Equal(paddingRight, paddingRightNativeAfter);
			Assert.Equal(paddingBottom, paddingBottomNativeAfter);
		}


		[Fact(DisplayName = "Clearing the input border keeps a background removed in platform code removed")]
		public async Task ClearingInputBorderKeepsRemovedBackgroundRemoved()
		{
			var entry = new EntryStub();
			entry.PropertyMapperOverrides = new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper)
			{
				["RemoveNativeBackground"] = (handler, view) => handler.PlatformView.Background = null
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<EntryHandler>(entry);
				Assert.Null(handler.PlatformView.Background);

				entry.StrokeThickness = 2;
				handler.UpdateValue(nameof(IInputBorder.StrokeThickness));
				Assert.NotNull(handler.PlatformView.Background);

				entry.StrokeThickness = null;
				handler.UpdateValue(nameof(IInputBorder.StrokeThickness));
				Assert.Null(handler.PlatformView.Background);
			});
		}

		[Fact(DisplayName = "Clearing the input border restores the replaced native background")]
		public async Task ClearingInputBorderRestoresReplacedNativeBackground()
		{
			var entry = new EntryStub();
			var custom = new global::Android.Graphics.Drawables.ColorDrawable(AColor.Orange);
			entry.PropertyMapperOverrides = new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper)
			{
				["CustomNativeBackground"] = (handler, view) => handler.PlatformView.Background = custom
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<EntryHandler>(entry);
				Assert.Same(custom, handler.PlatformView.Background);

				entry.Stroke = new SolidPaint(Colors.Red);
				handler.UpdateValue(nameof(IInputBorder.Stroke));
				Assert.NotSame(custom, handler.PlatformView.Background);

				entry.Stroke = null;
				handler.UpdateValue(nameof(IInputBorder.Stroke));
				Assert.Same(custom, handler.PlatformView.Background);
			});
		}

		[Fact]
		public Task InputBorderDrawsWithAnInitiallyInvalidRadialGradientRadius() => InvokeOnMainThreadAsync(() =>
		{
			PaintGradientStop[] stops = [new(0, Colors.Red), new(1, Colors.Blue)];
			var center = new Point(0.5, 0);
			var entry = new EntryStub { Stroke = new RadialGradientPaint(stops, center, 0), StrokeThickness = 4 };
			var handler = CreateHandler<EntryHandler>(entry);
			var native = handler.PlatformView;
			native.Layout(0, 0, 120, 60);
			using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(120, 60, global::Android.Graphics.Bitmap.Config.Argb8888!);
			using var canvas = new global::Android.Graphics.Canvas(bitmap);

			native.Draw(canvas);
			Assert.Equal(AColor.Blue.ToArgb(), bitmap.GetPixel(60, 1));

			entry.Stroke = new RadialGradientPaint(stops, center, 0.5);
			handler.UpdateValue(nameof(IInputBorder.Stroke));
			bitmap.EraseColor(AColor.Transparent);
			native.Draw(canvas);
			var gradientStroke = new AColor(bitmap.GetPixel(60, 1));
			Assert.True(gradientStroke.R > gradientStroke.B);
		});

		[Fact]
		public async Task InputBorderKeepsTextClearOfTheStrokeAndRestoresPadding()
		{
			var entry = new EntryStub { Text = "Bordered text" };
			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<EntryHandler>(entry);
				var native = handler.PlatformView;
				native.SetPadding(3, 5, 7, 9);

				foreach (var thickness in new double[] { 2, 6 })
				{
					entry.StrokeThickness = thickness;
					handler.UpdateValue(nameof(IInputBorder.StrokeThickness));

					var horizontal = (int)native.ToPixels(thickness + 8);
					var vertical = (int)native.ToPixels(thickness);
					Assert.Equal((3 + horizontal, 5 + vertical, 7 + horizontal, 9 + vertical),
						(native.PaddingLeft, native.PaddingTop, native.PaddingRight, native.PaddingBottom));
				}

				entry.StrokeThickness = null;
				handler.UpdateValue(nameof(IInputBorder.StrokeThickness));
				Assert.Equal((3, 5, 7, 9), (native.PaddingLeft, native.PaddingTop, native.PaddingRight, native.PaddingBottom));
			});
		}

		[Fact(DisplayName = "PlaceholderColor Initializes Correctly")]
		public async Task PlaceholderColorInitializesCorrectly()
		{
			var entry = new EntryStub()
			{
				Placeholder = "Test",
				PlaceholderColor = Colors.Yellow
			};

			await ValidatePropertyInitValue(entry, () => entry.PlaceholderColor, GetNativePlaceholderColor, entry.PlaceholderColor);
		}

		[Fact(DisplayName = "ReturnType Initializes Correctly")]
		public async Task ReturnTypeInitializesCorrectly()
		{
			var xplatReturnType = ReturnType.Next;
			var entry = new EntryStub()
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

		[Fact(DisplayName = "Horizontal TextAlignment Initializes Correctly")]
		public async Task HorizontalTextAlignmentInitializesCorrectly()
		{
			var xplatHorizontalTextAlignment = TextAlignment.End;

			var entry = new EntryStub()
			{
				Text = "Test",
				HorizontalTextAlignment = xplatHorizontalTextAlignment
			};

			global::Android.Views.TextAlignment expectedValue = global::Android.Views.TextAlignment.ViewEnd;

			var values = await GetValueAsync(entry, (handler) =>
			{
				return new
				{
					ViewValue = entry.HorizontalTextAlignment,
					PlatformViewValue = GetNativeHorizontalTextAlignment(handler)
				};
			});

			Assert.Equal(xplatHorizontalTextAlignment, values.ViewValue);
			values.PlatformViewValue.AssertHasFlag(expectedValue);
		}

		static AppCompatEditText GetNativeEntry(EntryHandler entryHandler) =>
			entryHandler.PlatformView;

		string GetNativeText(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).Text;

		internal static void SetNativeText(EntryHandler entryHandler, string text) =>
			GetNativeEntry(entryHandler).Text = text;

		internal static int GetCursorStartPosition(EntryHandler entryHandler)
		{
			var control = GetNativeEntry(entryHandler);
			return control.SelectionStart;
		}

		internal static void UpdateCursorStartPosition(EntryHandler entryHandler, int position)
		{
			var control = GetNativeEntry(entryHandler);
			control.SetSelection(position);
		}

		Color GetNativeTextColor(EntryHandler entryHandler)
		{
			int currentTextColorInt = GetNativeEntry(entryHandler).CurrentTextColor;
			AColor currentTextColor = new AColor(currentTextColorInt);
			return currentTextColor.ToColor();
		}

		bool GetNativeIsPassword(EntryHandler entryHandler)
		{
			var inputType = GetNativeEntry(entryHandler).InputType;
			return inputType.HasFlag(InputTypes.TextVariationPassword) || inputType.HasFlag(InputTypes.NumberVariationPassword);
		}

		bool GetNativeIsTextPredictionEnabled(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).InputType.HasFlag(InputTypes.TextFlagAutoCorrect);

		bool GetNativeIsSpellCheckEnabled(EntryHandler entryHandler) =>
			!GetNativeEntry(entryHandler).InputType.HasFlag(InputTypes.TextFlagNoSuggestions);

		string GetNativePlaceholder(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).Hint;

		Color GetNativePlaceholderColor(EntryHandler entryHandler)
		{
			int currentHintTextColor = GetNativeEntry(entryHandler).CurrentHintTextColor;
			AColor currentPlaceholderColor = new AColor(currentHintTextColor);
			return currentPlaceholderColor.ToColor();
		}

		bool GetNativeIsReadOnly(EntryHandler entryHandler) =>
			!GetNativeEntry(entryHandler).OnCheckIsTextEditor();

		bool GetNativeIsNumericKeyboard(EntryHandler entryHandler)
		{
			var editText = GetNativeEntry(entryHandler);
			var inputTypes = editText.InputType;

			return editText.KeyListener is NumberKeyListener
				&& (inputTypes.HasFlag(InputTypes.NumberFlagDecimal) && inputTypes.HasFlag(InputTypes.ClassNumber) && inputTypes.HasFlag(InputTypes.NumberFlagSigned));
		}

		bool GetNativeIsChatKeyboard(EntryHandler entryHandler)
		{
			var editText = GetNativeEntry(entryHandler);
			var inputTypes = editText.InputType;

			return inputTypes.HasFlag(InputTypes.ClassText) && inputTypes.HasFlag(InputTypes.TextFlagCapSentences) && inputTypes.HasFlag(InputTypes.TextFlagAutoComplete);
		}

		bool GetNativeIsEmailKeyboard(EntryHandler entryHandler)
		{
			var editText = GetNativeEntry(entryHandler);
			var inputTypes = editText.InputType;

			return (inputTypes.HasFlag(InputTypes.ClassText) && inputTypes.HasFlag(InputTypes.TextVariationEmailAddress));
		}

		bool GetNativeIsTelephoneKeyboard(EntryHandler entryHandler)
		{
			var editText = GetNativeEntry(entryHandler);
			var inputTypes = editText.InputType;

			return inputTypes.HasFlag(InputTypes.ClassPhone);
		}

		bool GetNativeIsUrlKeyboard(EntryHandler entryHandler)
		{
			var editText = GetNativeEntry(entryHandler);
			var inputTypes = editText.InputType;

			return inputTypes.HasFlag(InputTypes.ClassText) && inputTypes.HasFlag(InputTypes.TextVariationUri);
		}

		bool GetNativeIsTextKeyboard(EntryHandler entryHandler)
		{
			var editText = GetNativeEntry(entryHandler);
			var inputTypes = editText.InputType;

			return inputTypes.HasFlag(InputTypes.ClassText) && inputTypes.HasFlag(InputTypes.TextFlagCapSentences) && inputTypes.HasFlag(InputTypes.TextFlagAutoComplete);
		}

		global::Android.Views.TextAlignment GetNativeHorizontalTextAlignment(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).TextAlignment;

		global::Android.Views.GravityFlags GetNativeVerticalTextAlignment(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).Gravity & global::Android.Views.GravityFlags.VerticalGravityMask;

		global::Android.Views.GravityFlags GetNativeVerticalTextAlignment(TextAlignment textAlignment) =>
			textAlignment.ToVerticalGravityFlags();

		ImeAction GetNativeReturnType(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).ImeOptions;

		bool GetNativeClearButtonVisibility(EntryHandler entryHandler)
		{
			var nativeEntry = GetNativeEntry(entryHandler);
			var unfocusedDrawables = nativeEntry.GetCompoundDrawables();

			bool compoundsValidWhenUnfocused = !unfocusedDrawables.Any(a => a != null);

			// This will display 'X' drawable.
			nativeEntry.RequestFocus();

			var focusedDrawables = nativeEntry.GetCompoundDrawables();

			// Index 2 for FlowDirection.LeftToRight.
			bool compoundsValidWhenFocused = focusedDrawables.Length == 4 && focusedDrawables[2] != null;

			return compoundsValidWhenFocused && compoundsValidWhenUnfocused;
		}

		[Fact(DisplayName = "CharacterSpacing Initializes Correctly")]
		public async Task CharacterSpacingInitializesCorrectly()
		{
			var xplatCharacterSpacing = 4;

			var entry = new EntryStub()
			{
				CharacterSpacing = xplatCharacterSpacing,
				Text = "Some Test Text"
			};

			float expectedValue = entry.CharacterSpacing.ToEm();

			var values = await GetValueAsync(entry, (handler) =>
			{
				return new
				{
					ViewValue = entry.CharacterSpacing,
					PlatformViewValue = GetNativeCharacterSpacing(handler)
				};
			});

			Assert.Equal(xplatCharacterSpacing, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue, EmCoefficientPrecision);
		}

		double GetNativeCharacterSpacing(EntryHandler entryHandler)
		{
			var editText = GetNativeEntry(entryHandler);

			if (editText != null)
			{
				return editText.LetterSpacing;
			}

			return -1;
		}

		int GetNativeCursorPosition(EntryHandler entryHandler)
		{
			var editText = GetNativeEntry(entryHandler);

			if (editText != null)
				return editText.SelectionEnd;

			return -1;
		}

		int GetNativeSelectionLength(EntryHandler entryHandler)
		{
			var editText = GetNativeEntry(entryHandler);

			if (editText != null)
				return editText.SelectionEnd - editText.SelectionStart;

			return -1;
		}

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
