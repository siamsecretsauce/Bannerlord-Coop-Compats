using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Common;
using Common.Messaging;
using Common.Network;
using HarmonyLib;
using GameInterface.Services.Banners.Handlers;
using GameInterface.Services.Clans;
using GameInterface.Services.ObjectManager;
using GameInterface.Services.Players;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ScreenSystem;

// Proxies for Coop services that need a network; everything else Coop does here is its shipped code.
class Fake : DispatchProxy
{
    public Func<MethodInfo, object[], object> F;
    protected override object Invoke(MethodInfo m, object[] a)
    {
        var r = F(m, a);
        if (r == null && m.ReturnType.IsValueType && m.ReturnType != typeof(void))
            return Activator.CreateInstance(m.ReturnType);
        return r;
    }

    public static T Of<T>(Func<MethodInfo, object[], object> f)
        where T : class
    {
        var p = DispatchProxy.Create<T, Fake>();
        ((Fake)(object)p).F = f;
        return p;
    }
}

class OtherEditorScreen : ScreenBase
{
}

class Machine
{
    public string Name;
    public bool Server;
    public MessageBroker Broker = new MessageBroker();
    public Dictionary<string, Clan> Clans = new();
    public Dictionary<string, Kingdom> Kingdoms = new();
    public Dictionary<string, Hero> Heroes = new();
    public string Me;
    public object Handler;
    public List<object> Outbox = new();
    public Clan Dummy = (Clan)Tests.New(typeof(Clan));
    public void Enter()
    {
        ModInformation.IsServer = Server;
        Tests.Set(typeof(MessageBroker), null, "instance", Broker);
        var c = Campaign.Current;
        Tests.SetProp(c, "PlayerDefaultFaction", Me != null && Clans.ContainsKey(Me) ? Clans[Me] : Dummy);
        var h = Me != null && Heroes.ContainsKey(Me) ? Heroes[Me] : (Hero)Tests.New(typeof(Hero));
        var co = (CharacterObject)Tests.New(typeof(CharacterObject));
        Tests.Set(typeof(CharacterObject), co, "_heroObject", h);
        Tests.SetProp(Game.Current, "PlayerTroop", co);
    }

    public void Connect()
    {
        var om = Fake.Of<IObjectManager>((m, a) =>
        {
            if (m.Name == "TryGetId")
            {
                foreach (var k in Clans)
                    if (ReferenceEquals(k.Value, a[0]))
                    {
                        a[1] = "Clan_" + k.Key;
                        return true;
                    }

                return false;
            }

            if (m.Name.StartsWith("TryGetObject"))
            {
                a[1] = Clans.TryGetValue(((string)a[0]).Substring(5), out var c) ? c : null;
                return a[1] != null;
            }

            return null;
        });
        var net = Fake.Of<INetwork>((m, a) =>
        {
            if (m.Name == "SendAll")
                Outbox.Add(a[0]);
            return null;
        });
        var pm = Fake.Of<IPlayerManager>((m, a) =>
        {
            if (m.Name == "TryGetSenderHero")
            {
                a[1] = Heroes.TryGetValue(a[0] as string ?? "", out var h) ? h : null;
                return a[1] != null;
            }

            return null;
        });
        Handler = new PlayerBannerHandler(Broker, om, net, pm, new CoopClanPermissions(null));
    }
}

static class Tests
{
    public const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    public static object New(Type t) => RuntimeHelpers.GetUninitializedObject(t);
    static FieldInfo Fld(Type t, string n)
    {
        for (; t != null; t = t.BaseType)
        {
            var f = t.GetField(n, Any | BindingFlags.DeclaredOnly);
            if (f != null)
                return f;
        }

        throw new Exception("field " + n);
    }

    public static void Set(Type t, object o, string n, object v) => Fld(t, n).SetValue(o, v);
    public static void SetProp(object o, string n, object v) => Set(o.GetType(), o, "<" + n + ">k__BackingField", v);
    static uint U(object o, string n) => (uint)Fld(o.GetType(), "<" + n + ">k__BackingField").GetValue(o);
    static int fails, count;
    static void Ok(bool b, string s)
    {
        count++;
        if (!b)
            fails++;
        Console.WriteLine((b ? "  ok    " : "  FAIL  ") + s);
    }

    // palette: id -> colour
    static uint Col(int id) => 0xFF000000u + (uint)id * 0x010203u;
    static string Layer(int mesh, int c, int c2) => $"{mesh}.{c}.{c2}.512.512.764.764.1.0.45";
    static string Code(int bg, params int[] icons) => string.Join(".", new[] { $"11.{bg}.{bg}.1528.1528.764.764.1.0.0" }.Concat(icons.Select((c, i) => Layer(100 + i, c, c + 1))));
    static readonly string Made = Code(5, 6, 6), Edited = Code(40, 41, 42, 43, 44, 45), Huge = Code(50, Enumerable.Range(0, 60).Select(i => 51 + i % 40).ToArray());
    static Clan MakeClan(Machine m, string id, string code, Kingdom k = null, int stored = 5, int storedIcon = 6)
    {
        var c = (Clan)New(typeof(Clan));
        c.StringId = id;
        SetProp(c, "Name", null);
        Set(typeof(Clan), c, "_banner", code == null ? null : code == "" ? new Banner() : new Banner(code));
        Set(typeof(Clan), c, "_kingdom", k);
        foreach (var n in new[] { "_warPartyComponentsCache", "_heroesCache", "_fiefsCache" })
            Set(typeof(Clan), c, n, Activator.CreateInstance(Fld(typeof(Clan), n).FieldType));
        SetProp(c, "Color", Col(stored));
        SetProp(c, "Color2", Col(storedIcon));
        c.UpdateBannerColor(Col(stored), Col(storedIcon));
        var h = (Hero)New(typeof(Hero));
        h.StringId = id;
        Set(typeof(Hero), h, "_clan", c);
        Set(typeof(Clan), c, "_leader", h);
        m.Clans[id] = c;
        m.Heroes[id] = h;
        return c;
    }

