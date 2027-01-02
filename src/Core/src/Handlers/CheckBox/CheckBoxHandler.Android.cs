using System;
using Android.Content;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.Widget;
using Google.Android.Material.CheckBox;
using Microsoft.Maui.Graphics;
using AView = Android.Views.View;

namespace Microsoft.Maui.Handlers
{
	public partial class CheckBoxHandler : ViewHandler<ICheckBox, AppCompatCheckBox>
	{
		(Java.Lang.ICharSequence? Text, float Size)? _nativeCaption;

		public override bool NeedsContainer =>
			(VirtualView as ICheckBoxContent)?.Content is IView || base.NeedsContainer;

		protected override void SetupContainer() =>
			WrapperView.SetupContainer(PlatformView, Context, ContainerView, SetContainerView, static context => new CheckBoxContentHost(context));

		void UpdateContentFlowDirection(ICheckBox check)
		{
			if (ContainerView is CheckBoxContentHost host)
			{
				host.UpdateContentFlowDirection(check);
			}
		}

		protected override void RemoveContainer()
		{
			if (ContainerView is CheckBoxContentHost host)
			{
				host.SetContent(null, null);
				ClearBackground(host);
			}

			base.RemoveContainer();
		}

		partial void UpdateContent(object? content)
		{
			if (PlatformView is not { } native)
			{
				return;
			}

			var hadViewContent = ContainerView is CheckBoxContentHost { HasContent: true };
			UpdateCaption(native, content);
			UpdateValue(nameof(IViewHandler.ContainerView));

			if (ContainerView is CheckBoxContentHost host)
			{
				var child = content as IView;
				host.SetContent(child, child?.ToPlatform(MauiContext ?? throw new InvalidOperationException("CheckBox content requires a MAUI context.")));
				host.UpdateContentFlowDirection(VirtualView);
			}

			var hasViewContent = ContainerView is CheckBoxContentHost { HasContent: true };
			if (hadViewContent != hasViewContent)
			{
				UpdateValue(nameof(IView.MinimumWidth));
				UpdateValue(nameof(IView.MinimumHeight));
				UpdateValue(nameof(ICheckBox.Background));
			}
		}

		void UpdateCaption(AppCompatCheckBox native, object? content)
		{
			if (content is null)
			{
				if (_nativeCaption is { } caption)
				{
					native.TextFormatted = caption.Text;
					native.SetTextSize(global::Android.Util.ComplexUnitType.Px, caption.Size);
					_nativeCaption = null;
				}

				return;
			}

			_nativeCaption ??= (native.TextFormatted, native.TextSize);
			var text = content as string;
			if (!string.IsNullOrEmpty(text))
			{
				var fontSize = this.GetRequiredService<IFontManager>().GetFontSize(Font.Default);
				native.SetTextSize(fontSize.Unit, fontSize.Value);
			}

			native.Text = text ?? string.Empty;
		}

		protected override AppCompatCheckBox CreatePlatformView()
		{
			var platformCheckBox = new MauiCheckBox(MauiMaterialContextThemeWrapper.Create(Context))
			{
				SoundEffectsEnabled = false
			};

			platformCheckBox.SoundEffectsEnabled = false;
			platformCheckBox.SetClipToOutline(true);
			return platformCheckBox;
		}

		protected override void ConnectHandler(AppCompatCheckBox platformView)
		{
			if (platformView is MauiCheckBox checkBox)
				checkBox.SetHandler(this);
			else
				platformView.CheckedChange += OnCheckedChange;

			base.ConnectHandler(platformView);
		}

		protected override void DisconnectHandler(AppCompatCheckBox platformView)
		{
			if (platformView is MauiCheckBox checkBox)
				checkBox.SetHandler(null);
			else
				platformView.CheckedChange -= OnCheckedChange;

			_nativeCaption = null;
			base.DisconnectHandler(platformView);
		}

		partial void DetachPlatformContent()
		{
			if (ContainerView is CheckBoxContentHost host)
			{
				host.DetachContent();
			}
		}

