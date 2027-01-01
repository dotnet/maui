#if ANDROID || IOS
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests
{
	[Category(UITestCategories.SafeAreaEdges)]
	public class SafeArea_ContentViewFeatureTests : _GalleryUITest
	{
		public const string SafeAreaFeatureMatrix = "SafeArea Feature Matrix";
		public override string GalleryPageName => SafeAreaFeatureMatrix;
		private const int PixelTolerance = 1;

		public SafeArea_ContentViewFeatureTests(TestDevice device)
			: base(device)
		{
		}

		/// <summary>
		/// Reads and parses safe area inset values from the SafeAreaInsetsLabel.
		/// Reuses the same platform-specific approach as Issue28986_SafeAreaBorderOrientation.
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

		public void ClickContentViewSafeAreaButton()
		{
			const string entryButtonId = "ContentViewSafeAreaButton";
			IUIElement? entryButton = null;
			App.WaitForElement(() => App.FindElement("SafeAreaNoneButton") ?? (entryButton = App.FindElement(entryButtonId)),
				"Timed out waiting for the SafeArea gallery or its ContentView page");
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

		// ──────────────────────────────────────────────
		// Uniform SafeAreaRegions via Buttons
		// ──────────────────────────────────────────────

		[Test, Order(1)]
		[Description("Content extends edge-to-edge behind system bars/notch")]
		public void Validate_ContentView_SafeAreaEdges_None()
		{
			ClickContentViewSafeAreaButton();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			// Portrait: top label Y should be ≈ 0 (edge-to-edge, no safe area applied)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"None: top label Y ({topLabelRect.Y}) should be = 0 (edge-to-edge), safe area top inset is ignored");

			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: bottom label bottom edge should be ≈ screenHeight (edge-to-edge, no safe area applied)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None: bottom label Y ({bottomLabelRect.Bottom}) should be ≈ screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

		}

		[Test, Order(2)]
		[Description("Content inset from all system UI (status bar, nav bar, notch, home indicator)")]
		public void Validate_ContentView_SafeAreaEdges_All()
		{
			ClickContentViewSafeAreaButton();

			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: top label Y should be ≈ insets.Top (safe area applied)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"All: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenBottom - insets.Bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"All: bottom label Y ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

		}

		[Test, Order(3)]
		[Description("Content avoids system bars/notch but can extend under keyboard area")]
		public void Validate_ContentView_SafeAreaEdges_Container()
		{
			ClickContentViewSafeAreaButton();

			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: top label Y should be ≈ insets.Top (safe area applied)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Container: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenBottom - insets.Bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Container: bottom label Y ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

		}

		[Test, Order(4)]
		[Description("SoftInput: all edges are edge-to-edge without keyboard")]
		public void Validate_ContentView_SafeAreaEdges_SoftInput()
		{
			ClickContentViewSafeAreaButton();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: SoftInput ignores system bars and notches
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(0).Within(PixelTolerance),
				$"SoftInput: top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");

			// Portrait: bottom label bottom edge should be ≈ screenHeight (edge-to-edge, no safe area applied)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"SoftInput: bottom label Y ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

		}

		[Test, Order(5)]
		[Description("Default on ContentView resolves to None — content extends edge-to-edge")]
		public void Validate_ContentView_SafeAreaEdges_Default()
		{
			ClickContentViewSafeAreaButton();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: top label Y should be ≈ 0 (edge-to-edge, Default on ContentView = None)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Default: top label Y ({topLabelRect.Y}) should be = 0 (edge-to-edge), Default on ContentView resolves to None");

			// Portrait: bottom label bottom edge should be ≈ screenHeight (edge-to-edge)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Default: bottom label Y ({bottomLabelRect.Bottom}) should be = screenHeight ({screenHeight}), Default on ContentView resolves to None");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

		}

		// ──────────────────────────────────────────────
		// Per-Edge Configuration (via Options)
		// ──────────────────────────────────────────────

		[Test, Order(6)]
		[Description("Only top avoids status bar/notch. Bottom edge-to-edge.")]
		public void Validate_ContentView_PerEdge_TopContainerOnly()
		{
			ClickContentViewSafeAreaButton();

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

			// Portrait: Container — should be inset by safe area top
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Top (Container): label Y ({topLabelRect.Y}) should be ≈ insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenHeight (edge-to-edge, no safe area applied)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None: bottom label Y ({bottomLabelRect.Bottom}) should be ≈ screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

		}

		[Test, Order(7)]
		[Description("Top avoids system bars; bottom avoids only keyboard")]
		public void Validate_ContentView_PerEdge_BottomSoftInput_TopContainer()
		{
			ClickContentViewSafeAreaButton();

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

			// Top: Container — should be inset by safe area top
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Top (Container): label Y ({topLabelRect.Y}) should be ≈ insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenHeight (edge-to-edge, no safe area applied)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"SoftInput: bottom label Y ({bottomLabelRect.Bottom}) should be ≈ screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

		}

		[Test, Order(8)]
		[Description("Top/bottom respect all insets")]
		public void Validate_ContentView_PerEdge_TopBottomAll_SidesNone()
		{
			ClickContentViewSafeAreaButton();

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

			// Portrait: top label Y should be ≈ insets.Top (All applies safe area on top)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"All: top label Y ({topLabelRect.Y}) should be = insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenBottom - insets.Bottom (All applies safe area on bottom)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"All: bottom label Y ({bottomLabelRect.Bottom}) should be = (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

		}

		[Test, Order(9)]
		[Description("Each edge independently applies its behavior")]
		public void Validate_ContentView_PerEdge_AllDifferent()
		{
			ClickContentViewSafeAreaButton();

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

			// Portrait: top label Y should be ≈ insets.Top (safe area applied)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Container: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenBottom - insets.Bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"All: bottom label Y ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

		}

		// ──────────────────────────────────────────────
		// Keyboard Interaction (SoftInput)
		// ──────────────────────────────────────────────

		[Test, Order(10)]
		[Description("None → All → keyboard open → Container → dismiss → All: positions correct at each step")]
		public void Validate_ContentView_SafeArea_NoneThenAllKeyboardContainerDismissAll()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Step 1: Click None and verify ──
			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"None: top label Y ({topLabelRect.Y}) should be 0 (edge-to-edge)");

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None: bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			// ── Step 2: Click All and verify ──
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"All: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"All: bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			// ── Step 3: Open keyboard and verify (All adjusts for keyboard) ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"All (keyboard open): top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"All (keyboard open): bottom label Bottom ({bottomLabelRect.Bottom}) should equal keyboard Y ({keyboardY})");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			// ── Step 4: Switch to Container while keyboard is open ──
			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Container (keyboard open): top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Container (keyboard open): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");
			// ── Step 5: Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// ── Step 6: Click All and verify ──
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"All (after dismiss): top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"All (after dismiss): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

		}

		// ──────────────────────────────────────────────
		// Keyboard Position Validation
		// ──────────────────────────────────────────────
		// Validates that the bottom indicator moves up when keyboard is shown with modes that
		// adjust for keyboard (All/SoftInput), and does NOT move with modes that don't (None/Container).

		[Test, Order(11)]
		[Description("With All, bottom indicator moves up when keyboard is shown and restores when dismissed")]
		public void Validate_ContentView_Keyboard_All_BottomMovesUp()
		{
			ClickContentViewSafeAreaButton();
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

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth}");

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

			// Top should remain unchanged
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"During keyboard - top label Y ({topLabelDuringRect.Y}) should remain at ({topLabelBeforeRect.Y})");

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth}");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// Top should return to its original position
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should return to original ({topLabelBeforeRect.Y})");

			// Bottom should return to its original position
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth}");

		}

		[Test, Order(12)]
		[Description("With SoftInput, bottom indicator moves up when keyboard is shown and restores when dismissed")]
		public void Validate_ContentView_Keyboard_SoftInput_BottomMovesUp()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelBeforeRect.Y), Is.EqualTo(0).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be equal to 0 (edge-to-edge)");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth}");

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

			// Top should remain unchanged
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"During keyboard - top label Y ({topLabelDuringRect.Y}) should remain at ({topLabelBeforeRect.Y})");

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth}");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// Top should return to its original position
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should return to original ({topLabelBeforeRect.Y})");

			// Bottom should return to its original position
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth}");

		}

		[Test, Order(13)]
		[Description("With None, bottom indicator does NOT move when keyboard is shown")]
		public void Validate_ContentView_Keyboard_None_BottomStays()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be 0 (edge-to-edge)");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth}");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard - top label Y ({topLabelDuringRect.Y}) should be 0 (edge-to-edge)");

