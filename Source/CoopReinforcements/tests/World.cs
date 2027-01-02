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
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Naval;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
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

/// <summary>Fixed numbers where the game's own models need far more of a campaign than there is here.</summary>
class Prices : DefaultTradeItemPriceFactorModel
{
    public override int GetPrice(EquipmentElement element, MobileParty client, PartyBase merchant, bool isSelling, float inStoreValue, float supply, float demand) => element.Item.Value + (merchant != null && merchant.Settlement.IsVillage ? 1 : 0);
}

class Hunger : DefaultMobilePartyFoodConsumptionModel
{
    public static readonly Dictionary<MobileParty, float> PerDay = new();
    public override ExplainedNumber CalculateDailyBaseFoodConsumptionf(MobileParty party, bool includeDescription = false) => new ExplainedNumber(-PerDay.GetValueOrDefault(party));
    public override ExplainedNumber CalculateDailyFoodConsumptionf(MobileParty party, ExplainedNumber baseConsumption) => baseConsumption;
}

class Load : DefaultInventoryCapacityModel
{
    public static float Land = 10000, Sea = 10000;
    public override ExplainedNumber CalculateInventoryCapacity(MobileParty party, bool isCurrentlyAtSea, bool includeDescriptions = false, int additionalTroops = 0, int additionalSpareMounts = 0, int additionalPackAnimals = 0, bool includeFollowers = false) => new ExplainedNumber(isCurrentlyAtSea ? Sea : Land);
    public override ExplainedNumber CalculateTotalWeightCarried(MobileParty party, bool isCurrentlyAtSea, bool includeDescriptions = false) => new ExplainedNumber(party.ItemRoster.Sum(e => e.Amount * e.EquipmentElement.Item.Weight));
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
    public static object New(Type type) => RuntimeHelpers.GetUninitializedObject(type);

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
    public static readonly MBList<MobileParty> Parties = new();
    public static readonly MBList<CharacterObject> Troops = new();
    public static readonly Dictionary<string, object> Registry = new();
    public static readonly Dictionary<Hero, List<string>> Learned = new();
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

        GameTexts.Initialize(new GameTextManager());
        Realm = New<Campaign>();
        Set(typeof(Campaign), "Current", Realm);
        Set(Realm, "_towns", new MBList<Town>());
        Set(Realm, "_castles", new MBList<Town>());
        var game = New<Game>();
        Set(typeof(Game), "_current", game);
        Set(game, "RandomGenerator", new MBFastRandom(42));
        Set(Realm, "CurrentGame", game);
        Type tracker = typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.MapTimeTracker");
        Set(Realm, "MapTimeTracker", Activator.CreateInstance(tracker, Any, null, new object[] { CampaignTime.Days(1000) + CampaignTime.Hours(10) }, null));
        var events = (CampaignEventReceiver)Activator.CreateInstance(typeof(CampaignEvents), true);
        Set(Realm, "CampaignEvents", events);
        Set(Realm, "CampaignEventDispatcher", Activator.CreateInstance(typeof(CampaignEventDispatcher), Any, null, new object[] { new[] { events } }, null));
        Realm.GameStarted = true;
        var objects = New<CampaignObjectManager>();
        Set(objects, "_mobileParties", Parties);
        Set(Realm, "CampaignObjectManager", objects);
        Set(Realm, "_characters", Troops);
        var models = New<GameModels>();
        Set(models, "DiplomacyModel", New<DefaultDiplomacyModel>());
        Set(models, "TradeItemPriceFactorModel", new Prices());
        Set(models, "MobilePartyFoodConsumptionModel", new Hunger());
        Set(models, "InventoryCapacityModel", new Load());
        Set(Realm, "_gameModels", models);
        Set(Realm, "PlayerCaptivity", New<PlayerCaptivity>());
        Set(Realm, "FactionManager", Activator.CreateInstance(typeof(FactionManager), true));
        var tournaments = Fake.Of<ITournamentManager>((m, a) => null);
        Set(Realm, "TournamentManager", tournaments);

