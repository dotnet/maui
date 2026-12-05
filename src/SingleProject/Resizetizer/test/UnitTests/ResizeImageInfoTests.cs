using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using SkiaSharp;
using Xunit;

namespace Microsoft.Maui.Resizetizer.Tests
{
	public class ResizeImageInfoTests
	{
		public class Parse
		{
			[Fact]
			public void SupportsDarkSplashMetadata()
			{
				var image = new TaskItem("images/camera.png", new Dictionary<string, string>
				{
					["DarkFile"] = "images/camera_color.png",
					["DarkColor"] = "#000000",
					["DarkTintColor"] = "#ffffff",
				});

				var info = ResizeImageInfo.Parse(image, TaskEnvironment.Fallback);

				Assert.Equal(SKColors.Black, info.DarkColor);
				Assert.Equal(SKColors.White, info.DarkTintColor);
				Assert.EndsWith("camera_color.png", info.DarkFilename, StringComparison.Ordinal);
				Assert.False(info.DarkIsVector);
			}

			[Fact]
			public void DarkTintColorFallsBackToTintColorOnlyWhenDarkFileIsNotSpecified()
			{
				var image = new TaskItem("images/camera.png", new Dictionary<string, string>
				{
					["TintColor"] = "#ff0000",
				});

				var info = ResizeImageInfo.Parse(image, TaskEnvironment.Fallback);
				var darkInfo = info.CreateDarkVariant();

				Assert.Equal(SKColors.Red, darkInfo.TintColor);
				Assert.Equal(info.Filename, darkInfo.Filename);
			}

			[Fact]
			public void DarkTintColorDoesNotFallbackToTintColorWhenDarkFileIsSpecified()
			{
				var image = new TaskItem("images/camera.png", new Dictionary<string, string>
				{
					["TintColor"] = "#ff0000",
					["DarkFile"] = "images/camera_color.png",
				});

				var info = ResizeImageInfo.Parse(image, TaskEnvironment.Fallback);
				var darkInfo = info.CreateDarkVariant();

				Assert.Null(darkInfo.TintColor);
				Assert.EndsWith("camera_color.png", darkInfo.Filename, StringComparison.Ordinal);
			}

			[Theory]
			[InlineData("ForegroundFile")]
			[InlineData("DarkFile")]
			[InlineData("MonochromeFile")]
			public void ResolvesRelativeFileMetadataAgainstProjectDirectory(string metadataName)
			{
				var projectDirectory = Path.Combine(Path.GetTempPath(), "ResizeImageInfoTests", Guid.NewGuid().ToString("N"));
				var relativePath = Path.Combine("images", $"{Guid.NewGuid():N}.png");
				var expected = Path.Combine(projectDirectory, relativePath);
				try
				{
					Directory.CreateDirectory(Path.GetDirectoryName(expected));
					File.Copy(Path.GetFullPath("images/camera.png"), expected);
					Assert.False(File.Exists(Path.GetFullPath(relativePath)));

					var image = new TaskItem(Path.Combine(projectDirectory, "images", "background.png"), new Dictionary<string, string>
					{
						[metadataName] = relativePath,
					});
					File.Copy(Path.GetFullPath("images/camera.png"), image.ItemSpec);

					var info = ResizeImageInfo.Parse(image, CreateEnvironment(projectDirectory));

					Assert.Equal(expected, GetMetadataFilename(info, metadataName));
				}
				finally
				{
					if (Directory.Exists(projectDirectory))
						Directory.Delete(projectDirectory, recursive: true);
				}
			}

			[Theory]
			[InlineData("ForegroundFile")]
			[InlineData("DarkFile")]
			[InlineData("MonochromeFile")]
			public void DoesNotResolveFileMetadataAgainstProcessDirectory(string metadataName)
			{
				var projectDirectory = Path.Combine(Path.GetTempPath(), "ResizeImageInfoTests", Guid.NewGuid().ToString("N"));
				var relativePath = $"{Guid.NewGuid():N}.png";
				var processDirectoryFile = Path.GetFullPath(relativePath);
				try
				{
					Directory.CreateDirectory(projectDirectory);
					File.Copy(Path.GetFullPath("images/camera.png"), processDirectoryFile);

					var image = new TaskItem(Path.Combine(projectDirectory, "background.png"), new Dictionary<string, string>
					{
						[metadataName] = relativePath,
					});
					File.Copy(Path.GetFullPath("images/camera.png"), image.ItemSpec);

					var ex = Assert.Throws<FileNotFoundException>(() => ResizeImageInfo.Parse(image, CreateEnvironment(projectDirectory)));
					Assert.Equal(Path.Combine(projectDirectory, relativePath), ex.FileName);
				}
				finally
				{
					File.Delete(processDirectoryFile);
					if (Directory.Exists(projectDirectory))
						Directory.Delete(projectDirectory, recursive: true);
				}
			}

			static TaskEnvironment CreateEnvironment(string projectDirectory) =>
				TaskEnvironment.CreateWithProjectDirectoryAndEnvironment(projectDirectory, new Dictionary<string, string>());