#if IOS
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth}");
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should return to original ({topLabelBeforeRect.Y})");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth}");

		}

		[Test, Order(14)]
		[Description("With Container, bottom indicator does NOT move when keyboard is shown")]
		public void Validate_ContentView_Keyboard_Container_BottomStays()
		{
			ClickContentViewSafeAreaButton();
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

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth}");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

#if IOS
			// Bottom should not have moved up to the keyboard top
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			// Top should remain unchanged
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"During keyboard - top label Y ({topLabelDuringRect.Y}) should remain at ({topLabelBeforeRect.Y})");

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth}");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// Top should return to its original position
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should return to original ({topLabelBeforeRect.Y})");

			// Bottom should return to its original position
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth}");

		}

		// ──────────────────────────────────────────────
		// Keyboard + Runtime SafeArea Changes
		// ──────────────────────────────────────────────

#if TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/34847

		[Test, Order(15)]
		[Description("Switch None to All while keyboard is open — bottom indicator moves up")]
		public void Validate_ContentView_KeyboardRuntime_SwitchNoneToAll_WhileKeyboardOpen()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard (None) ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be 0 (edge-to-edge)");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth}");

			// ── Show keyboard (None) ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			// With None, bottom should NOT move
			var topLabelDuringNoneRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringNoneRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (None) - top label Y ({topLabelDuringNoneRect.Y}) should be 0 (edge-to-edge)");

