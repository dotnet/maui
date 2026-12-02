using System.ComponentModel;
using System.Threading.Tasks;
using AndroidX.AppCompat.Widget;
using Google.Android.Material.TextField;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using AndroidEntry = Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.Entry;
using ImeAction = Android.Views.InputMethods.ImeAction;
using ImeFlags = Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.ImeFlags;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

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
		public Task ImeOptionsTakesPrecedenceOverReturnType()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var entry = new Entry { ReturnType = ReturnType.Search };
				var platformEntry = GetPlatformControl(CreateHandler<EntryHandler>(entry));
				Assert.Equal(ImeAction.Search, platformEntry.ImeOptions & ImeAction.ImeMaskAction);

				AndroidEntry.SetImeOptions(entry, ImeFlags.Send);
				Assert.Equal(ImeAction.Send, platformEntry.ImeOptions & ImeAction.ImeMaskAction);

				entry.ReturnType = ReturnType.Go;
				Assert.Equal(ImeAction.Send, platformEntry.ImeOptions & ImeAction.ImeMaskAction);

				entry.ClearValue(AndroidEntry.ImeOptionsProperty);
				Assert.Equal(ImeAction.Go, platformEntry.ImeOptions & ImeAction.ImeMaskAction);
			});
		}

		[Fact]
		public Task ReturnTypePreservesPreviouslyRegisteredMapping()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				const string key = nameof(IEntry.ReturnType);
				var mapper = new PropertyMapper<IEntry, IEntryHandler>();
				var callbackCount = 0;
				mapper.AppendToMapping(key, (_, _) => callbackCount++);

				Entry.RemapReturnTypeForAndroid(mapper);
				var mapping = mapper.GetProperty(key);
				Assert.NotNull(mapping);
				Entry.RemapReturnTypeForAndroid(mapper);
				Assert.Same(mapping, mapper.GetProperty(key));

				var entry = new Entry();
				var handler = new EntryHandler(mapper);
				mapping(handler, entry);
				Assert.Equal(1, callbackCount);

				AndroidEntry.SetImeOptions(entry, ImeFlags.Send);
				mapping(handler, entry);
				Assert.Equal(1, callbackCount);

				AndroidEntry.SetImeOptions(entry, ImeFlags.Default);
				mapping(handler, entry);
				Assert.Equal(2, callbackCount);
			});
		}

		[Fact]
		public Task ImeOptionsTakesPrecedenceWhenEntryAttachesToWindow()
		{
			SetupBuilder();
			var entry = new Entry { ReturnType = ReturnType.Search };
			AndroidEntry.SetImeOptions(entry, ImeFlags.Send);

			return CreateHandlerAndAddToWindow<EntryHandler>(entry, handler =>
			{
				var platformEntry = GetPlatformControl(handler);
				Assert.True(platformEntry.IsAttachedToWindow);
				Assert.Equal(ImeAction.Send, platformEntry.ImeOptions & ImeAction.ImeMaskAction);
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task DefaultImeOptionsDoesNotOverrideReturnType(bool setBeforeAttach)
		{
			SetupBuilder();
			var entry = new Entry { ReturnType = ReturnType.Search };
			if (setBeforeAttach)
				AndroidEntry.SetImeOptions(entry, ImeFlags.Default);

			return CreateHandlerAndAddToWindow<EntryHandler>(entry, handler =>
			{
				var platformEntry = GetPlatformControl(handler);
				if (!setBeforeAttach)
					AndroidEntry.SetImeOptions(entry, ImeFlags.Default);

				Assert.Equal(ImeAction.Search, platformEntry.ImeOptions & ImeAction.ImeMaskAction);

				entry.ReturnType = ReturnType.Go;
				Assert.Equal(ImeAction.Go, platformEntry.ImeOptions & ImeAction.ImeMaskAction);

				entry.ClearValue(AndroidEntry.ImeOptionsProperty);
				Assert.Equal(ImeAction.Go, platformEntry.ImeOptions & ImeAction.ImeMaskAction);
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

		[Fact]
		[Category(TestCategory.Entry)]
		public async Task VerticalFocusSearchReachesAnEntryThatSpansColumns()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Layout, LayoutHandler>();
					handlers.AddHandler<Button, ButtonHandler>();
					handlers.AddHandler<Entry, EntryHandler>();
				});
			});

			var entry = new Entry();
			var entryBelow = new Entry();
			var button = new Button { Text = "Button" };
			var grid = new Grid
			{
				WidthRequest = 300,
				HeightRequest = 300,
				ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition(), new ColumnDefinition() },
				RowDefinitions = { new RowDefinition(), new RowDefinition(), new RowDefinition() },
			};
			grid.Add(entry, 1, 0);
			grid.Add(entryBelow, 0, 1);
			grid.SetColumnSpan(entryBelow, 2);
			grid.Add(button, 2, 1);

			await AttachAndRun(grid, async _ =>
			{
				var editText = GetPlatformControl((EntryHandler)entry.Handler);
				var editTextBelow = GetPlatformControl((EntryHandler)entryBelow.Handler);
				await AssertEventually(() => editText.Height > 0 && editTextBelow.Height > 0);

				// A Button can't take the focus in touch mode otherwise
				((ButtonHandler)button.Handler).PlatformView.FocusableInTouchMode = true;

				Assert.Same(editTextBelow, editText.FocusSearch(global::Android.Views.FocusSearchDirection.Down));
				Assert.Same(editText, editTextBelow.FocusSearch(global::Android.Views.FocusSearchDirection.Up));
			});
		}
	}
}
