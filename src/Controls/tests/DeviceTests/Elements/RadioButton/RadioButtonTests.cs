using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	[CollectionDefinition(nameof(RadioButtonTests), DisableParallelization = true)]
	public class RadioButtonTestsCollection { }

	[Collection(nameof(RadioButtonTests))]
	[Category(TestCategory.RadioButton)]
	public partial class RadioButtonTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task ClearingMountedTemplateRestoresContentAndDisconnectsTemplate()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<RadioButton, RadioButtonHandler>();
				handlers.AddHandler<Label, LabelHandler>();
				handlers.AddHandler<Border, BorderHandler>();
				handlers.AddHandler<Shape, ShapeViewHandler>();
				handlers.AddHandler<ContentPresenter, ContentViewHandler>();
				handlers.AddHandler<Grid, LayoutHandler>();
			}));

			const string content = "Untemplated content";
			var root = new Label { Text = "Template content" };
			var template = new ControlTemplate(() => root);
			var radioButton = new RadioButton
			{
				Content = content,
			};
#if ANDROID || IOS || MACCATALYST
			var source = new TemplateSource { Template = template };
			radioButton.SetBinding(RadioButton.ControlTemplateProperty, static (TemplateSource source) => source.Template, source: source);
#else
			radioButton.ControlTemplate = template;
#endif
			IElementHandler handlerDuringUnload = null;
			root.Unloaded += (_, _) => handlerDuringUnload = root.Handler;

			await AttachAndRun<RadioButtonHandler>(radioButton, async handler =>
			{
				await AssertEventually(() => root.IsLoaded, message: "The outgoing template did not load.");
				var outgoingHandler = root.Handler;
				Assert.NotNull(outgoingHandler);
#if WINDOWS
				Assert.Same(outgoingHandler.PlatformView, handler.PlatformView.Content);
#endif

				var switchName = TemplateUtilities.DisconnectRemovedViewsSwitch;
				AppContext.TryGetSwitch(switchName, out var previous);
				try
				{
					AppContext.SetSwitch(switchName, true);
#if ANDROID || IOS || MACCATALYST
					source.Template = null;
#else
					radioButton.ControlTemplate = null;
#endif
				}
				finally
				{
					AppContext.SetSwitch(switchName, previous);
				}

				await AssertEventually(() => root.Handler is null, message: "The outgoing template did not disconnect.");
				Assert.Same(outgoingHandler, handlerDuringUnload);
#if WINDOWS
				Assert.Equal(content, Assert.IsType<string>(handler.PlatformView.Content));
#else
				var replacement = Assert.IsType<Border>(((IContentView)radioButton).PresentedContent);
				var presenter = Assert.IsType<ContentPresenter>(replacement.FindByName("ContentPresenter"));
				await AssertEventually(() => presenter.Content is Label { IsLoaded: true },
					message: "The default template content did not load.");
				var label = Assert.IsAssignableFrom<Label>(presenter.Content);
				Assert.Equal(content, label.Text);
				Assert.IsType<TapGestureRecognizer>(Assert.Single(radioButton.GestureRecognizers));
#endif
#if ANDROID || IOS || MACCATALYST
				Assert.Null(radioButton.ControlTemplate);
				var reboundRoot = new Label { Text = "Rebound template content" };
				var reboundTemplate = new ControlTemplate(() => reboundRoot);
				try
				{
					AppContext.SetSwitch(switchName, true);
					source.Template = reboundTemplate;
				}
				finally
				{
					AppContext.SetSwitch(switchName, previous);
				}

				Assert.Same(reboundTemplate, radioButton.ControlTemplate);
				await AssertEventually(() => reboundRoot.IsLoaded && replacement.Handler is null,
					message: "The rebound template did not replace the default template.");
#endif
			});
		}

#if ANDROID || IOS || MACCATALYST
		internal sealed class TemplateSource : BindableObject
		{
			ControlTemplate _template;

			public ControlTemplate Template
			{
				get => _template;
				set
				{
					_template = value;
					OnPropertyChanged();
				}
			}
		}
