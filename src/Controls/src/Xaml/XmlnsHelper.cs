#nullable disable
using System;

namespace Microsoft.Maui.Controls.Xaml
{
	static class XmlnsHelper
	{
		/// <summary>
		/// Returns the XML namespace an <c>XmlnsPrefixAttribute</c> maps its prefix to. A bare CLR namespace
		/// (e.g. <c>MyApp.Controls</c>) that isn't an XML namespace defined by an <c>XmlnsDefinitionAttribute</c>
		/// is mapped to <c>clr-namespace:MyApp.Controls;assembly=&lt;declaring assembly&gt;</c>.
		/// </summary>
		public static string NormalizePrefixXmlNamespace(string xmlNamespace, string declaringAssemblyName, Func<string, bool> isDefinedXmlNamespace)
		{
			if (string.IsNullOrWhiteSpace(xmlNamespace)
				|| xmlNamespace.IndexOf(":", StringComparison.Ordinal) >= 0
				|| isDefinedXmlNamespace(xmlNamespace))
				return xmlNamespace;

			var clrNamespace = xmlNamespace.Trim();
			return string.IsNullOrEmpty(declaringAssemblyName)
				? $"clr-namespace:{clrNamespace}"
				: $"clr-namespace:{clrNamespace};assembly={declaringAssemblyName}";
		}

		public static string ParseNamespaceFromXmlns(string xmlns)
		{
			string typeName;
			string ns;
			string asm;
			string targetPlatform;

			ParseXmlns(xmlns, out typeName, out ns, out asm, out targetPlatform);

			return ns;
		}

		public static void ParseXmlns(string xmlns, out string typeName, out string ns, out string asm, out string targetPlatform)
		{
			xmlns = xmlns.Trim();

			if (xmlns.StartsWith("using:", StringComparison.Ordinal))
			{
				ParseUsing(xmlns, out typeName, out ns, out asm, out targetPlatform);
				return;
			}
			ParseClrNamespace(xmlns, out typeName, out ns, out asm, out targetPlatform);
		}

		static void ParseClrNamespace(string xmlns, out string typeName, out string ns, out string asm, out string targetPlatform)
		{
			typeName = ns = asm = targetPlatform = null;

			foreach (var decl in xmlns.Split(';'))
			{
				if (decl.StartsWith("clr-namespace:", StringComparison.Ordinal))
				{
					ns = decl.Substring(14, decl.Length - 14);
					continue;
				}
				if (decl.StartsWith("assembly=", StringComparison.Ordinal))
				{
					asm = decl.Substring(9, decl.Length - 9);
					continue;
				}
				if (decl.StartsWith("targetPlatform=", StringComparison.Ordinal))
				{
					targetPlatform = decl.Substring(15, decl.Length - 15);
					continue;
				}
				var nsind = decl.LastIndexOf(".", StringComparison.Ordinal);
				if (nsind > 0)
				{
					ns = decl.Substring(0, nsind);
					typeName = decl.Substring(nsind + 1, decl.Length - nsind - 1);
				}
				else
					typeName = decl;
			}
		}

		static void ParseUsing(string xmlns, out string typeName, out string ns, out string asm, out string targetPlatform)
		{
			typeName = ns = asm = targetPlatform = null;

			foreach (var decl in xmlns.Split(';'))
			{
				if (decl.StartsWith("using:", StringComparison.Ordinal))
				{
					ns = decl.Substring(6, decl.Length - 6);
					continue;
				}
			}
		}
	}
}