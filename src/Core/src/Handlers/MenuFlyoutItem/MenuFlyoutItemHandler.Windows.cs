using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Handlers
{
	public partial class MenuFlyoutItemHandler
	{
		protected override MenuFlyoutItem CreatePlatformElement()
		{
			return new MenuFlyoutItem();
		}

		protected override void ConnectHandler(MenuFlyoutItem PlatformView)
		{
			base.ConnectHandler(PlatformView);
			PlatformView.Click += OnClicked;
		}

		protected override void DisconnectHandler(MenuFlyoutItem PlatformView)
		{
			base.DisconnectHandler(PlatformView);
			PlatformView.Click -= OnClicked;
		}

		void OnClicked(object sender, UI.Xaml.RoutedEventArgs e)
		{
			if (VirtualView is { } item && ButtonMenu.GetPrimaryOwner(item) is not { IsEnabled: false })
				item.Clicked();
		}

		public static void MapSource(IMenuFlyoutItemHandler handler, IMenuFlyoutItem view)
		{
			// Preserve original image colors for MenuFlyoutItem icons (BitmapIconSource renders monochrome by default in WinUI).
			var iconSource = view.Source?.ToIconSource(handler.MauiContext!, preserveWebColors: true);
			handler.PlatformView.Icon = iconSource?.CreateIconElement();
		}

		public static void MapText(IMenuFlyoutItemHandler handler, IMenuFlyoutItem view)
		{
			handler.PlatformView.Text = view.Text;
		}

		/// <summary>
		///	Maps keyboard accelerator to the Windows platform control.
		/// </summary>
		/// <param name="handler">The handler, of type <see cref="IMenuFlyoutItemHandler"/>.</param>
		/// <param name="view">The view, of type <see cref="IMenuFlyoutItem"/>.</param>
		public static void MapKeyboardAccelerators(IMenuFlyoutItemHandler handler, IMenuFlyoutItem view)
		{
			handler.PlatformView.UpdateKeyboardAccelerators(view);
		}

		public static void MapIsEnabled(IMenuFlyoutItemHandler handler, IMenuFlyoutItem view) =>
			handler.PlatformView.UpdateIsEnabled(view.IsEnabled);
	}
}
