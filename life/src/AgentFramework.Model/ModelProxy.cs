using System;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;

namespace AgentFramework.Model
{
    /// <summary>
    /// The proxy model requests go through, found the way other programs on this computer find it: HTTPS_PROXY (HTTP_PROXY for
    /// plain http, ALL_PROXY for either) in the environment, minus NO_PROXY; else on Windows the user's own proxy (Internet
    /// Options, where proxy tools put theirs). Mono, which Unity runs, uses neither by itself, so a service that refuses some
    /// regions saw the computer's own address and answered 403. Looked up again every few seconds: a proxy turned on or off takes
    /// the next request. Loopback addresses (a model served on this computer) always go direct.
    /// </summary>
    public sealed class ModelProxy : IWebProxy
    {
        public static readonly ModelProxy Shared = new ModelProxy();

        const double LookAgainSeconds = 5;
        readonly object _lock = new object();
        readonly Stopwatch _since = new Stopwatch();
        Found _found;
        string _told = "";

        sealed class Found
        {
            public Uri Https, Http;
            public string[] Bypass = new string[0];
            public bool BypassLocal;
            public string From = "";
        }

        public ICredentials Credentials { get; set; }

        public Uri GetProxy(Uri destination) => ProxyFor(destination) ?? destination;

        public bool IsBypassed(Uri host) => ProxyFor(host) == null;

        /// <summary>The proxy a request to that address goes through; null: it goes direct.</summary>
        public Uri ProxyFor(Uri destination)
        {
            if (destination == null || destination.IsLoopback)
                return null;
            var found = Current();
            var proxy = destination.Scheme == Uri.UriSchemeHttps ? found.Https : found.Http;
            if (proxy == null || Bypassed(found, destination.Host))
                return null;
            return proxy;
        }

        /// <summary>How a request to that address goes, in words for a log or an error: "through http://127.0.0.1:7890/ (system)" or "direct".</summary>
        public string Describe(Uri destination)
        {
            var proxy = ProxyFor(destination);
            return proxy == null ? "direct" : $"through {proxy} ({Current().From})";
        }

        Found Current()
        {
            Found found;
            string said = null;
            lock (_lock)
            {
                if (_found == null || _since.Elapsed.TotalSeconds >= LookAgainSeconds)
                {
                    _found = Look();
                    _since.Restart();
                    string now = _found.Https == null && _found.Http == null ? "no proxy: model requests go direct"
                        : $"model requests go through {_found.Https ?? _found.Http} ({_found.From})";
                    if (now != _told)
                        said = _told = now;
                }
                found = _found;
            }
            if (said != null)
                ModelLog.Info(said);
            return found;
        }

        static Found Look()
        {
            string Env(params string[] names)
            {
                foreach (string name in names)
                {
                    string value = Environment.GetEnvironmentVariable(name);
                    if (!string.IsNullOrWhiteSpace(value))
                        return value.Trim();
                }
                return null;
            }

            var found = new Found();
            string https = Env("HTTPS_PROXY", "https_proxy", "ALL_PROXY", "all_proxy");
            string http = Env("HTTP_PROXY", "http_proxy", "ALL_PROXY", "all_proxy");
            if (https != null || http != null)
            {
                found.Https = ProxyUri(https);
                found.Http = ProxyUri(http);
                found.Bypass = (Env("NO_PROXY", "no_proxy") ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                found.From = "environment";
                if (found.Https != null || found.Http != null)
                    return found;
            }
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                WindowsProxy(found);
            return found;
        }

        // An address as written in a setting: "host:port", "http://host:port". Only http proxies: the client speaks no SOCKS.
        static Uri ProxyUri(string written)
        {
            if (string.IsNullOrWhiteSpace(written))
                return null;
            written = written.Trim();
            if (written.IndexOf("://", StringComparison.Ordinal) < 0)
                written = "http://" + written;
            return Uri.TryCreate(written, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                ? uri : null;
        }

        static bool Bypassed(Found found, string host)
        {
            if (found.BypassLocal && host.IndexOf('.') < 0)
                return true;
            foreach (string written in found.Bypass)
            {
                string entry = written.Trim().ToLowerInvariant();
                if (entry.Length == 0)
                    continue;
                if (entry == "*")
                    return true;
                if (Matches(host.ToLowerInvariant(), entry.TrimStart('.'), entry.StartsWith(".", StringComparison.Ordinal)))
                    return true;
            }
            return false;
        }

        // "*.example.com", "10.*", "example.com" (and its subdomains, as NO_PROXY means it).
        static bool Matches(string host, string pattern, bool subdomainsOnly)
        {
            if (pattern.IndexOf('*') < 0)
                return (!subdomainsOnly && host == pattern) || host.EndsWith("." + pattern, StringComparison.Ordinal);
            string[] parts = pattern.Split('*');
            int at = 0;
            for (int i = 0; i < parts.Length; ++i)
            {
                if (parts[i].Length == 0)
                    continue;
                int found = i == 0 ? (host.StartsWith(parts[i], StringComparison.Ordinal) ? 0 : -1) : host.IndexOf(parts[i], at, StringComparison.Ordinal);
                if (found < 0)
                    return false;
                at = found + parts[i].Length;
            }
            return parts[parts.Length - 1].Length == 0 || host.EndsWith(parts[parts.Length - 1], StringComparison.Ordinal);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct IeProxyConfig
        {
            public int AutoDetect;
            public IntPtr AutoConfigUrl, Proxy, ProxyBypass;
        }

        [DllImport("winhttp.dll", SetLastError = true)]
        static extern bool WinHttpGetIEProxyConfigForCurrentUser(ref IeProxyConfig config);

        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalFree(IntPtr memory);

        static string Take(IntPtr text)
        {
            if (text == IntPtr.Zero)
                return null;
            string value = Marshal.PtrToStringUni(text);
            GlobalFree(text);
            return value;
        }

        // The user's proxy as Internet Options keeps it: "host:port", or "http=host:port;https=host:port;..." per scheme, and the
        // addresses that go direct ("localhost;127.*;<local>"). A proxy script (PAC) is not read.
        static void WindowsProxy(Found found)
        {
            var config = new IeProxyConfig();
            try
            {
                if (!WinHttpGetIEProxyConfigForCurrentUser(ref config))
                    return;
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                return;
            }
            Take(config.AutoConfigUrl);
            string proxy = Take(config.Proxy), bypass = Take(config.ProxyBypass);
            if (string.IsNullOrWhiteSpace(proxy))
                return;
            string For(string scheme)
            {
                foreach (string entry in proxy.Split(';'))
                {
                    int equals = entry.IndexOf('=');
                    if (equals < 0)
                        return entry;
                    if (string.Equals(entry.Substring(0, equals).Trim(), scheme, StringComparison.OrdinalIgnoreCase))
                        return entry.Substring(equals + 1);
                }
                return null;
            }
            found.Https = ProxyUri(For("https") ?? For("http"));
            found.Http = ProxyUri(For("http"));
            var entries = (bypass ?? "").Split(new[] { ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            found.BypassLocal = Array.Exists(entries, e => e.Trim().Equals("<local>", StringComparison.OrdinalIgnoreCase));
            found.Bypass = Array.FindAll(entries, e => !e.Trim().Equals("<local>", StringComparison.OrdinalIgnoreCase));
            found.From = "system";
        }
    }
}
