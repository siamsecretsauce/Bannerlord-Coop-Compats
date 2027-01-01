using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;

static class Boot
{
    static string Folder(string variable)
    {
        string value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(value))
            throw new InvalidOperationException("Set " + variable + " first. See README.md.");
        return System.IO.Path.GetFullPath(value);
    }

    static int Main(string[] a)
    {
        string[] d =
        {
            Folder("HARMONY_BIN"),
            Folder("SANDBOX_BIN"),
            Folder("GAME_BIN")
        };
        AssemblyLoadContext.Default.Resolving += (c, n) =>
        {
            foreach (var x in d)
            {
                var p = Path.Combine(x, n.Name + ".dll");
                if (File.Exists(p))
                    return c.LoadFromAssemblyPath(p);
            }

            return null;
        };
        return T.Run(a);
    }
}

static class T
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static int n, bad;
    static void Ok(bool b, string s)
    {
        n++;
        if (!b)
            bad++;
        Console.WriteLine((b ? "  ok    " : "  FAIL  ") + s);
    }

    static object New(Type t) => RuntimeHelpers.GetUninitializedObject(t);
    static X New<X>() => (X)New(typeof(X));
    static FieldInfo F(Type t, string f)
    {
        for (; t != null; t = t.BaseType)
        {
            var r = t.GetField(f, Any | BindingFlags.DeclaredOnly) ?? t.GetField("<" + f + ">k__BackingField", Any | BindingFlags.DeclaredOnly);
            if (r != null)
                return r;
        }

        throw new Exception("field " + f);
    }

    static void Set(object o, string f, object v) => F(o as Type ?? o.GetType(), f).SetValue(o is Type ? null : o, v);
    static Clan C(string id, CultureObject cu, Kingdom k = null)
    {
        var c = New<Clan>();
        c.StringId = id;
        Set(c, "Culture", cu);
        Set(c, "_kingdom", k);
        if (k != null)
            ((IList)F(typeof(Kingdom), "_clans").GetValue(k)).Add(c);
        return c;
    }

    static Kingdom K()
    {
        var k = New<Kingdom>();
        var f = F(typeof(Kingdom), "_clans");
        f.SetValue(k, Activator.CreateInstance(f.FieldType));
        return k;
    }

    static Settlement S(Clan owner, CultureObject cu, bool castle = false)
    {
        var s = New<Settlement>();
        var t = New<Town>();
        Set(t, "_isCastle", castle);
        Set(t, "_ownerClan", owner);
        s.Town = t;
        s.Culture = cu;
        var p = New<TaleWorlds.CampaignSystem.Party.PartyBase>();
        Set(p, "Settlement", s);
        Set(t, "_owner", p);
        Set(s, "SettlementComponent", t);
        return s;
    }

    public static int Run(string[] a)
    {
        string dll = a[0];
        bool expect = a.Length < 2;
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(dll);
        var t = asm.GetType("CoopServerModRunner.SubModule", true);
        Ok(asm.GetTypes().Length > 0, "the game can list this module's types before MCM is found");
        var m = Activator.CreateInstance(t);
        void Call(string x, params object[] y) => t.GetMethod(x, Any).Invoke(m, y);
        Call("OnSubModuleLoad");
        Call("OnBeforeInitialModuleScreenSetAsRoot");
        int Patches(string id) => Harmony.GetAllPatchedMethods().Count(x => Harmony.GetPatchInfo(x).Owners.Contains(id));
        if (!expect)
        {
            Ok(!Harmony.GetAllPatchedMethods().Any(), "nothing started: " + a[1]);
            Console.WriteLine($"{n - bad} of {n}");
            return bad;
        }

        foreach (var x in Harmony.GetAllPatchedMethods())
            Console.WriteLine("        " + x.DeclaringType.Name + "." + x.Name + " <- " + string.Join(",", Harmony.GetPatchInfo(x).Owners));
        Ok(Patches("CIMO.AutoResolveRebalanced") == 6, "AutoResolve Rebalanced: all 6 of its patches fit this game version");
        Ok(Patches("com.darkstyleee.culturalintegration") == 3, "Cultural Integration: all 3 of its patches fit");
        var ar = AppDomain.CurrentDomain.GetAssemblies().Single(x => x.GetName().Name == "AutoResolveRebalanced");
        var snap = ar.GetType("AutoResolveRebalanced.SimulationSettingsSnapshot");
        var v = snap.GetMethod("Capture", Any).Invoke(null, null);
        Ok((float)snap.GetProperty("DamageScale").GetValue(v) == 7.5f && !(bool)snap.GetProperty("ShieldEnabled").GetValue(v) && (float)snap.GetProperty("ArmorPower").GetValue(v) == 0.6f, "AutoResolve uses the saved settings, and defaults for the rest");
        // campaign
        var camp = New<Campaign>();
        Set(typeof(Campaign), "Current", camp);
        var gm = New<GameModels>();
        Set(camp, "_gameModels", gm);
        Set(gm, "SettlementLoyaltyModel", New<DefaultSettlementLoyaltyModel>());
        var ci = AppDomain.CurrentDomain.GetAssemblies().Single(x => x.GetName().Name == "CulturalIntegration");
        var bt = ci.GetType("CulturalIntegration.Behaviors.CulturalIntegrationBehavior");
        var b = Activator.CreateInstance(bt);
        bool Realm(Settlement s) => (bool)bt.GetMethod("IsInPlayerRealm").Invoke(b, new object[] { s });
        float Int(Settlement s) => (float)bt.GetMethod("GetIntegration").Invoke(b, new object[] { s });
        void Day(Settlement s) => bt.GetMethod("OnDailyTickSettlement", Any).Invoke(b, new object[] { s });
        CultureObject e = New<CultureObject>(), w = New<CultureObject>();
        e.StringId = "empire";
        w.StringId = "vlandia";
        Kingdom k1 = K(), k2 = K();
        var p1 = C("Player1", e);
        var p2 = C("Player2", e, k1);
        var ally = C("clan_a", e, k1);
        var ai = C("clan_b", e, k2);
        var gone = C("Player3", e, k2);
        Set(gone, "_isEliminated", true);
        Settlement s1 = S(p1, w), s2 = S(p2, w), s3 = S(ally, w), s4 = S(ai, w);
        Ok(Realm(s1) && Realm(s2), "two players in different realms both count");
        Ok(Realm(s3), "an ally's town in a player's kingdom counts");
        Ok(!Realm(s4), "a computer kingdom doesn't, not even with a retired player's clan in it");
        Ok(!Realm(null), "no settlement: no crash");
        for (int i = 0; i < 50; i++)
            Day(s1);
        Ok(Math.Abs(Int(s1) - 0.5f) < 0.001f, "50 days at the saved setting of 100 days: half integrated (" + Int(s1) + ")");
        for (int i = 0; i < 60; i++)
            Day(s1);
        Ok(Int(s1) == 1f, "fully integrated after that");
        ExplainedNumber r = new ExplainedNumber(-5f);
        object[] args =
        {
            s1.Town,
            r
        };
        ci.GetType("CulturalIntegration.Patches.LoyaltyChangePatch").GetMethod("Postfix", Any).Invoke(null, args);
        Ok(((ExplainedNumber)args[1]).ResultNumber > -5f, "a player's town gets its loyalty back: -5 -> " + ((ExplainedNumber)args[1]).ResultNumber);
        for (int i = 0; i < 110; i++)
            Day(s4);
        args = new object[]
        {
            s4.Town,
            r
        };
        ci.GetType("CulturalIntegration.Patches.LoyaltyChangePatch").GetMethod("Postfix", Any).Invoke(null, args);
        Ok(((ExplainedNumber)args[1]).ResultNumber == -5f, "a computer kingdom's town doesn't");
        Console.WriteLine($"{n - bad} of {n}");
        return bad;
    }
}
