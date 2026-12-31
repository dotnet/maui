#if ANDROID || IOS
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests
{
	[Category(UITestCategories.SafeAreaEdges)]
	public class SafeArea_ScrollViewFeatureTests : _GalleryUITest
	{
		public const string SafeAreaFeatureMatrix = "SafeArea Feature Matrix";
		public override string GalleryPageName => SafeAreaFeatureMatrix;
		private const int PixelTolerance = 1;

		public SafeArea_ScrollViewFeatureTests(TestDevice device)
			: base(device)
		{
		}

		/// <summary>
		/// Reads and parses safe area inset values from the SafeAreaInsetsLabel.
		/// Format: "L:{left},T:{top},R:{right},B:{bottom},KH:{keyboardHeight},CoL:{cutoutLeft},CoR:{cutoutRight}"
		/// </summary>
		private (int Left, int Top, int Right, int Bottom, int KeyboardHeight, int CutoutL, int CutoutR) GetSafeAreaInsets()
		{
			var text = App.WaitForElement("SafeAreaInsetsLabel").GetText() ?? string.Empty;
			var match = System.Text.RegularExpressions.Regex.Match(text, @"L:(\d+),T:(\d+),R:(\d+),B:(\d+),KH:(\d+),CoL:(\d+),CoR:(\d+)");
			if (!match.Success)
				throw new InvalidOperationException($"Failed to parse safe area insets from: '{text}'");
			return (
				int.Parse(match.Groups[1].Value),
				int.Parse(match.Groups[2].Value),
				int.Parse(match.Groups[3].Value),
				int.Parse(match.Groups[4].Value),
				int.Parse(match.Groups[5].Value),
				int.Parse(match.Groups[6].Value),
				int.Parse(match.Groups[7].Value)
			);
		}

		private int GetKeyboardY()
		{
#if IOS
			var rect = App.WaitForElement("DoneAccessory").GetRect();
			return rect.Y;
#elif ANDROID
			// Calculate keyboard top Y position
			var (_, screenHeight) = GetScreenSize();
			var insets = GetSafeAreaInsets();
			return screenHeight - insets.KeyboardHeight;
#endif
		}

		/// <summary>
		/// Navigates to the ScrollView SafeArea test page from the SafeArea Feature Matrix landing page.
		/// </summary>
		public void ClickScrollViewSafeAreaButton()
		{
			const string entryButtonId = "ScrollViewSafeAreaButton";
			IUIElement? entryButton = null;
			App.WaitForElement(() => App.FindElement("SafeAreaNoneButton") ?? (entryButton = App.FindElement(entryButtonId)),
				"Timed out waiting for the SafeArea gallery or its ScrollView page");
			if (entryButton is not null)
				App.Tap(entryButtonId);
		}

		private (int Width, int Height) GetScreenSize()
		{
			var size = ((AppiumApp)App).Driver.Manage().Window.Size;
			return (size.Width, size.Height);
		}

		private int GetLandscapeRightInset(int right, int cutoutR)
		{
#if ANDROID
			return cutoutR;
#else
			return right;
#endif
		}

		/// <summary>
		/// Scrolls to the bottom of the ScrollView by tapping the ScrollToBottom button, then waits for the bottom indicator to become visible.
		/// </summary>
		private void ScrollToBottom()
		{
			App.WaitForElement("ScrollToBottom");
			App.Tap("ScrollToBottom");
			Thread.Sleep(500); // Wait for scroll animation to complete
			App.WaitForElement("BottomEdgeIndicator");
		}

		/// <summary>
		/// Scrolls back to the top of the ScrollView by tapping the ScrollToTop button, then waits for the top indicator to become visible.
		/// </summary>
		private void ScrollToTop()
		{
			App.WaitForElement("ScrollToTop");
			App.Tap("ScrollToTop");
			Thread.Sleep(500); // Wait for scroll animation to complete
			App.WaitForElement("TopEdgeIndicator");
		}

		// ──────────────────────────────────────────────
		// Uniform SafeAreaRegions via Buttons
		// ──────────────────────────────────────────────

		[Test, Order(1)]
		[Description("ScrollView content extends edge-to-edge behind system bars/notch")]
		public void Validate_ScrollView_SafeAreaEdges_None()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			// Verify top label: Y should be 0 (edge-to-edge, no safe area applied)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"None: top label Y ({topLabelRect.Y}) should be = 0 (edge-to-edge), safe area top inset is ignored");

			var (screenWidth, screenHeight) = GetScreenSize();
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"None: left label X ({leftLabelRect.X}) should be edge-to-edge");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"None: right label edge ({rightLabelRect.X + rightLabelRect.Width}) should equal screenWidth ({screenWidth})");

			// Scroll to bottom to verify bottom label
			ScrollToBottom();

			// Verify bottom label: bottom edge should be ≈ screenHeight (edge-to-edge)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None: bottom label Bottom ({bottomLabelRect.Bottom}) should be ≈ screenHeight ({screenHeight})");

			// Scroll back to top for next test
			ScrollToTop();
		}

		[Test, Order(2)]
		[Description("ScrollView content inset from all system UI (status bar, nav bar, notch, home indicator)")]
		public void Validate_ScrollView_SafeAreaEdges_All()
		{
			ClickScrollViewSafeAreaButton();

			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Verify top label: Y should be ≈ insets.Top (safe area applied)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"All: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				"All: left label should respect the left safe-area inset");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - insets.Right).Within(PixelTolerance),
				"All: right label should respect the right safe-area inset");

			// Scroll to bottom to verify bottom label
			ScrollToBottom();

			// Verify bottom label: bottom edge should be ≈ screenBottom - insets.Bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"All: bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			// Scroll back to top for next test
			ScrollToTop();
		}

#if TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/36863

		[Test, Order(3)]
		[Description("ScrollView content avoids system bars/notch but can extend under keyboard area")]
		public void Validate_ScrollView_SafeAreaEdges_Container()
		{
			ClickScrollViewSafeAreaButton();

			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Verify top label: Y should be ≈ insets.Top (safe area applied)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Container: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				"Container: left label should respect the left safe-area inset");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - insets.Right).Within(PixelTolerance),
				"Container: right label should respect the right safe-area inset");

			// Scroll to bottom to verify bottom label
			ScrollToBottom();

			// Verify bottom label: bottom edge should be ≈ screenBottom - insets.Bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Container: bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			// Scroll back to top for next test
			ScrollToTop();
		}
#endif

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/42148

		[Test, Order(4)]
		[Description("ScrollView SoftInput is edge-to-edge")]
		public void Validate_ScrollView_SafeAreaEdges_SoftInput()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var (screenWidth, screenHeight) = GetScreenSize();

			// SoftInput flows beneath system bars and notches.
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"SoftInput: top label Y ({topLabelRect.Y}) should be 0 (edge-to-edge)");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				"SoftInput: left label should be edge-to-edge");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"SoftInput: right label should be edge-to-edge");

			// Scroll to bottom to verify bottom label
			ScrollToBottom();

			// Verify bottom label: bottom edge should be ≈ screenHeight (edge-to-edge, no safe area on bottom without keyboard)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"SoftInput: bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			// Scroll back to top for next test
			ScrollToTop();
		}
#endif

#if TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/36863

		[Test, Order(5)]
		[Description("ScrollView Default applies safe area insets on all edges (behaves like Container)")]
		public void Validate_ScrollView_SafeAreaEdges_Default()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Verify top label: Y should be ≈ insets.Top (safe area applied)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Default: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				"Default: left label should respect the left safe-area inset");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - insets.Right).Within(PixelTolerance),
				"Default: right label should respect the right safe-area inset");

			// Scroll to bottom to verify bottom label
			ScrollToBottom();

			// Verify bottom label: bottom edge should be ≈ screenBottom - insets.Bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Default: bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			// Scroll back to top for next test
			ScrollToTop();
		}
#endif
		// ──────────────────────────────────────────────
		// Per-Edge Configuration (via Options)
		// ──────────────────────────────────────────────

		[Test, Order(6)]
		[Description("ScrollView: Only top avoids status bar/notch. Bottom edge-to-edge.")]
		public void Validate_ScrollView_PerEdge_TopContainerOnly()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("TopContainer");
			App.Tap("TopContainer");
			App.Tap("BottomNone");
			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("L:None, T:Container, R:None, B:None"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Verify top: Container — should be inset by safe area top
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Top (Container): label Y ({topLabelRect.Y}) should be ≈ insets.Top ({insets.Top})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				"Left (None): label should be edge-to-edge");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"Right (None): label should be edge-to-edge");

			// Scroll to bottom to verify bottom label
			ScrollToBottom();

			// Verify bottom: None — bottom should be edge-to-edge
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None: bottom label Bottom ({bottomLabelRect.Bottom}) should be ≈ screenHeight ({screenHeight})");

			// Scroll back to top for next test
			ScrollToTop();
		}

