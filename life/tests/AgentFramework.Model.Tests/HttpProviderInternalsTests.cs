using System;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using static AgentFramework.Model.Tests.TestSupport;

namespace AgentFramework.Model.Tests
{
    public class HttpProviderInternalsTests
    {
        static void FeedEach(string events, SseStream stream) => Feed(events, stream);

        [Test]
        public void PublicThinkingSummary()
        {
            string events =
                "data: {\"type\":\"response.reasoning_summary_text.delta\",\"item_id\":\"r1\",\"summary_index\":0,\"delta\":\"布局\"}\n\n" +
                "data: {\"type\":\"response.reasoning_summary_text.delta\",\"item_id\":\"r1\",\"summary_index\":0,\"delta\":\"已确定\"}\n\n" +
                "data: {\"type\":\"response.reasoning_summary_text.delta\",\"item_id\":\"r1\",\"summary_index\":1,\"delta\":\"完善材质\"}\n\n" +
                "data: {\"type\":\"response.reasoning_text.delta\",\"delta\":\"raw-secret\"}\n\n" +
                "data: {\"type\":\"response.completed\",\"response\":{\"status\":\"completed\",\"output\":[{\"type\":\"reasoning\",\"summary\":[{\"type\":\"summary_text\",\"text\":\"最终摘要\"}],\"encrypted_content\":\"opaque\"},{\"type\":\"message\",\"content\":[{\"type\":\"output_text\",\"text\":\"已完成\"}]}]}}\n\n";
            string summary = "", text = "";
            var handlers = new ModelStreamHandlers { OnText = s => text += s, OnReasoningSummary = s => summary += s };
            var state = new SseStream(ModelProtocol.Responses, handlers);
            FeedEach(events, state);
            Assert.That(summary, Is.EqualTo("布局已确定\n\n完善材质"), "Chinese summary chunks and paragraphs delivered once");
            Assert.That(text, Is.Empty, "Thinking does not enter assistant stream");
            var response = new ModelResponse();
            Assert.That(state.BuildResponse(response), Is.True, "Complete summary parses");
            Assert.That(response.ReasoningSummary, Is.EqualTo("最终摘要"), "Terminal summary is authoritative");
            state.ConsumeDataPayload("{\"type\":\"error\",\"message\":\"fixture\"}");
            Assert.That(state.BuildResponse(response), Is.False, "Error fails even after public summary");
            Assert.That(response.ReasoningSummary.Length == 0 && response.AssistantMessage.Length == 0 && response.ToolCalls.Count == 0, Is.True,
                "Error clears previous text, summary and tools");
            var chat = new SseStream(ModelProtocol.ChatCompletions, handlers);
            chat.ConsumeDataPayload("{\"choices\":[{\"delta\":{\"reasoning_content\":\"raw-secret\",\"content\":\"reply\"}}]}");
            string thought = "";
            var shown = new SseStream(ModelProtocol.ChatCompletions, new ModelStreamHandlers { OnThinking = s => thought += s });
            shown.ConsumeDataPayload("{\"choices\":[{\"delta\":{\"reasoning_content\":\"先想地形\"}}]}");
            var claude = new SseStream(ModelProtocol.AnthropicMessages, new ModelStreamHandlers { OnThinking = s => thought += s });
            FeedEach("data: {\"type\":\"message_start\",\"message\":{\"content\":[]}}\n\ndata: {\"type\":\"content_block_start\",\"index\":0,\"content_block\":{\"type\":\"thinking\",\"thinking\":\"\"}}\n\n" +
                     "data: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"thinking_delta\",\"thinking\":\"，再想路\"}}\n\n", claude);
            Assert.That(thought, Is.EqualTo("先想地形，再想路"), "Thinking a service hands out is told as it comes");
            // The stream keeps its reasoning summary private and hands it over in the reply it builds.
            var chatReply = new ModelResponse();
            chat.BuildResponse(chatReply);
            Assert.That(chatReply.ReasoningSummary, Is.Empty, "Raw Chat Completions reasoning is never surfaced");
        }