        MBObjectManager.Init();
        MBObjectManager.Instance.RegisterType<Settlement>("Settlement", "Settlements", 4u);
        MBObjectManager.Instance.RegisterType<ItemObject>("Item", "Items", 5u);
        // The game's own skills and attributes, without its texts.
        var skills = new MBList<SkillObject>();
        var attributes = new MBList<CharacterAttribute>();
        var defaultAttributes = New<DefaultCharacterAttributes>();
        foreach (string name in new[] { "_vigor", "_control", "_endurance", "_cunning", "_social", "_intelligence" })
        {
            var attribute = new CharacterAttribute(name.Substring(1));
            Number(attribute);
            attributes.Add(attribute);
            Set(defaultAttributes, name, attribute);
        }
        Set(game, "DefaultCharacterAttributes", defaultAttributes);
        Set(Realm, "AllCharacterAttributes", new MBReadOnlyList<CharacterAttribute>(attributes));
        var defaults = New<DefaultSkills>();
        string[] order = { "OneHanded", "TwoHanded", "Polearm", "Bow", "Crossbow", "Throwing", "Riding", "Athletics", "Crafting", "Scouting", "Tactics", "Roguery", "Charm", "Leadership", "Trade", "Steward", "Medicine", "Engineering" };
        for (int i = 0; i < order.Length; i++)
        {
            var skill = new SkillObject(order[i]);
            Number(skill);
            Set(skill, "_name", new TextObject(order[i]));
            Set(skill, "Attributes", new[] { attributes[i / 3] });
            Set(defaults, "_skill" + order[i], skill);
            skills.Add(skill);
        }
        Set(game, "DefaultSkills", defaults);
        Set(Realm, "AllSkills", new MBReadOnlyList<SkillObject>(skills));
        var perks = New<DefaultPerks>();
        foreach (string name in new[] { "_charmInBloom", "_charmYoungAndRespectful" })
        {
            var perk = new PerkObject(name);
            Number(perk);
            Set(perk, "PrimaryBonus", 0.5f);
            Set(perks, name, perk);
        }
        Set(Realm, "DefaultPerks", perks);
    }

    public static void Pass(double hours)
    {
        object tracker = Get(Realm, "MapTimeTracker");
        Set(tracker, "_numTicks", (long)Get(tracker, "_numTicks") + (long)(hours * _hourTicks));
    }

    public static ItemObject MakeItem(string id, int price, float weight = 10, bool food = true)
    {
        var item = New<ItemObject>();
        item.StringId = id;
        Number(item);
        Set(item, "Name", new TextObject(id));
        Set(item, "Value", price);
        Set(item, "Weight", weight);
        Set(item, "IsFood", food);
        Set(item, "ItemComponent", new TradeItemComponent());
        Set(item, "ItemCategory", new ItemCategory("category_" + id));
        Registry["ItemObject_" + id] = item;
        MBObjectManager.Instance.RegisterObject(item);
        return item;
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
        Set(place, "_partiesCache", new MBList<MobileParty>());
        var party = New<PartyBase>();
        Set(party, "Settlement", place);
        Set(party, "ItemRoster", new ItemRoster());
        Set(place, "Party", party);
        SettlementComponent component;
        if (village)
        {
            var v = New<Village>();
            place.Village = v;
            Set(v, "_marketData", new VillageMarketData(v));
            component = v;
        }
        else
        {
            var t = New<Town>();
            place.Town = t;
            Set(t, "_ownerClan", MakeClan("owner_" + id, owner, 100));
            t.Prosperity = prosperity;
            Set(t, "_marketData", new TownMarketData(t));
            Set(t, "Buildings", new MBList<TaleWorlds.CampaignSystem.Settlements.Buildings.Building>());
            component = t;
        }
        Set(component, "_owner", party);
        Set(place, "SettlementComponent", component);
        Registry["ItemRoster_" + id] = party.ItemRoster;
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
        Set(hero, "_characterAttributes", new PropertyOwner<CharacterAttribute>());
        Set(hero, "_heroSkills", new PropertyOwner<SkillObject>());
        Set(hero, "_heroPerks", new PropertyOwner<PerkObject>());
        Set(hero, "_heroDeveloper", Activator.CreateInstance(typeof(HeroDeveloper), Any, null, new object[] { hero }, null));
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
        Set(own, "PrisonRoster", TroopRoster.CreateDummyTroopRoster());
        Set(party, "_actualClan", leader.Clan);
        Parties.Add(party);
        Set(party, "Party", own);
        var lead = New<LordPartyComponent>();
        Set(lead, "_leader", leader);
        Set(party, "_partyComponent", lead);
        foreach (Hero hero in new[] { leader }.Concat(companions))
        {
            party.MemberRoster.AddToCounts(hero.CharacterObject, 1);
            Set(hero, "_partyBelongedTo", party);
        }
        Set(party, "_attachedParties", new MBList<MobileParty>());
        Set(party, "IsActive", true);
        Set(own, "_ships", new MBList<Ship>());
        Registry["MobileParty_" + party.StringId] = party;
        Registry["ItemRoster_" + party.StringId] = party.ItemRoster;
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

    public static void Place(Hero hero, Settlement place)
    {
        MobileParty party = hero.PartyBelongedTo;
        if (party.CurrentSettlement != null) ((MBList<MobileParty>)Get(party.CurrentSettlement, "_partiesCache")).Remove(party);
        Set(party, "_currentSettlement", place);
        if (place != null) ((MBList<MobileParty>)Get(place, "_partiesCache")).Add(party);
    }

    // ---- Coop

    public sealed class Machine
    {
        public bool Server;
        public IContainer Container;
        public PlayerManager Players;
        public readonly Queue<(NetPeer To, byte[] Data)> Outbox = new();
    }

    public static readonly GameInterface.Services.MapEvents.IBattleHostRegistry Hosts = new GameInterface.Services.MapEvents.BattleHostRegistry(null);
    public static Machine Host, Pc;
    public static readonly List<Type> Sent = new();
    public static readonly List<(NetPeer To, string Text)> Texts = new();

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
        builder.RegisterInstance(Hosts).As<GameInterface.Services.MapEvents.IBattleHostRegistry>();
        builder.RegisterInstance(new GameInterface.Services.Clans.CoopClanPermissions(null)).As<GameInterface.Services.Clans.ICoopClanPermissions>();
        machine.Container = builder.Build();
        return machine;
    }


    static void Pack(Machine from, NetPeer to, IMessage message, ICommonSerializer serializer)
    {
        Sent.Add(message.GetType());
        Texts.AddRange(message is GameInterface.Services.GameDebug.Messages.SendInformationMessage say ? new[] { (to, say.Text) } : new (NetPeer, string)[0]);
        byte[] data = MessagePacket.Create(message, serializer).Data;
        // Only this module's messages are delivered. Coop's own ones, such as renown, are only recorded.
        if (message.GetType().Namespace == "CoopReinforcements") from.Outbox.Enqueue((to, data));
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

        public static bool Skip() => false;

        public static bool Learn(Hero __instance, SkillObject skill, float xpAmount)
        {
            if (!Learned.TryGetValue(__instance, out var list)) Learned[__instance] = list = new List<string>();
            list.Add(skill.StringId + " " + xpAmount);
            return false;
        }

    }
}
