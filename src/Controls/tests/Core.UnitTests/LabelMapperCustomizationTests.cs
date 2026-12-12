using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class LabelMapperCustomizationTests
	{
		// The Label remap only runs once per process, and the Label type is already initialized by other
		// tests, so the scenario runs against fresh copies of the MAUI assemblies.
		[Fact]
		public void LabelHandlerCustomizationsAddedAfterUseMauiAppSurviveFirstLabel()
		{
			var context = new IsolatedMauiLoadContext();
			try
			{
				var scenario = context.LoadFromAssemblyName(typeof(LabelMapperCustomizationTests).Assembly.GetName())
					.GetType(typeof(LabelMapperCustomizationTests).FullName)
					.GetMethod(nameof(RunCustomizationScenario), BindingFlags.NonPublic | BindingFlags.Static);

				var calledMappings = (string[])scenario.Invoke(null, null);

				Assert.Equal(new[] { nameof(Label.Text), nameof(Label.LineBreakMode) }, calledMappings);
			}
			finally
			{
				context.Unload();
			}
		}

		static string[] RunCustomizationScenario()
		{
			if (AssemblyLoadContext.GetLoadContext(typeof(Label).Assembly) == AssemblyLoadContext.Default)
				throw new InvalidOperationException("The scenario must run against isolated MAUI assemblies.");

			MauiApp.CreateBuilder().UseMauiApp<Application>();

			var calledMappings = new List<string>();
			LabelHandler.Mapper.AppendToMapping(nameof(Label.Text), (_, _) => calledMappings.Add(nameof(Label.Text)));
			LabelHandler.Mapper.AppendToMapping(nameof(Label.LineBreakMode), (_, _) => calledMappings.Add(nameof(Label.LineBreakMode)));

			var label = new Label { Text = "Text" };
			var handler = new LabelHandler();
			LabelHandler.Mapper.UpdateProperty(handler, label, nameof(Label.Text));
			LabelHandler.Mapper.UpdateProperty(handler, label, nameof(Label.LineBreakMode));

			return calledMappings.ToArray();
		}

		sealed class IsolatedMauiLoadContext : AssemblyLoadContext
		{
			public IsolatedMauiLoadContext() : base(isCollectible: true)
			{
			}

			protected override Assembly Load(AssemblyName assemblyName)
			{
				var path = Path.Combine(AppContext.BaseDirectory, assemblyName.Name + ".dll");
				return assemblyName.Name.StartsWith("Microsoft.Maui", StringComparison.Ordinal) && File.Exists(path)
					? LoadFromAssemblyPath(path)
					: null;
			}
		}
	}
}
