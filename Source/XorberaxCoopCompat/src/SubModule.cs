// Xorberax Coop Compat. Written from scratch; contains no code from Xorberax's Legacy, Bannerlord Coop or any other mod.
// Xorberax's Legacy is only used if it is installed, and its members are found by name at run time.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyTitle("Xorberax Coop Compat")]
[assembly: InternalsVisibleTo("XorberaxCoopCompat.Tests")]

namespace XorberaxCoopCompat
{
    public sealed class SubModule : MBSubModuleBase
    {
        private static bool _resolving;
        private int _tickErrors;

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            if (_resolving) return;
            _resolving = true;
            // Coop's DLLs are in Coop's folder, so they are handed over from memory. Nothing is loaded from disk here.
            AppDomain.CurrentDomain.AssemblyResolve += (sender, request) =>
            {
                string name = new AssemblyName(request.Name).Name;
                foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
                    if (loaded.GetName().Name == name) return loaded;
                return null;
            };
        }

        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            if (!OnServerFolder()) InstallPlayerSide();
        }

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);
            var starter = gameStarterObject as CampaignGameStarter;
            if (starter == null) return;
            if (OnServerFolder()) Try(() => StartServer(starter));
            else
            {
                InstallPlayerSide();
                if (CoopLoaded) Try(() => StartServerIfHosting(starter));
            }
        }

        protected override void OnApplicationTick(float dt)
        {
            base.OnApplicationTick(dt);
            if (_tickErrors >= 20 || OnServerFolder() || !CoopLoaded) return;
            try { TickPlayerSide(); }
            catch (Exception e)
            {
                if (++_tickErrors == 1) Log.Line("an error while talking to the server: " + e);
                if (_tickErrors == 20) Block();
            }
        }

        // The methods below name Coop's and Harmony's types. They are never inlined, so a missing one is caught by the caller.

        /// <summary>The patches come first and on their own: they keep the bank closed even if the rest can't work with this Coop version.</summary>
        private static void InstallPlayerSide()
        {
            Try(Patch);
            if (CoopLoaded) Try(Listen);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Patch() { Patches.Install(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Listen() { Client.Listen(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void StartServer(CampaignGameStarter starter)
        {
            Server.Prepare();
            starter.AddBehavior(new LedgerBehavior());
        }

        // A server started from a player's own game folder.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void StartServerIfHosting(CampaignGameStarter starter) { if (Coop.IsServer) StartServer(starter); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void TickPlayerSide() { Client.Tick(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void StayClosed() { Client.Broken = "too many errors, see its log"; Log.Line("too many errors, everything stays closed until the game is restarted."); }

        private static void Try(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                Log.Once("start", "could not start: " + e.GetBaseException().Message);
                Block();
            }
        }

        private static void Block()
        {
            try { StayClosed(); } catch (Exception) { }
        }

        private static bool _coop;

        /// <summary>Whether Coop is running at all. Uses no Coop type.</summary>
        internal static bool CoopLoaded
        {
            get
            {
                if (!_coop) foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies()) _coop |= loaded.GetName().Name == "GameInterface";
                return _coop;
            }
        }

        private static readonly bool Server64 = string.Equals(Path.GetFileName(Log.BinFolder()), "Win64_Shipping_Server", StringComparison.OrdinalIgnoreCase);
        private static bool OnServerFolder() { return Server64; }
    }
}
