using System;
using System.IO;
using Microsoft.Build.Utilities;
using Xunit;

namespace Microsoft.Maui.Resizetizer.Tests
{
	public class FilterDuplicateMauiImagesTaskTests
	{
		[Theory]
		[InlineData("Resize", "True", "true")]
		[InlineData("Resize", "true", "")]
		[InlineData("IsAppIcon", "False", "false")]
		[InlineData("BaseSize", "24", "24,24")]
		[InlineData("TintColor", "Red", "#FF0000")]
		[InlineData("Color", "#ffffff", "#FFFFFF")]
		[InlineData("DarkTintColor", "Red", "#FF0000")]
		[InlineData("DarkColor", "#ffffff", "#FFFFFF")]
		[InlineData("ForegroundScale", "1.0", "1")]
		[InlineData("ResizeQuality", "best", "Best")]
		[InlineData("ResizeQuality", "Auto", "")]
		public void EquivalentSettingsRemoveImportedDuplicate(string metadata, string appValue, string importedValue)
		{
			var appImage = new TaskItem(Path.Combine(AppContext.BaseDirectory, "images", "camera.svg"));
			appImage.SetMetadata(metadata, appValue);
			var importedImage = new TaskItem(appImage.ItemSpec);
			importedImage.SetMetadata(metadata, importedValue);
			importedImage.SetMetadata("MSBuildSourceProjectFile", "Library.proj");
			var task = new FilterDuplicateMauiImagesTask
			{
				ProjectFile = "App.proj",
				ProjectImages = new[] { appImage },
				ImportedImages = new[] { importedImage },
			};

			Assert.True(task.Execute());
			Assert.Empty(task.ImagesToImport);
		}

		[Theory]
		[InlineData("")]
		[InlineData("App.proj")]
		public void DuplicateWithoutReferencedProjectOriginIsPreserved(string sourceProject)
		{
			var appImage = new TaskItem(Path.Combine(AppContext.BaseDirectory, "images", "camera.svg"));
			var importedImage = new TaskItem(appImage);
			importedImage.SetMetadata("MSBuildSourceProjectFile", sourceProject);
			var task = new FilterDuplicateMauiImagesTask
			{
				ProjectFile = "App.proj",
				ProjectImages = new[] { appImage },
				ImportedImages = new[] { importedImage },
			};

			Assert.True(task.Execute());
			Assert.Same(importedImage, Assert.Single(task.ImagesToImport));
		}

		[Fact]
		public void InvalidSettingsDoNotThrow()
		{
			var appImage = new TaskItem(Path.Combine(AppContext.BaseDirectory, "images", "camera.svg"));
			appImage.SetMetadata("TintColor", "NotAColor");
			var importedImage = new TaskItem(appImage);
			importedImage.SetMetadata("MSBuildSourceProjectFile", "Library.proj");
			importedImage.SetMetadata("TintColor", "notacolor");
			var task = new FilterDuplicateMauiImagesTask
			{
				ProjectFile = "App.proj",
				ProjectImages = new[] { appImage },
				ImportedImages = new[] { importedImage },
			};

			Assert.True(task.Execute());
			Assert.Equal(new[] { importedImage }, task.ImagesToImport);
		}

		[Theory]
		[InlineData("Resize", "false", "true")]
		[InlineData("IsAppIcon", "true", "false")]
		[InlineData("BaseSize", "24", "48")]
		[InlineData("TintColor", "Red", "Blue")]
		[InlineData("Color", "Red", "Blue")]
		[InlineData("DarkTintColor", "Red", "Blue")]
		[InlineData("DarkColor", "Red", "Blue")]
		[InlineData("ForegroundScale", "1", "0.5")]
		[InlineData("ResizeQuality", "Best", "Fastest")]
		public void DifferentSettingsPreserveCollisionOrder(string metadata, string appValue, string importedValue)
		{
			var appImage = new TaskItem(Path.Combine(AppContext.BaseDirectory, "images", "camera.svg"));
			appImage.SetMetadata(metadata, appValue);
			var conflictingImage = new TaskItem(appImage.ItemSpec);
			conflictingImage.SetMetadata(metadata, importedValue);
			conflictingImage.SetMetadata("MSBuildSourceProjectFile", "Library.proj");
			var importedDuplicate = new TaskItem(appImage);
			importedDuplicate.SetMetadata("MSBuildSourceProjectFile", "Library.proj");
			var task = new FilterDuplicateMauiImagesTask
			{
				ProjectFile = "App.proj",
				ProjectImages = new[] { appImage },
				ImportedImages = new[] { conflictingImage, importedDuplicate },
			};

			Assert.True(task.Execute());
			Assert.Equal(new[] { conflictingImage, importedDuplicate }, task.ImagesToImport);
		}
	}
}
