using System.Collections.Generic;
using Common.Messaging;
using ProtoBuf;

namespace ForgeMasterCoopCompat.Net
{
    // Coop gives a message type its network number by hashing the type's full name, so these two names and the field numbers are
    // the format. Which player is asking is never part of a request: the server takes that from the connection.

    /// <summary>Player to server: forge or melt down one item.</summary>
    [ProtoContract]
    public sealed class FmcRequest : ICommand
    {
        [ProtoMember(1)] public int Protocol { get; set; }
        /// <summary>Random for every connection. Together with Number it marks a request that was already handled.</summary>
        [ProtoMember(2)] public long Session { get; set; }
        [ProtoMember(3)] public int Number { get; set; }
        /// <summary>True: the item is melted down. False: it is made.</summary>
        [ProtoMember(4)] public bool Smelt { get; set; }
        /// <summary>Coop's id of the smith: the player or a companion in the same party.</summary>
        [ProtoMember(5)] public string Smith { get; set; }
        [ProtoMember(6)] public string Item { get; set; }
        /// <summary>The quality, or empty.</summary>
        [ProtoMember(7)] public string Modifier { get; set; }
        /// <summary>What goes into the baggage (more than 0) or out of it (less than 0). Two lists in the same order.</summary>
        [ProtoMember(8)] public List<string> Materials { get; set; }
        [ProtoMember(9)] public List<int> Amounts { get; set; }
        [ProtoMember(10)] public int Stamina { get; set; }
        [ProtoMember(11)] public int Experience { get; set; }
    }

    /// <summary>
    /// Player to server: the mod's stamina and experience settings. The mod doesn't run on the server, and the server does the work of the game's own
    /// smithing tabs.
    /// </summary>
    [ProtoContract]
    public sealed class FmcSettings : ICommand
    {
        [ProtoMember(1)] public int Protocol { get; set; }
        [ProtoMember(2)] public bool EndlessPlayer { get; set; }
        [ProtoMember(3)] public bool EndlessCompanions { get; set; }
        [ProtoMember(4)] public float Cost { get; set; }
        /// <summary>Experience multipliers.</summary>
        [ProtoMember(5)] public float FreeBuild { get; set; }
        [ProtoMember(6)] public float Order { get; set; }
        [ProtoMember(7)] public float Smelt { get; set; }
        [ProtoMember(8)] public float Refine { get; set; }

        internal string Text()
        {
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, "endless stamina for the player {0}, for companions {1}, stamina cost x{2}; experience: weapons x{3}, orders x{4}, smelting x{5}, refining x{6}",
                EndlessPlayer ? "on" : "off", EndlessCompanions ? "on" : "off", Cost, FreeBuild, Order, Smelt, Refine);
        }
    }

    /// <summary>Server to the player who asked. By then the baggage and the stamina have been sent.</summary>
    [ProtoContract]
    public sealed class FmcReply : ICommand
    {
        [ProtoMember(1)] public int Protocol { get; set; }
        [ProtoMember(2)] public long Session { get; set; }
        [ProtoMember(3)] public int Number { get; set; }
        /// <summary>Empty when it was done, otherwise why not.</summary>
        [ProtoMember(4)] public string Problem { get; set; }
    }
}
