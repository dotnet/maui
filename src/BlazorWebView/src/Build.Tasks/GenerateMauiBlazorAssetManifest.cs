using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Microsoft.AspNetCore.Components.WebView.Maui.Build.Tasks;

public sealed class GenerateMauiBlazorAssetManifest : Task
{
	const string ManifestWarningCode = "BLAZORHYBRID0001";

	static readonly string[] s_resourceProperties =
	[
		"label", "integrity",
		"preloadrel", "preloadas", "preloadpriority", "preloadcrossorigin", "preloadorder", "preloadgroup",
	];

	[Required]
	public ITaskItem[] Endpoints { get; set; } = [];

	[Required]
	public string OutputFile { get; set; } = "";

	public override bool Execute()
	{
		var byUrl = new SortedDictionary<string, Asset>(StringComparer.Ordinal);
		var sawFingerprintEndpoint = false;
		foreach (var endpoint in Endpoints)
		{
			var validSelectors = TryReadArray(endpoint, "Selectors", out var selectors);
			var validProperties = TryReadArray(endpoint, "EndpointProperties", out var endpointProperties);
			// A content-negotiated representation (gzip/brotli) is not a distinct asset.
			if (!validSelectors || !validProperties || selectors is { HasElements: true })
			{
				continue;
			}

			var properties = new Dictionary<string, string>(StringComparer.Ordinal);
			if (endpointProperties is not null)
			{
				foreach (var property in endpointProperties.Elements())
				{
					if (ReadString(property.Element("Name")) is string name &&
						ReadString(property.Element("Value")) is string value &&
						!properties.ContainsKey(name))
					{
						properties.Add(name, value);
					}
				}
			}

			sawFingerprintEndpoint |= properties.TryGetValue("fingerprint", out var fingerprint) &&
				!string.IsNullOrEmpty(fingerprint);

			var route = endpoint.ItemSpec;
			if (string.IsNullOrEmpty(route) || byUrl.ContainsKey(route))
			{
				continue;
			}

			var resourceProperties = new List<EndpointProperty>();
			foreach (var name in s_resourceProperties)
			{
				if (properties.TryGetValue(name, out var value) && !string.IsNullOrEmpty(value))
				{
					resourceProperties.Add(new EndpointProperty(name, value));
				}
			}

			if (resourceProperties.Count != 0)
			{
				// Keep the first qualifying endpoint for each route.
				byUrl.Add(route, new Asset(route, resourceProperties));
			}
		}

		if (sawFingerprintEndpoint && byUrl.Count == 0)
		{
			Log.LogWarning(null, ManifestWarningCode, null, OutputFile, 0, 0, 0, 0,
				"Fingerprinted static web asset endpoints were found but no entries could be extracted for the Blazor asset manifest. Asset fingerprinting (@Assets) will be disabled at runtime. This usually means the SDK changed the shape of the EndpointProperties metadata.");
		}

		using var output = new MemoryStream();
		new DataContractJsonSerializer(typeof(Manifest)).WriteObject(output, new Manifest(new List<Asset>(byUrl.Values)));
		var content = Encoding.UTF8.GetString(output.GetBuffer(), 0, (int)output.Length);

		var outputDirectory = Path.GetDirectoryName(OutputFile);
		if (!string.IsNullOrEmpty(outputDirectory))
		{
			Directory.CreateDirectory(outputDirectory);
		}

		if (!File.Exists(OutputFile) || File.ReadAllText(OutputFile) != content)
		{
			File.WriteAllText(OutputFile, content);
		}

		return true;
	}

	// Use the framework's JSON reader to support both MSBuild hosts without deploying another JSON library.
	bool TryReadArray(ITaskItem endpoint, string metadataName, out XElement? array)
	{
		array = null;
		var json = endpoint.GetMetadata(metadataName);
		if (string.IsNullOrEmpty(json))
		{
			return true;
		}

		try
		{
			var quotas = new XmlDictionaryReaderQuotas { MaxStringContentLength = int.MaxValue };
			using var reader = JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(json), quotas);
			var root = XElement.Load(reader);
			if ((string?)root.Attribute("type") == "array")
			{
				array = root;
				return true;
			}
		}
		catch (XmlException)
		{
		}

		Log.LogWarning(null, ManifestWarningCode, null, OutputFile, 0, 0, 0, 0,
			"Static web asset endpoint '{0}' has invalid '{1}' metadata. Expected a JSON array; the endpoint was omitted from the Blazor asset manifest.",
			endpoint.ItemSpec, metadataName);
		return false;
	}

	static string? ReadString(XElement? element) =>
		element is not null && (string?)element.Attribute("type") == "string" ? element.Value : null;

	[DataContract]
	sealed class Manifest(List<Asset> assets)
	{
		[DataMember]
		public List<Asset> Assets { get; set; } = assets;
	}

	[DataContract]
	sealed class Asset(string url, List<EndpointProperty> properties)
	{
		[DataMember(Order = 0)]
		public string Url { get; set; } = url;

		[DataMember(Order = 1)]
		public List<EndpointProperty> Properties { get; set; } = properties;
	}

	[DataContract]
	sealed class EndpointProperty(string name, string value)
	{
		[DataMember(Order = 0)]
		public string Name { get; set; } = name;

		[DataMember(Order = 1)]
		public string Value { get; set; } = value;
	}
}