#if TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/37264

		[Test, Order(7)]
		[Description("ScrollView: Top avoids system bars; bottom avoids only keyboard")]
		public void Validate_ScrollView_PerEdge_BottomSoftInput_TopContainer()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("TopContainer");
			App.Tap("TopContainer");
			App.Tap("BottomSoftInput");
			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("L:None, T:Container, R:None, B:SoftInput"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Verify top: Container — should be inset by safe area top
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Top (Container): label Y ({topLabelRect.Y}) should be ≈ insets.Top ({insets.Top})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				"Left (None): label should be edge-to-edge");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"Right (None): label should be edge-to-edge");

			// Scroll to bottom to verify bottom label
			ScrollToBottom();

			// Verify bottom: SoftInput — bottom should be edge-to-edge (no keyboard open)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"SoftInput: bottom label Bottom ({bottomLabelRect.Bottom}) should be ≈ screenHeight ({screenHeight})");

			// Scroll back to top for next test
			ScrollToTop();
		}
#endif

		[Test, Order(8)]
		[Description("ScrollView: Top/bottom respect all insets")]
		public void Validate_ScrollView_PerEdge_TopBottomAll_SidesNone()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("TopAll");
			App.Tap("TopAll");
			App.Tap("BottomAll");
			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("L:None, T:All, R:None, B:All"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Verify top: All — should be inset by safe area top
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"All: top label Y ({topLabelRect.Y}) should be = insets.Top ({insets.Top})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				"Left (None): label should be edge-to-edge");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"Right (None): label should be edge-to-edge");

			// Scroll to bottom to verify bottom label
			ScrollToBottom();

			// Verify bottom: All — should be inset by safe area bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"All: bottom label Bottom ({bottomLabelRect.Bottom}) should be = (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			// Scroll back to top for next test
			ScrollToTop();
		}

		[Test, Order(9)]
		[Description("ScrollView: Each edge independently applies its behavior")]
		public void Validate_ScrollView_PerEdge_AllDifferent()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("TopContainer");
			App.Tap("TopContainer");
			App.Tap("BottomAll");
			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("L:None, T:Container, R:None, B:All"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Verify top: Container — should be inset by safe area top
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Container: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				"Left (None): label should be edge-to-edge");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"Right (None): label should be edge-to-edge");

			// Scroll to bottom to verify bottom label
			ScrollToBottom();

			// Verify bottom: All — should be inset by safe area bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"All: bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			// Scroll back to top for next test
			ScrollToTop();
		}

		// ──────────────────────────────────────────────
		// Keyboard + SafeArea (Portrait)
		// ──────────────────────────────────────────────

#if TEST_FAILS_ON_IOS && TEST_FAILS_ON_ANDROID // Issue Link: https://github.com/dotnet/maui/issues/36826

		[Test, Order(10)]
		[Description("With None, bottom indicator does NOT move when keyboard is shown, then switch to All and bottom moves up")]
		public void Validate_ScrollView_Keyboard_NoneThenAll_BottomMovesUp()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Confirm None: top at 0, bottom at screenHeight
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label Before: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label Before: right edge should remain edge-to-edge in portrait");

			// Show keyboard
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			ScrollToTop();
			// Switch to All
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var keyboardY = GetKeyboardY();

			// Bottom should move up to keyboard top
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				"All with keyboard: top label should respect the top safe-area inset");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During: right edge should remain edge-to-edge in portrait");
			ScrollToBottom();
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard (All) - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During: right edge should remain edge-to-edge in portrait");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			ScrollToTop();
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelAfterRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");
			ScrollToTop();
		}
#endif

#if TEST_FAILS_ON_IOS && TEST_FAILS_ON_ANDROID // Issue Link: https://github.com/dotnet/maui/issues/36826

		[Test, Order(11)]
		[Description("With All, bottom indicator moves up when keyboard is shown")]
		public void Validate_ScrollView_Keyboard_All_BottomMovesUp()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelBeforeRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label Before: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label Before: right edge should remain edge-to-edge in portrait");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			// Bottom should have moved up to the keyboard top
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During: right edge should remain edge-to-edge in portrait");

			// ── Dismiss keyboard ──
			ScrollToTop();
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				"During keyboard: top label should retain its configured safe-area position");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During: right edge should remain edge-to-edge in portrait");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			ScrollToBottom();

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");

			ScrollToTop();

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should return to original ({topLabelBeforeRect.Y})");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");
		}
#endif

#if TEST_FAILS_ON_IOS && TEST_FAILS_ON_ANDROID // Issue Link: https://github.com/dotnet/maui/issues/36826

		[Test, Order(12)]
		[Description("With SoftInput, bottom indicator moves up when keyboard is shown")]
		public void Validate_ScrollView_Keyboard_SoftInput_BottomMovesUp()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label Before: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label Before: right edge should remain edge-to-edge in portrait");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			// Bottom should have moved up to the keyboard top
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During: right edge should remain edge-to-edge in portrait");

			// ── Dismiss keyboard ──
			ScrollToTop();
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				"SoftInput during keyboard: top label should remain edge-to-edge");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During: right edge should remain edge-to-edge in portrait");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			ScrollToBottom();

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"SoftInput after keyboard: bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to screenHeight ({screenHeight})");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");

			ScrollToTop();

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"SoftInput after keyboard: top label Y ({topLabelAfterRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");
		}
#endif

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/36864

		[Test, Order(13)]
		[Description("With None, bottom indicator does NOT move when keyboard is shown")]
		public void Validate_ScrollView_Keyboard_None_BottomStays()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label Before: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label Before: right edge should remain edge-to-edge in portrait");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

#if IOS
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During: right edge should remain edge-to-edge in portrait");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			// ── Dismiss keyboard ──
			ScrollToTop();
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				"During keyboard: top label should retain its configured safe-area position");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During: right edge should remain edge-to-edge in portrait");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			ScrollToBottom();

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");

			ScrollToTop();

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should return to original ({topLabelBeforeRect.Y})");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");
		}

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/36864

		[Test, Order(14)]
		[Description("With Container, bottom indicator does NOT move when keyboard is shown")]
		public void Validate_ScrollView_Keyboard_Container_BottomStays()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaContainerButton");
			App.Tap("SafeAreaContainerButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelBeforeRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label Before: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label Before: right edge should remain edge-to-edge in portrait");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

#if IOS
			// Bottom should not have moved up to the keyboard top
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During: right edge should remain edge-to-edge in portrait");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			// ── Dismiss keyboard ──
			ScrollToTop();
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				"During keyboard: top label should retain its configured safe-area position");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During: right edge should remain edge-to-edge in portrait");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			ScrollToBottom();

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");

			ScrollToTop();

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should return to original ({topLabelBeforeRect.Y})");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");
		}
#endif
#endif

		// ──────────────────────────────────────────────
		// Keyboard + Runtime SafeArea Changes
		// ──────────────────────────────────────────────

#if TEST_FAILS_ON_IOS && TEST_FAILS_ON_ANDROID // Issue Link: https://github.com/dotnet/maui/issues/36826

		[Test, Order(15)]
		[Description("Switch None to All while keyboard is open — bottom indicator moves up")]
		public void Validate_ScrollView_KeyboardRuntime_SwitchNoneToAll_WhileKeyboardOpen()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard (None) ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label Before: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label Before: right edge should remain edge-to-edge in portrait");

			// ── Show keyboard (None) ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

#if IOS
			var bottomLabelDuringNoneRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringNoneRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"During keyboard (None) - bottom label Bottom ({bottomLabelDuringNoneRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During None: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During None: right edge should remain edge-to-edge in portrait");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			ScrollToTop();
			// With None, bottom should NOT move
			var topLabelDuringNoneRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringNoneRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (None) - top label Y ({topLabelDuringNoneRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During None: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During None: right edge should remain edge-to-edge in portrait");

			// ── Switch to All while keyboard is open ──
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var keyboardY = GetKeyboardY();

			// With All, bottom should move up to keyboard top
			var topLabelDuringAllRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelDuringAllRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"During keyboard (All) - top label Y ({topLabelDuringAllRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During All: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During All: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelDuringAllRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringAllRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard (All) - bottom label Bottom ({bottomLabelDuringAllRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During All: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During All: right edge should remain edge-to-edge in portrait");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			ScrollToTop();
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelAfterRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftAtCheckpoint7Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint7Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint7Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint7Rect.X + rightAtCheckpoint7Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint8Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint8Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint8Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint8Rect.X + rightAtCheckpoint8Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");
			ScrollToTop();
		}

		[Test, Order(16)]
		[Description("Switch None to SoftInput while keyboard is open — bottom indicator moves up")]
		public void Validate_ScrollView_KeyboardRuntime_SwitchNoneToSoftInput_WhileKeyboardOpen()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard (None) ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label Before: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label Before: right edge should remain edge-to-edge in portrait");

			// ── Show keyboard (None) ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

