using System;

namespace Microsoft.Maui.Handlers
{
	internal interface ICoveredTabAppearanceMapping
	{
		bool ShouldCaptureTabAppearanceMapping(IElementHandler handler, string property);
		void CaptureTabAppearanceMapping(string property, Action<string> updateValue);
	}

	public partial class TabbedViewHandler
	{
		/// <inheritdoc/>
		public override void UpdateValue(string property)
		{
			if (((IElementHandler)this).VirtualView is ICoveredTabAppearanceMapping view &&
				view.ShouldCaptureTabAppearanceMapping(this, property))
				view.CaptureTabAppearanceMapping(property, base.UpdateValue);
			else
				base.UpdateValue(property);
		}
	}
}
