using System;
using Android.Content;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Views.Accessibility;
using Android.Widget;
using Microsoft.Maui.Graphics;
using AConfiguration = Android.Content.Res.Configuration;
using AShapeDrawable = Android.Graphics.Drawables.ShapeDrawable;
using AShapes = Android.Graphics.Drawables.Shapes;
using AView = Android.Views.View;
using Color = Microsoft.Maui.Graphics.Color;

namespace Microsoft.Maui.Platform
{
	public class MauiPageControl : LinearLayout
	{
		const int DefaultPadding = 4;

		Drawable? _currentPageShape;
		Drawable? _pageShape;

		IIndicatorView? _indicatorView;

		bool _isTemplateIndicator;
		int _accessibleCount = -1;
		int _accessiblePosition = -1;
		LocaleList? _accessibleLocales;

		static readonly IndicatorAccessibilityDelegate _accessibilityDelegate = new();

		public MauiPageControl(Context? context) : base(context)
		{
		}

		public void SetIndicatorView(IIndicatorView? indicatorView)
		{
			_indicatorView = indicatorView;
			_accessibleCount = -1;
			if (indicatorView == null)
			{
				RemoveViews(0);
			}
		}

		public void ResetIndicators()
		{
			_pageShape = null;
			_currentPageShape = null;
			_isTemplateIndicator = false;

			if ((_indicatorView as ITemplatedIndicatorView)?.IndicatorsLayoutOverride == null)
			{
				UpdateShapes();
			}
			else
				UpdateIndicatorTemplate((_indicatorView as ITemplatedIndicatorView)?.IndicatorsLayoutOverride);

			UpdatePosition();
		}

		public void UpdatePosition()
		{
			if (_indicatorView == null || _isTemplateIndicator)
				return;

			var visibleCount = _indicatorView.GetMaximumVisible();
			UpdatePosition(GetIndexFromPosition(visibleCount), visibleCount);
		}

		void UpdatePosition(int index, int visibleCount)
		{
			if (visibleCount > 0)
				_accessibleLocales ??= Context?.Resources?.Configuration?.Locales;

			bool countChanged = _accessibleCount != visibleCount;
			int previousIndex = _accessiblePosition;
			var count = ChildCount;
			for (int i = 0; i < count; i++)
			{
				ImageView? view = GetChildAt(i) as ImageView;
				if (view == null)
					continue;
				var drawableToUse = index == i ? _currentPageShape : _pageShape;
				if (drawableToUse != view.Drawable)
					view.SetImageDrawable(drawableToUse);

				if (countChanged || (index != previousIndex && (i == index || i == previousIndex)))
					UpdateIndicatorAccessibility(view, i, index, visibleCount);
			}

			_accessibleCount = visibleCount;
			_accessiblePosition = index;
		}

		protected override void OnConfigurationChanged(AConfiguration? newConfig)
		{
			base.OnConfigurationChanged(newConfig);
			RefreshAccessibilityForLocaleChange();
		}

		protected override void OnAttachedToWindow()
		{
			base.OnAttachedToWindow();
			RefreshAccessibilityForLocaleChange();
		}

		void RefreshAccessibilityForLocaleChange()
		{
			if (_accessibleLocales == null)
				return;

			var locales = Context?.Resources?.Configuration?.Locales;
			if (_accessibleLocales.Equals(locales))
				return;

			_accessibleLocales = locales;
			_accessibleCount = -1;
			UpdatePosition();
		}

		public void UpdateIndicatorCount()
		{
			if (_indicatorView == null || Context == null || _isTemplateIndicator)
				return;

			var count = _indicatorView.GetMaximumVisible();
			var index = GetIndexFromPosition(count);

			RemoveViews(count);
			UpdatePosition(index, count);
			var childCount = ChildCount;

			for (int i = childCount; i < count; i++)
			{
				var imageView = new ImageView(Context)
				{
					Tag = i
				};

				if (Orientation == Orientation.Horizontal)
					imageView.SetPadding((int)Context.ToPixels(DefaultPadding), 0, (int)Context.ToPixels(DefaultPadding), 0);
				else
					imageView.SetPadding(0, (int)Context.ToPixels(DefaultPadding), 0, (int)Context.ToPixels(DefaultPadding));

				imageView.SetImageDrawable(index == i ? _currentPageShape : _pageShape);

				imageView.SetOnClickListener(new TEditClickListener(view =>
				{
					if (_indicatorView.IsEnabled && view?.Tag != null)
					{
						var position = (int)view.Tag;
						_indicatorView.Position = position;
					}
				}));

				// Set up accessibility after click listener so Clickable state is set correctly
				SetupIndicatorAccessibility(imageView, i, index, count);

				AddView(imageView);
			}
		}

		void UpdateIndicatorTemplate(ILayout? layout)
		{
			if (layout == null || _indicatorView?.Handler?.MauiContext == null)
				return;

			AView? handler = layout.ToPlatformForHandler(_indicatorView.Handler.MauiContext);
			_isTemplateIndicator = true;

			RemoveAllViews();
			AddView(handler);
		}

