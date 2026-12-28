using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class DynamicResourceTests : BaseTestFixture
	{
		readonly ITestOutputHelper _output;

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		[InlineData(3)]
		[InlineData(4)]
		public void AttachingBrushDoesNotMaterializeResourcesWithoutConsumers(int attachment)
		{
			var app = new MockApplication();
			var calls = 0;
			app.Resources.AddFactory("unused", () => { calls++; return new object(); }, shared: false);
			var owner = CreateBrushOwner(attachment);
			owner.Parent = app;

			AttachBrush(owner, attachment, new SolidColorBrush(Colors.Transparent));

			Assert.Equal(0, calls);
			Assert.Null(app.SystemResourcesIfCreated);
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		[InlineData(3)]
		[InlineData(4)]
		public void AttachingBrushPreservesMergedResourcesAndStyles(int attachment)
		{
			var parent = new ContentView();
			parent.Resources.MergedDictionaries.Add(new ResourceDictionary { { "color", Colors.Red } });
			var owner = CreateBrushOwner(attachment);
			parent.Resources.Add(new Style(owner.GetType())
			{
				Class = "accent",
				Setters = { new Setter { Property = VisualElement.WidthRequestProperty, Value = 101.0 } }
			});
			owner.Resources["color"] = Colors.Blue;
			owner.Resources.Add(new Style(typeof(Button)) { Class = "accent" });
			owner.Resources.Add(new Style(owner.GetType())
			{
				Class = "local",
				Setters = { new Setter { Property = VisualElement.HeightRequestProperty, Value = 202.0 } }
			});
			owner.StyleClass = new[] { "accent", "local" };
			owner.SetDynamicResource(VisualElement.BackgroundColorProperty, "color");
			owner.Parent = parent;
			var brush = new SolidColorBrush(Colors.Transparent);
			brush.SetDynamicResource(SolidColorBrush.ColorProperty, "brush-color");

			AttachBrush(owner, attachment, brush);

			Assert.Equal(Colors.Blue, owner.BackgroundColor);
			Assert.Equal(101.0, owner.WidthRequest);
			Assert.Equal(202.0, owner.HeightRequest);
			parent.Resources["brush-color"] = Colors.Green;
			Assert.Equal(Colors.Green, brush.Color);
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		[InlineData(3)]
		[InlineData(4)]
		public void AttachingBrushRefreshesConsumedFactoryResources(int attachment)
		{
			var parent = new ContentView();
			var color = Colors.Red;
			parent.Resources.AddFactory("color", () => color, shared: false);
			var owner = CreateBrushOwner(attachment);
			owner.SetDynamicResource(VisualElement.BackgroundColorProperty, "color");
			var child = new Label();
			child.SetDynamicResource(Label.TextColorProperty, "color");
			child.Parent = owner;
			owner.Parent = parent;
			var changes = 0;
			var notifications = 0;
			((IElementDefinition)owner).AddResourcesChangedListener((_, _) => notifications++);
			((IElementDefinition)child).AddResourcesChangedListener((_, _) => notifications++);
			child.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(Label.TextColor)) changes++; };
			Assert.Equal(Colors.Red, owner.BackgroundColor);
			Assert.Equal(Colors.Red, child.TextColor);
			color = Colors.Blue;

			AttachBrush(owner, attachment, new SolidColorBrush(Colors.Transparent));

			Assert.Equal(Colors.Blue, owner.BackgroundColor);
			Assert.Equal(Colors.Blue, child.TextColor);
			Assert.Equal(1, changes);
			Assert.Equal(2, notifications);

			parent.Resources["color"] = Colors.Green;
			Assert.Equal(Colors.Green, child.TextColor);
			Assert.Equal(4, notifications);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void BrushAttachmentNotifiesListenerToReapplySelectedVisualState(bool localStyleClass)
		{
			var parent = new ContentView { Resources = { ["color"] = Colors.Red } };
			var owner = new ContentView { Parent = parent };
			if (localStyleClass)
			{
				owner.Resources.Add(new Style(typeof(ContentView))
				{
					Class = "local",
					Setters = { new Setter { Property = VisualElement.OpacityProperty, Value = 0.5 } }
				});
				owner.StyleClass = new[] { "local" };
				Assert.Equal(0.5, owner.Opacity);
			}
			var group = new VisualStateGroup { Name = "CommonStates" };
			group.States.Add(new VisualState { Name = "Normal" });
			group.States.Add(new VisualState
			{
				Name = "Selected",
				Setters = { new Setter { Property = VisualElement.WidthRequestProperty, Value = 100.0 } }
			});
			VisualStateManager.GetVisualStateGroups(owner).Add(group);
			Assert.True(VisualStateManager.GoToState(owner, "Selected"));
			((IElementDefinition)owner).AddResourcesChangedListener((_, _) =>
				VisualStateManager.GoToState(owner, "Selected", force: true));
			var widths = new List<double>();
			owner.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(VisualElement.WidthRequest))
					widths.Add(owner.WidthRequest);
			};

			owner.Background = new SolidColorBrush(Colors.Transparent);

			Assert.Equal(new[] { -1.0, 100.0 }, widths);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void BrushAttachmentCapturesValuesBeforeChildCallbacks(bool alreadyRegistered)
		{
			var firstColor = Colors.Red;
			var secondColor = Colors.Red;
			var parent = new ContentView();
			parent.Resources.AddFactory("first", () => firstColor, shared: false);
			parent.Resources.AddFactory("second", () => secondColor, shared: false);
			var owner = new VerticalStackLayout { Parent = parent };
			var first = new Label();
			var second = new Label();
			first.SetDynamicResource(Label.TextColorProperty, "first");
			if (alreadyRegistered)
				second.SetDynamicResource(Label.TextColorProperty, "second");
			owner.Add(first);
			owner.Add(second);
			var updates = new List<Color>();
			second.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Label.TextColor))
					updates.Add(second.TextColor);
			};
			first.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Label.TextColor) && first.TextColor == Colors.Green)
				{
					secondColor = Colors.Blue;
					if (!alreadyRegistered)
						second.SetDynamicResource(Label.TextColorProperty, "second");
				}
			};
			firstColor = Colors.Green;

			owner.Background = new SolidColorBrush(Colors.Transparent);

			Assert.Equal(Colors.Green, first.TextColor);
			Assert.Equal(Colors.Blue, secondColor);
			Assert.Equal(Colors.Red, second.TextColor);
			if (!alreadyRegistered)
				Assert.Equal(new[] { Colors.Blue, Colors.Red }, updates);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void BrushAttachmentAppliesNewChildRegistrationOnlyForRemainingSnapshotKeys(bool secondKeyFirst)
		{
			var firstColor = Colors.Red;
			var width = 100.0;
			var parent = new ContentView();
			if (secondKeyFirst)
				parent.Resources.AddFactory("second", () => width, shared: false);
			parent.Resources.AddFactory("first", () => firstColor, shared: false);
			if (!secondKeyFirst)
				parent.Resources.AddFactory("second", () => width, shared: false);

			var owner = new VerticalStackLayout { Parent = parent };
			var child = new Label();
			child.SetDynamicResource(Label.TextColorProperty, "first");
			owner.Add(child);
			Assert.Equal(Colors.Red, child.TextColor);

			var updates = new List<double>();
			child.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(VisualElement.WidthRequest))
					updates.Add(child.WidthRequest);
				if (args.PropertyName == nameof(Label.TextColor) && child.TextColor == Colors.Green)
				{
					width = 200.0;
					child.SetDynamicResource(VisualElement.WidthRequestProperty, "second");
				}
			};
			firstColor = Colors.Green;

			owner.Background = new SolidColorBrush(Colors.Transparent);

			Assert.Equal(secondKeyFirst ? new[] { 200.0 } : new[] { 200.0, 100.0 }, updates);
		}

		[Fact]
		public void BrushAttachmentCapturesValuesBeforeOwnerCallbacks()
		{
			var firstColor = Colors.Red;
			var width = 100.0;
			var parent = new ContentView();
			parent.Resources.AddFactory("first", () => firstColor, shared: false);
			parent.Resources.AddFactory("second", () => width, shared: false);
			var owner = new ContentView();
			owner.SetDynamicResource(VisualElement.BackgroundColorProperty, "first");
			owner.Parent = parent;
			var updates = new List<double>();
			owner.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(VisualElement.WidthRequest))
					updates.Add(owner.WidthRequest);
				if (args.PropertyName == nameof(VisualElement.BackgroundColor) && owner.BackgroundColor == Colors.Green)
				{
					width = 200.0;
					owner.SetDynamicResource(VisualElement.WidthRequestProperty, "second");
				}
			};
			firstColor = Colors.Green;

			owner.Background = new SolidColorBrush(Colors.Transparent);

			Assert.Equal(Colors.Green, owner.BackgroundColor);
			Assert.Equal(200.0, width);
			Assert.Equal(new[] { 200.0, 100.0 }, updates);
			Assert.Equal(100.0, owner.WidthRequest);
		}

		[Fact]
		public void BrushAttachmentCapturesValuesReadByLaterListeners()
		{
			var color = Colors.Red;
			var parent = new ContentView();
			parent.Resources.AddFactory("color", () => color, shared: false);
			var owner = new ContentView { Parent = parent };
			object observed = null;
			var lateValues = new List<object>();
			((IElementDefinition)owner).AddResourcesChangedListener((_, _) =>
			{
				if (color == Colors.Red)
				{
					color = Colors.Blue;
					parent.Resources["late"] = Colors.Blue;
				}
			});
			((IElementDefinition)owner).AddResourcesChangedListener((_, args) =>
			{
				observed = args.ResolveValue("color");
				lateValues.Add(args.ResolveValue("late"));
			});

			owner.Background = new SolidColorBrush(Colors.Transparent);

			Assert.Equal(Colors.Blue, color);
			Assert.Equal(Colors.Red, observed);
			Assert.Equal(new object[] { Colors.Blue, null }, lateValues);
		}

		[Fact]
		public void BrushAttachmentSnapshotSurvivesReentrantAndLaterAttachments()
		{
			var color = Colors.Yellow;
			var parent = new ContentView();
			parent.Resources.AddFactory("color", () => color, shared: false);
			var owner = new ContentView { Parent = parent };
			owner.SetDynamicResource(VisualElement.BackgroundColorProperty, "color");
			var other = new ContentView { Parent = parent };
			ResourcesChangedEventArgs captured = null;
			((IElementDefinition)owner).AddResourcesChangedListener((_, args) =>
			{
				captured = args;
				color = Colors.Blue;
				other.Background = new SolidColorBrush(Colors.Transparent);
			});
			var otherColors = new List<object>();
			((IElementDefinition)other).AddResourcesChangedListener((_, args) =>
				otherColors.Add(args.ResolveValue("color")));

			color = Colors.Red;
			owner.Background = new SolidColorBrush(Colors.Transparent);
			color = Colors.Green;
			other.Background = new SolidColorBrush(Colors.Green);

			Assert.Equal(new object[] { Colors.Blue, Colors.Green }, otherColors);
			Assert.Equal(Colors.Red, owner.BackgroundColor);
			Assert.Equal("color", Assert.Single(captured.Keys));
			Assert.Equal(Colors.Red, captured.ResolveValue("color"));
		}

		[Fact]
		public void BrushAttachmentDoesNotSendAnEmptyOrdinaryNotificationToDescendants()
		{
			var parent = new ContentView();
			parent.Resources.Add(new Style(typeof(ContentView)) { Class = "accent" });
			var owner = new VerticalStackLayout { Parent = parent };
			var child = new ContentView();
			child.Resources.Add(new Style(typeof(ContentView)) { Class = "accent" });
			child.StyleClass = new[] { "accent" };
			owner.Add(child);
			var group = new VisualStateGroup { Name = "CommonStates" };
			group.States.Add(new VisualState { Name = "Normal" });
			group.States.Add(new VisualState
			{
				Name = "Selected",
				Setters = { new Setter { Property = VisualElement.WidthRequestProperty, Value = 100.0 } }
			});
			VisualStateManager.GetVisualStateGroups(child).Add(group);
			Assert.True(VisualStateManager.GoToState(child, "Selected"));
			var notifications = new List<IEnumerable<string>>();
			((IElementDefinition)child).AddResourcesChangedListener((_, args) =>
			{
				notifications.Add(args.Keys);
				VisualStateManager.GoToState(child, "Selected", force: true);
			});
			var widths = new List<double>();
			child.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(VisualElement.WidthRequest))
					widths.Add(child.WidthRequest);
			};

			owner.Background = new SolidColorBrush(Colors.Transparent);

			Assert.Equal(Style.StyleClassPrefix + "accent", Assert.Single(Assert.Single(notifications)));
			Assert.Equal(new[] { -1.0, 100.0 }, widths);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void BrushAttachmentDoesNotNotifyWhenAllResourcesAreShadowed(bool merged)
		{
			var owner = new ContentView();
			if (merged)
				owner.Resources.MergedDictionaries.Add(new ResourceDictionary { ["color"] = Colors.Red });
			else
				owner.Resources["color"] = Colors.Red;
			int notifications = 0;
			((IElementDefinition)owner).AddResourcesChangedListener((_, _) => notifications++);

			owner.Background = new SolidColorBrush(Colors.Transparent);

			Assert.Equal(0, notifications);
		}

		[Fact]
		public void BrushResourceRefreshDoesNotAllocateWithoutResourceScope()
		{
			var owner = new ContentView();
			owner.Background = new SolidColorBrush(Colors.Transparent);
			for (int i = 0; i < 100; i++)
				owner.RefreshResourcesOnBrushAttachment();

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				owner.RefreshResourcesOnBrushAttachment();

			Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void DescendantListenerRetainsBrushAttachmentValuesAfterLaterAttachments(bool childHasResources)
		{
			var color = Colors.Red;
			var parent = new ContentView();
			parent.Resources.AddFactory("color", () => color, shared: false);
			var owner = new VerticalStackLayout { Parent = parent };
			var child = new ContentView();
			if (childHasResources)
				child.Resources["local"] = Colors.Yellow;
			owner.Add(child);
			var captured = new List<ResourcesChangedEventArgs>();
			((IElementDefinition)child).AddResourcesChangedListener((_, args) => captured.Add(args));

			owner.Background = new SolidColorBrush(Colors.Transparent);
			color = Colors.Blue;
			parent.Resources["other"] = Colors.Green;
			var other = new VerticalStackLayout { Parent = parent };
			other.Add(new ContentView());
			other.Background = new SolidColorBrush(Colors.Transparent);

			var first = captured[0];
			Assert.Contains("color", first.Keys);
			Assert.DoesNotContain("other", first.Keys);
			Assert.Equal(Colors.Red, first.ResolveValue("color"));
			Assert.Null(first.ResolveValue("other"));
		}

		[Fact]
		public void AttachingBrushRefreshesAnExistingAttachedBrush()
		{
			var parent = new ContentView();
			var color = Colors.Red;
			var fill = new SolidColorBrush();
			fill.SetDynamicResource(SolidColorBrush.ColorProperty, "color");
			var owner = new Microsoft.Maui.Controls.Shapes.Rectangle { Parent = parent, Fill = fill };
			parent.Resources.AddFactory("color", () => color, shared: false);
			Assert.Equal(Colors.Red, fill.Color);

			color = Colors.Blue;
			owner.Stroke = new SolidColorBrush(Colors.Transparent);

			Assert.Equal(Colors.Blue, fill.Color);
		}

		[Fact]
		public void AttachingBrushRefreshesDynamicResourcesOnExistingGradientStops()
		{
			var color = Colors.Red;
			var parent = new ContentView();
			var stop = new GradientStop();
			stop.SetDynamicResource(GradientStop.ColorProperty, "color");
			var fill = new LinearGradientBrush { GradientStops = { stop } };
			var owner = new Microsoft.Maui.Controls.Shapes.Rectangle { Parent = parent, Fill = fill };
			parent.Resources.AddFactory("color", () => color, shared: false);
			Assert.Equal(Colors.Red, stop.Color);

			color = Colors.Blue;
			owner.Stroke = new SolidColorBrush(Colors.Transparent);

			Assert.Equal(Colors.Blue, stop.Color);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void MainPageMergedResourcesShadowApplicationResources(bool sourceDictionary)
		{
			var app = new MockApplication();
			app.Resources["color"] = Colors.Blue;
			app.Resources.Add(new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Blue } } });
			var inner = new ResourceDictionary
			{
				{ "color", Colors.Red },
				new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } } }
			};
			var outer = new ResourceDictionary();
			if (sourceDictionary)
				outer.SetSource(new Uri("Source.xaml", UriKind.Relative), inner);
			else
				outer.MergedDictionaries.Add(inner);
			var label = new Label();
			var box = new BoxView();
			box.SetDynamicResource(BoxView.ColorProperty, "color");
			var page = new ContentPage { Resources = outer, Content = new StackLayout { Children = { label, box } } };

