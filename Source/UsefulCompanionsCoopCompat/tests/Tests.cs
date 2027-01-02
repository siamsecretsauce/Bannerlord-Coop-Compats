using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Autofac;
using Common;
using Common.Messaging;
using Common.Serialization;
using Common.Util;
using GameInterface.Services.Heroes.HeirSelection.Messages;
using GameInterface.Services.ItemRosters.Messages;
using GameInterface.Services.Players.Data;
using HarmonyLib;
using LiteNetLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.CampaignSystem.Naval;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.SaveSystem;
using TaleWorlds.SaveSystem.Load;
using TaleWorlds.SaveSystem.Save;
using UsefulCompanionsCoopCompat;
using UsefulCompanionsCoopCompat.Net;
using static World;
using Ask = UsefulCompanionsCoopCompat.Net.Ask;
using Short = UsefulCompanionsCoopCompat.Net.Short;
using Side = UsefulCompanionsCoopCompat.Server;

/// <summary>Base models with round numbers, under the module's own ones.</summary>
class TwentyMen : DefaultPartySizeLimitModel
{
    public override ExplainedNumber GetPartyMemberSizeLimit(PartyBase party, bool isCurrentlyAtSea, bool includeDescriptions = false) => new ExplainedNumber(20);
    public override ExplainedNumber GetPartyPrisonerSizeLimit(PartyBase party, bool includeDescriptions = false) => new ExplainedNumber(10);
}
class Growth : DefaultSettlementProsperityModel
{
    public static float Value = 4;
    public override ExplainedNumber CalculateProsperityChange(Town fortification, bool includeDescriptions = false) => new ExplainedNumber(Value);
}
class Larder : DefaultSettlementFoodModel
{
    public static float Change = 2;
    public override int FoodStocksUpperLimit => 100;
    public override ExplainedNumber CalculateTownFoodStocksChange(Town town, bool includeMarketStocks = true, bool includeDescriptions = false) => new ExplainedNumber(Change);
}
class Tiers : DefaultClanTierModel
{
    public override int GetCompanionLimit(Clan clan) => 3;
    public override int GetPartyLimitForTier(Clan clan, int clanTierToCheck) => 1;
}
class Mood : DefaultPartyMoraleModel { public override ExplainedNumber GetEffectivePartyMorale(MobileParty party, bool includeDescription = false) => new ExplainedNumber(75); }
class Wages : DefaultPartyWageModel { public override ExplainedNumber GetTroopRecruitmentCost(CharacterObject troop, Hero buyerHero, bool withoutItemCost = false) => new ExplainedNumber(100); }
class Talk : DefaultPrisonerRecruitmentCalculationModel { public override int GetConformityNeededToRecruitPrisoner(CharacterObject character) => 50; }

static class Tests
{
    static int _count, _failed;

    static void Ok(bool good, string what)
    {
        _count++;
        if (!good) _failed++;
        Console.WriteLine((good ? "  ok    " : "  FAIL  ") + what);
    }

    static void Part(string name, Action test)
    {
        Console.WriteLine(name);
        try { test(); }
        catch (Exception e) { _count++; _failed++; Console.WriteLine("  FAIL  stopped by " + (e is TargetInvocationException ? e.InnerException : e)); }
    }

    static Assembly _mod;
    static object _dialogues, _qd;
    static Kingdom _north, _south;
    static Settlement _town, _village, _enemyTown, _enemyVillage;
    static Hero _anna, _bert, _cook, _bertCook;
    static ItemObject _grain, _fish, _meat, _butter, _tools;
    static Player _annaPlayer, _bertPlayer;
    static NetPeer _annaPeer, _bertPeer, _serverPeer;
    static OrdersBehavior _behaviour;
    static double _seconds;
    static int _number = 100;
    static readonly List<(ItemRoster Roster, ItemObject Item, int Amount)> Passed = new();
    static object _listener;

    static bool Coop(string type) { new Harmony("coop").CreateClassProcessor(typeof(GameInterface.ContainerProvider).Assembly.GetType("GameInterface.Services." + type, true)).Patch(); return true; }
    static object Call(object target, string method, params object[] a) => target.GetType().GetMethod(method, Any).Invoke(target, a);
    static object Make(string type) => Activator.CreateInstance(_mod.GetType("UsefulCompanions." + type, true), true);
    static T Q<T>(string field) => (T)World.Get(_qd, field);
    static void Choose(bool active, int days, int percent, bool morale) { World.Set(_qd, "active", active); World.Set(_qd, "sDays", (byte)days); World.Set(_qd, "goldMax", (byte)percent); World.Set(_qd, "improveM", morale); }
    static int Has(MobileParty party, ItemObject item) => party.ItemRoster.GetItemNumber(item);
    static int Has(Settlement place, ItemObject item) => place.ItemRoster.GetItemNumber(item);

    static void Turn(int rounds = 2)
    {
        for (int i = 0; i < rounds; i++)
        {
            _seconds += 1;
            On(Pc);
            Client.Tick();
            Deliver(Pc, Host, _annaPeer);
            Deliver(Host, Pc, _serverPeer, to => to == _annaPeer);
        }
        On(Pc);
    }

    static UccReply Raw(NetPeer from, UccRequest request)
    {
        if (request.Protocol == 0) request.Protocol = 1;
        if (request.Number == 0) request.Number = ++_number;
        var serializer = Pc.Container.Resolve<ICommonSerializer>();
        On(Host);
        Host.Outbox.Clear();
        MessageBroker.Instance.Publish(from, (UccRequest)serializer.Deserialize(serializer.Serialize(request)));
        UccReply reply = null;
        foreach (var (to, data) in Host.Outbox) if (to == from) reply = (UccReply)serializer.Deserialize(data);
        Host.Outbox.Clear();
        return reply;
    }

    static UccRequest Orders(bool active, int days, int percent, bool morale, long session = 77) => new UccRequest { Session = session, Kind = Ask.Orders, Active = active, Days = days, Percent = percent, Morale = morale };

    static void Food(Settlement place, params (ItemObject Item, int Amount)[] goods) { On(null); place.ItemRoster.Clear(); foreach (var (item, amount) in goods) place.ItemRoster.AddToCounts(item, amount); }
    static void Food(Hero hero, params (ItemObject Item, int Amount)[] goods) { On(null); hero.PartyBelongedTo.ItemRoster.Clear(); foreach (var (item, amount) in goods) hero.PartyBelongedTo.ItemRoster.AddToCounts(item, amount); }

    /// <summary>The server lets a party leave, through the game's own action, Coop's patch on it and the campaign's event.</summary>
    static List<UccReply> Leave(Hero hero, Settlement place, Action between = null)
    {
        On(Host);
        Host.Outbox.Clear();
        Place(hero, place);
        LeaveSettlementAction.ApplyForParty(hero.PartyBelongedTo);
        between?.Invoke();
        GameThread.Instance.Update(TimeSpan.Zero);
        var serializer = Host.Container.Resolve<ICommonSerializer>();
        return Host.Outbox.Select(m => (UccReply)serializer.Deserialize(m.Data)).ToList();
    }

    static string Show(MobileParty party) => string.Join(", ", party.ItemRoster.Select(e => e.Amount + " " + e.EquipmentElement.Item.StringId));

    public static int Run()
    {
        string bin = Path.GetDirectoryName(typeof(SubModule).Assembly.Location), module = Path.GetDirectoryName(Path.GetDirectoryName(bin)), settings = Path.Combine(module, "Settings");
        bool had = Directory.Exists(settings);
        Directory.CreateDirectory(Path.Combine(settings, "UsefulCompanions"));
        string xml = Path.Combine(settings, "UsefulCompanions", "config.xml");
        File.WriteAllText(xml, "<?xml version=\"1.0\" encoding=\"utf-8\"?><properties><UC_clan_tier_model value=\"True\">x</UC_clan_tier_model><clan_member_limit_boost value=\"4\">y</clan_member_limit_boost><clan_party_limit_boost value=\"2\" /><wanderers_min_spawn value=\"30\" /></properties>");
        try
        {
            Part("Shopping rules", Rules);
            Part("Random shopping", RandomRules);
            Part("Setup", Setup);
            Part("Messages", Messages);
            Part("No answer from a server without the module", Silence);
            Part("Joining and orders", Joining);
            Part("The server buys", Buying);
            Part("When nothing may be bought", NoBuying);
            Part("At sea and in armies", SeaAndArmy);
            Part("Two players", TwoPlayers);
            Part("Hostile and repeated requests", Hostile);
            Part("Error in the middle of a purchase", Broken);
            Part("Gold and food are never made or lost", Conservation);
            Part("Save, restart and rejoin", Saving);
            Part("Resetting skills", Resetting);
            Part("Daily work for the players' clans", Daily);
            Part("Limits", Limits);
            Part("Settings", Settings);
            Part("The mod on a player's PC", PlayerSide);
            Part("Heirs", Heirs);
            Part("Outside of co-op", SinglePlayer);
        }
        finally { Directory.Delete(Path.Combine(settings, "UsefulCompanions"), true); if (!had) Directory.Delete(settings); File.Delete(Path.Combine(module, "UsefulCompanionsCoopCompat.log")); }
        Console.WriteLine($"{_count - _failed} of {_count} passed");
        return _failed == 0 ? 0 : 1;
    }