    static Kingdom MakeKingdom(Machine m, string id, string code, int p, int s)
    {
        var k = (Kingdom)New(typeof(Kingdom));
        k.StringId = id;
        k.Banner = new Banner(code);
        SetProp(k, "PrimaryBannerColor", Col(p));
        SetProp(k, "SecondaryBannerColor", Col(s));
        foreach (var n in new[]
        {
            "_clans",
            "_fiefsCache",
            "_settlementsCache",
            "_villagesCache"
        }

        )
        {
            var f = Fld(typeof(Kingdom), n);
            f.SetValue(k, Activator.CreateInstance(f.FieldType));
        }

        m.Kingdoms[id] = k;
        return k;
    }

    static void Rule(Kingdom k, Clan c) => Set(typeof(Kingdom), k, "_rulingClan", c);
    static readonly MethodInfo Pre = AccessTools.Method(typeof(Clan), "PreAfterLoad"), Repaint = AccessTools.Method(typeof(Clan), "UpdateBannerColorsAccordingToKingdom");
    /// Same saved values on new objects, then the game's own Clan.PreAfterLoad with Coop's own patch on it.
    static void Load(Machine from, Machine to)
    {
        to.Clans.Clear();
        to.Kingdoms.Clear();
        to.Heroes.Clear();
        var me = to.Me;
        to.Me = null;
        to.Enter(); // player clan is not known yet while loading, as in Coop
        foreach (var k in from.Kingdoms.Values)
        {
            var n = MakeKingdom(to, k.StringId, k.Banner.Serialize(), 0, 0);
            SetProp(n, "PrimaryBannerColor", k.PrimaryBannerColor);
            SetProp(n, "SecondaryBannerColor", k.SecondaryBannerColor);
        }

        foreach (var c in from.Clans.Values)
        {
            var b = c.ClanOriginalBanner;
            var n = MakeClan(to, c.StringId, b == null ? null : b.Serialize(), c.Kingdom == null ? null : to.Kingdoms[c.Kingdom.StringId]);
            foreach (var p in new[]
            {
                "Color",
                "Color2",
                "BannerBackgroundColorPrimary",
                "BannerBackgroundColorSecondary",
                "BannerIconColor",
                "IsMinorFaction"
            }

            )
                Set(typeof(Clan), n, "<" + p + ">k__BackingField", Fld(typeof(Clan), "<" + p + ">k__BackingField").GetValue(c));
            if (c.Kingdom?.RulingClan == c)
                Rule(n.Kingdom, n);
            // Saving keeps one object that is used twice as one object.
            if (b != null && ReferenceEquals(c.Kingdom?.Banner, b))
                n.Kingdom.Banner = n.ClanOriginalBanner;
        }

        foreach (var c in to.Clans.Values.ToArray())
            Pre.Invoke(c, null);
        to.Me = me;
        to.Enter();
    }

    static string Shown(Machine m, string id) => m.Clans[id].Banner?.Serialize();
    // Delivers messages through the real broker and Coop's real handler. Returns how many crossed.
    static int Deliver(Machine server, params Machine[] clients)
    {
        int n = 0;
        for (int round = 0; round < 10; round++)
        {
            bool any = false;
            foreach (var c in clients)
            {
                foreach (var msg in c.Outbox.ToArray())
                {
                    any = true;
                    n++;
                    Publish(server, msg, c.Me);
                }

                c.Outbox.Clear();
            }

            foreach (var msg in server.Outbox.ToArray())
            {
                any = true;
                n++;
                foreach (var c in clients)
                    Publish(c, msg, "server");
            }

            server.Outbox.Clear();
            if (!any)
                break;
        }

        return n;
    }

    static void Publish(Machine m, object msg, object who)
    {
        m.Enter();
        AccessTools.Method(typeof(MessageBroker), "Publish").MakeGenericMethod(msg.GetType()).Invoke(m.Broker, new[] { who, msg });
    }

    static readonly object Map = New(typeof(SandBox.View.Map.MapScreen)), Editor = New(typeof(OtherEditorScreen));
    static void Top(object s) => Set(typeof(ScreenManager), null, "<TopScreen>k__BackingField", s);
    static object module;
    static Type moduleType;
    static void Call(string n, params object[] a) => AccessTools.Method(moduleType, n).Invoke(module, a);
    static void Tick() => Call("OnApplicationTick", 0.1f);
    // An edit in a screen that is not the game's: only the clan's banner changes, nothing else is called.
    static void Edit(Machine m, string code)
    {
        m.Enter();
        Top(Map);
        Tick();
        Top(Editor);
        Tick();
        m.Clans[m.Me].Banner.Deserialize(code);
        Tick();
        Top(Map);
        Tick();
        Tick();
    }

    static Machine M(string n, bool server = false, string me = null)
    {
        var m = new Machine
        {
            Name = n,
            Server = server,
            Me = me
        };
        m.Connect();
        return m;
    }

    static bool OnlyPlayerProtected(Clan __instance) => __instance != Clan.PlayerClan;
    static bool No(ref bool __result)
    {
        __result = false;
        return false;
    }

    // The game without the part that is needed: one line in the log, nothing thrown, nothing patched.
    static int Broken(string dll, string mode)
    {
        if (mode == "nomethod")
        {
            var ab = System.Reflection.Emit.AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("TaleWorlds.CampaignSystem"), System.Reflection.Emit.AssemblyBuilderAccess.Run);
            ab.DefineDynamicModule("m").DefineType("TaleWorlds.CampaignSystem.Clan", TypeAttributes.Public).CreateType();
        }