#if IOS
			var bottomLabelDuringNoneRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringNoneRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"During keyboard (None) - bottom label Bottom ({bottomLabelDuringNoneRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			var leftLabelDuringNoneRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringNoneRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringNoneRect.X ({leftLabelDuringNoneRect.X}) should equal {0}");

			var rightLabelDuringNoneRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width ({rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width}) should equal {screenWidth}");
			// ── Switch to All while keyboard is open ──
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var keyboardY = GetKeyboardY();

			// With All, bottom should move up to keyboard top
			var topLabelDuringAllRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelDuringAllRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"During keyboard (All) - top label Y ({topLabelDuringAllRect.Y}) should be equal to insets.Top ({insets.Top})");

			var bottomLabelDuringAllRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringAllRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard (All) - bottom label Bottom ({bottomLabelDuringAllRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftLabelDuringAllRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringAllRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringAllRect.X ({leftLabelDuringAllRect.X}) should equal {0}");

			var rightLabelDuringAllRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width ({rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width}) should equal {screenWidth}");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// After keyboard (All): top at insets.Top, bottom at (screenHeight - insets.Bottom)
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelAfterRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be equal to insets.Top ({insets.Top})");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth}");

		}

		[Test, Order(16)]
		[Description("Switch None to SoftInput while keyboard is open — bottom indicator moves up")]
		public void Validate_ContentView_KeyboardRuntime_SwitchNoneToSoftInput_WhileKeyboardOpen()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard (None) ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be 0 (edge-to-edge)");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth}");

			// ── Show keyboard (None) ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			// With None, bottom should NOT move
			var topLabelDuringNoneRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringNoneRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (None) - top label Y ({topLabelDuringNoneRect.Y}) should be 0 (edge-to-edge)");

#if IOS
			var bottomLabelDuringNoneRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringNoneRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
 				$"During keyboard (None) - bottom label Bottom ({bottomLabelDuringNoneRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			var leftLabelDuringNoneRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringNoneRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringNoneRect.X ({leftLabelDuringNoneRect.X}) should equal {0}");

			var rightLabelDuringNoneRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width ({rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width}) should equal {screenWidth}");
			// ── Switch to SoftInput while keyboard is open ──
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var keyboardY = GetKeyboardY();

			// With SoftInput, bottom should move up to keyboard top
			var topLabelDuringSoftInputRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelDuringSoftInputRect.Y), Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (SoftInput) - top label Y ({topLabelDuringSoftInputRect.Y}) should be equal to 0 (edge-to-edge)");

			var bottomLabelDuringSoftInputRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringSoftInputRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard (SoftInput) - bottom label Bottom ({bottomLabelDuringSoftInputRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftLabelDuringSoftInputRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringSoftInputRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringSoftInputRect.X ({leftLabelDuringSoftInputRect.X}) should equal {0}");

			var rightLabelDuringSoftInputRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width ({rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width}) should equal {screenWidth}");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// After keyboard (SoftInput): top is edge-to-edge, bottom at screenHeight (SoftInput bottom is edge-to-edge without keyboard)
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelAfterRect.Y), Is.EqualTo(0).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be equal to 0 (edge-to-edge)");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth}");

		}
#endif

		[Test, Order(17)]
		[Description("Switch All to None while keyboard is open — bottom indicator drops back")]
		public void Validate_ContentView_KeyboardRuntime_SwitchAllToNone_WhileKeyboardOpen()
		{
			ClickContentViewSafeAreaButton();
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

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth}");

			// ── Show keyboard (All) ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			// With All, bottom should move up to keyboard top
			var topLabelDuringAllRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringAllRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"During keyboard (All) - top label Y ({topLabelDuringAllRect.Y}) should remain at ({topLabelBeforeRect.Y})");

			var bottomLabelDuringAllRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringAllRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard (All) - bottom label Bottom ({bottomLabelDuringAllRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftLabelDuringAllRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringAllRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringAllRect.X ({leftLabelDuringAllRect.X}) should equal {0}");

			var rightLabelDuringAllRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width ({rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width}) should equal {screenWidth}");

			// ── Switch to None while keyboard is open ──
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			// With None, top goes edge-to-edge; bottom does NOT adjust for keyboard
			var topLabelDuringNoneRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringNoneRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (None) - top label Y ({topLabelDuringNoneRect.Y}) should be 0 (edge-to-edge)");

#if IOS
			var bottomLabelDuringNoneRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringNoneRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"During keyboard (None) - bottom label Bottom ({bottomLabelDuringNoneRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			var leftLabelDuringNoneRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringNoneRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringNoneRect.X ({leftLabelDuringNoneRect.X}) should equal {0}");

			var rightLabelDuringNoneRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width ({rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width}) should equal {screenWidth}");
			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// After keyboard (None): top at 0, bottom at screenHeight
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be 0 (edge-to-edge)");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth}");

		}

#if TEST_FAILS_ON_IOS //Issue Link: https://github.com/dotnet/maui/issues/42148
		[Test, Order(18)]
		[Description("Switch Container to SoftInput while keyboard is open — bottom indicator moves up")]
		public void Validate_ContentView_KeyboardRuntime_SwitchContainerToSoftInput_WhileKeyboardOpen()
		{
			ClickContentViewSafeAreaButton();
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

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth}");

			// ── Show keyboard (Container) ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			// With Container, bottom should NOT move
			var topLabelDuringContainerRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringContainerRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"During keyboard (Container) - top label Y ({topLabelDuringContainerRect.Y}) should remain at ({topLabelBeforeRect.Y})");

