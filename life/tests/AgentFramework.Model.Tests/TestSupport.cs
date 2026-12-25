using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AgentFramework.Model.Tests
{
    static class TestSupport
    {
        public static JObject Parse(string body) => Json.ParseObject(body) ?? new JObject();

        /// <summary>Feeds an event stream one byte at a time, as a slow connection delivers it, then flushes.</summary>
        public static void Feed(string events, SseStream stream)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(events);
            for (int i = 0; i < bytes.Length; ++i)
                stream.ConsumeBytes(bytes, i, 1, false);
            stream.ConsumeBytes(Array.Empty<byte>(), 0, 0, true);
        }

        public static void WaitUntil(Func<bool> condition, string what, int timeoutMs = 10000)
        {
            var watch = Stopwatch.StartNew();
            while (!condition())
            {
                if (watch.ElapsedMilliseconds > timeoutMs)
                    Assert.Fail("Timed out waiting for: " + what);
                Thread.Sleep(5);
            }
        }

        public static ModelResponse Await(Task<ModelResponse> task, int timeoutMs = 20000)
        {
            Assert.That(task.Wait(timeoutMs), Is.True, "The request finishes in time");
            return task.Result;
        }

        /// <summary>A retry policy that retries at once, without jitter, so transport tests stay fast and deterministic.</summary>
        public static RetryPolicy FastRetries(int maxAttempts = 3) => new RetryPolicy
        {
            MaxAttempts = maxAttempts,
            InitialBackoffSeconds = 0.01,
            BackoffMultiplier = 1,
            MaxBackoffSeconds = 0.05,
            JitterFraction = 0,
        };
    }

    /// <summary>What the local server received for one request.</summary>
    sealed class ReceivedRequest
    {
        public string Method = "";
        public string Body = "";
        public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// An HTTP server on the loopback interface, in process, answering each request with the next scripted handler (the last one
    /// answers any further requests). Never a real service.
    /// </summary>
    sealed class LocalServer : IDisposable
    {
        readonly HttpListener _listener = new HttpListener();
        readonly List<Func<HttpListenerContext, Task>> _handlers;
        readonly CancellationTokenSource _stop = new CancellationTokenSource();
        int _next;

        public readonly ConcurrentQueue<ReceivedRequest> Requests = new ConcurrentQueue<ReceivedRequest>();
        public string Url { get; }

        public LocalServer(params Func<HttpListenerContext, Task>[] handlers)
        {
            _handlers = new List<Func<HttpListenerContext, Task>>(handlers);
            Exception last = null;
            // 127.0.0.1 needs a URL reservation on some Windows set-ups; "localhost" never does.
            foreach (string host in new[] { "127.0.0.1", "localhost" })
            {
                int port = FreePort();
                string prefix = $"http://{host}:{port}/";
                try
                {
                    _listener.Prefixes.Clear();
                    _listener.Prefixes.Add(prefix);
                    _listener.Start();
                    Url = prefix + "v1/messages";
                    break;
                }
                catch (HttpListenerException e)
                {
                    last = e;
                }
            }
            if (Url == null)
                throw new InvalidOperationException("Could not start the local test server.", last);
            Task.Run(Serve);
        }

        static int FreePort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        public int Count => Requests.Count;

        async Task Serve()
        {
            while (!_stop.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync().ConfigureAwait(false);
                }
                catch (Exception)
                {
                    return;
                }
                _ = Task.Run(() => Handle(context));
            }
        }

        async Task Handle(HttpListenerContext context)
        {
            var received = new ReceivedRequest { Method = context.Request.HttpMethod };
            foreach (string key in context.Request.Headers.AllKeys)
                received.Headers[key] = context.Request.Headers[key];
            using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
                received.Body = await reader.ReadToEndAsync().ConfigureAwait(false);
            int index = Interlocked.Increment(ref _next) - 1;
            Requests.Enqueue(received);
            var handler = _handlers[Math.Min(index, _handlers.Count - 1)];
            try
            {
                await handler(context).ConfigureAwait(false);
            }
            catch (Exception)
            {
                try
                {
                    context.Response.Abort();
                }
                catch (Exception)
                {
                }
            }
        }

        /// <summary>Answers with this status and body at once.</summary>
        public static Func<HttpListenerContext, Task> Reply(int status, string body, string contentType = "application/json",
            IDictionary<string, string> headers = null) => async context =>
        {
            byte[] bytes = Encoding.UTF8.GetBytes(body ?? "");
            context.Response.StatusCode = status;
            context.Response.ContentType = contentType;
            if (headers != null)
                foreach (var header in headers)
                    context.Response.Headers[header.Key] = header.Value;
            context.Response.ContentLength64 = bytes.Length;
            await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
            context.Response.Close();
        };

        public static Func<HttpListenerContext, Task> Stream(string events) => Reply(200, events, "text/event-stream");

        public void Dispose()
        {
            _stop.Cancel();
            try
            {
                _listener.Stop();
                _listener.Close();
            }
            catch (Exception)
            {
            }
        }
    }
}
