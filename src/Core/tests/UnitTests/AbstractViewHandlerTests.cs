using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting.Internal;
using Xunit;

namespace Microsoft.Maui.UnitTests
{
	[Category(TestCategory.Core, TestCategory.Lifecycle)]
	public class AbstractViewHandlerTests : IDisposable
	{
		public AbstractViewHandlerTests() => HandlerStub.PlatformViewFactory = null;

		public void Dispose() => HandlerStub.PlatformViewFactory = null;

		[Fact]
		public void ConnectAndDisconnectFireAppropriateNumberOfTimes()
		{
			HandlerStub handlerStub = new HandlerStub();
			handlerStub.SetVirtualView(new Maui.Controls.Button());

			Assert.Equal(1, handlerStub.ConnectHandlerCount);
			Assert.Equal(0, handlerStub.DisconnectHandlerCount);

			handlerStub.SetVirtualView(new Maui.Controls.Button());
			handlerStub.SetVirtualView(new Maui.Controls.Button());
			handlerStub.SetVirtualView(new Maui.Controls.Button());
			Assert.Equal(1, handlerStub.ConnectHandlerCount);
			Assert.Equal(0, handlerStub.DisconnectHandlerCount);

			(handlerStub as IViewHandler).DisconnectHandler();
			Assert.Equal(1, handlerStub.ConnectHandlerCount);
			Assert.Equal(1, handlerStub.DisconnectHandlerCount);

			(handlerStub as IViewHandler).DisconnectHandler();
			Assert.Equal(1, handlerStub.ConnectHandlerCount);
			Assert.Equal(1, handlerStub.DisconnectHandlerCount);


			handlerStub.SetVirtualView(new Maui.Controls.Button());
			Assert.Equal(2, handlerStub.ConnectHandlerCount);
			Assert.Equal(1, handlerStub.DisconnectHandlerCount);
			(handlerStub as IViewHandler).DisconnectHandler();
			Assert.Equal(2, handlerStub.ConnectHandlerCount);
			Assert.Equal(2, handlerStub.DisconnectHandlerCount);
		}

		[Fact]
		public void GetRequiredServiceThrowsOnNoContext()
		{
			HandlerStub handlerStub = new HandlerStub();

			Assert.Null((handlerStub as IViewHandler).MauiContext);

			var ex = Assert.Throws<InvalidOperationException>(() => handlerStub.GetRequiredService<IFooService>());

			Assert.Contains("the context", ex.Message, StringComparison.Ordinal);
			Assert.Contains("MauiContext", ex.Message, StringComparison.Ordinal);
		}

		[Fact]
		public void GetRequiredServiceThrowsOnNoServices()
		{
			HandlerStub handlerStub = new HandlerStub();

			handlerStub.SetMauiContext(new InvalidHandlersContextStub());

			Assert.NotNull(handlerStub.MauiContext);
			Assert.Null(handlerStub.MauiContext.Services);

			var ex = Assert.Throws<InvalidOperationException>(() => handlerStub.GetRequiredService<IFooService>());

			Assert.Contains("the service provider", ex.Message, StringComparison.Ordinal);
			Assert.Contains("MauiContext", ex.Message, StringComparison.Ordinal);
		}

		[Fact]
		public void GetRequiredServiceRetrievesService()
		{
			HandlerStub handlerStub = new HandlerStub();

			var collection = new MauiHandlersCollection();
			collection.TryAddSingleton<IMauiHandlersFactory>(new MauiHandlersFactory(collection));
			collection.TryAddSingleton<IFooService, FooService>();

			var provider = new MauiFactory(collection);

			handlerStub.SetMauiContext(new HandlersContextStub(provider));

			Assert.NotNull(handlerStub.MauiContext);
			Assert.NotNull(handlerStub.MauiContext.Services);

			var foo = handlerStub.GetRequiredService<IFooService>();

			Assert.IsType<FooService>(foo);
		}

		[Fact]
		public void SettingVirtualViewOnHandlerRemovesHandlerFromPreviousVirtualView()
		{
			HandlerStub handlerStub = new HandlerStub();
			var button1 = new Maui.Controls.Button();
			var button2 = new Maui.Controls.Button();
			handlerStub.SetVirtualView(button1);
			handlerStub.SetVirtualView(button2);

			Assert.Null(button1.Handler);
		}

