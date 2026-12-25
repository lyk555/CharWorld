using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgentFramework.Model
{
    /// <summary>One request on its way: its reply when it ends, how it is going, and a way to stop it.</summary>
    public sealed class ModelCall
    {
        readonly CancellationTokenSource _cancel;
        readonly Func<ModelActivity> _activity;

        public ModelCall(Task<ModelResponse> completion, CancellationTokenSource cancel, Func<ModelActivity> activity = null)
        {
            Completion = completion;
            _cancel = cancel;
            _activity = activity;
        }

        /// <summary>Ends once with the reply or the failure; it never throws.</summary>
        public Task<ModelResponse> Completion { get; }

        /// <summary>How the request is going; null once it ended or when the provider cannot tell.</summary>
        public ModelActivity Activity => Completion.IsCompleted ? null : _activity?.Invoke();

        /// <summary>Stops the request; Completion then ends with Cancelled set. Nothing happens once it ended.</summary>
        public void Cancel()
        {
            try
            {
                _cancel?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    /// <summary>A source of model replies: a real service, a script for tests, a recording.</summary>
    public interface IModelProvider
    {
        /// <summary>The config as given; requests may use a copy the application changed (ModelOverride).</summary>
        ModelConfig Config { get; }

        /// <summary>
        /// Starts a request over a snapshot of the conversation. The messages are not changed and must not be changed while it
        /// runs. Stream handlers and Completion's continuations come on worker threads.
        /// </summary>
        ModelCall Start(IReadOnlyList<AgentMessage> messages, IReadOnlyList<ModelTool> tools, ModelRequestOptions options = null,
            ModelStreamHandlers stream = null);

        /// <summary>The input this model takes, when the config says (ModelConfig.ResolveContextInputTokenLimit).</summary>
        bool TryGetContextInputTokenLimit(out long limit, out string error);
    }

    public static class ModelProviderExtensions
    {
        public static Task<ModelResponse> RequestAsync(this IModelProvider provider, IReadOnlyList<AgentMessage> messages,
            IReadOnlyList<ModelTool> tools = null, ModelRequestOptions options = null, ModelStreamHandlers stream = null) =>
            provider.Start(messages, tools ?? Array.Empty<ModelTool>(), options, stream).Completion;

        /// <summary>The reply of a request stopped on purpose.</summary>
        public static ModelResponse CancelledResponse(string message) => new ModelResponse
        {
            Cancelled = true,
            FinishReason = "cancelled",
            ErrorCategory = ErrorCategory.Cancelled,
            ErrorMessage = string.IsNullOrEmpty(message) ? "Model request cancelled." : message,
        };
    }

    /// <summary>
    /// Requests open at each endpoint, across every provider using it. A request waits for a place when its endpoint is at its
    /// limit; higher priority goes first, then the order of asking.
    /// </summary>
    public static class EndpointScheduler
    {
        sealed class Waiter
        {
            public int Priority;
            public long Order;
            public TaskCompletionSource<IDisposable> Granted;
        }

        sealed class Endpoint
        {
            public int Open;
            public readonly List<Waiter> Waiting = new List<Waiter>();
        }

        sealed class Place : IDisposable
        {
            readonly string _url;
            int _released;

            public Place(string url) => _url = url;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _released, 1) == 0)
                    Release(_url);
            }
        }

        sealed class NoPlace : IDisposable
        {
            public static readonly NoPlace Instance = new NoPlace();
            public void Dispose() { }
        }

        static readonly object Lock = new object();
        static readonly Dictionary<string, Endpoint> Endpoints = new Dictionary<string, Endpoint>();
        static readonly Dictionary<string, int> Limits = new Dictionary<string, int>();
        static long _order;

        /// <summary>A place at the endpoint; dispose it when the request ends. A limit of 0 waits for nothing.</summary>
        public static Task<IDisposable> AcquireAsync(string url, int limit, int priority, CancellationToken cancel)
        {
            if (limit <= 0)
                return Task.FromResult<IDisposable>(NoPlace.Instance);
            lock (Lock)
            {
                Limits[url] = limit;
                if (!Endpoints.TryGetValue(url, out var endpoint))
                    Endpoints[url] = endpoint = new Endpoint();
                if (endpoint.Open < limit && endpoint.Waiting.Count == 0)
                {
                    ++endpoint.Open;
                    return Task.FromResult<IDisposable>(new Place(url));
                }
                var waiter = new Waiter
                {
                    Priority = priority,
                    Order = ++_order,
                    Granted = new TaskCompletionSource<IDisposable>(TaskCreationOptions.RunContinuationsAsynchronously),
                };
                endpoint.Waiting.Add(waiter);
                if (cancel.CanBeCanceled)
                    cancel.Register(() =>
                    {
                        lock (Lock)
                            if (!endpoint.Waiting.Remove(waiter))
                                return;
                        waiter.Granted.TrySetCanceled();
                    });
                return waiter.Granted.Task;
            }
        }

        static void Release(string url)
        {
            Waiter next = null;
            lock (Lock)
            {
                if (!Endpoints.TryGetValue(url, out var endpoint))
                    return;
                --endpoint.Open;
                int limit = Limits.TryGetValue(url, out int l) ? l : 1;
                if (endpoint.Waiting.Count > 0 && endpoint.Open < limit)
                {
                    int best = 0;
                    for (int i = 1; i < endpoint.Waiting.Count; ++i)
                    {
                        var w = endpoint.Waiting[i];
                        var b = endpoint.Waiting[best];
                        if (w.Priority > b.Priority || (w.Priority == b.Priority && w.Order < b.Order))
                            best = i;
                    }
                    next = endpoint.Waiting[best];
                    endpoint.Waiting.RemoveAt(best);
                    ++endpoint.Open;
                }
            }
            if (next != null && !next.Granted.TrySetResult(new Place(url)))
                Release(url);
        }

        /// <summary>Requests open at an endpoint now (tests).</summary>
        public static int OpenAt(string url)
        {
            lock (Lock)
                return Endpoints.TryGetValue(url, out var endpoint) ? endpoint.Open : 0;
        }
    }
}
