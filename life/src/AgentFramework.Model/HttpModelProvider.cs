using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AgentFramework.Model
{
    /// <summary>
    /// A model behind an HTTP endpoint, in any of the three protocols, streaming or not. Retries transport failures with backoff,
    /// waits for a place at its endpoint, and reports every attempt. Thread-safe: requests may start from any thread.
    /// </summary>
    public sealed class HttpModelProvider : IModelProvider
    {
        // One client for the process: connections are pooled per endpoint. Each attempt sets its own time limit. Requests go
        // through the computer's proxy (ModelProxy): Mono would go direct.
        static readonly HttpClient Client = new HttpClient(Handler()) { Timeout = Timeout.InfiniteTimeSpan };

        // Mono (Unity's) cuts a reply that has sent nothing for five minutes (HttpWebRequest.ReadWriteTimeout), and a model that
        // thinks long streams nothing meanwhile: the turn failed. Each attempt has its own limit here instead. Mono keeps the
        // setting on the handler HttpClientHandler wraps, out of its public surface; elsewhere (.NET) there is no such field and
        // nothing changes.
        //
        // Mono also opens at most two connections to a server (ServicePointManager.DefaultConnectionLimit; its handler refuses
        // MaxConnectionsPerServer), and every request goes to the one proxy: agents working side by side waited in line for one
        // of two. How many go at once is the endpoint's own limit (MaxConcurrentRequests). .NET's HttpClient reads neither.
        const int OpenConnections = 64;

        static HttpClientHandler Handler()
        {
            if (ServicePointManager.DefaultConnectionLimit < OpenConnections)
                ServicePointManager.DefaultConnectionLimit = OpenConnections;
            var handler = new HttpClientHandler { Proxy = ModelProxy.Shared, UseProxy = true };
            try
            {
                const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                object inner = typeof(HttpClientHandler).GetField("_delegatingHandler", any)?.GetValue(handler);
                inner?.GetType().GetProperty("ReadWriteTimeout", any)?.SetValue(inner, Timeout.Infinite);
            }
            catch (Exception e) when (e is MemberAccessException || e is TargetInvocationException || e is ArgumentException)
            {
                ModelLog.Warning("Could not lift the runtime's read time limit: a reply silent for five minutes will fail. " + e.GetBaseException().Message);
            }
            return handler;
        }

        static readonly Random Jitter = new Random();

        readonly object _lock = new object();
        ModelConfig _overridden;
        long _overriddenRevision;

        public HttpModelProvider(ModelConfig config) => Config = config ?? throw new ArgumentNullException(nameof(config));

        public ModelConfig Config { get; }

        /// <summary>What requests use now: the config, or its copy as the application changed it (ModelOverride).</summary>
        public ModelConfig EffectiveConfig
        {
            get
            {
                if (!ModelOverride.AppliesTo(Config))
                    return Config;
                lock (_lock)
                {
                    long revision = ModelOverride.Revision;
                    if (_overridden == null || _overriddenRevision != revision)
                    {
                        var copy = Config.Clone();
                        ModelOverride.ApplyTo(copy);
                        _overridden = copy;
                        _overriddenRevision = revision;
                    }
                    return _overridden;
                }
            }
        }

        public bool TryGetContextInputTokenLimit(out long limit, out string error) =>
            EffectiveConfig.ResolveContextInputTokenLimit(out limit, out error);

        /// <summary>The body a request would send, built exactly as one is (tests, diagnostics).</summary>
        public bool BuildRequestPreview(IReadOnlyList<AgentMessage> messages, IReadOnlyList<ModelTool> tools, bool stream,
            ModelRequestOptions options, out string body, out string error) =>
            BuildRequestBody(EffectiveConfig, messages, tools, stream, options ?? new ModelRequestOptions(), out body, out error);

        public static bool BuildRequestBody(ModelConfig config, IReadOnlyList<AgentMessage> messages, IReadOnlyList<ModelTool> tools, bool stream,
            ModelRequestOptions options, out string body, out string error)
        {
            tools = tools ?? Array.Empty<ModelTool>();
            // A request may ask for its own output cap (an agent definition's); the config itself stays as it is.
            if (options != null && options.MaxOutputTokens > 0 && options.MaxOutputTokens != config.MaxTokens)
            {
                config = config.Clone();
                config.MaxTokens = options.MaxOutputTokens;
            }
            switch (config.Protocol)
            {
                case ModelProtocol.AnthropicMessages:
                    return AnthropicProtocol.BuildRequest(config, messages, tools, stream, options, out body, out error);
                case ModelProtocol.Responses:
                    return ResponsesProtocol.BuildRequest(config, messages, tools, stream, options, out body, out error);
                default:
                    return ChatCompletionsProtocol.BuildRequest(config, messages, tools, stream, options, out body, out error);
            }
        }

        public static bool ParseResponseBody(ModelConfig config, string body, ModelResponse response)
        {
            switch (config.Protocol)
            {
                case ModelProtocol.AnthropicMessages:
                    return AnthropicProtocol.ParseResponse(body, response);
                case ModelProtocol.Responses:
                    return ResponsesProtocol.ParseResponse(body, response);
                default:
                    return ChatCompletionsProtocol.ParseResponse(body, response);
            }
        }

        static double Now => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;

        sealed class Request
        {
            public ModelConfig Config;
            public IReadOnlyList<AgentMessage> Messages;
            public IReadOnlyList<ModelTool> Tools;
            public ModelRequestOptions Options;
            public ModelStreamHandlers Stream;
            public CancellationToken Cancel;
            public readonly Dictionary<string, string> SanitizedToReal = new Dictionary<string, string>();
            public readonly List<AttemptRecord> Attempts = new List<AttemptRecord>();
            public int AttemptIndex;
            public int AttemptsStarted;
            public int PrechargedRetryModelCalls;
            public double PendingWaitSeconds;
            public bool Streaming;
            // What GetActivity reads, from any thread.
            public double StartedAt, AttemptStartedAt, AttemptTimeoutSeconds, LastReceivedAt;
        }

        public ModelCall Start(IReadOnlyList<AgentMessage> messages, IReadOnlyList<ModelTool> tools, ModelRequestOptions options = null,
            ModelStreamHandlers stream = null)
        {
            options = options ?? new ModelRequestOptions();
            var cancel = CancellationTokenSource.CreateLinkedTokenSource(options.CancellationToken);
            var request = new Request
            {
                Config = EffectiveConfig,
                Messages = messages ?? Array.Empty<AgentMessage>(),
                Tools = tools ?? Array.Empty<ModelTool>(),
                Options = options,
                Stream = stream ?? new ModelStreamHandlers(),
                Cancel = cancel.Token,
                StartedAt = Now,
            };
            request.Streaming = request.Config.StreamResponse;
            var task = Task.Run(() => RunAsync(request));
            task.ContinueWith(_ => cancel.Dispose(), TaskScheduler.Default);
            return new ModelCall(task, cancel, () => Activity(request));
        }

        ModelActivity Activity(Request request)
        {
            lock (request)
                return new ModelActivity
                {
                    StartedAt = request.StartedAt,
                    Streaming = request.Streaming,
                    LastReceivedAt = request.LastReceivedAt,
                    Attempt = request.AttemptsStarted,
                    MaxAttempts = Math.Max(1, PolicyOf(request).MaxAttempts),
                    AttemptStartedAt = request.AttemptStartedAt,
                    AttemptTimeoutSeconds = request.AttemptTimeoutSeconds,
                };
        }

        static RetryPolicy PolicyOf(Request request) => request.Options.OverrideRetryPolicy ? request.Options.RetryPolicy : request.Config.RetryPolicy;

        ModelResponse Finish(Request request, bool succeeded, ModelResponse response)
        {
            response.Succeeded = succeeded;
            if (response.Attempts.Count == 0)
                response.Attempts = new List<AttemptRecord>(request.Attempts);
            if (response.Attempts.Count > 0)
                response.HttpStatus = response.Attempts[response.Attempts.Count - 1].HttpStatusCode;
            if (!succeeded && response.ErrorCategory == ErrorCategory.None)
                response.ErrorCategory = ProviderErrors.Categorize(response.FinishReason, response.HttpStatus, response.Cancelled);
            response.Usage.ModelCalls = Math.Max(1, request.AttemptsStarted);
            response.PrechargedRetryModelCalls = request.PrechargedRetryModelCalls;
            response.ServedBy = request.Config.EndpointUrl;
            return response;
        }

        ModelResponse Fail(Request request, string reason, string message)
        {
            return Finish(request, false, new ModelResponse { FinishReason = reason, ErrorMessage = message });
        }

        ModelResponse CancelledResponse(Request request)
        {
            var response = ModelProviderExtensions.CancelledResponse(request.Options.CancellationMessage);
            response.Attempts = new List<AttemptRecord>(request.Attempts);
            return Finish(request, false, response);
        }

        async Task<ModelResponse> RunAsync(Request request)
        {
            var config = request.Config;
            var options = request.Options;
            if (string.IsNullOrEmpty(config.EndpointUrl))
                return Fail(request, "missing_endpoint", "HTTP model config is missing EndpointUrl.");
            // The config's part of the body first: explicit reasoning settings fail before credentials or the network.
            if (!BuildRequestBody(config, Array.Empty<AgentMessage>(), request.Tools, request.Streaming, options, out _, out string configError))
                return Fail(request, "invalid_reasoning_config", configError);
            if (!config.ResolveApiKey(out string apiKey, out string keyError))
                return Fail(request, "missing_api_key", keyError);
            if (request.Cancel.IsCancellationRequested)
                return CancelledResponse(request);
            if (options.Deadline != null && options.Deadline.HasExpired)
                return Fail(request, "deadline_exceeded", "Model request not started: the workflow deadline had already passed.");
            foreach (var tool in request.Tools)
            {
                string sanitized = ToolNames.Sanitize(tool.Name);
                if (!request.SanitizedToReal.ContainsKey(sanitized))
                    request.SanitizedToReal[sanitized] = tool.Name;
            }
            if (!BuildRequestBody(config, request.Messages, request.Tools, request.Streaming, options, out string bodyText, out string bodyError))
                return Fail(request, "invalid_request_body", bodyError);
            byte[] body = Encoding.UTF8.GetBytes(bodyText);
            IDisposable place;
            try
            {
                place = await EndpointScheduler.AcquireAsync(config.EndpointUrl, config.MaxConcurrentRequests, options.Priority, request.Cancel)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return CancelledResponse(request);
            }
            using (place)
            {
                while (true)
                {
                    var outcome = await AttemptAsync(request, apiKey, body).ConfigureAwait(false);
                    if (outcome.Final != null)
                        return outcome.Final;
                    try
                    {
                        await Task.Delay(TimeSpan.FromSeconds(outcome.RetryDelay), request.Cancel).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return CancelledResponse(request);
                    }
                }
            }
        }

        struct Outcome
        {
            public ModelResponse Final;
            public double RetryDelay;
        }

        async Task<Outcome> AttemptAsync(Request request, string apiKey, byte[] body)
        {
            var config = request.Config;
            var options = request.Options;
            if (request.Cancel.IsCancellationRequested)
                return new Outcome { Final = CancelledResponse(request) };
            // The deadline bounds the whole call, retries included; a retry that could not finish in time is not started.
            double timeout = config.TimeoutSeconds > 0 ? config.TimeoutSeconds : 60;
            if (options.Deadline != null)
            {
                double remaining = options.Deadline.RemainingSeconds;
                if (remaining <= 0)
                    return new Outcome
                    {
                        Final = Fail(request, "deadline_exceeded",
                            $"Model request exceeded the workflow deadline after {request.AttemptIndex} attempt(s)."),
                    };
                timeout = Math.Min(timeout, remaining);
            }
            if (request.AttemptIndex > 0 && options.RetryBudget != null)
            {
                if (!options.RetryBudget.TryChargeRetry(out string reason))
                    return new Outcome { Final = Fail(request, "budget_exhausted", "Model transport retry stopped: " + reason) };
                ++request.PrechargedRetryModelCalls;
            }
            lock (request)
            {
                ++request.AttemptsStarted;
                request.AttemptStartedAt = Now;
                request.AttemptTimeoutSeconds = timeout;
            }
            var attempt = new AttemptRecord { AttemptIndex = request.AttemptIndex, WaitedSeconds = request.PendingWaitSeconds };
            var parsed = new ModelResponse();
            bool failed = false, permanent = false, connected = false;
            int retryStatus = 0;
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(request.Cancel))
            {
                limit.CancelAfter(TimeSpan.FromSeconds(timeout));
                try
                {
                    using (var message = new HttpRequestMessage(HttpMethod.Post, config.EndpointUrl))
                    {
                        message.Content = new ByteArrayContent(body);
                        message.Content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
                        SetCredentialHeaders(message, config, apiKey);
                        if (!string.IsNullOrEmpty(options.IdempotencyKey))
                            message.Headers.TryAddWithoutValidation("Idempotency-Key", options.IdempotencyKey);
                        var stream = new SseStream(config.Protocol, request.Stream);
                        if (request.Streaming)
                            message.Headers.TryAddWithoutValidation("Accept", "text/event-stream");
                        using (var reply = await Client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false))
                        {
                            connected = true;
                            int status = (int)reply.StatusCode;
                            attempt.HttpStatusCode = status;
                            bool ok = status >= 200 && status < 300;
                            byte[] raw = await ReadBodyAsync(request, reply, ok && request.Streaming ? stream : null, limit.Token).ConfigureAwait(false);
                            parsed.RawResponseJson = Encoding.UTF8.GetString(raw);
                            attempt.ResponseHash = Hash(parsed.RawResponseJson);
                            if (!ok)
                            {
                                failed = true;
                                parsed.FinishReason = "http_" + status;
                                if (ProviderErrors.TryParse(parsed.RawResponseJson, out var providerError))
                                {
                                    permanent = ProviderErrors.IsPermanentAccountError(status, providerError);
                                    if (providerError.Code.Length > 0)
                                        parsed.FinishReason = providerError.Code;
                                    else if (providerError.Type.Length > 0)
                                        parsed.FinishReason = providerError.Type;
                                    parsed.ErrorMessage = ProviderErrors.BuildMessage(status, providerError);
                                }
                                else
                                    parsed.ErrorMessage =
                                        $"HTTP model request failed with status {status}. Response: {ProviderErrors.TrimForErrorMessage(parsed.RawResponseJson)}";
                                // A refusal may be the service's answer to where the request came from.
                                if (status == 403)
                                    parsed.ErrorMessage += $" (The request went {ModelProxy.Shared.Describe(message.RequestUri)}.)";
                                attempt.RetryAfterSeconds = RetryAfterSeconds(reply);
                                retryStatus = config.Protocol == ModelProtocol.AnthropicMessages
                                    ? AnthropicProtocol.RetryStatus(status, providerError?.Type)
                                    : status;
                            }
                            else
                            {
                                bool parsedOk = ParseSuccessfulReply(request, stream, parsed, out retryStatus);
                                // A reply that parsed, or one the same request would get again, finishes here; a stream the service
                                // broke off with an error event is retried as that error's status would be.
                                if (parsedOk || retryStatus == 0)
                                {
                                    attempt.FinishReason = parsed.FinishReason;
                                    attempt.ErrorMessage = parsed.ErrorMessage;
                                    attempt.DurationSeconds = Now - request.AttemptStartedAt;
                                    request.Attempts.Add(attempt);
                                    parsed.Attempts = new List<AttemptRecord>(request.Attempts);
                                    parsed.ResponseHash = attempt.ResponseHash;
                                    return new Outcome { Final = Finish(request, parsedOk, parsed) };
                                }
                                failed = true;
                            }
                        }
                    }
                }
                catch (OperationCanceledException) when (request.Cancel.IsCancellationRequested)
                {
                    return new Outcome { Final = CancelledResponse(request) };
                }
                // Mono reports a reply broken off while it streams as a WebException.
                catch (Exception e) when (e is OperationCanceledException || e is HttpRequestException || e is IOException || e is WebException)
                {
                    failed = true;
                    connected = false;
                    bool timedOut = limit.IsCancellationRequested;
                    parsed = new ModelResponse
                    {
                        FinishReason = timedOut ? "http_timeout" : "http_request_failed",
                        ErrorMessage = $"HTTP request failed before receiving a valid response. URL: {config.EndpointUrl}" +
                                       (timedOut ? $" (no complete reply within {timeout:0.#} s)" : $" ({e.GetBaseException().Message})"),
                    };
                    attempt.HttpStatusCode = 0;
                }
            }
            attempt.DurationSeconds = Now - request.AttemptStartedAt;
            attempt.FinishReason = parsed.FinishReason;
            attempt.ErrorMessage = parsed.ErrorMessage;
            request.Attempts.Add(attempt);
            var policy = PolicyOf(request);
            bool attemptsRemain = request.AttemptIndex + 1 < Math.Max(1, policy.MaxAttempts);
            if (failed && !permanent && attemptsRemain && ShouldRetry(policy, connected, retryStatus))
            {
                double delay = BackoffSeconds(policy, request.AttemptIndex, attempt.RetryAfterSeconds);
                // Never sleep past the deadline: waiting out a window that cannot be used is only latency.
                if (options.Deadline == null || options.Deadline.RemainingSeconds > delay)
                {
                    ModelLog.Warning($"Attempt {request.AttemptIndex} failed ({attempt.FinishReason}); retrying in {delay:0.00}s.");
                    ++request.AttemptIndex;
                    request.PendingWaitSeconds = delay;
                    return new Outcome { RetryDelay = delay };
                }
            }
            parsed.Attempts = new List<AttemptRecord>(request.Attempts);
            parsed.ResponseHash = attempt.ResponseHash;
            return new Outcome { Final = Finish(request, false, parsed) };
        }

        // The whole body, fed to the stream as it comes when there is one.
        async Task<byte[]> ReadBodyAsync(Request request, HttpResponseMessage reply, SseStream stream, CancellationToken cancel)
        {
            using (var source = await reply.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (cancel.Register(() => source.Dispose()))
            {
                var all = new MemoryStream();
                var buffer = new byte[16384];
                while (true)
                {
                    int read;
                    try
                    {
                        read = await source.ReadAsync(buffer, 0, buffer.Length, cancel).ConfigureAwait(false);
                    }
                    catch (ObjectDisposedException) when (cancel.IsCancellationRequested)
                    {
                        throw new OperationCanceledException(cancel);
                    }
                    if (read <= 0)
                        break;
                    all.Write(buffer, 0, read);
                    // Only a streaming reply's pieces show it is alive (an error body or a whole JSON reply arrives at
                    // once).
                    if (stream == null)
                        continue;
                    lock (request)
                        request.LastReceivedAt = Now;
                    stream.ConsumeBytes(buffer, 0, read, false);
                }
                stream?.ConsumeBytes(Array.Empty<byte>(), 0, 0, true);
                return all.ToArray();
            }
        }

        bool ParseSuccessfulReply(Request request, SseStream stream, ModelResponse parsed, out int retryStatus)
        {
            retryStatus = 0;
            bool ok;
            if (request.Streaming)
            {
                string raw = parsed.RawResponseJson;
                if (stream.SawDataLine)
                    ok = stream.BuildResponse(parsed) && !(request.Config.Protocol == ModelProtocol.ChatCompletions &&
                                                           ChatCompletionsProtocol.StoppedAtOutputLimit(parsed));
                else // The service ignored "stream": true and answered with plain JSON.
                    ok = ParseResponseBody(request.Config, raw, parsed);
                parsed.RawResponseJson = raw;
                // An error event in an Anthropic stream stands for the status of its type (an overload is retried), unless text of
                // this attempt already went out: sending the request again would show it twice.
                if (!ok && stream.IsAnthropic && stream.Anthropic.ErrorType.Length > 0 && !stream.Anthropic.TextShown)
                {
                    int status = AnthropicProtocol.ErrorStatus(stream.Anthropic.ErrorType);
                    retryStatus = AnthropicProtocol.RetryStatus(status, stream.Anthropic.ErrorType);
                    parsed.ErrorCategory = ProviderErrors.Categorize(parsed.FinishReason, status, false);
                }
            }
            else
                ok = ParseResponseBody(request.Config, parsed.RawResponseJson, parsed);
            if (ok)
            {
                // The model only ever sees sanitized names; the registered ones come back.
                foreach (var call in parsed.ToolCalls)
                    if (request.SanitizedToReal.TryGetValue(call.Name, out string real))
                        call.Name = real;
            }
            // A 2xx body that cannot be parsed is a content error, not a transport one: the same request would get the same.
            else if (parsed.ErrorMessage.Length == 0)
                parsed.ErrorMessage =
                    $"Failed to parse model response. FinishReason: {parsed.FinishReason}. Response: {ProviderErrors.TrimForErrorMessage(parsed.RawResponseJson)}";
            return ok;
        }

        // The key as the protocol carries it: a bearer token, or x-api-key with the API version for Anthropic Messages.
        static void SetCredentialHeaders(HttpRequestMessage message, ModelConfig config, string apiKey)
        {
            if (config.Protocol != ModelProtocol.AnthropicMessages)
            {
                message.Headers.TryAddWithoutValidation("Authorization", "Bearer " + apiKey);
                return;
            }
            message.Headers.TryAddWithoutValidation("x-api-key", apiKey);
            message.Headers.TryAddWithoutValidation("anthropic-version", AnthropicProtocol.ApiVersion);
        }

        // Retry-After is a delay in seconds or an HTTP date; anything else is 0, and the backoff curve decides.
        static double RetryAfterSeconds(HttpResponseMessage reply)
        {
            var header = reply.Headers.RetryAfter;
            if (header == null)
                return 0;
            if (header.Delta.HasValue)
                return Math.Max(0, header.Delta.Value.TotalSeconds);
            if (header.Date.HasValue)
                return Math.Max(0, (header.Date.Value - DateTimeOffset.UtcNow).TotalSeconds);
            return 0;
        }

        public static bool ShouldRetry(RetryPolicy policy, bool connected, int status) =>
            connected ? policy.RetryableStatusCodes.Contains(status) : policy.RetryOnConnectionFailure;

        public static double BackoffSeconds(RetryPolicy policy, int attemptIndex, double retryAfterSeconds)
        {
            if (policy.RespectRetryAfterHeader && retryAfterSeconds > 0)
                return Math.Min(retryAfterSeconds, policy.MaxBackoffSeconds);
            double multiplier = Math.Max(1.0, policy.BackoffMultiplier);
            double delay = Math.Min(policy.InitialBackoffSeconds * Math.Pow(multiplier, Math.Max(0, attemptIndex)), policy.MaxBackoffSeconds);
            if (policy.JitterFraction > 0)
            {
                double jitter = delay * policy.JitterFraction, roll;
                lock (Jitter)
                    roll = Jitter.NextDouble();
                delay = Math.Max(0, delay + (roll * 2 - 1) * jitter);
            }
            return delay;
        }

        static string Hash(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            using (var sha = SHA1.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                var hex = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash)
                    hex.Append(b.ToString("X2"));
                return hex.ToString();
            }
        }
    }
}
