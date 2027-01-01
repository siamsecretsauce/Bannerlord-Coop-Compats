using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Autofac;
using Common;
using Common.Messaging;
using Common.Network;
using Common.PacketHandlers;
using Common.Serialization;
using GameInterface;
using GameInterface.Policies;
using GameInterface.Services.ObjectManager;
using GameInterface.Services.Players;
using GameInterface.Services.Players.Data;
using HarmonyLib;
using LiteNetLib;
using MCM.Abstractions;
using MCM.Abstractions.Base;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.TournamentGames;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;

/// <summary>Stand-in for an interface whose real class needs a network or a running game.</summary>
class Fake : DispatchProxy
{
    Func<MethodInfo, object[], object> _answer;

    protected override object Invoke(MethodInfo method, object[] arguments)
    {
        object result = _answer(method, arguments);
        return result == null && method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : result;
    }

    public static T Of<T>(Func<MethodInfo, object[], object> answer) where T : class
    {
        T fake = DispatchProxy.Create<T, Fake>();
        ((Fake)(object)fake)._answer = answer;
        return fake;
    }
}

/// <summary>Gives Xorberax's settings object to the mod, as MCM does in the game.</summary>
class TestSettings : BaseSettingsProvider
{
    readonly Dictionary<string, BaseSettings> _known = new();
    public void Add(BaseSettings settings) => _known[settings.Id] = settings;
    public override BaseSettings GetSettings(string id) => _known.TryGetValue(id, out var found) ? found : null;
    public override IEnumerable<SettingsDefinition> SettingsDefinitions => Enumerable.Empty<SettingsDefinition>();
    public override void SaveSettings(BaseSettings settings) { }
    public override void ResetSettings(BaseSettings settings) { }
    public override void OverrideSettings(BaseSettings settings) { }
    public override IEnumerable<ISettingsPreset> GetPresets(string id) => Enumerable.Empty<ISettingsPreset>();
    public override IEnumerable<UnavailableSetting> GetUnavailableSettings() => Enumerable.Empty<UnavailableSetting>();
    public override IEnumerable<SettingSnapshot> SaveAvailableSnapshots() => Enumerable.Empty<SettingSnapshot>();
    public override IEnumerable<BaseSettings> LoadAvailableSnapshots(IEnumerable<SettingSnapshot> snapshots) => Enumerable.Empty<BaseSettings>();
}

/// <summary>
/// One campaign made of the game's own objects, and two Coop sessions around it: a server and a player's PC.
/// Real: heroes, towns, rosters, gold actions, Coop's patches on them, its player registry, crime service, broker, serializer and
/// packet handler. Not real: the socket (bytes go through a list), the object registry (a dictionary) and the menus on screen.
/// </summary>
static class World
{
    public const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    public static T New<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

    public static FieldInfo Field(Type type, string name)
    {
        for (Type t = type; t != null; t = t.BaseType)
        {
            FieldInfo field = t.GetField(name, Any | BindingFlags.DeclaredOnly) ?? t.GetField("<" + name + ">k__BackingField", Any | BindingFlags.DeclaredOnly);
            if (field != null) return field;
        }
        throw new Exception("no field " + type.Name + "." + name);
    }

    public static void Set(object target, string name, object value) => Field(target as Type ?? target.GetType(), name).SetValue(target is Type ? null : target, value);
    public static object Get(object target, string name) => Field(target as Type ?? target.GetType(), name).GetValue(target is Type ? null : target);

    // ---- campaign

    public static Campaign Realm;
    public static readonly Dictionary<string, object> Registry = new();
    public static readonly Dictionary<Hero, List<string>> Learned = new();
    public static readonly List<string> Relations = new();
    static long _hourTicks;