#if IOS
			var bottomLabelDuringNoneRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringNoneRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"During keyboard (None) - bottom label Bottom ({bottomLabelDuringNoneRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During None: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During None: right edge should remain edge-to-edge in portrait");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			ScrollToTop();
			var topLabelDuringNoneRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringNoneRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (None) - top label Y ({topLabelDuringNoneRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During None: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During None: right edge should remain edge-to-edge in portrait");

			// ── Switch to SoftInput while keyboard is open ──
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var keyboardY = GetKeyboardY();

			// With SoftInput, bottom should move up to keyboard top
			var topLabelDuringSoftInputRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringSoftInputRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (SoftInput) - top label Y ({topLabelDuringSoftInputRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During Soft Input: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During Soft Input: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelDuringSoftInputRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringSoftInputRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard (SoftInput) - bottom label Bottom ({bottomLabelDuringSoftInputRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During Soft Input: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During Soft Input: right edge should remain edge-to-edge in portrait");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			ScrollToTop();
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint7Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint7Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint7Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint7Rect.X + rightAtCheckpoint7Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint8Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint8Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint8Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint8Rect.X + rightAtCheckpoint8Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");
			ScrollToTop();
		}

		[Test, Order(17)]
		[Description("Switch All to None while keyboard is open — bottom indicator drops back")]
		public void Validate_ScrollView_KeyboardRuntime_SwitchAllToNone_WhileKeyboardOpen()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			// Navigating to the Options page to reset the ViewModel to its default settings before the test to ensure consistent testing
			App.WaitForElement("Options");
			App.Tap("Options");

			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard (All) ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelBeforeRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label Before: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label Before: right edge should remain edge-to-edge in portrait");

			// ── Show keyboard (All) ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			var bottomLabelDuringAllRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringAllRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard (All) - bottom label Bottom ({bottomLabelDuringAllRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During All: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During All: right edge should remain edge-to-edge in portrait");
			ScrollToTop();

			// With All, bottom should move up to keyboard top
			var topLabelDuringAllRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringAllRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"During keyboard (All) - top label Y ({topLabelDuringAllRect.Y}) should remain at ({topLabelBeforeRect.Y})");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During All: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During All: right edge should remain edge-to-edge in portrait");

			// ── Switch to None while keyboard is open ──
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			// With None, top goes edge-to-edge; bottom does NOT adjust for keyboard
			var topLabelDuringNoneRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringNoneRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (None) - top label Y ({topLabelDuringNoneRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During None: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During None: right edge should remain edge-to-edge in portrait");
			
			ScrollToBottom();
#if IOS
			var bottomLabelDuringNoneRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringNoneRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"During keyboard (None) - bottom label Bottom ({bottomLabelDuringNoneRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During None: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During None: right edge should remain edge-to-edge in portrait");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint7Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint7Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint7Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint7Rect.X + rightAtCheckpoint7Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");
			ScrollToTop();

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint8Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint8Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint8Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint8Rect.X + rightAtCheckpoint8Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");
		}
#endif

#if TEST_FAILS_ON_IOS && TEST_FAILS_ON_ANDROID // Issue Link: https://github.com/dotnet/maui/issues/36863

		[Test, Order(18)]
		[Description("Switch Container to SoftInput while keyboard is open — bottom indicator moves up")]
		public void Validate_ScrollView_KeyboardRuntime_SwitchContainerToSoftInput_WhileKeyboardOpen()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			// Navigating to the Options page to reset the ViewModel to its default settings before the test to ensure consistent testing
			App.WaitForElement("Options");
			App.Tap("Options");

			App.WaitForElement("Apply");
			App.Tap("Apply");
			App.WaitForElement("SafeAreaContainerButton");
			App.Tap("SafeAreaContainerButton");

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard (Container) ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelBeforeRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label Before: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label Before: right edge should remain edge-to-edge in portrait");

			// ── Show keyboard (Container) ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

#if IOS
			var bottomLabelDuringContainerRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringContainerRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"During keyboard (Container) - bottom label Bottom ({bottomLabelDuringContainerRect.Bottom}) should equal (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During Container: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During Container: right edge should remain edge-to-edge in portrait");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			ScrollToTop();
			// With Container, bottom should NOT move
			var topLabelDuringContainerRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringContainerRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"During keyboard (Container) - top label Y ({topLabelDuringContainerRect.Y}) should remain at ({topLabelBeforeRect.Y})");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During Container: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During Container: right edge should remain edge-to-edge in portrait");

			// ── Switch to SoftInput while keyboard is open ──
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var keyboardY = GetKeyboardY();

			// With SoftInput, bottom should move up to keyboard top
			var topLabelDuringSoftInputRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringSoftInputRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (SoftInput) - top label Y ({topLabelDuringSoftInputRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During Soft Input: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During Soft Input: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelDuringSoftInputRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringSoftInputRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard (SoftInput) - bottom label Bottom ({bottomLabelDuringSoftInputRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During Soft Input: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During Soft Input: right edge should remain edge-to-edge in portrait");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			ScrollToTop();
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint7Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint7Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint7Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint7Rect.X + rightAtCheckpoint7Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint8Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint8Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint8Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint8Rect.X + rightAtCheckpoint8Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");
			ScrollToTop();
		}
#endif

#if TEST_FAILS_ON_IOS && TEST_FAILS_ON_ANDROID // Issue Link: https://github.com/dotnet/maui/issues/36826

		[Test, Order(19)]
		[Description("Keyboard open: cycle through None → All → Container → SoftInput → Default → None and verify positions")]
		public void Validate_ScrollView_KeyboardRuntime_CycleThroughAllModes_WhileKeyboardOpen()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			// ── Start with None ──
			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Verify None positions before keyboard ──
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"None (before keyboard) - top label Y ({topLabelRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None (before keyboard) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label: right edge should remain edge-to-edge in portrait");

			// ── Open keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label: right edge should remain edge-to-edge in portrait");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			ScrollToTop();
			// ── Verify None with keyboard (no adjustment) ──
			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"None (keyboard open) - top label Y ({topLabelRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label: right edge should remain edge-to-edge in portrait");
			// ── Switch to All (keyboard still open) ──
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			keyboardY = GetKeyboardY();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"All (keyboard open) - top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"All (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label: right edge should remain edge-to-edge in portrait");
			ScrollToTop();

			// ── Switch to Container (keyboard still open) ──
			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Container (keyboard open) - top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftAtCheckpoint7Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint7Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint7Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint7Rect.X + rightAtCheckpoint7Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Container (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint8Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint8Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint8Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint8Rect.X + rightAtCheckpoint8Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label: right edge should remain edge-to-edge in portrait");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			ScrollToTop();
			// ── Switch to SoftInput (keyboard still open) ──
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"SoftInput (keyboard open) - top label Y ({topLabelRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint9Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint9Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint9Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint9Rect.X + rightAtCheckpoint9Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"SoftInput (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftAtCheckpoint10Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint10Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint10Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint10Rect.X + rightAtCheckpoint10Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label: right edge should remain edge-to-edge in portrait");
			ScrollToTop();

			// ── Switch to Default (keyboard still open) ──
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Default (keyboard open) - top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftAtCheckpoint11Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint11Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint11Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint11Rect.X + rightAtCheckpoint11Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Default (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint12Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint12Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint12Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint12Rect.X + rightAtCheckpoint12Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label: right edge should remain edge-to-edge in portrait");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			ScrollToTop();
			// ── Switch back to None (keyboard still open) ──
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"None (keyboard open, after cycle) - top label Y ({topLabelRect.Y}) should be 0 (edge-to-edge)");

			var leftAtCheckpoint13Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint13Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint13Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint13Rect.X + rightAtCheckpoint13Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None (keyboard open, after cycle) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint14Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint14Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint14Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint14Rect.X + rightAtCheckpoint14Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label: right edge should remain edge-to-edge in portrait");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			ScrollToTop();
			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				"After cycle and keyboard dismissal: top None edge should be edge-to-edge");

			var leftAtCheckpoint15Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint15Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint15Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint15Rect.X + rightAtCheckpoint15Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");
			ScrollToBottom();
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				"After cycle and keyboard dismissal: bottom None edge should be edge-to-edge");

			var leftAtCheckpoint16Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint16Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint16Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint16Rect.X + rightAtCheckpoint16Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");
			ScrollToTop();
		}
#endif

		// ──────────────────────────────────────────────
		// Interaction with ContentPage Properties
		// ──────────────────────────────────────────────
#if TEST_FAILS_ON_ANDROID // Issue Link: https://github.com/dotnet/maui/issues/37323

		[Test, Order(20)]
		[Description("Safe area insets and padding are additive")]
		public void Validate_ScrollView_SafeArea_WithPadding()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("UniformAll");
			App.Tap("UniformAll");
			App.Tap("PaddingCheckBox");
			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var insets = GetSafeAreaInsets();

			// With All + padding, top should be beyond safe area inset (additive)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.GreaterThan(insets.Top),
				$"Top Y ({topLabelRect.Y}) should be > insets.Top ({insets.Top}) due to additional padding");

			var (screenWidth, screenHeight) = GetScreenSize();
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.GreaterThan(insets.Left),
				"All with padding: left label should be beyond the left safe-area inset");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.LessThan(screenWidth - insets.Right),
				"All with padding: right label should be inside the right safe-area boundary");
			ScrollToBottom();
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.LessThan(screenHeight - insets.Bottom),
				"All with padding: bottom label should be inside the bottom safe-area boundary");
			ScrollToTop();
		}
