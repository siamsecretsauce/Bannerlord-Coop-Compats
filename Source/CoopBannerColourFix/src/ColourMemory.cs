using System;
using TaleWorlds.CampaignSystem;

namespace CoopBannerColourFix
{
    /// <summary>Saves the remembered colours with the world. Without this module the game drops them at the next save, nothing else.</summary>
    public sealed class ColourMemory : CampaignBehaviorBase
    {
        public ColourMemory() : base("CoopBannerColourFix.ColourMemory") { KingdomColours.Forget(); }

        public override void RegisterEvents() { }

        public override void SyncData(IDataStore store)
        {
            try
            {
                string text = store.IsSaving ? KingdomColours.Write() : "";
                store.SyncData("coopBannerColourFix_colours", ref text);
                if (store.IsLoading) KingdomColours.Read(text);
            }
            catch (Exception e) { Log.Once("memory", "the remembered colours could not be saved or read: " + e.GetBaseException().Message); }
        }
    }
}
