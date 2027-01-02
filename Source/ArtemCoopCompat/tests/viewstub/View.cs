// Test only. The game's own view DLL isn't available here; Artem's mod reads these few things from it.
using TaleWorlds.MountAndBlade;
namespace TaleWorlds.MountAndBlade.View.MissionViews
{
    public abstract class MissionView : MissionBehavior { public override MissionBehaviorType BehaviorType { get { return MissionBehaviorType.Other; } } }
    public class MissionMainAgentController : MissionView { public Agent LockedAgent { get; set; } }
}
