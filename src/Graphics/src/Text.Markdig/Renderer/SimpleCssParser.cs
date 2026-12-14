using System;
using System.Collections.Generic;

namespace Microsoft.Maui.Graphics.Text.Renderer
{
	public static class SimpleCssParser
	{
		public static Dictionary<string, string> Parse(string css)
		{
			if (string.IsNullOrEmpty(css))
				return null;

			var values = new Dictionary<string, string>(StringComparer.Ordinal);

			foreach (var range in css.AsSpan().Split(';'))
			{
				var entry = css.AsSpan(range);
				var index = entry.IndexOf(':');
				if (index > 0)
				{
					var key = entry.Slice(0, index).Trim().ToString();
					var value = entry.Slice(index + 1).Trim().ToString();
					values[key] = value;
				}
			}

			return values;
		}
	}
}
