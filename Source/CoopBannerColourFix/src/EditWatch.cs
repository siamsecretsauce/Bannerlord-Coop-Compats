using System;
using System.Reflection;

namespace CoopBannerColourFix
{
    /// <summary>
    /// Player's side. Coop sends a banner only when the game's own banner screen is confirmed, so an edit made in another
    /// editor's screen never reaches the server. When the player comes back to the map from any other screen and their
    /// clan's banner is not what it was, it is handed to Coop through Coop's own "player banner changed" event. The
    /// server still checks that the sender leads the clan. Loading never counts: the comparison starts on the map.
    /// No editor is named, so this keeps working when one is updated or swapped.
    /// </summary>
    internal static class EditWatch
    {
        private static bool _resolved, _usable;
        private static PropertyInfo _topScreen, _playerClan, _leader, _mainHero, _isServer, _broker;
        private static ConstructorInfo _changed;
        private static MethodInfo _publish, _allow, _revoke;

        private static bool _wasOnMap;
        private static object _clan, _own;
        private static string _before, _ownBefore;

        internal static void Tick()
        {
            if (!_resolved)
            {
                if (GameApi.ClanType == null) return; // Not installed yet, or the game has changed.
                Resolve();
            }
            if (!_usable || (bool)_isServer.GetValue(null, null)) return;

            object screen = _topScreen.GetValue(null, null);
            if (screen == null || NamedLike(screen, "MissionScreen"))
            {
                _wasOnMap = false;
                Forget();
                return;
            }

            if (!NamedLike(screen, "MapScreen"))
            {
                if (!_wasOnMap) return;
                _wasOnMap = false;
                _clan = _playerClan.GetValue(null, null);
                _before = Look(_clan);
                _own = _clan == null ? null : GameApi.OwnBanner(_clan);
                _ownBefore = GameApi.Code(_own);
                return;
            }

            if (_wasOnMap) return;
            _wasOnMap = true;
            object clan = _clan;
            object own = _own;
            string before = _before, ownBefore = _ownBefore;
            Forget();
            if (clan == null || before == null || !ReferenceEquals(clan, _playerClan.GetValue(null, null))) return;
            if (!GameApi.IsCoopPlayerClan(clan)) return;
            object hero = _mainHero.GetValue(null, null);
            if (hero == null || !ReferenceEquals(_leader.GetValue(clan, null), hero)) return;
            string now = Look(clan);
            if (now == null) return;
            if (now == before)
            {
                // A ruler's clan shows the kingdom's banner, but giving the clan a new banner only changes the hidden one.
                // Only a replaced banner counts: Coop itself recolours the hidden one in place.
                object newOwn = GameApi.OwnBanner(clan);
                string newCode = GameApi.Code(newOwn);
                if (ReferenceEquals(newOwn, own) || string.IsNullOrEmpty(newCode) || newCode == ownBefore) return;
                if (!GameApi.Rules(clan, GameApi.KingdomOf(clan))) return;
                GameApi.SetCode(GameApi.ShownBanner(clan), newCode);
            }

            // Coop sends the clan's two colours along with the banner, so they have to match it first.
            // Its "allowed" marker only stops it from logging an error for a change made on the player's side.
            _allow.Invoke(null, null);
            try { GameApi.StoreColours(clan); }
            finally { _revoke.Invoke(null, null); }
            _publish.Invoke(_broker.GetValue(null, null), new object[] { typeof(EditWatch), _changed.Invoke(new[] { clan }) });
            Log.Line("edit: the banner of " + GameApi.Describe(clan) + " changed, sent to the server: " + GameApi.Code(GameApi.ShownBanner(clan)));
        }

        private static void Forget()
        {
            _clan = null;
            _own = null;
            _before = null;
            _ownBefore = null;
        }

        private static string Look(object clan)
        {
            if (clan == null) return null;
            string code = GameApi.Code(GameApi.ShownBanner(clan));
            return string.IsNullOrEmpty(code) ? null : code + "|" + GameApi.Colours(clan);
        }

        private static bool NamedLike(object screen, string name)
        {
            for (Type type = screen.GetType(); type != null; type = type.BaseType)
                if (type.Name == name) return true;
            return false;
        }

        private static void Resolve()
        {
            _resolved = true;
            Type mod = GameApi.Find("Common.ModInformation", "Common");
            Type broker = GameApi.Find("Common.Messaging.MessageBroker", "Common");
            Type allowed = GameApi.Find("Common.Util.AllowedThread", "Common");
            Type changed = GameApi.Find("GameInterface.Services.Banners.Messages.PlayerBannerChanged", "GameInterface");
            Type screens = GameApi.Find("TaleWorlds.ScreenSystem.ScreenManager", "TaleWorlds.ScreenSystem");
            Type hero = GameApi.Find("TaleWorlds.CampaignSystem.Hero", "TaleWorlds.CampaignSystem");
            if (mod != null && broker != null && allowed != null && changed != null && screens != null && hero != null)
            {
                _isServer = mod.GetProperty("IsServer", GameApi.Any);
                _broker = broker.GetProperty("Instance", GameApi.Any);
                _allow = allowed.GetMethod("AllowThisThread", GameApi.Any, null, Type.EmptyTypes, null);
                _revoke = allowed.GetMethod("RevokeThisThread", GameApi.Any, null, Type.EmptyTypes, null);
                _topScreen = screens.GetProperty("TopScreen", GameApi.Any);
                _mainHero = hero.GetProperty("MainHero", GameApi.Any);
                _playerClan = GameApi.ClanType.GetProperty("PlayerClan", GameApi.Any);
                _leader = GameApi.ClanType.GetProperty("Leader", GameApi.Any);
                _changed = changed.GetConstructor(new[] { GameApi.ClanType });
                foreach (MethodInfo method in broker.GetMethods(GameApi.Any))
                    if (method.Name == "Publish" && method.IsGenericMethodDefinition && method.GetParameters().Length == 2)
                        _publish = method.MakeGenericMethod(changed);
            }

            _usable = _isServer != null && _broker != null && _allow != null && _revoke != null && _topScreen != null && _mainHero != null
                && _playerClan != null && _leader != null && _changed != null && _publish != null;
            if (!_usable) Log.Line("edits are not sent: a part of Coop or the game was not found. Loading is still covered.");
        }
    }
}
