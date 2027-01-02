using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Xunit;

namespace Microsoft.Maui.Resizetizer.Tests
{
	public class GetMauiAssetsPathTests : MSBuildTaskTestFixture<GetMauiAssetPath>
	{
		static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
		static string ProjectDirectory => IsWindows ? @"C:\src\code\MyProject" : @"/usr/code/MyProject";
		static string LibraryProjectDirectory => ProjectDirectory + (IsWindows ? @"\ClassLibrary1" : @"/ClassLibrary1");
		static string Sep => IsWindows ? @"\" : "/";

		public GetMauiAssetsPathTests(ITestOutputHelper output)
			: base(output)
		{
		}

		protected GetMauiAssetPath GetNewTask(string folderName, params ITaskItem[] input) => new()
		{
			ProjectDirectory = ProjectDirectory,
			FolderName = folderName,
			Input = input
		};

		public static IEnumerable<object[]> LinkMetadataIsBlankData()
		{
			yield return new object[] { "foo.mp3", "foo.mp3", null };
			yield return new object[] { ProjectDirectory + @"\foo.mp3", "foo.mp3", null };
			yield return new object[] { "foo.mp3", $"Assets{Sep}foo.mp3", "Assets" };
			yield return new object[] { "Resources/Assets/foo.mp3", $"Resources{Sep}Assets{Sep}foo.mp3", null };
			yield return new object[] { @"Resources\Assets\foo.mp3", $"Resources{Sep}Assets{Sep}foo.mp3", null };
			yield return new object[] { ProjectDirectory + @"\foo.mp3", $"Assets{Sep}foo.mp3", "Assets" };
		}

		[Theory]
		[MemberData(nameof(LinkMetadataIsBlankData))]
		public void LinkMetadataIsBlank(string input, string output, string folderName)
		{
			var item = new TaskItem(input);
			var task = GetNewTask(folderName, item);
			var success = task.Execute();
			Assert.True(success, $"{task.GetType()}.Execute() failed.");
			Assert.Equal(output, task.Output[0].GetMetadata("Link"));
		}

		public static IEnumerable<object[]> UseLinkMetadataData()
		{
			if (IsWindows)
			{
				yield return new object[] { @"C:\Program Files\foo.mp3", "foo.mp3", "foo.mp3", null };
				yield return new object[] { "foo.mp3", ProjectDirectory + @"\foo.mp3", "foo.mp3", null };
				yield return new object[] { @"\Resources\Assets\foo.mp3", @"Resources\Assets\foo.mp3", @"Resources\Assets\foo.mp3", null };
				yield return new object[] { @"/Resources/Assets/foo.mp3", @"Resources\Assets\foo.mp3", @"Resources\Assets\foo.mp3", null };
				// Rooted but not fully qualified links must not throw
				yield return new object[] { "foo.mp3", @"\Assets\foo.mp3", "foo.mp3", null };
				yield return new object[] { "foo.mp3", "/Assets/foo.mp3", "foo.mp3", null };
				yield return new object[] { "foo.mp3", "C:foo.mp3", "foo.mp3", null };
				yield return new object[] { @"C:\Program Files\foo.mp3", "foo.mp3", @"Assets\foo.mp3", "Assets" };
				yield return new object[] { @"C:/Program Files/foo.mp3", "foo.mp3", @"Assets\foo.mp3", "Assets" };
				yield return new object[] { "foo.mp3", ProjectDirectory + @"\foo.mp3", @"Assets\foo.mp3", "Assets" };
			}
			else
			{
				yield return new object[] { @"/Program Files/foo.mp3", "foo.mp3", "foo.mp3", null };
				yield return new object[] { "foo.mp3", ProjectDirectory + @"/foo.mp3", "foo.mp3", null };
				yield return new object[] { @"\Resources\Assets\foo.mp3", @"Resources\Assets\foo.mp3", @"Resources/Assets/foo.mp3", null };
				yield return new object[] { @"/Resources/Assets/foo.mp3", "Resources/Assets/foo.mp3", "Resources/Assets/foo.mp3", null };
				yield return new object[] { @"\Program Files\foo.mp3", "foo.mp3", @"Assets/foo.mp3", "Assets" };
				yield return new object[] { @"/Program Files/foo.mp3", "foo.mp3", @"Assets/foo.mp3", "Assets" };
				yield return new object[] { "foo.mp3", ProjectDirectory + @"/foo.mp3", @"Assets/foo.mp3", "Assets" };
			}
		}

		[Theory]
		[MemberData(nameof(UseLinkMetadataData))]
		public void UseLinkMetadata(string input, string link, string output, string folderName)
		{
			var item = new TaskItem(input);
			item.SetMetadata("Link", link);
			var task = GetNewTask(folderName, item);
			var success = task.Execute();
			Assert.True(success, $"{task.GetType()}.Execute() failed.");
			Assert.Equal(output, task.Output[0].GetMetadata("Link"));
		}

		public static IEnumerable<object[]> UseTargetPathData()
		{
			yield return new object[] { "foo.mp3", "foo.mp3", null };
			yield return new object[] { "foo.mp3", $"Assets{Sep}foo.mp3", "Assets" };
		}

		[Theory]
		[MemberData(nameof(UseTargetPathData))]
		public void UseTargetPath(string input, string output, string folderName)
		{
			var item = new TaskItem(input);
			var task = GetNewTask(folderName, item);
			task.ItemMetadata = "TargetPath";
			var success = task.Execute();
			Assert.True(success, $"{task.GetType()}.Execute() failed.");
			Assert.Equal(output, task.Output[0].GetMetadata("TargetPath"));
		}

