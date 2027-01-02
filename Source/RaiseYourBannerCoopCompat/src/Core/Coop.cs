using System;
using System.Reflection;

namespace RaiseYourBannerCoopCompat
{
    /// <summary>The few things this module asks Bannerlord Coop, all found by name.</summary>
    internal static class Coop
    {
        private delegate bool IdOf(object thing, out string id);

        private static Func<bool> _active, _copy;
        private static MethodInfo _resolve, _id;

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
            return null;
        }

        private static Func<bool> Getter(PropertyInfo property)
        {
            MethodInfo get = property == null || property.PropertyType != typeof(bool) ? null : property.GetGetMethod(true);
            return get == null || !get.IsStatic ? null : (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), get);
        }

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
