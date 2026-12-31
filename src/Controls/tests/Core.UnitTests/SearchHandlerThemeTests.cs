using Xunit;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class SearchHandlerThemeTests : BaseTestFixture
	{
		[Fact]
		public void SearchHandlerFollowsThemeUntilBindingIsRemoved()
		{
			var app = new Application { UserAppTheme = AppTheme.Light };
			Application.Current = app;
			try
			{
				var handler = new SearchHandler();
				handler.SetAppThemeColor(SearchHandler.TextColorProperty, Colors.Black, Colors.White);
				Assert.Equal(Colors.Black, handler.TextColor);

				app.UserAppTheme = AppTheme.Dark;
				Assert.Equal(Colors.White, handler.TextColor);
				handler.RemoveBinding(SearchHandler.TextColorProperty);
				handler.TextColor = Colors.Blue;
				app.UserAppTheme = AppTheme.Light;
				Assert.Equal(Colors.Blue, handler.TextColor);
			}
			finally
			{
				Application.Current = null;
			}
		}
	}
}
