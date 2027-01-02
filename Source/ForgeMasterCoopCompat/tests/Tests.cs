using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Common;
using Common.Messaging;
using Common.Network;
using ForgeMasterCoopCompat;
using ForgeMasterCoopCompat.Net;
using GameInterface.Services.ItemRosters.Messages;
using GameInterface.Services.Players.Data;
using HarmonyLib;
using LiteNetLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;
using static World;
using Side = ForgeMasterCoopCompat.Server;

/// <summary>Round numbers. The real model needs every perk of the game.</summary>
class Anvil : DefaultSmithingModel
{
    public override int GetEnergyCostForSmithing(ItemObject item, Hero hero) => 30;
    public override int GetEnergyCostForSmelting(ItemObject item, Hero hero) => 10;
    public override int GetSkillXpForSmithingInFreeBuildMode(ItemObject item) => 40;
    public override int GetSkillXpForSmelting(ItemObject item) => 7;
    public override int GetEnergyCostForRefining(ref Crafting.RefiningFormula formula, Hero hero) => 6;
    public override int GetSkillXpForRefining(ref Crafting.RefiningFormula formula) => 30;
    public override int GetSkillXpForSmithingInCraftingOrderMode(ItemObject item) => 20;
    public override int[] GetSmeltingOutputForItem(ItemObject item) => new[] { 0, 0, 0, 0, 2, 0, 0, 0, -1 };
}

static class Tests
{
    static int _count, _failed;
    static void Ok(bool good, string what) { _count++; if (!good) _failed++; Console.WriteLine((good ? "  ok    " : "  FAIL  ") + what); }

    static void Part(string name, Action test)
    {
        Console.WriteLine(name);
        try { test(); }
        catch (Exception e) { _count++; _failed++; Console.WriteLine("  FAIL  stopped by " + (e is TargetInvocationException ? e.InnerException : e)); }
    }

    static Assembly _mod;
    static Hero _anna, _bert, _helper, _bertHelper;
    static Settlement _town, _village;
    static ItemObject _plate, _grain;
    static ItemModifier _fine, _foreign;
    static NetPeer _annaPeer, _bertPeer, _serverPeer;
    static readonly Dictionary<Hero, int> Stamina = new();
    static double _seconds;
    static readonly List<(ItemRoster Roster, ItemObject Item, int Amount)> Passed = new();

    static ItemRoster Bag(Hero hero) => hero.PartyBelongedTo.ItemRoster;
    static object Call(string type, string method, params object[] with) => AccessTools.Method(_mod.GetType("ForgeMaster." + type, true), method).Invoke(null, with);
    static string Stock(Hero hero) => string.Join(" ", Bag(hero).Select(e => e.EquipmentElement.Item.StringId + (e.EquipmentElement.ItemModifier == null ? "" : "/" + e.EquipmentElement.ItemModifier.StringId) + "=" + e.Amount).OrderBy(x => x));
    static int Have(Hero hero, ItemObject item) => Bag(hero).Where(e => e.EquipmentElement.Item == item).Sum(e => e.Amount);

    static bool Craft(Hero smith, out EquipmentElement made)
    {
        object[] with = { _plate, smith, null };
        bool did = (bool)AccessTools.Method(_mod.GetType("ForgeMaster.Crafting.ForgeAction"), "TryCraft").Invoke(null, with);
        made = (EquipmentElement)with[2];
        return did;
    }
    static bool Smelt(EquipmentElement what, Hero smith) => (bool)Call("Crafting.ForgeAction", "TrySmelt", what, smith);

    static void Fill(Hero hero)
    {
        // Coop doesn't let a player's PC empty a baggage.
        bool server = ModInformation.IsServer, session = ForgeMasterCoopCompat.Coop.Network() != null;
        On(null);
        Bag(hero).Clear();
        foreach (ItemObject item in Materials) Bag(hero).AddToCounts(item, 50);
        Stamina[hero] = 100;
        if (session) On(server ? Host : Pc);
    }
    static readonly List<ItemObject> Materials = new();

    static FmcRequest Request(Hero smith, Action<FmcRequest> change = null)
    {
        var request = new FmcRequest { Protocol = 1, Session = 77, Number = ++_number, Smith = "Hero_" + smith.StringId, Item = "plate_body", Modifier = "", Materials = new List<string> { "ironIngot4" }, Amounts = new List<int> { -3 }, Stamina = 30, Experience = 40 };
        change?.Invoke(request);
        return request;
    }
    static int _number = 100;