    // ---- the rules alone

    static Shelf S(string food, int stock, int price, float weight = 1) => new Shelf { Food = food, Stock = stock, Price = price, Weight = weight };
    static Shopping Plan(List<Shelf> shelves, double perDay, int days, bool morale, Dictionary<object, int> own = null, long money = 1000000, double room = 1000000, int meat = 0)
    {
        own ??= new Dictionary<object, int>();
        return new Shopping(shelves, perDay, days, morale, own.Values.Sum() + meat, own, money, room);
    }

    static void Rules()
    {
        var shelves = new List<Shelf> { S("fish", 100, 20), S("grain", 100, 10), S("butter", 100, 50) };
        var plan = Plan(shelves, 2, 14, false);
        Ok(plan.Wanted == 28 && plan.Bought == 28 && shelves[1].Buy == 28 && plan.Cost == 280 && plan.Shortage == Short.No, "cheapest: 14 days at 2 a day, all of it the cheapest food");
        shelves = new List<Shelf> { S("grain", 100, 100), S("fish", 100, 105) };
        plan = Plan(shelves, 2, 14, false);
        Ok(shelves[0].Buy == 14 && shelves[1].Buy == 14, "cheapest: nearly the same price is split in half");
        shelves = new List<Shelf> { S("grain", 10, 10), S("fish", 100, 20) };
        plan = Plan(shelves, 2, 14, false, new Dictionary<object, int> { ["grain"] = 8 });
        Ok(shelves[0].Buy == 10 && shelves[1].Buy == 10, "cheapest: only what is missing, and the next food when one runs out");
        shelves = new List<Shelf> { S("fish", 100, 20), S("grain", 100, 10), S("butter", 100, 50), S("meat", 100, 30) };
        plan = Plan(shelves, 2, 14, true);
        Ok(shelves.All(s => s.Buy == 7), "morale: four foods, evenly");
        shelves = new List<Shelf> { S("grain", 100, 10), S("fish", 100, 20), S("butter", 2, 50) };
        plan = Plan(shelves, 2, 14, true, new Dictionary<object, int> { ["grain"] = 28 });
        Ok(shelves[0].Buy == 0 && shelves[1].Buy == 8 && shelves[2].Buy == 2, "morale: enough grain for 14 days still gets other foods, up to 2/7 of the supply each");
        Ok(Plan(new List<Shelf> { S("grain", 100, 10) }, 2, 14, true, new Dictionary<object, int> { ["grain"] = 28 }).Bought == 0, "morale: but no more grain");
        Ok(Plan(new List<Shelf> { S("grain", 100, 10) }, 2, 14, true).Bought == 28, "morale: a single food on sale is bought for all days");
        Ok(Plan(new List<Shelf> { S("grain", 100, 10) }, 2, 14, true, null, 1000, 1000, 28).Bought == 0, "the meat of livestock counts as food");
        shelves = new List<Shelf> { S("grain", 100, 10) };
        plan = Plan(shelves, 2, 14, false, null, 95);
        Ok(plan.Bought == 9 && plan.Shortage == Short.Funds, "too little money: as much as it pays for, and the reason");
        plan = Plan(new List<Shelf> { S("grain", 100, 10, 10) }, 2, 14, false, null, 10000, 55);
        Ok(plan.Bought == 5 && plan.Shortage == Short.Room, "too little room: as much as fits, and the reason");
        plan = Plan(new List<Shelf> { S("grain", 100, 10, 10) }, 2, 14, true, null, 10000, -300);
        Ok(plan.Bought == 0 && plan.Shortage == Short.Room, "overloaded already: nothing, where the mod would count backwards");
        plan = Plan(new List<Shelf> { S("grain", 5, 10) }, 2, 14, true);
        Ok(plan.Bought == 5 && plan.Shortage == Short.Stock, "sold out");
        Ok(Plan(new List<Shelf>(), 2, 14, true).Shortage == Short.Stock, "nothing on sale");
        plan = Plan(new List<Shelf> { S("grain", 70000, 1) }, 2500, 28, false, null, long.MaxValue);
        Ok(plan.Bought == 70000 && plan.Cost == 70000, "70,000 pieces, more than the mod's numbers can hold");
        plan = Plan(new List<Shelf> { S("caviar", 10, 70000) }, 1, 7, false, null, 100000);
        Ok(plan.Bought == 1 && plan.Cost == 70000, "a price above 65,535 stays that price, where the mod would pay 4,464");
        Ok(Plan(new List<Shelf> { S("grain", 10, 0) }, 1, 7, false).Bought == 0 && Plan(new List<Shelf> { S("grain", 10, 1) }, 0, 7, true).Bought == 0 && Plan(new List<Shelf> { S("grain", 10, 1) }, double.NaN, 7, true).Bought == 0 && Plan(new List<Shelf> { S("grain", 10, 1) }, -3, 7, true).Bought == 0, "no price, no hunger or broken numbers: nothing");
    }

    static void RandomRules()
    {
        var random = new Random(3);
        int wrong = 0, short_ = 0;
        for (int run = 0; run < 20000; run++)
        {
            var shelves = Enumerable.Range(0, random.Next(0, 8)).Select(i => S("f" + i, random.Next(0, 60), random.Next(1, 90), (float)(random.NextDouble() * 12))).ToList();
            var own = Enumerable.Range(0, random.Next(0, 8)).ToDictionary(i => (object)("f" + i), i => random.Next(0, 40));
            long money = random.Next(0, 3000);
            double room = random.Next(-50, 900), perDay = random.NextDouble() * 9;
            int days = new[] { 7, 14, 21, 28 }[random.Next(4)], meat = random.Next(0, 10), before = own.Values.Sum() + meat;
            bool morale = random.Next(2) == 0;
            var plan = Plan(shelves, perDay, days, morale, own, money, room, meat);
            long cost = shelves.Sum(s => (long)s.Buy * s.Price);
            double weight = shelves.Sum(s => (double)s.Buy * s.Weight);
            bool fine = shelves.All(s => s.Buy >= 0 && s.Buy <= s.Stock) && cost == plan.Cost && cost <= money && (plan.Bought == 0 || weight <= room + 0.01) && plan.Bought == shelves.Sum(s => s.Buy);
            int after = before + plan.Bought;
            // Short only for a reason: nothing that is left could still be paid and carried.
            bool could = shelves.Any(s => s.Left > 0 && s.Price <= money - cost && s.Weight <= room - weight - 0.01);
            if (after < plan.Wanted) { short_++; fine &= plan.Shortage != Short.No && !could; } else fine &= plan.Shortage == Short.No;
            if (!morale && plan.Bought > 0) fine &= after <= plan.Wanted;
            if (!fine) wrong++;
        }
        Ok(wrong == 0, "20,000 random parties and markets (" + short_ + " of them short of something): stock, money, room and amounts always add up");
    }

    // ---- the world

