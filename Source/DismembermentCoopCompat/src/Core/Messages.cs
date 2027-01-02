using Common.Messaging;
using ProtoBuf;

namespace DismembermentCoopCompat.Net
{
    // Coop gives a message type its network number by hashing the type's full name, so these names and the field numbers are the
    // format. Coop only lets players join with the same version of this module, so both ends always agree on it.

    /// <summary>From the PC that owns a man to the others: what its copy of the mod decided to do to his body.</summary>
    [ProtoContract]
    public sealed class DccInjury : ICommand
    {
        [ProtoMember(1)] public int Protocol { get; set; }
        [ProtoMember(2)] public int Kind { get; set; }
        /// <summary>Coop's own id of the man, and of whoever struck him (may be empty).</summary>
        [ProtoMember(3)] public byte[] Man { get; set; }
        [ProtoMember(4)] public byte[] By { get; set; }
        /// <summary>He lives on without the limb. Otherwise the others wait until he is down on their screen too.</summary>
        [ProtoMember(5)] public bool Living { get; set; }
        /// <summary>The numbers of the cut, see Shapes.</summary>
        [ProtoMember(6)] public byte[] Data { get; set; }
    }

    /// <summary>
    /// Every player now and then: where their camera is and how far they want to see cuts. The mod leaves out what is far from the
    /// camera, and the PC that decides is usually not the one that looks. The token is random for each battle and identifies nobody.
    /// </summary>
    [ProtoContract]
    public sealed class DccView : ICommand
    {
        [ProtoMember(1)] public int Protocol { get; set; }
        [ProtoMember(2)] public long Token { get; set; }
        [ProtoMember(3)] public float X { get; set; }
        [ProtoMember(4)] public float Y { get; set; }
        [ProtoMember(5)] public float Z { get; set; }
        [ProtoMember(6)] public float Far { get; set; }
        [ProtoMember(7)] public float Near { get; set; }
    }
}
