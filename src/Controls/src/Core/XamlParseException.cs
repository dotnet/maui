#nullable disable
using System;
using System.Xml;

namespace Microsoft.Maui.Controls.Xaml
{
	/// <summary>Exception that is raised when the XAML parser encounters a XAML error.</summary>
	[Serializable]
	public class XamlParseException : Exception
	{
		readonly string _unformattedMessage;

		/// <summary>For internal use by the XAML engine.</summary>
		public XamlParseException()
		{
		}

		/// <summary>For internal use by the XAML engine.</summary>
		/// <param name="message">The exception message.</param>
		public XamlParseException(string message)
		   : base(message)
		{
		}

		/// <summary>For internal use by the XAML engine.</summary>
		/// <param name="message">The exception message.</param>
		/// <param name="innerException">The inner exception.</param>
		public XamlParseException(string message, Exception innerException)
		   : base(message, innerException)
		{
		}

		/// <summary>For internal use by the XAML engine.</summary>
		/// <param name="info">Serialization info.</param>
		/// <param name="context">Streaming context.</param>
#if !NETSTANDARD
		[ObsoleteAttribute("This API supports obsolete formatter-based serialization. It should not be called or extended by application code. See https://github.com/dotnet/maui/issues/41007", true, DiagnosticId = "SYSLIB0051", UrlFormat = "https://aka.ms/dotnet-warnings/{0}")]
#endif
		protected XamlParseException(global::System.Runtime.Serialization.SerializationInfo info, global::System.Runtime.Serialization.StreamingContext context)
			: base(info, context)
		{
		}

		internal XamlParseException(string message, IServiceProvider serviceProvider, Exception innerException = null)
#if __SOURCEGEN__
			: this(message, GetXmlLineInfo(serviceProvider), innerException)
#else
			: this(message, GetLineInfo(serviceProvider), innerException)
#endif
		{
		}

		/// <summary>For internal use by the XAML engine.</summary>
		/// <param name="message">The exception message.</param>
		/// <param name="xmlInfo">Line information for the error location.</param>
		/// <param name="innerException">The inner exception.</param>
		public XamlParseException(string message, IXmlLineInfo xmlInfo, Exception innerException = null)
			: base(FormatMessage(message, xmlInfo), innerException)
		{
			_unformattedMessage = message;
			XmlInfo = xmlInfo;
#if !__SOURCEGEN__
			XamlInfo = XamlLineInfo.FromXmlLineInfo(xmlInfo);
#endif
		}

		/// <summary>Gets line information about the condition that caused the exception.</summary>
		public IXmlLineInfo XmlInfo { get; private set; }

#if !__SOURCEGEN__
		/// <summary>For internal use by the XAML engine.</summary>
		/// <param name="message">The exception message.</param>
		/// <param name="xamlInfo">Line information for the error location.</param>
		/// <param name="innerException">The inner exception.</param>
		public XamlParseException(string message, XamlLineInfo xamlInfo, Exception innerException = null)
			: base(FormatMessage(message, xamlInfo), innerException)
		{
			_unformattedMessage = message;
			XamlInfo = xamlInfo;
			XmlInfo = xamlInfo.ToXmlLineInfo();
		}

		/// <summary>Gets line information about the condition that caused the exception.</summary>
		public XamlLineInfo XamlInfo { get; private set; }
#endif

		internal string UnformattedMessage => _unformattedMessage ?? Message;

		static string FormatMessage(string message, IXmlLineInfo xmlinfo)
		{
			if (xmlinfo == null || !xmlinfo.HasLineInfo())
				return message;
			return string.Format("Position {0}:{1}. {2}", xmlinfo.LineNumber, xmlinfo.LinePosition, message);
		}

#if !__SOURCEGEN__
		static string FormatMessage(string message, XamlLineInfo xamlInfo)
		{
			if (!xamlInfo.HasLineInfo())
				return message;
			return string.Format("Position {0}:{1}. {2}", xamlInfo.LineNumber, xamlInfo.LinePosition, message);
		}

		static XamlLineInfo GetLineInfo(IServiceProvider serviceProvider)
			=> XamlLineInfo.FromServiceProvider(serviceProvider);
#else
		static IXmlLineInfo GetXmlLineInfo(IServiceProvider serviceProvider)
			=> (serviceProvider.GetService(typeof(IXmlLineInfoProvider)) is IXmlLineInfoProvider lineInfoProvider) ? lineInfoProvider.XmlLineInfo : new XmlLineInfo();
#endif
	}
}
