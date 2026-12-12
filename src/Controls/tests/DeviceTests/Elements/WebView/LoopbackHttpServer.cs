#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.Maui.DeviceTests
{
	/// <summary>
	/// A minimal HTTP/1.1 server on 127.0.0.1 that records every request it receives, so a test can assert which
	/// headers the web view actually sent to each origin. Each instance listens on its own port: two instances are
	/// two origins. Every connection is answered once and closed.
	/// </summary>
	sealed class LoopbackHttpServer : IDisposable
	{
		const int MaxHeaderBytes = 64 * 1024;

		readonly TcpListener _listener;
		readonly CancellationTokenSource _cts = new();
		readonly List<RecordedRequest> _requests = new();
		readonly Func<RecordedRequest, CancellationToken, Task<LoopbackHttpResponse>> _respond;

		public LoopbackHttpServer(Func<RecordedRequest, LoopbackHttpResponse> respond)
			: this((request, _) => Task.FromResult(respond(request)))
		{
		}

		public LoopbackHttpServer(Func<RecordedRequest, CancellationToken, Task<LoopbackHttpResponse>> respond)
		{
			_respond = respond;
			_listener = new TcpListener(IPAddress.Loopback, 0);
			_listener.Start();
			Origin = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
			_ = AcceptLoopAsync();
		}

		/// <summary><c>http://127.0.0.1:port</c>, without a trailing slash.</summary>
		public string Origin { get; }

		/// <summary>The requests received so far for <paramref name="path"/>, in order.</summary>
		public IReadOnlyList<RecordedRequest> RequestsFor(string path)
		{
			lock (_requests)
				return _requests.Where(r => r.Path == path).ToList();
		}

		/// <summary>All the requests received so far, in order.</summary>
		public IReadOnlyList<RecordedRequest> Requests
		{
			get
			{
				lock (_requests)
					return _requests.ToList();
			}
		}

		public void Dispose()
		{
			_cts.Cancel();
			_listener.Stop();
		}

		async Task AcceptLoopAsync()
		{
			while (!_cts.IsCancellationRequested)
			{
				TcpClient client;
				try
				{
					client = await _listener.AcceptTcpClientAsync(_cts.Token);
				}
				catch
				{
					return;
				}

				_ = Task.Run(() => HandleAsync(client));
			}
		}

		async Task HandleAsync(TcpClient client)
		{
			using (client)
			{
				try
				{
					var stream = client.GetStream();
					var head = await ReadHeadAsync(stream, _cts.Token);
					if (head is null)
						return;

					var request = Parse(head);
					if (request is null)
						return;

					lock (_requests)
						_requests.Add(request);

					var response = await _respond(request, _cts.Token);
					await WriteAsync(stream, response, _cts.Token);
				}
				catch
				{
					// A connection the web view opened speculatively and closed, or the server was disposed.
				}
			}
		}

		static async Task<string?> ReadHeadAsync(NetworkStream stream, CancellationToken token)
		{
			var buffer = new byte[4096];
			var received = new List<byte>();
			while (received.Count < MaxHeaderBytes)
			{
				var read = await stream.ReadAsync(buffer, 0, buffer.Length, token);
				if (read == 0)
					return null;

				received.AddRange(buffer.Take(read));
				var text = Encoding.Latin1.GetString(received.ToArray());
				var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
				if (end >= 0)
					return text.Substring(0, end);
			}

			return null;
		}

		static RecordedRequest? Parse(string head)
		{
			var lines = head.Split("\r\n");
			var requestLine = lines[0].Split(' ');
			if (requestLine.Length < 2)
				return null;

			var target = requestLine[1];
			var query = target.IndexOf('?', StringComparison.Ordinal);
			var path = query >= 0 ? target.Substring(0, query) : target;

			var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var line in lines.Skip(1))
			{
				var colon = line.IndexOf(':', StringComparison.Ordinal);
				if (colon > 0)
					headers[line.Substring(0, colon).Trim()] = line.Substring(colon + 1).Trim();
			}

			return new RecordedRequest(requestLine[0], path, headers);
		}

		static async Task WriteAsync(NetworkStream stream, LoopbackHttpResponse response, CancellationToken token)
		{
			var body = Encoding.UTF8.GetBytes(response.Body ?? string.Empty);
			var head = new StringBuilder()
				.Append("HTTP/1.1 ").Append(response.StatusCode).Append(' ').Append(ReasonPhrase(response.StatusCode)).Append("\r\n")
				.Append("Content-Type: text/html; charset=utf-8\r\n")
				.Append("Content-Length: ").Append(body.Length).Append("\r\n")
				// Every reload must reach the server, so that the test sees its headers.
				.Append("Cache-Control: no-store\r\n")
				.Append("Connection: close\r\n");
			if (response.Location is not null)
				head.Append("Location: ").Append(response.Location).Append("\r\n");
			if (response.SetCookie is not null)
				head.Append("Set-Cookie: ").Append(response.SetCookie).Append("\r\n");
			head.Append("\r\n");

			var headBytes = Encoding.ASCII.GetBytes(head.ToString());
			await stream.WriteAsync(headBytes, 0, headBytes.Length, token);
			await stream.WriteAsync(body, 0, body.Length, token);
			await stream.FlushAsync(token);
		}

		static string ReasonPhrase(int statusCode) => statusCode switch
		{
			200 => "OK",
			302 => "Found",
			401 => "Unauthorized",
			404 => "Not Found",
			_ => "Status",
		};
	}

	sealed record RecordedRequest(string Method, string Path, IReadOnlyDictionary<string, string> Headers)
	{
		public string? GetHeader(string name) => Headers.TryGetValue(name, out var value) ? value : null;
	}

	sealed record LoopbackHttpResponse(int StatusCode, string? Body = null, string? Location = null, string? SetCookie = null)
	{
		public static LoopbackHttpResponse Html(string text) => new(200, $"<html><body>{text}</body></html>");

		public static LoopbackHttpResponse Redirect(string location) => new(302, Location: location);

		public static LoopbackHttpResponse Unauthorized() => new(401, "<html><body>unauthorized</body></html>");

		public static LoopbackHttpResponse NotFound() => new(404, "<html><body>not found</body></html>");
	}
}