#endif

		[Test, Order(21)]
		[Description("Background extends edge-to-edge behind system UI")]
		public void Validate_ScrollView_SafeArea_None_WithBackground()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("UniformNone");
			App.Tap("UniformNone");
			App.Tap("BackgroundCheckBox");
			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			var (screenWidth, screenHeight) = GetScreenSize();
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				"None with background: top label should be edge-to-edge");
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				"None with background: left label should be edge-to-edge");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"None with background: right label should be edge-to-edge");
			ScrollToBottom();
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				"None with background: bottom label should be edge-to-edge");
			ScrollToTop();
		}

		// ──────────────────────────────────────────────
		// Orientation / Landscape Validation
		// ──────────────────────────────────────────────

		[Test, Order(22)]
		[Description("None: landscape left/right/bottom all edge-to-edge")]
		public void Validate_ScrollView_Orientation_None_Landscape()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width > GetScreenSize().Height, Is.True.After(15_000, 500),
				"Device should rotate to landscape");

			var (screenWidth, screenHeight) = GetScreenSize();

			// Left: edge-to-edge
			var topRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				"Landscape: top edge should respect its configured safe-area mode");

			var leftRectBeforeScroll = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftRectBeforeScroll.X, Is.EqualTo(0).Within(PixelTolerance),
				$"None: left X ({leftRectBeforeScroll.X}) should be = 0 (edge-to-edge)");

			// Right: edge-to-edge
			var rightRectBeforeScroll = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdgeBeforeScroll = rightRectBeforeScroll.X + rightRectBeforeScroll.Width;
			Assert.That(Math.Abs(rightEdgeBeforeScroll), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"None: right edge ({rightEdgeBeforeScroll}) should be = screenWidth ({screenWidth})");

			// Bottom: edge-to-edge
			ScrollToBottom();
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None: bottom edge ({bottomRect.Bottom}) should be = screenHeight ({screenHeight})");

			// Left: edge-to-edge
			var leftRectAfterScroll = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftRectAfterScroll.X, Is.EqualTo(0).Within(PixelTolerance),
				$"None: left X ({leftRectAfterScroll.X}) should be = 0 (edge-to-edge)");

			// Right: edge-to-edge
			var rightRectAfterScroll = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdgeAfterScroll = rightRectAfterScroll.X + rightRectAfterScroll.Width;
			Assert.That(Math.Abs(rightEdgeAfterScroll), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"None: right edge ({rightEdgeAfterScroll}) should be = screenWidth ({screenWidth})");

			App.SetOrientationPortrait();
			Thread.Sleep(1000);
			ScrollToTop();
		}

		[Test, Order(23)]
		[Description("All: landscape left/right/bottom inset by safe area")]
		public void Validate_ScrollView_Orientation_All_Landscape()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			App.SetOrientationLandscape();
			Thread.Sleep(1000);

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();

			// Left: inset by safe area
			var topRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				"Landscape: top edge should respect its configured safe-area mode");

			var leftRectBeforeScroll = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftRectBeforeScroll.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"All: left X ({leftRectBeforeScroll.X}) should be = insetsLandscape.Left ({insetsLandscape.Left})");

			// Right: inset by safe area (Android uses display cutout for right inset)
			var rightRectBeforeScroll = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdgeBeforeScroll = rightRectBeforeScroll.X + rightRectBeforeScroll.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightEdgeBeforeScroll), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"All: right edge ({rightEdgeBeforeScroll}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			// Bottom: inset by safe area
			ScrollToBottom();
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"All: bottom edge ({bottomRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			// Left: inset by safe area
			var leftRectAfterScroll = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftRectAfterScroll.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"All: left X ({leftRectAfterScroll.X}) should be = insetsLandscape.Left ({insetsLandscape.Left})");

			// Right: inset by safe area (Android uses display cutout for right inset)
			var rightRectAfterScroll = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdgeAfterScroll = rightRectAfterScroll.X + rightRectAfterScroll.Width;
			Assert.That(Math.Abs(rightEdgeAfterScroll), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"All: right edge ({rightEdgeAfterScroll}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			App.SetOrientationPortrait();
			Thread.Sleep(1000);
			ScrollToTop();
		}

#if TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/37263

		[Test, Order(24)]
		[Description("Container: landscape left/right/bottom inset by safe area")]
		public void Validate_ScrollView_Orientation_Container_Landscape()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("SafeAreaContainerButton");
			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			App.SetOrientationLandscape();
			Thread.Sleep(1000);

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();

			// Left: inset by safe area
			var topRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				"Landscape: top edge should respect its configured safe-area mode");

			var leftRectBeforeScroll = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftRectBeforeScroll.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"Container: left X ({leftRectBeforeScroll.X}) should be = insetsLandscape.Left ({insetsLandscape.Left})");

			// Right: inset by safe area (Android uses display cutout for right inset)
			var rightRectBeforeScroll = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdgeBeforeScroll = rightRectBeforeScroll.X + rightRectBeforeScroll.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightEdgeBeforeScroll), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Container: right edge ({rightEdgeBeforeScroll}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			// Bottom: inset by safe area
			ScrollToBottom();
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Container: bottom edge ({bottomRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			// Left: inset by safe area
			var leftRectAfterScroll = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftRectAfterScroll.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"Container: left X ({leftRectAfterScroll.X}) should be = insetsLandscape.Left ({insetsLandscape.Left})");

			// Right: inset by safe area (Android uses display cutout for right inset)
			var rightRectAfterScroll = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdgeAfterScroll = rightRectAfterScroll.X + rightRectAfterScroll.Width;
			Assert.That(Math.Abs(rightEdgeAfterScroll), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Container: right edge ({rightEdgeAfterScroll}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			App.SetOrientationPortrait();
			Thread.Sleep(1000);
			ScrollToTop();
		}
#endif

#if IOS
		[Test, Order(25)]
		public void Validate_ScrollView_SoftInput_IgnoresTopAndSideInsets()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));
			Assert.That(App.WaitForElement("TopEdgeIndicator").GetRect().Y, Is.EqualTo(0), "Portrait: top label Y");

			try
			{
				App.Tap("SafeAreaContainerButton");
				Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

				App.SetOrientationLandscape();
				WaitForScrollViewOrientation(landscape: true);

				var (screenWidth, _) = GetScreenSize();
				WaitForLandscapeSideInsets(screenWidth, expectInset: true);

				App.Tap("SafeAreaSoftInputButton");
				Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));
				WaitForLandscapeSideInsets(screenWidth, expectInset: false);
			}
			finally
			{
				App.SetOrientationPortrait();
				WaitForScrollViewOrientation(landscape: false);
			}

			void WaitForScrollViewOrientation(bool landscape)
			{
				App.WaitForElement(() =>
				{
					var scrollView = App.FindElement("TestScrollView");
					if (scrollView is null)
						return null;

					var rect = scrollView.GetRect();
					return (landscape ? rect.Width > rect.Height : rect.Height > rect.Width) ? scrollView : null;
				}, $"ScrollView did not lay out in {(landscape ? "landscape" : "portrait")}.");
			}

			void WaitForLandscapeSideInsets(int screenWidth, bool expectInset)
			{
				App.WaitForElement(() =>
				{
					var left = App.FindElement("LeftEdgeIndicator");
					var right = App.FindElement("RightEdgeIndicator");
					if (left is null || right is null)
						return null;

					var leftInset = left.GetRect().X;
					var rightInset = screenWidth - right.GetRect().Right;
					if (!expectInset)
						return leftInset == 0 && Math.Abs(rightInset) <= 1 ? left : null;

					var insets = GetSafeAreaInsets();
					return (leftInset > 1 || rightInset > 1) &&
						leftInset == insets.Left && Math.Abs(rightInset - insets.Right) <= 1 ? left : null;
				}, expectInset
					? "Container must apply a landscape side inset greater than one point to exercise the regression."
					: "SoftInput must remove the landscape side insets.");
			}
		}