    /// <summary>What the server answers to a message as it comes off the wire.</summary>
    static FmcReply Answer(NetPeer from, FmcRequest request)
    {
        On(Host);
        Host.Outbox.Clear();
        MessageBroker.Instance.Publish(from, request);
        Ears.Answer = null;
        MessageBroker.Instance.Subscribe<FmcReply>(Ears.Reply);
        Deliver(Host, Pc, _serverPeer);
        MessageBroker.Instance.Unsubscribe<FmcReply>(Ears.Reply);
        return Ears.Answer;
    }

    public static int Run(bool withoutModule)
    {
        Part("setting up", Setup);
        if (_failed > 0) return 1;
        if (withoutModule) { Part("without the module", Without); return End(); }
        Part("single player", Single);
        Part("a player's PC and the server", Together);
        Part("an order for several", Orders);
        Part("the server's checks", Checks);
        Part("stamina settings in the game's own tabs", StaminaSettings);
        Part("trouble", Trouble);
        return End();
    }

    static int End() { Console.WriteLine(_failed == 0 ? "all " + _count + " passed" : _failed + " of " + _count + " FAILED"); return _failed; }

    static void Setup()
    {
        AccessTools.Method(typeof(GameThread), "Initialize")?.Invoke(GameThread.Instance, null);
        World.Set(GameThread.Instance, "m_GameLoopThreadId", Environment.CurrentManagedThreadId);
        Create();
        Type shop = AccessTools.TypeByName("GameInterface.Services.ItemRosters.Patches.ItemRosterPatch");
        new Harmony("coop").CreateClassProcessor(shop).Patch();
        var screen = new Harmony("screen");
        screen.Patch(AccessTools.Method(typeof(Hero), "AddSkillXp"), new HarmonyMethod(typeof(Screen), "Learn") { priority = Priority.Last });
        screen.Patch(AccessTools.Method(typeof(TaleWorlds.CampaignSystem.Party.PartyBase), "SetVisualAsDirty"), new HarmonyMethod(typeof(Screen), "Skip"));
        screen.Patch(AccessTools.PropertyGetter(typeof(Hero), "IsWounded"), new HarmonyMethod(typeof(Screen), "Healthy"));
        screen.Patch(AccessTools.PropertyGetter(typeof(ItemObject), "Tierf"), new HarmonyMethod(typeof(Tests), nameof(Fourth)));
        MessageBroker.Instance.Subscribe<ItemRosterUpdated>(Ears.Hear);
        InformationManager.DisplayMessageInternal += m => Said.Add(m.Information);

        World.Set(World.Get(Realm, "_gameModels"), "SmithingModel", new Anvil());
        MBObjectManager.Instance.RegisterType<ItemModifier>("ItemModifier", "ItemModifiers", 6u);
        var smithy = Fake.Of<ICraftingCampaignBehavior>((m, a) =>
        {
            if (m.Name == "GetHeroCraftingStamina") return Stamina[(Hero)a[0]];
            if (m.Name == "SetHeroCraftingStamina") Stamina[(Hero)a[0]] = (int)a[1];
            return null;
        });
        World.Set(Realm, "_campaignBehaviorManager", Fake.Of<ICampaignBehaviorManager>((m, a) => m.Name == "GetBehavior" && m.GetGenericArguments()[0] == typeof(ICraftingCampaignBehavior) ? smithy : null));

        Kingdom north = MakeKingdom("north");
        _town = MakeTown("town_ES1", north, 5000);
        _village = MakeTown("village_ES1_1", north, 0, village: true);
        _anna = MakeHero("Player1", MakeClan("Player1", null, 100), 10000);
        _bert = MakeHero("Player2", MakeClan("Player2", null, 50), 5000);
        _helper = MakeHero("companion_1", _anna.Clan, 0);
        _bertHelper = MakeHero("companion_2", _bert.Clan, 0);
        MakeParty(_anna, _helper);
        MakeParty(_bert, _bertHelper);
        Me = _anna;
        foreach (Hero hero in new[] { _anna, _bert, _helper, _bertHelper })
        {
            Stamina[hero] = 100;
            ((PropertyOwner<SkillObject>)World.Get(hero, "_heroSkills")).SetPropertyValue(DefaultSkills.Crafting, 300);
        }

        // The game's materials. The mod asks the game for the ingots and finds cloth and leather by their names.
        var defaults = World.New<DefaultItems>();
        World.Set(Realm, "DefaultItems", defaults);
        foreach (var (field, id) in new[] { ("_itemIronOre", "iron"), ("_itemHardwood", "hardwood"), ("_itemCharcoal", "charcoal"), ("_itemIronIngot1", "ironIngot1"), ("_itemIronIngot2", "ironIngot2"), ("_itemIronIngot3", "ironIngot3"), ("_itemIronIngot4", "ironIngot4"), ("_itemIronIngot5", "ironIngot5"), ("_itemIronIngot6", "ironIngot6"), ("_itemTools", "tools") })
        {
            ItemObject item = Good(id);
            World.Set(defaults, field, item);
            if (id != "tools" && id != "iron") Materials.Add(item);
        }
        foreach (string id in new[] { "hides", "leather", "linen", "wool", "felt", "cotton", "fur", "velvet" }) Materials.Add(Good(id));
        _grain = Good("grain");

        _fine = new ItemModifier { StringId = "fine_plate" };
        _foreign = new ItemModifier { StringId = "bent_shield" };
        foreach (ItemModifier m in new[] { _fine, _foreign }) MBObjectManager.Instance.RegisterObject(m);
        var group = new ItemModifierGroup("plate");
        group.AddItemModifier(_fine);
        _plate = MakeItem("plate_body", 5000, 20, food: false);
        var armour = (ArmorComponent)World.New(typeof(ArmorComponent));
        World.Set(armour, "ItemModifierGroup", group);
        World.Set(_plate, "ItemComponent", armour);
        World.Set(_plate, "Type", ItemObject.ItemTypeEnum.BodyArmor);

        Host = MakeMachine(true);
        Pc = MakeMachine(false);
        On(Host);
        var anna = new Player("anna", "Hero_Player1", "MobileParty_party_Player1", "Clan_Player1", "") ;
        var bert = new Player("bert", "Hero_Player2", "MobileParty_party_Player2", "Clan_Player2", "");
        foreach (Player p in new[] { anna, bert }) if (!Host.Players.AddPlayer(p)) throw new Exception("player not accepted");
        _annaPeer = MakePeer(anna);
        _bertPeer = MakePeer(bert);
        _serverPeer = World.New<NetPeer>();
        On(null);

        _mod = Assembly.Load("ForgeMaster");
        // How good an item gets is left to chance. Here it is always the same.
        new Harmony("dice").Patch(AccessTools.Method(_mod.GetType("ForgeMaster.Crafting.ForgeQuality"), "Roll"), new HarmonyMethod(typeof(Tests), nameof(Dice)));
        Place(_anna, _town);
        Place(_bert, _town);
        Fill(_anna);
        Ok(((IEnumerable)Call("Crafting.ForgeAction", "Recipe", _plate)).Cast<object>().Count() >= 2, "the mod's own recipe for plate armour works here");
    }

