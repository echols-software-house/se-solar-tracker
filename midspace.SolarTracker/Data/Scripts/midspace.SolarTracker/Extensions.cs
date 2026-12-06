namespace midspace.SolarTracker
{
    using System;
    using System.Collections.Generic;

    using Sandbox.ModAPI;
    using VRage.Game.ModAPI;

    public static class Extensions
    {
        /// <summary>
        /// Find all grids mechanically attached to the specified grid (rotors, hinges, pistons, wheels),
        /// including the original grid.
        /// </summary>
        /// <remarks>
        /// The original implementation walked every rotor and piston block by hand.
        /// Current Space Engineers exposes the mechanical grid group directly, which also covers hinges.
        /// </remarks>
        public static List<IMyCubeGrid> GetAttachedGrids(this IMyCubeGrid cubeGrid)
        {
            var results = new List<IMyCubeGrid>();
            if (cubeGrid == null)
                return results;

            MyAPIGateway.GridGroups.GetGroup(cubeGrid, GridLinkTypeEnum.Mechanical, results);

            if (!results.Contains(cubeGrid))
                results.Insert(0, cubeGrid);

            return results;
        }

        /// <summary>
        /// Time elapsed since the start of the game.
        /// This is saved in checkpoint, instead of GameDateTime.
        /// </summary>
        /// <remarks>Copied from Sandbox.Game.World.MySession</remarks>
        public static TimeSpan ElapsedGameTime(this IMySession session)
        {
            return session.GameDateTime - new DateTime(2081, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        }
    }
}
