using System.Collections.Generic;
using Common.Messaging;
using ProtoBuf;

namespace XorberaxCoopCompat.Net
{
    /// <summary>What a player asks for. The numbers are sent over the network, so they never change.</summary>
    public static class Ask
    {
        public const int Hello = 0, Open = 1, Close = 2, Deposit = 3, Withdraw = 4, Loan = 5, Repay = 6,
            Lecture = 7, LectureDone = 8, Stop = 9, Train = 10, Work = 11, News = 100;
    }

    public static class Answer
    {
        public const int Ok = 0, Refused = 1, WrongVersion = 2, Repeated = 3;
    }

    // Coop gives a message type its network number by hashing the type's full name, so these two names and the field
    // numbers are the format. Both sides use the same DLL. Who is asking is never part of a request: the server takes
    // that from the connection.

    /// <summary>Player to server.</summary>
    [ProtoContract]
    public sealed class XcRequest : ICommand
    {
        [ProtoMember(1)] public int Protocol { get; set; }
        /// <summary>Random for every connection. Together with Number it marks a request that was already handled.</summary>
        [ProtoMember(2)] public long Session { get; set; }
        [ProtoMember(3)] public int Number { get; set; }
        [ProtoMember(4)] public int Kind { get; set; }
        [ProtoMember(5)] public string Town { get; set; }
        [ProtoMember(6)] public int Amount { get; set; }
        /// <summary>The state of the account the player was looking at. 0 means no account and no loan.</summary>
        [ProtoMember(7)] public long Revision { get; set; }
        [ProtoMember(8)] public string Lecture { get; set; }
        [ProtoMember(9)] public List<string> People { get; set; }
    }

    /// <summary>Server to one player: the answer to a request, or news. Always carries everything that player may see.</summary>
    [ProtoContract]
    public sealed class XcReply : ICommand
    {
        [ProtoMember(1)] public int Protocol { get; set; }
        [ProtoMember(2)] public long Session { get; set; }
        [ProtoMember(3)] public int Number { get; set; }
        [ProtoMember(4)] public int Kind { get; set; }
        [ProtoMember(5)] public int Code { get; set; }
        [ProtoMember(6)] public List<string> Lines { get; set; }
        /// <summary>Shown in a window that has to be closed.</summary>
        [ProtoMember(7)] public string Alert { get; set; }
        [ProtoMember(8)] public string Rules { get; set; }
        [ProtoMember(9)] public List<XcAccount> Accounts { get; set; }
        [ProtoMember(10)] public List<string> Lectures { get; set; }
        [ProtoMember(11)] public string WorkTown { get; set; }
        [ProtoMember(12)] public double WorkAgain { get; set; }
        [ProtoMember(13)] public double TrainAgain { get; set; }
        /// <summary>The Ask number of what the player's party is busy with, or 0.</summary>
        [ProtoMember(14)] public int Busy { get; set; }
        [ProtoMember(15)] public string BusyTown { get; set; }
        [ProtoMember(16)] public int BusyHoursLeft { get; set; }
    }

    [ProtoContract]
    public sealed class XcAccount
    {
        [ProtoMember(1)] public string Town { get; set; }
        [ProtoMember(2)] public bool Open { get; set; }
        [ProtoMember(3)] public int Balance { get; set; }
        [ProtoMember(4)] public float Interest { get; set; }
        [ProtoMember(5)] public double LastInterest { get; set; }
        [ProtoMember(6)] public long Revision { get; set; }
        [ProtoMember(7)] public int Loan { get; set; }
        [ProtoMember(8)] public int Owed { get; set; }
        [ProtoMember(9)] public double LoanDue { get; set; }
        [ProtoMember(10)] public double Opened { get; set; }
    }
}
