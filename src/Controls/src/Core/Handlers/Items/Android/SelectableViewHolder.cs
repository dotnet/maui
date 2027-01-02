#nullable disable
using System;
using Android.Graphics.Drawables;
using Android.Util;
using AndroidX.Core.Content;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public abstract class SelectableViewHolder : RecyclerView.ViewHolder, global::Android.Views.View.IOnClickListener
	{
		static readonly int[] s_activatedState = [global::Android.Resource.Attribute.StateActivated];

		bool _isSelected;
		// Whether the item view and its content show _isSelected; see UpdateIsSelected.
		bool _isSelectionApplied;
		// The UseDefaultSelectionColor value the last applied selection used.
		bool _appliedDefaultSelectionColor;
		Drawable _selectedDrawable;
		Drawable _selectableItemDrawable;
		Drawable _originalForeground;
		bool _isSelectionEnabled;
		bool _clickListenerInitialized;
		bool _installedClickListener;
		bool _enabledClickability;
		bool _tapFeedbackEnabled;
		bool _ownsForeground;

		protected SelectableViewHolder(global::Android.Views.View itemView, bool isSelectionEnabled = true)
			: this(itemView, isSelectionEnabled, tapOnly: false)
		{
		}

		private protected SelectableViewHolder(global::Android.Views.View itemView, bool isSelectionEnabled, bool tapOnly) : base(itemView)
		{
			// Tap-only observation doesn't take ownership of an app-installed row listener.
			UpdateClickListener(isSelectionEnabled, clearSelectionListener: !tapOnly && !isSelectionEnabled,
				refreshSelectionListener: !tapOnly && isSelectionEnabled);
		}

		internal bool UsesAdapterClickPolicy { get; init; }
		// The selectable adapter that tracks this holder, or SharedTracking once more than one adapter has.
		internal object TrackingAdapter { get; set; }
		internal static readonly object SharedTracking = new();
		internal bool HasBoundItem { get; set; }
		internal bool CanSeedDeferredSnapshot { get; set; }
		internal object BoundItem { get; set; }
		internal void ClearBoundItem()
		{
			BoundItem = null;
			HasBoundItem = false;
			CanSeedDeferredSnapshot = false;
		}
		// Only MAUI row views can identify a replacement listener without invoking it.
		internal bool CanTrackClickListener => ItemView is ItemContentView or ItemTextView;

		internal void UpdateClickListener(bool enableSelection, bool enableTapFeedback = false, bool clearSelectionListener = false,
			bool refreshSelectionListener = false)
		{
			if (clearSelectionListener || !_clickListenerInitialized || _isSelectionEnabled != enableSelection ||
				(enableSelection && refreshSelectionListener))
			{
				_clickListenerInitialized = true;
				_isSelectionEnabled = enableSelection;
				if (enableSelection)
				{
					if (!ItemView.HasOnClickListeners)
					{
						// A refresh can restore a listener within the same enablement period.
						if (!_installedClickListener)
							_enabledClickability = !ItemView.Clickable;
						ItemView.SetOnClickListener(this);
						_installedClickListener = true;
					}
					else if (refreshSelectionListener)
					{
						ItemView.Clickable = true;
					}
				}
				else
				{
					// Android exposes whether a listener is present, but not which listener owns the slot.
					var ownsListener = _installedClickListener && (ItemView switch
					{
						ItemContentView content => ReferenceEquals(content.ClickListener, this),
						ItemTextView text => ReferenceEquals(text.ClickListener, this),
						// A custom row can replace the listener without notifying its holder.
						_ => !_tapFeedbackEnabled
					});
					if (clearSelectionListener || ownsListener)
						ItemView.SetOnClickListener(null);

					// Legacy selection clears clickability; tap-only input restores the original value.
					if (clearSelectionListener || ((_enabledClickability || (ownsListener && !_tapFeedbackEnabled)) &&
						!ItemView.HasOnClickListeners))
						ItemView.Clickable = false;
					_installedClickListener = false;
					_enabledClickability = false;
				}
			}

			if (_tapFeedbackEnabled != (enableSelection && enableTapFeedback))
			{
				_tapFeedbackEnabled = enableSelection && enableTapFeedback;
				UpdatePressFeedback(_tapFeedbackEnabled || (_isSelected && UseDefaultSelectionColor));
			}
		}

		void UpdatePressFeedback(bool showRipple)
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(23))
				return;

			if (showRipple == _ownsForeground)
				return;

			if (showRipple)
			{
				var ripple = _selectableItemDrawable ??= GetSelectableItemDrawable();
				if (ripple is null)
					return;

				_originalForeground = ItemView.Foreground;
				ItemView.Foreground = ripple;
				_ownsForeground = true;
			}
			else
			{
				if (ItemView.Foreground == _selectableItemDrawable)
					ItemView.Foreground = _originalForeground;
				_originalForeground = null;
				_ownsForeground = false;
			}
		}

		public bool IsSelected
		{
			get => _isSelected;
			set
			{
				_isSelected = value;
				_isSelectionApplied = true;

				SetSelectionStates(_isSelected);

				ItemView.Activated = _isSelected;
				ItemView.Selected = _isSelected;
				OnSelectedChanged();
			}
		}

		/// <summary>
		/// Sets <see cref="IsSelected"/>, unless the item view and its content already show <paramref name="isSelected"/>.
		/// </summary>
		/// <remarks>
		/// The adapter sets the selection of every item it binds or recycles, and with selection off it is always false:
		/// applying a value the item already shows would only repeat four calls into Java.
		/// A selected item is applied again when its content's visual states changed whether the item view shows the
		/// default selection color.
		/// </remarks>
		internal void UpdateIsSelected(bool isSelected)
		{
			if (_isSelectionApplied && _isSelected == isSelected
				&& (!isSelected || UseDefaultSelectionColor == _appliedDefaultSelectionColor))
			{
				return;
			}

			IsSelected = isSelected;
		}

		/// <summary>
		/// Makes the next <see cref="UpdateIsSelected"/> apply the selection, because the item's content has been replaced.
		/// </summary>
		internal void InvalidateIsSelected() => _isSelectionApplied = false;

		protected virtual bool UseDefaultSelectionColor => true;

		public void OnClick(global::Android.Views.View view)
		{
			if (_isSelectionEnabled)
			{
				OnViewHolderClicked(BindingAdapterPosition);
			}
		}

		public event EventHandler<int> Clicked;

		/// <summary>
		/// Called when <see cref="IsSelected"/> is set.
		/// </summary>
		/// <remarks>
		/// Binding or recycling the holder sets <see cref="IsSelected"/> only when the item's selection, its content or
		/// whether it uses the default selection color changed, so this isn't called for every bind.
		/// </remarks>
		protected virtual void OnSelectedChanged()
		{
		}

		protected virtual void OnViewHolderClicked(int adapterPosition)
		{
			Clicked?.Invoke(this, adapterPosition);
		}

		void SetSelectionStates(bool isSelected)
		{
			_appliedDefaultSelectionColor = UseDefaultSelectionColor;
			// Without ItemTapped, retain the legacy selection-dependent ripple.
			UpdatePressFeedback(_tapFeedbackEnabled || (isSelected && _appliedDefaultSelectionColor));
			if (!_appliedDefaultSelectionColor)
			{
				return;
			}

			_selectedDrawable = !isSelected ? null : (_selectedDrawable ?? GetSelectedDrawable());

			ItemView.Background = _selectedDrawable;
		}

		Drawable GetSelectedDrawable()
		{
			using (var value = new TypedValue())
			{
				var context = ItemView.Context;

				if (!context.Theme.ResolveAttribute(global::Android.Resource.Attribute.ColorActivatedHighlight, value, true))
				{
					return null;
				}

				var color = Color.FromUint((uint)value.Data);
				var colorDrawable = new ColorDrawable(color.ToPlatform());

				var stateListDrawable = new StateListDrawable();
				stateListDrawable.AddState(s_activatedState, colorDrawable);
				// Android's wildcard state is an empty state specification.
				stateListDrawable.AddState(Array.Empty<int>(), null);

				return stateListDrawable;
			}
		}

		Drawable GetSelectableItemDrawable()
		{
			using (var value = new TypedValue())
			{
				var context = ItemView.Context;

				context.Theme.ResolveAttribute(global::Android.Resource.Attribute.SelectableItemBackground, value, true);

				return ContextCompat.GetDrawable(context, value.ResourceId);
			}
		}
	}
}