    public static void Create()
    {
        // The game counts 10 ticks per millisecond and 24 hours per day.
        foreach (var (name, value) in new (string, long)[]
        {
            ("TimeTicksPerMillisecond", 10), ("TimeTicksPerSecond", 10000), ("TimeTicksPerMinute", 600000), ("TimeTicksPerHour", 36000000), ("TimeTicksPerDay", 864000000),
            ("TimeTicksPerWeek", 6048000000), ("TimeTicksPerSeason", 18144000000), ("TimeTicksPerYear", 72576000000),
            ("SunRise", 6), ("SunSet", 22), ("MillisecondInSecond", 1000), ("SecondsInMinute", 60), ("MinutesInHour", 60), ("HoursInDay", 24), ("DaysInWeek", 7), ("WeeksInSeason", 3), ("SeasonsInYear", 4)
        })
        {
            FieldInfo field = Field(typeof(CampaignTime), name);
            field.SetValue(null, Convert.ChangeType(value, field.FieldType));
        }
        _hourTicks = 36000000;

        Realm = New<Campaign>();
        Set(typeof(Campaign), "Current", Realm);
        var game = New<Game>();
        Set(typeof(Game), "_current", game);
        Set(game, "RandomGenerator", new MBFastRandom(42));
        Set(Realm, "CurrentGame", game);
        Type tracker = typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.MapTimeTracker");
        Set(Realm, "MapTimeTracker", Activator.CreateInstance(tracker, Any, null, new object[] { CampaignTime.Days(1000) + CampaignTime.Hours(10) }, null));
        Set(Realm, "CampaignEventDispatcher", Activator.CreateInstance(typeof(CampaignEventDispatcher), Any, null, new object[] { new CampaignEventReceiver[0] }, null));
        var models = New<GameModels>();
        Set(models, "DiplomacyModel", New<DefaultDiplomacyModel>());
        Set(models, "CrimeModel", New<DefaultCrimeModel>());
        Set(Realm, "_gameModels", models);
        Set(Realm, "PlayerCaptivity", New<PlayerCaptivity>());
        Set(Realm, "FactionManager", Activator.CreateInstance(typeof(FactionManager), true));
        var tournaments = Fake.Of<ITournamentManager>((m, a) => null);
        Set(Realm, "TournamentManager", tournaments);

        MBObjectManager.Init();
        MBObjectManager.Instance.RegisterType<Settlement>("Settlement", "Settlements", 4u);
        var skills = new MBList<SkillObject>();
        foreach (string id in new[] { "OneHanded", "Riding", "Trade", "Bow", "Steward" })
        {
            var skill = new SkillObject(id);
            Set(skill, "_name", new TextObject(id));
            skills.Add(skill);
        }
        Set(Realm, "AllSkills", new MBReadOnlyList<SkillObject>(skills));
        var defaults = New<DefaultSkills>();
        foreach (FieldInfo field in typeof(DefaultSkills).GetFields(Any).Where(f => f.FieldType == typeof(SkillObject))) field.SetValue(defaults, new SkillObject(field.Name));
        Set(game, "DefaultSkills", defaults);
    }

    public static void Pass(double hours)
    {
        object tracker = Get(Realm, "MapTimeTracker");
        Set(tracker, "_numTicks", (long)Get(tracker, "_numTicks") + (long)(hours * _hourTicks));
    }

    static uint _numbers = 1000;
    static void Number(MBObjectBase thing) => Set(thing, "Id", new MBGUID(_numbers++));

    public static Kingdom MakeKingdom(string id)
    {
        var kingdom = New<Kingdom>();
        kingdom.StringId = id;
        Number(kingdom);
        Set(kingdom, "Name", new TextObject(id));
        Registry["Kingdom_" + id] = kingdom;
        return kingdom;
    }

    public static Clan MakeClan(string id, Kingdom kingdom, float renown)
    {
        var clan = New<Clan>();
        clan.StringId = id;
        Number(clan);
        Set(clan, "_kingdom", kingdom);
        clan.Renown = renown;
        Registry["Clan_" + id] = clan;
        return clan;
    }