    static void Setup()
    {
        AccessTools.Method(typeof(GameThread), "Initialize")?.Invoke(GameThread.Instance, null);
        World.Set(GameThread.Instance, "m_GameLoopThreadId", Environment.CurrentManagedThreadId);
        Create();
        var models = (GameModels)World.Get(Realm, "_gameModels");
        World.Set(models, "PartySizeLimitModel", new TwentyMen());
        World.Set(models, "SettlementProsperityModel", new Growth());
        World.Set(models, "ClanTierModel", new Tiers());
        World.Set(models, "SettlementFoodModel", new Larder());
        World.Set(models, "PartyMoraleModel", new Mood());
        World.Set(models, "PartyWageModel", new Wages());
        World.Set(models, "PrisonerRecruitmentCalculationModel", new Talk());
        World.Set(models, "CharacterStatsModel", new DefaultCharacterStatsModel());
        World.Set(models, "CharacterDevelopmentModel", World.New<DefaultCharacterDevelopmentModel>());

        // Coop's own patches, from its shipped DLL.
        Coop("Actions.Patches.GiveGoldActionPatches");
        Coop("UI.Notifications.Patches.GiveGoldActionPatches");
        Coop("TroopRosters.Patches.TroopRosterPatches");
        Coop("ItemRosters.Patches.ItemRosterPatch");
        Coop("MobileParties.Patches.LeaveSettlementActionPatches");

        var screen = new Harmony("screen");
        screen.Patch(AccessTools.Method(typeof(GameMenu), "SwitchToMenu"), new HarmonyMethod(typeof(Screen), "Switch"));
        screen.Patch(AccessTools.Method(typeof(Hero), "AddSkillXp"), new HarmonyMethod(typeof(Screen), "Learn"));
        screen.Patch(AccessTools.PropertyGetter(typeof(Hero), "IsWounded"), new HarmonyMethod(typeof(Screen), "Healthy"));
        screen.Patch(AccessTools.Method(typeof(PartyBase), "SetVisualAsDirty"), new HarmonyMethod(typeof(Screen), "Skip"));
        foreach (Type faction in new[] { typeof(Clan), typeof(Kingdom) }) screen.Patch(AccessTools.Method(faction, "UpdateFactionsAtWarWith"), new HarmonyMethod(typeof(Screen), "Skip"));
        // Before anything uses them, or the small getters are built into their callers.
        screen.Patch(AccessTools.PropertyGetter(typeof(Hero), "OneToOneConversationHero"), new HarmonyMethod(typeof(Tests), nameof(TalkTo)));
        screen.Patch(AccessTools.PropertyGetter(typeof(Settlement), "CurrentSettlement"), new HarmonyMethod(typeof(Tests), nameof(IsHere)));
        screen.Patch(AccessTools.PropertyGetter(typeof(Clan), "PlayerClan"), new HarmonyMethod(typeof(Tests), nameof(MyClan)));
        InformationManager.DisplayMessageInternal += m => Said.Add(m.Information);

        _north = MakeKingdom("north");
        _south = MakeKingdom("south");
        _town = MakeTown("town_ES1", _north, 5000);
        _enemyTown = MakeTown("town_S1", _south, 4000);
        _village = MakeTown("village_ES1_1", _north, 0, village: true);
        _enemyVillage = MakeTown("village_S1_1", _south, 0, village: true);
        World.Set(_village.Village, "_bound", _town);
        World.Set(_village.Village, "_tradeBound", _town);
        World.Set(_enemyVillage.Village, "_bound", _enemyTown);
        World.Set(_enemyVillage.Village, "_tradeBound", _enemyTown);
        _anna = MakeHero("Player1", MakeClan("Player1", null, 100), 10000);
        _bert = MakeHero("Player2", MakeClan("Player2", null, 50), 5000);
        World.Set(_anna.Clan, "_leader", _anna);
        World.Set(_bert.Clan, "_leader", _bert);
        _cook = MakeHero("companion_1", _anna.Clan, 0);
        _bertCook = MakeHero("companion_2", _bert.Clan, 0);
        MakeParty(_anna, _cook);
        MakeParty(_bert, _bertCook);
        World.Set(_anna.PartyBelongedTo, "Quartermaster", _cook);
        World.Set(_bert.PartyBelongedTo, "Quartermaster", _bertCook);
        Hunger.PerDay[_anna.PartyBelongedTo] = 2;
        Hunger.PerDay[_bert.PartyBelongedTo] = 1;
        Me = _anna;
        _grain = MakeItem("grain", 10);
        _fish = MakeItem("fish", 20);
        _meat = MakeItem("meat", 30);
        _butter = MakeItem("butter", 50);
        _tools = MakeItem("tools", 5, 1, food: false);

        _mod = Assembly.Load("UsefulCompanions");
        _dialogues = Make("Dialogues.UCDialogues");
        _qd = World.Get(_dialogues, "qd");
        var behaviours = new List<CampaignBehaviorBase> { (CampaignBehaviorBase)_dialogues };
        World.Set(Realm, "_campaignBehaviorManager", Fake.Of<ICampaignBehaviorManager>((m, a) => m.Name == "GetBehaviors" ? behaviours : null));

        Host = MakeMachine(true);
        Pc = MakeMachine(false);

        On(Host);
        var submodule = new SubModule();
        var starter = new CampaignGameStarter(null, null);
        starter.AddModel<PartySizeLimitModel>(new TwentyMen());
        starter.AddModel<SettlementProsperityModel>(new Growth());
        starter.AddModel<ClanTierModel>(new Tiers());
        typeof(SubModule).GetMethod("OnSubModuleLoad", Any).Invoke(submodule, null);
        typeof(SubModule).GetMethod("OnGameStart", Any).Invoke(submodule, new object[] { null, starter });
        _behaviour = starter.CampaignBehaviors.OfType<OrdersBehavior>().SingleOrDefault();
        Ok(_behaviour != null && starter.CampaignBehaviors.Count() == 1, "the server part starts and adds its behaviour to the campaign");
        Ok(starter.GetModel<PartySizeLimitModel>() is PartyLimits && starter.GetModel<SettlementProsperityModel>() is GovernorProsperity && starter.GetModel<ClanTierModel>() is ClanLimits, "and its three limits");
        World.Set(models, "PartySizeLimitModel", starter.GetModel<PartySizeLimitModel>());
        World.Set(models, "SettlementProsperityModel", starter.GetModel<SettlementProsperityModel>());
        World.Set(models, "ClanTierModel", starter.GetModel<ClanTierModel>());
        _behaviour.RegisterEvents();

        On(Pc);
        typeof(Entry).GetMethod("InstallPlayerSide", Any).Invoke(null, null);
        Ok(Mod.Missing.Count == 0, "every member of the real Useful Companions was found " + string.Join(", ", Mod.Missing));
        int patched = Harmony.GetAllPatchedMethods().Count(m => m.DeclaringType.Assembly == _mod && Harmony.GetPatchInfo(m).Owners.Contains("coop.usefulcompanionscoopcompat"));
        Ok(patched == UsefulCompanionsCoopCompat.Patches.Count && patched == 17, patched + " of its methods are patched");
        Ok(typeof(SubModule).Assembly.GetTypes().Length > 0 && typeof(Entry).Assembly.GetTypes().Length > 0, "all types of the module load");

        foreach (var (hero, id) in new[] { (_anna, "a"), (_bert, "b") })
        {
            var player = new Player(id, "Hero_" + hero.StringId, "MobileParty_party_" + hero.StringId, "Clan_" + hero.Clan.StringId, "");
            ModInformation.IsServer = true;
            Ok(Host.Players.AddPlayer(player), "Coop's player registry accepts " + hero.StringId);
            if (hero == _anna) _annaPlayer = player; else _bertPlayer = player;
        }
        _annaPeer = MakePeer(_annaPlayer);
        _bertPeer = MakePeer(_bertPlayer);
        _serverPeer = MakePeer(null);
        Client.Seconds = () => _seconds;
        var listener = new Listener();
        _listener = listener;
        MessageBroker.Instance.Subscribe<ItemRosterUpdated>(listener.Hear);
    }

    class Listener { public void Hear(MessagePayload<ItemRosterUpdated> m) => Passed.Add(((ItemRoster)m.Who, (ItemObject)World.Get(m.What, "Item"), (int)World.Get(m.What, "Amount"))); }

    static void Messages()
    {
        var mapper = new SerializableTypeMapper();
        int a = 0, b = 0;
        Ok(mapper.TryGetId(typeof(UccRequest), out a) && mapper.TryGetId(typeof(UccReply), out b) && a != b, "Coop's type list finds both messages by itself: " + a + ", " + b);
        int Hash(string name) { uint h = 2166136261; foreach (char c in name) { h = (h ^ (byte)c) * 16777619; h = (h ^ (byte)(c >> 8)) * 16777619; } return (int)(h & 0x7FFFFFFF); }
        Ok(Hash(typeof(UccRequest).FullName) == a, "the number depends on the type's name only, so a server and a PC agree");
        var names = new HashSet<string>();
        foreach (string dll in new[] { "Common", "GameInterface", "Coop.Core", "Coop", "Missions" })
        {
            Type[] types;
            try { types = Assembly.Load(dll).GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types; }
            foreach (Type type in types) if (type?.FullName != null) names.Add(type.FullName);
        }
        Ok(names.Count > 5000 && !names.Select(Hash).Any(x => x == a || x == b), "no clash with any of the " + names.Count + " types in Coop's DLLs, messages or not");
        Ok(!new[] { "XorberaxCoopCompat.Net.XcRequest", "XorberaxCoopCompat.Net.XcReply", "CoopSettingsSync.Net.CssAsk", "CoopSettingsSync.Net.CssSettings", "CoodszCoopCompat.GarrisonRecruitmentOrder", "CoodszCoopCompat.GarrisonRecruitmentState" }.Select(Hash).Any(x => x == a || x == b), "nor with the other patches");
        var serializer = new ProtoBufSerializer(mapper);
        var request = (UccRequest)serializer.Deserialize(serializer.Serialize(new UccRequest { Protocol = 1, Session = long.MinValue, Number = 7, Kind = 1, Active = true, Days = 21, Percent = 20, Morale = true, Hero = "h" }));
        Ok(request.Session == long.MinValue && request.Active && request.Days == 21 && request.Percent == 20 && request.Morale && request.Hero == "h", "a request survives Coop's serializer");
        var reply = (UccReply)serializer.Deserialize(serializer.Serialize(new UccReply { Items = new List<string> { "grain" }, Amounts = new List<int> { 5 }, Cost = 9, Short = 2, Text = "é", Shops = true }));
        Ok(reply.Items[0] == "grain" && reply.Amounts[0] == 5 && reply.Cost == 9 && reply.Short == 2 && reply.Text == "é" && reply.Shops, "an answer does too");
    }

