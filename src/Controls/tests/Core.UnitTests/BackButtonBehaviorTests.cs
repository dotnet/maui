using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class BackButtonBehaviorTests : BaseTestFixture
	{
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void CommandChangesRespectLocalValueOverOneWayBinding(bool usePropertySetter)
		{
			var source = new ContentPage();
			var behavior = new BackButtonBehavior();
			behavior.SetBinding(BackButtonBehavior.IsEnabledProperty, new Binding(nameof(ContentPage.IsEnabled), source: source));
			if (usePropertySetter)
				behavior.IsEnabled = true;
			else
				behavior.SetValue(BackButtonBehavior.IsEnabledProperty, true);
			Assert.True(behavior.IsEnabled);

			bool canExecute = false;
			var command = new Command(() => { }, () => canExecute);
			behavior.Command = command;
			Assert.False(behavior.IsEnabled);

			behavior.ClearValue(BackButtonBehavior.IsEnabledProperty);
			Assert.False(behavior.IsEnabled);
			behavior.IsEnabled = true;
			Assert.False(behavior.IsEnabled);

			source.IsEnabled = false;
			canExecute = true;
			command.ChangeCanExecute();
			Assert.True(behavior.IsEnabled);

			behavior.ClearValue(BackButtonBehavior.IsEnabledProperty);
			Assert.False(behavior.IsEnabled);
			source.IsEnabled = true;
			Assert.True(behavior.IsEnabled);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void CommandRespectsExplicitEnabledValue(bool bind)
		{
			var behavior = new BackButtonBehavior();
			var source = new ContentPage { IsEnabled = false };
			if (bind)
				behavior.SetBinding(BackButtonBehavior.IsEnabledProperty, new Binding(nameof(ContentPage.IsEnabled), source: source));
			else
				behavior.SetValue(BackButtonBehavior.IsEnabledProperty, false);

			bool canExecute = true;
			var command = new Command(() => { }, () => canExecute);
			behavior.Command = command;
			Assert.False(behavior.IsEnabled);

			canExecute = false;
			command.ChangeCanExecute();
			source.IsEnabled = true;
			Assert.False(behavior.IsEnabled);

			canExecute = true;
			command.ChangeCanExecute();
			Assert.Equal(bind, behavior.IsEnabled);
		}

		[Fact]
		public void CommandChangesPreserveEnabledBinding()
		{
			var source = new ContentPage();
			var behavior = new BackButtonBehavior();
			behavior.SetBinding(BackButtonBehavior.IsEnabledProperty, new Binding(nameof(ContentPage.IsEnabled), source: source));
			behavior.Command = new Command(() => { }, () => false);
			Assert.False(behavior.IsEnabled);
			behavior.Command = null;
			Assert.True(behavior.IsEnabled);
			source.IsEnabled = false;
			Assert.False(behavior.IsEnabled);
		}
	}
}