#pragma warning disable CS0618 // Exercise the legacy pre-window MainPage resource snapshot.
			app.MainPage = page;
#pragma warning restore CS0618

			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(Colors.Red, box.Color);
		}

		[Fact]
		public void MainPageCombinesApplicationStyleClassWithNestedSourceDictionary()
		{
			var app = new MockApplication();
			app.Resources.Add(new Style(typeof(Label))
			{
				Class = "accent",
				Setters = { new Setter { Property = VisualElement.HeightRequestProperty, Value = 202.0 } }
			});
			var accent = new ResourceDictionary
			{
				new Style(typeof(ContentPage))
				{
					Class = "accent",
					Setters = { new Setter { Property = VisualElement.WidthRequestProperty, Value = 101.0 } }
				}
			};
			var source = new ResourceDictionary();
			source.MergedDictionaries.Add(accent);
			var resources = new ResourceDictionary();
			resources.SetSource(new Uri("Outer.xaml", UriKind.Relative), source);
			var label = new Label { StyleClass = new[] { "accent" } };
			var page = new ContentPage { Resources = resources, StyleClass = new[] { "accent" }, Content = label };

#pragma warning disable CS0618 // Exercise the legacy pre-window MainPage resource snapshot.
			app.MainPage = page;
#pragma warning restore CS0618

			Assert.Equal(101.0, page.WidthRequest);
			Assert.Equal(202.0, label.HeightRequest);
		}

		static VisualElement CreateBrushOwner(int attachment) => attachment switch
		{
			1 => new Border(),
			2 => new BoxView(),
			3 or 4 => new Microsoft.Maui.Controls.Shapes.Rectangle(),
			_ => new ContentView()
		};

		static void AttachBrush(VisualElement owner, int attachment, Brush brush)
		{
			switch (attachment)
			{
				case 1:
					((Border)owner).Stroke = brush;
					break;
				case 2:
					((BoxView)owner).Fill = brush;
					break;
				case 3:
					((Microsoft.Maui.Controls.Shapes.Shape)owner).Fill = brush;
					break;
				case 4:
					((Microsoft.Maui.Controls.Shapes.Shape)owner).Stroke = brush;
					break;
				default:
					owner.Background = brush;
					break;
			}
		}

		[Fact]
		public void ChildAndCallbackResourceListenersKeepSubscriptionOrderAndSnapshot()
		{
			var parent = new ContentView();
			var calls = new List<string>();
			var definition = (IElementDefinition)parent;
			var child = new ResourceListenerElement((_, _) => calls.Add("child"));
			var added = new ResourceListenerElement((_, _) => calls.Add("added"));
			Action<object, ResourcesChangedEventArgs> first = (_, _) =>
			{
				calls.Add("first");
				child.Parent = null;
				added.Parent = parent;
			};
			definition.AddResourcesChangedListener(first, includeRemovals: true);
			child.Parent = parent;
			definition.AddResourcesChangedListener((_, _) => calls.Add("last"), includeRemovals: true);
			calls.Clear();

			parent.Resources["key"] = "first";

			Assert.Equal(new[] { "first", "child", "last" }, calls);
			definition.RemoveResourcesChangedListener(first);
			calls.Clear();
			parent.Resources["key"] = "second";
			Assert.Equal(new[] { "last", "added" }, calls);
		}

		[Fact]
		public void ReparentedChildReceivesOnlyNewParentNotificationsIncludingRemovals()
		{
			var first = new ContentView();
			var second = new ContentView();
			var calls = new List<(object Sender, bool Removal)>();
			var child = new ResourceListenerElement((sender, e) => calls.Add((sender, e.IsRemoval)));
			child.Parent = first;
			child.Parent = second;
			child.Parent = second;
			calls.Clear();

			first.Resources["key"] = "old";
			second.Resources["key"] = "new";
			second.Resources.Remove("key");

			Assert.Equal(new[] { ((object)second, false), ((object)second, true) }, calls);
			child.Parent = null;
			calls.Clear();
			second.Resources["key"] = "detached";
			Assert.Empty(calls);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ResourceSubscriptionKeepsChildAliveOnlyWhileParented(bool detach)
		{
			var parent = new ContentView();
			var child = CreateResourceListenerChild(parent, detach);
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
			Assert.Equal(!detach, child.IsAlive);
			GC.KeepAlive(parent);
		}

		[Fact]
		public void ResourceSubscriptionDoesNotKeepParentAlive()
		{
			var child = new BareElement();
			var parent = AttachToResourceListenerParent(child);
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
			Assert.False(parent.IsAlive);
			Assert.Null(child.RealParent);
			GC.KeepAlive(child);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateResourceListenerChild(Element parent, bool detach)
		{
			var child = new BareElement { Parent = parent };
			Assert.Same(parent, child.RealParent);
			if (detach)
			{
				child.Parent = null;
				Assert.Null(child.RealParent);
			}
			return new WeakReference(child);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference AttachToResourceListenerParent(Element child)
		{
			var parent = new BareElement();
			child.Parent = parent;
			Assert.Same(parent, child.RealParent);
			return new WeakReference(parent);
		}

		[Fact]
		public void FirstParentAttachmentDoesNotAllocateADelegatePerChild()
		{
			var parent = new BareElement();
			var secondParent = new BareElement();
			var children = new Element[1000];
			for (var i = 0; i < children.Length; i++)
				children[i] = new BareElement();

			var firstAttachment = MeasureParentAttachment(children, parent);
			var reparenting = MeasureParentAttachment(children, secondParent);
			_output.WriteLine($"First attachment: {firstAttachment}; reparenting: {reparenting}; children: {children.Length}");

			// Both paths allocate weak parent references and grow the same listener list.
			// First attachment must not additionally allocate a cached delegate for every child.
			Assert.True(firstAttachment <= reparenting, $"First attachment: {firstAttachment}; reparenting: {reparenting}");
			Assert.Same(secondParent, children[children.Length - 1].Parent);
			GC.KeepAlive(children);
			GC.KeepAlive(parent);
			GC.KeepAlive(secondParent);
		}

		static long MeasureParentAttachment(Element[] children, Element parent)
		{
			var warmup = new BareElement { Parent = parent };
			warmup.Parent = null;

			var before = GC.GetAllocatedBytesForCurrentThread();
			for (var i = 0; i < children.Length; i++)
				children[i].Parent = parent;
			return GC.GetAllocatedBytesForCurrentThread() - before;
		}

		sealed class ResourceListenerElement(Action<object, ResourcesChangedEventArgs> callback) : Element
		{
			internal override void OnParentResourcesChanged(object sender, ResourcesChangedEventArgs e)
				=> callback(sender, e);
		}

		sealed class BareElement : Element
		{
		}

		public DynamicResourceTests(ITestOutputHelper output)
		{
			_output = output;
			Application.Current = new MockApplication();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				Application.Current = null;
			}

			base.Dispose(disposing);
		}

		[Fact]
		public void TestDynamicResourceOverride()
		{
			Application.Current.Resources = new ResourceDictionary
			{
				{ "GreenColor", Colors.Green },
				{ "RedColor", Colors.Red }
			};

			var setter = new Setter()
			{
				Property = Label.TextColorProperty,
				Value = new DynamicResource("RedColor")
			};
			var style = new Style(typeof(Label));
			style.Setters.Add(setter);
			Application.Current.Resources.Add(style);

			var label = new Label()
			{
				Text = "Green = :)"
			};
			label.SetDynamicResource(Label.TextColorProperty, "GreenColor");

			Application.Current.LoadPage(new ContentPage
			{
				Content = new StackLayout
				{
					Children = { label }
				}
			});

			Assert.Equal(Colors.Green, label.TextColor);
		}

		[Fact]
		public void TestDynamicResource()
		{
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "foo");
			var layout = new StackLayout
			{
				Children = {
					label
				}
			};

			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);

			layout.Resources = new ResourceDictionary {
				{ "foo", "FOO" }
			};
			Assert.Equal("FOO", label.Text);
		}

		[Fact]
		public void SetResourceTriggerSetValue()
		{
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "foo");
			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);
			label.Resources = new ResourceDictionary {
				{"foo", "FOO"}
			};
			Assert.Equal("FOO", label.Text);
		}

		[Fact]
		public void SetResourceOnParentTriggerSetValue()
		{
			var label = new Label();
			var layout = new StackLayout { Children = { label } };
			label.SetDynamicResource(Label.TextProperty, "foo");
			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);
			layout.Resources = new ResourceDictionary {
				{"foo", "FOO"}
			};
			Assert.Equal("FOO", label.Text);
		}

		[Fact]
		public void SettingResourceTriggersValueChanged()
		{
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "foo");
			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);
			label.Resources = new ResourceDictionary {
				{ "foo", "FOO" }
			};
			Assert.Equal("FOO", label.Text);
		}

		[Fact]
		public void AddingAResourceDictionaryTriggersValueChangedForExistingValues()
		{
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "foo");
			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);
			var rd = new ResourceDictionary { { "foo", "FOO" } };
			label.Resources = rd;
			Assert.Equal("FOO", label.Text);
		}

		[Fact]
		public void ValueChangedTriggeredOnSubscribeIfKeyAlreadyExists()
		{
			var label = new Label
			{
				Resources = new ResourceDictionary { { "foo", "FOO" } }
			};
			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);
			label.SetDynamicResource(Label.TextProperty, "foo");
			Assert.Equal("FOO", label.Text);
		}

		[Fact]
		public void SettingDynamicResourceToNullClearsValueButMissingResourceDoesNot()
		{
			var label = new Label
			{
				Resources = new ResourceDictionary
				{
					{ "old", "old text" },
					{ "empty", null }
				}
			};

			label.SetDynamicResource(Label.TextProperty, "old");
			Assert.Equal("old text", label.Text);

			label.SetDynamicResource(Label.TextProperty, "missing");
			Assert.Equal("old text", label.Text);

			label.SetDynamicResource(Label.TextProperty, "empty");
			Assert.Null(label.Text);
		}

		[Fact]
		public void RemoveDynamicResourceStopsUpdating()
		{
			var label = new Label
			{
				Resources = new ResourceDictionary { { "foo", "FOO" } }
			};
			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);
			label.SetDynamicResource(Label.TextProperty, "foo");
			Assert.Equal("FOO", label.Text);
			label.RemoveDynamicResource(Label.TextProperty);
			label.Resources["foo"] = "BAR";
			Assert.Equal("FOO", label.Text);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void NullResourceUpdateClearsClassBaseButNotOrdinarySubscriber(bool subscribeToClassFirst)
		{
			var ordinaryProperty = BindableProperty.CreateAttached("Ordinary", typeof(object), typeof(DynamicResourceTests), null);
			var baseStyle = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Blue } }
			};
			var label = new Label();
			var defaultColor = label.TextColor;
			var parent = new ContentView
			{
				Resources = new ResourceDictionary
				{
					{ "base", baseStyle },
					new Style(typeof(Label)) { Class = "accent", BaseResourceKey = "base" }
				},
				Content = label
			};

			if (subscribeToClassFirst)
				label.StyleClass = new[] { "accent" };
			label.SetDynamicResource(ordinaryProperty, "base");
			if (!subscribeToClassFirst)
				label.StyleClass = new[] { "accent" };

			Assert.Equal(Colors.Blue, label.TextColor);
			Assert.Same(baseStyle, label.GetValue(ordinaryProperty));

			parent.Resources["base"] = null;

			Assert.Equal(defaultColor, label.TextColor);
			Assert.Same(baseStyle, label.GetValue(ordinaryProperty));
		}

		[Fact]
		//https://github.com/dotnet/maui/issues/26208
		public void RemovingResourceRetainsDynamicResourceValue()
		{
			var label = new Label();
			var inner = new ContentView
			{
				Resources = new ResourceDictionary { { "foo", "INNER" } },
				Content = label,
			};
			var layout = new ContentView
			{
				Resources = new ResourceDictionary { { "foo", "OUTER" } },
				Content = inner,
			};
			label.SetDynamicResource(Label.TextProperty, "foo");
			Assert.Equal("INNER", label.Text);

			inner.Resources.Remove("foo");
			Assert.Equal("INNER", label.Text);

			layout.Resources.Remove("foo");
			Assert.Equal("INNER", label.Text);

			layout.Resources.Add("foo", "AGAIN");
			Assert.Equal("AGAIN", label.Text);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RemovingOrReplacingResourcesPreservesListenerBehavior(bool replaceDictionary)
		{
			var label = new Label();
			var state = new VisualState { Name = "Normal" };
			state.Setters.Add(new Setter { Property = Label.TextProperty, Value = new DynamicResource("foo") });
			var group = new VisualStateGroup { Name = "CommonStates", States = { state } };
			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList { group });

			var inner = new ContentView
			{
				Resources = new ResourceDictionary { { "foo", "INNER" } },
				Content = label,
			};
			_ = new ContentView
			{
				Resources = new ResourceDictionary { { "foo", "OUTER" } },
				Content = inner,
			};
			// Shell flyout listeners force the current state when resources change.
			var notifications = 0;
			((IElementDefinition)label).AddResourcesChangedListener((sender, e) =>
			{
				notifications++;
				VisualStateManager.GoToState(label, "Normal", force: true);
			});

			Assert.Equal("INNER", label.Text);
			if (replaceDictionary)
				inner.Resources = new ResourceDictionary();
			else
				inner.Resources.Remove("foo");
			Assert.Equal(replaceDictionary ? 1 : 0, notifications);
			Assert.Equal(replaceDictionary ? "OUTER" : "INNER", label.Text);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ImplicitResourceResolutionDistinguishesMissingFromNull(bool remove)
		{
			var first = BindableProperty.Create("FirstResource", typeof(object), typeof(Label), "DEFAULT");
			var second = BindableProperty.Create("SecondResource", typeof(object), typeof(Label), "DEFAULT");
			first.ImplicitStyleRemovalOrder = 1;
			second.ImplicitStyleRemovalOrder = 2;
			var label = new Label { Resources = new ResourceDictionary { { "resource", "INITIAL" } } };
			label.SetDynamicResource(first, "resource");
			label.SetDynamicResource(second, "resource");
			Assert.Equal("INITIAL", label.GetValue(first));
			Assert.Equal("INITIAL", label.GetValue(second));

			if (remove)
				Assert.True(label.Resources.Remove("resource"));
			else
				label.Resources["resource"] = null;

			Assert.Equal(remove ? "DEFAULT" : null, label.GetValue(first));
			Assert.Equal(remove ? "DEFAULT" : null, label.GetValue(second));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RemovingImplicitStyleRetainsDynamicResourceUsingSameKey(bool replaceWithNull)
		{
			var style = new Style(typeof(BindableResourceView))
			{
				Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Red } },
			};
			var view = new BindableResourceView();
			var parent = new ContentView
			{
				Resources = new ResourceDictionary { style },
				Content = view,
			};
			var key = typeof(BindableResourceView).FullName;
			view.SetDynamicResource(BindableResourceView.ResourceProperty, key);

			Assert.Equal(Colors.Red, view.BackgroundColor);
			Assert.Same(style, view.Resource);

			if (replaceWithNull)
				parent.Resources[key] = null;
			else
				parent.Resources.Remove(key);

			Assert.Null(view.BackgroundColor);
			Assert.Same(style, view.Resource);

			var replacement = new Style(typeof(BindableResourceView))
			{
				Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Blue } },
			};
			parent.Resources[key] = replacement;
			Assert.Equal(Colors.Blue, view.BackgroundColor);
			Assert.Same(replacement, view.Resource);
		}

		[Fact]
		public void RemovingStyleClassRetainsItsAppliedValue()
		{
			var style = new Style(typeof(Label))
			{
				Class = "example",
				Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } },
			};
			var label = new Label { StyleClass = new[] { "example" } };
			var parent = new ContentView
			{
				Resources = new ResourceDictionary { style },
				Content = label,
			};

			Assert.Equal(Colors.Red, label.TextColor);
			parent.Resources.Remove(Style.StyleClassPrefix + "example");
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void ReparentResubscribe()
		{
			var layout0 = new ContentView { Resources = new ResourceDictionary { { "foo", "FOO" } } };
			var layout1 = new ContentView { Resources = new ResourceDictionary { { "foo", "BAR" } } };

			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "foo");
			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);

			layout0.Content = label;
			Assert.Equal("FOO", label.Text);

			layout0.Content = null;
			layout1.Content = label;
			Assert.Equal("BAR", label.Text);
		}

		[Fact]
		public void ParentSetAppliesDynamicResourceFromParentWithoutListener()
		{
			var parent = new ContentView
			{
				Resources = new ResourceDictionary {
					{ "foo", "FOO" },
					{ "unrelated", "UNRELATED" },
				}
			};
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "foo");

			label.Parent = parent;

			Assert.Equal("FOO", label.Text);
		}

		[Fact]
		public void ParentSetDoesNotClearDynamicResourceWhenNewParentDoesNotContainKey()
		{
			var layout0 = new ContentView { Resources = new ResourceDictionary { { "foo", "FOO" } } };
			var layout1 = new ContentView { Resources = new ResourceDictionary { { "bar", "BAR" } } };
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "foo");
			label.Parent = layout0;

			Assert.Equal("FOO", label.Text);

			label.Parent = layout1;

			Assert.Equal("FOO", label.Text);
		}

		[Fact]
		public void ParentSetDoesNotOverrideLocalDynamicResourceValue()
		{
			var parent = new ContentView { Resources = new ResourceDictionary { { "foo", "PARENT" } } };
			var label = new Label
			{
				Resources = new ResourceDictionary {
					{ "foo", "LOCAL" },
				}
			};
			label.SetDynamicResource(Label.TextProperty, "foo");

			Assert.Equal("LOCAL", label.Text);

			label.Parent = parent;

			Assert.Equal("LOCAL", label.Text);
		}

		[Fact]
		public void ParentSetAppliesImplicitLabelStyleWithoutListener()
		{
			var style = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextColorProperty, Value = Colors.Red },
				}
			};
			var parent = new ContentView
			{
				Resources = new ResourceDictionary {
					{ "unrelated", "UNRELATED" },
					style,
				}
			};
			var label = new Label();

			label.Parent = parent;

			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void ParentSetMergesStyleClassResourcesWithoutListener()
		{
			var buttonStyle = new Style(typeof(Button))
			{
				Setters = {
					new Setter { Property = Button.TextColorProperty, Value = Colors.Pink },
				},
				Class = "pink",
				ApplyToDerivedTypes = true,
			};
			var labelStyle = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextColorProperty, Value = Colors.Green },
				},
				Class = "pink",
			};
			var parent = new ContentView
			{
				Resources = new ResourceDictionary {
					buttonStyle,
				}
			};
			var button = new Button
			{
				StyleClass = new[] { "pink" },
				Resources = new ResourceDictionary {
					labelStyle,
				}
			};

			button.Parent = parent;

			Assert.Equal(Colors.Pink, button.TextColor);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ParentSetMergesLocalStyleClassBeforeUpdatingText(bool resourcesOnWrapper)
		{
			var resources = new ResourceDictionary { new Style(typeof(Button)) { Class = "accent" } };
			var label = new Label
			{
				StyleClass = new[] { "accent" }
			};
			VisualElement subtree = label;
			if (resourcesOnWrapper)
				subtree = new ContentView { Resources = resources, Content = label };
			else
				label.Resources = resources;

			label.SetDynamicResource(Label.TextProperty, "text");
			var parent = new ContentView
			{
				Resources = new ResourceDictionary
				{
					{ "text", "TEXT" },
					new Style(typeof(Label))
					{
						Class = "accent",
						Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } }
					}
				}
			};
			Color observedColor = null;
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Text))
					observedColor = label.TextColor;
			};

			subtree.Parent = parent;

			Assert.Equal("TEXT", label.Text);
			Assert.Equal(Colors.Red, observedColor);
		}

		[Fact]
		public void ParentSetDeliversMergedStyleToAllSiblingsBeforeUpdatingText()
		{
			var text = new Label();
			text.SetDynamicResource(Label.TextProperty, "text");
			var styled = new Label { StyleClass = new[] { "accent" } };
			var subtree = new StackLayout
			{
				Resources = new ResourceDictionary { new Style(typeof(Button)) { Class = "accent" } },
				Children = { text, styled }
			};
			var parent = new ContentView
			{
				Resources = new ResourceDictionary
				{
					{ "text", "TEXT" },
					new Style(typeof(Label))
					{
						Class = "accent",
						Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } }
					}
				}
			};
			Color observedColor = null;
			text.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Text))
					observedColor = styled.TextColor;
			};

			subtree.Parent = parent;

			Assert.Equal("TEXT", text.Text);
			Assert.Equal(Colors.Red, observedColor);
		}

		[Fact]
		public void ParentSetKeepsAncestorOrderForStyleClassWithoutLocalMatch()
		{
			var label = new Label
			{
				Resources = new ResourceDictionary { { "unrelated", "LOCAL" } },
				StyleClass = new[] { "accent" }
			};
			label.SetDynamicResource(Label.TextProperty, "text");
			var parent = new ContentView
			{
				Resources = new ResourceDictionary
				{
					{ "text", "TEXT" },
					new Style(typeof(Label))
					{
						Class = "accent",
						Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } }
					}
				}
			};
			var originalColor = label.TextColor;
			var observedColor = Colors.Transparent;
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Text))
					observedColor = label.TextColor;
			};

			label.Parent = parent;

			Assert.Equal("TEXT", label.Text);
			Assert.Equal(originalColor, observedColor);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ParentSetRefreshesKeyRegisteredDuringEarlierResourceUpdate(bool removeFirstKey)
		{
			var parent = new ContentView
			{
				Resources = new ResourceDictionary { { "first", "FIRST" }, { "second", "OLD" } }
			};
			var view = new DynamicResourceOrderView();
			view.SetDynamicResource(DynamicResourceOrderView.FirstProperty, "first");
			view.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(DynamicResourceOrderView.First))
				{
					view.SetDynamicResource(DynamicResourceOrderView.SecondProperty, "second");
					if (removeFirstKey)
						parent.Resources.Remove("first");
					else
						parent.Resources["first"] = "ALREADY VISITED";
					parent.Resources["second"] = "NEW";
				}
			};

			view.Parent = parent;

			Assert.Equal("FIRST", view.First);
			Assert.Equal("NEW", view.Second);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ParentSetRefreshesPendingKeyWhenParentResourcesAreReordered(bool alreadyRegistered)
		{
			var parent = new ContentView
			{
				Resources = new ResourceDictionary { { "first", "FIRST" }, { "second", "OLD" } }
			};
			var view = new DynamicResourceOrderView();
			view.SetDynamicResource(DynamicResourceOrderView.FirstProperty, "first");
			if (alreadyRegistered)
				view.SetDynamicResource(DynamicResourceOrderView.SecondProperty, "second");
			view.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != nameof(DynamicResourceOrderView.First))
					return;

				view.SetDynamicResource(DynamicResourceOrderView.SecondProperty, "second");
				parent.Resources = new ResourceDictionary { { "second", "NEW" }, { "first", "DO NOT REPLAY" } };
			};

			view.Parent = parent;

			Assert.Equal("FIRST", view.First);
			Assert.Equal("NEW", view.Second);
		}

		[Fact]
		public void ParentSetClearsPendingImplicitStyleRemovedDuringResourceUpdate()
		{
			static Style LabelStyle(Color color) => new(typeof(Label))
			{
				Setters = { new Setter { Property = Label.TextColorProperty, Value = color } }
			};

			var label = new Label
			{
				Parent = new ContentView { Resources = new ResourceDictionary { LabelStyle(Colors.Red) } }
			};
			Assert.Equal(Colors.Red, label.TextColor);
			label.SetDynamicResource(Label.TextProperty, "first");
			label.SetDynamicResource(Label.CharacterSpacingProperty, "after-style");
			var parent = new ContentView
			{
				Resources = new ResourceDictionary
				{
					{ "first", "FIRST" },
					LabelStyle(Colors.Blue),
					{ "second", "NEW" },
					{ "after-style", 2d }
				}
			};
			Color observedColor = Colors.Red;
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Text))
				{
					label.SetDynamicResource(Label.FontFamilyProperty, "second");
					Assert.True(parent.Resources.Remove(typeof(Label).FullName));
				}
				else if (e.PropertyName == nameof(Label.CharacterSpacing))
					observedColor = label.TextColor;
			};

			label.Parent = parent;

			Assert.Equal("FIRST", label.Text);
			Assert.Equal("NEW", label.FontFamily);
			Assert.Equal(2d, label.CharacterSpacing);
			Assert.Equal(new Label().TextColor, label.TextColor);
			Assert.Equal(label.TextColor, observedColor);
		}

		[Fact]
		public void ParentSetAppliesMultipleDynamicResourcesInFullSnapshotOrderWithoutListener()
		{
			var parent = new ContentView
			{
				Resources = new ResourceDictionary {
					{ "first", "FIRST" },
					{ "second", "SECOND" },
				}
			};
			var view = new DynamicResourceOrderView();
			view.SetDynamicResource(DynamicResourceOrderView.SecondProperty, "second");
			view.SetDynamicResource(DynamicResourceOrderView.FirstProperty, "first");

			view.Parent = parent;

			Assert.Equal(new[] { "FIRST", "SECOND" }, view.Changes);
			Assert.Equal("FIRST", view.First);
			Assert.Equal("SECOND", view.Second);
		}

		[Fact]
		public void ParentSetAppliesDynamicResourcesFromDifferentLevelsInFullSnapshotOrder()
		{
			var grandparent = new ContentView
			{
				Resources = new ResourceDictionary { { "first", "FIRST" } }
			};
			var parent = new ContentView
			{
				Resources = new ResourceDictionary { { "second", "SECOND" } },
				Parent = grandparent,
			};
			var view = new DynamicResourceOrderView();
			view.SetDynamicResource(DynamicResourceOrderView.FirstProperty, "first");
			view.SetDynamicResource(DynamicResourceOrderView.SecondProperty, "second");

			// The nearest ancestor's keys come first in the merged key set.
			view.Parent = parent;

			Assert.Equal(new[] { "SECOND", "FIRST" }, view.Changes);
		}

		[Fact]
		public void ParentSetDoesNotOverrideResourcesDefinedInsideTheAttachedSubtree()
		{
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "shadowed");
			label.SetDynamicResource(Label.TextColorProperty, "inherited");
			var subtree = new ContentView
			{
				Resources = new ResourceDictionary { { "shadowed", "INNER" } },
				Content = new StackLayout { Children = { label } },
			};
			Assert.Equal("INNER", label.Text);

			var parent = new ContentView
			{
				Resources = new ResourceDictionary
				{
					{ "shadowed", "OUTER" },
					{ "inherited", Colors.Red },
				}
			};
			subtree.Parent = parent;

			Assert.Equal("INNER", label.Text);
			Assert.Equal(Colors.Red, label.TextColor);

			parent.Resources["inherited"] = Colors.Blue;
			Assert.Equal(Colors.Blue, label.TextColor);
		}

		[Fact]
		public void ParentSetUpdatesDynamicResourcesWhenMovedToAnotherResourceChain()
		{
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "text");
			var first = new ContentView { Resources = new ResourceDictionary { { "text", "FIRST" } } };
			var second = new ContentView { Resources = new ResourceDictionary { { "text", "SECOND" } } };
			var holder = new StackLayout();

			first.Content = holder;
			holder.Children.Add(label);
			Assert.Equal("FIRST", label.Text);

			holder.Parent = null;
			second.Content = holder;
			Assert.Equal("SECOND", label.Text);

			// Updates still flow from the new chain, including merged dictionaries.
			second.Resources.MergedDictionaries.Add(new ResourceDictionary { { "merged", "MERGED" } });
			label.SetDynamicResource(Label.FontFamilyProperty, "merged");
			Assert.Equal("MERGED", label.FontFamily);
			second.Resources["text"] = "CHANGED";
			Assert.Equal("CHANGED", label.Text);
		}

		[Fact]
		public void ParentSetPassesFullKeySetToResourceChangedListeners()
		{
			var parent = new ContentView
			{
				Resources = new ResourceDictionary { { "a", 1 }, { "b", 2 } }
			};
			var child = new ContentView
			{
				Resources = new ResourceDictionary { { "b", 3 } }
			};
			var grandchild = new Label();
			child.Content = grandchild;
			var keys = new List<string>();
			((IElementDefinition)grandchild).AddResourcesChangedListener((_, e) => keys.AddRange(e.Keys));

			child.Parent = parent;

			// Keys defined by the child itself are filtered out, as with the eager key set.
			Assert.Contains("a", keys);
			Assert.DoesNotContain("b", keys);
		}

		[Fact]
		public void ParentSetAppliesAppThemeResource()
		{
			var app = new MockApplication { UserAppTheme = ApplicationModel.AppTheme.Dark };
			var view = new BindableResourceView();
			view.SetDynamicResource(BindableResourceView.ResourceProperty, AppThemeBinding.AppThemeResource);

			view.Parent = app;
			view.Background = new SolidColorBrush(Colors.Transparent);

			Assert.Equal(ApplicationModel.AppTheme.Dark, view.Resource);
		}

		[Fact]
		public void AttachingBrushPreservesAppThemeBinding()
		{
			var app = new MockApplication { UserAppTheme = ApplicationModel.AppTheme.Dark };
			var owner = new ContentView { Parent = app };
			owner.SetAppThemeColor(VisualElement.BackgroundColorProperty, Colors.White, Colors.Black);

			owner.Background = new SolidColorBrush(Colors.Transparent);

			Assert.Equal(Colors.Black, owner.BackgroundColor);
			app.UserAppTheme = ApplicationModel.AppTheme.Light;
			Assert.Equal(Colors.White, owner.BackgroundColor);
		}

		[Fact]
		public void ParentSetTracksBindableResourceRegisteredByStyleAppliedDuringTheSameParentSet()
		{
			var resourceLabel = new Label();
			var style = new Style(typeof(BindableResourceView));
			style.Setters.Add(new Setter { Property = BindableResourceView.ResourceProperty, Value = new DynamicResource("resource-label") });
			var parent = new ContentView
			{
				BindingContext = "PARENT-CONTEXT",
				// The style key comes first, so applying the style registers "resource-label" mid-refresh.
				Resources = new ResourceDictionary {
					{ "style", style },
					{ "resource-label", resourceLabel },
				}
			};
			var view = new BindableResourceView();
			view.SetDynamicResource(VisualElement.StyleProperty, "style");

			view.Parent = parent;

			Assert.Same(resourceLabel, view.Resource);
			Assert.Equal("PARENT-CONTEXT", resourceLabel.BindingContext);

			view.BindingContext = "NEW-CONTEXT";
			Assert.Equal("NEW-CONTEXT", resourceLabel.BindingContext);
		}

		[Fact]
		public void AttachingAppThemeBindingDoesNotCreateSystemResources()
		{
			var app = new MockApplication { UserAppTheme = ApplicationModel.AppTheme.Dark };
			var label = new Label();
			label.SetAppThemeColor(Label.TextColorProperty, Colors.White, Colors.Black);
			var page = new ContentPage { Content = new StackLayout { Children = { label } } };

			app.AddWindow(new Window(page));

			Assert.Equal(Colors.Black, label.TextColor);
			Assert.Null(app.SystemResourcesIfCreated);
		}

		[Fact]
		public void AttachingElementsDoesNotCreateSystemResources()
		{
			var app = new MockApplication();
			app.Resources.Add("key", "VALUE");
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "key");
			var page = new ContentPage { Content = new StackLayout { Children = { label } } };

			app.AddWindow(new Window(page));
			((StackLayout)page.Content).Children.Add(new Label());

			Assert.Equal("VALUE", label.Text);
			Assert.Null(app.SystemResourcesIfCreated);
		}

