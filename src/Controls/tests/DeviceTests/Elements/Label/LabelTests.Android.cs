using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Android.Runtime;
using Android.Text;
using Android.Views;
using Android.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;
using AColor = Android.Graphics.Color;
using PaintFlags = Android.Graphics.PaintFlags;

namespace Microsoft.Maui.DeviceTests
{
	public partial class LabelTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task WrappingTextChangeInvalidatesLegacyLayoutMeasure(bool subscribe)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var label = new Label
				{
					Text = "Short",
					WidthRequest = 100,
					LineBreakMode = LineBreakMode.WordWrap
				};
				var layout = new LegacyLabelLayout();
				layout.Children.Add(label);
				var handler = CreateHandler<LabelHandler>(label);
				if (RuntimeFeature.IsAppCompatLabelEnabled)
					Assert.IsType<MauiTextView>(handler.PlatformView);
				else
					Assert.IsType<MauiFrameworkTextView>(handler.PlatformView);
				Assert.NotEqual(0, (int)(label.Constraint & LayoutConstraint.HorizontallyFixed));

#pragma warning disable CS0618 // Exercise the measure cache used by compatibility layouts.
				var before = layout.Measure(100, double.PositiveInfinity, MeasureFlags.None);
				Assert.True(before.Request.Height > 0);
				Assert.Equal(before, layout.Measure(100, double.PositiveInfinity, MeasureFlags.None));
				Assert.Equal(1, layout.MeasureCount);

				var invalidated = false;
				if (subscribe)
				{
					label.MeasureInvalidated += OnMeasureInvalidated;
				}
				try
				{
					label.Text = string.Join(" ", Enumerable.Repeat("Long wrapping text", 20));
					var after = layout.Measure(100, double.PositiveInfinity, MeasureFlags.None);

					if (subscribe)
					{
						Assert.True(invalidated, "Text growth must raise managed measure invalidation.");
					}
					Assert.Equal(2, layout.MeasureCount);
					Assert.True(after.Request.Height > before.Request.Height);
				}
				finally
				{
					label.MeasureInvalidated -= OnMeasureInvalidated;
				}
#pragma warning restore CS0618