		void UpdateShapes()
		{
			if (_indicatorView == null)
				return;

			var indicatorColor = (_indicatorView.IndicatorColor as SolidPaint)?.Color;
			var selectedColor = (_indicatorView.SelectedIndicatorColor as SolidPaint)?.Color;
			if (indicatorColor == null && selectedColor == null)
				return;

			var isCircle = _indicatorView.IsCircleShape();
			_pageShape = GetShape(indicatorColor, isCircle);
			_currentPageShape = GetShape(selectedColor, isCircle);
		}

		internal void UpdateIndicatorColor(bool selected)
		{
			// A custom shape can change between updates, and templates keep their reset path.
			if (_indicatorView is not IIndicatorViewShapeHint { IsCircle: bool isCircle } ||
				_isTemplateIndicator || (_indicatorView as ITemplatedIndicatorView)?.IndicatorsLayoutOverride != null)
			{
				ResetIndicators();
				return;
			}

			if (selected)
				_currentPageShape = GetShape((_indicatorView.SelectedIndicatorColor as SolidPaint)?.Color, isCircle);
			else
				_pageShape = GetShape((_indicatorView.IndicatorColor as SolidPaint)?.Color, isCircle);

			UpdatePosition();
		}

		void SetupIndicatorAccessibility(ImageView imageView, int position, int selectedPosition, int totalItems)
		{
			if (_indicatorView is null)
			{
				return;
			}

			imageView.ImportantForAccessibility = ImportantForAccessibility.Yes;

			// Set accessibility delegate to prevent "button" announcement
			imageView.SetAccessibilityDelegate(_accessibilityDelegate);

			// Set the accessibility content description
			UpdateIndicatorAccessibility(imageView, position, selectedPosition, totalItems);
		}

		void UpdateIndicatorAccessibility(ImageView imageView, int position, int selectedPosition, int totalItems)
		{
			if (_indicatorView is null || Context is not { } context)
			{
				return;
			}

			var itemNumber = position + 1;
			var isSelected = position == selectedPosition;

			// Use localized string resources for TalkBack announcements
			var contentDescription = isSelected
				? context.GetString(Resource.String.indicator_item_accessible_description_selected, Java.Lang.Integer.ValueOf(itemNumber), Java.Lang.Integer.ValueOf(totalItems))
				: context.GetString(Resource.String.indicator_item_accessible_description, Java.Lang.Integer.ValueOf(itemNumber), Java.Lang.Integer.ValueOf(totalItems));

			imageView.ContentDescription = contentDescription;

			// Prevent "double tap to activate" announcement for the already-selected indicator
			imageView.Clickable = !isSelected;

			// Force TalkBack to announce the updated description for the selected item
			if (isSelected && imageView.IsAccessibilityFocused)
			{
				// Send accessibility event to make TalkBack re-announce the updated content
				imageView.SendAccessibilityEvent(EventTypes.ViewAccessibilityFocused);
			}
		}

		AShapeDrawable? GetShape(Color? color, bool isCircle)
		{
			if (color == null || _indicatorView == null || Context is not { } context)
				return null;

			AShapeDrawable shape;

			if (isCircle)
				shape = new AShapeDrawable(new AShapes.OvalShape());
			else
				shape = new AShapeDrawable(new AShapes.RectShape());

			var indicatorSize = (int)context.ToPixels(_indicatorView.IndicatorSize);
			shape.SetIntrinsicHeight(indicatorSize);
			shape.SetIntrinsicWidth(indicatorSize);

			shape.Paint?.Color = color.ToPlatform();
			return shape;
		}

		int GetIndexFromPosition(int maxVisible)
		{
			if (_indicatorView == null)
				return 0;

			var position = _indicatorView.Position;
			return Math.Max(0, position >= maxVisible ? maxVisible - 1 : position);
		}

		void RemoveViews(int startAt)
		{
			if (_isTemplateIndicator)
				return;

			var count = ChildCount;
			for (int i = startAt; i < count; i++)
			{
				var imageView = GetChildAt(ChildCount - 1);
				imageView?.SetOnClickListener(null);
				RemoveView(imageView);
			}
		}

		class TEditClickListener : Java.Lang.Object, IOnClickListener
		{
			Action<AView?>? _command;

			public TEditClickListener(Action<AView?> command)
			{
				_command = command;
			}

			public void OnClick(AView? v)
			{
				_command?.Invoke(v);
			}
			protected override void Dispose(bool disposing)
			{
				if (disposing)
				{
					_command = null;
				}
				base.Dispose(disposing);
			}
		}

		class IndicatorAccessibilityDelegate : AccessibilityDelegate
		{
			public override void OnInitializeAccessibilityNodeInfo(AView? host, AccessibilityNodeInfo? info)
			{
				if (host is null || info is null)
				{
					return;
				}

				base.OnInitializeAccessibilityNodeInfo(host, info);

				// Set class name to avoid "button" announcement
				info.ClassName = "android.view.View";
			}
		}
	}
}
