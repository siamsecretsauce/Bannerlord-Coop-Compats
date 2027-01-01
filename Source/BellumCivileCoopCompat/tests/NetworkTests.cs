using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Autofac;
using Common.Messaging;
using Common.Network;
using Common.Util;
using GameInterface.Services.Players;
using GameInterface.Services.Players.Data;
using HarmonyLib;
using LiteNetLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;

/// <summary>Two machines in one process: a server and Anna's PC, joined by Coop's serializer, packets, broker and player registry.</summary>
static class Two
{
    public static Kingdom Realm;
    public static Hero Anna, Bert, Crown, Lord;
    public static NetPeer AnnaPeer, BertPeer, ServerPeer;
    static object _serverHandler, _pcHandler;
    public static int Handlers => (_serverHandler != null ? 1 : 0) + (_pcHandler != null ? 1 : 0);
    public static readonly List<string> Told = new();
    public static Dictionary<string, CampaignBehaviorBase> Behaviours;

    public static bool Listen(InformationMessage message) { Told.Add(message.Information); return false; }

    public static bool Healthy(ref bool __result) => __result = false;

    public static void Start(params string[] behaviours)
    {
        Setup.Modules();
        var module = ServerTests.Boot_();
        Tests.Call(Tests.Mod("SubModule"), "Setup");
        World.Create();
        new Harmony("tests").Patch(AccessTools.Method(typeof(InformationManager), "DisplayMessage"), prefix: new HarmonyMethod(typeof(Two), nameof(Listen)) { priority = int.MaxValue });

        new Harmony("tests").Patch(AccessTools.PropertyGetter(typeof(Hero), nameof(Hero.IsWounded)), prefix: new HarmonyMethod(typeof(Two), nameof(Healthy)));
        Realm = World.MakeKingdom("realm");
        World.Lists(Realm);
        Crown = Head("crown", 5); Anna = Head("anna", 3); Bert = Head("bert", 3); Lord = Head("lord", 4);
        World.Set(Realm, "_rulingClan", Crown.Clan);
        World.Set(Anna.Clan, "IsMinorFaction", true); World.Set(Bert.Clan, "IsMinorFaction", true);   // as Coop's players are
        World.MakeParty(Anna); World.MakeParty(Bert); World.MakeParty(Lord);
        var objects = World.Lists(World.New<CampaignObjectManager>());
        World.Set(objects, "_aliveHeroes", new MBList<Hero> { Crown, Anna, Bert, Lord });
        World.Set(objects, "_clans", new MBList<Clan>(Realm.Clans));
        World.Set(objects, "_kingdoms", new MBList<Kingdom> { Realm });
        World.Set(World.Realm, "CampaignObjectManager", objects);
        World.Set(World.Realm, "_characters", new MBReadOnlyList<CharacterObject>(new List<CharacterObject> { Crown.CharacterObject, Anna.CharacterObject, Bert.CharacterObject, Lord.CharacterObject }));
        Behaviours = World.Behaviours(behaviours);

        World.Host = World.MakeMachine(true);
        World.Pc = World.MakeMachine(false);
        World.Me = Anna;
        World.On(World.Host);
        AnnaPeer = Join(Anna); BertPeer = Join(Bert); ServerPeer = World.MakePeer(null);
        // As Coop finds and builds them: by namespace, from its container.
        _serverHandler = Build("Coop.Core.Server", World.Host);
        _pcHandler = Build("Coop.Core.Client", World.Pc);
    }

    static Hero Head(string id, int tier)
    {
        var clan = World.MakeClan(id + "_clan", Realm, 100);
        World.Lists(clan);
        World.Set(clan, "Name", new TaleWorlds.Localization.TextObject(id + " house"));
        World.Set(clan, "_tier", tier);
        var hero = World.MakeHero(id, clan, 50000);
        World.Set(clan, "_leader", hero);
        World.Set(clan, "_aliveLordsCache", new MBList<Hero> { hero });
        World.Set(clan, "_heroesCache", new MBList<Hero> { hero });
        ((MBList<Clan>)World.Get(Realm, "_clans")).Add(clan);
        return hero;
    }

    static NetPeer Join(Hero hero)
    {
        var player = new Player(hero.StringId, "Hero_" + hero.StringId, "MobileParty_party_" + hero.StringId, "Clan_" + hero.Clan.StringId, "");
        if (!World.Host.Players.AddPlayer(player)) throw new Exception("player not accepted");
        return World.MakePeer(player);
    }