    static void Silence()
    {
        On(Pc);
        Choose(true, 7, 20, false);   // left over in the world's save from single player
        Realm.GameStarted = false;
        for (int i = 0; i < 20; i++) { _seconds += 1; Client.Tick(); }
        Ok(Pc.Outbox.Count == 0, "nothing is sent while the world is still loading");
        Realm.GameStarted = true;
        // Joining: there is a campaign already, but no character yet. The game throws for Hero.MainHero then.
        object character = Game.Current.PlayerTroop;
        World.Set(Game.Current, "PlayerTroop", null);
        int thrown = 0;
        for (int i = 0; i < 100; i++) { _seconds += 1; try { Client.Tick(); } catch (NullReferenceException) { thrown++; } }
        World.Set(Game.Current, "PlayerTroop", character);
        Ok(thrown == 0 && Pc.Outbox.Count == 0, "a slow join without a character yet breaks nothing");
        Said.Clear();
        for (int i = 0; i < 40; i++) { _seconds += 1; Client.Tick(); Pc.Outbox.Clear(); }
        Ok(Said.Count == 1 && Said[0].Contains("server doesn't answer"), "the player is told once: " + Said.FirstOrDefault());
    }

    static void Joining()
    {
        _seconds += 60;
        Turn();
        Ok(!Q<bool>("active") && Q<byte>("sDays") == 14 && Q<byte>("goldMax") == 5 && Q<bool>("improveM"), "the dialogue shows the server's state, not what an old save had in it");
        Ok(Side.Orders.Count == 0, "and nothing was sent as an order");
        Said.Clear();
        Choose(true, 21, 10, false);
        Turn();
        Order order = Side.Orders.Of(_anna.StringId);
        Ok(order.Active && order.Days == 21 && order.Percent == 10 && !order.Morale, "a choice in the dialogue reaches the server");
        Ok(Said.Count == 1 && Said[0].StartsWith("Your quartermaster will buy food"), "message: " + Said.FirstOrDefault());
        Pc.Outbox.Clear();
        for (int i = 0; i < 10; i++) { _seconds += 1; Client.Tick(); }
        Ok(Pc.Outbox.Count == 0, "without changes nothing more is sent");
        Choose(true, 14, 20, true);
        Turn();
        Ok(Side.Orders.Of(_anna.StringId).Percent == 20 && Said.Count == 1, "further changes are quiet");
        // An order is lost on the way.
        Choose(true, 28, 20, true);
        _seconds += 1; On(Pc); Client.Tick(); Pc.Outbox.Clear();
        _seconds += 20;
        Turn(3);
        Ok(Q<byte>("sDays") == Side.Orders.Of(_anna.StringId).Days, "after a lost message both sides agree again: " + Q<byte>("sDays") + " days");
        Choose(true, 14, 20, true);
        Turn(3);
        Ok(Side.Orders.Of(_anna.StringId).Days == 14, "and the next choice arrives");
    }

    static void Buying()
    {
        Food(_town, (_grain, 50), (_fish, 50), (_meat, 50), (_butter, 50), (_tools, 9));
        Food(_anna);
        World.Set(_anna, "_gold", 10000);
        int townGold = _town.Town.Gold;
        Learned.Clear(); Passed.Clear(); Said.Clear();
        List<UccReply> news = Leave(_anna, _town);
        MobileParty party = _anna.PartyBelongedTo;
        Ok(party.ItemRoster.TotalFood == 28 && Has(party, _grain) == 7 && Has(party, _butter) == 7, "leaving a town: 14 days at 2 a day, four foods evenly: " + Show(party));
        int cost = 7 * (10 + 20 + 30 + 50);
        Ok(_anna.Gold == 10000 - cost && _town.Town.Gold == townGold + cost, "paid " + cost + ", and the town got it");
        Ok(Has(_town, _grain) == 43 && Has(_town, _butter) == 43 && Has(_town, _tools) == 9, "the food left the market, other goods did not move");
        Ok(Passed.Count == 8 && Passed.Count(p => p.Roster == party.ItemRoster && p.Amount == 7) == 4 && Passed.Count(p => p.Roster == _town.ItemRoster && p.Amount == -7) == 4, "Coop passes all eight changes on to the players");
        Ok(Learned.Count == 1 && Learned[_cook].Single() == "Trade " + cost / 2, "the quartermaster learns trade: " + Learned[_cook].Single());
        Ok(news.Count == 1 && news[0].Cost == cost && news[0].Items.Count == 4, "one report, to one player");
        Deliver(Host, Pc, _serverPeer, to => to == _annaPeer);
        Ok(Said.Count == 1 && Said[0].StartsWith("companion_1: bought 7 ") && Said[0].Contains("7 grain") && Said[0].EndsWith("for 770 denars."), "message: " + Said.FirstOrDefault());
        news = Leave(_anna, _town);
        Ok(_anna.Gold == 10000 - cost && news.Count == 0, "with full stocks the next visit buys nothing and says nothing");

        Food(_village, (_grain, 50));
        Food(_anna, (_grain, 8));
        World.Set(_anna, "_gold", 10000);
        Leave(_anna, _village);
        Ok(Has(party, _grain) == 28 && _anna.Gold == 10000 - 20 * 11 && _village.Village.Gold == 220, "a village sells at the village's own price");
        Settlement castle = MakeTown("castle_1", _north, 0);
        World.Set(castle.Town, "_isCastle", true);
        World.Set(_village.Village, "_bound", castle);
        World.Set(_village.Village, "_tradeBound", null);
        World.Set(_village.Village.MarketData, "_closestTown", _town);
        Food(_anna);
        Leave(_anna, _village);
        Ok(_village.Village.TradeBound == null && _anna.Gold == 10000 - 48 * 11, "also without a market town, where the mod would pay 1 for everything");
        World.Set(_village.Village, "_bound", _town);

        // Inside a change that Coop made for itself, changes are normally not passed on. Shopping always is.
        Food(_anna);
        Passed.Clear();
        using (new AllowedThread()) Leave(_anna, _town);
        Ok(party.ItemRoster.TotalFood == 28 && Passed.Count == 8, "the purchase is passed on to the players in every situation");

        Food(_anna);
        World.Set(_anna, "_gold", 1000);
        Side.Orders.Of(_anna.StringId).Percent = 5;
        news = Leave(_anna, _town);
        Ok(_anna.Gold >= 950 && news.Single().Short == Short.Funds, "5% of 1000: " + Show(party) + " for " + (1000 - _anna.Gold));
        Said.Clear();
        Deliver(Host, Pc, _serverPeer, to => to == _annaPeer);
        Ok(Said.Count == 2 && Said[1].Contains("funds"), "message: " + Said.LastOrDefault());
        World.Set(_anna, "_gold", 0);
        Food(_anna);
        news = Leave(_anna, _town);
        Ok(_anna.Gold == 0 && party.ItemRoster.TotalFood == 0 && news.Single().Short == Short.Funds, "no gold: nothing, and the player knows why");
        World.Set(_anna, "_gold", 10000);
        Side.Orders.Of(_anna.StringId).Percent = 20;
        Load.Land = 95;
        news = Leave(_anna, _town);
        Ok(party.ItemRoster.TotalFood == 9 && news.Single().Short == Short.Room, "room for 95: nine pieces of weight 10");
        Load.Land = -50;
        Food(_anna);
        Ok(Leave(_anna, _town).Single().Short == Short.Room && party.ItemRoster.TotalFood == 0, "overloaded: nothing");
        Load.Land = 10000;
        Food(_village);
        news = Leave(_anna, _village);
        Said.Clear();
        Deliver(Host, Pc, _serverPeer, to => to == _annaPeer);
        Ok(news.Single().Short == Short.Stock && Said.Single().Contains("no food on sale"), "message: " + Said.FirstOrDefault());
    }

    static void NoBuying()
    {
        MobileParty party = _anna.PartyBelongedTo;
        void No(string what, Settlement place, Action before, Action after, Action between = null)
        {
            Food(_anna);
            World.Set(_anna, "_gold", 10000);
            before();
            List<UccReply> news = Leave(_anna, place, between);
            Ok(party.ItemRoster.TotalFood == 0 && _anna.Gold == 10000 && news.All(n => n.Cost == 0), what + (news.Count > 0 ? " (told: " + news[0].Short + ")" : ""));
            after();
        }
        Food(_village, (_grain, 50));
        Food(_enemyVillage, (_grain, 50));
        void Nothing() { }
        No("not active", _town, () => Side.Orders.Of(_anna.StringId).Active = false, () => Side.Orders.Of(_anna.StringId).Active = true);
        No("switched off by the host", _town, () => Side.Options.ReadOwn(new[] { "Quartermaster = false" }), () => Side.Options.ReadOwn(new[] { "Quartermaster=on" }));
        No("a raided village", _village, () => World.Set(_village.Village, "_villageState", Village.VillageStates.Looted), () => World.Set(_village.Village, "_villageState", Village.VillageStates.Normal));
        No("prisoner", _town, Nothing, () => World.Set(_anna, "_heroState", Hero.CharacterStates.Active), () => World.Set(_anna, "_heroState", Hero.CharacterStates.Prisoner));
        No("the party is gone", _town, Nothing, () => World.Set(party, "IsActive", true), () => World.Set(party, "IsActive", false));
        No("back in the town at once", _town, Nothing, () => Place(_anna, null), () => Place(_anna, _town));
        No("offline", _town, () => World.Set(_annaPeer, "_connectionState", ConnectionState.Disconnected), () => World.Set(_annaPeer, "_connectionState", ConnectionState.Connected));
        int told = 0;
        for (int i = 0; i < 3; i++) { World.Set(party, "Quartermaster", null); Food(_anna); told += Leave(_anna, _town).Count(n => n.Short == Short.Nobody); }
        Ok(told == 1 && party.ItemRoster.TotalFood == 0, "nobody is quartermaster: nothing, and told once, not in every town");
        World.Set(party, "Quartermaster", _cook);
        World.Set(_cook, "_partyBelongedTo", null);
        No("the quartermaster is not in the party", _town, Nothing, () => World.Set(_cook, "_partyBelongedTo", party));
        Ok(Leave(_anna, _town).Count == 1 && party.ItemRoster.TotalFood == 28, "and with the quartermaster back it works again");
    }

