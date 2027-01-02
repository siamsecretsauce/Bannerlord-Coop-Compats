using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Autofac;
using GameInterface;
using GameInterface.Services.Entity;
using Missions;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

/// <summary>Stands in for the engine: answers what the code under test asks and writes down what it is told to do.</summary>
public class FakeEngine : DispatchProxy
{
    public static readonly List<string> Names = new List<string>();
    public static readonly List<string> Calls = new List<string>();
    public static readonly Dictionary<long, Agent> Agents = new Dictionary<long, Agent>();

    public static int Index(string name) { int i = Names.IndexOf(name); if (i < 0) { Names.Add(name); i = Names.Count - 1; } return i; }

    protected override object Invoke(MethodInfo method, object[] a)
    {
        switch (method.Name)
        {
            case "GetActionCodeWithName": return Index((string)a[0]);
            case "GetActionNameWithCode": return (int)a[0] < 0 || (int)a[0] >= Names.Count ? "" : Names[(int)a[0]];
            case "SetActionChannel":
                Agent agent = Agents[(long)((UIntPtr)a[0]).ToUInt64()];
                string name = (int)a[2] < 0 ? "none" : Names[(int)a[2]];
                Calls.Add("pose " + Who(agent) + " " + name);
                Marshal.WriteInt32(People.Pointer(agent, "_channel" + a[1] + "CurrentActionPointer"), (int)a[2]);
                return true;
            case "GetImmediateEnemy": Calls.Add("attacker " + Who(Agents[(long)((UIntPtr)a[0]).ToUInt64()])); return null;
            case "SetPosition": Calls.Add("move " + Who(Agents[(long)((UIntPtr)a[0]).ToUInt64()])); return null;
            case "SetCreateDumpOnWarnings": Calls.Add("dumps for warnings " + a[0]); return null;
        }
        Type result = method.ReturnType;
        return result == typeof(void) || !result.IsValueType ? null : Activator.CreateInstance(result);
    }

    static string Who(Agent agent) { return People.Names.First(p => ReferenceEquals(p.Value, agent)).Key; }

    /// <summary>Puts a stand-in behind every interface through which the game's DLLs talk to the engine.</summary>
    public static void Install()
    {
        foreach (Type holder in new[] { typeof(MBAPI), typeof(Agent).Assembly.GetType("TaleWorlds.MountAndBlade.MBAPI"), typeof(Utilities).Assembly.GetType("TaleWorlds.Engine.EngineApplicationInterface") }.Distinct())
            foreach (FieldInfo field in holder.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                if (field.FieldType.IsInterface && field.GetValue(null) == null) field.SetValue(null, DispatchProxy.Create(field.FieldType, typeof(FakeEngine)));
    }
}

public sealed class Me : IControllerIdProvider
{
    public string ControllerId { get { return "me"; } }
    public void SetControllerId(string id) { }
    public void SetControllerAsPlatformId() { }
    public void SetControllerFromProgramArgs() { }
}

/// <summary>Real Agent objects without an engine behind them, and Coop's real list of who runs whom.</summary>
public static class People
{
    public static readonly Dictionary<string, Agent> Names = new Dictionary<string, Agent>();
    public static NetworkAgentRegistry Registry;
    public static Mission Mission;
    static IContainer _container;
    static long _next = 1000;

    public static void Coop(bool on)
    {
        if (_container == null)
        {
            Registry = new NetworkAgentRegistry(new Me());
            var builder = new ContainerBuilder();
            builder.RegisterInstance(Registry).As<INetworkAgentRegistry>();
            _container = builder.Build();
        }
        if (on) ContainerProvider.SetContainer(_container); else ContainerProvider.Clear();
    }

    public static IntPtr Pointer(Agent agent, string field) { return unchecked((IntPtr)(long)((UIntPtr)Field(field).GetValue(agent)).ToUInt64()); }

    static FieldInfo Field(string name) { return typeof(Agent).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); }

    /// <summary>runBy: "me", another player's name, or null for an agent Coop doesn't know.</summary>
    public static Agent New(string name, string runBy, AgentControllerType controller)
    {
        var agent = (Agent)RuntimeHelpers.GetUninitializedObject(typeof(Agent));
        foreach (FieldInfo field in typeof(Agent).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
        {
            if (field.FieldType != typeof(UIntPtr)) continue;
            IntPtr memory = Marshal.AllocHGlobal(64);
            for (int i = 0; i < 64; i += 4) Marshal.WriteInt32(memory, i, 0);
            field.SetValue(agent, (UIntPtr)(ulong)memory.ToInt64());
        }
        Field("_pointer").SetValue(agent, (UIntPtr)(ulong)++_next);
        FakeEngine.Agents[_next] = agent;
        Marshal.WriteInt32(Pointer(agent, "_statePointer"), (int)AgentState.Active);
        Marshal.WriteInt32(Pointer(agent, "_controllerTypePointer"), (int)controller);
        Marshal.WriteInt32(Pointer(agent, "_channel0CurrentActionPointer"), -1);
        Marshal.WriteInt32(Pointer(agent, "_channel1CurrentActionPointer"), -1);
        Field("<Index>k__BackingField").SetValue(agent, (int)_next);
        Field("_creationIndex")?.SetValue(agent, (int)_next);
        Field("<Mission>k__BackingField")?.SetValue(agent, Mission);
        foreach (FieldInfo list in typeof(Agent).GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Where(f => f.FieldType.IsGenericType && f.FieldType.GetConstructor(Type.EmptyTypes) != null)) list.SetValue(agent, Activator.CreateInstance(list.FieldType));
        Names[name] = agent;
        if (runBy != null && !Registry.TryRegisterAgent(runBy, Guid.NewGuid(), agent)) throw new InvalidOperationException("Coop didn't take " + name);
        return agent;
    }

    public static void Human(Agent agent) { Marshal.WriteInt32(Pointer(agent, "_flagsPointer"), (int)AgentFlag.IsHumanoid); }

    public static void Pose(Agent agent, string name) { Marshal.WriteInt32(Pointer(agent, "_channel0CurrentActionPointer"), name == null ? -1 : FakeEngine.Index(name)); }
}
