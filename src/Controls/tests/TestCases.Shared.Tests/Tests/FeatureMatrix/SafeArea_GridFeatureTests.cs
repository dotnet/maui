#if ANDROID || IOS
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests
{
	[Category(UITestCategories.SafeAreaEdges)]
	public class SafeArea_GridFeatureTests : _GalleryUITest
	{
		public const string SafeAreaFeatureMatrix = "SafeArea Feature Matrix";
		public override string GalleryPageName => SafeAreaFeatureMatrix;
		private const int PixelTolerance = 1;

		public SafeArea_GridFeatureTests(TestDevice device)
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
			var (_, screenHeight) = GetScreenSize();
			var insets = GetSafeAreaInsets();
			return screenHeight - insets.KeyboardHeight;
#endif
		}

		/// <summary>
		/// Navigates to SafeAreaGridPage from the feature matrix main page.
		/// If already on SafeAreaGridPage (button not visible), skips navigation.
		/// </summary>
		public void ClickGridSafeAreaButton()
		{
			const string entryButtonId = "GridSafeAreaButton";
			IUIElement? entryButton = null;
			App.WaitForElement(() => App.FindElement("SafeAreaNoneButton") ?? (entryButton = App.FindElement(entryButtonId)),
				"Timed out waiting for the SafeArea gallery or its Grid page");
			if (entryButton is not null)
				App.Tap(entryButtonId);
		}

		private (int Width, int Height) GetScreenSize()
		{
			var size = ((AppiumApp)App).Driver.Manage().Window.Size;
			return (size.Width, size.Height);
		}

		/// <summary>
		/// Returns the effective right inset to use in landscape orientation.
		/// On Android, the standard safe area <paramref name="right"/> inset is not updated correctly
		/// when rotating to landscape. The display cutout value (<paramref name="cutoutR"/>) is correctly
		/// updated and reflects the actual physical notch/cutout position in landscape,
		/// so it is used instead.
		/// On iOS, the regular <paramref name="right"/> safe area inset is accurate in all orientations.
		/// </summary>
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
		[Description("Grid content extends edge-to-edge behind system bars/notch")]
		public void ValidateSafeAreaEdges_None_Grid()
		{
			ClickGridSafeAreaButton();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: top label Y should be ≈ 0 (edge-to-edge, Grid applies no safe area padding)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"None: top label Y ({topLabelRect.Y}) should be = 0 (edge-to-edge)");


			// Portrait: bottom label bottom edge should be ≈ screenHeight (edge-to-edge, no safe area applied)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None: bottom label Y ({bottomLabelRect.Bottom}) should be ≈ screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"None: left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"None: right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}

		[Test, Order(2)]
		[Description("Grid content inset from all system UI (status bar, nav bar, notch, home indicator)")]
		public void ValidateSafeAreaEdges_All_Grid()
		{
			ClickGridSafeAreaButton();

			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: top label Y should be ≈ insets.Top (safe area)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"All: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenBottom - insets.Bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"All: bottom label Y ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"All: left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"All: right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

		}

		[Test, Order(3)]
		[Description("Grid content avoids system bars/notch but can extend under keyboard area")]
		public void ValidateSafeAreaEdges_Container_Grid()
		{
			ClickGridSafeAreaButton();

			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: top label Y should be ≈ insets.Top (safe area)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Container: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenBottom - insets.Bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Container: bottom label Y ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Container: left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Container: right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

		}

#if TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/42148
		[Test, Order(4)]
		[Description("Grid SoftInput: content flows edge-to-edge under system bars/notch; only bottom avoids keyboard when shown")]
		public void ValidateSafeAreaEdges_SoftInput_Grid()
		{
			ClickGridSafeAreaButton();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: top label Y should be ≈ 0 (edge-to-edge, SoftInput flows under system bars/notch)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"SoftInput: top label Y ({topLabelRect.Y}) should be = 0 (edge-to-edge)");

			// Portrait: bottom label bottom edge should be ≈ screenHeight (edge-to-edge without keyboard)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"SoftInput: bottom label Y ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"SoftInput: left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"SoftInput: right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

		}
#endif

		[Test, Order(5)]
		[Description("Default on Grid behaves as Container — content inset from system UI (status bar, notch, home indicator)")]
		public void ValidateSafeAreaEdges_Default_Grid()
		{
			ClickGridSafeAreaButton();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: top label Y should be ≈ insets.Top (Default on Grid = Container)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Default: top label Y ({topLabelRect.Y}) should be ≈ insets.Top ({insets.Top}) (Default on Grid = Container)");

			// Portrait: bottom label bottom edge should be ≈ screenHeight - insets.Bottom (Default on Grid = Container)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Default: bottom label Bottom ({bottomLabelRect.Bottom}) should be ≈ screenHeight - insets.Bottom ({screenHeight - insets.Bottom}) (Default on Grid = Container)");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Default: left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Default: right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

		}

		// ──────────────────────────────────────────────
		// Per-Edge Configuration (via Options)
		// ──────────────────────────────────────────────

		[Test, Order(6)]
		[Description("Only top avoids status bar/notch. Bottom edge-to-edge.")]
		public void ValidatePerEdge_TopContainerOnly_Grid()
		{
			ClickGridSafeAreaButton();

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

			// Portrait: Container — Border top padding absorbs safe area
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Top (Container): label Y ({topLabelRect.Y}) should be ≈ insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenHeight (edge-to-edge, no safe area applied)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None: bottom label Y ({bottomLabelRect.Bottom}) should be ≈ screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Top (Container): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Top (Container): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

		}

		[Test, Order(7)]
		[Description("Top avoids system bars; bottom avoids only keyboard")]
		public void ValidatePerEdge_BottomSoftInput_TopContainer_Grid()
		{
			ClickGridSafeAreaButton();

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

			// Top: Container — Border top padding absorbs safe area
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Top (Container): label Y ({topLabelRect.Y}) should be ≈ insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenHeight (edge-to-edge, SoftInput without keyboard)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"SoftInput: bottom label Y ({bottomLabelRect.Bottom}) should be ≈ screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Top (Container), Bottom (SoftInput): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Top (Container), Bottom (SoftInput): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

		}

		[Test, Order(8)]
		[Description("Top/bottom respect all insets")]
		public void ValidatePerEdge_TopBottomAll_SidesNone_Grid()
		{
			ClickGridSafeAreaButton();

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

			// Portrait: top label Y should be ≈ insets.Top (safe area)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"All: top label Y ({topLabelRect.Y}) should be = insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenBottom - insets.Bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"All: bottom label Y ({bottomLabelRect.Bottom}) should be = (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Top/Bottom All: left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Top/Bottom All: right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

		}

		[Test, Order(9)]
		[Description("Each edge independently applies its behavior")]
		public void ValidatePerEdge_AllDifferent_Grid()
		{
			ClickGridSafeAreaButton();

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
			// Portrait: top label Y should be ≈ insets.Top (safe area)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Container: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenBottom - insets.Bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"All: bottom label Y ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Top Container, Bottom All: left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Top Container, Bottom All: right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

		}

		// ──────────────────────────────────────────────
		// Keyboard Interaction (SoftInput)
		// ──────────────────────────────────────────────

		[Test, Order(10)]
		[Description("None → All → keyboard open → Container → dismiss → All: positions correct at each step")]
		public void ValidateSafeArea_NoneThenAllKeyboardContainerDismissAll_Grid()
		{
			ClickGridSafeAreaButton();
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
				$"None (step 1): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"None (step 1): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");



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
				$"All (step 2): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"All (step 2): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");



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
				$"All (keyboard open): bottom label Bottom ({bottomLabelRect.Bottom}) should equal keyboardY ({keyboardY})");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"All (keyboard open, step 3): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"All (keyboard open, step 3): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");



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
			App.WaitForNoElement("BottomEdgeIndicator"); // On Android, Appium does not find the bottom label when the keyboard is open
