namespace Blocks.Gameplay.Core
{
    /// <summary>
    /// Stops Netcode for Entities from creating its own client and server worlds on play.
    /// Netcode for GameObjects 3.x pulls in that package on Unity 6.7 and later, but this
    /// template uses GameObjects networking only. Without this, the unused server world logs
    /// "Server Tick Batching" warnings every few frames.
    /// Compiled only for Netcode for Entities 7.0 and 7.1 (see the asmdef). From 7.2, Netcode for
    /// GameObjects ships its own UnifiedBootstrap that does the same, and a second bootstrap makes
    /// Entities log "Multiple custom ICustomBootstrap specified" on every Play.
    /// </summary>
    [UnityEngine.Scripting.Preserve]
    public class DisableEntitiesNetcodeBootstrap : Unity.Netcode.ClientServerBootstrap
    {
        public override bool Initialize(string defaultWorldName)
        {
            // Returning false lets Entities build its plain default world instead.
            return false;
        }
    }
}
