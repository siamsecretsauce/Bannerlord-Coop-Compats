using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using TaleWorlds.CampaignSystem;

namespace CoopSettingsSync
{
    /// <summary>One setting of a mod on this PC.</summary>
    internal sealed class Slot
    {
        internal string Key, Title;
        internal Type Type;
        internal bool NeedsRestart;
        internal Func<object> Get;
        internal Action<object> Set;

        internal string Text
        {
            get
            {
                object value = Get();
                if (value is bool) return (bool)value ? "true" : "false";
                PropertyInfo index = Index(value);
                return index != null ? Convert.ToString(index.GetValue(value, null), CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            }
        }

        /// <summary>Puts a text from the server in. Throws when it doesn't fit this setting.</summary>
        internal void Put(string text)
        {
            object value = Get();
            PropertyInfo index = Index(value);
            if (index != null)
            {
                // A list to choose from. It stays the same object, only the choice changes.
                int choice = int.Parse(text, CultureInfo.InvariantCulture);
                var list = value as ICollection;
                if (choice < 0 || list != null && choice >= list.Count) throw new FormatException("there is no choice " + choice);
                index.SetValue(value, choice, null);
                return;
            }
            Set(Type == typeof(string) ? text : Type == typeof(bool) ? bool.Parse(text) : Number(text, Type));
        }

        /// <summary>Returns what puts the present value back.</summary>
        internal Action Keep()
        {
            object value = Get();
            if (Index(value) == null) return () => Set(value);
            string choice = Text;
            return () => Put(choice);
        }

        internal bool Same(string text)
        {
            string now = Text;
            double a, b;
            if (Type == typeof(string)) return now == text;
            if (double.TryParse(now, NumberStyles.Float, CultureInfo.InvariantCulture, out a) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out b))
                return Math.Abs(a - b) <= 1e-5 * Math.Max(1, Math.Abs(b));
            return string.Equals(now, text, StringComparison.OrdinalIgnoreCase);
        }

        private static object Number(string text, Type type)
        {
            if (type.IsEnum) return Enum.ToObject(type, long.Parse(text, CultureInfo.InvariantCulture));
            if (type == typeof(decimal)) return decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            double number = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (type != typeof(float) && type != typeof(double)) number = Math.Round(number);
            return Convert.ChangeType(number, type, CultureInfo.InvariantCulture);
        }

        private static PropertyInfo Index(object value)
        {
            if (value == null || value is string || value.GetType().IsPrimitive) return null;
            PropertyInfo index = value.GetType().GetProperty("SelectedIndex");
            return index != null && index.PropertyType == typeof(int) && index.CanWrite ? index : null;
        }
    }

    /// <summary>The settings of one mod on this PC.</summary>
    internal abstract class Target
    {
        internal string Name;
        internal readonly Dictionary<string, Slot> Slots = new Dictionary<string, Slot>();

        /// <summary>False when the mod has replaced its settings object since.</summary>
        internal virtual bool Current { get { return true; } }

        /// <summary>After values were changed. Says what the player has to do before all of them count, or returns null.</summary>
        internal virtual string Changed() { return null; }

        /// <summary>After the player's own values were put back. False when it has to be done again once the world is closed.</summary>
        internal virtual bool Restored() { return true; }

        /// <summary>Null when this PC doesn't have such a mod, or not yet.</summary>
        internal static Target Find(string kind, string id) { return kind == "mcm" ? Mcm.Find(id) : kind == "nh" ? NoHarmony.Find(id) : null; }

        protected static object Read(object from, string name)
        {
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
            for (Type type = from as Type ?? from.GetType(); type != null; type = type.BaseType)
            {
                PropertyInfo property = type.GetProperty(name, any | BindingFlags.DeclaredOnly);
                if (property != null) return property.GetValue(from is Type ? null : from, null);
                FieldInfo field = type.GetField(name, any | BindingFlags.DeclaredOnly);
                if (field != null) return field.GetValue(from is Type ? null : from);
            }
            throw new MissingMemberException(name);
        }

