#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;
using PointF = CoreGraphics.CGPoint;
using RectangleF = CoreGraphics.CGRect;
using SizeF = CoreGraphics.CGSize;

namespace Microsoft.Maui.Controls.Compatibility.Platform.iOS
{
	public static class ToolbarItemExtensions
	{
		public static UIBarButtonItem ToUIBarButtonItem(this ToolbarItem item, bool forceName)
		{
			return ToUIBarButtonItem(item, false, false);
		}

		public static UIBarButtonItem ToUIBarButtonItem(this ToolbarItem item, bool forceName = false, bool forcePrimary = false)
		{
			return ToUIBarButtonItem(item, forceName, forcePrimary,
				!OperatingSystem.IsMacCatalyst() && OperatingSystem.IsIOSVersionAtLeast(27, 1));
		}

		internal static UIBarButtonItem ToUIBarButtonItem(this ToolbarItem item, bool forceName, bool forcePrimary, bool useTitleAndImage)
		{
			if (item.Order == ToolbarItemOrder.Secondary && !forcePrimary)
				return new SecondaryToolbarItem(item);
			return new PrimaryToolbarItem(item, forceName, useTitleAndImage);
		}

		internal static SecondarySubToolbarItem ToSecondarySubToolbarItem(this ToolbarItem item)
		{
			return new SecondarySubToolbarItem(item, CreateSecondaryPlatformAction(item));
		}

		internal static UIMenu CreateSecondaryMenu(List<(ToolbarItem Item, UIMenuElement Action)> items)
		{
			var actions = new UIMenuElement[items.Count];
			var groups = new ToolbarItemGroupTracker();
			List<UIMenuElement> sections = null;
			int start = 0;

			for (int itemIndex = 0; itemIndex < items.Count; itemIndex++)
			{
				var (item, action) = items[itemIndex];
				actions[itemIndex] = action;
				if (groups.StartsNewGroup(item.Group))
				{
					(sections ??= []).Add(CreateSection(actions[start..itemIndex]));
					start = itemIndex;
				}
			}

			if (sections is not null)
			{
				sections.Add(CreateSection(actions[start..]));
			}

			return UIMenu.Create(string.Empty, null, UIMenuIdentifier.Edit,
				UIMenuOptions.DisplayInline, sections?.ToArray() ?? actions);

			static UIMenu CreateSection(UIMenuElement[] children) =>
				UIMenu.Create(string.Empty, null, UIMenuIdentifier.None, UIMenuOptions.DisplayInline, children);
		}

		internal static UIAction CreateSecondaryPlatformAction(ToolbarItem item)
		{
			var weakItem = new WeakReference<ToolbarItem>(item);

			var action = UIAction.Create(item.Text ?? string.Empty, null, null, _ =>
			{
				if (weakItem.TryGetTarget(out var targetItem))
				{
					if (targetItem is IMenuItemController menuItemController)
					{
						menuItemController.Activate();
					}
					else
					{
						targetItem.Command?.Execute(targetItem.CommandParameter);
					}
				}
			});

			action.Image = item.IconImageSource?.GetPlatformMenuImage(item.FindMauiContext());
			action.UpdateIsEnabled(item.IsEnabled);

			if (!string.IsNullOrEmpty(item.AutomationId))
				action.AccessibilityIdentifier = item.AutomationId;

			return action;
		}

		static UIImage ScaleImageToSystemDefaults(ImageSource imageSource, UIImage uIImage)
		{
			var icon = uIImage;

			var originalImageSize = icon?.Size ?? CGSize.Empty;

			// The largest height you can use for navigation bar icons in iOS.
			// Per Apple's Human Interface Guidelines, the navigation bar height is 44 points,
			// so using the full height ensures maximum visual clarity and maintains consistency
			// with iOS design standards. This allows icons to utilize the entire available
			// vertical space within the navigation bar container.
			var defaultIconHeight = 44f;
			var buffer = 0.1;
			// We only check height because the navigation bar constrains vertical space (44pt height),
			// but allows horizontal flexibility. Width can vary based on icon design and content,
			// while height must fit within the fixed navigation bar bounds to avoid clipping.

			// if the image is bigger than the default available size, resize it
			if (icon is not null && originalImageSize.Height - defaultIconHeight > buffer)
			{
				if (imageSource is not FontImageSource fontImageSource || !fontImageSource.IsSet(FontImageSource.SizeProperty))
				{
					icon = icon.ResizeImageSource(originalImageSize.Width, defaultIconHeight, originalImageSize);
				}
			}

			return icon;
		}