#endif

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Container (keyboard open, step 4): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Container (keyboard open, step 4): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
				$"All (after dismiss, step 6): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"All (after dismiss, step 6): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

		}

		// ──────────────────────────────────────────────
		// Keyboard Position Validation
		// ──────────────────────────────────────────────
		// Validates that the bottom indicator moves up when keyboard is shown with modes that
		// adjust for keyboard (All/SoftInput), and does NOT move with modes that don't (None/Container).

		[Test, Order(11)]
		[Description("With All, bottom indicator moves up when keyboard is shown and restores when dismissed")]
		public void ValidateKeyboard_All_BottomMovesUp_Grid()
		{
			ClickGridSafeAreaButton();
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
						$"Before keyboard: left label X ({leftLabelBeforeRect.X}) should be equal to 0 (edge-to-edge)");

					var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
					Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
						$"Before keyboard: right label edge ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();
			// Bottom should have moved up to the keyboard top
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboardY ({keyboardY})");

			// Top should remain unchanged
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"During keyboard - top label Y ({topLabelDuringRect.Y}) should remain at ({topLabelBeforeRect.Y})");

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard: left label X ({leftLabelDuringRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"During keyboard: right label edge ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");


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
				$"After keyboard: left label X ({leftLabelAfterRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"After keyboard: right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}

#if TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/42148
		[Test, Order(12)]
		[Description("With SoftInput, bottom indicator moves up when keyboard is shown and restores when dismissed")]
		public void ValidateKeyboard_SoftInput_BottomMovesUp_Grid()
		{
			ClickGridSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard (SoftInput: edge-to-edge on all sides without keyboard) ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be = 0 (edge-to-edge)");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

					var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
					Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
						$"Before keyboard (SoftInput): left label X ({leftLabelBeforeRect.X}) should be equal to 0 (edge-to-edge)");

					var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
					Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
						$"Before keyboard (SoftInput): right label edge ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();
			// Bottom should have moved up to the keyboard top
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboardY ({keyboardY})");

			// Top should remain unchanged (edge-to-edge)
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"During keyboard - top label Y ({topLabelDuringRect.Y}) should remain at ({topLabelBeforeRect.Y})");
			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (SoftInput): left label X ({leftLabelDuringRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"During keyboard (SoftInput): right label edge ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");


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
				$"After keyboard (SoftInput): left label X ({leftLabelAfterRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"After keyboard (SoftInput): right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}
#endif

		[Test, Order(13)]
		[Description("With None, bottom indicator does NOT move when keyboard is shown")]
		public void ValidateKeyboard_None_BottomStays_Grid()
		{
			ClickGridSafeAreaButton();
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
						$"Before keyboard (None): left label X ({leftLabelBeforeRect.X}) should be equal to 0 (edge-to-edge)");

					var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
					Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
						$"Before keyboard (None): right label edge ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
			App.WaitForNoElement("BottomEdgeIndicator"); // On Android, Appium does not find the bottom label when the keyboard is open