#pragma warning disable CS0612 // Type or member is obsolete
		[Fact]
		[Obsolete("Exercises the retained resource provider interface for binary compatibility.")]
		public void AttachingElementResolvesCustomSystemResourceAndSubscribesToUpdates()
		{
			var originalProvider = DependencyService.Get<ISystemResourcesProvider>();
			var app = new MockApplication();
			Assert.False(app.TryGetSystemResources("missing", out _));
			Assert.Null(app.SystemResourcesIfCreated);

			var provider = new AccentResourcesProvider();
			DependencyService.RegisterSingleton<ISystemResourcesProvider>(provider);
			try
			{
				var label = new Label();
				label.SetDynamicResource(Label.TextColorProperty, "AccentColor");
				var page = new ContentPage { Content = label };

				Assert.Null(app.SystemResourcesIfCreated);
				app.AddWindow(new Window(page));

				Assert.Equal(Colors.Red, label.TextColor);
				label.Background = new SolidColorBrush(Colors.Transparent);
				Assert.Equal(Colors.Red, label.TextColor);
				provider.Resources["AccentColor"] = Colors.Blue;
				Assert.Equal(Colors.Blue, label.TextColor);
			}
			finally
			{
				DependencyService.RegisterSingleton<ISystemResourcesProvider>(originalProvider);
			}
		}

		[Obsolete("Exercises the retained resource provider interface for binary compatibility.")]
		sealed class AccentResourcesProvider : ISystemResourcesProvider
		{
			public ResourceDictionary Resources { get; } = new() { { "AccentColor", Colors.Red } };

			public IResourceDictionary GetSystemResources() => Resources;
		}

		[Fact]
		[Obsolete("Exercises the retained resource provider interface for binary compatibility.")]
		public void RegisteredLegacyProviderReturningNullPreventsPlatformFallback()
		{
			var originalProvider = DependencyService.Get<ISystemResourcesProvider>();
			var platform = DependencyService.Get<IPlatformSystemResourcesProvider>();
			Assert.True(platform.GetSystemResources().TryGetValue("BodyStyle", out _));

			DependencyService.RegisterSingleton<ISystemResourcesProvider>(new NullResourcesProvider());
			try
			{
				var app = new MockApplication();
				Assert.Null(app.SystemResources);
			}
			finally
			{
				DependencyService.RegisterSingleton<ISystemResourcesProvider>(originalProvider);
			}
		}

		[Obsolete("Exercises the retained resource provider interface for binary compatibility.")]
		sealed class NullResourcesProvider : ISystemResourcesProvider
		{
			public IResourceDictionary GetSystemResources() => null;
		}

		[Fact]
		public void SystemStylesResolveWhenUsed()
		{
			var app = new MockApplication();
			var label = new Label();
			label.SetDynamicResource(VisualElement.StyleProperty, "TitleStyle");
			var page = new ContentPage { Content = label };

			app.AddWindow(new Window(page));

			Assert.Equal(50, label.FontSize);
			Assert.NotNull(app.SystemResourcesIfCreated);

			var lateLabel = new Label();
			lateLabel.SetDynamicResource(VisualElement.StyleProperty, "SubtitleStyle");
			page.Content = lateLabel;
			Assert.Equal(40, lateLabel.FontSize);
		}
