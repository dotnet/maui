#nullable disable
using Android.Content;
using Android.Widget;
using AView = Android.Views.View;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal class TextViewHolder : SelectableViewHolder
	{
		public TextView TextView { get; }

		public TextViewHolder(Context context, bool isSelectionEnabled = true) : this(new ItemTextView(context), isSelectionEnabled)
		{
		}

		TextViewHolder(ItemTextView itemView, bool isSelectionEnabled) : base(itemView, isSelectionEnabled)
		{
			TextView = itemView;
		}
	}

	internal sealed class ItemTextView(Context context) : TextView(context)
	{
		internal AView.IOnClickListener ClickListener { get; private set; }

		public override void SetOnClickListener(AView.IOnClickListener listener)
		{
			base.SetOnClickListener(listener);
			ClickListener = listener;
		}
	}
}