#endif
			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (None): left label X ({leftLabelDuringRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"During keyboard (None): right label edge ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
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
				$"After keyboard (None): left label X ({leftLabelAfterRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"After keyboard (None): right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}

		[Test, Order(14)]
		[Description("With Container, bottom indicator does NOT move when keyboard is shown")]
		public void ValidateKeyboard_Container_BottomStays_Grid()
		{
			ClickGridSafeAreaButton();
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
						$"Before keyboard (Container): left label X ({leftLabelBeforeRect.X}) should be equal to 0 (edge-to-edge)");

					var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
					Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
						$"Before keyboard (Container): right label edge ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

#if IOS
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
#else
			App.WaitForNoElement("BottomEdgeIndicator"); // On Android, Appium does not find the bottom label when the keyboard is open
#endif
			// Top should remain unchanged
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(PixelTolerance),
				$"During keyboard - top label Y ({topLabelDuringRect.Y}) should remain at ({topLabelBeforeRect.Y})");
			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (Container): left label X ({leftLabelDuringRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"During keyboard (Container): right label edge ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
				$"After keyboard (Container): left label X ({leftLabelAfterRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"After keyboard (Container): right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}

		// ──────────────────────────────────────────────
		// Keyboard + Runtime SafeArea Changes
		// ──────────────────────────────────────────────

#if TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/34847

		[Test, Order(15)]
		[Description("Switch None to All while keyboard is open — bottom indicator moves up")]
		public void ValidateKeyboardRuntime_SwitchNoneToAll_WhileKeyboardOpen_Grid()
		{
			ClickGridSafeAreaButton();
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
				$"Before keyboard (None): left label X ({leftLabelBeforeRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Before keyboard (None): right label edge ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
			App.WaitForNoElement("BottomEdgeIndicator"); // On Android, Appium does not find the bottom label when the keyboard is open
#endif
					var leftLabelDuringNoneRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
					Assert.That(leftLabelDuringNoneRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (None): left label X ({leftLabelDuringNoneRect.X}) should be equal to 0 (edge-to-edge)");

					var rightLabelDuringNoneRect = App.WaitForElement("RightEdgeIndicator").GetRect();
					Assert.That(rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"During keyboard (None): right label edge ({rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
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
				$"During keyboard (All) - bottom label Bottom ({bottomLabelDuringAllRect.Bottom}) should equal keyboardY ({keyboardY})");
					var leftLabelDuringAllRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
					Assert.That(leftLabelDuringAllRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (All): left label X ({leftLabelDuringAllRect.X}) should be equal to 0 (edge-to-edge)");

					var rightLabelDuringAllRect = App.WaitForElement("RightEdgeIndicator").GetRect();
					Assert.That(rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"During keyboard (All): right label edge ({rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
						$"Before keyboard (Container): left label X ({leftLabelAfterRect.X}) should be equal to 0 (edge-to-edge)");

					var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
					Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
						$"Before keyboard (Container): right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}

#if TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/42148
		[Test, Order(16)]
		[Description("Switch None to SoftInput while keyboard is open — bottom indicator moves up")]
		public void ValidateKeyboardRuntime_SwitchNoneToSoftInput_WhileKeyboardOpen_Grid()
		{
			ClickGridSafeAreaButton();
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
				$"Before keyboard (None): left label X ({leftLabelBeforeRect.X}) should be equal to 0 (edge-to-edge)");

					var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Before keyboard (None): right label edge ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
			App.WaitForNoElement("BottomEdgeIndicator"); // On Android, Appium does not find the bottom label when the keyboard is open
#endif
					var leftLabelDuringNoneRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
					Assert.That(leftLabelDuringNoneRect.X, Is.EqualTo(0).Within(PixelTolerance),
						$"During keyboard (None): left label X ({leftLabelDuringNoneRect.X}) should be equal to 0 (edge-to-edge)");

					var rightLabelDuringNoneRect = App.WaitForElement("RightEdgeIndicator").GetRect();
					Assert.That(rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
						$"During keyboard (None): right label edge ({rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
			// ── Switch to SoftInput while keyboard is open ──
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var keyboardY = GetKeyboardY();

			// With SoftInput: top is edge-to-edge (flows under system bars/notch), bottom moves up to keyboard
			var topLabelDuringSoftInputRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringSoftInputRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (SoftInput) - top label Y ({topLabelDuringSoftInputRect.Y}) should be = 0 (edge-to-edge)");

			var bottomLabelDuringSoftInputRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringSoftInputRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard (SoftInput) - bottom label Bottom ({bottomLabelDuringSoftInputRect.Bottom}) should equal keyboardY ({keyboardY})");
					var leftLabelDuringSoftInputRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
					Assert.That(leftLabelDuringSoftInputRect.X, Is.EqualTo(0).Within(PixelTolerance),
						$"During keyboard (SoftInput): left label X ({leftLabelDuringSoftInputRect.X}) should be equal to 0 (edge-to-edge)");

					var rightLabelDuringSoftInputRect = App.WaitForElement("RightEdgeIndicator").GetRect();
					Assert.That(rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
						$"During keyboard (SoftInput): right label edge ({rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// After keyboard (SoftInput): top edge-to-edge (0), bottom at screenHeight (edge-to-edge without keyboard)
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be = 0 (edge-to-edge)");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to screenHeight ({screenHeight})");
					var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
					Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
						$"After keyboard (SoftInput): left label X ({leftLabelAfterRect.X}) should be equal to 0 (edge-to-edge)");

					var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
					Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
						$"After keyboard (SoftInput): right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}
#endif
#endif

		[Test, Order(17)]
		[Description("Switch All to None while keyboard is open — bottom indicator drops back")]
		public void ValidateKeyboardRuntime_SwitchAllToNone_WhileKeyboardOpen_Grid()
		{
			ClickGridSafeAreaButton();
			App.DismissKeyboard();

			// Navigate to Options to reset the ViewModel before the test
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
				$"After keyboard (SoftInput): left label X ({leftLabelBeforeRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"After keyboard (SoftInput): right label edge ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
				$"During keyboard (All) - bottom label Bottom ({bottomLabelDuringAllRect.Bottom}) should equal keyboardY ({keyboardY})");

			var leftLabelDuringAllRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringAllRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (All): left label X ({leftLabelDuringAllRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelDuringAllRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"During keyboard (All): right label edge ({rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
			App.WaitForNoElement("BottomEdgeIndicator"); // On Android, Appium does not find the bottom label when the keyboard is open
#endif

			var leftLabelDuringNoneRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringNoneRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (None): left label X ({leftLabelDuringNoneRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelDuringNoneRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"During keyboard (None): right label edge ({rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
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
				$"After keyboard (None): left label X ({leftLabelAfterRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"After keyboard (None): right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}

#if TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/42148
		[Test, Order(18)]
		[Description("Switch Container to SoftInput while keyboard is open — bottom indicator moves up")]
		public void ValidateKeyboardRuntime_SwitchContainerToSoftInput_WhileKeyboardOpen_Grid()
		{
			ClickGridSafeAreaButton();
			App.DismissKeyboard();

			// Navigate to Options to reset the ViewModel before the test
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
				$"After keyboard (All): left label X ({leftLabelBeforeRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"After keyboard (All): right label edge ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
			App.WaitForNoElement("BottomEdgeIndicator"); // On Android, Appium does not find the bottom label when the keyboard is open
#endif
			var leftLabelDuringContainerRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringContainerRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (Container): left label X ({leftLabelDuringContainerRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelDuringContainerRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringContainerRect.X + rightLabelDuringContainerRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"During keyboard (Container): right label edge ({rightLabelDuringContainerRect.X + rightLabelDuringContainerRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
			// ── Switch to SoftInput while keyboard is open ──
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var keyboardY = GetKeyboardY();

			// With SoftInput: top is edge-to-edge (flows under system bars/notch), bottom moves up to keyboard
			var topLabelDuringSoftInputRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringSoftInputRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (SoftInput) - top label Y ({topLabelDuringSoftInputRect.Y}) should be = 0 (edge-to-edge)");

			var bottomLabelDuringSoftInputRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringSoftInputRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard (SoftInput) - bottom label Bottom ({bottomLabelDuringSoftInputRect.Bottom}) should equal keyboardY ({keyboardY})");
			var leftLabelDuringSoftInputRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringSoftInputRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"After keyboard (Container): left label X ({leftLabelDuringSoftInputRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelDuringSoftInputRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"After keyboard (Container): right label edge ({rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// After keyboard (SoftInput): top edge-to-edge (0), bottom at screenHeight (edge-to-edge without keyboard)
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be = 0 (edge-to-edge)");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to screenHeight ({screenHeight})");
			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard (SoftInput): left label X ({leftLabelAfterRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"During keyboard (SoftInput): right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}

#if TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/34847

		[Test, Order(19)]
		[Description("Keyboard open: cycle through None → All → Container → SoftInput → Default → None and verify positions")]
		public void ValidateKeyboardRuntime_CycleThroughAllModes_WhileKeyboardOpen_Grid()
		{
			ClickGridSafeAreaButton();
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
				$"After keyboard (SoftInput): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"After keyboard (SoftInput): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
			App.WaitForNoElement("BottomEdgeIndicator"); // On Android, Appium does not find the bottom label when the keyboard is open
#endif
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"None (keyboard cycle, keyboard open): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"None (keyboard cycle, keyboard open): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
			// ── Switch to All (keyboard still open) ──
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			keyboardY = GetKeyboardY();
			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"All (keyboard open) - top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"All (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should equal keyboardY ({keyboardY})");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"All (keyboard cycle): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"All (keyboard cycle): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");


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
			App.WaitForNoElement("BottomEdgeIndicator"); // On Android, Appium does not find the bottom label when the keyboard is open
#endif
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Container (keyboard cycle): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Container (keyboard cycle): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			// ── Switch to SoftInput (keyboard still open) ── (SoftInput: top edge-to-edge, bottom moves to keyboard)
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));
			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"SoftInput (keyboard open) - top label Y ({topLabelRect.Y}) should be = 0 (edge-to-edge)");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"SoftInput (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should equal keyboardY ({keyboardY})");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"SoftInput (keyboard cycle): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"SoftInput (keyboard cycle): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");


			// ── Switch to Default (keyboard still open) ── (Default on Grid = Container — inset from system UI, ignores keyboard)
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));
			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Default (keyboard open) - top label Y ({topLabelRect.Y}) should be ≈ insets.Top ({insets.Top}) (Default on Grid = Container)");

#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Default (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should be ≈ screenHeight - insets.Bottom ({screenHeight - insets.Bottom}) (Default on Grid = Container, ignores keyboard)");
#else
			App.WaitForNoElement("BottomEdgeIndicator"); // On Android, Appium does not find the bottom label when the keyboard is open
#endif
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Default (keyboard cycle): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Default (keyboard cycle): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
			App.WaitForNoElement("BottomEdgeIndicator"); // On Android, Appium does not find the bottom label when the keyboard is open
#endif
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"None (keyboard cycle, after return): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"None (keyboard cycle, after return): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"None (keyboard cycle, after dismiss): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None (keyboard cycle, after dismiss): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"None (keyboard cycle, after dismiss): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"None (keyboard cycle, after dismiss): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}
#endif
#endif
		// ──────────────────────────────────────────────
		// Interaction with Grid Properties
		// ──────────────────────────────────────────────

		[Test, Order(20)]
		[Description("Safe area insets and Grid padding are additive")]
		public void ValidateSafeArea_WithPadding_Grid()
		{
			ClickGridSafeAreaButton();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("UniformAll");
			App.Tap("UniformAll");
			App.WaitForElement("PaddingCheckBox");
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
		[Description("Grid background extends edge-to-edge behind system UI")]
		public void ValidateSafeArea_None_WithBackground_Grid()
		{
			ClickGridSafeAreaButton();

			App.WaitForElement("Options");
			App.Tap("Options");
			App.WaitForElement("UniformNone");
			App.Tap("UniformNone");
			App.WaitForElement("BackgroundCheckBox");
			App.Tap("BackgroundCheckBox");
			App.WaitForElement("Apply");
			App.Tap("Apply");

			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			var (screenWidth, screenHeight) = GetScreenSize();
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"None with background: top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None with background: bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"None with background: left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"None with background: right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}

		// ──────────────────────────────────────────────
		// Orientation / Landscape Validation
		// ──────────────────────────────────────────────

		[Test, Order(22)]
		[Description("None: landscape left/right/bottom all edge-to-edge")]
		public void ValidateOrientation_None_Landscape_Grid()
		{
			ClickGridSafeAreaButton();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			// Left: edge-to-edge
			// Caught NUnit assertions remain recorded failures, so poll the constraint instead.
			Assert.That(() => App.WaitForElement("LeftEdgeIndicator").GetRect().X,
				Is.EqualTo(0).Within(PixelTolerance).After(15_000, 500),
				"None: left X should be = 0 (edge-to-edge)");

			var (screenWidth, screenHeight) = GetScreenSize();

			// Right: edge-to-edge
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightLabelRect.X + rightLabelRect.Width;
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"None: right edge ({rightEdge}) should be = screenWidth ({screenWidth})");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Landscape None: top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");

			// Bottom: edge-to-edge
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"None: bottom edge ({bottomLabelRect.Bottom}) should be = screenHeight ({screenHeight})");
			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(23)]
		[Description("All: landscape left/right/bottom inset by safe area")]
		public void ValidateOrientation_All_Landscape_Grid()
		{
			ClickGridSafeAreaButton();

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
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightLabelRect.X + rightLabelRect.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"All: right edge ({rightEdge}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"Landscape All: top label Y ({topLabelRect.Y}) should be equal to insetsLandscape.Top ({insetsLandscape.Top})");

			// Bottom: inset by safe area
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"All: bottom edge ({bottomLabelRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(24)]
		[Description("Container: landscape left/right/bottom inset by safe area")]
		public void ValidateOrientation_Container_Landscape_Grid()
		{
			ClickGridSafeAreaButton();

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
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightLabelRect.X + rightLabelRect.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Container: right edge ({rightEdge}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"Landscape Container: top label Y ({topLabelRect.Y}) should be equal to insetsLandscape.Top ({insetsLandscape.Top})");

			// Bottom: inset by safe area
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Container: bottom edge ({bottomLabelRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

#if TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/42148
		[Test, Order(25)]
		[Description("SoftInput: landscape left/right/bottom all edge-to-edge (flows under system bars/notch)")]
		public void ValidateOrientation_SoftInput_Landscape_Grid()
		{
			ClickGridSafeAreaButton();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();
			// Left: edge-to-edge (SoftInput flows under system bars/notch)
			Assert.That(() => App.WaitForElement("LeftEdgeIndicator").GetRect().X,
				Is.EqualTo(0).Within(PixelTolerance).After(15_000, 500),
				"SoftInput: left X should be = 0 (edge-to-edge)");

			// Right: edge-to-edge
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightLabelRect.X + rightLabelRect.Width;
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"SoftInput: right edge ({rightEdge}) should be = screenWidth ({screenWidth})");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Landscape SoftInput: top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");

			// Bottom: edge-to-edge (SoftInput doesn't avoid bottom without keyboard)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"SoftInput: bottom edge ({bottomLabelRect.Bottom}) should be = screenHeight ({screenHeight})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}
#endif

		[Test, Order(26)]
		[Description("Default: landscape left/right/bottom all inset from system UI (Default on Grid = Container)")]
		public void ValidateOrientation_Default_Landscape_Grid()
		{
			ClickGridSafeAreaButton();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();
			// Left: inset from system UI (Default on Grid = Container)
			Assert.That(() => Math.Abs(App.WaitForElement("LeftEdgeIndicator").GetRect().X),
				Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance).After(15_000, 500),
				$"Default: left X should be ≈ insetsLandscape.Left ({insetsLandscape.Left}) (Default on Grid = Container)");

			// Right: inset from system UI (Android uses display cutout for right inset in landscape)
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightLabelRect.X + rightLabelRect.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Default: right edge ({rightEdge}) should be ≈ screenWidth - expectedRight ({screenWidth - expectedRight}) (Default on Grid = Container)");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"Landscape Default: top label Y ({topLabelRect.Y}) should be equal to insetsLandscape.Top ({insetsLandscape.Top})");

			// Bottom: inset from system UI
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Default: bottom edge ({bottomLabelRect.Bottom}) should be ≈ screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom}) (Default on Grid = Container)");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		// ──────────────────────────────────────────────
		// Landscape Keyboard Position Validation
		// ──────────────────────────────────────────────

#if TEST_FAILS_ON_ANDROID // In landscape mode on Android, the keyboard covers the entire screen, and Appium cannot find elements to validate their positions

		[Test, Order(27)]
		[Description("Landscape All: bottom moves up to keyboard, left/right stay inset")]
		public void ValidateKeyboard_All_Landscape_Grid()
		{
			ClickGridSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();

			// ── Before keyboard ──
			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(() =>
			{
				leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
				return Math.Abs(leftLabelBeforeRect.X);
			}, Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance).After(15_000, 500),
				$"Before keyboard - left X should be = insetsLandscape.Left ({insetsLandscape.Left})");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightLabelBeforeRect.X + rightLabelBeforeRect.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"Landscape All before keyboard: top label Y ({topLabelBeforeRect.Y}) should be equal to insetsLandscape.Top ({insetsLandscape.Top})");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomLabelBeforeRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"Landscape All during keyboard: top label Y ({topLabelDuringRect.Y}) should be equal to insetsLandscape.Top ({insetsLandscape.Top})");

			// Bottom should move up to keyboard top
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard - bottom edge ({bottomLabelDuringRect.Bottom}) should equal keyboardY ({keyboardY})");

			// Left/Right should remain unchanged
			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(leftLabelBeforeRect.X).Within(PixelTolerance),
				$"During keyboard - left X ({leftLabelDuringRect.X}) should remain at ({leftLabelBeforeRect.X})");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightLabelDuringRect.X + rightLabelDuringRect.Width;
			Assert.That(rightDuringEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at ({rightBeforeEdge})");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// All edges should return to original positions
			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(leftLabelBeforeRect.X).Within(PixelTolerance),
				$"After keyboard - left X ({leftLabelAfterRect.X}) should return to original ({leftLabelBeforeRect.X})");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightLabelAfterRect.X + rightLabelAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"Landscape All after keyboard: top label Y ({topLabelAfterRect.Y}) should be equal to insetsLandscape.Top ({insetsLandscape.Top})");
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom edge ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

#if TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/42148
		[Test, Order(28)]
		[Description("Landscape SoftInput: left/right/top edge-to-edge; bottom moves up to keyboard when shown")]
		public void ValidateKeyboard_SoftInput_Landscape_Grid()
		{
			ClickGridSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard (SoftInput: edge-to-edge on all sides without keyboard) ──
			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(() =>
			{
				leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
				return leftLabelBeforeRect.X;
			}, Is.EqualTo(0).Within(PixelTolerance).After(15_000, 500),
				"Before keyboard - left X should be = 0 (edge-to-edge)");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightLabelBeforeRect.X + rightLabelBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth ({screenWidth})");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Landscape SoftInput before keyboard: top label Y ({topLabelBeforeRect.Y}) should be equal to 0 (edge-to-edge)");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomLabelBeforeRect.Bottom}) should be = screenHeight ({screenHeight})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Landscape SoftInput during keyboard: top label Y ({topLabelDuringRect.Y}) should be equal to 0 (edge-to-edge)");

			// Bottom should move up to keyboard top
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard - bottom edge ({bottomLabelDuringRect.Bottom}) should equal keyboardY ({keyboardY})");

			// Left/Right should remain unchanged
			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(leftLabelBeforeRect.X).Within(PixelTolerance),
				$"During keyboard - left X ({leftLabelDuringRect.X}) should remain at ({leftLabelBeforeRect.X})");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightLabelDuringRect.X + rightLabelDuringRect.Width;
			Assert.That(rightDuringEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at ({rightBeforeEdge})");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// All edges should return to original positions
			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(leftLabelBeforeRect.X).Within(PixelTolerance),
				$"After keyboard - left X ({leftLabelAfterRect.X}) should return to original ({leftLabelBeforeRect.X})");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightLabelAfterRect.X + rightLabelAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Landscape SoftInput after keyboard: top label Y ({topLabelAfterRect.Y}) should be equal to 0 (edge-to-edge)");
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom edge ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}
#endif

		[Test, Order(29)]
		[Description("Landscape None: bottom stays at screen edge with keyboard, left/right stay edge-to-edge")]
		public void ValidateKeyboard_None_Landscape_Grid()
		{
			ClickGridSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			// ── Before keyboard ──
			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(() =>
			{
				leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
				return leftLabelBeforeRect.X;
			}, Is.EqualTo(0).Within(PixelTolerance).After(15_000, 500),
				"Before keyboard - left X should be = 0 (edge-to-edge)");

			var (screenWidth, screenHeight) = GetScreenSize();
			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightLabelBeforeRect.X + rightLabelBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth ({screenWidth})");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Landscape None before keyboard: top label Y ({topLabelBeforeRect.Y}) should be equal to 0 (edge-to-edge)");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomLabelBeforeRect.Bottom}) should be = screenHeight ({screenHeight})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Landscape None during keyboard: top label Y ({topLabelDuringRect.Y}) should be equal to 0 (edge-to-edge)");
			// Bottom should NOT move (None ignores keyboard)
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"During keyboard - bottom edge ({bottomLabelDuringRect.Bottom}) should remain at screenHeight ({screenHeight})");

			// Left/Right should remain unchanged
			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"During keyboard - left X ({leftLabelDuringRect.X}) should remain at 0 (edge-to-edge)");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightLabelDuringRect.X + rightLabelDuringRect.Width;
			Assert.That(Math.Abs(rightDuringEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at screenWidth ({screenWidth})");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(leftLabelBeforeRect.X).Within(PixelTolerance),
				$"After keyboard - left X ({leftLabelAfterRect.X}) should return to original ({leftLabelBeforeRect.X})");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightLabelAfterRect.X + rightLabelAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Landscape None after keyboard: top label Y ({topLabelAfterRect.Y}) should be equal to 0 (edge-to-edge)");
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom edge ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(30)]
		[Description("Landscape Container: bottom stays at safe area inset with keyboard, left/right stay inset")]
		public void ValidateKeyboard_Container_Landscape_Grid()
		{
			ClickGridSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaContainerButton");
			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();

			// ── Before keyboard ──
			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(() =>
			{
				leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
				return Math.Abs(leftLabelBeforeRect.X);
			}, Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance).After(15_000, 500),
				$"Before keyboard - left X should be = insetsLandscape.Left ({insetsLandscape.Left})");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightLabelBeforeRect.X + rightLabelBeforeRect.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth - expectedRight).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"Landscape Container before keyboard: top label Y ({topLabelBeforeRect.Y}) should be equal to insetsLandscape.Top ({insetsLandscape.Top})");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomLabelBeforeRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"Landscape Container during keyboard: top label Y ({topLabelDuringRect.Y}) should be equal to insetsLandscape.Top ({insetsLandscape.Top})");
			// Bottom should NOT move (Container ignores keyboard)
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"During keyboard - bottom edge ({bottomLabelDuringRect.Bottom}) should remain at ({bottomLabelBeforeRect.Bottom})");

			// Left/Right should remain unchanged
			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(leftLabelBeforeRect.X).Within(PixelTolerance),
				$"During keyboard - left X ({leftLabelDuringRect.X}) should remain at ({leftLabelBeforeRect.X})");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightLabelDuringRect.X + rightLabelDuringRect.Width;
			Assert.That(rightDuringEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at ({rightBeforeEdge})");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(leftLabelBeforeRect.X).Within(PixelTolerance),
				$"After keyboard - left X ({leftLabelAfterRect.X}) should return to original ({leftLabelBeforeRect.X})");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightLabelAfterRect.X + rightLabelAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge).Within(PixelTolerance),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"Landscape Container after keyboard: top label Y ({topLabelAfterRect.Y}) should be equal to insetsLandscape.Top ({insetsLandscape.Top})");
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom edge ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(31)]
		[Description("Landscape Default: all edges inset from system UI; keyboard does not move bottom (Default on Grid = Container)")]
		public void ValidateKeyboard_Default_Landscape_Grid()
		{
			ClickGridSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();

			// ── Before keyboard (Default on Grid = Container — inset from system UI) ──
			Assert.That(() => Math.Abs(App.WaitForElement("LeftEdgeIndicator").GetRect().X),
				Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance).After(15_000, 500),
				$"Before keyboard - left X should be ≈ insetsLandscape.Left ({insetsLandscape.Left}) (Default on Grid = Container)");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightLabelBeforeRect.X + rightLabelBeforeRect.Width;
			var expectedRightDefault = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth - expectedRightDefault).Within(PixelTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be ≈ screenWidth - expectedRight ({screenWidth - expectedRightDefault}) (Default on Grid = Container)");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"Landscape Default before keyboard: top label Y ({topLabelBeforeRect.Y}) should be equal to insetsLandscape.Top ({insetsLandscape.Top})");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom edge ({bottomLabelBeforeRect.Bottom}) should be ≈ screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom}) (Default on Grid = Container)");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"Landscape Default during keyboard: top label Y ({topLabelDuringRect.Y}) should be equal to insetsLandscape.Top ({insetsLandscape.Top})");
			// Bottom should NOT move (Default = Container ignores keyboard)
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom).Within(PixelTolerance),
				$"During keyboard - bottom edge ({bottomLabelDuringRect.Bottom}) should remain at screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom}) (Container ignores keyboard)");

			// Left/Right should remain unchanged (Container — inset from system UI)
			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftLabelDuringRect.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"During keyboard - left X ({leftLabelDuringRect.X}) should remain at insetsLandscape.Left ({insetsLandscape.Left}) (Default on Grid = Container)");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightLabelDuringRect.X + rightLabelDuringRect.Width;
			Assert.That(Math.Abs(rightDuringEdge), Is.EqualTo(screenWidth - expectedRightDefault).Within(PixelTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at screenWidth - expectedRight ({screenWidth - expectedRightDefault}) (Default on Grid = Container)");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance),
				$"Landscape Default after keyboard: top label Y ({topLabelAfterRect.Y}) should be equal to insetsLandscape.Top ({insetsLandscape.Top})");
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom edge ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");
			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"Landscape Default after keyboard: left label X ({leftLabelAfterRect.X}) should be equal to insetsLandscape.Left ({insetsLandscape.Left})");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - expectedRightDefault).Within(PixelTolerance),
				$"Landscape Default after keyboard: right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidth - expectedRightDefault ({screenWidth - expectedRightDefault})");


			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}
