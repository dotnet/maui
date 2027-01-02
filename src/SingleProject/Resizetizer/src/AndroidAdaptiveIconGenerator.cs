using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Build.Framework;

namespace Microsoft.Maui.Resizetizer
{
	internal class AndroidAdaptiveIconGenerator
	{
		public AndroidAdaptiveIconGenerator(ResizeImageInfo info, string appIconName, string intermediateOutputPath, string inputsFile, ILogger logger)
		{
			Info = info;
			Logger = logger;
			IntermediateOutputPath = intermediateOutputPath;
			AppIconName = appIconName;
			InputsFile = inputsFile;
		}

		public ResizeImageInfo Info { get; }

		public string IntermediateOutputPath { get; }

		public string InputsFile { get; }

		public ILogger Logger { get; private set; }

		public string AppIconName { get; }

		public FileRetryPolicy RetryPolicy { get; set; } = FileRetryPolicy.Default;

		const string AdaptiveIconDrawableXml =
@"<?xml version=""1.0"" encoding=""utf-8""?>
<adaptive-icon xmlns:android=""http://schemas.android.com/apk/res/android"">
	<background android:drawable=""@mipmap/{name}_background""/>
	<foreground android:drawable=""@mipmap/{name}_foreground""/>
	<monochrome android:drawable=""@mipmap/{name}_foreground"" />
</adaptive-icon>";

		const string AdaptiveIconDrawableWithMonochromeXml =
@"<?xml version=""1.0"" encoding=""utf-8""?>
<adaptive-icon xmlns:android=""http://schemas.android.com/apk/res/android"">
	<background android:drawable=""@mipmap/{name}_background""/>
	<foreground android:drawable=""@mipmap/{name}_foreground""/>
	<monochrome android:drawable=""@mipmap/{name}_monochrome"" />
</adaptive-icon>";

		bool HasMonochromeFile => !string.IsNullOrEmpty(Info.MonochromeFilename);

		public IEnumerable<ResizedImageInfo> Generate()
		{
			var sw = new Stopwatch();
			sw.Start();

			var results = new List<ResizedImageInfo>();

			var fullIntermediateOutputPath = new DirectoryInfo(new AbsolutePath(IntermediateOutputPath));

			ProcessBackground(results, fullIntermediateOutputPath);
			ProcessForeground(results, fullIntermediateOutputPath);
			if (HasMonochromeFile)
				ProcessMonochrome(results, fullIntermediateOutputPath);
			ProcessAdaptiveIcon(results, fullIntermediateOutputPath);

			sw.Stop();
			Logger?.Log($"Generating app icon took {sw.ElapsedMilliseconds}ms");

			return results;
		}

		void ProcessBackground(List<ResizedImageInfo> results, DirectoryInfo fullIntermediateOutputPath)
		{
			var backgroundFile = Info.Filename;
			var (backgroundExists, _) = Utils.FileExists(backgroundFile);
			var backgroundDestFilename = AppIconName + "_background.png";

			if (backgroundExists)
				Logger.Log("Converting Background SVG to PNG: " + backgroundFile);
			else
				Logger.Log("Background was not found (will manufacture): " + backgroundFile);

			foreach (var dpi in DpiPath.Android.AppIconParts)
			{
				var dir = Path.Combine(fullIntermediateOutputPath.FullName, dpi.Path);
				var destination = Path.Combine(dir, backgroundDestFilename);
				Directory.CreateDirectory(new AbsolutePath(dir));

				if (Resizer.IsUpToDate(new[] { backgroundFile }, destination, InputsFile, Logger, backgroundFile))
				{
					results.Add(new ResizedImageInfo { Dpi = dpi, Filename = destination, WasUpToDate = true });
					continue;
				}

				Logger.Log($"App Icon Background Part: " + destination);

				if (backgroundExists)
				{
					// resize the background
					var tools = SkiaSharpTools.Create(Info.IsVector, Info.Filename, dpi.Size, Info.Color, null, Info.Quality, Logger);
					tools.RetryPolicy = RetryPolicy;
					tools.Resize(dpi, destination, dpiSizeIsAbsolute: true);
				}
				else
				{
					// manufacture
					var tools = SkiaSharpTools.CreateImaginary(Info.Color, Logger);
					tools.RetryPolicy = RetryPolicy;
					tools.Resize(dpi, destination);
				}

				results.Add(new ResizedImageInfo { Dpi = dpi, Filename = destination });
			}
		}

