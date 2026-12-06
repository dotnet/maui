using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace Microsoft.Maui.UnitTests
{
	[CollectionDefinition(nameof(HandlerBatchingSwitchTests), DisableParallelization = true)]
	public sealed class HandlerBatchingSwitchCollection
	{
	}

	[Category(TestCategory.Core, TestCategory.Lifecycle)]
	[Collection(nameof(HandlerBatchingSwitchTests))]
	public class HandlerBatchingSwitchTests
	{
		const string Batching = "Microsoft.Maui.Experimental.HandlerUpdateBatching";
		const string AutoDispatch = Batching + ".AutoDispatch";

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void StockButtonUsesStartupSwitches(bool batching, bool autoDispatch)
		{
			AppContext.TryGetSwitch(Batching, out var originalBatching);
			AppContext.TryGetSwitch(AutoDispatch, out var originalAutoDispatch);
			var context = new MauiLoadContext();

			try
			{
				AppContext.SetSwitch(Batching, batching);
				AppContext.SetSwitch(AutoDispatch, autoDispatch);

				// VisualElement caches these switches, so each combination needs fresh MAUI statics.
				var testAssembly = context.LoadFromAssemblyPath(typeof(HandlerBatchingSwitchTests).Assembly.Location);
				var testType = testAssembly.GetType(typeof(HandlerBatchingSwitchTests).FullName, throwOnError: true);
				var verify = testType.GetMethod(nameof(VerifySwitchBehavior), BindingFlags.NonPublic | BindingFlags.Static);
				verify.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [batching, autoDispatch], null);
			}
			finally
			{
				context.Unload();
				AppContext.SetSwitch(Batching, originalBatching);
				AppContext.SetSwitch(AutoDispatch, originalAutoDispatch);
			}
		}

		static void VerifySwitchBehavior(bool batching, bool autoDispatch)
		{
			var automatic = batching && autoDispatch;
			var view = new Button { ClassId = "initial" };
			var values = new List<string>();
			var dispatcher = new QueuedDispatcher();
			using var services = new ServiceCollection().AddSingleton<IDispatcher>(dispatcher).BuildServiceProvider();
			var mapper = new PropertyMapper<Button, HandlerStub>
			{
				[nameof(Button.ClassId)] = (_, button) => values.Add(button.ClassId)
			};
			var handler = new HandlerStub(mapper);
			handler.SetMauiContext(new MauiContext(services));
			handler.SetVirtualView(view);
			values.Clear();

			view.ClassId = "outside";
			Assert.Equal(new[] { "outside" }, values);
			view.ClassId = "trailing";
			Assert.Equal(automatic ? new[] { "outside" } : new[] { "outside", "trailing" }, values);
			if (automatic)
				dispatcher.DrainOne();
			Assert.Equal(new[] { "outside", "trailing" }, values);
			Assert.Empty(dispatcher.Pending);

			values.Clear();
			view.BatchBegin();
			view.ClassId = "outer";
			view.BatchBegin();
			view.ClassId = "inner";
			view.BatchCommit();
			Assert.Equal(batching ? Array.Empty<string>() : new[] { "outer", "inner" }, values);

			view.ClassId = "final";
			view.BatchCommit();
			Assert.Equal(batching ? new[] { "final" } : new[] { "outer", "inner", "final" }, values);
			Assert.Empty(dispatcher.Pending);
		}

		sealed class MauiLoadContext() : AssemblyLoadContext(isCollectible: true)
		{
			protected override Assembly Load(AssemblyName assemblyName)
			{
				if (assemblyName.Name is not { } name || !name.StartsWith("Microsoft.Maui", StringComparison.Ordinal))
					return null;

				var path = Path.Combine(AppContext.BaseDirectory, name + ".dll");
				return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
			}
		}

		sealed class QueuedDispatcher : IDispatcher
		{
			public Queue<Action> Pending { get; } = new();
			public bool IsDispatchRequired => false;

			public bool Dispatch(Action action)
			{
				Pending.Enqueue(action);
				return true;
			}

			public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
			public IDispatcherTimer CreateTimer() => throw new NotSupportedException();

			public void DrainOne() => Pending.Dequeue().Invoke();
		}
	}
}
