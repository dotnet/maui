#nullable disable
using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Controls.Platform
{
	public partial class ShellNavigationViewItem : NavigationViewItem
	{
		long _selectionCallback;
		long _contentCallback;
		bool _tracksFlyoutSelection;

		internal void SetTrackFlyoutSelection(bool enabled)
		{
			if (_tracksFlyoutSelection == enabled)
				return;

			_tracksFlyoutSelection = enabled;
			if (enabled)
			{
				_selectionCallback = RegisterPropertyChangedCallback(IsSelectedProperty, OnSelectionOrContentChanged);
				_contentCallback = RegisterPropertyChangedCallback(ContentProperty, OnSelectionOrContentChanged);
				UpdateFlyoutSelection();
			}
			else
			{
				UnregisterPropertyChangedCallback(IsSelectedProperty, _selectionCallback);
				UnregisterPropertyChangedCallback(ContentProperty, _contentCallback);
				if (Content is ShellFlyoutItemView itemView)
					TemplatePropertyValues.Clear(itemView, ShellFlyoutItemView.IsSelectedProperty);
			}
		}

		static void OnSelectionOrContentChanged(DependencyObject sender, DependencyProperty dp) =>
			((ShellNavigationViewItem)sender).UpdateFlyoutSelection();

		void UpdateFlyoutSelection()
		{
			if (Content is ShellFlyoutItemView itemView)
				TemplatePropertyValues.Set(itemView, ShellFlyoutItemView.IsSelectedProperty, IsSelected);
		}

		protected override AutomationPeer OnCreateAutomationPeer()
		{
			return new ShellNavigationViewItemAutomationPeer(this);
		}
	}

	public partial class ShellNavigationViewItemAutomationPeer : NavigationViewItemAutomationPeer
	{
		readonly ShellNavigationViewItem _owner;

		public ShellNavigationViewItemAutomationPeer(ShellNavigationViewItem owner) : base(owner)
		{
			_owner = owner;
		}

		protected override AutomationPeer GetLabeledByCore()
		{
			if (_owner.Content is ShellFlyoutItemView sf && sf.Content is FrameworkElement fe)
				return FrameworkElementAutomationPeer.FromElement(fe);

			return null;
		}

		protected override IList<AutomationPeer> GetChildrenCore()
		{
			return null;
		}
	}
}
