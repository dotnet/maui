using System;
using System.Diagnostics.CodeAnalysis;
using CoreAnimation;

namespace Microsoft.Maui.Platform;

class StaticCAGradientLayer : CAGradientLayer, IAutoSizableCALayer
{
	[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in MauiCALayerAutosizeToSuperLayerBehavior_DoesNotLeak test.")]
	readonly MauiCALayerAutosizeToSuperLayerBehavior _autosizeToSuperLayerBehavior = new();

	internal Action? Detached { get; set; }

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_autosizeToSuperLayerBehavior.Detach();
			Detached?.Invoke();
		}
		base.Dispose(disposing);
	}

	public override void RemoveFromSuperLayer()
	{
		_autosizeToSuperLayerBehavior.Detach();
		base.RemoveFromSuperLayer();
		Detached?.Invoke();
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