using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    public sealed partial class AgentSession
    {
        /// <summary>
        /// Takes up the stored session sessionId (default this session's own id): the conversation (the
        /// last snapshot and the messages after it, with its anchor), the task list, the skills loaded, the long results kept as
        /// files and the tokens spent come back from the store's records. A format newer than this framework's is refused. A turn the
        /// process stopped during is closed: every call of its last reply gets a result (the one that came back, or one saying the
        /// process stopped), and the turn goes on record as interrupted. The current system prompt replaces the stored one, and the
        /// restored conversation goes on record as a snapshot. Images come back from the store; one no longer there leaves a line of
        /// text in its place. Subagents do not come back (SendMessage says they ended), nor does which files were read.
        ///
        /// Only a session that has written nothing yet can take one up. Returns null, or why it could not, leaving the session as it
        /// was (a host then goes on with it fresh).
        /// </summary>
        public Task<string> ResumeAsync(string sessionId = null) => _scheduler.Run(() => ResumeOnScheduler(sessionId ?? Id));

        bool Started() => _headerWritten || TurnActive || _state != SessionState.Idle;

        static long Number(JObject record, string field, long otherwise = 0) => record.TryLong(field, out long value) ? value : otherwise;

        static AgentUsage UsageOf(JObject record) => new AgentUsage
        {
            Input = Number(record, "input_tokens"),
            CachedInput = Number(record, "cached_input_tokens"),
            Output = Number(record, "output_tokens"),
            ModelCalls = Number(record, "model_calls", 1),
        };

        /// <summary>
        /// A turn the process stopped during: every call of its last reply gets a result, so the conversation is a valid exchange
        /// again; they go right after the reply's own results, where the protocol expects them.
        /// </summary>
        static void CloseInterruptedTurn(List<AgentMessage> messages, Dictionary<string, AgentMessage> ready) =>
            CloseUnansweredCalls(messages, call => ready.TryGetValue(call.Id, out var came)
                ? came
                : Messages.ToolResult(call, Json.Write(new JObject { ["error"] = ProcessStoppedText })));

        /// <summary>
        /// Every call of every reply gets a result, right after the reply's own results, where the protocol expects them: a turn that
        /// stopped between a reply and its results (the process, or the turn, stopped) would otherwise have every later request refused.
        /// Whether any was added.
        /// </summary>
        internal static bool CloseUnansweredCalls(List<AgentMessage> messages, Func<ToolInvocation, AgentMessage> result)
        {
            bool added = false;
            for (int reply = 0; reply < messages.Count; ++reply)
            {
                if (messages[reply].Role != MessageRole.Assistant)
                    continue;
                var calls = ToolCallsJson.Parse(messages[reply]);
                if (calls.Count == 0)
                    continue;
                var answered = new HashSet<string>();
                int insert = reply + 1;
                while (insert < messages.Count && messages[insert].Role == MessageRole.Tool)
                    answered.Add(messages[insert++].ToolCallId);
                foreach (var call in calls)
                    if (!answered.Contains(call.Id))
                    {
                        messages.Insert(insert++, result(call));
                        added = true;
                    }
            }
            return added;
        }

        async Task<string> ResumeOnScheduler(string sessionId)
        {
            var store = Options.Store;
            if (store == null)
                return "The session has no store.";
            if (Started())
                return "Only a session that has not run a turn or written anything can take up a stored one.";
            IReadOnlyList<JObject> records;
            try
            {
                records = await store.LoadAsync(sessionId);
            }
            catch (Exception e)
            {
                return $"Stored session {sessionId} could not be read: {e.Message}";
            }
            if (records == null || records.Count == 0)
                return $"No stored session {sessionId}.";
            // A new session started under an id that already had one begins at its own header: only the last is read.
            int start = -1;
            for (int i = records.Count - 1; i >= 0 && start < 0; --i)
                if (records[i].Str("type") == "session")
                    start = i;
            var header = start < 0 ? null : records[start];
            var list = start > 0 ? records.Skip(start).ToList() : records.ToList();
            long version = header != null ? Number(header, "version", 1) : 1;
            if (version > SessionFormatVersion)
                return $"Session {sessionId} was written by a newer version of the framework (record format {version}; this one reads up to {SessionFormatVersion}).";

            var messages = new List<AgentMessage>();
            int anchor = 0;
            bool turnOpen = false;
            int lastTurn = 0;
            var ready = new Dictionary<string, AgentMessage>();
            var tasks = new List<AgentTask>();
            int nextTaskId = 1;
            var skills = new List<string>();
            var links = new List<SubagentLink>();
            var outputs = new Dictionary<string, string>();
            var own = new AgentUsage();
            var subagents = new AgentUsage();
            bool stop = false;
            foreach (var record in list)
            {
                if (stop)
                    break;
                switch (record.Str("type"))
                {
                    case "snapshot":
                    {
                        var stored = record.Arr("messages");
                        var read = stored?.Select(v => MessageJson.FromJson(v as JObject)).ToList();
                        // A snapshot that cannot be read: what is after it cannot be placed either.
                        if (read == null || read.Any(m => m == null))
                        {
                            stop = true;
                            break;
                        }
                        messages = read;
                        anchor = (int)Number(record, "anchor");
                        break;
                    }
                    case "message":
                    {
                        var message = MessageJson.FromJson(record.Obj("message"));
                        if (message != null)
                            messages.Add(message);
                        break;
                    }
                    case "anchor":
                        anchor = (int)Number(record, "count", anchor);
                        break;
                    case "turn_start":
                    case "turn_end":
                        turnOpen = record.Str("type") == "turn_start";
                        if (turnOpen)
                            lastTurn = Math.Max(lastTurn, (int)Number(record, "turn"));
                        ready.Clear();
                        break;
                    case "tool_result":
                    {
                        var message = MessageJson.FromJson(record.Obj("message"));
                        if (message != null && message.ToolCallId.Length > 0)
                            ready[message.ToolCallId] = message;
                        break;
                    }
                    case "tasks":
                        if (!(record["tasks"] is JArray storedTasks))
                            break;
                        tasks = storedTasks.OfType<JObject>()
                            .Where(t => t.Str("id") != null && t.Str("subject") != null && AgentTask.TryParseStatus(t.Str("status"), out _))
                            .Select(t =>
                            {
                                AgentTask.TryParseStatus(t.Str("status"), out var status);
                                return new AgentTask { Id = t.Str("id"), Subject = t.Str("subject"), Description = t.Str("description") ?? "", Status = status };
                            })
                            .ToList();
                        nextTaskId = (int)Number(record, "next_id", nextTaskId);
                        break;
                    case "skill":
                        if (record.Str("name") is string name)
                        {
                            skills.Remove(name);
                            skills.Add(name);
                        }
                        break;
                    case "saved_output":
                        if (record.Str("path") is string path && record.Str("content") is string content)
                            outputs[path] = content;
                        break;
                    case "usage":
                        own.Add(UsageOf(record));
                        break;
                    case "subagent_usage":
                        subagents.Add(UsageOf(record));
                        break;
                    case "subagent":
                        // The subagent's session is not running any more: it is known, as ended.
                        if (record.Str("subagent_session_id") is string id)
                            links.Add(new SubagentLink { Id = id, Agent = record.Str("agent") ?? "", Description = record.Str("description") ?? "", Ended = true });
                        break;
                }
            }
            // The turn the process stopped during, and any call an ended turn left without a result.
            CloseInterruptedTurn(messages, ready);
            if (messages.Count == 0)
                return $"Stored session {sessionId} has no conversation.";

            // The images, from the store; one that is gone becomes a line of text in its place.
            foreach (var message in messages)
                for (int i = 0; i < message.ContentParts.Count; ++i)
                {
                    var part = message.ContentParts[i];
                    if (part.Type != ContentPartType.ArtifactId)
                        continue;
                    byte[] bytes;
                    try
                    {
                        bytes = await store.GetImageAsync(sessionId, part.ArtifactId, part.MimeType);
                    }
                    catch (Exception)
                    {
                        bytes = null;
                    }
                    if (bytes != null)
                    {
                        part.Type = ContentPartType.ImageBytes;
                        part.Bytes = bytes;
                        if (part.MimeType.Length == 0)
                            part.MimeType = "image/png";
                    }
                    else
                        message.ContentParts[i] = ContentPart.MakeText($"[Image no longer available: image_id={part.ArtifactId}]");
                }
            if (Started())
                return "The session started a turn while the stored one was being read.";

            // The conversation, with the current system prompt in place of the stored one.
            var system = _conversation.Count > 0 && _conversation[0].Role == MessageRole.System ? _conversation[0] : null;
            if (system != null && messages[0].Role == MessageRole.System)
                messages[0] = system;
            else if (system != null)
                messages.Insert(0, system);
            _sessionId = sessionId;
            _conversation = messages;
            AnchorCount = Math.Min(Math.Max(anchor, 0), messages.Count);
            _tasks = tasks;
            _nextTaskId = Math.Max(nextTaskId, tasks.Select(t => int.TryParse(t.Id, out int n) ? n + 1 : 1).DefaultIfEmpty(1).Max());
            _invokedSkills = skills;
            _links = links;
            foreach (var pair in outputs)
                SavedOutputsInternal[pair.Key] = pair.Value;
            _ownUsage = own;
            _subagentUsage = subagents;
            TurnSerial = lastTurn;
            // The workspace's instructions were given on the first turn; they are in the conversation.
            _startContextDone = messages.Any(m => m.Role != MessageRole.System);
            // A stored session without a header gets one with the snapshot.
            _headerWritten = header != null;
            ConversationRewritten = true;
            PersistConversation();
            if (turnOpen)
                Record("turn_end", new JObject { ["outcome"] = OutcomeName(TurnOutcome.Interrupted) });
            return null;
        }
    }
}