		[Fact]
		public void ChainingToLessTypedParentWorks()
		{
			bool wasMapper1Called = false;
			bool wasMapper2Called = false;
			var mapper1 = new PropertyMapper<IView, HandlerStub>
			{
				[nameof(IView.Background)] = (r, v) => wasMapper1Called = true
			};


			var mapper2 = new PropertyMapper<Button, HandlerStub>(mapper1)
			{
				[nameof(IView.Background)] = (r, v) => wasMapper2Called = true
			};

			HandlerStub handlerStub = new HandlerStub(mapper2);
			handlerStub.SetVirtualView(new ButtonStub());
			handlerStub.UpdateValue(nameof(IView.Background));

			Assert.True(wasMapper1Called);
			Assert.False(wasMapper2Called);
		}

		class CustomNativeButton : object
		{

		}

		class CustomButton : Maui.Controls.Button
		{

		}

		[Fact]
		public void CanUseFactoryForAlternateType()
		{
			HandlerStub.PlatformViewFactory = (h) => { return new CustomNativeButton(); };

			HandlerStub handlerStub = new HandlerStub();
			handlerStub.SetVirtualView(new Maui.Controls.Button());

			Assert.True(handlerStub.PlatformView is CustomNativeButton);
		}

		[Fact]
		public void FactoryCanPuntAndUseOriginalType()
		{
			HandlerStub.PlatformViewFactory = (h) => { return null; };

			HandlerStub handlerStub = new HandlerStub();
			handlerStub.SetVirtualView(new Maui.Controls.Button());

			Assert.NotNull(handlerStub.PlatformView);
			Assert.False(handlerStub.PlatformView is CustomNativeButton);
			Assert.True(handlerStub.PlatformView is object);
		}

		[Fact]
		public void FactoryCanCustomizeBasedOnVirtualView()
		{
			HandlerStub.PlatformViewFactory = (h) =>
			{
				if (h.VirtualView is CustomButton)
				{
					return new CustomNativeButton();
				}

				return null;
			};

			HandlerStub handlerStub = new HandlerStub();
			handlerStub.SetVirtualView(new CustomButton());

			Assert.True(handlerStub.PlatformView is CustomNativeButton);

			HandlerStub handlerStub2 = new HandlerStub();
			handlerStub2.SetVirtualView(new Maui.Controls.Button());

			Assert.True(handlerStub2.PlatformView is object);
		}

		[Fact]
		public void InvokeFrameGivesTheFrameToAnInvokeOverride()
		{
			var handler = new InvokeRecordingHandlerStub();
			handler.SetVirtualView(new Maui.Controls.Button());

			ViewHandler.InvokeFrame(handler, new Rect(1, 2, 3, 4));

			Assert.Equal(new Rect(1, 2, 3, 4), Assert.IsType<Rect>(handler.FrameArgs));
		}

		public static IEnumerable<object[]> ControlsShapeHandlers() => new[]
		{
			new object[] { (Func<ShapeViewHandler>)(() => new BoxViewHandler()), new BoxView() },
			new object[] { (Func<ShapeViewHandler>)(() => new RectangleHandler()), new Maui.Controls.Shapes.Rectangle() },
			new object[] { (Func<ShapeViewHandler>)(() => new LineHandler()), new Maui.Controls.Shapes.Line() },
		};

		[Theory]
		[MemberData(nameof(ControlsShapeHandlers))]
		public void InvokeFrameDoesNotBoxTheFrameOfBuiltInControlsHandlers(Func<ShapeViewHandler> createHandler, IView view)
		{
			var handler = CreateShapeViewHandler(createHandler, view);
			var frame = new Rect(1, 2, 3, 4);

			for (var i = 0; i < 100; i++)
				ViewHandler.InvokeFrame(handler, frame);

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (var i = 0; i < 100; i++)
				ViewHandler.InvokeFrame(handler, frame);
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			GC.KeepAlive(handler);
			Assert.Equal(0, allocated);
		}

