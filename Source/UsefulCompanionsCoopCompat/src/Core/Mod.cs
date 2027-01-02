using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using UsefulCompanionsCoopCompat.Net;

namespace UsefulCompanionsCoopCompat
{
    /// <summary>The members of Useful Companions that are used, all found by name at run time. Nothing of the mod is copied or shipped.</summary>
    internal static class Mod
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        private static Assembly _mod;
        private static FieldInfo _orders, _active, _days, _percent, _morale;
        private static MethodInfo _refresh;

        internal static readonly List<string> Missing = new List<string>();

        internal static bool Find()
        {
            _mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "UsefulCompanions");
            if (_mod == null) return false;
            Type dialogues = Class("Dialogues.UCDialogues"), quartermaster = Class("Dialogues.UCQuarterMaster");
            _orders = Field(dialogues, "qd", quartermaster);
            _active = Field(quartermaster, "active", typeof(bool));
            _days = Field(quartermaster, "sDays", typeof(byte));
            _percent = Field(quartermaster, "goldMax", typeof(byte));
            _morale = Field(quartermaster, "improveM", typeof(bool));
            _refresh = Method("Dialogues.UCQuarterMaster", "Refresh");
            return true;
        }

        private static Type Class(string name) { return _mod.GetType("UsefulCompanions." + name); }

        private static FieldInfo Field(Type type, string name, Type holds)
        {
            FieldInfo field = type == null ? null : type.GetField(name, Any);
            if (field != null && field.FieldType == holds) return field;
            Missing.Add(name);
            return null;
        }

        internal static MethodInfo Method(string type, string name)
        {
            Type found = Class(type);
            MethodInfo method = found == null ? null : found.GetMethod(name, Any);
            if (method == null) Missing.Add(type + "." + name);
            return method;
        }

        internal static bool SetAnswer(object dialogues, bool value)
        {
            FieldInfo field = dialogues.GetType().GetField("temp", Any);
            if (field == null || field.FieldType != typeof(bool)) return false;
            field.SetValue(dialogues, value);
            return true;
        }

        private static object Quartermaster()
        {
            if (_orders == null || _active == null || _days == null || _percent == null || _morale == null || Campaign.Current == null || Campaign.Current.CampaignBehaviorManager == null) return null;
            object dialogues = Campaign.Current.CampaignBehaviorManager.GetBehaviors<CampaignBehaviorBase>().FirstOrDefault(b => b.GetType() == _orders.DeclaringType);
            return dialogues == null ? null : _orders.GetValue(dialogues);
        }

        /// <summary>What the mod's dialogue shows, or null without the mod.</summary>
        internal static UccRequest Orders()
        {
            object q = Quartermaster();
            return q == null ? null : new UccRequest { Active = (bool)_active.GetValue(q), Days = (byte)_days.GetValue(q), Percent = (byte)_percent.GetValue(q), Morale = (bool)_morale.GetValue(q) };
        }

        internal static void Show(UccRequest orders)
        {
            object q = Quartermaster();
            if (q == null) return;
            _active.SetValue(q, orders.Active);
            _days.SetValue(q, (byte)orders.Days);
            _percent.SetValue(q, (byte)orders.Percent);
            _morale.SetValue(q, orders.Morale);
            if (_refresh != null) _refresh.Invoke(q, null);
        }
    }
}
