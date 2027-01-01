using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using HealOnKillFix;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.MountAndBlade;
using Path = System.IO.Path;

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
        string M = Folder("MODULES_DIR") + "/";
        string[] d =
        {
            Folder("HARMONY_BIN"),
            M + "Heal on Kill/bin/Win64_Shipping_Client",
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
        return Go(M);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Go(string m) => T.Run(m);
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

    static int got, dmg;
    static AgentControllerType ctl;
    static bool Cap(object[] __args)
    {
        got++;
        dmg = ((Blow)__args[3]).InflictedDamage;
        return false;
    }

    static bool Ctl(ref AgentControllerType __result)
    {
        __result = ctl;
        return false;
    }

    class Fine : MissionLogic
    {
        public override void OnRegisterBlow(Agent a, Agent v, WeakGameEntity e, Blow b, ref AttackCollisionData c, in MissionWeapon w)
        {
        }
    }

    public static int Run(string M)
    {
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(M + "Heal on Kill/bin/Win64_Shipping_Client/HealthOnKill.dll");
        var t = asm.GetType("HealthOnKill.HealOnKillMissionBehavior");
        MethodInfo D(string x) => t.GetMethod(x, Any | BindingFlags.DeclaredOnly);
        Ok(D("OnRegisterBlow").GetBaseDefinition().DeclaringType == t, "cause: the real mod's hit method is not an override, so the game never calls it");
        Ok(D("OnAgentRemoved").GetBaseDefinition().DeclaringType != t, "its kill method still is one, which is why healing per kill works");
        Ok(HitForwarder.Find(t) == D("OnRegisterBlow"), "the fix finds the mod's method");
        Ok(HitForwarder.Find(typeof(Fine)) == null, "an updated mod that the game already calls is left alone (no double healing)");
        var h = new Harmony("t");
        h.Patch(D("OnRegisterBlow"), new HarmonyMethod(typeof(T), nameof(Cap)));
        h.Patch(AccessTools.PropertyGetter(typeof(Agent), "Controller"), new HarmonyMethod(typeof(T), nameof(Ctl)));
        var mi = (Mission)RuntimeHelpers.GetUninitializedObject(typeof(Mission));
        var f = typeof(Mission).GetField("<MissionBehaviors>k__BackingField", Any);
        void Hit(bool withMod, int d, AgentControllerType c)
        {
            var list = new List<MissionBehavior>();
            var fw = new HitForwarder();
            AccessTools.Property(typeof(MissionBehavior), "Mission").GetSetMethod(true).Invoke(fw, new object[] { mi });
            list.Add(fw);
            if (withMod)
                list.Add((MissionBehavior)Activator.CreateInstance(t));
            f.SetValue(mi, list);
            ctl = c;
            got = 0;
            var ag = (Agent)RuntimeHelpers.GetUninitializedObject(typeof(Agent));
            GC.SuppressFinalize(ag);
            var b = new Blow
            {
                InflictedDamage = d
            };
            var cd = new AttackCollisionData();
            var w = new MissionWeapon();
            ((MissionBehavior)fw).OnRegisterBlow(ag, ag, default, b, ref cd, in w);
        }

        Hit(true, 42, AgentControllerType.Player);
        Ok(got == 1 && dmg == 42, "a player's hit reaches the real mod once, with its damage");
        Hit(true, 42, AgentControllerType.None);
        Ok(got == 0, "another player's troop is skipped");
        Hit(true, 0, AgentControllerType.Player);
        Ok(got == 0, "a hit without damage is skipped");
        Hit(false, 42, AgentControllerType.Player);
        Ok(got == 0, "without the mod: nothing happens");
        Console.WriteLine($"{n - bad} of {n}");
        return bad;
    }
}
