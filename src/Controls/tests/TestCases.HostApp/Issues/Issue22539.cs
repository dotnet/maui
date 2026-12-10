namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 22539, "Shell overflow button disappears after selecting an overflow tab", PlatformAffected.UWP)]
public class Issue22539 : TestShell
{
	double _originalWidth;
	double _originalMinimumWidth;

	protected override void Init()
	{
		FlyoutBehavior = FlyoutBehavior.Disabled;

		var searchPage = CreatePage("Recipe Search", "RecipeSearchPage");
		var recipesPage = CreatePage("My Recipes", "MyRecipesPage");
		recipesPage.ToolbarItems.Add(new ToolbarItem { Text = "New", AutomationId = "NewRecipe" });

		Items.Add(new TabBar
		{
			Items =
			{
				new Tab
				{
					Title = "Recipe Search",
					Icon = "coffee.png",
					AutomationId = "RecipeSearchTab",
					Items = { new ShellContent { Content = searchPage } }
				},
				new Tab
				{
					Title = "My Recipes",
					Icon = "coffee.png",
					AutomationId = "MyRecipesTab",
					Items = { new ShellContent { Content = recipesPage } }
				}
			}
		});
	}

	ContentPage CreatePage(string title, string labelId)
	{
		var narrow = new Button { Text = "Narrow window", AutomationId = "NarrowWindow" };
		narrow.Clicked += (_, _) =>
		{
			_originalWidth = Window.Width;
			_originalMinimumWidth = Window.MinimumWidth;
			Window.MinimumWidth = 200;
			Window.Width = 270;
		};

		var restore = new Button { Text = "Restore window", AutomationId = "RestoreWindow" };
		restore.Clicked += (_, _) =>
		{
			Window.Width = _originalWidth;
			Window.MinimumWidth = _originalMinimumWidth;
		};

		return new ContentPage
		{
			Title = title,
			Content = new VerticalStackLayout
			{
				Children =
				{
					new Label { Text = title, AutomationId = labelId },
					narrow,
					restore
				}
			}
		};
	}
}