    static object Build(string space, World.Machine machine)
    {
        var type = new InterfaceCollectorProbe().Find(space);
        World.On(machine);
        var constructor = type.GetConstructors().Single();
        return constructor.Invoke(constructor.GetParameters().Select(p => p.ParameterType == typeof(IMessageBroker) ? MessageBroker.Instance : machine.Container.Resolve(p.ParameterType)).ToArray());
    }

    sealed class InterfaceCollectorProbe
    {
        // Coop's own search, filtered to this module.
        public Type Find(string space) => Common.Extensions.ReflectionExtensions.GetDomainTypes(AppDomain.CurrentDomain, space)
            .Single(t => typeof(IHandler).IsAssignableFrom(t) && !t.IsAbstract && t.Assembly.GetName().Name == "BellumCivile.CoopCompat.Community.Net");
    }

    public static void On(World.Machine machine)
    {
        World.On(machine);
        Tests.Mod("Agency").GetProperty("Channel").SetValue(null, machine == World.Host ? _serverHandler : machine == World.Pc ? _pcHandler : null);
    }

    static void Work() => Tests.Call(Tests.Mod("Agency"), "Tick");

    /// <summary>What Anna's PC sent goes to the server, which acts on it, and back.</summary>
    public static int Exchange(NetPeer sender = null)
    {
        int count = World.Deliver(World.Pc, World.Host, sender ?? AnnaPeer);
        On(World.Host);
        Work();
        World.Deliver(World.Host, World.Pc, ServerPeer, to => to == AnnaPeer);
        On(World.Pc);
        Work();
        return count;
    }

    public static bool Send(string kind, params string[] args) => (bool)Tests.Call(Tests.Mod("Agency"), "ToServer", kind, args);
}

static class NetworkTests
{
    public static void Run(string[] _)
    {
        Two.Start("FactionManagerBehavior");
        Tests.Check("Coop's own search finds one handler for each side", Two.Handlers == 2);
        Two.On(World.Pc);
        Tests.Check("a request leaves the PC", Two.Send("echo", "hello", "äöü", "") && World.Pc.Outbox.Count == 1);
        Two.Exchange();
        var heard = (List<string>)Tests.Static(Tests.Mod("Agency"), "Recent");
        Tests.Check("the server knows who sent it", heard.Contains("from anna: echo hello|äöü|"), string.Join(" / ", heard));
        Tests.Check("the answer comes back to that player", heard.Contains("echo anna|hello|äöü|"), string.Join(" / ", heard));

        Two.On(World.Pc);
        Two.Send("echo", "x");
        Two.Exchange(World.MakePeer(null));
        Tests.Check("a stranger's request is refused", Tests.Logged.Any(l => l.Contains("from an unknown sender")), Tests.Logged.Last());

        // A whole behaviour's state, as the server sends it each day.
        Two.On(World.Host);
        var factions = Two.Behaviours["FactionManagerBehavior"];
        var faction = Activator.CreateInstance(Tests.T("BellumCivile.FactionObject"), "The Plot", Two.Realm, Two.Lord.Clan, Enum.Parse(Tests.T("BellumCivile.FactionType"), "Independence"));
        ((System.Collections.IList)World.Get(factions, "_activeFactions")).Add(faction);
        var mirror = Tests.Mod("StateMirror");
        var bytes = (byte[])Tests.Call(mirror, "Encode", factions);
        ((System.Collections.IList)World.Get(factions, "_activeFactions")).Clear();
        var text = Convert.ToBase64String(bytes);
        var ok = (bool)Tests.Call(Tests.Mod("Agency"), "ToPlayer", Two.Anna, "state", new[] { "BellumCivile.Behaviors.FactionManagerBehavior", "1", "0", "1", text });
        World.Deliver(World.Host, World.Pc, Two.ServerPeer, to => to == Two.AnnaPeer);
        Two.On(World.Pc);
        Tests.Call(Tests.Mod("Agency"), "Tick");
        var list = (System.Collections.IList)World.Get(factions, "_activeFactions");
        Tests.Check("the server's factions appear on the player's PC", ok && list.Count == 1 && ReferenceEquals(Tests.T("BellumCivile.FactionObject").GetProperty("Leader").GetValue(list[0]), Two.Lord.Clan), string.Join(" | ", Tests.Logged.Skip(Tests.Logged.Count - 3)));

        // Coop compares these when a player joins.
        var names = GameInterface.Services.Kingdoms.KingdomDecisionTypeRegistry.GetTypeNames();
        Tests.Check("Bellum's six kinds of votes are registered with Coop", names.Count(n => n.Contains("BellumCivile")) == 6, string.Join(", ", names));
    }
}
