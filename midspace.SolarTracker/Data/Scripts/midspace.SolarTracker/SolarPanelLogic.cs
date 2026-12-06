namespace midspace.SolarTracker
{
    using System;
    using System.Text.RegularExpressions;

    using Sandbox.Common.ObjectBuilders;
    using Sandbox.ModAPI;
    using VRage.Game.Components;
    using VRage.ModAPI;
    using VRage.ObjectBuilders;
    using VRageMath;

    /// <summary>
    /// Solar panel helper: put "Az:0 El:0" in a solar panel's name and, while "Show on HUD" is ticked,
    /// the numbers are updated with the sun's azimuth and elevation relative to the panel.
    /// </summary>
    /// <remarks>
    /// The original also had an unfinished "/AR" (auto rotate) option. It never moved anything and its block
    /// casts would throw on current versions, so it was removed. Use the Sun Sensor block for tracking.
    /// </remarks>
    [MyEntityComponentDescriptor(typeof(MyObjectBuilder_SolarPanel), false)]
    public class SolarPanelLogic : MyGameLogicComponent
    {
        private static readonly Regex AzimuthPattern = new Regex(@"(?<A>(.*\s{1,}|^)Az:)(?<B>[+-]?((\d+(\.\d*)?)|(\.\d+)))(?<C>(\s{1,}.*|$))", RegexOptions.IgnoreCase);
        private static readonly Regex ElevationPattern = new Regex(@"(?<A>(.*\s{1,}|^)El:)(?<B>[+-]?((\d+(\.\d*)?)|(\.\d+)))(?<C>(\s{1,}.*|$))", RegexOptions.IgnoreCase);

        private IMyTerminalBlock _solarPanel;

        public override void Init(MyObjectBuilder_EntityBase objectBuilder)
        {
            _solarPanel = (IMyTerminalBlock)Entity;
            NeedsUpdate |= MyEntityUpdateEnum.BEFORE_NEXT_FRAME;
        }

        public override void UpdateOnceBeforeFrame()
        {
            // Renaming is done by the server only, so clients and server don't fight over the name.
            if (!MyAPIGateway.Multiplayer.IsServer)
                return;

            if (_solarPanel == null || _solarPanel.CubeGrid == null || _solarPanel.CubeGrid.Physics == null)
                return; // Projections and other ghost grids.

            NeedsUpdate |= MyEntityUpdateEnum.EACH_100TH_FRAME;
        }

        public override void UpdateBeforeSimulation100()
        {
            var terminalEntity = _solarPanel;

            if (terminalEntity == null || string.IsNullOrEmpty(terminalEntity.CustomName) || !terminalEntity.ShowOnHUD)
                return;

            var name = terminalEntity.CustomName;
            if (name.IndexOf("Az:", StringComparison.InvariantCultureIgnoreCase) < 0
                && name.IndexOf("El:", StringComparison.InvariantCultureIgnoreCase) < 0)
                return;

            try
            {
                var ang = GetRotationAngle(Entity.WorldMatrix, Support.GetSunDirection());

                var match = AzimuthPattern.Match(name);
                if (match.Success)
                    name = string.Format("{0}{1:0.00}{2}", match.Groups["A"].Value, ang.Y, match.Groups["C"].Value);

                match = ElevationPattern.Match(name);
                if (match.Success)
                    name = string.Format("{0}{1:0.00}{2}", match.Groups["A"].Value, ang.X, match.Groups["C"].Value);

                // Only write when something changed, so the name isn't re-synced every update.
                if (name != terminalEntity.CustomName)
                    terminalEntity.CustomName = name;
            }
            catch (Exception ex)
            {
                VRage.Utils.MyLog.Default.WriteLineAndConsole(string.Format("##Mod## midspace.SolarTracker SolarPanelLogic: {0}", ex));
            }
        }

        private static Vector2 GetRotationAngle(MatrixD itemMatrix, Vector3D targetVector)
        {
            targetVector = Vector3D.Normalize(targetVector);
            // http://stackoverflow.com/questions/10967130/how-to-calculate-azimut-elevation-relative-to-a-camera-direction-of-view-in-3d
            // rotate so the camera is pointing straight down the z axis
            // (this is essentially a matrix multiplication)
            var obj = new Vector3D(Vector3D.Dot(targetVector, itemMatrix.Right), Vector3D.Dot(targetVector, itemMatrix.Up), Vector3D.Dot(targetVector, itemMatrix.Forward));
            var azimuth = Math.Atan2(obj.X, obj.Z);

            var proj = new Vector3D(obj.X, 0, obj.Z);
            var nrml = Vector3D.Dot(obj, proj);

            var elevation = Math.Acos(nrml);
            if (obj.Y < 0)
                elevation = -elevation;

            if (double.IsNaN(azimuth)) azimuth = 0;
            if (double.IsNaN(elevation)) elevation = 0;

            // Roll is not provided, as target is merely a direction.
            return new Vector2((float)(azimuth * 180 / Math.PI), (float)(elevation * 180 / Math.PI));
        }
    }
}
