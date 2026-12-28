using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Converters;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;
using Rectangle = Microsoft.Maui.Controls.Shapes.Rectangle;
using Shape = Microsoft.Maui.Controls.Shapes.Shape;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class InputBorderTests : BaseTestFixture
	{
		public static IEnumerable<object[]> Controls()
		{
			yield return new object[] { nameof(Entry) };
			yield return new object[] { nameof(Editor) };
			yield return new object[] { nameof(Picker) };
			yield return new object[] { nameof(DatePicker) };
			yield return new object[] { nameof(TimePicker) };
		}

		static View Create(string name) => name switch
		{
			nameof(Entry) => new Entry(),
			nameof(Editor) => new Editor(),
			nameof(Picker) => new Picker(),
			nameof(DatePicker) => new DatePicker(),
			nameof(TimePicker) => new TimePicker(),
			_ => throw new ArgumentOutOfRangeException(nameof(name)),
		};

		// The five controls share the same bindable properties.
		static BindableProperty StrokeProperty => Entry.StrokeProperty;
		static BindableProperty StrokeThicknessProperty => Entry.StrokeThicknessProperty;
		static BindableProperty CornerRadiusProperty => Entry.CornerRadiusProperty;

		[Fact]
		public void ControlsShareTheBindableProperties()
		{
			Assert.Same(Entry.StrokeProperty, Editor.StrokeProperty);
			Assert.Same(Entry.StrokeProperty, Picker.StrokeProperty);
			Assert.Same(Entry.StrokeProperty, DatePicker.StrokeProperty);
			Assert.Same(Entry.StrokeProperty, TimePicker.StrokeProperty);

			Assert.Same(Entry.StrokeThicknessProperty, Editor.StrokeThicknessProperty);
			Assert.Same(Entry.StrokeThicknessProperty, Picker.StrokeThicknessProperty);
			Assert.Same(Entry.StrokeThicknessProperty, DatePicker.StrokeThicknessProperty);
			Assert.Same(Entry.StrokeThicknessProperty, TimePicker.StrokeThicknessProperty);

			Assert.Same(Entry.CornerRadiusProperty, Editor.CornerRadiusProperty);
			Assert.Same(Entry.CornerRadiusProperty, Picker.CornerRadiusProperty);
			Assert.Same(Entry.CornerRadiusProperty, DatePicker.CornerRadiusProperty);
			Assert.Same(Entry.CornerRadiusProperty, TimePicker.CornerRadiusProperty);

			Assert.Equal(nameof(IInputBorder.Stroke), Entry.StrokeProperty.PropertyName);
			Assert.Equal(nameof(IInputBorder.StrokeThickness), Entry.StrokeThicknessProperty.PropertyName);
			Assert.Equal(nameof(IInputBorder.CornerRadius), Entry.CornerRadiusProperty.PropertyName);
		}

		[Theory]
		[MemberData(nameof(Controls))]
		public void DefaultsAreUnset(string control)
		{
			var view = Create(control);
			var border = Assert.IsAssignableFrom<IInputBorder>(view);

			Assert.Null(view.GetValue(StrokeProperty));
			Assert.Equal(-1d, (double)view.GetValue(StrokeThicknessProperty));
			Assert.Equal(new CornerRadius(-1), (CornerRadius)view.GetValue(CornerRadiusProperty));

			Assert.Null(border.Stroke);
			Assert.Null(border.StrokeThickness);
			Assert.Null(border.CornerRadius);
		}

		[Theory]
		[MemberData(nameof(Controls))]
		public void SetValuesAreExposedThroughIInputBorder(string control)
		{
			var view = Create(control);
			var border = (IInputBorder)view;

			view.SetValue(StrokeProperty, new SolidColorBrush(Colors.Red));
			view.SetValue(StrokeThicknessProperty, 2d);
			view.SetValue(CornerRadiusProperty, new CornerRadius(8, 8, 0, 0));

			var stroke = Assert.IsType<SolidPaint>(border.Stroke);
			Assert.Equal(Colors.Red, stroke.Color);
			Assert.Equal(2d, border.StrokeThickness);
			Assert.Equal(new CornerRadius(8, 8, 0, 0), border.CornerRadius);
		}

		[Theory]
		[MemberData(nameof(Controls))]
		public void ZeroThicknessIsSetNotUnset(string control)
		{
			var view = Create(control);
			var border = (IInputBorder)view;

			view.SetValue(StrokeThicknessProperty, 0d);

			Assert.Equal(0d, border.StrokeThickness);
			Assert.Null(border.Stroke);
			Assert.Null(border.CornerRadius);
		}

		[Theory]
		[MemberData(nameof(Controls))]
		public void ZeroCornerRadiusIsSetNotUnset(string control)
		{
			var view = Create(control);

			view.SetValue(CornerRadiusProperty, new CornerRadius(0));

			Assert.Equal(new CornerRadius(0), ((IInputBorder)view).CornerRadius);
		}

		[Theory]
		[InlineData(-1d)]
		[InlineData(-0.5d)]
		[InlineData(-100d)]
		public void NegativeThicknessIsUnset(double thickness)
		{
			var entry = new Entry { StrokeThickness = thickness };

			Assert.Null(((IInputBorder)entry).StrokeThickness);
		}

		[Fact]
		public void CornerRadiusWithANegativeCornerIsUnset()
		{
			var entry = new Entry { CornerRadius = new CornerRadius(8, 8, -1, 0) };

			Assert.Null(((IInputBorder)entry).CornerRadius);
		}

		[Fact]
		public void EmptyBrushIsUnset()
		{
			var entry = new Entry { Stroke = new SolidColorBrush(null) };

			Assert.Null(((IInputBorder)entry).Stroke);
		}

		[Fact]
		public void GradientStrokeIsExposed()
		{
			var entry = new Entry
			{
				Stroke = new LinearGradientBrush(new GradientStopCollection
				{
					new GradientStop(Colors.Red, 0),
					new GradientStop(Colors.Blue, 1),
				})
			};

			Assert.IsType<LinearGradientPaint>(((IInputBorder)entry).Stroke);
		}

		[Fact]
		public void SingleStopStrokeDrawsUsingItsColor()
		{
			var entry = new Entry
			{
				Stroke = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.Red, 0.5f) })
			};

			var paint = Assert.IsType<SolidPaint>(((IInputBorder)entry).GetDrawableStroke());
			Assert.Equal(Colors.Red, paint.Color);
		}

		[Fact]
		public void GradientStrokeOmitsUnresolvedStopsWithoutChangingTheBrush()
		{
			var unresolved = new GradientStop(null, 0.5f);
			var end = new Point(1, 0);
			var brush = new LinearGradientBrush(new GradientStopCollection
			{
				new GradientStop(Colors.Red, 0),
				unresolved,
				new GradientStop(Colors.Blue, 1),
			})
			{
				EndPoint = end,
			};
			IInputBorder entry = new Entry { Stroke = brush };

			var paint = Assert.IsType<LinearGradientPaint>(entry.GetDrawableStroke());
			Assert.Equal(end, paint.EndPoint);
			Assert.Collection(paint.GradientStops,
				stop => Assert.Equal(Colors.Red, stop.Color),
				stop => Assert.Equal(Colors.Blue, stop.Color));

			unresolved.Color = Colors.Green;
			var resolvedPaint = Assert.IsType<LinearGradientPaint>(entry.GetDrawableStroke());
			Assert.Equal(Colors.Green, resolvedPaint.GradientStops[1].Color);
		}

		[Theory]
		[MemberData(nameof(Controls))]
		public void ClearingValuesRestoresUnset(string control)
		{
			var view = Create(control);
			var border = (IInputBorder)view;

			view.SetValue(StrokeProperty, new SolidColorBrush(Colors.Red));
			view.SetValue(StrokeThicknessProperty, 0d);
			view.SetValue(CornerRadiusProperty, new CornerRadius(8));

			view.ClearValue(StrokeProperty);
			view.ClearValue(StrokeThicknessProperty);
			view.ClearValue(CornerRadiusProperty);

			Assert.Null(border.Stroke);
			Assert.Null(border.StrokeThickness);
			Assert.Null(border.CornerRadius);
		}

		[Fact]
		public void StyleAndVisualStateSettersApply()
		{
			var entry = new Entry
			{
				Style = new Style(typeof(Entry))
				{
					Setters =
					{
						new Setter { Property = Entry.StrokeThicknessProperty, Value = 0d },
						new Setter { Property = Entry.CornerRadiusProperty, Value = new CornerRadius(4) },
					}
				}
			};

			Assert.Equal(0d, ((IInputBorder)entry).StrokeThickness);
			Assert.Equal(new CornerRadius(4), ((IInputBorder)entry).CornerRadius);

			var focused = new VisualState { Name = VisualStateManager.CommonStates.Focused };
			focused.Setters.Add(new Setter { Property = Entry.StrokeProperty, Value = new SolidColorBrush(Colors.Blue) });
			focused.Setters.Add(new Setter { Property = Entry.StrokeThicknessProperty, Value = 2d });

			var group = new VisualStateGroup { Name = VisualStateManager.CommonStates.Normal };
			group.States.Add(new VisualState { Name = VisualStateManager.CommonStates.Normal });
			group.States.Add(focused);
			VisualStateManager.SetVisualStateGroups(entry, new VisualStateGroupList { group });

			VisualStateManager.GoToState(entry, VisualStateManager.CommonStates.Focused);

			Assert.Equal(Colors.Blue, Assert.IsType<SolidPaint>(((IInputBorder)entry).Stroke).Color);
			Assert.Equal(2d, ((IInputBorder)entry).StrokeThickness);

			VisualStateManager.GoToState(entry, VisualStateManager.CommonStates.Normal);

			// Back to the style's values.
			Assert.Null(((IInputBorder)entry).Stroke);
			Assert.Equal(0d, ((IInputBorder)entry).StrokeThickness);
		}

		[Theory]
		[InlineData("8", 8, 8, 8, 8)]
		[InlineData("0", 0, 0, 0, 0)]
		[InlineData("8,8,0,0", 8, 8, 0, 0)]
		[InlineData("1, 2, 3, 4", 1, 2, 3, 4)]
		public void CornerRadiusConvertsFromString(string value, double topLeft, double topRight, double bottomLeft, double bottomRight)
		{
			var converter = new CornerRadiusTypeConverter();

			var radius = (CornerRadius)converter.ConvertFromInvariantString(value);

			Assert.Equal(new CornerRadius(topLeft, topRight, bottomLeft, bottomRight), radius);
		}

		[Theory]
		[InlineData(nameof(Entry))]
		[InlineData(nameof(Editor))]
		[InlineData(nameof(Picker))]
		[InlineData(nameof(DatePicker))]
		[InlineData(nameof(TimePicker))]
		public void BorderPropertiesLoadFromXaml(string control)
		{
			var xaml = $@"<{control}
					xmlns=""http://schemas.microsoft.com/dotnet/2021/maui""
					xmlns:x=""http://schemas.microsoft.com/winfx/2009/xaml""
					Stroke=""Red""
					StrokeThickness=""0""
					CornerRadius=""8,8,0,0"" />";

			var view = Create(control);
			view.LoadFromXaml(xaml);
			var border = (IInputBorder)view;

			Assert.Equal(Colors.Red, Assert.IsType<SolidPaint>(border.Stroke).Color);
			Assert.Equal(0d, border.StrokeThickness);
			Assert.Equal(new CornerRadius(8, 8, 0, 0), border.CornerRadius);
		}

		[Fact]
		public void UniformCornerRadiusLoadsFromXaml()
		{
			var entry = new Entry();
			entry.LoadFromXaml(@"<Entry xmlns=""http://schemas.microsoft.com/dotnet/2021/maui"" CornerRadius=""8"" />");

			Assert.Equal(new CornerRadius(8), ((IInputBorder)entry).CornerRadius);
		}

		[Fact]
		public void HandlersMapTheBorderProperties()
		{
			string[] keys = [nameof(IInputBorder.Stroke), nameof(IInputBorder.StrokeThickness), nameof(IInputBorder.CornerRadius)];

			foreach (var mapper in new IPropertyMapper[] { EntryHandler.Mapper, EditorHandler.Mapper, PickerHandler.Mapper, DatePickerHandler.Mapper, TimePickerHandler.Mapper })
			{
				var mapped = mapper.GetKeys().ToList();
				Assert.All(keys, key => Assert.Contains(key, mapped));
			}
		}

		[Fact]
		public void ChangingAPropertyUpdatesTheHandler()
		{
			var calls = new List<string>();
			var mapper = new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper);

			foreach (var key in new[] { nameof(IInputBorder.Stroke), nameof(IInputBorder.StrokeThickness), nameof(IInputBorder.CornerRadius) })
				mapper.ModifyMapping(key, (_, _, _) => calls.Add(key));

			var entry = new Entry();
			var handler = new PlatformlessEntryHandler(mapper);
			handler.SetVirtualView(entry);
			calls.Clear();

			entry.Stroke = Colors.Red;
			entry.StrokeThickness = 0;
			entry.CornerRadius = new CornerRadius(8, 8, 0, 0);

			Assert.Equal(new[] { nameof(IInputBorder.Stroke), nameof(IInputBorder.StrokeThickness), nameof(IInputBorder.CornerRadius) }, calls);
		}

		[Theory]
		[MemberData(nameof(Controls))]
		public void InlineStrokeBrushInheritsTheBindingContext(string control)
		{
			var view = Create(control);
			var brush = new SolidColorBrush();
			brush.SetBinding(SolidColorBrush.ColorProperty, "Color");

			view.BindingContext = new { Color = Colors.Red };
			view.SetValue(StrokeProperty, brush);
			Assert.Equal(Colors.Red, brush.Color);

			view.BindingContext = new { Color = Colors.Blue };
			Assert.Equal(Colors.Blue, brush.Color);
		}

		[Theory]
		[MemberData(nameof(Controls))]
		public void ReplacedStrokeBrushIsDetached(string control)
		{
			var view = Create(control);
			var first = new SolidColorBrush();
			first.SetBinding(SolidColorBrush.ColorProperty, "Color");
			view.BindingContext = new { Color = Colors.Red };

			view.SetValue(StrokeProperty, first);
			Assert.Same(view.BindingContext, first.BindingContext);

			view.SetValue(StrokeProperty, new SolidColorBrush(Colors.Green));
			Assert.Null(first.BindingContext);

			view.BindingContext = new { Color = Colors.Blue };
			Assert.NotEqual(Colors.Blue, first.Color);
		}

		[Theory]
		[InlineData("Theme")]
		[InlineData(".")]
		public void ClearedStrokeDoesNotRetainTheSourceOfItsBindingContext(string path)
		{
			var brush = new SolidColorBrush(Colors.Red);
			var source = AttachAndClearStroke(brush, path);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.False(source.IsAlive);
			GC.KeepAlive(brush);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClearingSharedStrokeKeepsTheRemainingOwnersBindingContext(bool clearLastAttached)
		{
			var page = new VerticalStackLayout { BindingContext = new { Color = Colors.Red } };
			var brush = new SolidColorBrush();
			brush.SetBinding(SolidColorBrush.ColorProperty, "Color");
			var first = new Entry();
			var second = new Entry();
			page.Children.Add(first);
			page.Children.Add(second);
			first.Stroke = brush;
			second.Stroke = brush;
			var removed = clearLastAttached ? second : first;
			var remaining = clearLastAttached ? first : second;

			removed.Stroke = null;

			Assert.Same(brush, remaining.Stroke);
			Assert.Same(page.BindingContext, brush.BindingContext);
			Assert.Equal(Colors.Red, brush.Color);
			page.BindingContext = new { Color = Colors.Blue };
			Assert.Equal(Colors.Blue, brush.Color);

			remaining.Stroke = null;
			Assert.Null(brush.BindingContext);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClearingSharedBrushKeepsTheOtherControlsBindingContext(bool clearBorder)
		{
			var brush = new SolidColorBrush();
			brush.SetBinding(SolidColorBrush.ColorProperty, "Color");
			var border = new Border { BindingContext = new { Color = Colors.Red }, Stroke = brush };
			var entry = new Entry { BindingContext = new { Color = Colors.Blue }, Stroke = brush };
			Assert.Equal(Colors.Blue, brush.Color);

			if (clearBorder)
				border.Stroke = null;
			else
				entry.Stroke = null;

			Assert.Same(clearBorder ? entry.BindingContext : border.BindingContext, brush.BindingContext);
			Assert.Equal(clearBorder ? Colors.Blue : Colors.Red, brush.Color);
		}

		[Theory]
		[InlineData(nameof(Border), nameof(Border.Stroke))]
		[InlineData(nameof(BoxView), nameof(BoxView.Fill))]
		[InlineData(nameof(Shape), nameof(Shape.Fill))]
		[InlineData(nameof(Shape), nameof(Shape.Stroke))]
		[InlineData(nameof(VisualElement), nameof(VisualElement.Background))]
		public void ReplacingAnEqualSharedBrushReleasesTheOldOwner(string control, string propertyName)
		{
			(VisualElement, BindableProperty) brushOwner = (control, propertyName) switch
			{
				(nameof(Border), _) => (new Border(), Border.StrokeProperty),
				(nameof(BoxView), _) => (new BoxView(), BoxView.FillProperty),
				(nameof(Shape), nameof(Shape.Fill)) => (new Rectangle(), Shape.FillProperty),
				(nameof(Shape), nameof(Shape.Stroke)) => (new Rectangle(), Shape.StrokeProperty),
				(nameof(VisualElement), _) => (new ContentView(), VisualElement.BackgroundProperty),
				_ => throw new ArgumentOutOfRangeException(nameof(control)),
			};
			var (owner, property) = brushOwner;
			owner.BindingContext = new object();
			var original = new SolidColorBrush(Colors.Red);
			var replacement = new SolidColorBrush(Colors.Red);
			owner.SetValue(property, original);
			var entry = new Entry { BindingContext = new object(), Stroke = original };
			Assert.Same(entry.BindingContext, original.BindingContext);
			Assert.Equal(original, replacement);

			owner.SetValue(property, replacement);
			Assert.Same(replacement, owner.GetValue(property));
			var replacementContext = replacement.BindingContext;
			owner.ClearValue(property);
			entry.Stroke = null;

			Assert.Null(original.BindingContext);
			Assert.Same(owner.BindingContext, replacementContext);
			Assert.Null(replacement.BindingContext);
			GC.KeepAlive(owner);
		}

		[Fact]
		public void RemovingEntryWithLocalContextDoesNotLeaveItRootedByItsStroke()
		{
			var brush = new SolidColorBrush(Colors.Red);
			var page = new VerticalStackLayout();
			var source = RemoveEntryWithStroke(page, brush);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.False(source.IsAlive);
			GC.KeepAlive(brush);
			GC.KeepAlive(page);
		}

		[Fact]
		public async Task PoppingPageWithEntryReleasesTheStrokesInheritedBindingSource()
		{
			var navigation = new TestNavigationPage(true, new ContentPage());
			var window = new TestWindow(navigation);
			await navigation.NavigatingTask;
			var brush = new SolidColorBrush(Colors.Red);
			navigation.Resources["Stroke"] = brush;
			var source = new { Theme = new object() };
			var entry = new Entry { BindingContext = source, Stroke = brush };
			var layout = new VerticalStackLayout { Children = { entry } };
			var page = new ContentPage { Content = layout };
			brush.SetBinding(BindableObject.BindingContextProperty, "Theme");
			var binding = brush.GetContext(BindableObject.BindingContextProperty);

			await navigation.PushAsync(page);
			Assert.Same(window, entry.Window);
			Assert.Same(source, binding.InheritedBindingContext);
			Assert.Same(source.Theme, brush.BindingContext);
			Assert.Same(page, await navigation.PopAsync());
			Assert.Same(layout, entry.Parent);
			Assert.Null(entry.Window);
			Assert.Null(binding.InheritedBindingContext);
			Assert.Null(brush.BindingContext);

			await navigation.PushAsync(page);
			Assert.Same(source, binding.InheritedBindingContext);
			Assert.Same(source.Theme, brush.BindingContext);
			Assert.Same(page, await navigation.PopAsync());
			Assert.Null(binding.InheritedBindingContext);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task PoppingPageReleasesTheBindingSourceOfASharedStroke(bool entryOwnsContext)
		{
			var navigation = new TestNavigationPage(true, new ContentPage());
			var window = new TestWindow(navigation);
			await navigation.NavigatingTask;
			var brush = new SolidColorBrush(Colors.Red);
			brush.SetBinding(BindableObject.BindingContextProperty, "Theme");
			navigation.Resources["Stroke"] = brush;
			var borderSource = new { Theme = new object() };
			var entrySource = new { Theme = new object() };
			var border = new Border { BindingContext = borderSource };
			var entry = new Entry { BindingContext = entrySource };
			var layout = new VerticalStackLayout { Children = { entry, border } };
			var page = new ContentPage { Content = layout };
			var binding = brush.GetContext(BindableObject.BindingContextProperty);
			await navigation.PushAsync(page);
			Assert.Same(window, entry.Window);
			Assert.Same(window, border.Window);

			if (entryOwnsContext)
			{
				border.Stroke = brush;
				entry.Stroke = brush;
			}
			else
			{
				entry.Stroke = brush;
				border.Stroke = brush;
			}
			Assert.Same(entryOwnsContext ? entrySource : borderSource, binding.InheritedBindingContext);

			Assert.Same(page, await navigation.PopAsync());
			Assert.Null(entry.Window);
			Assert.Null(border.Window);
			Assert.Null(binding.InheritedBindingContext);
			Assert.Null(brush.BindingContext);

			await navigation.PushAsync(page);
			entry.Stroke = null;
			Assert.Same(borderSource, binding.InheritedBindingContext);
			Assert.Same(borderSource.Theme, brush.BindingContext);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference RemoveEntryWithStroke(VerticalStackLayout page, Brush brush)
		{
			var source = new { Theme = new object() };
			brush.SetBinding(BindableObject.BindingContextProperty, "Theme");
			var entry = new Entry { BindingContext = source, Stroke = brush };
			page.Children.Add(entry);
			Assert.Same(source.Theme, brush.BindingContext);
			Assert.True(page.Children.Remove(entry));
			Assert.Null(entry.Parent);

			page.Children.Add(entry);
			Assert.Same(source.Theme, brush.BindingContext);
			Assert.True(page.Children.Remove(entry));
			Assert.Same(brush, entry.Stroke);
			return new WeakReference(source);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference AttachAndClearStroke(Brush brush, string path)
		{
			var source = new { Theme = new object() };
			brush.SetBinding(BindableObject.BindingContextProperty, path);
			var entry = new Entry { BindingContext = source, Stroke = brush };
			Assert.Same(path == "." ? source : source.Theme, brush.BindingContext);
			entry.Stroke = null;
			Assert.Null(entry.Stroke);
			return new WeakReference(source);
		}

		[Theory]
		[MemberData(nameof(Controls))]
		public void InlineStrokeBrushResolvesDynamicResourcesFromTheControl(string control)
		{
			var parent = new ContentView();
			var view = Create(control);
			view.Parent = parent;
			var brush = new SolidColorBrush(Colors.Transparent);
			brush.SetDynamicResource(SolidColorBrush.ColorProperty, "BorderColor");
			parent.Resources["BorderColor"] = Colors.Red;
			view.SetValue(StrokeProperty, brush);
			Assert.Equal(Colors.Red, brush.Color);

			parent.Resources["BorderColor"] = Colors.Blue;
			Assert.Equal(Colors.Blue, brush.Color);

			view.SetValue(StrokeProperty, null);
			parent.Resources["BorderColor"] = Colors.Green;
			Assert.Equal(Colors.Blue, brush.Color);
		}

		[Fact]
		public void ChangingTheStrokeBrushUpdatesTheHandler()
		{
			var calls = 0;
			var mapper = new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper);
			mapper.ModifyMapping(nameof(IInputBorder.Stroke), (_, _, _) => calls++);

			var brush = new SolidColorBrush(Colors.Red);
			var entry = new Entry { Stroke = brush };
			var handler = new PlatformlessEntryHandler(mapper);
			handler.SetVirtualView(entry);
			calls = 0;

			brush.Color = Colors.Blue;
			Assert.Equal(1, calls);

			entry.Stroke = new SolidColorBrush(Colors.Green);
			calls = 0;
			brush.Color = Colors.Yellow;
			Assert.Equal(0, calls);
		}

		[Fact]
		public void ReplacingStrokeWithAnEqualBrushMovesTheHandlerObserver()
		{
			var calls = 0;
			var mapper = new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper);
			mapper.ModifyMapping(nameof(IInputBorder.Stroke), (_, _, _) => calls++);
			var original = new SolidColorBrush(Colors.Red);
			var replacement = new SolidColorBrush(Colors.Red);
			var entry = new Entry { Stroke = original };
			var handler = new PlatformlessEntryHandler(mapper);
			handler.SetVirtualView(entry);

			entry.Stroke = replacement;
			Assert.Same(replacement, entry.Stroke);
			calls = 0;

			original.Color = Colors.Yellow;
			Assert.Equal(0, calls);
			replacement.Color = Colors.Blue;
			Assert.Equal(1, calls);
		}

		[Fact]
		public void EditingAnExistingGradientStopUpdatesTheHandlerUntilTheStrokeIsCleared()
		{
			var calls = 0;
			var mapper = new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper);
			mapper.ModifyMapping(nameof(IInputBorder.Stroke), (_, _, _) => calls++);
			var stop = new GradientStop(Colors.Red, 0);
			var entry = new Entry
			{
				Stroke = new LinearGradientBrush(new GradientStopCollection { stop, new GradientStop(Colors.Blue, 1) })
			};
			var handler = new PlatformlessEntryHandler(mapper);
			handler.SetVirtualView(entry);
			calls = 0;

			stop.Color = Colors.Green;
			Assert.Equal(1, calls);
			stop.Offset = 0.25f;
			Assert.Equal(2, calls);

			entry.Stroke = null;
			calls = 0;
			stop.Offset = 0.5f;
			Assert.Equal(0, calls);
		}

		sealed class PlatformlessEntryHandler(IPropertyMapper mapper) : EntryHandler(mapper)
		{
			protected override object CreatePlatformView() => new object();
		}
	}
}