        [Test]
        public void StreamCompletionAndInterruptions()
        {
            string terminal =
                """{"type":"response.completed","response":{"status":"completed","output":[{"type":"reasoning","id":"rs","summary":[],"encrypted_content":"opaque"},{"type":"function_call","id":"fc","call_id":"call1","name":"scene_read","arguments":"{}"},{"type":"message","role":"assistant","content":[{"type":"output_text","text":"你好","annotations":[]}]}],"usage":{"input_tokens":10,"output_tokens":20,"total_tokens":30}}}""";
            string events = "event: response.created\r\ndata: {\"type\":\"response.created\"}\r\n\r\n" +
                            "data: {\"type\":\"response.output_text.delta\",\"delta\":\"你好\"}\n\n" +
                            "data: {\"type\":\"response.function_call_arguments.delta\",\"delta\":\"{\"}\n\ndata: " + terminal + "\n\n";
            string visible = "";
            var state = new SseStream(ModelProtocol.Responses, new ModelStreamHandlers { OnText = t => visible += t });
            FeedEach(events, state);
            var response = new ModelResponse();
            Assert.That(state.BuildResponse(response), Is.True, "Complete Responses SSE accepted");
            Assert.That(visible, Is.EqualTo("你好"), "Split UTF-8 delta displayed once");
            Assert.That(response.Usage.TotalTokens, Is.EqualTo(30), "Usage comes from completed response");
            Assert.That(response.ToolCalls.Count, Is.EqualTo(1), "Only completed tool arguments dispatched");
            if (response.ToolCalls.Count > 0)
                Assert.That(response.ToolCalls[0].Id, Is.EqualTo("call1"), "Item id is not used as call id");
            Assert.That(response.ResponsesOutputJson, Does.Contain("opaque"), "Encrypted reasoning retained");
            var interrupted = new SseStream(ModelProtocol.Responses, null);
            interrupted.ConsumeDataPayload("{\"type\":\"response.output_text.delta\",\"delta\":\"partial\"}");
            var failure = new ModelResponse();
            Assert.That(interrupted.BuildResponse(failure), Is.False, "Stream ending without completion fails");
            Assert.That(failure.ToolCalls, Is.Empty, "Interrupted stream executes no tools");
            state.ConsumeDataPayload("{\"type\":\"error\",\"message\":\"fixture error\"}");
            Assert.That(state.BuildResponse(failure), Is.False, "Stream error fails even after completed payload");
            var nestedError = new SseStream(ModelProtocol.Responses, null);
            nestedError.ConsumeDataPayload("""{"type":"error","error":{"code":"insufficient_quota","message":"Fixture account quota unavailable"}}""");
            Assert.That(nestedError.BuildResponse(failure), Is.False, "Nested provider errors fail the response");
            Assert.That(failure.ErrorMessage.Contains("insufficient_quota") && failure.ErrorMessage.Contains("Fixture account quota unavailable"),
                Is.True, "Nested error code and message remain actionable");
            var emptyError = new SseStream(ModelProtocol.Responses, null);
            emptyError.ConsumeDataPayload("""{"type":"error"}""");
            Assert.That(emptyError.BuildResponse(failure), Is.False, "Empty service errors still fail");
            Assert.That(failure.ErrorMessage, Does.Contain("without a message"), "Empty service errors have a diagnostic");
            var chat = new SseStream(ModelProtocol.ChatCompletions, null);
            chat.ConsumeDataPayload("{\"choices\":[{\"delta\":{\"content\":\"legacy\"},\"finish_reason\":\"stop\"}]}");
            var legacy = new ModelResponse();
            Assert.That(chat.BuildResponse(legacy), Is.True, "Chat Completions stream still accepted");
            Assert.That(legacy.AssistantMessage, Is.EqualTo("legacy"), "Chat content unaffected");
        }