#endif

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/42148

		[Test, Order(25)]
		[Description("SoftInput: landscape edges are edge-to-edge")]
		public void Validate_ScrollView_Orientation_SoftInput_Landscape()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			App.SetOrientationLandscape();
			Thread.Sleep(1000);

			var (screenWidth, screenHeight) = GetScreenSize();

			// Left: edge-to-edge
			var topRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				"Landscape: top edge should respect its configured safe-area mode");

			var leftRectBeforeScroll = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftRectBeforeScroll.X, Is.EqualTo(0).Within(PixelTolerance),
				$"SoftInput: left X ({leftRectBeforeScroll.X}) should be 0 (edge-to-edge)");

			// Right: edge-to-edge
			var rightRectBeforeScroll = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdgeBeforeScroll = rightRectBeforeScroll.X + rightRectBeforeScroll.Width;
			Assert.That(Math.Abs(rightEdgeBeforeScroll), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"SoftInput: right edge ({rightEdgeBeforeScroll}) should be = screenWidth ({screenWidth})");

			// Bottom: edge-to-edge (SoftInput doesn't avoid bottom without keyboard)
			ScrollToBottom();
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"SoftInput: bottom edge ({bottomRect.Bottom}) should be = screenHeight ({screenHeight})");

			// Left: edge-to-edge
			var leftRectAfterScroll = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftRectAfterScroll.X, Is.EqualTo(0).Within(PixelTolerance),
				$"SoftInput: left X ({leftRectAfterScroll.X}) should be 0 (edge-to-edge)");

			// Right: edge-to-edge
			var rightRectAfterScroll = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdgeAfterScroll = rightRectAfterScroll.X + rightRectAfterScroll.Width;
			Assert.That(Math.Abs(rightEdgeAfterScroll), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"SoftInput: right edge ({rightEdgeAfterScroll}) should be = screenWidth ({screenWidth})");

			App.SetOrientationPortrait();
			Thread.Sleep(1000);
			ScrollToTop();
		}
#endif

#if TEST_FAILS_ON_ANDROID // Issue Link: https://github.com/dotnet/maui/issues/36770
		[Test, Order(25)]
		[Description("SoftInput: landscape left/right are edge-to-edge")]
		public void Validate_ScrollView_Orientation_SoftInput_Landscape_HorizontalEdges()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			App.SetOrientationLandscape();
			Thread.Sleep(1000);

			var (screenWidth, _) = GetScreenSize();

			var leftRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftRect.X, Is.EqualTo(0),
				$"SoftInput: left X ({leftRect.X}) should be 0 (edge-to-edge)");

			var rightRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightRect.X + rightRect.Width;
			Assert.That(rightEdge, Is.EqualTo(screenWidth).Within(1),
				$"SoftInput: right edge ({rightEdge}) should be = screenWidth ({screenWidth})");

			App.SetOrientationPortrait();
			Thread.Sleep(1000);
			ScrollToTop();
		}
#endif

#if TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/36863

		[Test, Order(26)]
		[Description("Default: landscape left/right/bottom inset by safe area (Default behaves like Container)")]
		public void Validate_ScrollView_Orientation_Default_Landscape()
		{
			ClickScrollViewSafeAreaButton();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			App.SetOrientationLandscape();
			Thread.Sleep(1000);

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();

			// Left: inset by safe area
			var topRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				"Landscape: top edge should respect its configured safe-area mode");

			var leftRectBeforeScroll = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftRectBeforeScroll.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"Default: left X ({leftRectBeforeScroll.X}) should be = insetsLandscape.Left ({insetsLandscape.Left})");

			// Right: inset by safe area (Android uses display cutout for right inset)
			var rightRectBeforeScroll = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdgeBeforeScroll = rightRectBeforeScroll.X + rightRectBeforeScroll.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightEdgeBeforeScroll), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Default: right edge ({rightEdgeBeforeScroll}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			// Bottom: inset by safe area
			ScrollToBottom();
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Default: bottom edge ({bottomRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			// Left: inset by safe area
			var leftRectAfterScroll = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftRectAfterScroll.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"Default: left X ({leftRectAfterScroll.X}) should be = insetsLandscape.Left ({insetsLandscape.Left})");

			// Right: inset by safe area (Android uses display cutout for right inset)
			var rightRectAfterScroll = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdgeAfterScroll = rightRectAfterScroll.X + rightRectAfterScroll.Width;
			Assert.That(Math.Abs(rightEdgeAfterScroll), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Default: right edge ({rightEdgeAfterScroll}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			App.SetOrientationPortrait();
			Thread.Sleep(1000);
			ScrollToTop();
		}
#endif
		// ──────────────────────────────────────────────
		// Landscape Keyboard Position Validation
		// ──────────────────────────────────────────────

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_IOS // In landscape mode on Android, the keyboard covers the entire screen, and Appium cannot find elements to validate their positions. Issue Link: https://github.com/dotnet/maui/issues/37263

		[Test, Order(27)]
		[Description("Landscape All: bottom moves up to keyboard, left/right stay inset")]
		public void Validate_ScrollView_Keyboard_All_Landscape()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			App.SetOrientationLandscape();
			Thread.Sleep(1000);

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);

			// ── Before keyboard ──
			var topBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topBeforeRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				"Landscape before keyboard: top edge should respect its configured safe-area mode");

			var leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftBeforeRect.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"Before keyboard - left X ({leftBeforeRect.X}) should be = insetsLandscape.Left ({insetsLandscape.Left})");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			ScrollToBottom();
			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			// Bottom should move up to keyboard top
			var bottomDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard - bottom edge ({bottomDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			// Left/Right should remain unchanged
			var leftDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftDuringRect.X, Is.EqualTo(leftBeforeRect.X).Within(PixelTolerance),
				$"During keyboard - left X ({leftDuringRect.X}) should remain at ({leftBeforeRect.X})");

			var rightDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightDuringRect.X + rightDuringRect.Width;
			Assert.That(rightDuringEdge, Is.EqualTo(rightBeforeEdge),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at ({rightBeforeEdge})");

			// ── Dismiss keyboard ──
			ScrollToTop();
			var topDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topDuringRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				"Landscape during keyboard: top edge should respect its configured safe-area mode");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topAfterRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				"Landscape after keyboard: top edge should respect its configured safe-area mode");
			ScrollToBottom();

			var leftAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAfterRect.X, Is.EqualTo(leftBeforeRect.X).Within(PixelTolerance),
				$"After keyboard - left X ({leftAfterRect.X}) should return to original ({leftBeforeRect.X})");

			var rightAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightAfterRect.X + rightAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom edge ({bottomAfterRect.Bottom}) should return to original ({bottomBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			Thread.Sleep(1000);
			ScrollToTop();
		}

		[Test, Order(28)]
		[Description("Landscape SoftInput: bottom moves up to keyboard while left/right stay edge-to-edge")]
		public void Validate_ScrollView_Keyboard_SoftInput_Landscape()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			App.SetOrientationLandscape();
			Thread.Sleep(1000);

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var topBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				"Landscape SoftInput before keyboard: top label should be edge-to-edge");

			var leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Before keyboard - left X ({leftBeforeRect.X}) should be 0 (edge-to-edge)");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth ({screenWidth})");

			ScrollToBottom();
			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight ({screenHeight})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			// Bottom should move up to keyboard top
			var bottomDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard - bottom edge ({bottomDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			// Left/Right should remain unchanged
			var leftDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Landscape SoftInput during keyboard: left X ({leftDuringRect.X}) should remain 0 (edge-to-edge)");

			var rightDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightDuringRect.X + rightDuringRect.Width;
			Assert.That(rightDuringEdge, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Landscape SoftInput during keyboard: right edge ({rightDuringEdge}) should remain at screenWidth ({screenWidth})");

			// ── Dismiss keyboard ──
			ScrollToTop();
			var topDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topDuringRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				"Landscape SoftInput during keyboard: top label should remain edge-to-edge");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				"Landscape SoftInput after keyboard: top label should remain edge-to-edge");
			ScrollToBottom();

			var leftAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Landscape SoftInput after keyboard: left X ({leftAfterRect.X}) should be 0 (edge-to-edge)");

			var rightAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightAfterRect.X + rightAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Landscape SoftInput after keyboard: right edge ({rightAfterEdge}) should equal screenWidth ({screenWidth})");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Landscape SoftInput after keyboard: bottom edge ({bottomAfterRect.Bottom}) should return to screenHeight ({screenHeight})");

			App.SetOrientationPortrait();
			Thread.Sleep(1000);
			ScrollToTop();
		}

		[Test, Order(29)]
		[Description("Landscape None: bottom stays at screen edge with keyboard, left/right stay edge-to-edge")]
		public void Validate_ScrollView_Keyboard_None_Landscape()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			App.SetOrientationLandscape();
			Thread.Sleep(1000);

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var topBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				"Landscape before keyboard: top edge should respect its configured safe-area mode");

			var leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Before keyboard - left X ({leftBeforeRect.X}) should be = 0 (edge-to-edge)");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth ({screenWidth})");

			ScrollToBottom();
			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight ({screenHeight})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			// Bottom should NOT move (None ignores keyboard)
			var bottomDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomDuringRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"During keyboard - bottom edge ({bottomDuringRect.Bottom}) should remain at screenHeight ({screenHeight})");

			// Left/Right should remain unchanged
			var leftDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard - left X ({leftDuringRect.X}) should remain at 0 (edge-to-edge)");

			var rightDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightDuringRect.X + rightDuringRect.Width;
			Assert.That(Math.Abs(rightDuringEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at screenWidth ({screenWidth})");

			// ── Dismiss keyboard ──
			ScrollToTop();
			var topDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topDuringRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				"Landscape during keyboard: top edge should respect its configured safe-area mode");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				"Landscape after keyboard: top edge should respect its configured safe-area mode");
			ScrollToBottom();

			var leftAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAfterRect.X, Is.EqualTo(leftBeforeRect.X).Within(PixelTolerance),
				$"After keyboard - left X ({leftAfterRect.X}) should return to original ({leftBeforeRect.X})");

			var rightAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightAfterRect.X + rightAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom edge ({bottomAfterRect.Bottom}) should return to original ({bottomBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			Thread.Sleep(1000);
			ScrollToTop();
		}

		[Test, Order(30)]
		[Description("Landscape Container: bottom stays at safe area inset with keyboard, left/right stay inset")]
		public void Validate_ScrollView_Keyboard_Container_Landscape()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaContainerButton");
			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			App.SetOrientationLandscape();
			Thread.Sleep(1000);

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);

			// ── Before keyboard ──
			var topBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topBeforeRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				"Landscape before keyboard: top edge should respect its configured safe-area mode");

			var leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftBeforeRect.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"Before keyboard - left X ({leftBeforeRect.X}) should be = insetsLandscape.Left ({insetsLandscape.Left})");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			ScrollToBottom();
			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			// Bottom should NOT move (Container ignores keyboard)
			var bottomDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomDuringRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(PixelTolerance),
				$"During keyboard - bottom edge ({bottomDuringRect.Bottom}) should remain at ({bottomBeforeRect.Bottom})");

			// Left/Right should remain unchanged
			var leftDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftDuringRect.X, Is.EqualTo(leftBeforeRect.X).Within(PixelTolerance),
				$"During keyboard - left X ({leftDuringRect.X}) should remain at ({leftBeforeRect.X})");

			var rightDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightDuringRect.X + rightDuringRect.Width;
			Assert.That(rightDuringEdge, Is.EqualTo(rightBeforeEdge),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at ({rightBeforeEdge})");

			// ── Dismiss keyboard ──
			ScrollToTop();
			var topDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topDuringRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				"Landscape during keyboard: top edge should respect its configured safe-area mode");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topAfterRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				"Landscape after keyboard: top edge should respect its configured safe-area mode");
			ScrollToBottom();

			var leftAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAfterRect.X, Is.EqualTo(leftBeforeRect.X).Within(PixelTolerance),
				$"After keyboard - left X ({leftAfterRect.X}) should return to original ({leftBeforeRect.X})");

			var rightAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightAfterRect.X + rightAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom edge ({bottomAfterRect.Bottom}) should return to original ({bottomBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			Thread.Sleep(1000);
			ScrollToTop();
		}

		[Test, Order(31)]
		[Description("Landscape Default: bottom stays at safe area inset with keyboard (behaves like Container)")]
		public void Validate_ScrollView_Keyboard_Default_Landscape()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			App.SetOrientationLandscape();
			Thread.Sleep(1000);

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);

			// ── Before keyboard ──
			var topBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topBeforeRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				"Landscape before keyboard: top edge should respect its configured safe-area mode");

			var leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftBeforeRect.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"Before keyboard - left X ({leftBeforeRect.X}) should be = insetsLandscape.Left ({insetsLandscape.Left})");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			ScrollToBottom();
			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			// Bottom should NOT move (Default behaves like Container)
			var bottomDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomDuringRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(PixelTolerance),
				$"During keyboard - bottom edge ({bottomDuringRect.Bottom}) should remain at ({bottomBeforeRect.Bottom})");

			// Left/Right should remain unchanged
			var leftDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftDuringRect.X, Is.EqualTo(leftBeforeRect.X).Within(PixelTolerance),
				$"During keyboard - left X ({leftDuringRect.X}) should remain at ({leftBeforeRect.X})");

			var rightDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightDuringRect.X + rightDuringRect.Width;
			Assert.That(rightDuringEdge, Is.EqualTo(rightBeforeEdge),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at ({rightBeforeEdge})");

			// ── Dismiss keyboard ──
			ScrollToTop();
			var topDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topDuringRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				"Landscape during keyboard: top edge should respect its configured safe-area mode");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topAfterRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				"Landscape after keyboard: top edge should respect its configured safe-area mode");
			ScrollToBottom();

			var leftAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAfterRect.X, Is.EqualTo(leftBeforeRect.X).Within(PixelTolerance),
				$"After keyboard - left X ({leftAfterRect.X}) should return to original ({leftBeforeRect.X})");

			var rightAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightAfterRect.X + rightAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom edge ({bottomAfterRect.Bottom}) should return to original ({bottomBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height > GetScreenSize().Width, Is.True.After(15_000, 500),
				"Device should rotate to portrait");
			ScrollToTop();
		}
