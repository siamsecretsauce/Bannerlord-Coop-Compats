using System.Collections.Generic;
using Common.Messaging;
using ProtoBuf;

namespace UsefulCompanionsCoopCompat.Net
{
    /// <summary>What a player's PC asks for, and News, which the server sends by itself. Sent over the network, so the numbers never change.</summary>
    public static class Ask
    {
        public const int Hello = 0, Orders = 1, Reset = 2, News = 100;
    }

    public static class Answer
    {
        public const int Ok = 0, Refused = 1, WrongVersion = 2, Repeated = 3;
    }

    /// <summary>Why the quartermaster bought nothing, or less than wanted.</summary>
    public static class Short
    {
        public const int No = 0, Funds = 1, Room = 2, Stock = 3, Nobody = 4;
    }

    // Coop gives a message type its network number by hashing the type's full name, so these two names and the field numbers are
    // the format. Who is asking is never part of a request: the server takes that from the connection.

    /// <summary>Player to server.</summary>
    [ProtoContract]
    public sealed class UccRequest : ICommand
    {
        [ProtoMember(1)] public int Protocol { get; set; }
        /// <summary>Random for every connection. Together with Number it marks a request that was already handled.</summary>
        [ProtoMember(2)] public long Session { get; set; }
        [ProtoMember(3)] public int Number { get; set; }
        [ProtoMember(4)] public int Kind { get; set; }
        [ProtoMember(5)] public bool Active { get; set; }
        [ProtoMember(6)] public int Days { get; set; }
        [ProtoMember(7)] public int Percent { get; set; }
        [ProtoMember(8)] public bool Morale { get; set; }
        /// <summary>Coop's id of the companion whose points are to be reset.</summary>
        [ProtoMember(9)] public string Hero { get; set; }
    }

    /// <summary>Server to one player: an answer or news. Always carries the quartermaster's orders as the server has them.</summary>
    [ProtoContract]
    public sealed class UccReply : ICommand
    {
        [ProtoMember(1)] public int Protocol { get; set; }
        [ProtoMember(2)] public long Session { get; set; }
        [ProtoMember(3)] public int Number { get; set; }
        [ProtoMember(4)] public int Kind { get; set; }
        [ProtoMember(5)] public int Code { get; set; }
        [ProtoMember(6)] public bool Active { get; set; }
        [ProtoMember(7)] public int Days { get; set; }
        [ProtoMember(8)] public int Percent { get; set; }
        [ProtoMember(9)] public bool Morale { get; set; }
        [ProtoMember(10)] public string Text { get; set; }
        /// <summary>The bought food: item ids and amounts, in the same order.</summary>
        [ProtoMember(11)] public List<string> Items { get; set; }
        [ProtoMember(12)] public List<int> Amounts { get; set; }
        [ProtoMember(13)] public int Cost { get; set; }
        [ProtoMember(14)] public int Short { get; set; }
        /// <summary>False when the host switched the quartermaster off.</summary>
        [ProtoMember(15)] public bool Shops { get; set; }
    }
}
