using System.Threading.Tasks;
using Android.Graphics.Drawables.Shapes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using AImageView = Android.Widget.ImageView;
using AShapeDrawable = Android.Graphics.Drawables.ShapeDrawable;
using MauiResource = Microsoft.Maui.Resource;

namespace Microsoft.Maui.DeviceTests
{
	public class IndicatorViewTests : ControlsHandlerTestBase
	{
		[Fact]
		public Task TintUpdatesOnlyTheAffectedDrawable() => InvokeOnMainThreadAsync(() =>
		{
			var indicator = new IndicatorView { Count = 2 };
			var control = CreateHandler<IndicatorViewHandler>(indicator).PlatformView;
			var selected = GetDot(control, 0);
			var unselected = GetDot(control, 1);
			var originalSelected = GetDrawable(selected);

			indicator.IndicatorColor = Colors.Red;
			Assert.Same(originalSelected, selected.Drawable);
			var redDrawable = GetDrawable(unselected);
			Assert.IsType<OvalShape>(redDrawable.Shape);
			Assert.Equal(Colors.Red.ToPlatform(), redDrawable.Paint.Color);

			indicator.SelectedIndicatorColor = Colors.Blue;
			Assert.Same(redDrawable, unselected.Drawable);
			Assert.Equal(Colors.Blue.ToPlatform(), GetDrawable(selected).Paint.Color);

			indicator.IndicatorsShape = IndicatorShape.Square;
			Assert.IsType<RectShape>(GetDrawable(selected).Shape);
			Assert.IsType<RectShape>(GetDrawable(unselected).Shape);
			Assert.Equal(Colors.Blue.ToPlatform(), GetDrawable(selected).Paint.Color);
			Assert.Equal(Colors.Red.ToPlatform(), GetDrawable(unselected).Paint.Color);
		});

		[Fact]
		public Task PositionAndVisibleCountUpdateDotAccessibility() => InvokeOnMainThreadAsync(() =>
		{
			var indicator = new IndicatorView { Count = 3 };
			var control = CreateHandler<IndicatorViewHandler>(indicator).PlatformView;
			var first = GetDot(control, 0);
			var last = GetDot(control, 2);
			var context = control.Context!;
			Assert.Equal(context.GetString(MauiResource.String.indicator_item_accessible_description_selected,
				Java.Lang.Integer.ValueOf(1), Java.Lang.Integer.ValueOf(3)), first.ContentDescription);
			Assert.False(first.Clickable);
			Assert.True(last.Clickable);

			// A tint or selection change must not rewrite a label whose meaning did not change.
			const string unchanged = "Unchanged label";
			var middle = GetDot(control, 1);
			middle.ContentDescription = unchanged;
			indicator.Position = 2;
			Assert.True(first.Clickable);
			Assert.Equal(context.GetString(MauiResource.String.indicator_item_accessible_description,
				Java.Lang.Integer.ValueOf(1), Java.Lang.Integer.ValueOf(3)), first.ContentDescription);
			Assert.Equal(context.GetString(MauiResource.String.indicator_item_accessible_description_selected,
				Java.Lang.Integer.ValueOf(3), Java.Lang.Integer.ValueOf(3)), last.ContentDescription);
			Assert.False(last.Clickable);
			Assert.Equal(unchanged, middle.ContentDescription);

			indicator.SelectedIndicatorColor = Colors.Blue;
			Assert.Equal(unchanged, middle.ContentDescription);

			indicator.MaximumVisible = 2;
			Assert.Equal(2, control.ChildCount);
			Assert.Equal(context.GetString(MauiResource.String.indicator_item_accessible_description,
				Java.Lang.Integer.ValueOf(1), Java.Lang.Integer.ValueOf(2)), first.ContentDescription);
			Assert.False(middle.Clickable);
			Assert.Equal(context.GetString(MauiResource.String.indicator_item_accessible_description_selected,
				Java.Lang.Integer.ValueOf(2), Java.Lang.Integer.ValueOf(2)), middle.ContentDescription);

			Assert.True(first.PerformClick());
			Assert.Equal(0, indicator.Position);
			Assert.False(first.Clickable);
			Assert.True(middle.Clickable);
		});

		[Fact]
		public Task TintAndPositionPreserveTemplateAndRestoreDotsWhenRemoved() => InvokeOnMainThreadAsync(() =>
		{
			var indicator = new IndicatorView { Count = 2 };
			var control = CreateHandler<IndicatorViewHandler>(indicator).PlatformView;
			indicator.IndicatorTemplate = new DataTemplate(() => new Grid());
			Assert.Equal(1, control.ChildCount);
			var template = Assert.IsAssignableFrom<LayoutViewGroup>(control.GetChildAt(0));

			indicator.IndicatorColor = Colors.Red;
			indicator.Position = 1;
			Assert.Equal(1, control.ChildCount);
			Assert.Same(template, control.GetChildAt(0));

			indicator.IndicatorTemplate = null;
			Assert.Equal(2, control.ChildCount);
			Assert.True(GetDot(control, 0).Clickable);
			Assert.False(GetDot(control, 1).Clickable);
			Assert.Equal(Colors.Red.ToPlatform(), GetDrawable(GetDot(control, 0)).Paint.Color);
		});

		static AImageView GetDot(MauiPageControl control, int index) => Assert.IsType<AImageView>(control.GetChildAt(index));

		static AShapeDrawable GetDrawable(AImageView dot) => Assert.IsType<AShapeDrawable>(dot.Drawable);
	}
}