        // A request in flight tells when its reply last brought anything, over its attempts, and how long it may still take.
        // A real request runs against a local server that sends its stream in steps. The provider notes each read, which only
        // happens when new bytes arrive.
        [Test]
        public void StreamBytesAndAttempts()
        {
            var firstBytes = new TaskCompletionSource<bool>();
            var breakFirst = new TaskCompletionSource<bool>();
            var secondBytes = new TaskCompletionSource<bool>();
            var finishSecond = new TaskCompletionSource<bool>();
            const string chunk = "data: {\"choices\":[{\"delta\":{\"content\":\"hi\"}}]}\n\n";
            const string end = "data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n";
            async Task Write(HttpListenerContext context, string text)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                await context.Response.OutputStream.FlushAsync();
            }
            using (var server = new LocalServer(async context =>
                   {
                       await firstBytes.Task;
                       context.Response.StatusCode = 200;
                       context.Response.ContentType = "text/event-stream";
                       context.Response.SendChunked = true;
                       await Write(context, chunk);
                       await breakFirst.Task;
                       context.Response.Abort();
                   }, async context =>
                   {
                       await secondBytes.Task;
                       context.Response.StatusCode = 200;
                       context.Response.ContentType = "text/event-stream";
                       context.Response.SendChunked = true;
                       await Write(context, chunk);
                       await finishSecond.Task;
                       await Write(context, end);
                       context.Response.Close();
                   }))
            {
                var config = new ModelConfig { EndpointUrl = server.Url, ApiKey = "fixture-key", StreamResponse = true, TimeoutSeconds = 300 };
                var options = new ModelRequestOptions { OverrideRetryPolicy = true, RetryPolicy = FastRetries(3) };
                var call = new HttpModelProvider(config).Start(new[] { AgentMessage.User("go") }, null, options);
                try
                {
                    WaitUntil(() => call.Activity != null && call.Activity.Attempt == 1, "the first attempt");
                    var activity = call.Activity;
                    Assert.That(activity.Streaming, Is.True, "its reply streams");
                    Assert.That(activity.LastReceivedAt, Is.EqualTo(0.0), "nothing has come yet");
                    Assert.That(activity.Attempt, Is.EqualTo(1), "first attempt");
                    Assert.That(activity.MaxAttempts, Is.EqualTo(3), "attempts it may make");
                    Assert.That(activity.AttemptTimeoutSeconds, Is.EqualTo(300.0), "how long the attempt may take");

                    firstBytes.SetResult(true);
                    WaitUntil(() => call.Activity.LastReceivedAt > 0, "the first bytes");
                    double firstReceived = call.Activity.LastReceivedAt;
                    Assert.That(firstReceived, Is.GreaterThanOrEqualTo(activity.AttemptStartedAt), "bytes mark the reply alive");

                    // A retry's stream starts from nothing: what the earlier attempt brought stays the last sign until the new one
                    // brings more.
                    breakFirst.SetResult(true);
                    WaitUntil(() => call.Activity.Attempt == 2, "the second attempt");
                    Assert.That(call.Activity.Attempt, Is.EqualTo(2), "second attempt");
                    Assert.That(call.Activity.LastReceivedAt, Is.EqualTo(firstReceived), "the earlier attempt's last bytes");
                    secondBytes.SetResult(true);
                    WaitUntil(() => call.Activity.LastReceivedAt > firstReceived, "the retry's first bytes");

                    finishSecond.SetResult(true);
                    var response = Await(call.Completion);
                    Assert.That(response.Succeeded, Is.True, "The retry completes: " + response.ErrorMessage);
                    Assert.That(response.Attempts.Count, Is.EqualTo(2));
                    Assert.That(call.Activity, Is.Null, "a finished request tells nothing");
                }
                finally
                {
                    firstBytes.TrySetResult(true);
                    breakFirst.TrySetResult(true);
                    secondBytes.TrySetResult(true);
                    finishSecond.TrySetResult(true);
                    call.Cancel();
                }
            }
        }

        sealed class Budget : IRetryBudget
        {
            public int Allowed;
            public int Charged;

            public bool TryChargeRetry(out string reason)
            {
                lock (this)
                {
                    if (Charged >= Allowed)
                    {
                        reason = "budget exhausted: the run may make no more model calls";
                        return false;
                    }
                    ++Charged;
                    reason = "";
                    return true;
                }
            }
        }

