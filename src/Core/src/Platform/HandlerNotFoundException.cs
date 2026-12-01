using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Text;

namespace Microsoft.Maui.Platform
{
	class HandlerNotFoundException : System.Exception
	{
		public HandlerNotFoundException()
		{
		}

		public HandlerNotFoundException(IElement element) :
			this($"Handler not found for view {element}.")
		{

		}

		public HandlerNotFoundException(string message) : base(message)
		{
		}

		public HandlerNotFoundException(string message, Exception innerException) : base(message, innerException)
		{
		}

		[ObsoleteAttribute("This API supports obsolete formatter-based serialization. It should not be called or extended by application code. See https://github.com/dotnet/maui/issues/41007", true, DiagnosticId = "SYSLIB0051", UrlFormat = "https://aka.ms/dotnet-warnings/{0}")]
		protected HandlerNotFoundException(SerializationInfo info, StreamingContext context) : base(info, context)
		{
		}
	}
}
