using System.Threading;
using AgentFramework.Model;
using AgentFramework.Model.Dev;
using NUnit.Framework;

namespace GenerationGame.WorldMind.Tests
{
    public class MindStopTests
    {
        [Test]
        public void AnEmptyAccountStopsAskingAtTheFirstRefusal()
        {
            var script = new ModelScript();
            script.Replies.Add(new ScriptedReply { Failure = ErrorCategory.QuotaExhausted });
            script.Replies.Add(new ScriptedReply { Text = "{}" });
            var provider = new ScriptedModelProvider(script);
            var mind = new ModelMind(provider);

            var first = mind.AskAsync(new MindAsk { Kind = "night", System = "s", User = "u" }, CancellationToken.None).GetAwaiter().GetResult();
            var second = mind.AskAsync(new MindAsk { Kind = "night", System = "s", User = "u2" }, CancellationToken.None).GetAwaiter().GetResult();

            Assert.That(first.Error, Is.Not.Empty);
            Assert.That(mind.Stopped, Is.EqualTo(first.Error));
            Assert.That(mind.Stopping.IsCancellationRequested, Is.True);
            Assert.That(second.Error, Is.EqualTo(first.Error), "the second question is not sent");
            Assert.That(provider.Requests.Count, Is.EqualTo(1));
        }

        [Test]
        public void ABusyModelDoesNotStopAsking()
        {
            var script = new ModelScript();
            script.Replies.Add(new ScriptedReply { Failure = ErrorCategory.RateLimited });
            script.Replies.Add(new ScriptedReply { Text = "{}" });
            var provider = new ScriptedModelProvider(script);
            var mind = new ModelMind(provider);

            mind.AskAsync(new MindAsk { Kind = "night", System = "s", User = "u" }, CancellationToken.None).GetAwaiter().GetResult();
            var second = mind.AskAsync(new MindAsk { Kind = "night", System = "s", User = "u2" }, CancellationToken.None).GetAwaiter().GetResult();

            Assert.That(mind.Stopped, Is.Empty);
            Assert.That(second.Text, Is.EqualTo("{}"));
        }
    }
}
