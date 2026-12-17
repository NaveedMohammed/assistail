using System.Runtime.CompilerServices;

// Tests share process-wide state (environment variables, the app's data folder): run them one at a time.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

namespace Assistail.Tests;

/// <summary>Points the app's data folder at a temp folder before any app code runs, so tests never touch real settings.</summary>
internal static class TestEnv
{
    public static readonly string DataDir = Path.Combine(Path.GetTempPath(), "assistail-tests-" + Guid.NewGuid().ToString("N")[..8]);

    [ModuleInitializer]
    internal static void Init()
    {
        Directory.CreateDirectory(DataDir);
        Environment.SetEnvironmentVariable("ASSISTAIL_DATA_DIR", DataDir);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(DataDir, true); } catch { } };
    }

    /// <summary>The usage pack's folder, emptied.</summary>
    public static string CleanUsageFolder()
    {
        string f = Usage.StatusLineBridge.Folder;
        if (Directory.Exists(f)) Directory.Delete(f, true);
        Directory.CreateDirectory(f);
        return f;
    }
}

/// <summary>A temp Claude Code config folder (CLAUDE_CONFIG_DIR) for one test; restored and deleted on dispose.</summary>
internal sealed class ClaudeConfig : IDisposable
{
    private readonly string? _old = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
    public string Dir { get; } = Path.Combine(Path.GetTempPath(), "assistail-claude-" + Guid.NewGuid().ToString("N")[..8]);
    public string Settings => Path.Combine(Dir, "settings.json");

    public ClaudeConfig()
    {
        Directory.CreateDirectory(Dir);
        Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", Dir);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", _old);
        try { Directory.Delete(Dir, true); } catch { }
    }
}