		[Fact]
		public void ControlsViewHandlersUseTheFrameFastPathAndDoNotOverrideInvoke()
		{
			// ViewHandler.InvokeFrame skips boxing the frame for handler types declared in Controls, which is only safe
			// while none of them can intercept Invoke.
			var controls = typeof(BoxViewHandler).Assembly;
			var handlerTypes = controls.GetTypes().Where(typeof(ViewHandler).IsAssignableFrom).ToList();
			Assert.Contains(typeof(BoxViewHandler), handlerTypes);

			foreach (var type in handlerTypes)
			{
				var invoke = type.GetMethod(nameof(ElementHandler.Invoke), new[] { typeof(string), typeof(object) });
				Assert.True(invoke.DeclaringType == typeof(ElementHandler), $"{type} overrides Invoke");

				var map = type.GetInterfaceMap(typeof(IElementHandler));
				var target = map.TargetMethods[Array.IndexOf(map.InterfaceMethods, typeof(IElementHandler).GetMethod(nameof(IElementHandler.Invoke)))];
				Assert.True(target.DeclaringType == typeof(ElementHandler), $"{type} reimplements IElementHandler.Invoke");

				var optIn = type.GetProperty(nameof(ViewHandler.IsFrameworkHandlerType), BindingFlags.Instance | BindingFlags.NonPublic).GetMethod;
				Assert.True(optIn.DeclaringType.Assembly == controls, $"{type} doesn't opt into the Frame fast path");
			}
		}

		[Fact]
		public void InvokeFrameGivesTheFrameToACustomizedBoxViewCommand()
		{
			var previousMapper = ShapeViewHandler.CommandMapper;
			object received = null;
			var mapper = new CommandMapper<IShapeView, IShapeViewHandler>(previousMapper);
			mapper.AppendToMapping(nameof(IView.Frame), (_, _, args) => received = args);
			ShapeViewHandler.CommandMapper = mapper;
			try
			{
				var handler = CreateShapeViewHandler(() => new BoxViewHandler(), new BoxView());
				var frame = new Rect(1, 2, 3, 4);

				ViewHandler.InvokeFrame(handler, frame);

				Assert.Equal(frame, Assert.IsType<Rect>(received));
			}
			finally
			{
				ShapeViewHandler.CommandMapper = previousMapper;
			}
		}

		[Fact]
		public void InvokeFrameGivesTheFrameToADerivedBoxViewHandler()
		{
			var handler = new InvokeRecordingBoxViewHandler();
			var frame = new Rect(1, 2, 3, 4);

			ViewHandler.InvokeFrame(handler, frame);

			Assert.Equal(frame, Assert.IsType<Rect>(handler.FrameArgs));
		}

		static ShapeViewHandler CreateShapeViewHandler(Func<ShapeViewHandler> createHandler, IView view)
		{
			var previousFactory = ShapeViewHandler.PlatformViewFactory;
			ShapeViewHandler.PlatformViewFactory = _ => new object();
			try
			{
				var handler = createHandler();
				handler.SetVirtualView(view);
				return handler;
			}
			finally
			{
				ShapeViewHandler.PlatformViewFactory = previousFactory;
			}
		}

		[Fact]
		public void CoreHandlersDoNotOverrideInvoke()
		{
			// ViewHandler.InvokeFrame relies on this to box the frame only for a Frame command that might read it.
			var overriding = typeof(ElementHandler).Assembly.GetTypes()
				.Where(type => typeof(ElementHandler).IsAssignableFrom(type)
					&& type.GetMethod(nameof(ElementHandler.Invoke), new[] { typeof(string), typeof(object) }).DeclaringType != typeof(ElementHandler))
				.Select(type => type.FullName);

			Assert.Empty(overriding);
		}

		class InvokeRecordingHandlerStub : HandlerStub
		{
			public object FrameArgs { get; private set; }

			public override void Invoke(string command, object args)
			{
				if (command == nameof(IView.Frame))
					FrameArgs = args;

				base.Invoke(command, args);
			}
		}

		sealed class InvokeRecordingBoxViewHandler : BoxViewHandler, IElementHandler
		{
			public object FrameArgs { get; private set; }

			void IElementHandler.Invoke(string command, object args)
			{
				if (command == nameof(IView.Frame))
					FrameArgs = args;
			}
		}
	}
}