    public static bool Fourth(ref float __result) { __result = 4; return false; }
    public static bool Dice(ref ItemModifier __result) { __result = _fine; return false; }
    static ItemObject Good(string id) { ItemObject item = MakeItem(id, 20, 1, food: false); World.Set(item, "Type", ItemObject.ItemTypeEnum.Goods); return item; }
    // Coop's broker holds its listeners weakly, so they are kept here.
    static readonly Listener Ears = new();
    class Listener
    {
        public FmcReply Answer;
        public void Hear(MessagePayload<ItemRosterUpdated> p) => Passed.Add((p.What.Instance, p.What.Item, p.What.Amount));
        public void Reply(MessagePayload<FmcReply> p) => Answer = p.What;
    }

    static void Without()
    {
        On(Pc);
        Fill(_anna);
        Passed.Clear(); Sent.Clear();
        object[] may = { _plate, _anna, null };
        if (!(bool)AccessTools.Method(_mod.GetType("ForgeMaster.Crafting.ForgeAction"), "CanCraft").Invoke(null, may)) Console.WriteLine("        the mod says: " + may[2]);
        Ok(Craft(_anna, out _) && Have(_anna, _plate) == 1 && Sent.Count == 0 && Passed.Count == 0, "the fault: the item appears on this PC, and nothing is sent to anyone");
    }