    static void SeaAndArmy()
    {
        MobileParty party = _anna.PartyBelongedTo;
        World.Set(_anna, "_gold", 100000);
        Food(_town, (_grain, 500));
        Food(_anna);
        ((MBList<Ship>)World.Get(party.Party, "_ships")).Add(World.New<Ship>());
        Load.Sea = 50;
        Leave(_anna, _town, () => World.Set(party, "_isCurrentlyAtSea", true));
        Ok(Has(party, _grain) == 5, "setting sail: no more than the ships can carry");
        ((MBList<Ship>)World.Get(party.Party, "_ships")).Clear();
        World.Set(party, "_isCurrentlyAtSea", false);
        Food(_anna);
        Load.Sea = 0;
        Leave(_anna, _town, () => World.Set(party, "_isCurrentlyAtSea", true));
        Ok(Has(party, _grain) == 28, "on a ferry, without ships: what can be carried on land");
        World.Set(party, "_isCurrentlyAtSea", false);
        Load.Sea = 10000;

        // Anna's party is attached to Bert's army.
        Raw(_bertPeer, Orders(true, 7, 20, false));
        var army = World.New<Army>();
        World.Set(army, "LeaderParty", _bert.PartyBelongedTo);
        World.Set(party, "_army", army);
        World.Set(_bert.PartyBelongedTo, "_army", army);
        ((MBList<MobileParty>)World.Get(_bert.PartyBelongedTo, "_attachedParties")).Add(party);
        Food(_anna); Food(_bert);
        On(null); Place(_anna, _town);
        int before = Has(_town, _grain);
        List<UccReply> news = Leave(_bert, _town);
        Ok(Has(party, _grain) == 28 && Has(_bert.PartyBelongedTo, _grain) == 7 && Has(_town, _grain) == before - 35 && news.Count == 2, "an army leaves: each player's quartermaster buys once for the own party");
        ((MBList<MobileParty>)World.Get(_bert.PartyBelongedTo, "_attachedParties")).Clear();
        World.Set(party, "_army", null);
        World.Set(_bert.PartyBelongedTo, "_army", null);
    }

    static void TwoPlayers()
    {
        MobileParty a = _anna.PartyBelongedTo, b = _bert.PartyBelongedTo;
        Food(_town, (_grain, 30));
        Food(_anna); Food(_bert);
        World.Set(_anna, "_gold", 10000);
        World.Set(_bert, "_gold", 5000);
        Raw(_bertPeer, Orders(true, 7, 20, false));
        var order = Side.Orders.Of(_anna.StringId);
        Ok(order.Days == 14 && order.Morale && Side.Orders.Of(_bert.StringId).Days == 7, "each player has their own orders");
        On(Host);
        Host.Outbox.Clear();
        Place(_anna, _town); Place(_bert, _town);
        LeaveSettlementAction.ApplyForParty(a);
        LeaveSettlementAction.ApplyForParty(b);
        GameThread.Instance.Update(TimeSpan.Zero);
        Ok(Has(a, _grain) == 28 && Has(b, _grain) == 2 && Has(_town, _grain) == 0, "both leave in the same moment: the last grain is sold once");
        Ok(_anna.Gold == 10000 - 280 && _bert.Gold == 5000 - 20, "and each pays for the own part");
        Ok(Host.Outbox.Count(m => m.To == _annaPeer) == 1 && Host.Outbox.Count(m => m.To == _bertPeer) == 1, "each gets only the own report");
    }

    static void Hostile()
    {
        string before = Side.Orders.Write();
        void No(string what, UccRequest request)
        {
            UccReply reply = Raw(_bertPeer, request);
            Ok((reply == null || reply.Code != Answer.Ok) && Side.Orders.Write() == before, what + ": " + (reply == null ? "ignored" : reply.Text ?? "code " + reply.Code));
        }
        No("5000 days", Orders(true, 5000, 20, true));
        No("-7 days", Orders(true, -7, 20, true));
        No("all the gold", Orders(true, 7, 100, true));
        No("minus 5%", Orders(true, 7, -5, true));
        No("an unknown request", new UccRequest { Session = 77, Kind = 55 });
        No("another version", new UccRequest { Session = 77, Kind = Ask.Orders, Protocol = 9, Days = 7, Percent = 1 });
        No("resetting nobody", new UccRequest { Session = 77, Kind = Ask.Reset });
        No("resetting another player's companion", new UccRequest { Session = 77, Kind = Ask.Reset, Hero = "Hero_companion_1" });
        No("resetting another player", new UccRequest { Session = 77, Kind = Ask.Reset, Hero = "Hero_Player1" });
        No("resetting oneself", new UccRequest { Session = 77, Kind = Ask.Reset, Hero = "Hero_Player2" });
        UccRequest repeated = Orders(false, 7, 20, false);
        repeated.Number = 5;
        No("an old message sent again", repeated);
        Ok(Raw(MakePeer(null), Orders(true, 7, 20, true)) == null && Side.Orders.Write() == before, "somebody who is no player: ignored");
    }

    static void Broken()
    {
        MobileParty party = _anna.PartyBelongedTo;
        Food(_town, (_grain, 50), (_fish, 50), (_meat, 50), (_butter, 50));
        Food(_anna);
        World.Set(_anna, "_gold", 10000);
        int total = _anna.Gold + _town.Town.Gold, calls = 0;
        var fault = new Harmony("fault");
        Fault.After = () => ++calls == 3;
        fault.Patch(AccessTools.Method(typeof(ItemRoster), "AddToCounts", new[] { typeof(EquipmentElement), typeof(int) }), postfix: new HarmonyMethod(typeof(Fault), "Throw"));
        Leave(_anna, _town);
        fault.UnpatchAll("fault");
        int worth = party.ItemRoster.Sum(e => e.Amount * e.EquipmentElement.Item.Value);
        Ok(calls == 3 && worth > 0 && _anna.Gold == 10000 - worth && _anna.Gold + _town.Town.Gold == total, "an error halfway: paid exactly for what is in the bags (" + Show(party) + "), and the game goes on");
    }

    static class Fault
    {
        public static Func<bool> After;
        public static void Throw() { if (After()) throw new InvalidOperationException("test"); }
    }

    static void Conservation()
    {
        var random = new Random(11);
        ItemObject[] foods = { _grain, _fish, _meat, _butter };
        int wrong = 0, trips = 0;
        for (int run = 0; run < 400; run++)
        {
            Hero hero = random.Next(2) == 0 ? _anna : _bert;
            MobileParty party = hero.PartyBelongedTo;
            Settlement place = random.Next(3) == 0 ? _village : _town;
            if (random.Next(4) == 0) Food(place, foods.Select(f => (f, random.Next(1, 40))).ToArray());
            if (random.Next(3) == 0) Food(hero, foods.Where(_ => random.Next(2) == 0).Select(f => (f, random.Next(1, 30))).ToArray());
            World.Set(hero, "_gold", random.Next(0, 4000));
            var order = Side.Orders.Of(hero.StringId);
            order.Days = new[] { 7, 14, 21, 28 }[random.Next(4)]; order.Percent = new[] { 1, 5, 10, 20 }[random.Next(4)]; order.Morale = random.Next(2) == 0;
            Hunger.PerDay[party] = (float)(random.NextDouble() * 6);
            Load.Land = random.Next(0, 900);
            SettlementComponent shop = place.SettlementComponent;
            int gold = hero.Gold, sum = gold + shop.Gold;
            float weight = party.TotalWeightCarried;
            int[] count = foods.Select(f => Has(party, f) + Has(place, f)).ToArray();
            Leave(hero, place);
            trips++;
            bool fine = hero.Gold + shop.Gold == sum && hero.Gold >= gold - gold * order.Percent / 100 && foods.Select((f, i) => Has(party, f) + Has(place, f) == count[i]).All(x => x)
                && foods.All(f => Has(place, f) >= 0) && (hero.Gold == gold || party.TotalWeightCarried <= Load.Land + 0.01) && party.TotalWeightCarried >= weight;
            if (!fine) wrong++;
        }
        Load.Land = 10000;
        Hunger.PerDay[_anna.PartyBelongedTo] = 2;
        Hunger.PerDay[_bert.PartyBelongedTo] = 1;
        Ok(wrong == 0, trips + " random trips: no gold or food appears or disappears, the gold limit and the load are kept");
    }

