using System.Runtime.CompilerServices;

// The .NET tests outside Unity (Dotnet/tests/AgentFramework.Core.Tests) reach the session's steps directly.
[assembly: InternalsVisibleTo("AgentFramework.Core.Tests")]