				void OnMeasureInvalidated(object sender, EventArgs args) => invalidated = true;
			});
		}

		[Fact]
		public async Task SpanRegionIsCalculatedWhenGestureIsAddedAfterLayout()
		{
			SetupBuilder();

			var tapped = new Span { Text = "Tap here" };
			var label = new Label
			{
				WidthRequest = 200,
				FormattedText = new FormattedString { Spans = { new Span { Text = "Text " }, tapped } },
			};
			var layout = new VerticalStackLayout { label };

			await AttachAndRun(layout, async (handler) =>
			{
				await AssertHelpers.AssertEventually(() => label.Width > 0);
				Assert.Equal(default, ((ISpatialElement)tapped).Region);

				tapped.GestureRecognizers.Add(new TapGestureRecognizer());

				await AssertHelpers.AssertEventually(() => !((ISpatialElement)tapped).Region.Equals(default(Region)));

				// A new span with a gesture recognizer is laid out with the new text
				var added = new Span { Text = " more", GestureRecognizers = { new TapGestureRecognizer() } };
				tapped.GestureRecognizers.Clear();
				label.FormattedText.Spans.Add(added);

				await AssertHelpers.AssertEventually(() => !((ISpatialElement)added).Region.Equals(default(Region)));
			});
		}

		[Fact]
		public async Task SpanRegionIsClearedWhenSpanTextBecomesEmpty()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var tappable = new Span { Text = "link", GestureRecognizers = { new TapGestureRecognizer() } };
				var label = new Label
				{
					TextTransform = TextTransform.Uppercase,
					FormattedText = new FormattedString { Spans = { new Span { Text = "Prefix \U0001F4A1 " }, tappable } },
				};
				var textView = CreateHandler<LabelHandler>(label).PlatformView;

				LayoutText();
				var linkOffset = textView.Text!.IndexOf("LINK", StringComparison.Ordinal);
				Assert.True(linkOffset >= 0);
				var layout = textView.Layout!;
				var point = new Point(layout.GetPrimaryHorizontal(linkOffset + 2), (layout.GetLineTop(0) + layout.GetLineTop(1)) / 2.0);
				Assert.True(((ISpatialElement)tappable).Region.Deflate().Contains(point));

				tappable.Text = string.Empty;
				LayoutText();
				Assert.DoesNotContain(tappable, label.GetChildElements(point));

				void LayoutText()
				{
					const int width = 400;
					textView.RequestLayout();
					textView.Measure(global::Android.Views.View.MeasureSpec.MakeMeasureSpec(width, MeasureSpecMode.Exactly),
						global::Android.Views.View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified));
					textView.Layout(0, 0, width, textView.MeasuredHeight);
				}
			});
		}

		[Fact]
		public async Task NativeLayoutTextGuardPreservesExternalMeasureSubscribers()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var label = new MeasureTrackingLabel { WidthRequest = 100, Text = "Short" };
				var layout = new VerticalStackLayout { Children = { label } };
				CreateHandler<LabelHandler>(label);

				label.MeasureInvalidationCount = 0;
				label.Text = "Longer text";
				Assert.Equal(0, label.MeasureInvalidationCount);

				var invalidated = false;
				label.MeasureInvalidated += OnMeasureInvalidated;
				try
				{
					label.Text = "Even longer wrapping text";
					Assert.True(invalidated);
					Assert.True(label.MeasureInvalidationCount > 0);
				}
				finally
				{
					label.MeasureInvalidated -= OnMeasureInvalidated;
				}

				label.MeasureInvalidationCount = 0;
				label.Text = "Short again";
				Assert.Equal(0, label.MeasureInvalidationCount);

				void OnMeasureInvalidated(object sender, EventArgs args) => invalidated = true;
			});
		}

		[Fact]
		public async Task CollectionViewLabelTextGuardSurvivesRecycling()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var itemsView = new CollectionView { WidthRequest = 100 };
				var handler = CreateHandler<CollectionViewHandler>(itemsView);
				using var content = new ItemContentView(handler.PlatformView.Context);
				using var holder = new TemplatedItemViewHolder(content,
					new DataTemplate(() => new MeasureTrackingLabel { Text = "Short" }));
				holder.Bind("First", itemsView);
				var label = Assert.IsType<MeasureTrackingLabel>(holder.View);
				try
				{
					Assert.True(content.CanSkipMeasureInvalidation(label));
					Assert.NotEqual(0, (int)(label.Constraint & LayoutConstraint.HorizontallyFixed));
					label.MeasureInvalidationCount = 0;
					label.Text = "Longer text";
					Assert.Equal(0, label.MeasureInvalidationCount);

					var invalidated = false;
					label.MeasureInvalidated += OnMeasureInvalidated;
					try
					{
						Assert.False(content.CanSkipMeasureInvalidation(label));
						label.Text = "Even longer text";
						Assert.True(invalidated);
					}
					finally
					{
						label.MeasureInvalidated -= OnMeasureInvalidated;
					}

					holder.Recycle(itemsView);
					Assert.False(label.IsSet(StructuredItemsView.IsItemTemplateRootProperty));
					Assert.Equal(LayoutConstraint.None, label.ComputedConstraint);
					holder.Bind("Second", itemsView);
					Assert.Same(label, holder.View);
					Assert.True(label.GetValue((BindableProperty<bool>)StructuredItemsView.IsItemTemplateRootProperty));
					Assert.NotEqual(0, (int)(label.Constraint & LayoutConstraint.HorizontallyFixed));
					label.MeasureInvalidationCount = 0;
					label.Text = "Short again";
					Assert.Equal(0, label.MeasureInvalidationCount);

					void OnMeasureInvalidated(object sender, EventArgs args) => invalidated = true;
				}
				finally
				{
					holder.Recycle(itemsView);
					content.Recycle();
				}
			});
		}

		class MeasureTrackingLabel : Label
		{
			public int MeasureInvalidationCount { get; set; }

			internal override void InvalidateMeasureInternal(InvalidationTrigger trigger)
			{
				MeasureInvalidationCount++;
				base.InvalidateMeasureInternal(trigger);
			}
		}

#pragma warning disable CS0618, CS0672 // Deliberately exercise the legacy layout measure contract.
		class LegacyLabelLayout : Controls.Compatibility.Layout<Controls.View>
		{
			public int MeasureCount { get; private set; }

			protected override SizeRequest OnMeasure(double widthConstraint, double heightConstraint)
			{
				MeasureCount++;
				return Children[0].Measure(widthConstraint, heightConstraint, MeasureFlags.None);
			}

			protected override void LayoutChildren(double x, double y, double width, double height)
			{
			}
		}
