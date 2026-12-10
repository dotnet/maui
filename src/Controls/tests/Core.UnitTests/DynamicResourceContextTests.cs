using Microsoft.Maui.Controls.Internals;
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
		public void RemovingAMissingDynamicResourceCreatesNoPropertyStorage()
		{
			var label = new Label();
			label.SetDynamicResource(Label.TextColorProperty, "Accent");

			label.RemoveDynamicResource(Label.TextColorProperty);

			Assert.Null(label.GetContext(Label.TextColorProperty));

			label.Resources["Accent"] = Colors.Red;
			Assert.Null(label.GetContext(Label.TextColorProperty));
		}

		[Fact]
		public void DefaultValueCreatorCanUpdateResourceWithoutReentering()
		{
			var label = new Label();
			label.Resources["Accent"] = "Initial";
			var calls = 0;
			var property = BindableProperty.Create("AccentText", typeof(string), typeof(Label),
				defaultValueCreator: bindable =>
				{
					Assert.Equal(1, ++calls);
					((Label)bindable).Resources["Accent"] = "FromCreator";
					return "Default";
				});

			label.SetDynamicResource(property, "Accent");

			Assert.Equal(1, calls);
			Assert.Equal("FromCreator", label.GetValue(property));
		}

		[Fact]
		public void MissingDynamicResourceWithDefaultValueCreatorCountsAsSet()
		{
			var label = new Label();
			var property = BindableProperty.Create("AccentText", typeof(string), typeof(Label),
				defaultValueCreator: _ => "Default");

			label.SetDynamicResource(property, "Accent");
			if (!label.IsSet(property))
				label.SetValue(property, "Fallback");

			label.Resources["Accent"] = "FromResource";

			Assert.Equal("FromResource", label.GetValue(property));
		}

		[Fact]
		public void RemovingStyleWithMissingDynamicResourceCreatesDefault()
		{
			var label = new Label();
			var property = BindableProperty.Create("AccentText", typeof(string), typeof(Label),
				defaultValueCreator: _ => "Default");
			label.Style = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = property, Value = new DynamicResource("Accent") } }
			};
			Assert.False(label.IsSet(property));

			label.Style = null;

			Assert.True(label.IsSet(property));
			Assert.Equal("Default", label.GetValue(property));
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
