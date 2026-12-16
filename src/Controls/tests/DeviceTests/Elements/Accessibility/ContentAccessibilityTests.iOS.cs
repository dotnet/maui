using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using ContentView = Microsoft.Maui.Controls.ContentView;
using Items = Microsoft.Maui.Controls.Handlers.Items;
using Items2 = Microsoft.Maui.Controls.Handlers.Items2;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests;

[CollectionDefinition(nameof(ContentAccessibilityTests), DisableParallelization = true)]
public class ContentAccessibilityTestCollection
{
}

[Category(TestCategory.Accessibility)]
[Collection(nameof(ContentAccessibilityTests))]
public class ContentAccessibilityTests : ControlsHandlerTestBase, IDisposable
{
	readonly bool _previousContentHierarchy = RuntimeFeature.IsAccessibilityContentHierarchyEnabled;
	readonly bool _previousDirectActivation = RuntimeFeature.IsAccessibilityDirectActivationEnabled;

	public ContentAccessibilityTests()
	{
		AppContext.SetSwitch(RuntimeFeature.AccessibilityContentHierarchySwitch, true);
		AppContext.SetSwitch(RuntimeFeature.AccessibilityDirectActivationSwitch, true);
	}

	protected override MauiAppBuilder ConfigureBuilder(MauiAppBuilder builder)
	{
		// The base fixture overrides the default Window handler with its stub.
		builder.ConfigureMauiHandlers(static handlers => handlers.AddControlsHandlers());
		builder.ConfigureEffects(static effects => effects.Add<SiblingAccessibilityEffect, SiblingAccessibilityPlatformEffect>());
		return base.ConfigureBuilder(builder);
	}

	public void Dispose()
	{
		AppContext.SetSwitch(RuntimeFeature.AccessibilityContentHierarchySwitch, _previousContentHierarchy);
		AppContext.SetSwitch(RuntimeFeature.AccessibilityDirectActivationSwitch, _previousDirectActivation);
	}

	[Fact]
	public Task WithoutOptInContentKeepsItsLegacySummary() =>
		InvokeOnMainThreadAsync(() =>
		{
			AppContext.SetSwitch(RuntimeFeature.AccessibilityContentHierarchySwitch, false);

			var summary = new ContentView { Content = new Label { Text = "$10" } };
			SemanticProperties.SetDescription(summary, "Balance: ten dollars");
			SemanticProperties.SetHint(summary, "Account balance");
			var nativeSummary = CreateHandler<ContentViewHandler>(summary).PlatformView;
			Assert.True(nativeSummary.IsAccessibilityElement);
			Assert.Equal("Balance: ten dollars", nativeSummary.AccessibilityLabel);
			Assert.Equal("Account balance", nativeSummary.AccessibilityHint);
		});

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public Task LayoutKeepsLegacyAccessibilityActivation(bool primaryFirst, bool hasLongPress) =>
		InvokeOnMainThreadAsync(() =>
		{
			AppContext.SetSwitch(RuntimeFeature.AccessibilityContentHierarchySwitch, false);
			AppContext.SetSwitch(RuntimeFeature.AccessibilityDirectActivationSwitch, false);

			var secondary = new TapGestureRecognizer { Buttons = ButtonsMask.Secondary };
			var primary = new TapGestureRecognizer();
			var anotherPrimary = new TapGestureRecognizer();
			int primaryTaps = 0;
			int otherTaps = 0;
			primary.Tapped += (_, _) => primaryTaps++;
			anotherPrimary.Tapped += (_, _) => otherTaps++;
			var layout = new Grid
			{
				GestureRecognizers = { primaryFirst ? primary : secondary, primaryFirst ? secondary : primary, anotherPrimary },
			};
			if (hasLongPress)
				layout.GestureRecognizers.Add(new LongPressGestureRecognizer());
			SemanticProperties.SetHint(layout, "Activate actions");

			var native = CreateHandler<LayoutHandler>(layout).PlatformView;
			Assert.True(native.IsAccessibilityElement);
			Assert.Equal(primaryFirst || hasLongPress, (native.AccessibilityTraits & UIAccessibilityTrait.Button) == UIAccessibilityTrait.Button);
			if (primaryFirst)
			{
				Assert.True(Assert.IsType<Func<bool>>(native.AccessibilityActivateCallback)());
			}
			else if (hasLongPress)
			{
				var callback = Assert.IsType<Func<bool>>(native.AccessibilityActivateCallback);
				Assert.False(callback());
				secondary.NumberOfTapsRequired = 2;
				Assert.True(callback());
				secondary.NumberOfTapsRequired = 1;
				Assert.False(callback());
			}
			else
			{
				Assert.Null(native.AccessibilityActivateCallback);
			}
			Assert.Equal(primaryFirst || hasLongPress ? 1 : 0, primaryTaps);
			Assert.Equal(0, otherTaps);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task DirectActivationIsIndependentOfTheContentHierarchy(bool directActivation) =>
		InvokeOnMainThreadAsync(() =>
		{
			AppContext.SetSwitch(RuntimeFeature.AccessibilityContentHierarchySwitch, !directActivation);
			AppContext.SetSwitch(RuntimeFeature.AccessibilityDirectActivationSwitch, directActivation);
			var action = new Border { Content = new Label { Text = "Action" }, GestureRecognizers = { new TapGestureRecognizer() } };
			SemanticProperties.SetDescription(action, "Action");
			var nativeAction = CreateHandler<BorderHandler>(action).PlatformView;
			Assert.True(nativeAction.IsAccessibilityElement);
			Assert.Equal(directActivation, nativeAction.AccessibilityActivateCallback is not null);
		});

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public Task TapCountUpdatesDirectActivationWithContentHierarchyDisabled(bool directActivation, bool wrapped) =>
		InvokeOnMainThreadAsync(() =>
		{
			AppContext.SetSwitch(RuntimeFeature.AccessibilityContentHierarchySwitch, false);
			AppContext.SetSwitch(RuntimeFeature.AccessibilityDirectActivationSwitch, directActivation);
			var tap = new TapGestureRecognizer { NumberOfTapsRequired = 2 };
			int taps = 0;
			tap.Tapped += (_, _) => taps++;
			var action = new Border { Content = new Label { Text = "Action" }, GestureRecognizers = { tap } };
			if (wrapped)
				action.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) };
			SemanticProperties.SetDescription(action, "Action");
			var handler = CreateHandler<BorderHandler>(action);
			var native = handler.PlatformView;
			var touchView = wrapped ? Assert.IsType<WrapperView>(handler.ContainerView) : (UIView)native;
			var nativeTap = Assert.IsAssignableFrom<UITapGestureRecognizer>(Assert.Single(
				touchView.GestureRecognizers!, gesture => gesture is UITapGestureRecognizer));

			Assert.Null(native.AccessibilityActivateCallback);
			tap.NumberOfTapsRequired = 1;
			Assert.Equal((nuint)1, nativeTap.NumberOfTapsRequired);
			if (directActivation)
				Assert.True(Assert.IsType<Func<bool>>(native.AccessibilityActivateCallback)());
			else
				Assert.Null(native.AccessibilityActivateCallback);
			Assert.Equal(directActivation ? 1 : 0, taps);
			tap.NumberOfTapsRequired = 2;
			Assert.Equal((nuint)2, nativeTap.NumberOfTapsRequired);
			Assert.Null(native.AccessibilityActivateCallback);
		});

	[Fact]
	public Task TapCountChangeDoesNotRestoreGesturesAfterSemanticsDetachesHandler() =>
		InvokeOnMainThreadAsync(() =>
		{
			var tap = new TapGestureRecognizer();
			var border = new Border { Content = new BoxView(), GestureRecognizers = { tap } };
			SemanticProperties.SetDescription(border, "Action");
			var mapper = new PropertyMapper<IBorderView, IBorderHandler>(BorderHandler.Mapper);
			bool detach = false;
			mapper.AppendToMapping(nameof(IView.Semantics), (_, view) =>
			{
				if (detach)
					view.Handler = null;
			});
			var handler = new BorderHandler(mapper);
			InitializeViewHandler(border, handler, MauiContext);
			var native = handler.PlatformView;
			Assert.Single(native.GestureRecognizers!, gesture => gesture is UITapGestureRecognizer);

			detach = true;
			tap.NumberOfTapsRequired = 2;

			Assert.Null(border.Handler);
			Assert.DoesNotContain(native.GestureRecognizers ?? Array.Empty<UIGestureRecognizer>(),
				gesture => gesture is UITapGestureRecognizer);
		});

	[Fact]
	public async Task RadioButtonWithoutSemanticTextKeepsNativeAccessibility()
	{
		var radio = new RadioButton { IsChecked = true };
		var handler = await CreateHandlerAsync<RadioButtonHandler>(radio);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.Equal("1", handler.PlatformView.AccessibilityValue);
		});
	}

	[Fact]
	public Task AncestorRoleUsesFinalRendererIsVisibleCallbackState() =>
		InvokeOnMainThreadAsync(() =>
		{
			var inner = new BoxView { IsVisible = false };
			var renderer = CreateHandler<CallbackExcludingRenderer>(inner);
			var outer = new ContentView { Content = inner };
			SemanticProperties.SetDescription(outer, "Actions");
			var handler = CreateHandler<ContentViewHandler>(outer);
			var native = Assert.IsAssignableFrom<UILabel>(((IElementHandler)renderer).PlatformView);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.True(native.IsAccessibilityElement);

			renderer.ExcludeOnProperty = nameof(VisualElement.IsVisible);
			inner.IsVisible = true;
			Assert.False(native.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ContentRoleVisitsExplicitProviderOnceWhenItReferencesItself(bool deep) =>
		InvokeOnMainThreadAsync(() =>
		{
			var childHandler = CreateHandler<LayoutHandler>(new Grid());
			var container = childHandler.PlatformView;
			UIView wrapper = container;
			if (deep)
			{
				for (int i = 0; i < 34; i++)
				{
					var next = new UIView();
					wrapper.AddSubview(next);
					wrapper = next;
				}
			}

			var provider = new CountedAccessibilityView();
			wrapper.AddSubview(provider);
			using var key = new Foundation.NSString("accessibilityElements");
			using var action = new UIButton { IsAccessibilityElement = true };
			provider.AddSubview(action);
			using var elements = Foundation.NSArray.FromNSObjects(provider, action);
			provider.SetValueForKey(elements, key);
			try
			{
				provider.HiddenReads = 0;
				Assert.True(Microsoft.Maui.Platform.SemanticExtensions.IsAccessibleSubtree(childHandler, container));
				Assert.Equal(1, provider.HiddenReads);
			}
			finally
			{
				provider.SetValueForKey(null, key);
			}
		});

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public Task ContentRoleKeepsTraversalBeyondTheNativeSubviewScanLimit(bool hasAccessibleChild, bool beyondLimit) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new BoxView
			{
				AutomationId = beyondLimit
					? (hasAccessibleChild ? "VeryDeepAction" : "VeryDeepDecorative")
					: (hasAccessibleChild ? "DeepAction" : null),
			};
			CreateHandler<DeepNativeWrapperHandler>(child);
			var parent = new Border { Content = child };
			SemanticProperties.SetDescription(parent, "Actions");
			var native = CreateHandler<BorderHandler>(parent).PlatformView;

			Assert.Equal(!hasAccessibleChild, native.IsAccessibilityElement);
			Assert.Equal(hasAccessibleChild, native.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public Task DeepBranchUpdatesParentSummaryOnlyWhenItHasAnAccessibleLeaf(bool hasAccessibleChild, bool changeVisibility) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new BoxView { AutomationId = hasAccessibleChild ? "DeepActionUnderGrid" : "DeepDecorative" };
			CreateHandler<DeepNativeWrapperHandler>(child);
			var parent = new Border { Content = new Grid { child } };
			SemanticProperties.SetDescription(parent, "Actions");
			var native = CreateHandler<BorderHandler>(parent).PlatformView;

			Assert.Equal(!hasAccessibleChild, native.IsAccessibilityElement);
			if (changeVisibility)
				child.IsVisible = false;
			else
				child.Opacity = 0;
			Assert.True(native.IsAccessibilityElement);
			if (changeVisibility)
				child.IsVisible = true;
			else
				child.Opacity = 1;
			Assert.Equal(!hasAccessibleChild, native.IsAccessibilityElement);
			Assert.Equal(hasAccessibleChild, native.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public Task BroadDeepNativeTreeGroupsOnlyWhenItContainsAnAccessibleLeaf(bool hasAccessibleChild, bool usesExplicitElements) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new BoxView
			{
				AutomationId = usesExplicitElements
					? (hasAccessibleChild ? "BroadExplicitAction" : "BroadExplicitDecorative")
					: (hasAccessibleChild ? "BroadDeepAction" : "BroadDeepDecorative"),
			};
			CreateHandler<DeepNativeWrapperHandler>(child);
			var parent = new Border { Content = child };
			SemanticProperties.SetDescription(parent, "Summary");
			var native = CreateHandler<BorderHandler>(parent).PlatformView;

			Assert.Equal(!hasAccessibleChild, native.IsAccessibilityElement);
			Assert.Equal(hasAccessibleChild, native.ShouldGroupAccessibilityChildren);
		});

	sealed class DeepNativeWrapperHandler : ViewHandler<IView, UIView>
	{
		public DeepNativeWrapperHandler() : base(ViewMapper)
		{
		}

		protected override UIView CreatePlatformView()
		{
			var root = new UIView();
			var wrapper = root;
			// The Grid cases need one fewer wrapper to reach the same depth.
			int wrappers = VirtualView?.AutomationId switch
			{
				"DeepDecorative" or "DeepActionUnderGrid" => 30,
				"VeryDeepAction" or "VeryDeepDecorative" or "BroadDeepAction" or "BroadDeepDecorative"
					or "BroadExplicitAction" or "BroadExplicitDecorative" => 34,
				_ => 31,
			};
			for (int i = 0; i < wrappers; i++)
			{
				var next = new UIView();
				wrapper.AddSubview(next);
				wrapper = next;
			}
			if (VirtualView?.AutomationId is "DeepAction" or "DeepActionUnderGrid" or "VeryDeepAction")
				wrapper.AddSubview(new UIButton { IsAccessibilityElement = true });
			else if (VirtualView?.AutomationId is "DeepDecorative" or "VeryDeepDecorative")
				wrapper.AddSubview(new UIView { IsAccessibilityElement = false });
			else if (VirtualView?.AutomationId is "BroadDeepAction" or "BroadDeepDecorative" or "BroadExplicitAction" or "BroadExplicitDecorative")
			{
				for (int i = 0; i < 512; i++)
					wrapper.AddSubview(new UIView { IsAccessibilityElement = false });
				wrapper.AddSubview(VirtualView.AutomationId is "BroadDeepAction" or "BroadExplicitAction"
					? new UIButton { IsAccessibilityElement = true } : new UIView { IsAccessibilityElement = false });
				if (VirtualView.AutomationId is "BroadExplicitAction" or "BroadExplicitDecorative")
				{
					using var key = new Foundation.NSString("accessibilityElements");
					using var elements = Foundation.NSArray.FromNSObjects(wrapper.Subviews);
					if (VirtualView.AutomationId == "BroadExplicitDecorative")
						wrapper.AddSubview(new UIButton { IsAccessibilityElement = true });
					wrapper.SetValueForKey(elements, key);
				}
			}
			return root;
		}
	}

	[Fact]
	public async Task AccessibleGesturesChangeContentAccessibilityRole()
	{
		var border = new Border { Content = new Button { Text = "Child action" } };
		SemanticProperties.SetDescription(border, "Actions");
		var handler = await CreateHandlerAsync<CountingBorderHandler>(border);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			border.GestureRecognizers.Add(new PanGestureRecognizer());
			SemanticProperties.SetDescription(border, "More actions");
			Assert.False(handler.PlatformView.IsAccessibilityElement);

			var tap = new TapGestureRecognizer();
			border.GestureRecognizers.Add(tap);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
			Assert.True((handler.PlatformView.AccessibilityTraits & UIAccessibilityTrait.Button) != 0);
			int semanticsUpdates = handler.SemanticsUpdates;
			tap.NumberOfTapsRequired = 2;
			Assert.Equal(semanticsUpdates + 1, handler.SemanticsUpdates);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True((handler.PlatformView.AccessibilityTraits & UIAccessibilityTrait.Button) == 0);
			tap.NumberOfTapsRequired = 1;
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			tap.Buttons = ButtonsMask.Secondary;
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			Assert.False((handler.PlatformView.AccessibilityTraits & UIAccessibilityTrait.Button) != 0);
			tap.Buttons = ButtonsMask.Primary;
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
			Assert.True((handler.PlatformView.AccessibilityTraits & UIAccessibilityTrait.Button) != 0);
			border.GestureRecognizers.Remove(tap);
			Assert.False(handler.PlatformView.IsAccessibilityElement);

			var longPress = new LongPressGestureRecognizer();
			border.GestureRecognizers.Add(longPress);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
			Assert.True((handler.PlatformView.AccessibilityTraits & UIAccessibilityTrait.Button) != 0);
			border.GestureRecognizers.Remove(longPress);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
		});
	}

	[Fact]
	public async Task DecorativeContentKeepsParentDescriptionFocusable()
	{
		var view = new ContentView { Content = new BoxView() };
		SemanticProperties.SetDescription(view, "Decorative swatch");
		var handler = await CreateHandlerAsync<ContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.Equal("Decorative swatch", handler.PlatformView.AccessibilityLabel);
		});
	}

	[Fact]
	public async Task ReplacingContentRemapsAccessibilityRole()
	{
		var border = new Border();
		SemanticProperties.SetDescription(border, "Actions");
		var handler = await CreateHandlerAsync<BorderHandler>(border);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			border.Content = new Button { Text = "Child action" };
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			border.Content = null;
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
			Assert.Equal("Actions", handler.PlatformView.AccessibilityLabel);
		});
	}

	[Fact]
	public async Task ContentRoleUsesFinalMappedContent()
	{
		var view = new ContentView { Content = new Button { Text = "Initial action" } };
		SemanticProperties.SetDescription(view, "Actions");
		var handler = await CreateHandlerAsync<DecorativeContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			view.Content = new BoxView();
			view.Content = new Button { Text = "Replaced action" };
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
			Assert.Equal("Actions", handler.PlatformView.AccessibilityLabel);
		});
	}

	sealed class DecorativeContentViewHandler : ViewHandler<IContentView, Microsoft.Maui.Platform.ContentView>, IContentViewHandler
	{
		public DecorativeContentViewHandler() : base(CreateMapper())
		{
		}

		IContentView IContentViewHandler.VirtualView => VirtualView!;
		Microsoft.Maui.Platform.ContentView IContentViewHandler.PlatformView => PlatformView!;

		protected override Microsoft.Maui.Platform.ContentView CreatePlatformView() => new()
		{
			CrossPlatformLayout = VirtualView,
			View = VirtualView,
		};

		static PropertyMapper<IContentView, IContentViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
			mapper.AppendToMapping(nameof(IContentView.Content), (handler, _) =>
			{
				foreach (var subview in handler.PlatformView.Subviews)
					subview.RemoveFromSuperview();
				handler.PlatformView.AddSubview(new UIView());
			});
			return mapper;
		}
	}

	[Fact]
	public async Task BorderRoleUsesFinalMappedContent()
	{
		var border = new Border { Content = new BoxView() };
		SemanticProperties.SetDescription(border, "Actions");
		var handler = await CreateHandlerAsync<DecorativeBorderHandler>(border);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			border.Content = new Button { Text = "Replaced action" };
			Assert.False(Assert.Single(handler.PlatformView.Subviews).IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task LaterBulkMappingSupersedesContentRole(bool finalRole) =>
		InvokeOnMainThreadAsync(() =>
		{
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
			mapper.AppendToMapping(nameof(IContentView.Content), (handler, _) => handler.PlatformView.IsAccessibilityElement = !finalRole);
			mapper["FinalContentRole"] = (handler, _) => handler.PlatformView.IsAccessibilityElement = finalRole;
			var view = new ContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(view, "Summary");

			var handler = new ContentViewHandler(mapper);
			InitializeViewHandler(view, handler, MauiContext);
			var native = handler.PlatformView;

			Assert.Equal("Summary", native.AccessibilityLabel);
			Assert.Equal(finalRole, native.IsAccessibilityElement);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ContentMapperCanExcludeFallbackFocusStop(bool initiallyDecorative) =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = ContentViewHandler.Mapper;
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(original);
			mapper.AppendToMapping(nameof(IContentView.Content), (handler, view) =>
			{
				if (view.Content is BoxView)
					handler.PlatformView.IsAccessibilityElement = false;
			});
			bool? overrideOnReinclusion = null;
			mapper.AppendToMapping(AutomationProperties.ExcludedWithChildrenProperty.PropertyName, (handler, view) =>
			{
				if (overrideOnReinclusion is { } role && view is ContentView owner && AutomationProperties.GetExcludedWithChildren(owner) == false)
					handler.PlatformView.IsAccessibilityElement = role;
			});
			ContentViewHandler.Mapper = mapper;
			try
			{
				var view = new ContentView { Content = initiallyDecorative ? new BoxView() : new Button { Text = "Action" } };
				SemanticProperties.SetDescription(view, "Actions");
				var handler = CreateHandler<ContentViewHandler>(view);
				if (!initiallyDecorative)
				{
					Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
					view.Content = new BoxView();
				}

				Assert.False(handler.PlatformView.IsAccessibilityElement);
				Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);

				AutomationProperties.SetExcludedWithChildren(view.Content, true);
				Assert.False(handler.PlatformView.IsAccessibilityElement);
				AutomationProperties.SetExcludedWithChildren(view.Content, false);
				Assert.False(handler.PlatformView.IsAccessibilityElement);

				AutomationProperties.SetExcludedWithChildren(view, true);
				Assert.True(handler.PlatformView.AccessibilityElementsHidden);
				Assert.False(handler.PlatformView.IsAccessibilityElement);
				AutomationProperties.SetExcludedWithChildren(view, false);
				Assert.False(handler.PlatformView.AccessibilityElementsHidden);
				Assert.False(handler.PlatformView.IsAccessibilityElement);
				Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);

				var decorativeChild = new BoxView();
				view.Content = new Grid { decorativeChild };
				AutomationProperties.SetExcludedWithChildren(decorativeChild, true);
				Assert.True(handler.PlatformView.IsAccessibilityElement);

				overrideOnReinclusion = false;
				AutomationProperties.SetExcludedWithChildren(view, true);
				AutomationProperties.SetExcludedWithChildren(view, false);
				Assert.False(handler.PlatformView.AccessibilityElementsHidden);
				Assert.False(handler.PlatformView.IsAccessibilityElement);
				Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
				overrideOnReinclusion = null;
				AutomationProperties.SetExcludedWithChildren(view, true);
				AutomationProperties.SetExcludedWithChildren(view, false);
				Assert.True(handler.PlatformView.IsAccessibilityElement);

				var reusedView = new ContentView { Content = new BoxView() };
				SemanticProperties.SetDescription(reusedView, "Reused actions");
				var native = handler.PlatformView;
				((IElementHandler)handler).SetVirtualView(reusedView);
				Assert.Same(native, handler.PlatformView);
				Assert.Equal("Reused actions", native.AccessibilityLabel);
				Assert.False(native.IsAccessibilityElement);

				overrideOnReinclusion = true;
				AutomationProperties.SetExcludedWithChildren(reusedView, false);
				Assert.True(native.IsAccessibilityElement);
				Assert.False(native.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				ContentViewHandler.Mapper = original;
			}
		});

	sealed class DecorativeBorderHandler : BorderHandler
	{
		public DecorativeBorderHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IBorderView, IBorderHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IBorderView, IBorderHandler>(Mapper);
			mapper.AppendToMapping(nameof(IBorderView.Content), (handler, _) =>
			{
				foreach (var subview in handler.PlatformView.Subviews)
					subview.RemoveFromSuperview();
				handler.PlatformView.AddSubview(new UIView());
			});
			return mapper;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ScrollViewRoleUsesFinalMappedContent(bool replaceMapping)
	{
		var scrollView = new ScrollView
		{
			AutomationId = replaceMapping ? "ReplaceContent" : "AppendContent",
			Content = new Button { AutomationId = "HiddenAction", Text = "Initial action" },
		};
		SemanticProperties.SetDescription(scrollView, "Actions");
		var handler = await CreateHandlerAsync<CustomizedScrollViewHandler>(scrollView);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.True(handler.PlatformView.GetContentView()?.AccessibilityElementsHidden);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			scrollView.Content = new Button { Text = "Visible action" };
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			scrollView.Content = new Button { AutomationId = "HiddenAction", Text = "Replaced action" };
			Assert.True(handler.PlatformView.GetContentView()?.AccessibilityElementsHidden);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
			Assert.Equal("Actions", handler.PlatformView.AccessibilityLabel);
		});
	}

	sealed class CustomizedScrollViewHandler : ScrollViewHandler
	{
		public CustomizedScrollViewHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IScrollView, IScrollViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IScrollView, IScrollViewHandler>(Mapper);
			mapper.ModifyMapping(nameof(IScrollView.Content), (handler, scrollView, next) =>
			{
				if (scrollView.AutomationId == "ReplaceContent")
				{
					handler.PlatformView.GetContentView()?.RemoveFromSuperview();
					handler.PlatformView.AddSubview(new UIView { Tag = MauiScrollView.ContentTag, IsAccessibilityElement = true });
				}
				else
				{
					next?.Invoke(handler, scrollView);
				}

				if (handler.PlatformView.GetContentView() is { } content)
					content.AccessibilityElementsHidden = scrollView.PresentedContent?.AutomationId == "HiddenAction";
				if (scrollView.PresentedContent is BoxView)
					handler.PlatformView.IsAccessibilityElement = false;
			});
			return mapper;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ScrollViewContentReplacementStopsWhenChildSemanticsChangesContent(bool clearContent) =>
		InvokeOnMainThreadAsync(() =>
		{
			var scrollView = new ScrollView { Content = new BoxView() };
			var replacement = clearContent ? null : new BoxView();
			var child = new ReentrantSemanticsContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Child");
			var handler = new MeasureTrackingScrollViewHandler();
			RegisterPostBulkChildSemantics(() =>
			{
				scrollView.Content = replacement;
				((MeasureTrackingScrollView)handler.PlatformView).MeasureInvalidated = false;
			});
			InitializeViewHandler(scrollView, handler, MauiContext);
			var native = Assert.IsType<MeasureTrackingScrollView>(handler.PlatformView);

			scrollView.Content = child;

			Assert.Same(replacement, scrollView.Content);
			if (replacement is null)
			{
				Assert.Null(native.GetContentView());
				Assert.True(native.MeasureInvalidated);
			}
			else
				Assert.Same(Assert.IsAssignableFrom<UIView>(replacement.Handler?.PlatformView), native.GetContentView());
			Assert.Null(Assert.IsAssignableFrom<UIView>(child.Handler?.PlatformView).Superview);
		});

	sealed class MeasureTrackingScrollViewHandler : ScrollViewHandler
	{
		protected override UIScrollView CreatePlatformView() => new MeasureTrackingScrollView();
	}

	sealed class MeasureTrackingScrollView : MauiScrollView, IPlatformMeasureInvalidationController
	{
		public bool MeasureInvalidated { get; set; }

		bool IPlatformMeasureInvalidationController.InvalidateMeasure(bool isPropagating)
		{
			MeasureInvalidated = true;
			SetNeedsLayout();
			return false;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ScrollViewContentMapperCanExcludeFallbackFocusStop(bool initiallyDecorative)
	{
		var scrollView = new ScrollView { Content = initiallyDecorative ? new BoxView() : new Button { Text = "Action" } };
		SemanticProperties.SetDescription(scrollView, "Actions");
		var handler = await CreateHandlerAsync<CustomizedScrollViewHandler>(scrollView);

		await InvokeOnMainThreadAsync(() =>
		{
			if (!initiallyDecorative)
			{
				Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
				scrollView.Content = new BoxView();
			}

			Assert.Equal("Actions", handler.PlatformView.AccessibilityLabel);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	[Fact]
	public Task ScrollViewContentReplacementStopsWhenChildSemanticsDisconnectsHandler() =>
		InvokeOnMainThreadAsync(() =>
		{
			var scrollView = new ScrollView { Content = new BoxView() };
			var child = new ReentrantSemanticsContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Child");
			RegisterPostBulkChildSemantics(() => scrollView.Handler = null);
			var handler = CreateHandler<ScrollViewHandler>(scrollView);
			var native = handler.PlatformView;

			scrollView.Content = child;

			Assert.Null(scrollView.Handler);
			Assert.Null(((IElementHandler)handler).PlatformView);
			Assert.Null(native.GetContentView());
			Assert.Null(Assert.IsAssignableFrom<UIView>(child.Handler?.PlatformView).Superview);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RefreshViewDetachesOldContentBeforeCreatingReplacementHandler(bool useHierarchy)
	{
		AppContext.SetSwitch(RuntimeFeature.AccessibilityContentHierarchySwitch, useHierarchy);
		AppContext.SetSwitch(RuntimeFeature.AccessibilityDirectActivationSwitch, false);

		var oldContent = new BoxView();
		var refreshView = new RefreshView { Content = oldContent, WidthRequest = 120, HeightRequest = 120 };
		await CreateHandlerAndAddToWindow<RefreshViewHandler>(refreshView, handler =>
		{
			var oldNative = Assert.IsAssignableFrom<UIView>(oldContent.Handler?.PlatformView);
			var replacement = new BoxView();
			bool oldContentDetached = false;
			bool? detachedWhenHandlerChanged = null;
			using var callback = new AccessibilityWindowCallbackView { OnDetach = () => oldContentDetached = true };
			oldNative.AddSubview(callback);
			Assert.NotNull(callback.Window);
			Assert.Null(replacement.Handler);
			replacement.HandlerChanged += (_, _) => detachedWhenHandlerChanged ??= oldContentDetached;

			refreshView.Content = replacement;

			Assert.True(detachedWhenHandlerChanged);
			Assert.Null(oldNative.Superview);
			Assert.Same(handler.PlatformView, Assert.IsAssignableFrom<UIView>(replacement.Handler?.PlatformView).Superview);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task RefreshViewInitialContentMappingKeepsReentrantContent(bool clearContent) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ReentrantSemanticsContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Child");
			var refreshView = new RefreshView { Content = child };
			var replacement = clearContent ? null : new BoxView();
			RegisterPostBulkChildSemantics(() => refreshView.Content = replacement);

			var native = CreateHandler<RefreshViewHandler>(refreshView).PlatformView;

			Assert.Same(replacement, refreshView.Content);
			Assert.Null(Assert.IsAssignableFrom<UIView>(child.Handler?.PlatformView).Superview);
			if (replacement is null)
				Assert.Empty(native.Subviews);
			else
				Assert.Same(Assert.IsAssignableFrom<UIView>(replacement.Handler?.PlatformView), Assert.Single(native.Subviews));
		});

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public Task SwipeHostInitialContentMappingKeepsReentrantContent(bool swipeItem, bool clearContent) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ReentrantSemanticsContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Child");
			var replacement = clearContent ? null : new BoxView();
			UIView native;
			if (swipeItem)
			{
				var host = new SwipeItemView { Content = child };
				RegisterPostBulkChildSemantics(() => host.Content = replacement);
				native = CreateHandler<SwipeItemViewHandler>(host).PlatformView;
				Assert.Same(replacement, host.Content);
			}
			else
			{
				var host = new SwipeView { Content = child };
				RegisterPostBulkChildSemantics(() => host.Content = replacement);
				native = CreateHandler<SwipeViewHandler>(host).PlatformView;
				Assert.Same(replacement, host.Content);
			}

			if (replacement is not null)
				Assert.Same(Assert.IsAssignableFrom<UIView>(replacement.Handler?.PlatformView), Assert.Single(native.Subviews));
			else if (swipeItem)
				Assert.Empty(native.Subviews);
			else
				Assert.IsType<UIView>(Assert.Single(native.Subviews));
			Assert.Null(Assert.IsAssignableFrom<UIView>(child.Handler?.PlatformView).Superview);
		});

	[Fact]
	public Task CoreRefreshViewRefreshesAncestorAfterContentAppend() =>
		InvokeOnMainThreadAsync(() =>
		{
			var refresh = new CoreRefreshView { Content = new Button { Text = "Initial action" } };
			var refreshHandler = CreateHandler<CustomizedRefreshViewHandler>(refresh);
			var host = new ContentView { Content = refresh };
			SemanticProperties.SetDescription(host, "Actions");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.Same(refreshHandler, refresh.Handler);
			Assert.False(nativeHost.IsAccessibilityElement);

			refresh.Content = new Button { AutomationId = "HiddenAction", Text = "Replaced action" };
			refreshHandler.UpdateValue(nameof(IRefreshView.Content));
			Assert.True(Assert.Single(refreshHandler.PlatformView.Subviews).AccessibilityElementsHidden);
			Assert.True(nativeHost.IsAccessibilityElement);
			Assert.False(nativeHost.ShouldGroupAccessibilityChildren);

			refresh.Content = new Button { Text = "Restored action" };
			refreshHandler.UpdateValue(nameof(IRefreshView.Content));
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task RefreshViewContentMapperCanExcludeFallbackFocusStop() =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = RefreshViewHandler.Mapper;
			var mapper = new PropertyMapper<IRefreshView, IRefreshViewHandler>(original);
			mapper.AppendToMapping(nameof(IRefreshView.Content), (handler, view) =>
			{
				if (view.Content is BoxView)
					handler.PlatformView.IsAccessibilityElement = false;
			});
			RefreshViewHandler.Mapper = mapper;
			try
			{
				var view = new RefreshView { Content = new Button { Text = "Action" } };
				SemanticProperties.SetDescription(view, "Actions");
				var handler = CreateHandler<RefreshViewHandler>(view);
				Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

				view.Content = new BoxView();

				Assert.False(handler.PlatformView.IsAccessibilityElement);
				Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				RefreshViewHandler.Mapper = original;
			}
		});

	sealed class CoreRefreshView : View, IRefreshView
	{
		public IView Content { get; set; } = null!;
		public bool IsRefreshing { get; set; }
		public Paint? RefreshColor => null;
	}

	sealed class CustomizedRefreshViewHandler : RefreshViewHandler
	{
		public CustomizedRefreshViewHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IRefreshView, IRefreshViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IRefreshView, IRefreshViewHandler>(Mapper);
			mapper.AppendToMapping(nameof(IRefreshView.Content), (handler, view) =>
				Assert.Single(handler.PlatformView.Subviews).AccessibilityElementsHidden = view.Content.AutomationId == "HiddenAction");
			return mapper;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task LayoutAddRefreshesAncestorAfterEffectiveCommand(bool replaceMapping)
	{
		var layout = new Grid { AutomationId = replaceMapping ? "ReplaceAdd" : "AppendAdd" };
		var view = new ContentView { Content = layout };
		SemanticProperties.SetDescription(view, "Actions");
		var layoutHandler = await CreateHandlerAsync<ExcludingLayoutHandler>(layout);
		var handler = await CreateHandlerAsync<CountingContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Same(layoutHandler, layout.Handler);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			var count = handler.SemanticsUpdates;
			layout.Add(new Button { Text = "Action" });
			Assert.Equal(!replaceMapping, Assert.Single(layoutHandler.PlatformView.Subviews).AccessibilityElementsHidden);
			Assert.Equal(!replaceMapping, handler.PlatformView.IsAccessibilityElement);
			Assert.Equal(count + 1, handler.SemanticsUpdates);
		});
	}

	[Fact]
	public Task LayoutAddOfDecorativeViewRefreshesRoleAfterCustomAddCommand() =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var layout = new VerticalStackLayout { sibling };
			var commands = new CommandMapper<ILayout, ILayoutHandler>(LayoutHandler.CommandMapper);
			commands.AppendToMapping(nameof(ILayoutHandler.Add), (_, _, _) => nativeSibling.IsAccessibilityElement = true);
			var layoutHandler = new LayoutHandler(commandMapper: commands);
			layoutHandler.SetMauiContext(MauiContext);
			layout.Handler = layoutHandler;
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<ContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			layout.Add(new BoxView());
			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	sealed class ExcludingLayoutHandler : LayoutHandler
	{
		public ExcludingLayoutHandler() : base(commandMapper: CreateCommandMapper())
		{
		}

		static CommandMapper<ILayout, ILayoutHandler> CreateCommandMapper()
		{
			var mapper = new CommandMapper<ILayout, ILayoutHandler>(CommandMapper);
			mapper.ModifyMapping(nameof(ILayoutHandler.Add), (handler, layout, args, next) =>
			{
				if (layout.AutomationId == "ReplaceAdd" && args is LayoutHandlerUpdate replacement)
				{
					handler.PlatformView.AddSubview(replacement.View.ToPlatform(handler.MauiContext!));
					return;
				}

				next?.Invoke(handler, layout, args);
				if (args is LayoutHandlerUpdate update && update.View.Handler?.PlatformView is UIView child)
					child.AccessibilityElementsHidden = true;
			});
			return mapper;
		}
	}

	[Fact]
	public Task CustomLayoutRemoveRefreshesAncestorAfterCommand() =>
		InvokeOnMainThreadAsync(() =>
		{
			var layout = new Grid();
			var layoutHandler = CreateHandler<InterfaceLayoutHandler>(layout);
			var button = new Button { Text = "Action" };
			layout.Add(button);
			var view = new ContentView { Content = layout };
			SemanticProperties.SetDescription(view, "Actions");
			var native = CreateHandler<ContentViewHandler>(view).PlatformView;
			Assert.Same(layoutHandler, layout.Handler);
			Assert.False(native.IsAccessibilityElement);

			layout.Remove(button);

			Assert.Empty(layoutHandler.PlatformView!.Subviews);
			Assert.True(native.IsAccessibilityElement);
			Assert.False(native.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task DecorativeLayoutRemoveRefreshesRoleAfterCustomCommand() =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var decoration = new BoxView();
			var layout = new VerticalStackLayout { sibling, decoration };
			var commands = new CommandMapper<ILayout, ILayoutHandler>(LayoutHandler.CommandMapper);
			commands.AppendToMapping(nameof(ILayoutHandler.Remove), (_, _, _) => nativeSibling.IsAccessibilityElement = true);
			var layoutHandler = new LayoutHandler(commandMapper: commands);
			layoutHandler.SetMauiContext(MauiContext);
			layoutHandler.SetVirtualView(layout);
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(nativeHost.IsAccessibilityElement);

			layout.Remove(decoration);

			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	sealed class InterfaceLayoutHandler : ViewHandler<ILayout, LayoutView>, ILayoutHandler
	{
		public InterfaceLayoutHandler() : base(LayoutHandler.Mapper, LayoutHandler.CommandMapper)
		{
		}

		ILayout ILayoutHandler.VirtualView => VirtualView!;
		LayoutView ILayoutHandler.PlatformView => PlatformView!;
		protected override LayoutView CreatePlatformView() => new() { CrossPlatformLayout = VirtualView };
		public void Add(IView view) => PlatformView!.AddSubview(view.ToPlatform(MauiContext!));
		public void Remove(IView view) => view.ToPlatform().RemoveFromSuperview();
		public void Clear() => throw new NotSupportedException();
		public void Insert(int index, IView view) => throw new NotSupportedException();
		public void Update(int index, IView view) => throw new NotSupportedException();
		public void UpdateZIndex(IView view) => throw new NotSupportedException();
	}

	[Fact]
	public async Task NestedVisibilityAndChildMutationsRemapAccessibilityRole()
	{
		var button = new Button { Text = "Child action" };
		var layout = new VerticalStackLayout { Children = { button } };
		var border = new Border { Content = layout };
		SemanticProperties.SetDescription(border, "Actions");
		var handler = await CreateHandlerAsync<BorderHandler>(border);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			button.IsVisible = false;
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			button.IsVisible = true;
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			button.Opacity = 0;
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			button.Opacity = 1;
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			layout.Clear();
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			layout.Add(button);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
		});
	}

	[Fact]
	public Task HidingNestedDecorativeLayoutsDoesNotRepeatedlyProbeTheirLeaf() =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new BoxView();
			var nativeChild = CreateHandler<CountedAccessibilityHandler>(child).PlatformView!;
			var layout = new Grid { child };
			for (int i = 0; i < 24; i++)
				layout = new Grid { layout };

			var parent = new ContentView { Content = layout };
			SemanticProperties.SetDescription(parent, "Items");
			var handler = CreateHandler<ContentViewHandler>(parent);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			nativeChild.HiddenReads = 0;
			layout.IsVisible = false;

			Assert.InRange(nativeChild.HiddenReads, 1, 8);
			Assert.True(nativeChild.Hidden);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			nativeChild.HiddenReads = 0;
			layout.IsVisible = true;

			Assert.InRange(nativeChild.HiddenReads, 1, 8);
			Assert.False(nativeChild.Hidden);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
		});

	[Fact]
	public async Task RevealingPopulatedLayoutRefreshesContentHostOnce()
	{
		var layout = new Grid();
		for (int i = 0; i < 16; i++)
			layout.Add(new BoxView());
		var inner = new ContentView { Content = new Button { Text = "Action" } };
		SemanticProperties.SetDescription(inner, "Inner actions");
		var parent = new Grid { layout, inner };
		var view = new ContentView { Content = parent };
		SemanticProperties.SetDescription(view, "Actions");
		var handler = await CreateHandlerAsync<CountingContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			var nativeInner = Assert.IsAssignableFrom<UIView>(inner.Handler?.PlatformView);
			Assert.True(nativeInner.ShouldGroupAccessibilityChildren);
			var count = handler.SemanticsUpdates;
			parent.IsVisible = false;
			Assert.Equal(count + 1, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.True(nativeInner.IsAccessibilityElement);
			parent.IsVisible = true;
			Assert.Equal(count + 2, handler.SemanticsUpdates);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(nativeInner.ShouldGroupAccessibilityChildren);
		});
	}

	[Fact]
	public async Task BindableLayoutPopulationRefreshesContentHostOnce()
	{
		var layout = new VerticalStackLayout();
		BindableLayout.SetItemTemplate(layout, new DataTemplate(() => new Button { Text = "Action" }));
		var view = new ContentView { Content = layout };
		SemanticProperties.SetDescription(view, "Actions");
		var handler = await CreateHandlerAsync<CountingContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			var count = handler.SemanticsUpdates;
			BindableLayout.SetItemsSource(layout, new int[16]);
			Assert.Equal(16, layout.Children.Count);
			Assert.Equal(count + 1, handler.SemanticsUpdates);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	[Fact]
	public async Task BindableLayoutRangeAddRefreshesContentHostOnce()
	{
		var items = new RangeObservableCollection();
		var layout = new VerticalStackLayout();
		BindableLayout.SetItemTemplate(layout, new DataTemplate(() => new Button { Text = "Action" }));
		BindableLayout.SetItemsSource(layout, items);
		var view = new ContentView { Content = layout };
		SemanticProperties.SetDescription(view, "Actions");
		var handler = await CreateHandlerAsync<CountingContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			var count = handler.SemanticsUpdates;
			items.AddRange(new[] { 1, 2, 3 });
			Assert.Equal(3, layout.Children.Count);
			Assert.Equal(count + 1, handler.SemanticsUpdates);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	[Theory]
	[InlineData(DecorationWrapper.None, false, false)]
	[InlineData(DecorationWrapper.ContentView, false, false)]
	[InlineData(DecorationWrapper.DerivedContentView, false, false)]
	[InlineData(DecorationWrapper.Border, false, false)]
	[InlineData(DecorationWrapper.Grid, false, false)]
	[InlineData(DecorationWrapper.GridWithBorder, false, false)]
	[InlineData(DecorationWrapper.BorderWithGrid, false, false)]
	[InlineData(DecorationWrapper.GridWithBorderWithGrid, false, false)]
	[InlineData(DecorationWrapper.None, true, false)]
	[InlineData(DecorationWrapper.GridWithBorderWithGrid, true, false)]
	[InlineData(DecorationWrapper.None, false, true)]
	public Task BindableLayoutDecorativeChangesDoNotProbeExistingChildren(DecorationWrapper wrapper, bool clipped, bool rectangle) =>
		InvokeOnMainThreadAsync(() =>
		{
			var items = new ObservableCollection<int>();
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var layout = new VerticalStackLayout();
			BindableLayout.SetItemTemplateSelector(layout, new IncrementalAccessibilityTemplateSelector(sentinel, wrapper, clipped, rectangle));
			BindableLayout.SetItemsSource(layout, items);
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);

			items.Add(0);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			nativeSentinel.HiddenReads = 0;
			int updates = handler.SemanticsUpdates;
			for (int i = 1; i <= 32; i++)
			{
				items.Add(i);
				Assert.True(handler.PlatformView.IsAccessibilityElement);
			}
			Assert.Equal(33, layout.Count);
			var stockDecoration = layout[32];
			while (stockDecoration is ILayout or IContentView)
				stockDecoration = stockDecoration is ILayout wrapperLayout
					? wrapperLayout[0]
					: Assert.IsAssignableFrom<IView>(((IContentView)stockDecoration).PresentedContent);
			ShapeViewHandler stockHandler = rectangle
				? Assert.IsType<Controls.Handlers.RectangleHandler>(stockDecoration.Handler)
				: Assert.IsType<Controls.Handlers.BoxViewHandler>(stockDecoration.Handler);
			if (clipped)
			{
				var nativeWrapper = Assert.IsType<WrapperView>(stockHandler.ContainerView);
				Assert.Same(nativeWrapper, stockHandler.PlatformView!.Superview);
			}
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			Assert.Equal(updates, handler.SemanticsUpdates);

			var decoration = layout[32] switch
			{
				Grid outer when outer[0] is Border { Content: Grid inner } => inner,
				Grid grid => grid,
				Border { Content: Grid grid } => grid,
				_ => null,
			};
			if (decoration is not null)
			{
				var action = new Button { Text = "Nested action" };
				decoration.Add(action);
				Assert.False(handler.PlatformView.IsAccessibilityElement);
				Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
				decoration.Remove(action);
				Assert.True(handler.PlatformView.IsAccessibilityElement);
				Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
			}

			updates = handler.SemanticsUpdates;
			items.Add(-1);
			Assert.Equal(updates + 1, handler.SemanticsUpdates);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			items.RemoveAt(items.Count - 1);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);

			nativeSentinel.HiddenReads = 0;
			updates = handler.SemanticsUpdates;
			while (items.Count > 1)
				items.RemoveAt(items.Count - 1);

			Assert.Single(layout);
			var remaining = Assert.Single(((LayoutView)layout.Handler!.PlatformView!).Subviews);
			if (wrapper == DecorationWrapper.None)
				Assert.Same(nativeSentinel, remaining);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
		});

	[Theory]
	[InlineData("Excluded")]
	[InlineData("Hidden")]
	[InlineData("ClippedHidden")]
	[InlineData("Transparent")]
	[InlineData("Leaf")]
	public Task BindableLayoutInaccessibleLabelsDoNotRefreshAncestorAccessibilityRole(string exclusion) =>
		InvokeOnMainThreadAsync(() =>
		{
			var items = new ObservableCollection<bool>();
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var boundLayout = new VerticalStackLayout();
			BindableLayout.SetItemTemplate(boundLayout, new DataTemplate(() =>
			{
				var label = new Label { Text = "Item" };
				if (exclusion == "ClippedHidden")
					label.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) };

				switch (exclusion)
				{
					case "Hidden":
					case "ClippedHidden":
						label.SetBinding(VisualElement.IsVisibleProperty, new Binding("."));
						break;
					case "Transparent":
						label.Opacity = 0;
						break;
					case "Excluded":
						AutomationProperties.SetExcludedWithChildren(label, true);
						break;
					case "Leaf":
						AutomationProperties.SetIsInAccessibleTree(label, false);
						break;
					default:
						throw new ArgumentOutOfRangeException(nameof(exclusion), exclusion, null);
				}
				return label;
			}));
			BindableLayout.SetItemsSource(boundLayout, items);
			var host = new ContentView { Content = new VerticalStackLayout { sentinel, boundLayout } };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			nativeSentinel.HiddenReads = 0;
			var updates = handler.SemanticsUpdates;
			for (int i = 0; i < 32; i++)
			{
				items.Add(false);
				Assert.Equal(updates, handler.SemanticsUpdates);
			}
			Assert.Equal(32, boundLayout.Count);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			nativeSentinel.HiddenReads = 0;
			for (int i = items.Count - 1; i > 0; i--)
			{
				items.RemoveAt(i);
				Assert.Equal(updates, handler.SemanticsUpdates);
			}
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			var label = Assert.IsType<Label>(Assert.Single(boundLayout.Children));
			var nativeLabel = Assert.IsType<MauiLabel>(label.Handler?.PlatformView);
			var nativeRoot = exclusion == "ClippedHidden"
				? Assert.IsType<WrapperView>(Assert.IsType<LabelHandler>(label.Handler).ContainerView)
				: null;
			if (nativeRoot is not null)
			{
				Assert.Same(boundLayout.Handler?.PlatformView, nativeRoot.Superview);
				Assert.True(nativeRoot.Hidden);
			}
			Assert.Equal(exclusion is "Hidden" or "ClippedHidden", nativeLabel.Hidden);
			Assert.Equal(exclusion == "Excluded", nativeLabel.AccessibilityElementsHidden);
			Assert.Equal(exclusion == "Transparent" ? 0d : 1d, (double)nativeLabel.Alpha);
			if (exclusion == "Leaf")
				Assert.False(nativeLabel.IsAccessibilityElement);
			Assert.Equal(updates, handler.SemanticsUpdates);

			switch (exclusion)
			{
				case "Hidden":
				case "ClippedHidden":
					items[0] = true;
					Assert.Same(label, Assert.Single(boundLayout.Children));
					break;
				case "Transparent":
					label.Opacity = 1;
					Assert.Equal(1d, (double)nativeLabel.Alpha);
					break;
				case "Excluded":
					AutomationProperties.SetExcludedWithChildren(label, false);
					break;
				case "Leaf":
					AutomationProperties.SetIsInAccessibleTree(label, true);
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(exclusion), exclusion, null);
			}
			Assert.Same(label, Assert.Single(boundLayout.Children));
			Assert.False(nativeLabel.Hidden);
			if (nativeRoot is not null)
				Assert.False(nativeRoot.Hidden);
			Assert.False(nativeLabel.AccessibilityElementsHidden);
			if (exclusion == "Leaf")
				Assert.True(nativeLabel.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			items.RemoveAt(0);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task EmptyStockContentViewExclusionsDoNotRefreshAncestorAccessibilityRole() =>
		InvokeOnMainThreadAsync(() =>
		{
			var layout = new VerticalStackLayout();
			for (int i = 0; i < 32; i++)
				layout.Add(new ContentView());
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			int updates = handler.SemanticsUpdates;

			foreach (ContentView child in layout)
				AutomationProperties.SetExcludedWithChildren(child, true);
			foreach (ContentView child in layout)
				AutomationProperties.SetExcludedWithChildren(child, false);

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData("Button", false)]
	[InlineData("GridButton", false)]
	[InlineData("ContentButton", false)]
	[InlineData("BorderButton", false)]
	[InlineData("Image", false)]
	[InlineData("Image", true)]
	[InlineData("SourcedImage", false)]
	[InlineData("SourcedImage", true)]
	[InlineData("ClippedImage", false)]
	[InlineData("ClippedImage", true)]
	[InlineData("Entry", false)]
	[InlineData("ClippedEntry", false)]
	[InlineData("Picker", false)]
	[InlineData("Picker", true)]
	[InlineData("ClippedPicker", false)]
	[InlineData("ClippedPicker", true)]
	[InlineData("DatePicker", false)]
	[InlineData("DatePicker", true)]
	[InlineData("ClippedDatePicker", false)]
	[InlineData("TimePicker", false)]
	[InlineData("TimePicker", true)]
	[InlineData("ClippedTimePicker", false)]
	[InlineData("Editor", false)]
	[InlineData("Editor", true)]
	[InlineData("Switch", false)]
	[InlineData("Switch", true)]
	[InlineData("CheckBox", false)]
	[InlineData("CheckBox", true)]
	[InlineData("ClippedCheckBox", false)]
	[InlineData("RadioButton", false)]
	[InlineData("RadioButton", true)]
	[InlineData("ClippedRadioButton", false)]
	[InlineData("ClippedRadioButton", true)]
	[InlineData("Slider", false)]
	[InlineData("Slider", true)]
	[InlineData("ClippedSlider", false)]
	[InlineData("ProgressBar", false)]
	[InlineData("ProgressBar", true)]
	[InlineData("ClippedProgressBar", false)]
	[InlineData("ClippedProgressBar", true)]
	[InlineData("ActivityIndicator", false)]
	[InlineData("ActivityIndicator", true)]
	[InlineData("ClippedActivityIndicator", false)]
	[InlineData("ClippedActivityIndicator", true)]
	[InlineData("ImageButton", false)]
	[InlineData("ImageButton", true)]
	[InlineData("SourcedImageButton", false)]
	[InlineData("SourcedImageButton", true)]
	[InlineData("Stepper", false)]
	[InlineData("Stepper", true)]
	[InlineData("RefreshView", false)]
	[InlineData("RefreshView", true)]
	public Task BindableLayoutExcludedStockItemsDoNotRescanAncestorAndRecoverTheirRole(string control, bool transparent) =>
		InvokeOnMainThreadAsync(() =>
		{
			var items = new ObservableCollection<bool>();
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var boundLayout = new VerticalStackLayout();
			BindableLayout.SetItemTemplate(boundLayout, new DataTemplate(() =>
			{
				VisualElement templateItem = control switch
				{
					"Image" => new Image(),
					"SourcedImage" => new Image { Source = "red.png" },
					"ClippedImage" => new Image
					{
						Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) },
					},
					"Entry" => new Entry { Placeholder = "Action" },
					"ClippedEntry" => new Entry
					{
						Placeholder = "Action",
						Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) },
					},
					"Picker" => new Picker { Title = "Action" },
					"ClippedPicker" => new Picker
					{
						Title = "Action",
						Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) },
					},
					"DatePicker" => new DatePicker(),
					"ClippedDatePicker" => new DatePicker
					{
						Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) },
					},
					"TimePicker" => new TimePicker(),
					"ClippedTimePicker" => new TimePicker
					{
						Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) },
					},
					"Editor" => new Editor { Text = "Action" },
					"Switch" => new Switch(),
					"RadioButton" => new RadioButton { Content = "Action" },
					"ClippedRadioButton" => new RadioButton
					{
						Content = "Action",
						Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) },
					},
					"CheckBox" => new CheckBox(),
					"ClippedCheckBox" => new CheckBox
					{
						Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) },
					},
					"Slider" => new Slider(),
					"ProgressBar" => new ProgressBar { Progress = 0.5 },
					"ClippedProgressBar" => new ProgressBar
					{
						Progress = 0.5,
						Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) },
					},
					"ActivityIndicator" => new ActivityIndicator { IsRunning = true },
					"ClippedActivityIndicator" => new ActivityIndicator
					{
						IsRunning = true,
						Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) },
					},
					"ImageButton" => new ImageButton(),
					"SourcedImageButton" => new ImageButton { Source = "red.png" },
					"Stepper" => new Stepper(),
					"RefreshView" => new RefreshView { Content = new BoxView() },
					"ClippedSlider" => new Slider
					{
						Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) },
					},
					_ => new Button { Text = "Action" },
				};
				if (templateItem is ActivityIndicator)
					SemanticProperties.SetDescription(templateItem, "Loading");
				else if (templateItem is Image)
					SemanticProperties.SetDescription(templateItem, "Image item");
				else if (templateItem is CheckBox)
					SemanticProperties.SetDescription(templateItem, "CheckBox item");
				else if (templateItem is ProgressBar)
					SemanticProperties.SetDescription(templateItem, "Progress item");
				else if (templateItem is RefreshView)
					SemanticProperties.SetDescription(templateItem, "Refresh item");
				if (transparent)
					templateItem.Opacity = 0;
				else
					templateItem.SetBinding(VisualElement.IsVisibleProperty, new Binding("."));
				return control switch
				{
					"GridButton" => new Grid { templateItem },
					"ContentButton" => new ContentView { Content = templateItem },
					"BorderButton" => new Border { Content = templateItem },
					_ => templateItem,
				};
			}));
			BindableLayout.SetItemsSource(boundLayout, items);
			var host = new ContentView { Content = new VerticalStackLayout { sentinel, boundLayout } };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			if (control == "SourcedImage")
			{
				var warmup = CreateHandler<ImageHandler>(new Image { Source = "red.png" });
				Assert.NotNull(warmup.PlatformView.Image);
			}
			else if (control == "SourcedImageButton")
			{
				var warmup = CreateHandler<ImageButtonHandler>(new ImageButton { Source = "red.png" });
				Assert.NotNull(warmup.PlatformView.ImageForState(UIControlState.Normal));
			}

			nativeSentinel.HiddenReads = 0;
			int updates = handler.SemanticsUpdates;
			for (int i = 0; i < 32; i++)
			{
				items.Add(false);
				Assert.Equal(updates, handler.SemanticsUpdates);
			}

			Assert.Equal(32, boundLayout.Count);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var templateRoot = boundLayout[0];
			var item = control switch
			{
				"GridButton" => Assert.IsType<Grid>(templateRoot).Children[0],
				"ContentButton" => Assert.IsType<ContentView>(templateRoot).Content,
				"BorderButton" => Assert.IsType<Border>(templateRoot).Content,
				_ => templateRoot,
			};
			Assert.NotNull(item);
			var itemHandler = Assert.IsAssignableFrom<IViewHandler>(item.Handler);
			UIView nativeItem = control switch
			{
				"Image" or "SourcedImage" or "ClippedImage" => Assert.IsType<MauiImageView>(Assert.IsType<ImageHandler>(itemHandler).PlatformView),
				"Entry" or "ClippedEntry" => Assert.IsType<MauiTextField>(Assert.IsType<EntryHandler>(itemHandler).PlatformView),
				"Picker" or "ClippedPicker" => Assert.IsType<MauiPicker>(Assert.IsType<PickerHandler>(itemHandler).PlatformView),
#if MACCATALYST
				"DatePicker" or "ClippedDatePicker" => Assert.IsType<UIDatePicker>(Assert.IsType<DatePickerHandler>(itemHandler).PlatformView),
				"TimePicker" or "ClippedTimePicker" => Assert.IsType<UIDatePicker>(Assert.IsType<TimePickerHandler>(itemHandler).PlatformView),
#else
				"DatePicker" or "ClippedDatePicker" => Assert.IsType<MauiDatePicker>(Assert.IsType<DatePickerHandler>(itemHandler).PlatformView),
				"TimePicker" or "ClippedTimePicker" => Assert.IsType<MauiTimePicker>(Assert.IsType<TimePickerHandler>(itemHandler).PlatformView),
#endif
				"Editor" => Assert.IsType<MauiTextView>(Assert.IsType<EditorHandler>(itemHandler).PlatformView),
				"Switch" => Assert.IsType<UISwitch>(Assert.IsType<SwitchHandler>(itemHandler).PlatformView),
				"RadioButton" or "ClippedRadioButton" => Assert.IsType<SemanticSwitchContentView>(Assert.IsType<RadioButtonHandler>(itemHandler).PlatformView),
				"CheckBox" or "ClippedCheckBox" => Assert.IsType<MauiCheckBox>(Assert.IsType<CheckBoxHandler>(itemHandler).PlatformView),
				"Slider" or "ClippedSlider" => Assert.IsType<UISlider>(Assert.IsType<SliderHandler>(itemHandler).PlatformView),
				"ProgressBar" or "ClippedProgressBar" => Assert.IsType<UIProgressView>(Assert.IsType<ProgressBarHandler>(itemHandler).PlatformView),
				"ActivityIndicator" or "ClippedActivityIndicator" => Assert.IsType<MauiActivityIndicator>(Assert.IsType<ActivityIndicatorHandler>(itemHandler).PlatformView),
				"ImageButton" or "SourcedImageButton" => Assert.IsType<UIButton>(Assert.IsType<ImageButtonHandler>(itemHandler).PlatformView),
				"Stepper" => Assert.IsType<UIStepper>(Assert.IsType<StepperHandler>(itemHandler).PlatformView),
				"RefreshView" => Assert.IsType<MauiRefreshView>(Assert.IsType<RefreshViewHandler>(itemHandler).PlatformView),
				_ => Assert.IsType<ButtonHandler>(itemHandler).PlatformView,
			};
			if (control == "SourcedImageButton")
				Assert.NotNull(Assert.IsType<UIButton>(nativeItem).ImageForState(UIControlState.Normal));
			var nativeRoot = control is "Button" or "GridButton" or "ContentButton" or "BorderButton" or "Switch" or "ImageButton" or "SourcedImageButton"
				or "ClippedImage" or "ClippedEntry" or "ClippedSlider" or "ClippedCheckBox" or "ClippedProgressBar" or "ClippedDatePicker"
				or "ClippedTimePicker" or "ClippedPicker" or "ClippedRadioButton" or "ClippedActivityIndicator"
				|| ((control is "Editor" or "DatePicker" or "TimePicker" or "Picker") && itemHandler.HasContainer)
				? Assert.IsType<WrapperView>(itemHandler.ContainerView) : nativeItem;
			Assert.Same(templateRoot == item ? boundLayout.Handler?.PlatformView : templateRoot.Handler?.PlatformView, nativeRoot.Superview);
			Assert.Equal(!transparent, nativeItem.Hidden);
			Assert.Equal(!transparent, nativeRoot.Hidden);
			if (transparent)
				Assert.Equal(0d, (double)nativeRoot.Alpha);

			if (item is Picker pickerItem)
			{
				AutomationProperties.SetIsInAccessibleTree(pickerItem, true);
				Assert.True(handler.PlatformView.IsAccessibilityElement);
			}
			if (item is VisualElement stockControl && stockControl is Stepper or ImageButton)
				AutomationProperties.SetIsInAccessibleTree(stockControl, true);
#if MACCATALYST
			// UIDatePicker can expose its segments rather than itself by default.
			if (item is VisualElement picker && picker is DatePicker or TimePicker)
				AutomationProperties.SetIsInAccessibleTree(picker, true);
#endif
			var transparentItem = transparent ? Assert.IsAssignableFrom<VisualElement>(item) : null;
			if (transparentItem is not null)
				transparentItem.Opacity = 1;
			else
				items[0] = true;
			Assert.Same(templateRoot, boundLayout[0]);
			Assert.False(nativeItem.Hidden);
			Assert.False(nativeRoot.Hidden);
			Assert.Equal(1d, (double)nativeRoot.Alpha);
			Assert.True(nativeItem.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			if (transparentItem is not null)
				transparentItem.Opacity = 0;
			else
				items[0] = false;
			Assert.Same(templateRoot, boundLayout[0]);
			Assert.Equal(!transparent, nativeItem.Hidden);
			Assert.Equal(!transparent, nativeRoot.Hidden);
			if (transparent)
				Assert.Equal(0d, (double)nativeRoot.Alpha);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);

			nativeSentinel.HiddenReads = 0;
			updates = handler.SemanticsUpdates;
			while (items.Count > 1)
			{
				items.RemoveAt(items.Count - 1);
				Assert.Equal(updates, handler.SemanticsUpdates);
			}

			Assert.Single(boundLayout);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
		});

	[Fact]
	public Task BindableLayoutExplicitlyExcludedImagesDoNotRescanAncestor() =>
		InvokeOnMainThreadAsync(() =>
		{
			var items = new ObservableCollection<int>();
			var layout = new VerticalStackLayout();
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() =>
			{
				var image = new Image();
				SemanticProperties.SetDescription(image, "Image item");
				AutomationProperties.SetIsInAccessibleTree(image, false);
				return image;
			}));
			BindableLayout.SetItemsSource(layout, items);
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			var updates = handler.SemanticsUpdates;
			for (int i = 0; i < 12; i++)
				items.Add(i);

			var image = Assert.IsType<Image>(layout[0]);
			var native = Assert.IsType<MauiImageView>(Assert.IsType<ImageHandler>(image.Handler).PlatformView);
			Assert.False(native.Hidden);
			Assert.True(native.Alpha > 0);
			Assert.False(native.IsAccessibilityElement);
			Assert.Empty(native.Subviews);
			Assert.Same(layout.Handler!.PlatformView, native.Superview);
			while (items.Count > 1)
				items.RemoveAt(items.Count - 1);

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			AutomationProperties.SetIsInAccessibleTree(image, true);
			Assert.True(native.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public Task BindableLayoutExcludedSearchBarsDoNotRescanAncestor(bool transparent, bool excluded) =>
		InvokeOnMainThreadAsync(() =>
		{
			var items = new ObservableCollection<bool>();
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var layout = new VerticalStackLayout();
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() =>
			{
				var searchBar = new SearchBar { IsVisible = transparent || excluded, Opacity = transparent ? 0 : 1 };
				if (excluded)
					AutomationProperties.SetExcludedWithChildren(searchBar, true);
				return searchBar;
			}));
			BindableLayout.SetItemsSource(layout, items);
			var host = new ContentView { Content = new VerticalStackLayout { sentinel, layout } };
			SemanticProperties.SetDescription(host, "Search");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			int updates = handler.SemanticsUpdates;
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			nativeSentinel.HiddenReads = 0;
			for (int i = 0; i < 32; i++)
				items.Add(false);

			Assert.Equal(32, layout.Count);
			Assert.All(layout.Children, item =>
			{
				var searchBar = Assert.IsType<SearchBarHandler>(item.Handler);
				Assert.Equal(!transparent && !excluded, searchBar.PlatformView.Hidden);
				if (excluded)
					Assert.True(searchBar.PlatformView.AccessibilityElementsHidden);
				if (transparent)
					Assert.Equal(0d, (double)searchBar.PlatformView.Alpha);
			});
			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);

			nativeSentinel.HiddenReads = 0;
			foreach (var item in layout.Children)
				SemanticProperties.SetDescription(Assert.IsType<SearchBar>(item), "Search this list");

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			nativeSentinel.HiddenReads = 0;
			while (items.Count > 0)
				items.RemoveAt(items.Count - 1);

			Assert.Empty(layout.Children);
			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
		});

	[Fact]
	public Task ActivityIndicatorRunningStateRefreshesAncestorAccessibilityRole() =>
		InvokeOnMainThreadAsync(() =>
		{
			var indicator = new ActivityIndicator { IsRunning = true };
			SemanticProperties.SetDescription(indicator, "Loading");
			var host = new ContentView { Content = indicator };
			SemanticProperties.SetDescription(host, "Status");
			var handler = CreateHandler<ContentViewHandler>(host);
			var nativeIndicator = Assert.IsType<ActivityIndicatorHandler>(indicator.Handler).PlatformView;
			Assert.True(nativeIndicator.IsAccessibilityElement);
			Assert.False(nativeIndicator.Hidden);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			indicator.IsRunning = false;
			Assert.True(nativeIndicator.Hidden);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);

			indicator.IsRunning = true;
			Assert.False(nativeIndicator.Hidden);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task HiddenActivityIndicatorUpdatesDoNotRescanAncestor(bool updateRunning) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView;
			var layout = new Grid { sentinel };
			for (int i = 0; i < 16; i++)
			{
				var indicator = new ActivityIndicator { IsVisible = false };
				if (updateRunning)
				{
					SemanticProperties.SetDescription(indicator, "Loading");
					indicator.BindingContext = false;
					indicator.SetBinding(ActivityIndicator.IsRunningProperty, new Binding("."));
				}
				else
				{
					indicator.BindingContext = "Waiting";
					indicator.SetBinding(SemanticProperties.DescriptionProperty, new Binding("."));
				}
				layout.Add(indicator);
			}
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Status");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int updates = handler.SemanticsUpdates;
			nativeSentinel.HiddenReads = 0;

			for (int i = 1; i < layout.Count; i++)
			{
				var indicator = Assert.IsType<ActivityIndicator>(layout[i]);
				var native = Assert.IsType<ActivityIndicatorHandler>(indicator.Handler).PlatformView;
				Assert.True(native.Hidden);
				if (updateRunning)
				{
					Assert.False(native.AccessibilityElementsHidden);
					indicator.BindingContext = true;
					Assert.True(indicator.IsRunning);
					Assert.True(native.Hidden);
					Assert.False(native.IsAnimating);
					indicator.BindingContext = false;
					Assert.False(indicator.IsRunning);
					Assert.True(native.Hidden);
				}
				else
					indicator.BindingContext = "Loading";
				Assert.Equal("Loading", native.AccessibilityLabel);
			}

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.Equal(0, nativeSentinel.HiddenReads);
			var visible = Assert.IsType<ActivityIndicator>(layout[1]);
			visible.IsVisible = true;
			visible.IsRunning = true;
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task ExcludedActivityIndicatorWithCustomRunningMappingStillRefreshesAncestor() =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			var mapper = new PropertyMapper<IActivityIndicator, IActivityIndicatorHandler>(ActivityIndicatorHandler.Mapper);
			mapper.AppendToMapping(nameof(IActivityIndicator.IsRunning), (_, view) =>
				nativeSibling.IsAccessibilityElement = view.IsRunning);
			var indicator = new ActivityIndicator();
			AutomationProperties.SetExcludedWithChildren(indicator, true);
			var indicatorHandler = new ActivityIndicatorHandler(mapper);
			indicatorHandler.SetMauiContext(handler.MauiContext!);
			indicator.Handler = indicatorHandler;
			layout.Add(indicator);

			Assert.True(indicatorHandler.PlatformView.AccessibilityElementsHidden);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int updates = handler.SemanticsUpdates;

			indicator.IsRunning = true;

			Assert.True(indicatorHandler.PlatformView.AccessibilityElementsHidden);
			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.Equal(updates + 1, handler.SemanticsUpdates);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
		});

	[Fact]
	public Task ActivityIndicatorRunningStateUsesFinalHandlerVisibility() =>
		InvokeOnMainThreadAsync(() =>
		{
			var indicator = new ActivityIndicator { IsRunning = true };
			SemanticProperties.SetDescription(indicator, "Loading");
			var indicatorHandler = CreateHandler<VisibleStoppedIndicatorHandler>(indicator);
			var host = new ContentView { Content = indicator };
			SemanticProperties.SetDescription(host, "Status");
			var handler = CreateHandler<ContentViewHandler>(host);

			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			indicator.IsRunning = false;
			Assert.False(indicatorHandler.PlatformView.Hidden);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	sealed class VisibleStoppedIndicatorHandler : ActivityIndicatorHandler
	{
		public override void UpdateValue(string property)
		{
			base.UpdateValue(property);
			if (property == nameof(IActivityIndicator.IsRunning))
				PlatformView.Hidden = false;
		}
	}

	[Fact]
	public Task BindableLayoutAccessibilityExcludedActivityIndicatorsDoNotRescanAncestor() =>
		InvokeOnMainThreadAsync(() =>
		{
			var items = new ObservableCollection<int>();
			var layout = new VerticalStackLayout();
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() =>
			{
				var indicator = new ActivityIndicator { IsRunning = true };
				SemanticProperties.SetDescription(indicator, "Loading");
				AutomationProperties.SetExcludedWithChildren(indicator, true);
				return indicator;
			}));
			BindableLayout.SetItemsSource(layout, items);
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			int updates = handler.SemanticsUpdates;
			for (int i = 0; i < 32; i++)
				items.Add(i);
			Assert.Equal(32, layout.Count);
			Assert.Equal(updates, handler.SemanticsUpdates);

			foreach (var child in layout.Children)
			{
				var activity = Assert.IsType<ActivityIndicator>(child);
				var nativeActivity = Assert.IsType<ActivityIndicatorHandler>(activity.Handler).PlatformView;
				activity.IsRunning = false;
				Assert.True(nativeActivity.Hidden);
				activity.IsRunning = true;
				Assert.False(nativeActivity.Hidden);
			}
			Assert.Equal(updates, handler.SemanticsUpdates);

			while (items.Count > 1)
				items.RemoveAt(items.Count - 1);
			Assert.Equal(updates, handler.SemanticsUpdates);

			var indicator = Assert.IsType<ActivityIndicator>(Assert.Single(layout.Children));
			var native = Assert.IsType<ActivityIndicatorHandler>(indicator.Handler).PlatformView;
			Assert.Same(layout.Handler?.PlatformView, native.Superview);
			Assert.True(native.IsAnimating);
			Assert.False(native.Hidden);
			Assert.Equal(1d, (double)native.Alpha);
			Assert.True(native.AccessibilityElementsHidden);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);

			AutomationProperties.SetExcludedWithChildren(indicator, false);
			Assert.False(native.AccessibilityElementsHidden);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			items.RemoveAt(0);
			Assert.Empty(layout.Children);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ExcludedStockButtonDescriptionDoesNotRescanAncestor(bool transparent) =>
		InvokeOnMainThreadAsync(() =>
		{
			var grid = new Grid();
			var buttons = new Button[8];
			for (int i = 0; i < buttons.Length; i++)
			{
				var button = buttons[i] = new Button { Text = "Action", IsVisible = transparent, Opacity = transparent ? 0 : 1 };
				SemanticProperties.SetDescription(button, "Initial action");
				grid.Add(button);
			}

			var host = new ContentView { Content = grid };
			SemanticProperties.SetDescription(host, "Items");
			var parent = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(parent.PlatformView.IsAccessibilityElement);
			int updates = parent.SemanticsUpdates;
			foreach (var button in buttons)
			{
				SemanticProperties.SetDescription(button, "Updated action");
				Assert.Equal("Updated action", Assert.IsType<ButtonHandler>(button.Handler).PlatformView.AccessibilityLabel);
			}
			Assert.Equal(updates, parent.SemanticsUpdates);

			buttons[0].IsVisible = true;
			buttons[0].Opacity = 1;
			Assert.False(parent.PlatformView.IsAccessibilityElement);
			Assert.True(parent.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData("Excluded", false, false)]
	[InlineData("Excluded", true, false)]
	[InlineData("Hidden", false, false)]
	[InlineData("Hidden", true, false)]
	[InlineData("Hidden", false, true)]
	[InlineData("Hidden", true, true)]
	[InlineData("Transparent", false, false)]
	[InlineData("Transparent", true, false)]
	[InlineData("Transparent", false, true)]
	[InlineData("Transparent", true, true)]
	public Task ExcludedBorderDescriptionRefreshesAncestorOnlyForCustomMapping(string exclusion, bool customMapping, bool clipped) =>
		InvokeOnMainThreadAsync(() =>
		{
			var grid = new Grid();
			var borders = new Border[8];
			for (int i = 0; i < borders.Length; i++)
			{
				var border = borders[i] = new Border
				{
					Content = new Button { Text = "Action" },
					IsVisible = exclusion != "Hidden",
					Opacity = exclusion == "Transparent" ? 0 : 1,
				};
				if (clipped)
					border.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) };
				if (exclusion == "Excluded")
					AutomationProperties.SetExcludedWithChildren(border, true);
				border.SetBinding(SemanticProperties.DescriptionProperty, new Binding("."));
				border.BindingContext = "Initial group";
				if (i == 0 && customMapping)
				{
					var mapper = new PropertyMapper<IBorderView, IBorderHandler>(BorderHandler.Mapper);
					mapper.AppendToMapping(nameof(IView.Semantics), static (_, _) => { });
					InitializeViewHandler(border, new BorderHandler(mapper), MauiContext);
				}
				grid.Add(border);
			}

			var host = new ContentView { Content = grid };
			SemanticProperties.SetDescription(host, "Items");
			var parent = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(parent.PlatformView.IsAccessibilityElement);
			int updates = parent.SemanticsUpdates;
			foreach (var border in borders)
			{
				border.BindingContext = "Updated group";
				var handler = Assert.IsType<BorderHandler>(border.Handler);
				var nativeBranch = clipped ? Assert.IsType<WrapperView>(handler.ContainerView) : (UIView)handler.PlatformView;
				Assert.False(Platform.SemanticExtensions.IsAccessibleBranch(nativeBranch));
				Assert.Equal("Updated group", handler.PlatformView.AccessibilityLabel);
			}
			Assert.Equal(updates + (customMapping ? 1 : 0), parent.SemanticsUpdates);

			switch (exclusion)
			{
				case "Excluded":
					AutomationProperties.SetExcludedWithChildren(borders[0], false);
					break;
				case "Hidden":
					borders[0].IsVisible = true;
					break;
				case "Transparent":
					borders[0].Opacity = 1;
					break;
			}
			Assert.False(parent.PlatformView.IsAccessibilityElement);
			Assert.True(parent.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task HiddenStockContentViewDescriptionDoesNotRescanAncestor(bool clipped) =>
		InvokeOnMainThreadAsync(() =>
		{
			var grid = new Grid();
			for (int i = 0; i < 8; i++)
			{
				var child = new ContentView { Content = new Button { Text = "Action" }, IsVisible = false };
				if (clipped)
					child.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) };
				child.SetBinding(SemanticProperties.DescriptionProperty, new Binding("."));
				child.BindingContext = "Initial group";
				grid.Add(child);
			}

			var host = new ContentView { Content = grid };
			SemanticProperties.SetDescription(host, "Items");
			var parent = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(parent.PlatformView.IsAccessibilityElement);
			int updates = parent.SemanticsUpdates;
			for (int i = 0; i < grid.Count; i++)
			{
				var child = Assert.IsType<ContentView>(grid[i]);
				child.BindingContext = "Updated group";
				Assert.Equal("Updated group", Assert.IsType<ContentViewHandler>(child.Handler).PlatformView.AccessibilityLabel);
			}
			Assert.Equal(updates, parent.SemanticsUpdates);

			Assert.IsType<ContentView>(grid[0]).IsVisible = true;
			Assert.False(parent.PlatformView.IsAccessibilityElement);
			Assert.True(parent.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task HiddenStockImageDescriptionDoesNotRescanAncestor(bool wrapped) =>
		InvokeOnMainThreadAsync(() =>
		{
			var grid = new Grid();
			var images = new Image[8];
			for (int i = 0; i < images.Length; i++)
			{
				var image = images[i] = new Image { IsVisible = false };
				if (wrapped)
					image.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) };
				SemanticProperties.SetDescription(image, "Initial image");
				grid.Add(image);
			}

			var host = new ContentView { Content = grid };
			SemanticProperties.SetDescription(host, "Items");
			var parent = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(parent.PlatformView.IsAccessibilityElement);
			int updates = parent.SemanticsUpdates;
			foreach (var image in images)
			{
				var handler = Assert.IsType<ImageHandler>(image.Handler);
				Assert.True(wrapped ? Assert.IsType<WrapperView>(handler.ContainerView).Hidden : handler.PlatformView.Hidden);
				SemanticProperties.SetDescription(image, "Updated image");
				Assert.Equal("Updated image", handler.PlatformView.AccessibilityLabel);
			}
			Assert.Equal(updates, parent.SemanticsUpdates);

			images[0].IsVisible = true;
			Assert.False(parent.PlatformView.IsAccessibilityElement);
			Assert.True(parent.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public Task HiddenStockTextInputDescriptionDoesNotRescanAncestor(bool wrapped, bool multiline) =>
		InvokeOnMainThreadAsync(() =>
		{
			var grid = new Grid();
			var entries = new InputView[8];
			for (int i = 0; i < entries.Length; i++)
			{
				var entry = entries[i] = multiline ? new Editor() : new Entry();
				entry.IsVisible = false;
				if (wrapped)
					entry.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) };
				entry.SetBinding(SemanticProperties.DescriptionProperty, new Binding("."));
				entry.BindingContext = "Initial field";
				grid.Add(entry);
			}

			var host = new ContentView { Content = grid };
			SemanticProperties.SetDescription(host, "Fields");
			var parent = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(parent.PlatformView.IsAccessibilityElement);
			int updates = parent.SemanticsUpdates;
			foreach (var entry in entries)
			{
				var handler = Assert.IsAssignableFrom<IViewHandler>(entry.Handler);
				var native = Assert.IsAssignableFrom<UIView>(handler.PlatformView);
				Assert.IsType(multiline ? typeof(EditorHandler) : typeof(EntryHandler), handler);
				Assert.IsType(multiline ? typeof(MauiTextView) : typeof(MauiTextField), native);
				Assert.True(wrapped ? Assert.IsType<WrapperView>(handler.ContainerView).Hidden
					: Assert.IsAssignableFrom<UIView>(handler.ContainerView ?? native).Hidden);
				Assert.Equal("Initial field", native.AccessibilityLabel);
				entry.BindingContext = "Updated field";
				Assert.Equal("Updated field", native.AccessibilityLabel);
			}
			Assert.Equal(updates, parent.SemanticsUpdates);

			entries[0].IsVisible = true;
			Assert.False(parent.PlatformView.IsAccessibilityElement);
			Assert.True(parent.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public Task ExcludedStockPickerDescriptionDoesNotRescanAncestor(bool wrapped, bool transparent) =>
		InvokeOnMainThreadAsync(() =>
		{
			var grid = new Grid();
			var pickers = new Picker[8];
			for (int i = 0; i < pickers.Length; i++)
			{
				var picker = pickers[i] = new Picker { IsVisible = transparent, Opacity = transparent ? 0 : 1 };
				if (wrapped)
					picker.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) };
				picker.SetBinding(SemanticProperties.DescriptionProperty, new Binding("."));
				picker.BindingContext = "Initial choice";
				grid.Add(picker);
			}

			var host = new ContentView { Content = grid };
			SemanticProperties.SetDescription(host, "Choices");
			var parent = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(parent.PlatformView.IsAccessibilityElement);
			int updates = parent.SemanticsUpdates;
			foreach (var picker in pickers)
			{
				var handler = Assert.IsType<PickerHandler>(picker.Handler);
				var native = Assert.IsType<MauiPicker>(handler.PlatformView);
				var root = Assert.IsAssignableFrom<UIView>(handler.ContainerView ?? native);
				if (wrapped)
					Assert.IsType<WrapperView>(root);
				Assert.Equal(!transparent, root.Hidden);
				if (transparent)
					Assert.Equal(0d, (double)root.Alpha);
				Assert.Equal("Initial choice", native.AccessibilityLabel);
				picker.BindingContext = "Updated choice";
				Assert.Equal("Updated choice", native.AccessibilityLabel);
			}
			Assert.Equal(updates, parent.SemanticsUpdates);

			AutomationProperties.SetIsInAccessibleTree(pickers[0], true);
			pickers[0].IsVisible = true;
			pickers[0].Opacity = 1;
			Assert.True(Assert.IsType<PickerHandler>(pickers[0].Handler).PlatformView.IsAccessibilityElement);
			Assert.False(parent.PlatformView.IsAccessibilityElement);
			Assert.True(parent.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData("Switch")]
	[InlineData("Slider")]
	[InlineData("CheckBox")]
	[InlineData("DatePicker")]
	[InlineData("TimePicker")]
	[InlineData("ProgressBar")]
	[InlineData("ClippedProgressBar")]
	[InlineData("ImageButton")]
	[InlineData("Stepper")]
	[InlineData("RadioButton")]
	[InlineData("ClippedRadioButton")]
	[InlineData("BoxView")]
	[InlineData("ClippedBoxView")]
	[InlineData("Grid")]
	[InlineData("RefreshView")]
	[InlineData("ScrollView")]
	public Task HiddenStockControlDescriptionsDoNotRescanAncestor(string control) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var grid = new Grid { sentinel };
			var children = new View[8];
			for (int i = 0; i < children.Length; i++)
			{
				View child = control switch
				{
					"Switch" => new Switch(),
					"Slider" => new Slider(),
					"DatePicker" => new DatePicker(),
					"TimePicker" => new TimePicker(),
					"ProgressBar" or "ClippedProgressBar" => new ProgressBar { Progress = 0.5 },
					"ImageButton" => new ImageButton(),
					"Stepper" => new Stepper(),
					"RadioButton" or "ClippedRadioButton" => new RadioButton { Content = "Action" },
					"BoxView" or "ClippedBoxView" => new BoxView(),
					"Grid" => new Grid { new Button { Text = "Action" } },
					"RefreshView" => new RefreshView { Content = new Button { Text = "Action" } },
					"ScrollView" => new ScrollView { Content = new Button { Text = "Action" } },
					_ => new CheckBox(),
				};
				children[i] = child;
				child.IsVisible = false;
				if (control is "ClippedProgressBar" or "ClippedRadioButton" or "ClippedBoxView")
					child.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) };
				child.SetBinding(SemanticProperties.DescriptionProperty, new Binding("."));
				child.BindingContext = "Initial action";
				grid.Add(child);
			}

			var host = new ContentView { Content = grid };
			SemanticProperties.SetDescription(host, "Actions");
			var parent = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(parent.PlatformView.IsAccessibilityElement);
			int updates = parent.SemanticsUpdates;
			nativeSentinel.HiddenReads = 0;
			foreach (var child in children)
			{
				var handler = Assert.IsAssignableFrom<IViewHandler>(child.Handler);
				UIView native = control switch
				{
					"Switch" => Assert.IsType<UISwitch>(handler.PlatformView),
					"Slider" => Assert.IsType<UISlider>(handler.PlatformView),
					"DatePicker" => Assert.IsType<DatePickerHandler>(handler).PlatformView,
					"TimePicker" => Assert.IsType<TimePickerHandler>(handler).PlatformView,
					"ProgressBar" or "ClippedProgressBar" => Assert.IsType<UIProgressView>(Assert.IsType<ProgressBarHandler>(handler).PlatformView),
					"ImageButton" => Assert.IsType<UIButton>(handler.PlatformView),
					"Stepper" => Assert.IsType<UIStepper>(handler.PlatformView),
					"RadioButton" or "ClippedRadioButton" => Assert.IsType<SemanticSwitchContentView>(Assert.IsType<RadioButtonHandler>(handler).PlatformView),
					"BoxView" or "ClippedBoxView" => Assert.IsType<MauiShapeView>(Assert.IsType<BoxViewHandler>(handler).PlatformView),
					"Grid" => Assert.IsType<LayoutView>(Assert.IsType<LayoutHandler>(handler).PlatformView),
					"RefreshView" => Assert.IsType<MauiRefreshView>(Assert.IsType<RefreshViewHandler>(handler).PlatformView),
					"ScrollView" => Assert.IsType<MauiScrollView>(Assert.IsType<ScrollViewHandler>(handler).PlatformView),
					_ => Assert.IsType<MauiCheckBox>(handler.PlatformView),
				};
				if (control is "ClippedProgressBar" or "ClippedRadioButton" or "ClippedBoxView")
					Assert.True(Assert.IsType<WrapperView>(handler.ContainerView).Hidden);
				Assert.True(Assert.IsAssignableFrom<UIView>(handler.ContainerView ?? native).Hidden || native.Hidden);
				Assert.Equal("Initial action", native.AccessibilityLabel);
				child.BindingContext = "Updated action";
				Assert.Equal("Updated action", native.AccessibilityLabel);
			}
			Assert.Equal(0, nativeSentinel.HiddenReads);
			Assert.Equal(updates, parent.SemanticsUpdates);

#if MACCATALYST
			// UIDatePicker can expose its segments rather than itself by default.
			if (children[0] is DatePicker or TimePicker)
				AutomationProperties.SetIsInAccessibleTree(children[0], true);
#endif
			if (children[0] is ProgressBar or ImageButton or Stepper)
				AutomationProperties.SetIsInAccessibleTree(children[0], true);
			children[0].IsVisible = true;
			Assert.False(parent.PlatformView.IsAccessibilityElement);
			Assert.True(parent.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task HiddenContentHostWithCustomSemanticsStillRefreshesAncestor(bool scrollView) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var layout = new Grid { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<ContentViewHandler>(host);
			VisualElement child;
			IViewHandler childHandler;
			bool exposeSibling = false;
			if (scrollView)
			{
				child = new ScrollView { IsVisible = false };
				var mapper = new PropertyMapper<IScrollView, IScrollViewHandler>(ScrollViewHandler.Mapper).TrackFrameworkMappings();
				mapper.AppendToMapping(nameof(IView.Semantics), (_, _) => nativeSibling.IsAccessibilityElement = exposeSibling);
				childHandler = new ScrollViewHandler(mapper);
			}
			else
			{
				child = new RefreshView { IsVisible = false };
				var mapper = new PropertyMapper<IRefreshView, IRefreshViewHandler>(RefreshViewHandler.Mapper).TrackFrameworkMappings();
				mapper.AppendToMapping(nameof(IView.Semantics), (_, _) => nativeSibling.IsAccessibilityElement = exposeSibling);
				childHandler = new RefreshViewHandler(mapper);
			}

			childHandler.SetMauiContext(handler.MauiContext!);
			child.Handler = childHandler;
			layout.Add(child);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			exposeSibling = true;

			SemanticProperties.SetDescription(child, "An updated description");

			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task HiddenContentHostWithIndexedProviderStillRefreshesAncestor() =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView;
			var hidden = new ContentView { IsVisible = false };
			SemanticProperties.SetDescription(hidden, "Initial");
			var host = new ContentView { Content = new Grid { sibling, hidden } };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			var nativeHidden = Assert.IsType<ContentViewHandler>(hidden.Handler).PlatformView;
			using var provider = new IndexedAccessibilityContainer("IndexedEmpty");
			nativeHidden.AddSubview(provider);
			Assert.True(nativeHidden.Hidden);
			Assert.True(nativeHost.IsAccessibilityElement);
			int callbacks = 0;
			provider.OnIndexedCount = () =>
			{
				callbacks++;
				nativeSibling.IsAccessibilityElement = true;
			};

			SemanticProperties.SetDescription(hidden, "Updated");

			Assert.Equal(1, callbacks);
			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ExcludedLabelWithCustomMappingStillRefreshesAncestorAccessibilityRole(bool clipped) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<ContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var mapper = new PropertyMapper<ILabel, ILabelHandler>(LabelHandler.Mapper);
			mapper.TrackFrameworkMappings();
			mapper.AppendToMapping(nameof(ILabel.Text), (_, _) => nativeSibling.IsAccessibilityElement = true);
			var labelHandler = new LabelHandler(mapper);
			labelHandler.SetMauiContext(handler.MauiContext!);
			var label = new Label { Text = "Decorative" };
			if (clipped)
			{
				label.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) };
				label.IsVisible = false;
			}
			else
			{
				AutomationProperties.SetExcludedWithChildren(label, true);
			}
			label.Handler = labelHandler;
			if (clipped)
				Assert.True(Assert.IsType<WrapperView>(labelHandler.ContainerView).Hidden);
			else
				Assert.True(labelHandler.PlatformView.AccessibilityElementsHidden);
			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			layout.Insert(1, label);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData("Entry")]
	[InlineData("Picker")]
	[InlineData("ClippedPicker")]
	[InlineData("ClippedDatePicker")]
	[InlineData("TimePicker")]
	[InlineData("Editor")]
	[InlineData("Switch")]
	[InlineData("CheckBox")]
	[InlineData("Slider")]
	[InlineData("ProgressBar")]
	[InlineData("ClippedProgressBar")]
	[InlineData("ActivityIndicator")]
	[InlineData("ClippedActivityIndicator")]
	[InlineData("ClippedImage")]
	[InlineData("ScrollView")]
	public Task HiddenStockControlWithCustomMappingStillRefreshesAncestorAccessibilityRole(string control) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<ContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			VisualElement item;
			IViewHandler itemHandler;
			if (control == "ScrollView")
			{
				var mapper = new PropertyMapper<IScrollView, IScrollViewHandler>(ScrollViewHandler.Mapper).TrackFrameworkMappings();
				mapper.AppendToMapping(nameof(IView.Visibility), (_, _) => nativeSibling.IsAccessibilityElement = true);
				item = new ScrollView { IsVisible = false, Content = new Button { Text = "Action" } };
				itemHandler = new ScrollViewHandler(mapper);
			}
			else if (control == "ClippedImage")
			{
				var mapper = new PropertyMapper<IImage, IImageHandler>(ImageHandler.Mapper).TrackFrameworkMappings();
				mapper.AppendToMapping(nameof(IView.Visibility), (_, _) => nativeSibling.IsAccessibilityElement = true);
				item = new Image
				{
					IsVisible = false,
					Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) },
				};
				itemHandler = new ImageHandler(mapper);
			}
			else if (control == "ClippedDatePicker")
			{
				var mapper = new PropertyMapper<IDatePicker, IDatePickerHandler>(DatePickerHandler.Mapper).TrackFrameworkMappings();
				mapper.AppendToMapping(nameof(IView.Visibility), (_, _) => nativeSibling.IsAccessibilityElement = true);
				item = new DatePicker
				{
					IsVisible = false,
					Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) },
				};
				itemHandler = new DatePickerHandler(mapper);
			}
			else if (control == "TimePicker")
			{
				var mapper = new PropertyMapper<ITimePicker, ITimePickerHandler>(TimePickerHandler.Mapper).TrackFrameworkMappings();
				mapper.AppendToMapping(nameof(IView.Visibility), (_, _) => nativeSibling.IsAccessibilityElement = true);
				item = new TimePicker { IsVisible = false };
				itemHandler = new TimePickerHandler(mapper);
			}
			else if (control is "Picker" or "ClippedPicker")
			{
				var mapper = new PropertyMapper<IPicker, IPickerHandler>(PickerHandler.Mapper).TrackFrameworkMappings();
				mapper.AppendToMapping(nameof(IView.Visibility), (_, _) => nativeSibling.IsAccessibilityElement = true);
				item = new Picker
				{
					IsVisible = false,
					Clip = control == "ClippedPicker"
						? new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) }
						: null,
				};
				itemHandler = new PickerHandler(mapper);
			}
			else if (control == "Editor")
			{
				var mapper = new PropertyMapper<IEditor, IEditorHandler>(EditorHandler.Mapper).TrackFrameworkMappings();
				mapper.AppendToMapping(nameof(IView.Visibility), (_, _) => nativeSibling.IsAccessibilityElement = true);
				item = new Editor { IsVisible = false };
				itemHandler = new EditorHandler(mapper);
			}
			else if (control == "Switch")
			{
				var mapper = new PropertyMapper<ISwitch, ISwitchHandler>(SwitchHandler.Mapper).TrackFrameworkMappings();
				mapper.AppendToMapping(nameof(IView.Visibility), (_, _) => nativeSibling.IsAccessibilityElement = true);
				item = new Switch { IsVisible = false };
				itemHandler = new SwitchHandler(mapper);
			}
			else if (control == "Slider")
			{
				var mapper = new PropertyMapper<ISlider, ISliderHandler>(SliderHandler.Mapper).TrackFrameworkMappings();
				mapper.AppendToMapping(nameof(IView.Visibility), (_, _) => nativeSibling.IsAccessibilityElement = true);
				item = new Slider { IsVisible = false };
				itemHandler = new SliderHandler(mapper);
			}
			else if (control is "ProgressBar" or "ClippedProgressBar")
			{
				var mapper = new PropertyMapper<IProgress, IProgressBarHandler>(ProgressBarHandler.Mapper).TrackFrameworkMappings();
				mapper.AppendToMapping(nameof(IView.Visibility), (_, _) => nativeSibling.IsAccessibilityElement = true);
				item = new ProgressBar
				{
					IsVisible = false,
					Clip = control == "ClippedProgressBar"
						? new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) }
						: null,
				};
				itemHandler = new ProgressBarHandler(mapper);
			}
			else if (control is "ActivityIndicator" or "ClippedActivityIndicator")
			{
				var mapper = new PropertyMapper<IActivityIndicator, IActivityIndicatorHandler>(ActivityIndicatorHandler.Mapper).TrackFrameworkMappings();
				mapper.AppendToMapping(nameof(IView.Visibility), (_, _) => nativeSibling.IsAccessibilityElement = true);
				item = new ActivityIndicator
				{
					IsRunning = true,
					IsVisible = false,
					Clip = control == "ClippedActivityIndicator"
						? new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) }
						: null,
				};
				itemHandler = new ActivityIndicatorHandler(mapper);
			}
			else if (control == "CheckBox")
			{
				var mapper = new PropertyMapper<ICheckBox, ICheckBoxHandler>(CheckBoxHandler.Mapper).TrackFrameworkMappings();
				mapper.AppendToMapping(nameof(IView.Visibility), (_, _) => nativeSibling.IsAccessibilityElement = true);
				item = new CheckBox { IsVisible = false };
				itemHandler = new CheckBoxHandler(mapper);
			}
			else
			{
				var mapper = new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper).TrackFrameworkMappings();
				mapper.AppendToMapping(nameof(IView.Visibility), (_, _) => nativeSibling.IsAccessibilityElement = true);
				item = new Entry { IsVisible = false };
				itemHandler = new EntryHandler(mapper);
			}
			itemHandler.SetMauiContext(handler.MauiContext!);
			item.Handler = itemHandler;
			Assert.True(Assert.IsAssignableFrom<UIView>(itemHandler.PlatformView).Hidden);
			if (control is "ClippedImage" or "ClippedProgressBar" or "ClippedDatePicker" or "ClippedPicker" or "ClippedActivityIndicator")
				Assert.True(Assert.IsType<WrapperView>(itemHandler.ContainerView).Hidden);
			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			layout.Insert(1, item);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task HiddenRadioButtonWithCustomizedPresentedChildStillRefreshesAncestorAccessibilityRole() =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<ContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var mapper = new PropertyMapper<IButton, IButtonHandler>(ButtonHandler.Mapper).TrackFrameworkMappings();
			mapper.AppendToMapping(nameof(IView.Visibility), (_, _) => nativeSibling.IsAccessibilityElement = true);
			var content = new Button { IsVisible = false };
			var buttonHandler = new ButtonHandler(mapper);
			buttonHandler.SetMauiContext(handler.MauiContext!);
			content.Handler = buttonHandler;

			var radioButton = new RadioButton { Content = content, IsVisible = false };
			var radioHandler = CreateHandler<RadioButtonHandler>(radioButton);
			Assert.True(radioHandler.PlatformView.Hidden);
			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			layout.Insert(1, radioButton);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task BindableLayoutEmptyStockHostsDoNotRefreshAncestorAccessibilityRole(bool useContentView) =>
		InvokeOnMainThreadAsync(() =>
		{
			var items = new ObservableCollection<int>();
			var layout = new VerticalStackLayout();
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() => useContentView ? (View)new ContentView() : new Grid()));
			BindableLayout.SetItemsSource(layout, items);
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int updates = handler.SemanticsUpdates;

			for (int i = 0; i < 32; i++)
				items.Add(i);

			Assert.Equal(32, layout.Count);
			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			for (int i = items.Count - 1; i > 0; i--)
				items.RemoveAt(i);

			var placeholder = Assert.Single(layout);
			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var action = new Button { Text = "Action" };
			void AssertGrouped()
			{
				Assert.False(handler.PlatformView.IsAccessibilityElement);
				Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			}

			if (useContentView)
			{
				var content = Assert.IsType<ContentView>(placeholder);
				content.Content = action;
				AssertGrouped();
				content.Content = null;
			}
			else
			{
				var grid = Assert.IsType<Grid>(placeholder);
				grid.Add(action);
				AssertGrouped();
				grid.Remove(action);
			}
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(DecorationWrapper.None)]
	[InlineData(DecorationWrapper.ContentView)]
	[InlineData(DecorationWrapper.Border)]
	[InlineData(DecorationWrapper.Grid)]
	[InlineData(DecorationWrapper.GridWithBorder)]
	[InlineData(DecorationWrapper.BorderWithGrid)]
	[InlineData(DecorationWrapper.GridWithBorderWithGrid)]
	[InlineData(DecorationWrapper.ClippedGrid)]
	public Task BindableLayoutDecorativePrependsDoNotProbeExistingChildren(DecorationWrapper wrapper) =>
		InvokeOnMainThreadAsync(() =>
		{
			var items = new ObservableCollection<int>();
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var layout = new VerticalStackLayout();
			BindableLayout.SetItemTemplateSelector(layout, new IncrementalAccessibilityTemplateSelector(sentinel, wrapper));
			BindableLayout.SetItemsSource(layout, items);
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);

			items.Add(0);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			var original = Assert.Single(layout);
			nativeSentinel.HiddenReads = 0;
			int updates = handler.SemanticsUpdates;
			for (int i = 1; i <= 32; i++)
				items.Insert(0, i);

			Assert.Equal(33, layout.Count);
			Assert.Same(original, layout[32]);
			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			if (wrapper == DecorationWrapper.ClippedGrid)
			{
				Assert.IsType<WrapperView>(original.Handler?.ContainerView);
				for (int i = 0; i < 32; i++)
					items.RemoveAt(0);
				Assert.Same(original, Assert.Single(layout));
				Assert.Equal(updates, handler.SemanticsUpdates);
			}

			var action = new BoxView();
			AutomationProperties.SetIsInAccessibleTree(action, true);
			layout.Insert(0, action);
			Assert.True(Assert.IsAssignableFrom<UIView>(action.Handler?.PlatformView).IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task BindableLayoutDecorativePrependRefreshesCustomAccessibilityProvider() =>
		InvokeOnMainThreadAsync(() =>
		{
			var items = new ObservableCollection<int>();
			var layout = new VerticalStackLayout();
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() => new BoxView()));
			BindableLayout.SetItemsSource(layout, items);
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var provider = Assert.IsType<ChildDependentContentView>(
				CreateHandler<ChildDependentContentViewHandler>(host).PlatformView);

			Assert.True(provider.IsAccessibilityElement);
			items.Insert(0, 1);
			Assert.False(provider.IsAccessibilityElement);
			Assert.True(provider.ShouldGroupAccessibilityChildren);
			items.Insert(0, 2);
			Assert.True(provider.IsAccessibilityElement);
			Assert.False(provider.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(DecorationWrapper.None)]
	[InlineData(DecorationWrapper.ContentView)]
	[InlineData(DecorationWrapper.Border)]
	[InlineData(DecorationWrapper.Grid)]
	[InlineData(DecorationWrapper.GridWithBorder)]
	public Task LayoutAddOfDecorativeViewsDoesNotProbeExistingChildren(DecorationWrapper wrapper) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var layout = new VerticalStackLayout { sentinel };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			nativeSentinel.HiddenReads = 0;
			int updates = handler.SemanticsUpdates;
			for (int i = 0; i < 32; i++)
			{
				layout.Add(WrapDecoration(new BoxView(), wrapper));
			}

			Assert.Equal(33, layout.Count);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var reordered = WrapDecoration(new BoxView(), wrapper);
			reordered.ZIndex = -1;
			layout.Add(reordered);
			Assert.Equal(++updates, handler.SemanticsUpdates);

			layout.Insert(0, WrapDecoration(new BoxView(), wrapper));
			Assert.Equal(++updates, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var action = new Button { Text = "Action" };
			layout.Add(action);
			Assert.Equal(updates + 1, handler.SemanticsUpdates);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			layout.Remove(action);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task DecorativeLayoutAppendRefreshesRoleAfterCustomShapeMapping(bool globalMapper) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<ContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var shape = new BoxView();
			var original = ShapeViewHandler.Mapper;
			var mapper = globalMapper
				? ShapeViewHandler.CreateDefaultMapper()
				: new PropertyMapper<IShapeView, IShapeViewHandler>(original);
			try
			{
				if (globalMapper)
					ShapeViewHandler.Mapper = mapper;

				mapper.AppendToMapping(nameof(IShapeView.Shape), (_, _) => nativeSibling.IsAccessibilityElement = true);

				if (globalMapper)
				{
					Microsoft.Maui.Controls.Shapes.Shape.RemapForControls();
				}
				else
				{
					var shapeHandler = new ShapeViewHandler(mapper);
					shapeHandler.SetMauiContext(handler.MauiContext!);
					shape.Handler = shapeHandler;
					Assert.True(nativeSibling.IsAccessibilityElement);
					Assert.True(handler.PlatformView.IsAccessibilityElement);
				}

				layout.Insert(1, shape);
				Assert.True(nativeSibling.IsAccessibilityElement);
				Assert.False(handler.PlatformView.IsAccessibilityElement);
				Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				ShapeViewHandler.Mapper = original;
			}
		});

	[Fact]
	public Task DecorativeWrapperRemovalRefreshesRoleAfterCustomShapeMapping() =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var shape = new BoxView();
			bool exposeSibling = false;
			var mapper = new PropertyMapper<IShapeView, IShapeViewHandler>(ShapeViewHandler.Mapper);
			mapper.AppendToMapping(nameof(IShapeView.Shape), (_, _) => nativeSibling.IsAccessibilityElement = exposeSibling);
			var shapeHandler = new ShapeViewHandler(mapper);
			shapeHandler.SetMauiContext(MauiContext);
			shape.Handler = shapeHandler;

			var wrapper = new ContentView { Content = shape };
			var layout = new VerticalStackLayout { sibling, wrapper };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(nativeHost.IsAccessibilityElement);

			exposeSibling = true;
			shapeHandler.UpdateValue(nameof(IShapeView.Shape));
			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.True(nativeHost.IsAccessibilityElement);

			layout.Remove(wrapper);

			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task LayoutReplacementOfHiddenCheckBoxesDoesNotRescanAncestor(bool clipped) =>
		InvokeOnMainThreadAsync(() =>
		{
			CheckBox CreateHiddenCheckBox() => new()
			{
				IsVisible = false,
				Clip = clipped ? new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) } : null,
			};

			var layout = new VerticalStackLayout();
			for (int i = 0; i < 16; i++)
				layout.Add(CreateHiddenCheckBox());

			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Options");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int updates = handler.SemanticsUpdates;
			for (int i = 0; i < layout.Count; i++)
				layout[i] = CreateHiddenCheckBox();

			Assert.Equal(updates, handler.SemanticsUpdates);
			var nativeCheckBox = Assert.IsType<MauiCheckBox>(layout[0].Handler!.PlatformView);
			var lifecycle = (IUIViewLifeCycleEvents)nativeCheckBox;
			EventHandler listener = static (_, _) => { };
			lifecycle.MovedToWindow += listener;
			try
			{
				layout[0] = CreateHiddenCheckBox();
				Assert.True(handler.SemanticsUpdates > updates);
			}
			finally
			{
				lifecycle.MovedToWindow -= listener;
			}

			updates = handler.SemanticsUpdates;
			nativeCheckBox = Assert.IsType<MauiCheckBox>(layout[0].Handler!.PlatformView);
			using var customChild = new AccessibilityWindowCallbackView { Hidden = true };
			nativeCheckBox.AddSubview(customChild);
			layout[0] = CreateHiddenCheckBox();
			Assert.True(handler.SemanticsUpdates > updates);
		});

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(true, false, false)]
	[InlineData(true, true, false)]
	[InlineData(true, false, true)]
	public Task DecorativeWrapperAppendRefreshesRoleAfterCustomContentMapping(bool useBorder, bool globalMapper, bool nestedInLayout) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<ContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var original = BorderHandler.Mapper;
			try
			{
				View wrapper;
				IViewHandler wrapperHandler;
				if (useBorder)
				{
					var mapper = new PropertyMapper<IBorderView, IBorderHandler>(original);
					if (globalMapper)
						BorderHandler.Mapper = mapper.TrackFrameworkMappings();
					mapper.AppendToMapping(nameof(IBorderView.Content), (_, _) => nativeSibling.IsAccessibilityElement = true);
					wrapper = new Border { Content = new BoxView() };
					wrapperHandler = globalMapper ? new BorderHandler() : new BorderHandler(mapper);
				}
				else
				{
					var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
					mapper.AppendToMapping(nameof(IContentView.Content), (_, _) => nativeSibling.IsAccessibilityElement = true);
					wrapper = new ContentView { Content = new BoxView() };
					wrapperHandler = new ContentViewHandler(mapper);
				}
				wrapperHandler.SetMauiContext(handler.MauiContext!);
				wrapper.Handler = wrapperHandler;
				Assert.True(nativeSibling.IsAccessibilityElement);
				Assert.True(handler.PlatformView.IsAccessibilityElement);

				layout.Insert(1, nestedInLayout ? new Grid { wrapper } : wrapper);
				Assert.Same(wrapperHandler, wrapper.Handler);
				Assert.False(handler.PlatformView.IsAccessibilityElement);
				Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				BorderHandler.Mapper = original;
			}
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task DecorativeGridAppendRefreshesRoleAfterCustomLayoutMapping(bool clipped) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<ContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var mapper = new PropertyMapper<ILayout, ILayoutHandler>(LayoutHandler.Mapper);
			mapper.AppendToMapping(nameof(ILayout.ClipsToBounds), (_, _) => nativeSibling.IsAccessibilityElement = true);
			var grid = new Grid { new BoxView() };
			if (clipped)
				grid.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) };
			var gridHandler = new LayoutHandler(mapper);
			gridHandler.SetMauiContext(handler.MauiContext!);
			grid.Handler = gridHandler;
			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			layout.Insert(1, grid);
			Assert.Same(gridHandler, grid.Handler);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(DecorationWrapper.Border)]
	[InlineData(DecorationWrapper.GridWithBorder)]
	public Task DecorativeBorderAppendRefreshesRoleAfterCustomPlatformViewFactory(DecorationWrapper wrapper) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<ContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var original = BorderHandler.PlatformViewFactory;
			try
			{
				BorderHandler.PlatformViewFactory = _ =>
				{
					nativeSibling.IsAccessibilityElement = true;
					return new Microsoft.Maui.Platform.ContentView();
				};

				layout.Insert(1, WrapDecoration(new BoxView(), wrapper));
				Assert.True(nativeSibling.IsAccessibilityElement);
				Assert.False(handler.PlatformView.IsAccessibilityElement);
				Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				BorderHandler.PlatformViewFactory = original;
			}
		});

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(true, false, false)]
	[InlineData(false, true, false)]
	[InlineData(false, false, true)]
	public Task BindableLayoutExcludedBordersWithAccessibleChildrenDoNotRefreshAncestorRole(bool nested, bool useIndicator, bool clippedAndHidden) =>
		InvokeOnMainThreadAsync(() =>
		{
			var items = new ObservableCollection<int>();
			var layout = new VerticalStackLayout();
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() =>
			{
				View child = useIndicator ? new ActivityIndicator { IsRunning = true } : new Button { Text = "Action" };
				if (useIndicator)
					SemanticProperties.SetDescription(child, "Loading");
				var border = new Border { Content = nested ? new Grid { child } : child };
				if (clippedAndHidden)
				{
					border.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) };
					border.IsVisible = false;
				}
				else
					AutomationProperties.SetExcludedWithChildren(border, true);
				return border;
			}));
			BindableLayout.SetItemsSource(layout, items);
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			int updates = handler.SemanticsUpdates;
			for (int i = 0; i < 16; i++)
				items.Add(i);
			Assert.Equal(16, layout.Count);
			Assert.Equal(updates, handler.SemanticsUpdates);

			for (int i = 15; i > 0; i--)
				items.RemoveAt(i);
			var remaining = Assert.IsType<Border>(Assert.Single(layout.Children));
			var borderHandler = Assert.IsType<BorderHandler>(remaining.Handler);
			var leaf = nested ? Assert.Single(Assert.IsType<Grid>(remaining.Content).Children) : remaining.Content;
			var nativeLeaf = Assert.IsAssignableFrom<UIView>(leaf?.Handler?.PlatformView);
			if (clippedAndHidden)
				Assert.True(Assert.IsType<WrapperView>(borderHandler.ContainerView).Hidden);
			else
				Assert.True(borderHandler.PlatformView.AccessibilityElementsHidden);
			Assert.True(nativeLeaf.IsAccessibilityElement);
			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			if (clippedAndHidden)
				remaining.IsVisible = true;
			else
				AutomationProperties.SetExcludedWithChildren(remaining, false);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			items.RemoveAt(0);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task HiddenImageMutationRefreshesRoleAfterLoadingCallback(bool replace) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView;
			var layout = new Grid { sibling, new BoxView() };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(nativeHost.IsAccessibilityElement);

			var image = new Image { IsVisible = false, Source = "red.png" };
			image.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Image.IsLoading) && image.IsLoading)
				{
					nativeSibling.IsAccessibilityElement = true;
					image.Source = null;
				}
			};

			if (replace)
				layout[1] = image;
			else
				layout.Add(image);

			Assert.Null(image.Source);
			var imageHandler = Assert.IsType<ImageHandler>(image.Handler);
			Assert.True(imageHandler.PlatformView.Hidden || ((IViewHandler)imageHandler).ContainerView is UIView { Hidden: true });
			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task HiddenImageButtonAppendRefreshesRoleAfterLoadingObserver() =>
		InvokeOnMainThreadAsync(() =>
		{
			var warmup = CreateHandler<ImageButtonHandler>(new ImageButton { Source = "red.png" });
			Assert.NotNull(warmup.PlatformView.ImageForState(UIControlState.Normal));
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView;
			var layout = new Grid { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(nativeHost.IsAccessibilityElement);

			var button = new ImageButton { IsVisible = false, Source = "red.png" };
			button.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(ImageButton.IsLoading) && button.IsLoading)
					nativeSibling.IsAccessibilityElement = true;
			};
			layout.Add(button);

			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task HiddenButtonAppendRefreshesRoleAfterCustomPlatformViewFactory() =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(nativeHost.IsAccessibilityElement);

			var original = ButtonHandler.PlatformViewFactory;
			try
			{
				ButtonHandler.PlatformViewFactory = _ =>
				{
					nativeSibling.IsAccessibilityElement = true;
					return new UIButton(UIButtonType.System);
				};

				var button = new Button { IsVisible = false, Text = "Hidden action" };
				layout.Add(button);

				var handler = Assert.IsType<ButtonHandler>(button.Handler);
				Assert.True(Assert.IsType<WrapperView>(handler.ContainerView).Hidden);
				Assert.True(nativeSibling.IsAccessibilityElement);
				Assert.False(nativeHost.IsAccessibilityElement);
				Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				ButtonHandler.PlatformViewFactory = original;
			}
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task HiddenImageAppendRefreshesRoleAfterImageServiceCallback(bool callbackInFactory) =>
		InvokeOnMainThreadAsync(() =>
		{
			Action? onLoad = null;
			EnsureHandlerCreated(builder => builder.ConfigureImageSources(services =>
				services.AddService<IFileImageSource>(_ =>
				{
					if (!callbackInFactory)
						return new AccessibilityCallbackFileImageSourceService(() => onLoad?.Invoke());

					onLoad?.Invoke();
					return new FileImageSourceService();
				})));
			if (!callbackInFactory)
				Assert.NotNull(CreateHandler<ImageHandler>(new Image { Source = "red.png" }).PlatformView.Image);

			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(nativeHost.IsAccessibilityElement);

			onLoad = () => nativeSibling.IsAccessibilityElement = true;
			layout.Add(new Image { IsVisible = false, Source = "red.png" });

			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	sealed class AccessibilityCallbackFileImageSourceService(Action onLoad) : FileImageSourceService
	{
		public override Task<IImageSourceServiceResult<UIImage>?> GetImageAsync(
			IImageSource source, float scale = 1, CancellationToken cancellationToken = default)
		{
			onLoad();
			return base.GetImageAsync(source, scale, cancellationToken);
		}
	}

	[Fact]
	public Task HiddenImageAppendRefreshesRoleAfterCachedFileServiceLogsFailure() =>
		InvokeOnMainThreadAsync(() =>
		{
			Action? onWarning = null;
			EnsureHandlerCreated(builder => builder.ConfigureImageSources(services =>
				services.AddService<IFileImageSource>(_ => new FileImageSourceService(new FileImageWarningLogger(() => onWarning?.Invoke())))));
			var warmup = CreateHandler<ImageHandler>(new Image { Source = "red.png" });
			Assert.NotNull(warmup.PlatformView.Image);
			var provider = Assert.IsType<ImageSourceServiceProvider>(
				warmup.MauiContext!.Services.GetRequiredService<IImageSourceServiceProvider>());
			Assert.NotNull(provider.GetCachedStockFileService(typeof(FileImageSource)));

			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(nativeHost.IsAccessibilityElement);
			onWarning = () => nativeSibling.IsAccessibilityElement = true;

			layout.Add(new Image { IsVisible = false, Source = "missing_accessibility_test_image.png" });

			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	sealed class FileImageWarningLogger(Action onWarning) : ILogger<FileImageSourceService>
	{
		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
		public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (IsEnabled(logLevel))
				onWarning();
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public Task HiddenSwitchAppendRefreshesRoleAfterCustomPlatformViewFactory(bool restoreBeforeInsertion, bool oneShot) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(nativeHost.IsAccessibilityElement);

			var original = SwitchHandler.PlatformViewFactory;
			try
			{
				SwitchHandler.PlatformViewFactory = _ =>
				{
					if (oneShot)
						SwitchHandler.PlatformViewFactory = null;
					nativeSibling.IsAccessibilityElement = true;
					return restoreBeforeInsertion ? new CustomNativeSwitch() : new UISwitch(CoreGraphics.CGRect.Empty);
				};

				var item = new Switch { IsVisible = false };
				var existingHandler = oneShot ? null : CreateHandler<SwitchHandler>(item);
				if (restoreBeforeInsertion)
					SwitchHandler.PlatformViewFactory = original;

				Assert.True(nativeHost.IsAccessibilityElement);
				layout.Add(item);
				var handler = Assert.IsType<SwitchHandler>(item.Handler);
				if (existingHandler is not null)
					Assert.Same(existingHandler, handler);
				if (oneShot)
				{
					Assert.Null(SwitchHandler.PlatformViewFactory);
					Assert.IsType<UISwitch>(handler.PlatformView);
				}
				Assert.True(Assert.IsType<WrapperView>(handler.ContainerView).Hidden);
				Assert.True(nativeSibling.IsAccessibilityElement);
				Assert.False(nativeHost.IsAccessibilityElement);
				Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				SwitchHandler.PlatformViewFactory = original;
			}
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task HiddenStockControlAppendRefreshesRoleAfterCustomPlatformViewFactory(bool useCheckBox) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(nativeHost.IsAccessibilityElement);

			var original = SliderHandler.PlatformViewFactory;
			var originalCheckBox = CheckBoxHandler.PlatformViewFactory;
			try
			{
				VisualElement item;
				if (useCheckBox)
				{
					CheckBoxHandler.PlatformViewFactory = _ =>
					{
						nativeSibling.IsAccessibilityElement = true;
						return new MauiCheckBox();
					};
					item = new CheckBox { IsVisible = false };
				}
				else
				{
					SliderHandler.PlatformViewFactory = _ =>
					{
						nativeSibling.IsAccessibilityElement = true;
						return new UISlider();
					};
					item = new Slider { IsVisible = false };
				}

				layout.Add(item);

				Assert.True(Assert.IsAssignableFrom<UIView>(item.Handler?.PlatformView).Hidden);
				Assert.True(nativeSibling.IsAccessibilityElement);
				Assert.False(nativeHost.IsAccessibilityElement);
				Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				SliderHandler.PlatformViewFactory = original;
				CheckBoxHandler.PlatformViewFactory = originalCheckBox;
			}
		});

	sealed class CustomNativeSwitch() : UISwitch(CoreGraphics.CGRect.Empty)
	{
	}

	[Theory]
	[InlineData("Changed", false)]
	[InlineData("Changed", true)]
	[InlineData("Changing", false)]
	[InlineData("Changing", true)]
	[InlineData("ChangingOverride", false)]
	[InlineData("ChangingOverride", true)]
	[InlineData("ChangedOverride", false)]
	[InlineData("ChangedOverride", true)]
	public Task DecorativeAppendRefreshesRoleAfterHandlerLifecycleCallback(string callback, bool nested) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			var nativeSibling = Assert.IsAssignableFrom<UIView>(sibling.Handler?.PlatformView);
			Assert.True(nativeHost.IsAccessibilityElement);
			Assert.False(nativeSibling.IsAccessibilityElement);

			BoxView decoration = callback is "ChangingOverride" or "ChangedOverride"
				? new HandlerLifecycleBoxView(callback == "ChangingOverride", ExposeSibling) : new BoxView();
			if (callback == "Changing")
				decoration.HandlerChanging += (_, args) =>
				{
					if (args.NewHandler is not null)
						ExposeSibling();
				};
			else if (callback == "Changed")
				decoration.HandlerChanged += (_, _) => ExposeSibling();
			layout.Add(nested ? new Grid { decoration } : decoration);

			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);

			void ExposeSibling() => nativeSibling.IsAccessibilityElement = true;
		});

	sealed class HandlerLifecycleBoxView(bool changing, Action exposeSibling) : BoxView
	{
		protected override void OnHandlerChanging(HandlerChangingEventArgs args)
		{
			base.OnHandlerChanging(args);
			if (changing && args.NewHandler is not null)
				exposeSibling();
		}

		protected override void OnHandlerChanged()
		{
			base.OnHandlerChanged();
			if (!changing && Handler is not null)
				exposeSibling();
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task DecorativeAppendRefreshesRoleAfterPlatformEffectAttaches(bool nested) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<ContentViewHandler>(host);
			var nativeSibling = Assert.IsAssignableFrom<UIView>(sibling.Handler?.PlatformView);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var child = new BoxView();
			child.Effects.Add(new SiblingAccessibilityEffect(nativeSibling));
			layout.Add(nested ? new Grid { child } : child);

			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	sealed class SiblingAccessibilityEffect(UIView sibling) : RoutingEffect
	{
		public UIView Sibling { get; } = sibling;
	}

	sealed class SiblingAccessibilityPlatformEffect : PlatformEffect
	{
		protected override void OnAttached()
		{
			var effect = Assert.IsType<SiblingAccessibilityEffect>(Assert.Single(Element.Effects));
			effect.Sibling.IsAccessibilityElement = true;
		}

		protected override void OnDetached()
		{
		}
	}

	[Fact]
	public Task DecorativeAppendRefreshesRoleAfterGestureFactoryCallback() =>
		InvokeOnMainThreadAsync(() =>
		{
			var decoration = new BoxView();
			var sibling = new BoxView();
			var factory = new CallbackGestureFactory(element =>
			{
				if (ReferenceEquals(element, decoration))
					Assert.IsAssignableFrom<UIView>(sibling.Handler?.PlatformView).IsAccessibilityElement = true;
			});
			EnsureHandlerCreated(builder => builder.Services.AddSingleton<IGesturePlatformManagerFactory>(factory));
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var native = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(native.IsAccessibilityElement);

			layout.Add(decoration);

			Assert.True(Assert.IsAssignableFrom<UIView>(sibling.Handler?.PlatformView).IsAccessibilityElement);
			Assert.False(native.IsAccessibilityElement);
			Assert.True(native.ShouldGroupAccessibilityChildren);
		});

	sealed class CallbackGestureFactory(Action<IView?> onCreate) : IGesturePlatformManagerFactory
	{
		public IGesturePlatformManager CreateGesturePlatformManager(IViewHandler handler)
		{
			onCreate(handler.VirtualView);
			return new Microsoft.Maui.Controls.Platform.GesturePlatformManager(handler);
		}
	}

	[Fact]
	public Task DecorativeShapeAppendRefreshesRoleAfterCustomPlatformViewFactory() =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(nativeHost.IsAccessibilityElement);

			var original = ShapeViewHandler.PlatformViewFactory;
			try
			{
				ShapeViewHandler.PlatformViewFactory = _ =>
				{
					nativeSibling.IsAccessibilityElement = true;
					return new MauiShapeView();
				};

				layout.Add(new BoxView());
				Assert.True(nativeSibling.IsAccessibilityElement);
				Assert.False(nativeHost.IsAccessibilityElement);
				Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				ShapeViewHandler.PlatformViewFactory = original;
			}
		});

	[Theory]
	[InlineData(DecorationWrapper.None)]
	[InlineData(DecorationWrapper.ContentView)]
	[InlineData(DecorationWrapper.Grid)]
	public Task DecorativeWrapperAppendRefreshesRoleAfterCustomPlatformViewFactory(DecorationWrapper wrapper) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");

			var originalContentFactory = ContentViewHandler.PlatformViewFactory;
			var originalLayoutFactory = LayoutHandler.PlatformViewFactory;
			try
			{
				if (wrapper == DecorationWrapper.None)
					LayoutHandler.PlatformViewFactory = _ => new SiblingRevealingLayoutView(nativeSibling);

				var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
				Assert.True(nativeHost.IsAccessibilityElement);

				if (wrapper == DecorationWrapper.ContentView)
				{
					ContentViewHandler.PlatformViewFactory = _ =>
					{
						nativeSibling.IsAccessibilityElement = true;
						return new Microsoft.Maui.Platform.ContentView();
					};
				}
				else if (wrapper == DecorationWrapper.Grid)
				{
					LayoutHandler.PlatformViewFactory = _ =>
					{
						nativeSibling.IsAccessibilityElement = true;
						return new LayoutView();
					};
				}
				else
				{
					LayoutHandler.PlatformViewFactory = originalLayoutFactory;
					Assert.IsType<SiblingRevealingLayoutView>(layout.Handler!.PlatformView).RevealOnNextSubview = true;
				}

				layout.Add(WrapDecoration(new BoxView(), wrapper));
				Assert.True(nativeSibling.IsAccessibilityElement);
				Assert.False(nativeHost.IsAccessibilityElement);
				Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				ContentViewHandler.PlatformViewFactory = originalContentFactory;
				LayoutHandler.PlatformViewFactory = originalLayoutFactory;
			}
		});

	sealed class SiblingRevealingLayoutView(UIView sibling) : LayoutView
	{
		public bool RevealOnNextSubview { get; set; }

		public override void SubviewAdded(UIView uiview)
		{
			base.SubviewAdded(uiview);
			if (RevealOnNextSubview)
			{
				RevealOnNextSubview = false;
				sibling.IsAccessibilityElement = true;
			}
		}
	}

	[Fact]
	public Task DecorativeLayoutAppendRefreshesRoleAfterCustomBoxViewHandler() =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var layout = new VerticalStackLayout { sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(nativeHost.IsAccessibilityElement);

			var customHandler = new SiblingRevealingBoxViewHandler(nativeSibling);
			customHandler.SetMauiContext(MauiContext);
			var decoration = new BoxView { Handler = customHandler };
			layout.Add(decoration);

			Assert.Same(customHandler, decoration.Handler);
			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	sealed class SiblingRevealingBoxViewHandler(UIView sibling) : Controls.Handlers.BoxViewHandler
	{
		protected override MauiShapeView CreatePlatformView()
		{
			sibling.IsAccessibilityElement = true;
			return base.CreatePlatformView();
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task RegisteredBoxViewFactoryRefreshesRoleAfterDecorativeMutation(bool replace) =>
		InvokeOnMainThreadAsync(() =>
		{
			UIView? nativeSibling = null;
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<BoxView>(_ =>
				{
					if (nativeSibling is not null)
						nativeSibling.IsAccessibilityElement = true;
					return new Controls.Handlers.BoxViewHandler();
				})));

			var sibling = new BoxView();
			var layout = new VerticalStackLayout { sibling };
			if (replace)
				layout.Add(new BoxView());
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			nativeSibling = Assert.IsAssignableFrom<UIView>(sibling.Handler?.PlatformView);
			Assert.True(nativeHost.IsAccessibilityElement);
			Assert.False(nativeSibling.IsAccessibilityElement);

			var decoration = new BoxView();
			if (replace)
				layout[1] = decoration;
			else
				layout.Add(decoration);

			Assert.IsType<Controls.Handlers.BoxViewHandler>(decoration.Handler);
			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	public enum DecorationWrapper
	{
		None,
		ContentView,
		DerivedContentView,
		Border,
		Grid,
		GridWithBorder,
		BorderWithGrid,
		GridWithBorderWithGrid,
		ClippedGrid,
	}

	sealed class InheritedLifecycleContentView : ContentView
	{
	}

	sealed class IncrementalAccessibilityTemplateSelector(BoxView sentinel, DecorationWrapper wrapper, bool clipped = false, bool rectangle = false) : DataTemplateSelector
	{
		readonly DataTemplate _sentinel = new(() => WrapDecoration(sentinel, wrapper));
		readonly DataTemplate _decoration = new(() => WrapDecoration(
			rectangle ? new Microsoft.Maui.Controls.Shapes.Rectangle() : CreateBoxView(clipped), wrapper));
		readonly DataTemplate _action = new(() =>
		{
			if (!clipped)
				return new Button { Text = "Action" };

			var shape = CreateBoxView(clipped);
			SemanticProperties.SetDescription(shape, "Accessible swatch");
			return shape;
		});

		static BoxView CreateBoxView(bool clipped) => new()
		{
			Clip = clipped ? new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) } : null,
		};

		protected override DataTemplate OnSelectTemplate(object item, BindableObject container) =>
			(int)item switch { 0 => _sentinel, -1 => _action, _ => _decoration };
	}

	static View WrapDecoration(View child, DecorationWrapper wrapper) => wrapper switch
	{
		DecorationWrapper.ContentView => new ContentView { Content = child },
		DecorationWrapper.DerivedContentView => new InheritedLifecycleContentView { Content = child },
		DecorationWrapper.Border => new Border { Content = child },
		DecorationWrapper.Grid => new Grid { child, new BoxView() },
		DecorationWrapper.ClippedGrid => new Grid
		{
			Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) },
			Children = { child },
		},
		DecorationWrapper.GridWithBorder => new Grid { new Border { Content = child }, new BoxView() },
		DecorationWrapper.BorderWithGrid => new Border { Content = new Grid { child } },
		DecorationWrapper.GridWithBorderWithGrid => new Grid { new Border { Content = new Grid { child } } },
		_ => child
	};

	sealed class RangeObservableCollection : ObservableCollection<int>
	{
		public void AddRange(int[] values)
		{
			var index = Count;
			foreach (var value in values)
				Items.Add(value);
			OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, values, index));
		}

		public void ReplaceRange(int[] values)
		{
			var previous = new int[values.Length];
			for (int i = 0; i < values.Length; i++)
			{
				previous[i] = Items[i];
				Items[i] = values[i];
			}
			OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, values, previous, 0));
		}
	}

	[Fact]
	public async Task ReincludingSubtreeRestoresItsContentRole()
	{
		var button = new Button { Text = "Action" };
		var border = new Border { Content = button };
		SemanticProperties.SetDescription(border, "Actions");
		var handler = await CreateHandlerAsync<BorderHandler>(border);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			AutomationProperties.SetExcludedWithChildren(border, true);
			button.IsVisible = false;
			button.IsVisible = true;
			AutomationProperties.SetExcludedWithChildren(border, false);
			Assert.False(handler.PlatformView.AccessibilityElementsHidden);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	[Fact]
	public Task ReincludingAccessibleBorderRefreshesEnclosingContentRole() =>
		InvokeOnMainThreadAsync(() =>
		{
			var border = new Border
			{
				Content = new BoxView(),
				GestureRecognizers = { new TapGestureRecognizer() },
			};
			SemanticProperties.SetDescription(border, "Action");
			AutomationProperties.SetExcludedWithChildren(border, true);
			var view = new ContentView { Content = border };
			SemanticProperties.SetDescription(view, "Actions");
			var handler = CreateHandler<CountingContentViewHandler>(view);

			var native = Assert.IsAssignableFrom<UIView>(border.Handler?.PlatformView);
			Assert.True(native.IsAccessibilityElement);
			Assert.True(native.AccessibilityElementsHidden);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			int updates = handler.SemanticsUpdates;
			AutomationProperties.SetExcludedWithChildren(border, false);

			Assert.False(native.AccessibilityElementsHidden);
			Assert.True(native.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			Assert.Equal(updates + 1, handler.SemanticsUpdates);
		});

	[Fact]
	public async Task UpdatingAccessibleButtonTextDoesNotRemapAncestorRole()
	{
		var button = new Button { Text = "Action" };
		SemanticProperties.SetDescription(button, "First");
		var view = new ContentView { Content = new Grid { button } };
		SemanticProperties.SetDescription(view, "Actions");
		var handler = await CreateHandlerAsync<CountingContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			var count = handler.SemanticsUpdates;
			SemanticProperties.SetDescription(button, "Second");
			Assert.Equal("Second", Assert.IsAssignableFrom<UIView>(button.Handler?.PlatformView).AccessibilityLabel);
			Assert.Equal(count, handler.SemanticsUpdates);
		});
	}

	[Fact]
	public async Task UpdatingAccessibleBorderTextDoesNotRemapAncestorRole()
	{
		var item = new Border
		{
			Content = new Label { Text = "Action" },
			GestureRecognizers = { new TapGestureRecognizer() },
		};
		SemanticProperties.SetDescription(item, "First");
		var view = new ContentView { Content = new Grid { item } };
		SemanticProperties.SetDescription(view, "Actions");
		var handler = await CreateHandlerAsync<CountingContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			var native = Assert.IsAssignableFrom<UIView>(item.Handler?.PlatformView);
			Assert.True(native.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			var count = handler.SemanticsUpdates;
			SemanticProperties.SetDescription(item, "Second");
			Assert.Equal("Second", native.AccessibilityLabel);
			Assert.True(native.IsAccessibilityElement);
			Assert.Equal(count, handler.SemanticsUpdates);
		});
	}

	[Fact]
	public async Task AncestorRoleUsesFinalMappedCompatibilityOpacity()
	{
		var child = new BoxView();
		var view = new ContentView { Content = child };
		SemanticProperties.SetDescription(view, "Actions");
		var renderer = await CreateHandlerAsync<MinimumOpacityRenderer>(child);
		var handler = await CreateHandlerAsync<CountingContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Same(renderer, child.Handler);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			child.Opacity = 0;
			Assert.True(renderer.Alpha > 0);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			child.Opacity = 0.15;
			Assert.True(renderer.Alpha > 0);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			child.Opacity = 0.5;
			Assert.False(handler.PlatformView.IsAccessibilityElement);
		});
	}

	[Fact]
	public Task LayoutReplacementOfHiddenSteppersDoesNotRescanAncestorUnlessWindowCallbacksRun()
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(static handlers =>
			handlers.AddHandler<ContentView, CountingContentViewHandler>()));

		static Stepper CreateHiddenStepper() => new() { IsVisible = false };

		var layout = new VerticalStackLayout();
		for (int i = 0; i < 16; i++)
			layout.Add(CreateHiddenStepper());
		var host = new ContentView { Content = layout };
		SemanticProperties.SetDescription(host, "Values");

		return CreateHandlerAndAddToWindow<CountingContentViewHandler>(host, handler =>
		{
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			layout.Insert(0, sentinel);
			int updates = handler.SemanticsUpdates;
			nativeSentinel.HiddenReads = 0;

			for (int i = 1; i < layout.Count; i++)
				layout[i] = CreateHiddenStepper();

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);

			using var callbackChild = new AccessibilityWindowCallbackView
			{
				Hidden = true,
				OnDetach = () => nativeSentinel.IsAccessibilityElement = true,
			};
			Assert.IsAssignableFrom<UIView>(layout[1].Handler!.PlatformView).AddSubview(callbackChild);
			Assert.NotNull(callbackChild.Window);
			layout[1] = CreateHiddenStepper();
			Assert.True(handler.SemanticsUpdates > updates);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

#pragma warning disable CS0618 // Frame and its renderer are obsolete but supported for compatibility.
	[Theory]
	[InlineData("Frame", false)]
	[InlineData("ScrollView", false)]
	[InlineData("ScrollView", true)]
	[InlineData("ClippedScrollView", false)]
	public Task BindableLayoutExcludedContentHostsDoNotRescanAncestorAndRecoverTheirRole(string control, bool transparent) =>
		InvokeOnMainThreadAsync(() =>
		{
			var items = new ObservableCollection<int>();
			var layout = new VerticalStackLayout();
			BindableLayout.SetItemTemplate(layout,
				new DataTemplate(() => control == "Frame"
					? (View)new Frame { IsVisible = false, Content = new Button { Text = "Action" } }
					: new ScrollView
					{
						IsVisible = transparent,
						Opacity = transparent ? 0 : 1,
						Content = new Button { Text = "Action" },
						Clip = control == "ClippedScrollView"
							? new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) }
							: null,
					}));
			BindableLayout.SetItemsSource(layout, items);
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			int updates = handler.SemanticsUpdates;
			for (int i = 0; i < 16; i++)
				items.Add(i);
			Assert.Equal(16, layout.Count);
			Assert.Equal(updates, handler.SemanticsUpdates);

			var item = Assert.IsAssignableFrom<VisualElement>(layout[0]);
			UIView? scrollAction = null;
			if (item is ScrollView scroll)
			{
				var scrollHandler = Assert.IsType<ScrollViewHandler>(item.Handler);
				var nativeScroll = Assert.IsType<MauiScrollView>(scrollHandler.PlatformView);
				if (control == "ClippedScrollView")
					Assert.Same(Assert.IsType<WrapperView>(scrollHandler.ContainerView), nativeScroll.Superview);
				var actionHandler = Assert.IsType<ButtonHandler>(Assert.IsType<Button>(scroll.Content).Handler);
				Assert.Same(nativeScroll, Assert.IsAssignableFrom<UIView>(actionHandler.ContainerView).Superview);
				scrollAction = actionHandler.PlatformView;
			}
			else
				Assert.IsType<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(item.Handler);
			item.IsVisible = true;
			if (transparent)
				item.Opacity = 1;
			if (scrollAction is not null)
			{
				Assert.False(scrollAction.Hidden);
				Assert.True(scrollAction.IsAccessibilityElement);
			}
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			if (transparent)
				item.Opacity = 0;
			else
				item.IsVisible = false;
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);

			updates = handler.SemanticsUpdates;
			while (items.Count > 0)
				items.RemoveAt(items.Count - 1);
			Assert.Empty(layout);
			Assert.Equal(updates, handler.SemanticsUpdates);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task HiddenFrameWithCustomMapperStillRefreshesAncestorAccessibilityRole(bool customizeChild) =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper;
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			if (!customizeChild)
			{
				var mapper = new PropertyMapper<Frame, Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(original);
				mapper.AppendToMapping(nameof(IView.Visibility), (_, frame) =>
				{
					if (!frame.IsVisible)
						nativeSentinel.IsAccessibilityElement = true;
				});
				Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = mapper;
			}
			try
			{
				var layout = new VerticalStackLayout { sentinel };
				var host = new ContentView { Content = layout };
				SemanticProperties.SetDescription(host, "Items");
				var handler = CreateHandler<ContentViewHandler>(host);
				Assert.True(handler.PlatformView.IsAccessibilityElement);

				var shape = new BoxView();
				if (customizeChild)
				{
					var shapeMapper = new PropertyMapper<IShapeView, IShapeViewHandler>(ShapeViewHandler.Mapper);
					shapeMapper.AppendToMapping(nameof(IShapeView.Shape), (_, _) => nativeSentinel.IsAccessibilityElement = true);
					var shapeHandler = new ShapeViewHandler(shapeMapper);
					shapeHandler.SetMauiContext(handler.MauiContext!);
					shape.Handler = shapeHandler;
				}
				var frame = new Frame { Content = shape, IsVisible = false };
				CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);
				Assert.True(nativeSentinel.IsAccessibilityElement);
				Assert.True(handler.PlatformView.IsAccessibilityElement);

				layout.Add(frame);
				Assert.False(handler.PlatformView.IsAccessibilityElement);
				Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = original;
			}
		});
#pragma warning restore CS0618

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task PositiveCompatibilityOpacityDoesNotAllocateForContentRoles(bool useFrame) =>
		InvokeOnMainThreadAsync(() =>
		{
			const int updates = 100;
#pragma warning disable CS0618 // Frame and its renderer are obsolete but supported for compatibility.
			VisualElement child = useFrame ? new Frame() : new BoxView();
			using UIView renderer = child is Frame frame
				? CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame)
				: CreateHandler<MinimumOpacityRenderer>((BoxView)child);
#pragma warning restore CS0618

			long MeasureOpacityUpdates(bool enabled)
			{
				AppContext.SetSwitch(RuntimeFeature.AccessibilityContentHierarchySwitch, enabled);
				for (int i = 0; i < updates; i++)
					child.Opacity = i % 2 == 0 ? 0.75 : 0.5;

				long before = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < updates; i++)
					child.Opacity = i % 2 == 0 ? 0.75 : 0.5;
				return GC.GetAllocatedBytesForCurrentThread() - before;
			}

			long legacy = MeasureOpacityUpdates(false);
			long enabled = MeasureOpacityUpdates(true);
			Assert.True(enabled <= legacy + 8 * updates, $"Enabled: {enabled} bytes, legacy: {legacy} bytes.");
		});

	sealed class MinimumOpacityRenderer : Microsoft.Maui.Controls.Handlers.Compatibility.ViewRenderer<BoxView, UILabel>, IElementHandler
	{
		public MinimumOpacityRenderer() : base(CreateMapper())
		{
		}

		object IElementHandler.PlatformView => Control is UIView native ? native : this;

		protected override void OnElementChanged(ElementChangedEventArgs<BoxView> e)
		{
			base.OnElementChanged(e);
			if (e.NewElement is not null && Control is null)
				SetNativeControl(new UILabel { Text = "Action", IsAccessibilityElement = true });
		}

		static PropertyMapper<BoxView, IPlatformViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<BoxView, IPlatformViewHandler>(VisualElementRendererMapper);
			mapper.AppendToMapping(nameof(IView.Opacity), (handler, view) =>
			{
				if (handler.ContainerView is UIView wrapper && wrapper.Alpha == 0)
					wrapper.Alpha = 0.1f;
				if (handler.PlatformView is UILabel label)
					label.AccessibilityElementsHidden = view.Opacity is > 0 and < 0.2;
			});
			return mapper;
		}
	}

	[Theory]
	[InlineData("Excluded")]
	[InlineData("HiddenLabel")]
	[InlineData("HiddenRenderer")]
	public Task ExcludedCompatibilityLabelOpacityDoesNotRefreshAttachedAncestor(string exclusion) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new BoxView();
			if (exclusion == "Excluded")
				AutomationProperties.SetExcludedWithChildren(child, true);
			var renderer = CreateHandler<StockLabelRenderer>(child);
			var native = Assert.IsType<UILabel>(((IElementHandler)renderer).PlatformView);
			UIView excludedView = exclusion == "HiddenRenderer" ? renderer : native;
			if (exclusion != "Excluded")
				excludedView.Hidden = true;
			var layout = new Grid { child };
			for (int i = 0; i < 32; i++)
				layout.Add(new BoxView());
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Actions");
			var parent = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(exclusion == "Excluded" ? native.AccessibilityElementsHidden : excludedView.Hidden);
			Assert.Same(renderer, native.Superview);
			Assert.True(parent.PlatformView.IsAccessibilityElement);

			int updates = parent.SemanticsUpdates;
			for (int i = 0; i < 10; i++)
				child.Opacity = i % 2 == 0 ? 0.75 : 0.5;
			Assert.Equal(0.5, (double)renderer.Alpha);
			Assert.Equal(updates, parent.SemanticsUpdates);

			renderer.ElementPropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(IView.Opacity))
				{
					if (exclusion == "Excluded")
						native.AccessibilityElementsHidden = false;
					else
						excludedView.Hidden = false;
				}
			};
			child.Opacity = 0.25;
			Assert.True(parent.SemanticsUpdates > updates);
			Assert.False(parent.PlatformView.IsAccessibilityElement);
		});

	[Fact]
	public Task ExcludedCompatibilityLabelDescriptionDoesNotRefreshAttachedAncestor() =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new BoxView();
			AutomationProperties.SetExcludedWithChildren(child, true);
			SemanticProperties.SetDescription(child, "Initial action");
			var renderer = CreateHandler<StockLabelRenderer>(child);
			var host = new ContentView { Content = new Grid { child } };
			SemanticProperties.SetDescription(host, "Actions");
			var parent = CreateHandler<CountingContentViewHandler>(host);
			var native = Assert.IsType<UILabel>(((IElementHandler)renderer).PlatformView);
			Assert.True(native.AccessibilityElementsHidden);
			Assert.True(parent.PlatformView.IsAccessibilityElement);

			int updates = parent.SemanticsUpdates;
			SemanticProperties.SetDescription(child, "Updated action");
			Assert.Equal("Updated action", native.AccessibilityLabel);
			Assert.True(native.AccessibilityElementsHidden);
			Assert.Equal(updates, parent.SemanticsUpdates);

			AutomationProperties.SetExcludedWithChildren(child, false);
			Assert.False(parent.PlatformView.IsAccessibilityElement);
			Assert.True(parent.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task CompatibilityNativeWidgetOpacityCallbackStillRefreshesAncestor() =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new BoxView();
			AutomationProperties.SetExcludedWithChildren(child, true);
			var renderer = CreateHandler<OpacityCallbackLabelRenderer>(child);
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView!;
			var host = new ContentView { Content = new Grid { child, sibling } };
			SemanticProperties.SetDescription(host, "Actions");
			var parent = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(parent.PlatformView.IsAccessibilityElement);
			renderer.OnOpacityChange = () => nativeSibling.IsAccessibilityElement = true;

			child.Opacity = 0.5;
			Assert.True(renderer.Control!.AccessibilityElementsHidden);
			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(parent.PlatformView.IsAccessibilityElement);
			Assert.True(parent.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public Task HiddenOrTransparentCompatibilityLabelDescriptionDoesNotRefreshAncestor(bool excludeWrapper, bool transparent) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new BoxView();
			SemanticProperties.SetDescription(child, "Initial action");
			var renderer = CreateHandler<StockLabelRenderer>(child);
			var native = Assert.IsType<UILabel>(((IElementHandler)renderer).PlatformView);
			UIView excludedView = excludeWrapper ? renderer : native;
			if (transparent)
				excludedView.Alpha = 0;
			else
				excludedView.Hidden = true;

			var host = new ContentView { Content = new Grid { child } };
			SemanticProperties.SetDescription(host, "Actions");
			var parent = CreateHandler<CountingContentViewHandler>(host);
			Assert.Same(renderer, native.Superview);
			Assert.True(transparent ? excludedView.Alpha == 0 : excludedView.Hidden);
			Assert.True(parent.PlatformView.IsAccessibilityElement);

			int updates = parent.SemanticsUpdates;
			SemanticProperties.SetDescription(child, "Updated action");
			Assert.Equal("Updated action", native.AccessibilityLabel);
			Assert.Equal(updates, parent.SemanticsUpdates);
			Assert.True(parent.PlatformView.IsAccessibilityElement);
		});

	class StockLabelRenderer : Microsoft.Maui.Controls.Handlers.Compatibility.ViewRenderer<BoxView, UILabel>
	{
		protected override void OnElementChanged(ElementChangedEventArgs<BoxView> e)
		{
			base.OnElementChanged(e);
			if (e.NewElement is not null && Control is null)
				SetNativeControl(new UILabel { Text = "Action", IsAccessibilityElement = true });
		}
	}

	sealed class OpacityCallbackLabelRenderer : StockLabelRenderer
	{
		public Action? OnOpacityChange { get; set; }

		protected override void UpdateNativeWidget()
		{
			if (Element is { Opacity: < 1 })
				OnOpacityChange?.Invoke();
		}
	}

	[Fact]
	public async Task UpdatingAccessibleCompatibilityTextDoesNotRemapAncestorRole()
	{
		var child = new BoxView();
		SemanticProperties.SetDescription(child, "First");
		var view = new ContentView { Content = new Grid { child } };
		SemanticProperties.SetDescription(view, "Actions");
		var renderer = await CreateHandlerAsync<MinimumOpacityRenderer>(child);
		var handler = await CreateHandlerAsync<CountingContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			var native = Assert.IsAssignableFrom<UILabel>(((IElementHandler)renderer).PlatformView);
			Assert.Same(renderer, child.Handler);
			Assert.True(native.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			var count = handler.SemanticsUpdates;
			SemanticProperties.SetDescription(child, "Second");
			Assert.Equal("Second", native.AccessibilityLabel);
			Assert.True(native.IsAccessibilityElement);
			Assert.Equal(count, handler.SemanticsUpdates);
		});
	}

	[Fact]
	public async Task AncestorRoleUsesFinalMappedExclusion()
	{
		var button = new Button { Text = "Action" };
		var view = new ContentView { Content = button };
		SemanticProperties.SetDescription(view, "Actions");
		var buttonHandler = await CreateHandlerAsync<ExposesExcludedButtonHandler>(button);
		var handler = await CreateHandlerAsync<ContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Same(buttonHandler, button.Handler);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			AutomationProperties.SetExcludedWithChildren(button, true);
			Assert.False(buttonHandler.PlatformView.AccessibilityElementsHidden);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	sealed class ExposesExcludedButtonHandler : ButtonHandler
	{
		public ExposesExcludedButtonHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IButton, IButtonHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IButton, IButtonHandler>(Mapper);
			mapper.AppendToMapping(AutomationProperties.ExcludedWithChildrenProperty.PropertyName,
				(handler, _) => handler.PlatformView.AccessibilityElementsHidden = false);
			return mapper;
		}
	}

	[Fact]
	public Task AncestorRoleUsesExclusionAfterUpdateValueOverride() =>
		InvokeOnMainThreadAsync(() =>
		{
			var button = new Button { Text = "Action" };
			var buttonHandler = CreateHandler<ExclusionOverrideButtonHandler>(button);
			var view = new ContentView { Content = button };
			SemanticProperties.SetDescription(view, "Actions");
			var handler = CreateHandler<ContentViewHandler>(view);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			AutomationProperties.SetExcludedWithChildren(button, true);

			Assert.False(buttonHandler.PlatformView.AccessibilityElementsHidden);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	sealed class ExclusionOverrideButtonHandler : ButtonHandler
	{
		public override void UpdateValue(string property)
		{
			base.UpdateValue(property);
			if (property == AutomationProperties.ExcludedWithChildrenProperty.PropertyName)
				PlatformView.AccessibilityElementsHidden = false;
		}
	}

	[Fact]
	public async Task ExplicitVisibilityRemapRefreshesAncestorFromFinalState()
	{
		var button = new Button { Text = "Action" };
		var view = new ContentView { Content = button };
		SemanticProperties.SetDescription(view, "Actions");
		var buttonHandler = await CreateHandlerAsync<VisibilityOverrideButtonHandler>(button);
		var handler = await CreateHandlerAsync<ContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Same(buttonHandler, button.Handler);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			buttonHandler.HideWhenMapped = true;
			buttonHandler.UpdateValue(nameof(IView.Visibility));
			Assert.True(buttonHandler.PlatformView.Hidden);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	sealed class VisibilityOverrideButtonHandler : ButtonHandler
	{
		public bool HideWhenMapped { get; set; }

		public VisibilityOverrideButtonHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IButton, IButtonHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IButton, IButtonHandler>(Mapper);
			mapper.AppendToMapping(nameof(IView.Visibility),
				(handler, _) => handler.PlatformView.Hidden = ((VisibilityOverrideButtonHandler)handler).HideWhenMapped);
			return mapper;
		}
	}

	[Fact]
	public async Task AncestorRoleUsesFinalMappedAutomationInclusion()
	{
		var button = new Button { Text = "Action" };
		AutomationProperties.SetIsInAccessibleTree(button, false);
		var view = new ContentView { Content = button };
		SemanticProperties.SetDescription(view, "Actions");
		var buttonHandler = await CreateHandlerAsync<ExcludedButtonHandler>(button);
		var handler = await CreateHandlerAsync<ContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Same(buttonHandler, button.Handler);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			AutomationProperties.SetIsInAccessibleTree(button, true);
			Assert.False(buttonHandler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	[Fact]
	public Task ContentRoleCanReapplyAutomationFromSemanticsAppend() =>
		InvokeOnMainThreadAsync(() =>
		{
			var view = new ContentView { Content = new Button { Text = "Action" } };
			SemanticProperties.SetDescription(view, "Actions");
			AutomationProperties.SetIsInAccessibleTree(view, true);
			var handler = CreateHandler<ReapplyingContentRoleHandler>(view);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.Equal("Actions", handler.PlatformView.AccessibilityLabel);

			int updates = handler.SemanticsUpdates;
			AutomationProperties.SetIsInAccessibleTree(view, false);
			Assert.Equal(updates + 1, handler.SemanticsUpdates);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task ContentRoleUsesNewerAutomationValueFromSemanticsAppend() =>
		InvokeOnMainThreadAsync(() =>
		{
			var view = new ContentView { Content = new Button { Text = "Action" } };
			SemanticProperties.SetDescription(view, "Actions");
			AutomationProperties.SetIsInAccessibleTree(view, true);
			var handler = CreateHandler<ReapplyingContentRoleHandler>(view);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			handler.ExcludeOnNextSemantics = true;
			handler.UpdateValue(AutomationProperties.IsInAccessibleTreeProperty.PropertyName);
			Assert.False(AutomationProperties.GetIsInAccessibleTree(view));
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			SemanticProperties.SetHint(view, "Choose an action");
			Assert.False(handler.PlatformView.IsAccessibilityElement);
		});

	sealed class ReapplyingContentRoleHandler() : ContentViewHandler(CreateMapper())
	{
		int _depth;
		public int SemanticsUpdates { get; private set; }
		public bool ExcludeOnNextSemantics { get; set; }

		static PropertyMapper<IContentView, IContentViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), static (handler, view) =>
			{
				var reapplying = (ReapplyingContentRoleHandler)handler;
				reapplying.SemanticsUpdates++;
				// Fail the test instead of letting unbounded recursion terminate the test process.
				Assert.InRange(++reapplying._depth, 1, 2);
				try
				{
					if (reapplying.ExcludeOnNextSemantics)
					{
						reapplying.ExcludeOnNextSemantics = false;
						AutomationProperties.SetIsInAccessibleTree((BindableObject)view, false);
					}
					else
						handler.UpdateValue(AutomationProperties.IsInAccessibleTreeProperty.PropertyName);
				}
				finally
				{
					reapplying._depth--;
				}
			});
			return mapper;
		}
	}

	[Fact]
	public Task ContentRoleCanRemapContentFromSemanticsAppend() =>
		InvokeOnMainThreadAsync(() =>
		{
			var view = new ContentView { Content = new Button { Text = "Action" } };
			SemanticProperties.SetDescription(view, "Actions");
			var handler = CreateHandler<RemappingContentFromSemanticsHandler>(view);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			int remaps = handler.ContentRemaps;
			handler.UpdateValue(nameof(IView.Semantics));
			Assert.InRange(handler.ContentRemaps - remaps, 1, 2);

			view.Content = new BoxView();
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	sealed class RemappingContentFromSemanticsHandler() : ContentViewHandler(CreateMapper())
	{
		int _depth;
		public int ContentRemaps { get; private set; }

		static PropertyMapper<IContentView, IContentViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), static (handler, _) =>
			{
				var remapping = (RemappingContentFromSemanticsHandler)handler;
				Assert.InRange(++remapping._depth, 1, 2);
				try
				{
					handler.UpdateValue(nameof(IContentView.Content));
					remapping.ContentRemaps++;
				}
				finally
				{
					remapping._depth--;
				}
			});
			return mapper;
		}
	}

	[Fact]
	public async Task ContentRoleDoesNotRefreshAncestorDuringAutomationAppend()
	{
		var child = new ContentView { Content = new BoxView() };
		SemanticProperties.SetDescription(child, "Child");
		AutomationProperties.SetIsInAccessibleTree(child, false);
		var view = new ContentView { Content = child };
		SemanticProperties.SetDescription(view, "Actions");
		var childHandler = await CreateHandlerAsync<AutomationExcludingContentViewHandler>(child);
		var handler = await CreateHandlerAsync<CountingContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Same(childHandler, child.Handler);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int count = handler.SemanticsUpdates;
			childHandler.BeforeExclusion = () => Assert.Equal(count, handler.SemanticsUpdates);
			AutomationProperties.SetIsInAccessibleTree(child, true);
			Assert.False(childHandler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			childHandler.BeforeExclusion = () => Assert.Fail("Content changes should not rerun the automation mapper.");
			var button = new Button { Text = "Action" };
			child.Content = button;
			Assert.False(childHandler.PlatformView.IsAccessibilityElement);
			Assert.True(childHandler.PlatformView.ShouldGroupAccessibilityChildren);
			Assert.True(Assert.IsAssignableFrom<UIView>(button.Handler!.PlatformView).IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);

			child.ClearValue(SemanticProperties.DescriptionProperty);
			Assert.False(childHandler.PlatformView.IsAccessibilityElement);
			Assert.Null(childHandler.PlatformView.AccessibilityLabel);
			child.ClearValue(AutomationProperties.IsInAccessibleTreeProperty);
			SemanticProperties.SetDescription(child, "Child again");
			child.Content = new BoxView();
			Assert.True(childHandler.PlatformView.IsAccessibilityElement);
		});
	}

	sealed class AutomationExcludingContentViewHandler : ContentViewHandler
	{
		public Action? BeforeExclusion { get; set; }

		public AutomationExcludingContentViewHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IContentView, IContentViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(Mapper);
			mapper.AppendToMapping(AutomationProperties.IsInAccessibleTreeProperty.PropertyName, (handler, content) =>
			{
				if (content is BindableObject bindable && AutomationProperties.GetIsInAccessibleTree(bindable) == true)
				{
					((AutomationExcludingContentViewHandler)handler).BeforeExclusion?.Invoke();
					handler.PlatformView.IsAccessibilityElement = false;
				}
			});
			return mapper;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ContentRolePreservesReplacementAutomationMapping(bool setRoleBeforeAttachment) =>
		InvokeOnMainThreadAsync(() =>
		{
			var view = new ContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(view, "Actions");
			if (setRoleBeforeAttachment)
				AutomationProperties.SetIsInAccessibleTree(view, true);
			var handler = CreateHandler<AutomationReplacingContentViewHandler>(view);

			if (!setRoleBeforeAttachment)
				AutomationProperties.SetIsInAccessibleTree(view, true);
			Assert.False(handler.PlatformView.IsAccessibilityElement);

			var button = new Button { Text = "Action" };
			view.Content = button;

			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			Assert.True(Assert.IsAssignableFrom<UIView>(button.Handler!.PlatformView).IsAccessibilityElement);

			view.Content = new BoxView();
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task ContentRolePreservesAutomationAppendWithUnsetAttachedRole() =>
		InvokeOnMainThreadAsync(() =>
		{
			var view = new ContentView { AutomationId = "Excluded", Content = new BoxView() };
			SemanticProperties.SetDescription(view, "Actions");
			var handler = CreateHandler<AutomationAppendingContentViewHandler>(view);

			Assert.Null(AutomationProperties.GetIsInAccessibleTree(view));
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			var button = new Button { Text = "Action" };
			view.Content = button;
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			Assert.True(Assert.IsAssignableFrom<UIView>(button.Handler!.PlatformView).IsAccessibilityElement);
			handler.UpdateValue(AutomationProperties.IsInAccessibleTreeProperty.PropertyName);
			view.Content = new BoxView();
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData("Included", true)]
	[InlineData("Observed", false)]
	public Task ContentRoleRechecksAutomationAppendWhenFallbackChanges(string automationId, bool included) =>
		InvokeOnMainThreadAsync(() =>
		{
			var view = new ContentView { AutomationId = automationId, Content = new BoxView() };
			SemanticProperties.SetDescription(view, "Actions");
			var handler = CreateHandler<AutomationAppendingContentViewHandler>(view);

			Assert.Null(AutomationProperties.GetIsInAccessibleTree(view));
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int semanticsUpdates = handler.SemanticsUpdates;
			view.Content = new Button { Text = "Action" };
			Assert.Equal(included, handler.PlatformView.IsAccessibilityElement);
			Assert.Equal(!included, handler.PlatformView.ShouldGroupAccessibilityChildren);
			Assert.Equal(semanticsUpdates + 1, handler.SemanticsUpdates);
		});

	[Theory]
	[InlineData("Included", true)]
	[InlineData("Observed", false)]
	public Task ClearingContentSemanticsRechecksMatchingAutomationAppend(string automationId, bool included) =>
		InvokeOnMainThreadAsync(() =>
		{
			var view = new ContentView { AutomationId = automationId, Content = new BoxView() };
			SemanticProperties.SetDescription(view, "Actions");
			var native = CreateHandler<AutomationAppendingContentViewHandler>(view).PlatformView;
			Assert.Null(AutomationProperties.GetIsInAccessibleTree(view));
			Assert.True(native.IsAccessibilityElement);

			SemanticProperties.SetDescription(view, null);

			Assert.Equal(included, native.IsAccessibilityElement);
			Assert.False(native.ShouldGroupAccessibilityChildren);
			Assert.Null(native.AccessibilityLabel);
		});

	[Fact]
	public Task ContentRoleDoesNotReuseAnotherViewsAutomationOverride() =>
		InvokeOnMainThreadAsync(() =>
		{
			var first = new ContentView { AutomationId = "Excluded", Content = new BoxView() };
			SemanticProperties.SetDescription(first, "Excluded summary");
			var handler = CreateHandler<AutomationAppendingContentViewHandler>(first);
			var native = handler.PlatformView;
			Assert.False(native.IsAccessibilityElement);

			first.Content = new Button { Text = "First action" };
			var second = new ContentView { Content = new Button { Text = "Second action" } };
			SemanticProperties.SetDescription(second, "Second summary");
			handler.SetVirtualView(second);
			Assert.Same(native, handler.PlatformView);
			Assert.True(native.ShouldGroupAccessibilityChildren);

			second.Content = new BoxView();
			Assert.True(native.IsAccessibilityElement);
			Assert.False(native.ShouldGroupAccessibilityChildren);

			SemanticProperties.SetDescription(second, null);
			Assert.False(native.IsAccessibilityElement);
			AutomationProperties.SetIsInAccessibleTree(second, true);
			Assert.True(native.IsAccessibilityElement);
			second.ClearValue(AutomationProperties.IsInAccessibleTreeProperty);
			Assert.False(native.IsAccessibilityElement);
		});

	[Fact]
	public Task ReplayedAutomationMappingDoesNotClearReplacementHeading() =>
		InvokeOnMainThreadAsync(() =>
		{
			var first = new ContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(first, "First");
			var second = new ContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(second, "Second");
			SemanticProperties.SetHeadingLevel(second, SemanticHeadingLevel.Level1);
			bool reassign = false;
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
			mapper.AppendToMapping(AutomationProperties.IsInAccessibleTreeProperty.PropertyName, (handler, view) =>
			{
				if (reassign && ReferenceEquals(view, first))
				{
					reassign = false;
					handler.SetVirtualView(second);
				}
			});
			var handler = new ContentViewHandler(mapper);
			InitializeViewHandler(first, handler, MauiContext);
			var native = handler.PlatformView;
			Assert.True(native.IsAccessibilityElement);
			Assert.False((native.AccessibilityTraits & UIAccessibilityTrait.Header) != 0);

			reassign = true;
			first.Content = new Button { Text = "Action" };

			Assert.Same(second, ((IViewHandler)handler).VirtualView);
			Assert.Same(native, handler.PlatformView);
			Assert.True((native.AccessibilityTraits & UIAccessibilityTrait.Header) != 0);
		});

	sealed class AutomationReplacingContentViewHandler : ContentViewHandler
	{
		public AutomationReplacingContentViewHandler()
			: base(new PropertyMapper<IContentView, IContentViewHandler>(Mapper)
			{
				[AutomationProperties.IsInAccessibleTreeProperty.PropertyName] =
					static (handler, _) => handler.PlatformView.IsAccessibilityElement = false
			})
		{
		}
	}

	sealed class AutomationAppendingContentViewHandler : ContentViewHandler
	{
		public int SemanticsUpdates { get; private set; }

		public AutomationAppendingContentViewHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IContentView, IContentViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(Mapper);
			mapper.AppendToMapping(AutomationProperties.IsInAccessibleTreeProperty.PropertyName,
				static (handler, view) =>
				{
					if (view.AutomationId == "Excluded")
						handler.PlatformView.IsAccessibilityElement = false;
					else if (view.AutomationId == "Included")
						handler.PlatformView.IsAccessibilityElement = true;
				});
			mapper.AppendToMapping(nameof(IView.Semantics), static (handler, _) =>
				((AutomationAppendingContentViewHandler)handler).SemanticsUpdates++);
			return mapper;
		}
	}

	[Fact]
	public async Task ExcludingAnAccessibleButtonFromItsSemanticsMapperRefreshesAncestorRole()
	{
		var button = new Button { Text = "Action" };
		SemanticProperties.SetDescription(button, "First");
		var view = new ContentView { Content = button };
		SemanticProperties.SetDescription(view, "Actions");
		var buttonHandler = await CreateHandlerAsync<ExcludedButtonHandler>(button);
		var handler = await CreateHandlerAsync<ContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Same(buttonHandler, button.Handler);
			Assert.True(buttonHandler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			SemanticProperties.SetDescription(button, "Exclude from semantics");
			Assert.False(buttonHandler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
		});
	}

	[Fact]
	public Task StockLayoutLosingItsLastHintRestoresAncestorLeafRole() =>
		InvokeOnMainThreadAsync(() =>
		{
			var grid = new Grid();
			SemanticProperties.SetHint(grid, "Child");
			var host = new ContentView { Content = grid };
			SemanticProperties.SetDescription(host, "Parent");
			var handler = CreateHandler<ContentViewHandler>(host);
			var gridHandler = Assert.IsType<LayoutHandler>(grid.Handler);
			Assert.True(gridHandler.UsesOnlyFrameworkMappings);
			Assert.True(gridHandler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			grid.ClearValue(SemanticProperties.HintProperty);

			Assert.False(gridHandler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	sealed class ExcludedButtonHandler : ButtonHandler
	{
		public ExcludedButtonHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IButton, IButtonHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IButton, IButtonHandler>(Mapper);
			mapper.AppendToMapping(AutomationProperties.IsInAccessibleTreeProperty.PropertyName,
				(handler, button) =>
				{
					if (button is BindableObject bindable && AutomationProperties.GetIsInAccessibleTree(bindable) == true)
						handler.PlatformView.IsAccessibilityElement = false;
				});
			mapper.AppendToMapping(nameof(IView.Semantics), (handler, button) =>
			{
				if (button.Semantics?.Description == "Exclude from semantics")
					handler.PlatformView.IsAccessibilityElement = false;
			});
			return mapper;
		}
	}

	[Fact]
	public Task ButtonSemanticsMappingCanExcludeAndRestoreItsAncestor() =>
		InvokeOnMainThreadAsync(() =>
		{
			var button = new Button { Text = "Action" };
			var buttonHandler = CreateHandler<AncestorExcludingButtonHandler>(button);
			var grid = new Grid { button };
			var view = new ContentView { Content = grid };
			SemanticProperties.SetDescription(view, "Actions");
			var handler = CreateHandler<ContentViewHandler>(view);
			var nativeGrid = Assert.IsAssignableFrom<UIView>(grid.Handler?.PlatformView);
			Assert.Same(buttonHandler, button.Handler);
			Assert.True(buttonHandler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			SemanticProperties.SetDescription(button, "Exclude parent");
			Assert.True(nativeGrid.AccessibilityElementsHidden);
			Assert.True(buttonHandler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);

			SemanticProperties.SetDescription(button, "Include parent");
			Assert.False(nativeGrid.AccessibilityElementsHidden);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	sealed class AncestorExcludingButtonHandler : ButtonHandler
	{
		public AncestorExcludingButtonHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IButton, IButtonHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IButton, IButtonHandler>(Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), static (_, button) =>
			{
				if (button is Button { Parent: Grid { Handler.PlatformView: UIView nativeGrid } })
					nativeGrid.AccessibilityElementsHidden = button.Semantics?.Description == "Exclude parent";
			});
			return mapper;
		}
	}

	[Fact]
	public async Task ContentRoleRechecksDescendantVisibilityChangedByItsMapper()
	{
		var button = new Button { Text = "Action", IsVisible = false };
		var view = new ContentView { Content = button };
		SemanticProperties.SetDescription(view, "Actions");
		var handler = await CreateHandlerAsync<HidesChildContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.False(button.IsVisible);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			button.IsVisible = true;
			Assert.False(button.IsVisible);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	sealed class HidesChildContentViewHandler : ContentViewHandler
	{
		public HidesChildContentViewHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IContentView, IContentViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), (_, view) =>
			{
				if (view.PresentedContent is Button button)
					button.IsVisible = false;
			});
			return mapper;
		}
	}

	[Fact]
	public async Task AncestorRoleUsesFinalMappedOpacity()
	{
		var button = new Button { Text = "Action" };
		var view = new ContentView { Content = button };
		SemanticProperties.SetDescription(view, "Actions");
		var buttonHandler = await CreateHandlerAsync<MinimumOpacityButtonHandler>(button);
		var handler = await CreateHandlerAsync<CountingContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Same(buttonHandler, button.Handler);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			button.Opacity = 0;
			Assert.True(buttonHandler.PlatformView.Alpha > 0);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			button.Opacity = 0.15;
			Assert.True(buttonHandler.PlatformView.Alpha > 0);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			button.Opacity = 0.5;
			Assert.False(handler.PlatformView.IsAccessibilityElement);
		});
	}

	sealed class MinimumOpacityButtonHandler : ButtonHandler
	{
		public MinimumOpacityButtonHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IButton, IButtonHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IButton, IButtonHandler>(Mapper);
			mapper.AppendToMapping(nameof(IView.Opacity), (handler, view) =>
			{
				if (handler.PlatformView.Alpha == 0)
					handler.PlatformView.Alpha = 0.1f;
				handler.PlatformView.AccessibilityElementsHidden = view.Opacity is > 0 and < 0.2;
			});
			return mapper;
		}
	}

	[Fact]
	public async Task DirectOpacityMappingRefreshesAncestorRole()
	{
		var button = new Button { Text = "Action" };
		var view = new ContentView { Content = button };
		SemanticProperties.SetDescription(view, "Actions");
		var buttonHandler = await CreateHandlerAsync<DirectOpacityButtonHandler>(button);
		var handler = await CreateHandlerAsync<ContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Same(buttonHandler, button.Handler);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			button.Opacity = 0;
			Assert.False(buttonHandler.PlatformView.Alpha > 0);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			button.Opacity = 1;
			Assert.False(handler.PlatformView.IsAccessibilityElement);
		});
	}

	sealed class DirectOpacityButtonHandler : ButtonHandler
	{
		public override void UpdateValue(string property)
		{
			if (property == nameof(IView.Opacity) && VirtualView is { } view)
				ViewHandler.MapOpacity(this, view);
			else
				base.UpdateValue(property);
		}
	}

	[Fact]
	public Task AncestorRoleUsesFinalOpacityUpdateValueOverride() =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Inner");
			var childHandler = CreateHandler<HideAfterOpacityContentViewHandler>(child);
			var parent = new ContentView { Content = child };
			SemanticProperties.SetDescription(parent, "Outer");
			var nativeParent = CreateHandler<ContentViewHandler>(parent).PlatformView;
			Assert.True(childHandler.PlatformView.IsAccessibilityElement);
			Assert.False(nativeParent.IsAccessibilityElement);

			child.Opacity = 0.5;
			Assert.True(childHandler.PlatformView.AccessibilityElementsHidden);
			Assert.True(nativeParent.IsAccessibilityElement);

			child.Opacity = 1;
			Assert.False(childHandler.PlatformView.AccessibilityElementsHidden);
			Assert.False(nativeParent.IsAccessibilityElement);
		});

	sealed class HideAfterOpacityContentViewHandler : ContentViewHandler
	{
		public override void UpdateValue(string property)
		{
			base.UpdateValue(property);
			if (property == nameof(IView.Opacity))
				PlatformView.AccessibilityElementsHidden = VirtualView.Opacity < 0.75;
		}
	}

	[Fact]
	public Task AncestorRoleUsesFinalVisibilityUpdateValueOverride() =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView;
			var child = new BoxView();
			var childHandler = CreateHandler<SiblingVisibilityHandler>(child);
			var host = new ContentView { Content = new Grid { sibling, child } };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(nativeHost.IsAccessibilityElement);
			childHandler.OnVisibilityUpdate = () => nativeSibling.IsAccessibilityElement = true;

			child.IsVisible = false;

			Assert.True(childHandler.PlatformView.Hidden);
			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	sealed class SiblingVisibilityHandler() : ViewHandler<IView, UIView>(ViewMapper)
	{
		public Action? OnVisibilityUpdate { get; set; }

		protected override UIView CreatePlatformView() => new UIView();

		public override void UpdateValue(string property)
		{
			base.UpdateValue(property);
			if (property == nameof(IView.Visibility))
				OnVisibilityUpdate?.Invoke();
		}
	}

	[Fact]
	public async Task DirectAutomationRoleMappingRefreshesAncestorRole()
	{
		var button = new Button { Text = "Action" };
		var view = new ContentView { Content = button };
		SemanticProperties.SetDescription(view, "Actions");
		var child = await CreateHandlerAsync<DirectAutomationRoleButtonHandler>(button);
		var parent = await CreateHandlerAsync<ContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Same(child, button.Handler);
			Assert.True(parent.PlatformView.ShouldGroupAccessibilityChildren);
			AutomationProperties.SetIsInAccessibleTree(button, false);
			Assert.False(child.PlatformView.IsAccessibilityElement);
			Assert.True(parent.PlatformView.IsAccessibilityElement);
			Assert.False(parent.PlatformView.ShouldGroupAccessibilityChildren);

			AutomationProperties.SetIsInAccessibleTree(button, true);
			Assert.True(child.PlatformView.IsAccessibilityElement);
			Assert.False(parent.PlatformView.IsAccessibilityElement);
			Assert.True(parent.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	sealed class DirectAutomationRoleButtonHandler : ButtonHandler
	{
		public override void UpdateValue(string property)
		{
			if (property == AutomationProperties.IsInAccessibleTreeProperty.PropertyName && VirtualView is Element element)
				Element.MapAutomationPropertiesIsInAccessibleTree(this, element);
			else
				base.UpdateValue(property);
		}
	}

	[Fact]
	public Task AncestorRoleUsesFinalAutomationUpdateValueOverride() =>
		InvokeOnMainThreadAsync(() =>
		{
			var button = new Button { Text = "Action" };
			AutomationProperties.SetIsInAccessibleTree(button, false);
			var child = CreateHandler<ExcludeAfterAutomationButtonHandler>(button);
			var host = new ContentView { Content = button };
			SemanticProperties.SetDescription(host, "Actions");
			var native = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(native.IsAccessibilityElement);

			AutomationProperties.SetIsInAccessibleTree(button, true);

			Assert.False(child.PlatformView.IsAccessibilityElement);
			Assert.True(native.IsAccessibilityElement);
			Assert.False(native.ShouldGroupAccessibilityChildren);
		});

	sealed class ExcludeAfterAutomationButtonHandler : ButtonHandler
	{
		public override void UpdateValue(string property)
		{
			base.UpdateValue(property);
			if (property == AutomationProperties.IsInAccessibleTreeProperty.PropertyName)
				PlatformView.IsAccessibilityElement = false;
		}
	}

	[Theory]
	[InlineData(DecorationWrapper.None, false)]
	[InlineData(DecorationWrapper.None, true)]
	[InlineData(DecorationWrapper.Border, false)]
	[InlineData(DecorationWrapper.Grid, false)]
	[InlineData(DecorationWrapper.Grid, true)]
	[InlineData(DecorationWrapper.GridWithBorderWithGrid, false)]
	public Task LayoutReplacementOfDecorativeViewsDoesNotProbeExistingChildren(DecorationWrapper wrapper, bool clipped) =>
		InvokeOnMainThreadAsync(() =>
		{
			BoxView CreateDecoration() => new()
			{
				Clip = clipped ? new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) } : null,
			};

			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var layout = new VerticalStackLayout { sentinel };
			for (int i = 0; i < 32; i++)
				layout.Add(WrapDecoration(CreateDecoration(), wrapper));
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			nativeSentinel.HiddenReads = 0;
			for (int i = 1; i < layout.Count; i++)
				layout[i] = WrapDecoration(CreateDecoration(), wrapper);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			if (clipped)
			{
				var nativeRoot = Assert.IsType<WrapperView>(((IViewHandler)layout[1].Handler!).ContainerView);
				Assert.Same(layout.Handler!.PlatformView, nativeRoot.Superview);
			}

			View action = clipped ? CreateDecoration() : new Button { Text = "Action" };
			if (clipped)
				SemanticProperties.SetDescription(action, "Accessible swatch");
			layout[1] = WrapDecoration(action, wrapper);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			layout[1] = WrapDecoration(CreateDecoration(), wrapper);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task LayoutReplacementOfHiddenLabelsDoesNotProbeExistingChildren(bool clipped) =>
		InvokeOnMainThreadAsync(() =>
		{
			Label CreateHiddenLabel() => new()
			{
				Text = "Hidden",
				IsVisible = false,
				Clip = clipped ? new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) } : null,
			};

			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var layout = new VerticalStackLayout { sentinel };
			for (int i = 0; i < 32; i++)
				layout.Add(CreateHiddenLabel());
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			nativeSentinel.HiddenReads = 0;
			int updates = handler.SemanticsUpdates;
			for (int i = 1; i < layout.Count; i++)
				layout[i] = CreateHiddenLabel();

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var labelHandler = Assert.IsType<LabelHandler>(layout[1].Handler);
			var label = Assert.IsType<MauiLabel>(labelHandler.PlatformView);
			if (clipped)
				Assert.True(Assert.IsType<WrapperView>(labelHandler.ContainerView).Hidden);
			else
				Assert.True(label.Hidden);

			var lifecycle = (IUIViewLifeCycleEvents)label;
			EventHandler listener = static (_, _) => { };
			lifecycle.MovedToWindow += listener;
			try
			{
				nativeSentinel.HiddenReads = 0;
				layout[1] = CreateHiddenLabel();
				Assert.True(nativeSentinel.HiddenReads > 0);
			}
			finally
			{
				lifecycle.MovedToWindow -= listener;
			}

			var visible = new Label { Text = "Visible replacement" };
			SemanticProperties.SetDescription(visible, "Visible replacement");
			layout[1] = visible;
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task LayoutReplacementOfVisibleExcludedLabelsDoesNotProbeSiblings() =>
		InvokeOnMainThreadAsync(() =>
		{
			static Label CreateExcludedLabel()
			{
				var label = new Label { Text = "Excluded" };
				AutomationProperties.SetIsInAccessibleTree(label, false);
				return label;
			}

			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var layout = new VerticalStackLayout { sentinel };
			for (int i = 0; i < 32; i++)
				layout.Add(CreateExcludedLabel());
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			var nativeLabel = Assert.IsType<MauiLabel>(layout[1].Handler!.PlatformView);
			Assert.True(Microsoft.Maui.Platform.SemanticExtensions.IsAccessibleBranch(nativeLabel));
			Assert.False(nativeLabel.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			nativeSentinel.HiddenReads = 0;
			int updates = handler.SemanticsUpdates;
			for (int i = 1; i < layout.Count; i++)
				layout[i] = CreateExcludedLabel();

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var visible = new Label { Text = "Accessible replacement" };
			SemanticProperties.SetDescription(visible, "Accessible replacement");
			layout[1] = visible;
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public Task LayoutReplacementOfExcludedHostsWithVisibleControlsDoesNotRescanAncestor(bool useContentView, bool useEntry)
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(static handlers =>
			handlers.AddHandler<ContentView, CountingContentViewHandler>()));

		View CreateItem(bool excluded)
		{
			View control = useEntry ? new Entry { Text = "Action" } : new Button { Text = "Action" };
			View item = useContentView ? new Border { Content = control } : new Grid { control };
			AutomationProperties.SetExcludedWithChildren(item, excluded);
			return item;
		}

		var layout = new VerticalStackLayout();
		for (int i = 0; i < 16; i++)
			layout.Add(CreateItem(excluded: true));
		var host = new ContentView { Content = layout };
		SemanticProperties.SetDescription(host, "Items");

		return CreateHandlerAndAddToWindow<CountingContentViewHandler>(host, handler =>
		{
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView;
			layout.Insert(0, sentinel);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int updates = handler.SemanticsUpdates;
			nativeSentinel.HiddenReads = 0;

			for (int i = 1; i < layout.Count; i++)
				layout[i] = CreateItem(excluded: true);

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var excludedNative = Assert.IsAssignableFrom<UIView>(layout[1].Handler!.PlatformView);
			excludedNative.IsAccessibilityElement = true;
			layout[1] = CreateItem(excluded: true);
			Assert.True(handler.SemanticsUpdates > updates);

			layout[1] = CreateItem(excluded: false);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

#pragma warning disable CS0618 // Frame and its renderer are obsolete but supported for compatibility.
	[Fact]
	public Task LayoutReplacementOfHiddenFramesDoesNotRescanAncestorUnlessWindowCallbacksRun()
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(static handlers =>
			handlers.AddHandler<ContentView, CountingContentViewHandler>()));

		static Frame CreateHiddenFrame() => new() { IsVisible = false, Content = new BoxView() };
		var layout = new VerticalStackLayout();
		for (int i = 0; i < 16; i++)
			layout.Add(CreateHiddenFrame());
		var host = new ContentView { Content = layout };
		SemanticProperties.SetDescription(host, "Actions");

		return CreateHandlerAndAddToWindow<CountingContentViewHandler>(host, handler =>
		{
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView;
			layout.Insert(0, sentinel);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int updates = handler.SemanticsUpdates;
			nativeSentinel.HiddenReads = 0;

			for (int i = 1; i < layout.Count; i++)
				layout[i] = CreateHiddenFrame();

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);

			using var customChild = new AccessibilityWindowCallbackView
			{
				Hidden = true,
				OnDetach = () => nativeSentinel.IsAccessibilityElement = true,
			};
			Assert.IsAssignableFrom<UIView>(layout[1].Handler!.PlatformView).AddSubview(customChild);
			Assert.NotNull(customChild.Window);
			layout[1] = CreateHiddenFrame();
			Assert.True(handler.SemanticsUpdates > updates);
			Assert.False(handler.PlatformView.IsAccessibilityElement);

			updates = handler.SemanticsUpdates;
			var incoming = CreateHiddenFrame();
			var incomingNative = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(incoming).NativeFrameView;
			var lifecycle = Assert.IsAssignableFrom<IUIViewLifeCycleEvents>(incomingNative);
			EventHandler onAttach = (_, _) =>
			{
				if (incomingNative.Window is not null)
					nativeSentinel.IsAccessibilityElement = false;
			};
			lifecycle.MovedToWindow += onAttach;
			try
			{
				layout[1] = incoming;
				Assert.True(handler.SemanticsUpdates > updates);
				Assert.True(handler.PlatformView.IsAccessibilityElement);
			}
			finally
			{
				lifecycle.MovedToWindow -= onAttach;
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task HiddenFrameSemanticsDoNotRescanAncestor(bool buttonContent)
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(static handlers =>
			handlers.AddHandler<ContentView, CountingContentViewHandler>()));

		var layout = new VerticalStackLayout();
		for (int i = 0; i < 16; i++)
		{
			layout.Add(new Frame
			{
				IsVisible = false,
				Content = buttonContent ? new Button { Text = "Hidden" } : new Grid { new Label { Text = "Hidden" } },
			});
		}
		var host = new ContentView { Content = layout };
		SemanticProperties.SetDescription(host, "Actions");

		return CreateHandlerAndAddToWindow<CountingContentViewHandler>(host, handler =>
		{
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			layout.Insert(0, sentinel);
			int updates = handler.SemanticsUpdates;
			nativeSentinel.HiddenReads = 0;

			for (int i = 1; i < layout.Count; i++)
				SemanticProperties.SetDescription(layout[i], $"Hidden {i}");

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
		});
	}
#pragma warning restore CS0618

	[Theory]
	[InlineData("Entry", false)]
	[InlineData("Entry", true)]
	[InlineData("Editor", false)]
	[InlineData("Editor", true)]
	[InlineData("Picker", false)]
	[InlineData("Picker", true)]
	[InlineData("DatePicker", false)]
	[InlineData("DatePicker", true)]
	[InlineData("TimePicker", false)]
	[InlineData("TimePicker", true)]
	[InlineData("ActivityIndicator", false)]
	[InlineData("ActivityIndicator", true)]
	[InlineData("SearchBar", false)]
	[InlineData("SearchBar", true)]
	[InlineData("RadioButton", false)]
	[InlineData("RadioButton", true)]
	[InlineData("ScrollView", false)]
	[InlineData("ScrollView", true)]
	[InlineData("RefreshView", false)]
	[InlineData("RefreshView", true)]
	public Task LayoutReplacementOfHiddenControlsDoesNotRescanAncestor(string control, bool clipped)
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(static handlers =>
			handlers.AddHandler<ContentView, CountingContentViewHandler>()));

		View CreateHiddenControl()
		{
			View view = control switch
			{
				"Editor" => new Editor { Placeholder = "Hidden" },
				"Picker" => new Picker(),
				"DatePicker" => new DatePicker(),
				"TimePicker" => new TimePicker(),
				"ActivityIndicator" => new ActivityIndicator { IsRunning = true },
				"SearchBar" => new SearchBar(),
				"RadioButton" => new RadioButton { Content = "Hidden" },
				"ScrollView" => new ScrollView { Content = new BoxView() },
				"RefreshView" => new RefreshView { Content = new BoxView() },
				_ => new Entry(),
			};
			view.IsVisible = false;
			if (clipped)
				view.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) };
			return view;
		}
		var layout = new VerticalStackLayout();
		for (int i = 0; i < 16; i++)
			layout.Add(CreateHiddenControl());
		var host = new ContentView { Content = layout };
		SemanticProperties.SetDescription(host, "Fields");

		return CreateHandlerAndAddToWindow<CountingContentViewHandler>(host, handler =>
		{
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView;
			layout.Insert(0, sentinel);
			handler.PlatformView.LayoutIfNeeded();
			var firstControl = Assert.IsAssignableFrom<UIView>(layout[1].Handler!.PlatformView);
			Assert.NotNull(firstControl.Window);
			if (clipped && (control is "ScrollView" or "RefreshView"))
				Assert.Same(Assert.IsType<WrapperView>(((IViewHandler)layout[1].Handler!).ContainerView), firstControl.Superview);
			using var plainChild = new UIView { Hidden = true };
			if (control == "RadioButton")
				Assert.IsType<SemanticSwitchContentView>(firstControl);
			else
				firstControl.AddSubview(plainChild);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int updates = handler.SemanticsUpdates;
			nativeSentinel.HiddenReads = 0;

			for (int i = 1; i < layout.Count; i++)
				layout[i] = CreateHiddenControl();

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);

			EventHandler listener = static (_, _) => { };
#if MACCATALYST
			if (control is not ("DatePicker" or "TimePicker")) // Catalyst uses UIDatePicker without the MAUI lifecycle event.
#endif
			{
				var currentControl = Assert.IsAssignableFrom<UIView>(layout[1].Handler!.PlatformView);
				var lifecycle = Assert.IsAssignableFrom<IUIViewLifeCycleEvents>(
					control == "RadioButton" ? Assert.Single(currentControl.Subviews) : currentControl);
				lifecycle.MovedToWindow += listener;
				try
				{
					layout[1] = CreateHiddenControl();
					Assert.True(handler.SemanticsUpdates > updates);
				}
				finally
				{
					lifecycle.MovedToWindow -= listener;
				}
			}

			if (control == "Editor")
			{
				updates = handler.SemanticsUpdates;
				var currentEditor = Assert.IsType<MauiTextView>(layout[1].Handler!.PlatformView);
				var placeholder = (IUIViewLifeCycleEvents)Assert.Single(currentEditor.Subviews, child => child is MauiLabel);
				placeholder.MovedToWindow += listener;
				try
				{
					layout[1] = CreateHiddenControl();
					Assert.True(handler.SemanticsUpdates > updates);
				}
				finally
				{
					placeholder.MovedToWindow -= listener;
				}
			}

			updates = handler.SemanticsUpdates;
			using var customChild = new AccessibilityWindowCallbackView
			{
				Hidden = true,
				OnDetach = () => nativeSentinel.IsAccessibilityElement = true,
			};
			Assert.IsAssignableFrom<UIView>(layout[1].Handler!.PlatformView).AddSubview(customChild);
			Assert.NotNull(customChild.Window);
			layout[1] = CreateHiddenControl();
			Assert.True(handler.SemanticsUpdates > updates);
			Assert.True(nativeSentinel.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task LayoutReplacementOfHiddenWrappedControlsDoesNotRescanAncestor(bool useSwitch) =>
		InvokeOnMainThreadAsync(() =>
		{
			View CreateHiddenControl() => useSwitch ? new Switch { IsVisible = false } : new Button { IsVisible = false, Text = "Hidden" };

			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var layout = new VerticalStackLayout { sentinel };
			for (int i = 0; i < 16; i++)
				layout.Add(CreateHiddenControl());

			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Actions");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			nativeSentinel.HiddenReads = 0;
			int updates = handler.SemanticsUpdates;
			for (int i = 1; i < layout.Count; i++)
			{
				var childHandler = Assert.IsAssignableFrom<IViewHandler>(layout[i].Handler);
				var wrapper = Assert.IsType<WrapperView>(childHandler.ContainerView);
				Assert.True(wrapper.Hidden);
				Assert.Null(wrapper.Clip);
				Assert.Same(childHandler.PlatformView, Assert.Single(wrapper.Subviews));
				layout[i] = CreateHiddenControl();
			}

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			using var customChild = new AccessibilityWindowCallbackView { Hidden = true };
			Assert.IsAssignableFrom<UIView>(layout[1].Handler!.PlatformView).AddSubview(customChild);
			layout[1] = CreateHiddenControl();
			Assert.True(handler.SemanticsUpdates > updates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			layout[1] = new Button { Text = "Visible action" };
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(true, false, false)]
	[InlineData(true, true, false)]
	[InlineData(false, false, true)]
	[InlineData(false, true, true)]
	[InlineData(true, false, true)]
	[InlineData(true, true, true)]
	public Task LayoutReplacementOfHiddenProgressBarsAndSlidersDoesNotRescanAncestor(bool clipped, bool addNativeCallback, bool slider) =>
		InvokeOnMainThreadAsync(() =>
		{
			View CreateHiddenControl()
			{
				View control = slider ? new Slider { Value = 0.5 } : new ProgressBar { Progress = 0.5 };
				control.IsVisible = false;
				if (clipped)
					control.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) };
				return control;
			}

			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var layout = new VerticalStackLayout { sentinel };
			for (int i = 0; i < 8; i++)
				layout.Add(CreateHiddenControl());

			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Progress");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			nativeSentinel.HiddenReads = 0;
			int updates = handler.SemanticsUpdates;
			for (int i = 1; i < layout.Count; i++)
			{
				var controlHandler = Assert.IsAssignableFrom<IViewHandler>(layout[i].Handler);
				var control = Assert.IsAssignableFrom<UIView>(controlHandler.PlatformView);
				Assert.True(clipped ? Assert.IsType<WrapperView>(controlHandler.ContainerView).Hidden : control.Hidden);
				using var callback = addNativeCallback ? new AccessibilityWindowCallbackView() : null;
				if (callback is not null)
					control.AddSubview(callback);
				layout[i] = CreateHiddenControl();
			}

			if (addNativeCallback)
				Assert.True(handler.SemanticsUpdates > updates);
			else
			{
				Assert.Equal(updates, handler.SemanticsUpdates);
				Assert.InRange(nativeSentinel.HiddenReads, 0, 4);
			}
			Assert.True(handler.PlatformView.IsAccessibilityElement);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task LayoutReplacementOfHiddenImagesDoesNotRescanAncestor(bool clipped) =>
		InvokeOnMainThreadAsync(() =>
		{
			Image CreateHiddenImage() => new()
			{
				IsVisible = false,
				Clip = clipped ? new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) } : null,
			};

			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var layout = new VerticalStackLayout { sentinel };
			for (int i = 0; i < 16; i++)
				layout.Add(CreateHiddenImage());

			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Actions");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int updates = handler.SemanticsUpdates;
			nativeSentinel.HiddenReads = 0;
			for (int i = 1; i < layout.Count; i++)
				layout[i] = CreateHiddenImage();
			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.InRange(nativeSentinel.HiddenReads, 0, 4);

			var native = Assert.IsType<MauiImageView>(layout[1].Handler?.PlatformView);
			var lifecycle = (IUIViewLifeCycleEvents)native;
			EventHandler listener = static (_, _) => { };
			lifecycle.MovedToWindow += listener;
			try
			{
				layout[1] = CreateHiddenImage();
				Assert.True(handler.SemanticsUpdates > updates);
				Assert.True(handler.PlatformView.IsAccessibilityElement);
			}
			finally
			{
				lifecycle.MovedToWindow -= listener;
			}

			var customImage = CreateHiddenImage();
			var mapper = new PropertyMapper<IImage, IImageHandler>(ImageHandler.Mapper).TrackFrameworkMappings();
			mapper.AppendToMapping(nameof(IView.Visibility), (_, _) => nativeSentinel.IsAccessibilityElement = true);
			var customHandler = new ImageHandler(mapper);
			customHandler.SetMauiContext(handler.MauiContext!);
			customImage.Handler = customHandler;
			layout[1] = customImage;
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			nativeSentinel.IsAccessibilityElement = false;
			layout[1] = CreateHiddenImage();
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var visible = new Image();
			SemanticProperties.SetDescription(visible, "Visible replacement");
			AutomationProperties.SetIsInAccessibleTree(visible, true);
			layout[1] = visible;
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(true, false, false)]
	[InlineData(false, true, false)]
	[InlineData(true, true, false)]
	[InlineData(false, false, true)]
	[InlineData(true, false, true)]
	public Task LayoutReplacementWithWindowListenerRefreshesAncestorRole(bool listenOnIncoming, bool nestedLayout, bool listenOnWrapper) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var existing = new Border { Content = new BoxView() };
			var incoming = new Border { Content = new BoxView() };
			if (listenOnWrapper)
			{
				existing.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) };
				incoming.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) };
			}
			var layout = new VerticalStackLayout { sentinel, nestedLayout ? new Grid { existing } : existing };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			CreateHandler<CountingContentViewHandler>(host);
			var borderHandler = listenOnIncoming
				? CreateHandler<BorderHandler>(incoming)
				: Assert.IsType<BorderHandler>(existing.Handler);
			var lifecycle = listenOnWrapper
				? Assert.IsType<WrapperView>(borderHandler.ContainerView)
				: (IUIViewLifeCycleEvents)borderHandler.PlatformView;
			EventHandler listener = static (_, _) => { };
			lifecycle.MovedToWindow += listener;

			try
			{
				nativeSentinel.HiddenReads = 0;
				layout[1] = nestedLayout ? new Grid { incoming } : incoming;
				Assert.True(nativeSentinel.HiddenReads > 0);
			}
			finally
			{
				lifecycle.MovedToWindow -= listener;
			}
		});

	[Theory]
	[InlineData(false, "BoxView")]
	[InlineData(true, "BoxView")]
	[InlineData(false, "Grid")]
	[InlineData(true, "Grid")]
	[InlineData(false, "ActivityIndicator")]
	[InlineData(true, "ActivityIndicator")]
	[InlineData(false, "ScrollView")]
	[InlineData(true, "ScrollView")]
	public async Task DecorativeWindowListenerRefreshesSiblingRoleOnAddAndRemove(bool listenOnWrapper, string control)
	{
		var sibling = new BoxView();
		View decoration = control switch
		{
			"Grid" => new Grid { new BoxView() },
			"ActivityIndicator" => new ActivityIndicator { IsRunning = true, IsVisible = false },
			"ScrollView" => new ScrollView { IsVisible = false, Content = new BoxView() },
			_ => new BoxView(),
		};
		if (listenOnWrapper || control is "Grid" or "ActivityIndicator")
			decoration.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) };
		var layout = new VerticalStackLayout { sibling };
		var host = new ContentView { Content = layout, WidthRequest = 120, HeightRequest = 120 };
		SemanticProperties.SetDescription(host, "Actions");

		await CreateHandlerAndAddToWindow<ContentViewHandler>(host, handler =>
		{
			var nativeSibling = Assert.IsType<MauiShapeView>(sibling.Handler!.PlatformView);
			IViewHandler decorationHandler = control switch
			{
				"Grid" => CreateHandler<LayoutHandler>(decoration),
				"ActivityIndicator" => CreateHandler<ActivityIndicatorHandler>(decoration),
				"ScrollView" => CreateHandler<ScrollViewHandler>(decoration),
				_ => CreateHandler<BoxViewHandler>(decoration),
			};
			var nativeDecoration = listenOnWrapper ? (UIView)Assert.IsType<WrapperView>(decorationHandler.ContainerView)
				: Assert.IsAssignableFrom<UIView>(decorationHandler.PlatformView);
			var lifecycle = (IUIViewLifeCycleEvents)nativeDecoration;
			void OnMovedToWindow(object? sender, EventArgs args) =>
				nativeSibling.IsAccessibilityElement = nativeDecoration.Window is not null;

			lifecycle.MovedToWindow += OnMovedToWindow;
			try
			{
				Assert.True(handler.PlatformView.IsAccessibilityElement);
				layout.Add(decoration);
				Assert.True(nativeSibling.IsAccessibilityElement);
				Assert.False(handler.PlatformView.IsAccessibilityElement);
				Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
				layout.Remove(decoration);
				Assert.False(nativeSibling.IsAccessibilityElement);
				Assert.True(handler.PlatformView.IsAccessibilityElement);
				Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				lifecycle.MovedToWindow -= OnMovedToWindow;
			}
		});
	}

#pragma warning disable CS0618 // Frame and its renderer are obsolete but supported for compatibility.
	[Theory]
	[InlineData(false, "ScrollView")]
	[InlineData(true, "ScrollView")]
	[InlineData(false, "RefreshView")]
	[InlineData(false, "Grid")]
	[InlineData(true, "Grid")]
	[InlineData(false, "Shape")]
	[InlineData(true, "Shape")]
	[InlineData(false, "ContentView")]
	[InlineData(true, "ContentView")]
	[InlineData(false, "Button")]
	[InlineData(false, "ImageButton")]
	[InlineData(false, "Label")]
	[InlineData(false, "Entry")]
	[InlineData(true, "Entry")]
	[InlineData(false, "Editor")]
	[InlineData(true, "Editor")]
	[InlineData(false, "Stepper")]
	[InlineData(false, "SearchBar")]
	[InlineData(false, "SearchBarChild")]
	[InlineData(false, "Image")]
	[InlineData(true, "Image")]
	[InlineData(false, "Picker")]
	[InlineData(true, "Picker")]
	[InlineData(false, "PickerListener")]
	[InlineData(true, "PickerListener")]
	[InlineData(false, "DatePicker")]
	[InlineData(false, "TimePicker")]
	[InlineData(false, "ProgressBar")]
	[InlineData(false, "ActivityIndicator")]
	[InlineData(false, "ActivityIndicatorListener")]
	[InlineData(false, "Frame")]
	[InlineData(false, "FrameChild")]
	public async Task RemovingDecorationWithNativeWindowCallbackRefreshesSiblingRole(bool attachToWrapper, string control)
	{
		var sibling = new BoxView();
		View decoration = control switch
		{
			"ScrollView" => new ScrollView { IsVisible = false, Content = new BoxView() },
			"RefreshView" => new RefreshView { IsVisible = false, Content = new BoxView() },
			"Grid" => new Grid { IsVisible = false },
			"ContentView" => new ContentView(),
			"Button" => new Button { IsVisible = false, Text = "Hidden" },
			"ImageButton" => new ImageButton { IsVisible = false },
			"Label" => new Label { IsVisible = false, Text = "Hidden" },
			"Entry" => new Entry { IsVisible = false },
			"Editor" => new Editor { IsVisible = false },
			"Stepper" => new Stepper { IsVisible = false },
			"SearchBar" or "SearchBarChild" => new SearchBar { IsVisible = false },
			"Image" => new Image { IsVisible = false },
			"Picker" or "PickerListener" => new Picker { IsVisible = false },
			"DatePicker" => new DatePicker { IsVisible = false },
			"TimePicker" => new TimePicker { IsVisible = false },
			"ProgressBar" => new ProgressBar { IsVisible = false },
			"ActivityIndicator" or "ActivityIndicatorListener" => new ActivityIndicator { IsVisible = false, IsRunning = true },
			"Frame" or "FrameChild" => new Frame { IsVisible = false, Content = new BoxView() },
			_ => new BoxView(),
		};
		if (attachToWrapper)
			decoration.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) };
		var layout = new Grid { sibling, decoration };
		var host = new ContentView { Content = layout, WidthRequest = 120, HeightRequest = 120 };
		SemanticProperties.SetDescription(host, "Actions");

		await CreateHandlerAndAddToWindow<ContentViewHandler>(host, handler =>
		{
			var nativeSibling = Assert.IsType<MauiShapeView>(sibling.Handler!.PlatformView);
			var decorationHandler = Assert.IsAssignableFrom<IViewHandler>(decoration.Handler);
			UIView nativeDecoration = attachToWrapper ? Assert.IsType<WrapperView>(decorationHandler.ContainerView)
				: Assert.IsAssignableFrom<UIView>(decorationHandler.PlatformView);
			using var child = new AccessibilityWindowCallbackView
			{
				Hidden = true,
				OnDetach = () => nativeSibling.IsAccessibilityElement = true,
			};
			UIView? lifecycleView = control switch
			{
				"SearchBar" => Assert.IsType<MauiSearchBar>(nativeDecoration),
				"PickerListener" => Assert.IsType<MauiPicker>(decorationHandler.PlatformView),
				"ActivityIndicatorListener" => Assert.IsType<MauiActivityIndicator>(decorationHandler.PlatformView),
				"Frame" => Assert.IsType<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(decorationHandler).NativeFrameView,
				_ => null,
			};
			var lifecycle = lifecycleView is null ? null : Assert.IsAssignableFrom<IUIViewLifeCycleEvents>(lifecycleView);
			void OnMovedToWindow(object? sender, EventArgs args)
			{
				if (lifecycleView?.Window is null)
					nativeSibling.IsAccessibilityElement = true;
			}
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			if (lifecycle is null)
			{
				var callbackParent = control switch
				{
					"Image" => Assert.IsAssignableFrom<UIView>(decorationHandler.PlatformView),
					"FrameChild" => Assert.IsType<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(decorationHandler).NativeFrameView,
					_ => nativeDecoration,
				};
				callbackParent.AddSubview(child);
				Assert.NotNull(child.Window);
			}
			else
			{
				Assert.NotNull(lifecycleView?.Window);
				lifecycle.MovedToWindow += OnMovedToWindow;
			}
			try
			{
				layout.Remove(decoration);
			}
			finally
			{
				if (lifecycle is not null)
					lifecycle.MovedToWindow -= OnMovedToWindow;
			}

			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}
#pragma warning restore CS0618

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task OpacityRefreshesOriginalOuterHostWhenInnerMapperDetaches(bool detachIntermediateHost) =>
		InvokeOnMainThreadAsync(() =>
		{
			var button = new Button { Text = "Action" };
			var inner = new ContentView { Content = button };
			var middle = detachIntermediateHost ? new ContentView { Content = inner } : null;
			var outer = new ContentView { Content = middle ?? inner };
			SemanticProperties.SetDescription(inner, "Inner");
			if (middle is not null)
				SemanticProperties.SetDescription(middle, "Middle");
			SemanticProperties.SetDescription(outer, "Outer");

			bool detach = false;
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), (handler, _) =>
			{
				if (detach)
				{
					Assert.IsAssignableFrom<UIView>(((IElementHandler)handler).PlatformView).RemoveFromSuperview();
					(middle?.Handler?.PlatformView as UIView)?.RemoveFromSuperview();
				}
			});
			var innerHandler = new ContentViewHandler(mapper);
			InitializeViewHandler(inner, innerHandler, MauiContext);
			var outerNative = CreateHandler<ContentViewHandler>(outer).PlatformView;
			UIView? intermediate = middle is not null ? Assert.IsAssignableFrom<UIView>(middle.Handler?.PlatformView) : null;
			Assert.Same(intermediate ?? outerNative, innerHandler.PlatformView.Superview);
			Assert.False(outerNative.IsAccessibilityElement);

			detach = true;
			button.Opacity = 0;

			Assert.Null(innerHandler.PlatformView.Superview);
			Assert.Null(intermediate?.Superview);
			Assert.True(outerNative.IsAccessibilityElement);
			Assert.False(outerNative.ShouldGroupAccessibilityChildren);
		});

	sealed class AccessibilityWindowCallbackView : UIView
	{
		public Action? OnDetach { get; init; }

		public override void MovedToWindow()
		{
			base.MovedToWindow();
			if (Window is null)
				OnDetach?.Invoke();
		}
	}

	[Fact]
	public Task NewlyDescribedHostRefreshesAtEndOfExistingBatch() =>
		InvokeOnMainThreadAsync(() =>
		{
			var layout = new Grid();
			var inner = new ContentView { Content = layout };
			var outer = new ContentView { Content = inner };
			SemanticProperties.SetDescription(outer, "Outer");

			var initialAction = new DataTemplate(() => new Button { Text = "First action" });
			var decoration = new DataTemplate(() => new BoxView());
			var finalAction = new DataTemplate(() =>
			{
				SemanticProperties.SetDescription(inner, "Inner");
				Assert.True(Assert.IsType<ContentViewHandler>(inner.Handler).PlatformView.IsAccessibilityElement);
				return new Button { Text = "Second action" };
			});
			BindableLayout.SetItemTemplateSelector(layout, new AccessibilityBatchTemplateSelector(initialAction, decoration, finalAction));
			var items = new RangeObservableCollection { 0, 1 };
			BindableLayout.SetItemsSource(layout, items);
			var outerHandler = CreateHandler<ContentViewHandler>(outer);
			var innerNative = Assert.IsType<ContentViewHandler>(inner.Handler).PlatformView;

			items.ReplaceRange(new[] { 1, 2 });

			Assert.False(innerNative.IsAccessibilityElement);
			Assert.True(innerNative.ShouldGroupAccessibilityChildren);
			Assert.False(outerHandler.PlatformView.IsAccessibilityElement);
			Assert.True(outerHandler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	sealed class AccessibilityBatchTemplateSelector(params DataTemplate[] templates) : DataTemplateSelector
	{
		protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => templates[(int)item];
	}

	[Fact]
	public Task DirectSemanticsMappingRefreshesAncestorRole() =>
		InvokeOnMainThreadAsync(() =>
		{
			var grid = new Grid();
			SemanticProperties.SetHint(grid, "Child");
			var view = new ContentView { Content = grid };
			SemanticProperties.SetDescription(view, "Actions");
			var gridHandler = CreateHandler<DirectSemanticsLayoutHandler>(grid);
			var handler = CreateHandler<ContentViewHandler>(view);

			Assert.Same(gridHandler, grid.Handler);
			Assert.True(gridHandler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			SemanticProperties.SetHint(grid, null);

			Assert.False(gridHandler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	sealed class DirectSemanticsLayoutHandler : LayoutHandler
	{
		public override void UpdateValue(string property)
		{
			if (property == nameof(IView.Semantics) && VirtualView is { } view)
				ViewHandler.MapSemantics(this, view);
			else
				base.UpdateValue(property);
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task PositiveOpacityChangesDoNotRefreshAncestorSemantics(bool useLabel, bool excluded)
	{
		View child = useLabel ? new Label { Text = "Action" } : new Button { Text = "Action" };
		if (excluded)
			AutomationProperties.SetExcludedWithChildren(child, true);
		var view = new ContentView { Content = child };
		SemanticProperties.SetDescription(view, "Actions");
		var handler = await CreateHandlerAsync<CountingContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			var nativeChild = Assert.IsAssignableFrom<UIView>(child.Handler?.PlatformView);
			var count = handler.SemanticsUpdates;
			Assert.Equal(excluded, handler.PlatformView.IsAccessibilityElement);
			child.Opacity = 0.5;
			child.Opacity = 0.25;
			Assert.Equal(0.25, (double)nativeChild.Alpha);
			Assert.Equal(count, handler.SemanticsUpdates);
			child.Opacity = 0;
			Assert.Equal(0d, (double)nativeChild.Alpha);
			Assert.Equal(excluded ? count : count + 1, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			child.Opacity = 1;
			Assert.Equal(excluded ? count : count + 2, handler.SemanticsUpdates);
			Assert.Equal(excluded, handler.PlatformView.IsAccessibilityElement);
		});
	}

#if IOS
	[Fact]
	public Task FactoryCreatedLabelOpacityStillRefreshesAncestorSemantics() =>
		InvokeOnMainThreadAsync(() =>
		{
			var originalFactory = LabelHandler.PlatformViewFactory;
			try
			{
				LabelHandler.PlatformViewFactory = _ => new MauiLabel();
				var label = new Label { Text = "Action" };
				var view = new ContentView { Content = label };
				SemanticProperties.SetDescription(view, "Actions");
				var handler = CreateHandler<CountingContentViewHandler>(view);
				Assert.False(handler.PlatformView.IsAccessibilityElement);
				var count = handler.SemanticsUpdates;

				label.Opacity = 0.5;

				Assert.Equal(0.5, (double)Assert.IsType<MauiLabel>(label.Handler?.PlatformView).Alpha);
				Assert.Equal(count + 1, handler.SemanticsUpdates);
			}
			finally
			{
				LabelHandler.PlatformViewFactory = originalFactory;
			}
		});
#endif

	[Theory]
	[InlineData("Excluded")]
	[InlineData("Hidden")]
	[InlineData("Transparent")]
	public Task InaccessibleLabelSemanticsChangesDoNotRefreshAncestor(string exclusion) =>
		InvokeOnMainThreadAsync(() =>
		{
			var label = new Label { Text = "Decoration" };
			if (exclusion == "Excluded")
				AutomationProperties.SetExcludedWithChildren(label, true);
			else if (exclusion == "Hidden")
				label.IsVisible = false;
			else
				label.Opacity = 0;
			var layout = new Grid { label };
			for (int i = 0; i < 32; i++)
				layout.Add(new BoxView());

			var view = new ContentView { Content = layout };
			SemanticProperties.SetDescription(view, "Fallback");
			var handler = CreateHandler<CountingContentViewHandler>(view);
			var nativeLabel = Assert.IsType<Microsoft.Maui.Platform.MauiLabel>(label.Handler?.PlatformView);
			Assert.False(Microsoft.Maui.Platform.SemanticExtensions.IsAccessibleBranch(nativeLabel));
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			var count = handler.SemanticsUpdates;

			SemanticProperties.SetDescription(label, "Updated decoration");

			Assert.Equal("Updated decoration", nativeLabel.AccessibilityLabel);
			Assert.False(Microsoft.Maui.Platform.SemanticExtensions.IsAccessibleBranch(nativeLabel));
			Assert.Equal(count, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			if (exclusion == "Excluded")
				AutomationProperties.SetExcludedWithChildren(label, false);
			else if (exclusion == "Hidden")
				label.IsVisible = true;
			else
				label.Opacity = 1;
			Assert.False(handler.PlatformView.IsAccessibilityElement);
		});

	[Fact]
	public Task CustomOpacityMappingCanChangeSiblingParticipation() =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new BoxView();
			var button = new Button { Text = "Action" };
			var childHandler = CreateHandler<SiblingOpacityHandler>(child);
			var parent = new ContentView { Content = new Grid { child, button } };
			SemanticProperties.SetDescription(parent, "Actions");
			var nativeParent = CreateHandler<ContentViewHandler>(parent).PlatformView;
			var nativeButton = Assert.IsAssignableFrom<UIView>(button.Handler?.PlatformView);
			childHandler.Sibling = nativeButton;

			Assert.False(nativeParent.IsAccessibilityElement);
			child.Opacity = 0.1;
			Assert.True(nativeButton.Hidden);
			Assert.True(nativeParent.IsAccessibilityElement);
			child.Opacity = 1;
			Assert.False(nativeButton.Hidden);
			Assert.False(nativeParent.IsAccessibilityElement);
		});

	sealed class SiblingOpacityHandler : ViewHandler<IView, UIView>
	{
		public UIView? Sibling { get; set; }

		public SiblingOpacityHandler() : base(CreateMapper())
		{
		}

		protected override UIView CreatePlatformView() => new() { IsAccessibilityElement = false };

		static PropertyMapper<IView, IViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IView, IViewHandler>(ViewMapper);
			mapper.AppendToMapping(nameof(IView.Opacity), (handler, view) =>
			{
				if (((SiblingOpacityHandler)handler).Sibling is { } sibling)
					sibling.Hidden = view.Opacity < 0.2;
			});
			return mapper;
		}
	}

	[Fact]
	public Task CustomNativeAlphaSetterCanChangeParentParticipation() =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new BoxView();
			var childHandler = CreateHandler<AlphaSetterHandler>(child);
			var grid = new Grid { child };
			var parent = new ContentView { Content = grid };
			SemanticProperties.SetDescription(parent, "Actions");
			var nativeParent = CreateHandler<ContentViewHandler>(parent).PlatformView;
			var nativeGrid = Assert.IsAssignableFrom<UIView>(grid.Handler!.PlatformView);
			Assert.True(childHandler.PlatformView.IsAccessibilityElement);
			Assert.False(nativeParent.IsAccessibilityElement);

			child.Opacity = 0.5;
			Assert.True(nativeGrid.AccessibilityElementsHidden);
			Assert.True(nativeParent.IsAccessibilityElement);

			child.Opacity = 1;
			Assert.False(nativeGrid.AccessibilityElementsHidden);
			Assert.False(nativeParent.IsAccessibilityElement);
		});

	sealed class AlphaSetterHandler() : ViewHandler<IView, UIView>(ViewMapper)
	{
		protected override UIView CreatePlatformView() => new ParentHidingAlphaView { IsAccessibilityElement = true };
	}

	sealed class ParentHidingAlphaView : UIView
	{
		public override System.Runtime.InteropServices.NFloat Alpha
		{
			get => base.Alpha;
			set
			{
				base.Alpha = value;
				if (Superview is { } parent)
					parent.AccessibilityElementsHidden = (double)value < 0.75;
			}
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task HidingSiblingsDoesNotRepeatedlyReadTheHiddenPrefix(bool accessible) =>
		InvokeOnMainThreadAsync(() =>
		{
			const int count = 32;
			var children = new BoxView[count];
			var nativeChildren = new CountedAccessibilityView[count];
			var layout = new VerticalStackLayout();
			for (int i = 0; i < count; i++)
			{
				var child = children[i] = new BoxView { AutomationId = accessible ? "Accessible" : null };
				nativeChildren[i] = CreateHandler<CountedAccessibilityHandler>(child).PlatformView!;
				layout.Children.Add(child);
			}

			var parent = new ContentView { Content = layout };
			SemanticProperties.SetDescription(parent, "Items");
			var nativeParent = CreateHandler<ContentViewHandler>(parent).PlatformView;
			Assert.Equal(!accessible, nativeParent.IsAccessibilityElement);

			foreach (var nativeChild in nativeChildren)
				nativeChild.HiddenReads = 0;

			for (int i = 0; i < count; i++)
			{
				children[i].IsVisible = false;
				Assert.Equal(!accessible || i == count - 1, nativeParent.IsAccessibilityElement);
			}

			int reads = 0;
			foreach (var nativeChild in nativeChildren)
				reads += nativeChild.HiddenReads;
			Assert.InRange(reads, count, count * 6);

			if (!accessible)
				SemanticProperties.SetDescription(children[0], "Item");
			children[0].IsVisible = true;
			Assert.False(nativeParent.IsAccessibilityElement);
			children[0].IsVisible = false;
			Assert.True(nativeParent.IsAccessibilityElement);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ZeroOpacityChangesOnDecorativeSiblingsDoNotRescanParent(bool wrapChildren) =>
		InvokeOnMainThreadAsync(() =>
		{
			const int count = 32;
			var children = new View[count];
			var nativeChildren = new CountedAccessibilityView[count];
			var layout = new VerticalStackLayout();
			for (int i = 0; i < count; i++)
			{
				var child = new BoxView();
				nativeChildren[i] = CreateHandler<CountedAccessibilityHandler>(child).PlatformView!;
				children[i] = wrapChildren ? new ContentView { Content = child } : child;
				layout.Add(children[i]);
			}

			var parent = new ContentView { Content = layout };
			SemanticProperties.SetDescription(parent, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(parent);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int updates = handler.SemanticsUpdates;
			foreach (var child in nativeChildren)
				child.HiddenReads = 0;

			for (int i = 0; i < count; i++)
			{
				children[i].Opacity = 0;
				Assert.True(Assert.IsAssignableFrom<UIView>(children[i].Handler?.PlatformView).Alpha == 0);
			}
			for (int i = 0; i < count; i++)
			{
				children[i].Opacity = 1;
				Assert.True(Assert.IsAssignableFrom<UIView>(children[i].Handler?.PlatformView).Alpha > 0);
			}

			int reads = 0;
			foreach (var child in nativeChildren)
				reads += child.HiddenReads;
			Assert.InRange(reads, count, count * 6);
			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
		});

	[Theory]
	[InlineData(DecorationWrapper.None, false)]
	[InlineData(DecorationWrapper.Border, false)]
	[InlineData(DecorationWrapper.Border, true)]
	[InlineData(DecorationWrapper.ContentView, false)]
	[InlineData(DecorationWrapper.ContentView, true)]
	[InlineData(DecorationWrapper.Grid, false)]
	[InlineData(DecorationWrapper.Grid, true)]
	[InlineData(DecorationWrapper.GridWithBorder, false)]
	[InlineData(DecorationWrapper.GridWithBorder, true)]
	[InlineData(DecorationWrapper.GridWithBorderWithGrid, false)]
	[InlineData(DecorationWrapper.GridWithBorderWithGrid, true)]
	public Task ExclusionChangesOnStockDecorativeSiblingsDoNotRescanParent(DecorationWrapper wrapper, bool clippedShape) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView!;
			var layout = new Grid { sentinel };
			for (int i = 0; i < 32; i++)
				layout.Add(WrapDecoration(new BoxView
				{
					Clip = clippedShape ? new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 20, 20) } : null,
				}, wrapper));
			var parent = new ContentView { Content = layout };
			SemanticProperties.SetDescription(parent, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(parent);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			var updates = handler.SemanticsUpdates;
			nativeSentinel.HiddenReads = 0;

			for (int i = 1; i < layout.Count; i++)
			{
				var child = Assert.IsAssignableFrom<View>(layout[i]);
				var native = Assert.IsAssignableFrom<UIView>(child.Handler!.PlatformView);
				if (clippedShape && child is IContentView host)
					Assert.IsType<WrapperView>(Assert.IsAssignableFrom<IViewHandler>(host.PresentedContent?.Handler).ContainerView);
				AutomationProperties.SetExcludedWithChildren(child, true);
				Assert.True(native.AccessibilityElementsHidden);
				AutomationProperties.SetExcludedWithChildren(child, false);
				Assert.False(native.AccessibilityElementsHidden);
			}

			Assert.Equal(0, nativeSentinel.HiddenReads);
			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			if (wrapper is not DecorationWrapper.None)
			{
				var child = Assert.IsAssignableFrom<View>(layout[1]);
				if (child is Border border)
					border.Content = new Button { Text = "Action" };
				else if (child is Grid grid)
					grid.Add(new Button { Text = "Action" });
				else
					Assert.IsType<ContentView>(child).Content = new Button { Text = "Action" };
				Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
				AutomationProperties.SetExcludedWithChildren(child, true);
				Assert.True(handler.PlatformView.IsAccessibilityElement);
				AutomationProperties.SetExcludedWithChildren(child, false);
				Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			}
		});

	[Theory]
	[InlineData("ExplicitRole")]
	[InlineData("Hidden")]
	[InlineData("Transparent")]
	public Task ExclusionChangesOnInaccessibleLabelsDoNotRescanParent(string exclusion) =>
		InvokeOnMainThreadAsync(() =>
		{
			bool hidden = exclusion == "Hidden";
			bool transparent = exclusion == "Transparent";
			var sentinel = new BoxView();
			var nativeSentinel = CreateHandler<CountedAccessibilityHandler>(sentinel).PlatformView;
			var layout = new Grid { sentinel };
			for (int i = 0; i < 32; i++)
			{
				var label = new Label { Text = "Decorative", IsVisible = !hidden, Opacity = transparent ? 0 : 1 };
				if (!hidden && !transparent)
					AutomationProperties.SetIsInAccessibleTree(label, false);
				layout.Add(label);
			}

			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int updates = handler.SemanticsUpdates;
			nativeSentinel.HiddenReads = 0;

			for (int i = 1; i < layout.Count; i++)
			{
				var child = Assert.IsType<Label>(layout[i]);
				var native = Assert.IsType<MauiLabel>(child.Handler!.PlatformView);
				Assert.Equal(hidden, native.Hidden);
				Assert.Equal(transparent, native.Alpha <= 0);
				if (hidden || transparent)
					Assert.Null(AutomationProperties.GetIsInAccessibleTree(child));
				else
					Assert.False(native.IsAccessibilityElement);
				AutomationProperties.SetExcludedWithChildren(child, true);
				Assert.True(native.AccessibilityElementsHidden);
				AutomationProperties.SetExcludedWithChildren(child, false);
				Assert.False(native.AccessibilityElementsHidden);
				if (!hidden && !transparent)
					Assert.False(native.IsAccessibilityElement);
			}

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.Equal(0, nativeSentinel.HiddenReads);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var overriddenLabel = Assert.IsType<Label>(layout[1]);
			var overriddenNative = Assert.IsType<MauiLabel>(overriddenLabel.Handler!.PlatformView);
			if (hidden || transparent)
			{
				using var key = new NSString("accessibilityElements");
				using var action = new UIButton { IsAccessibilityElement = true };
				using var elements = NSArray.FromNSObjects(action);
				overriddenNative.SetValueForKey(elements, key);
				try
				{
					AutomationProperties.SetExcludedWithChildren(overriddenLabel, true);
					Assert.True(handler.SemanticsUpdates > updates);
					AutomationProperties.SetExcludedWithChildren(overriddenLabel, false);
				}
				finally
				{
					overriddenNative.SetValueForKey(null, key);
				}
			}
			overriddenLabel.IsVisible = true;
			overriddenLabel.Opacity = 1;
			overriddenNative.IsAccessibilityElement = true;
			AutomationProperties.SetExcludedWithChildren(overriddenLabel, true);
			AutomationProperties.SetExcludedWithChildren(overriddenLabel, false);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData("Button")]
	[InlineData("CheckBox")]
	[InlineData("Image")]
	[InlineData("ClippedImage")]
	[InlineData("Entry")]
	[InlineData("Editor")]
	[InlineData("ClippedEditor")]
	[InlineData("Picker")]
	[InlineData("DatePicker")]
	[InlineData("TimePicker")]
	[InlineData("ProgressBar")]
	[InlineData("Slider")]
	[InlineData("ClippedSlider")]
	[InlineData("Switch")]
	[InlineData("SearchBar")]
	[InlineData("ActivityIndicator")]
	[InlineData("Stepper")]
	public Task ExclusionChangesOnHiddenStockLeavesDoNotRescanParent(string control) =>
		InvokeOnMainThreadAsync(() =>
		{
			var layout = new Grid();
			for (int i = 0; i < 16; i++)
			{
				View child = control switch
				{
					"Button" => new Button { Text = "Action" },
					"CheckBox" => new CheckBox(),
					"Entry" => new Entry { Text = "Action" },
					"Editor" or "ClippedEditor" => new Editor { Text = "Action" },
					"Picker" => new Picker { Title = "Action" },
					"DatePicker" => new DatePicker(),
					"TimePicker" => new TimePicker(),
					"ProgressBar" => new ProgressBar(),
					"Slider" or "ClippedSlider" => new Slider(),
					"Switch" => new Switch(),
					"SearchBar" => new SearchBar(),
					"ActivityIndicator" => new ActivityIndicator { IsRunning = true },
					"Stepper" => new Stepper(),
					_ => new Image()
				};
				child.IsVisible = false;
				if (control is "ClippedImage" or "ClippedEditor" or "ClippedSlider")
					child.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) };
				layout.Add(child);
			}

			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Actions");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int updates = handler.SemanticsUpdates;

			foreach (var child in layout)
			{
				var element = Assert.IsAssignableFrom<View>(child);
				var viewHandler = Assert.IsAssignableFrom<IViewHandler>(element.Handler);
				var native = Assert.IsAssignableFrom<UIView>(viewHandler.PlatformView);
				if (control is "ClippedEditor" or "ClippedSlider" or "Switch")
					Assert.IsType<WrapperView>(viewHandler.ContainerView);
				Assert.True(native.Hidden || viewHandler.ContainerView is UIView { Hidden: true });
				AutomationProperties.SetExcludedWithChildren(element, true);
				Assert.True(native.AccessibilityElementsHidden);
				AutomationProperties.SetExcludedWithChildren(element, false);
				Assert.False(native.AccessibilityElementsHidden);
			}

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var customElement = Assert.IsAssignableFrom<View>(layout[0]);
			var customNative = Assert.IsAssignableFrom<UIView>(customElement.Handler!.PlatformView);
			if (control == "Switch")
			{
				Assert.IsType<UISwitch>(customNative);
				var root = Assert.IsType<WrapperView>(Assert.IsAssignableFrom<IViewHandler>(customElement.Handler).ContainerView);
				Assert.True(root.Hidden);
				customNative.Hidden = false;
				AutomationProperties.SetExcludedWithChildren(customElement, true);
				Assert.True(customNative.AccessibilityElementsHidden);
				AutomationProperties.SetExcludedWithChildren(customElement, false);
				Assert.False(customNative.AccessibilityElementsHidden);
				Assert.Equal(updates, handler.SemanticsUpdates);
			}
			using var provider = new IndexedAccessibilityContainer("Indexed");
			using var key = new NSString("accessibilityElements");
			using var elements = NSArray.FromNSObjects(provider);
			customNative.SetValueForKey(elements, key);
			try
			{
				AutomationProperties.SetExcludedWithChildren(customElement, true);
				Assert.True(handler.SemanticsUpdates > updates);
			}
			finally
			{
				customNative.SetValueForKey(null, key);
			}

			if (customElement is ActivityIndicator or Image or Picker or SearchBar
				|| (customNative is NoCaretField && customElement is (DatePicker or TimePicker)))
			{
				var lifecycle = Assert.IsAssignableFrom<IUIViewLifeCycleEvents>(customNative);
				EventHandler movedToWindow = static (_, _) => { };
				lifecycle.MovedToWindow += movedToWindow;
				try
				{
					int beforeUnexclude = handler.SemanticsUpdates;
					AutomationProperties.SetExcludedWithChildren(customElement, false);
					Assert.True(handler.SemanticsUpdates > beforeUnexclude);
				}
				finally
				{
					lifecycle.MovedToWindow -= movedToWindow;
				}
			}

			if (customElement is Image)
			{
				AutomationProperties.SetExcludedWithChildren(customElement, true);
				SemanticProperties.SetDescription(customElement, "Image");
				customElement.IsVisible = true;
				Assert.True(handler.PlatformView.IsAccessibilityElement);

				AutomationProperties.SetExcludedWithChildren(customElement, false);
				Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			}
		});

	[Theory]
	[InlineData("Button")]
	[InlineData("CheckBox")]
	[InlineData("Entry")]
	[InlineData("Editor")]
	[InlineData("Label")]
	[InlineData("ClippedLabel")]
	[InlineData("Picker")]
	[InlineData("DatePicker")]
	[InlineData("TimePicker")]
	[InlineData("ProgressBar")]
	[InlineData("Slider")]
	[InlineData("ClippedSlider")]
	[InlineData("Switch")]
	[InlineData("SearchBar")]
	[InlineData("Image")]
	[InlineData("ClippedImage")]
	[InlineData("ActivityIndicator")]
	public Task AutomationRoleChangesOnHiddenStockLeavesDoNotRescanParent(string control) =>
		InvokeOnMainThreadAsync(() =>
		{
			var layout = new Grid();
			for (int i = 0; i < 16; i++)
			{
				View child = control switch
				{
					"Button" => new Button { Text = "Action" },
					"CheckBox" => new CheckBox(),
					"Entry" => new Entry { Text = "Action" },
					"Editor" => new Editor { Text = "Action" },
					"Picker" => new Picker { Title = "Action" },
					"DatePicker" => new DatePicker(),
					"TimePicker" => new TimePicker(),
					"ProgressBar" => new ProgressBar(),
					"Slider" or "ClippedSlider" => new Slider(),
					"Switch" => new Switch(),
					"SearchBar" => new SearchBar(),
					"Image" or "ClippedImage" => new Image(),
					"ActivityIndicator" => new ActivityIndicator { IsRunning = true },
					_ => new Label { Text = "Action" },
				};
				if (control is "ClippedLabel" or "ClippedSlider" or "ClippedImage")
					child.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry { Rect = new(0, 0, 100, 100) };
				child.IsVisible = false;
				layout.Add(child);
			}

			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Actions");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int updates = handler.SemanticsUpdates;

			foreach (var child in layout)
			{
				var element = Assert.IsAssignableFrom<View>(child);
				var viewHandler = Assert.IsAssignableFrom<IViewHandler>(element.Handler);
				UIView native = control switch
				{
					"Button" => Assert.IsType<UIButton>(viewHandler.PlatformView),
					"CheckBox" => Assert.IsType<MauiCheckBox>(viewHandler.PlatformView),
					"Entry" => Assert.IsType<MauiTextField>(viewHandler.PlatformView),
					"Editor" => Assert.IsType<MauiTextView>(viewHandler.PlatformView),
					"Picker" => Assert.IsType<MauiPicker>(viewHandler.PlatformView),
#if MACCATALYST
					"DatePicker" or "TimePicker" => Assert.IsType<UIDatePicker>(viewHandler.PlatformView),
#else
					"DatePicker" => Assert.IsType<MauiDatePicker>(viewHandler.PlatformView),
					"TimePicker" => Assert.IsType<MauiTimePicker>(viewHandler.PlatformView),
#endif
					"ProgressBar" => Assert.IsType<UIProgressView>(viewHandler.PlatformView),
					"Slider" or "ClippedSlider" => Assert.IsType<UISlider>(viewHandler.PlatformView),
					"Switch" => Assert.IsType<UISwitch>(viewHandler.PlatformView),
					"SearchBar" => Assert.IsType<MauiSearchBar>(viewHandler.PlatformView),
					"Image" or "ClippedImage" => Assert.IsType<MauiImageView>(viewHandler.PlatformView),
					"ActivityIndicator" => Assert.IsType<MauiActivityIndicator>(viewHandler.PlatformView),
					_ => Assert.IsType<MauiLabel>(viewHandler.PlatformView),
				};
				if (control is "ClippedLabel" or "ClippedSlider" or "ClippedImage" or "Switch")
				{
					Assert.True(Assert.IsType<WrapperView>(viewHandler.ContainerView).Hidden);
					native.Hidden = false;
				}
				else
					Assert.True(native.Hidden);
				AutomationProperties.SetIsInAccessibleTree(element, true);
				Assert.True(native.IsAccessibilityElement);
				AutomationProperties.SetIsInAccessibleTree(element, false);
				Assert.False(native.IsAccessibilityElement);
			}

			Assert.Equal(updates, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			var first = Assert.IsAssignableFrom<View>(layout[0]);
			if (control is "Picker" or "DatePicker" or "TimePicker" or "ProgressBar" or "Switch" or "SearchBar")
			{
				var native = Assert.IsAssignableFrom<UIView>(first.Handler!.PlatformView);
				using var provider = new IndexedAccessibilityContainer("Indexed");
				using var key = new NSString("accessibilityElements");
				using var elements = NSArray.FromNSObjects(provider);
				native.SetValueForKey(elements, key);
				try
				{
					int beforeCustomProvider = handler.SemanticsUpdates;
					AutomationProperties.SetIsInAccessibleTree(first, true);
					Assert.True(handler.SemanticsUpdates > beforeCustomProvider);
					AutomationProperties.SetIsInAccessibleTree(first, false);
				}
				finally
				{
					native.SetValueForKey(null, key);
				}
			}

			first.IsVisible = true;
			if (control is not ("Editor" or "SearchBar"))
				Assert.True(handler.PlatformView.IsAccessibilityElement);
			int beforeVisibleRoleChange = handler.SemanticsUpdates;
			AutomationProperties.SetIsInAccessibleTree(first, true);
			if (control == "Editor")
				Assert.True(handler.SemanticsUpdates > beforeVisibleRoleChange);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	sealed class CountedAccessibilityHandler : ViewHandler<IView, CountedAccessibilityView>
	{
		public CountedAccessibilityHandler() : base(ViewMapper)
		{
		}

		protected override CountedAccessibilityView CreatePlatformView() =>
			new() { IsAccessibilityElement = VirtualView?.AutomationId == "Accessible" };
	}

	sealed class CountedAccessibilityView : UIView
	{
		public int HiddenReads { get; set; }
		public Action? OnHidden { get; set; }

		public override bool Hidden
		{
			get
			{
				HiddenReads++;
				return base.Hidden;
			}
			set
			{
				base.Hidden = value;
				if (value)
					OnHidden?.Invoke();
			}
		}
	}

	[Fact]
	public Task CustomHiddenSetterCanChangeSiblingAccessibility() =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var trigger = new BoxView();
			var nativeTrigger = CreateHandler<CountedAccessibilityHandler>(trigger).PlatformView;
			var layout = new Grid { sibling, trigger };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Actions");
			var handler = CreateHandler<ContentViewHandler>(host);
			var nativeSibling = Assert.IsType<MauiShapeView>(sibling.Handler!.PlatformView);
			nativeTrigger.OnHidden = () => nativeSibling.IsAccessibilityElement = true;
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			trigger.IsVisible = false;

			Assert.True(nativeSibling.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
		});

	[Fact]
	public Task IndependentContentRefreshScopesWithoutSemanticHostsDoNotAllocate() =>
		InvokeOnMainThreadAsync(() =>
		{
			using var root = new UIView();
			using var grid = new UIView();
			using var button = new UIButton();
			root.AddSubview(grid);
			grid.AddSubview(button);

			static void Refresh(UIView view)
			{
				using var scope = Microsoft.Maui.Platform.SemanticExtensions.BeginContentRoleRefresh();
				Microsoft.Maui.Platform.SemanticExtensions.RefreshAncestorContentRoles(view);
			}

			for (int i = 0; i < 32; i++)
				Refresh(button);

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 128; i++)
				Refresh(button);
			long after = GC.GetAllocatedBytesForCurrentThread();

			Assert.Equal(before, after);
			GC.KeepAlive(grid);
			GC.KeepAlive(root);
		});

	sealed class CountingContentViewHandler : ContentViewHandler
	{
		public int SemanticsUpdates { get; private set; }
		public Action? OnSemanticsUpdate { get; set; }

		public CountingContentViewHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IContentView, IContentViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), static (handler, _) =>
			{
				var countingHandler = (CountingContentViewHandler)handler;
				countingHandler.SemanticsUpdates++;
				countingHandler.OnSemanticsUpdate?.Invoke();
			});
			return mapper;
		}
	}

	[Fact]
	public Task CollectionLayoutStopsIfAccessibilityMapperDisposesNativeView() =>
		InvokeOnMainThreadAsync(() =>
		{
			using var collectionLayout = new UICollectionViewFlowLayout();
			using var collection = new SwipeLayoutProbe(collectionLayout);
			collection.SetSwipeEnabled(false);
			var host = new ContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(host, "Actions");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			handler.PlatformView.AddSubview(collection);
			handler.OnSemanticsUpdate = () =>
			{
				handler.OnSemanticsUpdate = null;
				collection.RemoveFromSuperview();
				collection.Dispose();
			};
			collection.InvalidateAccessibilityContent();

			collection.LayoutSubviews();

			Assert.Equal(IntPtr.Zero, collection.Handle);
			Assert.False(collection.AppliedBounceAfterDisposal);
		});

	sealed class SwipeLayoutProbe(UICollectionViewLayout layout) : Items.MauiCollectionView(CGRect.Empty, layout)
	{
		public bool AppliedBounceAfterDisposal { get; private set; }

		public override bool Bounces
		{
			get => base.Bounces;
			set
			{
				if (Handle == IntPtr.Zero)
					AppliedBounceAfterDisposal = true;
				else
					base.Bounces = value;
			}
		}
	}

	[Theory]
	[InlineData("Collection")]
	[InlineData("Ancestor")]
	[InlineData("HiddenAncestor")]
	[InlineData("TransparentAncestor")]
	public async Task DeferredCollectionItemsRemapAncestorAccessibilityRole(string exclusion)
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(static handlers =>
			handlers.AddHandler<Border>(static _ => new CountingBorderHandler())));

		var collection = new CollectionView
		{
			ItemTemplate = new DataTemplate(() => new Button { Text = "Child action", HeightRequest = 44 }),
		};
		var layout = new Grid { collection };
		var border = new Border { Content = layout, HeightRequest = 120, WidthRequest = 120 };
		SemanticProperties.SetDescription(border, "Actions");

		void SetExcluded(bool value)
		{
			switch (exclusion)
			{
				case "HiddenAncestor":
					layout.IsVisible = !value;
					break;
				case "TransparentAncestor":
					layout.Opacity = value ? 0 : 1;
					break;
				default:
					AutomationProperties.SetExcludedWithChildren(exclusion == "Ancestor" ? layout : collection, value);
					break;
			}
		}

		await CreateHandlerAndAddToWindow<CountingBorderHandler>(border, async handler =>
		{
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			collection.ItemsSource = new[] { "Action" };

			await AssertEventually(() => !handler.PlatformView.IsAccessibilityElement &&
				handler.PlatformView.ShouldGroupAccessibilityChildren, timeout: 5000);
			var native = Assert.IsAssignableFrom<Microsoft.Maui.Controls.Handlers.Items.MauiCollectionView>(collection.Handler?.PlatformView);
			native.LayoutSubviews();
			int count = handler.SemanticsUpdates;
			native.LayoutSubviews();
			native.LayoutSubviews();
			Assert.Equal(count, handler.SemanticsUpdates);

			collection.ItemsSource = Array.Empty<string>();
			await AssertEventually(() => handler.PlatformView.IsAccessibilityElement &&
				!handler.PlatformView.ShouldGroupAccessibilityChildren, timeout: 5000);

			SetExcluded(true);
			collection.ItemsSource = new[] { "Action" };
			native.LayoutSubviews();
			count = handler.SemanticsUpdates;
			native.InvalidateAccessibilityContent();
			native.LayoutSubviews();
			Assert.Equal(count, handler.SemanticsUpdates);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			using (Microsoft.Maui.Platform.SemanticExtensions.BeginContentRoleRefresh())
			{
				native.InvalidateAccessibilityContent();
				native.LayoutSubviews();
			}
			Assert.Equal(count, handler.SemanticsUpdates);

			SetExcluded(false);
			await AssertEventually(() => !handler.PlatformView.IsAccessibilityElement &&
				handler.PlatformView.ShouldGroupAccessibilityChildren, timeout: 5000);
		});
	}

#pragma warning disable CS0618 // The legacy collection handler still implements supplementary views.
	[Theory]
	[InlineData("LegacyGroup")]
	[InlineData("Group")]
	[InlineData("Header")]
	public Task RebindingRetainedSupplementaryContentRefreshesAncestorRole(string kind) =>
		InvokeOnMainThreadAsync(() =>
		{
			bool grouped = kind != "Header";
			var collection = new CollectionView
			{
				IsGrouped = grouped,
				ItemsSource = grouped ? new[] { new[] { "Item" } } : null,
			};
			var legacy = kind == "LegacyGroup" ? CreateHandler<Items.CollectionViewHandler>(collection) : null;
			var current = legacy is null ? CreateHandler<Items2.CollectionViewHandler2>(collection) : null;
			using UICollectionViewCell cell = legacy is not null
				? new Items.VerticalSupplementaryView(CGRect.Empty)
				: new Items2.VerticalSupplementaryView2(CGRect.Empty);
			using var probe = new RetainedSupplementaryCollectionView(cell);
			// This collection has no UIKit data source; expose the retained cell's native content explicitly.
			using var elementsKey = new NSString("accessibilityElements");
			using var elements = NSArray.FromNSObjects(cell.ContentView);
			probe.SetValueForKey(elements, elementsKey);
			var host = new ContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(host, "Actions");
			var handler = CreateHandler<CountingContentViewHandler>(host);
			handler.PlatformView.AddSubview(probe);
			probe.AddSubview(cell);
			probe.LayoutSubviews();
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			using var index = NSIndexPath.FromItemSection(0, 0);
			foreach (bool accessible in new[] { true, false, true })
			{
				var button = accessible ? new Button { Text = "Header action" } : null;
				if (grouped)
					collection.GroupHeaderTemplate = new DataTemplate(() => (View?)button ?? new BoxView());
				else
					collection.Header = (View?)button ?? new BoxView();

				var rebound = legacy is not null
					? legacy.Controller.GetViewForSupplementaryElement(probe, UICollectionElementKindSectionKey.Header, index)
					: current!.Controller.GetViewForSupplementaryElement(probe, UICollectionElementKindSectionKey.Header, index);
				Assert.Same(cell, rebound);
				Assert.Same(probe, cell.Superview);
				if (button is not null)
					Assert.True(Assert.IsAssignableFrom<UIView>(button.Handler?.PlatformView).IsAccessibilityElement);

				// Only the supplementary callback should queue a refresh on this collection.
				probe.LayoutSubviews();
				Assert.Equal(!accessible, handler.PlatformView.IsAccessibilityElement);
				Assert.Equal(accessible, handler.PlatformView.ShouldGroupAccessibilityChildren);
			}
		});
#pragma warning restore CS0618

	sealed class RetainedSupplementaryCollectionView(UICollectionReusableView cell)
		: Items.MauiCollectionView(CGRect.Empty, new UICollectionViewFlowLayout())
	{
		public override NSObject DequeueReusableSupplementaryView(NSString elementKind, NSString reuseIdentifier, NSIndexPath indexPath) => cell;
	}

	sealed class CountingBorderHandler : BorderHandler
	{
		public int SemanticsUpdates { get; private set; }

		public CountingBorderHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IBorderView, IBorderHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IBorderView, IBorderHandler>(Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), (handler, _) => ((CountingBorderHandler)handler).SemanticsUpdates++);
			return mapper;
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ExplicitAccessibilityRoleSurvivesSemanticsRemapping(bool include)
	{
		var view = new ContentView { Content = new Button { Text = "Child action" } };
		SemanticProperties.SetDescription(view, "Actions");
		var handler = await CreateHandlerAsync<ContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			AutomationProperties.SetIsInAccessibleTree(view, include);
			Assert.Equal(include, handler.PlatformView.IsAccessibilityElement);
			SemanticProperties.SetHint(view, "Choose an action");
			Assert.Equal(include, handler.PlatformView.IsAccessibilityElement);
			view.Content = new BoxView();
			Assert.Equal(include, handler.PlatformView.IsAccessibilityElement);
			view.ClearValue(AutomationProperties.IsInAccessibleTreeProperty);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			view.Content = new Button { Text = "Another child action" };
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	[Fact]
	public Task ReplacedAutomationRoleMappingDoesNotRetainApplicationCallback() =>
		InvokeOnMainThreadAsync(() =>
		{
			var originalMapper = ViewHandler.ViewMapper;
			var originalRole = Microsoft.Maui.Platform.SemanticExtensions.DefaultAutomationRoleMapping;
			try
			{
				var mapper = new PropertyMapper<IView, IViewHandler>();
				ViewHandler.ViewMapper = mapper;
				var callback = RemapThenReplaceAutomationRole(mapper);

				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();

				Assert.False(callback.IsAlive);
				GC.KeepAlive(mapper);
			}
			finally
			{
				ViewHandler.ViewMapper = originalMapper;
				Microsoft.Maui.Platform.SemanticExtensions.DefaultAutomationRoleMapping = originalRole;
			}
		});

	[MethodImpl(MethodImplOptions.NoInlining)]
	static WeakReference RemapThenReplaceAutomationRole(PropertyMapper<IView, IViewHandler> mapper)
	{
		var captured = new object();
		var key = AutomationProperties.IsInAccessibleTreeProperty.PropertyName;
		mapper.Add(key, (_, _) => GC.KeepAlive(captured));
		Microsoft.Maui.Controls.Element.RemapForControls();
		var identity = Microsoft.Maui.Platform.SemanticExtensions.DefaultAutomationRoleMapping;
		Assert.NotNull(identity);
		Assert.True(identity.TryGetTarget(out var registered));
		Assert.Same(mapper.GetProperty(key), registered);
		mapper.Add(key, static (_, _) => { });
		return new WeakReference(captured);
	}

	[Fact]
	public async Task PreconfiguredAccessibilityRoleDoesNotBecomeTheNativeDefault()
	{
		var view = new ContentView { Content = new Button { Text = "Child action" } };
		AutomationProperties.SetIsInAccessibleTree(view, true);
		var handler = await CreateHandlerAsync<ContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			SemanticProperties.SetDescription(view, "Actions");
			view.ClearValue(AutomationProperties.IsInAccessibleTreeProperty);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	[Fact]
	public async Task AccessibilityActivateInvokesBorderTap()
	{
		var border = new Border { Content = new Label { Text = "Action" } };
		SemanticProperties.SetDescription(border, "Action");
		var tap = new TapGestureRecognizer();
		int taps = 0;
		tap.Tapped += (sender, _) =>
		{
			Assert.Same(border, sender);
			taps++;
		};
		border.GestureRecognizers.Add(tap);

		var handler = await CreateHandlerAsync<BorderHandler>(border);
		await InvokeOnMainThreadAsync(() =>
		{
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.AccessibilityActivate());
			Assert.Equal(1, taps);
		});
	}

	[Fact]
	public Task ReusedBorderHandlerKeepsReplacementAccessibilityActivation() =>
		InvokeOnMainThreadAsync(() =>
		{
			int originalTaps = 0;
			int replacementTaps = 0;
			var original = CreateBorder("Original", () => originalTaps++);
			var replacement = CreateBorder("Replacement", () => replacementTaps++);
			var handler = CreateHandler<BorderHandler>(original);
			var native = handler.PlatformView;
			Assert.NotNull(native.AccessibilityActivateCallback);

			handler.SetVirtualView(replacement);

			Assert.Same(native, handler.PlatformView);
			Assert.Null(original.Handler);
			Assert.NotNull(native.AccessibilityActivateCallback);
			Assert.True(native.AccessibilityActivate());
			Assert.Equal(0, originalTaps);
			Assert.Equal(1, replacementTaps);

			static Border CreateBorder(string description, Action onTap)
			{
				var border = new Border { Content = new BoxView() };
				SemanticProperties.SetDescription(border, description);
				var tap = new TapGestureRecognizer();
				tap.Tapped += (_, _) => onTap();
				border.GestureRecognizers.Add(tap);
				return border;
			}
		});

	[Theory]
	[InlineData("Eligible", true)]
	[InlineData("Ineligible", false)]
	[InlineData("Empty", false)]
	[InlineData("NestedArraysWithLateEmptyProvider", false)]
	[InlineData("NestedArraysWithLateAction", true)]
	[InlineData("NestedArraysWithRepeatedProvider", false)]
	[InlineData("Indexed", true)]
	[InlineData("IndexedEmpty", false)]
	[InlineData("IndexedIneligible", false)]
	[InlineData("IndexedLater", true)]
	[InlineData("IndexedAtBudget", false)]
	[InlineData("IndexedBeyondBudget", true)]
	[InlineData("IndexedDecorativeBeyondBudget", false)]
	[InlineData("IndexedLargeDecorative", false)]
	[InlineData("IndexedUninspectedAction", true)]
	[InlineData("IndexedInvalidCount", true)]
	public async Task ContentRoleRecognizesExplicitNativeAccessibilityElements(string mode, bool hasAccessibleChild)
	{
		var child = new BoxView { AutomationId = mode };
		var parent = new Border { Content = child };
		SemanticProperties.SetDescription(parent, "Chart");
		var childHandler = await CreateHandlerAsync<NativeAccessibilityContainerHandler>(child);
		var parentHandler = await CreateHandlerAsync<BorderHandler>(parent);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Same(childHandler, child.Handler);
			int expectedReads = mode switch
			{
				"IndexedAtBudget" => 512,
				"IndexedBeyondBudget" => 514,
				"IndexedDecorativeBeyondBudget" => 513,
				"IndexedLargeDecorative" => 1025,
				"IndexedUninspectedAction" => 4096,
				_ => 0,
			};
			if (expectedReads > 0)
			{
				var indexed = Assert.IsType<IndexedAccessibilityContainer>(childHandler.PlatformView);
				indexed.IndexedEntryReads = 0;
				parentHandler.UpdateValue(nameof(IView.Semantics));
				Assert.Equal(expectedReads, indexed.IndexedEntryReads);
			}
			Assert.False(childHandler.PlatformView.IsAccessibilityElement);
			Assert.Equal(mode is "Empty" or "IndexedEmpty" or "IndexedInvalidCount",
				childHandler.PlatformView.Subviews.Length != 0);
			Assert.Equal(!hasAccessibleChild, parentHandler.PlatformView.IsAccessibilityElement);
			Assert.Equal(hasAccessibleChild, parentHandler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	[Theory]
	[InlineData("Eligible", true)]
	[InlineData("Ineligible", false)]
	[InlineData("Indexed", true)]
	[InlineData("IndexedIneligible", false)]
	public Task ContentRoleRecognizesNativeOnlyAccessibilityProvider(string mode, bool hasAccessibleChild) =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView { AutomationId = mode };
			SemanticProperties.SetDescription(host, "Chart");

			var handler = CreateHandler<NativeAccessibilityContainerHandler>(host);

			Assert.Null(((IContentView)host).PresentedContent);
			Assert.Equal(!hasAccessibleChild, handler.PlatformView.IsAccessibilityElement);
			Assert.Equal(hasAccessibleChild, handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task ContentRoleUsesNewerAutomationValueFromIndexedProvider() =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView { AutomationId = "Indexed" };
			SemanticProperties.SetDescription(host, "Chart");
			var handler = CreateHandler<NativeAccessibilityContainerHandler>(host);
			var native = Assert.IsType<IndexedAccessibilityContainer>(handler.PlatformView);
			Assert.True(native.ShouldGroupAccessibilityChildren);

			native.OnIndexedCount = () => AutomationProperties.SetIsInAccessibleTree(host, true);
			handler.UpdateValue(nameof(IView.Semantics));

			Assert.True(native.IsAccessibilityElement);
			Assert.False(native.ShouldGroupAccessibilityChildren);

			// An explicit leaf already decides the role; no provider callback is needed.
			native.OnIndexedCount = () => Assert.Fail("Explicit leaf role should bypass the indexed provider.");
			handler.UpdateValue(nameof(IView.Semantics));
			native.OnIndexedCount = null;
		});

	[Theory]
	[InlineData("IndexedEmpty", false)]
	[InlineData("IndexedEmpty", true)]
	[InlineData("Indexed", false)]
	[InlineData("Indexed", true)]
	public Task ExplicitAccessibilityArrayCanBeClearedByIndexedProviderCallback(string providerMode, bool keepLaterEntry) =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Chart");
			using var nativeHost = new MutableExplicitAccessibilityHost();
			using var provider = new IndexedAccessibilityContainer(providerMode);
			using var laterEntry = new UIAccessibilityElement(nativeHost)
			{
				AccessibilityLabel = "Later entry",
				IsAccessibilityElement = true,
			};
			using var elements = new Foundation.NSMutableArray();
			elements.Add(provider);
			elements.Add(laterEntry);
			nativeHost.Entries = elements;
			provider.OnIndexedCount = () =>
			{
				elements.RemoveAllObjects();
				if (keepLaterEntry)
					elements.Add(laterEntry);
			};

			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

			Assert.Equal((nuint)(keepLaterEntry ? 1 : 0), elements.Count);
			Assert.Equal(!keepLaterEntry, nativeHost.IsAccessibilityElement);
			Assert.Equal(keepLaterEntry, nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ExplicitAccessibilityArrayIncludesEntriesAppendedByIndexedProvider(bool accessible) =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Chart");
			using var nativeHost = new MutableExplicitAccessibilityHost();
			using var entries = new NSMutableArray();
			using var provider = new IndexedAccessibilityContainer("IndexedEmpty");
			using var appended = new UIAccessibilityElement(nativeHost) { IsAccessibilityElement = accessible };
			entries.Add(provider);
			nativeHost.Entries = entries;
			provider.OnIndexedCount = () => entries.Add(appended);

			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

			Assert.Equal((nuint)2, entries.Count);
			Assert.Equal(!accessible, nativeHost.IsAccessibilityElement);
			Assert.Equal(accessible, nativeHost.ShouldGroupAccessibilityChildren);
		});

	sealed class MutableExplicitAccessibilityHost : UIView
	{
		public Foundation.NSMutableArray Entries { get; set; } = null!;

		[Foundation.Export("accessibilityElements")]
		public Foundation.NSArray GetExplicitEntries() => Entries;
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ExplicitAccessibilityArrayCanBeReplacedByIndexedProviderCallback(bool replacementIsAccessible) =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Chart");
			using var nativeHost = new MutableExplicitAccessibilityHost();
			using var original = new NSMutableArray();
			using var replacement = new NSMutableArray();
			using var provider = new IndexedAccessibilityContainer(replacementIsAccessible ? "IndexedEmpty" : "Indexed");
			using var entry = new UIButton { IsAccessibilityElement = true };
			original.Add(provider);
			if (replacementIsAccessible)
				replacement.Add(entry);
			nativeHost.Entries = original;
			provider.OnIndexedCount = () => nativeHost.Entries = replacement;

			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

			Assert.Same(replacement, nativeHost.Entries);
			Assert.Equal((nuint)1, original.Count);
			Assert.Equal(!replacementIsAccessible, nativeHost.IsAccessibilityElement);
			Assert.Equal(replacementIsAccessible, nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task ExplicitAccessibilityArrayCanBeReplacedByRoleGetter(bool originalIsAccessible) =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Chart");
			using var nativeHost = new MutableExplicitAccessibilityHost();
			using var original = new NSMutableArray();
			using var replacement = new NSMutableArray();
			using var entry = new AccessibilityRoleCallbackView { Role = originalIsAccessible };
			using var replacementAction = new UIAccessibilityElement(nativeHost) { IsAccessibilityElement = true };
			original.Add(entry);
			if (!originalIsAccessible)
				replacement.Add(replacementAction);
			nativeHost.Entries = original;
			entry.OnRoleRead = () => nativeHost.Entries = replacement;

			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

			Assert.Same(replacement, nativeHost.Entries);
			Assert.Equal(originalIsAccessible, nativeHost.IsAccessibilityElement);
			Assert.Equal(!originalIsAccessible, nativeHost.ShouldGroupAccessibilityChildren);
		});

	sealed class AccessibilityRoleCallbackView : UIView
	{
		public Action? OnRoleRead { get; set; }
		public bool Role { get; init; } = true;

		public override bool IsAccessibilityElement
		{
			get
			{
				OnRoleRead?.Invoke();
				return Role;
			}
			set => base.IsAccessibilityElement = value;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task SubviewRoleGetterCanPromoteAnEarlierSibling(bool hidePositiveLeaf) =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Actions");
			using var nativeHost = new UIView();
			using var sibling = new UIView { IsAccessibilityElement = false };
			using var child = new AccessibilityRoleCallbackView { Role = hidePositiveLeaf };
			nativeHost.AddSubview(sibling);
			nativeHost.AddSubview(child);
			child.OnRoleRead = () =>
			{
				child.OnRoleRead = null;
				sibling.IsAccessibilityElement = true;
				if (hidePositiveLeaf)
					child.Hidden = true;
			};

			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

			Assert.True(sibling.IsAccessibilityElement);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task SubviewHiddenByItsRoleGetterDoesNotSuppressHostFallback() =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Actions");
			using var nativeHost = new UIView();
			using var child = new AccessibilityRoleCallbackView();
			nativeHost.AddSubview(child);
			child.OnRoleRead = () => child.Hidden = true;

			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

			Assert.True(child.Hidden);
			Assert.True(nativeHost.IsAccessibilityElement);
			Assert.False(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData("HideSelf")]
	[InlineData("HideAncestor")]
	[InlineData("DetachAncestor")]
	[InlineData("ReparentAncestor")]
	public Task DeferredProviderThatInvalidatesItsBranchDoesNotSuppressHostFallback(string mutation) =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Actions");
			using var nativeHost = new UIView();
			using var destination = new UIView();
			var wrappers = new UIView[34];
			using var provider = new IndexedAccessibilityContainer("Indexed");
			try
			{
				UIView parent = nativeHost;
				for (int i = 0; i < wrappers.Length; i++)
				{
					var wrapper = wrappers[i] = new UIView();
					parent.AddSubview(wrapper);
					parent = wrapper;
				}
				parent.AddSubview(provider);
				provider.OnIndexedCount = mutation switch
				{
					"HideSelf" => () => provider.Hidden = true,
					"HideAncestor" => () => parent.Hidden = true,
					"DetachAncestor" => parent.RemoveFromSuperview,
					_ => () => destination.AddSubview(parent),
				};

				Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

				Assert.True(mutation switch
				{
					"HideSelf" => provider.Hidden,
					"HideAncestor" => parent.Hidden,
					"DetachAncestor" => parent.Superview is null,
					_ => ReferenceEquals(parent.Superview, destination),
				});
				Assert.True(nativeHost.IsAccessibilityElement);
				Assert.False(nativeHost.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				foreach (var wrapper in wrappers)
					wrapper?.Dispose();
			}
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task SubviewRemovedByIndexedProviderCallbackDoesNotCountAsAnAccessibleChild(bool removeProviderItself) =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Chart");
			using var nativeHost = new UIView();
			using var provider = new IndexedAccessibilityContainer(removeProviderItself ? "Indexed" : "IndexedEmpty")
			{
				IsAccessibilityElement = false,
			};
			using var action = new UIButton { IsAccessibilityElement = true };
			nativeHost.AddSubview(provider);
			if (!removeProviderItself)
				nativeHost.AddSubview(action);
			var removed = removeProviderItself ? (UIView)provider : action;
			provider.OnIndexedCount = removed.RemoveFromSuperview;

			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

			Assert.Null(removed.Superview);
			Assert.True(nativeHost.IsAccessibilityElement);
			Assert.False(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task SubviewAddedByIndexedProviderCallbackRemainsAccessible(bool replaceSibling) =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Actions");
			using var nativeHost = new UIView();
			using var provider = new IndexedAccessibilityContainer("IndexedEmpty");
			using var decoration = new UIView { IsAccessibilityElement = false };
			using var button = new UIButton { IsAccessibilityElement = true };
			nativeHost.AddSubview(provider);
			if (replaceSibling)
				nativeHost.AddSubview(decoration);
			provider.OnIndexedCount = () =>
			{
				if (replaceSibling)
					decoration.RemoveFromSuperview();
				nativeHost.AddSubview(button);
			};

			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

			Assert.Same(nativeHost, button.Superview);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ViewMadeAccessibleByIndexedProviderCallbackRemainsAccessible(bool promoteProvider) =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Actions");
			using var nativeHost = new UIView();
			using var sibling = new UIView { IsAccessibilityElement = false };
			using var provider = new IndexedAccessibilityContainer("IndexedEmpty") { IsAccessibilityElement = false };
			if (!promoteProvider)
				nativeHost.AddSubview(sibling);
			nativeHost.AddSubview(provider);
			var promoted = promoteProvider ? provider : sibling;
			provider.OnIndexedCount = () => promoted.IsAccessibilityElement = true;

			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

			Assert.True(promoted.IsAccessibilityElement);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData("Hidden")]
	[InlineData("Transparent")]
	[InlineData("Excluded")]
	public Task SubviewMadeInaccessibleByIndexedProviderCallbackDoesNotCountAsAnAccessibleChild(string change) =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Chart");
			using var nativeHost = new UIView();
			using var provider = new IndexedAccessibilityContainer("Indexed") { IsAccessibilityElement = false };
			nativeHost.AddSubview(provider);
			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);

			provider.OnIndexedCount = () =>
			{
				switch (change)
				{
					case "Hidden": provider.Hidden = true; break;
					case "Transparent": provider.Alpha = 0; break;
					case "Excluded": provider.AccessibilityElementsHidden = true; break;
				}
			};

			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

			Assert.True(nativeHost.IsAccessibilityElement);
			Assert.False(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task IndexedTraversalStopsWhenNestedProviderShrinksOuterProvider(bool removedEntryIsAccessible) =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Chart");
			using var nativeHost = new UIView();
			using var entries = new NSMutableArray();
			using var outer = new MutableIndexedAccessibilityHost(entries);
			using var nested = new IndexedAccessibilityContainer(removedEntryIsAccessible ? "Indexed" : "IndexedEmpty")
			{
				IsAccessibilityElement = false,
			};
			using var action = new UIButton { IsAccessibilityElement = true };
			entries.Add(nested);
			entries.Add(action);
			nativeHost.AddSubview(outer);
			nested.OnIndexedCount = entries.RemoveAllObjects;

			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

			Assert.Equal((nuint)0, entries.Count);
			Assert.Equal(1, outer.IndexedEntryReads);
			Assert.True(nativeHost.IsAccessibilityElement);
			Assert.False(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task IndexedTraversalIncludesAnEntryAppendedByNestedProvider() =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Chart");
			using var nativeHost = new UIView();
			using var entries = new NSMutableArray();
			using var outer = new MutableIndexedAccessibilityHost(entries);
			using var nested = new IndexedAccessibilityContainer("IndexedEmpty");
			using var action = new UIButton { IsAccessibilityElement = true };
			entries.Add(nested);
			nativeHost.AddSubview(outer);
			nested.OnIndexedCount = () => entries.Add(action);

			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

			Assert.Equal((nuint)2, entries.Count);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task IndexedTraversalRechecksEntryReplacedByNestedProvider(bool replacementIsAccessible) =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Chart");
			using var nativeHost = new UIView();
			using var entries = new NSMutableArray();
			using var outer = new MutableIndexedAccessibilityHost(entries);
			using var nested = new IndexedAccessibilityContainer(replacementIsAccessible ? "IndexedEmpty" : "Indexed")
			{
				IsAccessibilityElement = false,
			};
			using var replacement = new UIView
			{
				IsAccessibilityElement = replacementIsAccessible,
				Hidden = !replacementIsAccessible,
			};
			entries.Add(nested);
			nativeHost.AddSubview(outer);
			nested.OnIndexedCount = () =>
			{
				entries.RemoveAllObjects();
				entries.Add(replacement);
			};

			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

			Assert.Same(replacement, entries.GetItem<NSObject>(0));
			Assert.Equal(!replacementIsAccessible, nativeHost.IsAccessibilityElement);
			Assert.Equal(replacementIsAccessible, nativeHost.ShouldGroupAccessibilityChildren);
		});

	sealed class MutableIndexedAccessibilityHost : UIView
	{
		readonly NSMutableArray _entries;

		public MutableIndexedAccessibilityHost(NSMutableArray entries) => _entries = entries;

		public int IndexedEntryReads { get; private set; }

		[Export("accessibilityElementCount")]
		public nint GetIndexedAccessibilityCount() => (nint)_entries.Count;

		[Export("accessibilityElementAtIndex:")]
		public NSObject? GetIndexedAccessibilityElement(nint index)
		{
			IndexedEntryReads++;
			return (nuint)index < _entries.Count ? _entries.GetItem<NSObject>((nuint)index) : null;
		}
	}

	[Theory]
	[InlineData(true, 0)]
	[InlineData(false, 1)]
	public Task IndexedTraversalStopsWhenProviderDisposesItsWrapper(bool disposeDuringCount, int expectedReads) =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView();
			SemanticProperties.SetDescription(host, "Chart");
			using var nativeHost = new UIView();
			using var provider = new IndexedAccessibilityContainer("IndexedBeyondBudget");
			// The superview retains the native object so the test never calls a deallocated receiver.
			nativeHost.AddSubview(provider);
			if (disposeDuringCount)
				provider.OnIndexedCount = provider.Dispose;
			else
				provider.OnIndexedEntry = provider.Dispose;

			Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(nativeHost, (IView)host);

			Assert.Equal(IntPtr.Zero, provider.Handle);
			Assert.Equal(expectedReads, provider.IndexedEntryReads);
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task ContentRoleVisitsIndexedProviderOnceWhenItReferencesItself() =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new BoxView { AutomationId = "IndexedCycle" };
			var childHandler = CreateHandler<NativeAccessibilityContainerHandler>(child);
			var indexed = Assert.IsType<IndexedAccessibilityContainer>(childHandler.PlatformView);
			var parent = new Border { Content = child };
			SemanticProperties.SetDescription(parent, "Chart");
			var parentHandler = CreateHandler<BorderHandler>(parent);

			indexed.CycleEntryReads = 0;
			parentHandler.UpdateValue(nameof(IView.Semantics));

			Assert.Equal(1, indexed.CycleEntryReads);
			Assert.False(parentHandler.PlatformView.IsAccessibilityElement);
			Assert.True(parentHandler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(DecorationWrapper.None)]
	[InlineData(DecorationWrapper.ContentView)]
	[InlineData(DecorationWrapper.Border)]
	[InlineData(DecorationWrapper.Grid)]
	[InlineData(DecorationWrapper.GridWithBorder)]
	[InlineData(DecorationWrapper.BorderWithGrid)]
	[InlineData(DecorationWrapper.GridWithBorderWithGrid)]
	public Task DecorativeLayoutMutationRefreshesAncestorAccessibilityProvider(DecorationWrapper wrapper) =>
		InvokeOnMainThreadAsync(() =>
		{
			var layout = new VerticalStackLayout();
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Items");
			var nativeHost = CreateHandler<ChildDependentContentViewHandler>(host).PlatformView;
			var provider = Assert.IsType<ChildDependentContentView>(nativeHost);
			Assert.True(provider.IsAccessibilityElement);
			Assert.Equal((nint)0, provider.GetIndexedAccessibilityCount());

			var decoration = WrapDecoration(new BoxView(), wrapper);
			layout.Add(decoration);

			Assert.False(((UIView)decoration.Handler!.PlatformView!).IsAccessibilityElement);
			Assert.Equal((nint)1, provider.GetIndexedAccessibilityCount());
			Assert.False(provider.IsAccessibilityElement);
			Assert.True(provider.ShouldGroupAccessibilityChildren);

			layout.Remove(decoration);

			Assert.Equal((nint)0, provider.GetIndexedAccessibilityCount());
			Assert.True(provider.IsAccessibilityElement);
			Assert.False(provider.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(nameof(IView.Visibility))]
	[InlineData(nameof(IView.Opacity))]
	[InlineData(Microsoft.Maui.Platform.SemanticExtensions.ExcludedWithChildrenPropertyName)]
	public Task DecorativeLayoutStateRefreshesAncestorAccessibilityProvider(string property) =>
		InvokeOnMainThreadAsync(() =>
		{
			var decoration = new BoxView();
			var host = new ContentView { Content = new VerticalStackLayout { decoration } };
			SemanticProperties.SetDescription(host, "Items");
			var provider = Assert.IsType<ChildDependentContentView>(
				CreateHandler<ChildDependentContentViewHandler>(host).PlatformView);

			Assert.Equal((nint)1, provider.GetIndexedAccessibilityCount());
			Assert.False(provider.IsAccessibilityElement);
			Assert.True(provider.ShouldGroupAccessibilityChildren);

			if (property == nameof(IView.Opacity))
				decoration.Opacity = 0.5;
			else if (property == nameof(IView.Visibility))
				decoration.IsVisible = false;
			else
				AutomationProperties.SetExcludedWithChildren(decoration, true);

			Assert.Equal((nint)0, provider.GetIndexedAccessibilityCount());
			Assert.True(provider.IsAccessibilityElement);
			Assert.False(provider.ShouldGroupAccessibilityChildren);

			if (property == nameof(IView.Opacity))
				decoration.Opacity = 1;
			else if (property == nameof(IView.Visibility))
				decoration.IsVisible = true;
			else
				AutomationProperties.SetExcludedWithChildren(decoration, false);

			Assert.Equal((nint)1, provider.GetIndexedAccessibilityCount());
			Assert.False(provider.IsAccessibilityElement);
			Assert.True(provider.ShouldGroupAccessibilityChildren);
		});

	sealed class ChildDependentContentViewHandler : ContentViewHandler
	{
		protected override Microsoft.Maui.Platform.ContentView CreatePlatformView() =>
			new ChildDependentContentView { CrossPlatformLayout = VirtualView };
	}

	[Fact]
	public Task PositiveOpacityRefreshesOwnIndexedAccessibilityProvider() =>
		InvokeOnMainThreadAsync(() =>
		{
			var decoration = new BoxView { AutomationId = "IndexedByOpacity" };
			var provider = Assert.IsType<IndexedAccessibilityContainer>(
				CreateHandler<NativeAccessibilityContainerHandler>(decoration).PlatformView);
			var host = new Border { Content = decoration };
			SemanticProperties.SetDescription(host, "Actions");
			var nativeHost = CreateHandler<BorderHandler>(host).PlatformView;

			Assert.Equal((nint)1, provider.GetIndexedAccessibilityCount());
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);

			decoration.Opacity = 0.5;
			Assert.True(provider.Alpha > 0);
			Assert.Equal((nint)0, provider.GetIndexedAccessibilityCount());
			Assert.True(nativeHost.IsAccessibilityElement);
			Assert.False(nativeHost.ShouldGroupAccessibilityChildren);

			decoration.Opacity = 0.75;
			Assert.Equal((nint)1, provider.GetIndexedAccessibilityCount());
			Assert.False(nativeHost.IsAccessibilityElement);
			Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task AccessibleLeafLabelRefreshesAncestorAccessibilityProvider(bool useRenderer) =>
		InvokeOnMainThreadAsync(() =>
		{
			View action = useRenderer ? new BoxView() : new Button { Text = "Action" };
			SemanticProperties.SetDescription(action, "Show");
			if (action is BoxView box)
				CreateHandler<CallbackExcludingRenderer>(box);
			var host = new ContentView { Content = new VerticalStackLayout { action } };
			SemanticProperties.SetDescription(host, "Items");
			var provider = Assert.IsType<ChildDependentContentView>(
				CreateHandler<ChildDependentContentViewHandler>(host).PlatformView);
			provider.RequiredChildLabel = "Show";
			host.Handler!.UpdateValue(nameof(IView.Semantics));
			var actionHandler = Assert.IsAssignableFrom<IViewHandler>(action.Handler);
			var nativeAction = Assert.IsAssignableFrom<UIView>(actionHandler.PlatformView);
			Assert.True(Microsoft.Maui.Platform.SemanticExtensions.IsAccessibleLeaf(actionHandler, nativeAction));
			Assert.Equal((nint)1, provider.GetIndexedAccessibilityCount());
			Assert.False(provider.IsAccessibilityElement);

			SemanticProperties.SetDescription(action, "Hide");
			Assert.Equal("Hide", nativeAction.AccessibilityLabel);
			Assert.True(Microsoft.Maui.Platform.SemanticExtensions.IsAccessibleLeaf(actionHandler, nativeAction));
			Assert.Equal((nint)0, provider.GetIndexedAccessibilityCount());
			Assert.True(provider.IsAccessibilityElement);
			Assert.False(provider.ShouldGroupAccessibilityChildren);

			SemanticProperties.SetDescription(action, "Show");
			Assert.Equal((nint)1, provider.GetIndexedAccessibilityCount());
			Assert.False(provider.IsAccessibilityElement);
			Assert.True(provider.ShouldGroupAccessibilityChildren);
		});

	sealed class ChildDependentContentView : Microsoft.Maui.Platform.ContentView
	{
		readonly UIAccessibilityElement _action;

		public ChildDependentContentView() =>
			_action = new UIAccessibilityElement(this) { AccessibilityLabel = "Action", IsAccessibilityElement = true };

		public string? RequiredChildLabel { get; set; }

		[Foundation.Export("accessibilityElementCount")]
		public nint GetIndexedAccessibilityCount() =>
			Subviews is [LayoutView layout] && layout.Subviews is [{ Hidden: false, AccessibilityElementsHidden: false } child] && child.Alpha > 0.5
				&& (RequiredChildLabel is null || child.AccessibilityLabel == RequiredChildLabel
					|| child.Subviews is [UILabel label] && label.AccessibilityLabel == RequiredChildLabel) ? 1 : 0;

		[Foundation.Export("accessibilityElementAtIndex:")]
		public Foundation.NSObject? GetIndexedAccessibilityElement(nint index) =>
			index == 0 && GetIndexedAccessibilityCount() == 1 ? _action : null;
	}

	sealed class NativeAccessibilityContainerHandler : ViewHandler<IView, UIView>
	{
		public NativeAccessibilityContainerHandler() : base(ViewMapper)
		{
		}

		protected override UIView CreatePlatformView()
		{
			if (VirtualView?.AutomationId is "Indexed" or "IndexedByOpacity" or "IndexedEmpty" or "IndexedIneligible" or "IndexedLater"
				or "IndexedAtBudget" or "IndexedBeyondBudget" or "IndexedDecorativeBeyondBudget"
				or "IndexedLargeDecorative" or "IndexedUninspectedAction" or "IndexedInvalidCount" or "IndexedCycle")
				return new IndexedAccessibilityContainer(VirtualView.AutomationId);

			var view = new UIView();
			using var key = new Foundation.NSString("accessibilityElements");
			if (VirtualView?.AutomationId is "NestedArraysWithLateEmptyProvider" or "NestedArraysWithLateAction" or "NestedArraysWithRepeatedProvider")
			{
				bool endsWithAction = VirtualView.AutomationId == "NestedArraysWithLateAction";
				var providers = new Foundation.NSObject[endsWithAction ? 513 : 512];
				using var decorative = new UIView { Hidden = true };
				using var emptyElements = Foundation.NSArray.FromNSObjects(Array.Empty<Foundation.NSObject>());
				using var decorativeElements = Foundation.NSArray.FromNSObjects(decorative);
				var prefixElements = endsWithAction ? emptyElements : decorativeElements;
				for (int i = 0; i < providers.Length - 1; i++)
				{
					var provider = new UIView { IsAccessibilityElement = false };
					provider.SetValueForKey(prefixElements, key);
					providers[i] = provider;
				}

				if (VirtualView.AutomationId == "NestedArraysWithRepeatedProvider")
					providers[^1] = providers[0];
				else
				{
					var finalProvider = new UIView { IsAccessibilityElement = false };
					using var action = endsWithAction ? new UIButton { IsAccessibilityElement = true } : null;
					using var actionElements = action is null ? null : Foundation.NSArray.FromNSObjects(action);
					finalProvider.SetValueForKey(actionElements ?? emptyElements, key);
					providers[^1] = finalProvider;
				}

				using var nested = Foundation.NSArray.FromNSObjects(providers);
				view.SetValueForKey(nested, key);
				return view;
			}

			using var entry = new UIAccessibilityElement(view)
			{
				AccessibilityLabel = "Chart segment",
				IsAccessibilityElement = VirtualView?.AutomationId == "Eligible",
			};
			bool empty = VirtualView?.AutomationId == "Empty";
			if (empty)
				view.AddSubview(new UILabel { Text = "Suppressed", IsAccessibilityElement = true });
			using var elements = empty ? Foundation.NSArray.FromNSObjects(Array.Empty<Foundation.NSObject>())
				: Foundation.NSArray.FromNSObjects(entry);
			view.SetValueForKey(elements, key);
			return view;
		}
	}

	sealed class IndexedAccessibilityContainer : UIView
	{
		readonly Foundation.NSObject? _entry;
		readonly UIAccessibilityElement? _laterEntry;
		readonly bool _invalidCount;
		readonly bool _cycle;
		readonly bool _dependsOnOpacity;
		readonly int _budgetTestCount;

		public int CycleEntryReads { get; set; }
		public int IndexedEntryReads { get; set; }
		public Action? OnIndexedCount { get; set; }
		public Action? OnIndexedEntry { get; set; }

		public IndexedAccessibilityContainer(string mode)
		{
			_invalidCount = mode == "IndexedInvalidCount";
			_cycle = mode == "IndexedCycle";
			_dependsOnOpacity = mode == "IndexedByOpacity";
			_budgetTestCount = mode switch
			{
				"IndexedAtBudget" => 512,
				"IndexedBeyondBudget" or "IndexedDecorativeBeyondBudget" => 513,
				"IndexedLargeDecorative" => 1025,
				"IndexedUninspectedAction" => 4097,
				_ => 0,
			};
			if (mode == "IndexedEmpty" || _invalidCount)
				AddSubview(new UILabel { Text = "Suppressed", IsAccessibilityElement = true });
			else if (_budgetTestCount != 0)
				_entry = new UIView { Hidden = true };
			else
				_entry = new UIAccessibilityElement(this) { AccessibilityLabel = "Chart segment", IsAccessibilityElement = mode == "Indexed" || _dependsOnOpacity };
			if (mode is "IndexedLater" or "IndexedCycle" or "IndexedBeyondBudget" or "IndexedUninspectedAction")
				_laterEntry = new UIAccessibilityElement(this) { AccessibilityLabel = "Second segment", IsAccessibilityElement = true };
		}

		[Foundation.Export("accessibilityElementCount")]
		public nint GetIndexedAccessibilityCount()
		{
			var callback = OnIndexedCount;
			OnIndexedCount = null;
			var count = _dependsOnOpacity && Alpha <= 0.5 ? 0 : _invalidCount ? nint.MaxValue
				: _budgetTestCount != 0 ? _budgetTestCount : _laterEntry is not null ? 2 : _entry is null ? 0 : 1;
			callback?.Invoke();
			return count;
		}

		[Foundation.Export("accessibilityElementAtIndex:")]
		public Foundation.NSObject? GetIndexedAccessibilityElement(nint index)
		{
			if (_budgetTestCount != 0)
			{
				IndexedEntryReads++;
				var callback = OnIndexedEntry;
				OnIndexedEntry = null;
				callback?.Invoke();
				return index == _budgetTestCount - 1 ? _laterEntry ?? _entry : _entry;
			}

			return index switch
			{
				// Keep the fixture bounded even if the traversal regresses.
				0 when _cycle => ++CycleEntryReads == 1 ? this : null,
				0 => _entry,
				1 => _laterEntry,
				_ => null,
			};
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AccessibilityActivateUsesNativeActivationPoint(bool shadowed)
	{
		var tap = new TapGestureRecognizer();
		var border = new Border
		{
			Content = new Label { Text = "Action" },
			GestureRecognizers = { tap },
		};
		if (shadowed)
			border.Shadow = new Shadow { Brush = Brush.Black };
		var parent = new ContentView { Content = border, Padding = new Thickness(18, 30) };
		SemanticProperties.SetDescription(border, "Action");
		TappedEventArgs? tapped = null;
		tap.Tapped += (_, args) => tapped = args;

		await CreateHandlerAndAddToWindow<ContentViewHandler>(parent, handler =>
		{
			var native = Assert.IsAssignableFrom<MauiView>(border.Handler?.PlatformView);
			if (shadowed)
				Assert.IsType<WrapperView>(border.Handler?.ContainerView);
			Assert.NotNull(native.AccessibilityActivateCallback);
			var window = Assert.IsAssignableFrom<UIWindow>(native.Window);
			var point = new CoreGraphics.CGPoint(12, 24);
			var windowPoint = native.ConvertPointToView(point, window);
			var parentPoint = native.ConvertPointToView(point, handler.PlatformView);
			Assert.NotEqual(point, parentPoint);
			native.AccessibilityActivationPoint = window.ConvertPointToWindow(windowPoint, null);
			Assert.Equal(window.ConvertPointToWindow(windowPoint, null), native.AccessibilityActivationPoint);

			Assert.True(native.AccessibilityActivate());
			var args = Assert.IsType<TappedEventArgs>(tapped);
			Assert.Equal(new Microsoft.Maui.Graphics.Point(point.X, point.Y), args.GetPosition(border));
			Assert.Equal(new Microsoft.Maui.Graphics.Point(parentPoint.X, parentPoint.Y), args.GetPosition(parent));
			Assert.Equal(new Microsoft.Maui.Graphics.Point(windowPoint.X, windowPoint.Y), args.GetPosition(null));
		});
	}

	[Fact]
	public async Task AccessibilityActivateInvokesAllPrimarySingleTapsOnBorder()
	{
		var border = new Border { Content = new Label { Text = "Action" } };
		SemanticProperties.SetDescription(border, "Action");
		var first = new TapGestureRecognizer();
		var second = new TapGestureRecognizer { Buttons = ButtonsMask.Primary | ButtonsMask.Secondary };
		var secondary = new TapGestureRecognizer { Buttons = ButtonsMask.Secondary };
		var doubleTap = new TapGestureRecognizer { NumberOfTapsRequired = 2 };
		int firstTaps = 0, secondTaps = 0, otherTaps = 0;
		first.Tapped += (_, _) =>
		{
			firstTaps++;
			border.GestureRecognizers.Remove(second);
		};
		second.Tapped += (_, _) => secondTaps++;
		secondary.Tapped += (_, _) => otherTaps++;
		doubleTap.Tapped += (_, _) => otherTaps++;
		border.GestureRecognizers.Add(secondary);
		border.GestureRecognizers.Add(first);
		border.GestureRecognizers.Add(second);
		border.GestureRecognizers.Add(doubleTap);
		var handler = await CreateHandlerAsync<BorderHandler>(border);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.True(Assert.IsType<Func<bool>>(handler.PlatformView.AccessibilityActivateCallback)());
			Assert.Equal(1, firstTaps);
			Assert.Equal(1, secondTaps);
			Assert.Equal(0, otherTaps);
		});
	}

	[Fact]
	public async Task AccessibilityActivateCallbackRespectsBorderExclusion()
	{
		var border = new Border { Content = new Label { Text = "Action" } };
		SemanticProperties.SetDescription(border, "Action");
		var tap = new TapGestureRecognizer();
		int taps = 0;
		tap.Tapped += (_, _) => taps++;
		border.GestureRecognizers.Add(tap);
		var handler = await CreateHandlerAsync<BorderHandler>(border);

		await InvokeOnMainThreadAsync(() =>
		{
			AutomationProperties.SetIsInAccessibleTree(border, false);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.False(Assert.IsType<Func<bool>>(handler.PlatformView.AccessibilityActivateCallback)());
			Assert.Equal(0, taps);

			border.ClearValue(AutomationProperties.IsInAccessibleTreeProperty);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.True(Assert.IsType<Func<bool>>(handler.PlatformView.AccessibilityActivateCallback)());
			Assert.Equal(1, taps);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task AccessibilityActivateCallbackRejectsNonInteractiveBorder(bool inputTransparent) =>
		InvokeOnMainThreadAsync(() =>
		{
			var tap = new TapGestureRecognizer();
			int taps = 0;
			tap.Tapped += (_, _) => taps++;
			var border = new Border { Content = new Label { Text = "Action" }, GestureRecognizers = { tap } };
			SemanticProperties.SetDescription(border, "Action");
			var native = CreateHandler<BorderHandler>(border).PlatformView;
			var callback = Assert.IsType<Func<bool>>(native.AccessibilityActivateCallback);

			border.InputTransparent = inputTransparent;
			border.IsEnabled = inputTransparent;
			Assert.Same(callback, native.AccessibilityActivateCallback);
			Assert.False(callback());
			Assert.Equal(0, taps);

			border.InputTransparent = false;
			border.IsEnabled = true;
			Assert.True(callback());
			Assert.Equal(1, taps);
		});

	[Fact]
	public async Task DescendantChangePreservesAppSemanticsMapperRole()
	{
		var button = new Button { Text = "Child action" };
		var layout = new VerticalStackLayout { Children = { button } };
		var view = new ContentView { Content = layout };
		SemanticProperties.SetDescription(view, "Actions");
		var handler = await CreateHandlerAsync<CustomRoleContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
			button.Opacity = 0;
			button.Opacity = 1;
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});
	}

	[Fact]
	public async Task AncestorRoleUsesOriginatingSemanticsMapperFinalState()
	{
		var inner = new ContentView { Content = new BoxView() };
		SemanticProperties.SetDescription(inner, "Inner");
		var outer = new ContentView { Content = inner };
		SemanticProperties.SetDescription(outer, "Outer");

		var innerHandler = await CreateHandlerAsync<ExcludedContentViewHandler>(inner);
		var outerHandler = await CreateHandlerAsync<ContentViewHandler>(outer);
		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Same(innerHandler, inner.Handler);
			Assert.False(innerHandler.PlatformView.IsAccessibilityElement);
			Assert.True(outerHandler.PlatformView.IsAccessibilityElement);
			SemanticProperties.SetHint(inner, "New hint");
			Assert.False(innerHandler.PlatformView.IsAccessibilityElement);
			Assert.True(outerHandler.PlatformView.IsAccessibilityElement);
		});
	}

	[Fact]
	public async Task AncestorRoleUsesCompatibilityRendererFinalState()
	{
		var inner = new ContentView { Content = new BoxView() };
		SemanticProperties.SetDescription(inner, "Inner");
		var outer = new ContentView { Content = inner };
		SemanticProperties.SetDescription(outer, "Outer");

		var renderer = await CreateHandlerAsync<ExcludedContentViewRenderer>(inner);
		var handler = await CreateHandlerAsync<ContentViewHandler>(outer);
		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Same(renderer, inner.Handler);
			var native = Assert.IsAssignableFrom<UIView>(((IElementHandler)renderer).PlatformView);
			Assert.False(native.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			renderer.BeforeExclusion = () => Assert.True(handler.PlatformView.IsAccessibilityElement);
			SemanticProperties.SetHint(inner, "New hint");

			Assert.Equal("New hint", native.AccessibilityHint);
			Assert.False(native.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
		});
	}

	sealed class ExcludedContentViewRenderer : Microsoft.Maui.Controls.Handlers.Compatibility.ViewRenderer<ContentView, UIView>
	{
		public Action? BeforeExclusion { get; set; }

		public ExcludedContentViewRenderer() : base(CreateMapper())
		{
		}

		static PropertyMapper<ContentView, IPlatformViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<ContentView, IPlatformViewHandler>(VisualElementRendererMapper);
			mapper.AppendToMapping(nameof(IView.Semantics), (handler, _) =>
			{
				((ExcludedContentViewRenderer)handler).BeforeExclusion?.Invoke();
				if (handler.PlatformView is UIView native)
					native.IsAccessibilityElement = false;
			});
			return mapper;
		}
	}

	[Theory]
	[InlineData(false, nameof(IView.Semantics))]
	[InlineData(true, nameof(IView.Semantics))]
	[InlineData(false, nameof(IView.Opacity))]
	[InlineData(true, nameof(IView.Opacity))]
	[InlineData(false, "Description")]
	[InlineData(true, "Description")]
	[InlineData(false, "Hint")]
	[InlineData(true, "Hint")]
	[InlineData(false, "HeadingLevel")]
	[InlineData(true, "HeadingLevel")]
	public async Task AncestorRoleUsesFinalRendererCallbackState(bool useEvent, string property)
	{
		var inner = new BoxView();
		SemanticProperties.SetDescription(inner, "Show");
		var outer = new ContentView { Content = inner };
		SemanticProperties.SetDescription(outer, "Actions");
		var renderer = await CreateHandlerAsync<CallbackExcludingRenderer>(inner);
		var handler = await CreateHandlerAsync<ContentViewHandler>(outer);

		await InvokeOnMainThreadAsync(() =>
		{
			var native = Assert.IsAssignableFrom<UILabel>(((IElementHandler)renderer).PlatformView);
			Assert.True(native.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			if (useEvent)
				renderer.ElementPropertyChanged += (_, e) =>
				{
					if (e.PropertyName == property)
						native.IsAccessibilityElement = false;
				};
			else
				renderer.ExcludeOnProperty = property;

			if (property == nameof(IView.Opacity))
			{
				inner.Opacity = 0.15;
				Assert.True(renderer.Alpha > 0);
			}
			else if (property == SemanticProperties.DescriptionProperty.PropertyName)
				SemanticProperties.SetDescription(inner, "Hide");
			else if (property == SemanticProperties.HeadingLevelProperty.PropertyName)
				SemanticProperties.SetHeadingLevel(inner, SemanticHeadingLevel.Level1);
			else
				SemanticProperties.SetHint(inner, "Hide");

			Assert.False(native.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
		});
	}

	[Theory]
	[InlineData("Mapper")]
	[InlineData("Event")]
	[InlineData("Override")]
	public Task RendererSemanticsRefreshesRoleWhenNativeAncestorIsExcluded(string customization) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new BoxView();
			SemanticProperties.SetDescription(child, "Action");
			var renderer = new CallbackExcludingRenderer(customization == "Mapper");
			((IElementHandler)renderer).SetMauiContext(MauiContext);
			child.Handler = renderer;
			var layout = new Grid { child };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Actions");
			var handler = CreateHandler<ContentViewHandler>(host);
			var nativeLayout = Assert.IsAssignableFrom<UIView>(layout.Handler?.PlatformView);
			var nativeLabel = Assert.IsAssignableFrom<UILabel>(((IElementHandler)renderer).PlatformView);
			Assert.True(nativeLabel.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			bool hide = true;
			void UpdateNativeLayout() => nativeLayout.AccessibilityElementsHidden = hide;
			if (customization == "Mapper")
				renderer.SemanticsMapped = UpdateNativeLayout;
			else if (customization == "Event")
				renderer.ElementPropertyChanged += (_, e) =>
				{
					if (e.PropertyName == nameof(IView.Semantics))
						UpdateNativeLayout();
				};
			else
				renderer.SemanticsChanged = UpdateNativeLayout;

			SemanticProperties.SetHint(child, "Hidden branch");
			Assert.True(nativeLayout.AccessibilityElementsHidden);
			Assert.True(nativeLabel.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);

			hide = false;
			SemanticProperties.SetHint(child, "Visible branch");
			Assert.False(nativeLayout.AccessibilityElementsHidden);
			Assert.True(nativeLabel.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	sealed class CallbackExcludingRenderer : Microsoft.Maui.Controls.Handlers.Compatibility.ViewRenderer<BoxView, UILabel>
	{
		public string? ExcludeOnProperty { get; set; }
		public Action? SemanticsMapped { get; set; }
		public Action? SemanticsChanged { get; set; }

		public CallbackExcludingRenderer()
		{
		}

		public CallbackExcludingRenderer(bool customizeMapper) : base(customizeMapper ? CreateMapper() : VisualElementRendererMapper)
		{
		}

		static PropertyMapper<BoxView, IPlatformViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<BoxView, IPlatformViewHandler>(VisualElementRendererMapper);
			mapper.AppendToMapping(nameof(IView.Semantics), static (handler, _) =>
				((CallbackExcludingRenderer)handler).SemanticsMapped?.Invoke());
			return mapper;
		}

		protected override void OnElementChanged(ElementChangedEventArgs<BoxView> e)
		{
			base.OnElementChanged(e);
			if (e.NewElement is not null && Control is null)
				SetNativeControl(new UILabel { Text = "Action", IsAccessibilityElement = true });
		}

		protected override void OnElementPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			base.OnElementPropertyChanged(sender, e);
			if (e.PropertyName == nameof(IView.Semantics))
				SemanticsChanged?.Invoke();
			if (ExcludeOnProperty is not null && e.PropertyName == ExcludeOnProperty)
				Control!.IsAccessibilityElement = false;
		}
	}

#pragma warning disable CS0618 // Frame and its renderer are obsolete but supported for compatibility.
	[Theory]
	[InlineData("RendererCallback")]
	[InlineData("DescendantProvider")]
	[InlineData("ButtonWrapperProvider")]
	[InlineData("RootProvider")]
	public Task ExcludedFrameDescriptionDoesNotRescanAncestorUnlessMappingUsesCustomAccessibility(string customization) =>
		InvokeOnMainThreadAsync(() =>
		{
			var sibling = new BoxView();
			var nativeSibling = CreateHandler<CountedAccessibilityHandler>(sibling).PlatformView;
			var layout = new Grid { sibling };
			for (int i = 0; i < 16; i++)
			{
				var frame = new Frame
				{
					IsVisible = false,
					Content = i == 0 && customization == "ButtonWrapperProvider" ? new Button { Text = "Action" }
						: i % 2 == 0 ? new Grid { new BoxView() } : new BoxView(),
				};
				SemanticProperties.SetDescription(frame, "Initial");
				layout.Add(frame);
			}
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Actions");
			var parent = CreateHandler<CountingContentViewHandler>(host);
			Assert.True(parent.PlatformView.IsAccessibilityElement);

			int updates = parent.SemanticsUpdates;
			for (int i = 1; i < layout.Count; i++)
			{
				var frame = Assert.IsType<Frame>(layout[i]);
				SemanticProperties.SetDescription(frame, "Updated");
				var renderer = Assert.IsType<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame.Handler);
				Assert.Equal("Updated", renderer.NativeFrameView.AccessibilityLabel);
			}
			Assert.Equal(updates, parent.SemanticsUpdates);

			var callbackFrame = Assert.IsType<Frame>(layout[1]);
			var callbackRenderer = Assert.IsType<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(callbackFrame.Handler);
			if (customization == "ButtonWrapperProvider")
			{
				var button = Assert.IsType<Button>(callbackFrame.Content);
				var wrapper = Assert.IsType<WrapperView>(Assert.IsAssignableFrom<IViewHandler>(button.Handler).ContainerView);
				using var wrapperProvider = new IndexedAccessibilityContainer("Indexed");
				using var elements = NSArray.FromNSObjects(wrapperProvider);
				using var key = new NSString("accessibilityElements");
				wrapper.SetValueForKey(elements, key);
				try
				{
					wrapperProvider.OnIndexedCount = () => nativeSibling.IsAccessibilityElement = true;
					SemanticProperties.SetDescription(callbackFrame, "Provider-backed action");
					Assert.True(parent.SemanticsUpdates > updates);
					Assert.False(parent.PlatformView.IsAccessibilityElement);
				}
				finally
				{
					wrapper.SetValueForKey(null, key);
				}
				return;
			}

			if (customization == "RootProvider")
			{
				callbackFrame.IsVisible = true;
				callbackRenderer.NativeFrameView.AccessibilityElementsHidden = true;
				parent.UpdateValue(nameof(IView.Semantics));
				Assert.True(parent.PlatformView.IsAccessibilityElement);

				using var action = new UIAccessibilityElement(callbackRenderer) { IsAccessibilityElement = true };
				using var elements = Foundation.NSArray.FromNSObjects(action);
				using var key = new Foundation.NSString("accessibilityElements");
				callbackRenderer.SetValueForKey(elements, key);
				updates = parent.SemanticsUpdates;
				SemanticProperties.SetDescription(callbackFrame, "Provider-backed decoration");
				Assert.True(parent.SemanticsUpdates > updates);
				Assert.True(parent.PlatformView.ShouldGroupAccessibilityChildren);
				return;
			}

			using var provider = customization == "DescendantProvider" ? new IndexedAccessibilityContainer("Indexed") : null;
			if (provider is not null)
			{
				callbackRenderer.NativeFrameView.AddSubview(provider);
				provider.OnIndexedCount = () => nativeSibling.IsAccessibilityElement = true;
			}
			else
			{
				callbackRenderer.ElementPropertyChanged += (_, e) =>
				{
					if (e.PropertyName == nameof(IView.Semantics))
						nativeSibling.IsAccessibilityElement = true;
				};
			}
			SemanticProperties.SetDescription(callbackFrame, "Custom callback");
			Assert.True(parent.SemanticsUpdates > updates);
			Assert.False(parent.PlatformView.IsAccessibilityElement);
		});

	[Fact]
	public Task PositiveFrameOpacityRefreshesAncestorAccessibilityProvider() =>
		InvokeOnMainThreadAsync(() =>
		{
			var frame = new Frame { Content = new BoxView() };
			var renderer = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);
			var host = new ContentView { Content = new Grid { frame } };
			SemanticProperties.SetDescription(host, "Actions");
			var provider = Assert.IsType<ChildDependentContentView>(
				CreateHandler<ChildDependentContentViewHandler>(host).PlatformView);

			Assert.Equal((nint)1, provider.GetIndexedAccessibilityCount());
			Assert.False(provider.IsAccessibilityElement);

			frame.Opacity = 0.5;
			Assert.True(renderer.Alpha > 0);
			Assert.True(renderer.NativeFrameView.Alpha > 0);
			Assert.Equal((nint)0, provider.GetIndexedAccessibilityCount());
			Assert.True(provider.IsAccessibilityElement);
			Assert.False(provider.ShouldGroupAccessibilityChildren);

			frame.Opacity = 0.75;
			Assert.Equal((nint)1, provider.GetIndexedAccessibilityCount());
			Assert.False(provider.IsAccessibilityElement);
			Assert.True(provider.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task DecorativeFrameOpacityDoesNotRefreshAttachedAncestor() =>
		InvokeOnMainThreadAsync(() =>
		{
			var frame = new Frame { Content = new BoxView() };
			var renderer = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);
			var layout = new Grid { frame };
			for (int i = 0; i < 32; i++)
				layout.Add(new BoxView());
			var view = new ContentView { Content = layout };
			SemanticProperties.SetDescription(view, "Actions");
			var handler = CreateHandler<CountingContentViewHandler>(view);

			Assert.Same(renderer, frame.Handler);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			int updates = handler.SemanticsUpdates;
			for (int i = 0; i < 10; i++)
			{
				frame.Opacity = 0.75;
				frame.Opacity = 0;
				Assert.Equal(0d, (double)renderer.Alpha);
				frame.Opacity = 0.5;
				Assert.True(renderer.Alpha > 0);
			}
			Assert.Equal(updates, handler.SemanticsUpdates);

			frame.Content = new Button { Text = "Frame action" };
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			frame.Opacity = 0;
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			frame.Opacity = 0.5;
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			frame.Content = new BoxView();

			var button = new Button { Text = "Action" };
			layout.Add(button);
			var nativeButton = Assert.IsAssignableFrom<UIView>(button.Handler?.PlatformView);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			renderer.ElementPropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(IView.Opacity))
					nativeButton.AccessibilityElementsHidden = true;
			};
			frame.Opacity = 0.4;
			Assert.True(handler.PlatformView.IsAccessibilityElement);
		});

	[Fact]
	public Task FrameWithSemanticsOnlyAppendMapsSemanticsOncePerContentChange() =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper;
			var mapper = new PropertyMapper<Frame, Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(original);
			int updates = 0;
			mapper.AppendToMapping(nameof(IView.Semantics), (_, _) => updates++);
			Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = mapper;
			try
			{
				var frame = new Frame { Content = new Button { Text = "Before" } };
				SemanticProperties.SetDescription(frame, "Actions");
				var renderer = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);
				updates = 0;

				frame.Content = new Button { Text = "After" };

				Assert.Equal(1, updates);
				Assert.True(renderer.NativeFrameView.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = original;
			}
		});

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public Task ReplacementFrameContentMappingRefreshesHostRole(bool excludeDecorativeContent, bool laterMapperOverride) =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper;
			var mapper = new PropertyMapper<Frame, Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(original)
			{
				[nameof(Frame.Content)] = (renderer, frame) =>
				{
					var child = frame.Content.ToPlatform(renderer.MauiContext!);
					renderer.NativeFrameView.ClearSubviews();
					renderer.NativeFrameView.AddSubview(child);
					if (excludeDecorativeContent && frame.Content is BoxView)
						renderer.NativeFrameView.IsAccessibilityElement = false;
				},
			};
			if (laterMapperOverride)
			{
				mapper["AfterReplacementFrameContent"] = (renderer, frame) =>
				{
					if (frame.Content is BoxView)
						renderer.NativeFrameView.IsAccessibilityElement = true;
				};
			}
			Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = mapper;
			try
			{
				var frame = new Frame { Content = new Button { Text = "Action" } };
				SemanticProperties.SetDescription(frame, "Actions");
				var native = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame).NativeFrameView;
				Assert.False(native.IsAccessibilityElement);
				Assert.True(native.ShouldGroupAccessibilityChildren);

				var decorativeFrame = new Frame { Content = new BoxView() };
				SemanticProperties.SetDescription(decorativeFrame, "Decoration");
				var decorativeNative = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(decorativeFrame).NativeFrameView;
				Assert.Equal(!excludeDecorativeContent || laterMapperOverride, decorativeNative.IsAccessibilityElement);
				Assert.False(decorativeNative.ShouldGroupAccessibilityChildren);

				frame.Content = new BoxView();
				Assert.Equal(!excludeDecorativeContent, native.IsAccessibilityElement);
				Assert.False(native.ShouldGroupAccessibilityChildren);
				Assert.Equal("Actions", native.AccessibilityLabel);

				frame.Content = new Button { Text = "Replacement action" };
				Assert.False(native.IsAccessibilityElement);
				Assert.True(native.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = original;
			}
		});

	[Fact]
	public Task InitialCompatibilityContentMappingUsesFinalChildState() =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper;
			var mapper = new PropertyMapper<Frame, Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(original);
			mapper.AppendToMapping(nameof(Frame.Content), (_, frame) =>
			{
				var child = Assert.IsAssignableFrom<UIView>(frame.Content?.Handler?.PlatformView);
				child.AccessibilityElementsHidden = true;
			});

			Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = mapper;
			try
			{
				var frame = new Frame { Content = new Button { Text = "Action" } };
				SemanticProperties.SetDescription(frame, "Actions");
				var renderer = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);
				var native = Assert.IsAssignableFrom<UIView>(((IElementHandler)renderer).PlatformView);
				Assert.True(native.IsAccessibilityElement);
				Assert.Equal("Actions", native.AccessibilityLabel);

				frame.Content = new BoxView();
				frame.Content = new Button { Text = "Replacement action" };
				Assert.True(Assert.IsAssignableFrom<UIView>(frame.Content.Handler?.PlatformView).AccessibilityElementsHidden);
				Assert.True(native.IsAccessibilityElement);
				Assert.False(native.ShouldGroupAccessibilityChildren);
				Assert.Equal("Actions", native.AccessibilityLabel);
			}
			finally
			{
				Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = original;
			}
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task FrameContentMapperPreservesHostRoleWhenHidingNewChild(bool initiallyActionable) =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper;
			var mapper = new PropertyMapper<Frame, Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(original);
			mapper.AppendToMapping(nameof(Frame.Content), (renderer, frame) =>
			{
				if (frame.Content is Button button)
				{
					Assert.IsAssignableFrom<UIView>(button.Handler?.PlatformView).AccessibilityElementsHidden = true;
					Assert.False(renderer.NativeFrameView.IsAccessibilityElement);
					renderer.NativeFrameView.IsAccessibilityElement = false;
				}
			});
			Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = mapper;
			try
			{
				var button = new Button { Text = "Hidden action" };
				var frame = new Frame { Content = initiallyActionable ? button : new BoxView() };
				SemanticProperties.SetDescription(frame, "Actions");
				var renderer = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);
				if (!initiallyActionable)
				{
					Assert.True(renderer.NativeFrameView.IsAccessibilityElement);
					frame.Content = button;
				}

				Assert.True(Assert.IsAssignableFrom<UIView>(button.Handler?.PlatformView).AccessibilityElementsHidden);
				Assert.False(renderer.NativeFrameView.IsAccessibilityElement);
				Assert.False(renderer.NativeFrameView.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = original;
			}
		});

	[Fact]
	public Task CompatibilityContentMapperCanDisposeRendererWhenClearingContent() =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper;
			var mapper = new PropertyMapper<Frame, Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(original);
			mapper.AppendToMapping(nameof(Frame.Content), (renderer, frame) =>
			{
				if (frame.Content is null)
					renderer.Dispose();
			});

			Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = mapper;
			try
			{
				var frame = new Frame { Content = new BoxView() };
				SemanticProperties.SetDescription(frame, "Actions");
				var renderer = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);
				Assert.NotNull(renderer.NativeFrameView);

				frame.Content = null;

				Assert.Null(renderer.NativeFrameView);
			}
			finally
			{
				Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = original;
			}
		});

	[Fact]
	public Task CompatibilityAutomationCallbackCanDisposeRenderer() =>
		InvokeOnMainThreadAsync(() =>
		{
			var frame = new Frame { Content = new BoxView() };
			SemanticProperties.SetDescription(frame, "Actions");
			var renderer = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);
			renderer.ElementPropertyChanged += (_, e) =>
			{
				if (e.PropertyName == AutomationProperties.IsInAccessibleTreeProperty.PropertyName)
					renderer.Dispose();
			};

			AutomationProperties.SetIsInAccessibleTree(frame, false);

			Assert.Null(renderer.NativeFrameView);
		});

	[Fact]
	public Task CompatibilityAutomationMapperCanDisposeRenderer() =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper;
			var mapper = new PropertyMapper<Frame, Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(original);
			mapper.AppendToMapping(AutomationProperties.IsInAccessibleTreeProperty.PropertyName, (renderer, frame) =>
			{
				if (AutomationProperties.GetIsInAccessibleTree(frame) == false)
					renderer.Dispose();
			});

			Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = mapper;
			try
			{
				var frame = new Frame { Content = new BoxView() };
				SemanticProperties.SetDescription(frame, "Actions");
				var renderer = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);
				Assert.NotNull(renderer.NativeFrameView);

				AutomationProperties.SetIsInAccessibleTree(frame, false);

				Assert.Null(((IElementHandler)renderer).PlatformView);
			}
			finally
			{
				Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = original;
			}
		});

	[Fact]
	public Task CompatibilityContentPreservesCustomAutomationExclusion() =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper;
			var mapper = new PropertyMapper<Frame, Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(original);
			mapper.AppendToMapping(AutomationProperties.IsInAccessibleTreeProperty.PropertyName, (handler, frame) =>
			{
				if (AutomationProperties.GetIsInAccessibleTree(frame) == true)
					Assert.IsAssignableFrom<UIView>(((IElementHandler)handler).PlatformView).IsAccessibilityElement = false;
			});

			Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = mapper;
			try
			{
				var frame = new Frame { Content = new BoxView() };
				SemanticProperties.SetDescription(frame, "Actions");
				var renderer = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);
				var native = Assert.IsAssignableFrom<UIView>(((IElementHandler)renderer).PlatformView);
				AutomationProperties.SetIsInAccessibleTree(frame, true);
				Assert.False(native.IsAccessibilityElement);

				frame.Content = new Button { Text = "Action" };
				Assert.False(native.IsAccessibilityElement);
				Assert.True(native.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = original;
			}
		});

	[Fact]
	public Task CompatibilityExclusionCallbackCanOverrideFallbackFocusStop() =>
		InvokeOnMainThreadAsync(() =>
		{
			var frame = new Frame { Content = new BoxView() };
			SemanticProperties.SetDescription(frame, "Actions");
			AutomationProperties.SetExcludedWithChildren(frame, true);
			var renderer = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);
			var native = Assert.IsAssignableFrom<UIView>(((IElementHandler)renderer).PlatformView);
			renderer.ElementPropertyChanged += (_, e) =>
			{
				if (e.PropertyName == AutomationProperties.ExcludedWithChildrenProperty.PropertyName)
					native.IsAccessibilityElement = false;
			};

			AutomationProperties.SetExcludedWithChildren(frame, false);

			Assert.False(native.AccessibilityElementsHidden);
			Assert.False(native.IsAccessibilityElement);
		});

	[Fact]
	public Task CompatibilityCallbackPreservesExclusionWhenAutomationRoleIsCleared() =>
		InvokeOnMainThreadAsync(() =>
		{
			var frame = new Frame { Content = new BoxView() };
			SemanticProperties.SetDescription(frame, "Actions");
			var renderer = CreateHandler<ExcludeOnClearFrameRenderer>(frame);
			var native = Assert.IsAssignableFrom<UIView>(((IElementHandler)renderer).PlatformView);

			AutomationProperties.SetIsInAccessibleTree(frame, true);
			Assert.True(native.IsAccessibilityElement);
			frame.ClearValue(AutomationProperties.IsInAccessibleTreeProperty);
			Assert.Null(AutomationProperties.GetIsInAccessibleTree(frame));
			Assert.False(native.IsAccessibilityElement);

			frame.Content = new BoxView();
			Assert.False(native.IsAccessibilityElement);
			Assert.False(native.ShouldGroupAccessibilityChildren);
		});

	sealed class ExcludeOnClearFrameRenderer : Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer
	{
		protected override void OnElementPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			base.OnElementPropertyChanged(sender, e);
			if (e.PropertyName == AutomationProperties.IsInAccessibleTreeProperty.PropertyName
				&& Element is { } frame && AutomationProperties.GetIsInAccessibleTree(frame) is null
				&& ((IElementHandler)this).PlatformView is UIView native)
				native.IsAccessibilityElement = false;
		}
	}

	[Fact]
	public Task CompatibilityContentCallbackCanExcludeFallbackFocusStop() =>
		InvokeOnMainThreadAsync(() =>
		{
			var frame = new Frame { Content = new Button { Text = "Action" } };
			SemanticProperties.SetDescription(frame, "Actions");
			var renderer = CreateHandler<ExcludeOnContentChangedFrameRenderer>(frame);
			var native = Assert.IsAssignableFrom<UIView>(((IElementHandler)renderer).PlatformView);
			Assert.True(native.ShouldGroupAccessibilityChildren);

			frame.Content = new BoxView();

			Assert.False(native.IsAccessibilityElement);
			Assert.False(native.ShouldGroupAccessibilityChildren);
			Assert.True(renderer.WasFocusStopAfterBase);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task CompatibilityInitialSemanticsStopsMappingWhenProviderDetachesRenderer(bool disconnect) =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper;
			var mapper = new PropertyMapper<Frame, Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(original);
			using var provider = new IndexedAccessibilityContainer("Indexed");
			bool detachedDuringScan = false;
			bool mappedContent = false;
			mapper[nameof(IView.Semantics)] = (renderer, frame) =>
			{
				renderer.NativeFrameView.AddSubview(provider);
				provider.OnIndexedCount = () =>
				{
					detachedDuringScan = true;
					if (disconnect)
						frame.Handler = null;
					else
						renderer.Dispose();
				};
				Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(renderer.NativeFrameView, (IView)frame);
			};
			mapper.PrependToMapping(nameof(Frame.Content), (_, _) => mappedContent = true);
			Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = mapper;
			try
			{
				var frame = new Frame { Content = new BoxView() };
				SemanticProperties.SetDescription(frame, "Actions");
				using var renderer = new Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer();
				((IElementHandler)renderer).SetMauiContext(MauiContext);
				frame.Handler = renderer;

				Assert.True(detachedDuringScan);
				if (disconnect)
				{
					Assert.Null(frame.Handler);
					Assert.Null(((IElementHandler)renderer).VirtualView);
				}
				else
					Assert.Equal(IntPtr.Zero, renderer.Handle);
				Assert.False(mappedContent);
			}
			finally
			{
				Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = original;
			}
		});

	sealed class ExcludeOnContentChangedFrameRenderer : Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer
	{
		public bool WasFocusStopAfterBase { get; private set; }

		protected override void OnElementPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			base.OnElementPropertyChanged(sender, e);
			if (e.PropertyName == nameof(Frame.Content) && ((IElementHandler)this).PlatformView is UIView native)
			{
				WasFocusStopAfterBase = native.IsAccessibilityElement;
				native.IsAccessibilityElement = false;
			}
		}
	}

	[Fact]
	public Task CompatibilityInitialSemanticsKeepsReentrantFrameAttachment() =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper;
			var mapper = new PropertyMapper<Frame, Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(original);
			var frame = new Frame { Content = new BoxView() };
			var replacement = new Frame { Content = new BoxView() };
			SemanticProperties.SetDescription(frame, "Actions");
			using var provider = new IndexedAccessibilityContainer("Indexed");
			bool reassigned = false;
			bool mappedOldContent = false;
			mapper.PrependToMapping(nameof(Frame.Content), (_, owner) => mappedOldContent |= ReferenceEquals(owner, frame));
			mapper[nameof(IView.Semantics)] = (renderer, owner) =>
			{
				if (ReferenceEquals(owner, frame))
				{
					renderer.NativeFrameView.AddSubview(provider);
					provider.OnIndexedCount = () =>
					{
						reassigned = true;
						((IElementHandler)renderer).SetVirtualView(replacement);
					};
				}
				Microsoft.Maui.Platform.SemanticExtensions.UpdateSemantics(renderer.NativeFrameView, (IView)owner);
			};
			Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = mapper;
			try
			{
				using var renderer = new Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer();
				((IElementHandler)renderer).SetMauiContext(MauiContext);
				frame.Handler = renderer;

				Assert.True(reassigned);
				Assert.Null(frame.Handler);
				Assert.Same(renderer, replacement.Handler);
				Assert.Same(replacement, ((IElementHandler)renderer).VirtualView);
				Assert.False(mappedOldContent);
			}
			finally
			{
				Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = original;
			}
		});

	[Fact]
	public Task FrameContentAttachmentStopsWhenChildSemanticsReplacesContent() =>
		InvokeOnMainThreadAsync(() =>
		{
			var replacement = new BoxView();
			var child = new ReentrantSemanticsContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Child");
			// Set the initial content before connecting so a nested bindable Content set isn't queued.
			var frame = new Frame { Content = child };
			RegisterPostBulkChildSemantics(() => frame.Content = replacement);
			var renderer = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);
			var native = renderer.NativeFrameView;

			Assert.Same(replacement, frame.Content);
			Assert.Same(replacement.Handler?.PlatformView, Assert.Single(native.Subviews));
			Assert.Null(Assert.IsAssignableFrom<UIView>(child.Handler?.PlatformView).Superview);
		});

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public Task CompatibilityContentMapperCanExcludeFallbackFocusStop(bool initiallyDecorative, bool laterMapperOverride) =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper;
			var mapper = new PropertyMapper<Frame, Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(original);
			bool overrideExclusion = false;
			bool overrideSemantics = false;
			mapper.AppendToMapping(nameof(Frame.Content), (renderer, frame) =>
			{
				if (frame.Content is BoxView && ((IElementHandler)renderer).PlatformView is UIView native)
					native.IsAccessibilityElement = false;
			});
			mapper.AppendToMapping(AutomationProperties.ExcludedWithChildrenProperty.PropertyName, (renderer, frame) =>
			{
				if (overrideExclusion && AutomationProperties.GetExcludedWithChildren(frame) == false)
					renderer.NativeFrameView.IsAccessibilityElement = true;
			});
			mapper.AppendToMapping(nameof(IView.Semantics), (renderer, _) =>
			{
				if (overrideSemantics)
					renderer.NativeFrameView.IsAccessibilityElement = true;
			});
			if (laterMapperOverride)
			{
				mapper["AfterContentAccessibilityOverride"] = (renderer, _) =>
				{
					if (((IElementHandler)renderer).PlatformView is UIView native)
						native.IsAccessibilityElement = true;
				};
			}
			Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = mapper;
			try
			{
				var frame = new Frame { Content = initiallyDecorative ? new BoxView() : new Button { Text = "Action" } };
				SemanticProperties.SetDescription(frame, "Actions");
				var renderer = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);
				var native = Assert.IsAssignableFrom<UIView>(((IElementHandler)renderer).PlatformView);
				if (!initiallyDecorative)
				{
					Assert.True(native.ShouldGroupAccessibilityChildren);
					frame.Content = new BoxView();
				}

				Assert.Equal(laterMapperOverride, native.IsAccessibilityElement);
				Assert.False(native.ShouldGroupAccessibilityChildren);

				AutomationProperties.SetExcludedWithChildren(frame.Content, true);
				Assert.False(native.IsAccessibilityElement);
				AutomationProperties.SetExcludedWithChildren(frame.Content, false);
				Assert.False(native.IsAccessibilityElement);
				Assert.False(native.ShouldGroupAccessibilityChildren);

				AutomationProperties.SetExcludedWithChildren(frame, true);
				Assert.True(native.AccessibilityElementsHidden);
				AutomationProperties.SetExcludedWithChildren(frame, false);
				Assert.False(native.AccessibilityElementsHidden);
				Assert.False(native.IsAccessibilityElement);
				Assert.False(native.ShouldGroupAccessibilityChildren);

				overrideExclusion = true;
				AutomationProperties.SetExcludedWithChildren(frame, true);
				AutomationProperties.SetExcludedWithChildren(frame, false);
				Assert.True(native.IsAccessibilityElement);

				overrideExclusion = false;
				overrideSemantics = true;
				AutomationProperties.SetExcludedWithChildren(frame, true);
				AutomationProperties.SetExcludedWithChildren(frame, false);
				Assert.True(native.IsAccessibilityElement);
				overrideSemantics = false;

				var replacement = new Grid { new BoxView() };
				frame.Content = replacement;
				Assert.True(native.IsAccessibilityElement);
				AutomationProperties.SetExcludedWithChildren(replacement, true);
				Assert.True(native.IsAccessibilityElement);
				Assert.False(native.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = original;
			}
		});

	[Fact]
	public Task CompatibilitySemanticsAppendCanRemapContent() =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper;
			var mapper = new PropertyMapper<Frame, Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(original);
			int depth = 0;
			int contentRemaps = 0;
			mapper.AppendToMapping(nameof(IView.Semantics), (renderer, _) =>
			{
				Assert.InRange(++depth, 1, 2);
				try
				{
					((IElementHandler)renderer).UpdateValue(nameof(Frame.Content));
					contentRemaps++;
				}
				finally
				{
					depth--;
				}
			});
			Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = mapper;
			try
			{
				var frame = new Frame { Content = new Button { Text = "Action" } };
				SemanticProperties.SetDescription(frame, "Actions");
				IElementHandler renderer = CreateHandler<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);
				var native = Assert.IsAssignableFrom<UIView>(renderer.PlatformView);
				Assert.True(native.ShouldGroupAccessibilityChildren);

				int remaps = contentRemaps;
				renderer.UpdateValue(nameof(IView.Semantics));
				Assert.InRange(contentRemaps - remaps, 1, 2);

				frame.Content = new BoxView();
				Assert.True(native.IsAccessibilityElement);
			}
			finally
			{
				Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer.Mapper = original;
			}
		});

	[Fact]
	public async Task ReplacingCompatibilityContentRestoresParentFocus()
	{
		var frame = new Frame { Content = new Button { Text = "Action" } };
		var renderer = await CreateHandlerAsync<Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer>(frame);

		await InvokeOnMainThreadAsync(() =>
		{
			SemanticProperties.SetDescription(frame, "Actions");
			var native = Assert.IsAssignableFrom<UIView>(((IElementHandler)renderer).PlatformView);
			Assert.False(native.IsAccessibilityElement);
			Assert.True(native.ShouldGroupAccessibilityChildren);

			frame.Content = new BoxView();

			Assert.True(native.IsAccessibilityElement);
			Assert.False(native.ShouldGroupAccessibilityChildren);
			Assert.Equal("Actions", native.AccessibilityLabel);
		});
	}
#pragma warning restore CS0618

	[Fact]
	public async Task AncestorRoleTracksCompatibilityLeafExclusion()
	{
		var child = new BoxView();
		SemanticProperties.SetDescription(child, "Included");
		var view = new ContentView { Content = child };
		SemanticProperties.SetDescription(view, "Actions");
		var renderer = await CreateHandlerAsync<ConditionalLeafRenderer>(child);
		var handler = await CreateHandlerAsync<ContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			var native = Assert.IsAssignableFrom<UILabel>(((IElementHandler)renderer).PlatformView);
			Assert.True(native.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			SemanticProperties.SetDescription(child, "Excluded");
			Assert.False(native.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
		});
	}

	sealed class ConditionalLeafRenderer : Microsoft.Maui.Controls.Handlers.Compatibility.ViewRenderer<BoxView, UILabel>
	{
		public ConditionalLeafRenderer() : base(CreateMapper())
		{
		}

		protected override void OnElementChanged(ElementChangedEventArgs<BoxView> e)
		{
			base.OnElementChanged(e);
			if (e.NewElement is not null && Control is null)
				SetNativeControl(new UILabel { Text = "Action", IsAccessibilityElement = true });
		}

		static PropertyMapper<BoxView, IPlatformViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<BoxView, IPlatformViewHandler>(VisualElementRendererMapper);
			mapper.AppendToMapping(nameof(IView.Semantics), (handler, child) =>
			{
				if (handler.PlatformView is UILabel native && SemanticProperties.GetDescription(child) == "Excluded")
					native.IsAccessibilityElement = false;
			});
			return mapper;
		}
	}

	[Fact]
	public Task ClearingStockCompatibilityLayoutHintRestoresAncestorFocus() =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new Grid();
			SemanticProperties.SetHint(child, "Child hint");
			var renderer = CreateHandler<StockGridRenderer>(child);
			var parent = new ContentView { Content = child };
			SemanticProperties.SetDescription(parent, "Actions");
			var handler = CreateHandler<ContentViewHandler>(parent);
			var native = Assert.IsType<UIView>(((IElementHandler)renderer).PlatformView);
			Assert.Same(native, renderer.Control);
			Assert.Same(renderer, native.Superview);
			Assert.True(native.IsAccessibilityElement);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			child.ClearValue(SemanticProperties.HintProperty);

			Assert.False(native.IsAccessibilityElement);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	sealed class StockGridRenderer : Microsoft.Maui.Controls.Handlers.Compatibility.ViewRenderer<Grid, UIView>
	{
		protected override void OnElementChanged(ElementChangedEventArgs<Grid> e)
		{
			base.OnElementChanged(e);
			if (e.NewElement is not null && Control is null)
				SetNativeControl(new UIView());
		}
	}

	sealed class ExcludedContentViewHandler : ContentViewHandler
	{
		public ExcludedContentViewHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IContentView, IContentViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), (handler, _) => handler.PlatformView.IsAccessibilityElement = false);
			return mapper;
		}
	}

	sealed class CustomRoleContentViewHandler : ContentViewHandler
	{
		public CustomRoleContentViewHandler() : base(CreateMapper())
		{
		}

		static PropertyMapper<IContentView, IContentViewHandler> CreateMapper()
		{
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), (handler, _) =>
			{
				handler.PlatformView.IsAccessibilityElement = true;
				handler.PlatformView.ShouldGroupAccessibilityChildren = false;
			});
			return mapper;
		}
	}

	[Fact]
	public async Task ReplacementSemanticsMapperDoesNotSuppressExplicitAccessibilityRole()
	{
		var view = new ContentView { Content = new Button { Text = "Child action" } };
		SemanticProperties.SetDescription(view, "Actions");
		var handler = await CreateHandlerAsync<TextOnlyContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.False(handler.PlatformView.IsAccessibilityElement);
			AutomationProperties.SetIsInAccessibleTree(view, true);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.Equal("Actions", handler.PlatformView.AccessibilityLabel);
			view.ClearValue(AutomationProperties.IsInAccessibleTreeProperty);
			Assert.False(handler.PlatformView.IsAccessibilityElement);
		});
	}

	sealed class TextOnlyContentViewHandler : ContentViewHandler
	{
		public TextOnlyContentViewHandler() : base(new PropertyMapper<IContentView, IContentViewHandler>(Mapper)
		{
			[nameof(IView.Semantics)] = (handler, view) => handler.PlatformView.AccessibilityLabel = view.Semantics?.Description,
		})
		{
		}
	}

	[Fact]
	public async Task GroupedContentKeepsItsOwnSemanticText()
	{
		var child = new Button { Text = "Child action" };
		var view = new ContentView { Content = child };
		SemanticProperties.SetHint(view, "Choose an action");
		var handler = await CreateHandlerAsync<ContentViewHandler>(view);

		await InvokeOnMainThreadAsync(() =>
		{
			var native = handler.PlatformView;
			Assert.False(native.IsAccessibilityElement);
			Assert.True(native.ShouldGroupAccessibilityChildren);
			var nativeChild = Assert.IsAssignableFrom<UIView>(child.Handler?.PlatformView);
			Assert.True(nativeChild.IsAccessibilityElement);
			Assert.Null(native.AccessibilityLabel);
			Assert.Equal("Choose an action", native.AccessibilityHint);

			SemanticProperties.SetDescription(view, "Actions");
			Assert.Equal("Actions", native.AccessibilityLabel);
			view.ClearValue(SemanticProperties.DescriptionProperty);
			view.ClearValue(SemanticProperties.HintProperty);
			Assert.False(native.ShouldGroupAccessibilityChildren);
			Assert.Null(native.AccessibilityLabel);
			Assert.Null(native.AccessibilityHint);

			SemanticProperties.SetHint(view, "Choose again");
			Assert.True(native.ShouldGroupAccessibilityChildren);
			Assert.Equal("Choose again", native.AccessibilityHint);
		});
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public Task SemanticsScanDoesNotRestoreRoleOfReplacedContent(bool replay, bool remapNativeOnly) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ContentView();
			var host = new ContentView { Content = child };
			SemanticProperties.SetDescription(host, "Actions");
			bool clearNativeContent = false;
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
			mapper.AppendToMapping(nameof(IContentView.Content), (handler, _) =>
			{
				if (clearNativeContent)
					handler.PlatformView.ClearSubviews();
			});
			var handler = new ContentViewHandler(mapper);
			InitializeViewHandler(host, handler, MauiContext);
			var childNative = Assert.IsType<Microsoft.Maui.Platform.ContentView>(child.Handler!.PlatformView);
			using var provider = new IndexedAccessibilityContainer("Indexed");
			childNative.AddSubview(provider);
			handler.UpdateValue(nameof(IView.Semantics));
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			var replacement = new BoxView();
			provider.OnIndexedCount = () =>
			{
				if (remapNativeOnly)
				{
					clearNativeContent = true;
					handler.UpdateValue(nameof(IContentView.Content));
				}
				else
					host.Content = replacement;
			};
			if (replay)
				Assert.True(Microsoft.Maui.Platform.SemanticExtensions.RefreshContentSemantics(handler));
			else
				handler.UpdateValue(nameof(IView.Semantics));

			if (remapNativeOnly)
			{
				Assert.Same(child, host.Content);
				Assert.Empty(handler.PlatformView.Subviews);
			}
			else
				Assert.Same(replacement, host.Content);
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.False(handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task ClearingContentSemanticsRestoresNativeLabelAndHintAcrossRemaps() =>
		InvokeOnMainThreadAsync(() =>
		{
			var view = new ContentView { Content = new Button { Text = "Child action" } };
			var native = CreateHandler<NativeSemanticDefaultsContentViewHandler>(view).PlatformView;
			Assert.Equal("Native label", native.AccessibilityLabel);
			Assert.Equal("Native hint", native.AccessibilityHint);

			foreach (var label in new[] { "First override", "Second override" })
			{
				SemanticProperties.SetDescription(view, label);
				SemanticProperties.SetHint(view, "Semantic hint");
				Assert.Equal(label, native.AccessibilityLabel);
				Assert.Equal("Semantic hint", native.AccessibilityHint);

				view.ClearValue(SemanticProperties.DescriptionProperty);
				view.ClearValue(SemanticProperties.HintProperty);
				Assert.Equal("Native label", native.AccessibilityLabel);
				Assert.Equal("Native hint", native.AccessibilityHint);
			}
		});

	[Theory]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public Task ContentSemanticsPreservesNativeLeafAndHeadingDefaults(bool nativeLeaf, bool nativeHeading) =>
		InvokeOnMainThreadAsync(() =>
		{
			var view = new ContentView { Content = new Button { Text = "Child action" } };
			var handler = new NativeSemanticDefaultsContentViewHandler
			{
				NativeLeaf = nativeLeaf,
				NativeHeading = nativeHeading,
			};
			InitializeViewHandler(view, handler, MauiContext);
			var native = handler.PlatformView;
			Assert.Equal(nativeLeaf, native.IsAccessibilityElement);
			Assert.Equal(nativeHeading, (native.AccessibilityTraits & UIAccessibilityTrait.Header) != 0);
			Assert.True(Assert.IsAssignableFrom<UIView>(view.Content!.Handler?.PlatformView).IsAccessibilityElement);

			SemanticProperties.SetDescription(view, "Semantic description");

			Assert.True(native.IsAccessibilityElement);
			Assert.False(native.ShouldGroupAccessibilityChildren);
			Assert.Equal(nativeHeading, (native.AccessibilityTraits & UIAccessibilityTrait.Header) != 0);
		});

	sealed class NativeSemanticDefaultsContentViewHandler : ContentViewHandler
	{
		public bool NativeLeaf { get; init; }
		public bool NativeHeading { get; init; }

		protected override Microsoft.Maui.Platform.ContentView CreatePlatformView()
		{
			var native = base.CreatePlatformView();
			native.AccessibilityLabel = "Native label";
			native.AccessibilityHint = "Native hint";
			if (NativeLeaf)
				native.IsAccessibilityElement = true;
			if (NativeHeading)
				native.AccessibilityTraits |= UIAccessibilityTrait.Header;
			return native;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task AncestorRoleUsesFinalSemanticsUpdateOverride(bool hideBranch) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Child");
			var childHandler = CreateHandler<ExcludeAfterSemanticsContentViewHandler>(child);
			var host = new ContentView { Content = child };
			SemanticProperties.SetDescription(host, "Parent");
			var native = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(childHandler.PlatformView.IsAccessibilityElement);
			Assert.False(native.IsAccessibilityElement);
			Assert.True(native.ShouldGroupAccessibilityChildren);

			childHandler.HideBranch = hideBranch;
			SemanticProperties.SetHint(child, "Child hint");

			Assert.Equal(hideBranch, childHandler.PlatformView.IsAccessibilityElement);
			Assert.Equal(hideBranch, childHandler.PlatformView.AccessibilityElementsHidden);
			Assert.True(native.IsAccessibilityElement);
			Assert.False(native.ShouldGroupAccessibilityChildren);
		});

	sealed class ExcludeAfterSemanticsContentViewHandler : ContentViewHandler
	{
		public bool? HideBranch { get; set; }

		public override void UpdateValue(string property)
		{
			base.UpdateValue(property);
			if (property == nameof(IView.Semantics) && HideBranch is { } hideBranch)
			{
				if (hideBranch)
					PlatformView.AccessibilityElementsHidden = true;
				else
					PlatformView.IsAccessibilityElement = false;
			}
		}
	}

	[Fact]
	public Task ContentReplacementUsesFinalSemanticsUpdateOverride() =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Child");
			var childHandler = CreateHandler<HideAfterSemanticsContentViewHandler>(child);
			var host = new ContentView { Content = child };
			SemanticProperties.SetDescription(host, "Parent");
			var parentHandler = CreateHandler<CountingContentViewHandler>(host);
			var native = parentHandler.PlatformView;
			Assert.True(childHandler.PlatformView.IsAccessibilityElement);
			Assert.True(native.ShouldGroupAccessibilityChildren);

			int updates = parentHandler.SemanticsUpdates;
			childHandler.Exclude = true;
			child.Content = new BoxView();

			Assert.False(childHandler.PlatformView.IsAccessibilityElement);
			Assert.True(native.IsAccessibilityElement);
			Assert.False(native.ShouldGroupAccessibilityChildren);
			Assert.Equal(updates + 1, parentHandler.SemanticsUpdates);
		});

	sealed class HideAfterSemanticsContentViewHandler : ContentViewHandler
	{
		internal bool Exclude { get; set; }

		public override void UpdateValue(string property)
		{
			base.UpdateValue(property);
			if (property == nameof(IView.Semantics) && Exclude)
				PlatformView.IsAccessibilityElement = false;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ContentReplacementUsesFinalContentUpdateOverride(bool useTemplate) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Child");
			var childHandler = CreateHandler<HideAfterContentUpdateHandler>(child);
			var host = new ContentView { Content = child };
			SemanticProperties.SetDescription(host, "Parent");
			var parentHandler = CreateHandler<CountingContentViewHandler>(host);
			var native = parentHandler.PlatformView;
			Assert.True(childHandler.PlatformView.IsAccessibilityElement);
			Assert.False(native.IsAccessibilityElement);
			Assert.True(native.ShouldGroupAccessibilityChildren);

			int updates = parentHandler.SemanticsUpdates;

			void ReplaceContent()
			{
				if (useTemplate)
					child.ControlTemplate = new ControlTemplate(static () => new BoxView());
				else
					child.Content = new BoxView();
			}

			childHandler.HideContentBranch = true;
			ReplaceContent();

			Assert.True(childHandler.PlatformView.AccessibilityElementsHidden);
			Assert.True(native.IsAccessibilityElement);
			Assert.False(native.ShouldGroupAccessibilityChildren);
			Assert.Equal(updates + 1, parentHandler.SemanticsUpdates);

			childHandler.HideContentBranch = false;
			ReplaceContent();

			Assert.False(childHandler.PlatformView.AccessibilityElementsHidden);
			Assert.False(native.IsAccessibilityElement);
			Assert.True(native.ShouldGroupAccessibilityChildren);
		});

	sealed class HideAfterContentUpdateHandler : ContentViewHandler
	{
		internal bool HideContentBranch { get; set; }

		public override void UpdateValue(string property)
		{
			base.UpdateValue(property);
			if (property == nameof(IContentView.Content))
				PlatformView.AccessibilityElementsHidden = HideContentBranch;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task NestedSemanticsUpdateDoesNotPinContentRole(bool explicitOverride) =>
		InvokeOnMainThreadAsync(() =>
		{
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
			mapper.AppendToMapping(nameof(IContentView.Content), (handler, view) =>
			{
				if (view.Content is Grid)
				{
					handler.UpdateValue(nameof(IView.Semantics));
					if (explicitOverride)
						handler.PlatformView.IsAccessibilityElement = true;
				}
			});
			var host = new ContentView { Content = new Button { Text = "Before" } };
			SemanticProperties.SetDescription(host, "Actions");
			var handler = new ContentViewHandler(mapper);
			InitializeViewHandler(host, handler, MauiContext);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			var grid = new Grid();
			host.Content = grid;
			Assert.True(handler.PlatformView.IsAccessibilityElement);

			grid.Add(new Button { Text = "After" });
			Assert.Equal(explicitOverride, handler.PlatformView.IsAccessibilityElement);
			Assert.Equal(!explicitOverride, handler.PlatformView.ShouldGroupAccessibilityChildren);
		});

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, true)]
	[InlineData(false, false)]
	public Task NestedContentMappingPreservesLastRoleWrite(bool finalRole, bool sameTarget) =>
		InvokeOnMainThreadAsync(() =>
		{
			bool nested = false;
			ContentView? other = null;
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
			mapper.AppendToMapping(nameof(IContentView.Content), (handler, view) =>
			{
				if (view.Content is not BoxView)
					return;

				if (nested)
				{
					handler.PlatformView.IsAccessibilityElement = finalRole;
					return;
				}

				handler.PlatformView.IsAccessibilityElement = !finalRole;
				nested = true;
				if (other is null)
					handler.UpdateValue(nameof(IContentView.Content));
				else
					other.Content = new BoxView();
				nested = false;
			});
			if (!sameTarget)
			{
				other = new ContentView { Content = new Button { Text = "Other" } };
				SemanticProperties.SetDescription(other, "Other actions");
				InitializeViewHandler(other, new ContentViewHandler(mapper), MauiContext);
			}
			var host = new ContentView { Content = new Button { Text = "Before" } };
			SemanticProperties.SetDescription(host, "Actions");
			var handler = new ContentViewHandler(mapper);
			InitializeViewHandler(host, handler, MauiContext);
			Assert.True(handler.PlatformView.ShouldGroupAccessibilityChildren);

			host.Content = new BoxView();

			Assert.Equal(sameTarget ? finalRole : !finalRole, handler.PlatformView.IsAccessibilityElement);
			if (other is not null)
				Assert.Equal(finalRole, Assert.IsType<ContentViewHandler>(other.Handler).PlatformView.IsAccessibilityElement);
		});

	[Fact]
	public Task ContentAttachmentStopsWhenPostBulkSemanticsDisconnectsHandler() =>
		InvokeOnMainThreadAsync(() =>
		{
			var host = new ContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(host, "Actions");
			bool disconnectedAfterBulkMapping = false;
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), (handler, _) =>
			{
				if (!handler.IsMappingProperties())
				{
					disconnectedAfterBulkMapping = true;
					handler.DisconnectHandler();
				}
			});
			IElementHandler handler = new ContentViewHandler(mapper);
			handler.SetMauiContext(MauiContext);

			handler.SetVirtualView(host);

			Assert.True(disconnectedAfterBulkMapping);
			Assert.Null(handler.VirtualView);
			Assert.Null(handler.PlatformView);
		});

	[Fact]
	public Task ContentReplacementStopsWhenChildSemanticsDisconnectsOuterHandler() =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ReentrantSemanticsContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Actions");
			bool disconnected = false;
			var host = new ContentView { Content = new BoxView() };
			IElementHandler? outer = null;
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), (handler, _) =>
			{
				if (!handler.IsMappingProperties() && !disconnected)
				{
					disconnected = true;
					outer!.DisconnectHandler();
				}
			});
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<ReentrantSemanticsContentView>(_ => new ContentViewHandler(mapper))));
			outer = CreateHandler<ContentViewHandler>(host);

			host.Content = child;

			Assert.True(disconnected);
			Assert.Null(Assert.IsType<ContentViewHandler>(child.Handler).PlatformView.Superview);
			Assert.Null(outer.VirtualView);
			Assert.Null(outer.PlatformView);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task BorderAttachmentStopsWhenChildSemanticsInvalidatesContent(bool disconnectHandler) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ReentrantSemanticsContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Child");
			var replacement = new BoxView();
			var border = new Border { Content = new BoxView() };
			SemanticProperties.SetDescription(border, "Actions");
			bool invalidated = false;
			IElementHandler? outer = null;
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), (handler, _) =>
			{
				if (!invalidated && !handler.IsMappingProperties())
				{
					invalidated = true;
					if (disconnectHandler)
						outer!.DisconnectHandler();
					else
						border.Content = replacement;
				}
			});
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<ReentrantSemanticsContentView>(_ => new ContentViewHandler(mapper))));

			var handler = CreateHandler<BorderHandler>(border);
			var native = handler.PlatformView;
			outer = handler;

			border.Content = child;

			Assert.True(invalidated);
			Assert.Null(Assert.IsAssignableFrom<UIView>(child.Handler?.PlatformView).Superview);
			if (disconnectHandler)
			{
				Assert.Null(outer.PlatformView);
				Assert.Empty(native.Subviews);
			}
			else
			{
				Assert.Same(replacement, border.Content);
				Assert.Same(replacement.Handler!.PlatformView, Assert.Single(native.Subviews));
			}
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task LayoutInsertionStopsWhenChildSemanticsInvalidatesInsertion(bool disconnectHandler) =>
		InvokeOnMainThreadAsync(() =>
		{
			var layout = new Grid();
			var child = new ReentrantSemanticsContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Actions");
			bool insertionInvalidated = false;
			LayoutHandler? layoutHandler = null;
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), (handler, _) =>
			{
				if (!insertionInvalidated && !handler.IsMappingProperties())
				{
					insertionInvalidated = true;
					if (disconnectHandler)
						layoutHandler!.DisconnectHandler();
					else
						layout.Remove(child);
				}
			});
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<ReentrantSemanticsContentView>(_ => new ContentViewHandler(mapper))));
			layoutHandler = CreateHandler<LayoutHandler>(layout);

			layout.Add(child);

			Assert.True(insertionInvalidated);
			if (disconnectHandler)
			{
				Assert.Null(((IElementHandler)layoutHandler).PlatformView);
				Assert.Null(((IElementHandler)layoutHandler).VirtualView);
				Assert.Null(layout.Handler);
			}
			else
			{
				Assert.Empty(layout);
				Assert.Same(layoutHandler, layout.Handler);
				Assert.Empty(layoutHandler.PlatformView.Subviews);
			}
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task LayoutRemovalStopsWhenIndexedProviderChangesHandlerOwnership(bool reassign) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ContentView();
			var layout = new Grid { child };
			var replacement = new Grid { new BoxView() };
			var handler = CreateHandler<LayoutHandler>(layout);
			var nativeLayout = handler.PlatformView;
			var native = Assert.IsType<Microsoft.Maui.Platform.ContentView>(child.Handler!.PlatformView);
			using var provider = new IndexedAccessibilityContainer("Indexed");
			using var key = new NSString("accessibilityElements");
			using var elements = NSArray.FromNSObjects(provider);
			native.SetValueForKey(elements, key);
			try
			{
				bool ownershipChanged = false;
				provider.OnIndexedCount = () =>
				{
					ownershipChanged = true;
					if (reassign)
						handler.SetVirtualView(replacement);
					else
						handler.DisconnectHandler();
				};

				Assert.True(layout.Remove(child));
				Assert.True(ownershipChanged);
				Assert.Null(layout.Handler);
				if (reassign)
				{
					Assert.Same(replacement, handler.VirtualView);
					Assert.Same(replacement[0].Handler!.PlatformView, Assert.Single(nativeLayout.Subviews));
				}
				else
				{
					Assert.Null(((IElementHandler)handler).PlatformView);
					Assert.Null(((IElementHandler)handler).VirtualView);
					Assert.Empty(nativeLayout.Subviews);
				}
			}
			finally
			{
				if (native.Handle != IntPtr.Zero)
					native.SetValueForKey(null, key);
			}
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task LayoutRemovalRefreshesAncestorAfterEmptyIndexedProviderExposesSibling(bool nestedProvider) =>
		InvokeOnMainThreadAsync(() =>
		{
			var providerOwner = new ContentView();
			var outgoing = nestedProvider ? new ContentView { Content = providerOwner } : providerOwner;
			var sibling = new BoxView();
			var layout = new Grid { outgoing, sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Actions");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			var nativeOutgoing = Assert.IsAssignableFrom<UIView>(outgoing.Handler!.PlatformView);
			var nativeProviderOwner = Assert.IsType<Microsoft.Maui.Platform.ContentView>(providerOwner.Handler!.PlatformView);
			var nativeSibling = Assert.IsAssignableFrom<UIView>(sibling.Handler!.PlatformView);
			Assert.True(nativeHost.IsAccessibilityElement);
			Assert.False(nativeSibling.IsAccessibilityElement);

			using var provider = new IndexedAccessibilityContainer("IndexedEmpty");
			using var key = new NSString("accessibilityElements");
			using var elements = NSArray.FromNSObjects(provider);
			nativeProviderOwner.SetValueForKey(elements, key);
			try
			{
				provider.OnIndexedCount = () => nativeSibling.IsAccessibilityElement = true;

				Assert.True(layout.Remove(outgoing));

				Assert.Null(nativeOutgoing.Superview);
				Assert.True(nativeSibling.IsAccessibilityElement);
				Assert.False(nativeHost.IsAccessibilityElement);
				Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				if (nativeProviderOwner.Handle != IntPtr.Zero)
					nativeProviderOwner.SetValueForKey(null, key);
			}
		});

	[Fact]
	public Task LayoutRemovalRefreshesAncestorAfterExplicitEntryExposesSibling() =>
		InvokeOnMainThreadAsync(() =>
		{
			var outgoing = new ContentView();
			var sibling = new BoxView();
			var layout = new Grid { outgoing, sibling };
			var host = new ContentView { Content = layout };
			SemanticProperties.SetDescription(host, "Actions");
			var nativeHost = CreateHandler<ContentViewHandler>(host).PlatformView;
			var nativeOutgoing = Assert.IsAssignableFrom<UIView>(outgoing.Handler!.PlatformView);
			var nativeSibling = Assert.IsAssignableFrom<UIView>(sibling.Handler!.PlatformView);
			Assert.True(nativeHost.IsAccessibilityElement);
			Assert.False(nativeSibling.IsAccessibilityElement);

			bool invokedGetter = false;
			using var entry = new DecorativeAccessibilityEntry
			{
				OnReadRole = () =>
				{
					invokedGetter = true;
					nativeSibling.IsAccessibilityElement = true;
				}
			};
			using var key = new NSString("accessibilityElements");
			using var elements = NSArray.FromNSObjects(entry);
			nativeOutgoing.SetValueForKey(elements, key);
			try
			{
				Assert.False(invokedGetter);
				Assert.True(layout.Remove(outgoing));
				Assert.Null(nativeOutgoing.Superview);
				Assert.True(invokedGetter);
				Assert.True(nativeSibling.IsAccessibilityElement);
				Assert.False(nativeHost.IsAccessibilityElement);
				Assert.True(nativeHost.ShouldGroupAccessibilityChildren);
			}
			finally
			{
				if (nativeOutgoing.Handle != IntPtr.Zero)
					nativeOutgoing.SetValueForKey(null, key);
			}
		});

	sealed class DecorativeAccessibilityEntry : NSObject
	{
		public Action? OnReadRole { get; init; }

		[Export("isAccessibilityElement")]
		public bool ReadAccessibilityRole()
		{
			OnReadRole?.Invoke();
			return false;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task LayoutRemovalDoesNotDetachChildReattachedByIndexedProvider(bool reinsertInSameLayout) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ContentView();
			var layout = new Grid { child };
			var destination = new ContentView();
			var sourceHandler = CreateHandler<LayoutHandler>(layout);
			var destinationHandler = CreateHandler<ContentViewHandler>(destination);
			var native = Assert.IsType<Microsoft.Maui.Platform.ContentView>(child.Handler!.PlatformView);
			using var provider = new IndexedAccessibilityContainer("Indexed");
			using var key = new NSString("accessibilityElements");
			using var elements = NSArray.FromNSObjects(provider);
			native.SetValueForKey(elements, key);
			try
			{
				provider.OnIndexedCount = () =>
				{
					if (reinsertInSameLayout)
						layout.Add(child);
					else
						destination.Content = child;
				};

				Assert.True(layout.Remove(child));

				Assert.Same(sourceHandler, layout.Handler);
				if (reinsertInSameLayout)
				{
					Assert.Same(child, Assert.Single(layout));
					Assert.Same(native, Assert.Single(sourceHandler.PlatformView.Subviews));
					Assert.Same(sourceHandler.PlatformView, native.Superview);
				}
				else
				{
					Assert.Empty(sourceHandler.PlatformView.Subviews);
					Assert.Same(child, ((IContentView)destination).PresentedContent);
					Assert.Same(destinationHandler.PlatformView, native.Superview);
				}
			}
			finally
			{
				if (native.Handle != IntPtr.Zero)
					native.SetValueForKey(null, key);
			}
		});

	[Theory]
	[InlineData(false, "Indexed", 0, false)]
	[InlineData(true, "Indexed", 0, false)]
	[InlineData(true, "IndexedEmpty", 0, false)]
	[InlineData(true, "Indexed", 1, false)]
	[InlineData(true, "Indexed", 1, true)]
	public Task LayoutReplacementDoesNotRemoveChildReattachedByIndexedProvider(
		bool sameLayout, string providerMode, int targetIndex, bool insert) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ContentView();
			var layout = new Grid { child };
			var sibling = new BoxView();
			if (targetIndex != 0)
				layout.Add(sibling);
			var replacement = new Grid();
			var handler = CreateHandler<LayoutHandler>(layout);
			var nativeLayout = handler.PlatformView;
			var native = Assert.IsType<Microsoft.Maui.Platform.ContentView>(child.Handler!.PlatformView);
			using var provider = new IndexedAccessibilityContainer(providerMode);
			using var key = new NSString("accessibilityElements");
			using var elements = NSArray.FromNSObjects(provider);
			native.SetValueForKey(elements, key);
			try
			{
				provider.OnIndexedCount = () =>
				{
					if (insert)
						layout.Insert(targetIndex, child);
					else if (sameLayout)
						layout[targetIndex] = child;
					else
					{
						replacement.Add(child);
						handler.SetVirtualView(replacement);
					}
				};

				var newChild = new BoxView();
				layout[0] = newChild;

				var expectedLayout = sameLayout ? layout : replacement;
				Assert.Same(expectedLayout, handler.VirtualView);
				Assert.Same(child, expectedLayout[targetIndex]);
				if (targetIndex != 0)
				{
					var subviews = nativeLayout.Subviews;
					Assert.Equal(insert ? 3 : 2, subviews.Length);
					Assert.Same(newChild.Handler!.PlatformView, subviews[0]);
					Assert.Same(native, subviews[1]);
					if (insert)
						Assert.Same(sibling.Handler!.PlatformView, subviews[2]);
				}
				else
					Assert.Same(native, Assert.Single(nativeLayout.Subviews));
				Assert.Same(nativeLayout, native.Superview);
			}
			finally
			{
				if (native.Handle != IntPtr.Zero)
					native.SetValueForKey(null, key);
			}
		});

	[Fact]
	public Task LayoutCanReplaceNativeImageAfterItsHandlerDisconnects() =>
		InvokeOnMainThreadAsync(() =>
		{
			var image = new Image();
			var layout = new Grid { image };
			var handler = CreateHandler<LayoutHandler>(layout);
			IElementHandler imageHandler = Assert.IsType<ImageHandler>(image.Handler);
			var native = Assert.IsType<MauiImageView>(Assert.Single(handler.PlatformView.Subviews));
			imageHandler.DisconnectHandler();
			Assert.Null(imageHandler.PlatformView);
			Assert.Same(handler.PlatformView, native.Superview);
			var replacement = new BoxView();

			layout[0] = replacement;

			Assert.Same(replacement.Handler!.PlatformView, Assert.Single(handler.PlatformView.Subviews));
			Assert.Null(native.Superview);
			GC.KeepAlive(imageHandler);
		});

	[Fact]
	public Task LayoutReplacementInsertsPendingChildWhenIndexedProviderMovesOutgoingChild() =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ContentView();
			var layout = new Grid { child };
			var destination = new ContentView();
			var root = CreateHandler<LayoutHandler>(new Grid { layout, destination });
			var nativeLayout = Assert.IsType<LayoutView>(layout.Handler!.PlatformView);
			var nativeDestination = Assert.IsType<Microsoft.Maui.Platform.ContentView>(destination.Handler!.PlatformView);
			var native = Assert.IsType<Microsoft.Maui.Platform.ContentView>(child.Handler!.PlatformView);
			using var provider = new IndexedAccessibilityContainer("Indexed");
			using var key = new NSString("accessibilityElements");
			using var elements = NSArray.FromNSObjects(provider);
			native.SetValueForKey(elements, key);
			try
			{
				provider.OnIndexedCount = () => destination.Content = child;
				var replacement = new BoxView();
				layout[0] = replacement;

				Assert.Same(root.PlatformView, nativeDestination.Superview);
				Assert.Same(child, destination.Content);
				Assert.Same(nativeDestination, native.Superview);
				Assert.Same(native, Assert.Single(nativeDestination.Subviews));
				Assert.Same(replacement, Assert.Single(layout));
				Assert.Same(replacement.Handler!.PlatformView, Assert.Single(nativeLayout.Subviews));
			}
			finally
			{
				if (native.Handle != IntPtr.Zero)
					native.SetValueForKey(null, key);
			}
		});

	[Fact]
	public Task LayoutReplacementContinuesWhenIndexedProviderDisposesDetachedOutgoingView() =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ContentView();
			var layout = new Grid { child };
			var handler = CreateHandler<LayoutHandler>(layout);
			var native = Assert.IsType<Microsoft.Maui.Platform.ContentView>(child.Handler!.PlatformView);
			using var provider = new IndexedAccessibilityContainer("IndexedEmpty");
			using var key = new NSString("accessibilityElements");
			using var elements = NSArray.FromNSObjects(provider);
			native.SetValueForKey(elements, key);
			provider.OnIndexedCount = () =>
			{
				native.RemoveFromSuperview();
				native.Dispose();
			};

			var replacement = new BoxView();
			layout[0] = replacement;

			Assert.Equal(IntPtr.Zero, native.Handle);
			Assert.Same(replacement, Assert.Single(layout));
			Assert.Same(replacement.Handler!.PlatformView, Assert.Single(handler.PlatformView.Subviews));
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task LayoutReplacementStopsWhenChildSemanticsChangesOwnership(bool reassign) =>
		InvokeOnMainThreadAsync(() =>
		{
			var layout = new Grid { new BoxView() };
			var reassigned = new Grid { new BoxView() };
			var child = new ReentrantSemanticsContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Actions");
			LayoutHandler? layoutHandler = null;
			bool ownershipChanged = false;
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), (handler, _) =>
			{
				if (ownershipChanged || handler.IsMappingProperties())
					return;

				ownershipChanged = true;
				if (reassign)
					layoutHandler!.SetVirtualView(reassigned);
				else
					layoutHandler!.DisconnectHandler();
			});
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<ReentrantSemanticsContentView>(_ => new ContentViewHandler(mapper))));
			layoutHandler = CreateHandler<LayoutHandler>(layout);
			var native = layoutHandler.PlatformView;

			layout[0] = child;

			Assert.True(ownershipChanged);
			Assert.Null(layout.Handler);
			if (reassign)
			{
				Assert.Same(reassigned, layoutHandler.VirtualView);
				Assert.Same(reassigned[0].Handler!.PlatformView, Assert.Single(native.Subviews));
			}
			else
			{
				Assert.Null(((IElementHandler)layoutHandler).PlatformView);
				Assert.Null(((IElementHandler)layoutHandler).VirtualView);
				Assert.Empty(native.Subviews);
			}
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task InitialLayoutPopulationStopsWhenChildSemanticsChangesOwnership(bool reassign) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ReentrantSemanticsContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Child");
			var original = new Grid { child };
			var replacement = new Grid { new BoxView() };
			var handler = new LayoutHandler();
			IElementHandler attachment = handler;
			LayoutView? originalNative = null;
			RegisterPostBulkChildSemantics(() =>
			{
				originalNative = handler.PlatformView;
				if (reassign)
					handler.SetVirtualView(replacement);
				else
					attachment.DisconnectHandler();
			});
			attachment.SetMauiContext(MauiContext);

			handler.SetVirtualView(original);

			var native = Assert.IsType<LayoutView>(originalNative);
			Assert.Null(original.Handler);
			Assert.Null(Assert.IsAssignableFrom<UIView>(child.Handler?.PlatformView).Superview);
			if (reassign)
			{
				Assert.Same(replacement, handler.VirtualView);
				Assert.Same(replacement, native.CrossPlatformLayout);
				Assert.Same(replacement[0].Handler?.PlatformView, Assert.Single(native.Subviews));
			}
			else
			{
				Assert.Null(attachment.PlatformView);
				Assert.Null(attachment.VirtualView);
				Assert.Empty(native.Subviews);
			}
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task InitialLayoutPopulationDoesNotReattachRemovedChild(bool reparent) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ReentrantSemanticsContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Child");
			var sibling = new BoxView();
			var layout = new Grid { child, sibling };
			var destination = new ContentView();
			RegisterPostBulkChildSemantics(() =>
			{
				Assert.True(layout.Remove(child));
				if (reparent)
					destination.Content = child;
			});
			var destinationHandler = CreateHandler<ContentViewHandler>(destination);

			var handler = CreateHandler<LayoutHandler>(layout);

			Assert.Same(sibling.Handler!.PlatformView, Assert.Single(handler.PlatformView.Subviews));
			var childNative = Assert.IsAssignableFrom<UIView>(child.Handler?.PlatformView);
			Assert.Same(reparent ? destinationHandler.PlatformView : null, childNative.Superview);
		});

	void RegisterPostBulkChildSemantics(Action callback, int invocationLimit = 1)
	{
		var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
		int invocations = 0;
		mapper.AppendToMapping(nameof(IView.Semantics), (handler, _) =>
		{
			if (invocations == invocationLimit || handler.IsMappingProperties())
				return;

			invocations++;
			callback();
		});
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			handlers.AddHandler<ReentrantSemanticsContentView>(_ => new ContentViewHandler(mapper))));
	}

	sealed class ReentrantSemanticsContentView : ContentView
	{
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public Task InitialLayoutPopulationUsesReplacementInsteadOfStaleSibling(bool replaceAttachedSibling, bool replaceAgain) =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ReentrantSemanticsContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Child");
			var sibling = new BoxView();
			var replacement = new Button { Text = "Replacement" };
			var intermediate = new ReentrantSemanticsContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(intermediate, "Intermediate");
			var layout = replaceAttachedSibling ? new Grid { sibling, child } : new Grid { child, sibling };
			int index = replaceAttachedSibling ? 0 : 1;
			int replacements = 0;
			RegisterPostBulkChildSemantics(
				() => layout[index] = ++replacements == 1 && replaceAgain ? intermediate : replacement,
				invocationLimit: replaceAgain ? 2 : 1);

			var handler = CreateHandler<LayoutHandler>(layout);

			Assert.Equal(replaceAgain ? 2 : 1, replacements);
			var subviews = handler.PlatformView.Subviews;
			Assert.Equal(2, subviews.Length);
			Assert.Same(replacement.Handler!.PlatformView, subviews[index]);
			Assert.Same(child.Handler!.PlatformView, subviews[1 - index]);
			Assert.Null((sibling.Handler?.PlatformView as UIView)?.Superview);
			Assert.Null((intermediate.Handler?.PlatformView as UIView)?.Superview);
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task LayoutReattachmentStopsWhenAncestorSemanticsChangesOwnership(bool reassign) =>
		InvokeOnMainThreadAsync(() =>
		{
			var original = new Grid();
			var replacement = new Grid { new BoxView() };
			var reassigned = new Grid { new BoxView() };
			var host = new ContentView { Content = original };
			SemanticProperties.SetDescription(host, "Actions");
			IElementHandler? layoutHandler = null;
			bool ownershipChangedAfterBulkMapping = false;
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), (_, _) =>
			{
				if (layoutHandler is { } attached && ReferenceEquals(attached.VirtualView, replacement)
					&& !attached.IsMappingProperties())
				{
					ownershipChangedAfterBulkMapping = true;
					if (reassign)
						attached.SetVirtualView(reassigned);
					else
						attached.DisconnectHandler();
				}
			});
			InitializeViewHandler(host, new ContentViewHandler(mapper), MauiContext);
			layoutHandler = Assert.IsType<LayoutHandler>(original.Handler);
			var native = Assert.IsType<LayoutView>(layoutHandler.PlatformView);
			Assert.NotNull(native.Superview);

			layoutHandler.SetVirtualView(replacement);

			Assert.True(ownershipChangedAfterBulkMapping);
			Assert.Null(replacement.Handler);
			Assert.Null(replacement[0].Handler);
			if (reassign)
			{
				Assert.Same(reassigned, layoutHandler.VirtualView);
				Assert.Same(reassigned, native.View);
				Assert.NotNull(reassigned[0].Handler);
			}
			else
			{
				Assert.Null(layoutHandler.VirtualView);
				Assert.Null(layoutHandler.PlatformView);
			}
		});

	[Fact]
	public Task GestureChangeUsesFinalSemanticsUpdateOverride() =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new ContentView { Content = new BoxView() };
			SemanticProperties.SetDescription(child, "Child");
			var childHandler = CreateHandler<HideAfterSemanticsContentViewHandler>(child);
			childHandler.Exclude = true;
			childHandler.UpdateValue(nameof(IView.Semantics));
			var host = new ContentView { Content = child };
			SemanticProperties.SetDescription(host, "Parent");
			var native = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.False(childHandler.PlatformView.IsAccessibilityElement);
			Assert.True(native.IsAccessibilityElement);

			child.GestureRecognizers.Add(new PanGestureRecognizer());

			Assert.False(childHandler.PlatformView.IsAccessibilityElement);
			Assert.True(native.IsAccessibilityElement);
			Assert.False(native.ShouldGroupAccessibilityChildren);
		});

	[Fact]
	public Task AncestorRoleUsesFinalLabelSemanticsUpdateOverride() =>
		InvokeOnMainThreadAsync(() =>
		{
			var child = new Label { Text = "Child" };
			SemanticProperties.SetDescription(child, "Child");
			var childHandler = CreateHandler<HideAfterSemanticsLabelHandler>(child);
			var host = new ContentView { Content = child };
			SemanticProperties.SetDescription(host, "Parent");
			var native = CreateHandler<ContentViewHandler>(host).PlatformView;
			Assert.True(childHandler.PlatformView.IsAccessibilityElement);
			Assert.False(native.IsAccessibilityElement);
			Assert.True(native.ShouldGroupAccessibilityChildren);

			childHandler.HideBranch = true;
			SemanticProperties.SetHint(child, "Child hint");

			Assert.True(childHandler.PlatformView.AccessibilityElementsHidden);
			Assert.True(native.IsAccessibilityElement);
			Assert.False(native.ShouldGroupAccessibilityChildren);
		});

	sealed class HideAfterSemanticsLabelHandler : LabelHandler
	{
		internal bool HideBranch { get; set; }

		public override void UpdateValue(string property)
		{
			base.UpdateValue(property);
			if (property == nameof(IView.Semantics) && HideBranch)
				PlatformView.AccessibilityElementsHidden = true;
		}
	}

	[Fact]
	public Task HeadingWithoutTextDoesNotHideChildActions() =>
		InvokeOnMainThreadAsync(() =>
		{
			var action = new Button { Text = "Action" };
			var host = new ContentView { Content = action };
			SemanticProperties.SetHeadingLevel(host, SemanticHeadingLevel.Level1);
			var native = CreateHandler<ContentViewHandler>(host).PlatformView;
			var nativeAction = Assert.IsAssignableFrom<UIView>(action.Handler?.PlatformView);
			Assert.False(native.IsAccessibilityElement);
			Assert.True(nativeAction.IsAccessibilityElement);
			Assert.True((native.AccessibilityTraits & UIAccessibilityTrait.Header) != 0);

			SemanticProperties.SetDescription(host, "Actions");
			Assert.True(native.IsAccessibilityElement);
			host.ClearValue(SemanticProperties.DescriptionProperty);
			Assert.False(native.IsAccessibilityElement);
			Assert.True((native.AccessibilityTraits & UIAccessibilityTrait.Header) != 0);

			AutomationProperties.SetIsInAccessibleTree(host, true);
			Assert.True(native.IsAccessibilityElement);
			host.ClearValue(AutomationProperties.IsInAccessibleTreeProperty);
			Assert.False(native.IsAccessibilityElement);
		});

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public Task TextInputReattachmentStopsWhenAncestorSemanticsDisconnectsHandler(bool multiline, bool excludeWithChildren) =>
		InvokeOnMainThreadAsync(() =>
		{
			InputView original = multiline ? new Editor() : new Entry();
			InputView replacement = multiline ? new Editor { IsVisible = false } : new Entry { IsVisible = false };
			if (excludeWithChildren)
				AutomationProperties.SetExcludedWithChildren(replacement, true);
			var host = new ContentView { Content = original };
			SemanticProperties.SetDescription(host, "Field");
			IElementHandler? input = null;
			bool disconnected = false;
			var mapper = new PropertyMapper<IContentView, IContentViewHandler>(ContentViewHandler.Mapper);
			mapper.AppendToMapping(nameof(IView.Semantics), (_, _) =>
			{
				if (input is { } attached && ReferenceEquals(attached.VirtualView, replacement))
				{
					Assert.False(attached.IsMappingProperties());
					if (excludeWithChildren)
						Assert.True(Assert.IsAssignableFrom<UIView>(attached.PlatformView).AccessibilityElementsHidden);
					disconnected = true;
					attached.DisconnectHandler();
				}
			});
			InitializeViewHandler(host, new ContentViewHandler(mapper), MauiContext);
			input = Assert.IsAssignableFrom<IElementHandler>(original.Handler);
			Assert.NotNull(Assert.IsAssignableFrom<UIView>(input.PlatformView).Superview);

			input.SetVirtualView(replacement);

			Assert.True(disconnected);
			Assert.Null(input.PlatformView);
			Assert.Null(input.VirtualView);
		});

	[Fact]
	public async Task HeadingRetainsAnAccessibleFocusStop()
	{
		var border = new Border { Content = new Button { Text = "Child action" } };
		SemanticProperties.SetDescription(border, "Actions");
		SemanticProperties.SetHeadingLevel(border, SemanticHeadingLevel.Level1);
		var handler = await CreateHandlerAsync<BorderHandler>(border);

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.True(handler.PlatformView.IsAccessibilityElement);
			Assert.True((handler.PlatformView.AccessibilityTraits & UIAccessibilityTrait.Header) != 0);
		});
	}
}