#endif

#if WINDOWS
		[Theory(DisplayName = "IsChecked Initializes Correctly")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task IsCheckedInitializesCorrectly(bool isChecked)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<RadioButton, RadioButtonHandler>();
				});
			});


			await InvokeOnMainThreadAsync(async () =>
			{
				bool xplatIsChecked = isChecked;
				var radioButton = new RadioButton() { IsChecked = xplatIsChecked };
				bool expectedValue = isChecked;
				var layoutFirst = new VerticalStackLayout();
				var rdFirst = new RadioButton { GroupName = "FirstGroup", IsChecked = xplatIsChecked };
				layoutFirst.Add(rdFirst);
				layoutFirst.Add(new RadioButton { GroupName = "FirstGroup" });
				layoutFirst.Add(new RadioButton { GroupName = "FirstGroup" });
				var layoutSecond = new VerticalStackLayout();
				layoutSecond.Add(new RadioButton { GroupName = "SecondGroup" });
				var rdSecond = new RadioButton { GroupName = "SecondGroup", IsChecked = xplatIsChecked };
				layoutSecond.Add(rdSecond);
				layoutSecond.Add(new RadioButton { GroupName = "SecondGroup" });
				var layout = new VerticalStackLayout
			{
				layoutFirst,
				layoutSecond
			};
				var valuesFirst = await GetValueAsync(rdFirst, (handler) => { return new { ViewValue = rdFirst.IsChecked, PlatformViewValue = GetNativeIsChecked(handler as RadioButtonHandler) }; });
				var valuesSecond = await GetValueAsync(rdSecond, (handler) => { return new { ViewValue = rdSecond.IsChecked, PlatformViewValue = GetNativeIsChecked(handler as RadioButtonHandler) }; });
				Assert.Equal(xplatIsChecked, valuesFirst.ViewValue);
				Assert.Equal(expectedValue, valuesFirst.PlatformViewValue);
				Assert.Equal(xplatIsChecked, valuesSecond.ViewValue);
				Assert.Equal(expectedValue, valuesSecond.PlatformViewValue);
			});
		}
#endif

#if TESTS_FAILS_ON_WINDOWS // For more information, see: https://github.com/dotnet/maui/issues/38055
		[Fact]
		[Category(TestCategory.RadioButton)]
		public async Task RadioButtonHandlerShouldNotLeak()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Border, BorderHandler>();
					handlers.AddHandler<Shape, ShapeViewHandler>();
					handlers.AddHandler<ContentPresenter, ContentViewHandler>();
					handlers.AddHandler<RadioButton, RadioButtonHandler>();
					handlers.AddHandler<Label, LabelHandler>();
					handlers.AddHandler<Grid, LayoutHandler>();
				});
			});

			WeakReference radioButtonHandlerRef = null;
			WeakReference radioButtonPlatformRef = null;
			WeakReference layoutHandlerRef = null;
			WeakReference layoutPlatformRef = null;

			await InvokeOnMainThreadAsync(() =>
			{
				var page = new ContentPage();
				var layout = new Grid();
				var radioButton = new RadioButton();
				radioButton.Content = "Dog";
				radioButton.Value = "dog";

				layout.SetValue(RadioButtonGroup.GroupNameProperty, "group");
				layout.SetValue(RadioButtonGroup.SelectedValueProperty, "dog");
				layout.Add(radioButton);
				page.Content = layout;

				var handler = CreateHandler<LayoutHandler>(layout);
				radioButtonHandlerRef = new WeakReference(radioButton.Handler);
				radioButtonPlatformRef = new WeakReference(radioButton.Handler.PlatformView);
				layoutHandlerRef = new WeakReference(handler);
				layoutPlatformRef = new WeakReference(handler.PlatformView);
			});

			await AssertionExtensions.WaitForGC(radioButtonHandlerRef, layoutHandlerRef, layoutPlatformRef, radioButtonPlatformRef);
		}
#endif
	}
}