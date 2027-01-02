using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MCM.Abstractions;
using MCM.Abstractions.Base;

[assembly: AssemblyVersion("1.0.2.0")]

namespace CoopServerModRunner
{
    /// <summary>Gives the started mods their settings where MCM itself isn't running. Any other mod still gets none, as before.</summary>
    public sealed class ServerSettingsProvider : BaseSettingsProvider
    {
        private static readonly Dictionary<string, BaseSettings> Known = new Dictionary<string, BaseSettings>();

        public static bool Install()
        {
            if (Instance != null) return false;
            typeof(BaseSettingsProvider).GetProperty("Instance").GetSetMethod(true).Invoke(null, new object[] { new ServerSettingsProvider() });
            return true;
        }

        public static void Add(BaseSettings settings) { Known[settings.Id] = settings; }

        public override BaseSettings GetSettings(string id) { BaseSettings found; return Known.TryGetValue(id, out found) ? found : null; }

        public override IEnumerable<SettingsDefinition> SettingsDefinitions { get { return Enumerable.Empty<SettingsDefinition>(); } }
        public override void SaveSettings(BaseSettings settings) { }
        public override void ResetSettings(BaseSettings settings) { }
        public override void OverrideSettings(BaseSettings settings) { }
        public override IEnumerable<ISettingsPreset> GetPresets(string id) { return Enumerable.Empty<ISettingsPreset>(); }
        public override IEnumerable<UnavailableSetting> GetUnavailableSettings() { return Enumerable.Empty<UnavailableSetting>(); }
        public override IEnumerable<SettingSnapshot> SaveAvailableSnapshots() { return Enumerable.Empty<SettingSnapshot>(); }
        public override IEnumerable<BaseSettings> LoadAvailableSnapshots(IEnumerable<SettingSnapshot> snapshots) { return Enumerable.Empty<BaseSettings>(); }
    }
}