#pragma warning restore CS0618, CS0672

		[Fact(DisplayName = "Html Text Initializes Correctly")]
		public async Task HtmlTextInitializesCorrectly()
		{
			var expected = "Html";

			var label = new Label()
			{
				Text = $"&lt;b&gt;{expected}&lt;/b&gt;",
				TextType = TextType.Html
			};

			var handler = await CreateHandlerAsync<LabelHandler>(label);
			var platformText = await InvokeOnMainThreadAsync(() => TextForHandler(handler));
			Assert.Equal(expected, platformText);
		}

		// This test will only run if the Android Manifest of the Controls.DeviceTests project is edited to have android:supportsRtl="false"
		[Fact(DisplayName = "Horizontal text aligned when RTL is not supported")]
		public async Task HorizontalTextAlignedWhenRtlIsFalse()
		{
			if (Rtl.IsSupported)
				return;

			var label = new Label { Text = "Foo", HorizontalTextAlignment = TextAlignment.Center };

			var handler = await CreateHandlerAsync<LabelHandler>(label);
			var platformLabel = GetPlatformLabel(handler);

			Assert.False(platformLabel.Gravity.HasFlag(GravityFlags.Start), "Label should not have the Start flag.");
			Assert.False(platformLabel.Gravity.HasFlag(GravityFlags.End), "Label should not have the End flag.");
			Assert.True(platformLabel.Gravity.HasFlag(GravityFlags.CenterHorizontal), "Label should have the CenterHorizontal flag.");
		}

		// This test will only run if the Android Manifest of the Controls.DeviceTests project is edited to have android:supportsRtl="false"
		[Fact(DisplayName = "Vertical text aligned when RTL is not supported")]
		public async Task VerticalTextAlignedWhenRtlIsFalse()
		{
			if (Rtl.IsSupported)
				return;

			var label = new Label { Text = "Foo", VerticalTextAlignment = TextAlignment.Center };

			var handler = await CreateHandlerAsync<LabelHandler>(label);
			var platformLabel = GetPlatformLabel(handler);

			Assert.False(platformLabel.Gravity.HasFlag(GravityFlags.Top), "Label should not have the Top flag.");
			Assert.False(platformLabel.Gravity.HasFlag(GravityFlags.Bottom), "Label should not have the Bottom flag.");
			Assert.True(platformLabel.Gravity.HasFlag(GravityFlags.CenterVertical), "Label should only have the CenterVertical flag.");
		}

		// https://github.com/dotnet/maui/issues/18059
		[Fact(DisplayName = "Using TailTruncation LineBreakMode with 2 MaxLines")]
		public async Task UsingTailTruncationWith2MaxLines()
		{
			var label = new Label()
			{
				Text = "Lorem ipsum dolor sit amet, consectetur adipiscing elit",
				LineBreakMode = LineBreakMode.TailTruncation,
				MaxLines = 2
			};

			var handler = await CreateHandlerAsync<LabelHandler>(label);

			var platformLabel = GetPlatformLabel(handler);

			await InvokeOnMainThreadAsync((System.Action)(() =>
			{
				Assert.Equal(2, GetPlatformMaxLines(handler));
				Assert.Equal(LineBreakMode.TailTruncation.ToPlatform(), GetPlatformLineBreakMode(handler));
			}));
		}

		[Fact]
		[Description("The ScaleX property of a Label should match with native ScaleX")]
		public async Task ScaleXConsistent()
		{
			var label = new Label() { ScaleX = 0.45f };
			var expected = label.ScaleX;
			var handler = await CreateHandlerAsync<LabelHandler>(label);
			var platformLabel = GetPlatformLabel(handler);
			var platformScaleX = await InvokeOnMainThreadAsync(() => platformLabel.ScaleX);
			Assert.Equal(expected, platformScaleX);
		}

		[Fact]
		[Description("The ScaleY property of a Label should match with native ScaleY")]
		public async Task ScaleYConsistent()
		{
			var label = new Label() { ScaleY = 1.23f };
			var expected = label.ScaleY;
			var handler = await CreateHandlerAsync<LabelHandler>(label);
			var platformLabel = GetPlatformLabel(handler);
			var platformScaleY = await InvokeOnMainThreadAsync(() => platformLabel.ScaleY);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The Scale property of a Label should match with native Scale")]
		public async Task ScaleConsistent()
		{
			var label = new Label() { Scale = 2.0f };
			var expected = label.Scale;
			var handler = await CreateHandlerAsync<LabelHandler>(label);
			var platformLabel = GetPlatformLabel(handler);
			var platformScaleX = await InvokeOnMainThreadAsync(() => platformLabel.ScaleX);
			var platformScaleY = await InvokeOnMainThreadAsync(() => platformLabel.ScaleY);
			Assert.Equal(expected, platformScaleX);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The RotationX property of a Label should match with native RotationX")]
		public async Task RotationXConsistent()
		{
			var label = new Label() { RotationX = 33.0 };
			var expected = label.RotationX;
			var handler = await CreateHandlerAsync<LabelHandler>(label);
			var platformLabel = GetPlatformLabel(handler);
			var platformRotationX = await InvokeOnMainThreadAsync(() => platformLabel.RotationX);
			Assert.Equal(expected, platformRotationX);
		}

		[Fact]
		[Description("The RotationY property of a Label should match with native RotationY")]
		public async Task RotationYConsistent()
		{
			var label = new Label() { RotationY = 87.0 };
			var expected = label.RotationY;
			var handler = await CreateHandlerAsync<LabelHandler>(label);
			var platformLabel = GetPlatformLabel(handler);
			var platformRotationY = await InvokeOnMainThreadAsync(() => platformLabel.RotationY);
			Assert.Equal(expected, platformRotationY);
		}

		[Fact]
		[Description("The Rotation property of a Label should match with native Rotation")]
		public async Task RotationConsistent()
		{
			var label = new Label() { Rotation = 23.0 };
			var expected = label.Rotation;
			var handler = await CreateHandlerAsync<LabelHandler>(label);
			var platformLabel = GetPlatformLabel(handler);
			var platformRotation = await InvokeOnMainThreadAsync(() => platformLabel.Rotation);
			Assert.Equal(expected, platformRotation);
		}

		[Fact]
		[Description("The IsEnabled property of a Label should match with native IsEnabled")]
		public async Task VerifyLabelIsEnabledProperty()
		{
			var label = new Label
			{
				IsEnabled = false
			};
			var expectedValue = label.IsEnabled;

			var handler = await CreateHandlerAsync<LabelHandler>(label);
			var nativeView = GetPlatformLabel(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				var isEnabled = nativeView.Enabled;
				Assert.Equal(expectedValue, isEnabled);
			});
		}

		//src/Compatibility/Core/tests/Android/TranslationTests.cs
		[Fact]
		[Description("The Translation property of a Label should match with native Translation")]
		public async Task LabelTranslationConsistent()
		{
			var label = new Label()
			{
				Text = "Label Test",
				TranslationX = 50,
				TranslationY = -20
			};

			var handler = await CreateHandlerAsync<LabelHandler>(label);
			var nativeView = GetPlatformLabel(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				AssertTranslationMatches(nativeView, label.TranslationX, label.TranslationY);
			});
		}

		[Fact(DisplayName = "LineHeight Is Not Applied To Formatted Text That Replaced Plain Text")]
		public async Task LineHeightIsNotAppliedToFormattedTextThatReplacedPlainText()
		{
			var label = new Label()
			{
				Text = "First\nSecond\nThird",
				LineHeight = 1
			};

			var handler = await CreateHandlerAsync<LabelHandler>(label);

			var (isPlainText, extra, multiplier) = await InvokeOnMainThreadAsync(() =>
			{
				var formattedText = new FormattedString();
				formattedText.Spans.Add(new Span { Text = "First\nSecond\nThird", LineHeight = 2 });
				label.FormattedText = formattedText;

				// Label.LineHeight doesn't apply to formatted text, so the spans keep their own line height
				label.LineHeight = 3;
				handler.GetDesiredSize(double.PositiveInfinity, double.PositiveInfinity);

				var textView = GetPlatformLabel(handler);
				return (textView.TextFormatted is Java.Lang.String, textView.LineSpacingExtra, textView.LineSpacingMultiplier);
			});

			Assert.False(isPlainText);
			Assert.Equal(0, extra);
			Assert.Equal(1, multiplier);
		}

		[Fact(DisplayName = "LineHeight Is Applied To Plain Text That Replaced Formatted Text")]
		public async Task LineHeightIsAppliedToPlainTextThatReplacedFormattedText()
		{
			var label = new Label()
			{
				Text = "First\nSecond\nThird",
				LineHeight = 1
			};

			var handler = await CreateHandlerAsync<LabelHandler>(label);

			var (fontHeight, extra, multiplier) = await InvokeOnMainThreadAsync(() =>
			{
				var formattedText = new FormattedString();
				formattedText.Spans.Add(new Span { Text = "First\nSecond\nThird" });
				label.FormattedText = formattedText;
				label.LineHeight = 3;
				handler.GetDesiredSize(double.PositiveInfinity, double.PositiveInfinity);

				// Back to plain text, which LineHeight applies to again
				label.FormattedText = null;
				label.Text = "First\nSecond\nThird";
				handler.GetDesiredSize(double.PositiveInfinity, double.PositiveInfinity);

				var textView = GetPlatformLabel(handler);
				var fontMetrics = textView.Paint.GetFontMetricsInt();
				return (fontMetrics.Descent - fontMetrics.Ascent, textView.LineSpacingExtra, textView.LineSpacingMultiplier);
			});

			Assert.Equal(fontHeight * 2, extra);
			Assert.Equal(1, multiplier);
		}

		[Fact(DisplayName = "Changing Label TextDecorations Updates FormattedText Spans")]
		public async Task ChangingLabelTextDecorationsUpdatesFormattedTextSpans()
		{
			var formattedText = new FormattedString();
			formattedText.Spans.Add(new Span { Text = "First span, " });
			formattedText.Spans.Add(new Span { Text = "second span" });

			var label = new Label
			{
				FormattedText = formattedText
			};

			var handler = await CreateHandlerAsync<LabelHandler>(label);

			var (underlineSpans, textLength) = await InvokeOnMainThreadAsync(() =>
			{
				label.TextDecorations = TextDecorations.Underline;
				handler.GetDesiredSize(double.PositiveInfinity, double.PositiveInfinity);

				var textView = GetPlatformLabel(handler);
				var spanned = textView.TextFormatted.JavaCast<ISpanned>();
				var spans = spanned.GetSpans(0, spanned.Length(), Java.Lang.Class.FromType(typeof(global::Android.Text.Style.UnderlineSpan)));
				var covered = spans.Sum(s => spanned.GetSpanEnd(s) - spanned.GetSpanStart(s));
				return (covered, spanned.Length());
			});

			Assert.Equal(textLength, underlineSpans);
		}

		[Theory]
		[InlineData(TextType.Text)]
		[InlineData(TextType.Html)]
		public async Task SwitchingFromFormattedSpansRestoresViewWideDecorations(TextType replacementTextType)
		{
			const TextDecorations decorations = TextDecorations.Underline | TextDecorations.Strikethrough;
			const PaintFlags decorationFlags = PaintFlags.UnderlineText | PaintFlags.StrikeThruText;
			var label = new Label { Text = "Plain text", TextDecorations = decorations };
			var formattedText = new FormattedString();
			formattedText.Spans.Add(new Span { Text = "An undecorated span", TextDecorations = TextDecorations.None });
			var handler = await CreateHandlerAsync<LabelHandler>(label);

			await InvokeOnMainThreadAsync(() =>
			{
				var textView = GetPlatformLabel(handler);
				Assert.Equal(decorationFlags, textView.PaintFlags & decorationFlags);

				label.FormattedText = formattedText;
				Assert.Equal("An undecorated span", textView.Text);
				Assert.Equal((PaintFlags)0, textView.PaintFlags & decorationFlags);

				label.TextDecorations = TextDecorations.None;
				Assert.Equal((PaintFlags)0, textView.PaintFlags & decorationFlags);

				label.TextDecorations = decorations;
				label.TextType = replacementTextType;
				label.Text = replacementTextType == TextType.Html ? "<b>Ready</b>" : "Ready";
				Assert.Equal("Ready", textView.Text);
				Assert.Equal(decorationFlags, textView.PaintFlags & decorationFlags);

				if (replacementTextType == TextType.Html)
				{
					label.TextType = TextType.Text;
					Assert.Equal("<b>Ready</b>", textView.Text);
					Assert.Equal(decorationFlags, textView.PaintFlags & decorationFlags);
				}
			});
		}

		TextView GetPlatformLabel(LabelHandler labelHandler) =>
			labelHandler.PlatformView;

		TextUtils.TruncateAt GetPlatformLineBreakMode(LabelHandler labelHandler) =>
			GetPlatformLabel(labelHandler).Ellipsize;

		int GetPlatformMaxLines(LabelHandler labelHandler) =>
			GetPlatformLabel(labelHandler).MaxLines;

		Task<float> GetPlatformOpacity(LabelHandler labelHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformLabel(labelHandler);
				return (float)nativeView.Alpha;
			});
		}

		Task<bool> GetPlatformIsVisible(LabelHandler labelHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformLabel(labelHandler);
				return nativeView.Visibility == global::Android.Views.ViewStates.Visible;
			});
		}
	}
}