#endif

		// ──────────────────────────────────────────────
		// Default + Keyboard (Portrait)
		// ──────────────────────────────────────────────
#if TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/36863

#if TEST_FAILS_ON_ANDROID // Issue Link: https://github.com/dotnet/maui/issues/36864
		[Test, Order(32)]
		[Description("With Default, bottom indicator does NOT move when keyboard is shown (behaves like Container)")]
		public void Validate_ScrollView_Keyboard_Default_BottomStays()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelBeforeRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be equal to insets.Top ({insets.Top})");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label Before: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label Before: right edge should remain edge-to-edge in portrait");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

#if IOS
			// Bottom should NOT move (Default behaves like Container — ignores keyboard)
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During: right edge should remain edge-to-edge in portrait");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			ScrollToTop();
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				"During keyboard: top label should retain its configured safe-area position");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During: right edge should remain edge-to-edge in portrait");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			ScrollToBottom();

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");

			ScrollToTop();

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should return to original ({topLabelBeforeRect.Y})");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");
		}
#endif
		// ──────────────────────────────────────────────
		// Per-Edge + Keyboard (Portrait)
		// ──────────────────────────────────────────────

		[Test, Order(33)]
		[Description("Per-edge B:None + keyboard — bottom stays edge-to-edge when keyboard is shown")]
		public void Validate_ScrollView_PerEdgeKeyboard_BottomNone_BottomStays()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("TopContainer");
			App.Tap("TopContainer");
			App.Tap("BottomNone");
			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("L:None, T:Container, R:None, B:None"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Verify top: Container — should be inset by safe area top
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Top (Container): label Y ({topLabelRect.Y}) should be ≈ insets.Top ({insets.Top})");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label Before: right edge should remain edge-to-edge in portrait");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

#if IOS
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should stay at screenHeight ({screenHeight})");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During: right edge should remain edge-to-edge in portrait");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			ScrollToTop();
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				"During keyboard: top label should retain its configured safe-area position");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During: right edge should remain edge-to-edge in portrait");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			ScrollToBottom();

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");
			ScrollToTop();
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				"After keyboard: top Container edge should respect the top safe-area inset");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");
		}

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/36864
		[Test, Order(34)]
		[Description("Per-edge B:Container + keyboard — bottom stays at safe area inset when keyboard is shown")]
		public void Validate_ScrollView_PerEdgeKeyboard_BottomContainer_BottomStays()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("TopContainer");
			App.Tap("TopContainer");
			App.Tap("BottomContainer");
			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("L:None, T:Container, R:None, B:Container"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Verify top: Container — should be inset by safe area top
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Top (Container): label Y ({topLabelRect.Y}) should be ≈ insets.Top ({insets.Top})");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label Before: right edge should remain edge-to-edge in portrait");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

#if IOS
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should stay at (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During: right edge should remain edge-to-edge in portrait");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			ScrollToTop();
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				"During keyboard: top label should retain its configured safe-area position");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During: right edge should remain edge-to-edge in portrait");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			ScrollToBottom();

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");
			ScrollToTop();
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				"After keyboard: top Container edge should respect the top safe-area inset");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");
		}
#endif

