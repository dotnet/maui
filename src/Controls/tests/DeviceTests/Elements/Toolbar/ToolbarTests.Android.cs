using System;
using System.Threading.Tasks;
using AndroidX.AppCompat.View.Menu;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using IMenu = Android.Views.IMenu;
using IMenuItem = Android.Views.IMenuItem;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ToolbarTests
	{
		bool NativeToolbarGroupsMatch(IElementHandler handler, string firstTitle, string secondTitle, bool split)
		{
#pragma warning disable XAOBS001 // AppCompat only exposes the divider state on MenuBuilder.
			if (GetPlatformToolbar(handler)?.Menu is not MenuBuilder menu ||
				!TryGetNativeOverflowItems(menu, out var first, out var second))
				return false;
#pragma warning restore XAOBS001

			return first.TitleFormatted?.ToString() == firstTitle &&
				second.TitleFormatted?.ToString() == secondTitle &&
				(first.GroupId != second.GroupId) == split &&
				menu.GroupDividerEnabled == split;
		}

		static bool TryGetNativeOverflowItems(IMenu menu, out IMenuItem first, out IMenuItem second)
		{
			first = null;
			second = null;
			var actionCount = 0;
			for (var i = 0; i < menu.Size(); i++)
			{
#pragma warning disable XAOBS001 // AppCompat exposes the action/overflow distinction on MenuItemImpl.
				if (menu.GetItem(i) is not MenuItemImpl item)
					return false;

				if (item.RequiresActionButton())
				{
					actionCount++;
					continue;
				}
#pragma warning restore XAOBS001

				if (first is null)
					first = item;
				else if (second is null)
					second = item;
				else
					return false;
			}

			return actionCount == 1 && first is not null && second is not null;
		}

		object[] GetNativeOverflowIdentity(IElementHandler handler)
		{
			var menu = GetPlatformToolbar(handler).Menu;
			var identities = new object[menu.Size()];
			for (var i = 0; i < menu.Size(); i++)
				identities[i] = menu.GetItem(i).ItemId;

			return identities;
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task HidingPrimaryToolbarItemDoesNotBadgeItsNeighbor(bool waitForBadgeAttachment)
		{
			SetupBuilder();
			var owner = new ToolbarItem { Text = "Owner", Order = ToolbarItemOrder.Primary, BadgeColor = Colors.Magenta };
			var neighbor = new ToolbarItem { Text = "Neighbor", Order = ToolbarItemOrder.Primary, Priority = 1 };
			var page = new ContentPage { ToolbarItems = { owner, neighbor } };

			return CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(new NavigationPage(page)), async handler =>
			{
				ToolbarItemsMatch(handler, owner, neighbor);
				var toolbar = GetPlatformToolbar(handler);
				var ownerId = toolbar.Menu.GetItem(0).ItemId;
				await AssertEventually(() => toolbar.FindViewById(ownerId) is { IsLaidOut: true },
					message: "The primary toolbar item's native anchor was not laid out.");

				owner.BadgeText = "7";
				if (waitForBadgeAttachment)
				{
					await AssertEventually(() => ToolbarExtensions.GetBadgeDrawable(ownerId) is { Text: "7", Callback: not null },
						message: "The owner's badge was not attached to the native toolbar.");
					using var badgedToolbar = await toolbar.ToBitmap(MauiContext);
					await badgedToolbar.AssertContainsColor(Colors.Magenta);
				}
				else
				{
					// Hide on the same UI turn as the badge update, before its posted callback runs.
					Assert.Null(ToolbarExtensions.GetBadgeDrawable(ownerId));
				}

				owner.IsVisible = false;
				ToolbarItemsMatch(handler, neighbor);
				var neighborId = toolbar.Menu.GetItem(0).ItemId;
				Assert.Equal(ownerId, neighborId);

				// MAUI posts the update, and Material posts the native attachment from that update.
				var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				Assert.True(toolbar.Post(() => toolbar.Post(() => drained.SetResult())));
				await drained.Task.WaitAsync(TimeSpan.FromSeconds(5));

				Assert.Null(ToolbarExtensions.GetBadgeDrawable(neighborId));
				await AssertEventually(() => toolbar.FindViewById(neighborId) is { IsLaidOut: true, IsLayoutRequested: false },
					message: "The neighbor's native anchor was not laid out after hiding the badge owner.");
				using var unbadgedToolbar = await toolbar.ToBitmap(MauiContext);
				await unbadgedToolbar.AssertDoesNotContainColor(Colors.Magenta);
			});
		}
	}
}