		static void MapMinimumWidth(ICheckBoxHandler handler, ICheckBox check)
		{
			if (handler.ContainerView is CheckBoxContentHost host && (check as ICheckBoxContent)?.Content is IView)
			{
				// Batched initialization can set the minimum on the glyph again when reusing the handler.
				if (handler.PlatformView is { MinimumWidth: not 0 } glyph)
					glyph.SetMinimumWidth(0);

				host.UpdateMinimumWidth(check);
			}
			else
				PropertyMapper.GetPropertyDirect(ViewMapper, nameof(IView.MinimumWidth))?.Invoke(handler, check);
		}

		static void MapMinimumHeight(ICheckBoxHandler handler, ICheckBox check)
		{
			if (handler.ContainerView is CheckBoxContentHost host && (check as ICheckBoxContent)?.Content is IView)
			{
				if (handler.PlatformView is { MinimumHeight: not 0 } glyph)
					glyph.SetMinimumHeight(0);

				host.UpdateMinimumHeight(check);
			}
			else
				PropertyMapper.GetPropertyDirect(ViewMapper, nameof(IView.MinimumHeight))?.Invoke(handler, check);
		}

		// This is an Android-specific mapping
		public static partial void MapBackground(ICheckBoxHandler handler, ICheckBox check)
		{
			if (handler.PlatformView is not { } native)
			{
				return;
			}

			if (handler.ContainerView is CheckBoxContentHost host)
			{
				if (host.HasContent)
				{
					ClearBackground(native);
					var paint = check.Background;
					if (paint.IsNullOrEmpty())
					{
						ClearBackground(host);
					}
					else
					{
						host.UpdateBackground(paint);
					}

					return;
				}

				ClearBackground(host);
			}

			native.UpdateBackground(check);
		}

		static void ClearBackground(AView view)
		{
			var background = view.Background;
			if (background is not null)
			{
				view.Background = null;
				(background as MauiDrawable)?.Dispose();
			}
		}

		public static partial void MapIsChecked(ICheckBoxHandler handler, ICheckBox check)
		{
			handler.PlatformView?.UpdateIsChecked(check);
		}

		public static partial void MapForeground(ICheckBoxHandler handler, ICheckBox check)
		{
			handler.PlatformView?.UpdateForeground(check);
		}

		void OnCheckedChange(object? sender, CompoundButton.CheckedChangeEventArgs e) =>
			OnCheckedChange(e.IsChecked);

		void OnCheckedChange(bool isChecked)
		{
			// MapIsChecked's own update echoes back here while the property is still being set; writing the same value again
			// would only queue a redundant handler write.
			if (VirtualView is { } view && view.IsChecked != isChecked)
				view.IsChecked = isChecked;
		}

		sealed class MauiCheckBox(Context context) : MaterialCheckBox(context), CompoundButton.IOnCheckedChangeListener, IReportsFocusChanges
		{
			protected override void OnFocusChanged(bool gainFocus, FocusSearchDirection direction, global::Android.Graphics.Rect? previouslyFocusedRect)
			{
				var notifyAfterNative = PlatformFocusTracker.OnFocusChangedBeforeNativeCallbacks(this, gainFocus);
				base.OnFocusChanged(gainFocus, direction, previouslyFocusedRect);
				if (notifyAfterNative)
					PlatformFocusTracker.OnFocusChangedAfterNativeCallbacks(this, gainFocus);
			}

			WeakReference<CheckBoxHandler>? _handler;
			CompoundButton.IOnCheckedChangeListener? _appListener;

			internal void SetHandler(CheckBoxHandler? handler)
			{
				_handler = handler is null ? null : new(handler);
				base.SetOnCheckedChangeListener(handler is null ? _appListener : this);
			}

			public override void SetOnCheckedChangeListener(CompoundButton.IOnCheckedChangeListener? listener)
			{
				// The generated CheckedChange event also uses this single native listener slot.
				_appListener = listener;
				if (_handler is null)
					base.SetOnCheckedChangeListener(listener);
			}

			void CompoundButton.IOnCheckedChangeListener.OnCheckedChanged(CompoundButton buttonView, bool isChecked)
			{
				var appListener = _appListener;
				if (_handler?.TryGetTarget(out var handler) == true)
					handler.OnCheckedChange(isChecked);

				appListener?.OnCheckedChanged(buttonView, isChecked);
			}
		}

		sealed class CheckBoxContentHost(Context context) : WrapperView(context)
		{
			IView? _content;
			ContentSlot? _contentSlot;
			Size _glyph;

			public bool HasContent => _contentSlot is not null;

