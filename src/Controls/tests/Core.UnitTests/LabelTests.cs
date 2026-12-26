using System;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class LabelTests : BaseTestFixture
	{
		[Fact]
		public void IsTextSelectableDefaultsToFalseAndIsBindable()
		{
			var label = new Label();
			Assert.False(label.IsTextSelectable);
			Assert.False(((ILabel)label).IsTextSelectable);

			label.BindingContext = new { Selectable = true };
			label.SetBinding(Label.IsTextSelectableProperty, "Selectable");

			Assert.True(label.IsTextSelectable);
			Assert.True(((ILabel)label).IsTextSelectable);
		}

		[Fact]
		public void TextAndAttributedTextMutuallyExclusive()
		{
			var label = new Label();
			Assert.Null(label.Text);
			Assert.Null(label.FormattedText);

			label.Text = "Foo";
			Assert.Equal("Foo", label.Text);
			Assert.Null(label.FormattedText);

			var fs = new FormattedString();
			label.FormattedText = fs;
			Assert.Null(label.Text);
			Assert.Same(fs, label.FormattedText);

			label.Text = "Foo";
			Assert.Equal("Foo", label.Text);
			Assert.Null(label.FormattedText);
		}

		[Fact]
		public void InvalidateMeasureWhenTextChanges()
		{
			var label = new Label();

			bool fired;
			label.MeasureInvalidated += (sender, args) =>
			{
				fired = true;
			};

			fired = false;
			label.Text = "Foo";
			Assert.True(fired);

			fired = false;
			label.TextTransform = TextTransform.Lowercase;
			Assert.True(fired);

			fired = false;
			label.TextTransform = TextTransform.Uppercase;
			Assert.True(fired);

			fired = false;
			label.TextTransform = TextTransform.None;
			Assert.True(fired);

			var fs = new FormattedString();

			fired = false;
			label.FormattedText = fs;
			Assert.True(fired);

			fired = false;
			fs.Spans.Add(new Span { Text = "bar" });
			Assert.True(fired);
		}

		[Fact]
		public void ReparentingItemTemplateRootClearsOnlyInheritedConstraints()
		{
			var label = new Label { WidthRequest = 100 };
			label.SetValue((BindableProperty<bool>)StructuredItemsView.IsItemTemplateRootProperty, true);
			label.Parent = new CollectionView();
			label.ComputedConstraint = LayoutConstraint.HorizontallyFixed;

			label.Parent = new VerticalStackLayout();

			Assert.False(label.IsSet(StructuredItemsView.IsItemTemplateRootProperty));
			Assert.Equal(LayoutConstraint.None, label.ComputedConstraint);
			Assert.Equal(100, label.WidthRequest);
			Assert.Equal(LayoutConstraint.HorizontallyFixed, label.Constraint);
		}

		[Fact]
		public void InvalidateMeasureWhenTextChangesOnTruncatedMultiLineLabelWithFixedWidth()
		{
			var label = new Label { WidthRequest = 100, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 2, Text = "Foo" };

			bool fired = false;
			label.MeasureInvalidated += (sender, args) => fired = true;

			label.Text = "A longer text that may need a second line";

			Assert.True(fired);
		}

		[Fact]
		public void TextChangeOnTruncatedSingleLineLabelWithFixedWidthDoesNotInvalidateMeasure()
		{
			var label = new Label { WidthRequest = 100, LineBreakMode = LineBreakMode.TailTruncation, Text = "Foo" };

			bool fired = false;
			label.MeasureInvalidated += (sender, args) => fired = true;

			label.Text = "Bar";

			Assert.False(fired);
		}

		[Fact]
		public void AssignedToFontSizeDouble()
		{
			var label = new Label();

			label.FontSize = 10.7;
			Assert.Equal(10.7, label.FontSize);
		}

		[Fact]
		public void LabelResizesWhenFontChanges()
		{
			var label = MockPlatformSizeService.Sub<Label>((ve, w, h) =>
			{
				var l = (Label)ve;
				return new SizeRequest(new Size(l.FontSize, l.FontSize));
			});

			Assert.Equal(label.FontSize, label.Measure(double.PositiveInfinity, double.PositiveInfinity, MeasureFlags.None).Request.Width);

			bool fired = false;

			label.MeasureInvalidated += (sender, args) =>
			{
				Assert.Equal(25, label.Measure(double.PositiveInfinity, double.PositiveInfinity, MeasureFlags.None).Request.Width);
				fired = true;
			};


			label.FontSize = 25;

			Assert.True(fired);
		}

		[Fact]
		public void FontSizeConverterTests()
		{
			var converter = new FontSizeConverter();
			Assert.Equal(12d, converter.ConvertFromInvariantString("12"));
			Assert.Equal(10.7, converter.ConvertFromInvariantString("10.7"));
		}

		[Fact]
		public void FontSizeConverterRejectsNamedSize()
		{
			var error = Assert.Throws<InvalidOperationException>(() => new FontSizeConverter().ConvertFromInvariantString("Large"));
			Assert.Contains("Use a numeric font size instead", error.Message, StringComparison.Ordinal);
		}

		[Theory]
		[InlineData("Large")]
		[InlineData("large")]
		public void ExtendedFontSizeConverterRejectsNamedSize(string value)
		{
			IExtendedTypeConverter converter = new FontSizeConverter();
			var services = new Microsoft.Maui.Controls.StyleSheets.StyleSheetServiceProvider(new Label(), Label.FontSizeProperty);
			Assert.Equal(10.7, converter.ConvertFromInvariantString("10.7", services));
			var error = Assert.Throws<InvalidOperationException>(() => converter.ConvertFromInvariantString(value, services));
			Assert.Contains("Use a numeric font size instead", error.Message, StringComparison.Ordinal);
		}

		[Fact]
		public void FontSizeCanBeSetFromStyle()
		{
			var label = new Label();

			Assert.Equal(label.GetDefaultFontSize(), label.FontSize);

			label.SetValue(Label.FontSizeProperty, 1.0, new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));
			Assert.Equal(1.0, label.FontSize);
		}

		[Fact]
		public void ManuallySetFontSizeNotOverridenByStyle()
		{
			var label = new Label();
			Assert.Equal(label.FontSize, label.GetDefaultFontSize());

			label.SetValue(Label.FontSizeProperty, 2.0);
			Assert.Equal(2.0, label.FontSize);

			label.SetValue(Label.FontSizeProperty, 1.0, new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));
			Assert.Equal(2.0, label.FontSize);
		}

		[Fact]
		public void DefaultFontSizeComesFromNearestAncestorWithMauiContext()
		{
			var label = new Label();
			var layout = new StackLayout { label };
			var page = new ContentPage { Content = layout };

			Assert.Equal(0d, label.GetDefaultFontSize());

			var handler = new PageHandlerStub();
			handler.SetMauiContext(new MauiContext(new MockServiceProvider()));
			page.Handler = handler;

			Assert.Equal(new MockFontManager().DefaultFontSize, label.GetDefaultFontSize());
			Assert.Equal(new MockFontManager().DefaultFontSize, label.FontSize);
		}

		class PageHandlerStub : ViewHandler<ContentPage, object>
		{
			public PageHandlerStub() : base(new PropertyMapper<IView>())
			{
			}

			protected override object CreatePlatformView() => new object();
		}

		[Fact]
		public void ManuallySetFontSizeNotOverridenByFontSetInStyle()
		{
			var label = new Label();
			Assert.Equal(label.FontSize, label.GetDefaultFontSize());

			label.SetValue(Label.FontSizeProperty, 2.0);
			Assert.Equal(2.0, label.FontSize);
		}

		[Fact]
		public void EntryCellXAlignBindingMatchesHorizontalTextAlignmentBinding()
		{
			var vm = new ViewModel();
			vm.HorizontalAlignment = TextAlignment.Center;

			var labelHorizontalTextAlignment = new Label() { BindingContext = vm };
			labelHorizontalTextAlignment.SetBinding(Label.HorizontalTextAlignmentProperty, new Binding("HorizontalAlignment"));

			Assert.Equal(TextAlignment.Center, labelHorizontalTextAlignment.HorizontalTextAlignment);

			vm.HorizontalAlignment = TextAlignment.End;

			Assert.Equal(TextAlignment.End, labelHorizontalTextAlignment.HorizontalTextAlignment);
		}

		[Fact]
		public void EntryCellYAlignBindingMatchesVerticalTextAlignmentBinding()
		{
			var vm = new ViewModel();
			vm.VerticalAlignment = TextAlignment.Center;

			var labelVerticalTextAlignment = new Label() { BindingContext = vm };
			labelVerticalTextAlignment.SetBinding(Label.VerticalTextAlignmentProperty, new Binding("VerticalAlignment"));

			Assert.Equal(TextAlignment.Center, labelVerticalTextAlignment.VerticalTextAlignment);

			vm.VerticalAlignment = TextAlignment.End;

			Assert.Equal(TextAlignment.End, labelVerticalTextAlignment.VerticalTextAlignment);
		}

		[Fact]
		public void OriginalLabelTextNotUpdatingAfterBindingIsSet()
		{
			var label = new Label() { Text = "sassifrass" };
			label.BindingContext = 1;
			label.SetBinding(Label.TextProperty, ".");
			Assert.Equal("1", label.Text);
		}

		sealed class ViewModel : INotifyPropertyChanged
		{
			TextAlignment horizontalAlignment;
			TextAlignment verticalAlignment;

			public TextAlignment HorizontalAlignment
			{
				get { return horizontalAlignment; }
				set
				{
					horizontalAlignment = value;
					OnPropertyChanged();
				}
			}

			public TextAlignment VerticalAlignment
			{
				get { return verticalAlignment; }
				set
				{
					verticalAlignment = value;
					OnPropertyChanged();
				}
			}

			public event PropertyChangedEventHandler PropertyChanged;

			void OnPropertyChanged([CallerMemberName] string propertyName = null)
			{
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
			}
		}

		// A shared FormattedString must not prevent Label GC after the Label's handler is disconnected.

		[Fact]
		public void SharedFormattedStringDoesNotPreventLabelGC()
		{
			var sharedFs = new FormattedString();
			sharedFs.Spans.Add(new Span { Text = "Hello " });
			sharedFs.Spans.Add(new Span { Text = "World", FontAttributes = FontAttributes.Bold });

			var weakRef = CreateLabelWithSharedFormattedString(sharedFs);

			RunGCLoop();

			Assert.False(weakRef.IsAlive,
				"Label should be GC-eligible after handler disconnect even when a shared FormattedString is still alive.");
			GC.KeepAlive(sharedFs);
		}

		[Fact]
		public void SharedFormattedStringWithGestureSpansDoesNotPreventLabelGC()
		{
			// Span gesture notifications must not keep a label alive through a shared span.
			var sharedFs = new FormattedString();
			var span = new Span { Text = "Tap me" };
			span.GestureRecognizers.Add(new TapGestureRecognizer());
			sharedFs.Spans.Add(span);

			var weakRef = CreateLabelWithSharedFormattedString(sharedFs);

			RunGCLoop();

			Assert.False(weakRef.IsAlive,
				"Label should be GC-eligible even when shared FormattedString has spans with gesture recognizers.");
			GC.KeepAlive(sharedFs);
		}

		[Fact]
		public void MultipleLabelsWithSharedFormattedStringAreAllGCEligible()
		{
			var sharedFs = new FormattedString();
			sharedFs.Spans.Add(new Span { Text = "Shared text" });

			var weakRefs = CreateMultipleLabelsWithSharedFormattedString(sharedFs, count: 5);

			RunGCLoop();

			for (int i = 0; i < weakRefs.Length; i++)
			{
				Assert.False(weakRefs[i].IsAlive,
					$"Label[{i}] should be GC-eligible after handler disconnect even when a shared FormattedString is still alive.");
			}
			GC.KeepAlive(sharedFs);
		}

		[Fact]
		public void LiveLabelIsNotCollectedWhenHandlerStillAttached()
		{
			// Sanity check: a Label whose handler is still attached must NOT be collected.
			var sharedFs = new FormattedString();
			sharedFs.Spans.Add(new Span { Text = "Shared" });

			var liveLabel = new Label { FormattedText = sharedFs };
			liveLabel.Handler = new HandlerStub();
			var liveRef = new WeakReference(liveLabel);

			var deadRef = CreateLabelWithSharedFormattedString(sharedFs);

			RunGCLoop();

			Assert.False(deadRef.IsAlive, "Disconnected Label should be collected.");
			Assert.True(liveRef.IsAlive, "Label still attached to a handler must NOT be collected.");
			GC.KeepAlive(liveLabel);
		}

		// Runs multiple GC cycles to improve collection reliability across GC generations.
		static void RunGCLoop(int iterations = 3)
		{
			for (int i = 0; i < iterations; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
			}
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateLabelWithSharedFormattedString(FormattedString sharedFs)
		{
			var label = new Label { FormattedText = sharedFs };
			// Simulate full page lifecycle: attach handler (page push) then disconnect (page pop).
			label.Handler = new HandlerStub();
			label.Handler = null;
			return new WeakReference(label);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference[] CreateMultipleLabelsWithSharedFormattedString(FormattedString sharedFs, int count)
		{
			var refs = new WeakReference[count];
			for (int i = 0; i < count; i++)
			{
				var label = new Label { FormattedText = sharedFs };
				label.Handler = new HandlerStub();
				label.Handler = null;
				refs[i] = new WeakReference(label);
			}
			return refs;
		}

		[Fact]
		public void PlainFormattedTextDoesNotCreateSpanGestureCollections()
		{
			var collection = typeof(GestureElement).GetField("_gestureRecognizers", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(collection);
			var span = new Span { Text = "plain" };
			var label = new Label { FormattedText = new FormattedString { Spans = { span } }, BindingContext = new object() };

			Assert.False(label.HasSpanGestureRecognizers());
			Assert.Empty(label.GetChildElements(Point.Zero));
			Assert.Null(collection.GetValue(span));

			var recognizers = span.GestureRecognizers;
			var tap = new TapGestureRecognizer();
			recognizers.Add(tap);
			Assert.Same(recognizers, collection.GetValue(span));
			Assert.Same(label.BindingContext, tap.BindingContext);
			Assert.Same(tap, Assert.IsType<ChildGestureRecognizer>(Assert.Single(((IGestureController)label).CompositeGestureRecognizers)).GestureRecognizer);
		}

		[Fact]
		public void DetachingFromSharedSpanPrunesCollectedListeners()
		{
			var span = new Span();
			var formatted = new FormattedString { Spans = { span } };
			var label = new Label { FormattedText = formatted };
			var collectedLabels = CreateMultipleLabelsWithSharedFormattedString(formatted, count: 3);

			RunGCLoop();
			Assert.All(collectedLabels, weakRef => Assert.False(weakRef.IsAlive));

			label.FormattedText = null;
			var listeners = typeof(Span).GetField("_gestureListeners", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(listeners);
			Assert.Null(listeners.GetValue(span));
			GC.KeepAlive(formatted);
		}

		[Fact]
		public void BindingContextChangeReportsSpanChangesAsOneFormattedTextChange()
		{
			var first = new Span();
			first.SetBinding(Span.TextProperty, "First");
			var second = new Span();
			second.SetBinding(Span.TextProperty, "Second");
			var label = new Label { FormattedText = new FormattedString { Spans = { first, second } } };
			label.BindingContext = new { First = "a", Second = "b" };

			int changing = 0, changed = 0;
			string textWhenChanged = null;
			label.PropertyChanging += (_, args) =>
			{
				if (args.PropertyName == nameof(Label.FormattedText))
					changing++;
			};
			label.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Label.FormattedText))
				{
					changed++;
					textWhenChanged = first.Text + second.Text;
				}
			};

			label.BindingContext = new { First = "c", Second = "d" };

			Assert.Equal(1, changing);
			Assert.Equal(1, changed);
			Assert.Equal("cd", textWhenChanged);

			label.BindingContext = new { First = "c", Second = "d" };

			Assert.Equal(1, changed);

			second.Text = "e";

			Assert.Equal(2, changing);
			Assert.Equal(2, changed);
		}

		[Fact]
		public void CanClearFirstFormattedTextDuringPropertyChanged()
		{
			var label = new Label();
			label.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Label.FormattedText) && label.FormattedText is not null)
					label.ClearValue(Label.FormattedTextProperty);
			};

			label.FormattedText = new FormattedString { Spans = { new Span() } };

			Assert.Null(label.FormattedText);
		}

		[Fact]
		public void SharedSpanGestureChangesReachEachAttachedLabel()
		{
			var span = new Span();
			var formatted = new FormattedString { Spans = { span } };
			var first = new Label { FormattedText = formatted };
			var second = new Label { FormattedText = formatted };
			var third = new Label { FormattedText = new FormattedString { Spans = { span } } };
			var firstGestures = ((IGestureController)first).CompositeGestureRecognizers;
			var secondGestures = ((IGestureController)second).CompositeGestureRecognizers;
			var thirdGestures = ((IGestureController)third).CompositeGestureRecognizers;

			span.GestureRecognizers.Add(new TapGestureRecognizer());
			Assert.Single(firstGestures);
			Assert.Single(secondGestures);
			Assert.Single(thirdGestures);

			first.FormattedText = null;
			var replacement = new TapGestureRecognizer();
			span.GestureRecognizers[0] = replacement;
			Assert.Empty(firstGestures);
			Assert.Same(replacement, Assert.IsType<ChildGestureRecognizer>(Assert.Single(secondGestures)).GestureRecognizer);
			Assert.Same(replacement, Assert.IsType<ChildGestureRecognizer>(Assert.Single(thirdGestures)).GestureRecognizer);

			span.GestureRecognizers.Clear();
			Assert.Empty(secondGestures);
			Assert.Empty(thirdGestures);
		}

		[Fact]
		public void HasSpanGestureRecognizersTracksSpanRecognizers()
		{
			var span = new Span { Text = "tap" };
			var label = new Label { FormattedText = new FormattedString { Spans = { new Span { Text = "plain" }, span } } };

			Assert.False(label.HasSpanGestureRecognizers());

			var tap = new TapGestureRecognizer();
			span.GestureRecognizers.Add(tap);
			Assert.True(label.HasSpanGestureRecognizers());

			span.GestureRecognizers.Remove(tap);
			Assert.False(label.HasSpanGestureRecognizers());
		}
	}
}