    class Store : IDataStore
    {
        public string Value;
        public bool Loading;
        public bool IsSaving => !Loading;
        public bool IsLoading => Loading;
        public bool SyncData<T>(string key, ref T data) { if (Loading) data = (T)(object)Value; else Value = (string)(object)data; return true; }
    }

    static void Saving()
    {
        Raw(_annaPeer, Orders(true, 28, 1, false, 1));
        Side.Orders.Put(new Order { Hero = "strange|id\n,%", Active = true, Days = 7, Percent = 10 });
        string before = Side.Orders.Write();

        // The game's own save system and its own store for behaviours.
        SaveManager.InitializeGlobalDefinitionContext();
        Type store = typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.CampaignBehaviorDataStore");
        object data = Activator.CreateInstance(store, true);
        On(Host);
        store.GetMethod("SaveBehaviorData", Any).Invoke(data, new object[] { new OrdersBehavior() });
        var driver = new InMemDriver();
        SaveOutput saved = SaveManager.Save(data, new MetaData(), "world", driver);
        Ok(saved.Successful, "the game's save system writes the orders");
        LoadResult loaded = SaveManager.Load("world", driver, true);
        loaded.InitializeObjects();
        loaded.AfterInitializeObjects();
        Side.Load(null);
        store.GetMethod("LoadBehaviorData", Any).Invoke(loaded.Root, new object[] { new OrdersBehavior() });
        Ok(loaded.Successful && Side.Orders.Write() == before && Side.Orders.Of(_anna.StringId).Days == 28, "every player's orders are back after a restart");
        var records = (IDictionary)((IDictionary)World.Get(loaded.Root, "_behaviorDict")).Values.Cast<object>().Select(x => World.Get(x, "_records")).First();
        Ok(records.Values.Cast<object>().All(v => v is string), "the save holds one plain string, so it loads without the module");

        // The player comes back: a new campaign object, the mod's dialogue as the save left it.
        Choose(false, 14, 5, true);
        World.Set(typeof(Client), "_campaign", null);
        Turn(3);
        Ok(Q<bool>("active") && Q<byte>("sDays") == 28 && Q<byte>("goldMax") == 1 && !Q<bool>("improveM"), "after a rejoin the dialogue shows the player's own orders");
        Ok(Side.Orders.Write() == before, "and the server's copy is unchanged");

        On(Host);
        Side.Load(null);
        store.GetMethod("LoadBehaviorData", Any).Invoke(Activator.CreateInstance(store, true), new object[] { new OrdersBehavior() });
        Ok(Side.Orders.Count == 0, "a world without any data starts without orders");
        Side.Load(before.Replace("O|Player1|1|28", "O|Player1|1|2x8"));
        Ok(Side.Orders.Write().Contains("2x8") && Side.Orders.Count == Side.Orders.Write().Split('\n').Count(l => l.StartsWith("O|")) - 1, "a damaged line is kept and the others still load");
        Side.Load("useful-companions-coop-orders 2\nwhatever");
        UccReply reply = Raw(_annaPeer, Orders(true, 7, 5, true, 1));
        Ok(Side.Orders.Write() == "useful-companions-coop-orders 2\nwhatever" && reply.Code == Answer.Refused, "data of a newer version is kept and nothing is done");

        var keeper = (CampaignBehaviorBase)Activator.CreateInstance(typeof(SubModule).Assembly.GetType("UsefulCompanionsCoopCompat.KeepOrders"), true);
        var next = new Store();
        keeper.SyncData(new Store { Loading = true, Value = before });
        keeper.SyncData(next);
        Ok(next.Value == before && keeper.StringId == new OrdersBehavior().StringId, "if the server part can't start, the saved orders are saved again as they were");
        Side.Load(before);
    }

    static void Points(Hero hero, Random random)
    {
        foreach (CharacterAttribute a in Campaign.Current.AllCharacterAttributesForTest()) ((PropertyOwner<CharacterAttribute>)World.Get(hero, "_characterAttributes")).SetPropertyValue(a, random.Next(1, 11));
        foreach (SkillObject s in TaleWorlds.CampaignSystem.Extensions.Skills.All)
        {
            hero.SetSkillValue(s, random.Next(0, 280));
            ((PropertyOwner<SkillObject>)World.Get(hero.HeroDeveloper, "_newFocuses")).SetPropertyValue(s, random.Next(0, 6));
        }
        hero.HeroDeveloper.UnspentAttributePoints = random.Next(3);
        hero.HeroDeveloper.UnspentFocusPoints = random.Next(3);
    }

    static IEnumerable<CharacterAttribute> AllCharacterAttributesForTest(this Campaign _) => TaleWorlds.CampaignSystem.Extensions.Attributes.All;

    static string Look(Hero hero) => string.Join(",", TaleWorlds.CampaignSystem.Extensions.Attributes.All.Select(a => hero.GetAttributeValue(a))) + "|" + string.Join(",", TaleWorlds.CampaignSystem.Extensions.Skills.All.Select(s => hero.HeroDeveloper.GetFocus(s)))
        + "|" + hero.HeroDeveloper.UnspentAttributePoints + "|" + hero.HeroDeveloper.UnspentFocusPoints;

    static void Resetting()
    {
        MethodInfo original = _mod.GetType("UsefulCompanions.Utils.UCHeroManip").GetMethod("SoftRespec");
        On(null);
        int different = 0, changed = 0;
        for (int seed = 0; seed < 3000; seed++)
        {
            Points(_cook, new Random(seed));
            original.Invoke(null, new object[] { _cook });
            string theirs = Look(_cook);
            Points(_cook, new Random(seed));
            string start = Look(_cook);
            new SkillReset(_cook).Apply();
            if (Look(_cook) != theirs) different++;
            if (Look(_cook) != start) changed++;
        }
        Ok(different == 0 && changed > 2000, "3,000 random companions: the same result as the mod's own code");

        Points(_cook, new Random(1));
        int Total(Hero h) => TaleWorlds.CampaignSystem.Extensions.Attributes.All.Sum(a => h.GetAttributeValue(a)) * 1000 + h.HeroDeveloper.UnspentAttributePoints * 1000 + TaleWorlds.CampaignSystem.Extensions.Skills.All.Sum(s => h.HeroDeveloper.GetFocus(s)) + h.HeroDeveloper.UnspentFocusPoints;
        int total = Total(_cook);
        string before = Look(_cook);
        Talking = _cook;
        On(Pc);
        Said.Clear();
        Call(_dialogues, "Respec_Companion_Consequence");
        Ok(Look(_cook) == before && (bool)World.Get(_dialogues, "temp"), "on the PC: the companion agrees, and nothing is changed there");
        Deliver(Pc, Host, _annaPeer);
        Ok(Look(_cook) != before && Total(_cook) == total, "the server gives the points back, none are won or lost");
        Deliver(Host, Pc, _serverPeer, to => to == _annaPeer);
        Ok(Said.Single().Contains("got back"), "message: " + Said.FirstOrDefault());
        Call(_dialogues, "Respec_Companion_Consequence");
        Ok(!(bool)World.Get(_dialogues, "temp") && Pc.Outbox.Count == 0, "a second time: the companion says there is nothing to change");
        string after = Look(_cook);
        Side.Options.ReadOwn(new[] { "SkillReset=false" });
        Points(_cook, new Random(1));
        Ok(Raw(_annaPeer, new UccRequest { Session = 1, Kind = Ask.Reset, Hero = "Hero_companion_1" }).Code == Answer.Refused, "switched off by the host: refused");
        Side.Options.ReadOwn(new[] { "SkillReset=true" });
    }

    public static Hero Talking;
    public static bool TalkTo(ref Hero __result) { __result = Talking; return false; }

