#if ANDROID || IOS
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests
{
	[Category(UITestCategories.SafeAreaEdges)]
	public class SafeArea_BorderFeatureTests : _GalleryUITest
	{
		public const string SafeAreaFeatureMatrix = "SafeArea Feature Matrix";
		public override string GalleryPageName => SafeAreaFeatureMatrix;

		public SafeArea_BorderFeatureTests(TestDevice device)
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
		/// Navigates to SafeAreaBorderPage from the feature matrix main page.
		/// If already on SafeAreaBorderPage (button not visible), skips navigation.
		/// </summary>
		public void ClickBorderSafeAreaButton()
		{
			const string entryButtonId = "BorderSafeAreaButton";
			IUIElement? entryButton = null;
			App.WaitForElement(() => App.FindElement("SafeAreaNoneButton") ?? (entryButton = App.FindElement(entryButtonId)),
				"Timed out waiting for the SafeArea gallery or its Border page");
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

		private const int _positionTolerance = 1;

		// The Border in SafeAreaBorderPage.xaml has StrokeThickness="2" (dp/points).
		// Stroke is laid out *inside* the Border, so its content is inset by this on every edge.
		private const double _borderStrokeThickness = 2;

		/// <summary>
		/// Returns the Android display density (px per dp). Android only.
		/// e.g. 420 dpi → 2.625.
		/// </summary>
#if ANDROID
		private double GetDensity()
		{
			// mobile: getDisplayDensity returns DPI as a number (e.g. 420)
			var dpi = Convert.ToDouble(
				((AppiumApp)App).Driver.ExecuteScript("mobile: getDisplayDensity"));
			return dpi / 160.0;
		}
#endif

		/// <summary>
		/// Border stroke inset in the units Appium reports.
		/// Android: GetRect() returns pixels → convert dp × density (cached per test instance).
		/// iOS:     GetRect() returns points → stroke is already in points (1:1).
		/// </summary>
		private int? _borderStrokePxCache;
		private int BorderStrokePx => _borderStrokePxCache ??=
#if ANDROID
			(int)Math.Ceiling(_borderStrokeThickness * GetDensity());
#else
			(int)_borderStrokeThickness;
#endif

		// ──────────────────────────────────────────────
		// Uniform SafeAreaRegions via Buttons
		// ──────────────────────────────────────────────

		[Test, Order(1)]
		[Description("Border content extends edge-to-edge behind system bars/notch")]
		public void ValidateSafeAreaEdges_None_Border()
		{
			ClickBorderSafeAreaButton();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			// Portrait: top label Y should be ≈ 0 (edge-to-edge, Border applies no safe area padding)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"None: top label Y ({topLabelRect.Y}) should be = 0 (edge-to-edge), safe area top inset is ignored");

			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: bottom label bottom edge should be ≈ screenHeight (edge-to-edge, no safe area applied)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"None: bottom label Y ({bottomLabelRect.Bottom}) should be ≈ screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		[Test, Order(2)]
		[Description("Border content inset from all system UI (status bar, nav bar, notch, home indicator)")]
		public void ValidateSafeAreaEdges_All_Border()
		{
			ClickBorderSafeAreaButton();

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: top label Y should be ≈ insets.Top (Border padding absorbs safe area top)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"All: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenBottom - insets.Bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"All: bottom label Y ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		[Test, Order(3)]
		[Description("Border content avoids system bars/notch but can extend under keyboard area")]
		public void ValidateSafeAreaEdges_Container_Border()
		{
			ClickBorderSafeAreaButton();

			App.WaitForElement("SafeAreaContainerButton");
			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: top label Y should be ≈ insets.Top (Border padding absorbs safe area top)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Container: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenBottom - insets.Bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Container: bottom label Y ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		[Test, Order(4)]
		[Description("Border SoftInput: all edges are edge-to-edge without keyboard, allowing for the Border stroke")]
		public void ValidateSafeAreaEdges_SoftInput_Border()
		{
			ClickBorderSafeAreaButton();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: SoftInput ignores system bars and notches
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"SoftInput: top label Y ({topLabelRect.Y}) should be equal to {BorderStrokePx} (edge-to-edge inside the Border stroke)");

			// Portrait: bottom label bottom edge should be ≈ screenHeight (edge-to-edge, no safe area applied)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"SoftInput: bottom label Y ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/34872
		[Test, Order(5)]
		[Description("Default on Border behaves as None — content extends edge-to-edge")]
		public void ValidateSafeAreaEdges_Default_Border()
		{
			ClickBorderSafeAreaButton();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			var (screenWidth, screenHeight) = GetScreenSize();

			// Portrait: top label Y should be 0 (edge-to-edge, Default on Border = None)
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Default: top label Y ({topLabelRect.Y}) should be = 0 (edge-to-edge, Default on Border = None)");

			// Portrait: bottom label bottom edge should be ≈ screenHeight (edge-to-edge)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Default: bottom label Y ({bottomLabelRect.Bottom}) should be ≈ screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}
#endif

		// ──────────────────────────────────────────────
		// Per-Edge Configuration (via Options)
		// ──────────────────────────────────────────────

		[Test, Order(6)]
		[Description("Only top avoids status bar/notch. Bottom edge-to-edge.")]
		public void ValidatePerEdge_TopContainerOnly_Border()
		{
			ClickBorderSafeAreaButton();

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
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Top (Container): label Y ({topLabelRect.Y}) should be ≈ insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenHeight (edge-to-edge, no safe area applied)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"None: bottom label Y ({bottomLabelRect.Bottom}) should be ≈ screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		[Test, Order(7)]
		[Description("Top avoids system bars; bottom avoids only keyboard")]
		public void ValidatePerEdge_BottomSoftInput_TopContainer_Border()
		{
			ClickBorderSafeAreaButton();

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
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Top (Container): label Y ({topLabelRect.Y}) should be ≈ insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenHeight (edge-to-edge, SoftInput without keyboard)
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"SoftInput: bottom label Y ({bottomLabelRect.Bottom}) should be ≈ screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		[Test, Order(8)]
		[Description("Top/bottom respect all insets")]
		public void ValidatePerEdge_TopBottomAll_SidesNone_Border()
		{
			ClickBorderSafeAreaButton();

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
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"All: top label Y ({topLabelRect.Y}) should be = insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenBottom - insets.Bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"All: bottom label Y ({bottomLabelRect.Bottom}) should be = (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		[Test, Order(9)]
		[Description("Each edge independently applies its behavior")]
		public void ValidatePerEdge_AllDifferent_Border()
		{
			ClickBorderSafeAreaButton();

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
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Container: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			// Portrait: bottom label bottom edge should be ≈ screenBottom - insets.Bottom
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"All: bottom label Y ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		// ──────────────────────────────────────────────
		// Keyboard Interaction (SoftInput)
		// ──────────────────────────────────────────────

		[Test, Order(10)]
		[Description("None → All → keyboard open → Container → dismiss → All: positions correct at each step")]
		public void ValidateSafeArea_NoneThenAllKeyboardContainerDismissAll_Border()
		{
			ClickBorderSafeAreaButton();
			App.DismissKeyboard();

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Step 1: Click None and verify ──
			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"None: top label Y ({topLabelRect.Y}) should be 0 (edge-to-edge)");

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"None: bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Step 2: Click All and verify ──
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"All: top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"All: bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Step 3: Open keyboard and verify (All adjusts for keyboard) ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"All (keyboard open): top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(keyboardY - BorderStrokePx).Within(_positionTolerance),
				$"All (keyboard open): bottom label Bottom ({bottomLabelRect.Bottom}) should equal keyboard Y ({keyboardY})");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Step 4: Switch to Container while keyboard is open ──
			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Container (keyboard open): top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Container (keyboard open): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");
			// ── Step 5: Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// ── Step 6: Click All and verify ──
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"All (after dismiss): top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"All (after dismiss): bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		// ──────────────────────────────────────────────
		// Keyboard Position Validation
		// ──────────────────────────────────────────────
		// Validates that the bottom indicator moves up when keyboard is shown with modes that
		// adjust for keyboard (All/SoftInput), and does NOT move with modes that don't (None/Container).

		[Test, Order(11)]
		[Description("With All, bottom indicator moves up when keyboard is shown and restores when dismissed")]
		public void ValidateKeyboard_All_BottomMovesUp_Border()
		{
			ClickBorderSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelBeforeRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be equal to insets.Top ({insets.Top})");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			// Bottom should have moved up to the keyboard top
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			// Top should remain unchanged
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(_positionTolerance),
				$"During keyboard - top label Y ({topLabelDuringRect.Y}) should remain at ({topLabelBeforeRect.Y})");

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// Top should return to its original position
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(_positionTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should return to original ({topLabelBeforeRect.Y})");

			// Bottom should return to its original position
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(_positionTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		[Test, Order(12)]
		[Description("With SoftInput, bottom indicator moves up when keyboard is shown and restores when dismissed")]
		public void ValidateKeyboard_SoftInput_BottomMovesUp_Border()
		{
			ClickBorderSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelBeforeRect.Y), Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be equal to {BorderStrokePx} (edge-to-edge inside the Border stroke)");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			// Bottom should have moved up to the keyboard top
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			// Top should remain unchanged
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(_positionTolerance),
				$"During keyboard - top label Y ({topLabelDuringRect.Y}) should remain at ({topLabelBeforeRect.Y})");

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// Top should return to its original position
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(_positionTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should return to original ({topLabelBeforeRect.Y})");

			// Bottom should return to its original position
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(_positionTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		[Test, Order(13)]
		[Description("With None, bottom indicator does NOT move when keyboard is shown")]
		public void ValidateKeyboard_None_BottomStays_Border()
		{
			ClickBorderSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be 0 (edge-to-edge)");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - top label Y ({topLabelDuringRect.Y}) should be 0 (edge-to-edge)");

#if IOS
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth - BorderStrokePx}");
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(_positionTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should return to original ({topLabelBeforeRect.Y})");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(_positionTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		[Test, Order(14)]
		[Description("With Container, bottom indicator does NOT move when keyboard is shown")]
		public void ValidateKeyboard_Container_BottomStays_Border()
		{
			ClickBorderSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaContainerButton");
			App.Tap("SafeAreaContainerButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelBeforeRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be equal to insets.Top ({insets.Top})");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth - BorderStrokePx}");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

#if IOS
			// Bottom should not have moved up to the keyboard top
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			// Top should remain unchanged
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(_positionTolerance),
				$"During keyboard - top label Y ({topLabelDuringRect.Y}) should remain at ({topLabelBeforeRect.Y})");

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// Top should return to its original position
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(_positionTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should return to original ({topLabelBeforeRect.Y})");

			// Bottom should return to its original position
			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(_positionTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		// ──────────────────────────────────────────────
		// Keyboard + Runtime SafeArea Changes
		// ──────────────────────────────────────────────

#if TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/34847

		[Test, Order(15)]
		[Description("Switch None to All while keyboard is open — bottom indicator moves up")]
		public void ValidateKeyboardRuntime_SwitchNoneToAll_WhileKeyboardOpen_Border()
		{
			ClickBorderSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard (None) ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be 0 (edge-to-edge)");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Show keyboard (None) ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			// With None, bottom should NOT move
			var topLabelDuringNoneRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringNoneRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"During keyboard (None) - top label Y ({topLabelDuringNoneRect.Y}) should be 0 (edge-to-edge)");

#if IOS
			var bottomLabelDuringNoneRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringNoneRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard (None) - bottom label Bottom ({bottomLabelDuringNoneRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			var leftLabelDuringNoneRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringNoneRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringNoneRect.X ({leftLabelDuringNoneRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringNoneRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width ({rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width}) should equal {screenWidth - BorderStrokePx}");
			// ── Switch to All while keyboard is open ──
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var keyboardY = GetKeyboardY();

			// With All, bottom should move up to keyboard top
			var topLabelDuringAllRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelDuringAllRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"During keyboard (All) - top label Y ({topLabelDuringAllRect.Y}) should be equal to insets.Top ({insets.Top})");

			var bottomLabelDuringAllRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringAllRect.Bottom, Is.EqualTo(keyboardY - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard (All) - bottom label Bottom ({bottomLabelDuringAllRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftLabelDuringAllRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringAllRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringAllRect.X ({leftLabelDuringAllRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringAllRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width ({rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// After keyboard (All): top at insets.Top, bottom at (screenHeight - insets.Bottom)
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelAfterRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be equal to insets.Top ({insets.Top})");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		[Test, Order(16)]
		[Description("Switch None to SoftInput while keyboard is open — bottom indicator moves up")]
		public void ValidateKeyboardRuntime_SwitchNoneToSoftInput_WhileKeyboardOpen_Border()
		{
			ClickBorderSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard (None) ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be 0 (edge-to-edge)");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Show keyboard (None) ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			// With None, bottom should NOT move
			var topLabelDuringNoneRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringNoneRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"During keyboard (None) - top label Y ({topLabelDuringNoneRect.Y}) should be 0 (edge-to-edge)");

#if IOS
			var bottomLabelDuringNoneRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringNoneRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard (None) - bottom label Bottom ({bottomLabelDuringNoneRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			var leftLabelDuringNoneRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringNoneRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringNoneRect.X ({leftLabelDuringNoneRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringNoneRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width ({rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width}) should equal {screenWidth - BorderStrokePx}");
			// ── Switch to SoftInput while keyboard is open ──
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var keyboardY = GetKeyboardY();

			// With SoftInput, bottom should move up to keyboard top
			var topLabelDuringSoftInputRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelDuringSoftInputRect.Y), Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"During keyboard (SoftInput) - top label Y ({topLabelDuringSoftInputRect.Y}) should be equal to {BorderStrokePx} (edge-to-edge inside the Border stroke)");

			var bottomLabelDuringSoftInputRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringSoftInputRect.Bottom, Is.EqualTo(keyboardY - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard (SoftInput) - bottom label Bottom ({bottomLabelDuringSoftInputRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftLabelDuringSoftInputRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringSoftInputRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringSoftInputRect.X ({leftLabelDuringSoftInputRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringSoftInputRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width ({rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// After keyboard (SoftInput): top is edge-to-edge, bottom at screenHeight (edge-to-edge without keyboard)
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelAfterRect.Y), Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be equal to {BorderStrokePx} (edge-to-edge inside the Border stroke)");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}
#endif

		[Test, Order(17)]
		[Description("Switch All to None while keyboard is open — bottom indicator drops back")]
		public void ValidateKeyboardRuntime_SwitchAllToNone_WhileKeyboardOpen_Border()
		{
			ClickBorderSafeAreaButton();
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
			Assert.That(Math.Abs(topLabelBeforeRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be equal to insets.Top ({insets.Top})");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Show keyboard (All) ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			// With All, bottom should move up to keyboard top
			var topLabelDuringAllRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringAllRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(_positionTolerance),
				$"During keyboard (All) - top label Y ({topLabelDuringAllRect.Y}) should remain at ({topLabelBeforeRect.Y})");

			var bottomLabelDuringAllRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringAllRect.Bottom, Is.EqualTo(keyboardY - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard (All) - bottom label Bottom ({bottomLabelDuringAllRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftLabelDuringAllRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringAllRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringAllRect.X ({leftLabelDuringAllRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringAllRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width ({rightLabelDuringAllRect.X + rightLabelDuringAllRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Switch to None while keyboard is open ──
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			// With None, top goes edge-to-edge; bottom does NOT adjust for keyboard
			var topLabelDuringNoneRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringNoneRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"During keyboard (None) - top label Y ({topLabelDuringNoneRect.Y}) should be 0 (edge-to-edge)");

#if IOS
			var bottomLabelDuringNoneRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringNoneRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard (None) - bottom label Bottom ({bottomLabelDuringNoneRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			var leftLabelDuringNoneRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringNoneRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringNoneRect.X ({leftLabelDuringNoneRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringNoneRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width ({rightLabelDuringNoneRect.X + rightLabelDuringNoneRect.Width}) should equal {screenWidth - BorderStrokePx}");
			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// After keyboard (None): top at 0, bottom at screenHeight
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be 0 (edge-to-edge)");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

#if TEST_FAILS_ON_IOS //Issue Link: https://github.com/dotnet/maui/issues/42148
		[Test, Order(18)]
		[Description("Switch Container to SoftInput while keyboard is open — bottom indicator moves up")]
		public void ValidateKeyboardRuntime_SwitchContainerToSoftInput_WhileKeyboardOpen_Border()
		{
			ClickBorderSafeAreaButton();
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
			Assert.That(Math.Abs(topLabelBeforeRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be equal to insets.Top ({insets.Top})");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Show keyboard (Container) ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			// With Container, bottom should NOT move
			var topLabelDuringContainerRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringContainerRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(_positionTolerance),
				$"During keyboard (Container) - top label Y ({topLabelDuringContainerRect.Y}) should remain at ({topLabelBeforeRect.Y})");

#if IOS
			var bottomLabelDuringContainerRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringContainerRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard (Container) - bottom label Bottom ({bottomLabelDuringContainerRect.Bottom}) should equal (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			var leftLabelDuringContainerRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringContainerRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringContainerRect.X ({leftLabelDuringContainerRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringContainerRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringContainerRect.X + rightLabelDuringContainerRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringContainerRect.X + rightLabelDuringContainerRect.Width ({rightLabelDuringContainerRect.X + rightLabelDuringContainerRect.Width}) should equal {screenWidth - BorderStrokePx}");
			// ── Switch to SoftInput while keyboard is open ──
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			var keyboardY = GetKeyboardY();

			// With SoftInput, bottom should move up to keyboard top
			var topLabelDuringSoftInputRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelDuringSoftInputRect.Y), Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"During keyboard (SoftInput) - top label Y ({topLabelDuringSoftInputRect.Y}) should be equal to {BorderStrokePx} (edge-to-edge inside the Border stroke)");

			var bottomLabelDuringSoftInputRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringSoftInputRect.Bottom, Is.EqualTo(keyboardY - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard (SoftInput) - bottom label Bottom ({bottomLabelDuringSoftInputRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftLabelDuringSoftInputRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringSoftInputRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringSoftInputRect.X ({leftLabelDuringSoftInputRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringSoftInputRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width ({rightLabelDuringSoftInputRect.X + rightLabelDuringSoftInputRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// After keyboard (SoftInput): top is edge-to-edge, bottom at screenHeight (edge-to-edge without keyboard)
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelAfterRect.Y), Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should be equal to {BorderStrokePx} (edge-to-edge inside the Border stroke)");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}
#endif

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/34847

		[Test, Order(19)]
		[Description("Keyboard open: cycle through None → All → Container → SoftInput → Default → None and verify positions")]
		public void ValidateKeyboardRuntime_CycleThroughAllModes_WhileKeyboardOpen_Border()
		{
			ClickBorderSafeAreaButton();
			App.DismissKeyboard();

			// ── Start with None ──
			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Verify None positions before keyboard ──
			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"None (before keyboard) - top label Y ({topLabelRect.Y}) should be 0 (edge-to-edge)");

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"None (before keyboard) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Open keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var keyboardY = GetKeyboardY();

			// ── Verify None with keyboard (no adjustment) ──
			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"None (keyboard open) - top label Y ({topLabelRect.Y}) should be 0 (edge-to-edge)");

#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"None (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");
			// ── Switch to All (keyboard still open) ──
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			keyboardY = GetKeyboardY();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"All (keyboard open) - top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(keyboardY - BorderStrokePx).Within(_positionTolerance),
				$"All (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should equal keyboard Y ({keyboardY})");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Switch to Container (keyboard still open) ──
			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Container (keyboard open) - top label Y ({topLabelRect.Y}) should be equal to insets.Top ({insets.Top})");

#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Container (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");
			// ── Switch to SoftInput (keyboard still open) ──
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(Math.Abs(topLabelRect.Y), Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"SoftInput (keyboard open) - top label Y ({topLabelRect.Y}) should be equal to {BorderStrokePx} (edge-to-edge inside the Border stroke)");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(keyboardY - BorderStrokePx).Within(_positionTolerance),
				$"SoftInput (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should equal keyboard Y ({keyboardY})");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			// ── Switch to Default (keyboard still open) ── (Default on Border = None = edge-to-edge)
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Default (keyboard open) - top label Y ({topLabelRect.Y}) should be 0 (edge-to-edge, Default on Border = None)");

#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Default (keyboard open) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");
			// ── Switch back to None (keyboard still open) ──
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"None (keyboard open, after cycle) - top label Y ({topLabelRect.Y}) should be 0 (edge-to-edge)");

#if IOS
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"None (keyboard open, after cycle) - bottom label Bottom ({bottomLabelRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {0 + BorderStrokePx}");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");
			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");
		}
#endif

		// ──────────────────────────────────────────────
		// Interaction with Border Properties
		// ──────────────────────────────────────────────

		[Test, Order(20)]
		[Description("Safe area insets and Border padding are additive")]
		public void ValidateSafeArea_WithPadding_Border()
		{
			ClickBorderSafeAreaButton();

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
		[Description("Border background extends edge-to-edge behind system UI")]
		public void ValidateSafeArea_None_WithBackground_Border()
		{
			ClickBorderSafeAreaButton();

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
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {0 + BorderStrokePx}");

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");
		}

		// ──────────────────────────────────────────────
		// Orientation / Landscape Validation
		// ──────────────────────────────────────────────

		[Test, Order(22)]
		[Description("None: landscape left/right/bottom all edge-to-edge")]
		public void ValidateOrientation_None_Landscape_Border()
		{
			ClickBorderSafeAreaButton();

			App.WaitForElement("SafeAreaNoneButton");
			App.Tap("SafeAreaNoneButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();

			// Left: edge-to-edge
			Assert.That(() => App.WaitForElement("LeftEdgeIndicator").GetRect().X,
				Is.EqualTo(BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				"None: left X should be edge-to-edge");

			// Right: edge-to-edge
			var rightRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightRect.X + rightRect.Width;
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"None: right edge ({rightEdge}) should be = screenWidth ({screenWidth})");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {0 + BorderStrokePx}");

			// Bottom: edge-to-edge
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"None: bottom edge ({bottomRect.Bottom}) should be = screenHeight ({screenHeight})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(23)]
		[Description("All: landscape left/right/bottom inset by safe area")]
		public void ValidateOrientation_All_Landscape_Border()
		{
			ClickBorderSafeAreaButton();

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();

			// Left: inset by safe area
			Assert.That(() => Math.Abs(App.WaitForElement("LeftEdgeIndicator").GetRect().X),
				Is.EqualTo(insetsLandscape.Left + BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				$"All: left X should be = insetsLandscape.Left ({insetsLandscape.Left})");

			// Right: inset by safe area (Android uses display cutout for right inset)
			var rightRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightRect.X + rightRect.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth - expectedRight - BorderStrokePx).Within(_positionTolerance),
				$"All: right edge ({rightEdge}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insetsLandscape.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {insetsLandscape.Top + BorderStrokePx}");

			// Bottom: inset by safe area
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"All: bottom edge ({bottomRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(24)]
		[Description("Container: landscape left/right/bottom inset by safe area")]
		public void ValidateOrientation_Container_Landscape_Border()
		{
			ClickBorderSafeAreaButton();

			App.WaitForElement("SafeAreaContainerButton");
			App.Tap("SafeAreaContainerButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();

			// Left: inset by safe area
			Assert.That(() => Math.Abs(App.WaitForElement("LeftEdgeIndicator").GetRect().X),
				Is.EqualTo(insetsLandscape.Left + BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				$"Container: left X should be = insetsLandscape.Left ({insetsLandscape.Left})");

			// Right: inset by safe area (Android uses display cutout for right inset)
			var rightRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightRect.X + rightRect.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth - expectedRight - BorderStrokePx).Within(_positionTolerance),
				$"Container: right edge ({rightEdge}) should be = screenWidth - expectedRight ({screenWidth - expectedRight})");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insetsLandscape.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {insetsLandscape.Top + BorderStrokePx}");

			// Bottom: inset by safe area
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Container: bottom edge ({bottomRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(25)]
		[Description("SoftInput: landscape all edges are edge-to-edge without keyboard, allowing for the Border stroke")]
		public void ValidateOrientation_SoftInput_Landscape_Border()
		{
			ClickBorderSafeAreaButton();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();

			// Left: edge-to-edge
			Assert.That(() => Math.Abs(App.WaitForElement("LeftEdgeIndicator").GetRect().X),
				Is.EqualTo(BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				$"SoftInput: left X should be equal to {BorderStrokePx} (edge-to-edge inside the Border stroke)");

			// Right: edge-to-edge
			var rightRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightRect.X + rightRect.Width;
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"SoftInput: right edge ({rightEdge}) should equal screenWidth - BorderStrokePx ({screenWidth - BorderStrokePx})");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {BorderStrokePx}");

			// Bottom: edge-to-edge (SoftInput doesn't avoid bottom without keyboard)
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"SoftInput: bottom edge ({bottomRect.Bottom}) should be = screenHeight ({screenHeight})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/34872
		[Test, Order(26)]
		[Description("Default: landscape left/right/bottom all edge-to-edge (Default on Border = None)")]
		public void ValidateOrientation_Default_Landscape_Border()
		{
			ClickBorderSafeAreaButton();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();

			// Left: edge-to-edge (Default on Border = None)
			Assert.That(() => App.WaitForElement("LeftEdgeIndicator").GetRect().X,
				Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				"Default: left X should be = 0 (edge-to-edge)");

			// Right: edge-to-edge
			var rightRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightRect.X + rightRect.Width;
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Default: right edge ({rightEdge}) should be = screenWidth ({screenWidth})");

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {0 + BorderStrokePx}");

			// Bottom: edge-to-edge
			var bottomRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Default: bottom edge ({bottomRect.Bottom}) should be = screenHeight ({screenHeight})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}
#endif

		// ──────────────────────────────────────────────
		// Landscape Keyboard Position Validation
		// ──────────────────────────────────────────────

#if TEST_FAILS_ON_ANDROID // In landscape mode on Android, the keyboard covers the entire screen, and Appium cannot find elements to validate their positions

		[Test, Order(27)]
		[Description("Landscape All: bottom moves up to keyboard, left/right stay inset")]
		public void ValidateKeyboard_All_Landscape_Border()
		{
			ClickBorderSafeAreaButton();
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
			}, Is.EqualTo(insetsLandscape.Left + BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				$"Before keyboard - left X should be = insetsLandscape.Left ({insetsLandscape.Left})");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth - insetsLandscape.Right - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth - insetsLandscape.Right ({screenWidth - insetsLandscape.Right})");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insetsLandscape.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {insetsLandscape.Top + BorderStrokePx}");

			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insetsLandscape.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {insetsLandscape.Top + BorderStrokePx}");

			var keyboardY = GetKeyboardY();

			// Bottom should move up to keyboard top
			var bottomDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomDuringRect.Bottom, Is.EqualTo(keyboardY - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - bottom edge ({bottomDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			// Left/Right should remain unchanged
			var leftDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftDuringRect.X, Is.EqualTo(leftBeforeRect.X).Within(_positionTolerance),
				$"During keyboard - left X ({leftDuringRect.X}) should remain at ({leftBeforeRect.X})");

			var rightDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightDuringRect.X + rightDuringRect.Width;
			Assert.That(rightDuringEdge, Is.EqualTo(rightBeforeEdge).Within(_positionTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at ({rightBeforeEdge})");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// All edges should return to original positions
			var leftAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAfterRect.X, Is.EqualTo(leftBeforeRect.X).Within(_positionTolerance),
				$"After keyboard - left X ({leftAfterRect.X}) should return to original ({leftBeforeRect.X})");

			var rightAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightAfterRect.X + rightAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge).Within(_positionTolerance),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insetsLandscape.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {insetsLandscape.Top + BorderStrokePx}");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(_positionTolerance),
				$"After keyboard - bottom edge ({bottomAfterRect.Bottom}) should return to original ({bottomBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(28)]
		[Description("Landscape SoftInput: bottom avoids keyboard; top and sides remain edge-to-edge, allowing for the Border stroke")]
		public void ValidateKeyboard_SoftInput_Landscape_Border()
		{
			ClickBorderSafeAreaButton();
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
			}, Is.EqualTo(BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				$"Before keyboard - left X should be equal to {BorderStrokePx} (edge-to-edge inside the Border stroke)");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should equal screenWidth - BorderStrokePx ({screenWidth - BorderStrokePx})");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {BorderStrokePx}");

			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight ({screenHeight})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {BorderStrokePx}");

			var keyboardY = GetKeyboardY();

			// Bottom should move up to keyboard top
			var bottomDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomDuringRect.Bottom, Is.EqualTo(keyboardY - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - bottom edge ({bottomDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			// Left/Right should remain unchanged
			var leftDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftDuringRect.X, Is.EqualTo(leftBeforeRect.X).Within(_positionTolerance),
				$"During keyboard - left X ({leftDuringRect.X}) should remain at ({leftBeforeRect.X})");

			var rightDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightDuringRect.X + rightDuringRect.Width;
			Assert.That(rightDuringEdge, Is.EqualTo(rightBeforeEdge).Within(_positionTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at ({rightBeforeEdge})");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			// All edges should return to original positions
			var leftAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAfterRect.X, Is.EqualTo(leftBeforeRect.X).Within(_positionTolerance),
				$"After keyboard - left X ({leftAfterRect.X}) should return to original ({leftBeforeRect.X})");

			var rightAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightAfterRect.X + rightAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge).Within(_positionTolerance),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {BorderStrokePx}");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(_positionTolerance),
				$"After keyboard - bottom edge ({bottomAfterRect.Bottom}) should return to original ({bottomBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(29)]
		[Description("Landscape None: bottom stays at screen edge with keyboard, left/right stay edge-to-edge")]
		public void ValidateKeyboard_None_Landscape_Border()
		{
			ClickBorderSafeAreaButton();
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
			}, Is.EqualTo(BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				"Before keyboard - left X should be edge-to-edge");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {0 + BorderStrokePx}");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth ({screenWidth})");

			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight ({screenHeight})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {0 + BorderStrokePx}");

			// Bottom should NOT move (None ignores keyboard)
			var bottomDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomDuringRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - bottom edge ({bottomDuringRect.Bottom}) should remain at screenHeight ({screenHeight})");

			// Left/Right should remain unchanged
			var leftDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftDuringRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - left X ({leftDuringRect.X}) should remain at 0 (edge-to-edge)");

			var rightDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightDuringRect.X + rightDuringRect.Width;
			Assert.That(Math.Abs(rightDuringEdge), Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at screenWidth ({screenWidth})");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {0 + BorderStrokePx}");

			var leftAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAfterRect.X, Is.EqualTo(leftBeforeRect.X).Within(_positionTolerance),
				$"After keyboard - left X ({leftAfterRect.X}) should return to original ({leftBeforeRect.X})");

			var rightAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightAfterRect.X + rightAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge).Within(_positionTolerance),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(_positionTolerance),
				$"After keyboard - bottom edge ({bottomAfterRect.Bottom}) should return to original ({bottomBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(30)]
		[Description("Landscape Container: bottom stays at safe area inset with keyboard, left/right stay inset")]
		public void ValidateKeyboard_Container_Landscape_Border()
		{
			ClickBorderSafeAreaButton();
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
			}, Is.EqualTo(insetsLandscape.Left + BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				$"Before keyboard - left X should be = insetsLandscape.Left ({insetsLandscape.Left})");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth - insetsLandscape.Right - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth - insetsLandscape.Right ({screenWidth - insetsLandscape.Right})");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insetsLandscape.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {insetsLandscape.Top + BorderStrokePx}");

			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight - insetsLandscape.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight - insetsLandscape.Bottom ({screenHeight - insetsLandscape.Bottom})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insetsLandscape.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {insetsLandscape.Top + BorderStrokePx}");

			// Bottom should NOT move (Container ignores keyboard)
			var bottomDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomDuringRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(_positionTolerance),
				$"During keyboard - bottom edge ({bottomDuringRect.Bottom}) should remain at ({bottomBeforeRect.Bottom})");

			// Left/Right should remain unchanged
			var leftDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftDuringRect.X, Is.EqualTo(leftBeforeRect.X).Within(_positionTolerance),
				$"During keyboard - left X ({leftDuringRect.X}) should remain at ({leftBeforeRect.X})");

			var rightDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightDuringRect.X + rightDuringRect.Width;
			Assert.That(rightDuringEdge, Is.EqualTo(rightBeforeEdge).Within(_positionTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at ({rightBeforeEdge})");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var leftAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftAfterRect.X, Is.EqualTo(leftBeforeRect.X).Within(_positionTolerance),
				$"After keyboard - left X ({leftAfterRect.X}) should return to original ({leftBeforeRect.X})");

			var rightAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightAfterEdge = rightAfterRect.X + rightAfterRect.Width;
			Assert.That(rightAfterEdge, Is.EqualTo(rightBeforeEdge).Within(_positionTolerance),
				$"After keyboard - right edge ({rightAfterEdge}) should return to original ({rightBeforeEdge})");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insetsLandscape.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {insetsLandscape.Top + BorderStrokePx}");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(_positionTolerance),
				$"After keyboard - bottom edge ({bottomAfterRect.Bottom}) should return to original ({bottomBeforeRect.Bottom})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

#if TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/34872
		[Test, Order(31)]
		[Description("Landscape Default: all edges edge-to-edge with keyboard (Default on Border = None)")]
		public void ValidateKeyboard_Default_Landscape_Border()
		{
			ClickBorderSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard (Default on Border = None = edge-to-edge) ──
			Assert.That(() => App.WaitForElement("LeftEdgeIndicator").GetRect().X,
				Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				"Before keyboard - left X should be = 0 (edge-to-edge)");

			var rightBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightBeforeEdge = rightBeforeRect.X + rightBeforeRect.Width;
			Assert.That(Math.Abs(rightBeforeEdge), Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - right edge ({rightBeforeEdge}) should be = screenWidth ({screenWidth})");

			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {0 + BorderStrokePx}");

			var bottomBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomBeforeRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom edge ({bottomBeforeRect.Bottom}) should be = screenHeight ({screenHeight})");

			// ── Show keyboard ──
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {0 + BorderStrokePx}");

			// Bottom should NOT move (Default = None ignores keyboard)
			var bottomDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomDuringRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - bottom edge ({bottomDuringRect.Bottom}) should remain at screenHeight ({screenHeight})");

			// Left/Right should remain unchanged (edge-to-edge)
			var leftDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftDuringRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - left X ({leftDuringRect.X}) should remain at 0 (edge-to-edge)");

			var rightDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightDuringEdge = rightDuringRect.X + rightDuringRect.Width;
			Assert.That(Math.Abs(rightDuringEdge), Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - right edge ({rightDuringEdge}) should remain at screenWidth ({screenWidth})");

			// ── Dismiss keyboard ──
			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {0 + BorderStrokePx}");

			var bottomAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomAfterRect.Bottom, Is.EqualTo(bottomBeforeRect.Bottom).Within(_positionTolerance),
				$"After keyboard - bottom edge ({bottomAfterRect.Bottom}) should return to original ({bottomBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}
#endif
#endif

		// ──────────────────────────────────────────────
		// Default + Keyboard (Portrait)
		// ──────────────────────────────────────────────

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/34872
		[Test, Order(32)]
		[Description("With Default (None on Border), bottom indicator does NOT move when keyboard is shown")]
		public void ValidateKeyboard_Default_BottomStays_Border()
		{
			ClickBorderSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");

			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			var (screenWidth, screenHeight) = GetScreenSize();

			// ── Before keyboard (Default on Border = None = edge-to-edge) ──
			var topLabelBeforeRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - top label Y ({topLabelBeforeRect.Y}) should be 0 (edge-to-edge)");

			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth - BorderStrokePx}");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

#if IOS
			// Bottom should NOT move (Default = None on Border — ignores keyboard)
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should be equal to screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif
			// Top should remain unchanged (edge-to-edge)
			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - top label Y ({topLabelDuringRect.Y}) should be 0 (edge-to-edge)");

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelBeforeRect.Y).Within(_positionTolerance),
				$"After keyboard - top label Y ({topLabelAfterRect.Y}) should return to original ({topLabelBeforeRect.Y})");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(_positionTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}
#endif

		// ──────────────────────────────────────────────
		// Per-Edge + Keyboard (Portrait)
		// ──────────────────────────────────────────────

		[Test, Order(33)]
		[Description("Per-edge B:None + keyboard — bottom stays edge-to-edge when keyboard is shown")]
		public void ValidatePerEdgeKeyboard_BottomNone_BottomStays_Border()
		{
			ClickBorderSafeAreaButton();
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
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {insets.Top + BorderStrokePx}");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth - BorderStrokePx}");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {insets.Top + BorderStrokePx}");

#if IOS
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelDuringRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should stay at screenHeight ({screenHeight})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {insets.Top + BorderStrokePx}");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(_positionTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		[Test, Order(34)]
		[Description("Per-edge B:Container + keyboard — bottom stays at safe area inset when keyboard is shown")]
		public void ValidatePerEdgeKeyboard_BottomContainer_BottomStays_Border()
		{
			ClickBorderSafeAreaButton();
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
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {insets.Top + BorderStrokePx}");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth - BorderStrokePx}");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {insets.Top + BorderStrokePx}");

#if IOS
			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should stay at (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");
#else
			App.WaitForNoElement("BottomEdgeIndicator");
#endif

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {insets.Top + BorderStrokePx}");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(_positionTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		[Test, Order(35)]
		[Description("Per-edge B:SoftInput + keyboard — bottom moves up to keyboard Y")]
		public void ValidatePerEdgeKeyboard_BottomSoftInput_BottomMovesUp_Border()
		{
			ClickBorderSafeAreaButton();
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
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {insets.Top + BorderStrokePx}");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to screenHeight ({screenHeight})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth - BorderStrokePx}");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {insets.Top + BorderStrokePx}");

			var keyboardY = GetKeyboardY();

			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {insets.Top + BorderStrokePx}");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(_positionTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		[Test, Order(36)]
		[Description("Per-edge B:All + keyboard — bottom moves up to keyboard Y")]
		public void ValidatePerEdgeKeyboard_BottomAll_BottomMovesUp_Border()
		{
			ClickBorderSafeAreaButton();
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
			Assert.That(topLabelBeforeRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelBeforeRect.Y ({topLabelBeforeRect.Y}) should equal {insets.Top + BorderStrokePx}");
			var bottomLabelBeforeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelBeforeRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Before keyboard - bottom label Bottom ({bottomLabelBeforeRect.Bottom}) should be equal to (screenHeight - insets.Bottom) ({screenHeight - insets.Bottom})");

			var leftLabelBeforeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelBeforeRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelBeforeRect.X ({leftLabelBeforeRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelBeforeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelBeforeRect.X + rightLabelBeforeRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelBeforeRect.X + rightLabelBeforeRect.Width ({rightLabelBeforeRect.X + rightLabelBeforeRect.Width}) should equal {screenWidth - BorderStrokePx}");

			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should not be visible before tapping entry");
			App.Tap("SafeAreaTestEntry");
			App.WaitForKeyboardToShow();
			Assert.That(App.IsKeyboardShown(), Is.True, "Keyboard should be visible after tapping entry");

			var topLabelDuringRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelDuringRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelDuringRect.Y ({topLabelDuringRect.Y}) should equal {insets.Top + BorderStrokePx}");

			var keyboardY = GetKeyboardY();

			var bottomLabelDuringRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelDuringRect.Bottom, Is.EqualTo(keyboardY - BorderStrokePx).Within(_positionTolerance),
				$"During keyboard - bottom label Bottom ({bottomLabelDuringRect.Bottom}) should equal keyboard Y ({keyboardY})");

			var leftLabelDuringRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelDuringRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelDuringRect.X ({leftLabelDuringRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelDuringRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelDuringRect.X + rightLabelDuringRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelDuringRect.X + rightLabelDuringRect.Width ({rightLabelDuringRect.X + rightLabelDuringRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.DismissKeyboard();
			App.WaitForKeyboardToHide();
			Assert.That(App.IsKeyboardShown(), Is.False, "Keyboard should be hidden after dismissal");

			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelAfterRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {insets.Top + BorderStrokePx}");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelBeforeRect.Bottom).Within(_positionTolerance),
				$"After keyboard - bottom label Bottom ({bottomLabelAfterRect.Bottom}) should return to original ({bottomLabelBeforeRect.Bottom})");

			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidth - BorderStrokePx}");

		}

		// ──────────────────────────────────────────────
		// Left/Right Per-Edge in Landscape
		// ──────────────────────────────────────────────

		[Test, Order(37)]
		[Description("Landscape per-edge: L:Container, R:None — left inset by safe area, right edge-to-edge")]
		public void ValidatePerEdge_LeftContainerRightNone_Landscape_Border()
		{
			ClickBorderSafeAreaButton();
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
				Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				$"Border: topLabelRect.Y should equal {0 + BorderStrokePx}");

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");
			var leftRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftRect.X), Is.EqualTo(insetsLandscape.Left + BorderStrokePx).Within(_positionTolerance),
				$"Left (Container): X ({leftRect.X}) should be = insetsLandscape.Left ({insetsLandscape.Left})");

			// Right: edge-to-edge (None)
			var rightRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightEdge = rightRect.X + rightRect.Width;
			Assert.That(Math.Abs(rightEdge), Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Right (None): right edge ({rightEdge}) should be = screenWidth ({screenWidth})");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		// ──────────────────────────────────────────────
		// Orientation Roundtrip
		// ──────────────────────────────────────────────

		[Test, Order(38)]
		[Description("Landscape per-edge: T:Container — top inset by safe area, remaining edges edge-to-edge")]
		public void ValidatePerEdge_TopContainerOnly_Landscape_Border()
		{
			ClickBorderSafeAreaButton();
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
				Is.EqualTo(insetsLandscape.Top + BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				$"Border: topLabelRect.Y should equal {insetsLandscape.Top + BorderStrokePx}");

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(39)]
		[Description("Landscape per-edge: B:Container — bottom inset by safe area, remaining edges edge-to-edge")]
		public void ValidatePerEdge_BottomContainerOnly_Landscape_Border()
		{
			ClickBorderSafeAreaButton();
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
				Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				$"Border: topLabelRect.Y should equal {0 + BorderStrokePx}");

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insetsLandscape.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insetsLandscape.Bottom - BorderStrokePx}");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
		}

		[Test, Order(40)]
		[Description("Rotate to landscape and back to portrait — positions restore correctly")]
		public void ValidateOrientation_Roundtrip_PositionsRestore_Border()
		{
			ClickBorderSafeAreaButton();
			App.DismissKeyboard();

			App.WaitForElement("SafeAreaAllButton");
			App.Tap("SafeAreaAllButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			var insets = GetSafeAreaInsets();
			var (screenWidth, screenHeight) = GetScreenSize();

			var topLabelPortraitRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			var bottomLabelPortraitRect = App.WaitForElement("BottomEdgeIndicator").GetRect();

			Assert.That(Math.Abs(topLabelPortraitRect.Y), Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: Math.Abs(topLabelPortraitRect.Y) ({Math.Abs(topLabelPortraitRect.Y)}) should equal {insets.Top + BorderStrokePx}");
			Assert.That(Math.Abs(bottomLabelPortraitRect.Bottom), Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Border: Math.Abs(bottomLabelPortraitRect.Bottom) ({Math.Abs(bottomLabelPortraitRect.Bottom)}) should equal {screenHeight - insets.Bottom - BorderStrokePx}");
			var leftLabelPortraitRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelPortraitRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelPortraitRect.X ({leftLabelPortraitRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelPortraitRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelPortraitRect.X + rightLabelPortraitRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelPortraitRect.X + rightLabelPortraitRect.Width ({rightLabelPortraitRect.X + rightLabelPortraitRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var (screenWidthLandscape, screenHeightLandscape) = GetScreenSize();
			var insetsLandscape = GetSafeAreaInsets();
			Assert.That(() => Math.Abs(App.WaitForElement("TopEdgeIndicator").GetRect().Y),
				Is.EqualTo(insetsLandscape.Top + BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				$"Border: topLabelLandscapeRect.Y should equal {insetsLandscape.Top + BorderStrokePx}");

			var leftLabelLandscapeRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(Math.Abs(leftLabelLandscapeRect.X), Is.EqualTo(insetsLandscape.Left + BorderStrokePx).Within(_positionTolerance),
				$"Border: Math.Abs(leftLabelLandscapeRect.X) ({Math.Abs(leftLabelLandscapeRect.X)}) should equal {insetsLandscape.Left + BorderStrokePx}");
			var bottomLabelLandscapeRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelLandscapeRect.Bottom, Is.EqualTo(screenHeightLandscape - insetsLandscape.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelLandscapeRect.Bottom ({bottomLabelLandscapeRect.Bottom}) should equal {screenHeightLandscape - insetsLandscape.Bottom - BorderStrokePx}");


			var rightLabelLandscapeRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			var rightLandscapeEdge = rightLabelLandscapeRect.X + rightLabelLandscapeRect.Width;
			var expectedRight = GetLandscapeRightInset(insetsLandscape.Right, insetsLandscape.CutoutR);
			Assert.That(Math.Abs(rightLandscapeEdge), Is.EqualTo(screenWidthLandscape - expectedRight - BorderStrokePx).Within(_positionTolerance),
				$"Border: Math.Abs(rightLandscapeEdge) ({Math.Abs(rightLandscapeEdge)}) should equal {screenWidthLandscape - expectedRight - BorderStrokePx}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");

			var insetsAfter = GetSafeAreaInsets();
			var (screenWidthAfter, screenHeightAfter) = GetScreenSize();
			var topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(() =>
			{
				topLabelAfterRect = App.WaitForElement("TopEdgeIndicator").GetRect();
				return Math.Abs(topLabelAfterRect.Y);
			}, Is.EqualTo(insetsAfter.Top + BorderStrokePx).Within(_positionTolerance).After(15_000, 500),
				$"Border: topLabelAfterRect.Y should equal {insetsAfter.Top + BorderStrokePx}");

			var bottomLabelAfterRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(Math.Abs(bottomLabelAfterRect.Bottom), Is.EqualTo(screenHeightAfter - insetsAfter.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Border: Math.Abs(bottomLabelAfterRect.Bottom) ({Math.Abs(bottomLabelAfterRect.Bottom)}) should equal {screenHeightAfter - insetsAfter.Bottom - BorderStrokePx}");
			var leftLabelAfterRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelAfterRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelAfterRect.X ({leftLabelAfterRect.X}) should equal {0 + BorderStrokePx}");

			var rightLabelAfterRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelAfterRect.X + rightLabelAfterRect.Width, Is.EqualTo(screenWidthAfter - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelAfterRect.X + rightLabelAfterRect.Width ({rightLabelAfterRect.X + rightLabelAfterRect.Width}) should equal {screenWidthAfter - BorderStrokePx}");


			Assert.That(topLabelAfterRect.Y, Is.EqualTo(topLabelPortraitRect.Y).Within(_positionTolerance),
				$"Border: topLabelAfterRect.Y ({topLabelAfterRect.Y}) should equal {topLabelPortraitRect.Y}");

			Assert.That(bottomLabelAfterRect.Bottom, Is.EqualTo(bottomLabelPortraitRect.Bottom).Within(_positionTolerance),
				$"Border: bottomLabelAfterRect.Bottom ({bottomLabelAfterRect.Bottom}) should equal {bottomLabelPortraitRect.Bottom}");
		}

		[Test, Order(41)]
		[Description("None: all labels remain edge-to-edge through two landscape and portrait rotation roundtrips")]
		public void ValidateOrientation_None_RepeatedRoundtrip_PositionsRestore_Border()
		{
			ClickBorderSafeAreaButton();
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
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {0 + BorderStrokePx}");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {0 + BorderStrokePx}");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {0 + BorderStrokePx}");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("None"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {0 + BorderStrokePx}");

			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");

			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");

			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");
		}

		[Test, Order(42)]
		[Description("All: all labels respect safe-area insets through two landscape and portrait rotation roundtrips")]
		public void ValidateOrientation_All_RepeatedRoundtrip_PositionsRestore_Border()
		{
			ClickBorderSafeAreaButton();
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
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top + BorderStrokePx}");

			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom - BorderStrokePx}");

			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {insets.Left + BorderStrokePx}");

			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - insets.Right - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - insets.Right - BorderStrokePx}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			var expectedRight = GetLandscapeRightInset(insets.Right, insets.CutoutR);

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top + BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {insets.Left + BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - expectedRight - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - expectedRight - BorderStrokePx}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top + BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			expectedRight = GetLandscapeRightInset(insets.Right, insets.CutoutR);

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top + BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {insets.Left + BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - expectedRight - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - expectedRight - BorderStrokePx}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("All"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top + BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");
		}

		[Test, Order(43)]
		[Description("Container: all labels respect safe-area insets through two landscape and portrait rotation roundtrips")]
		public void ValidateOrientation_Container_RepeatedRoundtrip_PositionsRestore_Border()
		{
			ClickBorderSafeAreaButton();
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
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top + BorderStrokePx}");
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom - BorderStrokePx}");
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			var expectedRight = GetLandscapeRightInset(insets.Right, insets.CutoutR);

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top + BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {insets.Left + BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - expectedRight - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - expectedRight - BorderStrokePx}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top + BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			expectedRight = GetLandscapeRightInset(insets.Right, insets.CutoutR);

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top + BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(insets.Left + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {insets.Left + BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - expectedRight - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - expectedRight - BorderStrokePx}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			insets = GetSafeAreaInsets();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Container"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(insets.Top + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {insets.Top + BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - insets.Bottom - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - insets.Bottom - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");
		}

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/34872
		[Test, Order(44)]
		[Description("Default: all labels remain edge-to-edge through two landscape and portrait rotation roundtrips")]
		public void ValidateOrientation_Default_RepeatedRoundtrip_PositionsRestore_Border()
		{
			ClickBorderSafeAreaButton();
			App.DismissKeyboard();
			App.SetOrientationPortrait();

			App.WaitForElement("SafeAreaDefaultButton");
			App.Tap("SafeAreaDefaultButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));
			Assert.That(() => App.GetOrientation(), Is.EqualTo(OpenQA.Selenium.ScreenOrientation.Portrait).After(15_000, 500),
				"Initial orientation should be Portrait before validating the labels");

			var (screenWidth, screenHeight) = GetScreenSize();

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {0 + BorderStrokePx}");
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {0 + BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {0 + BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {0 + BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("Default"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {0 + BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");
		}
#endif

#if TEST_FAILS_ON_IOS //Issue Link: https://github.com/dotnet/maui/issues/42148
		[Test, Order(45)]
		[Description("SoftInput: all labels remain edge-to-edge through two landscape and portrait rotation roundtrips, allowing for the Border stroke")]
		public void ValidateOrientation_SoftInput_RepeatedRoundtrip_PositionsRestore_Border()
		{
			ClickBorderSafeAreaButton();
			App.DismissKeyboard();
			App.SetOrientationPortrait();

			App.WaitForElement("SafeAreaSoftInputButton");
			App.Tap("SafeAreaSoftInputButton");
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));
			Assert.That(() => App.GetOrientation(), Is.EqualTo(OpenQA.Selenium.ScreenOrientation.Portrait).After(15_000, 500),
				"Initial orientation should be Portrait before validating the labels");

			var (screenWidth, screenHeight) = GetScreenSize();

			var topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {BorderStrokePx}");
			var bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");
			var leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");
			var rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"First rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Second rotation should change the device from Landscape to Portrait");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationLandscape();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Width, Is.GreaterThan(screenWidth).After(15_000, 500),
				"Third rotation should change the device from Portrait to Landscape");
			(screenWidth, screenHeight) = GetScreenSize();

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");

			App.SetOrientationPortrait();
			App.WaitForElement("SafeAreaEdgesValueLabel");
			Assert.That(() => GetScreenSize().Height, Is.GreaterThan(screenHeight).After(15_000, 500),
				"Fourth rotation should return the device to its original Portrait orientation");
			(screenWidth, screenHeight) = GetScreenSize();
			Assert.That(App.FindElement("SafeAreaEdgesValueLabel").GetText(), Is.EqualTo("SoftInput"));

			topLabelRect = App.WaitForElement("TopEdgeIndicator").GetRect();
			Assert.That(topLabelRect.Y, Is.EqualTo(BorderStrokePx).Within(_positionTolerance),
				$"Border: topLabelRect.Y ({topLabelRect.Y}) should equal {BorderStrokePx}");
			bottomLabelRect = App.WaitForElement("BottomEdgeIndicator").GetRect();
			Assert.That(bottomLabelRect.Bottom, Is.EqualTo(screenHeight - BorderStrokePx).Within(_positionTolerance),
				$"Border: bottomLabelRect.Bottom ({bottomLabelRect.Bottom}) should equal {screenHeight - BorderStrokePx}");
			leftLabelRect = App.WaitForElement("LeftEdgeIndicator").GetRect();
			Assert.That(leftLabelRect.X, Is.EqualTo(0 + BorderStrokePx).Within(_positionTolerance),
				$"Border: leftLabelRect.X ({leftLabelRect.X}) should equal {0 + BorderStrokePx}");
			rightLabelRect = App.WaitForElement("RightEdgeIndicator").GetRect();
			Assert.That(rightLabelRect.X + rightLabelRect.Width, Is.EqualTo(screenWidth - BorderStrokePx).Within(_positionTolerance),
				$"Border: rightLabelRect.X + rightLabelRect.Width ({rightLabelRect.X + rightLabelRect.Width}) should equal {screenWidth - BorderStrokePx}");
		}
#endif
	}
}
#endif
