using NUnit.Framework;

namespace AgentFramework.Model.Tests
{
    public class ErrorCategoryTests
    {
        // Failures are classified once, from the endpoint's code or the HTTP status, so callers never match error text.
        [TestCase("insufficient_quota", 429, ErrorCategory.QuotaExhausted)]
        [TestCase("credit_balance_exhausted", 429, ErrorCategory.QuotaExhausted)]
        [TestCase("http_429", 429, ErrorCategory.RateLimited)]
        [TestCase("rate_limit_exceeded", 429, ErrorCategory.RateLimited)]
        [TestCase("http_401", 401, ErrorCategory.Authentication)]
        [TestCase("missing_api_key", 0, ErrorCategory.Authentication)]
        [TestCase("http_503", 503, ErrorCategory.Overloaded)]
        [TestCase("overloaded_error", 529, ErrorCategory.Overloaded)]
        [TestCase("http_500", 500, ErrorCategory.ServiceError)]
        [TestCase("http_400", 400, ErrorCategory.InvalidRequest)]
        [TestCase("context_length_exceeded", 400, ErrorCategory.ContextOverflow)]
        [TestCase("http_timeout", 0, ErrorCategory.Timeout)]
        [TestCase("http_504", 504, ErrorCategory.Timeout)]
        [TestCase("http_request_failed", 0, ErrorCategory.Network)]
        [TestCase("deadline_exceeded", 0, ErrorCategory.Deadline)]
        [TestCase("budget_exhausted", 0, ErrorCategory.BudgetExhausted)]
        [TestCase("missing_endpoint", 0, ErrorCategory.Configuration)]
        [TestCase("invalid_tool_call", 0, ErrorCategory.ModelFormat)]
        [TestCase("empty_output", 0, ErrorCategory.ModelFormat)]
        [TestCase("content_filter", 0, ErrorCategory.Refusal)]
        public void Classify(string reason, int status, ErrorCategory expected)
        {
            Assert.That(ProviderErrors.Categorize(reason, status, false), Is.EqualTo(expected), $"{reason} / {status}");
        }

        [Test]
        public void ClassifyCancelled()
        {
            Assert.That(ProviderErrors.Categorize("http_500", 500, true), Is.EqualTo(ErrorCategory.Cancelled),
                "A cancelled request is Cancelled whatever its reason");
        }
    }
}
