using System;

namespace Microsoft.Maui.Handlers
{
	internal interface ICoveredTabAppearanceMapping
	{
		bool ShouldCaptureTabAppearanceMapping(IElementHandler handler, string property);
		void CaptureTabAppearanceMapping(string property, Action<string> updateValue);
		void DeferTabAppearanceRefresh(string property);
	}

	public partial class TabbedViewHandler
	{
		/// <inheritdoc/>
		public override void UpdateValue(string property)
		{
			if (((IElementHandler)this).VirtualView is ICoveredTabAppearanceMapping view &&
				view.ShouldCaptureTabAppearanceMapping(this, property))
			{
				// A derived override can write native state after base.UpdateValue returns,
				// outside any capture here, so rerun the whole refresh once the page is uncovered.
				if (GetType() == typeof(TabbedViewHandler))
					view.CaptureTabAppearanceMapping(property, base.UpdateValue);
				else
					view.DeferTabAppearanceRefresh(property);
			}
			else
				base.UpdateValue(property);
		}
	}
}
