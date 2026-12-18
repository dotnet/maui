using System;
using System.Threading;
using System.Threading.Tasks;
using CoreAnimation;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	public partial class TriStateCheckboxHandler : ViewHandler<ITriStateCheckbox, MauiCheckBox>
	{
		UIColor? _originalBackgroundColor;
		UIColor? _appliedBackgroundColor;
		uint? _appliedBackgroundColorVersion;
		CALayer? _originalBackgroundLayer;
		int _originalBackgroundLayerIndex;
		CALayer? _appliedBackgroundLayer;
		uint _backgroundRequest;
		CancellationTokenSource? _backgroundLoad;

		protected virtual float MinimumSize => 44f;

		protected override MauiCheckBox CreatePlatformView()
		{
			return new MauiCheckBox
			{
				MinimumViewSize = MinimumSize,
			};
		}

		protected override void ConnectHandler(MauiCheckBox platformView)
		{
			base.ConnectHandler(platformView);
			platformView.UsesManagedToggle = true;
			platformView.ToggleRequested += OnToggleRequested;
		}

		protected override void DisconnectHandler(MauiCheckBox platformView)
		{
			platformView.ToggleRequested -= OnToggleRequested;
			platformView.UsesManagedToggle = false;
			platformView.SetTriState(platformView.IsChecked);
			platformView.SetManagedCheckBoxTint(null);
			++_backgroundRequest;
			CancelBackgroundLoad();
			RestoreBackground(platformView);
			base.DisconnectHandler(platformView);
		}

		static void MapOwnedBackground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			var elementHandler = (IElementHandler)handler;
			if (elementHandler.PlatformView is not MauiCheckBox platformView)
				return;
			if (handler is not TriStateCheckboxHandler triState)
			{
				ViewHandler.MapBackground(handler, checkbox);
				return;
			}
			if (!ReferenceEquals(elementHandler.VirtualView, checkbox))
				return;

			var request = ++triState._backgroundRequest;
			triState.CancelBackgroundLoad();
			if (request != triState._backgroundRequest ||
				!ReferenceEquals(elementHandler.VirtualView, checkbox) ||
				!ReferenceEquals(elementHandler.PlatformView, platformView))
			{
				return;
			}

			switch (checkbox.Background)
			{
				case SolidPaint solid when !solid.IsNullOrEmpty():
					triState.ApplyBackground(platformView, solid.Color?.ToPlatform() ?? ColorExtensions.BackgroundColor);
					break;
				case GradientPaint gradient when !gradient.IsNullOrEmpty():
					if (gradient.ToCALayer(platformView.Bounds) is { } layer)
						triState.ApplyBackground(platformView, UIColor.Clear, layer);
					else
						triState.RestoreBackground(platformView);
					break;
				case ImageSourcePaint { ImageSource: { } source }:
					triState.MapImageBackgroundAsync(platformView, new WeakReference<ITriStateCheckbox>(checkbox), source, request)
						.FireAndForget(triState);
					break;
				default:
					triState.RestoreBackground(platformView);
					break;
			}
		}

		async Task MapImageBackgroundAsync(MauiCheckBox platformView, WeakReference<ITriStateCheckbox> view,
			IImageSource source, uint request)
		{
			using var load = new CancellationTokenSource();
			_backgroundLoad = load;
			try
			{
				var handler = (IElementHandler)this;
				var provider = this.GetRequiredService<IImageSourceServiceProvider>();
				await platformView.UpdateBackgroundImageSourceAsync(source, provider,
					layer => ApplyBackground(platformView, UIColor.Clear, layer),
					() => request == _backgroundRequest && view.TryGetTarget(out var target) &&
						ReferenceEquals(handler.VirtualView, target) &&
						ReferenceEquals(handler.PlatformView, platformView), load.Token);
			}
			finally
			{
				if (ReferenceEquals(_backgroundLoad, load))
				{
					_backgroundLoad = null;
				}
			}
		}

		void CancelBackgroundLoad()
		{
			var load = _backgroundLoad;
			_backgroundLoad = null;
			load?.Cancel();
		}

		void ApplyBackground(MauiCheckBox platformView, UIColor color, CALayer? layer = null)
		{
			var current = platformView.BackgroundColor;
			if (!OwnsBackgroundColor(platformView, current))
				_originalBackgroundColor = current;

			var (nativeLayer, index) = GetNativeBackgroundLayer(platformView);
			if (nativeLayer is not null)
			{
				_originalBackgroundLayer = nativeLayer;
				_originalBackgroundLayerIndex = index;
				nativeLayer.RemoveFromSuperLayer();
			}
			RemoveAppliedBackgroundLayer(platformView);
			_appliedBackgroundLayer = layer;
			if (layer is not null)
			{
				layer.Name = Platform.ViewExtensions.BackgroundLayerName;
				layer.ZPosition = -1;
				InsertBackgroundLayer(platformView, layer, 0);
			}
			var version = unchecked(platformView.BackgroundColorVersion + 1);
			platformView.BackgroundColor = color;
			_appliedBackgroundColorVersion = version;
			_appliedBackgroundColor = platformView.BackgroundColor;
		}

		void RestoreBackground(MauiCheckBox platformView)
		{
			RemoveAppliedBackgroundLayer(platformView);
			var version = _appliedBackgroundColorVersion;
			var applied = _appliedBackgroundColor;
			var original = _originalBackgroundColor;
			var originalLayer = _originalBackgroundLayer;
			_appliedBackgroundColor = null;
			_appliedBackgroundColorVersion = null;
			_originalBackgroundColor = null;
			_originalBackgroundLayer = null;

			if (originalLayer is not null && originalLayer.SuperLayer is null && GetNativeBackgroundLayer(platformView).Layer is null)
			{
				int index = Math.Min(_originalBackgroundLayerIndex, platformView.Layer.Sublayers?.Length ?? 0);
				InsertBackgroundLayer(platformView, originalLayer, index);
			}
			if (version == platformView.BackgroundColorVersion && Equals(platformView.BackgroundColor, applied))
				platformView.BackgroundColor = original;
		}

		bool OwnsBackgroundColor(MauiCheckBox platformView, UIColor? current) =>
			_appliedBackgroundColorVersion == platformView.BackgroundColorVersion && Equals(current, _appliedBackgroundColor);

		(CALayer? Layer, int Index) GetNativeBackgroundLayer(MauiCheckBox platformView)
		{
			if (platformView.Layer.Sublayers is { } layers)
			{
				for (int i = 0; i < layers.Length; i++)
				{
					var layer = layers[i];
					if (layer.Name == Platform.ViewExtensions.BackgroundLayerName && !Equals(layer, _appliedBackgroundLayer))
						return (layer, i);
				}
			}
			return (null, -1);
		}

		static void InsertBackgroundLayer(MauiCheckBox platformView, CALayer layer, int index)
		{
			platformView.Layer.InsertSublayer(layer, index);
			(layer as IAutoSizableCALayer)?.AutoSizeToSuperLayer();
		}

		void RemoveAppliedBackgroundLayer(MauiCheckBox platformView)
		{
			var layer = _appliedBackgroundLayer;
			_appliedBackgroundLayer = null;
			if (layer is not null && Equals(layer.SuperLayer, platformView.Layer))
				layer.RemoveFromSuperLayer();
		}

		public static partial void MapIsChecked(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			var elementHandler = (IElementHandler)handler;
			if (!ReferenceEquals(elementHandler.VirtualView, checkbox) ||
				elementHandler.PlatformView is not MauiCheckBox platformView)
			{
				return;
			}
			platformView.SetTriState(checkbox.IsChecked);
		}

		public static partial void MapForeground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			var elementHandler = (IElementHandler)handler;
			if (!ReferenceEquals(elementHandler.VirtualView, checkbox) ||
				elementHandler.PlatformView is not MauiCheckBox platformView)
			{
				return;
			}

			var foreground = checkbox.Foreground;
			if (foreground is SolidPaint solid)
				platformView.SetManagedCheckBoxTint(solid.Color);
			else if (foreground is null)
				platformView.SetManagedCheckBoxTint(null);
		}

		public override Size GetDesiredSize(double widthConstraint, double heightConstraint) =>
			CheckBoxHandler.ApplyMinimumSize(base.GetDesiredSize(widthConstraint, heightConstraint), widthConstraint, heightConstraint, MinimumSize);

		void OnToggleRequested(object? sender, EventArgs e)
		{
			var handler = (IElementHandler)this;
			if (ReferenceEquals(sender, handler.PlatformView) &&
				handler.VirtualView is ITriStateCheckbox { IsEnabled: true } virtualView)
			{
				virtualView.Toggle();
			}
		}
	}
}
