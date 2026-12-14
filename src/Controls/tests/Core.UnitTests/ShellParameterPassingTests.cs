using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class ShellParameterPassingTests : ShellTestBase
	{
		[Theory]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(true, false)]
		public async Task RetainedMoreTabQueryPreviewStopsAfterStackMutation(bool previewUsesCopy, bool replaceStack)
		{
			const string firstRoute = "query-preview-first";
			const string secondRoute = "query-preview-second";
			Routing.RegisterRoute(firstRoute, typeof(QueryPreviewPage));
			Routing.RegisterRoute(secondRoute, typeof(QueryPreviewPage));
			var shell = new Shell();
			var tabs = new TabBar { Route = "tabs" };
			var destination = MakeSimpleShellSection("destination", "root");
			tabs.Items.Add(MakeSimpleShellSection("source", "home"));
			tabs.Items.Add(destination);
			shell.Items.Add(tabs);
			Assert.NotSame(destination, tabs.CurrentItem);

			if (previewUsesCopy)
				await destination.Navigation.PushAsync(new ContentPage(), false);

			var first = new QueryPreviewPage();
			var second = new QueryPreviewPage();
			Routing.SetRoute(first, firstRoute);
			Routing.SetRoute(second, secondRoute);
			await destination.Navigation.PushAsync(first, false);
			await destination.Navigation.PushAsync(second, false);

			var replacement = new QueryPreviewPage();
			Routing.SetRoute(replacement, secondRoute);
			Task mutation = null;
			first.OnQuery = () =>
			{
				if (replaceStack)
				{
					mutation = destination.Navigation.PopToRootAsync(false);
				}
				else
				{
					destination.Navigation.RemovePage(second);
					mutation = destination.Navigation.PushAsync(replacement, false);
				}
			};
			bool secondQueried = false;
			second.OnQuery = () => secondQueried = true;
			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri($"//tabs/destination/root/{firstRoute}/{secondRoute}"));
			var query = new ShellRouteParameters { [$"{firstRoute}.id"] = "first", ["id"] = "second" };

			destination.PrepareRetainedMoreTabRouteQueries(request, query, null, out _);

			Assert.NotNull(mutation);
			await mutation;
			if (replaceStack)
				Assert.Single(destination.Stack);
			else
				Assert.Same(replacement, destination.Stack[^1]);
			Assert.False(secondQueried);
		}

		public class QueryPreviewPage : ContentPage, IQueryAttributable
		{
			public Action OnQuery { get; set; }

			public void ApplyQueryAttributes(IDictionary<string, object> query) => OnQuery?.Invoke();
		}

		[Fact]
		public async Task ReplacingModalUsesPreparedRoutePage()
		{
			const string replacementRoute = "prepared-replacement-modal";
			Routing.RegisterRoute(replacementRoute, typeof(ShellModalTests.ModalTestPage));
			try
			{
				var shell = new Shell();
				var tabs = new TabBar { Route = "tabs" };
				var destination = MakeSimpleShellSection("destination", "root");
				tabs.Items.Add(MakeSimpleShellSection("source", "home"));
				tabs.Items.Add(destination);
				shell.Items.Add(tabs);
				var modalNavigation = new NavigationProxy();
				destination.NavigationProxy.Inner = modalNavigation;
				await modalNavigation.PushModalAsync(new ContentPage(), false);

				var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri($"//tabs/destination/root/{replacementRoute}"));
				Assert.Equal(replacementRoute, Assert.Single(request.Request.GlobalRoutes));
				var query = new ShellRouteParameters();
				var replacement = destination.CreateGlobalRoutePage(request, 0, query, null);

				await destination.GoToAsync(request, query, null, false, false, preparedPages: [(replacement, true)]);

				Assert.Same(replacement, Assert.Single(modalNavigation.ModalStack));
			}
			finally
			{
				Routing.UnRegisterRoute(replacementRoute);
			}
		}

		[Fact]
		public async Task PreparingMoreTabModalReplacementDismissesOldModalAndQueriesRetainedPageOnce()
		{
			const string prefixRoute = "prepared-modal-prefix";
			const string replacementRoute = "prepared-modal-query";
			var replacement = new QueryPreviewPage();
			Routing.RegisterRoute(prefixRoute, typeof(QueryPreviewPage));
			Routing.RegisterRoute(replacementRoute, new TestShell.ConcretePageFactory(replacement));
			try
			{
				var shell = new Shell();
				var tabs = new TabBar { Route = "tabs" };
				var destination = MakeSimpleShellSection("destination", "root");
				tabs.Items.Add(MakeSimpleShellSection("source", "home"));
				tabs.Items.Add(destination);
				shell.Items.Add(tabs);

				var prefix = new QueryPreviewPage();
				Routing.SetRoute(prefix, prefixRoute);
				await destination.Navigation.PushAsync(prefix, false);
				var modalNavigation = new NavigationProxy();
				destination.NavigationProxy.Inner = modalNavigation;
				await modalNavigation.PushModalAsync(new ContentPage(), false);
				int prefixQueries = 0;
				prefix.OnQuery = () => prefixQueries++;
				int? firstQueryModalCount = null;
				replacement.OnQuery = () =>
				{
					firstQueryModalCount ??= modalNavigation.ModalStack.Count;
					Shell.SetPresentationMode(replacement, PresentationMode.ModalNotAnimated);
				};
				var request = ShellUriHandler.GetNavigationRequest(
					shell, CreateUri($"//tabs/destination/root/{prefixRoute}/{replacementRoute}"));
				var query = new ShellRouteParameters { [$"{prefixRoute}.id"] = "prefix", ["id"] = "replacement" };
				var prepared = new (Page Page, bool Created)[2];

				await destination.PrepareMoreTabModalReplacement(request, query, null, prepared);
				prepared[1] = (destination.CreateGlobalRoutePage(request, 1, query, null), true);
				await destination.GoToAsync(request, query, null, false, false, preparedPages: prepared);

				Assert.Equal(0, firstQueryModalCount);
				Assert.Equal(1, prefixQueries);
				Assert.Same(prefix, destination.Stack[1]);
				Assert.Same(replacement, Assert.Single(modalNavigation.ModalStack));
			}
			finally
			{
				Routing.UnRegisterRoute(replacementRoute);
				Routing.UnRegisterRoute(prefixRoute);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReplacingMoreTabModalsQueriesIntermediatePageOnceBeforePresentation(bool callbackPushesModal)
		{
			const string confirmRoute = "prepared-modal-confirm";
			const string doneRoute = "prepared-modal-done";
			var confirm = new QueryPreviewPage();
			var done = new ShellModalTests.ModalTestPage();
			Routing.RegisterRoute(confirmRoute, new TestShell.ConcretePageFactory(confirm));
			Routing.RegisterRoute(doneRoute, new TestShell.ConcretePageFactory(done));
			try
			{
				var shell = new Shell();
				var tabs = new TabBar { Route = "tabs" };
				var destination = MakeSimpleShellSection("destination", "root");
				tabs.Items.Add(MakeSimpleShellSection("source", "home"));
				tabs.Items.Add(destination);
				shell.Items.Add(tabs);

				var modalNavigation = new NavigationProxy();
				destination.NavigationProxy.Inner = modalNavigation;
				await modalNavigation.PushModalAsync(new ContentPage(), false);
				var modalCountsAtQuery = new List<int>();
				Task callbackPush = null;
				confirm.OnQuery = () =>
				{
					modalCountsAtQuery.Add(modalNavigation.ModalStack.Count);
					if (callbackPushesModal)
						callbackPush ??= modalNavigation.PushModalAsync(confirm, false);
					else
						Shell.SetPresentationMode(confirm, PresentationMode.ModalNotAnimated);
				};
				var request = ShellUriHandler.GetNavigationRequest(
					shell, CreateUri($"//tabs/destination/root/{confirmRoute}/{doneRoute}"));
				var query = new ShellRouteParameters { [$"{confirmRoute}.id"] = "record" };
				var prepared = new (Page Page, bool Created)[2];

				await destination.PrepareMoreTabModalReplacement(request, query, null, prepared);
				prepared[0] = (destination.CreateGlobalRoutePage(request, 0, query, null), true);
				if (callbackPush != null)
					await callbackPush;
				await destination.GoToAsync(request, query, null, false, false, preparedPages: prepared);

				Assert.Equal(new[] { 0 }, modalCountsAtQuery);
				Assert.Equal(new Page[] { confirm, done }, modalNavigation.ModalStack);
			}
			finally
			{
				Routing.UnRegisterRoute(confirmRoute);
				Routing.UnRegisterRoute(doneRoute);
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task RetainedMoreTabNewPageQuerySeesPrunedMiddlePages(bool makeModal, bool selectInQuery)
		{
			const string retainedRoute = "more-query-pruned-retained";
			const string replacementRoute = "more-query-pruned-replacement";
			var replacement = new QueryPreviewPage();
			Routing.RegisterRoute(retainedRoute, typeof(ContentPage));
			Routing.RegisterRoute(replacementRoute, new TestShell.ConcretePageFactory(replacement));
			try
			{
				var shell = new Shell();
				var tabs = new TabBar { Route = "tabs" };
				var destination = MakeSimpleShellSection("destination", "root");
				tabs.Items.Add(MakeSimpleShellSection("source", "home"));
				tabs.Items.Add(destination);
				shell.Items.Add(tabs);

				var first = new ContentPage();
				var middle = new ContentPage();
				var retained = new ContentPage();
				Routing.SetRoute(retained, retainedRoute);
				await destination.Navigation.PushAsync(first, false);
				await destination.Navigation.PushAsync(middle, false);
				await destination.Navigation.PushAsync(retained, false);
				var observed = new List<Page[]>();
				replacement.OnQuery = () =>
				{
					observed.Add(destination.Stack.Skip(1).ToArray());
					if (makeModal)
						Shell.SetPresentationMode(replacement, PresentationMode.ModalNotAnimated);
					if (selectInQuery)
						tabs.CurrentItem = destination;
				};
				var request = ShellUriHandler.GetNavigationRequest(
					shell, CreateUri($"//tabs/destination/root/{replacementRoute}/{retainedRoute}"));
				var query = new ShellRouteParameters { [$"{replacementRoute}.id"] = "new" };

				var prepared = destination.PrepareRetainedMoreTabRouteQueries(request, query, null, out bool canPresentModalBeforeSelection);

				Assert.Equal(new Page[] { first, retained }, Assert.Single(observed));
				Assert.Equal(selectInQuery, destination.IsVisibleSection);
				Assert.Equal(makeModal && !selectInQuery, canPresentModalBeforeSelection);
				Assert.Same(replacement, prepared[0].Page);
				Assert.Equal(new Page[] { makeModal ? first : replacement, retained }, destination.Stack.Skip(1));
			}
			finally
			{
				Routing.UnRegisterRoute(replacementRoute);
				Routing.UnRegisterRoute(retainedRoute);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task RetainedMoreTabPrefixQuerySeesReconciledStack(bool extendStack)
		{
			const string prefixRoute = "more-query-prefix";
			const string topRoute = "more-query-top";
			Routing.RegisterRoute(prefixRoute, typeof(QueryPreviewPage));
			Routing.RegisterRoute(topRoute, typeof(ContentPage));
			try
			{
				var shell = new Shell();
				var tabs = new TabBar { Route = "tabs" };
				var destination = MakeSimpleShellSection("destination", "root");
				tabs.Items.Add(MakeSimpleShellSection("source", "home"));
				tabs.Items.Add(destination);
				shell.Items.Add(tabs);
				var prefix = new QueryPreviewPage();
				Routing.SetRoute(prefix, prefixRoute);
				await destination.Navigation.PushAsync(prefix, false);
				if (!extendStack)
				{
					await destination.Navigation.PushAsync(new ContentPage(), false);
					var top = new ContentPage();
					Routing.SetRoute(top, topRoute);
					await destination.Navigation.PushAsync(top, false);
				}

				var observedStacks = new List<Page[]>();
				prefix.OnQuery = () => observedStacks.Add(destination.Navigation.NavigationStack.ToArray());
				var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri($"//tabs/destination/root/{prefixRoute}/{topRoute}"));
				var query = new ShellRouteParameters { [$"{prefixRoute}.id"] = "new" };

				var prepared = destination.PrepareRetainedMoreTabRouteQueries(request, query, null, out _);
				Assert.Equal(extendStack ? 0 : 1, observedStacks.Count);
				await destination.GoToAsync(request, query, null, false, false, reconcileMoreStack: true, preparedPages: prepared);

				var observed = Assert.Single(observedStacks);
				Assert.Equal(3, observed.Length);
				Assert.Same(prefix, observed[1]);
				Assert.Equal(topRoute, Routing.GetRoute(observed[2]));
				Assert.Equal(destination.Navigation.NavigationStack.ToArray(), observed);
			}
			finally
			{
				Routing.UnRegisterRoute(topRoute);
				Routing.UnRegisterRoute(prefixRoute);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task RetainedMoreTabQueryPreviewReconcilesMiddlePagesBeforeQuery(bool removeAnchor)
		{
			const string firstRoute = "query-preview-middle-first";
			const string secondRoute = "query-preview-middle-second";
			const string retainedRoute = "query-preview-middle-retained";
			Routing.RegisterRoute(firstRoute, typeof(ContentPage));
			Routing.RegisterRoute(secondRoute, typeof(ContentPage));
			Routing.RegisterRoute(retainedRoute, typeof(QueryPreviewPage));
			try
			{
				var shell = new Shell();
				var tabs = new TabBar { Route = "tabs" };
				var destination = MakeSimpleShellSection("destination", "root");
				tabs.Items.Add(MakeSimpleShellSection("source", "home"));
				tabs.Items.Add(destination);
				shell.Items.Add(tabs);
				Assert.NotSame(destination, tabs.CurrentItem);

				var retained = new QueryPreviewPage();
				Routing.SetRoute(retained, retainedRoute);
				await destination.Navigation.PushAsync(new ContentPage(), false);
				await destination.Navigation.PushAsync(new ContentPage(), false);
				await destination.Navigation.PushAsync(retained, false);

				var insertedRoutes = new List<string>();
				((IShellSectionController)destination).NavigationRequested += (_, args) =>
				{
					if (args.RequestType != NavigationRequestType.Insert)
						return;

					insertedRoutes.Add(Routing.GetRoute(args.Page));
					if (removeAnchor && insertedRoutes.Count == 1)
						destination.Navigation.RemovePage(args.Page);
				};

				int queries = 0;
				retained.OnQuery = () =>
				{
					queries++;
					Assert.Equal(firstRoute, Routing.GetRoute(destination.Navigation.NavigationStack[1]));
					Assert.Equal(secondRoute, Routing.GetRoute(destination.Navigation.NavigationStack[2]));
				};

				var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri($"//tabs/destination/root/{firstRoute}/{secondRoute}/{retainedRoute}"));
				destination.PrepareRetainedMoreTabRouteQueries(request, new ShellRouteParameters { ["id"] = "new" }, null, out _);

				Assert.Equal(removeAnchor ? new[] { secondRoute } : new[] { secondRoute, firstRoute }, insertedRoutes);
				Assert.Equal(removeAnchor ? 0 : 1, queries);
				Assert.Same(retained, destination.Stack[^1]);
			}
			finally
			{
				Routing.UnRegisterRoute(retainedRoute);
				Routing.UnRegisterRoute(secondRoute);
				Routing.UnRegisterRoute(firstRoute);
			}
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task ReNavigatingToCurrentLocationPassesParameters(bool useDataTemplates)
		{
			var shell = new Shell();
			ShellTestPage pagetoTest = new ShellTestPage();
			pagetoTest.BindingContext = pagetoTest;
			var one = CreateShellItem(pagetoTest, shellContentRoute: "content", templated: useDataTemplates);
			shell.Items.Add(one);
			ShellTestPage page = null;
			if (useDataTemplates)
			{
				page = (ShellTestPage)(one.CurrentItem.CurrentItem as IShellContentController).GetOrCreateContent();
			}
			else
			{
				page = (ShellTestPage)one.CurrentItem.CurrentItem.Content;
			}

			Assert.Null(page.SomeQueryParameter);
			await shell.GoToAsync($"//content?{nameof(ShellTestPage.SomeQueryParameter)}=1234");
			Assert.Equal("1234", page.SomeQueryParameter);
			await shell.GoToAsync($"//content?{nameof(ShellTestPage.SomeQueryParameter)}=4321");
			Assert.Equal("4321", page.SomeQueryParameter);
			await shell.GoToAsync($"//content?{nameof(ShellTestPage.SomeQueryParameter)}");
			Assert.Empty(page.SomeQueryParameter);
		}

		[Fact]
		public async Task DotDotNavigationPassesParameters()
		{
			Routing.RegisterRoute(nameof(DotDotNavigationPassesParameters), typeof(ContentPage));
			var shell = new Shell();
			var one = new ShellItem { Route = "one" };

			var tabone = MakeSimpleShellSection("tabone", "content");

			one.Items.Add(tabone);

			shell.Items.Add(one);

			one.CurrentItem.CurrentItem.ContentTemplate = new DataTemplate(() =>
			{
				ShellTestPage pagetoTest = new ShellTestPage();
				pagetoTest.BindingContext = pagetoTest;
				return pagetoTest;
			});

			var page = (ShellTestPage)(one.CurrentItem.CurrentItem as IShellContentController).GetOrCreateContent();
			Assert.Null(page.SomeQueryParameter);
			await shell.GoToAsync(nameof(DotDotNavigationPassesParameters));
			await shell.GoToAsync($"..?{nameof(ShellTestPage.SomeQueryParameter)}=1234");
			Assert.Equal("1234", page.SomeQueryParameter);

		}

		[Fact]
		public async Task NavigationWithQueryStringWhenPageMatchesBindingContext()
		{
			var shell = new Shell();

			var one = new ShellItem { Route = "one" };
			var two = new ShellItem { Route = "two" };

			var tabone = MakeSimpleShellSection("tabone", "content");
			var tabfour = MakeSimpleShellSection("tabfour", "content", null);

			one.Items.Add(tabone);
			two.Items.Add(tabfour);

			shell.Items.Add(one);
			shell.Items.Add(two);

			ShellTestPage pagetoTest = new ShellTestPage();
			await shell.GoToAsync(new ShellNavigationState($"//two/tabfour/content?{nameof(ShellTestPage.SomeQueryParameter)}=1234"));
			two.CurrentItem.CurrentItem.ContentTemplate = new DataTemplate(() =>
			{
				pagetoTest = new ShellTestPage();
				pagetoTest.BindingContext = pagetoTest;
				return pagetoTest;
			});


			var page = (two.CurrentItem.CurrentItem as IShellContentController).GetOrCreateContent();
			Assert.Equal("1234", (page as ShellTestPage).SomeQueryParameter);

		}


		[Fact]
		public async Task NavigationWithQueryStringThenWithoutQueryString()
		{
			var shell = new Shell();

			var one = new ShellItem { Route = "one" };
			var two = new ShellItem { Route = "two" };

			var tabone = MakeSimpleShellSection("tabone", "content");
			var tabfour = MakeSimpleShellSection("tabfour", "content", null);

			one.Items.Add(tabone);
			two.Items.Add(tabfour);

			shell.Items.Add(one);
			shell.Items.Add(two);

			ShellTestPage pagetoTest = new ShellTestPage();
			await shell.GoToAsync(new ShellNavigationState($"//two/tabfour/content?{nameof(ShellTestPage.SomeQueryParameter)}=1234"));
			two.CurrentItem.CurrentItem.ContentTemplate = new DataTemplate(() =>
			{
				pagetoTest = new ShellTestPage();
				pagetoTest.BindingContext = pagetoTest;
				return pagetoTest;
			});


			await shell.GoToAsync(new ShellNavigationState($"//one/tabone/content"));
			await shell.GoToAsync(new ShellNavigationState($"//two/tabfour/content"));

			var page = (two.CurrentItem.CurrentItem as IShellContentController).GetOrCreateContent();
			Assert.Null((page as ShellTestPage).SomeQueryParameter);
		}


		[Fact]
		public async Task NavigationBetweenShellContentsPassesQueryString()
		{
			var shell = new Shell();

			var item = CreateShellItem(shellSectionRoute: "section2");
			var content = CreateShellContent(shellContentRoute: "content");
			item.Items[0].Items.Add(content);

			Routing.RegisterRoute("details", typeof(ShellTestPage));

			shell.Items.Add(item);


			await shell.GoToAsync(new ShellNavigationState($"//section2/details?{nameof(ShellTestPage.SomeQueryParameter)}=1234"));
			await shell.GoToAsync(new ShellNavigationState($"//content?{nameof(ShellTestPage.SomeQueryParameter)}=1234"));
			await shell.GoToAsync(new ShellNavigationState($"//section2/details?{nameof(ShellTestPage.SomeQueryParameter)}=4321"));

			var testPage = shell.CurrentPage as ShellTestPage;
			Assert.Equal("4321", testPage.SomeQueryParameter);
		}

		[Fact]
		public async Task NavigationBetweenFlyoutItemsRetainsQueryString()
		{
			var testPage1 = new ShellTestPage();
			var testPage2 = new ShellTestPage();

			var flyoutItem1 = CreateShellItem<FlyoutItem>(testPage1, shellItemRoute: "flyoutItem1");
			var flyoutItem2 = CreateShellItem<FlyoutItem>(testPage2, shellItemRoute: "flyoutItem2");

			var shell = new TestShell(flyoutItem1, flyoutItem2);
			var complexParameter = new object();

			IShellController shellController = shell;
			await shell.GoToAsync(new ShellNavigationState($"//flyoutItem2?{nameof(ShellTestPage.SomeQueryParameter)}=1234"), false,
				new Dictionary<string, object>()
				{
					{nameof(ShellTestPage.ComplexObject), complexParameter }
				});

			Assert.Equal("1234", testPage2.SomeQueryParameter);
			Assert.Equal(complexParameter, testPage2.ComplexObject);
			await shellController.OnFlyoutItemSelectedAsync(flyoutItem1);
			await shellController.OnFlyoutItemSelectedAsync(flyoutItem2);
			Assert.Equal("1234", testPage2.SomeQueryParameter);
			Assert.Equal(complexParameter, testPage2.ComplexObject);
		}

		[Fact]
		public async Task NavigationBetweenFlyoutItemWithPushedPageRetainsQueryString()
		{
			var testPage1 = new ShellTestPage();
			var testPage2 = new ShellTestPage();

			var flyoutItem1 = CreateShellItem<FlyoutItem>(testPage1, shellItemRoute: "flyoutItem1");
			var flyoutItem2 = CreateShellItem<FlyoutItem>(testPage2, shellItemRoute: "flyoutItem2");
			Routing.RegisterRoute("details", typeof(ShellTestPage));


			var shell = new TestShell(flyoutItem1, flyoutItem2);

			IShellController shellController = shell;
			await shell.GoToAsync(new ShellNavigationState($"//flyoutItem2/details?{nameof(ShellTestPage.SomeQueryParameter)}=1234"));

			await shellController.OnFlyoutItemSelectedAsync(flyoutItem1);
			await shellController.OnFlyoutItemSelectedAsync(flyoutItem2);

			var testPage = shell.CurrentPage as ShellTestPage;
			Assert.Equal("1234", testPage.SomeQueryParameter);
		}

		[Fact]
		public async Task BasicQueryStringTest()
		{
			var shell = new Shell();

			var item = CreateShellItem(shellSectionRoute: "section2");
			Routing.RegisterRoute("details", typeof(ShellTestPage));
			shell.Items.Add(item);
			await shell.GoToAsync(new ShellNavigationState($"details?{nameof(ShellTestPage.SomeQueryParameter)}=1234"));
			var testPage = shell.CurrentPage as ShellTestPage;
			Assert.Equal("1234", testPage.SomeQueryParameter);
		}

		[Fact]
		public async Task NavigationWithQueryStringAndNoDataTemplate()
		{
			var shell = new Shell();

			var one = new ShellItem { Route = "one" };
			var two = new ShellItem { Route = "two" };

			var tabone = MakeSimpleShellSection("tabone", "content");
			var tabfour = MakeSimpleShellSection("tabfour", "content");

			one.Items.Add(tabone);
			two.Items.Add(tabfour);

			shell.Items.Add(one);
			shell.Items.Add(two);

			await shell.GoToAsync(new ShellNavigationState($"//two/tabfour/content?{nameof(ShellTestPage.SomeQueryParameter)}=1234"));
			Assert.Equal("1234", (two.CurrentItem.CurrentItem.Content as ShellTestPage).SomeQueryParameter);
		}


		[Fact]
		public async Task UriDecodesQueryString()
		{
			var shell = new Shell();
			var item = CreateShellItem();
			Routing.RegisterRoute("details", typeof(ShellTestPage));
			shell.Items.Add(item);

			await shell.GoToAsync(new ShellNavigationState($"details?{nameof(ShellTestPage.SomeQueryParameter)}=1 2 3 4 % ^"));
			var testPage = shell.CurrentPage as ShellTestPage;
			Assert.Equal("1 2 3 4 % ^", testPage.SomeQueryParameter);
		}

		[Fact]
		public async Task UriEncodedStringDecodesCorrectly()
		{
			var shell = new Shell();
			var item = CreateShellItem();
			Routing.RegisterRoute("details", typeof(ShellTestPage));
			shell.Items.Add(item);

			string result = "http://www.place.com 1 2 3 4 % ()(";
			string parameter = System.Net.WebUtility.UrlEncode(result);

			await shell.GoToAsync(new ShellNavigationState($"details?{nameof(ShellTestPage.SomeQueryParameter)}={parameter}"));
			var testPage = shell.CurrentPage as ShellTestPage;
			Assert.Equal(result, testPage.SomeQueryParameter);
		}

		[Fact]
		public async Task UrlParameter()
		{
			var shell = new Shell();
			var item = CreateShellItem();
			Routing.RegisterRoute("details", typeof(ShellTestPage));
			shell.Items.Add(item);

			string urlTest = @"https://www.somewebsite.com/id/545/800/600.jpg";
			await shell.GoToAsync(new ShellNavigationState($"details?{nameof(ShellTestPage.SomeQueryParameter)}={urlTest}"));
			var testPage = shell.CurrentPage as ShellTestPage;
			Assert.Equal(urlTest, testPage.SomeQueryParameter);
		}

		[Fact]
		public async Task SetParameterOfTypeThatsNotAString()
		{
			var shell = new Shell();
			var item = CreateShellItem();
			Routing.RegisterRoute("details", typeof(ShellTestPage));
			shell.Items.Add(item);
			await shell.GoToAsync(new ShellNavigationState($"details?{nameof(ShellTestPage.DoubleQueryParameter)}=1234"));
			var testPage = shell.CurrentPage as ShellTestPage;
			Assert.Equal(1234d, testPage.DoubleQueryParameter);
		}

		[Fact]
		public async Task NavigatingBackDoesntClearParametersFromPreviousPage()
		{
			var shell = new TestShell(CreateShellItem());

			Routing.RegisterRoute("details", typeof(ShellTestPage));

			await shell.GoToAsync($"details?{nameof(ShellTestPage.SomeQueryParameter)}=1");
			await shell.GoToAsync("details");
			await shell.GoToAsync("..");
			var testPage = shell.CurrentPage as ShellTestPage;
			Assert.Equal("1", testPage.SomeQueryParameter);

		}

		[Fact]
		public async Task NavigatingBackAbsolutelyClearsParametersFromPreviousPage()
		{
			var shell = new TestShell(CreateShellItem(shellItemRoute: "item"));

			Routing.RegisterRoute("details", typeof(ShellTestPage));

			await shell.GoToAsync($"details?{nameof(ShellTestPage.SomeQueryParameter)}=1");
			await shell.GoToAsync("details");
			await shell.GoToAsync("//item/details");
			var testPage = shell.CurrentPage as ShellTestPage;
			Assert.Null(testPage.SomeQueryParameter);

		}

		[Fact]
		public async Task NavigatingBackToShellContentRetainsQueryParameter()
		{
			var shell = new Shell();
			ShellTestPage pagetoTest = new ShellTestPage();
			pagetoTest.BindingContext = pagetoTest;
			var one = CreateShellItem(pagetoTest, shellContentRoute: "content");
			shell.Items.Add(one);
			ShellTestPage page = (ShellTestPage)shell.CurrentPage;
			await shell.GoToAsync($"//content?{nameof(ShellTestPage.SomeQueryParameter)}=1234");
			await shell.Navigation.PushAsync(new ContentPage());
			await shell.Navigation.PopAsync();
			Assert.Equal("1234", page.SomeQueryParameter);
		}

		[Fact]
		public async Task NavigatingBackToShellContentAbsolutelyClearsQueryParameter()
		{
			var shell = new Shell();
			ShellTestPage pagetoTest = new ShellTestPage();
			pagetoTest.BindingContext = pagetoTest;
			var one = CreateShellItem(pagetoTest, shellContentRoute: "content");
			shell.Items.Add(one);
			ShellTestPage page = (ShellTestPage)shell.CurrentPage;
			await shell.GoToAsync($"//content?{nameof(ShellTestPage.SomeQueryParameter)}=1234");
			await shell.Navigation.PushAsync(new ContentPage());
			await shell.GoToAsync($"//content");
			Assert.Null(page.SomeQueryParameter);
		}

		[Fact]
		public async Task BasicShellParameterTest()
		{
			var shell = new Shell();

			var item = CreateShellItem(shellSectionRoute: "section2");
			Routing.RegisterRoute("details", typeof(ShellTestPage));
			shell.Items.Add(item);
			var obj = new object();
			var parameter = new ShellRouteParameters
			{
				{"DoubleQueryParameter", 2d },
				{ "ComplexObject", obj}
			};

			await shell.GoToAsync(new ShellNavigationState($"details?{nameof(ShellTestPage.SomeQueryParameter)}=1234"), parameter);
			var testPage = shell.CurrentPage as ShellTestPage;
			Assert.Equal("1234", testPage.SomeQueryParameter);
			Assert.Equal(2d, testPage.DoubleQueryParameter);
			Assert.Equal(obj, testPage.ComplexObject);
		}

		[Fact]
		public async Task ValidateReadOnlyDictionary()
		{
			var obj = new object();
			var parameter = new ShellNavigationQueryParameters
			{
				{"DoubleQueryParameter", 2d },
				{ "ComplexObject", obj}
			}.SetToReadOnly();

			Assert.Throws<InvalidOperationException>(() => parameter.Add("key", "value"));
			Assert.Throws<InvalidOperationException>(() => parameter.Add(new KeyValuePair<string, object>("key", "value")));
			Assert.Throws<InvalidOperationException>(() => parameter.Remove(parameter.First()));
			Assert.Throws<InvalidOperationException>(() => parameter.Remove("DoubleQueryParameter"));
			Assert.Throws<InvalidOperationException>(() => parameter["key"] = "value");
			Assert.Throws<InvalidOperationException>(() => parameter.Clear());
		}

		[Fact]
		public async Task ShellNavigationQueryParametersPassedInAsReadOnly()
		{
			var shell = new Shell();
			var item = CreateShellItem(shellSectionRoute: "section2");
			Routing.RegisterRoute("details", typeof(ShellTestPage));
			shell.Items.Add(item);
			var obj = new object();
			var parameter = new ShellNavigationQueryParameters
			{
				{"DoubleQueryParameter", 2d },
				{ "ComplexObject", obj}
			};

			await shell.GoToAsync(new ShellNavigationState($"details"), parameter);
			var testPage = shell.CurrentPage as ShellTestPage;
			Assert.True(testPage.AppliedQueryAttributes[0].IsReadOnly);
			Assert.False(parameter.IsReadOnly);
			Assert.Single(testPage.AppliedQueryAttributes);
		}

		[Fact]
		public async Task ExtraParametersDontGetRetained()
		{
			var shell = new Shell();
			var item = CreateShellItem(shellSectionRoute: "section2");
			Routing.RegisterRoute("details", typeof(ShellTestPage));
			shell.Items.Add(item);
			var obj = new object();
			var parameter = new ShellNavigationQueryParameters
			{
				{"DoubleQueryParameter", 2d },
				{"ComplexObject", obj}
			};

			await shell.GoToAsync(new ShellNavigationState($"details?{nameof(ShellTestPage.SomeQueryParameter)}=1234"), parameter);
			var testPage = shell.CurrentPage as ShellTestPage;

			await shell.Navigation.PushAsync(new ContentPage());

			testPage.SomeQueryParameter = String.Empty;
			testPage.DoubleQueryParameter = -1d;
			testPage.ComplexObject = null;

			await shell.GoToAsync("..");

			Assert.Equal("1234", testPage.SomeQueryParameter);
			Assert.Equal(-1d, testPage.DoubleQueryParameter);
			Assert.Null(testPage.ComplexObject);

			// ensure that AppliedQueryAttributes is called with correct parameters each time
			Assert.Equal(2, testPage.AppliedQueryAttributes.Count);
			Assert.Equal(3, testPage.AppliedQueryAttributes[0].Count);
			Assert.Single(testPage.AppliedQueryAttributes[1]);
			Assert.Equal($"{nameof(ShellTestPage.SomeQueryParameter)}", testPage.AppliedQueryAttributes[1].Keys.First());
		}

		[Fact]
		public async Task ExtraParametersArentReAppliedWhenNavigatingBackToShellContent()
		{
			var shell = new Shell();
			var item = CreateShellItem(shellContentRoute: "start");
			var withParams = CreateShellItem(page: new ShellTestPage(), shellContentRoute: "withParams", templated: true);
			shell.Items.Add(item);
			shell.Items.Add(withParams);
			var obj = new object();
			var parameter = new ShellRouteParameters
			{
				{ "ComplexObject", obj},
				{ nameof(ShellTestPage.SomeQueryParameter), "1234"}
			};

			await shell.GoToAsync(new ShellNavigationState($"//start"));
			await shell.GoToAsync(new ShellNavigationState($"//withParams"), parameter);

			var testPage = (shell.CurrentItem.CurrentItem.CurrentItem as IShellContentController).GetOrCreateContent() as ShellTestPage;

			// Validate parameter was set during first navigation
			Assert.Equal(obj, testPage.ComplexObject);

			// Clear parameters
			testPage.ComplexObject = null;
			testPage.SomeQueryParameter = null;

			// Navigate away and back to page with params
			await shell.GoToAsync(new ShellNavigationState($"//start"));
			shell.CurrentItem = withParams;
			await Task.Yield();

			var testPage2 = shell.CurrentPage as ShellTestPage;
			Assert.Null(testPage2.SomeQueryParameter);
			Assert.Null(testPage2.ComplexObject);
			Assert.Equal(testPage2, testPage);
		}

		[Fact]
		public async Task SingleUseQueryParametersReplaceQueryStringParams()
		{
			var shell = new Shell();
			var item = CreateShellItem(shellSectionRoute: "section2");
			Routing.RegisterRoute("details", typeof(ShellTestPage));
			shell.Items.Add(item);

			var parameter = new ShellNavigationQueryParameters()
			{
				{nameof(ShellTestPage.SomeQueryParameter), "4321" }
			};

			await shell.GoToAsync(new ShellNavigationState($"details?{nameof(ShellTestPage.SomeQueryParameter)}=1234"), parameter);
			var testPage = shell.CurrentPage as ShellTestPage;

			// Parameters passed in will win
			Assert.Equal("4321", testPage.SomeQueryParameter);
			await shell.Navigation.PushAsync(new ContentPage());
			testPage.SomeQueryParameter = "TheseDontGetSetAgain";
			await shell.GoToAsync("..");

			Assert.Equal("TheseDontGetSetAgain", testPage.SomeQueryParameter);
		}

		[Fact]
		public async Task DotDotNavigationPassesShellParameters()
		{
			Routing.RegisterRoute(nameof(DotDotNavigationPassesParameters), typeof(ContentPage));
			var shell = new Shell();
			var one = new ShellItem { Route = "one" };

			var tabone = MakeSimpleShellSection("tabone", "content");

			one.Items.Add(tabone);

			shell.Items.Add(one);

			one.CurrentItem.CurrentItem.ContentTemplate = new DataTemplate(() =>
			{
				ShellTestPage pagetoTest = new ShellTestPage();
				pagetoTest.BindingContext = pagetoTest;
				return pagetoTest;
			});

			var obj = new object();
			var parameter = new ShellRouteParameters
			{
				{"DoubleQueryParameter", 2d },
				{ "ComplexObject", obj}
			};

			var page = (ShellTestPage)(one.CurrentItem.CurrentItem as IShellContentController).GetOrCreateContent();
			Assert.Null(page.SomeQueryParameter);
			await shell.GoToAsync(nameof(DotDotNavigationPassesParameters));
			await shell.GoToAsync($"..?{nameof(ShellTestPage.SomeQueryParameter)}=1234", parameter);
			Assert.Equal("1234", page.SomeQueryParameter);
			Assert.Equal(2d, page.DoubleQueryParameter);
			Assert.Equal(obj, page.ComplexObject);
		}

		[Fact]
		public async Task PassesUrlInShellParameter()
		{
			var shell = new Shell();
			var item = CreateShellItem();
			Routing.RegisterRoute("details", typeof(ShellTestPage));
			shell.Items.Add(item);
			string urlTest = @"https://www.somewebsite.com/id/545/800/600.jpg";

			var parameter = new ShellRouteParameters
			{
				{ nameof(ShellTestPage.SomeQueryParameter) ,urlTest }
			};

			await shell.GoToAsync(new ShellNavigationState($"details"), parameter);
			var testPage = shell.CurrentPage as ShellTestPage;
			Assert.Equal(urlTest, testPage.SomeQueryParameter);
		}

		[Fact]
		public void InitialNavigationDoesntSetQueryAttributesProperty()
		{
			var content = CreateShellContent();
			_ = new TestShell(content);
			Assert.False(content.IsSet(ShellContent.QueryAttributesProperty));
		}

		// Tests for Issue #13537 - TabBar navigation should invoke ApplyQueryAttributes
		// These tests verify that QueryAttributesProperty is set on ShellContent when switching tabs,
		// which triggers ApplyQueryAttributes on the page/viewmodel implementing IQueryAttributable.

		[Fact]
		public async Task TabBarNavigationSetsQueryAttributesProperty()
		{
			// Arrange: Create a TabBar with two tabs
			var testPage1 = new ShellTestPage();
			var testPage2 = new ShellTestPage();

			var content1 = new ShellContent { Content = testPage1, Route = "content1" };
			var content2 = new ShellContent { Content = testPage2, Route = "content2" };

			var tab1 = new Tab { Title = "Tab1", Route = "tab1" };
			tab1.Items.Add(content1);

			var tab2 = new Tab { Title = "Tab2", Route = "tab2" };
			tab2.Items.Add(content2);

			var tabBar = new TabBar();
			tabBar.Items.Add(tab1);
			tabBar.Items.Add(tab2);

			var shell = new TestShell();
			shell.Items.Add(tabBar);

			// Verify initial state - QueryAttributesProperty not set on tab2's content
			Assert.False(content2.IsSet(ShellContent.QueryAttributesProperty),
				"QueryAttributesProperty should not be set initially");

			// Act: Switch to the second tab
			tabBar.CurrentItem = tab2;
			await Task.Yield();

			// Assert: QueryAttributesProperty should now be set on tab2's content
			// This is what triggers ApplyQueryAttributes on the page
			Assert.True(content2.IsSet(ShellContent.QueryAttributesProperty),
				"QueryAttributesProperty should be set when switching tabs (Issue #13537)");
		}

		[Fact]
		public async Task TabBarNavigationWithGoToAsyncSetsQueryAttributesProperty()
		{
			// Arrange: Create a TabBar with two tabs
			var testPage1 = new ShellTestPage();
			var testPage2 = new ShellTestPage();

			var content1 = new ShellContent { Content = testPage1, Route = "content1" };
			var content2 = new ShellContent { Content = testPage2, Route = "content2" };

			var tab1 = new Tab { Title = "Tab1", Route = "tab1" };
			tab1.Items.Add(content1);

			var tab2 = new Tab { Title = "Tab2", Route = "tab2" };
			tab2.Items.Add(content2);

			var tabBar = new TabBar();
			tabBar.Items.Add(tab1);
			tabBar.Items.Add(tab2);

			var shell = new TestShell();
			shell.Items.Add(tabBar);

			// Act: Navigate to tab2 using GoToAsync without parameters
			await shell.GoToAsync("///tab2/content2");

			// Assert: QueryAttributesProperty should be set
			Assert.True(content2.IsSet(ShellContent.QueryAttributesProperty),
				"QueryAttributesProperty should be set when navigating via GoToAsync (Issue #13537)");
		}

		// Tests for Issue #28453 - ShellContent routes should call ApplyQueryAttributes
		[Fact]
		public async Task FlyoutItemNavigationSetsQueryAttributesProperty()
		{
			// Arrange: Create Shell with two FlyoutItems
			var testPage1 = new ShellTestPage();
			var testPage2 = new ShellTestPage();

			var flyoutItem1 = CreateShellItem<FlyoutItem>(testPage1, shellItemRoute: "flyout1");
			var flyoutItem2 = CreateShellItem<FlyoutItem>(testPage2, shellItemRoute: "flyout2");

			var shell = new TestShell(flyoutItem1, flyoutItem2);

			// Get the ShellContent for flyoutItem2
			var content2 = flyoutItem2.CurrentItem.CurrentItem;

			// Verify initial state
			Assert.False(content2.IsSet(ShellContent.QueryAttributesProperty),
				"QueryAttributesProperty should not be set initially");

			// Act: Navigate to the second flyout item
			IShellController shellController = shell;
			await shellController.OnFlyoutItemSelectedAsync(flyoutItem2);

			// Assert: QueryAttributesProperty should now be set
			Assert.True(content2.IsSet(ShellContent.QueryAttributesProperty),
				"QueryAttributesProperty should be set when switching FlyoutItems (Issue #28453)");
		}

		[Fact]
		public async Task NavigatingBackToTabSetsQueryAttributesProperty()
		{
			// Arrange: Create a TabBar with two tabs
			var testPage1 = new ShellTestPage();
			var testPage2 = new ShellTestPage();

			var content1 = new ShellContent { Content = testPage1, Route = "content1" };
			var content2 = new ShellContent { Content = testPage2, Route = "content2" };

			var tab1 = new Tab { Title = "Tab1", Route = "tab1" };
			tab1.Items.Add(content1);

			var tab2 = new Tab { Title = "Tab2", Route = "tab2" };
			tab2.Items.Add(content2);

			var tabBar = new TabBar();
			tabBar.Items.Add(tab1);
			tabBar.Items.Add(tab2);

			var shell = new TestShell();
			shell.Items.Add(tabBar);

			// Act: Navigate tab1 -> tab2 -> tab1
			tabBar.CurrentItem = tab2;
			await Task.Yield();

			Assert.True(content2.IsSet(ShellContent.QueryAttributesProperty),
				"QueryAttributesProperty should be set when switching to tab2");

			tabBar.CurrentItem = tab1;
			await Task.Yield();

			// Assert: QueryAttributesProperty should be set on tab1 when navigating back
			Assert.True(content1.IsSet(ShellContent.QueryAttributesProperty),
				"QueryAttributesProperty should be set when switching back to tab1");
		}

		[Fact]
		public async Task PopNavigationTriggersApplyQueryAttributes()
		{
			// Arrange
			var shell = new TestShell(CreateShellItem());
			Routing.RegisterRoute("details", typeof(ShellTestPage));

			// Navigate to details page with parameter
			await shell.GoToAsync($"details?{nameof(ShellTestPage.SomeQueryParameter)}=1234");
			var detailsPage = shell.CurrentPage as ShellTestPage;
			Assert.Equal("1234", detailsPage.SomeQueryParameter);

			// Navigate to another page
			await shell.GoToAsync("details");
			var secondPage = shell.CurrentPage as ShellTestPage;

			// Act: Pop back
			await shell.GoToAsync("..");

			// Assert: ApplyQueryAttributes should have been called on the first details page
			// to restore its parameters
			Assert.True(detailsPage.AppliedQueryAttributes.Count >= 2,
				"ApplyQueryAttributes should be triggered when popping back to a page");
			Assert.Equal("1234", detailsPage.SomeQueryParameter);
		}

		[Fact]
		public async Task ShellSectionChangedSetsQueryAttributesProperty()
		{
			// Arrange: Create Shell with multiple sections in a single ShellItem
			var testPage1 = new ShellTestPage();
			var testPage2 = new ShellTestPage();

			var content1 = new ShellContent { Content = testPage1, Route = "content1" };
			var content2 = new ShellContent { Content = testPage2, Route = "content2" };

			var section1 = new ShellSection { Route = "section1" };
			section1.Items.Add(content1);

			var section2 = new ShellSection { Route = "section2" };
			section2.Items.Add(content2);

			var shellItem = new ShellItem { Route = "item" };
			shellItem.Items.Add(section1);
			shellItem.Items.Add(section2);

			var shell = new TestShell();
			shell.Items.Add(shellItem);

			// Verify initial state
			Assert.False(content2.IsSet(ShellContent.QueryAttributesProperty),
				"QueryAttributesProperty should not be set initially");

			// Act: Change the current section
			shellItem.CurrentItem = section2;
			await Task.Yield();

			// Assert: QueryAttributesProperty should be set
			Assert.True(content2.IsSet(ShellContent.QueryAttributesProperty),
				"QueryAttributesProperty should be set when changing ShellSection");
		}

		[Fact]
		public async Task IntermediatePageReceivesPrefixedQueryParamsViaIQueryAttributable()
		{
			var shell = new TestShell();
			var item = CreateShellItem(shellSectionRoute: "section", shellContentRoute: "content");
			shell.Items.Add(item);

			var intermediatePage = new ShellTestPage();
			shell.RegisterPage("product", intermediatePage);
			Routing.RegisterRoute("review", typeof(ShellTestPage));

			await shell.GoToAsync("product/review?product.sku=seed-tomato&stars=5");

			// Intermediate page should have received the prefixed param "sku"
			Assert.Single(intermediatePage.AppliedQueryAttributes);
			Assert.True(intermediatePage.AppliedQueryAttributes[0].ContainsKey("sku"));
			Assert.Equal("seed-tomato", intermediatePage.AppliedQueryAttributes[0]["sku"]);

			// Last page should have received "stars"
			var lastPage = shell.CurrentPage as ShellTestPage;
			Assert.NotNull(lastPage);
			Assert.NotEqual(intermediatePage, lastPage);
			Assert.Single(lastPage.AppliedQueryAttributes);
			Assert.True(lastPage.AppliedQueryAttributes[0].ContainsKey("stars"));
			Assert.Equal("5", lastPage.AppliedQueryAttributes[0]["stars"]);
		}

		[Fact]
		public async Task IntermediatePagePreservesLegacyShellNavigationQueryParametersPayload()
		{
			var shell = new TestShell();
			var item = CreateShellItem(shellSectionRoute: "section", shellContentRoute: "content");
			shell.Items.Add(item);

			var intermediatePage = new ShellTestPage();
			shell.RegisterPage("product", intermediatePage);
			Routing.RegisterRoute("review", typeof(ShellTestPage));
			var parameters = new ShellNavigationQueryParameters
			{
				["product.id"] = 42,
				["stars"] = 5,
			};

			await shell.GoToAsync(new ShellNavigationState("product/review"), parameters);

			var query = Assert.IsType<ShellNavigationQueryParameters>(
				Assert.Single(intermediatePage.AppliedQueryAttributes));
			Assert.True(query.IsReadOnly);
			Assert.Equal(42, query["product.id"]);
			Assert.Equal(42, query["id"]);
			Assert.Equal(5, query["stars"]);
		}

		[Fact]
		public async Task IntermediatePageReceivesQueryPropertyAttributes()
		{
			var shell = new TestShell();
			var item = CreateShellItem(shellSectionRoute: "section", shellContentRoute: "content");
			shell.Items.Add(item);

			var intermediatePage = new ShellTestPage();
			shell.RegisterPage("product", intermediatePage);
			Routing.RegisterRoute("review", typeof(ShellTestPage));

			await shell.GoToAsync($"product/review?product.{nameof(ShellTestPage.SomeQueryParameter)}=hello");

			Assert.Equal("hello", intermediatePage.SomeQueryParameter);
		}

		[Fact]
		public async Task LastPageStillReceivesUnprefixedParamsWithIntermediatePages()
		{
			var shell = new TestShell();
			var item = CreateShellItem(shellSectionRoute: "section", shellContentRoute: "content");
			shell.Items.Add(item);

			Routing.RegisterRoute("product", typeof(ShellTestPage));
			Routing.RegisterRoute("review", typeof(ShellTestPage));

			await shell.GoToAsync($"product/review?{nameof(ShellTestPage.SomeQueryParameter)}=world&stars=5");

			// Last page (review) should get the unprefixed params
			var lastPage = shell.CurrentPage as ShellTestPage;
			Assert.NotNull(lastPage);
			Assert.True(lastPage.AppliedQueryAttributes[0].ContainsKey(nameof(ShellTestPage.SomeQueryParameter)));
			Assert.Equal("world", lastPage.AppliedQueryAttributes[0][nameof(ShellTestPage.SomeQueryParameter)]);
			Assert.True(lastPage.AppliedQueryAttributes[0].ContainsKey("stars"));
		}

		[Fact]
		public async Task MultipleIntermediatePagesEachReceiveOwnPrefixedParams()
		{
			var shell = new TestShell();
			var item = CreateShellItem(shellSectionRoute: "section", shellContentRoute: "content");
			shell.Items.Add(item);

			var categoryPage = new ShellTestPage();
			var productPage = new ShellTestPage();
			shell.RegisterPage("category", categoryPage);
			shell.RegisterPage("product", productPage);
			Routing.RegisterRoute("review", typeof(ShellTestPage));

			await shell.GoToAsync("category/product/review?category.name=seeds&product.sku=tomato&stars=5");

			// First intermediate page gets category-prefixed params
			Assert.Single(categoryPage.AppliedQueryAttributes);
			Assert.True(categoryPage.AppliedQueryAttributes[0].ContainsKey("name"));
			Assert.Equal("seeds", categoryPage.AppliedQueryAttributes[0]["name"]);

			// Second intermediate page gets product-prefixed params
			Assert.Single(productPage.AppliedQueryAttributes);
			Assert.True(productPage.AppliedQueryAttributes[0].ContainsKey("sku"));
			Assert.Equal("tomato", productPage.AppliedQueryAttributes[0]["sku"]);

			// Last page gets unprefixed params
			var lastPage = shell.CurrentPage as ShellTestPage;
			Assert.NotNull(lastPage);
			Assert.True(lastPage.AppliedQueryAttributes[0].ContainsKey("stars"));
			Assert.Equal("5", lastPage.AppliedQueryAttributes[0]["stars"]);
		}

		[Fact]
		public async Task OverlappingParamNamesDeliverCorrectValueToEachPage()
		{
			var shell = new TestShell();
			var item = CreateShellItem(shellSectionRoute: "section", shellContentRoute: "content");
			shell.Items.Add(item);

			var intermediatePage = new ShellTestPage();
			shell.RegisterPage("product", intermediatePage);
			Routing.RegisterRoute("review", typeof(ShellTestPage));

			// Both pages have "name" as key, but intermediate gets it via prefix
			await shell.GoToAsync("product/review?product.name=IntermediateValue&name=DetailValue");

			// Intermediate page should get "name=IntermediateValue"
			Assert.Single(intermediatePage.AppliedQueryAttributes);
			Assert.True(intermediatePage.AppliedQueryAttributes[0].ContainsKey("name"));
			Assert.Equal("IntermediateValue", intermediatePage.AppliedQueryAttributes[0]["name"]);

			// Last page should get "name=DetailValue", NOT "IntermediateValue"
			var lastPage = shell.CurrentPage as ShellTestPage;
			Assert.NotNull(lastPage);
			Assert.NotEqual(intermediatePage, lastPage);
			Assert.True(lastPage.AppliedQueryAttributes[0].ContainsKey("name"));
			Assert.Equal("DetailValue", lastPage.AppliedQueryAttributes[0]["name"]);
		}

		[Fact]
		public async Task IntermediatePageDoesNotReceiveUnprefixedParams()
		{
			var shell = new TestShell();
			var item = CreateShellItem(shellSectionRoute: "section", shellContentRoute: "content");
			shell.Items.Add(item);

			var intermediatePage = new ShellTestPage();
			shell.RegisterPage("product", intermediatePage);
			Routing.RegisterRoute("review", typeof(ShellTestPage));

			// "stars" is unprefixed — should only go to the last page
			// "product.sku" is prefixed — should only go to intermediate
			await shell.GoToAsync("product/review?product.sku=seed-tomato&stars=5&name=Alice");

			// Intermediate page should only get "sku" (from "product.sku")
			Assert.Single(intermediatePage.AppliedQueryAttributes);
			Assert.True(intermediatePage.AppliedQueryAttributes[0].ContainsKey("sku"));
			Assert.Equal("seed-tomato", intermediatePage.AppliedQueryAttributes[0]["sku"]);
			// Should NOT contain unprefixed params
			Assert.False(intermediatePage.AppliedQueryAttributes[0].ContainsKey("stars"));
			Assert.False(intermediatePage.AppliedQueryAttributes[0].ContainsKey("name"));

			// Last page should get both unprefixed params
			var lastPage = shell.CurrentPage as ShellTestPage;
			Assert.NotNull(lastPage);
			Assert.True(lastPage.AppliedQueryAttributes[0].ContainsKey("stars"));
			Assert.True(lastPage.AppliedQueryAttributes[0].ContainsKey("name"));
			Assert.Equal("Alice", lastPage.AppliedQueryAttributes[0]["name"]);
		}

		[Fact]
		public async Task IntermediatePageWithNoPrefixedParamsDoesNotReceiveEmptyQuery()
		{
			var shell = new TestShell();
			var item = CreateShellItem(shellSectionRoute: "section", shellContentRoute: "content");
			shell.Items.Add(item);

			var intermediatePage = new ShellTestPage();
			shell.RegisterPage("product", intermediatePage);
			Routing.RegisterRoute("review", typeof(ShellTestPage));

			// No prefixed params for "product" — only unprefixed params for last page
			await shell.GoToAsync("product/review?name=Alice");

			// Intermediate page should NOT receive ApplyQueryAttributes at all
			Assert.Empty(intermediatePage.AppliedQueryAttributes);

			// Last page should still get the param
			var lastPage = shell.CurrentPage as ShellTestPage;
			Assert.NotNull(lastPage);
			Assert.Single(lastPage.AppliedQueryAttributes);
			Assert.Equal("Alice", lastPage.AppliedQueryAttributes[0]["name"]);
		}

		[Fact]
		public async Task IntermediatePageReceivesParamsOnReNavigation()
		{
			var shell = new TestShell();
			var item = CreateShellItem(shellSectionRoute: "section", shellContentRoute: "content");
			shell.Items.Add(item);

			var intermediatePage = new ShellTestPage();
			shell.RegisterPage("product", intermediatePage);
			Routing.RegisterRoute("review", typeof(ShellTestPage));

			// First navigation: push product + review
			await shell.GoToAsync("product/review?product.sku=tomato&stars=5");
			Assert.Single(intermediatePage.AppliedQueryAttributes);
			Assert.Equal("tomato", intermediatePage.AppliedQueryAttributes[0]["sku"]);

			// Navigate back to root
			await shell.GoToAsync("//section/content");

			// Second navigation with different params
			await shell.GoToAsync("product/review?product.sku=pepper&stars=3");
			Assert.Equal(2, intermediatePage.AppliedQueryAttributes.Count);
			Assert.Equal("pepper", intermediatePage.AppliedQueryAttributes[1]["sku"]);
		}

		// ApplyQueryAttributes should NOT be called on an inactive (non-target) page's ViewModel
		// when navigating back with query params on the second cycle through the same pages.
		[Fact]
		public async Task ApplyQueryAttributesNotCalledOnInactivePageDuringBackNavigation()
		{
			Routing.RegisterRoute("secondPage", typeof(ShellTestPage));
			Routing.RegisterRoute("thirdPage", typeof(ShellTestPage));

			var mainPage = new ShellTestPage();
			mainPage.BindingContext = mainPage;

			var shellContent = new ShellContent
			{
				Route = "mainPage",
				Content = mainPage
			};
			shellContent.SetValue(Shell.PresentationModeProperty, PresentationMode.NotAnimated);

			var shell = new TestShell(shellContent);

			// Cycle 1: main → second → third → back(third→second) → back(second→main)
			await shell.GoToAsync("secondPage?fromMain=1");
			await shell.GoToAsync("thirdPage?fromSecond=2");
			await shell.GoToAsync("..?fromThird=3");  // Third → Second

			int callsAfterCycle1Back = mainPage.AppliedQueryAttributes.Count;

			await shell.GoToAsync("..?backToMain=1");  // Second → Main

			// Cycle 2: navigate the same sequence again
			await shell.GoToAsync("secondPage?fromMain=1");
			await shell.GoToAsync("thirdPage?fromSecond=2");

			int callsBeforeCycle2ThirdBack = mainPage.AppliedQueryAttributes.Count;

			// This is where the bug triggered: main's ApplyQueryAttributes was incorrectly called
			await shell.GoToAsync("..?fromThird=3");  // Third → Second

			int callsAfterCycle2ThirdBack = mainPage.AppliedQueryAttributes.Count;

			// Main's ApplyQueryAttributes should NOT have been called when Third navigated back to Second
			Assert.Equal(callsBeforeCycle2ThirdBack, callsAfterCycle2ThirdBack);
		}
	}
}
