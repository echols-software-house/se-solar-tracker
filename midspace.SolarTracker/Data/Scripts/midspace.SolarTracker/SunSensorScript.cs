namespace midspace.SolarTracker
{
    using Sandbox.ModAPI;
    using VRage.Game.Components;

    /// <summary>
    /// Session component for the Solar Tracker.
    /// Tracks whether this instance is authoritative (single player, host, or dedicated server)
    /// and clears static state when the world unloads.
    /// </summary>
    /// <remarks>
    /// The original version waited for a player to exist and ran an empty System.Timers.Timer with a text logger.
    /// Neither did any work, so they were removed. Only the server moves rotors; clients see the result through sync.
    /// </remarks>
    [MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
    public class SunSensorScript : MySessionComponentBase
    {
        public static SunSensorScript Instance;

        /// <summary>True in single player, on a listen-server host and on a dedicated server.</summary>
        public bool IsServerRegistered { get; private set; }

        public override void LoadData()
        {
            Instance = this;
            Support.Reset();
        }

        public override void BeforeStart()
        {
            IsServerRegistered = MyAPIGateway.Multiplayer.IsServer;
        }

        protected override void UnloadData()
        {
            IsServerRegistered = false;
            Support.Reset();
            Instance = null;
        }
    }
}