#if TEST_FAILS_ON_ANDROID // Issue Link: https://github.com/dotnet/maui/issues/36826
		[Test, Order(35)]
		[Description("Per-edge B:SoftInput + keyboard — bottom moves up to keyboard Y")]
		public void Validate_ScrollView_PerEdgeKeyboard_BottomSoftInput_BottomMovesUp()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("TopContainer");
			App.Tap("TopContainer");
			App.Tap("BottomSoftInput");
			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("L:None, T:Container, R:None, B:SoftInput"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Verify top: Container — should be inset by safe area top
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Top (Container): label Y ({topLabelRect.Y}) should be ≈ insets.Top ({insets.Top})");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label Before: right edge should remain edge-to-edge in portrait");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During: right edge should remain edge-to-edge in portrait");

			ScrollToTop();
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				"During keyboard: top label should retain its configured safe-area position");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During: right edge should remain edge-to-edge in portrait");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			ScrollToBottom();

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");
			ScrollToTop();
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				"After keyboard: top Container edge should respect the top safe-area inset");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");
		}

		[Test, Order(36)]
		[Description("Per-edge B:All + keyboard — bottom moves up to keyboard Y")]
		public void Validate_ScrollView_PerEdgeKeyboard_BottomAll_BottomMovesUp()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("TopContainer");
			App.Tap("TopContainer");
			App.Tap("BottomAll");
			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("L:None, T:Container, R:None, B:All"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Verify top: Container — should be inset by safe area top
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Top (Container): label Y ({topLabelRect.Y}) should be ≈ insets.Top ({insets.Top})");

			var leftAtCheckpoint1Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint1Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint1Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint1Rect.X + rightAtCheckpoint1Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label: right edge should remain edge-to-edge in portrait");

			ScrollToBottom();
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftAtCheckpoint2Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint2Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label Before: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint2Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint2Rect.X + rightAtCheckpoint2Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label Before: right edge should remain edge-to-edge in portrait");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftAtCheckpoint3Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint3Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint3Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint3Rect.X + rightAtCheckpoint3Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label During: right edge should remain edge-to-edge in portrait");

			ScrollToTop();
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				"During keyboard: top label should retain its configured safe-area position");

			var leftAtCheckpoint4Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint4Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label During: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint4Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint4Rect.X + rightAtCheckpoint4Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label During: right edge should remain edge-to-edge in portrait");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			ScrollToBottom();

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftAtCheckpoint5Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint5Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"bottom Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint5Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint5Rect.X + rightAtCheckpoint5Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"bottom Label After: right edge should remain edge-to-edge in portrait");
			ScrollToTop();
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				"After keyboard: top Container edge should respect the top safe-area inset");

			var leftAtCheckpoint6Rect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAtCheckpoint6Rect.X, Is.EqualTo(0).Within(PixelTolerance),
				"top Label After: left edge should remain edge-to-edge in portrait");
			var rightAtCheckpoint6Rect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAtCheckpoint6Rect.X + rightAtCheckpoint6Rect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				"top Label After: right edge should remain edge-to-edge in portrait");
		}
#endif
#endif

		// ──────────────────────────────────────────────
		// Orientation Roundtrip
		// ──────────────────────────────────────────────

		[Test, Order(37)]
		[Description("Rotate to landscape and back to portrait — positions restore correctly")]
		public void Validate_ScrollView_Orientation_Roundtrip_PositionsRestore()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();
			var leftPortraitRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftPortraitRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				"Portrait (All): left label should respect the left safe-area inset");
			var rightPortraitRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightPortraitRect.X + rightPortraitRect.Width, Is.EqualTo(screenWidth - insets.Right).Within(PixelTolerance),
				"Portrait (All): right label should respect the right safe-area inset");

			// ── Record portrait positions ──
			var topPortraitRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topPortraitRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Portrait: top label Y ({topPortraitRect.Y}) should be equal to insets.Top ({insets.Top})");

			ScrollToBottom();
			var bottomPortraitRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomPortraitRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Portrait: bottom label Bottom ({bottomPortraitRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			// ── Rotate to landscape ──
			App.SetOrientationLandscape();
			Thread.Sleep(1000);

			ScrollToTop();

			var (screenWidthLandscape, screenHeightLandscape) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();

			var topLandscapeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLandscapeRect.Y), Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"Landscape: top label Y ({topLandscapeRect.Y}) should be equal to insetsLandscape.Top ({insetsLandscape.Top})");

			var leftLandscapeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftLandscapeRect.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"Landscape: left X ({leftLandscapeRect.X}) should be equal to insetsLandscape.Left ({insetsLandscape.Left})");

			var rightLandscapeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightLandscapeEdge = rightLandscapeRect.X + rightLandscapeRect.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightLandscapeEdge), Is.EqualTo(screenWidthLandscape - expectedRight).Within(PixelTolerance),
				$"Landscape: right edge ({rightLandscapeEdge}) should be equal to screenWidth - expectedRight ({screenWidthLandscape - expectedRight})");

			ScrollToBottom();

			// ── Rotate back to portrait ──
			var bottomLandscapeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLandscapeRect.Bottom, Is.EqualTo(screenHeightLandscape - insetsLandscape.Bottom).Within(PixelTolerance),
				"Landscape (All): bottom label should respect the bottom safe-area inset");
			App.SetOrientationPortrait();
			Thread.Sleep(1000);

			ScrollToTop();

			var insetsAfter = GetSafeAreaInsets();
			var (screenWidthAfter, screenHeightAfter) = GetScreenSize();
			var leftAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAfterRect.X, Is.EqualTo(insetsAfter.Left).Within(PixelTolerance),
				"After roundtrip (All): left label should respect the left safe-area inset");
			Assert.That(leftAfterRect.X, Is.EqualTo(leftPortraitRect.X).Within(PixelTolerance),
				"After roundtrip: left label should return to its original portrait position");
			var rightAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightAfterRect.X + rightAfterRect.Width, Is.EqualTo(screenWidthAfter - insetsAfter.Right).Within(PixelTolerance),
				"After roundtrip (All): right label should respect the right safe-area inset");
			Assert.That(rightAfterRect.X + rightAfterRect.Width, Is.EqualTo(rightPortraitRect.X + rightPortraitRect.Width).Within(PixelTolerance),
				"After roundtrip: right label should return to its original portrait position");

			var topAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topAfterRect.Y), Is.EqualTo(insetsAfter.Top).Within(PixelTolerance),
				$"After roundtrip: top label Y ({topAfterRect.Y}) should be equal to insets.Top ({insetsAfter.Top})");

			ScrollToBottom();
			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomAfterRect.Bottom), Is.EqualTo(screenHeightAfter - insetsAfter.Bottom).Within(PixelTolerance),
				$"After roundtrip: bottom label Bottom ({bottomAfterRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeightAfter - insetsAfter.Bottom})");

			// Verify positions match the original portrait positions
			Assert.That(topAfterRect.Y, Is.EqualTo(topPortraitRect.Y).Within(PixelTolerance),
				$"After roundtrip: top label Y ({topAfterRect.Y}) should match original portrait ({topPortraitRect.Y})");

			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomPortraitRect.Bottom).Within(PixelTolerance),
				$"After roundtrip: bottom label Bottom ({bottomAfterRect.Bottom}) should match original portrait ({bottomPortraitRect.Bottom})");

			ScrollToTop();
		}

		// ──────────────────────────────────────────────
		// Left/Right Per-Edge in Landscape
		// ──────────────────────────────────────────────

		[Test, Order(38)]
		[Description("Landscape per-edge: L:Container, R:None — left inset by safe area, right edge-to-edge")]
		public void Validate_ScrollView_PerEdge_LeftContainerRightNone_Landscape()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("LeftContainer");
			App.Tap("LeftContainer");
			App.Tap("RightNone");
			App.Tap("TopNone");
			App.Tap("BottomNone");
			App.WaitForElement("Apply");
			App.Tap("Apply");
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("L:Container, T:None, R:None, B:None"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width > GetScreenSize().Height, Is.True.After(15_000, 500),
				"Device should rotate to landscape");

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();
			var topRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				"Top (None): label should be edge-to-edge in landscape");

			// Left: inset by safe area (Container)
			var leftRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftRect.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"Left (Container): X ({leftRect.X}) should be = insetsLandscape.Left ({insetsLandscape.Left})");

			// Right: edge-to-edge (None)
			var rightRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightRect.X + rightRect.Width;
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Right (None): right edge ({rightEdge}) should be = screenWidth ({screenWidth})");

			ScrollToBottom();
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				"Bottom (None): label should be edge-to-edge in landscape");

			App.SetOrientationPortrait();
			Thread.Sleep(1000);
			ScrollToTop();
		}

		[Test, Order(39)]
		[Description("Landscape per-edge: T:Container — top inset by safe area, remaining edges edge-to-edge")]
		public void Validate_ScrollView_PerEdge_TopContainerOnly_Landscape()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("TopContainer");
			App.Tap("TopContainer");
			App.Tap("BottomNone");
			App.Tap("LeftNone");
			App.Tap("RightNone");
			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("L:None, T:Container, R:None, B:None"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width > GetScreenSize().Height, Is.True.After(15_000, 500),
				"Device should rotate to landscape");

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"Top (Container): Y ({topLabelRect.Y}) should be = insetsLandscape.Top ({insetsLandscape.Top})");

			ScrollToBottom();
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Bottom (None): bottom edge ({bottomLabelRect.Bottom}) should be = screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Left (None): X ({leftLabelRect.X}) should be edge-to-edge");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Right (None): right edge ({rightLabelRect.X + rightLabelRect.Width}) should be = screenWidth ({screenWidth})");

			App.SetOrientationPortrait();
			ScrollToTop();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Device should return to portrait");
		}

		[Test, Order(40)]
		[Description("Landscape per-edge: B:Container — bottom inset by safe area, remaining edges edge-to-edge")]
		public void Validate_ScrollView_PerEdge_BottomContainerOnly_Landscape()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("TopNone");
			App.Tap("TopNone");
			App.Tap("BottomContainer");
			App.Tap("LeftNone");
			App.Tap("RightNone");
			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("L:None, T:None, R:None, B:Container"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width > GetScreenSize().Height, Is.True.After(15_000, 500),
				"Device should rotate to landscape");

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Top (None): Y ({topLabelRect.Y}) should be edge-to-edge");

			ScrollToBottom();
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Bottom (Container): bottom edge ({bottomLabelRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Left (None): X ({leftLabelRect.X}) should be edge-to-edge");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Right (None): right edge ({rightLabelRect.X + rightLabelRect.Width}) should be = screenWidth ({screenWidth})");

			App.SetOrientationPortrait();
			ScrollToTop();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Device should return to portrait");
		}

		[Test, Order(41)]
		[Description("None: all labels remain edge-to-edge through two landscape and portrait rotation roundtrips")]
		public void Validate_ScrollView_Orientation_None_RepeatedRoundtrip_PositionsRestore()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();
			App.SetOrientationPortrait();
			ScrollToTop();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));
			Assert.That(() => App.GetOrientation(), Is.EqualTo(OpenQA.Selenium.ScreenOrientation.Portrait).After(15_000, 500),
				"Initial orientation should be Portrait before validating the labels");

			var (screenWidth, screenHeight) = GetScreenSize();

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Initial Portrait (None): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"First Landscape (None): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");

			ScrollToBottom();
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"First Landscape (None): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"First Landscape (None): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"First Landscape (None): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			App.SetOrientationPortrait();
			ScrollToTop();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"First Portrait return (None): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");

			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"First Portrait return (None): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"First Portrait return (None): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"First Portrait return (None): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			ScrollToTop();
			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Second Landscape (None): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");

			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Second Landscape (None): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Second Landscape (None): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Second Landscape (None): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			App.SetOrientationPortrait();
			ScrollToTop();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Final Portrait (None): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");

			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Final Portrait (None): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Final Portrait (None): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Final Portrait (None): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
			ScrollToTop();
		}

		[Test, Order(42)]
		[Description("All: all labels respect safe-area insets through two landscape and portrait rotation roundtrips")]
		public void Validate_ScrollView_Orientation_All_RepeatedRoundtrip_PositionsRestore()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();
			App.SetOrientationPortrait();

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));
			Assert.That(() => App.GetOrientation(), Is.EqualTo(OpenQA.Selenium.ScreenOrientation.Portrait).After(15_000, 500),
				"Initial orientation should be Portrait before validating the labels");

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Initial Portrait (All): top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			ScrollToBottom();
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Initial Portrait (All): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight - insets.Bottom ({screenHeight - insets.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				$"Initial Portrait (All): left label X ({leftLabelRect.X}) should be equal to insets.Left ({insets.Left})");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - insets.Right).Within(PixelTolerance),
				$"Initial Portrait (All): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth - insets.Right ({screenWidth - insets.Right})");

			ScrollToTop();
			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			var expectedRight = GetLandscapeRightInset(insets.Right, insets.CutoutR);

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"First Landscape (All): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"First Landscape (All): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				$"First Landscape (All): left label X ({leftLabelRect.X}) should be equal to {insets.Left}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"First Landscape (All): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to {screenWidth - expectedRight}");

			App.SetOrientationPortrait();
			ScrollToTop();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"First Portrait return (All): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"First Portrait return (All): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"First Portrait return (All): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"First Portrait return (All): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			ScrollToTop();
			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			expectedRight = GetLandscapeRightInset(insets.Right, insets.CutoutR);

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Second Landscape (All): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Second Landscape (All): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				$"Second Landscape (All): left label X ({leftLabelRect.X}) should be equal to {insets.Left}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Second Landscape (All): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to {screenWidth - expectedRight}");

			App.SetOrientationPortrait();
			ScrollToTop();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Final Portrait (All): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Final Portrait (All): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Final Portrait (All): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Final Portrait (All): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
			ScrollToTop();
		}