			static string GetMetadataFilename(ResizeImageInfo info, string metadataName) =>
				metadataName switch
				{
					"ForegroundFile" => info.ForegroundFilename,
					"DarkFile" => info.DarkFilename,
					"MonochromeFile" => info.MonochromeFilename,
					_ => throw new ArgumentOutOfRangeException(nameof(metadataName)),
				};
		}

		public class IsVector
		{
			[Theory]
			[InlineData("image.svg", true)]
			[InlineData("IMAGE.svg", true)]
			[InlineData("image.SVG", true)]
			[InlineData("IMAGE.SVG", true)]
			[InlineData("image.jpeg", false)]
			[InlineData("IMAGE.jpeg", false)]
			[InlineData("image.JPEG", false)]
			[InlineData("IMAGE.JPEG", false)]
			[InlineData("image.png", false)]
			[InlineData("IMAGE.png", false)]
			[InlineData("image.PNG", false)]
			[InlineData("IMAGE.PNG", false)]
			public void ReturnsCorrectFolder(string filename, bool isVector)
			{
				var info = new ResizeImageInfo
				{
					Filename = filename
				};

				Assert.Equal(isVector, info.IsVector);
			}

			[Theory]
			[InlineData("image")]
			[InlineData("IMAGE")]
			public void SupportsNoExtension(string filename)
			{
				var info = new ResizeImageInfo
				{
					Filename = filename
				};

				Assert.False(info.IsVector);
			}

			[Theory]
			[InlineData("")]
			[InlineData(null)]
			public void DoesNotCrashOnNullOrEmpty(string filename)
			{
				var info = new ResizeImageInfo
				{
					Filename = filename
				};

				Assert.False(info.IsVector);
			}
		}

		public class ResizeQualityTests
		{
			[Fact]
			public void DefaultQualityIsAuto()
			{
				var info = new ResizeImageInfo();
				Assert.Equal(ResizeQuality.Auto, info.Quality);
			}

			[Fact]
			public void DefaultQualityConstantIsAuto()
			{
				Assert.Equal(ResizeQuality.Auto, ResizeImageInfo.DefaultResizeQuality);
			}

			[Theory]
			[InlineData("Auto")]
			[InlineData("Best")]
			[InlineData("Fastest")]
			public void QualityCanBeSet(string qualityName)
			{
				var quality = Enum.Parse<ResizeQuality>(qualityName);
				var info = new ResizeImageInfo
				{
					Quality = quality
				};

				Assert.Equal(quality, info.Quality);
			}

			[Theory]
			[InlineData("Auto")]
			[InlineData("Best")]
			[InlineData("Fastest")]
			public void QualityParsedFromTaskItem(string metadataValue)
			{
				var expected = Enum.Parse<ResizeQuality>(metadataValue);
				var path = Path.GetFullPath("images/camera.png");
				var item = new TaskItem(path, new Dictionary<string, string>
				{
					["ResizeQuality"] = metadataValue
				});

				var info = ResizeImageInfo.Parse(item, TaskEnvironment.Fallback);
				Assert.Equal(expected, info.Quality);
			}

			[Fact]
			public void QualityDefaultsToAutoWhenNotSpecified()
			{
				var path = Path.GetFullPath("images/camera.png");
				var item = new TaskItem(path);

				var info = ResizeImageInfo.Parse(item, TaskEnvironment.Fallback);
				Assert.Equal(ResizeQuality.Auto, info.Quality);
			}

			[Fact]
			public void QualityDefaultsToAutoForInvalidValue()
			{
				var path = Path.GetFullPath("images/camera.png");
				var item = new TaskItem(path, new Dictionary<string, string>
				{
					["ResizeQuality"] = "InvalidValue"
				});

				var info = ResizeImageInfo.Parse(item, TaskEnvironment.Fallback);
				Assert.Equal(ResizeQuality.Auto, info.Quality);
			}

			[Fact]
			public void QualityDefaultsToAutoForUndefinedNumericValue()
			{
				var path = Path.GetFullPath("images/camera.png");
				var item = new TaskItem(path, new Dictionary<string, string>
				{
					["ResizeQuality"] = "3"
				});

				var info = ResizeImageInfo.Parse(item, TaskEnvironment.Fallback);
				Assert.Equal(ResizeQuality.Auto, info.Quality);
			}

			[Theory]
			[InlineData("auto")]
			[InlineData("FASTEST")]
			[InlineData("best")]
			public void QualityParsingIsCaseInsensitive(string metadataValue)
			{
				var expected = Enum.Parse<ResizeQuality>(metadataValue, ignoreCase: true);
				var path = Path.GetFullPath("images/camera.png");
				var item = new TaskItem(path, new Dictionary<string, string>
				{
					["ResizeQuality"] = metadataValue
				});

				var info = ResizeImageInfo.Parse(item, TaskEnvironment.Fallback);
				Assert.Equal(expected, info.Quality);
			}
		}
	}
}
