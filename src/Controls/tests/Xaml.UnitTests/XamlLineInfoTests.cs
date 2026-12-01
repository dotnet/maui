using System.Xml;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public class XamlLineInfoTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void XamlServiceSupportsLegacyProviderAndExceptions(bool hasLineInfo)
	{
		var lineInfo = new XamlLineInfo(12, 7, hasLineInfo);
		var serviceProvider = new Internals.XamlServiceProvider();
		serviceProvider.Add(typeof(XamlLineInfo), lineInfo);

		var legacyProvider = Assert.IsAssignableFrom<IXmlLineInfoProvider>(serviceProvider.GetService(typeof(IXmlLineInfoProvider)));
		Assert.Equal(hasLineInfo, legacyProvider.XmlLineInfo.HasLineInfo());
		Assert.Equal(lineInfo.LineNumber, legacyProvider.XmlLineInfo.LineNumber);
		Assert.Equal(lineInfo.LinePosition, legacyProvider.XmlLineInfo.LinePosition);

		var directServiceProvider = new LineInfoServiceProvider(typeof(XamlLineInfo), lineInfo);
		var exception = new XamlParseException("Failure", directServiceProvider);
		AssertLineInfo(exception, hasLineInfo, lineInfo.LineNumber, lineInfo.LinePosition);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void LegacyServiceSupportsXamlServiceAndExceptions(bool hasLineInfo)
	{
		IXmlLineInfo lineInfo = hasLineInfo
			? new XmlLineInfo(12, 7)
			: new XmlLineInfoWithoutLocation(12, 7);
		var serviceProvider = new Internals.XamlServiceProvider();
		serviceProvider.Add(typeof(IXmlLineInfoProvider), new Internals.XmlLineInfoProvider(lineInfo));

		var xamlLineInfo = Assert.IsType<XamlLineInfo>(serviceProvider.GetService(typeof(XamlLineInfo)));
		Assert.Equal(hasLineInfo, xamlLineInfo.HasLineInfo());
		Assert.Equal(lineInfo.LineNumber, xamlLineInfo.LineNumber);
		Assert.Equal(lineInfo.LinePosition, xamlLineInfo.LinePosition);

		var directServiceProvider = new LineInfoServiceProvider(typeof(IXmlLineInfoProvider), new Internals.XmlLineInfoProvider(lineInfo));
		var exception = new XamlParseException("Failure", directServiceProvider);
		AssertLineInfo(exception, hasLineInfo, lineInfo.LineNumber, lineInfo.LinePosition);
	}

	static void AssertLineInfo(XamlParseException exception, bool hasLineInfo, int lineNumber, int linePosition)
	{
		Assert.Equal(hasLineInfo, exception.XamlInfo.HasLineInfo());
		Assert.Equal(lineNumber, exception.XamlInfo.LineNumber);
		Assert.Equal(linePosition, exception.XamlInfo.LinePosition);
		Assert.Equal(hasLineInfo, exception.XmlInfo.HasLineInfo());
		Assert.Equal(lineNumber, exception.XmlInfo.LineNumber);
		Assert.Equal(linePosition, exception.XmlInfo.LinePosition);

		if (hasLineInfo)
			Assert.Equal($"Position {lineNumber}:{linePosition}. Failure", exception.Message);
		else
			Assert.Equal("Failure", exception.Message);
	}

	sealed class XmlLineInfoWithoutLocation(int lineNumber, int linePosition) : IXmlLineInfo
	{
		public bool HasLineInfo() => false;
		public int LineNumber { get; } = lineNumber;
		public int LinePosition { get; } = linePosition;
	}

	sealed class LineInfoServiceProvider(System.Type serviceType, object service) : System.IServiceProvider
	{
		public object GetService(System.Type requestedServiceType)
		{
			return requestedServiceType == serviceType ? service : null;
		}
	}
}
