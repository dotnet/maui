using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class ShellUriHandlerTests : ShellTestBase
	{

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				Routing.Clear();
			}

			base.Dispose(disposing);
		}

		[Theory]
		[InlineData("legacy\\{id}", "legacy/42", 1)]
		[InlineData("legacy\\{id:int}", "legacy/not-an-integer", 1)]
		[InlineData("legacy/nested\\{id}", "legacy/nested/42", 1)]
		[InlineData("legacy\\nested/{id:int}", "legacy/nested/not-an-integer", 1)]
		[InlineData("legacy\\item-{id}", "legacy/item-42", 1)]
		[InlineData("\\legacy\\{id}", "legacy/42", 1)]
		[InlineData("root\\legacy\\{id:int}", "legacy/not-an-integer", 1)]
		[InlineData("legacy\\{id?}", "legacy", 0)]
		[InlineData("legacy\\{*rest}", "legacy/a/b", 2)]
		public void NormalizedTemplateKeysWithoutMetadataPreserveLegacyMatching(string route, string path, int expectedMatches)
		{
			Routing.RegisterRoute(route, typeof(ContentPage));
			var shell = new TestShell(CreateShellItem(shellContentRoute: "root"));

			if (expectedMatches == 0)
			{
				Assert.Throws<ArgumentException>(() => ShellUriHandler.GetNavigationRequest(shell, CreateUri("//root/" + path)));
				return;
			}
			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri("//root/" + path));

			Assert.Equal(expectedMatches, request.Request.GlobalRoutes.Count);
			Assert.All(request.Request.GlobalRoutes, match => Assert.Equal(route.Replace('\\', '/'), match));
			// The existing metadata-less fallback neither enforces constraints nor exports captures.
			Assert.Empty(request.Request.PathParameters);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void UnrelatedGlobalRoutesDoNotAddMatchingAllocations(bool templates)
		{
			string targetRoute = templates ? "target/{id:int}" : "target/42";
			Routing.RegisterRoute(targetRoute, typeof(ContentPage));
			var keys = new HashSet<string>(StringComparer.Ordinal);
			for (int i = 0; i < 10; i++)
				AddRoute(i);
			long small = Measure();
			for (int i = 10; i < 1000; i++)
				AddRoute(i);
			long large = Measure();

			// Route matching may allocate a result, but not bookkeeping for each rejected key.
			Assert.InRange(large - small, 0, 1024);

			void AddRoute(int index)
			{
				string route = (templates ? "target/{id:int}/unrelated" : "target/42/unrelated") + index;
				Routing.RegisterRoute(route, typeof(ContentPage));
				keys.Add(route);
			}

			long Measure()
			{
				var matchingKeys = new RouteKeyIndex(new HashSet<string>(keys, StringComparer.Ordinal) { targetRoute });
				for (int i = 0; i < 10; i++)
					Match(matchingKeys);
				long before = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < 10; i++)
					Match(matchingKeys);
				return GC.GetAllocatedBytesForCurrentThread() - before;
			}

			void Match(RouteKeyIndex matchingKeys)
			{
				var builder = new RouteRequestBuilder(new List<string> { "root", "target", "42" });
				builder.AddGlobalRoute("root", "root");
				ShellUriHandler.ExpandOutGlobalRoutes(new List<RouteRequestBuilder> { builder }, matchingKeys);
				if (!builder.IsFullMatch || builder.GlobalRouteMatches.Count != 2 || builder.GlobalRouteMatches[1] != targetRoute)
					throw new InvalidOperationException("The global route did not resolve.");
			}
		}

		[Theory]
		[InlineData("root/branch/details", "root/branch/details")]
		[InlineData("branch/details", "root/branch/details")]
		[InlineData("root//branch/details/", "root/branch/details")]
		[InlineData("//root/branch/details", "root/branch/details")]
		[InlineData("root\\branch\\details", "root/branch/details")]
		public void CollapsedGlobalRoutePreservesMatchedPrefix(string route, string path)
		{
			string implicitRoute = Routing.GenerateImplicitRoute("hidden");
			var segments = new List<string> { implicitRoute };
			segments.AddRange(path.Split('/'));
			var builder = new RouteRequestBuilder(segments);
			builder.AddGlobalRoute(implicitRoute, implicitRoute);
			builder.AddGlobalRoute("root", "root");
			var keys = new RouteKeyIndex(new[] { route });

			ShellUriHandler.ExpandOutGlobalRoutes(new List<RouteRequestBuilder> { builder }, keys);

			Assert.True(builder.IsFullMatch);
			Assert.Equal(route, builder.GlobalRouteMatches[2]);
			Assert.Equal("branch/details", builder.ResolvedGlobalRoutes[2]);
		}

		[Fact]
		public void UnrelatedGlobalRoutesDoNotAddShellTreeSearchAllocations()
		{
			var shell = new TestShell(CreateShellItem(shellItemRoute: "item", shellSectionRoute: "section", shellContentRoute: "home"));
			var content = shell.Items[0].Items[0].Items[0];
			var uri = CreateUri("//item/section/home");

			long small = Measure(0, 10);
			long large = Measure(10, 1000);

			Assert.InRange(large - small, -1024, 1024);

			long Measure(int start, int end)
			{
				for (int i = start; i < end; i++)
					Routing.RegisterRoute($"unrelated{i}/details", typeof(ContentPage));

				for (int i = 0; i < 10; i++)
					Match();

				long before = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < 10; i++)
					Match();
				return GC.GetAllocatedBytesForCurrentThread() - before;
			}

			void Match()
			{
				var matches = ShellUriHandler.GenerateRoutePaths(shell, uri);
				if (matches.Count != 1 || !matches[0].IsFullMatch || matches[0].Content != content ||
					matches[0].GlobalRouteMatches.Count != 0)
					throw new InvalidOperationException("The Shell-only URI did not resolve to the expected content.");
			}
		}

		[Theory]
		[InlineData("details")]
		[InlineData("//item/section/home/product/42")]
		public void NavigationCycleCostDoesNotGrowWithRegisteredRoutes(string target)
		{
			Routing.RegisterRoute("details", typeof(ContentPage));
			Routing.RegisterRoute("product/{id:int}", typeof(ContentPage));
			var shell = new TestShell(CreateShellItem(shellItemRoute: "item", shellSectionRoute: "section", shellContentRoute: "home"));
			var uri = CreateUri(target);

			long small = Measure(0, 10);
			long large = Measure(10, 2000);

			// Each navigation clears the implicit page routes; that must not rebuild or rescan every registration.
			Assert.InRange(large - small, -2048, 2048);

			long Measure(int start, int end)
			{
				for (int i = start; i < end; i++)
					Routing.RegisterRoute($"unrelated{i}/details", typeof(ContentPage));

				for (int i = 0; i < 10; i++)
					Match();

				long before = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < 10; i++)
					Match();
				return GC.GetAllocatedBytesForCurrentThread() - before;
			}

			void Match()
			{
				Routing.ClearImplicitPageRoutes();
				var request = ShellUriHandler.GetNavigationRequest(shell, uri);
				Assert.Single(request.Request.GlobalRoutes);
			}
		}

		[Fact]
		public void RouteKeyIndexStaysCurrentAcrossRegistrationChanges()
		{
			var shell = new TestShell(CreateShellItem(shellItemRoute: "item", shellSectionRoute: "section", shellContentRoute: "home"));
			Routing.RegisterRoute("first", typeof(ContentPage));
			Assert.Single(ShellUriHandler.GetNavigationRequest(shell, CreateUri("first")).Request.GlobalRoutes);

			Routing.RegisterRoute("second/{id}", typeof(ContentPage));
			Assert.Equal("second/{id}", Assert.Single(ShellUriHandler.GetNavigationRequest(shell, CreateUri("//item/section/home/second/7")).Request.GlobalRoutes));

			Routing.UnRegisterRoute("second/{id}");
			Assert.Throws<ArgumentException>(() => ShellUriHandler.GetNavigationRequest(shell, CreateUri("//item/section/home/second/7")));
		}

		[Theory]
		// The first registered of two matching templates wins, regardless of unrelated keys in between.
		[InlineData(new[] { "item/{id}", "x0", "item/{name}" }, "item/1", "item/{id}")]
		[InlineData(new[] { "item/{name}", "x0", "item/{id}" }, "item/1", "item/{name}")]
		// A template whose first segment is a parameter is always probed.
		[InlineData(new[] { "x0", "{kind}/edit" }, "//item/section/home/photo/edit", "{kind}/edit")]
		// Literal routes beat templates, and the fewest-segment literal wins.
		[InlineData(new[] { "item/{id}", "item/1" }, "item/1", "item/1")]
		// An absolute registration is matched although its first segment is a Shell route.
		[InlineData(new[] { "x0", "//item/section/home/abs" }, "abs", "//item/section/home/abs")]
		public void IndexedRouteMatchingPreservesRegistrationOrderPrecedence(string[] routes, string target, string expected)
		{
			foreach (var route in routes)
				Routing.RegisterRoute(route, typeof(ContentPage));
			var shell = new TestShell(CreateShellItem(shellItemRoute: "item", shellSectionRoute: "section", shellContentRoute: "home"));

			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri(target));

			Assert.Equal(expected, request.Request.GlobalRoutes[^1]);
		}

		[Fact]
		public void FullyQualifiedShellRouteDoesNotScanGlobalRegistrations()
		{
			var item = CreateShellItem(shellItemRoute: "item", shellSectionRoute: "tab", shellContentRoute: "content");
			var shell = new TestShell(item);
			var uri = CreateUri("//item/tab/content");

			long MeasureResolution()
			{
				_ = ShellUriHandler.GenerateRoutePaths(shell, uri);
				long before = GC.GetAllocatedBytesForCurrentThread();
				var matches = ShellUriHandler.GenerateRoutePaths(shell, uri);
				long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
				Assert.Same(item, Assert.Single(matches).Item);
				return allocated;
			}

			Routing.RegisterRoute("content/details", typeof(ContentPage));
			long smallRegistry = MeasureResolution();
			for (int i = 0; i < 500; i++)
				Routing.RegisterRoute($"content/details{i}", typeof(ContentPage));

			long largeRegistry = MeasureResolution();

			// A Shell-only search should not allocate per registered global route.
			Assert.Equal(smallRegistry, largeRegistry);
		}

		[Fact]
		public void EqualSpecificityMatchesKeepTheirAmbiguityOrder()
		{
			var items = Enumerable.Range(0, 10)
				.Select(i => CreateShellItem(shellItemRoute: $"item{i}", shellSectionRoute: "tab", shellContentRoute: "shared"))
				.ToArray();
			var shell = new TestShell(items);
			Routing.RegisterRoute("shared/details", typeof(ContentPage));

			var matches = ShellUriHandler.GenerateRoutePaths(shell, CreateUri("//shared"));

			Assert.Equal(items.Reverse(), matches.Select(match => match.Item));
			var error = Assert.Throws<ArgumentException>(() => ShellUriHandler.GetNavigationRequest(shell, CreateUri("//shared")));
			Assert.Contains("Ambiguous routes matched", error.Message, StringComparison.Ordinal);
			Assert.Contains(string.Join(",", matches.Select(match => match.PathFull)), error.Message, StringComparison.Ordinal);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void BestMatchesPreserveMixedSpecificityAndRepeatedBuilders(bool repeatBuilder)
		{
			RouteRequestBuilder CreateMatch(string route, int parts)
			{
				var segments = new List<string> { "one", "two", "three" };
				var builder = new RouteRequestBuilder(segments);
				for (int i = 0; i < parts; i++)
				{
					string match = i == parts - 1 ? string.Join("/", segments.Skip(i)) : segments[i];
					builder.AddGlobalRoute($"{route}{i}", match);
				}
				return builder;
			}

			var first = CreateMatch("first", 1);
			var second = CreateMatch("second", repeatBuilder ? 1 : 2);
			var third = CreateMatch("third", 2);
			var fourth = CreateMatch("fourth", 3);
			var candidates = repeatBuilder
				? new List<RouteRequestBuilder> { first, second, first }
				: new List<RouteRequestBuilder> { first, second, third, fourth };

			var matches = ShellUriHandler.GetBestMatches(candidates);

			Assert.Equal(repeatBuilder ? new[] { second, first } : new[] { second, third, fourth }, matches);
		}

		[Fact]
		public void NodeWalkingBasic()
		{
			var shell = new TestShell(
				CreateShellItem(shellContentRoute: "monkeys", shellItemRoute: "animals2"),
				CreateShellItem(shellContentRoute: "monkeys", shellItemRoute: "animals")
			);

			ShellUriHandler.NodeLocation nodeLocation = new ShellUriHandler.NodeLocation();
			nodeLocation.SetNode(shell);

			nodeLocation = nodeLocation.WalkToNextNode();
			Assert.Equal(nodeLocation.Content, shell.Items[0].Items[0].Items[0]);

			nodeLocation = nodeLocation.WalkToNextNode();
			Assert.Equal(nodeLocation.Content, shell.Items[1].Items[0].Items[0]);
		}


		[Fact]
		public void NodeWalkingMultipleContent()
		{
			var shell = new TestShell(
				CreateShellItem(shellContentRoute: "monkeys", shellItemRoute: "animals1"),
				CreateShellItem(shellContentRoute: "monkeys", shellItemRoute: "animals2"),
				CreateShellItem(shellContentRoute: "monkeys", shellItemRoute: "animals3"),
				CreateShellItem(shellContentRoute: "monkeys", shellItemRoute: "animals4")
			);

			var content = CreateShellContent();
			shell.Items[1].Items[0].Items.Add(content);
			shell.Items[2].Items[0].Items.Add(CreateShellContent());

			// add a section with now content
			shell.Items[0].Items.Add(new ShellSection());

			ShellUriHandler.NodeLocation nodeLocation = new ShellUriHandler.NodeLocation();
			nodeLocation.SetNode(content);

			nodeLocation = nodeLocation.WalkToNextNode();
			Assert.Equal(shell.Items[2].Items[0].Items[0], nodeLocation.Content);

			nodeLocation = nodeLocation.WalkToNextNode();
			Assert.Equal(shell.Items[2].Items[0].Items[1], nodeLocation.Content);

			nodeLocation = nodeLocation.WalkToNextNode();
			Assert.Equal(shell.Items[3].Items[0].Items[0], nodeLocation.Content);
		}

		[Fact]
		public async Task GlobalRegisterAbsoluteMatching()
		{
			var shell = new Shell();
			Routing.RegisterRoute("/seg1/seg2/seg3", typeof(object));
			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri("/seg1/seg2/seg3"));

			Assert.Equal("app://shell/IMPL_shell/seg1/seg2/seg3", request.Request.FullUri.ToString());
		}


		[Fact]
		public async Task ShellRelativeGlobalRegistration()
		{
			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellItemRoute: "item1", shellContentRoute: "rootlevelcontent1", shellSectionRoute: "section1");
			var item2 = CreateShellItem(asImplicit: true, shellItemRoute: "item2", shellContentRoute: "rootlevelcontent1", shellSectionRoute: "section1");

			Routing.RegisterRoute("section0/edit", typeof(ContentPage));
			Routing.RegisterRoute("item1/section1/edit", typeof(ContentPage));
			Routing.RegisterRoute("item2/section1/edit", typeof(ContentPage));
			Routing.RegisterRoute("//edit", typeof(ContentPage));
			shell.Items.Add(item1);
			shell.Items.Add(item2);
			await shell.GoToAsync("//item1/section1/rootlevelcontent1");
			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri("section1/edit"), true);

			Assert.Single(request.Request.GlobalRoutes);
			Assert.Equal("item1/section1/edit", request.Request.GlobalRoutes.First());
		}

		[Fact]
		public async Task ShellSectionWithRelativeEditUpOneLevelMultiple()
		{
			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent1", shellSectionRoute: "section1");

			Routing.RegisterRoute("section1/edit", typeof(ContentPage));
			Routing.RegisterRoute("section1/add", typeof(ContentPage));

			shell.Items.Add(item1);

			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri("//rootlevelcontent1/add/edit"));

			Assert.Equal(2, request.Request.GlobalRoutes.Count);
			Assert.Equal("section1/add", request.Request.GlobalRoutes.First());
			Assert.Equal("section1/edit", request.Request.GlobalRoutes.Skip(1).First());
		}


		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void GlobalRouteMatchingIsIndependentOfRegistrationOrder(bool childFirst)
		{
			if (childFirst)
			{
				Routing.RegisterRoute("home", typeof(TestPage1));
				Routing.RegisterRoute("home/savings/search/levels", typeof(ContentPage));
				Routing.RegisterRoute("home/savings/search", typeof(TestPage3));
				Routing.RegisterRoute("home/savings", typeof(TestPage2));
			}
			else
			{
				Routing.RegisterRoute("home", typeof(TestPage1));
				Routing.RegisterRoute("home/savings", typeof(TestPage2));
				Routing.RegisterRoute("home/savings/search", typeof(TestPage3));
				Routing.RegisterRoute("home/savings/search/levels", typeof(ContentPage));
			}

			var shell = new TestShell(CreateShellItem(shellContentRoute: "root"));

			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri("//root/home/savings/search"));

			Assert.Equal(3, request.Request.GlobalRoutes.Count);
			Assert.Equal("home", request.Request.GlobalRoutes[0]);
			Assert.Equal("home/savings", request.Request.GlobalRoutes[1]);
			Assert.Equal("home/savings/search", request.Request.GlobalRoutes[2]);
		}

		[Fact]
		public void TemplateRouteWithTemplatePrefixMatchesWhenRegisteredFirst()
		{
			// Templated keys keep first-match order, so this covers the registration order that works on main.
			Routing.RegisterRoute("item-{id}/details", typeof(TestPage2));
			Routing.RegisterRoute("item-{id}", typeof(TestPage1));

			var shell = new TestShell(CreateShellItem(shellContentRoute: "root"));

			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri("//root/item-42/details"));

			Assert.Single(request.Request.GlobalRoutes);
			Assert.Equal("item-{id}/details", request.Request.GlobalRoutes[0]);
			Assert.Equal("42", request.Request.PathParameters["id"].Value);
		}

		[Fact]
		public void LongerTemplateRouteWinsWhenRegisteredFirst()
		{
			// Templated keys keep first-match order, so this covers the registration order that works on main.
			Routing.RegisterRoute("product/{id}/details", typeof(TestPage2));
			Routing.RegisterRoute("product/{category}", typeof(TestPage1));

			var shell = new TestShell(CreateShellItem(shellContentRoute: "root"));

			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri("//root/product/42/details"));

			Assert.Single(request.Request.GlobalRoutes);
			Assert.Equal("product/{id}/details", request.Request.GlobalRoutes[0]);
			Assert.Equal("42", request.Request.PathParameters["id"].Value);
			Assert.False(request.Request.PathParameters.ContainsKey("category"));
		}

		[Fact]
		public void HierarchicalTemplateRoutesDecomposeWhenParentRegisteredFirst()
		{
			// Templated keys keep first-match order, so this covers the registration order that works on main.
			Routing.RegisterRoute("product/{id:int}", typeof(TestPage1));
			Routing.RegisterRoute("product/{id:int}/details", typeof(TestPage2));

			var shell = new TestShell(CreateShellItem(shellContentRoute: "root"));

			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri("//root/product/5/details"));

			Assert.Equal(2, request.Request.GlobalRoutes.Count);
			Assert.Equal("product/{id:int}", request.Request.GlobalRoutes[0]);
			Assert.Equal("product/{id:int}/details", request.Request.GlobalRoutes[1]);
			Assert.Equal("5", request.Request.PathParameters["id"].Value);
		}

		[Theory]
		[InlineData(true, "aaa", "aa")]
		[InlineData(false, "aaa", "aa")]
		[InlineData(true, "aaaa", "aaa")]
		[InlineData(false, "aaaa", "aaa")]
		public void OverlappingMixedTemplateIsANonMatchNotAnException(bool overlappingFirst, string segment, string expectedId)
		{
			if (overlappingFirst)
			{
				Routing.RegisterRoute("aa{other}aa", typeof(TestPage2));
				Routing.RegisterRoute("a{id}", typeof(TestPage1));
			}
			else
			{
				Routing.RegisterRoute("a{id}", typeof(TestPage1));
				Routing.RegisterRoute("aa{other}aa", typeof(TestPage2));
			}

			var shell = new TestShell(CreateShellItem(shellContentRoute: "root"));

			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri($"//root/{segment}"));

			Assert.Single(request.Request.GlobalRoutes);
			Assert.Equal("a{id}", request.Request.GlobalRoutes[0]);
			Assert.Equal(expectedId, request.Request.PathParameters["id"].Value);
			Assert.False(request.Request.PathParameters.ContainsKey("other"));
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void ContentRouteBeatsGlobalRouteKeyIndependentOfRegistrationOrder(bool homeFirst)
		{
			if (homeFirst)
			{
				Routing.RegisterRoute("home", typeof(TestPage1));
				Routing.RegisterRoute("other", typeof(TestPage2));
			}
			else
			{
				Routing.RegisterRoute("other", typeof(TestPage2));
				Routing.RegisterRoute("home", typeof(TestPage1));
			}

			var shell = new TestShell(CreateShellItem(shellSectionRoute: "section", shellContentRoute: "home"));

			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri("//section/home/other"));

			Assert.Equal("home", request.Request.Content.Route);
			Assert.Single(request.Request.GlobalRoutes);
			Assert.Equal("other", request.Request.GlobalRoutes[0]);
		}

		[Fact]
		public void SectionLevelBuilderStillCompletesThroughContentNode()
		{
			Routing.RegisterRoute("other", typeof(TestPage2));

			var shell = new TestShell(CreateShellItem(shellSectionRoute: "section", shellContentRoute: "home"));

			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri("//section/home/other"));

			Assert.Equal("home", request.Request.Content.Route);
			Assert.Single(request.Request.GlobalRoutes);
			Assert.Equal("other", request.Request.GlobalRoutes[0]);
		}

		[Fact]
		public void UnrelatedGlobalRoutesDoNotAddSectionLeafMatchingAllocations()
		{
			const string targetRoute = "details/{id:int}";
			var shell = new TestShell(CreateShellItem(shellSectionRoute: "section", shellContentRoute: "home"));
			var section = shell.Items[0].Items[0];
			var content = section.Items[0];
			var keys = new HashSet<string>(StringComparer.Ordinal) { targetRoute };
			Routing.RegisterRoute(targetRoute, typeof(ContentPage));

			long small = Measure(1, 10);
			long large = Measure(10, 1000);

			// The templated target makes matching probe every unrelated literal first.
			Assert.InRange(large - small, -1024, 1024);

			long Measure(int start, int end)
			{
				for (int i = start; i < end; i++)
				{
					string route = "unrelated" + i;
					Routing.RegisterRoute(route, typeof(ContentPage));
					keys.Add(route);
				}
				var index = new RouteKeyIndex(keys);
				for (int i = 0; i < 10; i++)
					Match(index);
				long before = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < 10; i++)
					Match(index);
				return GC.GetAllocatedBytesForCurrentThread() - before;
			}

			void Match(RouteKeyIndex index)
			{
				var builder = new RouteRequestBuilder("section", "section", section, new List<string> { "section", "home", "details", "42" });
				ShellUriHandler.ExpandOutGlobalRoutes(new List<RouteRequestBuilder> { builder }, index);
				if (!builder.IsFullMatch || builder.Content != content ||
					builder.GlobalRouteMatches.Count != 1 || builder.GlobalRouteMatches[0] != targetRoute)
					throw new InvalidOperationException("The Shell content and global route did not resolve.");
			}
		}

		[Fact]
		public async Task ShellSectionWithGlobalRouteRelative()
		{
			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent1", shellSectionRoute: "section1");

			Routing.RegisterRoute("edit", typeof(ContentPage));

			shell.Items.Add(item1);

			await shell.GoToAsync("//rootlevelcontent1");
			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri("edit"));

			Assert.Single(request.Request.GlobalRoutes);
			Assert.Equal("edit", request.Request.GlobalRoutes.First());
		}

		[Fact]
		public async Task ShellSectionWithRelativeEditUpOneLevel()
		{
			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent1", shellSectionRoute: "section1");

			Routing.RegisterRoute("section1/edit", typeof(ContentPage));

			shell.Items.Add(item1);

			await shell.GoToAsync("//rootlevelcontent1");
			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri("edit"), true);

			Assert.Equal("section1/edit", request.Request.GlobalRoutes.First());
		}



		[Fact]
		public async Task ShellContentOnly()
		{
			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent1");
			var item2 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent2");

			shell.Items.Add(item1);
			shell.Items.Add(item2);


			var builders = ShellUriHandler.GenerateRoutePaths(shell, CreateUri("//rootlevelcontent1"));

			Assert.Single(builders);
			Assert.Equal("//rootlevelcontent1", builders.First().PathNoImplicit);

			builders = ShellUriHandler.GenerateRoutePaths(shell, CreateUri("//rootlevelcontent2"));
			Assert.Single(builders);
			Assert.Equal("//rootlevelcontent2", builders.First().PathNoImplicit);
		}


		[Fact]
		public async Task ShellSectionAndContentOnly()
		{
			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent", shellSectionRoute: "section1");
			var item2 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent", shellSectionRoute: "section2");

			shell.Items.Add(item1);
			shell.Items.Add(item2);


			var builders = ShellUriHandler.GenerateRoutePaths(shell, CreateUri("//section1/rootlevelcontent")).Select(x => x.PathNoImplicit).ToArray();

			Assert.Single(builders);
			Assert.Contains("//section1/rootlevelcontent", builders);

			builders = ShellUriHandler.GenerateRoutePaths(shell, CreateUri("//section2/rootlevelcontent")).Select(x => x.PathNoImplicit).ToArray();
			Assert.Single(builders);
			Assert.Contains("//section2/rootlevelcontent", builders);
		}

		[Fact]
		public async Task ShellItemAndContentOnly()
		{
			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent", shellItemRoute: "item1");
			var item2 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent", shellItemRoute: "item2");

			shell.Items.Add(item1);
			shell.Items.Add(item2);


			var builders = ShellUriHandler.GenerateRoutePaths(shell, CreateUri("//item1/rootlevelcontent")).Select(x => x.PathNoImplicit).ToArray();

			Assert.Single(builders);
			Assert.Contains("//item1/rootlevelcontent", builders);

			builders = ShellUriHandler.GenerateRoutePaths(shell, CreateUri("//item2/rootlevelcontent")).Select(x => x.PathNoImplicit).ToArray();
			Assert.Single(builders);
			Assert.Contains("//item2/rootlevelcontent", builders);
		}


		[Fact]
		public async Task AbsoluteNavigationToRelativeWithGlobal()
		{
			var shell = new Shell();

			var item1 = CreateShellItem(asImplicit: true, shellContentRoute: "dogs");
			var item2 = CreateShellItem(asImplicit: true, shellSectionRoute: "domestic", shellContentRoute: "cats", shellItemRoute: "animals");

			shell.Items.Add(item1);
			shell.Items.Add(item2);

			Routing.RegisterRoute("catdetails", typeof(ContentPage));
			await shell.GoToAsync($"//animals/domestic/cats/catdetails?name=domestic");

			Assert.Equal(
				"//animals/domestic/cats/catdetails",
				shell.CurrentState.FullLocation.ToString()
				);
		}

		[Fact]
		public async Task RelativeNavigationToShellElementThrows()
		{
			var shell = new Shell();

			var item1 = CreateShellItem(asImplicit: true, shellContentRoute: "dogs");
			var item2 = CreateShellItem(asImplicit: true, shellSectionRoute: "domestic", shellContentRoute: "cats", shellItemRoute: "animals");

			shell.Items.Add(item1);
			shell.Items.Add(item2);

			await Assert.ThrowsAnyAsync<Exception>(async () => await shell.GoToAsync($"domestic"));
		}


		[Fact]
		public async Task RelativeNavigationWithRoute()
		{
			var shell = new Shell();

			var item1 = CreateShellItem(asImplicit: true, shellContentRoute: "dogs");
			var item2 = CreateShellItem(asImplicit: true, shellSectionRoute: "domestic", shellContentRoute: "cats", shellItemRoute: "animals");

			shell.Items.Add(item1);
			shell.Items.Add(item2);

			Routing.RegisterRoute("catdetails", typeof(ContentPage));
			await Assert.ThrowsAnyAsync<Exception>(async () => await shell.GoToAsync($"cats/catdetails?name=domestic"));

			// once relative routing with a stack is fixed then we can remove the above exception check and add below back in
			// await shell.GoToAsync($"cats/catdetails?name=domestic")
			//Assert.Equal(
			//	"//animals/domestic/cats/catdetails",
			//	shell.CurrentState.Location.ToString()
			//	);

		}

		[Fact]
		public async Task ConvertToStandardFormat()
		{
			var shell = new Shell();

			Uri[] TestUris = new Uri[] {
				CreateUri("path"),
				CreateUri("//path"),
				CreateUri("/path"),
				CreateUri("shell/path"),
				CreateUri("//shell/path"),
				CreateUri("/shell/path"),
				CreateUri("IMPL_shell/path"),
				CreateUri("//IMPL_shell/path"),
				CreateUri("/IMPL_shell/path"),
				CreateUri("shell/IMPL_shell/path"),
				CreateUri("//shell/IMPL_shell/path"),
				CreateUri("/shell/IMPL_shell/path"),
				CreateUri("app://path"),
				CreateUri("app:/path"),
				CreateUri("app://shell/path"),
				CreateUri("app:/shell/path"),
				CreateUri("app://shell/IMPL_shell/path"),
				CreateUri("app:/shell/IMPL_shell/path"),
				CreateUri("app:/shell/IMPL_shell\\path")
			};


			foreach (var uri in TestUris)
			{
				Assert.Equal(new Uri("app://shell/IMPL_shell/path"), ShellUriHandler.ConvertToStandardFormat(shell, uri));

				if (!uri.IsAbsoluteUri)
				{
					var reverse = new Uri(uri.OriginalString.Replace('/', '\\'), UriKind.Relative);
					Assert.Equal(new Uri("app://shell/IMPL_shell/path"), ShellUriHandler.ConvertToStandardFormat(shell, reverse));
				}

			}
		}

		[Theory]
		[InlineData("//a/b", "app://host/route/a/b")]
		[InlineData("a/b?x=1", "app://host/route/a/b?x=1")]
		[InlineData("a//b\\c?x=1&y=2", "app://host/route/a/b/c?x=1&y=2")]
		[InlineData("a?x=1?y=2", "app://host/route/a?x=1")]
		[InlineData("a?", "app://host/route/a?")]
		[InlineData("host/route/a", "app://host/route/a")]
		public void ConvertToStandardFormatSplitsPathAndQuery(string input, string expected)
		{
			var result = ShellUriHandler.ConvertToStandardFormat("app", "host", "route", new Uri(input, UriKind.Relative));
			Assert.Equal(new Uri(expected), result);
		}

		[Theory]
		[InlineData("//../../page", 2)]
		[InlineData("//..\\..?x=..", 2)]
		[InlineData("//page/..", 0)]
		[InlineData("../page", 0)]
		[InlineData("//?..", 0)]
		public void CountLeadingDotDotSegmentsIgnoresQuery(string input, int expected)
		{
			Assert.Equal(expected, ShellUriHandler.CountLeadingDotDotSegments(new Uri(input, UriKind.Relative)));
		}
	}
}
