using System;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Internals;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	// The registry is process-wide: tests use keys no other test uses, and reset it afterwards.
	public class GenericResourceRegistryTests : BaseTestFixture
	{
		protected override void Dispose(bool disposing)
		{
			GenericResourceRegistry.ResetForTests();
			base.Dispose(disposing);
		}

		static ResourceDictionary Dictionary(string key, object value) => new() { { key, value } };

		[Fact]
		public void ApplicationGenericIsSearchedBeforeLibraries()
		{
			GenericResourceRegistry.Register(() => Dictionary("GenericRegistry.Color", Colors.Blue), isApplication: false);
			GenericResourceRegistry.Register(() => Dictionary("GenericRegistry.Color", Colors.Red), isApplication: true);

			Assert.True(GenericResourceRegistry.TryGetValue("GenericRegistry.Color", out var value));
			Assert.Equal(Colors.Red, value);
		}

		[Fact]
		public void LaterApplicationGenericIsSearchedBeforeEarlierLibraries()
		{
			const string key = "GenericRegistry.SharedColor";
			GenericResourceRegistry.Register(() => Dictionary("GenericRegistry.HostOnly", Colors.Green), isApplication: true);
			GenericResourceRegistry.Register(() => Dictionary(key, Colors.Blue), isApplication: false);
			GenericResourceRegistry.Register(() => Dictionary(key, Colors.Red), isApplication: true);
			GenericResourceRegistry.Register(() => Dictionary(key, Colors.Black), isApplication: true);

			Assert.True(GenericResourceRegistry.TryGetValue(key, out var value));
			Assert.Equal(Colors.Red, value);
			Assert.True(StaticResourceResolver.TryResolveGeneric(key, [], typeof(Color), out var shortcut));
			Assert.Same(value, shortcut);
		}

		[Fact]
		public void LibrariesAreSearchedInRegistrationOrder()
		{
			GenericResourceRegistry.Register(() => Dictionary("GenericRegistry.Library", 1), isApplication: false);
			GenericResourceRegistry.Register(() => Dictionary("GenericRegistry.Library", 2), isApplication: false);

			Assert.True(GenericResourceRegistry.TryGetValue("GenericRegistry.Library", out var value));
			Assert.Equal(1, value);
		}

		[Fact]
		public void DictionariesAreCreatedOnFirstUseOnly()
		{
			var created = 0;
			GenericResourceRegistry.Register(() => { created++; return Dictionary("GenericRegistry.Lazy", 1); }, isApplication: true);
			Assert.Equal(0, created);

			Assert.True(GenericResourceRegistry.TryGetValue("GenericRegistry.Lazy", out var first));
			Assert.True(GenericResourceRegistry.TryGetValue("GenericRegistry.Lazy", out var second));
			Assert.Same(first, second);
			Assert.Equal(1, created);
		}

		[Fact]
		public void GenericLookupIsRecursiveWithoutChangingIndexerPrecedence()
		{
			var wrapper = new ResourceDictionary();
			wrapper.MergedDictionaries.Add(Dictionary("GenericRegistry.MergedColor", Colors.Red));
			var generic = new ResourceDictionary();
			generic.SetSource(new Uri("Wrapper.xaml", UriKind.Relative), wrapper);
			generic.MergedDictionaries.Add(Dictionary("GenericRegistry.MergedColor", Colors.Blue));
			GenericResourceRegistry.Register(() => generic, isApplication: true);

			Assert.Equal(Colors.Blue, generic["GenericRegistry.MergedColor"]);
			Assert.True(StaticResourceResolver.TryResolveGeneric("GenericRegistry.MergedColor", [], typeof(Color), out var value));
			Assert.Equal(Colors.Red, value);
		}

		[Fact]
		public void GeneratedLookupObservesApplicationResourcesAddedByThemeService()
		{
			const string key = "GenericRegistry.ServiceColor";
			var app = new MockApplication();
			var created = false;
			GenericResourceRegistry.Register(() =>
			{
				created = true;
				return Dictionary(key, Colors.Red);
			}, isApplication: true);

			ApplyTheme();
			Assert.True(StaticResourceResolver.TryResolveGeneric(key, [], typeof(Color), out var value));
			Assert.Equal(Colors.Green, value);
			Assert.False(created);

			static void ApplyTheme() => Application.Current.Resources.MergedDictionaries.Add(Dictionary(key, Colors.Green));
		}

		[Fact]
		public void LookupsWhileCreatingSkipTheDictionaryBeingCreated()
		{
			var nestedLookup = true;
			GenericResourceRegistry.Register(() =>
			{
				nestedLookup = GenericResourceRegistry.TryGetValue("GenericRegistry.Reentrant", out _);
				return Dictionary("GenericRegistry.Reentrant", 1);
			}, isApplication: true);

			Assert.True(GenericResourceRegistry.TryGetValue("GenericRegistry.Reentrant", out _));
			Assert.False(nestedLookup);
		}

		[Fact]
		public void ReferencedLibraryModuleCanResolveAnotherLibraryWithoutReenteringItself()
		{
			const string derivedKey = "GenericRegistry.Derived";
			const string baseKey = "GenericRegistry.Base";
			var loads = 0;
			GenericResourceRegistry.RegisterReferencedLibrary(() =>
			{
				Assert.Equal(1, ++loads);
				Assert.True(GenericResourceRegistry.TryGetValue(baseKey, out var value));
				GenericResourceRegistry.Register(() => Dictionary(derivedKey, value), isApplication: false);
			}, sortedKeys: null);
			GenericResourceRegistry.RegisterReferencedLibrary(() =>
				GenericResourceRegistry.Register(() => Dictionary(baseKey, 42), isApplication: false), [baseKey]);

			Assert.True(GenericResourceRegistry.TryGetValue(derivedKey, out var result));
			Assert.Equal(42, result);
		}

		[Fact]
		public void LookupCanReachReferencesDiscoveredByTheModuleItLoads()
		{
			const string key = "GenericRegistry.Transitive";
			GenericResourceRegistry.RegisterReferencedLibrary(() =>
				GenericResourceRegistry.RegisterReferencedLibrary(() =>
					GenericResourceRegistry.Register(() => Dictionary(key, 42), isApplication: false), [key]),
				sortedKeys: null);

			Assert.True(GenericResourceRegistry.TryGetValue(key, out var result));
			Assert.Equal(42, result);
		}

		[Fact]
		public void GeneratedLookupDefersToAnExistingLocalDictionary()
		{
			const string key = "GenericRegistry.Local";
			GenericResourceRegistry.Register(() => Dictionary(key, Colors.Red), isApplication: true);
			var page = new ContentPage { Resources = Dictionary(key, Colors.Green) };
			var label = new Label();

			Assert.False(StaticResourceResolver.TryResolveGeneric(key, [label, page], typeof(Color), out _));
			Assert.Equal(Colors.Green, StaticResourceResolver.Resolve(key, [label, page], Label.TextColorProperty, page, 1, 1));
		}

		[Fact]
		public void DynamicResourceFallsBackToGeneric()
		{
			GenericResourceRegistry.Register(() => Dictionary("GenericRegistry.Dynamic", Colors.Red), isApplication: true);
			var label = new Label();

			label.SetDynamicResource(Label.TextColorProperty, "GenericRegistry.Dynamic");

			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void ApplicationResourcesTakePrecedenceOverGeneric()
		{
			GenericResourceRegistry.Register(() => Dictionary("GenericRegistry.Overridden", Colors.Red), isApplication: true);
			var app = new MockApplication();
			app.Resources["GenericRegistry.Overridden"] = Colors.Green;
			var label = new Label();
			var page = new ContentPage { Content = label };
			app.LoadPage(page);

			label.SetDynamicResource(Label.TextColorProperty, "GenericRegistry.Overridden");

			Assert.Equal(Colors.Green, label.TextColor);
		}
	}
}