#if TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/36863

		[Test, Order(43)]
		[Description("Container: all labels respect safe-area insets through two landscape and portrait rotation roundtrips")]
		public void Validate_ScrollView_Orientation_Container_RepeatedRoundtrip_PositionsRestore()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();
			App.SetOrientationPortrait();

			App.WaitForElement("SafeAreaContainerButton");
			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));
			Assert.That(() => App.GetOrientation(), Is.EqualTo(OpenQA.Selenium.ScreenOrientation.Portrait).After(15_000, 500),
				"Initial orientation should be Portrait before validating the labels");

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Initial Portrait (Container): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			ScrollToBottom();
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Initial Portrait (Container): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Initial Portrait (Container): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Initial Portrait (Container): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			ScrollToTop();
			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			var expectedRight = GetLandscapeRightInset(insets.Right, insets.CutoutR);

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"First Landscape (Container): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"First Landscape (Container): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				$"First Landscape (Container): left label X ({leftLabelRect.X}) should be equal to {insets.Left}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"First Landscape (Container): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to {screenWidth - expectedRight}");

			App.SetOrientationPortrait();
			ScrollToTop();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"First Portrait return (Container): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"First Portrait return (Container): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"First Portrait return (Container): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"First Portrait return (Container): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			ScrollToTop();
			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			expectedRight = GetLandscapeRightInset(insets.Right, insets.CutoutR);

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Second Landscape (Container): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Second Landscape (Container): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				$"Second Landscape (Container): left label X ({leftLabelRect.X}) should be equal to {insets.Left}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Second Landscape (Container): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to {screenWidth - expectedRight}");

			App.SetOrientationPortrait();
			ScrollToTop();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Final Portrait (Container): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Final Portrait (Container): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Final Portrait (Container): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Final Portrait (Container): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
			ScrollToTop();
		}
#endif

#if TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/36863

		[Test, Order(44)]
		[Description("Default: all labels respect safe-area insets through two landscape and portrait rotation roundtrips")]
		public void Validate_ScrollView_Orientation_Default_RepeatedRoundtrip_PositionsRestore()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();
			App.SetOrientationPortrait();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));
			Assert.That(() => App.GetOrientation(), Is.EqualTo(OpenQA.Selenium.ScreenOrientation.Portrait).After(15_000, 500),
				"Initial orientation should be Portrait before validating the labels");

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Initial Portrait (Default): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			ScrollToBottom();
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Initial Portrait (Default): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Initial Portrait (Default): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Initial Portrait (Default): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			ScrollToTop();
			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			var expectedRight = GetLandscapeRightInset(insets.Right, insets.CutoutR);

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"First Landscape (Default): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"First Landscape (Default): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				$"First Landscape (Default): left label X ({leftLabelRect.X}) should be equal to {insets.Left}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"First Landscape (Default): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to {screenWidth - expectedRight}");

			App.SetOrientationPortrait();
			ScrollToTop();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"First Portrait return (Default): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"First Portrait return (Default): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"First Portrait return (Default): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"First Portrait return (Default): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			ScrollToTop();
			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			expectedRight = GetLandscapeRightInset(insets.Right, insets.CutoutR);

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Second Landscape (Default): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Second Landscape (Default): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				$"Second Landscape (Default): left label X ({leftLabelRect.X}) should be equal to {insets.Left}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Second Landscape (Default): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to {screenWidth - expectedRight}");

			App.SetOrientationPortrait();
			ScrollToTop();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Final Portrait (Default): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Final Portrait (Default): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Final Portrait (Default): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Final Portrait (Default): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
			ScrollToTop();
		}
#endif

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/42148

		[Test, Order(45)]
		[Description("SoftInput: all labels remain edge-to-edge through two landscape and portrait rotation roundtrips")]
		public void Validate_ScrollView_Orientation_SoftInput_RepeatedRoundtrip_PositionsRestore()
		{
			ClickScrollViewSafeAreaButton();
			App.DismissKeyboard();
			App.SetOrientationPortrait();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));
			Assert.That(() => App.GetOrientation(), Is.EqualTo(OpenQA.Selenium.ScreenOrientation.Portrait).After(15_000, 500),
				"Initial orientation should be Portrait before validating the labels");

			var (screenWidth, screenHeight) = GetScreenSize();

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Initial Portrait (SoftInput): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");
			ScrollToBottom();
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Initial Portrait (SoftInput): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Initial Portrait (SoftInput): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Initial Portrait (SoftInput): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			ScrollToTop();
			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"First Landscape (SoftInput): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"First Landscape (SoftInput): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"First Landscape (SoftInput): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"First Landscape (SoftInput): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			App.SetOrientationPortrait();
			ScrollToTop();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"First Portrait return (SoftInput): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"First Portrait return (SoftInput): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"First Portrait return (SoftInput): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"First Portrait return (SoftInput): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			ScrollToTop();
			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Second Landscape (SoftInput): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Second Landscape (SoftInput): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Second Landscape (SoftInput): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Second Landscape (SoftInput): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			App.SetOrientationPortrait();
			ScrollToTop();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Final Portrait (SoftInput): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");
			ScrollToBottom();
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Final Portrait (SoftInput): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Final Portrait (SoftInput): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Final Portrait (SoftInput): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
			ScrollToTop();
		}
#endif
	}
}
#endif