    static void Single()
    {
        On(null);
        Client.Seconds = () => _seconds;
        Entry_("Tick");
        Ok(Craft(_anna, out EquipmentElement made) && made.ItemModifier == _fine && Have(_anna, _plate) == 1 && Stamina[_anna] == 70, "before any session: the mod works as it does without this module");
        On(Host); Entry_Server();
        On(Pc); Entry_("Tick");
        Ok(Client.Patched, "in a session the patches go in");
        On(null); Entry_("Tick");
        Fill(_anna);
        Ok(Craft(_anna, out _) && Have(_anna, _plate) == 1 && Stamina[_anna] == 70, "after leaving: the mod works by itself again");
        Ok(Smelt(Bag(_anna).First(e => e.EquipmentElement.Item == _plate).EquipmentElement, _anna) && Have(_anna, _plate) == 0, "melting too");
    }

    static void Entry_(string name) => AccessTools.Method(typeof(SubModule).Assembly.GetType("x") ?? typeof(Client).Assembly.GetType("ForgeMasterCoopCompat.Entry"), name).Invoke(null, null);
    static void Entry_Server() => Side.Start();

    static void Together()
    {
        On(Pc); Entry_("Tick");
        Fill(_anna); Learned.Clear(); Passed.Clear(); Sent.Clear(); Pc.Outbox.Clear(); Host.Outbox.Clear();
        string before = Stock(_anna);
        bool did = Craft(_anna, out EquipmentElement made);
        Ok(did && made.Item == _plate && made.ItemModifier == _fine, "the Forge tab is told yes, with the item and its quality");
        Ok(Stock(_anna) == before && Stamina[_anna] == 100 && !Learned.ContainsKey(_anna), "but this PC changes nothing by itself");
        Ok(Sent.Count == 1 && Sent[0] == typeof(FmcRequest) && Client.Waiting, "one request goes to the server");
        Deliver(Pc, Host, _annaPeer);
        Ok(Have(_anna, _plate) == 1 && Bag(_anna).Any(e => e.EquipmentElement.Item == _plate && e.EquipmentElement.ItemModifier == _fine), "the server makes it, with that quality");
        int used = Materials.Sum(m => 50 - Have(_anna, m));
        Ok(used > 0 && Materials.All(m => Have(_anna, m) <= 50), "it takes the materials (" + used + " pieces)");
        Ok(Stamina[_anna] == 70, "and the stamina");
        Ok(Learned[_anna].SequenceEqual(new[] { "Crafting 40" }), "and gives the experience");
        Ok(Passed.Count(p => p.Item == _plate && p.Amount == 1) == 1 && Passed.Count > 2 && Passed.All(p => p.Roster == Bag(_anna)), "Coop passes every change of the baggage on");
        Ok(Sent.Any(t => t.Name == "NetworkSetHeroCraftingStamina"), "and the stamina");
        Said.Clear();
        Deliver(Host, Pc, _serverPeer);
        Ok(!Client.Waiting && Said.Count == 0, "the answer arrives, and the next item can be made");

        Ok(Smelt(new EquipmentElement(_plate, _fine), _helper) && Have(_anna, _plate) == 1, "melting with a companion: asked, not done here");
        int metal = Materials.Sum(m => Have(_anna, m));
        Deliver(Pc, Host, _annaPeer);
        Ok(Have(_anna, _plate) == 0 && Materials.Sum(m => Have(_anna, m)) > metal && Stamina[_helper] == 90 && Learned[_helper].SequenceEqual(new[] { "Crafting 7" }), "the server melts it and gives the materials");
        Deliver(Host, Pc, _serverPeer);
        Ok(!Client.Waiting, "done");
    }

