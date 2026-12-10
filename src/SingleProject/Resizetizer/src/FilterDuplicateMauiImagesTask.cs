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

			ImagesToImport = ImportedImages.Where(image =>
			{
				var sourceProject = image.GetMetadata("MSBuildSourceProjectFile");
				if (string.IsNullOrEmpty(sourceProject) || string.Equals(sourceProject, ProjectFile, StringComparison.Ordinal))
					return true;

				return !projectImagesByPath[image.GetMetadata("FullPath")].Any(projectImage =>
					ImageMetadata.All(name => string.Equals(projectImage.GetMetadata(name), image.GetMetadata(name), StringComparison.Ordinal)));
			}).ToArray();

			return true;
		}
	}
}
