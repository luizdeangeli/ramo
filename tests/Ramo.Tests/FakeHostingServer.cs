using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace Ramo.Tests
{
    /// <summary>
    ///     Servidor HTTP em loopback que faz o papel da API de um serviço de hospedagem e guarda os pedidos recebidos.
    /// </summary>
    public sealed class FakeHostingServer : IDisposable
    {
        public sealed record Request(string Path, string Query, string Authorization, string PrivateToken, string UserAgent, string Body);

        public string URL { get; }
        public ConcurrentQueue<Request> Requests { get; } = new();

        public FakeHostingServer(Action<Request, HttpListenerResponse> onRequest)
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            URL = $"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}";
            probe.Stop();

            _listener.Prefixes.Add($"{URL}/");
            _listener.Start();
            Task.Run(() => Run(onRequest));
        }

        public static void Reply(HttpListenerResponse response, string body, int status = 200)
        {
            var data = Encoding.UTF8.GetBytes(body);
            response.StatusCode = status;
            response.ContentType = "application/json";
            response.OutputStream.Write(data);
        }

        public bool SawSecret(string secret)
        {
            return Requests.Any(x => $"{x.Path}{x.Query}{x.Authorization}{x.PrivateToken}".Contains(secret));
        }

        public void Dispose()
        {
            _listener.Close();
        }

        private void Run(Action<Request, HttpListenerResponse> onRequest)
        {
            try
            {
                while (true)
                {
                    var context = _listener.GetContext();
                    var headers = context.Request.Headers;
                    var request = new Request(context.Request.Url.AbsolutePath, context.Request.Url.Query, headers["Authorization"], headers["PRIVATE-TOKEN"], headers["User-Agent"], new StreamReader(context.Request.InputStream, Encoding.UTF8).ReadToEnd());
                    Requests.Enqueue(request);
                    onRequest(request, context.Response);
                    context.Response.Close();
                }
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                // Encerrado.
            }
        }

        private readonly HttpListener _listener = new();
    }
}
