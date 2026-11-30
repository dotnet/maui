namespace Microsoft.Maui.Benchmarks;

using System;
using System.Globalization;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Maps;
using Microsoft.Maui.Storage;

/// <summary>
/// WebUtils and FileSystemUtils are benchmarked through the copies linked into Controls.Core,
/// which exposes its internals to this assembly.
/// </summary>
[MemoryDiagnoser]
public class EssentialsMapsBenchmarker
{
	static readonly LocationTypeConverter s_locationConverter = new();
	static readonly MapSpanTypeConverter s_mapSpanConverter = new();
	static readonly Uri s_callbackUri = new("myapp://callback?code=abc%20123&state=xyz+state+value&scope=openid+profile#access_token=tok%2Ben&expires_in=3600");

	[Benchmark]
	public object LocationTypeConverterConvertFrom()
		=> s_locationConverter.ConvertFrom(null, CultureInfo.InvariantCulture, " 36.9628066 , -122.0194722 ");

	[Benchmark]
	public object MapSpanTypeConverterConvertFrom()
		=> s_mapSpanConverter.ConvertFrom(null, CultureInfo.InvariantCulture, "36.9628, -122.0195, 0.01, 0.02");

	[Benchmark]
	public object WebUtilsParseQueryString()
		=> WebUtils.ParseQueryString(s_callbackUri);

	[Benchmark]
	public bool FileSystemUtilsIsValidRelativePath()
		=> FileSystemUtils.IsValidRelativePath("wwwroot/css/app/site..min/styles.css");
}
