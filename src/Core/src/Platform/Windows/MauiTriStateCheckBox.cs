using System;
using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Platform
{
	/// <summary>Routes native checkbox activation through the managed three-state cycle.</summary>
	internal partial class MauiTriStateCheckBox : CheckBox
	{
		public MauiTriStateCheckBox()
		{
			IsThreeState = true;
		}

		internal event EventHandler? ToggleRequested;

		protected override void OnToggle()
		{
			if (ToggleRequested is { } handler)
			{
				handler(this, EventArgs.Empty);
			}
			else
			{
				base.OnToggle();
			}
		}
	}
}