#if IOS
			var bottomLabelDuringContainerRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringContainerRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"During keyboard (Container) - bottom label Bottom ({bottomLabelDuringContainerRect.Bottom}) should equal (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			var leftLabelDuringContainerRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringContainerRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringContainerRect.X ({leftLabelDuringContainerRect.X}) should equal {0}");

			var rightLabelDuringContainerRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringContainerRect.X + rightLabelDuringContainerRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringContainerRect.X + rightLabelDuringContainerRect.Width ({rightLabelDuringContainerRect.X + rightLabelDuringContainerRect.Width}) should equal {screenWidth}");
			// ── Switch to SoftInput while keyboard is open ──
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var keyboardY = GetKeyboardY();

			// With SoftInput, bottom should move up to keyboard top
			var topLabelDuringSoftInputRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelDuringSoftInputRect.Y), Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (SoftInput) - top label Y ({topLabelDuringSoftInputRect.Y}) should be equal to 0 (edge-to-edge)");

			var bottomLabelDuringSoftInputRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringSoftInputRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard (SoftInput) - bottom label Bottom ({bottomLabelDuringSoftInputRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftLabelDuringSoftInputRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringSoftInputRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringSoftInputRect.X ({leftLabelDuringSoftInputRect.X}) should equal {0}");

			var rightLabelDuringSoftInputRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width ({rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width}) should equal {screenWidth}");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// After keyboard (SoftInput): top is edge-to-edge, bottom at screenHeight (edge-to-edge without keyboard)
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelAfterRect.Y), Is.EqualTo(0).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be equal to 0 (edge-to-edge)");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth}");

		}
#endif

#if TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/34847

		[Test, Order(19)]
		[Description("Keyboard open: cycle through None → All → Container → SoftInput → Default → None and verify positions")]
		public void Validate_ContentView_KeyboardRuntime_CycleThroughAllModes_WhileKeyboardOpen()
		{
			ClickContentViewSafeAreaButton();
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

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None (before keyboard) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			// ── Open keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			// ── Verify None with keyboard (no adjustment) ──
			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"None (keyboard open) - top label Y ({topLabelRect.Y}) should be 0 (edge-to-edge)");

