using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;

namespace ForgeMasterCoopCompat
{
    /// <summary>The members of ForgeMaster that are used, all found by name at run time. Nothing of the mod is copied or shipped.</summary>
    internal static class Mod
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        private static Assembly _mod;
        private static MethodInfo _recipe, _prices, _material, _quality, _xp, _melt, _refreshSmiths, _refreshList, _refreshSelection, _cancel, _for;
        private static PropertyInfo _open;
        private static FieldInfo _kind, _count, _batch, _reason, _melting;
        private static Func<bool> _free;
        private static PropertyInfo _endlessPlayer, _endlessCompanions, _staminaCost, _freeBuild, _order, _smelt, _refine;

        internal static MethodInfo Craft, Smelt, Tick;

        /// <summary>Null, or the first thing that isn't there. Then nothing may be patched.</summary>
        internal static string Find()
        {
            _mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "ForgeMaster");
            if (_mod == null) return "DLL in memory";
            try
            {
                Type action = Class("Crafting.ForgeAction"), math = Class("Crafting.ForgeMath"), cost = Class("Crafting.MaterialCost"), screen = Class("UI.CraftingVMMixin"), config = Class("Config");
                Craft = Method(action, "TryCraft", typeof(bool), typeof(ItemObject), typeof(Hero), typeof(EquipmentElement).MakeByRefType());
                Smelt = Method(action, "TrySmelt", typeof(bool), typeof(EquipmentElement), typeof(Hero));
                _melt = Method(action, "SmeltRecipe", null, typeof(ItemObject));
                _recipe = Method(math, "RecipeFor", null, typeof(ItemObject), typeof(int[]));
                _prices = Method(math, "MaterialPrices", typeof(int[]));
                _material = Method(math, "MaterialItem", typeof(ItemObject), Class("Crafting.ForgeMaterial"));
                _quality = Method(math, "RollQuality", typeof(ItemModifier), typeof(ItemObject), typeof(Hero));
                _xp = Method(math, "SmithingXp", typeof(int), typeof(ItemObject), typeof(int));
                _kind = Field(cost, "Material");
                _count = Field(cost, "Count");
                Tick = Method(screen, "TickBatch", typeof(void));
                _refreshSmiths = Method(screen, "RefreshSmiths", typeof(void));
                _refreshList = Method(screen, "RefreshList", typeof(void));
                _refreshSelection = Method(screen, "RefreshSelection", typeof(void));
                _batch = Field(screen, "_batch");
                _reason = Field(screen, "_batchReason");
                _melting = Field(screen, "_isForgeSmelting");
                _cancel = Method(_batch.FieldType, "Cancel", typeof(void));
                _open = Need(screen.GetProperty("ActiveForgeVM", Any), "CraftingVMMixin.ActiveForgeVM");
                _for = Method(screen, "For", screen, _open.PropertyType);
                MemberInfo free = Need((MemberInfo)config.GetProperty("FreeCrafting", Any) ?? config.GetField("FreeCrafting", Any), "Config.FreeCrafting");
                var property = free as PropertyInfo;
                _free = () => (bool)(property != null ? property.GetValue(null, null) : ((FieldInfo)free).GetValue(null));
                _endlessPlayer = Setting(config, "InfiniteStaminaPlayer", typeof(bool));
                _endlessCompanions = Setting(config, "InfiniteStaminaCompanions", typeof(bool));
                _staminaCost = Setting(config, "EnergyCostMultiplier", typeof(float));
                _freeBuild = Setting(config, "XpFreeBuildMultiplier", typeof(float));
                _order = Setting(config, "XpOrderMultiplier", typeof(float));
                _smelt = Setting(config, "XpSmeltMultiplier", typeof(float));
                _refine = Setting(config, "XpRefineMultiplier", typeof(float));
                return null;
            }
            catch (MissingMemberException e) { return e.Message; }
        }

        private static T Need<T>(T member, string name) where T : class { if (member == null) throw new MissingMemberException(name); return member; }
        private static Type Class(string name) { return Need(_mod.GetType("ForgeMaster." + name), name); }
        private static PropertyInfo Setting(Type config, string name, Type type)
        {
            PropertyInfo property = Need(config.GetProperty(name, Any), "Config." + name);
            if (property.PropertyType != type) throw new MissingMemberException("Config." + name);
            return property;
        }

        private static FieldInfo Field(Type type, string name) { return Need(type.GetField(name, Any), type.Name + "." + name); }

        private static MethodInfo Method(Type type, string name, Type returns, params Type[] takes)
        {
            MethodInfo method = Need(type.GetMethod(name, Any, null, takes, null), type.Name + "." + name);
            if (returns != null && method.ReturnType != returns) throw new MissingMemberException(type.Name + "." + name);
            return method;
        }

        /// <summary>What forging takes, as item and amount below 0.</summary>
        internal static List<KeyValuePair<ItemObject, int>> ToForge(ItemObject item)
        {
            return _free() ? new List<KeyValuePair<ItemObject, int>>() : Read(_recipe.Invoke(null, new object[] { item, _prices.Invoke(null, null) }), -1);
        }

        /// <summary>What melting gives, and the charcoal it takes.</summary>
        internal static List<KeyValuePair<ItemObject, int>> ToMelt(ItemObject item) { return Read(_melt.Invoke(null, new object[] { item }), 1); }

        // Null when a material doesn't exist in this game.
        private static List<KeyValuePair<ItemObject, int>> Read(object costs, int sign)
        {
            var list = new List<KeyValuePair<ItemObject, int>>();
            foreach (object cost in (IEnumerable)costs)
            {
                var material = (ItemObject)_material.Invoke(null, new[] { _kind.GetValue(cost) });
                if (material == null) return null;
                list.Add(new KeyValuePair<ItemObject, int>(material, sign * (int)_count.GetValue(cost)));
            }
            return list;
        }

        internal static ItemModifier Quality(ItemObject item, Hero smith) { return (ItemModifier)_quality.Invoke(null, new object[] { item, smith }); }
        internal static int Experience(ItemObject item, int usual) { return (int)_xp.Invoke(null, new object[] { item, usual }); }

        /// <summary>What the mod is set to on this PC.</summary>
        internal static Net.FmcSettings Settings()
        {
            return new Net.FmcSettings
            {
                Protocol = Server.Protocol, EndlessPlayer = (bool)_endlessPlayer.GetValue(null, null), EndlessCompanions = (bool)_endlessCompanions.GetValue(null, null),
                Cost = (float)_staminaCost.GetValue(null, null), FreeBuild = (float)_freeBuild.GetValue(null, null), Order = (float)_order.GetValue(null, null),
                Smelt = (float)_smelt.GetValue(null, null), Refine = (float)_refine.GetValue(null, null)
            };
        }

        // ---- the Forge tab, when it is open

        private static object Screen()
        {
            object open = _open.GetValue(null, null);
            return open == null ? null : _for.Invoke(null, new[] { open });
        }

        /// <summary>After a refusal: the rest of the order is dropped.</summary>
        internal static void StopOrder()
        {
            object screen = Screen(), batch = screen == null ? null : _batch.GetValue(screen);
            if (batch == null) return;
            _reason.SetValue(screen, "failed");
            _cancel.Invoke(batch, null);
        }

        /// <summary>Shows the new baggage and stamina. While an order is running the mod does that by itself.</summary>
        internal static void Refresh()
        {
            object screen = Screen();
            if (screen == null || _batch.GetValue(screen) != null) return;
            _refreshSmiths.Invoke(screen, null);
            ((bool)_melting.GetValue(screen) ? _refreshList : _refreshSelection).Invoke(screen, null);
        }
    }
}
