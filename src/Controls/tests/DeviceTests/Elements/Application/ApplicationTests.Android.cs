using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using AActivity = Android.App.Activity;
using AApplication = Android.App.Application;
using ASoftInput = Android.Views.SoftInput;
using AndroidApplication = Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.Application;
using WindowSoftInputModeAdjust = Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.WindowSoftInputModeAdjust;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Application)]
	public partial class ApplicationTests : ControlsHandlerTestBase
	{
		[Category(TestCategory.Application)]
		[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
		public class SoftInputModeTests : ControlsHandlerTestBase
		{
			[Fact]
			public async Task SoftInputModeDefaultsToAdjustPan()
			{
				const ASoftInput nativeMode = ASoftInput.AdjustResize | ASoftInput.StateAlwaysVisible;
				await RunTests((_, windowHandler) =>
				{
					Assert.Equal(ASoftInput.AdjustPan, windowHandler.LastASoftInputSet);
					return Task.CompletedTask;
				}, (_, activity) =>
				{
					activity.Window.SetSoftInputMode(nativeMode);
					Assert.Equal(nativeMode, activity.Window.Attributes.SoftInputMode);
				});
			}

			[Fact]
			public async Task SoftInputModeSetOnApplicationPropagatesToWindowHandlers()
			{
				await RunTests((app, windowHandler) =>
				{
					// Set to Resize
					Controls.PlatformConfiguration.AndroidSpecific.Application.SetWindowSoftInputModeAdjust(
						app,
						Controls.PlatformConfiguration.AndroidSpecific.WindowSoftInputModeAdjust.Resize);

					// Validate the mapper on the window handler is called with correct value
					Assert.Equal(ASoftInput.AdjustResize, windowHandler.LastASoftInputSet);

					// Set to Pan
					Controls.PlatformConfiguration.AndroidSpecific.Application.SetWindowSoftInputModeAdjust(
						app,
						Controls.PlatformConfiguration.AndroidSpecific.WindowSoftInputModeAdjust.Pan);

					// Validate the mapper on the window handler is called with correct value
					Assert.Equal(ASoftInput.AdjustPan, windowHandler.LastASoftInputSet);
					return Task.CompletedTask;
				});
			}


			[Theory]
			[InlineData(false)]
			[InlineData(true)]
			public async Task NativeAdjustNothingIsPreservedUnlessApplicationModeIsExplicit(bool explicitApplicationMode)
			{
				var nativeMode = ASoftInput.AdjustNothing | ASoftInput.StateAlwaysVisible;
				await RunTests((_, windowHandler) =>
				{
					Assert.Equal(explicitApplicationMode ? ASoftInput.AdjustPan : nativeMode,
						windowHandler.LastASoftInputSet);
					return Task.CompletedTask;
				}, (app, activity) =>
				{
					activity.Window.SetSoftInputMode(nativeMode);
					if (explicitApplicationMode)
					{
						Controls.PlatformConfiguration.AndroidSpecific.Application.SetWindowSoftInputModeAdjust(
							app, Controls.PlatformConfiguration.AndroidSpecific.WindowSoftInputModeAdjust.Pan);
					}
				});
			}

			public enum PanAssignment
			{
				AttachedSetter,
				SetValue,
				Binding,
				TwoWayBinding
			}

			internal sealed class SoftInputModeSource
			{
				public WindowSoftInputModeAdjust Mode { get; set; } = WindowSoftInputModeAdjust.Pan;
			}

			[Theory]
			[InlineData(PanAssignment.AttachedSetter)]
			[InlineData(PanAssignment.SetValue)]
			[InlineData(PanAssignment.Binding)]
			[InlineData(PanAssignment.TwoWayBinding)]
			public async Task ExplicitPanOverridesNativeAdjustNothingAfterWindowCreation(PanAssignment assignment)
			{
				var nativeMode = ASoftInput.AdjustNothing | ASoftInput.StateAlwaysVisible;
				await RunTests((app, windowHandler) =>
				{
					Assert.Equal(nativeMode, windowHandler.LastASoftInputSet);
					SetExplicitPan(app, assignment);
					Assert.Equal(ASoftInput.AdjustPan, windowHandler.LastASoftInputSet);

					windowHandler.PlatformView.Window.SetSoftInputMode(nativeMode);
					SetExplicitPan(app, assignment == PanAssignment.TwoWayBinding ? PanAssignment.SetValue : assignment);

					Assert.Equal(nativeMode, windowHandler.LastASoftInputSet);
					return Task.CompletedTask;
				}, (_, activity) => activity.Window.SetSoftInputMode(nativeMode));
			}

			static void SetExplicitPan(SoftInputModeApplication app, PanAssignment assignment)
			{
				var property = AndroidApplication.WindowSoftInputModeAdjustProperty;
				switch (assignment)
				{
					case PanAssignment.AttachedSetter:
						AndroidApplication.SetWindowSoftInputModeAdjust(app, WindowSoftInputModeAdjust.Pan);
						break;
					case PanAssignment.SetValue:
						app.SetValue(property, WindowSoftInputModeAdjust.Pan);
						break;
					case PanAssignment.Binding:
						app.SetBinding(property, Binding.Create(static (SoftInputModeSource source) => source.Mode,
							source: new SoftInputModeSource()));
						break;
					case PanAssignment.TwoWayBinding:
						app.SetBinding(property, Binding.Create(static (SoftInputModeSource source) => source.Mode,
							mode: BindingMode.TwoWay, source: new SoftInputModeSource()));
						break;
				}
			}

			async Task RunTests(Func<SoftInputModeApplication, SoftInputWindowHandlerStub, Task> runTests,
				Action<SoftInputModeApplication, AActivity> beforeWindowCreated = null)
			{
				EnsureHandlerCreated((builder) =>
				{
					builder.Services.AddSingleton<IApplication>((_) => new SoftInputModeApplication());
					builder.ConfigureMauiHandlers(handler =>
					{
						handler.AddHandler<SoftInputModeWindow, SoftInputWindowHandlerStub>();
						handler.AddHandler<SoftInputModeApplication, SoftInputApplicationHandlerStub>();
					});
				});

				await InvokeOnMainThreadAsync(async () =>
				{
					var handlers = new List<IElementHandler>();
					var activity = MauiProgramDefaults.DefaultContext.GetActivity();
					var originalMode = activity.Window.Attributes.SoftInputMode;

					try
					{
						// Setup application stub
						var app = MauiContext.Services.GetService<IApplication>() as SoftInputModeApplication;
						app.Handler = app.ToHandler(MauiContext);

						handlers.Add(app.Handler);
						beforeWindowCreated?.Invoke(app, activity);

						// Setup window
						var windowHandler = (SoftInputWindowHandlerStub)app.Window.ToHandler(MauiContext);
						app.Window.Handler = windowHandler;

						handlers.Insert(0, app.Window.Handler);

						await runTests(app, windowHandler);
					}
					finally
					{
						foreach (var handler in handlers)
						{
							handler.DisconnectHandler();
						}
						activity.Window.SetSoftInputMode(originalMode);
					}
				});
			}

			class SoftInputApplicationHandlerStub : ApplicationHandler
			{
				public SoftInputApplicationHandlerStub() : base(ApplicationHandler.Mapper)
				{
				}

				protected override AApplication CreatePlatformElement()
				{
					return new AApplication();
				}
			}

			class SoftInputModeApplication : Application, IApplication
			{
				public SoftInputModeWindow Window { get; } = new SoftInputModeWindow();

				public SoftInputModeApplication() : base(false)
				{
					Window.Parent = this;
				}

				IReadOnlyList<IWindow> IApplication.Windows
				{
					get
					{
						return new List<IWindow>() { Window };
					}
				}
			}

			class SoftInputModeWindow : Window
			{

			}

			class SoftInputWindowHandlerStub : ElementHandler<IWindow, AActivity>, IWindowHandler
			{
				public ASoftInput LastASoftInputSet => PlatformView?.Window?.Attributes?.SoftInputMode ??
					ASoftInput.AdjustUnspecified;

				public static IPropertyMapper<IWindow, SoftInputWindowHandlerStub> StubMapper =
					new PropertyMapper<IWindow, SoftInputWindowHandlerStub>()
					{
						[Controls.PlatformConfiguration.AndroidSpecific.Application.WindowSoftInputModeAdjustProperty.PropertyName] = MapWindowSoftInputModeAdjust
					};

				public static void MapWindowSoftInputModeAdjust(SoftInputWindowHandlerStub arg1, IWindow arg2)
				{
					Window.MapWindowSoftInputModeAdjust(arg1, arg2);
				}

				public SoftInputWindowHandlerStub() : base(StubMapper, null)
				{

				}

				protected override AActivity CreatePlatformElement()
				{
					return MauiProgramDefaults.DefaultContext.GetActivity();
				}
			}
		}
	}
}
