using System;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests;

public class ShellCurrentTests : BaseTestFixture
{
	readonly Application _previousApplication = Application.Current;

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void SingleShellIsReturnedAmongOtherInactiveWindows(bool shellFirst)
	{
		var app = new Application();
		Application.Current = app;
		var shell = new Shell();
		var shellWindow = new Window(shell);
		var otherWindow = new Window(new ContentPage());
		app.AddWindow(shellFirst ? shellWindow : otherWindow);
		app.AddWindow(shellFirst ? otherWindow : shellWindow);

		Assert.Same(shell, Shell.Current);
	}

	[Fact]
	public void ActiveShellIsPreferredWhenThereAreMultipleShells()
	{
		var app = new Application();
		Application.Current = app;
		app.AddWindow(new Window(new Shell()));
		var shell = new Shell();
		var activeWindow = new Window(shell);
		app.AddWindow(activeWindow);
		((IWindow)activeWindow).Activated();

		Assert.Same(shell, Shell.Current);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void MultipleShellsWithNoUniqueActiveWindowRemainAmbiguous(bool activateBoth)
	{
		var app = new Application();
		Application.Current = app;
		for (var i = 0; i < 2; i++)
		{
			var window = new Window(new Shell());
			app.AddWindow(window);
			if (activateBoth)
				((IWindow)window).Activated();
		}

		Assert.Throws<InvalidOperationException>(() => Shell.Current);
	}

	[Fact]
	public void SingleNonShellWindowReturnsNull()
	{
		var app = new Application();
		Application.Current = app;
		app.AddWindow(new Window(new ContentPage()));

		Assert.Null(Shell.Current);
	}

	protected override void Dispose(bool disposing)
	{
		Application.Current = _previousApplication;
		base.Dispose(disposing);
	}
}