        // The provider takes an IRetryBudget: two real requests share one budget that has room for one retry.
        [Test]
        public void HttpRetriesRespectSharedBudget()
        {
            const string ok = "{\"choices\":[{\"message\":{\"content\":\"done\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":123,\"completion_tokens\":1}}";
            var hang = new TaskCompletionSource<bool>();
            using (var server = new LocalServer(LocalServer.Reply(503, "busy"), LocalServer.Reply(200, ok), LocalServer.Reply(503, "busy"),
                       async context =>
                       {
                           await hang.Task;
                           context.Response.Abort();
                       }))
            {
                var budget = new Budget { Allowed = 1 };
                var config = new ModelConfig { EndpointUrl = server.Url, ApiKey = "fixture-key", StreamResponse = false };
                var options = new ModelRequestOptions { OverrideRetryPolicy = true, RetryPolicy = FastRetries(3), RetryBudget = budget };
                var provider = new HttpModelProvider(config);
                int actualCalls = 0;
                var a = Await(provider.RequestAsync(new[] { AgentMessage.User("a") }, null, options));
                Assert.That(a.Succeeded, Is.True, "one retry fits the budget");
                Assert.That(budget.Charged, Is.EqualTo(1), "retry is charged before network dispatch");
                Assert.That(a.Usage.ModelCalls, Is.EqualTo(2), "response retains all physical attempts");
                Assert.That(a.PrechargedRetryModelCalls, Is.EqualTo(1), "response identifies transport charge");
                Assert.That(a.Usage.InputTokens, Is.EqualTo(123), "token usage comes from the reply once");
                actualCalls += a.Usage.ModelCalls;

                var b = Await(provider.RequestAsync(new[] { AgentMessage.User("b") }, null, options));
                Assert.That(b.Succeeded, Is.False, "sibling retry cannot overshoot ceiling");
                Assert.That(b.FinishReason, Is.EqualTo("budget_exhausted"));
                Assert.That(b.ErrorCategory, Is.EqualTo(ErrorCategory.BudgetExhausted));
                Assert.That(b.PrechargedRetryModelCalls, Is.EqualTo(0), "denied retry never counts as a request");
                Assert.That(b.ErrorMessage, Does.Contain("budget exhausted"), "retry denial gives budget reason");
                Assert.That(b.Usage.ModelCalls, Is.EqualTo(1), "the denied request made one physical attempt");
                actualCalls += b.Usage.ModelCalls;
                Assert.That(actualCalls, Is.EqualTo(3), "three physical attempts charged exactly once");
                Assert.That(server.Count, Is.EqualTo(3), "diagnostic count matches what was sent");

                var call = provider.Start(new[] { AgentMessage.User("c") }, null, options);
                WaitUntil(() => server.Count == 4, "the cancelled request was sent");
                call.Cancel();
                var cancelled = Await(call.Completion);
                Assert.That(cancelled.Cancelled, Is.True, "in-flight cancellation remains explicit");
                Assert.That(cancelled.ErrorCategory, Is.EqualTo(ErrorCategory.Cancelled));
                Assert.That(cancelled.Usage.ModelCalls, Is.EqualTo(1), "a cancelled request counts the attempt it made");
                hang.TrySetResult(true);
            }
        }

