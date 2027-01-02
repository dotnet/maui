using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace Microsoft.Maui.Resizetizer.Tests
{
	/// <summary>
	/// Drives the real <c>ResizetizeImages</c> target through MSBuild so the interaction between the
	/// task outputs, the stale-file wildcard and the incremental stamp files is covered end to end.
	/// </summary>
	/// <remarks>
	/// The same scenarios run twice: once from an ordinary directory and once from a directory reached
	/// through a symbolic link. The second shape is what a macOS temp path (<c>/tmp</c>,
	/// <c>/var/folders</c>) or a Windows junction looks like, and it used to make the cleanup step
	/// delete every image the task had just generated.
	/// </remarks>
	public class ResizetizeImagesIncrementalTests : BaseTest
	{
		const string ImageName = "camera.png";
		const string GeneratedImage = "obj/resizetizer/r/drawable/camera.png";

		public ResizetizeImagesIncrementalTests(ITestOutputHelper output)
			: base(output)
		{
		}

		[Theory]
		[InlineData("", "")]
		[InlineData("False", "false")]
		public void TransitiveMauiImageIsProcessedOnce(string appResize, string packageResize)
		{
			const string packageImage = "camera_color.png";
			var project = CreateProject(throughLink: false);
			var directory = project.PhysicalDirectory;
			var appPath = Path.Combine(directory, "App.proj");
			var app = XDocument.Load(appPath);
			var libraryDirectory = Path.Combine(directory, "Library");
			Directory.CreateDirectory(libraryDirectory);

			File.Copy(Path.Combine(AppContext.BaseDirectory, "images", packageImage),
				Path.Combine(project.ImagesDirectory, packageImage));

			File.WriteAllText(Path.Combine(directory, "PackageImages.targets"),
				$"""
				<Project>
				  <ItemGroup>
				    <MauiImage Include="$(MSBuildThisFileDirectory)images/{packageImage}" Resize="{packageResize}" />
				  </ItemGroup>
				</Project>
				""");
			File.WriteAllText(Path.Combine(libraryDirectory, "Library.proj"),
				"""
				<Project>
				  <Import Project="../PackageImages.targets" />
				  <Import Project="../Microsoft.Maui.Resizetizer.After.targets" />
				</Project>
				""");
			app.Root.Add(
				new XElement("Import", new XAttribute("Project", "PackageImages.targets")),
				new XElement("ItemGroup", new XElement("ProjectReference", new XAttribute("Include", "Library/Library.proj"))));
			if (!string.IsNullOrEmpty(appResize))
			{
				app.Root.Add(new XElement("ItemGroup",
					new XElement("MauiImage",
						new XAttribute("Update", $"$(MSBuildThisFileDirectory)images/{packageImage}"),
						new XAttribute("Resize", appResize))));
			}
			app.Save(appPath);

			Build(project);

			Assert.Single(File.ReadLines(Path.Combine(directory, "obj", "mauiimage.inputs")),
				line => line.Contains($"{packageImage};", StringComparison.Ordinal));
			Assert.True(File.Exists(Path.Combine(directory, "obj", "resizetizer", "r", "drawable", packageImage)));
		}

		[Theory]
		[InlineData("false", 1)]
		[InlineData("true", 2)]
		public void TransitiveMauiGifUsesEffectiveResizeDefault(string libraryResize, int expectedCount)
		{
			var project = CreateProject(throughLink: false);
			var directory = project.PhysicalDirectory;
			var appPath = Path.Combine(directory, "App.proj");
			var app = XDocument.Load(appPath);
			File.WriteAllBytes(Path.Combine(project.ImagesDirectory, "logo.gif"), Array.Empty<byte>());

			File.WriteAllText(Path.Combine(directory, "Library.proj"),
				$"""
				<Project>
				  <ItemGroup>
				    <MauiImage Include="images/logo.gif" BaseSize="24,24" Resize="{libraryResize}" />
				  </ItemGroup>
				  <Import Project="Microsoft.Maui.Resizetizer.After.targets" />
				</Project>
				""");
			app.Root.Add(new XElement("ItemGroup",
				new XElement("MauiImage", new XAttribute("Include", "images/logo.gif"), new XAttribute("BaseSize", "24,24")),
				new XElement("ProjectReference", new XAttribute("Include", "Library.proj"))));
			app.Save(appPath);

			Build(project, "ResizetizeCollectItems");

			var inputs = File.ReadLines(Path.Combine(directory, "obj", "mauiimage.inputs"))
				.Where(line => line.Contains("logo.gif;", StringComparison.Ordinal))
				.ToArray();
			Assert.Equal(expectedCount, inputs.Length);
			Assert.Contains(";Resize=False;", inputs[0], StringComparison.Ordinal);
			if (expectedCount == 2)
				Assert.Contains(";Resize=true;", inputs[1], StringComparison.Ordinal);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TransitiveMauiImagePreservesLastWinnerWhenOutputsCollide(bool differentSettings)
		{
			var project = CreateProject(throughLink: false);
			Build(project);
			var expectedImage = File.ReadAllBytes(Path.Combine(project.PhysicalDirectory, GeneratedImage));
			var directory = project.PhysicalDirectory;
			var libraryDirectory = Path.Combine(directory, "Library");
			Directory.CreateDirectory(libraryDirectory);
			File.Copy(Path.Combine(AppContext.BaseDirectory, "images", "camera_color.png"),
				Path.Combine(libraryDirectory, ImageName));

			var library = new XDocument(
				new XElement("Project",
					new XElement("ItemGroup",
						differentSettings
							? new XElement("MauiImage", new XAttribute("Include", "../images/camera.png"),
								new XAttribute("Resize", "true"), new XAttribute("TintColor", "#FF0000"))
							: new XElement("MauiImage", new XAttribute("Include", ImageName)),
						new XElement("MauiImage", new XAttribute("Include", "../images/camera.png"))),
					new XElement("Import", new XAttribute("Project", "../Microsoft.Maui.Resizetizer.After.targets"))));
			library.Save(Path.Combine(libraryDirectory, "Library.proj"));

			var appPath = Path.Combine(directory, "App.proj");
			var app = XDocument.Load(appPath);
			app.Root.Add(new XElement("ItemGroup",
				new XElement("ProjectReference", new XAttribute("Include", "Library/Library.proj"))));
			app.Save(appPath);

			Build(project, properties: new Dictionary<string, string>
			{
				["ResizetizerErrorOnDuplicateOutputFilename"] = "false",
			});

			Assert.Equal(expectedImage, File.ReadAllBytes(Path.Combine(directory, GeneratedImage)));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ImagesSurviveTheFirstBuild(bool throughLink)
		{
			var project = CreateProject(throughLink);
			if (project is null)
				return;

			Build(project);

			AssertGeneratedImageExists(project);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ImagesSurviveASecondBuildWithNoChanges(bool throughLink)
		{
			var project = CreateProject(throughLink);
			if (project is null)
				return;

			Build(project);
			var output = Build(project);

			AssertGeneratedImageExists(project);
			Assert.Contains("Skipping target \"ResizetizeImages\"", output, StringComparison.Ordinal);
		}

		[Fact]
		public void ConsumerSkipsWhenAForcedResizetizeTaskChangesNoOutputs()
		{
			var project = CreateProject(throughLink: false);
			Assert.NotNull(project);

			Build(project, "ProbeResizetizerConsumer");

			var generated = Path.Combine(project.PhysicalDirectory, GeneratedImage);
			var contentStamp = Path.Combine(project.PhysicalDirectory, "obj", "mauiimage.stamp");
			var outputManifest = Path.Combine(project.PhysicalDirectory, "obj", "mauiimage.outputs");
			var inputsManifest = Path.Combine(project.PhysicalDirectory, "obj", "mauiimage.inputs");
			var consumerStamp = Path.Combine(project.PhysicalDirectory, "obj", "resizetizer-consumer.stamp");
			var targets = Path.Combine(project.PhysicalDirectory, "Microsoft.Maui.Resizetizer.After.targets");
			var outputTime = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);

			File.SetLastWriteTimeUtc(Path.Combine(project.ImagesDirectory, ImageName), outputTime.AddDays(-1));
			File.SetLastWriteTimeUtc(inputsManifest, outputTime.AddDays(-1));
			File.SetLastWriteTimeUtc(generated, outputTime);
			File.SetLastWriteTimeUtc(contentStamp, outputTime);
			File.SetLastWriteTimeUtc(outputManifest, outputTime);
			File.SetLastWriteTimeUtc(consumerStamp, outputTime);
			File.SetLastWriteTimeUtc(targets, outputTime.AddSeconds(1));

			var generatedBefore = File.GetLastWriteTimeUtc(generated);
			var contentStampBefore = File.GetLastWriteTimeUtc(contentStamp);
			var consumerStampBefore = File.GetLastWriteTimeUtc(consumerStamp);

			var output = Build(project, "ProbeResizetizerConsumer");

			Assert.DoesNotContain("Skipping target \"ResizetizeImages\"", output, StringComparison.Ordinal);
			Assert.Contains("Skipping target \"ProbeResizetizerConsumer\"", output, StringComparison.Ordinal);
			Assert.Equal(generatedBefore, File.GetLastWriteTimeUtc(generated));
			Assert.Equal(contentStampBefore, File.GetLastWriteTimeUtc(contentStamp));
			Assert.Equal(consumerStampBefore, File.GetLastWriteTimeUtc(consumerStamp));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ImagesAreRegeneratedWhenTheSourceImageChanges(bool throughLink)
		{
			var project = CreateProject(throughLink);
			if (project is null)
				return;

			Build(project);

			var generated = Path.Combine(project.PhysicalDirectory, GeneratedImage);
			var before = File.ReadAllBytes(generated);

			var source = Path.Combine(project.ImagesDirectory, ImageName);
			File.Copy(Path.Combine(AppContext.BaseDirectory, "images", "camera_color.png"), source, overwrite: true);
			// File.Copy carries the source timestamp over, but an edit would bump it.
			TouchSourceImage(project);

			var output = Build(project);

			AssertGeneratedImageExists(project);
			Assert.DoesNotContain("Skipping target \"ResizetizeImages\"", output, StringComparison.Ordinal);
			Assert.False(before.SequenceEqual(File.ReadAllBytes(generated)), "Expected the generated image to be rewritten.");
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void DeletedImagesAreRestored(bool throughLink)
		{
			var project = CreateProject(throughLink);
			if (project is null)
				return;

			Build(project);

			File.Delete(Path.Combine(project.PhysicalDirectory, GeneratedImage));

			Build(project);

			AssertGeneratedImageExists(project);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void StaleImagesAreStillDeleted(bool throughLink)
		{
			var project = CreateProject(throughLink);
			if (project is null)
				return;

			Build(project);

			var orphan = Path.Combine(project.PhysicalDirectory, "obj", "resizetizer", "r", "drawable", "orphan.png");
			File.WriteAllText(orphan, "left over from an image that is no longer in the project");

			// Touch the source image so the target is not skipped as up to date.
			TouchSourceImage(project);

			Build(project);

			AssertGeneratedImageExists(project);
			Assert.False(File.Exists(orphan), $"Expected the stale file to be deleted: {orphan}");
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void CleanRemovesImagesAndTheNextBuildRegeneratesThem(bool throughLink)
		{
			var project = CreateProject(throughLink);
			if (project is null)
				return;

			Build(project);

			Build(project, "_CleanResizetizer");
			Assert.False(
				File.Exists(Path.Combine(project.PhysicalDirectory, GeneratedImage)),
				"Expected the clean target to remove the generated image.");

			Build(project);

			AssertGeneratedImageExists(project);
		}

		/// <summary>
		/// The project directory itself is ordinary, but the intermediate output directory that receives
		/// the generated images is reached through a link. This is what a redirected <c>obj</c> looks like.
		/// </summary>
		[Fact]
		public void ImagesSurviveWhenOnlyTheIntermediateOutputIsLinked()
		{
			var project = CreateProject(throughLink: false, linkedIntermediateOutput: true);
			if (project is null)
				return;

			Build(project);
			AssertGeneratedImageExists(project);

			Build(project);
			AssertGeneratedImageExists(project);

			// The images really do land on the far side of the link.
			var real = Path.Combine(project.PhysicalDirectory, "obj-real", "resizetizer", "r", "drawable", ImageName);
			Assert.True(File.Exists(real), $"Expected the generated image behind the link: {real}");
		}

		/// <summary>
		/// The source images are reached through a link while the project and its output are ordinary.
		/// </summary>
		[Fact]
		public void ImagesSurviveWhenOnlyTheInputImagesAreLinked()
		{
			var project = CreateProject(throughLink: false, linkedImages: true);
			if (project is null)
				return;

			Build(project);
			AssertGeneratedImageExists(project);

			Build(project);
			AssertGeneratedImageExists(project);
		}

		/// <summary>
		/// A link that has gone dangling between enumeration and cleanup must not be followed either. The
		/// wildcard still names what it found, and by the time <c>&lt;Delete&gt;</c> runs the link may point
		/// at something real again, so a path through it can never be treated as living inside the folder.
		/// </summary>
		[Fact]
		public void CleanupNeverReachesThroughADanglingDirectoryLink()
		{
			var project = CreateProject(throughLink: false);
			if (project is null)
				return;

			Build(project);
			AssertGeneratedImageExists(project);

			var outside = Path.Combine(project.PhysicalDirectory, "outside");
			Directory.CreateDirectory(outside);
			var precious = Path.Combine(outside, "precious.png");
			File.WriteAllText(precious, "not a build output");

			// Points at a directory that does not exist yet, so the link is dangling right now.
			var future = Path.Combine(project.PhysicalDirectory, "outside-later");
			var alias = Path.Combine(project.PhysicalDirectory, "obj", "resizetizer", "r", "alias");
			if (!SymbolicLink.TryCreateDirectoryLink(alias, future, out var error))
			{
				Output.WriteLine($"Skipping: symbolic links are not available on this machine: {error}");
				return;
			}

			TouchSourceImage(project);

			Build(project);

			AssertGeneratedImageExists(project);
			Assert.True(File.Exists(precious), $"Cleanup deleted a file outside the intermediate folder: {precious}");

			// The link itself is still inside the folder, so removing it is fine; what must not happen is
			// anything being deleted through it.
			Assert.False(Directory.Exists(future), "The dangling link's target should never have been created.");
		}

		/// <summary>
		/// The recursive wildcard that finds stale files walks through a directory link, so it can name a
		/// file that is not really inside the intermediate folder. Deleting that would destroy the real
		/// file rather than the link, so the cleanup has to leave it alone.
		/// </summary>
		[Fact]
		public void CleanupNeverReachesThroughADirectoryLinkOutOfTheIntermediateFolder()
		{
			var project = CreateProject(throughLink: false);
			if (project is null)
				return;

			Build(project);
			AssertGeneratedImageExists(project);

			var outside = Path.Combine(project.PhysicalDirectory, "outside");
			Directory.CreateDirectory(outside);
			var precious = Path.Combine(outside, "precious.png");
			File.WriteAllText(precious, "not a build output");

			var alias = Path.Combine(project.PhysicalDirectory, "obj", "resizetizer", "r", "alias");
			if (!SymbolicLink.TryCreateDirectoryLink(alias, outside, out var error))
			{
				Output.WriteLine($"Skipping: symbolic links are not available on this machine: {error}");
				return;
			}

			// Touch the source image so the target is not skipped as up to date.
			TouchSourceImage(project);

			Build(project);

			AssertGeneratedImageExists(project);
			Assert.True(File.Exists(precious), $"Cleanup deleted a file outside the intermediate folder: {precious}");
		}

		/// <summary>
		/// Cleanup has opened the physical parent and stale leaf when this hook renames the parent and puts
		/// an outside-pointing alias at its old pathname. Deletion must stay bound to the opened parent.
		/// </summary>
		[Fact]
		public void CleanupUsesTheRetainedParentWhenThePhysicalParentIsReplaced()
		{
			var project = CreateProject(throughLink: false);
			if (project is null)
				return;

			Build(project);

			var root = Path.Combine(project.PhysicalDirectory, "obj", "resizetizer", "r");
			var inside = Path.Combine(root, "inside");
			var movedInside = Path.Combine(root, "inside-old");
			var outside = Path.Combine(project.PhysicalDirectory, "outside");
			Directory.CreateDirectory(inside);
			Directory.CreateDirectory(outside);

			var stale = Path.Combine(inside, "orphan.png");
			var precious = Path.Combine(outside, "orphan.png");
			File.WriteAllText(stale, "left over");
			File.WriteAllText(precious, "not a build output");

			if (!CanCreateDirectoryAlias(project.PhysicalDirectory, out var useJunction))
				return;

			TouchSourceImage(project);
			var marker = Path.Combine(project.PhysicalDirectory, "replace-parent.marker");

			Build(project, properties: new Dictionary<string, string>
			{
				["_TestMutationPath"] = inside,
				["_TestMovedPath"] = movedInside,
				["_TestAliasTargetPath"] = outside,
				["_TestMutationMarker"] = marker,
				["_TestUseJunction"] = useJunction ? "true" : "false",
				["_TestExpectMutationBlocked"] = OperatingSystem.IsWindows() ? "true" : "false",
			});

			Assert.True(File.Exists(marker), "The parent-replacement hook did not run.");
			Assert.True(File.Exists(precious), $"Cleanup followed the replacement alias outside the intermediate folder: {precious}");
			if (OperatingSystem.IsWindows())
			{
				Assert.False(Directory.Exists(movedInside), "The retained parent handle should block moving the physical parent.");
				Assert.False(File.Exists(stale), "Expected the stale file to be deleted after the blocked mutation.");
			}
			else
			{
				Assert.False(File.Exists(Path.Combine(movedInside, "orphan.png")), "Expected cleanup to move the stale file out of the retained physical parent.");
				Assert.Equal("not a build output", File.ReadAllText(Path.Combine(inside, "orphan.png")));
			}
		}

		/// <summary>
		/// The stale leaf disappears and a different file is recreated at the same name after validation.
		/// Cleanup may remove only the identity it opened, never the replacement.
		/// </summary>
		[Fact]
		public void CleanupNeverDeletesARecreatedLeaf()
		{
			var project = CreateProject(throughLink: false);
			if (project is null)
				return;

			Build(project);

			var stale = Path.Combine(project.PhysicalDirectory, "obj", "resizetizer", "r", "drawable", "orphan.png");
			var moved = Path.Combine(Path.GetDirectoryName(stale), "orphan-old.png");
			File.WriteAllText(stale, "left over");

			TouchSourceImage(project);
			var marker = Path.Combine(project.PhysicalDirectory, "recreate-leaf.marker");

			Build(project, properties: new Dictionary<string, string>
			{
				["_TestMutationPath"] = stale,
				["_TestMovedPath"] = moved,
				["_TestRecreatedFileContents"] = "replacement",
				["_TestMutationMarker"] = marker,
				["_TestExpectMutationBlocked"] = OperatingSystem.IsWindows() ? "true" : "false",
			});

			Assert.True(File.Exists(marker), "The leaf-recreation hook did not run.");
			if (OperatingSystem.IsWindows())
				Assert.False(File.Exists(stale), "The retained leaf handle should block recreation, then delete the original.");
			else
				Assert.Equal("replacement", File.ReadAllText(stale));
		}

		/// <summary>
		/// Cleanup has opened the physical root and stale leaf when this hook renames the root and puts an
		/// outside-pointing alias at its old pathname. Deletion must stay bound to the opened root.
		/// </summary>
		[Fact]
		public void CleanupUsesTheRetainedRootWhenThePhysicalRootIsReplaced()
		{
			var project = CreateProject(throughLink: false);
			if (project is null)
				return;

			Build(project);

			var root = Path.Combine(project.PhysicalDirectory, "obj", "resizetizer", "r");
			var movedRoot = root + "-old";
			var stale = Path.Combine(root, "drawable", "orphan.png");
			File.WriteAllText(stale, "left over");

			var outsideRoot = Path.Combine(project.PhysicalDirectory, "outside-root");
			Directory.CreateDirectory(Path.Combine(outsideRoot, "drawable"));
			var precious = Path.Combine(outsideRoot, "drawable", "orphan.png");
			File.WriteAllText(precious, "not a build output");

			if (!CanCreateDirectoryAlias(project.PhysicalDirectory, out var useJunction))
				return;

			TouchSourceImage(project);
			var marker = Path.Combine(project.PhysicalDirectory, "replace-root.marker");

			Build(project, properties: new Dictionary<string, string>
			{
				["_TestMutationPath"] = root,
				["_TestMovedPath"] = movedRoot,
				["_TestAliasTargetPath"] = outsideRoot,
				["_TestMutationMarker"] = marker,
				["_TestUseJunction"] = useJunction ? "true" : "false",
				["_TestExpectMutationBlocked"] = OperatingSystem.IsWindows() ? "true" : "false",
			});

			Assert.True(File.Exists(marker), "The root-replacement hook did not run.");
			Assert.True(File.Exists(precious), $"Cleanup followed the replacement root alias: {precious}");
			if (OperatingSystem.IsWindows())
			{
				Assert.False(Directory.Exists(movedRoot), "The retained root handle should block moving the physical root.");
				Assert.False(File.Exists(stale), "Expected the stale file to be deleted after the blocked mutation.");
			}
			else
			{
				Assert.False(File.Exists(Path.Combine(movedRoot, "drawable", "orphan.png")), "Expected cleanup to move the stale file out of the retained physical root.");
				Assert.Equal("not a build output", File.ReadAllText(Path.Combine(root, "drawable", "orphan.png")));
			}
		}

		/// <summary>
		/// After the original stale leaf has been identity-verified in quarantine, a racer replaces its
		/// quarantine name with an unrelated file. Cleanup must perform no later name-based deletion.
		/// </summary>
		[Fact]
		public void CleanupNeverDeletesAReplacementAtTheVerifiedQuarantineName()
		{
			if (OperatingSystem.IsWindows())
				return;

			var project = CreateProject(throughLink: false);
			if (project is null)
				return;

			Build(project);

			var stale = Path.Combine(project.PhysicalDirectory, "obj", "resizetizer", "r", "drawable", "orphan.png");
			File.WriteAllText(stale, "left over");
			var replacement = Path.Combine(project.PhysicalDirectory, "outside-replacement.png");
			File.WriteAllText(replacement, "not a build output");
			var quarantinedOriginal = Path.Combine(project.PhysicalDirectory, "quarantined-original.png");
			var marker = Path.Combine(project.PhysicalDirectory, "replace-quarantine.marker");

			TouchSourceImage(project);
			Build(project, properties: new Dictionary<string, string>
			{
				["_TestMutateAfterIdentityValidation"] = "true",
				["_TestQuarantineReplacementPath"] = replacement,
				["_TestQuarantinedOriginalPath"] = quarantinedOriginal,
				["_TestMutationMarker"] = marker,
			});

			var quarantine = Path.Combine(project.PhysicalDirectory, "obj", "resizetizer", ".maui-resizetizer-stale");
			var replacementInQuarantine = Assert.Single(Directory.GetFiles(quarantine, ".maui-resizetizer-delete-*"));
			Assert.True(File.Exists(marker), "The post-verification quarantine mutation hook did not run.");
			Assert.False(File.Exists(stale), "The stale output should no longer be visible in the generated resource tree.");
			Assert.Equal("not a build output", File.ReadAllText(replacementInQuarantine));
			Assert.Equal("left over", File.ReadAllText(quarantinedOriginal));
		}

		[Fact]
		public void CleanRemovesTheUnixStaleOutputQuarantine()
		{
			if (OperatingSystem.IsWindows())
				return;

			var project = CreateProject(throughLink: false);
			if (project is null)
				return;

			Build(project);
			var stale = Path.Combine(project.PhysicalDirectory, "obj", "resizetizer", "r", "drawable", "orphan.png");
			File.WriteAllText(stale, "left over");
			TouchSourceImage(project);
			Build(project);

			var quarantine = Path.Combine(project.PhysicalDirectory, "obj", "resizetizer", ".maui-resizetizer-stale");
			Assert.NotEmpty(Directory.GetFiles(quarantine, ".maui-resizetizer-delete-*"));

			Build(project, "_CleanResizetizer");

			Assert.False(Directory.Exists(quarantine), "The Resizetizer clean target should remove quarantined stale outputs.");
		}

		/// <summary>
		/// Canonicalizing the parent must not canonicalize the leaf. Delete should remove a stale leaf link
		/// inside the intermediate folder and leave the file it points at untouched.
		/// </summary>
		[Fact]
		public void CleanupDeletesALeafLinkWithoutDeletingItsTarget()
		{
			var project = CreateProject(throughLink: false);
			if (project is null)
				return;

			Build(project);

			var outside = Path.Combine(project.PhysicalDirectory, "outside");
			Directory.CreateDirectory(outside);
			var precious = Path.Combine(outside, "precious.png");
			File.WriteAllText(precious, "not a build output");

			var alias = Path.Combine(project.PhysicalDirectory, "obj", "resizetizer", "r", "drawable", "orphan.png");
			if (!SymbolicLink.TryCreateFileLink(alias, precious, out var error))
			{
				Output.WriteLine($"Skipping: symbolic links are not available on this machine: {error}");
				return;
			}

			TouchSourceImage(project);
			Build(project);

			Assert.False(File.Exists(alias), $"Expected the stale leaf link to be deleted: {alias}");
			Assert.True(File.Exists(precious), $"Cleanup deleted the leaf link's target: {precious}");
		}

		void AssertGeneratedImageExists(TestProject project)
		{
			var image = Path.Combine(project.PhysicalDirectory, GeneratedImage);
			Assert.True(File.Exists(image), $"Expected the generated image to survive the build: {image}");
		}

		/// <summary>
		/// Marks the source image as edited so that the next build cannot treat the target as up to date.
		/// </summary>
		/// <remarks>
		/// The new timestamp has to be definitively newer than everything the previous build wrote, not
		/// merely "now". Only about a hundred milliseconds pass between the build writing its stamp file
		/// and this call, so a file system that stores timestamps to the nearest second or two (ext3,
		/// HFS+, FAT, some container overlays) rounds both into the same value. MSBuild treats an input
		/// that is not strictly newer than its outputs as up to date and skips the target, which would
		/// make these tests fail for a reason that has nothing to do with what they cover.
		/// </remarks>
		static void TouchSourceImage(TestProject project)
		{
			var newest = DateTime.UtcNow;

			var intermediate = Path.Combine(project.PhysicalDirectory, "obj");
			if (Directory.Exists(intermediate))
			{
				foreach (var written in Directory.EnumerateFiles(intermediate, "*", SearchOption.AllDirectories))
				{
					var time = File.GetLastWriteTimeUtc(written);
					if (time > newest)
						newest = time;
				}
			}

			// Five seconds clears the two second granularity of the coarsest file systems.
			File.SetLastWriteTimeUtc(Path.Combine(project.ImagesDirectory, ImageName), newest.AddSeconds(5));
		}


		TestProject CreateProject(bool throughLink, bool linkedIntermediateOutput = false, bool linkedImages = false)
		{
			var physical = Path.Combine(DestinationDirectory, "project");
			Directory.CreateDirectory(physical);

			var imagesDirectory = Path.Combine(physical, "images");

			if (linkedImages)
			{
				// The project refers to images\, but that is a link to where the files really live.
				var realImages = Path.Combine(physical, "images-real");
				Directory.CreateDirectory(realImages);

				if (!SymbolicLink.TryCreateDirectoryLink(imagesDirectory, realImages, out var imagesError))
				{
					Output.WriteLine($"Skipping: symbolic links are not available on this machine: {imagesError}");
					return null;
				}

				imagesDirectory = realImages;
			}
			else
			{
				Directory.CreateDirectory(imagesDirectory);
			}

			File.Copy(
				Path.Combine(AppContext.BaseDirectory, "images", ImageName),
				Path.Combine(imagesDirectory, ImageName));

			if (linkedIntermediateOutput)
			{
				// The project writes to obj\, but that is a link to where the outputs really land.
				var realIntermediate = Path.Combine(physical, "obj-real");
				Directory.CreateDirectory(realIntermediate);

				if (!TryCreateDirectoryAlias(Path.Combine(physical, "obj"), realIntermediate, out _))
					return null;
			}

			var sourceTargets = Path.Combine(AppContext.BaseDirectory, "Microsoft.Maui.Resizetizer.After.targets");
			Assert.True(File.Exists(sourceTargets), $"Expected the target file to be copied to the test output: {sourceTargets}");
			var targetsPath = Path.Combine(physical, "Microsoft.Maui.Resizetizer.After.targets");
			CreateInstrumentedTargets(sourceTargets, targetsPath);
			var targets = System.Security.SecurityElement.Escape(targetsPath);
			var mutationTaskAssembly = System.Security.SecurityElement.Escape(typeof(InterposedDeleteStaleOutputFilesTask).Assembly.Location);

			File.WriteAllText(Path.Combine(physical, "App.proj"),
				$"""
				<Project>
				  <UsingTask
				      TaskName="Microsoft.Maui.Resizetizer.Tests.InterposedDeleteStaleOutputFilesTask"
				      AssemblyFile="{mutationTaskAssembly}" />
				  <PropertyGroup>
				    <ResizetizerPlatformType>android</ResizetizerPlatformType>
				    <IntermediateOutputPath>obj\</IntermediateOutputPath>
				  </PropertyGroup>
				  <ItemGroup>
				    <MauiImage Include="images\{ImageName}" />
				  </ItemGroup>
				  <Import Project="{targets}" />
				  <Target Name="ProbeResizetizerConsumer"
				      DependsOnTargets="ResizetizeImages"
				      Inputs="$(_ResizetizerStampFile)"
				      Outputs="$(IntermediateOutputPath)resizetizer-consumer.stamp">
				    <Touch Files="$(IntermediateOutputPath)resizetizer-consumer.stamp" AlwaysCreate="true" />
				  </Target>
				</Project>
				""");

			var entry = physical;

			if (throughLink)
			{
				entry = Path.Combine(DestinationDirectory, "link");

				if (!SymbolicLink.TryCreateDirectoryLink(entry, physical, out var error))
				{
					Output.WriteLine($"Skipping: symbolic links are not available on this machine: {error}");
					return null;
				}
			}

			return new TestProject(physical, entry, imagesDirectory);
		}

		static void CreateInstrumentedTargets(string source, string destination)
		{
			var document = XDocument.Load(source);
			var ns = document.Root.Name.Namespace;
			Assert.Single(document.Descendants(ns + "_ResizetizerTaskAssemblyName")).Value =
				Path.Combine(Path.GetDirectoryName(source), "Microsoft.Maui.Resizetizer.dll");
			var target = Assert.Single(
				document.Root.Elements(ns + "Target"),
				element => string.Equals((string)element.Attribute("Name"), "ResizetizeImages", StringComparison.Ordinal));
			var cleanup = Assert.Single(target.Elements(ns + "DeleteStaleOutputFilesTask"));
			cleanup.Name = ns + "InterposedDeleteStaleOutputFilesTask";
			cleanup.Add(
				new XAttribute("MutationPath", "$(_TestMutationPath)"),
				new XAttribute("MovedPath", "$(_TestMovedPath)"),
				new XAttribute("AliasTargetPath", "$(_TestAliasTargetPath)"),
				new XAttribute("RecreatedFileContents", "$(_TestRecreatedFileContents)"),
				new XAttribute("UseJunction", "$(_TestUseJunction)"),
				new XAttribute("MutateAfterIdentityValidation", "$(_TestMutateAfterIdentityValidation)"),
				new XAttribute("ExpectMutationBlocked", "$(_TestExpectMutationBlocked)"),
				new XAttribute("QuarantineReplacementPath", "$(_TestQuarantineReplacementPath)"),
				new XAttribute("QuarantinedOriginalPath", "$(_TestQuarantinedOriginalPath)"),
				new XAttribute("MarkerFile", "$(_TestMutationMarker)"));

			document.Save(destination);
		}

		bool CanCreateDirectoryAlias(string directory, out bool useJunction)
		{
			var target = Path.Combine(directory, "alias-probe-target");
			var alias = Path.Combine(directory, "alias-probe");
			Directory.CreateDirectory(target);

			if (!TryCreateDirectoryAlias(alias, target, out useJunction))
				return false;

			Directory.Delete(alias);
			return true;
		}

		bool TryCreateDirectoryAlias(string alias, string target, out bool useJunction)
		{
			useJunction = OperatingSystem.IsWindows();

			string error;
			bool created;
			if (OperatingSystem.IsWindows())
				created = Junction.TryCreate(alias, target, out error);
			else
				created = SymbolicLink.TryCreateDirectoryLink(alias, target, out error);

			if (!created)
				Output.WriteLine($"Skipping: directory aliases are not available on this machine: {error}");

			return created;
		}

		string Build(TestProject project, string target = "ResizetizeImages", IReadOnlyDictionary<string, string> properties = null)
		{
			const int timeoutMilliseconds = 300_000;

			var startInfo = new ProcessStartInfo
			{
				FileName = GetDotNetHost(),
				WorkingDirectory = project.EntryDirectory,
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			};
			startInfo.ArgumentList.Add("msbuild");
			startInfo.ArgumentList.Add(Path.Combine(project.EntryDirectory, "App.proj"));
			startInfo.ArgumentList.Add($"-t:{target}");
			startInfo.ArgumentList.Add("-nologo");
			startInfo.ArgumentList.Add("-v:normal");
			// Node reuse would keep MSBuild processes alive between the builds of a single test.
			startInfo.ArgumentList.Add("-nodeReuse:false");

			foreach (var property in properties ?? new Dictionary<string, string>())
				startInfo.ArgumentList.Add($"-p:{property.Key}={property.Value}");

			using var process = Process.Start(startInfo);
			Assert.NotNull(process);

			var outputTask = process.StandardOutput.ReadToEndAsync();
			var errorTask = process.StandardError.ReadToEndAsync();

			if (!process.WaitForExit(timeoutMilliseconds))
			{
				process.Kill(entireProcessTree: true);
				process.WaitForExit();
				Assert.Fail($"MSBuild timed out after {timeoutMilliseconds}ms.\n{outputTask.GetAwaiter().GetResult()}{errorTask.GetAwaiter().GetResult()}");
			}

			var output = outputTask.GetAwaiter().GetResult();
			var error = errorTask.GetAwaiter().GetResult();

			Output.WriteLine(output);
			Output.WriteLine(error);

			Assert.Equal(0, process.ExitCode);

			return output + error;
		}

		static string GetDotNetHost()
		{
			var dotnetHost = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");

			return !string.IsNullOrWhiteSpace(dotnetHost) && File.Exists(dotnetHost)
				? dotnetHost
				: "dotnet";
		}

		sealed record TestProject(string PhysicalDirectory, string EntryDirectory, string ImagesDirectory);
	}
}