    public static Settlement MakeTown(string id, Kingdom owner, float prosperity, bool village = false)
    {
        var place = New<Settlement>();
        place.StringId = id;
        Set(place, "_name", new TextObject(id));
        Set(place, "_notablesCache", new MBList<Hero>());
        var party = New<PartyBase>();
        Set(party, "Settlement", place);
        Set(party, "ItemRoster", new ItemRoster());
        Set(place, "Party", party);
        SettlementComponent component;
        if (village)
        {
            var v = New<Village>();
            place.Village = v;
            component = v;
        }
        else
        {
            var t = New<Town>();
            place.Town = t;
            Set(t, "_ownerClan", MakeClan("owner_" + id, owner, 100));
            t.Prosperity = prosperity;
            component = t;
        }
        Set(component, "_owner", party);
        Set(place, "SettlementComponent", component);
        MBObjectManager.Instance.RegisterObject(place);
        return place;
    }

    public static Hero MakeHero(string id, Clan clan, int gold)
    {
        var hero = New<Hero>();
        hero.StringId = id;
        Set(hero, "_name", new TextObject(id));
        Set(hero, "_firstName", new TextObject(id));
        Set(hero, "_clan", clan);
        Set(hero, "_heroState", Hero.CharacterStates.Active);
        Set(hero, "_gold", gold);
        var character = New<CharacterObject>();
        character.StringId = id;
        Set(character, "_heroObject", hero);
        Set(character, "_basicName", new TextObject(id));
        Set(hero, "_characterObject", character);
        Registry["Hero_" + id] = hero;
        return hero;
    }

    public static MobileParty MakeParty(Hero leader, params Hero[] companions)
    {
        var party = New<MobileParty>();
        party.StringId = "party_" + leader.StringId;
        var own = New<PartyBase>();
        Set(own, "MobileParty", party);
        Set(own, "ItemRoster", new ItemRoster());
        Set(own, "MemberRoster", TroopRoster.CreateDummyTroopRoster());
        Set(party, "Party", own);
        foreach (Hero hero in new[] { leader }.Concat(companions))
        {
            party.MemberRoster.AddToCounts(hero.CharacterObject, 1);
            Set(hero, "_partyBelongedTo", party);
        }
        Registry["MobileParty_" + party.StringId] = party;
        return party;
    }

    public static CharacterObject MakeTroop(string id)
    {
        var troop = New<CharacterObject>();
        troop.StringId = id;
        Set(troop, "_basicName", new TextObject(id));
        Set(troop, "_occupation", Occupation.Soldier);
        return troop;
    }

    public static void Place(Hero hero, Settlement place) => Set(hero.PartyBelongedTo, "_currentSettlement", place);

    // ---- Coop

    public sealed class Machine
    {
        public bool Server;
        public IContainer Container;
        public PlayerManager Players;
        public readonly Queue<(NetPeer To, byte[] Data)> Outbox = new();
    }

    public static Machine Host, Pc;
    public static readonly List<Type> Sent = new();

    public static Machine MakeMachine(bool server)
    {
        var machine = new Machine { Server = server };
        ModInformation.IsServer = server;
        var objects = Fake.Of<IObjectManager>((method, a) =>
        {
            if (method.Name.StartsWith("TryGetObject") && a[0] is string id)
            {
                // As in Coop, an id may come without its type in front.
                Type wanted = method.GetGenericArguments()[0];
                a[1] = Registry.TryGetValue(wanted.Name + "_" + id, out var found) || Registry.TryGetValue(id, out found) ? found : null;
                return a[1] != null;
            }
            if (method.Name.StartsWith("TryGetId"))
            {
                a[1] = Registry.Where(r => ReferenceEquals(r.Value, a[0])).Select(r => r.Key).FirstOrDefault();
                return a[1] != null;
            }
            return null;
        });
        var serializer = new ProtoBufSerializer(new SerializableTypeMapper());
        machine.Players = new PlayerManager(Serilog.Core.Logger.None, objects, null, MessageBroker.Instance);
        var network = Fake.Of<INetwork>((method, a) =>
        {
            // Coop's own packing. Everything else about sending is the socket's work.
            if (method.Name == "Send" && a[1] is IMessage one) Pack(machine, (NetPeer)a[0], one, serializer);
            if (method.Name == "SendAll" && a[0] is IMessage all) Pack(machine, null, all, serializer);
            return null;
        });
        var builder = new ContainerBuilder();
        builder.RegisterInstance(objects).As<IObjectManager>();
        builder.RegisterInstance(Fake.Of<ISyncPolicy>((m, a) => false)).As<ISyncPolicy>();
        builder.RegisterInstance(network).As<INetwork>();
        builder.RegisterInstance(machine.Players).As<IPlayerManager>();
        builder.RegisterInstance(new SerializableTypeMapper()).As<ISerializableTypeMapper>();
        builder.RegisterInstance<ICommonSerializer>(serializer);
        Assembly coop = typeof(ContainerProvider).Assembly;
        builder.RegisterType(coop.GetType("GameInterface.Services.Crime.CrimeRatingService", true)).As(coop.GetType("GameInterface.Services.Crime.ICrimeRatingService", true)).SingleInstance();
        machine.Container = builder.Build();
        return machine;
    }


