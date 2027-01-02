using System;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;

namespace RaiseYourBannerCoopCompat
{
    /// <summary>The few things this module asks Bannerlord Coop, all found by name.</summary>
    internal static class Coop
    {
        private delegate bool IdOf(object thing, out string id);

        private static Func<bool> _active, _copy;
        private static MethodInfo _resolve, _id;
        private static ConstructorInfo _origin;
        private static PropertyInfo _party, _partyId;
        private static Type _scope;

        /// <summary>The name that is missing, or null.</summary>
        internal static string Find()
        {
            const BindingFlags any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Assembly coop = Battle.Loaded("GameInterface");
            Type gate = coop.GetType("GameInterface.Services.MapEvents.BattleSpawnGate", false);
            if (gate == null) return "BattleSpawnGate";
            _active = Getter(gate.GetProperty("IsCoopBattleActive", any));
            if (_active == null) return "BattleSpawnGate.IsCoopBattleActive";
            _copy = Getter(gate.GetProperty("SuppressCapture", any));
            if (_copy == null) return "BattleSpawnGate.SuppressCapture";
            Type objects = coop.GetType("GameInterface.Services.ObjectManager.IObjectManager", false), provider = coop.GetType("GameInterface.ContainerProvider", false);
            if (objects == null) return "IObjectManager";
            _id = objects.GetMethod("TryGetId", new[] { typeof(object), typeof(string).MakeByRefType() });
            if (_id == null) return "IObjectManager.TryGetId";
            MethodInfo resolve = provider == null ? null : provider.GetMethod("TryResolve", any);
            if (resolve == null || !resolve.IsGenericMethodDefinition) return "ContainerProvider.TryResolve";
            _resolve = resolve.MakeGenericMethod(objects);
            _scope = coop.GetType("GameInterface.Registry.Auto.TransientEquipmentSyncScope", false);

            // Only extra bearers need this. Without it soldiers carry the banners themselves.
            Type origin = coop.GetType("GameInterface.Services.MapEvents.TroopSupply.CoopAgentOrigin", false);
            _party = origin == null ? null : origin.GetProperty("Party", any);
            _partyId = origin == null ? null : origin.GetProperty("MapEventPartyId", any);
            _origin = null;
            if (origin != null) foreach (ConstructorInfo make in origin.GetConstructors()) if (Fits(make.GetParameters())) _origin = make;
            if (_party == null || _party.PropertyType != typeof(PartyBase) || _partyId == null || _partyId.PropertyType != typeof(string)) _origin = null;
            if (_origin == null) Log.Line("this version of Bannerlord Coop has no fitting CoopAgentOrigin. Soldiers carry the banners themselves, nobody is added.");
            return null;
        }

        private static readonly Type[] Needs = { typeof(CharacterObject), typeof(PartyBase), typeof(int), typeof(Banner), typeof(UniqueTroopDescriptor), typeof(string) };

        private static bool Fits(ParameterInfo[] parameters)
        {
            if (parameters.Length < Needs.Length) return false;
            for (int i = 0; i < parameters.Length; i++) if (i < Needs.Length ? parameters[i].ParameterType != Needs[i] : !parameters[i].IsOptional) return false;
            return true;
        }

        /// <summary>Whether this is a soldier of a battle that Coop runs, so that somebody can be added to his party.</summary>
        internal static bool CanJoin(IAgentOriginBase soldier) { return _origin != null && _origin.DeclaringType.IsInstanceOfType(soldier) && _partyId.GetValue(soldier, null) != null; }

        /// <summary>
        /// What Coop needs to know of somebody added to a soldier's party: the party, for his colours and so that he leaves with it.
        /// His number is 0, which no soldier of the server has. So he never counts as one of the party's soldiers, neither dead nor alive.
        /// </summary>
        internal static IAgentOriginBase Join(IAgentOriginBase soldier, CharacterObject who)
        {
            var with = new object[_origin.GetParameters().Length];
            with[0] = who; with[1] = _party.GetValue(soldier, null); with[2] = -1; with[3] = soldier.Banner; with[4] = new UniqueTroopDescriptor(0); with[5] = _partyId.GetValue(soldier, null);
            return (IAgentOriginBase)_origin.Invoke(with);
        }

        private static Func<bool> Getter(PropertyInfo property)
        {
            MethodInfo get = property == null || property.PropertyType != typeof(bool) ? null : property.GetGetMethod(true);
            return get == null || !get.IsStatic ? null : (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), get);
        }

        /// <summary>
        /// Around making a soldier, as Coop does for its copies: his gear is only for this battle. Otherwise Coop takes it for new gear of
        /// the world and writes an error for every man. Null if this version of Coop has no such thing.
        /// </summary>
        internal static IDisposable OnlyForThisBattle() { return _scope == null ? null : Activator.CreateInstance(_scope) as IDisposable; }

        internal static bool InBattle { get { return _active(); } }

        /// <summary>
        /// True while Coop builds its copy of a soldier that another PC runs. The same mark keeps Coop from sending him on.
        /// </summary>
        internal static bool BuildsCopy { get { return _copy(); } }

        /// <summary>Whether Coop can name this to the other PCs. It drops a soldier's whole weapon list if it can't name one of them.</summary>
        internal static bool Knows(object thing)
        {
            var found = new object[] { null };
            if (!(bool)_resolve.Invoke(null, found) || found[0] == null) return false;
            var ask = (IdOf)Delegate.CreateDelegate(typeof(IdOf), found[0], _id);
            string id;
            return ask(thing, out id) && !string.IsNullOrEmpty(id);
        }
    }
}
