#nullable disable
using System;
using System.Linq;
using Android.Graphics.Drawables;
using Android.Util;
using AndroidX.Core.Content;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public abstract class SelectableViewHolder : RecyclerView.ViewHolder, global::Android.Views.View.IOnClickListener
	{
		bool _isSelected;
		// Whether the item view and its content show _isSelected; see UpdateIsSelected.
		bool _isSelectionApplied;
		Drawable _selectedDrawable;
		Drawable _selectableItemDrawable;
		Drawable _originalForeground;
		bool _isSelectionEnabled;
		bool _clickListenerInitialized;
		bool _installedClickListener;
		bool _enabledClickability;
		bool _tapFeedbackEnabled;
		bool _ownsForeground;

		protected SelectableViewHolder(global::Android.Views.View itemView, bool isSelectionEnabled = true) : base(itemView)
		{
			InitialClickEnabled = isSelectionEnabled;
			UpdateClickListener(isSelectionEnabled);
		}

		internal bool InitialClickEnabled { get; }
		internal bool UsesAdapterClickPolicy { get; init; }
		// Only MAUI row views can identify a replacement listener without invoking it.
		internal bool CanTrackClickListener => ItemView is ItemContentView or ItemTextView;

		internal void UpdateClickListener(bool enableSelection, bool enableTapFeedback = false)
		{
			if (!_clickListenerInitialized || _isSelectionEnabled != enableSelection)
			{
				var initializing = !_clickListenerInitialized;
				_clickListenerInitialized = true;
				_isSelectionEnabled = enableSelection;
				if (enableSelection)
				{
					if (!ItemView.HasOnClickListeners)
					{
						_enabledClickability = !ItemView.Clickable;
						ItemView.SetOnClickListener(this);
						_installedClickListener = true;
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
					if (ownsListener)
						ItemView.SetOnClickListener(null);

					if ((initializing || _enabledClickability) && !ItemView.HasOnClickListeners)
						ItemView.Clickable = false;
					_installedClickListener = false;
					_enabledClickability = false;
				}
			}

			if (_tapFeedbackEnabled != (enableSelection && enableTapFeedback))
			{
				_tapFeedbackEnabled = enableSelection && enableTapFeedback;
				UpdatePressFeedback(_isSelected);
			}
		}

		void UpdatePressFeedback(bool isSelected)
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(23))
				return;

			// Without ItemTapped, retain the legacy selection-dependent ripple.
			var showRipple = _tapFeedbackEnabled || (isSelected && UseDefaultSelectionColor);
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
		/// </remarks>
		internal void UpdateIsSelected(bool isSelected)
		{
			if (_isSelectionApplied && _isSelected == isSelected)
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

		protected virtual void OnSelectedChanged()
		{
		}

		protected virtual void OnViewHolderClicked(int adapterPosition)
		{
			Clicked?.Invoke(this, adapterPosition);
		}

		void SetSelectionStates(bool isSelected)
		{
			UpdatePressFeedback(isSelected);
			if (!UseDefaultSelectionColor)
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
				stateListDrawable.AddState(new[] { global::Android.Resource.Attribute.StateActivated }, colorDrawable);
				stateListDrawable.AddState(StateSet.WildCard.ToArray(), null);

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