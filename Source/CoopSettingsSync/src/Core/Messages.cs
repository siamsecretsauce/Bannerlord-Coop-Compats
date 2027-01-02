using System.Collections.Generic;
using Common.Messaging;
using ProtoBuf;

namespace CoopSettingsSync.Net
{
    // Coop gives a message type its network number by hashing the type's full name, so these names and the field numbers are the format.

    /// <summary>Player to server: please send the settings, unless they are still the ones with this stamp.</summary>
    [ProtoContract]
    public sealed class CssAsk : ICommand
    {
        [ProtoMember(1)] public int Protocol { get; set; }
        [ProtoMember(2)] public string Stamp { get; set; }
    }

    /// <summary>Server to player: all settings that are the same for everyone. Groups is empty when there are none.</summary>
    [ProtoContract]
    public sealed class CssSettings : ICommand
    {
        [ProtoMember(1)] public int Protocol { get; set; }
        [ProtoMember(2)] public string Stamp { get; set; }
        [ProtoMember(3)] public List<CssGroup> Groups { get; set; }
    }

    /// <summary>One settings file. Values are true, false, a number or a text, written the same way in every language.</summary>
    [ProtoContract]
    public sealed class CssGroup
    {
        /// <summary>"mcm" or "nh".</summary>
        [ProtoMember(1)] public string Kind { get; set; }
        [ProtoMember(2)] public string Id { get; set; }
        [ProtoMember(3)] public List<string> Keys { get; set; }
        [ProtoMember(4)] public List<string> Values { get; set; }
    }
}
