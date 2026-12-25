using System;
using System.IO;
using System.Linq;
using AgentFramework.Model;
using NUnit.Framework;
using static AgentFramework.Core.Tests.Support;

namespace AgentFramework.Core.Tests
{
    /// <summary>
    /// A stored session read back as a resume reads it (GN_SESSION=&lt;folder&gt;;&lt;id&gt;): where its anchor is, what is pinned, and how
    /// much of the context could be compacted. A measurement of a real build's session, not a test of the framework.
    /// </summary>
    [Explicit("Reads a session kept on this machine")]
    public class StoredSessionCheck
    {
        [Test]
        public void WhereTheAnchorIsAndWhatCanBeCompacted()
        {
            string spec = Environment.GetEnvironmentVariable("GN_SESSION") ?? "";
            var parts = spec.Split(';');
            if (parts.Length != 2 || !Directory.Exists(parts[0]))
                Assert.Ignore("GN_SESSION=<folder>;<id> is not set");
            var definition = Agent("scene", "You build scenes.", new[] { "echo" });
            definition.Context = new ContextPolicy { Compaction = true };
            var options = Options(new TestModel(r => Reply.Text("unused")), Tools.Echo);
            options.Store = new FileSessionStore(parts[0]);
            var session = AgentSession.Create(definition, options);
            Assert.That(Wait(session.ResumeAsync(parts[1])), Is.Null);
            var messages = session.Conversation.ToList();
            long all = ContextWindow.PromptWeight(messages);
            long anchored = ContextWindow.PromptWeight(messages.Take(session.Anchor));
            long pinned = ContextWindow.PromptWeight(messages.Skip(session.Anchor).Where(m => m.Pinned));
            TestContext.Out.WriteLine($"{messages.Count} messages; anchor {session.Anchor}; pinned: " +
                string.Join(" | ", messages.Where(m => m.Pinned).Select(m => m.Content.Length > 80 ? m.Content.Substring(0, 80) : m.Content)));
            TestContext.Out.WriteLine($"weight: all {all}, anchored {anchored}, pinned {pinned}, compactable {all - anchored - pinned}");
        }
    }
}