    static void Pack(Machine from, NetPeer to, IMessage message, ICommonSerializer serializer)
    {
        Sent.Add(message.GetType());
        byte[] data = MessagePacket.Create(message, serializer).Data;
        // Only this module's messages are delivered. Coop's own ones, such as renown, are only recorded.
        if (message.GetType().Namespace == "XorberaxCoopCompat.Net") from.Outbox.Enqueue((to, data));
    }

    public static NetPeer MakePeer(Player player)
    {
        var peer = New<NetPeer>();
        Set(peer, "_connectionState", ConnectionState.Connected);
        if (player != null && !Host.Players.TrySetPeer(player, peer)) throw new Exception("peer not accepted");
        return peer;
    }

    public static Hero Me;

    /// <summary>Everything that follows happens on this machine.</summary>
    public static void On(Machine machine)
    {
        ModInformation.IsServer = machine != null && machine.Server;
        if (machine == null) ContainerProvider.Clear();
        else ContainerProvider.SetContainer(machine.Container);
        // A dedicated server has no hero of its own.
        Hero main = machine != null && machine.Server ? null : Me;
        Set(Game.Current, "PlayerTroop", main == null ? null : main.CharacterObject);
        Set(Realm, "MainParty", main == null ? null : main.PartyBelongedTo);
    }

    /// <summary>Hands the waiting bytes over through Coop's serializer, packet handler and broker. Returns how many.</summary>
    public static int Deliver(Machine from, Machine to, NetPeer sender, Func<NetPeer, bool> only = null)
    {
        int count = 0;
        On(to);
        var serializer = to.Container.Resolve<ICommonSerializer>();
        var handler = new MessagePacketHandler(MessageBroker.Instance, Fake.Of<IPacketManager>((m, a) => null), serializer);
        foreach (var (receiver, data) in from.Outbox.ToArray())
        {
            from.Outbox.Dequeue();
            if (only != null && !only(receiver)) continue;
            handler.PublishEvent(sender, (IMessage)serializer.Deserialize(data));
            count++;
        }
        return count;
    }

    // ---- screen

    public static string Menu;
    public static readonly List<string> Said = new();
    public static readonly List<string> Windows = new();

    public static class Screen
    {
        public static bool Switch(string menuId) { Menu = menuId; return false; }

        public static bool Context(ref MenuContext __result)
        {
            __result = null;
            if (Menu == null) return false;
            __result = New<MenuContext>();
            var menu = New<GameMenu>();
            Set(menu, "StringId", Menu);
            Set(__result, "GameMenu", menu);
            return false;
        }

        public static bool Healthy(ref bool __result) => __result = false;

        /// <summary>The game's model without the effect of character traits.</summary>
        public static bool CrimeSum(IFaction faction, float deltaCrimeRating, ref ExplainedNumber __result)
        {
            __result = new ExplainedNumber(faction.MainHeroCrimeRating + deltaCrimeRating);
            return false;
        }

        public static bool Skip() => false;

        public static void Learn(Hero __instance, SkillObject skill, float xpAmount)
        {
            if (!Learned.TryGetValue(__instance, out var list)) Learned[__instance] = list = new List<string>();
            list.Add(skill.StringId + " " + xpAmount);
        }

        public static bool Relation(Hero hero, Hero gainedRelationWith, int relationChange)
        {
            Relations.Add(hero.StringId + " " + gainedRelationWith.StringId + " " + relationChange);
            return false;
        }
    }

}