    static void Daily()
    {
        On(Host);
        MobileParty party = _anna.PartyBelongedTo;
        Learned.Clear();
        Hero scout = MakeHero("scout", _anna.Clan, 0);
        World.Set(scout, "_partyBelongedTo", party);
        World.Set(party, "Scout", scout);
        CharacterObject looter = MakeTroop("looter"), archer = MakeTroop("archer");
        foreach (var troop in new[] { looter, archer }) World.Set(troop, "Level", 11);
        party.PrisonRoster.AddToCounts(looter, 4);
        party.PrisonRoster.AddToCounts(archer, 2);
        _cook.SetSkillValue(DefaultSkills.Charm, 60);
        // A lord of no player's clan, and a player who is offline.
        Hero lord = MakeHero("lord", MakeClan("lords", _north, 500), 0);
        MakeParty(lord);
        World.Set(_bertPeer, "_connectionState", ConnectionState.Disconnected);

        CampaignEventDispatcher.Instance.DailyTick();
        string Of(Hero hero) => Learned.TryGetValue(hero, out var list) ? string.Join(", ", list) : "nothing";
        Ok(Of(scout) == "Roguery 30, Scouting 25", "scout: " + Of(scout));
        Ok(Of(_cook).StartsWith("Charm 50, Steward 25"), "quartermaster: " + Of(_cook));
        int xp = party.PrisonRoster.GetElementXp(looter) + party.PrisonRoster.GetElementXp(archer);
        Ok(xp == 8 || party.PrisonRoster.GetElementXp(looter) == 4, "the quartermaster talks to both groups of prisoners: " + party.PrisonRoster.GetElementXp(looter) + " and " + party.PrisonRoster.GetElementXp(archer));
        Ok(Of(lord) == "nothing" && Of(_bert) == "nothing" && Of(_bertCook) == "nothing", "other clans, and the party of a player who is offline, get nothing");
        World.Set(_bertPeer, "_connectionState", ConnectionState.Connected);
        for (int i = 0; i < 200; i++) Work.PrisonerDay(party);
        Ok(party.PrisonRoster.GetElementXp(looter) < 4 * 50 + 10 && party.PrisonRoster.GetElementXp(archer) < 2 * 50 + 10, "and stops when they are ready to join");
        party.PrisonRoster.Clear();

        // A governor.
        World.Set(_town.Town, "_governor", scout);
        World.Set(scout, "_governorOf", _town.Town);
        World.Set(Realm, "_towns", new MBList<Town> { _town.Town });
        World.Set(_town.Town, "_tradeTax", 400);
        World.Set(_town, "_boundVillages", new MBList<Village> { _village.Village });
        World.Set(_town, "_readyMilitia", 100f);
        World.Set(_town.Town, "_loyalty", 60f);
        World.Set(_town.Town, "FoodStocks", 1000f);
        Learned.Clear();
        Work.GovernorDay(_town.Town);
        string learned = Of(scout);
        Ok(learned.StartsWith("Trade 40, Engineering 50, ") && learned.Contains(" 5, Steward ") && learned.EndsWith("Charm 60"), "governor: " + learned);
        World.Set(_town.Town, "_governor", null);

        // A caravan of Anna's.
        Hero trader = MakeHero("trader", _anna.Clan, 0);
        MobileParty caravan = MakeParty(trader);
        var trade = World.New<CaravanPartyComponent>();
        World.Set(trade, "_leader", trader);
        World.Set(caravan, "_partyComponent", trade);
        World.Set(caravan, "IsCaravan", true);
        World.Set(caravan, "_partyTradeGold", 1950);
        CharacterObject guard = MakeTroop("guard"), other = MakeTroop("other");
        var culture = World.New<CultureObject>();
        foreach (var t in new[] { guard, other }) World.Set(t, "_occupation", Occupation.CaravanGuard);
        World.Set(guard, "_culture", culture);
        World.Set(_town, "Culture", culture);
        World.Set(guard, "Level", 20);
        Troops.Add(guard); Troops.Add(other);
        Learned.Clear();
        CampaignEventDispatcher.Instance.OnSettlementEntered(caravan, _town, null);
        Ok(caravan.MemberRoster.GetTroopCount(guard) == 4 && caravan.PartyTradeGold == 1550, "a caravan hires 4 guards for 100 each and keeps 1,500 in reserve");
        Ok(Of(trader).StartsWith("Trade 10, Leadership "), "its leader learns: " + Of(trader));
        World.Set(caravan, "_partyTradeGold", 100);
        CampaignEventDispatcher.Instance.OnSettlementEntered(caravan, _town, null);
        Ok(caravan.MemberRoster.GetTroopCount(guard) == 4 && caravan.PartyTradeGold == 100, "a poor caravan hires nobody");

        int gold = _anna.Gold;
        Work.TournamentWon(trader.CharacterObject);
        Ok(_anna.Gold == gold + 500, "a companion wins a tournament: 500 for the clan's leader");
        Work.TournamentWon(_anna.CharacterObject);
        Work.TournamentWon(lord.CharacterObject);
        Work.TournamentWon(guard);
        Ok(_anna.Gold == gold + 500, "not for players, other clans or troops");
        Side.Options.ReadOwn(new[] { "CompanionXp=false", "GovernorXp=false", "PrisonerRecruiting=false", "CaravanRecruiting=false", "TournamentGold=false" });
        Learned.Clear();
        World.Set(caravan, "_partyTradeGold", 5000);
        party.PrisonRoster.AddToCounts(looter, 4);
        CampaignEventDispatcher.Instance.DailyTick();
        CampaignEventDispatcher.Instance.OnSettlementEntered(caravan, _town, null);
        Work.TournamentWon(trader.CharacterObject);
        Ok(Learned.Count == 0 && _anna.Gold == gold + 500 && caravan.PartyTradeGold == 5000, "every part can be switched off");
        Side.Options.ReadOwn(Options.Names.Select(n => n + "=true"));
        party.PrisonRoster.Clear();
    }

    static void Limits()
    {
        On(Host);
        MobileParty party = _anna.PartyBelongedTo;
        party.EffectiveScout.SetSkillValue(DefaultSkills.Roguery, 100);
        Ok(new PartyBase[] { party.Party }.All(p => Campaign.Current.Models.PartySizeLimitModel.GetPartyPrisonerSizeLimit(p).ResultNumber == 14), "the scout's roguery adds 4 prisoners, as the player's PC shows");
        MobileParty lords = Parties.First(p => p.LeaderHero.StringId == "lord");
        lords.LeaderHero.SetSkillValue(DefaultSkills.Roguery, 100);
        Ok(Campaign.Current.Models.PartySizeLimitModel.GetPartyPrisonerSizeLimit(lords.Party).ResultNumber == 10, "not for other clans");
        Ok(Campaign.Current.Models.ClanTierModel.GetCompanionLimit(_anna.Clan) == 7 && Campaign.Current.Models.ClanTierModel.GetPartyLimitForTier(_anna.Clan, 1) == 3 && Campaign.Current.Models.ClanTierModel.GetCompanionLimit(lords.ActualClan) == 3, "the host's extra companions and parties count for the players' clans only");
        // Against the mod's own model, over the same base.
        var theirs = (SettlementProsperityModel)Make("Models.UCSettlementProsperityModel");
        theirs.GetType().GetMethod("SetDecorated").Invoke(theirs, new object[] { new Growth() });
        World.Set(_town.Town, "_governor", party.EffectiveScout);
        World.Set(_enemyTown.Town, "_governor", lords.LeaderHero);
        var random = new Random(5);
        int different = 0, unlike = 0;
        for (int i = 0; i < 2000; i++)
        {
            Growth.Value = random.Next(-5, 9);
            Larder.Change = random.Next(-12, 6);
            party.EffectiveScout.SetSkillValue(DefaultSkills.Charm, random.Next(300));
            _town.Town.FoodStocks = random.Next(100);
            float mine = Campaign.Current.Models.SettlementProsperityModel.CalculateProsperityChange(_town.Town).ResultNumber;
            if (Math.Abs(mine - theirs.CalculateProsperityChange(_town.Town).ResultNumber) > 0.001f) different++;
            if (Campaign.Current.Models.SettlementProsperityModel.CalculateProsperityChange(_enemyTown.Town).ResultNumber != Growth.Value) unlike++;
        }
        Ok(different == 0, "a town short of food, 2,000 cases: the governor does the same as in the mod");
        Ok(unlike == 0, "towns without a player's governor grow as before");
        World.Set(_town.Town, "_governor", null);
        On(Pc);
        Ok(Campaign.Current.Models.PartySizeLimitModel.GetPartyPrisonerSizeLimit(party.Party).ResultNumber == 10, "nothing is added twice on a PC, where the mod does it itself");
    }