    static void Orders()
    {
        On(Pc);
        Fill(_anna);
        // The real window needs the game's screens, so the mod's order book is used by hand, as its TickBatch does.
        Type book = _mod.GetType("ForgeMaster.Crafting.ForgeBatch`1").MakeGenericType(typeof(EquipmentElement));
        int asked = 0;
        for (int i = 0; i < 5; i++)
        {
            On(Pc);
            bool first = Craft(_anna, out _), second = Craft(_anna, out _);
            if (first) asked++;
            Ok(i >= 3 || first && !second, "item " + (i + 1) + ": a second request has to wait for the first");
            Deliver(Pc, Host, _annaPeer);
            Deliver(Host, Pc, _serverPeer);
        }
        Ok(Have(_anna, _plate) == 3 && Stamina[_anna] == 10 && Said.Any(s => s.Contains("Not enough stamina")), "five asked for: three are made, then the smith is tired and the player is told");
        var tick = typeof(Client).GetMethod("Order", BindingFlags.NonPublic | BindingFlags.Static);
        Fill(_anna); On(Pc);
        Ok((bool)tick.Invoke(null, null), "the order goes on while nothing is open");
        Craft(_anna, out _);
        Ok(!(bool)tick.Invoke(null, null), "and waits while the server works");
        Deliver(Pc, Host, _annaPeer); Deliver(Host, Pc, _serverPeer);
        Ok((bool)tick.Invoke(null, null) && asked >= 3, "and goes on after the answer");
        Ok(Harmony.GetPatchInfo(AccessTools.Method(_mod.GetType("ForgeMaster.UI.CraftingVMMixin"), "TickBatch")).Prefixes.Any(p => p.owner == "coop.forgemastercoopcompat"), "the mod's own order handling asks for that");
    }

    static void Checks()
    {
        void No(string what, NetPeer from, FmcRequest request)
        {
            Stamina[_anna] = Math.Max(Stamina[_anna], what == "a tired smith" ? 0 : 100);
            string a = Stock(_anna), b = Stock(_bert);
            int s = Stamina[_anna];
            FmcReply answer = Answer(from, request);
            Ok(answer != null && !string.IsNullOrEmpty(answer.Problem) && Stock(_anna) == a && Stock(_bert) == b && Stamina[_anna] == s, what + ": \"" + (answer == null ? "no answer" : answer.Problem) + "\"");
        }
        Fill(_anna); Fill(_bert);
        FmcReply yes = Answer(_annaPeer, Request(_anna));
        Ok(yes != null && string.IsNullOrEmpty(yes.Problem) && Have(_anna, _plate) == 1, "a correct request is done");
        No("another player's smith", _bertPeer, Request(_anna));
        No("another player's companion", _annaPeer, Request(_bertHelper));
        No("an unknown item", _annaPeer, Request(_anna, r => r.Item = "moon"));
        No("a quality of other items", _annaPeer, Request(_anna, r => r.Modifier = "bent_shield"));
        No("more materials than there are", _annaPeer, Request(_anna, r => r.Amounts[0] = -51));
        No("the same material twice, together too much", _annaPeer, Request(_anna, r => { r.Materials.Add("ironIngot4"); r.Amounts = new List<int> { -40, -40 }; }));
        No("forging that gives materials", _annaPeer, Request(_anna, r => r.Amounts[0] = 500));
        No("something that is no material", _annaPeer, Request(_anna, r => r.Materials[0] = "plate_body"));
        No("lists that don't match", _annaPeer, Request(_anna, r => r.Amounts.Clear()));
        No("amounts beyond measure", _annaPeer, Request(_anna, r => r.Amounts[0] = int.MinValue));
        No("stamina below zero", _annaPeer, Request(_anna, r => r.Stamina = -5));
        No("melting what isn't there", _annaPeer, Request(_anna, r => { r.Smelt = true; r.Modifier = "fine_plate"; }));
        Stamina[_anna] = 29;
        No("a tired smith", _annaPeer, Request(_anna));
        Stamina[_anna] = 100;
        Place(_anna, _village);
        No("in a village", _annaPeer, Request(_anna));
        Place(_anna, null);
        No("on the road", _annaPeer, Request(_anna));
        Place(_anna, _town);
        No("another version", _annaPeer, Request(_anna, r => r.Protocol = 2));
        No("someone the server doesn't know", MakePeer(null), Request(_anna));
        FmcRequest twice = Request(_anna);
        Answer(_annaPeer, twice);
        int have = Have(_anna, _plate);
        Ok(Answer(_annaPeer, twice) == null && Have(_anna, _plate) == have, "the same request twice is done once");
    }