#endif

		// ──────────────────────────────────────────────
		// Default + Keyboard (Portrait)
		// ──────────────────────────────────────────────

		[Test, Order(32)]
		[Description("With Default (Container on Grid), top/bottom are inset from system UI and do NOT move when keyboard is shown")]
		public void ValidateKeyboard_Default_BottomStays_Grid()
		{
			ClickGridSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard (Default on Grid = Container — inset from system UI) ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelBeforeRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be ≈ insets.Top ({insets.Top}) (Default on Grid = Container)");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be ≈ screenHeight - insets.Bottom ({screenHeight - insets.Bottom}) (Default on Grid = Container)");
			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Default before keyboard: left label X ({leftLabelBeforeRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Default before keyboard: right label edge ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

#if IOS
			// Bottom should NOT move (Default = Container on Grid — ignores keyboard)
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should remain at screenHeight - insets.Bottom ({screenHeight - insets.Bottom}) (Container ignores keyboard)");
#else
			App.WaitForNoElement("BottomEdgeIndicator"); // On Android, Appium does not find the bottom label when the keyboard is open
#endif
			// Top should remain unchanged (Container — inset from system UI)
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelDuringRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"During keyboard - top label Y ({topLabelDuringRect.Y}) should remain at insets.Top ({insets.Top}) (Default on Grid = Container)");
			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Default during keyboard: left label X ({leftLabelDuringRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Default during keyboard: right label edge ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
				$"Default after keyboard: left label X ({leftLabelAfterRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Default after keyboard: right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}

		// ──────────────────────────────────────────────
		// Per-Edge + Keyboard (Portrait)
		// ──────────────────────────────────────────────

		[Test, Order(33)]
		[Description("Per-edge B:None + keyboard — bottom stays edge-to-edge when keyboard is shown")]
		public void ValidatePerEdgeKeyboard_BottomNone_BottomStays_Grid()
		{
			ClickGridSafeAreaButton();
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

			var (screenWidth, screenHeight) = GetScreenSize();
			var insets = GetSafeAreaInsets();
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Bottom None before keyboard: top label Y ({topLabelBeforeRect.Y}) should be equal to insets.Top ({insets.Top})");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");
			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Bottom None before keyboard: left label X ({leftLabelBeforeRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Bottom None before keyboard: right label edge ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");


			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Bottom None during keyboard: top label Y ({topLabelDuringRect.Y}) should be equal to insets.Top ({insets.Top})");
#if IOS
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should stay at screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator"); // On Android, Appium does not find the bottom label when the keyboard is open
#endif
			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Bottom None during keyboard: left label X ({leftLabelDuringRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Bottom None during keyboard: right label edge ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Bottom None after keyboard: top label Y ({topLabelAfterRect.Y}) should be equal to insets.Top ({insets.Top})");
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");
			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Bottom None after keyboard: left label X ({leftLabelAfterRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Bottom None after keyboard: right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

		}

		[Test, Order(34)]
		[Description("Per-edge B:Container + keyboard — bottom stays at safe area inset when keyboard is shown")]
		public void ValidatePerEdgeKeyboard_BottomContainer_BottomStays_Grid()
		{
			ClickGridSafeAreaButton();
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
				$"Bottom Container before keyboard: top label Y ({topLabelBeforeRect.Y}) should be equal to insets.Top ({insets.Top})");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Bottom Container before keyboard: left label X ({leftLabelBeforeRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Bottom Container before keyboard: right label edge ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");


			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Bottom Container during keyboard: top label Y ({topLabelDuringRect.Y}) should be equal to insets.Top ({insets.Top})");
#if IOS
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should stay at (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
#else
			App.WaitForNoElement("BottomEdgeIndicator"); // On Android, Appium does not find the bottom label when the keyboard is open
#endif
			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Bottom Container during keyboard: left label X ({leftLabelDuringRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Bottom Container during keyboard: right label edge ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Bottom Container after keyboard: top label Y ({topLabelAfterRect.Y}) should be equal to insets.Top ({insets.Top})");
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");
			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Bottom Container after keyboard: left label X ({leftLabelAfterRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Bottom Container after keyboard: right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

		}

		[Test, Order(35)]
		[Description("Per-edge B:SoftInput + keyboard — bottom moves up to keyboard Y")]
		public void ValidatePerEdgeKeyboard_BottomSoftInput_BottomMovesUp_Grid()
		{
			ClickGridSafeAreaButton();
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

			var (screenWidth, screenHeight) = GetScreenSize();
			var insets = GetSafeAreaInsets();
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Bottom SoftInput before keyboard: top label Y ({topLabelBeforeRect.Y}) should be equal to insets.Top ({insets.Top})");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");
			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Bottom SoftInput before keyboard: left label X ({leftLabelBeforeRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Bottom SoftInput before keyboard: right label edge ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");


			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Bottom SoftInput during keyboard: top label Y ({topLabelDuringRect.Y}) should be equal to insets.Top ({insets.Top})");
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboardY ({keyboardY})");
			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Bottom SoftInput during keyboard: left label X ({leftLabelDuringRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Bottom SoftInput during keyboard: right label edge ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");


			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Bottom SoftInput after keyboard: top label Y ({topLabelAfterRect.Y}) should be equal to insets.Top ({insets.Top})");
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");
			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Bottom SoftInput after keyboard: left label X ({leftLabelAfterRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Bottom SoftInput after keyboard: right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

		}

		[Test, Order(36)]
		[Description("Per-edge B:All + keyboard — bottom moves up to keyboard Y")]
		public void ValidatePerEdgeKeyboard_BottomAll_BottomMovesUp_Grid()
		{
			ClickGridSafeAreaButton();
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
				$"Bottom All before keyboard: top label Y ({topLabelBeforeRect.Y}) should be equal to insets.Top ({insets.Top})");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Bottom All before keyboard: left label X ({leftLabelBeforeRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Bottom All before keyboard: right label edge ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");


			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Bottom All during keyboard: top label Y ({topLabelDuringRect.Y}) should be equal to insets.Top ({insets.Top})");
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY).Within(PixelTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboardY ({keyboardY})");
			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Bottom All during keyboard: left label X ({leftLabelDuringRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Bottom All during keyboard: right label edge ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");


			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Bottom All after keyboard: top label Y ({topLabelAfterRect.Y}) should be equal to insets.Top ({insets.Top})");
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(PixelTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");
			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Bottom All after keyboard: left label X ({leftLabelAfterRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Bottom All after keyboard: right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

		}

		// ──────────────────────────────────────────────
		// Left/Right Per-Edge in Landscape
		// ──────────────────────────────────────────────

		[Test, Order(37)]
		[Description("Landscape per-edge: L:Container, R:None — left inset by safe area, right edge-to-edge")]
		public void ValidatePerEdge_LeftContainerRightNone_Landscape_Grid()
		{
			ClickGridSafeAreaButton();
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
			Assert.That(() => App.WaitForElement("TopEdgeIndicator").GetRect().Y,
				Is.EqualTo(0).Within(PixelTolerance).After(15_000, 500),
				"Landscape Left Container, Right None: top label Y should be equal to 0 (edge-to-edge)");
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Landscape Left Container, Right None: bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");

			// Left: inset by safe area (Container)
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftLabelRect.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"Left (Container): X ({leftLabelRect.X}) should be = insetsLandscape.Left ({insetsLandscape.Left})");

			// Right: edge-to-edge (None)
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightLabelRect.X + rightLabelRect.Width;
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Right (None): right edge ({rightEdge}) should be = screenWidth ({screenWidth})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(38)]
		[Description("Landscape per-edge: T:Container — top inset by safe area, remaining edges edge-to-edge")]
		public void ValidatePerEdge_TopContainerOnly_Landscape_Grid()
		{
			ClickGridSafeAreaButton();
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
				$"Top (Container): Y should be = insetsLandscape.Top ({insetsLandscape.Top})");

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
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(39)]
		[Description("Landscape per-edge: B:Container — bottom inset by safe area, remaining edges edge-to-edge")]
		public void ValidatePerEdge_BottomContainerOnly_Landscape_Grid()
		{
			ClickGridSafeAreaButton();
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
				"Top (None): Y should be edge-to-edge");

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
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		// ──────────────────────────────────────────────
		// Orientation Roundtrip
		// ──────────────────────────────────────────────

		[Test, Order(40)]
		[Description("Rotate to landscape and back to portrait — positions restore correctly")]
		public void ValidateOrientation_Roundtrip_PositionsRestore_Grid()
		{
			ClickGridSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Record portrait positions ──
			var topLabelPortraitRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			var bottomLabelPortraitRect = App.WaitForElement("BottomEdgeIndicator").GetRect();

			Assert.That(Math.Abs(topLabelPortraitRect.Y), Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Portrait: top label Y ({topLabelPortraitRect.Y}) should be equal to insets.Top ({insets.Top})");
			Assert.That(Math.Abs(bottomLabelPortraitRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Portrait: bottom label Bottom ({bottomLabelPortraitRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
			var leftLabelPortraitRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelPortraitRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Portrait All after roundtrip: left label X ({leftLabelPortraitRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelPortraitRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelPortraitRect.X + rightLabelPortraitRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Portrait All after roundtrip: right label edge ({rightLabelPortraitRect.X + rightLabelPortraitRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			// ── Rotate to landscape ──
			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidthLandscape, screenHeightLandscape) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();
			Assert.That(() => Math.Abs(App.WaitForElement("TopEdgeIndicator").GetRect().Y),
				Is.EqualTo(insetsLandscape.Top).Within(PixelTolerance).After(15_000, 500),
				$"Landscape: top label Y should be equal to insetsLandscape.Top ({insetsLandscape.Top})");

			var leftLabelLandscapeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftLabelLandscapeRect.X), Is.EqualTo(insetsLandscape.Left).Within(PixelTolerance),
				$"Landscape: left X ({leftLabelLandscapeRect.X}) should be equal to insetsLandscape.Left ({insetsLandscape.Left})");
			var bottomLabelLandscapeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelLandscapeRect.Bottom, Is.EqualTo(screenHeightLandscape - insetsLandscape.Bottom).Within(PixelTolerance),
				$"Landscape All roundtrip: bottom label Bottom ({bottomLabelLandscapeRect.Bottom}) should be equal to screenHeightLandscape - insetsLandscape.Bottom ({screenHeightLandscape - insetsLandscape.Bottom})");


			var rightLabelLandscapeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightLandscapeEdge = rightLabelLandscapeRect.X + rightLabelLandscapeRect.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightLandscapeEdge), Is.EqualTo(screenWidthLandscape - expectedRight).Within(PixelTolerance),
				$"Landscape: right edge ({rightLandscapeEdge}) should be equal to screenWidth - expectedRight - 0 ({screenWidthLandscape - expectedRight - 0})");

			// ── Rotate back to portrait ──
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
				$"After roundtrip: top label Y should be equal to insets.Top + 0 ({insetsAfter.Top + 0})");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeightAfter - insetsAfter.Bottom).Within(PixelTolerance),
				$"After roundtrip: bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeightAfter - insetsAfter.Bottom - 0})");
			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Portrait All after roundtrip: left label X ({leftLabelAfterRect.X}) should be equal to 0 (edge-to-edge)");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidthAfter).Within(PixelTolerance),
				$"Portrait All after roundtrip: right label edge ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should be equal to screenWidthAfter ({screenWidthAfter}) (edge-to-edge)");


			// Verify positions match the original portrait positions
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelPortraitRect.Y).Within(PixelTolerance),
				$"After roundtrip: top label Y ({topLabelAfterRect.Y}) should match original portrait ({topLabelPortraitRect.Y})");

			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelPortraitRect.Bottom).Within(PixelTolerance),
				$"After roundtrip: bottom label Bottom ({bottomLabelAfterRect.Bottom}) should match original portrait ({bottomLabelPortraitRect.Bottom})");
		}

		[Test, Order(41)]
		[Description("None: all labels remain edge-to-edge through two landscape and portrait rotation roundtrips")]
		public void ValidateOrientation_None_RepeatedRoundtrip_PositionsRestore_Grid()
		{
			ClickGridSafeAreaButton();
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
				$"First Landscape (None): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"First Landscape (None): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"First Landscape (None): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"First Landscape (None): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"First Portrait return (None): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"First Portrait return (None): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"First Portrait return (None): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"First Portrait return (None): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Second Landscape (None): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");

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
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Final Portrait (None): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Final Portrait (None): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Final Portrait (None): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Final Portrait (None): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}

		[Test, Order(42)]
		[Description("All: all labels respect safe-area insets through two landscape and portrait rotation roundtrips")]
		public void ValidateOrientation_All_RepeatedRoundtrip_PositionsRestore_Grid()
		{
			ClickGridSafeAreaButton();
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

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Initial Portrait (All): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight - insets.Bottom ({screenHeight - insets.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left).Within(PixelTolerance),
				$"Initial Portrait (All): left label X ({leftLabelRect.X}) should be equal to insets.Left ({insets.Left})");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - insets.Right).Within(PixelTolerance),
				$"Initial Portrait (All): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth - insets.Right ({screenWidth - insets.Right})");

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
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"First Portrait return (All): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"First Portrait return (All): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"First Portrait return (All): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"First Portrait return (All): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Final Portrait (All): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Final Portrait (All): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Final Portrait (All): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Final Portrait (All): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}

		[Test, Order(43)]
		[Description("Container: all labels respect safe-area insets through two landscape and portrait rotation roundtrips")]
		public void ValidateOrientation_Container_RepeatedRoundtrip_PositionsRestore_Grid()
		{
			ClickGridSafeAreaButton();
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
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Initial Portrait (Container): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Initial Portrait (Container): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Initial Portrait (Container): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"First Portrait return (Container): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"First Portrait return (Container): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"First Portrait return (Container): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"First Portrait return (Container): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Final Portrait (Container): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Final Portrait (Container): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Final Portrait (Container): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Final Portrait (Container): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}

		[Test, Order(44)]
		[Description("Default: all labels respect safe-area insets through two landscape and portrait rotation roundtrips")]
		public void ValidateOrientation_Default_RepeatedRoundtrip_PositionsRestore_Grid()
		{
			ClickGridSafeAreaButton();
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
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Initial Portrait (Default): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Initial Portrait (Default): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Initial Portrait (Default): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"First Portrait return (Default): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"First Portrait return (Default): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"First Portrait return (Default): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"First Portrait return (Default): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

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
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top).Within(PixelTolerance),
				$"Final Portrait (Default): top label Y ({topLabelRect.Y}) should be equal to {insets.Top}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom).Within(PixelTolerance),
				$"Final Portrait (Default): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to {screenHeight - insets.Bottom}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Final Portrait (Default): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Final Portrait (Default): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}

#if TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/42148
		[Test, Order(45)]
		[Description("SoftInput: all labels remain edge-to-edge through two landscape and portrait rotation roundtrips")]
		public void ValidateOrientation_SoftInput_RepeatedRoundtrip_PositionsRestore_Grid()
		{
			ClickGridSafeAreaButton();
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
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Initial Portrait (SoftInput): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Initial Portrait (SoftInput): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Initial Portrait (SoftInput): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"First Landscape (SoftInput): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");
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
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"First Portrait return (SoftInput): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"First Portrait return (SoftInput): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"First Portrait return (SoftInput): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"First Portrait return (SoftInput): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Second Landscape (SoftInput): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");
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
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0).Within(PixelTolerance),
				$"Final Portrait (SoftInput): top label Y ({topLabelRect.Y}) should be equal to 0 (edge-to-edge)");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight).Within(PixelTolerance),
				$"Final Portrait (SoftInput): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight}) (edge-to-edge)");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0).Within(PixelTolerance),
				$"Final Portrait (SoftInput): left label X ({leftLabelRect.X}) should be equal to 0 (edge-to-edge)");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth).Within(PixelTolerance),
				$"Final Portrait (SoftInput): right label edge ({rightLabelRect.X + rightLabelRect.Width}) should be equal to screenWidth ({screenWidth}) (edge-to-edge)");
		}
#endif
	}
}
#endif
