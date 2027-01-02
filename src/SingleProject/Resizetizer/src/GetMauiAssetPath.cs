using System;
using System.IO;
using System.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Microsoft.Maui.Resizetizer
{
	/// <summary>
	/// Takes the incoming @(MauiAsset) item group, and returns the proper metadata to include it in the app.
	/// The main reason we need a task for this is to preserve directory structure.
	/// 
	/// Some examples:
	/// Resources\foo.mp3 -> Resources\foo.mp3
	/// C:\src\code\MyProject\Resources\foo.mp3 -> Resources\foo.mp3
	/// C:\some\random\path\foo.mp3 -> foo.mp3
	/// </summary>
	[MSBuildMultiThreadableTask]
	public class GetMauiAssetPath : MauiTask
	{
		/// <summary>
		/// The value for $(MSBuildProjectDirectory) in the current project
		/// </summary>
		[Required]
		public string ProjectDirectory { get; set; }

		/// <summary>
		/// The name of any folders to prefix with
		/// </summary>
		public string FolderName { get; set; }

		/// <summary>
		/// On Windows, %(TargetPath) is passed in, %(Link) by default for other platforms
		/// </summary>
		public string ItemMetadata { get; set; } = "Link";

		/// <summary>
		/// Use Apple bundle resource names for collision diagnostics.
		/// </summary>
		public bool UseAppleBundleResourcePaths { get; set; }

		/// <summary>
		/// The resource prefixes Apple packaging strips from paths without a logical name.
		/// </summary>
		public string AppleResourcePrefix { get; set; }

		public ITaskItem[] Input { get; set; }

		[Output]
		public ITaskItem[] Output { get; set; }

		public override bool Execute()
		{
			if (Input != null && Input.Length > 0)
			{
				foreach (var item in Input)
				{
					var link = item.GetMetadata("Link");
					var path = string.IsNullOrEmpty(link)
						? Normalize(item.ItemSpec)
						: Normalize(link);
					if (Path.IsPathRooted(path))
					{
						// On Windows, rooted paths are not always fully qualified (\Assets\foo.mp3, C:foo.mp3),
						// so resolve them through the task environment instead of constructing an AbsolutePath.
						path = Path.GetFullPath(TaskEnvironment.GetAbsolutePath(path).Value);
						var project = Normalize(item.GetMetadata("ProjectDirectory"));
						if (!MakeRelative(project, ref path) && !MakeRelative(ProjectDirectory, ref path))
						{
							// If this is a random path, the best we can do is use the file name
							path = Path.GetFileName(path);
						}
					}
					// Prepend FolderName if not blank
					if (!string.IsNullOrEmpty(FolderName))
					{
						path = Path.Combine(FolderName, path);
					}
					item.SetMetadata(ItemMetadata, path);
				}

				var isWindowsTarget = ItemMetadata == "TargetPath";
				var destinationComparer = isWindowsTarget ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
				var sourceComparer = Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
				var applePrefixes = UseAppleBundleResourcePaths
					? (AppleResourcePrefix ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
						.Select(prefix => prefix.Replace('\\', '/').Trim() + "/")
						.Where(prefix => prefix.Length > 1)
						.ToArray()
					: Array.Empty<string>();
				var assetsToCheck = UseAppleBundleResourcePaths
					? Input.Where(item => string.IsNullOrEmpty(item.GetMetadata("PublishFolderType")))
					: Input;
				foreach (var group in assetsToCheck.GroupBy(item => GetDestinationKey(item, isWindowsTarget, applePrefixes), destinationComparer))
				{
					var sources = group.GroupBy(item => item.GetMetadata("FullPath"), sourceComparer).Select(items => items.First()).ToArray();
					if (sources.Length > 1)
					{
						Log.LogWarning(null, "MAUI1005", null, null, 0, 0, 0, 0,
							"Different MauiAsset sources map to package path '{0}': {1}. Give these assets distinct package paths.",
							UseAppleBundleResourcePaths ? group.Key : sources[0].GetMetadata(ItemMetadata),
							string.Join(", ", sources.Select(item => item.ItemSpec)));
					}
				}

				Output = Input;
			}

			return !Log.HasLoggedErrors;
		}

		string GetDestinationKey(ITaskItem item, bool isWindowsTarget, string[] applePrefixes)
		{
			var destination = item.GetMetadata(ItemMetadata);
			if (UseAppleBundleResourcePaths)
			{
				var logicalName = item.GetMetadata("LogicalName");
				if (!string.IsNullOrEmpty(logicalName))
					return logicalName.Replace('\\', '/');

				destination = destination.Replace('\\', '/');
				var prefixLength = 0;
				foreach (var prefix in applePrefixes)
				{
					if (prefix.Length > prefixLength && destination.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
						prefixLength = prefix.Length;
				}

				return destination.Substring(prefixLength);
			}

			// Compare paths relative to a common base without rewriting the package metadata.
			return isWindowsTarget ? Path.GetFullPath(Path.Combine(ProjectDirectory, destination)) : destination;
		}

		static string Normalize(string path) =>
			path?.Replace('\\', Path.DirectorySeparatorChar)?.Replace('/', Path.DirectorySeparatorChar);

		bool MakeRelative(string projectDirectory, ref string path)
		{
			if (string.IsNullOrEmpty(projectDirectory))
				return false;

			projectDirectory = Path.GetFullPath(TaskEnvironment.GetAbsolutePath(projectDirectory).Value);
			if (!projectDirectory.EndsWith(Path.DirectorySeparatorChar.ToString()))
			{
				projectDirectory += Path.DirectorySeparatorChar;
			}
			if (path.StartsWith(projectDirectory, StringComparison.OrdinalIgnoreCase))
			{
				path = path.Substring(projectDirectory.Length);
				return true;
			}
			return false;
		}
	}
}
