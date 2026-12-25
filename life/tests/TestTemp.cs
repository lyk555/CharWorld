using System;
using System.IO;
using NUnit.Framework;

// Compiled into every test project (tests/Directory.Build.props). Outside any namespace, so the fixture below covers the whole
// test assembly and every test can call TestTemp without a using.

/// <summary>
/// The only place tests put files on disk: a folder of this run's own under %TEMP%\gg-tests\&lt;assembly&gt;, removed when the run ends.
/// The temporary folder is on C:, and tests that left their folders behind once filled it (the harbour's store is over two
/// gigabytes a run).
/// </summary>
public static class TestTemp
{
    /// <summary>Every test assembly's runs.</summary>
    public static readonly string Root = Path.Combine(Path.GetTempPath(), "gg-tests");

    /// <summary>This run's folder: removed when the run ends.</summary>
    public static readonly string Run = Path.Combine(Root, typeof(TestTemp).Assembly.GetName().Name,
        $"run-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");

    /// <summary>A new empty folder in this run's folder.</summary>
    public static string Folder(string name = "folder")
    {
        string path = Path.Combine(Run, $"{name}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>A path for a new file in this run's folder (the file is not made).</summary>
    public static string File(string name, string extension)
    {
        Directory.CreateDirectory(Run);
        return Path.Combine(Run, $"{name}-{Guid.NewGuid():N}{extension}");
    }

    internal static void Remove(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
        catch (IOException e) { TestContext.Progress.WriteLine($"Could not remove {dir}: {e.Message}"); }
        catch (UnauthorizedAccessException e) { TestContext.Progress.WriteLine($"Could not remove {dir}: {e.Message}"); }
    }
}

/// <summary>
/// Removes this run's folder when the run ends. Runs that were stopped or crashed leave theirs; a later run of any test assembly
/// removes those once they are a day old (younger ones may belong to a run still going).
/// </summary>
[SetUpFixture]
public sealed class TestTempCleanup
{
    [OneTimeSetUp]
    public void RemoveLeftOvers()
    {
        if (!Directory.Exists(TestTemp.Root))
            return;
        var old = DateTime.Now.AddDays(-1);
        foreach (string assembly in Directory.GetDirectories(TestTemp.Root))
            foreach (string run in Directory.GetDirectories(assembly, "run-*"))
                if (Directory.GetLastWriteTime(run) < old)
                    TestTemp.Remove(run);
    }

    [OneTimeTearDown]
    public void RemoveThisRun() => TestTemp.Remove(TestTemp.Run);
}