			public void DetachContent()
			{
				_contentSlot?.RemoveAllViews();
				_content = null;
			}

			internal override void RestoreChildrenVisibility()
			{
				if (GetChildAt(0) is AppCompatCheckBox glyph)
				{
					glyph.Visibility = ViewStates.Visible;
				}
			}

			public void UpdateContentFlowDirection(ICheckBox check)
			{
				if (_contentSlot is { } slot)
				{
					slot.LayoutDirection = Platform.ViewExtensions.GetLayoutDirection(check);
				}

				RequestLayout();
			}

			public void SetContent(IView? content, AView? nativeContent)
			{
				if (nativeContent is null)
				{
					if (_contentSlot is { } slot)
					{
						slot.RemoveAllViews();
						RemoveView(slot);
						_contentSlot = null;
						SetMinimumWidth(0);
						SetMinimumHeight(0);
					}
				}
				else
				{
					if (_contentSlot is null)
					{
						_contentSlot = new ContentSlot(Context ?? throw new InvalidOperationException("CheckBox content requires an Android context."));
						_contentSlot.SetClipChildren(false);
						AddView(_contentSlot);
					}

					if (_contentSlot.GetChildAt(0) != nativeContent)
					{
						_contentSlot.RemoveAllViews();
						_contentSlot.AddView(nativeContent);
					}
				}

				_content = content;
				Clickable = content is not null;
				ImportantForAccessibility = ImportantForAccessibility.No;
				RequestLayout();
			}

			protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
			{
				if (_content is not { } content || GetChildAt(0) is not AppCompatCheckBox glyph || Context is not { } context)
				{
					base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
					return;
				}

				var unconstrained = MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified);
				glyph.Measure(unconstrained, unconstrained);
				_glyph = context.FromPixels(glyph.MeasuredWidth, glyph.MeasuredHeight);
				var size = MeasureContent(content, _glyph, widthMeasureSpec.ToDouble(context), heightMeasureSpec.ToDouble(context));
				SetMeasuredDimension(
					ResolveSize(Math.Max(MinimumWidth, (int)Math.Ceiling(context.ToPixels(size.Width))), widthMeasureSpec),
					ResolveSize(Math.Max(MinimumHeight, (int)Math.Ceiling(context.ToPixels(size.Height))), heightMeasureSpec));
			}

			protected override void OnLayout(bool changed, int left, int top, int right, int bottom)
			{
				base.OnLayout(changed, left, top, right, bottom);

				if (_content is not { } content || _contentSlot is not { } slot ||
					GetChildAt(0) is not AppCompatCheckBox glyph || Context is not { } context)
				{
					return;
				}

				var bounds = new Rect(0, 0, context.FromPixels(right - left), context.FromPixels(bottom - top));
				var width = Math.Min(right - left, (int)context.ToPixels(_glyph.Width));
				var height = Math.Min(bottom - top, (int)context.ToPixels(_glyph.Height));
				var isRightToLeft = glyph.LayoutDirection == LayoutDirection.Rtl;
				var x = isRightToLeft ? right - left - width : 0;
				var y = (bottom - top - height) / 2;
				glyph.Measure(MeasureSpec.MakeMeasureSpec(width, MeasureSpecMode.Exactly), MeasureSpec.MakeMeasureSpec(height, MeasureSpecMode.Exactly));
				glyph.Layout(x, y, x + width, y + height);
				slot.Measure(MeasureSpec.MakeMeasureSpec(right - left, MeasureSpecMode.Exactly), MeasureSpec.MakeMeasureSpec(bottom - top, MeasureSpecMode.Exactly));
				slot.Layout(0, 0, right - left, bottom - top);
				// Android mirrors child coordinates relative to the slot, not the glyph.
				var slotMirrors = slot.LayoutDirection == LayoutDirection.Rtl;
				content.Arrange(GetContentBounds(context.FromPixels(width), bounds, isRightToLeft != slotMirrors));
			}

			public override bool PerformClick() =>
				GetChildAt(0) is AppCompatCheckBox { Enabled: true } glyph && glyph.PerformClick();

			sealed class ContentSlot(Context context) : ViewGroup(context)
			{
				protected override void OnLayout(bool changed, int left, int top, int right, int bottom)
				{
					// The check box arranges the MAUI child after positioning this slot.
				}
			}
		}
	}
}