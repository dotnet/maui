using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	[Category("RadioButton")]
	public class RadioButtonTemplateTests : BaseTestFixture
	{
		[Theory]
		[InlineData(5, "5")]
		[InlineData(DayOfWeek.Saturday, "Saturday")]
		public void DefaultTemplateDisplaysNonViewContentAsText(object content, string expectedText)
		{
			var radioButton = new RadioButton
			{
				Content = content,
				ControlTemplate = RadioButton.DefaultTemplate
			};
			var presenter = Assert.Single(radioButton.GetVisualTreeDescendants().OfType<ContentPresenter>());

			Assert.Equal(expectedText, Assert.IsAssignableFrom<Label>(presenter.Content).Text);
			Assert.Same(content, radioButton.Content);

			radioButton.Content = null;

			Assert.Null(presenter.Content);
		}

		public class BorderStyleCases : IEnumerable<object[]>
		{
			public IEnumerator<object[]> GetEnumerator()
			{
				yield return new object[] { Border.VerticalOptionsProperty, LayoutOptions.End };
				yield return new object[] { Border.HorizontalOptionsProperty, LayoutOptions.End };
				yield return new object[] { Border.StrokeProperty, Colors.Magenta };
				yield return new object[] { Border.StrokeShapeProperty, new RoundRectangle() };
				yield return new object[] { Border.StrokeThicknessProperty, new Thickness(1, 2, 3, 4) };
			}

			IEnumerator IEnumerable.GetEnumerator()
			{
				return GetEnumerator();
			}
		}

		[ClassData(typeof(BorderStyleCases))]
		[Theory(DisplayName = "Border Style properties should not affect RadioButton")]
		public void RadioButtonIgnoresBorderStyleProperties(BindableProperty property, object value)
		{
			var implicitBorderStyle = new Style(typeof(Border));
			implicitBorderStyle.Setters.Add(new Setter() { Property = property, Value = value });

			var page = new ContentPage();
			page.Resources.Add(implicitBorderStyle);

			var radioButton = new RadioButton() { ControlTemplate = RadioButton.DefaultTemplate };
			page.Content = radioButton;

			var root = (radioButton as IControlTemplated)?.TemplateRoot as Border;

			Assert.NotNull(root);
			Assert.NotEqual(value, root.GetValue(property));
		}

		class RadioButtonStyleCases : IEnumerable<object[]>
		{
			public IEnumerator<object[]> GetEnumerator()
			{
				yield return new object[] { RadioButton.VerticalOptionsProperty, LayoutOptions.End };
				yield return new object[] { RadioButton.HorizontalOptionsProperty, LayoutOptions.End };
			}

			IEnumerator IEnumerable.GetEnumerator()
			{
				return GetEnumerator();
			}
		}

		[ClassData(typeof(RadioButtonStyleCases))]
		[Theory(DisplayName = "RadioButton Style properties should affect RadioButton")]
		public void RadioButtonStyleSetsPropertyOnTemplateRoot(BindableProperty property, object value)
		{
			var radioButtonStyle = new Style(typeof(RadioButton));
			radioButtonStyle.Setters.Add(new Setter() { Property = property, Value = value });

			var radioButton = new RadioButton() { ControlTemplate = RadioButton.DefaultTemplate, Style = radioButtonStyle };

			var root = (radioButton as IControlTemplated)?.TemplateRoot as Border;

			Assert.NotNull(root);
			Assert.Equal(root.GetValue(property), value);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void ClearingControlTemplateStopsUpdatingOutgoingVisualStateOnlyWhenOptedIn(bool cleanupEnabled)
		{
			var switchName = TemplateUtilities.DisconnectRemovedViewsSwitch;
			AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, cleanupEnabled);
			try
			{
				var root = new Label();
				var uncheckedState = new VisualState { Name = RadioButton.UncheckedVisualState };
				var checkedState = new VisualState { Name = RadioButton.CheckedVisualState };
				var group = new VisualStateGroup { Name = "CheckedStates" };
				group.States.Add(uncheckedState);
				group.States.Add(checkedState);
				VisualStateManager.SetVisualStateGroups(root, new VisualStateGroupList { group });
				var radioButton = new RadioButton { ControlTemplate = new ControlTemplate(() => root) };
				Assert.Same(uncheckedState, group.CurrentState);

				radioButton.ControlTemplate = null;
				radioButton.IsChecked = true;

				Assert.Same(cleanupEnabled ? uncheckedState : checkedState, group.CurrentState);
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		[Fact]
		public void TemplateFromAppLevelImplicitStyleAddsTapGestureToCompositeRecognizers()
		{
			// https://github.com/dotnet/maui/issues/14949
			// An application-level implicit style applies the ControlTemplate while the
			// RadioButton is still being constructed. The tap gesture added during
			// OnApplyTemplate must still end up in CompositeGestureRecognizers, which is
			// the collection the iOS/MacCatalyst gesture manager attaches to.
			ApplicationExtensions.CreateAndSetMockApplication();
			try
			{
				var implicitStyle = new Style(typeof(RadioButton));
				implicitStyle.Setters.Add(new Setter
				{
					Property = TemplatedView.ControlTemplateProperty,
					Value = new ControlTemplate(() => new Grid { new ContentPresenter() })
				});
				Application.Current.Resources.Add(implicitStyle);

				var radioButton = new RadioButton();

				Assert.NotNull(radioButton.ControlTemplate);
				var tapGesture = Assert.Single(radioButton.GestureRecognizers.OfType<TapGestureRecognizer>());
				var compositeTapGesture = Assert.Single(((IGestureController)radioButton).CompositeGestureRecognizers.OfType<TapGestureRecognizer>());
				Assert.Same(tapGesture, compositeTapGesture);
				Assert.Same(radioButton, tapGesture.Parent);
			}
			finally
			{
				Application.ClearCurrent();
			}
		}

		[Fact]
		public void ContentLabelFollowsFontAutoScalingEnabled()
		{
			var radioButton = new RadioButton
			{
				Content = "text",
				FontAutoScalingEnabled = false,
				ControlTemplate = RadioButton.DefaultTemplate
			};
			var label = radioButton.GetVisualTreeDescendants().OfType<Label>().Single();

			Assert.False(label.FontAutoScalingEnabled);

			radioButton.FontAutoScalingEnabled = true;

			Assert.True(label.FontAutoScalingEnabled);
		}

		[Fact]
		public void BorderSpecificRadioButtonStyleSetsPropertyOnTemplateRoot()
		{
			var borderColor = Colors.Magenta;
			var borderWidthProperty = 4.3;
			var cornerRadiusProperty = 5;
			var radioButtonStyle = new Style(typeof(RadioButton));

			radioButtonStyle.Setters.Add(new Setter() { Property = RadioButton.BorderColorProperty, Value = borderColor });
			radioButtonStyle.Setters.Add(new Setter() { Property = RadioButton.BorderWidthProperty, Value = borderWidthProperty });
			radioButtonStyle.Setters.Add(new Setter() { Property = RadioButton.CornerRadiusProperty, Value = cornerRadiusProperty });

			var radioButton = new RadioButton() { ControlTemplate = RadioButton.DefaultTemplate, Style = radioButtonStyle };
			var root = (radioButton as IControlTemplated)?.TemplateRoot as Border;

			Assert.NotNull(root);
			Assert.Equal(root.GetValue(Border.StrokeProperty), Brush.Magenta);
			Assert.Equal(root.GetValue(Border.StrokeThicknessProperty), borderWidthProperty);

			RoundRectangle rec = (RoundRectangle)root.StrokeShape;
			Assert.Equal(rec.CornerRadius, cornerRadiusProperty);
		}

		[Fact]
		public void DefaultTemplateBindsStringContentStyle()
		{
			var radioButton = new RadioButton
			{
				Content = "Choice",
				TextColor = Colors.Red,
				FontSize = 30,
				ControlTemplate = RadioButton.DefaultTemplate,
			};

			var border = Assert.IsType<Border>(((IControlTemplated)radioButton).TemplateRoot);
			var grid = Assert.IsType<Grid>(border.Content);
			var presenter = Assert.Single(grid.Children.OfType<ContentPresenter>());
			var label = Assert.IsAssignableFrom<Label>(presenter.Content);
			Assert.Equal("Choice", label.Text);
			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(30d, label.FontSize);

			radioButton.TextColor = Colors.Blue;
			radioButton.FontSize = 24;
			Assert.Equal(Colors.Blue, label.TextColor);
			Assert.Equal(24d, label.FontSize);
		}
	}
}
