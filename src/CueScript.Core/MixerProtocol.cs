using System.Globalization;
using System.Text.Json.Serialization;

namespace CueScript;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MixerAction
{
    MuteChannel,
    UnmuteChannel,
    SetChannelLevel,
    FadeChannel,
    SetMasterLevel,
    MuteGroupOn,
    MuteGroupOff,
    LoadShow,
    LoadSnapshot
}

/// <summary>
/// Soundcraft Ui12/16/24R websocket text protocol, as documented by the MIT
/// soundcraft-ui-connection project. Outgoing frames are prefixed with "3:::".
/// Keep-alive is "3:::ALIVE" about once a second.
/// Untested on a real Ui16.
/// </summary>
public static class MixerProtocol
{
    public const string UntestedNote = "Untested on a real Ui16.";

    /// <summary>Port 80 is omitted so the URL stays <c>ws://ip</c>.</summary>
    public static string WebSocketUrl(string ip, int port = MixerSettings.DefaultPort)
    {
        var host = ip.Trim();
        if (port is > 0 and <= 65535 && port != MixerSettings.DefaultPort)
        {
            return "ws://" + host + ":" + port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return "ws://" + host;
    }

    public static string Frame(string message) => "3:::" + message;

    public const string KeepAlive = "3:::ALIVE";

    /// <summary>Channel numbers in the UI are 1-based. The protocol is 0-based (input 1 = i.0).</summary>
    public static int ToProtocolIndex(int channelNumber)
    {
        if (channelNumber < 1)
        {
            throw new InvalidOperationException("Mixer channel must be 1 or higher.");
        }

        return channelNumber - 1;
    }

    public static string Mute(int channelNumber, bool muted) =>
        "SETD^i." + ToProtocolIndex(channelNumber) + ".mute^" + (muted ? "1" : "0");

    public static string ChannelLevel(int channelNumber, double level) =>
        "SETD^i." + ToProtocolIndex(channelNumber) + ".mix^" + FormatLevel(level);

    public static string MasterLevel(double level) =>
        "SETD^m.mix^" + FormatLevel(level);

    /// <summary>
    /// Mute groups 1-6 are bits 0-5 of mgmask. Turning one group on or off
    /// without reading the current mask replaces the whole mask, so this
    /// builds the mask for that one group only. Read-modify-write is done
    /// at run time when the mixer reports mgmask.
    /// </summary>
    public static int MuteGroupBit(int group)
    {
        if (group < 1 || group > 6)
        {
            throw new InvalidOperationException("Mute group must be 1 to 6.");
        }

        return 1 << (group - 1);
    }

    public static int ApplyMuteGroup(int currentMask, int group, bool on)
    {
        var bit = MuteGroupBit(group);
        return on ? currentMask | bit : currentMask & ~bit;
    }

    public static string MuteGroupMask(int mask) =>
        "SETD^mgmask^" + mask.ToString(CultureInfo.InvariantCulture);

    public static string LoadShow(string show) => "LOADSHOW^" + (show ?? string.Empty).Trim();

    public static string LoadSnapshot(string show, string snapshot) =>
        "LOADSNAPSHOT^" + (show ?? string.Empty).Trim() + "^" + (snapshot ?? string.Empty).Trim();

    public static string FormatLevel(double level)
    {
        var clamped = Math.Clamp(level, 0, 1);
        return clamped.ToString("0.###", CultureInfo.InvariantCulture);
    }

    public static IReadOnlyList<double> FadeLevels(double from, double to, int steps)
    {
        steps = Math.Max(1, steps);
        var levels = new List<double>(steps);
        for (var i = 1; i <= steps; i++)
        {
            var t = (double)i / steps;
            levels.Add(Math.Clamp(from + ((to - from) * t), 0, 1));
        }

        return levels;
    }

    public static string Describe(ActionStep step)
    {
        return step.MixerAction switch
        {
            MixerAction.MuteChannel => "Mixer: mute channel " + step.MixerChannel,
            MixerAction.UnmuteChannel => "Mixer: unmute channel " + step.MixerChannel,
            MixerAction.SetChannelLevel => "Mixer: channel " + step.MixerChannel + " level " + FormatLevel(step.MixerLevel),
            MixerAction.FadeChannel => "Mixer: fade channel " + step.MixerChannel + " to " + FormatLevel(step.MixerLevel)
                + " over " + step.Seconds.ToString("0.###", CultureInfo.InvariantCulture) + "s",
            MixerAction.SetMasterLevel => "Mixer: master level " + FormatLevel(step.MixerLevel),
            MixerAction.MuteGroupOn => "Mixer: mute group " + step.MixerMuteGroup + " on",
            MixerAction.MuteGroupOff => "Mixer: mute group " + step.MixerMuteGroup + " off",
            MixerAction.LoadShow => "Mixer: load show “" + (step.MixerShow ?? "") + "”",
            MixerAction.LoadSnapshot => "Mixer: load snapshot “" + (step.MixerSnapshot ?? "") + "” in show “" + (step.MixerShow ?? "") + "”",
            _ => "Mixer"
        };
    }
}
