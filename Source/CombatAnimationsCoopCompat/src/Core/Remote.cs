using System;
using GameInterface;
using Missions;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace CombatAnimationsCoopCompat
{
    /// <summary>In Coop every soldier and hero is run by one PC. On all others it is a copy that only repeats what that PC sends.</summary>
    internal static class Remote
    {
        /// <summary>Whether another player's PC runs this agent. Always false in single player.</summary>
        internal static bool Is(Agent agent)
        {
            try
            {
                // Coop gives copies no controller. Asking that first is cheap, and this is called for every soldier in every frame.
                if (agent == null || agent.Controller != AgentControllerType.None) return false;
                INetworkAgentRegistry registry;
                CoopAgentInfo info;
                return ContainerProvider.TryResolve<INetworkAgentRegistry>(out registry) && registry.TryGetAgentInfo(agent, out info) && !registry.IsLocallyControlled(agent);
            }
            catch (Exception e)
            {
                Log.Once("remote", "ERROR: who runs a soldier could not be found out: " + e.GetBaseException().Message);
                return false;
            }
        }

        internal static bool Any(Agent one, Agent two) { return Is(one) || Is(two); }

        /// <summary>Whether this mission is shared through Coop.</summary>
        internal static bool Session
        {
            get
            {
                try { INetworkAgentRegistry registry; return ContainerProvider.TryResolve<INetworkAgentRegistry>(out registry); }
                catch (Exception) { return false; }
            }
        }
    }
}