    static bool _smithyOpen, _endlessPlayer, _endlessCompanions;
    static float _cost = 1, _free = 1, _order = 1, _smelt = 1, _refine = 1;
    public static bool EndlessPlayer(ref bool __result) { __result = _endlessPlayer; return false; }
    public static bool EndlessCompanions(ref bool __result) { __result = _endlessCompanions; return false; }
    public static bool Cost(ref float __result) { __result = _cost; return false; }
    public static bool FreeXp(ref float __result) { __result = _free; return false; }
    public static bool OrderXp(ref float __result) { __result = _order; return false; }
    public static bool SmeltXp(ref float __result) { __result = _smelt; return false; }
    public static bool RefineXp(ref float __result) { __result = _refine; return false; }
    public static bool OrderReward(ref float __result) { __result = 180; return false; }

    /// <summary>Runs Coop's own class for the server's smithing, with the game's own stamina records.</summary>
    static void StaminaSettings()
    {
        Type config = _mod.GetType("ForgeMaster.Config", true);
        var h = new Harmony("settings");
        h.Patch(AccessTools.PropertyGetter(config, "InfiniteStaminaPlayer"), new HarmonyMethod(typeof(Tests), nameof(EndlessPlayer)));
        h.Patch(AccessTools.PropertyGetter(config, "InfiniteStaminaCompanions"), new HarmonyMethod(typeof(Tests), nameof(EndlessCompanions)));
        h.Patch(AccessTools.PropertyGetter(config, "EnergyCostMultiplier"), new HarmonyMethod(typeof(Tests), nameof(Cost)));
        foreach (var (name, own) in new[] { ("XpFreeBuildMultiplier", nameof(FreeXp)), ("XpOrderMultiplier", nameof(OrderXp)), ("XpSmeltMultiplier", nameof(SmeltXp)), ("XpRefineMultiplier", nameof(RefineXp)) })
            h.Patch(AccessTools.PropertyGetter(config, name), new HarmonyMethod(typeof(Tests), own));
        h.Patch(AccessTools.Method(typeof(GameInterface.Services.Smithing.Interfaces.ICraftingCampaignBehaviorInterface).Assembly.GetType("GameInterface.Services.Smithing.Handlers.CraftingCampaignBehaviorCraftingHandler"), "FlushCoalescer"), new HarmonyMethod(typeof(Screen), "Skip"));
        h.Patch(AccessTools.Method(typeof(TaleWorlds.CampaignSystem.CraftingSystem.CraftingOrder), "GetOrderExperience"), new HarmonyMethod(typeof(Tests), nameof(OrderReward)));
        foreach (string name in new[] { "OnEquipmentSmeltedByHero", "OnItemsRefined" }) h.Patch(AccessTools.Method(typeof(CampaignEventDispatcher), name), new HarmonyMethod(typeof(Screen), "Skip"));
        if (CampaignEventDispatcher.Instance == null) World.Set(Realm, "CampaignEventDispatcher", World.New(typeof(CampaignEventDispatcher)));

        var smithy = World.New<CraftingCampaignBehavior>();
        FieldInfo records = AccessTools.Field(typeof(CraftingCampaignBehavior), "_heroCraftingRecords");
        records.SetValue(smithy, Activator.CreateInstance(records.FieldType));
        var coop = new GameInterface.Services.Smithing.Interfaces.CraftingCampaignBehaviorInterface(null);
        EquipmentElement plate = new EquipmentElement(_plate);
        int Left(Hero smith) => smithy.GetHeroCraftingStamina(smith);
        bool Melt(Hero smith, int stamina, out int told)
        {
            On(Host);
            smithy.SetHeroCraftingStamina(smith, stamina);
            Bag(smith).AddToCounts(plate, 1);
            told = coop.DoSmelting(smithy, smith, plate, out bool did);
            if (!did) Bag(smith).AddToCounts(plate, -1);
            return did;
        }
        void Open(bool player, bool companions, float cost)
        {
            _endlessPlayer = player; _endlessCompanions = companions; _cost = cost;
            On(Pc); _smithyOpen = true; Entry_("Tick");
            Deliver(Pc, Host, _annaPeer);
        }

        Client.InSmithy = () => _smithyOpen;
        Fill(_anna); Fill(_bert);
        Ok(!Melt(_anna, 10, out _) && Melt(_anna, 50, out int told) && told == 40, "the fault: Coop refuses a player with 10 stamina, and takes stamina, whatever the mod is set to");

        On(Pc); Pc.Outbox.Clear(); Sent.Clear();
        Entry_("Tick");
        Ok(Sent.Count == 0, "with the smithy closed nothing is sent");
        Open(true, false, 1);
        Ok(Sent.Count(t => t == typeof(FmcSettings)) == 1, "opening the smithy sends the settings");
        On(Pc); Entry_("Tick"); Entry_("Tick");
        Ok(Sent.Count(t => t == typeof(FmcSettings)) == 1, "once");

        Ok(Melt(_anna, 0, out told) && Left(_anna) == 0 && told == 0, "endless for the player: melts with no stamina, and it costs none");
        Ok(Melt(_anna, 50, out told) && Left(_anna) == 50 && told == 50, "with some left: still costs none");
        var formula = new Crafting.RefiningFormula(CraftingMaterials.Iron4, 1, CraftingMaterials.Charcoal, 1, CraftingMaterials.Iron5, 1);
        smithy.SetHeroCraftingStamina(_anna, 0);
        int iron = Have(_anna, Materials.First(m => m.StringId == "ironIngot5"));
        Ok(coop.DoRefinement(smithy, _anna, formula) == 0 && Have(_anna, Materials.First(m => m.StringId == "ironIngot5")) == iron + 1, "refining too");
        Ok(Harmony.GetPatchInfo(AccessTools.Method(coop.GetType(), "CreateCraftedWeaponInternal")).Finalizers.Count == 1, "and making weapons has the same patch");
        smithy.SetHeroCraftingStamina(_anna, 5);
        try { coop.CreateCraftedWeaponInternal(smithy, _anna, null, null, null, null, null, true, null, null, null, out _); Ok(false, "expected to fail"); }
        catch (ArgumentNullException) { Ok(Left(_anna) == 5, "a weapon gets past the stamina check with 5 left, and when Coop's work then fails the smith still has his 5"); }

        Ok(!Melt(_helper, 10, out _) && Melt(_helper, 50, out told) && told == 40, "her companion still gets tired: that is another setting");
        Ok(!Melt(_bert, 10, out _) && Melt(_bert, 50, out told) && told == 40, "and so does another player, who hasn't sent any settings");
        Ok(!Melt(_bertHelper, 10, out _), "and his companion");

        Open(false, true, 1);
        Ok(!Melt(_anna, 10, out _) && Melt(_helper, 0, out _) && Left(_helper) == 0, "changed while the smithy is open: now only for companions");
        Open(false, false, 0.5f);
        Ok(Melt(_anna, 50, out told) && told == 45 && Left(_anna) == 45 && Melt(_helper, 50, out told) && told == 45, "half the cost");
        Open(false, false, 10);
        Ok(Melt(_anna, 50, out told) && told == 0 && Left(_anna) == 0, "ten times the cost stops at 0");
        On(Host); MessageBroker.Instance.Publish(_annaPeer, new FmcSettings { Protocol = 1, Cost = float.NaN, FreeBuild = 1, Order = 1, Smelt = -3, Refine = 1 });
        Ok(Melt(_anna, 50, out told) && told == 40, "a cost that is no number counts as normal");

        // Experience. Coop's own method for a finished weapon, with its own message.
        Type handler = coop.GetType().Assembly.GetType("GameInterface.Services.Smithing.Handlers.CraftingCampaignBehaviorCraftingHandler", true);
        object rewards = RuntimeHelpers.GetUninitializedObject(handler);
        World.Set(rewards, "messageBroker", Fake.Of<IMessageBroker>((m, a) => null));
        World.Set(rewards, "objectManager", Autofac.ResolutionExtensions.Resolve<GameInterface.Services.ObjectManager.IObjectManager>(Host.Container));
        World.Set(rewards, "craftingCampaignBehaviorInterface", coop);
        World.Set(rewards, "statisticsInterface", Fake.Of<GameInterface.Services.CampaignService.Statistics.Interfaces.IStatisticsCampaignBehaviorInterface>((m, a) => null));
        World.Registry["ItemObject_made"] = _plate;
        var order = (TaleWorlds.CampaignSystem.CraftingSystem.CraftingOrder)RuntimeHelpers.GetUninitializedObject(typeof(TaleWorlds.CampaignSystem.CraftingSystem.CraftingOrder));
        string town = "Settlement_town";
        World.Registry[town] = _town;
        string Learns(Action work) { On(Host); Learned.Clear(); work(); return string.Join("; ", Learned.Select(l => l.Key.StringId + " " + string.Join(",", l.Value))); }
        string Make(Hero smith, bool free) => Learns(() => AccessTools.Method(handler, "ApplyCraftingRewards").Invoke(rewards, new object[]
            { new GameInterface.Services.Smithing.Messages.NetworkCreateCraftedWeaponInternalServer(free, null, null, null, null, null, null, null, null, "Hero_" + smith.PartyBelongedTo.LeaderHero.StringId, null, null, town, null), smith, null, free ? null : order, "made" }));
        string Refine(Hero smith) => Learns(() => { smithy.SetHeroCraftingStamina(smith, 100); coop.DoRefinement(smithy, smith, formula); });
        string Melts(Hero smith) => Learns(() => Melt(smith, 100, out _));
        Open(false, false, 1);
        string plain = Melts(_anna) + " | " + Refine(_anna) + " | " + Make(_anna, true) + " | " + Make(_anna, false);
        Ok(plain == "Player1 Crafting 7 | Player1 Crafting 30 | Player1 Crafting 40 | Player1 Crafting 200", "experience with the mod's default settings: as Coop gives it (" + plain + ")");
        _free = _order = _smelt = _refine = 1.5f;
        Open(false, false, 1);
        string more = Melts(_anna) + " | " + Refine(_anna) + " | " + Make(_anna, true) + " | " + Make(_anna, false);
        Ok(more == "Player1 Crafting 10.5 | Player1 Crafting 45 | Player1 Crafting 60 | Player1 Crafting 300", "all four at x1.5: smelting, refining, weapons and the whole reward of an order (" + more + ")");
        Ok(Make(_helper, true) == "companion_1 Crafting 60", "for her companion too");
        Ok(Melts(_bert) == "Player2 Crafting 7" && Make(_bertHelper, false) == "companion_2 Crafting 200", "not for a player who hasn't sent settings");
        _free = 2; _order = 3; _smelt = 4; _refine = 5;
        Open(false, false, 1);
        string each = Melts(_anna) + " | " + Refine(_anna) + " | " + Make(_anna, true) + " | " + Make(_anna, false);
        Ok(each == "Player1 Crafting 28 | Player1 Crafting 150 | Player1 Crafting 80 | Player1 Crafting 600", "each setting counts for its own work");
        Ok(Learns(() => _anna.AddSkillXp(DefaultSkills.Crafting, 10)) == "Player1 Crafting 10", "experience from anything else stays as it is");
        On(Pc); _smithyOpen = true; Fill(_anna); On(Pc);
        Client.Seconds = () => _seconds;
        Learned.Clear(); Craft(_anna, out _); Deliver(Pc, Host, _annaPeer); Deliver(Host, Pc, _serverPeer);
        Ok(Learned.TryGetValue(_anna, out var once) && once.SequenceEqual(new[] { "Crafting 40" }), "the Forge tab's experience comes from the PC and isn't multiplied a second time on the server");
        _free = _order = _smelt = _refine = 1;

        Sent.Clear(); On(Pc); _smithyOpen = false; Entry_("Tick"); _smithyOpen = true; Entry_("Tick");
        Ok(Sent.Count(t => t == typeof(FmcSettings)) == 1, "opening it again sends them again");
        Pc.Outbox.Clear(); _smithyOpen = false; Entry_("Tick");

        // The Forge tab itself: the mod already says what it costs.
        _endlessPlayer = false; _cost = 1;
    }

    static void Trouble()
    {
        On(Pc); Entry_("Tick");
        Fill(_anna); Said.Clear();
        Craft(_anna, out _);
        Pc.Outbox.Clear();
        _seconds += 10; Entry_("Tick");
        Ok(Client.Waiting, "no answer yet: it waits");
        _seconds += 11; Entry_("Tick");
        Ok(!Client.Waiting && Said.Any(s => s.Contains("didn't answer")), "after 20 seconds the player is told and can go on");
        Said.Clear();
        Craft(_anna, out _);
        Ok(Client.Waiting, "the next one");
        On(null); Entry_("Tick");
        Ok(!Client.Waiting, "leaving the session forgets it");
        On(Pc); Entry_("Tick");
    }
}