        protected static Assembly Loaded(string name) { return AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == name); }
    }

    /// <summary>Mod Configuration Menu v5. Its members are found by name, so this needs no fixed version of it.</summary>
    internal sealed class Mcm : Target
    {
        private object _provider, _settings;
        private string _id;

        internal static Target Find(string id)
        {
            object provider;
            object settings = Settings(id, out provider);
            if (settings == null) return null;
            var target = new Mcm { _id = id, _provider = provider, _settings = settings, Name = Read(settings, "DisplayName") as string ?? id };
            MethodInfo all = Loaded("MCMv5").GetType("MCM.Abstractions.BaseSettingsExtensions", true).GetMethod("GetAllSettingPropertyDefinitions");
            foreach (object definition in (IEnumerable)all.Invoke(null, new[] { settings }))
            {
                if (Read(definition, "SettingType").ToString() == "Button") continue;
                object reference = Read(definition, "PropertyReference");
                PropertyInfo value = reference.GetType().GetProperty("Value");
                string key = (string)Read(definition, "Id");
                target.Slots[key] = new Slot
                {
                    Key = key, Title = Read(definition, "DisplayName") as string ?? key, Type = (Type)Read(reference, "Type"), NeedsRestart = (bool)Read(definition, "RequireRestart"),
                    Get = () => value.GetValue(reference, null), Set = v => value.SetValue(reference, v, null)
                };
            }
            return target;
        }

        private static object Settings(string id, out object provider)
        {
            provider = null;
            Assembly mcm = Loaded("MCMv5");
            if (mcm == null) return null;
            Type type = mcm.GetType("MCM.Abstractions.BaseSettingsProvider", true);
            provider = type.GetProperty("Instance").GetValue(null, null);
            if (provider == null) return null;
            // Not through its list of definitions: MCM builds that anew every time, which is slow.
            return type.GetMethod("GetSettings").Invoke(provider, new object[] { id });
        }

        internal override bool Current
        {
            get
            {
                object provider;
                return ReferenceEquals(Settings(_id, out provider), _settings);
            }
        }

        // The player may have saved the options screen while the server's values were in it.
        internal override bool Restored()
        {
            _provider.GetType().GetMethod("SaveSettings").Invoke(_provider, new[] { _settings });
            return true;
        }
    }

    /// <summary>Mods based on NoHarmony 2, such as Useful Companions. They keep their settings in a list by name.</summary>
    internal sealed class NoHarmony : Target
    {
        private object _mod;

        internal static Target Find(string folder)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic || !assembly.GetReferencedAssemblies().Any(a => a.Name == "NoHarmony2")) continue;
                Type[] types;
                try { types = assembly.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
                foreach (Type type in types)
                {
                    if (type.IsAbstract || type.BaseType == null || !type.BaseType.IsGenericType || type.BaseType.GetGenericTypeDefinition().FullName != "NoHarmony2.NHLoader`1") continue;
                    object mod = type.BaseType.GetField("instance").GetValue(null);
                    if (mod == null) continue;
                    string path = Read(Read(mod, "NHFiles"), "confDir") as string ?? "";
                    if (!string.Equals(path.Split('\\', '/').Last(), folder, StringComparison.OrdinalIgnoreCase)) continue;
                    return new NoHarmony(mod, folder);
                }
            }
            return null;
        }

        private NoHarmony(object mod, string name)
        {
            _mod = mod;
            Name = name;
            var settings = (IDictionary)Read(mod, "configMod");
            foreach (string key in settings.Keys)
            {
                string own = key;
                // Each entry is (value, description, "the game has to be restarted for it").
                object entry = settings[own];
                Slots[own] = new Slot
                {
                    Key = own, Title = own, Type = Read(entry, "Item1").GetType(),
                    Get = () => Read(settings[own], "Item1"),
                    Set = v =>
                    {
                        object changed = settings[own];
                        changed.GetType().GetField("Item1").SetValue(changed, v);
                        settings[own] = changed;
                    }
                };
            }
        }

        // Such a mod decides when the game starts what it will add to a campaign. Before a campaign is loaded that can be decided again,
        // so a restart isn't needed. Only done for a mod known to do nothing else there.
        internal override string Changed()
        {
            if (_mod.GetType().FullName != "UsefulCompanions.UsefulCompanions") return "restart the game";
            if (Campaign.Current != null) return "leave and join again";
            foreach (string list in new[] { "ModelDelegates", "ModelModes", "TSModels", "ModelCheckList", "BehaviorDelegates", "BehaviorModes", "TSBehaviors" }) ((IList)Read(_mod, list)).Clear();
            _mod.GetType().GetMethod("NoHarmonyLoad").Invoke(_mod, null);
            return null;
        }

        // It saves its settings when the game closes. That may already have happened, so save them once more.
        internal override bool Restored()
        {
            object files = Read(_mod, "NHFiles");
            files.GetType().GetMethod("WriteConfig").Invoke(files, null);
            if (Campaign.Current != null) return false;
            Changed();
            return true;
        }
    }
}
