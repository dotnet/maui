#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CoreAnimation;
using CoreGraphics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ImageButtonHandlerTests
	{
		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task BoundsObservationStartsWhenAnArrangedButtonGetsACornerRadius(bool hasGradient, bool temporarilyClipped)
		{
			var imageButton = new ImageButtonStub
			{
				Width = 50,
				Height = 50,
				DesiredSize = new Size(50, 50),
				CornerRadius = -1
			};
			if (hasGradient)
				imageButton.Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue);

			await GetValueAsync(imageButton, handler =>
			{
				handler.PlatformArrange(new Rect(0, 0, 50, 50));
				LayoutImageButton(handler);
				var button = Assert.IsType<MauiImageButton>(handler.PlatformView);
				var observationField = GetImageButtonField("_boundsObservation");
				var backgroundObservationField = GetImageButtonField("_backgroundBoundsObservation");
				var background = hasGradient
					? Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer")
					: null;
				Assert.NotNull(button.Window);
				Assert.Null(observationField.GetValue(button));
				Assert.Null(backgroundObservationField.GetValue(button));
				Assert.NotNull(GetImageButtonField("_radiusObservation").GetValue(button));
				if (background is not null)
				{
					Assert.NotNull(GetImageButtonField("_backgroundRadiusObservation").GetValue(button));
					background.MasksToBounds = temporarilyClipped;
				}

				imageButton.CornerRadius = 100;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.NotNull(observationField.GetValue(button));
				Assert.Equal(25, (double)button.Layer.CornerRadius, Precision);

				button.Bounds = new CGRect(0, 0, 40, 40);
				Assert.Equal(20, (double)button.Layer.CornerRadius, Precision);
				if (background is not null)
				{
					Assert.NotNull(backgroundObservationField.GetValue(button));
					if (!temporarilyClipped)
						Assert.Equal(20, (double)background.CornerRadius, Precision);
					background.MasksToBounds = false;
					background.Bounds = new CGRect(0, 0, 30, 30);
					Assert.Equal(15, (double)background.CornerRadius, Precision);
					Assert.Equal(20, (double)button.Layer.CornerRadius, Precision);
				}
				return true;
			}, attachAndRun: true);
		}

		static FieldInfo GetImageButtonField(string name) =>
			typeof(MauiImageButton).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
				?? throw new MissingFieldException(typeof(MauiImageButton).FullName, name);

		[Fact]
		public async Task GradientCornerRadiusUpdatesWhenResized()
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				Width = 50,
				Height = 50,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			var radii = await GetValueAsync(imageButton, handler =>
			{
				double GetGradientCornerRadius()
				{
					var backgroundLayer = handler.PlatformView.Layer.Sublayers?.FirstOrDefault(layer => layer.Name == "MauiBackgroundLayer");
					Assert.NotNull(backgroundLayer);
					return backgroundLayer.CornerRadius;
				}

				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				LayoutImageButton(handler);
				var initialRadius = GetGradientCornerRadius();

				var resizedBounds = new Microsoft.Maui.Graphics.Rect(0, 0, 40, 40);
				handler.PlatformArrange(resizedBounds);
				LayoutImageButton(handler);
				var resizedRadius = GetGradientCornerRadius();
				handler.PlatformArrange(resizedBounds);
				LayoutImageButton(handler);

				return (initialRadius, resizedRadius, sameSizeRadius: GetGradientCornerRadius());
			});

			Assert.Equal(25, radii.initialRadius, Precision);
			Assert.Equal(20, radii.resizedRadius, Precision);
			Assert.Equal(20, radii.sameSizeRadius, Precision);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ConfigurationRefreshPreservesImageButtonCornerRadius(bool useNativeRadius)
		{
			var imageButton = new ImageButtonStub
			{
				Width = 50,
				Height = 50,
				DesiredSize = new Size(50, 50),
				CornerRadius = 100
			};

			await GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				Assert.NotNull(button.Configuration);
				handler.PlatformArrange(new Rect(0, 0, 50, 50));
				LayoutImageButton(handler);
				Assert.Equal(25, (double)button.Layer.CornerRadius, Precision);
				if (useNativeRadius)
					button.Layer.CornerRadius = 7;

				using var renderer = new UIGraphicsImageRenderer(new CGSize(12, 12));
				using var image = renderer.CreateImage(context => context.CGContext.FillRect(new CGRect(0, 0, 12, 12)));
				button.SetImage(image, UIControlState.Normal);
				button.SetNeedsUpdateConfiguration();
				handler.PlatformArrange(new Rect(0, 0, 40, 40));
				LayoutImageButton(handler);

				Assert.NotNull(button.ImageView.Image);
				Assert.Equal(useNativeRadius ? 7 : 20, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task CornerRadiusUsesFinalNativeBoundsWhenWrapperSizeIsUnchanged(bool constrainMinimumWidth)
		{
			var mappingCalls = 0;
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius), (_, _) => mappingCalls++);
			var arrangedHeight = constrainMinimumWidth ? 50 : 40;
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				Width = 50,
				Height = arrangedHeight,
				CornerRadius = 10,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, arrangedHeight),
				PropertyMapperOverrides = mapper
			};
			if (constrainMinimumWidth)
				imageButton.MinimumWidth = 50;
			else
				imageButton.MaximumHeight = 40;

			await GetValueAsync(imageButton, handler =>
			{
				var rect = new Microsoft.Maui.Graphics.Rect(0, 0, 50, arrangedHeight);
				handler.PlatformArrange(rect);
				LayoutImageButton(handler);

				if (constrainMinimumWidth)
				{
					imageButton.Width = 20;
					handler.UpdateValue(nameof(IView.Width));
					Assert.Equal(20, (double)handler.PlatformView.Bounds.Width, Precision);
					imageButton.CornerRadius = 20;
				}
				else
				{
					imageButton.Height = 50;
					handler.UpdateValue(nameof(IView.Height));
					Assert.Equal(50, (double)handler.PlatformView.Bounds.Height, Precision);
					imageButton.CornerRadius = 100;
				}

				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Equal(constrainMinimumWidth ? 10 : 25, (double)handler.PlatformView.Layer.CornerRadius, Precision);

				handler.PlatformArrange(rect);
				handler.ContainerView!.SetNeedsLayout();
				LayoutImageButton(handler);

				var backgroundLayer = Assert.Single(handler.PlatformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(50, (double)handler.PlatformView.Bounds.Width, Precision);
				Assert.Equal(arrangedHeight, (double)handler.PlatformView.Bounds.Height, Precision);
				Assert.Equal(20, (double)backgroundLayer.CornerRadius, Precision);
				Assert.Equal(20, (double)handler.PlatformView.Layer.CornerRadius, Precision);
				Assert.Equal(2, mappingCalls);
				return true;
			});
		}

		static void LayoutImageButton(ImageButtonHandler handler)
		{
			handler.ContainerView?.LayoutIfNeeded();
			handler.PlatformView.LayoutIfNeeded();
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, true, false)]
		[InlineData(false, true, true)]
		[InlineData(true, true, true)]
		public async Task RetrievedCornerRadiusMappingPreservesConditionalOverride(bool useIndexer, bool customizeAlias, bool invokeDirectly)
		{
			const string refreshRadius = "RefreshRadius";
			var radiusKey = nameof(IButtonStroke.CornerRadius);
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			var radiusSeenByOverride = -1d;
			void SetCustomRadius(IImageButtonHandler handler, IImageButton _)
			{
				radiusSeenByOverride = (double)handler.PlatformView.Layer.CornerRadius;
				if (radiusSeenByOverride != 10)
					handler.PlatformView.Layer.CornerRadius = 10;
			}

			if (!customizeAlias)
				mapper.AppendToMapping(radiusKey, SetCustomRadius);

			if (useIndexer)
				mapper[refreshRadius] = mapper[radiusKey];
			else
			{
				var mapping = mapper.GetProperty(radiusKey)!;
				mapper[refreshRadius] = (handler, view) => mapping(handler, view);
			}
			if (customizeAlias)
				mapper.AppendToMapping(refreshRadius, SetCustomRadius);

			var imageButton = new ImageButtonStub
			{
				CornerRadius = 10,
				PropertyMapperOverrides = mapper
			};

			await GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 20, 20);
				imageButton.CornerRadius = 30;
				if (invokeDirectly)
					mapper.GetProperty(refreshRadius)!(handler, imageButton);
				else
					handler.UpdateValue(refreshRadius);
				Assert.Equal(30, radiusSeenByOverride, Precision);
				Assert.Equal(10, (double)button.Layer.CornerRadius, Precision);

				button.Bounds = new CGRect(0, 0, 40, 40);
				Assert.Equal(10, (double)button.Layer.CornerRadius, Precision);

				if (customizeAlias)
				{
					radiusSeenByOverride = -1;
					handler.UpdateValue(radiusKey);
					Assert.Equal(-1, radiusSeenByOverride, Precision);
					Assert.Equal(20, (double)button.Layer.CornerRadius, Precision);
				}

				return true;
			});
		}

		[Fact]
		public Task TypedCornerRadiusFallbackPreservesConditionalOverride()
		{
			var key = nameof(IButtonStroke.CornerRadius);
			var labelMapper = new PropertyMapper<ILabel, IViewHandler>(ImageButtonHandler.Mapper);
			labelMapper.AppendToMapping(key, static (_, _) => { });
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(labelMapper);
			var observedRadius = -1d;
			mapper.AppendToMapping(key, (handler, _) =>
			{
				var layer = handler.PlatformView.Layer;
				observedRadius = (double)layer.CornerRadius;
				if (observedRadius != 10)
					layer.CornerRadius = 10;
			});
			var imageButton = new ImageButtonStub { CornerRadius = 10, PropertyMapperOverrides = mapper };

			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 20, 20);
				imageButton.CornerRadius = 30;
				handler.UpdateValue(key);
				Assert.Equal(30, observedRadius, Precision);
				Assert.Equal(10, (double)button.Layer.CornerRadius, Precision);

				button.Bounds = new CGRect(0, 0, 40, 40);
				Assert.Equal(10, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task FirstWrappedRadiusAliasPreservesConditionalOverride(bool useIndexer, bool invokeDirectly)
		{
			const string alias = "RefreshRadius";
			var radiusKey = nameof(IButtonStroke.CornerRadius);
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			var inherited = mapper.GetProperty(radiusKey)!;
			var typed = mapper[radiusKey];
			var observed = -1d;
			mapper[alias] = (handler, view) =>
			{
				if (useIndexer)
					typed(handler, view);
				else
					inherited(handler, view);

				observed = (double)handler.PlatformView.Layer.CornerRadius;
				if (observed != 10)
					handler.PlatformView.Layer.CornerRadius = 10;
			};

			var imageButton = new ImageButtonStub { CornerRadius = 10, PropertyMapperOverrides = mapper };
			await GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 20, 20);
				imageButton.CornerRadius = 30;
				if (!invokeDirectly)
					handler.UpdateValue(alias);
				else if (useIndexer)
					mapper[alias](handler, imageButton);
				else
					mapper.GetProperty(alias)!(handler, imageButton);
				Assert.Equal(30, observed, Precision);
				Assert.Equal(10, (double)button.Layer.CornerRadius, Precision);
				button.Bounds = new CGRect(0, 0, 40, 40);
				Assert.Equal(10, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task DirectBaseTypedRadiusAliasPreservesConditionalOverride(bool useIndexer)
		{
			const string alias = "RefreshRadius";
			var radiusKey = nameof(IButtonStroke.CornerRadius);
			var mapper = new PropertyMapper<IView, IViewHandler>(ImageButtonHandler.Mapper);
			var inherited = mapper.GetProperty(radiusKey)!;
			var typed = mapper[radiusKey];
			var observed = -1d;
			mapper[alias] = (handler, view) =>
			{
				if (useIndexer)
					typed(handler, view);
				else
					inherited(handler, view);

				var button = ((IImageButtonHandler)handler).PlatformView;
				observed = (double)button.Layer.CornerRadius;
				if (observed != 10)
					button.Layer.CornerRadius = 10;
			};

			var imageButton = new ImageButtonStub { CornerRadius = 10, PropertyMapperOverrides = mapper };
			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 20, 20);
				imageButton.CornerRadius = 30;
				if (useIndexer)
					mapper[alias](handler, imageButton);
				else
					mapper.GetProperty(alias)!(handler, imageButton);
				Assert.Equal(30, observed, Precision);
				Assert.Equal(10, (double)button.Layer.CornerRadius, Precision);

				button.Bounds = new CGRect(0, 0, 40, 40);
				Assert.Equal(10, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task DirectConcreteBaseRadiusAliasPreservesConditionalOverride(bool useIndexer, bool invokeTypedAlias)
		{
			const string alias = "RefreshRadius";
			var radiusKey = nameof(IButtonStroke.CornerRadius);
			var mapper = new PropertyMapper<Microsoft.Maui.Controls.View, IViewHandler>(ImageButtonHandler.Mapper);
			var captured = mapper.GetProperty(radiusKey)!;
			var typed = mapper[radiusKey];
			var observed = -1d;
			mapper[alias] = (handler, view) =>
			{
				if (useIndexer)
					typed(handler, view);
				else
					captured(handler, view);

				var button = ((IImageButtonHandler)handler).PlatformView;
				observed = (double)button.Layer.CornerRadius;
				if (observed != 10)
					button.Layer.CornerRadius = 10;
			};

			var imageButton = new ImageButton { CornerRadius = 10 };
			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 20, 20);
				imageButton.CornerRadius = 30;
				if (invokeTypedAlias)
					mapper[alias](handler, imageButton);
				else
					mapper.GetProperty(alias)!(handler, imageButton);

				Assert.Equal(30, observed, Precision);
				Assert.Equal(10, (double)button.Layer.CornerRadius, Precision);
				button.Bounds = new CGRect(0, 0, 40, 40);
				Assert.Equal(10, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task NestedCornerRadiusUpdateClampsBeforeReturningToAlias(bool invokeCapturedMapping, bool updateAlias)
		{
			const string refresh = "Refresh";
			const string innerRefresh = "InnerRefresh";
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			var radiusKey = nameof(IButtonStroke.CornerRadius);
			var capturedRadius = mapper[radiusKey];
			if (invokeCapturedMapping)
				mapper[refresh] = capturedRadius;
			if (updateAlias)
				mapper[innerRefresh] = capturedRadius;
			var imageButton = new ImageButtonStub { CornerRadius = 10, PropertyMapperOverrides = mapper };
			var radiusAfterUpdate = -1d;
			var radiusBeforeUpdate = -1d;
			var radiusAfterInlineMapping = -1d;
			mapper.AppendToMapping(refresh, (handler, view) =>
			{
				radiusBeforeUpdate = (double)handler.PlatformView.Layer.CornerRadius;
				handler.UpdateValue(updateAlias ? innerRefresh : radiusKey);
				radiusAfterUpdate = (double)handler.PlatformView.Layer.CornerRadius;
				if (invokeCapturedMapping)
				{
					capturedRadius(handler, view);
					radiusAfterInlineMapping = (double)handler.PlatformView.Layer.CornerRadius;
				}
			});

			await GetValueAsync(imageButton, handler =>
			{
				handler.PlatformView.Bounds = new CGRect(0, 0, 20, 20);
				imageButton.CornerRadius = 30;
				handler.UpdateValue(refresh);
				if (invokeCapturedMapping)
				{
					Assert.Equal(30, radiusBeforeUpdate, Precision);
					Assert.Equal(30, radiusAfterInlineMapping, Precision);
				}
				Assert.Equal(10, radiusAfterUpdate, Precision);
				Assert.Equal(10, (double)handler.PlatformView.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(3, false)]
		[InlineData(10, false)] // Coincides with the default clamp at 20x20.
		[InlineData(29, false)] // Still exceeds the bounds without repeating the requested value.
		[InlineData(30, false)] // Repeating the requested value does not take ownership.
		[InlineData(10, true)] // A clamp before the app mapper would skip this write.
		public async Task LayoutPreservesCustomCornerRadiusWithoutInvokingMapper(int customRadius, bool conditional)
		{
			var mappingCalls = 0;
			var paddingCalls = 0;
			double radiusAfterDefaultMapping = -1;
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper)
			{
				[nameof(IImageButton.Padding)] = (handler, view) =>
				{
					paddingCalls++;
					ImageButtonHandler.MapPadding(handler, view);
				}
			};
			mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius), (handler, _) =>
			{
				mappingCalls++;
				radiusAfterDefaultMapping = (double)handler.PlatformView.Layer.CornerRadius;
				if (!conditional || radiusAfterDefaultMapping != customRadius)
					handler.PlatformView.Layer.CornerRadius = customRadius;
			});
			var imageButton = new ImageButtonStub
			{
				Width = 20,
				Height = 20,
				CornerRadius = 0,
				DesiredSize = new Microsoft.Maui.Graphics.Size(20, 20),
				PropertyMapperOverrides = mapper
			};

			await GetValueAsync(imageButton, handler =>
			{
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 20, 20));
				LayoutImageButton(handler);
				imageButton.CornerRadius = 30;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Equal(20, (double)handler.PlatformView.Bounds.Width, Precision);
				Assert.Equal(30, radiusAfterDefaultMapping, Precision);
				Assert.Equal(customRadius == 30 ? 10 : customRadius, (double)handler.PlatformView.Layer.CornerRadius, Precision);

				var before = (mappingCalls, paddingCalls);
				Assert.True(before.mappingCalls > 0);
				Assert.True(before.paddingCalls > 0);

				var rect = new Microsoft.Maui.Graphics.Rect(0, 0, 40, 40);
				handler.PlatformArrange(rect);
				LayoutImageButton(handler);
				handler.PlatformArrange(rect);
				LayoutImageButton(handler);

				Assert.Equal(before, (mappingCalls, paddingCalls));
				Assert.Equal(40, (double)handler.PlatformView.Bounds.Width, Precision);
				Assert.Equal(customRadius == 30 ? 20 : customRadius, (double)handler.PlatformView.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Fact]
		public async Task LayoutClampsObserverOnlyCornerRadiusMapperWithoutInvokingIt()
		{
			var mappingCalls = 0;
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius), (_, _) => mappingCalls++);
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				Width = 50,
				Height = 50,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50),
				PropertyMapperOverrides = mapper
			};

			await GetValueAsync(imageButton, handler =>
			{
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				LayoutImageButton(handler);
				Assert.Equal(1, mappingCalls);
				Assert.Equal(25, (double)handler.PlatformView.Layer.CornerRadius, Precision);
				var background = Assert.Single(handler.PlatformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(25, (double)background.CornerRadius, Precision);

				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 40, 40));
				LayoutImageButton(handler);
				Assert.Equal(1, mappingCalls);
				Assert.Equal(20, (double)handler.PlatformView.Layer.CornerRadius, Precision);
				Assert.Equal(20, (double)background.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(3, false, false, false)]
		[InlineData(10, true, false, false)]
		[InlineData(10, false, true, true)]
		[InlineData(10, true, true, true)]
		[InlineData(10, true, false, true)]
		public async Task CornerRadiusUpdatePreservesCustomGradientRadius(int gradientRadius, bool useCustomButtonRadius, bool clipsGradient, bool conditional)
		{
			var checkMappedGradientRadius = false;
			var conditionalGradientWrites = 0;
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper)
			{
				[nameof(IImageButton.Background)] = (handler, view) =>
				{
					ImageButtonHandler.MapBackground(handler, view);
					var layer = Assert.Single(handler.PlatformView.Layer.Sublayers!,
						layer => layer.Name == "MauiBackgroundLayer");
					if (checkMappedGradientRadius)
						Assert.Equal(10, (double)layer.CornerRadius, Precision);
					if (clipsGradient)
						layer.MasksToBounds = true;
					if (conditional)
					{
						// The arranged remap already has this radius: no native write to observe.
						if ((double)layer.CornerRadius != gradientRadius)
						{
							conditionalGradientWrites++;
							layer.CornerRadius = gradientRadius;
						}
					}
					else
					{
						layer.CornerRadius = gradientRadius;
					}
				}
			};

			if (useCustomButtonRadius)
			{
				mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius),
					(handler, _) => handler.PlatformView.Layer.CornerRadius = 3);
			}

			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				Width = 50,
				Height = 50,
				CornerRadius = 10,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50),
				PropertyMapperOverrides = mapper
			};

			await GetValueAsync(imageButton, handler =>
			{
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				LayoutImageButton(handler);
				// Replace the layer after arrangement to guarantee the stock mapper writes 10 first.
				checkMappedGradientRadius = true;
				conditionalGradientWrites = 0;
				handler.UpdateValue(nameof(IImageButton.Background));
				var background = Assert.Single(handler.PlatformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(clipsGradient, background.MasksToBounds);
				Assert.Equal(0, conditionalGradientWrites);
				Assert.Equal(gradientRadius, (double)background.CornerRadius, Precision);
				Assert.Equal(useCustomButtonRadius ? 3 : 10, (double)handler.PlatformView.Layer.CornerRadius, Precision);

				imageButton.CornerRadius = 20;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Equal(useCustomButtonRadius ? 3 : 20, (double)handler.PlatformView.Layer.CornerRadius, Precision);
				Assert.Equal(gradientRadius, (double)background.CornerRadius, Precision);
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 30, 30));
				LayoutImageButton(handler);
				Assert.Equal(useCustomButtonRadius ? 3 : 15, (double)handler.PlatformView.Layer.CornerRadius, Precision);
				Assert.Equal(gradientRadius, (double)background.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task BackgroundMapperSeesUnclampedGradientRadius(bool customizeGradient, bool invokeDirectly)
		{
			var radiusSeen = -1d;
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius),
				(handler, _) => handler.PlatformView.Layer.CornerRadius = 3);
			mapper.AppendToMapping(nameof(IView.Background), (handler, _) =>
			{
				var gradient = Assert.Single(handler.PlatformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				radiusSeen = (double)gradient.CornerRadius;
				if (customizeGradient && radiusSeen != 25)
					gradient.CornerRadius = 25;
			});
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				PropertyMapperOverrides = mapper
			};

			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				radiusSeen = -1;
				if (invokeDirectly)
					mapper[nameof(IView.Background)](handler, imageButton);
				else
					handler.UpdateValue(nameof(IView.Background));
				var gradient = Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(100, radiusSeen, Precision);
				Assert.False(gradient.MasksToBounds);
				Assert.Equal(25, (double)gradient.CornerRadius, Precision);

				button.Bounds = new CGRect(0, 0, 80, 80);
				Assert.Equal(customizeGradient ? 25 : 40, (double)gradient.CornerRadius, Precision);
				Assert.Equal(3, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false, false, "Captured")]
		[InlineData(false, true, "Captured")]
		[InlineData(true, false, "Captured")]
		[InlineData(true, true, "Captured")]
		[InlineData(false, false, nameof(ViewHandler.MapBackground))]
		[InlineData(false, true, nameof(ViewHandler.MapBackground))]
		[InlineData(true, false, nameof(ViewHandler.MapBackground))]
		[InlineData(true, true, nameof(ViewHandler.MapBackground))]
		[InlineData(false, false, nameof(Microsoft.Maui.Platform.ViewExtensions.UpdateBackground))]
		[InlineData(false, true, nameof(Microsoft.Maui.Platform.ViewExtensions.UpdateBackground))]
		[InlineData(true, false, nameof(Microsoft.Maui.Platform.ViewExtensions.UpdateBackground))]
		[InlineData(true, true, nameof(Microsoft.Maui.Platform.ViewExtensions.UpdateBackground))]
		public Task BackgroundAliasPreservesConditionalOverride(bool invokeDirectly, bool customizeGradient, string mappingPath)
		{
			const string alias = "RefreshBackground";
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius),
				(handler, _) => handler.PlatformView.Layer.CornerRadius = 3);
			var captured = mapper.GetProperty(nameof(IView.Background))!;
			var radiusSeen = -1d;
			mapper[alias] = (handler, view) =>
			{
				if (mappingPath == nameof(Microsoft.Maui.Platform.ViewExtensions.UpdateBackground))
					Microsoft.Maui.Platform.ViewExtensions.UpdateBackground(handler.PlatformView, view);
				else if (mappingPath == nameof(ViewHandler.MapBackground))
					ViewHandler.MapBackground(handler, view);
				else
					captured(handler, view);
				var gradient = Assert.Single(handler.PlatformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				radiusSeen = (double)gradient.CornerRadius;
				if (customizeGradient && radiusSeen != 25)
					gradient.CornerRadius = 25;
			};
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				PropertyMapperOverrides = mapper
			};

			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				if (invokeDirectly)
					mapper.GetProperty(alias)!(handler, imageButton);
				else
					handler.UpdateValue(alias);

				var gradient = Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(100, radiusSeen, Precision);
				Assert.False(gradient.MasksToBounds);
				Assert.Equal(25, (double)gradient.CornerRadius, Precision);
				button.Bounds = new CGRect(0, 0, 80, 80);
				Assert.Equal(customizeGradient ? 25 : 40, (double)gradient.CornerRadius, Precision);
				Assert.Equal(3, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task BackgroundMappingClampsGradientWhenCornerRadiusMappingIsReplaced(bool assignsNativeRadius)
		{
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper)
			{
				[nameof(IButtonStroke.CornerRadius)] = (handler, _) =>
				{
					if (assignsNativeRadius)
						handler.PlatformView.Layer.CornerRadius = 3;
				}
			};
			var observedRadius = -1d;
			mapper.AppendToMapping(nameof(IView.Background), (handler, _) =>
			{
				var gradient = Assert.Single(handler.PlatformView.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				observedRadius = (double)gradient.CornerRadius;
			});
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				PropertyMapperOverrides = mapper
			};

			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				var nativeRadius = (double)button.Layer.CornerRadius;
				observedRadius = -1;
				handler.UpdateValue(nameof(IView.Background));

				var gradient = Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(100, observedRadius, Precision);
				Assert.Equal(25, (double)gradient.CornerRadius, Precision);
				Assert.Equal(assignsNativeRadius ? 3 : nativeRadius, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task StandaloneBackgroundUpdatePreservesNativeGradientRadius(bool useViewHandler, bool customizeGradient)
		{
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius),
				(handler, _) => handler.PlatformView.Layer.CornerRadius = 3);
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				PropertyMapperOverrides = mapper
			};

			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				if (useViewHandler)
					ViewHandler.MapBackground(handler, imageButton);
				else
					Microsoft.Maui.Platform.ViewExtensions.UpdateBackground(button, imageButton);

				var gradient = Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				var radiusSeen = (double)gradient.CornerRadius;
				if (customizeGradient && radiusSeen != 25)
					gradient.CornerRadius = 25;

				button.Bounds = new CGRect(0, 0, 80, 80);
				Assert.Equal(100, radiusSeen, Precision);
				Assert.False(gradient.MasksToBounds);
				Assert.Equal(customizeGradient ? 25 : 100, (double)gradient.CornerRadius, Precision);
				Assert.Equal(3, (double)button.Layer.CornerRadius, Precision);

				handler.UpdateValue(nameof(IView.Background));
				var mappedGradient = Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				Assert.NotSame(gradient, mappedGradient);
				Assert.Equal(40, (double)mappedGradient.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task StockCornerRadiusMapperAliasPreservesConditionalOverride(bool invokeDirectly)
		{
			const string alias = "RefreshRadius";
			var radiusSeen = -1d;
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper)
			{
				[alias] = (handler, view) =>
				{
					ImageButtonHandler.MapCornerRadius(handler, view);
					radiusSeen = (double)handler.PlatformView.Layer.CornerRadius;
					if (radiusSeen != 10)
						handler.PlatformView.Layer.CornerRadius = 10;
				}
			};
			var imageButton = new ImageButtonStub { CornerRadius = 10, PropertyMapperOverrides = mapper };

			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 20, 20);
				imageButton.CornerRadius = 30;
				if (invokeDirectly)
					mapper[alias](handler, imageButton);
				else
					handler.UpdateValue(alias);

				Assert.Equal(30, radiusSeen, Precision);
				Assert.Equal(10, (double)button.Layer.CornerRadius, Precision);
				button.Bounds = new CGRect(0, 0, 40, 40);
				Assert.Equal(10, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task DirectStockCornerRadiusMapperPreservesNativeRadius(bool customizeRadius)
		{
			var paddingUpdates = 0;
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			mapper.AppendToMapping(nameof(IImageButton.Padding), (_, _) => paddingUpdates++);
			var imageButton = new ImageButtonStub { CornerRadius = 10, PropertyMapperOverrides = mapper };
			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 20, 20);
				imageButton.CornerRadius = 30;
				var previousPaddingUpdates = paddingUpdates;
				ImageButtonHandler.MapCornerRadius(handler, imageButton);
				var radiusSeen = (double)button.Layer.CornerRadius;
				if (customizeRadius && radiusSeen != 10)
					button.Layer.CornerRadius = 10;

				Assert.Equal(30, radiusSeen, Precision);
				Assert.Equal(previousPaddingUpdates + 1, paddingUpdates);
				button.Bounds = new CGRect(0, 0, 40, 40);
				Assert.Equal(customizeRadius ? 10 : 30, (double)button.Layer.CornerRadius, Precision);

				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Equal(20, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Fact]
		public Task CustomUIButtonKeepsUnclampedRadiusAndMapsPadding()
		{
			var paddingUpdates = 0;
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			mapper.AppendToMapping(nameof(IImageButton.Padding), (_, _) => paddingUpdates++);
			var imageButton = new ImageButtonStub { CornerRadius = 10, PropertyMapperOverrides = mapper };

			return GetValueAsync<bool, PlainUIButtonHandler>(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 20, 20);
				imageButton.CornerRadius = 30;
				var previousPaddingUpdates = paddingUpdates;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Equal(previousPaddingUpdates + 1, paddingUpdates);
				Assert.Equal(30, (double)button.Layer.CornerRadius, Precision);

				button.Bounds = new CGRect(0, 0, 40, 40);
				Assert.Equal(30, (double)button.Layer.CornerRadius, Precision);
				Assert.Equal(previousPaddingUpdates + 1, paddingUpdates);
				return true;
			});
		}

		sealed class PlainUIButtonHandler : ImageButtonHandler
		{
			protected override UIButton CreatePlatformView() => new(UIButtonType.System) { ClipsToBounds = true };
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task NestedBackgroundUpdateClampsBeforeReturningToAlias(bool mapRadiusFirst)
		{
			const string alias = "RefreshBackground";
			const string resize = "Resize";
			var checkNestedUpdate = false;
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper)
			{
				[resize] = (handler, _) =>
				{
					if (checkNestedUpdate)
						handler.PlatformView.Bounds = new CGRect(0, 0, 50, 50);
				}
			};
			var captured = mapper.GetProperty(nameof(IView.Background))!;
			mapper[alias] = (handler, view) =>
			{
				if (!checkNestedUpdate)
					return;

				if (mapRadiusFirst)
					ImageButtonHandler.MapCornerRadius(handler, view);
				captured(handler, view);
				var layers = handler.PlatformView.Layer;
				var original = Assert.Single(layers.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				handler.UpdateValue(resize);
				Assert.Equal(100, (double)original.CornerRadius, Precision);
				handler.UpdateValue(nameof(IView.Background));
				var replacement = Assert.Single(layers.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				Assert.NotSame(original, replacement);
				Assert.Equal(25, (double)replacement.CornerRadius, Precision);
				if (mapRadiusFirst)
					Assert.Equal(100, (double)layers.CornerRadius, Precision);
			};
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				PropertyMapperOverrides = mapper
			};

			return GetValueAsync(imageButton, handler =>
			{
				handler.PlatformView.Bounds = new CGRect(0, 0, 60, 60);
				checkNestedUpdate = true;
				handler.UpdateValue(alias);
				Assert.Equal(25, (double)handler.PlatformView.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Fact]
		public Task NestedBackgroundUpdateReclampsGradientResizedDuringRadiusWrite()
		{
			const string alias = "RefreshBackground";
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			var observingNestedBackground = false;
			KeyValueObservation? observation = null;
			var didResize = false;
			mapper.AppendToMapping(nameof(IView.Background), (handler, _) =>
			{
				if (!observingNestedBackground)
					return;

				var gradient = Assert.Single(handler.PlatformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(new CGSize(50, 50), gradient.Bounds.Size);
				Assert.Equal(100, (double)gradient.CornerRadius, Precision);
				observation = KeyValueObservation.ObserveCornerRadius(gradient, () =>
				{
					if (didResize)
						return;

					didResize = true;
					gradient.Bounds = new CGRect(0, 0, 40, 40);
				}, beforeChange: true);
			});
			mapper[alias] = (handler, view) =>
			{
				if (!observingNestedBackground)
					return;

				var layer = handler.PlatformView.Layer;
				var original = Assert.Single(layer.Sublayers!, gradient => gradient.Name == "MauiBackgroundLayer");
				ImageButtonHandler.MapCornerRadius(handler, view);
				Assert.Equal(100, (double)layer.CornerRadius, Precision);

				handler.UpdateValue(nameof(IView.Background));

				var replacement = Assert.Single(layer.Sublayers!, gradient => gradient.Name == "MauiBackgroundLayer");
				Assert.NotSame(original, replacement);
				Assert.True(didResize);
				Assert.Equal(new CGSize(40, 40), replacement.Bounds.Size);
				Assert.Equal(20, (double)replacement.CornerRadius, Precision);
				Assert.Equal(100, (double)layer.CornerRadius, Precision);
			};
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				PropertyMapperOverrides = mapper
			};

			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				observingNestedBackground = true;
				try
				{
					handler.UpdateValue(alias);
				}
				finally
				{
					observingNestedBackground = false;
					observation?.Dispose();
				}

				var gradient = Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(25, (double)button.Layer.CornerRadius, Precision);
				button.Bounds = new CGRect(0, 0, 30, 30);
				Assert.Equal(15, (double)button.Layer.CornerRadius, Precision);
				Assert.Equal(15, (double)gradient.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task DirectCornerRadiusMappingPreservesCapturedBackgroundOverride(bool useIndexer)
		{
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			var captured = mapper.GetProperty(nameof(IView.Background))!;
			var radiusSeen = -1d;
			mapper.PrependToMapping(nameof(IButtonStroke.CornerRadius), (handler, view) =>
			{
				captured(handler, view);
				var gradient = Assert.Single(handler.PlatformView.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				radiusSeen = (double)gradient.CornerRadius;
				if (radiusSeen != 25)
					gradient.CornerRadius = 25;
			});
			mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius),
				(handler, _) => handler.PlatformView.Layer.CornerRadius = 3);
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				PropertyMapperOverrides = mapper
			};

			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				if (useIndexer)
					mapper[nameof(IButtonStroke.CornerRadius)](handler, imageButton);
				else
					mapper.GetProperty(nameof(IButtonStroke.CornerRadius))!(handler, imageButton);

				var gradient = Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(100, radiusSeen, Precision);
				Assert.Equal(25, (double)gradient.CornerRadius, Precision);
				button.Bounds = new CGRect(0, 0, 80, 80);
				Assert.Equal(25, (double)gradient.CornerRadius, Precision);
				Assert.Equal(3, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(-1, 0)]
		[InlineData(10, 10)]
		public Task InitiallyMappedGradientKeepsItsRadiusWhenButtonRadiusIsCustomized(int initialRadius, int gradientRadius)
		{
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			mapper.AppendToMapping(nameof(IImageButton.Background), (handler, _) =>
			{
				var gradient = Assert.Single(handler.PlatformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(gradientRadius, (double)gradient.CornerRadius, Precision);
				if ((double)gradient.CornerRadius != gradientRadius)
					gradient.CornerRadius = gradientRadius;
			});
			mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius),
				(handler, _) => handler.PlatformView.Layer.CornerRadius = 3);
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = initialRadius,
				PropertyMapperOverrides = mapper
			};

			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				var gradient = Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				Assert.False(gradient.MasksToBounds);
				imageButton.CornerRadius = 20;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Equal(3, (double)button.Layer.CornerRadius, Precision);
				Assert.Equal(gradientRadius, (double)gradient.CornerRadius, Precision);
				return true;
			});
		}

		[Fact]
		public Task DefaultCornerRadiusMappingDoesNotDeferResizeAfterNestedUpdate()
		{
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			var imageButton = new ImageButtonStub { CornerRadius = 10, PropertyMapperOverrides = mapper };
			var radiusKey = nameof(IButtonStroke.CornerRadius);
			mapper.AppendToMapping(radiusKey, (handler, view) =>
			{
				if (view.CornerRadius.TopLeft >= 0)
					return;

				var button = handler.PlatformView;
				imageButton.CornerRadius = 30;
				handler.UpdateValue(radiusKey);
				Assert.Equal(10, (double)button.Layer.CornerRadius, Precision);

				button.Bounds = new CGRect(0, 0, 40, 40);
				Assert.Equal(20, (double)button.Layer.CornerRadius, Precision);
			});

			return GetValueAsync(imageButton, handler =>
			{
				handler.PlatformView.Bounds = new CGRect(0, 0, 20, 20);
				imageButton.CornerRadius = -1;
				handler.UpdateValue(radiusKey);
				Assert.Equal(20, (double)handler.PlatformView.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task WrappingGetPropertyOverrideSeesRequestedRadius(bool invokeDirectly, bool customizeRadius)
		{
			var mapper = new WrappingRadiusMapper(customizeRadius);
			var imageButton = new ImageButtonStub { CornerRadius = 10, PropertyMapperOverrides = mapper };

			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 20, 20);
				imageButton.CornerRadius = 30;
				if (invokeDirectly)
					mapper.GetProperty(nameof(IButtonStroke.CornerRadius))!(handler, imageButton);
				else
					handler.UpdateValue(nameof(IButtonStroke.CornerRadius));

				Assert.Equal(30, mapper.RadiusSeen, Precision);
				Assert.Equal(invokeDirectly && !customizeRadius ? 30 : 10, (double)button.Layer.CornerRadius, Precision);
				button.Bounds = new CGRect(0, 0, 40, 40);
				Assert.Equal(customizeRadius ? 10 : invokeDirectly ? 30 : 20, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		sealed class WrappingRadiusMapper(bool customizeRadius)
			: PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper)
		{
			public double RadiusSeen { get; private set; }

			public override Action<IElementHandler, IElement>? GetProperty(string key)
			{
				var mapping = base.GetProperty(key);
				if (key != nameof(IButtonStroke.CornerRadius) || mapping is null)
					return mapping;

				return (handler, view) =>
				{
					mapping(handler, view);
					var layer = ((IImageButtonHandler)handler).PlatformView.Layer;
					RadiusSeen = (double)layer.CornerRadius;
					if (customizeRadius && RadiusSeen != 10)
						layer.CornerRadius = 10;
				};
			}
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, true)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(true, true, true)]
		public Task WrappingBackgroundOverrideSeesRequestedGradientRadius(bool invokeDirectly, bool customizeRadius, bool appendBackgroundMapping)
		{
			var mapper = new WrappingBackgroundMapper(customizeRadius);
			var backgroundCalls = 0;
			if (appendBackgroundMapping)
				mapper.AppendToMapping(nameof(IView.Background), (_, _) => backgroundCalls++);
			mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius), (handler, _) => handler.PlatformView.Layer.CornerRadius = 3);
			var imageButton = new ImageButtonStub
			{
				CornerRadius = 100,
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				PropertyMapperOverrides = mapper
			};

			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				backgroundCalls = 0;
				mapper.RadiiSeen.Clear();
				if (invokeDirectly)
					mapper.GetProperty(nameof(IView.Background))!(handler, imageButton);
				else
					handler.UpdateValue(nameof(IView.Background));

				var gradient = Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(appendBackgroundMapping ? 1 : 0, backgroundCalls);
				// Append captures the override as well as running it around the registered mapping.
				// The outer callback observes the inner callback's customization, not a stock radius.
				Assert.Equal(appendBackgroundMapping ? new[] { 100d, 25d } : new[] { 100d }, mapper.RadiiSeen);
				Assert.Equal(invokeDirectly && !customizeRadius ? 100 : 25, (double)gradient.CornerRadius, Precision);
				button.Bounds = new CGRect(0, 0, 80, 80);
				Assert.Equal(customizeRadius ? 25 : invokeDirectly ? 100 : 40, (double)gradient.CornerRadius, Precision);
				Assert.Equal(3, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		sealed class WrappingBackgroundMapper(bool customizeRadius)
			: PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper)
		{
			public List<double> RadiiSeen { get; } = new();

			public override Action<IElementHandler, IElement>? GetProperty(string key)
			{
				var mapping = base.GetProperty(key);
				if (key != nameof(IView.Background) || mapping is null)
					return mapping;

				return (handler, view) =>
				{
					mapping(handler, view);
					var button = ((IImageButtonHandler)handler).PlatformView;
					var gradient = Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
					var radius = (double)gradient.CornerRadius;
					RadiiSeen.Add(radius);
					if (customizeRadius && radius != 25)
						gradient.CornerRadius = 25;
				};
			}
		}

		[Theory]
		[InlineData(false, 25, 40)]
		[InlineData(true, 100, 100)]
		public Task CapturedBackgroundOverrideClampsOnlyWhenAliasIsDispatched(bool invokeDirectly, int mappedRadius, int resizedRadius)
		{
			const string alias = "RefreshBackground";
			var mapper = new WrappingBackgroundMapper(customizeRadius: false);
			var captured = mapper.GetProperty(nameof(IView.Background))!;
			mapper[alias] = (handler, view) => captured(handler, view);
			var imageButton = new ImageButtonStub
			{
				CornerRadius = 100,
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				PropertyMapperOverrides = mapper
			};

			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				mapper.RadiiSeen.Clear();
				if (invokeDirectly)
					mapper.GetProperty(alias)!(handler, imageButton);
				else
					handler.UpdateValue(alias);

				var gradient = Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(100, Assert.Single(mapper.RadiiSeen), Precision);
				Assert.Equal(mappedRadius, (double)gradient.CornerRadius, Precision);
				button.Bounds = new CGRect(0, 0, 80, 80);
				Assert.Equal(resizedRadius, (double)gradient.CornerRadius, Precision);
				return true;
			});
		}

		[Fact]
		public Task ReusedHandlerMapsIncomingGradientRadiusBeforeCustomization()
		{
			var oldView = new ImageButtonStub { CornerRadius = 10 };
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			var observed = -1d;
			mapper.AppendToMapping(nameof(IImageButton.Background), (handler, _) =>
			{
				var gradient = Assert.Single(handler.PlatformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				observed = (double)gradient.CornerRadius;
				if (observed != 10)
					gradient.CornerRadius = 10;
			});
			var newView = new ImageButtonStub
			{
				CornerRadius = 100,
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				PropertyMapperOverrides = mapper
			};

			return GetValueAsync(oldView, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				handler.SetVirtualView(newView);
				Assert.Same(button, handler.PlatformView);
				Assert.Equal(100, observed, Precision);
				var gradient = Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(25, (double)button.Layer.CornerRadius, Precision);
				Assert.Equal(10, (double)gradient.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(3, true)]
		[InlineData(10, true)] // A matching radius at insertion does not transfer ownership to MAUI.
		[InlineData(10, false)] // Application ownership is independent of the clipping opt-out.
		public async Task PreconfiguredReplacementGradientKeepsItsCornerRadius(int requestedRadius, bool clipsGradient)
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				Width = 50,
				Height = 50,
				CornerRadius = requestedRadius,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			await GetValueAsync(imageButton, handler =>
			{
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				LayoutImageButton(handler);
				var platformView = handler.PlatformView;
				var stock = Assert.Single(platformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(requestedRadius, (double)stock.CornerRadius, Precision);
				using var replacement = new CAGradientLayer
				{
					Name = "MauiBackgroundLayer",
					Frame = platformView.Bounds,
					MasksToBounds = clipsGradient,
					CornerRadius = 10
				};
				platformView.InsertBackgroundLayer(replacement, 0);
				Assert.Null(stock.SuperLayer);
				Assert.Equal(clipsGradient, replacement.MasksToBounds);
				Assert.Equal(10, (double)replacement.CornerRadius, Precision);

				imageButton.CornerRadius = 100;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 40, 40));
				LayoutImageButton(handler);
				Assert.Same(replacement, Assert.Single(platformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer"));
				Assert.Equal(20, (double)platformView.Layer.CornerRadius, Precision);
				Assert.Equal(10, (double)replacement.CornerRadius, Precision);
				replacement.RemoveFromSuperLayer();
				return true;
			});
		}

		[Fact]
		public Task StockImageBackgroundUsesButtonCornerRadiusWhenResized()
		{
			var imageButton = new ImageButtonStub
			{
				CornerRadius = 100,
				Width = 50,
				Height = 50,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			return InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(imageButton);
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				var platformView = handler.PlatformView;
				var provider = handler.Services.GetRequiredService<IImageSourceServiceProvider>();
				await platformView.UpdateBackgroundImageSourceAsync(new FileImageSourceStub("red.png"), provider);
				var background = Assert.Single(platformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				Assert.True(platformView.ClipsToBounds);
				Assert.Equal(25, (double)platformView.Layer.CornerRadius, Precision);
				Assert.Equal(0, (double)background.CornerRadius, Precision);

				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 30, 30));
				LayoutImageButton(handler);
				Assert.Equal(15, (double)platformView.Layer.CornerRadius, Precision);
				Assert.Equal(0, (double)background.CornerRadius, Precision);
			});
		}

		[Fact]
		public Task UnclippedImageButtonKeepsRequestedCornerRadiusWhenResized()
		{
			double radiusSeenByMapper = -1;
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius), (handler, view) =>
			{
				var button = handler.PlatformView;
				button.ClipsToBounds = false;
				radiusSeenByMapper = (double)button.Layer.CornerRadius;
				if (radiusSeenByMapper != view.CornerRadius.TopLeft)
					button.Layer.CornerRadius = (nfloat)view.CornerRadius.TopLeft;
			});
			var imageButton = new ImageButtonStub
			{
				Source = new FileImageSourceStub("red.png"),
				CornerRadius = 0,
				PropertyMapperOverrides = mapper
			};

			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				imageButton.CornerRadius = 100;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.False(button.ClipsToBounds);
				Assert.Equal(100, radiusSeenByMapper, Precision);
				Assert.Equal(100, (double)button.Layer.CornerRadius, Precision);

				button.Bounds = new CGRect(0, 0, 30, 30);
				Assert.Equal(100, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task CornerRadiusUpdatePreservesClippingImageBackgroundRadius(bool clipsBackground)
		{
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius),
				(handler, _) => handler.PlatformView.Layer.CornerRadius = 3);
			var imageButton = new ImageButtonStub
			{
				CornerRadius = 10,
				Width = 50,
				Height = 50,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50),
				PropertyMapperOverrides = mapper
			};

			return InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(imageButton);
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				LayoutImageButton(handler);
				var platformView = handler.PlatformView;
				var provider = handler.Services.GetRequiredService<IImageSourceServiceProvider>();
				await platformView.UpdateBackgroundImageSourceAsync(new FileImageSourceStub("red.png"), provider);
				var background = Assert.Single(platformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");

				Assert.Equal(0, (double)background.CornerRadius, Precision);
				background.MasksToBounds = clipsBackground;
				Assert.Equal(clipsBackground, background.MasksToBounds);
				Assert.Equal(3, (double)platformView.Layer.CornerRadius, Precision);

				imageButton.CornerRadius = 20;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Equal(0, (double)background.CornerRadius, Precision);
				Assert.Equal(3, (double)platformView.Layer.CornerRadius, Precision);

				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 30, 30));
				LayoutImageButton(handler);
				Assert.Equal(0, (double)background.CornerRadius, Precision);
				Assert.Equal(3, (double)platformView.Layer.CornerRadius, Precision);
			});
		}

		[Theory]
		[InlineData(false, 10)]
		[InlineData(true, 8)]
		public Task ReapplyingManagedCornerRadiusStillAllowsClamping(bool changeNestedRadius, int expectedRadius)
		{
			var initialRadius = changeNestedRadius ? 10 : 9;
			var imageButton = new ImageButtonStub { CornerRadius = initialRadius };
			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				var layer = button.Layer;
				Assert.Equal(initialRadius, (double)layer.CornerRadius, Precision);

				var notifications = 0;
				using var observation = KeyValueObservation.ObserveCornerRadius(layer, () =>
				{
					if (++notifications != 1)
						return;

					if (changeNestedRadius)
						imageButton.CornerRadius = 8;
					handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				});
				imageButton.CornerRadius = changeNestedRadius ? 11 : 10;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				// The outer write changes the radius, but CALayer may not notify for the nested same-value write.
				if (changeNestedRadius)
					Assert.Equal(2, notifications);
				else
					Assert.True(notifications > 0, "The outer radius change must trigger the nested update.");
				Assert.Equal(expectedRadius, (double)layer.CornerRadius, Precision);

				button.Bounds = new CGRect(0, 0, 12, 12);
				Assert.Equal(6, (double)layer.CornerRadius, Precision);
				button.Bounds = new CGRect(0, 0, 50, 50);
				Assert.Equal(expectedRadius, (double)layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false, 25)]
		[InlineData(true, 20)]
		public Task ReentrantRadiusCustomizationCanRunForAnotherMappingOrClamp(bool resizeDuringClamp, int expectedRadius)
		{
			const string refresh = "RefreshRadius";
			const string fix = "FixRadius";
			var radiusKey = nameof(IButtonStroke.CornerRadius);
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			var mapRadius = mapper[radiusKey];
			var enabled = false;
			var customize = false;
			var observedRadius = -1d;

			void MapRadius(IImageButtonHandler handler, IImageButton view)
			{
				if (!enabled)
					return;

				mapRadius(handler, view);
				if (!customize)
					return;

				var layer = handler.PlatformView.Layer;
				observedRadius = (double)layer.CornerRadius;
				if (observedRadius != expectedRadius)
					layer.CornerRadius = expectedRadius;
			}

			mapper[refresh] = MapRadius;
			mapper[fix] = (handler, view) => MapRadius(handler, view);
			var imageButton = new ImageButtonStub { CornerRadius = 100, PropertyMapperOverrides = mapper };
			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				var layer = button.Layer;
				Assert.Equal(25, (double)layer.CornerRadius, Precision);

				var initialClamps = 0;
				var dispatchedFix = false;
				using var observation = KeyValueObservation.ObserveCornerRadius(layer, () =>
				{
					if (dispatchedFix)
						return;

					if (layer.CornerRadius == 25)
					{
						if (++initialClamps == 1)
						{
							handler.UpdateValue(refresh);
							return;
						}

						if (resizeDuringClamp)
						{
							button.Bounds = new CGRect(0, 0, 40, 40);
							return;
						}
					}
					else if (!resizeDuringClamp || layer.CornerRadius != expectedRadius)
					{
						return;
					}

					dispatchedFix = customize = true;
					handler.UpdateValue(resizeDuringClamp ? refresh : fix);
				});
				enabled = true;
				handler.UpdateValue(radiusKey);
				Assert.True(dispatchedFix);
				Assert.Equal(100, observedRadius, Precision);

				button.Bounds = new CGRect(0, 0, 80, 80);
				Assert.Equal(expectedRadius, (double)layer.CornerRadius, Precision);
				return true;
			});
		}

		[Fact]
		public Task ObserverReapplyingOversizedCornerRadiusAliasDoesNotLoop()
		{
			const string alias = "RefreshRadius";
			var radiusKey = nameof(IButtonStroke.CornerRadius);
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			mapper[alias] = mapper[radiusKey];
			var imageButton = new ImageButtonStub { CornerRadius = 100, PropertyMapperOverrides = mapper };
			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				var layer = button.Layer;
				Assert.Equal(25, (double)layer.CornerRadius, Precision);

				var clampNotifications = 0;
				using var observation = KeyValueObservation.ObserveCornerRadius(layer, () =>
				{
					// Let a broken implementation fail the assertion instead of overflowing the stack.
					if (layer.CornerRadius == 25 && ++clampNotifications <= 4)
						handler.UpdateValue(alias);
				});
				handler.UpdateValue(radiusKey);
				Assert.InRange(clampNotifications, 1, 2);
				Assert.Equal(25, (double)layer.CornerRadius, Precision);

				button.Bounds = new CGRect(0, 0, 80, 80);
				Assert.Equal(40, (double)layer.CornerRadius, Precision);
				return true;
			});
		}

		[Fact]
		public Task ObserverReapplyingOversizedCornerRadiusDoesNotRepeatNativeWrites()
		{
			var imageButton = new ImageButtonStub { CornerRadius = 100 };
			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				var layer = button.Layer;
				Assert.Equal(25, (double)layer.CornerRadius, Precision);

				var notifications = 0;
				using var observation = KeyValueObservation.ObserveCornerRadius(layer, () =>
				{
					// Bound the callback on a broken implementation so the test fails without overflowing the stack.
					if (++notifications <= 4)
						handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				});
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Equal(2, notifications);
				Assert.Equal(25, (double)layer.CornerRadius, Precision);

				notifications = 0;
				button.Bounds = new CGRect(0, 0, 40, 40);
				Assert.Equal(1, notifications);
				Assert.Equal(20, (double)layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ObserverDispatchingRadiusMappingExposesManagedValueToCustomization(bool useAlias)
		{
			const string alias = "RefreshRadius";
			var radiusKey = nameof(IButtonStroke.CornerRadius);
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			var mapRadius = mapper[radiusKey];
			var dispatched = false;
			var observedRadius = -1d;
			var customizationCalls = 0;
			void CustomizeRadius(IImageButtonHandler handler, IImageButton _)
			{
				if (!dispatched)
					return;

				customizationCalls++;
				var layer = handler.PlatformView.Layer;
				observedRadius = (double)layer.CornerRadius;
				if (observedRadius != 25)
					layer.CornerRadius = 25;
			}

			if (useAlias)
				mapper[alias] = (handler, view) =>
				{
					if (dispatched)
						mapRadius(handler, view);
					CustomizeRadius(handler, view);
				};
			else
				mapper.AppendToMapping(radiusKey, CustomizeRadius);

			var imageButton = new ImageButtonStub { CornerRadius = 100, PropertyMapperOverrides = mapper };
			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				var layer = button.Layer;
				Assert.Equal(25, (double)layer.CornerRadius, Precision);

				using var observation = KeyValueObservation.ObserveCornerRadius(layer, () =>
				{
					if (dispatched || layer.CornerRadius != 25)
						return;

					dispatched = true;
					handler.UpdateValue(useAlias ? alias : radiusKey);
				});
				handler.UpdateValue(radiusKey);
				Assert.True(dispatched);
				Assert.Equal(100, observedRadius, Precision);
				Assert.Equal(1, customizationCalls);

				button.Bounds = new CGRect(0, 0, 80, 80);
				Assert.Equal(25, (double)layer.CornerRadius, Precision);
				Assert.Equal(1, customizationCalls);
				return true;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReentrantCornerRadiusWriteSurvivesNativeResize(bool customizeGradient)
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 0
			};

			await GetValueAsync(imageButton, handler =>
			{
				var buttonLayer = handler.PlatformView.Layer;
				handler.PlatformView.Bounds = new CGRect(0, 0, 50, 50);
				var background = Assert.Single(buttonLayer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				var customizedLayer = customizeGradient ? background : buttonLayer;
				var otherLayer = customizeGradient ? buttonLayer : background;
				var wroteRadius = false;
				using var observation = KeyValueObservation.ObserveCornerRadius(customizedLayer, () =>
				{
					if (!wroteRadius)
					{
						wroteRadius = true;
						customizedLayer.CornerRadius = 3;
					}
				});

				imageButton.CornerRadius = 100;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.True(wroteRadius);
				Assert.Equal(3, (double)customizedLayer.CornerRadius, Precision);
				Assert.Equal(25, (double)otherLayer.CornerRadius, Precision);

				handler.PlatformView.Bounds = new CGRect(0, 0, 40, 40);
				Assert.Equal(3, (double)customizedLayer.CornerRadius, Precision);
				Assert.Equal(20, (double)otherLayer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false, 10, 6)]
		[InlineData(true, 10, 6)]
		[InlineData(false, 11, 11)]
		[InlineData(true, 11, 11)]
		public async Task ReentrantNativeCornerRadiusWriteDuringMapping(bool customizeGradient, int nativeRadius, int resizedRadius)
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 0
			};

			await GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				var gradient = Assert.Single(button.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				var layer = customizeGradient ? gradient : button.Layer;
				var wroteRadius = false;
				using var observation = KeyValueObservation.ObserveCornerRadius(layer, () =>
				{
					if (wroteRadius)
						return;

					wroteRadius = true;
					layer.CornerRadius = nativeRadius;
				});

				imageButton.CornerRadius = 10;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.True(wroteRadius);
				Assert.Equal(nativeRadius, (double)layer.CornerRadius, Precision);

				button.Bounds = new CGRect(0, 0, 12, 12);
				Assert.Equal(resizedRadius, (double)layer.CornerRadius, Precision);
				Assert.Equal(6, (double)(customizeGradient ? button.Layer : gradient).CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false, 3)]
		[InlineData(true, 3)]
		[InlineData(false, 18)]
		[InlineData(true, 18)]
		[InlineData(false, 20)]
		[InlineData(true, 20)]
		public async Task ReentrantNativeCornerRadiusWriteDuringNestedResize(bool customizeGradient, int nativeRadius)
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100
			};

			await GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				var gradient = Assert.Single(button.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				var customized = customizeGradient ? gradient : button.Layer;
				var other = customizeGradient ? button.Layer : gradient;
				Assert.Equal(25, (double)customized.CornerRadius, Precision);
				var didResize = false;
				using var observation = KeyValueObservation.ObserveCornerRadius(customized, () =>
				{
					if (didResize)
						return;

					didResize = true;
					customized.CornerRadius = nativeRadius;
					if (customizeGradient)
						customized.Bounds = new CGRect(0, 0, 30, 30);
					else
						button.Bounds = new CGRect(0, 0, 30, 30);
				});

				button.Bounds = new CGRect(0, 0, 40, 40);
				Assert.True(didResize);
				// Repeating the current clamp (20) does not take ownership.
				Assert.Equal(nativeRadius == 20 ? 15 : nativeRadius, (double)customized.CornerRadius, Precision);

				button.Bounds = new CGRect(0, 0, 20, 20);
				Assert.Equal(nativeRadius == 20 ? 10 : nativeRadius, (double)customized.CornerRadius, Precision);
				Assert.Equal(10, (double)other.CornerRadius, Precision);
				return true;
			});
		}

		[Fact]
		public Task PriorRadiusObserverCanMapANewerManagedRadius()
		{
			var imageButton = new ImageButtonStub { CornerRadius = 100 };
			return GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				Assert.Equal(25, (double)button.Layer.CornerRadius, Precision);

				var updatedRadius = false;
				using var observation = KeyValueObservation.ObserveCornerRadius(button.Layer, () =>
				{
					if (updatedRadius)
						return;

					updatedRadius = true;
					imageButton.CornerRadius = 10;
					handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				}, beforeChange: true);

				button.Bounds = new CGRect(0, 0, 40, 40);
				Assert.True(updatedRadius);
				Assert.Equal(10, (double)button.Layer.CornerRadius, Precision);
				button.Bounds = new CGRect(0, 0, 16, 16);
				Assert.Equal(8, (double)button.Layer.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ObserverOnlyNestedNativeResizeKeepsFrameworkCornerRadius(bool observeGradient, bool beforeChange)
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100
			};

			await GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				button.Bounds = new CGRect(0, 0, 50, 50);
				var gradient = Assert.Single(button.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(25, (double)button.Layer.CornerRadius, Precision);
				Assert.Equal(25, (double)gradient.CornerRadius, Precision);
				var didResize = false;
				var radiusDuringNotification = -1d;
				var observedLayer = observeGradient ? gradient : button.Layer;
				using var observation = KeyValueObservation.ObserveCornerRadius(observedLayer, () =>
				{
					if (didResize)
						return;

					didResize = true;
					observedLayer.Bounds = new CGRect(0, 0, 40, 40);
					radiusDuringNotification = (double)observedLayer.CornerRadius;
				}, beforeChange: beforeChange);

				observedLayer.Bounds = new CGRect(0, 0, 60, 60);
				Assert.True(didResize);
				if (!beforeChange)
					Assert.Equal(20, radiusDuringNotification, Precision);
				Assert.Equal(20, (double)observedLayer.CornerRadius, Precision);

				button.Bounds = new CGRect(0, 0, 30, 30);
				Assert.Equal(15, (double)button.Layer.CornerRadius, Precision);
				Assert.Equal(15, (double)gradient.CornerRadius, Precision);
				return true;
			});
		}

		[Fact]
		public async Task LayoutDoesNotClampDetachedGradient()
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				Width = 50,
				Height = 50,
				CornerRadius = 100,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			await GetValueAsync(imageButton, handler =>
			{
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				LayoutImageButton(handler);
				var background = Assert.Single(handler.PlatformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(25, (double)background.CornerRadius, Precision);
				background.RemoveFromSuperLayer();
				background.Bounds = new CGRect(0, 0, 40, 40);

				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 40, 40));
				LayoutImageButton(handler);
				Assert.Equal(20, (double)handler.PlatformView.Layer.CornerRadius, Precision);
				Assert.Null(background.SuperLayer);
				Assert.Equal(25, (double)background.CornerRadius, Precision);
				return true;
			});
		}

		[Theory]
		[InlineData(false, -1)]
		[InlineData(false, 100)]
		[InlineData(true, -1)]
		[InlineData(true, 100)]
		public Task NativeResizeToleratesDisposedStockBackground(bool useImage, int cornerRadius)
		{
			var imageButton = new ImageButtonStub
			{
				CornerRadius = cornerRadius,
				Width = 50,
				Height = 50,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};
			if (!useImage)
				imageButton.Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue);

			return InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(imageButton);
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				var platformView = Assert.IsType<MauiImageButton>(handler.PlatformView);
				if (useImage)
				{
					var provider = handler.Services.GetRequiredService<IImageSourceServiceProvider>();
					await platformView.UpdateBackgroundImageSourceAsync(new FileImageSourceStub("red.png"), provider);
				}

				var background = Assert.Single(platformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				background.RemoveFromSuperLayer();
				Assert.Null(background.SuperLayer);
				background.Dispose();

				platformView.Bounds = new CGRect(0, 0, 40, 40);
				if (cornerRadius >= 0)
					Assert.Equal(20, (double)platformView.Layer.CornerRadius, Precision);
			});
		}

		[Fact]
		public Task DisposingAttachedGradientImmediatelyClearsTracking()
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100
			};

			return GetValueAsync(imageButton, handler =>
			{
				var button = Assert.IsType<MauiImageButton>(handler.PlatformView);
				var layerField = GetImageButtonField("_backgroundLayer");
				var radiusField = GetImageButtonField("_backgroundRadiusObservation");
				var boundsField = GetImageButtonField("_backgroundBoundsObservation");
				var observerField = typeof(KeyValueObservation).GetField("_observer", BindingFlags.Instance | BindingFlags.NonPublic);
				Assert.NotNull(observerField);

				var background = Assert.IsType<StaticCAGradientLayer>(layerField.GetValue(button));
				Assert.Equal(button.Layer, background.SuperLayer);
				var radiusObservation = Assert.IsType<KeyValueObservation>(radiusField.GetValue(button));
				var boundsObservation = Assert.IsType<KeyValueObservation>(boundsField.GetValue(button));
				Assert.NotNull(observerField.GetValue(radiusObservation));
				Assert.NotNull(observerField.GetValue(boundsObservation));
				var backgroundOwner = Assert.IsType<WeakReference<MauiImageButton>>(background.BackgroundOwner);
				Assert.True(backgroundOwner.TryGetTarget(out var owner));
				Assert.Same(button, owner);

				background.Dispose();

				Assert.NotEqual(NativeHandle.Zero, button.Handle);
				Assert.Null(layerField.GetValue(button));
				Assert.Null(radiusField.GetValue(button));
				Assert.Null(boundsField.GetValue(button));
				Assert.Null(observerField.GetValue(radiusObservation));
				Assert.Null(observerField.GetValue(boundsObservation));
				Assert.Null(background.BackgroundOwner);
				return true;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SameSizeDetachmentForgetsGradientWithDefaultCornerRadius(bool resizeWhileDetached)
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				Width = 50,
				Height = 50,
				CornerRadius = 100,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			await GetValueAsync(imageButton, handler =>
			{
				var platformView = handler.PlatformView;
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				LayoutImageButton(handler);
				var background = Assert.Single(platformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				Assert.Equal(25, (double)background.CornerRadius, Precision);

				imageButton.CornerRadius = -1;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				background.RemoveFromSuperLayer();
				if (resizeWhileDetached)
					background.Bounds = new CGRect(0, 0, 20, 20);
				Assert.Equal(25, (double)background.CornerRadius, Precision);

				// Reattaching as a native layer must not resume MAUI's tracking of the old background.
				platformView.Layer.AddSublayer(background);
				imageButton.CornerRadius = 100;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Equal(25, (double)platformView.Layer.CornerRadius, Precision);
				background.Bounds = new CGRect(0, 0, 20, 20);
				Assert.Equal(25, (double)background.CornerRadius, Precision);
				return true;
			});
		}

		[Fact]
		public async Task LayoutDoesNotClampUnrelatedApplicationLayer()
		{
			var imageButton = new ImageButtonStub
			{
				Width = 50,
				Height = 50,
				CornerRadius = 100,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			await GetValueAsync(imageButton, handler =>
			{
				using var applicationLayer = new CALayer
				{
					Name = "ApplicationLayer",
					Bounds = new CGRect(0, 0, 40, 40),
					CornerRadius = 3
				};
				handler.PlatformView.InsertBackgroundLayer(applicationLayer);
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 40, 40));
				LayoutImageButton(handler);
				Assert.Equal(handler.PlatformView.Layer, applicationLayer.SuperLayer);
				Assert.Equal(20, (double)handler.PlatformView.Layer.CornerRadius, Precision);
				Assert.Equal(3, (double)applicationLayer.CornerRadius, Precision);
				applicationLayer.RemoveFromSuperLayer();
				return true;
			});
		}

		[Fact]
		public async Task LayoutUpdatesTheReplacementBackgroundLayer()
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				Width = 50,
				Height = 50,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			await GetValueAsync(imageButton, handler =>
			{
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				LayoutImageButton(handler);
				var original = Assert.Single(handler.PlatformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");

				imageButton.Background = new SolidPaintStub(Colors.Blue);
				handler.UpdateValue(nameof(IImageButton.Background));
				Assert.Null(original.SuperLayer);

				imageButton.Background = new LinearGradientPaintStub(Colors.Blue, Colors.Red);
				handler.UpdateValue(nameof(IImageButton.Background));
				var replacement = Assert.Single(handler.PlatformView.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				Assert.NotSame(original, replacement);
				Assert.Equal(25, (double)replacement.CornerRadius, Precision);

				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 40, 40));
				LayoutImageButton(handler);
				Assert.Equal(20, (double)replacement.CornerRadius, Precision);
				Assert.Equal(25, (double)original.CornerRadius, Precision);
				return true;
			});
		}

		[Fact]
		public async Task GradientCornerRadiusUpdatesWhenPropertyChanges()
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 10,
				Width = 50,
				Height = 50,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			var radii = await GetValueAsync(imageButton, handler =>
			{
				var backgroundLayer = handler.PlatformView.Layer.Sublayers?.FirstOrDefault(layer => layer.Name == "MauiBackgroundLayer");
				Assert.NotNull(backgroundLayer);
				var initialRadius = backgroundLayer.CornerRadius;

				imageButton.CornerRadius = 20;
				handler.UpdateValue(nameof(imageButton.CornerRadius));

				var updatedBackgroundLayer = handler.PlatformView.Layer.Sublayers?.FirstOrDefault(layer => layer.Name == "MauiBackgroundLayer");
				Assert.Same(backgroundLayer, updatedBackgroundLayer);

				return (initialRadius, updatedRadius: updatedBackgroundLayer.CornerRadius);
			});

			Assert.Equal(10, radii.initialRadius, Precision);
			Assert.Equal(20, radii.updatedRadius, Precision);
		}

		[Fact]
		public async Task SystemButtonClampsCornerRadiusOnNativeBoundsChanges()
		{
			var mappingCalls = 0;
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius), (_, _) => mappingCalls++);
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				PropertyMapperOverrides = mapper
			};

			await GetValueAsync(imageButton, handler =>
			{
				var button = handler.PlatformView;
				Assert.Equal(UIButtonType.System, button.ButtonType);
				button.Bounds = CGRect.Empty;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Equal(100, (double)button.Layer.CornerRadius, Precision);
				var callsAfterMapping = mappingCalls;

				var background = Assert.Single(button.Layer.Sublayers!,
					layer => layer.Name == "MauiBackgroundLayer");
				button.Bounds = new CGRect(0, 0, 50, 60);
				Assert.Equal(25, (double)button.Layer.CornerRadius, Precision);
				Assert.Equal(25, (double)background.CornerRadius, Precision);

				button.Bounds = new CGRect(0, 0, 50, 40);
				Assert.Equal(20, (double)button.Layer.CornerRadius, Precision);
				Assert.Equal(20, (double)background.CornerRadius, Precision);
				Assert.Equal(callsAfterMapping, mappingCalls);
				return true;
			});
		}

		[Fact]
		public async Task CornerRadiusUpdatesWhenResized()
		{
			var imageButton = new ImageButtonStub
			{
				CornerRadius = 100,
				Width = 50,
				Height = 50,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			var radii = await GetValueAsync(imageButton, handler =>
			{
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				LayoutImageButton(handler);
				var initialRadius = (double)handler.PlatformView.Layer.CornerRadius;

				var resizedBounds = new Microsoft.Maui.Graphics.Rect(0, 0, 40, 40);
				handler.PlatformArrange(resizedBounds);
				LayoutImageButton(handler);
				var resizedRadius = (double)handler.PlatformView.Layer.CornerRadius;
				handler.PlatformArrange(resizedBounds);
				LayoutImageButton(handler);

				return (initialRadius, resizedRadius, sameSizeRadius: (double)handler.PlatformView.Layer.CornerRadius);
			});

			Assert.Equal(25, radii.initialRadius, Precision);
			Assert.Equal(20, radii.resizedRadius, Precision);
			Assert.Equal(20, radii.sameSizeRadius, Precision);
		}

		[Theory]
		[InlineData(50)]
		[InlineData(40)]
		public async Task OversizedCornerRadiusStillRendersBackground(int size)
		{
			var imageButton = new ImageButtonStub
			{
				Background = new SolidPaintStub(Colors.Red),
				CornerRadius = 100,
				Width = size,
				Height = size,
				DesiredSize = new Microsoft.Maui.Graphics.Size(size, size)
			};

			var actualRadius = await GetValueAsync(imageButton, handler =>
			{
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, size, size));
				LayoutImageButton(handler);
				return (double)handler.PlatformView.Layer.CornerRadius;
			});

			Assert.Equal(size / 2d, actualRadius, Precision);
			await ValidateHasColor(imageButton, Colors.Red);
		}

		[Fact(DisplayName = "Stroke Color Initializes Correctly")]
		public async Task StrokeColorInitializesCorrectly()
		{
			var xplatStrokeColor = Colors.CadetBlue;

			var imageButton = new ImageButtonStub
			{
				Height = 50,
				Width = 100,
				StrokeThickness = 2,
				StrokeColor = xplatStrokeColor
			};

			var expectedValue = xplatStrokeColor.ToPlatform();

			var values = await GetValueAsync(imageButton, (handler) =>
			{
				return new
				{
					ViewValue = imageButton.StrokeColor,
					PlatformViewValue = GetNativeStrokeColor(handler)
				};
			});

			Assert.Equal(xplatStrokeColor, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue);
		}

		//src/Compatibility/Core/tests/iOS/ImageButtonTests.cs
		[Fact]
		[Trait("Category", "ImageButton")]
		public async Task CreatedWithCorrectButtonType()
		{
			var imageButton = new ImageButton();
			var handler = await CreateHandlerAsync(imageButton);

			var buttonType = await InvokeOnMainThreadAsync(() =>
			{
				var uiButton = GetPlatformImageButton(handler);
				return uiButton.ButtonType;
			});

			Assert.NotEqual(UIButtonType.Custom, buttonType);
		}
		UIButton GetPlatformImageButton(ImageButtonHandler imageButtonHandler) =>
			imageButtonHandler.PlatformView;

		[Theory]
		[InlineData(FlowDirection.LeftToRight, FlowDirection.RightToLeft)]
		[InlineData(FlowDirection.RightToLeft, FlowDirection.LeftToRight)]
		public async Task ImageFrameKeepsPhysicalPaddingWhenFlowDirectionChanges(FlowDirection initialDirection, FlowDirection updatedDirection)
		{
			var imageButton = new ImageButton
			{
				Padding = new Thickness(20, 0, 4, 0),
				FlowDirection = initialDirection
			};
			var handler = await CreateHandlerAsync(imageButton);

			await InvokeOnMainThreadAsync(() =>
			{
				var platformButton = GetPlatformImageButton(handler);
				using var renderer = new UIGraphicsImageRenderer(new CGSize(12, 12));
				using var image = renderer.CreateImage(context => context.CGContext.FillRect(new CGRect(0, 0, 12, 12)));
				platformButton.SetImage(image, UIControlState.Normal);
				platformButton.Frame = new CGRect(0, 0, 100, 50);

				AssertFrame(initialDirection);
				imageButton.FlowDirection = updatedDirection;
				AssertFrame(updatedDirection);

				void AssertFrame(FlowDirection direction)
				{
					platformButton.SetNeedsLayout();
					platformButton.LayoutIfNeeded();
					Assert.Equal(direction == FlowDirection.RightToLeft
						? UIUserInterfaceLayoutDirection.RightToLeft
						: UIUserInterfaceLayoutDirection.LeftToRight, platformButton.EffectiveUserInterfaceLayoutDirection);
					Assert.Equal(new CGRect(20, 0, 76, 50), platformButton.ImageView.Frame);
				}
			});
		}

		UIColor GetNativeStrokeColor(ImageButtonHandler imageButtonHandler)
		{
			var platformButton = GetPlatformImageButton(imageButtonHandler);

			if (platformButton.Layer != null)
				return new UIColor(platformButton.Layer.BorderColor);

			return UIColor.Clear;
		}

		Task PerformClick(IImageButton button)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				GetPlatformImageButton(CreateHandler(button)).SendActionForControlEvents(UIControlEvent.TouchUpInside);
			});
		}

		[Fact]
		public async Task FractionalUniformCornerRadiusIsPreserved()
		{
			var imageButton = new ImageButtonStub { CornerRadius = 8.5 };

			var radius = await GetValueAsync(imageButton, handler => (double)handler.PlatformView.Layer.CornerRadius);

			Assert.Equal(8.5, radius, Precision);
		}

		[Fact]
		public async Task FractionalDefaultCornerRadiusKeepsNativeRadius()
		{
			var imageButton = new ImageButtonStub { CornerRadius = -1 };

			var radius = await GetValueAsync(imageButton, handler =>
			{
				handler.PlatformView.Layer.CornerRadius = 7;
				imageButton.CornerRadius = -0.5;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				return (double)handler.PlatformView.Layer.CornerRadius;
			});

			// -0.5 asks for the platform default; it must not be truncated into an explicit 0.
			Assert.Equal(7, radius, Precision);
		}

		[Fact]
		public async Task PaddingReservesCornerMaskStroke()
		{
			var imageButton = new ImageButtonStub
			{
				StrokeColor = Colors.Blue,
				StrokeThickness = 4,
				CornerRadius = 10,
				Padding = new Thickness(2),
			};

			var insets = await GetValueAsync(imageButton, handler =>
			{
				var uniform = GetNativePadding(handler);
				imageButton.CornerRadius = new CornerRadius(4, 8, 12, 16);
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				return (uniform, masked: GetNativePadding(handler));
			});

			Assert.Equal(6, (double)insets.uniform.Left, Precision);
			// The layer border is cleared under the mask, but its stroke still needs the same room.
			Assert.Equal(6, (double)insets.masked.Left, Precision);
			Assert.Equal(6, (double)insets.masked.Top, Precision);
		}

		[Fact]
		public Task ImageBackgroundIsNotRemappedWhenSwitchingCornerMask()
		{
			var source = new FileImageSourceStub("red.png");
			var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
			int backgroundMaps = 0;
			mapper.AppendToMapping(nameof(IView.Background), (_, _) => backgroundMaps++);
			var imageButton = new ImageButtonStub { CornerRadius = 10, PropertyMapperOverrides = mapper };

			return InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(imageButton);
				var platformView = handler.PlatformView;
				var provider = handler.Services.GetRequiredService<IImageSourceServiceProvider>();
				await platformView.UpdateBackgroundImageSourceAsync(source, provider);
				imageButton.Background = new ImageSourcePaint(source);

				var background = Assert.Single(platformView.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
				var initialMaps = backgroundMaps;
				imageButton.CornerRadius = new CornerRadius(4, 8, 12, 16);
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.NotNull(platformView.Layer.Mask);
				imageButton.CornerRadius = 10;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Null(platformView.Layer.Mask);

				Assert.Equal(initialMaps, backgroundMaps);
				Assert.Same(background, Assert.Single(platformView.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer"));
			});
		}

		[Fact]
		public async Task GradientRefreshesWhenSwitchingCornerMask()
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				StrokeColor = Colors.Green,
				StrokeThickness = 2,
				CornerRadius = 10,
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler(imageButton);
				CALayer GetGradient() =>
					Assert.Single(handler.PlatformView.Layer.Sublayers ?? [], l => l.Name == "MauiBackgroundLayer");

				Assert.Equal(2, (double)GetGradient().BorderWidth);

				imageButton.CornerRadius = new CornerRadius(4, 8, 12, 16);
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.NotNull(handler.PlatformView.Layer.Mask);
				Assert.Equal(0, (double)GetGradient().CornerRadius);
				Assert.Equal(0, (double)GetGradient().BorderWidth);

				imageButton.CornerRadius = 10;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Null(handler.PlatformView.Layer.Mask);
				Assert.Equal(10, (double)GetGradient().CornerRadius, Precision);
				Assert.Equal(2, (double)GetGradient().BorderWidth);
			});
		}

		UIEdgeInsets GetNativePadding(ImageButtonHandler imageButtonHandler)
		{
			var button = GetPlatformImageButton(imageButtonHandler);
			var insets = button.Configuration.ContentInsets;
			var rtl = button.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;
			return new UIEdgeInsets(insets.Top, rtl ? insets.Trailing : insets.Leading, insets.Bottom, rtl ? insets.Leading : insets.Trailing);
		}

		bool ImageSourceLoaded(ImageButtonHandler imageButtonHandler) =>
			imageButtonHandler.PlatformView.ImageView.Image != null;

		public partial class ImageButtonImageHandlerTests
		{
			protected override bool UsesAnimatedImages => false;
		}
	}
}