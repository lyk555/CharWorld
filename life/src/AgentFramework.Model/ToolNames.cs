using System.Text;

namespace AgentFramework.Model
{
    static class ToolNames
    {
        /// <summary>
        /// Tool names as the services take them (^[a-zA-Z0-9_-]+$), which rejects names like "scene.execute": any other character
        /// becomes '_'. The provider maps the names in a reply back to the registered ones.
        /// </summary>
        public static string Sanitize(string name)
        {
            var result = new StringBuilder(name?.Length ?? 0);
            foreach (char c in name ?? "")
                result.Append((c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_' || c == '-' ? c : '_');
            return result.ToString();
        }
    }
}
