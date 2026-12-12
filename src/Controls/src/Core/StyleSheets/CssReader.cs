#nullable disable
using System;
using System.IO;
using System.Text;

namespace Microsoft.Maui.Controls.StyleSheets
{
	sealed class CssReader : TextReader
	{
		readonly TextReader _reader;

		public CssReader(TextReader reader)
		{
			if (reader == null)
				throw new ArgumentNullException(nameof(reader));

			_reader = reader;
		}

		bool _hasSlash;

		public override int Peek()
		{
			while (true)
			{
				if (_hasSlash)
					return '/';

				var next = _reader.Peek();
				if (next != '/')
					return next;

				_reader.Read();
				if (_reader.Peek() != '*')
				{
					_hasSlash = true;
					return '/';
				}

				_reader.Read();
				var hasStar = false;
				while ((next = _reader.Read()) > 0)
				{
					if (hasStar && next == '/')
						break;
					hasStar = next == '*';
				}
				if (next <= 0)
					return next;
			}
		}

		public override int Read()
		{
			var next = Peek();
			if (_hasSlash)
				_hasSlash = false;
			else if (next >= 0)
				_reader.Read();
			return next;
		}

		// The opening quote has already been consumed. Read the literal directly, without stripping comments.
		internal string ReadQuotedValue(char quote)
		{
			var result = new StringBuilder();
			int next;
			while ((next = _reader.Read()) > 0)
			{
				if (next == quote)
					return result.ToString();

				if (next == '\\')
				{
					next = _reader.Read();
					if (next <= 0)
						return null;
					if (next != '\\' && next != '"' && next != '\'')
						result.Append('\\');
				}

				result.Append((char)next);
			}
			return null;
		}
	}
}