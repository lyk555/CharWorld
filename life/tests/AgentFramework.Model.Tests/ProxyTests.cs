using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace AgentFramework.Model.Tests
{
    // Model requests go through the proxy the computer names (ModelProxy): a service that refuses some regions answers 403 to a
    // request that went direct.
    [NonParallelizable]
    public class ProxyTests
    {
        static readonly string[] Names = { "HTTPS_PROXY", "https_proxy", "HTTP_PROXY", "http_proxy", "ALL_PROXY", "all_proxy", "NO_PROXY", "no_proxy" };
        readonly Dictionary<string, string> _kept = new Dictionary<string, string>();

        [SetUp]
        public void Keep()
        {
            foreach (string name in Names)
            {
                _kept[name] = Environment.GetEnvironmentVariable(name);
                Environment.SetEnvironmentVariable(name, null);
            }
        }

        [TearDown]
        public void Restore()
        {
            foreach (var pair in _kept)
                Environment.SetEnvironmentVariable(pair.Key, pair.Value);
        }

        [Test]
        public void TheEnvironmentsProxyIsUsed()
        {
            Environment.SetEnvironmentVariable("HTTPS_PROXY", "127.0.0.1:7890");
            Environment.SetEnvironmentVariable("NO_PROXY", "example.com, .internal");
            var proxy = new ModelProxy();
            Assert.That(proxy.ProxyFor(new Uri("https://api.openai.com/v1/responses")), Is.EqualTo(new Uri("http://127.0.0.1:7890/")));
            Assert.That(proxy.GetProxy(new Uri("https://api.anthropic.com/v1/messages")), Is.EqualTo(new Uri("http://127.0.0.1:7890/")));
            Assert.That(proxy.Describe(new Uri("https://api.anthropic.com/")), Does.Contain("127.0.0.1:7890").And.Contain("environment"));
            // NO_PROXY: the host and its subdomains; a leading dot only the subdomains.
            Assert.That(proxy.IsBypassed(new Uri("https://example.com/")), Is.True);
            Assert.That(proxy.IsBypassed(new Uri("https://api.example.com/")), Is.True);
            Assert.That(proxy.IsBypassed(new Uri("https://models.internal/")), Is.True);
            Assert.That(proxy.IsBypassed(new Uri("https://notexample.com/")), Is.False);
            // A model served on this computer goes direct.
            Assert.That(proxy.ProxyFor(new Uri("http://127.0.0.1:11434/v1/chat/completions")), Is.Null);
            Assert.That(proxy.ProxyFor(new Uri("http://localhost:11434/v1/chat/completions")), Is.Null);
            // Only https was named: plain http goes direct.
            Assert.That(proxy.ProxyFor(new Uri("http://api.example.org/")), Is.Null);
        }

        [Test]
        public void AllProxyServesEitherScheme()
        {
            Environment.SetEnvironmentVariable("ALL_PROXY", "http://proxy.lan:3128");
            var proxy = new ModelProxy();
            Assert.That(proxy.ProxyFor(new Uri("https://api.deepseek.com/")), Is.EqualTo(new Uri("http://proxy.lan:3128/")));
            Assert.That(proxy.ProxyFor(new Uri("http://api.deepseek.com/")), Is.EqualTo(new Uri("http://proxy.lan:3128/")));
        }

        [Test]
        public void ASocksProxyIsNotTaken()
        {
            // The client speaks no SOCKS: such a setting is passed over (the system's proxy, if any, is used instead).
            Environment.SetEnvironmentVariable("ALL_PROXY", "socks5://127.0.0.1:7891");
            var proxy = new ModelProxy();
            Assert.That(proxy.Describe(new Uri("https://api.openai.com/")), Does.Not.Contain("7891"));
        }
    }
}
