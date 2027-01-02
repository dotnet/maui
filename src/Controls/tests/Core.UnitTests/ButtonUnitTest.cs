using System;
using Microsoft.Maui.Handlers;
using Xunit;
using static Microsoft.Maui.Controls.Core.UnitTests.VisualStateTestHelpers;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class ButtonUnitTest : VisualElementCommandSourceTests<Button>
	{
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void UnsetTextAlignmentKeepsInheritedMapping(bool horizontal)
		{
			var property = horizontal ? Button.HorizontalTextAlignmentProperty : Button.VerticalTextAlignmentProperty;
			var other = horizontal ? Button.VerticalTextAlignmentProperty : Button.HorizontalTextAlignmentProperty;
			var calls = 0;
			var otherCalls = 0;
			var textMapper = new PropertyMapper<ITextButton, IButtonHandler>();
			var viewMapper = new PropertyMapper<IView, IViewHandler>();
			textMapper.AppendToMapping(property.PropertyName, (handler, button) => calls++);
			viewMapper.AppendToMapping(other.PropertyName, (handler, button) => otherCalls++);
			var mapper = new PropertyMapper<IButton, IButtonHandler>(textMapper, viewMapper).WithFrameworkMappingsSealed();
			Button.RemapTextAlignment(mapper);

			var button = new Button { Text = "Title" };
			button.Handler = new ButtonHandlerStub(mapper);
			Assert.True(calls > 0);
			Assert.True(otherCalls > 0);
			calls = otherCalls = 0;
			button.SetValue(property, TextAlignment.Center);
			button.Handler.UpdateValue(property.PropertyName);
			button.Handler.UpdateValue(other.PropertyName);
			Assert.Equal(0, calls);
			Assert.True(otherCalls > 0);
			button.ClearValue(property);
			Assert.True(calls > 0);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void UnsetTextAlignmentKeepsLateInheritedMapping(bool fromTextMapper)
		{
			var textMapper = new PropertyMapper<ITextButton, IButtonHandler>();
			var viewMapper = new PropertyMapper<IView, IViewHandler>();
			var mapper = new PropertyMapper<IButton, IButtonHandler>(textMapper, viewMapper).WithFrameworkMappingsSealed();
			Button.RemapTextAlignment(mapper);

			var button = new Button { Text = "Title", Handler = new ButtonHandlerStub(mapper) };
			foreach (var property in new[] { Button.HorizontalTextAlignmentProperty, Button.VerticalTextAlignmentProperty })
			{
				var calls = 0;
				if (fromTextMapper)
					textMapper.AppendToMapping(property.PropertyName, (handler, view) => calls++);
				else
					viewMapper.AppendToMapping(property.PropertyName, (handler, view) => calls++);

				button.Handler.UpdateValue(property.PropertyName);
				Assert.Equal(1, calls);
				button.SetValue(property, TextAlignment.Center);
				Assert.Equal(1, calls);
				button.ClearValue(property);
				Assert.Equal(2, calls);
			}
		}

		[Fact]
		public void TextAlignmentChildCustomizationCapturesParentAtRegistration()
		{
			const string key = nameof(Button.HorizontalTextAlignment);
			var inherited = 0;
			var late = 0;
			var local = 0;
			var parent = new PropertyMapper<ITextButton, IButtonHandler>();
			var mapper = new PropertyMapper<IButton, IButtonHandler>(parent).WithFrameworkMappingsSealed();
			Button.RemapTextAlignment(mapper);

			var button = new Button { Text = "Title", Handler = new ButtonHandlerStub(mapper) };
			parent.AppendToMapping(key, (handler, view) => inherited++);
			mapper.AppendToMapping(key, (handler, view) => local++);
			parent.AppendToMapping(key, (handler, view) => late++);

			button.Handler.UpdateValue(key);
			Assert.Equal(1, inherited);
			Assert.Equal(1, local);
			Assert.Equal(0, late);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void TextAlignmentDescendantCapturesAncestorAtRegistration(bool horizontal)
		{
			var key = horizontal ? nameof(Button.HorizontalTextAlignment) : nameof(Button.VerticalTextAlignment);
			var calls = "";
			var ancestor = new PropertyMapper<ITextButton, IButtonHandler>();
			var mapper = new PropertyMapper<IButton, IButtonHandler>(ancestor).WithFrameworkMappingsSealed();
			var custom = new PropertyMapper<Button, IButtonHandler>(mapper);
			Button.RemapTextAlignment(mapper);
			ancestor.AppendToMapping(key, (_, _) => calls += "A");
			custom.AppendToMapping(key, (_, _) => calls += "C");
			ancestor.AppendToMapping(key, (_, _) => calls += "B");

			var customButton = new Button { Text = "Title", Handler = new ButtonHandlerStub(custom) };
			var defaultButton = new Button { Text = "Title", Handler = new ButtonHandlerStub(mapper) };
			calls = "";
			customButton.Handler.UpdateValue(key);
			Assert.Equal("AC", calls);
			calls = "";
			defaultButton.Handler.UpdateValue(key);
			Assert.Equal("AB", calls);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void NonControlsButtonStillReachesInheritedTextAlignmentMapping(bool horizontal)
		{
			var key = horizontal ? nameof(Button.HorizontalTextAlignment) : nameof(Button.VerticalTextAlignment);
			var calls = 0;
			var textMapper = new PropertyMapper<ITextButton, IButtonHandler>();
			textMapper.AppendToMapping(key, (handler, view) => calls++);
			var mapper = new PropertyMapper<IButton, IButtonHandler>(textMapper).WithFrameworkMappingsSealed();
			Button.RemapTextAlignment(mapper);

			var view = NSubstitute.Substitute.For<IButton, ITextButton>();
			mapper.UpdateProperty(new ButtonHandlerStub(mapper), view, key);
			Assert.Equal(1, calls);
		}

		class ButtonHandlerStub : ButtonHandler
		{
			public ButtonHandlerStub(IPropertyMapper mapper) : base(mapper)
			{
			}

			protected override object CreatePlatformView() => new object();
		}

		[Fact]
		public void TextAlignmentDefaultsAreNotExplicit()
		{
			var button = new Button();
			Assert.Equal(TextAlignment.Center, button.HorizontalTextAlignment);
			Assert.Equal(TextAlignment.Center, button.VerticalTextAlignment);
			Assert.False(button.IsSetExplicitly(Button.HorizontalTextAlignmentProperty));
			Assert.False(button.IsSetExplicitly(Button.VerticalTextAlignmentProperty));
			Assert.IsAssignableFrom<ITextAlignment>(button);
		}

		[Theory]
		[InlineData(TextAlignment.Start)]
		[InlineData(TextAlignment.Center)]
		[InlineData(TextAlignment.End)]
		public void TextAlignmentCanBeSetAndCleared(TextAlignment alignment)
		{
			var button = new Button
			{
				HorizontalTextAlignment = alignment,
				VerticalTextAlignment = alignment
			};
			Assert.Equal(alignment, button.HorizontalTextAlignment);
			Assert.Equal(alignment, button.VerticalTextAlignment);
			Assert.True(button.IsSetExplicitly(Button.HorizontalTextAlignmentProperty));
			Assert.True(button.IsSetExplicitly(Button.VerticalTextAlignmentProperty));

			button.ClearValue(Button.HorizontalTextAlignmentProperty);
			button.ClearValue(Button.VerticalTextAlignmentProperty);
			Assert.False(button.IsSetExplicitly(Button.HorizontalTextAlignmentProperty));
			Assert.False(button.IsSetExplicitly(Button.VerticalTextAlignmentProperty));
		}

		[Theory]
		[InlineData((TextAlignment)(-1))]
		[InlineData((TextAlignment)100)]
		public void UnsupportedTextAlignmentIsRejected(TextAlignment alignment)
		{
			var button = new Button
			{
				HorizontalTextAlignment = TextAlignment.Start,
				VerticalTextAlignment = TextAlignment.End
			};
			button.HorizontalTextAlignment = alignment;
			button.VerticalTextAlignment = alignment;
			Assert.Equal(TextAlignment.Start, button.HorizontalTextAlignment);
			Assert.Equal(TextAlignment.End, button.VerticalTextAlignment);
		}

		[Fact]
		public void JustifyIsSupportedOnlyForHorizontalAlignment()
		{
			var button = new Button
			{
				HorizontalTextAlignment = TextAlignment.Justify,
				VerticalTextAlignment = TextAlignment.End
			};
			Assert.Equal(TextAlignment.Justify, button.HorizontalTextAlignment);
			Assert.True(button.IsSetExplicitly(Button.HorizontalTextAlignmentProperty));

			button.VerticalTextAlignment = TextAlignment.Justify;
			Assert.Equal(TextAlignment.End, button.VerticalTextAlignment);
			Assert.Equal(TextAlignment.Justify, button.HorizontalTextAlignment);

			button.ClearValue(Button.HorizontalTextAlignmentProperty);
			Assert.Equal(TextAlignment.Center, button.HorizontalTextAlignment);
			Assert.False(button.IsSetExplicitly(Button.HorizontalTextAlignmentProperty));
			Assert.Equal(TextAlignment.End, button.VerticalTextAlignment);
		}

		[Fact]
		public void AlignmentBindingAndStyleCanBeRemoved()
		{
			var source = new Button { HorizontalTextAlignment = TextAlignment.End };
			var button = new Button();
			button.SetBinding(Button.HorizontalTextAlignmentProperty,
				new Binding(nameof(Button.HorizontalTextAlignment), source: source));
			Assert.Equal(TextAlignment.End, button.HorizontalTextAlignment);
			source.HorizontalTextAlignment = TextAlignment.Center;
			Assert.Equal(TextAlignment.Center, button.HorizontalTextAlignment);
			Assert.True(button.IsSetExplicitly(Button.HorizontalTextAlignmentProperty));
			button.RemoveBinding(Button.HorizontalTextAlignmentProperty);
			source.HorizontalTextAlignment = TextAlignment.Start;
			Assert.Equal(TextAlignment.Center, button.HorizontalTextAlignment);

			button.Style = new Style(typeof(Button))
			{
				Setters = { new Setter { Property = Button.VerticalTextAlignmentProperty, Value = TextAlignment.Center } }
			};
			Assert.True(button.IsSetExplicitly(Button.VerticalTextAlignmentProperty));
			button.Style = null;
			Assert.False(button.IsSetExplicitly(Button.VerticalTextAlignmentProperty));
		}

		[Fact]
		public void SettingAndClearingCenterUpdatesHandler()
		{
			var button = new Button();
			var handler = new AlignmentRecordingHandler();
			button.Handler = handler;
			var updates = handler.Updates;
			button.HorizontalTextAlignment = TextAlignment.Center;
			Assert.True(handler.Updates > updates);
			Assert.True(handler.HorizontalIsExplicit);
			updates = handler.Updates;
			button.ClearValue(Button.HorizontalTextAlignmentProperty);
			Assert.True(handler.Updates > updates);
			Assert.False(handler.HorizontalIsExplicit);
		}

		class AlignmentRecordingHandler : Microsoft.Maui.Handlers.ViewHandler<IButton, object>
		{
			public int Updates { get; private set; }
			public bool HorizontalIsExplicit { get; private set; }

			public AlignmentRecordingHandler() : base(new PropertyMapper<Button, AlignmentRecordingHandler>
			{
				[nameof(Button.HorizontalTextAlignment)] = (handler, button) =>
				{
					handler.Updates++;
					handler.HorizontalIsExplicit = button.IsSetExplicitly(Button.HorizontalTextAlignmentProperty);
				}
			})
			{
			}

			protected override object CreatePlatformView() => new object();
		}

		[Fact]
		public void MeasureInvalidatedOnTextChange()
		{
			var button = new Button();

			bool fired = false;
			button.MeasureInvalidated += (sender, args) => fired = true;

			button.Text = "foo";
			Assert.True(fired);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void TestClickedvent(bool isEnabled)
		{
			var view = new Button()
			{
				IsEnabled = isEnabled,
			};

			bool activated = false;
			view.Clicked += (sender, e) => activated = true;

			((IButtonController)view).SendClicked();

			Assert.True(activated == isEnabled ? true : false);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void TestPressedEvent(bool isEnabled)
		{
			var view = new Button()
			{
				IsEnabled = isEnabled,
			};

			bool pressed = false;
			view.Pressed += (sender, e) => pressed = true;

			((IButtonController)view).SendPressed();

			Assert.True(pressed == isEnabled ? true : false);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void TestReleasedEvent(bool isEnabled)
		{
			var view = new Button()
			{
				IsEnabled = isEnabled,
			};

			bool released = false;
			view.Released += (sender, e) => released = true;

			((IButtonController)view).SendReleased();

			// Released should always fire, even if the button is disabled
			// Otherwise, a press which disables a button will leave it in the
			// Pressed state forever
			Assert.True(released);
		}

		protected override Button CreateSource()
		{
			return new Button();
		}

		protected override void Activate(Button source)
		{
			((IButtonController)source).SendClicked();
		}

		protected override BindableProperty IsEnabledProperty
		{
			get { return Button.IsEnabledProperty; }
		}

		protected override BindableProperty CommandProperty
		{
			get { return Button.CommandProperty; }
		}

		protected override BindableProperty CommandParameterProperty
		{
			get { return Button.CommandParameterProperty; }
		}


		[Fact]
		public void TestBindingContextPropagation()
		{
			var context = new object();
			var button = new Button();
			button.BindingContext = context;
			var source = new FileImageSource();
			button.ImageSource = source;
			Assert.Same(context, source.BindingContext);

			button = new Button();
			source = new FileImageSource();
			button.ImageSource = source;
			button.BindingContext = context;
			Assert.Same(context, source.BindingContext);
		}

		[Fact]
		public void TestImageSourcePropertiesChangedTriggerResize()
		{
			var source = new FileImageSource();
			var button = new Button { ImageSource = source };
			bool fired = false;
			button.MeasureInvalidated += (sender, e) => fired = true;
			Assert.Null(source.File);
			source.File = "foo.png";
			Assert.NotNull(source.File);
			Assert.True(fired);
		}

		[Fact]
		public void ImageSourceChangeDoesNotTriggerResizeWhenWidthAndHeightExplicit()
		{
			var button = new Button
			{
				ImageSource = "File0.png",
				WidthRequest = 20,
				HeightRequest = 20
			};

			int preferredSizeChanged = 0;
			button.MeasureInvalidated += (sender, args) => preferredSizeChanged++;

			button.ImageSource = "File1.png";

			Assert.Equal("File1.png", ((FileImageSource)button.ImageSource).File);
			Assert.Equal(0, preferredSizeChanged);
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public void ImageSourceChangeTriggersResizeWhenExplicitButLayoutAlignmentIsNotFill(bool setHorizontalCenter, bool setVerticalCenter)
		{
			var button = new Button
			{
				ImageSource = "File0.png",
				WidthRequest = 20,
				HeightRequest = 20
			};

			if (setHorizontalCenter)
				button.HorizontalOptions = LayoutOptions.Center;

			if (setVerticalCenter)
				button.VerticalOptions = LayoutOptions.Center;

			int preferredSizeChanged = 0;
			button.MeasureInvalidated += (sender, args) => preferredSizeChanged++;

			button.ImageSource = "File1.png";

			Assert.Equal("File1.png", ((FileImageSource)button.ImageSource).File);
			Assert.Equal(1, preferredSizeChanged);
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public void ImageSourceChangeTriggersResizeWhenWidthOrHeightIsImplicit(bool setWidth, bool setHeight)
		{
			var button = new Button { ImageSource = "File0.png" };

			if (setWidth)
				button.WidthRequest = 20;

			if (setHeight)
				button.HeightRequest = 20;

			int preferredSizeChanged = 0;
			button.MeasureInvalidated += (sender, args) => preferredSizeChanged++;

			button.ImageSource = "File1.png";

			Assert.Equal("File1.png", ((FileImageSource)button.ImageSource).File);
			Assert.Equal(1, preferredSizeChanged);
		}

		[Fact]
		public void FileImageSourcePropertiesChangedDoesNotTriggerResizeWhenWidthAndHeightExplicit()
		{
			var source = new FileImageSource();
			var button = new Button
			{
				ImageSource = source,
				WidthRequest = 20,
				HeightRequest = 20
			};
			bool fired = false;
			button.MeasureInvalidated += (sender, e) => fired = true;

			Assert.Null(source.File);
			source.File = "foo.png";

			Assert.NotNull(source.File);
			Assert.False(fired);
		}

		[Fact]
		public void AssignToFontFamilyUpdatesFont()
		{
			var button = new Button();

			button.FontFamily = "CrazyFont";
			Assert.Equal((button as ITextStyle).Font, Font.OfSize("CrazyFont", button.FontSize));
		}

		[Fact]
		public void AssignToFontSizeUpdatesFont()
		{
			var button = new Button();

			button.FontSize = 1000;
			Assert.Equal((button as ITextStyle).Font, Font.SystemFontOfSize(1000));
		}

		[Fact]
		public void AssignToFontAttributesUpdatesFont()
		{
			var button = new Button();

			button.FontAttributes = FontAttributes.Italic | FontAttributes.Bold;
			Assert.Equal((button as ITextStyle).Font, Font.SystemFontOfSize(button.FontSize, FontWeight.Bold, FontSlant.Italic));
		}

		[Fact]
		public void ButtonContentLayoutTypeConverterTest()
		{
			var converter = new Button.ButtonContentTypeConverter();
			Assert.True(converter.CanConvertFrom(typeof(string)));

			AssertButtonContentLayoutsEqual(new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 10), converter.ConvertFromInvariantString("left,10"));
			AssertButtonContentLayoutsEqual(new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Right, 10), converter.ConvertFromInvariantString("right"));
			AssertButtonContentLayoutsEqual(new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Top, 20), converter.ConvertFromInvariantString("top,20"));
			AssertButtonContentLayoutsEqual(new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 15), converter.ConvertFromInvariantString("15"));
			AssertButtonContentLayoutsEqual(new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Bottom, 0), converter.ConvertFromInvariantString("Bottom, 0"));

			Assert.Throws<InvalidOperationException>(() => converter.ConvertFromInvariantString(""));
		}

		[Fact]
		public void ButtonClickWhenCommandCanExecuteFalse()
		{
			bool invoked = false;
			var button = new Button()
			{
				Command = new Command(() => invoked = true
				, () => false),
			};

			(button as IButtonController)
				?.SendClicked();

			Assert.False(invoked);
		}

		[Fact]
		public void ButtonCornerRadiusSetToFive()
		{
			var button = new Button();

			button.CornerRadius = 25;
			Assert.Equal(new CornerRadius(25), button.CornerRadius);

			button.CornerRadius = 5;
			Assert.Equal(new CornerRadius(5), button.CornerRadius);
		}

		private void AssertButtonContentLayoutsEqual(Button.ButtonContentLayout layout1, object layout2)
		{
			var bcl = (Button.ButtonContentLayout)layout2;

			Assert.Equal(layout1.Position, bcl.Position);
			Assert.Equal(layout1.Spacing, bcl.Spacing);
		}

		[Fact]
		public void PressedVisualState()
		{
			var vsgList = CreateTestStateGroups();
			var stateGroup = vsgList[0];
			var element = new Button();
			VisualStateManager.SetVisualStateGroups(element, vsgList);

			element.SendPressed();
			Assert.Equal(PressedStateName, stateGroup.CurrentState.Name);

			element.SendReleased();
			Assert.NotEqual(PressedStateName, stateGroup.CurrentState.Name);
		}
	}
}
