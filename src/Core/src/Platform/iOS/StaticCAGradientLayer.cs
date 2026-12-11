using System;
using System.Diagnostics.CodeAnalysis;
using CoreAnimation;

namespace Microsoft.Maui.Platform;

class StaticCAGradientLayer : CAGradientLayer, IAutoSizableCALayer
{
	[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in MauiCALayerAutosizeToSuperLayerBehavior_DoesNotLeak test.")]
	readonly MauiCALayerAutosizeToSuperLayerBehavior _autosizeToSuperLayerBehavior = new();

	internal WeakReference<MauiImageButton>? BackgroundOwner { get; private set; }

	internal void SetBackgroundOwner(MauiImageButton? owner) =>
		BackgroundOwner = owner is null ? null : new WeakReference<MauiImageButton>(owner);

	void NotifyBackgroundDetached()
	{
		var owner = BackgroundOwner;
		BackgroundOwner = null;
		if (owner is not null && owner.TryGetTarget(out var button))
			button.OnBackgroundLayerDetached(this);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_autosizeToSuperLayerBehavior.Detach();
			NotifyBackgroundDetached();
		}
		base.Dispose(disposing);
	}

	public override void RemoveFromSuperLayer()
	{
		_autosizeToSuperLayerBehavior.Detach();
		base.RemoveFromSuperLayer();
		NotifyBackgroundDetached();
	}

	void IAutoSizableCALayer.AutoSizeToSuperLayer()
	{
		_autosizeToSuperLayerBehavior.AttachOrThrow(this);
	}

	public override void AddAnimation(CAAnimation animation, string? key)
	{
		// Do nothing, we don't want animations here
	}
}