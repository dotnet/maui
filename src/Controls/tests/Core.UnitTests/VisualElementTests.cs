using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.Maui.Primitives;
using NSubstitute;
using Xunit;
using static Microsoft.Maui.Controls.Core.UnitTests.VisualStateTestHelpers;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class VisualElementTests
	{
		[Theory]
		[InlineData("translateX(10)", 10, 0, 1, 1, 0, 0, 0)]
		[InlineData("translateY(-2.5)", 0, -2.5, 1, 1, 0, 0, 0)]
		[InlineData("translate(3)", 3, 0, 1, 1, 0, 0, 0)]
		[InlineData("translate(3,4)", 3, 4, 1, 1, 0, 0, 0)]
		[InlineData("translate(3,4,5)", 3, 4, 1, 1, 0, 0, 0)]
		[InlineData("translate(x,4)", 0, 0, 1, 1, 0, 0, 0)]
		[InlineData("scale(2)", 0, 0, 2, 2, 0, 0, 0)]
		[InlineData("scale(2,3)", 0, 0, 2, 3, 0, 0, 0)]
		[InlineData("scaleX(1,000)", 0, 0, 1000, 1, 0, 0, 0)]
		[InlineData("scaleY(0.5)", 0, 0, 1, 0.5, 0, 0, 0)]
		[InlineData("rotate(45) rotateX(10) rotateY(20)", 0, 0, 1, 1, 45, 10, 20)]
		[InlineData("TRANSLATEX(1) Scale(2)", 1, 0, 2, 2, 0, 0, 0)]
		public void TransformParsesValues(string transform, double tx, double ty, double sx, double sy, double r, double rx, double ry)
		{
			var label = new Label();
			label.SetValue(VisualElement.TransformProperty, transform);

			Assert.Equal(tx, label.TranslationX);
			Assert.Equal(ty, label.TranslationY);
			Assert.Equal(sx, label.ScaleX);
			Assert.Equal(sy, label.ScaleY);
			Assert.Equal(r, label.Rotation);
			Assert.Equal(rx, label.RotationX);
			Assert.Equal(ry, label.RotationY);
		}

		[Theory]
		[InlineData("translate(1, 2)")]
		[InlineData("translate(1)  scale(2)")]
		[InlineData("translate")]
		[InlineData("skew(10)")]
		[InlineData("rotateX(abc)")]
		public void TransformThrowsFormatExceptionOnInvalidInput(string transform)
		{
			var label = new Label();
			Assert.Throws<FormatException>(() => label.SetValue(VisualElement.TransformProperty, transform));
		}

		[Fact]
		public void TransformThrowsWhenBracketsAreReversed()
		{
			var label = new Label();
			Assert.Throws<ArgumentOutOfRangeException>(() => label.SetValue(VisualElement.TransformProperty, "rotate)45("));
		}

		[Fact("If WidthRequest has been set and is reset to -1, the Core Width should return to being Unset")]
		public void SettingWidthRequestToNegativeOneShouldResetWidth()
		{
			var visualElement = new Label();
			var coreView = visualElement as IView;

			Assert.Equal(Dimension.Unset, coreView.Width);
			Assert.False(visualElement.IsSet(VisualElement.WidthRequestProperty));

			double testWidth = 100;
			visualElement.WidthRequest = testWidth;

			Assert.Equal(coreView.Width, testWidth);
			Assert.True(visualElement.IsSet(VisualElement.WidthRequestProperty));
			Assert.Equal(visualElement.WidthRequest, testWidth);

			// -1 is the legacy "unset" value for WidthRequest; we want to support setting it back to -1 as a way 
			// to "reset" it to the "unset" value.
			visualElement.WidthRequest = -1;

			Assert.Equal(Dimension.Unset, coreView.Width);
			Assert.Equal(-1, visualElement.WidthRequest);
		}

		[Fact("If HeightRequest has been set and is reset to -1, the Core Height should return to being Unset")]
		public void SettingHeightRequestToNegativeOneShouldResetWidth()
		{
			var visualElement = new Label();
			var coreView = visualElement as IView;

			Assert.Equal(Dimension.Unset, coreView.Height);
			Assert.False(visualElement.IsSet(VisualElement.HeightRequestProperty));

			double testHeight = 100;
			visualElement.HeightRequest = testHeight;

			Assert.Equal(coreView.Height, testHeight);
			Assert.True(visualElement.IsSet(VisualElement.HeightRequestProperty));
			Assert.Equal(visualElement.HeightRequest, testHeight);

			// -1 is the legacy "unset" value for HeightRequest; we want to support setting it back to -1 as a way 
			// to "reset" it to the "unset" value.
			visualElement.HeightRequest = -1;

			Assert.Equal(Dimension.Unset, coreView.Height);
			Assert.Equal(-1, visualElement.HeightRequest);
		}

		[Fact]
		public void BindingContextPropagatesToBackground()
		{
			var visualElement = new Label();
			var brush = new LinearGradientBrush();
			visualElement.Background = brush;

			var bc1 = new object();
			visualElement.BindingContext = bc1;
			Assert.Equal(bc1, brush.BindingContext);

			var brush2 = new LinearGradientBrush();
			visualElement.Background = brush2;
			Assert.Equal(bc1, brush2.BindingContext);

		}

		[Fact]
		public void PlatformContainerViewChangedFiresWhenContainerViewIsMapped()
		{
			var visualElement = new VisualElement();
			var handler = Substitute.For<IViewHandler>();
			var fired = false;

			((IControlsVisualElement)visualElement).PlatformContainerViewChanged += (_, _) => fired = true;

			visualElement.RemapForControls();
			ViewHandler.ViewMapper.UpdateProperty(handler, visualElement, nameof(IViewHandler.ContainerView));

			Assert.True(fired);
		}

		[Fact]
		public void FocusedElementGetsFocusedVisualState()
		{
			var vsgList = CreateTestStateGroups();
			var stateGroup = vsgList[0];
			var element = new Button();
			VisualStateManager.SetVisualStateGroups(element, vsgList);

			element.SetValue(VisualElement.IsFocusedPropertyKey, true);
			Assert.Equal(FocusedStateName, stateGroup.CurrentState.Name);
		}

		[Fact]
		public void ContainerChangedFiresWhenMapContainerIsCalled()
		{
			var mapper = new PropertyMapper<IView, IViewHandler>(ViewHandler.ViewMapper);
			var commandMapper = new CommandMapper<IView, IViewHandler>(ViewHandler.ViewCommandMapper);

			VisualElement.RemapForControls(mapper, commandMapper);
			var handlerStub = new HandlerStub(mapper);
			var button = new Button();
			button.Handler = handlerStub;

			bool fired = false;
			(button as IControlsView).PlatformContainerViewChanged += (_, _) => fired = true;
			handlerStub.UpdateValue(nameof(IViewHandler.ContainerView));
			Assert.True(fired);
		}

		[Fact]
		public void VisibilityReflectsHiddenAncestorWithoutChangingIsVisible()
		{
			var parent = new Grid { IsVisible = false };
			var child = new Button();

			parent.Add(child);

			Assert.True(child.IsVisible);
			Assert.Equal(Visibility.Collapsed, ((IView)child).Visibility);
		}

		[Fact]
		public void VisibilityUpdatesWhenAncestorVisibilityChanges()
		{
			var parent = new Grid();
			var child = new Button();
			parent.Add(child);

			parent.IsVisible = false;
			Assert.Equal(Visibility.Collapsed, ((IView)child).Visibility);

			parent.IsVisible = true;
			Assert.Equal(Visibility.Visible, ((IView)child).Visibility);
		}

		[Fact]
		public void HiddenChildRemainsCollapsedWhenAncestorBecomesVisible()
		{
			var parent = new Grid { IsVisible = false };
			var child = new Button();
			parent.Add(child);

			child.IsVisible = false;
			parent.IsVisible = true;

			Assert.False(child.IsVisible);
			Assert.Equal(Visibility.Collapsed, ((IView)child).Visibility);
		}

		[Fact]
		public void VisibilityReflectsNestedHiddenAncestor()
		{
			var root = new Grid { IsVisible = false };
			var parent = new Grid();
			var child = new Button();
			root.Add(parent);
			parent.Add(child);

			Assert.Equal(Visibility.Collapsed, ((IView)parent).Visibility);
			Assert.Equal(Visibility.Collapsed, ((IView)child).Visibility);
		}

		[Fact]
		public void VisibilityUpdatesWhenElementIsReparented()
		{
			var hiddenParent = new Grid { IsVisible = false };
			var visibleParent = new Grid();
			var child = new Button();
			hiddenParent.Add(child);

			Assert.Equal(Visibility.Collapsed, ((IView)child).Visibility);

			hiddenParent.Remove(child);
			visibleParent.Add(child);

			Assert.True(child.IsVisible);
			Assert.Equal(Visibility.Visible, ((IView)child).Visibility);
		}

		[Fact]
		public void VisibilityUpdatesWhenElementIsDetached()
		{
			var parent = new Grid { IsVisible = false };
			var child = new Button();
			parent.Add(child);

			parent.Remove(child);

			Assert.Null(child.Parent);
			Assert.Equal(Visibility.Visible, ((IView)child).Visibility);
		}

		[Fact]
		public void VisibilityPropagatesThroughNonLayoutVisualChildren()
		{
			var parent = new ContentView { IsVisible = false };
			var child = new Button();

			parent.Content = child;

			Assert.True(child.IsVisible);
			Assert.Equal(Visibility.Collapsed, ((IView)child).Visibility);
		}

		[Fact]
		public void AncestorVisibilityDoesNotRaiseChildIsVisiblePropertyChanged()
		{
			var parent = new Grid();
			var child = new Button();
			var isVisibleChanged = false;
			parent.Add(child);
			child.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(VisualElement.IsVisible))
					isVisibleChanged = true;
			};

			parent.IsVisible = false;

			Assert.False(isVisibleChanged);
			Assert.True(child.IsVisible);
			Assert.Equal(Visibility.Collapsed, ((IView)child).Visibility);
		}

		[Fact]
		public void AncestorVisibilityPropagatesToChildHandler()
		{
			var mapperCalls = 0;
			var mapper = new PropertyMapper<IView, IViewHandler>(ViewHandler.ViewMapper)
			{
				[nameof(IView.Visibility)] = (_, _) => mapperCalls++,
			};
			var parent = new Grid();
			var child = new Button { Handler = new HandlerStub(mapper) };
			parent.Add(child);
			mapperCalls = 0;

			parent.IsVisible = false;
			parent.IsVisible = true;

			Assert.Equal(2, mapperCalls);
		}

		[Fact]
		public void VisibilityMapperIsNotCalledWhenEffectiveVisibilityDoesNotChange()
		{
			var mapperCalls = 0;
			var mapper = new PropertyMapper<IView, IViewHandler>(ViewHandler.ViewMapper)
			{
				[nameof(IView.Visibility)] = (_, _) => mapperCalls++,
			};
			var parent = new Grid { IsVisible = false };
			var child = new Button { Handler = new HandlerStub(mapper) };
			parent.Add(child);
			mapperCalls = 0;

			child.IsVisible = false;
			parent.IsVisible = true;

			Assert.Equal(0, mapperCalls);
			Assert.Equal(Visibility.Collapsed, ((IView)child).Visibility);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void LocalVisibilityChangeUnderHiddenParentInvalidatesMeasure(bool initialVisibility)
		{
			var parent = new Grid { IsVisible = false };
			var child = new Button { IsVisible = initialVisibility };
			var measureInvalidated = 0;
			parent.Add(child);
			child.MeasureInvalidated += (_, _) => measureInvalidated++;

			child.IsVisible = !initialVisibility;

			Assert.Equal(Visibility.Collapsed, ((IView)child).Visibility);
			Assert.Equal(1, measureInvalidated);
		}

		[Fact]
		public void AncestorVisibilityInvalidatesChildMeasureOnce()
		{
			var parent = new Grid();
			var child = new Button();
			var measureInvalidated = 0;
			parent.Add(child);
			child.MeasureInvalidated += (_, _) => measureInvalidated++;

			parent.IsVisible = false;

			Assert.Equal(1, measureInvalidated);
		}

		[Theory, Category(TestCategory.Memory)]
		[InlineData(typeof(ImmutableBrush), false)]
		[InlineData(typeof(SolidColorBrush), false)]
		[InlineData(typeof(LinearGradientBrush), true)]
		[InlineData(typeof(RadialGradientBrush), true)]
		public async Task BackgroundDoesNotLeak(Type type, bool defaultCtor)
		{
			var brush = defaultCtor ?
				(Brush)Activator.CreateInstance(type) :
				(Brush)Activator.CreateInstance(type, Colors.CornflowerBlue);

			WeakReference CreateReference()
			{
				return new WeakReference(new VisualElement { Background = brush });
			}

			var reference = CreateReference();

			await TestHelpers.Collect();

			Assert.False(reference.IsAlive, "VisualElement should not be alive!");

			GC.KeepAlive(brush);
		}

		[Fact]
		public async Task GradientBrushSubscribed()
		{
			var gradient = new LinearGradientBrush
			{
				GradientStops =
				{
					new GradientStop(Colors.White, 0),
					new GradientStop(Colors.CornflowerBlue, 1),
				}
			};
			var visual = new VisualElement { Background = gradient };

			bool fired = false;
			visual.PropertyChanged += (sender, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Background))
					fired = true;
			};

			await TestHelpers.Collect();
			GC.KeepAlive(visual);

			gradient.GradientStops.Add(new GradientStop(Colors.CornflowerBlue, 1));
			Assert.True(fired, "PropertyChanged did not fire!");
		}

		[Fact]
		public void ReassigningSameBackgroundKeepsBrushAttached()
		{
			var context = new object();
			var brush = new SolidColorBrush(Colors.Red);
			var visual = new VisualElement { BindingContext = context, Background = brush };
			var contextChanges = 0;
			var backgroundChanges = 0;
			brush.BindingContextChanged += (_, _) => contextChanges++;
			visual.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Background))
					backgroundChanges++;
			};

			visual.SetValueCore(VisualElement.BackgroundProperty, brush, SetValueFlags.RaiseOnEqual,
				BindableObject.SetValuePrivateFlags.Default, SetterSpecificity.ManualValueSetter);

			Assert.Equal(0, contextChanges);
			Assert.Same(context, brush.BindingContext);
			Assert.Equal(1, backgroundChanges);

			brush.Color = Colors.Blue;
			Assert.Equal(2, backgroundChanges);
		}

		[Theory]
		[InlineData(typeof(RectangleGeometry))]
		[InlineData(typeof(EllipseGeometry))]
		public async Task ClipDoesNotLeak(Type type)
		{
			var geometry = (Geometry)Activator.CreateInstance(type);
			var reference = new WeakReference(new VisualElement { Clip = geometry });

			Assert.False(await reference.WaitForCollect(), "VisualElement should not be alive!");
		}

		[Fact]
		public async Task RectangleGeometrySubscribed()
		{
			var geometry = new RectangleGeometry();
			var visual = new VisualElement { Clip = geometry };

			bool fired = false;
			visual.PropertyChanged += (sender, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Clip))
					fired = true;
			};

			await TestHelpers.Collect();
			GC.KeepAlive(visual);

			geometry.Rect = new Rect(1, 2, 3, 4);
			Assert.True(fired, "PropertyChanged did not fire!");
		}

		[Fact]
		public async Task ShadowSubscribed()
		{
			var shadow = new Shadow { Brush = new SolidColorBrush(Colors.Red) };
			var visualElement = new VisualElement { Shadow = shadow };

			bool fired = false;
			visualElement.PropertyChanged += (sender, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Shadow))
					fired = true;
			};

			await TestHelpers.Collect();
			GC.KeepAlive(visualElement);

			shadow.Brush = new SolidColorBrush(Colors.Green);

			Assert.True(fired, "PropertyChanged did not fire!");
		}

		[Fact]
		public async Task ShadowDoesNotLeak()
		{
			var shadow = new Shadow
			{
				Brush = new SolidColorBrush(Colors.Black),
				Radius = 12
			};

			var reference = new WeakReference(new VisualElement { Shadow = shadow });

			Assert.False(await reference.WaitForCollect(), "VisualElement should not be alive!");
		}

		[Fact]
		public void HandlerDoesntPropagateWidthChangesDuringBatchUpdates()
		{
			bool mapperCalled = false;

			var mapper = new PropertyMapper<IView, ViewHandler>(ViewHandler.ViewMapper)
			{
				[nameof(IView.Height)] = (_, _) => mapperCalled = true,
				[nameof(IView.Width)] = (_, _) => mapperCalled = true,
			};

			var mauiApp1 = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<BasicVisualElement>((services) => new BasicVisualElementHandler(mapper)))
				.Build();

			var element = new BasicVisualElement();
			var platformView = element.ToPlatform(new MauiContext(mauiApp1.Services));

			mapperCalled = false;
			element.Frame = new Rect(0, 0, 100, 100);
			Assert.False(mapperCalled);
		}

		[Fact]
		public void HandlerDoesPropagateWidthChangesWhenUpdatedDuringSizedChanged()
		{
			bool mapperCalled = false;

			var mapper = new PropertyMapper<IView, ViewHandler>(ViewHandler.ViewMapper)
			{
				[nameof(IView.Height)] = (_, _) => mapperCalled = true,
				[nameof(IView.Width)] = (_, _) => mapperCalled = true,
			};

			var mauiApp1 = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<BasicVisualElement>((services) => new BasicVisualElementHandler(mapper)))
				.Build();

			var element = new BasicVisualElement();
			var platformView = element.ToPlatform(new MauiContext(mauiApp1.Services));

			element.SizeChanged += (_, _) => element.HeightRequest = 100;
			mapperCalled = false;
			element.Frame = new Rect(0, 0, 100, 100);

			Assert.True(mapperCalled);
		}

		[Fact]
		public void WidthAndHeightRequestPropagateToHandler()
		{
			int heightMapperCalled = 0;
			int widthMapperCalled = 0;

			var mapper = new PropertyMapper<IView, ViewHandler>(ViewHandler.ViewMapper)
			{
				[nameof(IView.Height)] = (_, _) => heightMapperCalled++,
				[nameof(IView.Width)] = (_, _) => widthMapperCalled++,
			};

			var mauiApp1 = MauiApp.CreateBuilder()
				.UseMauiApp<ApplicationStub>()
				.ConfigureMauiHandlers(handlers => handlers.AddHandler<BasicVisualElement>((services) => new BasicVisualElementHandler(mapper)))
				.Build();

			var element = new BasicVisualElement();
			var platformView = element.ToPlatform(new MauiContext(mauiApp1.Services));

			heightMapperCalled = 0;
			widthMapperCalled = 0;
			element.WidthRequest = 99;
			Assert.Equal(1, heightMapperCalled);
			Assert.Equal(1, widthMapperCalled);

			element.HeightRequest = 99;
			Assert.Equal(2, heightMapperCalled);
			Assert.Equal(2, widthMapperCalled);
		}

		[Theory]
		[InlineData(11, 20, 30, 40, "X")]
		[InlineData(10, 21, 30, 40, "Y")]
		[InlineData(10, 20, 31, 40, "Width SizeChanged")]
		[InlineData(10, 20, 30, 41, "Height SizeChanged")]
		[InlineData(11, 20, 30, 41, "X Height SizeChanged")]
		[InlineData(11, 21, 31, 41, "X Y Width Height SizeChanged")]
		public void FrameChangeNotifiesChangedBoundsComponentsInOrder(double x, double y, double width, double height, string expected)
		{
			var element = new VisualElement { Frame = new Rect(10, 20, 30, 40) };
			var changing = new List<string>();
			var changed = new List<string>();
			element.PropertyChanging += (_, e) => LogBoundsComponent(changing, e.PropertyName);
			element.PropertyChanged += (_, e) => LogBoundsComponent(changed, e.PropertyName);
			element.SizeChanged += (_, _) => changed.Add("SizeChanged");

			element.Frame = new Rect(x, y, width, height);

			Assert.Equal(expected, string.Join(" ", changed));
			Assert.Equal(changed.FindAll(name => name != "SizeChanged"), changing);
			Assert.Equal(new Rect(x, y, width, height), new Rect(element.X, element.Y, element.Width, element.Height));

			static void LogBoundsComponent(List<string> log, string propertyName)
			{
				if (propertyName is nameof(VisualElement.X) or nameof(VisualElement.Y) or nameof(VisualElement.Width) or nameof(VisualElement.Height))
					log.Add(propertyName);
			}
		}

		[Fact]
		public void FirstFrameSetsBoundsComponentsThatKeepTheirDefaultValues()
		{
			var element = new VisualElement();
			var changed = new List<string>();
			element.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

			element.Frame = new Rect(0, 0, 30, 40);

			Assert.True(element.IsSet(VisualElement.XProperty));
			Assert.True(element.IsSet(VisualElement.YProperty));
			Assert.DoesNotContain(nameof(VisualElement.X), changed);
			Assert.DoesNotContain(nameof(VisualElement.Y), changed);
		}

		[Fact]
		public void FrameIsNotStoredAsBindablePropertyValues()
		{
			var element = new VisualElement();

			element.Frame = new Rect(1, 2, 3, 4);

			Assert.Null(element.GetContext(VisualElement.XProperty));
			Assert.Null(element.GetContext(VisualElement.YProperty));
			Assert.Null(element.GetContext(VisualElement.WidthProperty));
			Assert.Null(element.GetContext(VisualElement.HeightProperty));
			Assert.Equal(new Rect(1, 2, 3, 4), new Rect(element.X, element.Y, element.Width, element.Height));
			Assert.Equal(3d, element.GetValue(VisualElement.WidthProperty));
		}

		[Fact]
		public void FrameComponentsChangeOneAtATime()
		{
			var element = new VisualElement { Frame = new Rect(10, 20, 30, 40) };
			var log = new List<string>();
			element.PropertyChanging += (_, e) => log.Add($"{e.PropertyName}: {Bounds(element)}");
			element.PropertyChanged += (_, e) => log.Add($"{e.PropertyName}! {Bounds(element)}");

			element.Frame = new Rect(11, 21, 31, 41);

			Assert.Equal(new[]
			{
				"X: 10 20 30 40", "X! 11 20 30 40",
				"Y: 11 20 30 40", "Y! 11 21 30 40",
				"Width: 11 21 30 40", "Width! 11 21 31 40",
				"Height: 11 21 31 40", "Height! 11 21 31 41",
			}, log);

			static string Bounds(VisualElement e) => $"{e.X} {e.Y} {e.Width} {e.Height}";
		}

		[Fact]
		public void NestedLayoutOfAnotherElementSeesOnlyAlreadyPublishedFrameComponents()
		{
			var element = new VisualElement { Frame = new Rect(10, 20, 30, 40) };
			var nestedElement = new VisualElement { Frame = new Rect(0, 0, 10, 10) };
			double widthDuringNestedLayout = double.NaN;

			nestedElement.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.X))
					widthDuringNestedLayout = element.Width;
			};
			element.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.X) && element.X == 11)
					nestedElement.Frame = new Rect(1, 0, 20, 10);
			};

			element.Frame = new Rect(11, 21, 31, 41);

			Assert.Equal(30d, widthDuringNestedLayout);
			Assert.Equal(31d, element.Width);
		}

		[Fact]
		public void BindingToWidthFollowsTheFrame()
		{
			var source = new MockViewModel();
			var element = new VisualElement { Frame = new Rect(0, 0, 30, 40) };

			element.SetBinding(VisualElement.WidthProperty, new Binding(nameof(MockViewModel.Text), BindingMode.OneWayToSource, source: source));
			Assert.Equal("30", source.Text);

			element.Frame = new Rect(0, 0, 50, 40);
			Assert.Equal("50", source.Text);
			Assert.Equal(50d, element.Width);
		}

		[Fact]
		public void BindingAddedDuringWidthPropertyChangingTracksFrameChange()
		{
			var source = new MockViewModel();
			var element = new VisualElement { Frame = new Rect(0, 0, 30, 40) };
			var changingCount = 0;
			var changedCount = 0;
			element.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Width))
				{
					changingCount++;
					element.SetBinding(VisualElement.WidthProperty, new Binding(nameof(MockViewModel.Text), BindingMode.OneWayToSource, source: source));
				}
			};
			element.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Width))
					changedCount++;
			};

			element.Frame = new Rect(0, 0, 50, 40);

			Assert.Equal(50d, element.Width);
			Assert.Equal(50d, element.GetValue(VisualElement.WidthProperty));
			Assert.Equal("50", source.Text);
			Assert.Equal(1, changingCount);
			Assert.Equal(1, changedCount);
		}

		[Fact]
		public void IsSetRemainsTrueWhenInstanceDefaultContextIsCreated()
		{
			var source = new MockViewModel();
			var element = new VisualElement { Frame = new Rect(0, 0, 30, 40) };

			Assert.True(element.IsSet(VisualElement.WidthProperty));

			element.SetBinding(VisualElement.WidthProperty, new Binding(nameof(MockViewModel.Text), BindingMode.OneWayToSource, source: source));

			Assert.True(element.IsSet(VisualElement.WidthProperty));
		}

		[Fact]
		public void ReentrantFrameChangeDoesNotNestSamePropertyNotifications()
		{
			var element = new VisualElement { Frame = new Rect(10, 20, 30, 40) };
			var callbackDepth = 0;
			var nestedNotification = false;
			element.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != nameof(VisualElement.X))
					return;

				callbackDepth++;
				if (callbackDepth > 1)
					nestedNotification = true;
				if (element.X == 11)
					element.Frame = new Rect(12, 20, 30, 40);
				callbackDepth--;
			};

			element.Frame = new Rect(11, 20, 30, 40);

			Assert.False(nestedNotification);
			Assert.Equal(12d, element.X);
		}

		[Fact]
		public void ReentrantPositionChangeDoesNotSuppressSizeNotifications()
		{
			var element = new VisualElement { Frame = new Rect(10, 20, 30, 40) };
			var sizeChangedCount = 0;
			var changedFrameFromHeight = false;
			element.SizeChanged += (_, _) => sizeChangedCount++;
			element.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Height) && !changedFrameFromHeight)
				{
					changedFrameFromHeight = true;
					element.Frame = new Rect(11, 20, 31, 41);
				}
			};

			element.Frame = new Rect(10, 20, 31, 41);

			Assert.Equal(1, sizeChangedCount);
			Assert.Equal(new Rect(11, 20, 31, 41), new Rect(element.X, element.Y, element.Width, element.Height));
		}

		[Fact]
		public void ThrowingFrameNotificationStillCommitsTheBatch()
		{
			var element = new VisualElement();
			var batchCommitted = false;
			element.BatchCommitted += (_, _) => batchCommitted = true;
			element.PropertyChanging += (_, _) => throw new InvalidOperationException();

			Assert.Throws<InvalidOperationException>(() => element.Frame = new Rect(10, 20, 30, 40));

			Assert.False(element.Batched);
			Assert.True(batchCommitted);
		}

		[Fact]
		public void ThrowingWidthNotificationStillDrainsPendingFrames()
		{
			var element = new VisualElement { Frame = new Rect(10, 20, 30, 40) };
			var expected = new Rect(12, 22, 32, 42);
			var error = new InvalidOperationException();
			element.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Width) && element.Width == 31)
				{
					element.Frame = expected;
					throw error;
				}
			};

			Assert.Same(error, Assert.Throws<InvalidOperationException>(() => element.Frame = new Rect(11, 21, 31, 41)));
			Assert.False(element.Batched);
			var frameAfterException = element.Bounds;

			new VisualElement().Frame = new Rect(1, 2, 3, 4);

			Assert.Equal(expected, frameAfterException);
			Assert.Equal(frameAfterException, element.Bounds);
		}

		[Fact]
		public void ThrowingPendingFrameDoesNotReplayRemainingFramesOrSizes()
		{
			var element = new VisualElement { Frame = new Rect(10, 20, 30, 40) };
			var sizeChangedCount = 0;
			var error = new InvalidOperationException();
			element.SizeChanged += (_, _) => sizeChangedCount++;
			element.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != nameof(VisualElement.Width))
					return;

				if (element.Width == 31)
				{
					element.Frame = new Rect(12, 22, 32, 42);
					element.Frame = new Rect(13, 23, 33, 43);
				}
				else if (element.Width == 32)
					throw error;
			};

			Assert.Same(error, Assert.Throws<InvalidOperationException>(() => element.Frame = new Rect(11, 21, 31, 41)));
			Assert.False(element.Batched);
			var frameAfterException = element.Bounds;

			new VisualElement().Frame = new Rect(1, 2, 3, 4);

			Assert.Equal(frameAfterException, element.Bounds);
			Assert.Equal(0, sizeChangedCount);
		}

		[Fact]
		public void NestedLayoutInSizeChangedAppliesSynchronously()
		{
			var element = new VisualElement { Frame = new Rect(10, 20, 30, 40) };
			var expected = new Rect(12, 22, 32, 42);
			var observed = Rect.Zero;
			element.SizeChanged += (_, _) =>
			{
				if (element.Width == 31)
				{
					element.Layout(expected);
					observed = element.Bounds;
				}
			};

			element.Layout(new Rect(11, 21, 31, 41));

			Assert.Equal(expected, observed);
			Assert.Equal(expected, element.Bounds);
		}

		[Fact]
		public void NestedLayoutInWidthNotificationIsDeferred()
		{
			var element = new VisualElement { Frame = new Rect(10, 20, 30, 40) };
			var outer = new Rect(11, 21, 31, 41);
			var expected = new Rect(12, 22, 32, 42);
			var observed = Rect.Zero;
			element.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Width) && element.Width == 31)
				{
					element.Layout(expected);
					observed = element.Bounds;
				}
			};

			element.Layout(outer);

			Assert.Equal(outer, observed);
			Assert.Equal(expected, element.Bounds);
		}

		[Fact]
		public void FrameChangedFromANotificationLeavesTheLatestBounds()
		{
			var element = new VisualElement { Frame = new Rect(10, 20, 30, 40) };
			var widths = new List<double>();
			element.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.X) && element.X == 11)
					element.Frame = new Rect(12, 22, 32, 42);
				if (e.PropertyName == nameof(VisualElement.Width))
					widths.Add(element.Width);
			};

			element.Frame = new Rect(11, 21, 31, 41);

			Assert.Equal(new Rect(12, 22, 32, 42), new Rect(element.X, element.Y, element.Width, element.Height));
			Assert.Equal(new[] { 32d }, widths);
		}

		[Fact]
		public void RefreshingDefaultIsEnabledStoresNothing()
		{
			var parent = new StackLayout();
			var child = new Label();

			parent.Add(child);

			Assert.Null(child.GetContext(VisualElement.IsEnabledProperty));
			Assert.Null(child.GetContext(VisualElement.InputTransparentProperty));

			parent.IsEnabled = false;
			Assert.False(child.IsEnabled);

			parent.IsEnabled = true;
			Assert.True(child.IsEnabled);
		}

		[Fact]
		public void NavigationIsCreatedOnFirstReadAndFindsItsParent()
		{
			var label = new Label();
			var page = new ContentPage { Content = new StackLayout { label } };

			Assert.Null(label.GetContext(NavigableElement.NavigationProperty));
			Assert.True(label.IsSet(NavigableElement.NavigationProperty));

			Assert.Same(page.NavigationProxy, label.NavigationProxy.Inner is Internals.NavigationProxy inner ? inner.Inner : null);
			Assert.Same(label.Navigation, label.Navigation);

			var otherPage = new ContentPage();
			var otherLayout = new StackLayout();
			otherPage.Content = otherLayout;
			((StackLayout)label.Parent).Remove(label);
			otherLayout.Add(label);
			Assert.Same(otherLayout.NavigationProxy, label.NavigationProxy.Inner);
		}

		[Fact]
		public void LocalValuesIncludeUnstoredFrameAndNavigation()
		{
			// What Visual Studio's Live Property Explorer reads.
			var label = new Label { Text = "x" };
			var page = new ContentPage { Content = label };
			label.Frame = new Rect(1, 2, 3, 4);

			var values = new Dictionary<BindableProperty, object>();
			var enumerator = label.GetLocalValueEnumerator();
			while (enumerator.MoveNext())
				values.Add(enumerator.Current.Property, enumerator.Current.Value);

			Assert.Equal(1d, values[VisualElement.XProperty]);
			Assert.Equal(2d, values[VisualElement.YProperty]);
			Assert.Equal(3d, values[VisualElement.WidthProperty]);
			Assert.Equal(4d, values[VisualElement.HeightProperty]);
			Assert.Same(label.Navigation, values[NavigableElement.NavigationProperty]);
			Assert.Equal("x", values[Label.TextProperty]);
			Assert.Null(label.GetContext(VisualElement.WidthProperty));
			GC.KeepAlive(page);
		}

		[Fact]
		public void LocalValuesOmitFrameBeforeTheFirstLayout()
		{
			var enumerator = new VisualElement().GetLocalValueEnumerator();
			while (enumerator.MoveNext())
				Assert.NotSame(VisualElement.WidthProperty, enumerator.Current.Property);
		}

		[Fact]
		public void FrameChangeBoxesOnlyTheChangedBoundsComponents()
		{
			var element = new VisualElement();
			var narrow = new Rect(10, 20, 30, 40);
			var wide = new Rect(10, 20, 31, 40);
			const int updates = 100;

			// The first updates create the property contexts; then take the least of a few attempts, in case the
			// runtime allocates on this thread during one (for example when tiered compilation replaces code).
			var allocated = long.MaxValue;
			for (var attempt = 0; attempt < 6; attempt++)
			{
				var before = GC.GetAllocatedBytesForCurrentThread();
				for (var i = 0; i < updates / 2; i++)
				{
					element.Frame = narrow;
					element.Frame = wide;
				}

				if (attempt > 0)
					allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
			}

			// Only Width changes, so an update boxes at most one double.
			var boxedDoubleSize = 2 * IntPtr.Size + sizeof(double);
			Assert.True(allocated <= updates * boxedDoubleSize, $"{updates} updates allocated {allocated} bytes.");
		}

		public static IEnumerable<object[]> BackgroundElements()
		{
			yield return new object[] { new Label() };
			yield return new object[] { new ContentPage() };
		}

		[Theory]
		[MemberData(nameof(BackgroundElements))]
		public void IViewBackgroundIsNullWithoutBackgroundOrBackgroundColor(VisualElement element)
		{
			Assert.Null(((IView)element).Background);
		}

		[Theory]
		[MemberData(nameof(BackgroundElements))]
		public void IViewBackgroundUsesBackgroundColor(VisualElement element)
		{
			element.BackgroundColor = Colors.Red;

			var paint = Assert.IsType<SolidPaint>(((IView)element).Background);
			Assert.Equal(Colors.Red, paint.Color);

			element.BackgroundColor = Colors.Transparent;

			paint = Assert.IsType<SolidPaint>(((IView)element).Background);
			Assert.Equal(Colors.Transparent, paint.Color);
		}

		[Theory]
		[MemberData(nameof(BackgroundElements))]
		public void IViewBackgroundPrefersBackgroundOverBackgroundColor(VisualElement element)
		{
			element.BackgroundColor = Colors.Red;
			element.Background = new SolidColorBrush(Colors.Blue);

			var paint = Assert.IsType<SolidPaint>(((IView)element).Background);
			Assert.Equal(Colors.Blue, paint.Color);

			// An empty brush falls back to BackgroundColor.
			element.Background = Brush.Default;

			paint = Assert.IsType<SolidPaint>(((IView)element).Background);
			Assert.Equal(Colors.Red, paint.Color);
		}

		[Fact]
		public void IViewBackgroundReturnsIndependentPaintPerRead()
		{
			var view = new Label { BackgroundColor = Colors.Red };

			var first = (SolidPaint)((IView)view).Background;
			first.Color = Colors.Green;

			var second = (SolidPaint)((IView)view).Background;
			Assert.NotSame(first, second);
			Assert.Equal(Colors.Red, second.Color);
			Assert.Equal(Colors.Red, view.BackgroundColor);
		}

		[Theory]
		[MemberData(nameof(BackgroundElements))]
		public void IViewBackgroundFromBackgroundColorDoesNotAllocateABrush(VisualElement element)
		{
			element.BackgroundColor = Colors.Red;
			IView view = element;
			const int reads = 100;

			var allocated = long.MaxValue;
			for (var attempt = 0; attempt < 6; attempt++)
			{
				var before = GC.GetAllocatedBytesForCurrentThread();
				for (var i = 0; i < reads; i++)
					GC.KeepAlive(view.Background);

				if (attempt > 0)
					allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
			}

			// Each read may allocate the returned SolidPaint (object header + three Color references),
			// but not an intermediate SolidColorBrush, which is a full Element of several hundred bytes.
			var solidPaintBudget = 8 * IntPtr.Size;
			Assert.True(allocated <= reads * solidPaintBudget, $"{reads} reads allocated {allocated} bytes.");
		}
	}
}