        [Test]
        public void PermanentQuotaErrorsAreClassified()
        {
            Assert.That(ProviderErrors.TryParse(
                "{\"error\":{\"message\":\"You have no credits remaining.\",\"type\":\"insufficient_quota\",\"code\":\"credit_balance_exhausted\"}}",
                out var exhausted), Is.True, "The OpenAI-compatible error envelope is parsed");
            Assert.That(ProviderErrors.IsPermanentAccountError(429, exhausted), Is.True, "Credit exhaustion is permanent for this logical request");
            Assert.That(ProviderErrors.BuildMessage(429, exhausted),
                Is.EqualTo("Model API quota is exhausted (credit_balance_exhausted). You have no credits remaining."),
                "The actionable provider code becomes visible in the error");

            var rateLimited = new ProviderErrors.HttpError
                { Message = "Please retry after a short delay.", Type = "rate_limit_error", Code = "rate_limit_exceeded" };
            Assert.That(ProviderErrors.IsPermanentAccountError(429, rateLimited), Is.False, "An ordinary rate limit remains retryable");
            Assert.That(ProviderErrors.IsPermanentAccountError(503, exhausted), Is.False,
                "The same provider code on a non-429 response is not misclassified");
            Assert.That(ProviderErrors.TryParse(
                "{\"error\":{\"message\":\"Your account is not active, please check your billing details on our website.\",\"type\":\"billing_not_active\",\"code\":null}}",
                out var inactive), Is.True, "observed billing rejection is parsed without credentials or network");
            Assert.That(ProviderErrors.IsPermanentAccountError(429, inactive), Is.True,
                "inactive account is terminal even when transport policy retries 429");
            string inactiveDiagnostic = ProviderErrors.BuildMessage(429, inactive);
            Assert.That(inactiveDiagnostic.Contains("billing_not_active") && inactiveDiagnostic.Contains("will not be retried"), Is.True,
                "diagnosis identifies billing state and suppresses futile retries");
            Assert.That(inactiveDiagnostic, Does.Not.Contain("quota is exhausted"), "inactive billing is not mislabeled as exhausted credits");
            inactive.Type = "";
            inactive.Code = "BILLING_NOT_ACTIVE";
            Assert.That(ProviderErrors.IsPermanentAccountError(429, inactive), Is.True, "provider code or type works case-insensitively");
            foreach (int otherStatus in new[] { 200, 400, 503 })
                Assert.That(ProviderErrors.IsPermanentAccountError(otherStatus, inactive), Is.False, "classification requires the observed status");
            inactive.Type = "rate_limit_error";
            inactive.Code = "rate_limit_exceeded";
            Assert.That(ProviderErrors.IsPermanentAccountError(429, inactive), Is.False,
                "message prose cannot turn transient rate limiting into permanent rejection");
            inactive.Code = "slow_down";
            Assert.That(ProviderErrors.IsPermanentAccountError(429, inactive), Is.False, "published ramp-rate throttling remains retryable");
            foreach (string code in new[] { "organization_spend_limit_exceeded", "project_spend_limit_exceeded", "organization_usage_limit_exceeded" })
            {
                var limit = new ProviderErrors.HttpError { Code = code, Message = "An enforced account limit was reached." };
                Assert.That(ProviderErrors.IsPermanentAccountError(429, limit), Is.True, "published account limits are not temporary throttling");
                string diagnostic = ProviderErrors.BuildMessage(429, limit);
                Assert.That(diagnostic, Does.Contain(code), "specific limit survives diagnostic formatting");
                Assert.That(diagnostic, Does.Not.Contain("quota is exhausted"), "spend/usage limit is not mislabeled as an empty credit balance");
            }
        }

        // What PermanentQuotaErrorsAreClassified is for: a permanent account error is not retried even though
        // the policy lists 429, and an ordinary 429 is.
        [Test]
        public void PermanentQuotaErrorIsNotRetriedOverTheWire()
        {
            const string ok = "{\"choices\":[{\"message\":{\"content\":\"done\"},\"finish_reason\":\"stop\"}]}";
            using (var server = new LocalServer(
                       LocalServer.Reply(429, "{\"error\":{\"message\":\"none left\",\"type\":\"insufficient_quota\",\"code\":\"credit_balance_exhausted\"}}"),
                       LocalServer.Reply(200, ok)))
            {
                var config = new ModelConfig { EndpointUrl = server.Url, ApiKey = "k", StreamResponse = false, RetryPolicy = FastRetries(3) };
                var response = Await(new HttpModelProvider(config).RequestAsync(new[] { AgentMessage.User("go") }));
                Assert.That(response.Succeeded, Is.False);
                Assert.That(response.Attempts.Count, Is.EqualTo(1));
                Assert.That(response.FinishReason, Is.EqualTo("credit_balance_exhausted"));
                Assert.That(response.ErrorCategory, Is.EqualTo(ErrorCategory.QuotaExhausted));
                Assert.That(response.HttpStatus, Is.EqualTo(429));
            }
            using (var server = new LocalServer(LocalServer.Reply(429, "{\"error\":{\"message\":\"slow\",\"code\":\"rate_limit_exceeded\"}}",
                       headers: new System.Collections.Generic.Dictionary<string, string> { ["Retry-After"] = "0" }), LocalServer.Reply(200, ok)))
            {
                var config = new ModelConfig { EndpointUrl = server.Url, ApiKey = "k", StreamResponse = false, RetryPolicy = FastRetries(3) };
                var response = Await(new HttpModelProvider(config).RequestAsync(new[] { AgentMessage.User("go") }));
                Assert.That(response.Succeeded, Is.True);
                Assert.That(response.Attempts.Count, Is.EqualTo(2));
                Assert.That(response.Attempts[0].FinishReason, Is.EqualTo("rate_limit_exceeded"));
            }
        }
    }
}
