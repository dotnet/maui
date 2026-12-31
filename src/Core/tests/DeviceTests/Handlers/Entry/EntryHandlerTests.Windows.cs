using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

using NativeTextAlignment = Microsoft.UI.Xaml.TextAlignment;
using NativeVerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment;

namespace Microsoft.Maui.DeviceTests
{
	public partial class EntryHandlerTests
	{
		const string NativeStrokeKey = "TextControlBorderBrushFocused";
		const string NativeThicknessKey = "TextControlBorderThemeThicknessFocused";
		const string UnsetStrokeKey = "TextControlBorderBrushDisabled";

		[Fact]
		public Task InputBorderGradientSkipsUnresolvedStops() => InvokeOnMainThreadAsync(() =>
		{
			var entry = new EntryStub
			{
				Stroke = new LinearGradientPaint(
					[new(0, Colors.Red), new(0.5f, null), new(1, Colors.Blue)],
					new Point(0, 0), new Point(1, 0))
			};
			var native = CreateHandler<EntryHandler>(entry).PlatformView;

			var brush = Assert.IsType<LinearGradientBrush>(native.Resources[NativeStrokeKey]);
			Assert.Collection(brush.GradientStops,
				stop => Assert.Equal(Colors.Red.ToWindowsColor(), stop.Color),
				stop => Assert.Equal(Colors.Blue.ToWindowsColor(), stop.Color));
		});

		[Fact]
		public Task InputBorderPreservesAndRestoresNativeResourcesAndRadius() => InvokeOnMainThreadAsync(() =>
		{
			var entry = new EntryStub();
			var handler = CreateHandler<NativeBorderEntryHandler>(entry);
			var native = handler.PlatformView;
			var resources = native.Resources;
			var originalBrush = handler.OriginalBrush;
			AssertNativeBorder();

			entry.Stroke = new SolidPaint(Colors.Red);
			entry.StrokeThickness = 4;
			entry.CornerRadius = 8;
			handler.UpdateValue(nameof(IInputBorder.Stroke));
			handler.UpdateValue(nameof(IInputBorder.StrokeThickness));
			handler.UpdateValue(nameof(IInputBorder.CornerRadius));
			Assert.NotSame(originalBrush, resources[NativeStrokeKey]);
			Assert.Contains(resources.Keys, key => Equals(key, UnsetStrokeKey));
			Assert.Equal(Colors.Red.ToWindowsColor(), Assert.IsType<SolidColorBrush>(resources[UnsetStrokeKey]).Color);
			Assert.Equal(new UI.Xaml.Thickness(4), Assert.IsType<UI.Xaml.Thickness>(resources[NativeThicknessKey]));
			Assert.Equal(new UI.Xaml.CornerRadius(8), native.CornerRadius);

			entry.Stroke = null;
			entry.StrokeThickness = null;
			entry.CornerRadius = null;
			handler.UpdateValue(nameof(IInputBorder.Stroke));
			handler.UpdateValue(nameof(IInputBorder.StrokeThickness));
			handler.UpdateValue(nameof(IInputBorder.CornerRadius));
			AssertNativeBorder();

			void AssertNativeBorder()
			{
				Assert.Same(originalBrush, resources[NativeStrokeKey]);
				Assert.DoesNotContain(resources.Keys, key => Equals(key, UnsetStrokeKey));
				Assert.Equal(new UI.Xaml.Thickness(1, 2, 3, 4), Assert.IsType<UI.Xaml.Thickness>(resources[NativeThicknessKey]));
				Assert.Equal(new UI.Xaml.CornerRadius(2, 3, 4, 5), native.CornerRadius);
			}
		});

		sealed class NativeBorderEntryHandler : EntryHandler
		{
			public SolidColorBrush OriginalBrush { get; } = new(Colors.Blue.ToWindowsColor());

			protected override TextBox CreatePlatformView()
			{
				var native = base.CreatePlatformView();
				native.Resources[NativeStrokeKey] = OriginalBrush;
				native.Resources[NativeThicknessKey] = new UI.Xaml.Thickness(1, 2, 3, 4);
				native.CornerRadius = new UI.Xaml.CornerRadius(2, 3, 4, 5);
				return native;
			}
		}

		[Fact]
		public async Task ReenablingEntryDeleteButtonExpandsZeroWidthColumn()
		{
			var entry = new EntryStub { Text = "entry", ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
			await AttachAndRun(entry, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var editor = handler.PlatformView;
				var deleteButton = Assert.IsAssignableFrom<Button>(editor.GetDescendantByName<Button>("DeleteButton"));
				var column = Assert.IsAssignableFrom<Grid>(deleteButton.Parent).ColumnDefinitions[Grid.GetColumn(deleteButton)];
				column.Width = new Microsoft.UI.Xaml.GridLength(0);

				entry.ClearButtonVisibility = ClearButtonVisibility.Never;
				handler.UpdateValue(nameof(IEntry.ClearButtonVisibility));
				Assert.False(deleteButton.IsEnabled);
				Assert.Equal(0d, column.Width.Value);

				entry.ClearButtonVisibility = ClearButtonVisibility.WhileEditing;
				handler.UpdateValue(nameof(IEntry.ClearButtonVisibility));
				Assert.True(deleteButton.IsEnabled);
				Assert.True(column.Width.IsAuto);
			});
		}

