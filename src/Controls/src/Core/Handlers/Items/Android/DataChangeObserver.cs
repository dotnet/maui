#nullable disable
using System;
using AndroidX.RecyclerView.Widget;
using static AndroidX.RecyclerView.Widget.RecyclerView;
using Object = Java.Lang.Object;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal class DataChangeObserver : RecyclerView.AdapterDataObserver
	{
		IntPtr _adapter;
		readonly Action<bool> _onDataChange;
		readonly Action<int, int> _onItemCountChange;
		readonly Action<int, int, int> _onItemMove;

		public bool Observing { get; private set; }

		public DataChangeObserver(Action<bool> onDataChange) : base()
		{
			_onDataChange = onDataChange;
		}

		public DataChangeObserver(Action<bool> onDataChange, Action<int, int> onItemCountChange, Action<int, int, int> onItemMove) : this(onDataChange)
		{
			_onItemCountChange = onItemCountChange;
			_onItemMove = onItemMove;
		}

		public void Start(Adapter adapter)
		{
			if (Observing)
			{
				return;
			}

			adapter.RegisterAdapterDataObserver(this);

			_adapter = adapter.Handle;
			Observing = true;
		}

		public void Stop(Adapter adapter)
		{
			if (Observing && IsValidAdapter(adapter))
			{
				adapter.UnregisterAdapterDataObserver(this);
			}

			_adapter = IntPtr.Zero;
			Observing = false;
		}

		public override void OnChanged()
		{
			base.OnChanged();
			_onDataChange?.Invoke(false);
		}

		public override void OnItemRangeInserted(int positionStart, int itemCount)
		{
			base.OnItemRangeInserted(positionStart, itemCount);
			_onItemCountChange?.Invoke(positionStart, itemCount);
			_onDataChange?.Invoke(true);
		}

		public override void OnItemRangeChanged(int positionStart, int itemCount)
		{
			base.OnItemRangeChanged(positionStart, itemCount);
			_onDataChange?.Invoke(false);
		}

		public override void OnItemRangeChanged(int positionStart, int itemCount, Object payload)
		{
			base.OnItemRangeChanged(positionStart, itemCount, payload);
			_onDataChange?.Invoke(false);
		}

		public override void OnItemRangeRemoved(int positionStart, int itemCount)
		{
			base.OnItemRangeRemoved(positionStart, itemCount);
			_onItemCountChange?.Invoke(positionStart, -itemCount);
			_onDataChange?.Invoke(false);
		}

		public override void OnItemRangeMoved(int fromPosition, int toPosition, int itemCount)
		{
			base.OnItemRangeMoved(fromPosition, toPosition, itemCount);
			_onItemMove?.Invoke(fromPosition, toPosition, itemCount);
			_onDataChange?.Invoke(false);
		}

		bool IsValidAdapter(Adapter adapter)
		{
			return adapter != null && adapter.Handle == _adapter && adapter.HasObservers;
		}
	}
}