		void ProcessForeground(List<ResizedImageInfo> results, DirectoryInfo fullIntermediateOutputPath)
		{
			var foregroundFile = Info.ForegroundFilename;
			var (foregroundExists, _) = Utils.FileExists(foregroundFile);
			var foregroundDestFilename = AppIconName + "_foreground.png";

			if (foregroundExists)
				Logger.Log("Converting Foreground SVG to PNG: " + foregroundFile);
			else
				Logger.Log("Foreground was not found (will manufacture): " + foregroundFile);

			foreach (var dpi in DpiPath.Android.AppIconParts)
			{
				var dir = Path.Combine(fullIntermediateOutputPath.FullName, dpi.Path);
				var destination = Path.Combine(dir, foregroundDestFilename);
				Directory.CreateDirectory(new AbsolutePath(dir));

				if (Resizer.IsUpToDate(new[] { foregroundFile }, destination, InputsFile, Logger, foregroundFile))
				{
					results.Add(new ResizedImageInfo { Dpi = dpi, Filename = destination, WasUpToDate = true });
					continue;
				}

				Logger.Log($"App Icon Foreground Part: " + destination);

				if (foregroundExists)
				{
					// resize the foreground
					var tools = SkiaSharpTools.Create(Info.ForegroundIsVector, Info.ForegroundFilename, dpi.Size, null, Info.TintColor, Info.Quality, Logger);
					tools.RetryPolicy = RetryPolicy;
					tools.Resize(dpi, destination, Info.ForegroundScale, dpiSizeIsAbsolute: true);
				}
				else
				{
					// manufacture
					var tools = SkiaSharpTools.CreateImaginary(null, Logger);
					tools.RetryPolicy = RetryPolicy;
					tools.Resize(dpi, destination);
				}

				results.Add(new ResizedImageInfo { Dpi = dpi, Filename = destination });
			}
		}

		void ProcessMonochrome(List<ResizedImageInfo> results, DirectoryInfo fullIntermediateOutputPath)
		{
			var monochromeFile = Info.MonochromeFilename;
			var (monochromeExists, _) = Utils.FileExists(monochromeFile);
			var monochromeDestFilename = AppIconName + "_monochrome.png";

			if (monochromeExists)
				Logger.Log("Converting Monochrome SVG to PNG: " + monochromeFile);
			else
				Logger.Log("Monochrome was not found (will manufacture): " + monochromeFile);

			foreach (var dpi in DpiPath.Android.AppIconParts)
			{
				var dir = Path.Combine(fullIntermediateOutputPath.FullName, dpi.Path);
				var destination = Path.Combine(dir, monochromeDestFilename);
				Directory.CreateDirectory(new AbsolutePath(dir));

				if (Resizer.IsUpToDate(new[] { monochromeFile }, destination, InputsFile, Logger, monochromeFile))
				{
					results.Add(new ResizedImageInfo { Dpi = dpi, Filename = destination, WasUpToDate = true });
					continue;
				}

				Logger.Log($"App Icon Monochrome Part: " + destination);

				if (monochromeExists)
				{
					var tools = SkiaSharpTools.Create(Info.MonochromeIsVector, Info.MonochromeFilename, dpi.Size, null, null, Info.Quality, Logger);
					tools.RetryPolicy = RetryPolicy;
					tools.Resize(dpi, destination, dpiSizeIsAbsolute: true);
				}
				else
				{
					var tools = SkiaSharpTools.CreateImaginary(null, Logger);
					tools.RetryPolicy = RetryPolicy;
					tools.Resize(dpi, destination);
				}

				results.Add(new ResizedImageInfo { Dpi = dpi, Filename = destination });
			}
		}

		void ProcessAdaptiveIcon(List<ResizedImageInfo> results, DirectoryInfo fullIntermediateOutputPath)
		{
			var dir = Path.Combine(fullIntermediateOutputPath.FullName, "mipmap-anydpi-v26");
			var adaptiveIconDestination = Path.Combine(dir, AppIconName + ".xml");
			var adaptiveIconRoundDestination = Path.Combine(dir, AppIconName + "_round.xml");
			Directory.CreateDirectory(new AbsolutePath(dir));

			var adaptiveIconXmlStr = (HasMonochromeFile ? AdaptiveIconDrawableWithMonochromeXml : AdaptiveIconDrawableXml)
				.Replace("{name}", AppIconName);

			// Only write when content changed to avoid unnecessary timestamp updates
			var adaptiveIconChanged = WriteFileIfChanged(adaptiveIconDestination, adaptiveIconXmlStr);
			var adaptiveIconRoundChanged = WriteFileIfChanged(adaptiveIconRoundDestination, adaptiveIconXmlStr);

			results.Add(new ResizedImageInfo { Dpi = new DpiPath("mipmap-anydpi-v26", 1), Filename = adaptiveIconDestination, WasUpToDate = !adaptiveIconChanged });
			results.Add(new ResizedImageInfo { Dpi = new DpiPath("mipmap-anydpi-v26", 1, "_round"), Filename = adaptiveIconRoundDestination, WasUpToDate = !adaptiveIconRoundChanged });
		}

		static bool WriteFileIfChanged(string path, string content)
		{
			AbsolutePath file = new(path);
			if (File.Exists(file))
			{
				var existing = File.ReadAllText(file);
				if (existing == content || XmlContentEquals(existing, content))
					return false;
			}

			File.WriteAllText(file, content);
			return true;
		}

		static bool XmlContentEquals(string left, string right)
		{
			try
			{
				return XNode.DeepEquals(
					XDocument.Parse(left).Root,
					XDocument.Parse(right).Root);
			}
			catch (XmlException)
			{
				return false;
			}
		}
	}
}
