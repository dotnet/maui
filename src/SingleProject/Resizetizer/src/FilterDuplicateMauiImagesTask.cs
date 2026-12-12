using System;
using System.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Microsoft.Maui.Resizetizer
{
	public class FilterDuplicateMauiImagesTask : Task
	{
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

		static bool ImagesMatch(ITaskItem first, ITaskItem second)
		{
			if (!string.Equals(first.GetMetadata("FullPath"), second.GetMetadata("FullPath"), StringComparison.Ordinal))
				return false;

			ResizeImageInfo firstInfo, secondInfo;
			try
			{
				firstInfo = ResizeImageInfo.Parse(first);
				secondInfo = ResizeImageInfo.Parse(second);
			}
			catch (Exception)
			{
				// Leave invalid items in place so ResizetizeImages reports the usual error.
				return false;
			}

			return string.Equals(firstInfo.Alias, secondInfo.Alias, StringComparison.Ordinal) &&
				Nullable.Equals(firstInfo.BaseSize, secondInfo.BaseSize) &&
				firstInfo.Resize == secondInfo.Resize &&
				Nullable.Equals(firstInfo.TintColor, secondInfo.TintColor) &&
				Nullable.Equals(firstInfo.Color, secondInfo.Color) &&
				firstInfo.IsAppIcon == secondInfo.IsAppIcon &&
				firstInfo.ForegroundScale.Equals(secondInfo.ForegroundScale) &&
				string.Equals(firstInfo.ForegroundFilename, secondInfo.ForegroundFilename, StringComparison.Ordinal) &&
				string.Equals(firstInfo.MonochromeFilename, secondInfo.MonochromeFilename, StringComparison.Ordinal) &&
				firstInfo.Quality == secondInfo.Quality &&
				string.Equals(firstInfo.DarkFilename, secondInfo.DarkFilename, StringComparison.Ordinal) &&
				Nullable.Equals(firstInfo.DarkColor, secondInfo.DarkColor) &&
				Nullable.Equals(firstInfo.DarkTintColor, secondInfo.DarkTintColor);
		}

		static string GetOutputName(ITaskItem image) =>
			new ResizeImageInfo
			{
				Filename = image.GetMetadata("FullPath"),
				Alias = image.GetMetadata("Link"),
			}.OutputName;
	}
}