		[Theory]
		[InlineData("data.txt")]
		[InlineData("archive/data.txt")]
		public void RepeatedAssetDoesNotWarn(string secondLink)
		{
			var first = new TaskItem("data.txt");
			var second = new TaskItem("./data.txt");
			second.SetMetadata("Link", secondLink);
			var task = GetNewTask(null, first, second);
			task.BuildEngine = this;

			Assert.True(task.Execute());
			Assert.Equal(2, task.Output.Length);
			Assert.Empty(LogWarningEvents);
		}

		[Theory]
		[InlineData("./shared.txt")]
		[InlineData("folder/../Shared.txt")]
		public void DistinctAssetsWithEquivalentWindowsPackagePathsWarnWithoutRewritingMetadata(string secondLink)
		{
			var first = new TaskItem("first.txt");
			first.SetMetadata("Link", "Shared.txt");
			var second = new TaskItem("second.txt");
			second.SetMetadata("Link", secondLink);
			var task = GetNewTask(null, first, second);
			task.BuildEngine = this;
			task.ItemMetadata = "TargetPath";

			Assert.True(task.Execute());
			Assert.Equal(secondLink.Replace("/", Sep, StringComparison.Ordinal), task.Output[1].GetMetadata("TargetPath"));
			var warning = Assert.Single(LogWarningEvents);
			Assert.Equal("MAUI1005", warning.Code);
			Assert.Contains("Different MauiAsset sources map to package path 'Shared.txt'", warning.Message, StringComparison.Ordinal);
			Assert.Contains("first.txt", warning.Message, StringComparison.Ordinal);
			Assert.Contains("second.txt", warning.Message, StringComparison.Ordinal);
		}

		[Theory]
		[InlineData("first.link", "second.link", @"sub\shared.txt", "sub/shared.txt", true)]
		[InlineData("shared.link", "shared.link", "first.txt", "second.txt", false)]
		[InlineData("first.link", "Resources/sub/shared.txt", "sub/shared.txt", "", true)]
		public void AppleCollisionsUseBundleResourceNames(string firstLink, string secondLink, string firstLogicalName, string secondLogicalName, bool expectWarning)
		{
			var first = new TaskItem("first.txt");
			first.SetMetadata("Link", firstLink);
			first.SetMetadata("LogicalName", firstLogicalName);
			var second = new TaskItem("second.txt");
			second.SetMetadata("Link", secondLink);
			second.SetMetadata("LogicalName", secondLogicalName);
			var task = GetNewTask(null, first, second);
			task.BuildEngine = this;
			task.UseAppleBundleResourcePaths = true;
			task.AppleResourcePrefix = "Resources";
			var originalLogicalName = first.GetMetadata("LogicalName");

			Assert.True(task.Execute());
			Assert.Equal(originalLogicalName, task.Output[0].GetMetadata("LogicalName"));
			Assert.Equal(secondLink.Replace("/", Sep, StringComparison.Ordinal), task.Output[1].GetMetadata("Link"));
			if (expectWarning)
			{
				var warning = Assert.Single(LogWarningEvents);
				Assert.Equal("MAUI1005", warning.Code);
				Assert.Contains("package path 'sub/shared.txt'", warning.Message, StringComparison.Ordinal);
			}
			else
			{
				Assert.Empty(LogWarningEvents);
			}
		}

		[Fact]
		public void ApplePublishAssetDoesNotCollideWithBundleResource()
		{
			var bundle = new TaskItem("bundle.txt");
			bundle.SetMetadata("LogicalName", "shared.txt");
			var publish = new TaskItem("publish.txt");
			publish.SetMetadata("LogicalName", "shared.txt");
			publish.SetMetadata("PublishFolderType", "Assembly");
			var task = GetNewTask(null, bundle, publish);
			task.BuildEngine = this;
			task.UseAppleBundleResourcePaths = true;

			Assert.True(task.Execute());
			Assert.Empty(LogWarningEvents);
			Assert.Contains(publish, task.Output);
		}

		public static IEnumerable<object[]> UseProjectDirectoryData()
		{
			yield return new object[] { LibraryProjectDirectory + @"\foo.mp3", "foo.mp3", null, null };
			yield return new object[] { LibraryProjectDirectory + @"\foo.mp3", "foo.mp3", null, @"\" };
			yield return new object[] { LibraryProjectDirectory + @"\foo.mp3", "foo.mp3", null, @"/" };
			yield return new object[] { LibraryProjectDirectory + (IsWindows ? @"\foo.mp3" : "/foo.mp3"), $"Assets{Sep}foo.mp3", "Assets", null };
			yield return new object[] { LibraryProjectDirectory + (IsWindows ? @"\foo.mp3" : "/foo.mp3"), $"Assets{Sep}foo.mp3", "Assets", @"\" };
			yield return new object[] { LibraryProjectDirectory + (IsWindows ? @"\foo.mp3" : "/foo.mp3"), $"Assets{Sep}foo.mp3", "Assets", @"/" };
		}

		[Theory]
		[MemberData(nameof(UseProjectDirectoryData))]
		public void UseProjectDirectory(string input, string output, string folderName, string suffix)
		{
			var item = new TaskItem(input);
			item.SetMetadata("ProjectDirectory", LibraryProjectDirectory + suffix);
			var task = GetNewTask(folderName, item);
			var success = task.Execute();
			Assert.True(success, $"{task.GetType()}.Execute() failed.");
			Assert.Equal(output, task.Output[0].GetMetadata("Link"));
		}
	}
}