    static void Settings()
    {
        var options = new Options();
        Ok(Options.Names.All(options.On) && options.PartyLimits && options.GovernorProsperity && !options.ClanLimits, "defaults: everything on, clan limits off as in the mod");
        options.ReadOwn(new[] { "# Quartermaster=false", "; x", "", "  quartermaster =  FALSE ", "Nonsense=1", "CompanionXp=maybe", "GovernorXp=0" });
        Ok(!options.On("Quartermaster") && options.On("CompanionXp") && !options.On("GovernorXp"), "the file is read, comments and nonsense are skipped");
        Ok(options.ReadMods("<properties><UC_party_size_model value=\"False\"/><clan_member_limit_boost value=\"70000\"/><caravanXP_to_player value=\"True\"/></properties>") == 2 && !options.PartyLimits && options.Mods("clan_member_limit_boost") == 0 && options.Mods("caravanXP_to_player") == 1, "the mod's config.xml is read, impossible numbers are skipped");
        string shipped = Path.Combine(Environment.GetEnvironmentVariable("MODULE_SOURCE") ?? "", "Settings", Options.FileName);
        if (File.Exists(shipped))
        {
            string[] names = File.ReadAllLines(shipped).Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('=')[0].Trim()).ToArray();
            Ok(names.OrderBy(n => n).SequenceEqual(Options.Names.OrderBy(n => n)), "the file that comes with the module lists every setting");
        }
        else Ok(false, "the module's settings file was not found at " + shipped);
        // Which file counts.
        string module = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(typeof(SubModule).Assembly.Location)));
        string mine = Path.Combine(module, "Settings", "UsefulCompanions", "config.xml"), shared = Path.Combine(Path.GetDirectoryName(module), "CoopSettingsSync"), folder = Path.Combine(shared, "Settings", "ModSettings", "UsefulCompanions");
        Func<int, string> limit = n => "<properties><clan_member_limit_boost value=\"" + n + "\"/></properties>";
        Directory.CreateDirectory(Path.GetDirectoryName(mine));
        string before = File.Exists(mine) ? File.ReadAllText(mine) : null;
        try
        {
            File.WriteAllText(mine, limit(3));
            Ok(Options.ReadForServer().Mods("clan_member_limit_boost") == 3, "without Coop Settings Sync the module's own folder counts");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(shared, "Settings", "config.xml"), limit(8));
            Ok(Options.ReadForServer().Mods("clan_member_limit_boost") == 3, "another mod's config.xml in the shared folder is not taken");
            File.WriteAllText(Path.Combine(folder, "config.xml"), limit(5));
            Ok(Options.ReadForServer().Mods("clan_member_limit_boost") == 5, "the folder of Coop Settings Sync comes first, in any subfolder");
        }
        finally
        {
            if (before == null) File.Delete(mine); else File.WriteAllText(mine, before);
            if (Directory.Exists(shared)) Directory.Delete(shared, true);
        }
        // The names and defaults of the real mod.
        var loader = World.New(_mod.GetType("UsefulCompanions.UsefulCompanions"));
        var config = (IDictionary)World.Get(loader, "configMod") ?? NewConfig(loader);
        try { _mod.GetType("UsefulCompanions.UsefulCompanions").GetMethod("NoHarmonyInit").Invoke(loader, null); } catch (TargetInvocationException) { /* goes on to its log file */ }
        var fresh = new Options();
        bool same = true;
        foreach (string name in new[] { "UC_party_size_model", "UC_prosperity_model", "UC_clan_tier_model", "clan_member_limit_boost", "clan_party_limit_boost", "caravanXP_to_player" })
            same &= config.Contains(name) && Convert.ToInt32(World.Get(config[name], "Item1")) == fresh.Mods(name);
        Ok(same, "the mod's setting names and defaults compared with the real mod's");
    }

    static IDictionary NewConfig(object loader)
    {
        FieldInfo field = World.Field(loader.GetType(), "configMod");
        var made = (IDictionary)Activator.CreateInstance(field.FieldType);
        field.SetValue(loader, made);
        return made;
    }

    static void PlayerSide()
    {
        MobileParty party = _anna.PartyBelongedTo;
        On(Pc);
        Choose(true, 14, 20, true);
        Food(_town, (_grain, 50));
        Food(_anna);
        On(Pc);
        int gold = _anna.Gold;
        Call(_dialogues, "Q_auto_buy_food", party, _town);
        Ok(party.ItemRoster.TotalFood == 0 && Has(_town, _grain) == 50 && _anna.Gold == gold, "the mod's own shopping never runs on a PC in co-op, so no food appears twice");

        MobileParty caravan = Parties.First(p => p.LeaderHero.StringId == "trader");
        World.Set(caravan, "_partyTradeGold", 5000);
        int men = caravan.MemberRoster.TotalManCount;
        object main = Make("Behaviors.UCMainBehavior");
        using (new AllowedThread()) Call(main, "OnSettlementEntered", caravan, _town, null);
        Ok(caravan.MemberRoster.TotalManCount == men && caravan.PartyTradeGold == 5000, "its caravan guards don't appear on one PC only");
        Call(main, "OnDailyTick");
        Call(main, "OnBuildingLevelChanged", null, null, 1);
        Call(Make("Behaviors.UCRewards"), "OnTournamentWon", caravan.LeaderHero.CharacterObject, null, null, null);
        object heal = Make("Behaviors.UCPartyHeal");
        foreach (string name in new[] { "OnMapEventEnded", "OnPlayerBattleEnd" }) Call(heal, name, new object[] { null });
        Ok(_anna.Gold == gold, "its daily work, tournament gold and second healing after battles don't run on a PC");

        object hideout = Make("Dialogues.UCHideoutMenus");
        var bandits = new[] { MakeParty(MakeHero("bandit1", MakeClan("b1", null, 0), 0)), MakeParty(MakeHero("bandit2", MakeClan("b2", null, 0), 0)), MakeParty(MakeHero("bandit3", MakeClan("b3", null, 0), 0)) };
        CharacterObject thug = MakeTroop("thug");
        Settlement den = MakeTown("hideout_1", _north, 0, village: true);
        World.Set(den, "Hideout", World.New<Hideout>());
        foreach (MobileParty b in bandits) { On(null); b.MemberRoster.AddToCounts(thug, 15); ((MBList<MobileParty>)World.Get(den, "_partiesCache")).Add(b); }
        On(Pc);
        Here = den;
        var args = new MenuCallbackArgs(World.New<MenuContext>(), null);
        bool shown = (bool)Call(hideout, "Engineer_bandit_hideout_condition", args);
        Ok(shown && !args.IsEnabled && args.Tooltip.ToString().Contains("co-op"), "luring bandits out is greyed out: " + args.Tooltip);
        int healthy = bandits.Sum(b => b.MemberRoster.TotalHealthyCount);
        Menu = "hideout_lure_wait";
        Call(hideout, "Hideout_lure_wait_on_consequence", args);
        Ok(Menu == "hideout_place" && bandits.Sum(b => b.MemberRoster.TotalHealthyCount) == healthy, "and does nothing if it is reached anyway");

        Talking = _cook;
        World.Set(Game.Current, "PlayerTroop", _anna.CharacterObject);
        Ok((bool)Call(_dialogues, "Respec_Companion_Condition"), "the own companion can be asked to change skills");
        World.Set(_bert, "_clan", _anna.Clan);
        Talking = _bert;
        Ok(!(bool)Call(_dialogues, "Respec_Companion_Condition"), "another player in the same clan can't");
        Ok(!(bool)Call(_dialogues, "Clan_member_manage_inventory_condition"), "and their baggage can't be opened");
        World.Set(_bert, "_clan", Registry["Clan_Player2"]);
        Talking = caravan.LeaderHero;
        Ok((bool)Call(_dialogues, "Clan_member_manage_inventory_condition"), "that of the own clan's parties can");
    }

    public static Settlement Here;
    public static bool IsHere(ref Settlement __result) { __result = Here; return false; }
    public static bool MyClan(ref Clan __result) { __result = _anna.Clan; return false; }

    static void Heirs()
    {
        On(Host);
        Side.Orders.Put(new Order { Hero = _anna.StringId, Active = true, Days = 21, Percent = 10, Morale = false });
        Hero heir = MakeHero("heir_1", _anna.Clan, 0);
        World.Set(heir, "_partyBelongedTo", _anna.PartyBelongedTo);
        MessageBroker.Instance.Publish(null, new ChangePlayerCharacterAfterHeirSelection(_anna, heir));
        GameThread.Instance.Update(TimeSpan.Zero);
        Ok(Side.Orders.Of(_anna.StringId).Active && !Side.Orders.Of(heir.StringId).Active, "an heir Coop did not accept gets nothing");
        var next = new Player("a", "Hero_heir_1", _annaPlayer.MobilePartyId, _annaPlayer.ClanId, "");
        MessageBroker.Instance.Publish(null, new ChangePlayerCharacterAfterHeirSelection(_anna, heir));
        Ok(Host.Players.ReplacePlayer(_annaPlayer, next), "Coop accepts the heir");
        GameThread.Instance.Update(TimeSpan.Zero);
        Ok(!Side.Orders.Of(_anna.StringId).Active && Side.Orders.Of(heir.StringId).Days == 21, "the quartermaster's orders stay with the player");
    }

    static void SinglePlayer()
    {
        On(null);
        ModInformation.IsServer = false;
        MobileParty party = _anna.PartyBelongedTo;
        Choose(true, 14, 20, true);
        Food(_town, (_grain, 50), (_fish, 50));
        Food(_anna);
        Here = null;
        World.Set(_anna, "_gold", 10000);
        World.Set(Game.Current, "PlayerTroop", _anna.CharacterObject);
        World.Set(Realm, "MainParty", party);
        Call(_dialogues, "Q_auto_buy_food", party, _town);
        Ok(party.ItemRoster.TotalFood > 0, "the mod's own shopping runs as it always did: " + Show(party));
        Pc.Outbox.Clear();
        _seconds += 100;
        Client.Tick();
        Ok(Pc.Outbox.Count == 0 && Q<bool>("active") && Q<byte>("goldMax") == 20, "nothing is sent or changed");
        Talking = _cook;
        Points(_cook, new Random(1));
        string before = Look(_cook);
        Call(_dialogues, "Respec_Companion_Consequence");
        Ok(Look(_cook) != before && (bool)World.Get(_dialogues, "temp"), "the mod resets skills by itself");
    }
}
