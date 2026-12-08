using System.Diagnostics;
using ObsScript;

namespace ObsScript.App;

/// <summary>Environment variables passed to PowerShell and Open/.bat steps.</summary>
internal static class ServiceEnvironment
{
    public static Func<string?> LastRecording { get; set; } = () => null;

    public static Dictionary<string, string> Build(ServiceLine? line, LineOption option)
    {
        var index = -1;
        // Index is 1-based position in the order list, counting Begin if shown.
        if (line is not null)
        {
            index = line.Index;
        }

        return new Dictionary<string, string>
        {
            ["OBSSCRIPT_ITEM"] = line?.Text ?? string.Empty,
            ["OBSSCRIPT_OPTION"] = option.ToString(),
            ["OBSSCRIPT_TRIGGER"] = line?.Trigger?.Word ?? string.Empty,
            ["OBSSCRIPT_INDEX"] = index < 0 ? string.Empty : (index + 1).ToString(),
            ["OBSSCRIPT_DATE"] = DateTime.Now.ToString("yyyy-MM-dd"),
            ["OBSSCRIPT_LAST_RECORDING"] = LastRecording() ?? string.Empty
        };
    }

    public static void Apply(System.Collections.Specialized.StringDictionary env, ServiceLine? line, LineOption option)
    {
        foreach (var pair in Build(line, option))
        {
            env[pair.Key] = pair.Value;
        }
    }

    public static void Apply(IDictionary<string, string?> env, ServiceLine? line, LineOption option)
    {
        foreach (var pair in Build(line, option))
        {
            env[pair.Key] = pair.Value;
        }
    }
}