		[Theory(DisplayName = "VerticalTextAlignment Works Correctly with hidden Entry")]
		[InlineData(TextAlignment.Start)]
		[InlineData(TextAlignment.Center)]
		[InlineData(TextAlignment.End)]
		public async Task VerticalTextAlignmentWorksCorrectlyWithHiddenEntry(TextAlignment textAlignment)
		{
			var layout = new LayoutStub();

			var entry = new EntryStub
			{
				Text = "Test",
				Visibility = Visibility.Collapsed,
				VerticalTextAlignment = textAlignment,
			};

			var button = new ButtonStub
			{
				Text = "Change TextAlignment"
			};

			layout.Add(entry);
			layout.Add(button);

			var clicked = false;

			button.Clicked += delegate
			{
				entry.Visibility = Visibility.Visible;
				clicked = true;
			};

			await PerformClick(button);

			Assert.True(clicked);

			var platformAlignment = GetNativeVerticalTextAlignment(textAlignment);

			// Attach for windows because it uses control templates

			var values = await AttachAndRun(entry, (handler) =>
					new
					{
						ViewValue = entry.VerticalTextAlignment,
						PlatformViewValue = GetNativeVerticalTextAlignment(handler)
					});

			Assert.Equal(textAlignment, values.ViewValue);
			Assert.Equal(platformAlignment, values.PlatformViewValue);
		}

		[Theory(DisplayName = "MaxLength Works Correctly"
#if WINDOWS
			, Skip = "https://github.com/dotnet/maui/issues/7939"
#endif
		)]
		[InlineData("123")]
		[InlineData("Hello")]
		[InlineData("Goodbye")]
		public async Task MaxLengthWorksCorrectly(string text)
		{
			const int maxLength = 4;

			var entry = new EntryStub
			{
				Text = text,
				MaxLength = maxLength
			};

			var expectedText = text.Length > maxLength ? text.Substring(0, maxLength) : text;
			var platformText = await GetValueAsync(entry, GetNativeText);

			Assert.Equal(expectedText, platformText);
		}

		static TextBox GetNativeEntry(EntryHandler entryHandler) =>
			entryHandler.PlatformView;

		double GetNativeCharacterSpacing(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).CharacterSpacing;

		static string GetNativeText(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).Text;

		internal static void SetNativeText(EntryHandler entryHandler, string text) =>
			GetNativeEntry(entryHandler).Text = text;

		internal static int GetCursorStartPosition(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).GetCursorPosition();

		internal static void UpdateCursorStartPosition(EntryHandler entryHandler, int position) =>
			GetNativeEntry(entryHandler).SelectionStart = position;

		Color GetNativeTextColor(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).Resources.TryGet<SolidColorBrush>("TextControlForeground").ToColor();

		bool GetNativeIsPassword(EntryHandler entryHandler) =>
			((MauiPasswordTextBox)GetNativeEntry(entryHandler)).IsPassword;

		string GetNativePlaceholder(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).PlaceholderText;

		bool GetNativeIsTextPredictionEnabled(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).IsTextPredictionEnabled;

		bool GetNativeIsSpellCheckEnabled(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).IsSpellCheckEnabled;

		bool GetNativeIsReadOnly(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).IsReadOnly;

		bool IsInputScopeEquals(InputScope inputScope, InputScopeNameValue nameValue)
		{
			if (inputScope == null || inputScope.Names.Count == 0)
				return false;

			return inputScope.Names[0].NameValue == nameValue;
		}

		bool GetNativeIsNumericKeyboard(EntryHandler entryHandler) =>
			IsInputScopeEquals(GetNativeEntry(entryHandler).InputScope, InputScopeNameValue.Number);

		bool GetNativeIsEmailKeyboard(EntryHandler entryHandler) =>
			IsInputScopeEquals(GetNativeEntry(entryHandler).InputScope, InputScopeNameValue.EmailSmtpAddress);

		bool GetNativeIsTelephoneKeyboard(EntryHandler entryHandler) =>
			IsInputScopeEquals(GetNativeEntry(entryHandler).InputScope, InputScopeNameValue.TelephoneNumber);

		bool GetNativeIsUrlKeyboard(EntryHandler entryHandler) =>
			IsInputScopeEquals(GetNativeEntry(entryHandler).InputScope, InputScopeNameValue.Url);

		bool GetNativeIsTextKeyboard(EntryHandler entryHandler) =>
			IsInputScopeEquals(GetNativeEntry(entryHandler).InputScope, InputScopeNameValue.Default);

		bool GetNativeIsChatKeyboard(EntryHandler entryHandler) =>
			IsInputScopeEquals(GetNativeEntry(entryHandler).InputScope, InputScopeNameValue.Chat);

		bool GetNativeClearButtonVisibility(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).GetClearButtonVisibility();

		NativeTextAlignment GetNativeHorizontalTextAlignment(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).TextAlignment;

		NativeVerticalAlignment GetNativeVerticalTextAlignment(EntryHandler entryHandler)
		{
			var textBox = GetNativeEntry(entryHandler);

			var sv = textBox.GetDescendantByName<ScrollViewer>("ContentElement");
			var placeholder = textBox.GetDescendantByName<TextBlock>("PlaceholderTextContentPresenter");

			Assert.Equal(sv.VerticalAlignment, placeholder.VerticalAlignment);

			return sv.VerticalAlignment;
		}

		NativeVerticalAlignment GetNativeVerticalTextAlignment(TextAlignment textAlignment) =>
			textAlignment.ToPlatformVerticalAlignment();

		int GetNativeCursorPosition(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).GetCursorPosition();

		int GetNativeSelectionLength(EntryHandler entryHandler) =>
			GetNativeEntry(entryHandler).SelectionLength;

		Button GetNativeButton(ButtonHandler buttonHandler) =>
			buttonHandler.PlatformView;

		Task PerformClick(IButton button)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var platformButton = GetNativeButton(CreateHandler<ButtonHandler>(button));
				var ap = new ButtonAutomationPeer(platformButton);
				var ip = ap.GetPattern(PatternInterface.Invoke) as IInvokeProvider;
				ip?.Invoke();
			});
		}
	}
}