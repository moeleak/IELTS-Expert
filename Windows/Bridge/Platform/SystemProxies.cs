using System.Net;

namespace IELTSExpert.Core;

/// <summary>Uses the proxies of the system. On Windows this includes a script in the network, and changes apply at once.</summary>
internal sealed class SystemProxies : ProxyResolver
{
    public string? Proxy(string url)
    {
        var address = new Uri(url);
        var proxies = HttpClient.DefaultProxy;
        return proxies.IsBypassed(address) ? null : proxies.GetProxy(address)?.AbsoluteUri;
    }
}