#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");
			// ── Switch to All (keyboard still open) ──
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			keyboardY = GetKeyboardY();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"All (keyboard open) - top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"All (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should equal keyboard Y ({keyboardY})");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			// ── Switch to Container (keyboard still open) ──
			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Container (keyboard open) - top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Container (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");
			// ── Switch to SoftInput (keyboard still open) ──
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(0).Within(PixelTolerance),
				$"SoftInput (keyboard open) - top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"SoftInput (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should equal keyboard Y ({keyboardY})");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			// ── Switch to Default (keyboard still open) ──
			// Default on ContentView resolves to None — edge-to-edge, no safe area padding
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Default (keyboard open) - top label Y ({topLabelRect.Y}) should be 0 (edge-to-edge, Default on ContentView = None)");

#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Default (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");
			// ── Switch back to None (keyboard still open) ──
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"None (keyboard open, after cycle) - top label Y ({topLabelRect.Y}) should be 0 (edge-to-edge)");

#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None (keyboard open, after cycle) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");

#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");
			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
		}
#endif

		// ──────────────────────────────────────────────
		// Interaction with ContentView Properties
		// ──────────────────────────────────────────────

		[Test, Order(20)]
		[Description("Safe area insets and padding are additive")]
		public void Validate_ContentView_SafeArea_WithPadding()
		{
			ClickContentViewSafeAreaButton();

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
		}

		[Test, Order(21)]
		[Description("Background extends edge-to-edge behind system UI")]
		public void Validate_ContentView_SafeArea_None_WithBackground()
		{
			ClickContentViewSafeAreaButton();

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
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");
		}

		// ──────────────────────────────────────────────
		// Orientation / Landscape Validation
		// ──────────────────────────────────────────────

		[Test, Order(22)]
		[Description("None: landscape left/right/bottom all edge-to-edge")]
		public void Validate_ContentView_Orientation_None_Landscape()
		{
			ClickContentViewSafeAreaButton();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();

			// Left: edge-to-edge
			Assert.That(() => App.WaitForElement("LeftEdgeIndicator").GetRect().X,
				Is.EqualTo(0).Within(PixelTolerance).After(15_000, 500),
				"None: left X should be edge-to-edge");

			// Right: edge-to-edge
			var rightRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightRect.X + rightRect.Width;
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"None: right edge ({rightEdge}) should be = screenWidth ({screenWidth})");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");

			// Bottom: edge-to-edge
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None: bottom edge ({bottomRect.Bottom}) should be = screenHeight ({screenHeight})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(23)]
		[Description("All: landscape left/right/bottom inset by safe area")]
		public void Validate_ContentView_Orientation_All_Landscape()
		{
			ClickContentViewSafeAreaButton();

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();

			// Left: inset by safe area
			Assert.That(() => Math.Abs(App.WaitForElement("LeftEdgeIndicator").GetRect().X),
				Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance).After(15_000, 500),
				$"All: left X should be = insetsLandscape.Left ({insetsLandscape.Left})");

			// Right: inset by safe area (Android uses display cutout for right inset)
			var rightRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightRect.X + rightRect.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"All: right edge ({rightEdge}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {insetsLandscape.Top}");

			// Bottom: inset by safe area
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"All: bottom edge ({bottomRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(24)]
		[Description("Container: landscape left/right/bottom inset by safe area")]
		public void Validate_ContentView_Orientation_Container_Landscape()
		{
			ClickContentViewSafeAreaButton();

			App.WaitForElement("SafeAreaContainerButton");
			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();

			// Left: inset by safe area
			Assert.That(() => Math.Abs(App.WaitForElement("LeftEdgeIndicator").GetRect().X),
				Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance).After(15_000, 500),
				$"Container: left X should be = insetsLandscape.Left ({insetsLandscape.Left})");

			// Right: inset by safe area (Android uses display cutout for right inset)
			var rightRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightRect.X + rightRect.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Container: right edge ({rightEdge}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {insetsLandscape.Top}");

			// Bottom: inset by safe area
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Container: bottom edge ({bottomRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(25)]
		[Description("SoftInput: landscape all edges are edge-to-edge without keyboard")]
		public void Validate_ContentView_Orientation_SoftInput_Landscape()
		{
			ClickContentViewSafeAreaButton();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();

			// Left: edge-to-edge
			Assert.That(() => Math.Abs(App.WaitForElement("LeftEdgeIndicator").GetRect().X),
				Is.EqualTo(0).Within(PixelTolerance).After(15_000, 500),
				"SoftInput: left X should be equal to 0 (edge-to-edge)");

			// Right: edge-to-edge
			var rightRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightRect.X + rightRect.Width;
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"SoftInput: right edge ({rightEdge}) should be = screenWidth ({screenWidth})");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");

			// Bottom: edge-to-edge (SoftInput doesn't avoid bottom without keyboard)
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"SoftInput: bottom edge ({bottomRect.Bottom}) should be = screenHeight ({screenHeight})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(26)]
		[Description("Default: landscape all edges edge-to-edge (Default on ContentView resolves to None)")]
		public void Validate_ContentView_Orientation_Default_Landscape()
		{
			ClickContentViewSafeAreaButton();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();

			// Left: edge-to-edge
			Assert.That(() => App.WaitForElement("LeftEdgeIndicator").GetRect().X,
				Is.EqualTo(0).Within(PixelTolerance).After(15_000, 500),
				"Default: left X should be = 0 (edge-to-edge)");

			// Right: edge-to-edge
			var rightRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightRect.X + rightRect.Width;
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Default: right edge ({rightEdge}) should be = screenWidth ({screenWidth})");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");

			// Bottom: edge-to-edge
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Default: bottom edge ({bottomRect.Bottom}) should be = screenHeight ({screenHeight})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		// ──────────────────────────────────────────────
		// Landscape Keyboard Position Validation
		// ──────────────────────────────────────────────

#if TEST_FAILS_ON_ANDROID // In landscape mode on Android, the keyboard covers the entire screen, and Appium cannot find elements to validate their positions

		[Test, Order(27)]
		[Description("Landscape All: bottom moves up to keyboard, left/right stay inset")]
		public void Validate_ContentView_Keyboard_All_Landscape()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();

			// ── Before keyboard ──
			var leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(() =>
			{
				leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
				return Math.Abs(leftBeforeRect.X);
			}, Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance).After(15_000, 500),
				$"Before keyboard - left X should be = insetsLandscape.Left ({insetsLandscape.Left})");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth - insetsLandscape.Right).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth - insetsLandscape.Right ({screenWidth - insetsLandscape.Right})");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"ContentView: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {insetsLandscape.Top}");

			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"ContentView: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {insetsLandscape.Top}");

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
			Assert.That(rightDuringEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at ({rightBeforeEdge})");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// All edges should return to original positions
			var leftAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAfterRect.X, Is.EqualTo(leftBeforeRect.X).Within(PixelTolerance),
				$"After keyboard - left X ({leftAfterRect.X}) should return to original ({leftBeforeRect.X})");

			var rightAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightAfterRect.X + rightAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"ContentView: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {insetsLandscape.Top}");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom edge ({bottomAfterRect.Bottom}) should return to original ({bottomBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(28)]
		[Description("Landscape SoftInput: bottom avoids keyboard; top and sides remain edge-to-edge")]
		public void Validate_ContentView_Keyboard_SoftInput_Landscape()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(() =>
			{
				leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
				return Math.Abs(leftBeforeRect.X);
			}, Is.EqualTo(0).Within(PixelTolerance).After(15_000, 500),
				"Before keyboard - left X should be equal to 0 (edge-to-edge)");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth ({screenWidth})");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {0}");

			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight ({screenHeight})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {0}");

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
			Assert.That(rightDuringEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at ({rightBeforeEdge})");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// All edges should return to original positions
			var leftAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAfterRect.X, Is.EqualTo(leftBeforeRect.X).Within(PixelTolerance),
				$"After keyboard - left X ({leftAfterRect.X}) should return to original ({leftBeforeRect.X})");

			var rightAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightAfterRect.X + rightAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {0}");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom edge ({bottomAfterRect.Bottom}) should return to original ({bottomBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(29)]
		[Description("Landscape None: bottom stays at screen edge with keyboard, left/right stay edge-to-edge")]
		public void Validate_ContentView_Keyboard_None_Landscape()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(() =>
			{
				leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
				return leftBeforeRect.X;
			}, Is.EqualTo(0).Within(PixelTolerance).After(15_000, 500),
				"Before keyboard - left X should be edge-to-edge");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {0}");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth ({screenWidth})");

			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight ({screenHeight})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {0}");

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
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {0}");

			var leftAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAfterRect.X, Is.EqualTo(leftBeforeRect.X).Within(PixelTolerance),
				$"After keyboard - left X ({leftAfterRect.X}) should return to original ({leftBeforeRect.X})");

			var rightAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightAfterRect.X + rightAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom edge ({bottomAfterRect.Bottom}) should return to original ({bottomBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(30)]
		[Description("Landscape Container: bottom stays at safe area inset with keyboard, left/right stay inset")]
		public void Validate_ContentView_Keyboard_Container_Landscape()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaContainerButton");
			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();

			// ── Before keyboard ──
			var leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(() =>
			{
				leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
				return Math.Abs(leftBeforeRect.X);
			}, Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance).After(15_000, 500),
				$"Before keyboard - left X should be = insetsLandscape.Left ({insetsLandscape.Left})");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth - insetsLandscape.Right).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth - insetsLandscape.Right ({screenWidth - insetsLandscape.Right})");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"ContentView: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {insetsLandscape.Top}");

			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"ContentView: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {insetsLandscape.Top}");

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
			Assert.That(rightDuringEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at ({rightBeforeEdge})");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var leftAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAfterRect.X, Is.EqualTo(leftBeforeRect.X).Within(PixelTolerance),
				$"After keyboard - left X ({leftAfterRect.X}) should return to original ({leftBeforeRect.X})");

			var rightAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightAfterRect.X + rightAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"ContentView: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {insetsLandscape.Top}");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom edge ({bottomAfterRect.Bottom}) should return to original ({bottomBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(31)]
		[Description("Landscape Default: all edges edge-to-edge with keyboard (Default on ContentView resolves to None)")]
		public void Validate_ContentView_Keyboard_Default_Landscape()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(() =>
			{
				leftBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
				return leftBeforeRect.X;
			}, Is.EqualTo(0).Within(PixelTolerance).After(15_000, 500),
				"Before keyboard - left X should be = 0 (edge-to-edge)");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth ({screenWidth})");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {0}");

			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight ({screenHeight})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {0}");

			// Bottom should NOT move (Default on ContentView = None, ignores keyboard)
			var bottomDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomDuringRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(PixelTolerance),
				$"During keyboard - bottom edge ({bottomDuringRect.Bottom}) should remain at ({bottomBeforeRect.Bottom})");

			// Left/Right should remain unchanged
			var leftDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftDuringRect.X, Is.EqualTo(leftBeforeRect.X).Within(PixelTolerance),
				$"During keyboard - left X ({leftDuringRect.X}) should remain at ({leftBeforeRect.X})");

			var rightDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightDuringRect.X + rightDuringRect.Width;
			Assert.That(rightDuringEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at ({rightBeforeEdge})");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {0}");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom edge ({bottomAfterRect.Bottom}) should return to original ({bottomBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}
#endif

		// ──────────────────────────────────────────────
		// Default + Keyboard (Portrait)
		// ──────────────────────────────────────────────

		[Test, Order(32)]
		[Description("With Default, bottom indicator does NOT move when keyboard is shown (Default on ContentView = None)")]
		public void Validate_ContentView_Keyboard_Default_BottomStays()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be 0 (edge-to-edge, Default on ContentView = None)");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth}");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