#pragma warning restore CS0612 // Type or member is obsolete

		[Fact]
		public void ParentSetAppliesBindableObjectResourceBindingContextWithoutListener()
		{
			var resourceLabel = new Label();
			var parent = new ContentView
			{
				BindingContext = "PARENT-CONTEXT",
				Resources = new ResourceDictionary {
					{ "resource-label", resourceLabel },
				}
			};
			var view = new BindableResourceView();
			view.SetDynamicResource(BindableResourceView.ResourceProperty, "resource-label");

			view.Parent = parent;

			Assert.Same(resourceLabel, view.Resource);
			Assert.Equal("PARENT-CONTEXT", resourceLabel.BindingContext);
		}

		[Fact]
		public void NonBindableResourceValuesDoNotAllocateBindableResourceTracking()
		{
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "foo");
			var parent = new ContentView { Resources = new ResourceDictionary { { "foo", "FOO" } }, Content = label };

			parent.Resources["foo"] = "BAR";

			Assert.Equal("BAR", label.Text);
			var field = typeof(Element).GetField("_bindableResources", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
			Assert.Null(field.GetValue(label));
			Assert.Null(field.GetValue(parent));
		}

		[Fact]
		public void ClearedResourcesDoesNotClearValues()
		{
			var layout0 = new ContentView { Resources = new ResourceDictionary { { "foo", "FOO" } } };
			var label = new Label();
			label.SetDynamicResource(Label.TextProperty, "foo");
			layout0.Content = label;

			Assert.Equal("FOO", label.Text);

			layout0.Resources.Clear();
			Assert.Equal("FOO", label.Text);
		}

		[Fact]
		//Issue 2608
		public void ResourcesCanBeChanged()
		{
			var label = new Label();
			label.BindingContext = new MockViewModel();
			label.SetBinding(Label.TextProperty, "Text", BindingMode.TwoWay);
			label.SetDynamicResource(Label.TextProperty, "foo");
			label.Resources = new ResourceDictionary { { "foo", "FOO" } };

			Assert.Equal("FOO", label.Text);

			label.Resources["foo"] = "BAR";

			Assert.Equal("BAR", label.Text);
		}

		[Fact]
		public void FallbackToApplicationCurrent()
		{
			Application.Current.Resources = new ResourceDictionary { { "foo", "FOO" } };

			var label = new Label();
			label.BindingContext = new MockViewModel();
			label.SetBinding(Label.TextProperty, "Text", BindingMode.TwoWay);
			label.SetDynamicResource(Label.TextProperty, "foo");

			Assert.Equal("FOO", label.Text);
		}

		[Fact]
		public void ManyDynamicResourcesTrackRegistrationChangesAfterParentRefresh()
		{
			var parentResources = new ResourceDictionary();
			for (var i = 0; i < 20; i++)
				parentResources.Add("unrelated" + i, "UNRELATED");
			for (var i = 0; i < ManyResourceView.Properties.Length; i++)
				parentResources.Add("k" + i, "P1-" + i);
			parentResources.Add("late", "P1-late");
			parentResources.Add("vs", "P1-vs");
			var parent1 = new ContentView { Resources = parentResources };
			var parent2 = new ContentView { Resources = new ResourceDictionary { { "k3", "P2-3" }, { "k9", "P2-9" }, { "vs", "P2-vs" } } };

			var view = new ManyResourceView();
			for (var i = 0; i < 9; i++)
				view.SetDynamicResource(ManyResourceView.Properties[i], "k" + i);

			view.Parent = parent1;
			for (var i = 0; i < 9; i++)
				Assert.Equal("P1-" + i, view.Get(i));

			// Registrations made after the element has refreshed from its parent must keep tracking.
			view.SetDynamicResource(ManyResourceView.Properties[9], "k9");
			view.SetDynamicResource(ManyResourceView.Properties[0], "late");
			view.SetDynamicResource(ManyResourceView.Properties[2], "vs", SetterSpecificity.VisualStateSetter);
			view.RemoveDynamicResource(ManyResourceView.Properties[1]);
			Assert.Equal("P1-9", view.Get(9));
			Assert.Equal("P1-late", view.Get(0));
			Assert.Equal("P1-vs", view.Get(2));

			parentResources["k9"] = "P1-9b";
			parentResources["late"] = "P1-late-b";
			parentResources["k0"] = "P1-0b";
			parentResources["k1"] = "P1-1b";
			parentResources["k2"] = "P1-2b";
			parentResources["vs"] = "P1-vs-b";
			Assert.Equal("P1-9b", view.Get(9));
			Assert.Equal("P1-late-b", view.Get(0));
			Assert.Equal("P1-1", view.Get(1));
			Assert.Equal("P1-vs-b", view.Get(2));

			view.RemoveDynamicResource(ManyResourceView.Properties[2], SetterSpecificity.VisualStateSetter);
			parentResources["vs"] = "P1-vs-c";
			Assert.Equal("P1-vs-b", view.Get(2));

			view.Parent = parent2;
			Assert.Equal("P2-3", view.Get(3));
			Assert.Equal("P2-9", view.Get(9));
			Assert.Equal("P1-4", view.Get(4));
			Assert.Equal("P1-1", view.Get(1));
		}

		class ManyResourceView : View
		{
			public static readonly BindableProperty[] Properties = CreateProperties();

			static BindableProperty[] CreateProperties()
			{
				var properties = new BindableProperty[10];
				for (var i = 0; i < properties.Length; i++)
					properties[i] = BindableProperty.Create("P" + i, typeof(string), typeof(ManyResourceView));
				return properties;
			}

			public string Get(int index) => (string)GetValue(Properties[index]);
		}

		class DynamicResourceOrderView : View
		{
			public static readonly BindableProperty FirstProperty = BindableProperty.Create(nameof(First), typeof(string), typeof(DynamicResourceOrderView), default(string),
				propertyChanged: (bindable, oldValue, newValue) => ((DynamicResourceOrderView)bindable).Changes.Add((string)newValue));

			public static readonly BindableProperty SecondProperty = BindableProperty.Create(nameof(Second), typeof(string), typeof(DynamicResourceOrderView), default(string),
				propertyChanged: (bindable, oldValue, newValue) => ((DynamicResourceOrderView)bindable).Changes.Add((string)newValue));

			public IList<string> Changes { get; } = new List<string>();

			public string First => (string)GetValue(FirstProperty);

			public string Second => (string)GetValue(SecondProperty);
		}

		class BindableResourceView : View
		{
			public static readonly BindableProperty ResourceProperty = BindableProperty.Create(nameof(Resource), typeof(object), typeof(BindableResourceView));

			public object Resource => GetValue(ResourceProperty);
		}

		[Fact]
		public void VisualStateDynamicResourceDoesNotDestroyTheStylesRegistration()
		{
			Application.Current.Resources = new ResourceDictionary
			{
				{ "EnabledColor", Colors.Blue },
				{ "DisabledColor", Colors.Gray },
			};

			var style = new Style(typeof(Button));
			style.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = new DynamicResource("EnabledColor") });

			var disabled = new VisualState { Name = "Disabled" };
			disabled.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = new DynamicResource("DisabledColor") });

			var group = new VisualStateGroup { Name = "CommonStates" };
			group.States.Add(new VisualState { Name = "Normal" });
			group.States.Add(disabled);
			style.Setters.Add(new Setter { Property = VisualStateManager.VisualStateGroupsProperty, Value = new VisualStateGroupList { group } });

			var button = new Button { Style = style };
			Application.Current.MainPage = new ContentPage { Content = button };

			Assert.Equal(Colors.Blue, button.BackgroundColor);

			VisualStateManager.GoToState(button, "Disabled");
			Assert.Equal(Colors.Gray, button.BackgroundColor);

			VisualStateManager.GoToState(button, "Normal");
			Assert.Equal(Colors.Blue, button.BackgroundColor);

			// The style's registration must survive the state, so a later change to the resource
			// still reaches the element.
			Application.Current.Resources["EnabledColor"] = Colors.Red;
			Assert.Equal(Colors.Red, button.BackgroundColor);
		}

		// Regression tests for https://github.com/dotnet/maui/issues/37540
		// SetDynamicResource did not update a property that already had a manually-set local value.

		[Fact]
		public void SetDynamicResourceOverridesPriorManualValue()
		{
			var label = new Label();
			label.Text = "Manual"; // manual value set first

			Application.Current.Resources = new ResourceDictionary { { "textKey", "FromResource" } };
			label.SetDynamicResource(Label.TextProperty, "textKey");

			Assert.Equal("FromResource", label.Text);
		}

		[Fact]
		public void SetDynamicResourceViaIDynamicResourceHandlerOverridesPriorManualValue()
		{
			// Exercises the same path used by XAML-compiled {DynamicResource} markup extensions.
			var label = new Label();
			label.Text = "Manual"; // manual value set first

			Application.Current.Resources = new ResourceDictionary { { "textKey", "FromResource" } };
			((IDynamicResourceHandler)label).SetDynamicResource(Label.TextProperty, "textKey");

			Assert.Equal("FromResource", label.Text);
		}

		[Fact]
		public void SetDynamicResourceKeepsDynamicResourceSpecificityAfterOverridingManualValue()
		{
			// After SetDynamicResource wins over a stale manual value, a later manual SetValue
			// must still be able to override it (i.e. the resolved value must not be permanently
			// re-tagged as a manual value with equal priority to future manual assignments).
			var label = new Label();
			label.Text = "Manual";

			Application.Current.Resources = new ResourceDictionary { { "textKey", "FromResource" } };
			label.SetDynamicResource(Label.TextProperty, "textKey");
			Assert.Equal("FromResource", label.Text);

			label.Text = "ManualAgain";
			Assert.Equal("ManualAgain", label.Text);
		}

		[Fact]
		public void AmbientResourceChangeDoesNotOverrideLaterManualValueAfterSetDynamicResource()
		{
			// A subsequent ambient ResourceDictionary change for the same key must not clobber a
			// manual value that was set *after* SetDynamicResource ran.
			var label = new Label();
			label.Text = "Manual";

			Application.Current.Resources = new ResourceDictionary { { "textKey", "FromResource" } };
			label.SetDynamicResource(Label.TextProperty, "textKey");
			Assert.Equal("FromResource", label.Text);

			label.Text = "ManualAgain";
			Assert.Equal("ManualAgain", label.Text);

			Application.Current.Resources = new ResourceDictionary { { "textKey", "FromResourceUpdated" } };
			Assert.Equal("ManualAgain", label.Text);
		}

		[Fact]
		public void SetDynamicResourceDoesNotExposeIntermediateDefaultValue()
		{
			var label = new Label { Text = "Manual" };
			var observedValues = new List<string>();
			label.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Label.Text))
					observedValues.Add(label.Text);
			};

			Application.Current.Resources = new ResourceDictionary { { "textKey", "FromResource" } };
			label.SetDynamicResource(Label.TextProperty, "textKey");

			Assert.Equal(new[] { "FromResource" }, observedValues);
		}

		[Fact]
		public void ManualValueSetDuringDynamicResourceChangeWins()
		{
			var label = new Label { Text = "Manual" };
			var updateFromCallback = true;

			label.PropertyChanging += (_, args) =>
			{
				if (args.PropertyName == nameof(Label.Text) && updateFromCallback)
				{
					updateFromCallback = false;
					label.Text = "FromCallback";
				}
			};

			Application.Current.Resources = new ResourceDictionary { { "textKey", "FromResource" } };

			label.SetDynamicResource(Label.TextProperty, "textKey");

			Assert.Equal("FromCallback", label.Text);
		}

		[Fact]
		public void UnresolvedDynamicResourceRetainsLocalValueUntilResourceIsAvailable()
		{
			var label = new Label { Text = "Manual" };

			label.SetDynamicResource(Label.TextProperty, "textKey");

			Assert.Equal("Manual", label.Text);

			label.Resources["textKey"] = "FromResource";

			Assert.Equal("FromResource", label.Text);
		}

		[Fact]
		public void UnresolvedDynamicResourceDoesNotOverrideNewerManualValue()
		{
			var label = new Label { Text = "Manual" };

			label.SetDynamicResource(Label.TextProperty, "textKey");
			label.Text = "ManualAgain";

			label.Resources["textKey"] = "FromResource";

			Assert.Equal("ManualAgain", label.Text);
		}

		[Fact]
		public void DynamicResourceReplacesLocalValue()
		{
			var label = new Label
			{
				Text = "LOCAL",
				Resources = new ResourceDictionary
				{
					{ "foo", "RESOURCE" }
				}
			};

			// The dynamic resource should replace the old local value.
			label.SetDynamicResource(Label.TextProperty, "foo");

			Assert.Equal("RESOURCE", label.Text);

			// A newer local value should replace the dynamic resource.
			label.Text = "NEW LOCAL";

			// Updating the resource must not replace that newer local value.
			label.Resources["foo"] = "UPDATED RESOURCE";

			Assert.Equal("NEW LOCAL", label.Text);
		}

		[Fact]
		public void StyleDynamicResourceFallsBackToUpdatedValueAfterManualOverrideIsCleared()
		{
			var label = new Label
			{
				Resources = new ResourceDictionary { { "textKey", "FromResource" } },
				Style = new Style(typeof(Label))
				{
					Setters =
					{
						new Setter { Property = Label.TextProperty, Value = new DynamicResource("textKey") }
					}
				}
			};

			label.Text = "Manual";
			label.Resources["textKey"] = "UpdatedResource";
			Assert.Equal("Manual", label.Text);

			label.ClearValue(Label.TextProperty);

			Assert.Equal("UpdatedResource", label.Text);
		}

		[Fact]
		public void StyleDynamicResourceFallsBackToUpdatedValueAfterBindingIsRemoved()
		{
			var viewModel = new MockViewModel { Text = "FromBinding" };
			var label = new Label
			{
				BindingContext = viewModel,
				Resources = new ResourceDictionary { { "textKey", "FromResource" } },
				Style = new Style(typeof(Label))
				{
					Setters =
					{
						new Setter { Property = Label.TextProperty, Value = new DynamicResource("textKey") }
					}
				}
			};

			label.SetBinding(Label.TextProperty, nameof(MockViewModel.Text));
			label.Resources["textKey"] = "UpdatedResource";
			Assert.Equal("FromBinding", label.Text);

			label.RemoveBinding(Label.TextProperty);
			label.ClearValue(Label.TextProperty, SetterSpecificity.FromBinding);

			Assert.Equal("UpdatedResource", label.Text);
		}

		[Fact]
		public void ManualValueSetDuringTwoWayBindingApplicationRemovesDynamicResource()
		{
			var viewModel = new MockViewModel { Text = "FromBinding" };
			var label = new Label
			{
				BindingContext = viewModel,
				Resources = new ResourceDictionary { { "textKey", "FromResource" } }
			};
			var converter = new ManualValueDuringBindingConverter(() => label.Text = "Manual");
			label.SetBinding(Label.TextProperty, new Binding(nameof(MockViewModel.Text), BindingMode.TwoWay, converter: converter));
			label.SetDynamicResource(Label.TextProperty, "textKey");

			converter.SetManualValue = true;
			label.Resources["textKey"] = "UpdatedResource";

			Assert.Equal("Manual", label.Text);
			label.Resources["textKey"] = "LaterResource";
			Assert.Equal("Manual", label.Text);
		}

		[Fact]
		public void VisualStateOverridePreservesDynamicResourceFallback()
		{
			var label = new Label
			{
				Resources = new ResourceDictionary { { "textKey", "FromResource" } }
			};
			label.SetDynamicResource(Label.TextProperty, "textKey");
			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList
			{
				new VisualStateGroup
				{
					States =
					{
						new VisualState { Name = "Normal" },
						new VisualState
						{
							Name = "Active",
							Setters = { new Setter { Property = Label.TextProperty, Value = "FromVisualState" } }
						}
					}
				}
			});

			VisualStateManager.GoToState(label, "Active");
			label.Resources["textKey"] = "UpdatedResource";
			Assert.Equal("FromVisualState", label.Text);

			VisualStateManager.GoToState(label, "Normal");

			Assert.Equal("UpdatedResource", label.Text);
		}

		[Fact]
		public void TriggerOverridePreservesDynamicResourceFallback()
		{
			var label = new Label
			{
				Resources = new ResourceDictionary { { "textKey", "FromResource" } }
			};
			label.SetDynamicResource(Label.TextProperty, "textKey");
			label.Triggers.Add(new Trigger(typeof(Label))
			{
				Property = Label.IsEnabledProperty,
				Value = false,
				Setters = { new Setter { Property = Label.TextProperty, Value = "FromTrigger" } }
			});

			label.IsEnabled = false;
			label.Resources["textKey"] = "UpdatedResource";
			Assert.Equal("FromTrigger", label.Text);

			label.IsEnabled = true;

			Assert.Equal("UpdatedResource", label.Text);
		}

		[Fact]
		public void ManualValueSurvivesResourceUpdateUnderActiveVisualState()
		{
			var label = new Label
			{
				Resources = new ResourceDictionary { { "textKey", "FromResource" } }
			};
			label.SetDynamicResource(Label.TextProperty, "textKey");
			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList
			{
				new VisualStateGroup
				{
					States =
					{
						new VisualState { Name = "Normal" },
						new VisualState
						{
							Name = "Active",
							Setters = { new Setter { Property = Label.TextProperty, Value = "FromVisualState" } }
						}
					}
				}
			});

			VisualStateManager.GoToState(label, "Active");
			label.Text = "Manual";
			label.Resources["textKey"] = "UpdatedResource";
			VisualStateManager.GoToState(label, "Normal");

			Assert.Equal("Manual", label.Text);
		}

		[Fact]
		public void ManualValueSurvivesResourceUpdateUnderActiveTrigger()
		{
			var label = new Label
			{
				Resources = new ResourceDictionary { { "textKey", "FromResource" } }
			};
			label.SetDynamicResource(Label.TextProperty, "textKey");
			label.Triggers.Add(new Trigger(typeof(Label))
			{
				Property = Label.IsEnabledProperty,
				Value = false,
				Setters = { new Setter { Property = Label.TextProperty, Value = "FromTrigger" } }
			});

			label.IsEnabled = false;
			label.Text = "Manual";
			label.Resources["textKey"] = "UpdatedResource";
			label.IsEnabled = true;

			Assert.Equal("Manual", label.Text);
		}

		[Fact]
		public void ClearValueFallsBackToLastDynamicResourceValueAfterManualOverride()
		{
			var label = new Label
			{
				Resources = new ResourceDictionary { { "textKey", "FromResource" } }
			};
			label.SetDynamicResource(Label.TextProperty, "textKey");
			label.Text = "Manual";
			label.Resources["textKey"] = "UpdatedResource";

			label.ClearValue(Label.TextProperty);

			Assert.Equal("FromResource", label.Text);
		}

		[Fact]
		public void RemoveDynamicResourceRetainsValueAndStopsUpdates()
		{
			var label = new Label
			{
				Resources = new ResourceDictionary { { "textKey", "FromResource" } }
			};
			label.SetDynamicResource(Label.TextProperty, "textKey");

			label.RemoveDynamicResource(Label.TextProperty);
			label.Resources["textKey"] = "UpdatedResource";

			Assert.Equal("FromResource", label.Text);
		}

		[Fact]
		public void SharedDynamicResourceKeepsNotificationOrderWhenPropertyIsRegisteredAgain()
		{
			var label = new Label();
			label.Resources["shared"] = "old";
			label.SetDynamicResource(Label.TextProperty, "shared");
			label.SetDynamicResource(Label.FontFamilyProperty, "shared");
			label.RemoveDynamicResource(Label.TextProperty);
			label.SetDynamicResource(Label.TextProperty, "shared");

			var fontFamilyAtTextChange = new List<string>();
			label.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Label.Text))
					fontFamilyAtTextChange.Add(label.FontFamily);
			};

			label.Resources["shared"] = "new";

			Assert.Equal(new[] { "old" }, fontFamilyAtTextChange);
			Assert.Equal("new", label.Text);
			Assert.Equal("new", label.FontFamily);
		}

		[Fact]
		public void ManyDynamicResourcesKeepTrackingAfterRemovingSome()
		{
			var properties = new BindableProperty[12];
			var element = new MockBindable { Resources = new ResourceDictionary() };
			for (var i = 0; i < properties.Length; i++)
			{
				properties[i] = BindableProperty.Create($"P{i}", typeof(string), typeof(MockBindable));
				element.Resources[$"key{i}"] = $"v{i}";
				element.SetDynamicResource(properties[i], $"key{i}");
			}

			for (var i = 0; i < properties.Length; i += 3)
				element.RemoveDynamicResource(properties[i]);

			for (var i = 0; i < properties.Length; i++)
				element.Resources[$"key{i}"] = $"updated{i}";

			for (var i = 0; i < properties.Length; i++)
				Assert.Equal(i % 3 == 0 ? $"v{i}" : $"updated{i}", element.GetValue(properties[i]));

			element.SetDynamicResource(properties[0], "key1");
			Assert.Equal("updated1", element.GetValue(properties[0]));
		}

		sealed class ManualValueDuringBindingConverter : IValueConverter
		{
			readonly Action _setManualValue;

			public ManualValueDuringBindingConverter(Action setManualValue)
			{
				_setManualValue = setManualValue;
			}

			public bool SetManualValue { get; set; }

			public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
			{
				if (!SetManualValue)
					return value;

				SetManualValue = false;
				_setManualValue();
				return "Manual";
			}

			public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
				=> value;
		}
	}
}