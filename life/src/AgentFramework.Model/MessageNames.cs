namespace AgentFramework.Model
{
    /// <summary>The names of roles and host messages on the wire and in transcripts.</summary>
    public static class MessageNames
    {
        static readonly string[] RoleNames = { "system", "user", "assistant", "tool" };

        // As stored sessions and transcripts have them; CheckContext keeps the name it had when checks were hooks.
        static readonly string[] HostNames =
        {
            "", "host.context.checkpoint", "host.context.summary", "host.context.summary_request", "host.current_step", "host.output_limit",
            "host.tool_call_error", "host.empty_output_error", "host.interrupted", "host.queued_message", "host.stop_feedback",
            "host.hook_context", "host.rewind_summary", "host.skill_preload", "host.plan_mode", "host.task_notice", "host.tools_changed",
            "host.goal_continue", "host.instructions", "host.memory", "host.agent_report",
        };

        public const string Developer = "developer";

        public static string Role(MessageRole role)
        {
            int index = (int)role;
            return index >= 0 && index < RoleNames.Length ? RoleNames[index] : RoleNames[1];
        }

        public static bool TryParseRole(string name, out MessageRole role)
        {
            for (int i = 0; i < RoleNames.Length; ++i)
                if (string.Equals(name, RoleNames[i], System.StringComparison.OrdinalIgnoreCase))
                {
                    role = (MessageRole)i;
                    return true;
                }
            role = MessageRole.User;
            return false;
        }

        public static string Host(HostMessage kind)
        {
            int index = (int)kind;
            return index >= 0 && index < HostNames.Length ? HostNames[index] : HostNames[0];
        }

        public static HostMessage ParseHost(string name)
        {
            for (int i = 1; i < HostNames.Length; ++i)
                if (name == HostNames[i])
                    return (HostMessage)i;
            return HostMessage.None;
        }
    }
}
