using System;
using System.Net;
using System.Net.Http;

namespace SourceGit.Models
{
    /// <summary>
    ///     The proxy of the system, except for the addresses of this computer. The ones with HTTP are only accepted because the content
    ///     does not leave the computer, and a proxy would receive it without encryption.
    /// </summary>
    public class LocalBypassProxy : IWebProxy
    {
        public static LocalBypassProxy Instance { get; } = new();

        public ICredentials Credentials
        {
            get => HttpClient.DefaultProxy.Credentials;
            set => HttpClient.DefaultProxy.Credentials = value;
        }

        public Uri GetProxy(Uri destination) => destination.IsLoopback ? null : HttpClient.DefaultProxy.GetProxy(destination);
        public bool IsBypassed(Uri host) => host.IsLoopback || HttpClient.DefaultProxy.IsBypassed(host);
    }
}
