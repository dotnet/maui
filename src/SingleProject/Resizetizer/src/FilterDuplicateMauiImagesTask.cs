using System;
using System.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Microsoft.Maui.Resizetizer
{
	public class FilterDuplicateMauiImagesTask : Task
	{
		static readonly string[] ImageMetadata =
		{
			"Link", "BaseSize", "Resize", "TintColor", "Color", "IsAppIcon",
			"ForegroundScale", "ForegroundFile", "MonochromeFile", "ResizeQuality",
			"DarkFile", "DarkColor", "DarkTintColor",
		};

		[Required]
		public string ProjectFile { get; set; }

		public ITaskItem[] ProjectImages { get; set; } = Array.Empty<ITaskItem>();

		[Required]
		public ITaskItem[] ImportedImages { get; set; }

		[Output]
		public ITaskItem[] ImagesToImport { get; set; }

		public override bool Execute()
		{
			var projectImagesByPath = ProjectImages.ToLookup(image => image.GetMetadata("FullPath"), StringComparer.Ordinal);
			var imagesByOutputName = ProjectImages.Concat(ImportedImages).ToLookup(GetOutputName, StringComparer.Ordinal);

			ImagesToImport = ImportedImages.Where(image =>
			{
				var sourceProject = image.GetMetadata("MSBuildSourceProjectFile");
				if (string.IsNullOrEmpty(sourceProject) || string.Equals(sourceProject, ProjectFile, StringComparison.Ordinal))
					return true;

				if (!projectImagesByPath[image.GetMetadata("FullPath")].Any(projectImage => ImagesMatch(projectImage, image)))
					return true;

				// Keep the original order for genuine collisions so last-wins behavior is unchanged.
				return imagesByOutputName[GetOutputName(image)].Any(other => !ImagesMatch(other, image));
			}).ToArray();

			return true;
		}

		static bool ImagesMatch(ITaskItem first, ITaskItem second) =>
			string.Equals(first.GetMetadata("FullPath"), second.GetMetadata("FullPath"), StringComparison.Ordinal) &&
			ImageMetadata.All(name => string.Equals(first.GetMetadata(name), second.GetMetadata(name), StringComparison.Ordinal));

		static string GetOutputName(ITaskItem image) =>
			new ResizeImageInfo
			{
				Filename = image.GetMetadata("FullPath"),
				Alias = image.GetMetadata("Link"),
			}.OutputName;
	}
}
