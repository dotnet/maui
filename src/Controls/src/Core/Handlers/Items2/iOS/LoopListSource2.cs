#nullable disable
using System.Collections;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	internal class LoopListSource2 : Items.ListSource, Items.ILoopItemsViewSource
	{
		public LoopListSource2(IEnumerable enumerable, bool loop) : base(enumerable)
		{
			Loop = loop;
		}

		public bool Loop { get; set; }

		public int LoopCount => Loop && Count > 0 ? Count + 2 : Count;
	}
}
