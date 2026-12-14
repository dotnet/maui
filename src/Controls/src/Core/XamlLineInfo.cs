#nullable disable
using System;
using System.Xml;

namespace Microsoft.Maui.Controls.Xaml
{
	/// <summary>Provides line and position information for XAML parsing.</summary>
	public readonly struct XamlLineInfo : IEquatable<XamlLineInfo>
	{
		readonly bool _hasLineInfo;

		/// <summary>Creates a new <see cref="XamlLineInfo"/> with the specified line and position.</summary>
		/// <param name="linenumber">The line number.</param>
		/// <param name="lineposition">The position within the line.</param>
		public XamlLineInfo(int linenumber, int lineposition)
			: this(linenumber, lineposition, true)
		{
		}

		internal XamlLineInfo(int linenumber, int lineposition, bool hasLineInfo)
		{
			LineNumber = linenumber;
			LinePosition = lineposition;
			_hasLineInfo = hasLineInfo;
		}

		/// <summary>Returns whether line information is available.</summary>
		public bool HasLineInfo()
		{
			return _hasLineInfo;
		}

		/// <summary>Gets the line number.</summary>
		public int LineNumber { get; }

		/// <summary>Gets the position within the line.</summary>
		public int LinePosition { get; }

		/// <inheritdoc />
		public bool Equals(XamlLineInfo other)
		{
			return _hasLineInfo == other._hasLineInfo
				&& LineNumber == other.LineNumber
				&& LinePosition == other.LinePosition;
		}

		/// <inheritdoc />
		public override bool Equals(object obj)
		{
			return obj is XamlLineInfo other && Equals(other);
		}

		/// <inheritdoc />
		public override int GetHashCode()
		{
			unchecked
			{
				var hashCode = _hasLineInfo.GetHashCode();
				hashCode = (hashCode * 397) ^ LineNumber;
				hashCode = (hashCode * 397) ^ LinePosition;
				return hashCode;
			}
		}

		/// <summary>Compares two line information values for equality.</summary>
		public static bool operator ==(XamlLineInfo left, XamlLineInfo right) => left.Equals(right);

		/// <summary>Compares two line information values for inequality.</summary>
		public static bool operator !=(XamlLineInfo left, XamlLineInfo right) => !left.Equals(right);

		internal static XamlLineInfo FromXmlLineInfo(IXmlLineInfo xmlLineInfo)
		{
			return xmlLineInfo == null
				? default
				: new XamlLineInfo(xmlLineInfo.LineNumber, xmlLineInfo.LinePosition, xmlLineInfo.HasLineInfo());
		}

		internal static XamlLineInfo FromServiceProvider(IServiceProvider serviceProvider)
		{
			if (serviceProvider?.GetService(typeof(XamlLineInfo)) is XamlLineInfo xamlLineInfo)
				return xamlLineInfo;
			if (serviceProvider?.GetService(typeof(IXmlLineInfoProvider)) is IXmlLineInfoProvider xmlLineInfoProvider)
				return FromXmlLineInfo(xmlLineInfoProvider.XmlLineInfo);
			return default;
		}

		internal IXmlLineInfo ToXmlLineInfo()
		{
			return new XmlLineInfo(LineNumber, LinePosition, _hasLineInfo);
		}
	}
}
