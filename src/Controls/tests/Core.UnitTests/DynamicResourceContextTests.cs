using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class DynamicResourceContextTests : BaseTestFixture
	{
		[Fact]
		public void RegisteringAMissingDynamicResourceCreatesNoPropertyStorage()
		{
			var label = new Label();

			label.SetDynamicResource(Label.TextColorProperty, "Missing");

			Assert.Null(label.GetContext(Label.TextColorProperty));
			Assert.False(label.IsSet(Label.TextColorProperty));
		}

		[Fact]
		public void StorageCreatedAfterTheRegistrationLetsAManualValueEndIt()
		{
			var label = new Label();
			label.SetDynamicResource(Label.TextColorProperty, "Accent");
			label.Resources = new ResourceDictionary { { "Accent", Colors.Red } };
			Assert.Equal(Colors.Red, label.TextColor);

			label.TextColor = Colors.Blue;
			label.Resources["Accent"] = Colors.Green;

			Assert.Equal(Colors.Blue, label.TextColor);
		}

		[Fact]
		public void DynamicResourceRegisteredAfterAManualValueStillReplacesIt()
		{
			var label = new Label { TextColor = Colors.Blue };
			label.Resources = new ResourceDictionary();

			label.SetDynamicResource(Label.TextColorProperty, "Accent");
			label.Resources["Accent"] = Colors.Red;

			Assert.Equal(Colors.Red, label.TextColor);
		}
	}
}