        GC.KeepAlive(typeof(Banner).Name);
        var asm = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(dll));
        moduleType = asm.GetType("CoopBannerColourFix.SubModule", true);
        module = Activator.CreateInstance(moduleType);
        Call("OnSubModuleLoad");
        Call("OnBeforeInitialModuleScreenSetAsRoot");
        Call("OnGameStart", null, null);
        Call("OnGameStart", null, null);
        Call("OnApplicationTick", 0.1f);
        Call("OnApplicationTick", 0.1f);
        int n = Harmony.GetAllPatchedMethods().Count();
        Ok(mode == "nocoop" ? n == 4 : n == 0, mode == "nocoop" ? "without Coop: loading is covered, edits are not sent, one log line" : "without Clan.PreAfterLoad: nothing patched, one log line");
        return fails;
    }

    /// What KingdomManager.CreateKingdom does to the banner, with the game's own InitializeKingdom and Clan.Kingdom setter:
    /// the kingdom gets the clan's banner object and stored colours, the ruler is set, and then the clan enters.
    /// Ends with Coop's own postfix on ChangeKingdomAction, which sends the clan's banner to everyone.
    static Kingdom Found(Machine server, string clanId, string kingdomId)
    {
        server.Enter();
        var c = server.Clans[clanId];
        var k = MakeKingdom(server, kingdomId, Made, 1, 2);
        var culture = (CultureObject)New(typeof(CultureObject));
        var policies = Fld(typeof(CultureObject), "_defaultPolicyList");
        policies.SetValue(culture, Activator.CreateInstance(policies.FieldType));
        k.InitializeKingdom(null, null, culture, c.Banner, c.Color, c.Color2, null, null, null, null);
        k.RulingClan = c;
        c.Kingdom = k;
        AccessTools.Method(CoopType("GameInterface.Services.Clans.Patches.ClanKingdomBannerPatch"), "Postfix").Invoke(null, new object[] { c });
        return k;
    }

    /// What reaches a player: Coop's synced kingdom (a banner object of its own), then Coop's "clan entered" message.
    static void FoundOnClient(Machine server, Machine client, string clanId, string kingdomId, string sentBanner)
    {
        client.Enter();
        var from = server.Kingdoms[kingdomId];
        var c = client.Clans[clanId];
        var k = MakeKingdom(client, kingdomId, sentBanner, 1, 2);
        SetProp(k, "PrimaryBannerColor", from.PrimaryBannerColor);
        SetProp(k, "SecondaryBannerColor", from.SecondaryBannerColor);
        k.RulingClan = c;
        AccessTools.Method(typeof(Clan), "SetKingdomInternal").Invoke(c, new object[] { k });
    }

    static Type CoopType(string name) => typeof(PlayerBannerHandler).Assembly.GetType(name, true);
    public static int Run(string[] a)
    {
        if (a.Length > 1)
            return Broken(a[0], a[1]);
        return Full(a);
    }

    static int Full(string[] a)
    {
        GameThread.Instance.MarkGameThread();
        Set(typeof(Campaign), null, "<Current>k__BackingField", New(typeof(Campaign)));
        Set(typeof(Game), null, "_current", New(typeof(Game)));
        BannerManager.Initialize();
        var pal = (Dictionary<int, BannerColor>)Fld(typeof(BannerManager), "_colorPalette").GetValue(BannerManager.Instance);
        for (int i = 0; i < 200; i++)
            pal[i] = new BannerColor(Col(i), true, true);
        Set(typeof(BannerManager), BannerManager.Instance, "ReadOnlyColorPalette", pal.GetReadOnlyDictionary());
        var h = new Harmony("test");
        h.Patch(AccessTools.PropertyGetter(typeof(MBSaveLoad), "IsUpdatingGameVersion"), new HarmonyMethod(typeof(Tests), nameof(No)));
        h.Patch(AccessTools.Method(typeof(Kingdom), "CalculateMidSettlement"), new HarmonyMethod(typeof(Tests), nameof(Skip)));
        h.Patch(AccessTools.PropertyGetter(typeof(CampaignTime), "Now"), new HarmonyMethod(typeof(Tests), nameof(Skip)));
        h.CreateClassProcessor(typeof(PlayerBannerHandler).Assembly.GetType("GameInterface.Services.Banners.Patches.ClanBannerLoadRepairPatch")).Patch();
        Console.WriteLine("A. Without the module (the bug must show)");
        {
            var s = M("s", true);
            var c = MakeClan(s, "Player1", Edited);
            var s2 = M("s2", true);
            Load(s, s2);
            Ok(Shown(s2, "Player1") == Code(5, 6, 6, 6, 6, 6).Replace("5.5.1528", "5.5.1528") || Layers(Shown(s2, "Player1")).Skip(1).All(l => l == "6.6"), "no kingdom: layers stay, every layer takes the stored colours: " + string.Join(" ", Layers(Shown(s2, "Player1"))));
        }

        {
            var s = M("s", true);
            var k = MakeKingdom(s, "k", Code(1, 2), 1, 2);
            MakeClan(s, "Player1", Edited, k);
            var s2 = M("s2", true);
            Load(s, s2);
            Ok(Shown(s2, "Player1") != Edited, "vassal: repainted");
        }

        // ---- the shipped DLL, started the way the game starts it
        var asm = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(a[0]));
        moduleType = asm.GetType("CoopBannerColourFix.SubModule", true);
        module = Activator.CreateInstance(moduleType);
        Call("OnSubModuleLoad");
        Call("OnBeforeInitialModuleScreenSetAsRoot");
        Call("OnGameStart", null, null);
        var ps = Harmony.GetPatchInfo(Pre);
        Ok(ps.Prefixes.Count == 3 && ps.Prefixes.Count(p => p.owner == "coop.bannercolourfix") == 2, "installed once, next to Coop's own patch");
        foreach (bool other in new[]
        {
            false,
            true
        }

        )
        {
            if (other)
                h.Patch(Repaint, new HarmonyMethod(typeof(Tests), nameof(OnlyPlayerProtected)));
            Console.WriteLine("B. Loading, " + (other ? "with a stand-in for an editor's own 'local player only' protection" : "module only"));
            foreach (var(name, code)in new[]
            {
                ("6 colours", Edited),
                ("61 layers", Huge)
            }

            )
            {
                var s = M("s", true);
                MakeClan(s, "Player1", code);
                var s2 = M("s2", true);
                Load(s, s2);
                Ok(Shown(s2, "Player1") == code, "no kingdom, " + name);
                var cl = s2.Clans["Player1"];
                if (code == Edited)
                    Ok(cl.Color == Col(40) && cl.Color2 == Col(41) && U(cl, "BannerBackgroundColorPrimary") == Col(40) && U(cl, "BannerIconColor") == Col(41), "stored colours now match the banner");
            }

            {
                var s = M("s", true);
                var k = MakeKingdom(s, "k", Code(1, 2), 1, 2);
                var ruler = MakeClan(s, "clan_x", Code(1, 2), k);
                Rule(k, ruler);
                MakeClan(s, "Player1", Edited, k);
                MakeClan(s, "clan_y", Code(9, 8), k);
                var s2 = M("s2", true);
                Load(s, s2);
                Ok(Shown(s2, "Player1") == Edited, "vassal keeps the saved banner");
                Ok(s2.Clans["Player1"].Color == Col(5), "vassal's stored colours untouched");
                Ok(Shown(s2, "clan_y") == Code(1, 2).Replace(Layer(100, 2, 3), Layer(100, 2, 2)), "computer clan still repainted by the game");
            }

            {
                var s = M("s", true);
                var k = MakeKingdom(s, "k", Edited, 1, 2);
                var r = MakeClan(s, "Player1", Huge, k);
                Rule(k, r);
                var s2 = M("s2", true);
                Load(s, s2);
                Ok(Shown(s2, "Player1") == Edited, "ruler: kingdom banner kept");
                Ok(s2.Clans["Player1"].ClanOriginalBanner.Serialize() == Huge, "ruler: own banner kept");
            }

            {
                var s = M("s", true);
                MakeClan(s, "Player1", null);
                MakeClan(s, "Player2", Edited);
                var s2 = M("s2", true);
                Load(s, s2);
                Ok(Shown(s2, "Player1") == null && Shown(s2, "Player2") == Edited, "no banner at all: no crash");
            }

            {
                var s = M("s", true);
                MakeClan(s, "player_faction", Edited);
                MakeClan(s, "clan_a", Edited);
                var s2 = M("s2", true);
                Load(s, s2);
                Ok(Shown(s2, "player_faction") != Edited && Shown(s2, "clan_a") != Edited, "single player clan and computer clans left alone");
            }
        }

        h.Unpatch(Repaint, HarmonyPatchType.Prefix, "test");
        {
            var s = M("s", true);
            var c = MakeClan(s, "Player1", Edited);
            foreach (var d in c.Banner.BannerDataList)
            {
                d.RotationValue = 0.1234567f;
                d.Position = new Vec2(700.7f, 701.3f);
            }

            s.Enter();
            Pre.Invoke(c, null);
            Pre.Invoke(c, null);
            Ok(c.Banner.BannerDataList.All(d => d.RotationValue == 0.1234567f && d.Position.x == 700.7f) && Layers(Shown(s, "Player1")).SequenceEqual(Layers(Edited)) && c.Banner.BannerCode == c.Banner.Serialize(), "position and rotation are not rounded, cached code is right");
        }

        {
            h.Patch(AccessTools.Method(typeof(Banner), "CreateRandomClanBanner"), new HarmonyMethod(typeof(Tests), nameof(Default)));
            var s = M("s", true);
            MakeClan(s, "Player1", "");
            s.Enter();
            Pre.Invoke(s.Clans["Player1"], null);
            Ok(Shown(s, "Player1") == Code(20, 21, 22), "empty banner: Coop's repair runs first and its banner is kept");
        }

        Console.WriteLine("C. Play-time repaint");
        {
            var s = M("s", true);
            var k = MakeKingdom(s, "k", Code(1, 2), 1, 2);
            var c = MakeClan(s, "Player1", Edited);
            s.Enter();
            Set(typeof(Clan), c, "_kingdom", k);
            Repaint.Invoke(c, null);
            Ok(Shown(s, "Player1") == Edited, "a repaint outside loading and joining leaves a player's vassal clan alone");
            Set(typeof(Clan), c, "_kingdom", null);
            c.Kingdom = k;
            Ok(Layers(Shown(s, "Player1")).Skip(1).All(l => l == "2.2"), "joining a kingdom still repaints");
        }

        Console.WriteLine("D. Edit in another editor, two players in different clans, late joiner, restart");
        {
            var server = M("server", true);
            MakeClan(server, "Player1", Made);
            MakeClan(server, "Player2", Code(7, 8));
            var c1 = M("c1", me: "Player1");
            var c2 = M("c2", me: "Player2");
            Load(server, c1);
            Load(server, c2);
            c1.Enter();
            Top(New(typeof(OtherEditorScreen)));
            Tick();
            Top(Map);
            Tick();
            Ok(c1.Outbox.Count == 0, "nothing is sent for loading in");
            Top(Editor);
            Tick();
            Top(Map);
            Tick();
            Ok(c1.Outbox.Count == 0, "nothing is sent when a screen closes without a change");
            Edit(c1, Edited);
            Ok(c1.Outbox.Count == 1, "edit handed to Coop once");
            int n = Deliver(server, c1, c2);
            Ok(n == 2, "one message up, one relay, no echo (" + n + ")");
            Ok(Shown(server, "Player1") == Edited, "server has it");
            Ok(Shown(c2, "Player1") == Edited, "player in the other clan sees it");
            Ok(Shown(c1, "Player1") == Edited, "owner still has it");
            Ok(server.Clans["Player1"].Color == Col(40) && server.Clans["Player1"].Color2 == Col(41), "server has matching colours");
            c1.Enter();
            Top(Map);
            Tick();
            Tick();
            Ok(c1.Outbox.Count == 0, "relay causes no second send");
            var late = M("late", me: "Player2");
            Load(server, late);
            Ok(Shown(late, "Player1") == Edited && Shown(late, "Player2") == Code(7, 8), "late joiner sees both");
            var again = M("server2", true);
            Load(server, again);
            var c3 = M("c3", me: "Player1");
            Load(again, c3);
            Ok(Shown(again, "Player1") == Edited && Shown(c3, "Player1") == Edited, "server restart and relog keep it");
            // someone who does not lead the clan
            var member = M("m", me: "Player1");
            Load(server, member);
            Set(typeof(Clan), member.Clans["Player1"], "_leader", New(typeof(Hero)));
            Edit(member, Huge);
            Ok(member.Outbox.Count == 0, "a clan member who does not lead sends nothing");
            Publish(server, Message(Huge, "Clan_Player1"), "Player2");
            Ok(Shown(server, "Player1") == Edited, "Coop's server check still refuses another player's edit");
        }

        {
            var server = M("server", true);
            var k = MakeKingdom(server, "k", Made, 5, 6);
            var r = MakeClan(server, "Player1", Made, k);
            Rule(k, r);
            ((MBList<Clan>)Fld(typeof(Kingdom), "_clans").GetValue(k)).Add(r);
            var c1 = M("c1", me: "Player1");
            Load(server, c1);
            Edit(c1, Edited);
            Deliver(server, c1);
            var s2 = M("s2", true);
            Load(server, s2);
            Ok(Shown(server, "Player1") == Edited && Shown(s2, "Player1") == Edited, "ruler's edit reaches the server and survives a restart");
        }

        foreach (bool other in new[] { false, true })
        {
            if (other)
                h.Patch(Repaint, new HarmonyMethod(typeof(Tests), nameof(OnlyPlayerProtected)));
            Console.WriteLine("E. Player kingdoms" + (other ? ", with a stand-in for an editor's own 'local player only' protection" : ""));
            {
                var server = M("server", true);
                MakeClan(server, "Player1", Edited, null, 40, 41);
                MakeClan(server, "Player2", Code(7, 8), null, 7, 8);
                var c1 = M("c1", me: "Player1");
                var c2 = M("c2", me: "Player2");
                Load(server, c1);
                Load(server, c2);
                var k = Found(server, "Player1", "pk");
                Ok(k.Banner.Serialize() == Edited, "founding keeps the colours on the server: " + string.Join(" ", Layers(k.Banner.Serialize())));
                Ok(!ReferenceEquals(k.Banner, server.Clans["Player1"].ClanOriginalBanner), "kingdom and clan no longer share one banner object");
                Ok(k.PrimaryBannerColor == Col(40) && k.SecondaryBannerColor == Col(41), "kingdom's two colours match its banner");
                FoundOnClient(server, c1, "Player1", "pk", Edited);
                FoundOnClient(server, c2, "Player1", "pk", Edited);
                Ok(Shown(c1, "Player1") == Edited && Shown(c2, "Player1") == Edited, "founding keeps the colours on both players' side before any message");
                Deliver(server, c1, c2);
                Ok(Shown(c1, "Player1") == Edited && Shown(c2, "Player1") == Edited, "and after Coop has sent the banner");
                var s2 = M("s2", true);
                Load(server, s2);
                var late = M("late", me: "Player2");
                Load(s2, late);
                Ok(Shown(s2, "Player1") == Edited && Shown(late, "Player1") == Edited, "founded kingdom's banner survives a restart and a later join");

                // the ruler edits
                Edit(c1, Huge);
                int n = Deliver(server, c1, c2);
                Ok(n == 2, "ruler's edit: one message up, one relay (" + n + ")");
                Ok(Shown(server, "Player1") == Huge && k.Banner.Serialize() == Huge, "ruler's edit: server has every colour");
                Ok(Shown(c1, "Player1") == Huge && Shown(c2, "Player1") == Huge, "ruler's edit: both players have every colour");
                Ok(server.Clans["Player1"].Color == Col(50), "ruler's edit: the clan's background colour follows the banner");
                var s3 = M("s3", true);
                Load(server, s3);
                var again = M("again", me: "Player1");
                Load(s3, again);
                Ok(Shown(s3, "Player1") == Huge && Shown(again, "Player1") == Huge, "ruler's edit survives a restart and a relog");
            }

            {
                // A world made before this version: the save still has one shared object.
                var old = M("old", true);
                var c = MakeClan(old, "Player1", Edited, null, 40, 41);
                var k = MakeKingdom(old, "pk", Edited, 40, 41);
                k.Banner = c.ClanOriginalBanner;
                Rule(k, c);
                Set(typeof(Clan), c, "_kingdom", k);
                var v = MakeClan(old, "Player2", Code(7, 8, 9), k);
                var server = M("server", true);
                Load(old, server);
                var c1 = M("c1", me: "Player1");
                var c2 = M("c2", me: "Player2");
                Load(server, c1);
                Load(server, c2);
                Ok(!ReferenceEquals(server.Kingdoms["pk"].Banner, server.Clans["Player1"].ClanOriginalBanner), "older world: loading separates the shared banner");
                Ok(Shown(c1, "Player2") == Code(7, 8, 9), "player vassal keeps their banner while loading");
                Edit(c1, Huge);
                Deliver(server, c1, c2);
                Ok(Shown(server, "Player1") == Huge && Shown(c1, "Player1") == Huge && Shown(c2, "Player1") == Huge, "older world: ruler's edit keeps every colour everywhere");
                var s2 = M("s2", true);
                Load(server, s2);
                Ok(Shown(s2, "Player1") == Huge, "older world: still there after a restart");
                var vassal = Code(60, 61, 62);
                Edit(c2, vassal);
                Deliver(server, c1, c2);
                Ok(Shown(server, "Player2") == vassal && Shown(c1, "Player2") == vassal, "player vassal's edit reaches the others");
                Ok(Shown(server, "Player1") == Huge && server.Kingdoms["pk"].PrimaryBannerColor == Col(50), "and leaves the kingdom's banner and colours alone");
                Load(server, s2);
                Ok(Shown(s2, "Player2") == vassal && Shown(s2, "Player1") == Huge, "ruler and player vassal both survive a restart");

                // An editor that gives the clan a new banner through the setter. For a ruler the game shows the kingdom's.
                c1.Enter();
                Top(Map);
                Tick();
                Top(Editor);
                Tick();
                c1.Clans["Player1"].Banner = new Banner(Edited);
                Top(Map);
                Tick();
                Deliver(server, c1, c2);
                Ok(Shown(server, "Player1") == Edited && Shown(c1, "Player1") == Edited && Shown(c2, "Player1") == Edited, "ruler's edit through the Clan.Banner setter arrives too");
                // Coop recolours the ruler's hidden banner in place while a menu is open: that is not an edit.
                c1.Enter();
                Top(Editor);
                Tick();
                c1.Clans["Player1"].ClanOriginalBanner.ChangeIconColors(Col(3));
                Top(Map);
                Tick();
                Ok(c1.Outbox.Count == 0 && Shown(c1, "Player1") == Edited, "Coop recolouring the ruler's hidden banner is not taken for an edit");
            }

            {
                var server = M("server", true);
                var ai = MakeClan(server, "clan_a", Edited, null, 1, 2);
                Found(server, "clan_a", "ak");
                Ok(Shown(server, "clan_a") != Edited && ReferenceEquals(server.Kingdoms["ak"].Banner, ai.ClanOriginalBanner), "a computer clan's new kingdom is left as the game makes it");
                var c = MakeClan(server, "Player1", Edited, null, 40, 41);
                server.Enter();
                c.Kingdom = server.Kingdoms["ak"];
                Ok(Layers(Shown(server, "Player1")).Skip(1).All(l => l == "2.2"), "joining someone else's kingdom still repaints");
            }
        }

        h.Unpatch(Repaint, HarmonyPatchType.Prefix, "test");
        Console.WriteLine("F. Character creation: right banner, stored colours never updated");
        {
            var server = M("server", true);
            MakeClan(server, "Player1", Edited, null, 90, 91);
            var c = M("c", me: "Player1");
            Load(server, c);
            Ok(Shown(c, "Player1") == Edited, "first join shows the chosen banner");
        }

        Console.WriteLine("G. Joining and leaving kingdoms");
        {
            // The influence a clan loses by leaving needs a whole campaign.
            h.Patch(AccessTools.Method(typeof(TaleWorlds.CampaignSystem.Actions.ChangeClanInfluenceAction), "Apply"), new HarmonyMethod(typeof(Tests), nameof(Skip)));
            var memory = asm.GetType("CoopBannerColourFix.KingdomColours", true);
            object Mem(string n, params object[] a) => memory.GetMethod(n, Any).Invoke(null, a);
            var sent = AccessTools.Method(CoopType("GameInterface.Services.Clans.Patches.ClanKingdomBannerPatch"), "Postfix");
            // As ChangeKingdomAction does on the server: the clan's kingdom is set, then Coop sends the banner. Players get Coop's synced kingdom, then the banner.
            void Move(Machine server, string clan, string kingdom, params Machine[] clients)
            {
                server.Enter();
                server.Clans[clan].Kingdom = kingdom == null ? null : server.Kingdoms[kingdom];
                sent.Invoke(null, new object[] { server.Clans[clan] });
                string kept = (string)Mem("Write");
                foreach (var c in clients)
                {
                    c.Enter();
                    c.Clans[clan].Kingdom = kingdom == null ? null : c.Kingdoms[kingdom];
                }
                Mem("Read", kept);
                Deliver(server, clients);
            }
            bool Everywhere(string clan, string code, params Machine[] all) => all.All(m => Shown(m, clan) == code);
            bool InColours(Machine m, int p, int i) => Layers(Shown(m, "Player1"))[0].StartsWith(p + ".") && Layers(Shown(m, "Player1")).Skip(1).All(l => l == i + "." + i);

            (Machine, Machine, Machine) World(string banner)
            {
                Mem("Forget");
                var server = M("server", true);
                MakeKingdom(server, "ka", Made, 1, 2);
                MakeKingdom(server, "kb", Made, 3, 4);
                MakeClan(server, "Player1", banner, null, 40, 41);
                MakeClan(server, "Player2", Code(7, 8));
                var c1 = M("c1", me: "Player1"); var c2 = M("c2", me: "Player2");
                Load(server, c1); Load(server, c2);
                return (server, c1, c2);
            }

            var (srv, p1, p2) = World(Edited);
            Move(srv, "Player1", "ka", p1, p2);
            Ok(InColours(srv, 1, 2) && InColours(p1, 1, 2) && InColours(p2, 1, 2), "joining a kingdom still shows the kingdom's colours");
            Move(srv, "Player1", null, p1, p2);
            Ok(Everywhere("Player1", Edited, srv, p1, p2), "leaving brings every own colour back, for everyone");
            Ok(srv.Clans["Player1"].Color == Col(40) && srv.Clans["Player1"].Color2 == Col(41), "and the clan's two colours match it");
            var later = M("later", me: "Player2"); Load(srv, later);
            Ok(Everywhere("Player1", Edited, later), "also for a player who joins later");
            Ok((string)Mem("Write") == "", "nothing is remembered any more");

            (srv, p1, p2) = World(Edited);
            Move(srv, "Player1", "ka", p1, p2);
            string saved = (string)Mem("Write");
            Mem("Forget");
            var restarted = M("s2", true); Load(srv, restarted);
            var b1 = M("b1", me: "Player1"); Load(srv, b1);
            Mem("Read", saved);
            Ok((string)Mem("Write") == saved && saved.Length > 0, "what is remembered survives saving and loading");
            Move(restarted, "Player1", null, b1);
            Ok(Everywhere("Player1", Edited, restarted, b1), "leaving after a server restart brings them back too");

            (srv, p1, p2) = World(Edited);
            Move(srv, "Player1", "ka", p1, p2);
            Move(srv, "Player1", "kb", p1, p2);
            Ok(InColours(srv, 3, 4), "straight into another kingdom: that kingdom's colours");
            Move(srv, "Player1", null, p1, p2);
            Ok(Everywhere("Player1", Edited, srv, p1, p2), "and the own colours after leaving it");

            (srv, p1, p2) = World(Code(5, 6, 7));
            Move(srv, "Player1", "ka", p1, p2);
            Edit(p1, Huge);
            Deliver(srv, p1, p2);
            Ok(Everywhere("Player1", Huge, srv, p1, p2), "a banner edited in the kingdom reaches everyone");
            Move(srv, "Player1", null, p1, p2);
            Ok(Everywhere("Player1", Huge, srv, p1, p2), "and stays as it is when the clan leaves");

            // Sizes, places and angles. Every angle a code can have, and a design whose layers hide each other.
            string Geometry(string code) { var n = code.Split('.'); return string.Join(".", n.Where((_, i) => i % 10 != 1 && i % 10 != 2)); }
            string tower = "11.12.12.4000.4000.764.764.1.0.0.306.40.16.720.720.764.771.0.0.45.306.40.16.720.720.764.771.0.1.315.505.12.12.190.300.764.727.0.0.0.327.15.16.360.360.764.713.0.0.0.510.40.16.560.150.764.1050.0.0.0.340.15.16.180.180.764.450.0.0.0";
            foreach (string design in new[] { tower }.Concat(Enumerable.Range(0, 12).Select(r => $"11.5.5.1528.1528.764.764.1.0.0." + string.Join(".", Enumerable.Range(r * 30, 30).Select(x => $"{100 + x % 30}.{6 + x % 9}.{6 + x % 9}.{37 + x * 3}.{611 - x}.{301 + x}.{1207 - x}.{x % 2}.{x / 2 % 2}.{x}")))))
            {
                (srv, p1, p2) = World(design);
                Move(srv, "Player1", "ka", p1, p2);
                var drift = design.Split('.').Zip(Shown(p2, "Player1").Split('.'), (x, y) => (x, y)).Select((z, i) => (i, z.x, z.y)).Where(z => z.i % 10 != 1 && z.i % 10 != 2 && z.x != z.y && !(z.i % 10 == 9 && int.Parse(z.x) - int.Parse(z.y) == 1)).ToList();
                Ok(InColours(srv, 1, 2) && Everywhere("Player1", Shown(srv, "Player1"), p1, p2) && drift.Count == 0, "joining a kingdom changes colours, but no size or place (the game rounds some angles down by 1 degree)" + (drift.Count == 0 ? "" : ": " + string.Join(", ", drift.Take(8).Select(z => "field " + z.i % 10 + " " + z.x + "->" + z.y)) + " (" + drift.Count + ")"));
                Move(srv, "Player1", null, p1, p2);
                Ok(Geometry(Shown(p2, "Player1")).Split('.').Zip(Geometry(design).Split('.'), (x, y) => int.Parse(y) - int.Parse(x)).Select((n, i) => n == 0 || i % 8 == 7 && n == 1).All(x => x), "nor does leaving it");
            }

            // The ruler edits the kingdom's banner: Coop repaints the other clans. Player clans keep theirs.
            (srv, p1, p2) = World(Edited);
            srv.Enter();
            Rule(srv.Kingdoms["ka"], srv.Clans["Player2"]);
            srv.Clans["Player2"].Kingdom = srv.Kingdoms["ka"];
            srv.Kingdoms["ka"].RulingClan = srv.Clans["Player2"];
            Load(srv, p1); Load(srv, p2);
            Move(srv, "Player1", "ka", p1, p2);
            Edit(p1, Huge);
            Deliver(srv, p1, p2);
            srv.Enter();
            MakeClan(srv, "clan_v", Code(8, 9)).Kingdom = srv.Kingdoms["ka"];
            Load(srv, p1); Load(srv, p2);
            Edit(p2, Code(60, 61, 62));
            Deliver(srv, p1, p2);
            Ok(Everywhere("Player2", Code(60, 61, 62), srv, p1, p2), "the ruler's edit reaches everyone");
            Ok(Everywhere("Player1", Huge, srv, p1, p2), "and a player's vassal clan keeps its banner, for everyone");
            Ok(Layers(Shown(srv, "clan_v"))[0] == "60.60" && Layers(Shown(srv, "clan_v"))[1] == "61.61" && Shown(p1, "clan_v") == Shown(srv, "clan_v"), "a computer clan gets the kingdom's new colours, as Coop does");
            var afterEdit = M("s4", true); Load(srv, afterEdit);
            var joinedLater = M("j4", me: "Player1"); Load(afterEdit, joinedLater);
            Ok(Everywhere("Player1", Huge, afterEdit, joinedLater), "also after a restart and for a player who joins later");
            Move(srv, "Player1", null, p1, p2);
            Ok(Everywhere("Player1", Huge, srv, p1, p2), "and when it leaves the kingdom");

            // A vassal that wears the kingdom's colours when the ruler edits.
            (srv, p1, p2) = World(Edited);
            srv.Enter();
            Rule(srv.Kingdoms["ka"], srv.Clans["Player2"]);
            srv.Clans["Player2"].Kingdom = srv.Kingdoms["ka"];
            Load(srv, p1); Load(srv, p2);
            Move(srv, "Player1", "ka", p1, p2);
            string worn = Shown(srv, "Player1");
            Edit(p2, Code(60, 61, 62));
            Deliver(srv, p1, p2);
            Ok(worn != Edited && Everywhere("Player1", worn, srv, p1, p2), "a vassal in the kingdom's colours stays as it is too");
            Move(srv, "Player1", "kb", p1, p2);
            Ok(InColours(srv, 3, 4), "joining the next kingdom repaints it as before");
            Move(srv, "Player1", null, p1, p2);
            Ok(Everywhere("Player1", Edited, srv, p1, p2), "and its own colours still come back when it leaves");

            // Joined before this version: its own colours are not known.
            (srv, p1, p2) = World(Edited);
            Move(srv, "Player1", "ka", p1, p2);
            Mem("Forget");
            Move(srv, "Player1", "kb", p1, p2);
            Ok((string)Mem("Write") == "", "older world: one kingdom's colours are not remembered as the clan's own");
            Mem("Forget");
            Move(srv, "Player1", null, p1, p2);
            Ok(Layers(Shown(srv, "Player1")).Skip(1).All(l => l == "41.41") && Everywhere("Player1", Shown(srv, "Player1"), p1, p2), "older world: the game's two stored colours, as before");

            // A design that was changed in place while remembered: the colours don't fit it any more.
            (srv, p1, p2) = World(Edited);
            Move(srv, "Player1", "ka");
            srv.Clans["Player1"].Banner.BannerDataList[1].MeshId = 333;
            Move(srv, "Player1", null);
            Ok(Layers(Shown(srv, "Player1")).Skip(1).All(l => l == "41.41"), "colours of another design are not used");

            // Computer clans.
            Mem("Forget");
            srv = M("server", true);
            MakeKingdom(srv, "ka", Made, 1, 2);
            MakeClan(srv, "clan_a", Edited, null, 40, 41);
            srv.Enter();
            srv.Clans["clan_a"].Kingdom = srv.Kingdoms["ka"];
            srv.Clans["clan_a"].Kingdom = null;
            Ok(Shown(srv, "clan_a") != Edited && (string)Mem("Write") == "", "computer clans are left to the game");

            // A founder who gives up the kingdom.
            (srv, p1, p2) = World(Edited);
            Found(srv, "Player1", "pk");
            srv.Outbox.Clear();
            srv.Enter();
            srv.Clans["Player1"].Kingdom = null;
            Ok(Shown(srv, "Player1") == Edited, "a founder who leaves keeps the banner");
            // The server's option: a vassal's banner is never repainted.
            memory.GetField("_keepOwn", Any).SetValue(null, true);
            (srv, p1, p2) = World(Edited);
            Move(srv, "Player1", "ka", p1, p2);
            Ok(Everywhere("Player1", Edited, srv, p1, p2), "option on: own colours in someone else's kingdom, for everyone");
            var joined = M("joined", me: "Player2"); Load(srv, joined);
            var kept2 = M("s3", true); Load(srv, kept2);
            Ok(Everywhere("Player1", Edited, joined, kept2), "option on: also for a later player and after a restart");
            Move(srv, "Player1", null, p1, p2);
            Ok(Everywhere("Player1", Edited, srv, p1, p2), "option on: and after leaving");
            memory.GetField("_keepOwn", Any).SetValue(null, false);
            Mem("Read", "nonsense;a|b;Player1|x|1,2|3;;Player9|1|1,x|1,2");
            Ok((string)Mem("Write") == "", "damaged saved data is skipped");
        }

        Console.WriteLine($"{count - fails} of {count} passed");
        return fails;
    }

    static bool Default(ref Banner __result)
    {
        __result = new Banner(Code(20, 21, 22));
        return false;
    }

    static bool Skip() => false;
    static string[] Layers(string code)
    {
        var p = code.Split('.');
        return Enumerable.Range(0, p.Length / 10).Select(i => p[i * 10 + 1] + "." + p[i * 10 + 2]).ToArray();
    }

    static object Message(string code, string id)
    {
        var t = typeof(PlayerBannerHandler).Assembly.GetType("GameInterface.Services.Banners.Messages.NetworkUpdatePlayerBanner");
        return t.GetConstructors(Any)[0].Invoke(new object[] { code, id, Col(1), Col(2) });
    }
}
