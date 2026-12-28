using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Xunit;
using Xunit.Sdk;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class ResourceDictionaryTests : BaseTestFixture
	{
		[Fact]
		public void AddWithoutListenersDoesNotAllocateChangeNotification()
		{
			var rd = new ResourceDictionary();
			var keys = new string[101];
			for (var i = 0; i < keys.Length; i++)
				keys[i] = "key" + i;
			var value = new object();
			// Grow the inner dictionary first so the measured Add doesn't resize it.
			for (var i = 0; i < keys.Length - 1; i++)
				rd.Add(keys[i], value);

			long before = GC.GetAllocatedBytesForCurrentThread();
			rd.Add(keys[^1], value);
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
		}

		[Fact]
		public void AddAndAddFactoryNotifyAttachedDynamicResources()
		{
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "text");
			label.SetDynamicResource(Label.TextColorProperty, "color");
			var parent = new ContentView { Resources = new ResourceDictionary(), Content = label };

			parent.Resources.Add("text", "added");
			parent.Resources.AddFactory("color", () => Colors.Red);

			Assert.Equal("added", label.Text);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void Add()
		{
			var rd = new ResourceDictionary();
			rd.Add("foo", "bar");
			Assert.Equal("bar", rd["foo"]);
		}

		[Fact]
		public void AddKVP()
		{
			var rd = new ResourceDictionary();
			((ICollection<KeyValuePair<string, object>>)rd).Add(new KeyValuePair<string, object>("foo", "bar"));
			Assert.Equal("bar", rd["foo"]);
		}

		[Fact]
		public void ResourceDictionaryTriggersValueChangedOnAdd()
		{
			var rd = new ResourceDictionary();
			var passed = false;
			((IResourceDictionary)rd).ValuesChanged += (sender, e) =>
			{
				Assert.Single(e.Values);
				var kvp = e.Values.First();
				Assert.Equal("foo", kvp.Key);
				Assert.Equal("FOO", kvp.Value);
				passed = true;
			};
			rd.Add("foo", "FOO");

			if (!passed)
			{
				throw new XunitException("Changing the value in the dictionary did not fire the changed event.");
			}
		}

		[Fact]
		public void ResourceDictionaryTriggersValueChangedOnChange()
		{
			var rd = new ResourceDictionary();
			rd.Add("foo", "FOO");
			var passed = false;
			((IResourceDictionary)rd).ValuesChanged += (sender, e) =>
			{
				Assert.Single(e.Values);
				var kvp = e.Values.First();
				Assert.Equal("foo", kvp.Key);
				Assert.Equal("BAR", kvp.Value);
				passed = true;
			};
			rd["foo"] = "BAR";

			if (!passed)
			{
				throw new XunitException("Changing the value in the dictionary did not fire the changed event.");
			}
		}

		[Fact]
		public void SourceDictionaryForwardsValueChanges()
		{
			var source = new ResourceDictionary
			{
				["foo"] = "FOO",
			};
			var dictionary = new ResourceDictionary();
			dictionary.SetSource(new Uri("Source.xaml", UriKind.Relative), source);

			ResourcesChangedEventArgs changed = null;
			((IResourceDictionary)dictionary).ValuesChanged += (sender, e) => changed = e;

			source["foo"] = "BAR";

			Assert.NotNull(changed);
			Assert.Equal(["foo"], changed.Keys);
			Assert.Equal("BAR", changed.Values.Single().Value);
		}

		[Fact]
		public void ReplacingSourceUnsubscribesFromOldRemovals()
		{
			var first = new ResourceDictionary { { "foo", "FIRST" } };
			var second = new ResourceDictionary { { "foo", "SECOND" } };
			var dictionary = new ResourceDictionary();
			dictionary.SetSource(new Uri("First.xaml", UriKind.Relative), first);
			dictionary.SetSource(new Uri("Second.xaml", UriKind.Relative), second);
			var notifications = 0;
			dictionary.ValuesRemoved += (sender, e) => notifications++;

			first.Remove("foo");
			Assert.Equal(0, notifications);
			second.Remove("foo");
			Assert.Equal(1, notifications);
		}

		[Fact]
		public void ResourceDictionaryCtor()
		{
			var rd = new ResourceDictionary();
			Assert.Empty(rd);
		}

		[Fact]
		public void ElementMergesParentRDWithCurrent()
		{
			var elt = new VisualElement
			{
				Resources = new ResourceDictionary {
					{ "bar","BAR" },
				}
			};

			var parent = new VisualElement
			{
				Resources = new ResourceDictionary {
					{ "foo", "FOO" },
				}
			};

			elt.Parent = parent;

			object value;
			Assert.True(elt.TryGetResource("foo", out value));
			Assert.Equal("FOO", value);
			Assert.True(elt.TryGetResource("bar", out value));
			Assert.Equal("BAR", value);
		}

		[Fact]
		public void CurrentOverridesParentValues()
		{
			var elt = new VisualElement
			{
				Resources = new ResourceDictionary {
					{ "bar","BAZ" },
				}
			};

			var parent = new VisualElement
			{
				Resources = new ResourceDictionary {
					{ "foo", "FOO" },
					{ "bar","BAR" },
				}
			};

			elt.Parent = parent;

			object value;
			Assert.True(elt.TryGetResource("foo", out value));
			Assert.Equal("FOO", value);
			Assert.True(elt.TryGetResource("bar", out value));
			Assert.Equal("BAZ", value);
		}

		[Fact]
		public void AddingToParentTriggersValuesChanged()
		{
			var elt = new VisualElement
			{
				Resources = new ResourceDictionary {
					{ "bar","BAR" },
				}
			};

			var parent = new VisualElement
			{
				Resources = new ResourceDictionary {
					{ "foo", "FOO" },
				}
			};

			elt.Parent = parent;

			var passed = false;

			((IElementDefinition)elt).AddResourcesChangedListener((sender, e) =>
			{
				Assert.Single(e.Values);
				var kvp = e.Values.First();
				Assert.Equal("baz", kvp.Key);
				Assert.Equal("BAZ", kvp.Value);
				passed = true;
			});

			parent.Resources["baz"] = "BAZ";

			if (!passed)
			{
				throw new XunitException("Changing the value in the dictionary did not fire the changed event.");
			}
		}

		[Fact]
		public void AssigningResourcesToElementDoesNotResolveLazyResources()
		{
			var invokeCount = 0;
			var resources = new ResourceDictionary();
			resources.AddFactory("unused-local-lazy-resource", () =>
			{
				invokeCount++;
				return new Label();
			}, shared: true);

			Assert.Equal(0, invokeCount);

			var element = new VisualElement();

			element.Resources = resources;

			Assert.Equal(0, invokeCount);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingResourcesDoesNotResolveUnusedLazyResources(bool sourceDictionary)
		{
			var calls = 0;
			var first = new ResourceDictionary();
			first.AddFactory("first", () => { calls++; return new Label(); }, shared: true);
			var second = new ResourceDictionary();
			second.AddFactory("second", () => { calls++; return new Label(); }, shared: true);
			var element = new VisualElement();

			if (sourceDictionary)
			{
				element.Resources.SetSource(new Uri("First.xaml", UriKind.Relative), first);
				element.Resources.SetSource(new Uri("Second.xaml", UriKind.Relative), second);
			}
			else
			{
				element.Resources = first;
				element.Resources = second;
			}

			Assert.Equal(0, calls);
		}

		[Fact]
		public void ParentSetDoesNotResolveLocalLazyResources()
		{
			var invokeCount = 0;
			var child = new VisualElement();
			child.Resources.AddFactory("unused-local-lazy-resource", () =>
			{
				invokeCount++;
				return new Label();
			}, shared: true);

			Assert.Equal(0, invokeCount);

			var parent = new VisualElement
			{
				Resources = new ResourceDictionary {
					{ "parent-resource", "PARENT" },
				}
			};

			child.Parent = parent;

			Assert.Equal(0, invokeCount);
		}


		[Fact]
		public void ParentSetWithDescendantsDoesNotResolveUnusedLazyResources()
		{
			var calls = 0;
			var parent = new ContentView
			{
				Resources = new ResourceDictionary { { "text", "inherited" } }
			};
			parent.Resources.AddFactory("unused", () =>
			{
				calls++;
				return new object();
			});
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "text");
			label.SetBinding(Label.TextColorProperty, new AppThemeBinding { Light = Colors.Blue, Dark = Colors.Red });
			var child = new ContentView { Background = new SolidColorBrush(Colors.Red), Content = label };
			var template = new DataTemplate(() => new Label());
			((IElementDefinition)template).Parent = child;

			child.Parent = parent;

			Assert.Equal("inherited", label.Text);
			Assert.Equal(0, calls);
		}

		[Fact]
		public void ParentSetFromApplicationPreservesResourceShadowing()
		{
			const string titleStyleKey = "TitleStyle";
			var application = new Application(false)
			{
				Resources = new ResourceDictionary
				{
					{ "inherited", "application" },
					{ "shadowed", "ancestor" },
					{ titleStyleKey, "application override" }
				}
			};
			var child = new ContentView
			{
				Resources = new ResourceDictionary { { "shadowed", "local" } }
			};
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "shadowed");
			label.SetDynamicResource(Label.FontFamilyProperty, titleStyleKey);
			child.Content = label;
			var keys = new List<string>();
			((IElementDefinition)label).AddResourcesChangedListener((_, e) => keys.AddRange(e.Keys));

			child.Parent = application;

			Assert.Contains("inherited", keys);
			Assert.DoesNotContain("shadowed", keys);
			Assert.Equal("local", label.Text);
			Assert.Equal("application override", label.FontFamily);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public void ParentSetRetainedEventArgsPreserveResourceSnapshot(bool readKeysDuringDelivery, bool throughTemplate)
		{
			var parent = new ContentView
			{
				Resources = new ResourceDictionary { { "inherited", "original" }, { "shadowed", "ancestor" } }
			};
			var child = new ContentView
			{
				Resources = new ResourceDictionary { { "shadowed", "local" } }
			};
			var grandchild = new Label();
			child.Content = grandchild;
			IElementDefinition receiver = grandchild;
			if (throughTemplate)
			{
				receiver = new DataTemplate(() => new Label());
				receiver.Parent = grandchild;
			}
			ResourcesChangedEventArgs retained = null;
			Action<object, ResourcesChangedEventArgs> listener = (_, e) =>
			{
				retained ??= e;
				if (readKeysDuringDelivery)
					Assert.Equal(new[] { "inherited" }, retained.Keys);
			};
			receiver.AddResourcesChangedListener(listener);

			child.Parent = parent;
			Assert.NotNull(retained);

			receiver.RemoveResourcesChangedListener(listener);
			parent.Resources["inherited"] = "changed";
			parent.Resources.Add("later", "added");
			child.Resources.Remove("shadowed");

			Assert.Equal(new[] { "inherited" }, retained.Keys);
			Assert.Equal("original", retained.ResolveValue("inherited"));
			Assert.Equal(new KeyValuePair<string, object>("inherited", "original"), Assert.Single(retained.Values));
		}

		[Fact]
		public void ParentSetListenersShareSnapshotBeforeCallbacksChangeResources()
		{
			var parent = new ContentView
			{
				Resources = new ResourceDictionary { { "text", "original" } }
			};
			var child = new Label();
			var changed = false;
			ResourcesChangedEventArgs first = null;
			ResourcesChangedEventArgs second = null;
			((IElementDefinition)child).AddResourcesChangedListener((_, e) =>
			{
				if (changed)
					return;
				changed = true;
				first = e;
				parent.Resources["text"] = "changed";
			});
			((IElementDefinition)child).AddResourcesChangedListener((_, e) => second = e);

			child.Parent = parent;

			Assert.True(changed);
			Assert.Same(first, second);
			Assert.Equal("original", second.ResolveValue("text"));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ParentSetTemplateListenerGetsSnapshotBeforeEarlierCallbackChangesResources(bool scopeAware)
		{
			var parent = new ContentView
			{
				Resources = new ResourceDictionary { { "text", "original" } }
			};
			var child = new Label();
			Action<object, ResourcesChangedEventArgs> mutate = (_, _) => parent.Resources["text"] = "changed";
			if (scopeAware)
				child.AddResourceScopeChangedListener(mutate);
			else
				((IElementDefinition)child).AddResourcesChangedListener(mutate);

			IElementDefinition template = new DataTemplate(() => new Label());
			template.Parent = child;
			ResourcesChangedEventArgs retained = null;
			template.AddResourcesChangedListener((_, e) =>
			{
				Assert.Equal("changed", parent.Resources["text"]);
				retained = e;
			});

			child.Parent = parent;

			Assert.NotNull(retained);
			Assert.Equal("original", retained.ResolveValue("text"));
		}

		[Fact]
		public void ResourcesChangedNotRaisedIfKeyExistsInCurrent()
		{
			var elt = new VisualElement
			{
				Resources = new ResourceDictionary {
					{ "bar","BAR" },
				}
			};

			var parent = new VisualElement
			{
				Resources = new ResourceDictionary {
					{ "foo", "FOO" },
				}
			};

			elt.Parent = parent;

			((IElementDefinition)elt).AddResourcesChangedListener((sender, e) => throw new XunitException("Changing the value in the dictionary should not fire the changed event."));
			parent.Resources["bar"] = "BAZ";
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RemovingParentResourceDoesNotNotifyWhenLocallyShadowed(bool merged)
		{
			var local = new ResourceDictionary { { "foo", "LOCAL" } };
			var resources = new ResourceDictionary();
			if (merged)
				resources.MergedDictionaries.Add(local);
			else
				resources = local;

			var child = new VisualElement { Resources = resources };
			var parent = new VisualElement { Resources = new ResourceDictionary { { "foo", "PARENT" } } };
			child.Parent = parent;
			((IElementDefinition)child).AddResourcesChangedListener((sender, e) =>
				throw new XunitException("A shadowed resource removal should not be propagated."), includeRemovals: true);

			Assert.True(parent.Resources.Remove("foo"));
		}

		[Fact]
		public void RemovingParentResourceNotifiesRemovalListeners()
		{
			var child = new VisualElement();
			var parent = new VisualElement { Resources = new ResourceDictionary { { "foo", "PARENT" } } };
			child.Parent = parent;
			var notifications = 0;
			((IElementDefinition)child).AddResourcesChangedListener((sender, e) => notifications++, includeRemovals: true);

			parent.Resources.Remove("foo");
			Assert.Equal(1, notifications);
		}

		[Fact]
		public void ReparentingUnsubscribesFromResourceRemovals()
		{
			var first = new VisualElement { Resources = new ResourceDictionary { { "foo", "FIRST" } } };
			var second = new VisualElement { Resources = new ResourceDictionary { { "foo", "SECOND" } } };
			var child = new VisualElement { Parent = first };
			child.Parent = second;
			var notifications = 0;
			((IElementDefinition)child).AddResourcesChangedListener((sender, e) => notifications++, includeRemovals: true);

			first.Resources.Remove("foo");
			Assert.Equal(0, notifications);
			second.Resources.Remove("foo");
			Assert.Equal(1, notifications);
		}

		[Fact]
		public void TemplateRemovalListenersCanUnsubscribeDuringNotification()
		{
			var template = new DataTemplate(() => new Label());
			var definition = (IElementDefinition)template;
			var parent = new VisualElement { Resources = new ResourceDictionary { { "foo", "BAR" } } };
			definition.Parent = parent;
			Action<object, ResourcesChangedEventArgs> first = null;
			first = (sender, e) => definition.RemoveResourcesChangedListener(first);
			var secondNotifications = 0;
			definition.AddResourcesChangedListener(first, includeRemovals: true);
			definition.AddResourcesChangedListener((sender, e) => secondNotifications++, includeRemovals: true);

			parent.Resources.Remove("foo");

			Assert.Equal(1, secondNotifications);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingResourcesUnsubscribesFromOldRemovals(bool application)
		{
			IResourcesProvider owner = application ? new Application(false) : new VisualElement();
			var old = new ResourceDictionary { { "old", "OLD" } };
			var current = new ResourceDictionary { { "current", "CURRENT" } };
			owner.Resources = old;
			owner.Resources = current;
			var notifications = 0;
			((IElementDefinition)owner).AddResourcesChangedListener((sender, e) => notifications++, includeRemovals: true);

			old.Remove("old");
			Assert.Equal(0, notifications);
			current.Remove("current");
			Assert.Equal(1, notifications);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RecreatingResourcesDuringRemovalSubscribesOnlyOnce(bool application)
		{
			IResourcesProvider owner = application ? new Application(false) : new VisualElement();
			owner.Resources = new ResourceDictionary { { "old", "OLD" } };
			((IElementDefinition)owner).AddResourcesChangedListener((sender, e) =>
			{
				if (e.IsRemoval)
					_ = owner.Resources;
			}, includeRemovals: true);

			owner.Resources = null;
			var notifications = 0;
			((IElementDefinition)owner).AddResourcesChangedListener((sender, e) => notifications++, includeRemovals: true);
			owner.Resources.Add("new", "NEW");
			owner.Resources.Remove("new");

			Assert.Equal(2, notifications);
		}

		[Fact]
		public void SettingParentTriggersValuesChanged()
		{
			var elt = new VisualElement
			{
				Resources = new ResourceDictionary {
					{ "bar","BAR" },
				}
			};

			var parent = new VisualElement
			{
				Resources = new ResourceDictionary {
					{"foo", "FOO"},
					{"baz", "BAZ"},
					{"bar", "NEWBAR"}
				}
			};

			var passed = false;

			((IElementDefinition)elt).AddResourcesChangedListener((sender, e) =>
			{
				Assert.Equal(2, e.Values.Count());
				Assert.Equal("FOO", e.Values.First(kvp => kvp.Key == "foo").Value);
				Assert.Equal("BAZ", e.Values.First(kvp => kvp.Key == "baz").Value);
				passed = true;
			});
			elt.Parent = parent;

			if (!passed)
			{
				throw new XunitException("Changing the value in the dictionary did not fire the changed event.");
			}
		}

		[Fact]
		public void SettingResourcesTriggersResourcesChanged()
		{
			var elt = new VisualElement();

			var parent = new VisualElement
			{
				Resources = new ResourceDictionary {
					{"bar", "BAR"}
				}
			};

			elt.Parent = parent;

			var passed = false;

			((IElementDefinition)elt).AddResourcesChangedListener((sender, e) =>
			{
				Assert.Equal(3, e.Values.Count());
				passed = true;
			});
			elt.Resources = new ResourceDictionary {
				{"foo", "FOO"},
				{"baz", "BAZ"},
				{"bar", "NEWBAR"}
			};

			if (!passed)
			{
				throw new XunitException("Changing the value in the dictionary did not fire the changed event.");
			}
		}

		[Fact]
		public void DontThrowOnReparenting()
		{
			var elt = new View { Resources = new ResourceDictionary() };
			var parent = new StackLayout();

			parent.Children.Add(elt);
			parent.Children.Remove(elt);
		}

		[Fact]
		public void MultiLevelMerge()
		{
			var elt = new VisualElement
			{
				Resources = new ResourceDictionary {
					{ "bar","BAR" },
				}
			};

			var parent = new VisualElement
			{
				Resources = new ResourceDictionary {
					{ "foo", "FOO" },
				},
				Parent = new VisualElement
				{
					Resources = new ResourceDictionary {
						{"baz", "BAZ"}
					}
				}
			};

			var passed = false;

			((IElementDefinition)elt).AddResourcesChangedListener((sender, e) =>
			{
				Assert.Equal(2, e.Values.Count());
				passed = true;
			});

			elt.Parent = parent;

			if (!passed)
			{
				throw new XunitException("Changing the value in the dictionary did not fire the changed event.");
			}
		}

		[Fact]
		public void FilteredMergedResourcesMatchFullSnapshotForOrdinaryResources()
		{
			var previousApplication = Application.Current;
			try
			{
				var app = new MockApplication
				{
					Resources = new ResourceDictionary {
						{ "app-only", "APP" },
						{ "duplicate", "APP-DUPLICATE" },
					}
				};
				var grandparent = new ContentView
				{
					Resources = new ResourceDictionary {
						{ "grandparent-only", "GRANDPARENT" },
						{ "duplicate", "GRANDPARENT-DUPLICATE" },
					},
					Parent = app,
				};
				var parent = new ContentView
				{
					Resources = new ResourceDictionary {
						new ResourceDictionary {
							{ "merged-only", "MERGED" },
							{ "duplicate", "MERGED-DUPLICATE" },
						},
						{ "parent-only", "PARENT" },
						{ "duplicate", "PARENT-DUPLICATE" },
					},
					Parent = grandparent,
				};

				AssertFilteredResourcesMatchFullSnapshot(parent, "merged-only", "parent-only", "grandparent-only", "app-only", "duplicate", "missing");
			}
			finally
			{
				Application.Current = previousApplication;
			}
		}

		[Fact]
		public void PlatformSystemResourcesAreUsedOnlyWithoutALegacyProvider()
		{
			var platform = new PlatformSystemResourcesProvider();
			var legacy = new ResourceDictionary { ["SharedKey"] = "Legacy" };

			Assert.Same(platform.Resources, Application.SelectSystemResources((false, null), () => platform));
			Assert.Same(legacy, Application.SelectSystemResources((true, legacy), () => platform));
			Assert.Null(Application.SelectSystemResources((true, null), () => platform));
		}

		sealed class PlatformSystemResourcesProvider : IPlatformSystemResourcesProvider
		{
			public ResourceDictionary Resources { get; } = new() { ["SharedKey"] = "Platform" };

			public IResourceDictionary GetSystemResources() => Resources;
		}

		[Fact]
		[Obsolete("Temporarily hides the legacy test registration to exercise the platform fallback.")]
		public void PlatformSystemResourcesResolveAndNotifyDynamicResourceConsumers()
		{
			// The assembly-level test provider implements both interfaces. Hide only its
			// legacy lookup for this test, without changing either assembly registration.
			Assert.NotNull(DependencyService.Get<ISystemResourcesProvider>());
			var registrations = Assert.IsAssignableFrom<IDictionary>(typeof(DependencyService)
				.GetField("DependencyImplementations", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null));
			var legacyType = typeof(ISystemResourcesProvider);
			var originalRegistration = registrations[legacyType];
			var previousApplication = Application.Current;
			registrations[legacyType] = null;
			try
			{
				var app = new MockApplication();
				var label = new Label();
				label.SetDynamicResource(VisualElement.StyleProperty, "TitleStyle");
				app.AddWindow(new Window(new ContentPage { Content = label }));

				Assert.Equal(50, label.FontSize);
				var resources = Assert.IsType<ResourceDictionary>(app.SystemResources);
				resources["TitleStyle"] = new Style(typeof(Label))
				{
					Setters = { new Setter { Property = Label.FontSizeProperty, Value = 42d } },
				};
				Assert.Equal(42, label.FontSize);
			}
			finally
			{
				registrations[legacyType] = originalRegistration;
				Application.Current = previousApplication;
			}
		}

		[Fact]
		public void FilteredMergedResourcesMatchFullSnapshotForSystemResources()
		{
			var previousApplication = Application.Current;
			try
			{
				var app = new MockApplication();
				var parent = new ContentView { Parent = app };

				const string bodyStyleKey = "BodyStyle";
				const string titleStyleKey = "TitleStyle";
				var filtered = ((IElementDefinition)parent).GetMergedResourcesForKeys([bodyStyleKey, titleStyleKey]);
				Assert.NotNull(filtered);
				Assert.Contains(filtered, resource => resource.Key == bodyStyleKey);
				Assert.Contains(filtered, resource => resource.Key == titleStyleKey);
				AssertFilteredResourcesMatchFullSnapshot(parent, bodyStyleKey, titleStyleKey);

				var dictionary = Assert.IsType<ResourceDictionary>(app.SystemResources);
				KeyValuePair<string, object>[] changed = [];
				((IElementDefinition)app).AddResourcesChangedListener((_, args) => changed = args.Values.ToArray());
				dictionary["updated-system-resource"] = "value";
				Assert.Contains(new KeyValuePair<string, object>("updated-system-resource", "value"), changed);
			}
			finally
			{
				Application.Current = previousApplication;
			}
		}

		[Fact]
		public void FilteredMergedResourcesMatchFullSnapshotForAppThemeResource()
		{
			var previousApplication = Application.Current;
			try
			{
				var app = new MockApplication();
				var parent = new ContentView
				{
					Resources = new ResourceDictionary {
						{ "before-theme", "BEFORE" },
						{ AppThemeBinding.AppThemeResource, AppTheme.Dark },
						{ "after-theme", "AFTER" },
					},
					Parent = app,
				};

				AssertFilteredResourcesMatchFullSnapshot(parent, "before-theme", AppThemeBinding.AppThemeResource, "after-theme");
			}
			finally
			{
				Application.Current = previousApplication;
			}
		}

		[Fact]
		public void FilteredMergedResourcesMatchFullSnapshotForStyleClassResources()
		{
			var previousApplication = Application.Current;
			try
			{
				var appStyle = new Style(typeof(Button)) { Class = "parity", ApplyToDerivedTypes = true };
				var grandparentStyle = new Style(typeof(Button)) { Class = "parity", ApplyToDerivedTypes = true };
				var parentMergedStyle = new Style(typeof(Button)) { Class = "parity", ApplyToDerivedTypes = true };
				var parentLocalStyle = new Style(typeof(Button)) { Class = "parity", ApplyToDerivedTypes = true };
				var app = new MockApplication
				{
					Resources = new ResourceDictionary { appStyle }
				};
				var grandparent = new ContentView
				{
					Resources = new ResourceDictionary { grandparentStyle },
					Parent = app,
				};
				var parent = new ContentView
				{
					Resources = new ResourceDictionary {
						new ResourceDictionary { parentMergedStyle },
						parentLocalStyle,
					},
					Parent = grandparent,
				};
				var key = Style.StyleClassPrefix + "parity";

				AssertFilteredResourcesMatchFullSnapshot(parent, key);
			}
			finally
			{
				Application.Current = previousApplication;
			}
		}

		[Fact]
		public void FilteredMergedResourcesReturnNullWhenNoRequestedKeysMatch()
		{
			var parent = new ContentView
			{
				Resources = new ResourceDictionary {
					{ "available", "AVAILABLE" },
				}
			};

			Assert.Null(((IElementDefinition)parent).GetMergedResourcesForKeys(new[] { "missing", "" }));
		}

		[Fact]
		public void ShowKeyInExceptionIfNotFound()
		{
			var rd = new ResourceDictionary();
			rd.Add("foo", "bar");
			var ex = Assert.Throws<KeyNotFoundException>(() => { var foo = rd["test_invalid_key"]; });
			Assert.Contains("test_invalid_key", ex.Message, StringComparison.InvariantCulture);
		}

		static void AssertFilteredResourcesMatchFullSnapshot(IElementDefinition element, params string[] keys)
		{
			var requestedKeys = new HashSet<string>(keys.Where(key => !string.IsNullOrEmpty(key)), StringComparer.Ordinal);
			var expected = (element.GetMergedResources() ?? Enumerable.Empty<KeyValuePair<string, object>>())
				.Where(resource => requestedKeys.Contains(resource.Key))
				.ToList();
			var actual = (element.GetMergedResourcesForKeys(keys) ?? Enumerable.Empty<KeyValuePair<string, object>>()).ToList();

			Assert.Equal(expected.Select(resource => resource.Key), actual.Select(resource => resource.Key));
			Assert.Equal(expected.Count, actual.Count);

			for (var i = 0; i < expected.Count; i++)
				AssertResourceValueEqual(expected[i].Value, actual[i].Value);
		}

		static void AssertResourceValueEqual(object expected, object actual)
		{
			if (expected is IList<Style> expectedStyles)
			{
				var actualStyles = Assert.IsAssignableFrom<IList<Style>>(actual);
				Assert.Equal(expectedStyles, actualStyles);
				return;
			}

			Assert.Equal(expected, actual);
		}

		class MyRD : ResourceDictionary
		{
			public MyRD()
			{
				CreationCount = CreationCount + 1;
				Add("foo", "Foo");
				Add("bar", "Bar");
			}

			public static int CreationCount { get; set; }
		}

		[Fact]
		public void ThrowOnDuplicateKey()
		{
			var rd0 = new ResourceDictionary();
			rd0.Add("foo", "Foo");
			try
			{
				rd0.Add("foo", "Bar");
			}
			catch (ArgumentException ae)
			{
				Assert.Equal("A resource with the key 'foo' is already present in the ResourceDictionary.", ae.Message);
			}
			catch (Exception ex)
			{
				throw new XunitException(ex.ToString());
			}
		}

		[Fact]
		public void MergedDictionaryResourcesAreFound()
		{
			var rd0 = new ResourceDictionary();
			rd0.MergedDictionaries.Add(new ResourceDictionary() { { "foo", "bar" } });

			object value;
			Assert.True(rd0.TryGetValue("foo", out value));
			Assert.Equal("bar", value);
		}

		[Fact]
		public void MergedDictionaryResourcesAreFoundLastDictionaryTakesPriority()
		{
			var rd0 = new ResourceDictionary();
			rd0.MergedDictionaries.Add(new ResourceDictionary() { { "foo", "bar" } });
			rd0.MergedDictionaries.Add(new ResourceDictionary() { { "foo", "bar1" } });
			rd0.MergedDictionaries.Add(new ResourceDictionary() { { "foo", "bar2" } });

			object value;
			Assert.True(rd0.TryGetValue("foo", out value));
			Assert.Equal("bar2", value);
		}

		[Fact]
		public void CountDoesNotIncludeMergedDictionaries()
		{
			var rd = new ResourceDictionary {
				{"baz", "Baz"},
				{"qux", "Qux"},
			};
			rd.MergedDictionaries.Add(new ResourceDictionary() { { "foo", "bar" } });

			Assert.Equal(2, rd.Count);
		}

		[Fact]
		public void ClearMergedDictionaries()
		{
			var rd = new ResourceDictionary {
				{"baz", "Baz"},
				{"qux", "Qux"},
			};
			rd.MergedDictionaries.Add(new ResourceDictionary() { { "foo", "bar" } });

			Assert.Equal(2, rd.Count);

			rd.MergedDictionaries.Clear();

			Assert.Empty(rd.MergedDictionaries);
		}

		[Fact]
		public void AddingMergedRDTriggersValueChanged()
		{
			var rd = new ResourceDictionary();
			var label = new Label
			{
				Resources = rd
			};
			label.SetDynamicResource(Label.TextProperty, "foo");
			Assert.Equal(label.Text, Label.TextProperty.DefaultValue);

			rd.MergedDictionaries.Add(new ResourceDictionary { { "foo", "Foo" } });
			Assert.Equal("Foo", label.Text);
		}

		[Fact]
		public void RemovingMergedRDRetainsDynamicResourceValue()
		{
			var rd = new ResourceDictionary
			{
				MergedDictionaries = {
					new ResourceDictionary {
						{ "foo", "Foo" }
					}
				}
			};
			var label = new Label
			{
				Resources = rd,
			};

			label.SetDynamicResource(Label.TextProperty, "foo");
			Assert.Equal("Foo", label.Text);

			rd.MergedDictionaries.Clear();
			Assert.Equal("Foo", label.Text);
		}

		[Theory]
		[InlineData("Remove")]
		[InlineData("Clear")]
		[InlineData("MergedRemove")]
		public void RemovingResourcesDoesNotNotifyValuesChangedObservers(string removal)
		{
			var inner = new ResourceDictionary { { "foo", "value" } };
			var dictionary = inner;
			if (removal == "MergedRemove")
			{
				dictionary = new ResourceDictionary();
				dictionary.MergedDictionaries.Add(inner);
			}

			var notifications = 0;
			((IResourceDictionary)dictionary).ValuesChanged += (sender, e) => notifications++;
			switch (removal)
			{
				case "Remove":
					dictionary.Remove("foo");
					break;
				case "Clear":
					dictionary.Clear();
					break;
				case "MergedRemove":
					dictionary.MergedDictionaries.Remove(inner);
					break;
			}

			Assert.Equal(0, notifications);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RemovingMergedDictionaryUnsubscribesFromItsRemovals(bool clear)
		{
			var inner = new ResourceDictionary { { "foo", "value" } };
			var dictionary = new ResourceDictionary { inner };
			var notifications = 0;
			dictionary.ValuesRemoved += (sender, e) => notifications++;

			if (clear)
				dictionary.MergedDictionaries.Clear();
			else
				dictionary.MergedDictionaries.Remove(inner);
			Assert.Equal(1, notifications);

			inner.Remove("foo");
			Assert.Equal(1, notifications);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RemovingUnusedResourcesDoesNotResolveLazyFactories(bool merged)
		{
			var calls = 0;
			var resources = new ResourceDictionary();
			resources.AddFactory("unused", () =>
			{
				calls++;
				return new Label();
			});
			var dictionary = new ResourceDictionary();
			if (merged)
				dictionary.MergedDictionaries.Add(resources);
			else
				dictionary = resources;

			var button = new Button { Resources = dictionary };
			if (merged)
				dictionary.MergedDictionaries.Clear();
			else
				dictionary.Clear();

			Assert.Equal(0, calls);
		}

		[Fact]
		public void AddingResourceInMergedRDTriggersValueChanged()
		{
			var rd0 = new ResourceDictionary();
			var rd = new ResourceDictionary
			{
				MergedDictionaries = {
					rd0
				}
			};

			var label = new Label
			{
				Resources = rd,
			};
			label.SetDynamicResource(Label.TextProperty, "foo");
			Assert.Equal(label.Text, Label.TextProperty.DefaultValue);

			rd0.Add("foo", "Foo");
			Assert.Equal("Foo", label.Text);
		}

		// Issue #36389: a shared ResourceDictionary instance assigned to multiple VisualElements should
		// not root every element for the dictionary's lifetime via the non-weak ValuesChanged subscription.
		[Fact]
		public void SharedResourceDictionaryDoesNotLeakSubscribingElements()
		{
			const int elementCount = 30;
			var shared = new ResourceDictionary { { "Accent", "Red" } };

			var references = MakeElements(shared);

			for (int i = 0; i < 6; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
			}

			int alive = references.Count(r => r.IsAlive);
			GC.KeepAlive(shared);

			Assert.Equal(0, alive);

			[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
			static List<WeakReference> MakeElements(ResourceDictionary shared)
			{
				var refs = new List<WeakReference>(elementCount);
				for (int i = 0; i < elementCount; i++)
				{
					var view = new ContentView { Resources = shared };
					refs.Add(new WeakReference(view));
				}
				return refs;
			}
		}

		#region Lazy ResourceDictionary (AddFactory) Tests

		[Fact]
		public void AddFactory_SharedTrue_InvokesFactoryOnce()
		{
			var rd = new ResourceDictionary();
			var invokeCount = 0;

			rd.AddFactory("test", () =>
			{
				invokeCount++;
				return "TestValue";
			}, shared: true);

			// First access
			var value1 = rd["test"];
			Assert.Equal("TestValue", value1);
			Assert.Equal(1, invokeCount);

			// Second access - should use cached value
			var value2 = rd["test"];
			Assert.Equal("TestValue", value2);
			Assert.Equal(1, invokeCount); // Still 1, factory not invoked again
		}

		[Fact]
		public void AddFactory_SharedFalse_InvokesFactoryEachTime()
		{
			var rd = new ResourceDictionary();
			var invokeCount = 0;

			rd.AddFactory("test", () =>
			{
				invokeCount++;
				return $"Value{invokeCount}";
			}, shared: false);

			// First access
			var value1 = rd["test"];
			Assert.Equal("Value1", value1);
			Assert.Equal(1, invokeCount);

			// Second access - should invoke factory again
			var value2 = rd["test"];
			Assert.Equal("Value2", value2);
			Assert.Equal(2, invokeCount);

			// Third access
			var value3 = rd["test"];
			Assert.Equal("Value3", value3);
			Assert.Equal(3, invokeCount);
		}

		[Fact]
		public void AddFactory_TryGetValue_ResolvesFactory()
		{
			var rd = new ResourceDictionary();
			rd.AddFactory("test", () => "FactoryValue", shared: true);

			Assert.True(rd.TryGetValue("test", out var value));
			Assert.Equal("FactoryValue", value);
		}

		[Fact]
		public void AddFactory_ContainsKey_ReturnsTrue()
		{
			var rd = new ResourceDictionary();
			rd.AddFactory("test", () => "Value", shared: true);

			Assert.True(rd.ContainsKey("test"));
		}

		[Fact]
		public void AddFactory_DuplicateKey_Throws()
		{
			var rd = new ResourceDictionary();
			rd.AddFactory("test", () => "Value1", shared: true);

			var ex = Assert.Throws<ArgumentException>(() =>
				rd.AddFactory("test", () => "Value2", shared: true));
			Assert.Contains("test", ex.Message, StringComparison.InvariantCulture);
		}

		[Fact]
		public void AddFactory_ImplicitStyle_UsesTargetTypeAsKey()
		{
			var rd = new ResourceDictionary();
			rd.AddFactory(typeof(Label), () => new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } }
			}, shared: true);

			// Should be accessible via type's full name
			Assert.True(rd.TryGetValue(typeof(Label).FullName, out var value));
			Assert.IsType<Style>(value);
			var style = (Style)value;
			Assert.Equal(typeof(Label), style.TargetType);
		}

		[Fact]
		public void AddFactory_Values_ResolvesLazyResources()
		{
			var rd = new ResourceDictionary();
			rd.AddFactory("lazy", () => "LazyValue", shared: true);
			rd.Add("regular", "RegularValue");

			var values = rd.Values.ToList();
			Assert.Contains("LazyValue", values);
			Assert.Contains("RegularValue", values);
		}

		[Fact]
		public void AddFactory_Enumerate_ResolvesLazyResources()
		{
			var rd = new ResourceDictionary();
			rd.AddFactory("lazy", () => "LazyValue", shared: true);
			rd.Add("regular", "RegularValue");

			var dict = rd.ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
			Assert.Equal("LazyValue", dict["lazy"]);
			Assert.Equal("RegularValue", dict["regular"]);
		}

		[Fact]
		public void AddFactory_DoesNotInvokeUntilAccessed()
		{
			var rd = new ResourceDictionary();
			var invoked = false;

			rd.AddFactory("test", () =>
			{
				invoked = true;
				return "Value";
			}, shared: true);

			// Factory should not be invoked yet
			Assert.False(invoked);

			// Now access it
			_ = rd["test"];
			Assert.True(invoked);
		}

		[Fact]
		public void AddFactory_SharedFalse_CreatesNewInstances()
		{
			var rd = new ResourceDictionary();
			rd.AddFactory("shape", () => new BoxView(), shared: false);

			var shape1 = rd["shape"];
			var shape2 = rd["shape"];

			Assert.NotSame(shape1, shape2);
		}

		[Fact]
		public void AddFactory_SharedTrue_ReturnsSameInstance()
		{
			var rd = new ResourceDictionary();
			rd.AddFactory("shape", () => new BoxView(), shared: true);

			var shape1 = rd["shape"];
			var shape2 = rd["shape"];

			Assert.Same(shape1, shape2);
		}

		[Fact]
		public void AddFactory_ValuesChanged_ResolvesLazyResource()
		{
			// AddFactory fires ValuesChanged and when the value is accessed via
			// the resolver function, it returns the resolved value (not the LazyResource wrapper).

			var rd = new ResourceDictionary();
			object eventValue = null;

			((IResourceDictionary)rd).ValuesChanged += (sender, e) =>
			{
				eventValue = e.Values.First().Value;
			};

			rd.AddFactory("myColor", () => Colors.Red, shared: true);

			// The event value should be properly resolved
			Assert.NotNull(eventValue);

			// The value should be the resolved color
			Assert.Equal(Colors.Red, eventValue);

			// The value IS correct when accessed directly
			Assert.Equal(Colors.Red, rd["myColor"]);
		}

		[Fact]
		public void AddFactory_DynamicResource_ResolvesCorrectly()
		{
			// When a DynamicResource binding exists and a lazy resource is added later,
			// the element receives the resolved value (not the LazyResource wrapper).

			var rd = new ResourceDictionary();
			var label = new Label();

			// Set up the page hierarchy so DynamicResource can find resources
			var page = new ContentPage { Content = label };
			page.Resources = rd;

			// Set up DynamicResource binding BEFORE the resource exists
			label.SetDynamicResource(Label.TextColorProperty, "myColor");

			// Add the resource via factory - this fires ValuesChanged
			rd.AddFactory("myColor", () => Colors.Blue, shared: true);

			// The label's TextColor should be set to Colors.Blue
			Assert.Equal(Colors.Blue, label.TextColor);
		}
		#endregion
	}
}