		sealed class PrimaryToolbarItem : UIBarButtonItem
		{
			readonly bool _forceName;
			readonly WeakReference<ToolbarItem> _item;
			readonly bool _useTitleAndImage;
			[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The image result is disposed when replaced and when the toolbar item is disposed.")]
			IDisposable _imageSourceResult;
			int _imageLoadVersion;
			bool _isDisposed;

			public PrimaryToolbarItem(ToolbarItem item, bool forceName, bool useTitleAndImage)
			{
				_forceName = forceName;
				_item = new(item);
				_useTitleAndImage = useTitleAndImage;

				UpdateContentAndStyle(item);
				UpdateIsEnabled(item);

				Clicked += OnClicked;
				item.PropertyChanged += OnPropertyChanged;
				UpdateBadge(item);

				if (item != null && !string.IsNullOrEmpty(item.AutomationId))
					AccessibilityIdentifier = item.AutomationId;

#pragma warning disable CS0618 // Type or member is obsolete
				this.SetAccessibilityHint(item);
				this.SetAccessibilityLabel(item);
#pragma warning restore CS0618 // Type or member is obsolete
			}

			void OnClicked(object sender, EventArgs e)
			{
				if (_item.TryGetTarget(out var item))
				{
					((IMenuItemController)item).Activate();
				}
			}

			protected override void Dispose(bool disposing)
			{
				if (disposing)
				{
					_isDisposed = true;
					_imageLoadVersion++;
					Image = null;
					_imageSourceResult?.Dispose();
					_imageSourceResult = null;

					if (_item.TryGetTarget(out var item))
						item.PropertyChanged -= OnPropertyChanged;
				}
				base.Dispose(disposing);
			}

			[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The ToolbarItem PropertyChanged subscription is removed in Dispose.")]
			void OnPropertyChanged(object sender, PropertyChangedEventArgs e)
			{
				if (!_item.TryGetTarget(out var item))
					return;

				if (e.PropertyName == MenuItem.IsEnabledProperty.PropertyName)
					UpdateIsEnabled(item);
				else if (e.PropertyName == MenuItem.TextProperty.PropertyName)
				{
					if (_useTitleAndImage || item.IconImageSource == null || item.IconImageSource.IsEmpty || _forceName)
						Title = item.Text;
				}
				else if (e.PropertyName == MenuItem.IconImageSourceProperty.PropertyName)
				{
					UpdateContentAndStyle(item);
				}
				else if (e.PropertyName == nameof(ToolbarItem.BadgeText) || e.PropertyName == nameof(ToolbarItem.BadgeColor) || e.PropertyName == nameof(ToolbarItem.BadgeTextColor))
					UpdateBadge(item);
#pragma warning disable CS0618 // Type or member is obsolete
				else if (e.PropertyName == AutomationProperties.HelpTextProperty.PropertyName)
					this.SetAccessibilityHint(item);
				else if (e.PropertyName == AutomationProperties.NameProperty.PropertyName)
					this.SetAccessibilityLabel(item);
#pragma warning restore CS0618 // Type or member is obsolete
			}

			void UpdateContentAndStyle(ToolbarItem item)
			{
				var imageSource = item?.IconImageSource;
				if (!_forceName && imageSource is not null && !imageSource.IsEmpty)
				{
					if (_useTitleAndImage)
						Title = item.Text;

					UpdateIcon(item, imageSource);
				}
				else
				{
					UpdateTextAndStyle(item);
				}
			}

			void UpdateIcon(ToolbarItem item, ImageSource imageSource)
			{
				var mauiContext = item.FindMauiContext();
				if (mauiContext is null)
					return;

				var loadVersion = ++_imageLoadVersion;
				imageSource.LoadImage(mauiContext, result =>
				{
					if (_isDisposed ||
						loadVersion != _imageLoadVersion ||
						!_item.TryGetTarget(out var currentItem) ||
						!ReferenceEquals(currentItem.IconImageSource, imageSource))
					{
						result?.Dispose();
						return;
					}

					if (result?.Value is null)
					{
						Image = null;
						Style = UIBarButtonItemStyle.Plain;
						result?.Dispose();
						_imageSourceResult?.Dispose();
						_imageSourceResult = null;
						return;
					}

					var previousResult = _imageSourceResult;
					_imageSourceResult = result;
					Image = result.Value;
					Style = UIBarButtonItemStyle.Plain;
					previousResult?.Dispose();
				});
			}

			void UpdateIsEnabled(ToolbarItem item)
			{
				Enabled = item.IsEnabled;
			}

			void UpdateTextAndStyle(ToolbarItem item)
			{
				_imageLoadVersion++;
				Image = null;
				_imageSourceResult?.Dispose();
				_imageSourceResult = null;
				Title = item.Text;
#pragma warning disable CA1416, CA1422 // TODO: [UnsupportedOSPlatform("ios8.0")]
				Style = UIBarButtonItemStyle.Bordered;
#pragma warning restore CA1416, CA1422
			}

			void UpdateBadge(ToolbarItem item)
			{
				// UIBarButtonItem.Badge is only available on iOS 26+ / MacCatalyst 26+
				if (!OperatingSystem.IsIOSVersionAtLeast(26) && !OperatingSystem.IsMacCatalystVersionAtLeast(26))
					return;

				var badgeText = item.BadgeText;

				if (badgeText is null)
				{
#pragma warning disable CA1416 // Validate platform compatibility
					this.Badge = null;
#pragma warning restore CA1416
					return;
				}

#pragma warning disable CA1416 // Validate platform compatibility
				UIBarButtonItemBadge badge;
				if (badgeText.Length == 0)
					badge = UIBarButtonItemBadge.CreateIndicatorBadge();
				else if (int.TryParse(badgeText, out var count) && count >= 0)
					badge = UIBarButtonItemBadge.Create((nuint)count);
				else
					badge = UIBarButtonItemBadge.Create(badgeText);

				if (item.BadgeColor is not null)
					badge.BackgroundColor = item.BadgeColor.ToPlatform();

				if (item.BadgeTextColor is not null)
					badge.ForegroundColor = item.BadgeTextColor.ToPlatform();

				this.Badge = badge;
#pragma warning restore CA1416
			}
		}

		internal sealed class SecondarySubToolbarItem
		{
			readonly WeakReference<UIAction> _nativeItem;

			public UIAction PlatformAction
			{
				get
				{
					if (_nativeItem.TryGetTarget(out var nativeItem))
					{
						return nativeItem;
					}

					return null;
				}
			}

			public SecondarySubToolbarItem(ToolbarItem item, UIAction nativeItem)
			{
				_nativeItem = new(nativeItem);

				UpdateText(item);
				UpdateIcon(item);
				UpdateIsEnabled(item);

				if (item is not null && !string.IsNullOrEmpty(item.AutomationId)
					&& _nativeItem.TryGetTarget(out var nativeAction))
				{
					nativeAction.AccessibilityIdentifier = item.AutomationId;
				}

				//this.SetAccessibilityHint(item);
				//this.SetAccessibilityLabel(item);
			}

			void UpdateIcon(ToolbarItem item)
			{
				if (_nativeItem.TryGetTarget(out var nativeItem))
				{
					nativeItem.Image = item.IconImageSource?.GetPlatformMenuImage(item.FindMauiContext());
				}
			}

			void UpdateIsEnabled(ToolbarItem item)
			{
				if (_nativeItem.TryGetTarget(out var nativeItem))
				{
					nativeItem.UpdateIsEnabled(item.IsEnabled);
				}
			}

			void UpdateText(ToolbarItem item)
			{
				if (_nativeItem.TryGetTarget(out var nativeItem))
				{
					nativeItem.Title = item.Text ?? string.Empty;
				}
			}
		}

		sealed class SecondaryToolbarItem : UIBarButtonItem
		{
			[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The content view is owned by this toolbar item and released after its TouchUpInside subscription is removed in Dispose.")]
			SecondaryToolbarItemContent _content;
			readonly WeakReference<ToolbarItem> _item;

			public SecondaryToolbarItem(ToolbarItem item) : base(new SecondaryToolbarItemContent())
			{
				_content = (SecondaryToolbarItemContent)CustomView;
				_item = new(item);
				UpdateText(item);
				UpdateIcon(item);
				UpdateIsEnabled(item);

				_content.TouchUpInside += OnClicked;
				item.PropertyChanged += OnPropertyChanged;

				if (item != null && !string.IsNullOrEmpty(item.AutomationId))
					AccessibilityIdentifier = item.AutomationId;
#pragma warning disable CS0618 // Type or member is obsolete
				this.SetAccessibilityHint(item);
				this.SetAccessibilityLabel(item);
#pragma warning restore CS0618 // Type or member is obsolete
			}

			[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The TouchUpInside subscription is removed in Dispose.")]
			void OnClicked(object sender, EventArgs e)
			{
				if (_item.TryGetTarget(out var item))
				{
					((IMenuItemController)item).Activate();
				}
			}

			protected override void Dispose(bool disposing)
			{
				if (disposing)
				{
					_content?.TouchUpInside -= OnClicked;
					_content = null;

					if (_item.TryGetTarget(out var item))
						item.PropertyChanged -= OnPropertyChanged;
				}
				base.Dispose(disposing);
			}

			[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The ToolbarItem PropertyChanged subscription is removed in Dispose.")]
			void OnPropertyChanged(object sender, PropertyChangedEventArgs e)
			{
				if (!_item.TryGetTarget(out var item) ||
					_content is null ||
					!ReferenceEquals(CustomView, _content))
					return;

				if (e.PropertyName == MenuItem.TextProperty.PropertyName)
					UpdateText(item);
				else if (e.PropertyName == MenuItem.IconImageSourceProperty.PropertyName)
					UpdateIcon(item);
				else if (e.PropertyName == MenuItem.IsEnabledProperty.PropertyName)
					UpdateIsEnabled(item);
#pragma warning disable CS0618 // Type or member is obsolete
				else if (e.PropertyName == AutomationProperties.HelpTextProperty.PropertyName)
					this.SetAccessibilityHint(item);
				else if (e.PropertyName == AutomationProperties.NameProperty.PropertyName)
					this.SetAccessibilityLabel(item);
#pragma warning restore CS0618 // Type or member is obsolete
			}

			void UpdateIcon(ToolbarItem item)
			{
				if (item.IconImageSource is not null && !item.IconImageSource.IsEmpty)
				{
					item.IconImageSource.LoadImage(item.FindMauiContext(), result =>
					{
						if (_content is not null)
							_content.Image = ScaleImageToSystemDefaults(item.IconImageSource, result?.Value);
					});
				}
				else
				{
					if (_content is not null)
						_content.Image = null;
				}
			}

			void UpdateIsEnabled(ToolbarItem item)
			{
				if (_content is not null)
					_content.Enabled = item.IsEnabled;
			}

			void UpdateText(ToolbarItem item)
			{
				if (_content is not null)
					_content.Text = item.Text;
			}

			sealed class SecondaryToolbarItemContent : UIControl
			{
				[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The image view is a child view owned by SecondaryToolbarItemContent for its UIControl lifetime.")]
				readonly UIImageView _imageView;
				[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The label is a child view owned by SecondaryToolbarItemContent for its UIControl lifetime.")]
				readonly UILabel _label;

				public SecondaryToolbarItemContent()
				{
					BackgroundColor = UIColor.Clear;
					_imageView = new UIImageView { BackgroundColor = UIColor.Clear };
					AddSubview(_imageView);

					_label = new UILabel { BackgroundColor = UIColor.Clear, Lines = 1, LineBreakMode = UILineBreakMode.TailTruncation, Font = UIFont.SystemFontOfSize(10) };
					AddSubview(_label);
				}

				public override bool Enabled
				{
					get { return base.Enabled; }
					set
					{
						base.Enabled = value;
						_label.Enabled = value;
						_imageView.Alpha = value ? 1f : 0.25f;
					}
				}

				public UIImage Image
				{
					get { return _imageView.Image; }
					set { _imageView.Image = value; }
				}

				public string Text
				{
					get { return _label.Text; }
					set { _label.Text = value; }
				}

				public override void LayoutSubviews()
				{
					base.LayoutSubviews();

					const float padding = 5f;
					var imageSize = _imageView.SizeThatFitsImage(Bounds.Size);
					var fullStringSize = _label.SizeThatFits(Bounds.Size);

					if (imageSize.Width > 0 && (string.IsNullOrEmpty(Text) || fullStringSize.Width > Bounds.Width / 3))
					{
						_imageView.Frame = new RectangleF(PointF.Empty, imageSize);
						_imageView.Center = new PointF(Bounds.GetMidX(), Bounds.GetMidY());
						_label.Hidden = true;
						return;
					}

					_label.Hidden = false;
					var availableWidth = Bounds.Width - padding * 3 - imageSize.Width;
					var stringSize = _label.SizeThatFits(new SizeF(availableWidth, Bounds.Height - padding * 2));

					availableWidth = Bounds.Width;
					availableWidth -= stringSize.Width;
					availableWidth -= imageSize.Width;

					var x = availableWidth / 2;

					var frame = new RectangleF(new PointF(x, Bounds.GetMidY() - imageSize.Height / 2), imageSize);
					_imageView.Frame = frame;

					frame.X = frame.Right + (imageSize.Width > 0 ? padding : 0);
					frame.Size = stringSize;
					frame.Height = Bounds.Height;
					frame.Y = 0;
					_label.Frame = frame;
				}
			}
		}
	}
}