#if IOS
			// Bottom should NOT move (Default on ContentView = None — ignores keyboard)
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			// Top should remain unchanged
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard - top label Y ({topLabelDuringRect.Y}) should remain at 0 (edge-to-edge)");

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth}");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should return to original ({topLabelBeforeRect.Y})");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth}");

		}

		// ──────────────────────────────────────────────
		// Per-Edge + Keyboard (Portrait)
		// ──────────────────────────────────────────────

		[Test, Order(33)]
		[Description("Per-edge B:None + keyboard — bottom stays edge-to-edge when keyboard is shown")]
		public void Validate_ContentView_PerEdgeKeyboard_BottomNone_BottomStays()
		{
			ClickContentViewSafeAreaButton();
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

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {insets.Top}");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth}");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {insets.Top}");

#if IOS
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should stay at screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth}");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {insets.Top}");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth}");

		}

		[Test, Order(34)]
		[Description("Per-edge B:Container + keyboard — bottom stays at safe area inset when keyboard is shown")]
		public void Validate_ContentView_PerEdgeKeyboard_BottomContainer_BottomStays()
		{
			ClickContentViewSafeAreaButton();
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

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {insets.Top}");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth}");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {insets.Top}");

#if IOS
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should stay at (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth}");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {insets.Top}");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth}");

		}

		[Test, Order(35)]
		[Description("Per-edge B:SoftInput + keyboard — bottom moves up to keyboard Y")]
		public void Validate_ContentView_PerEdgeKeyboard_BottomSoftInput_BottomMovesUp()
		{
			ClickContentViewSafeAreaButton();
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

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {insets.Top}");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth}");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {insets.Top}");

			var keyboardY = GetKeyboardY();

			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth}");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {insets.Top}");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth}");

		}

		[Test, Order(36)]
		[Description("Per-edge B:All + keyboard — bottom moves up to keyboard Y")]
		public void Validate_ContentView_PerEdgeKeyboard_BottomAll_BottomMovesUp()
		{
			ClickContentViewSafeAreaButton();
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

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {insets.Top}");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth}");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {insets.Top}");

			var keyboardY = GetKeyboardY();

			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth}");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {insets.Top}");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth}");

		}

		// ──────────────────────────────────────────────
		// Left/Right Per-Edge in Landscape
		// ──────────────────────────────────────────────

		[Test, Order(37)]
		[Description("Landscape per-edge: L:Container, R:None — left inset by safe area, right edge-to-edge")]
		public void Validate_ContentView_PerEdge_LeftContainerRightNone_Landscape()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("LeftContainer");
			App.Tap("LeftContainer");
			App.Tap("RightNone");
			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("L:Container, T:None, R:None, B:None"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();

			// Left: inset by safe area (Container)

			Assert.That(() => App.WaitForElement("TopEdgeIndicator").GetRect().Y,
				Is.EqualTo(0).Within(PixelTolerance).After(15_000, 500),
				$"ContentView: topLabelRect.Y should equal {0}");

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");
			var leftRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftRect.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"Left (Container): X ({leftRect.X}) should be = insetsLandscape.Left ({insetsLandscape.Left})");

			// Right: edge-to-edge (None)
			var rightRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightRect.X + rightRect.Width;
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Right (None): right edge ({rightEdge}) should be = screenWidth ({screenWidth})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		// ──────────────────────────────────────────────
		// Orientation Roundtrip
		// ──────────────────────────────────────────────

		[Test, Order(38)]
		[Description("Landscape per-edge: T:Container — top inset by safe area, remaining edges edge-to-edge")]
		public void Validate_ContentView_PerEdge_TopContainerOnly_Landscape()
		{
			ClickContentViewSafeAreaButton();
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

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();
			Assert.That(() => App.WaitForElement("TopEdgeIndicator").GetRect().Y,
				Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance).After(15_000, 500),
				$"ContentView: topLabelRect.Y should equal {insetsLandscape.Top}");

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(39)]
		[Description("Landscape per-edge: B:Container — bottom inset by safe area, remaining edges edge-to-edge")]
		public void Validate_ContentView_PerEdge_BottomContainerOnly_Landscape()
		{
			ClickContentViewSafeAreaButton();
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

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();
			Assert.That(() => App.WaitForElement("TopEdgeIndicator").GetRect().Y,
				Is.EqualTo(0).Within(PixelTolerance).After(15_000, 500),
				$"ContentView: topLabelRect.Y should equal {0}");

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insetsLandscape.Bottom}");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(40)]
		[Description("Rotate to landscape and back to portrait — positions restore correctly")]
		public void Validate_ContentView_Orientation_Roundtrip_PositionsRestore()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			var topLabelPortraitRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			var bottomLabelPortraitRect = App.WaitForElement("BottomEdgeIndicator").GetRect();

			Assert.That(Math.Abs(topLabelPortraitRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: Math.Abs(topLabelPortraitRect.Y) ({Math.Abs(topLabelPortraitRect.Y)}) should equal {insets.Top}");
			Assert.That(Math.Abs(bottomLabelPortraitRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"ContentView: Math.Abs(bottomLabelPortraitRect.Bottom) ({Math.Abs(bottomLabelPortraitRect.Bottom)}) should equal {screenHeight - insets.Bottom}");
			var leftLabelPortraitRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelPortraitRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelPortraitRect.X ({leftLabelPortraitRect.X}) should equal {0}");

			var rightLabelPortraitRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelPortraitRect.X + rightLabelPortraitRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelPortraitRect.X + rightLabelPortraitRect.Width ({rightLabelPortraitRect.X + rightLabelPortraitRect.Width}) should equal {screenWidth}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidthLandscape, screenHeightLandscape) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();
			Assert.That(() => Math.Abs(App.WaitForElement("TopEdgeIndicator").GetRect().Y),
				Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance).After(15_000, 500),
				$"ContentView: topLabelLandscapeRect.Y should equal {insetsLandscape.Top}");

			var leftLabelLandscapeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftLabelLandscapeRect.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"ContentView: Math.Abs(leftLabelLandscapeRect.X) ({Math.Abs(leftLabelLandscapeRect.X)}) should equal {insetsLandscape.Left}");
			var bottomLabelLandscapeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelLandscapeRect.Bottom, Is.EqualTo(screenHeightLandscape - insetsLandscape.Bottom).Within(PixelTolerance),
				$"ContentView: bottomLabelLandscapeRect.Bottom ({bottomLabelLandscapeRect.Bottom}) should equal {screenHeightLandscape - insetsLandscape.Bottom}");


			var rightLabelLandscapeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightLandscapeEdge = rightLabelLandscapeRect.X + rightLabelLandscapeRect.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightLandscapeEdge), Is.EqualTo(screenWidthLandscape - expectedRight).Within(PixelTolerance),
				$"ContentView: Math.Abs(rightLandscapeEdge) ({Math.Abs(rightLandscapeEdge)}) should equal {screenWidthLandscape - expectedRight}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var insetsAfter = GetSafeAreaInsets();
			var (screenWidthAfter, screenHeightAfter) = GetScreenSize();
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(() =>
			{
				topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
				return Math.Abs(topLabelAfterRect.Y);
			}, Is.EqualTo(insetsAfter.Top).Within(PixelTolerance).After(15_000, 500),
				$"ContentView: topLabelAfterRect.Y should equal {insetsAfter.Top}");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeightAfter - insetsAfter.Bottom).Within(PixelTolerance),
				$"ContentView: Math.Abs(bottomLabelAfterRect.Bottom) ({Math.Abs(bottomLabelAfterRect.Bottom)}) should equal {screenHeightAfter - insetsAfter.Bottom}");
			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidthAfter).Within(PixelTolerance),
				$"ContentView: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidthAfter}");


			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelPortraitRect.Y).Within(PixelTolerance),
				$"ContentView: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {topLabelPortraitRect.Y}");

			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelPortraitRect.Bottom).Within(PixelTolerance),
				$"ContentView: bottomLabelAfterRect.Bottom ({bottomLabelAfterRect.Bottom}) should equal {bottomLabelPortraitRect.Bottom}");
		}

		[Test, Order(41)]
		[Description("None: all labels remain edge-to-edge through two landscape and portrait rotation roundtrips")]
		public void Validate_ContentView_Orientation_None_RepeatedRoundtrip_PositionsRestore()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();
			App.SetOrientationPortrait();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));
			Assert.That(() => App.GetOrientation(), Is.EqualTo(OpenQA.Selenium.ScreenOrientation.Portrait).After(15_000, 500),
				"Initial orientation should be Portrait before validating the labels");

			var (screenWidth, screenHeight) = GetScreenSize();
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");
		}

		[Test, Order(42)]
		[Description("All: all labels respect safe-area insets through two landscape and portrait rotation roundtrips")]
		public void Validate_ContentView_Orientation_All_RepeatedRoundtrip_PositionsRestore()
		{
			ClickContentViewSafeAreaButton();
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
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top}");

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom}");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {insets.Left}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - insets.Right).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - insets.Right}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			var expectedRight = GetLandscapeRightInset(insets.Right, insets.CutoutR);

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {insets.Left}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - expectedRight}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			expectedRight = GetLandscapeRightInset(insets.Right, insets.CutoutR);

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {insets.Left}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - expectedRight}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");
		}

		[Test, Order(43)]
		[Description("Container: all labels respect safe-area insets through two landscape and portrait rotation roundtrips")]
		public void Validate_ContentView_Orientation_Container_RepeatedRoundtrip_PositionsRestore()
		{
			ClickContentViewSafeAreaButton();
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
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top}");
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom}");
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			var expectedRight = GetLandscapeRightInset(insets.Right, insets.CutoutR);

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {insets.Left}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - expectedRight}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			expectedRight = GetLandscapeRightInset(insets.Right, insets.CutoutR);

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {insets.Left}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - expectedRight}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");
		}

		[Test, Order(44)]
		[Description("Default: all labels remain edge-to-edge through two landscape and portrait rotation roundtrips")]
		public void Validate_ContentView_Orientation_Default_RepeatedRoundtrip_PositionsRestore()
		{
			ClickContentViewSafeAreaButton();
			App.DismissKeyboard();
			App.SetOrientationPortrait();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));
			Assert.That(() => App.GetOrientation(), Is.EqualTo(OpenQA.Selenium.ScreenOrientation.Portrait).After(15_000, 500),
				"Initial orientation should be Portrait before validating the labels");

			var (screenWidth, screenHeight) = GetScreenSize();

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");
		}

#if TEST_FAILS_ON_IOS //Issue Link: https://github.com/dotnet/maui/issues/42148
		[Test, Order(45)]
		[Description("SoftInput: all labels remain edge-to-edge through two landscape and portrait rotation roundtrips")]
		public void Validate_ContentView_Orientation_SoftInput_RepeatedRoundtrip_PositionsRestore()
		{
			ClickContentViewSafeAreaButton();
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
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: topLabelRect.Y ({topLabelRect.Y}) should equal {0}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"ContentView: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"ContentView: leftLabelRect.X ({leftLabelRect.X}) should equal {0}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"ContentView: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth}");
		}
#endif
	}
}
#endif