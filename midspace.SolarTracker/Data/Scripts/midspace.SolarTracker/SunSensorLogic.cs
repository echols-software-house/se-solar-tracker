namespace midspace.SolarTracker
{
    using System;
    using System.Collections.Generic;
    using System.Text.RegularExpressions;

    using Sandbox.Common.ObjectBuilders;
    using Sandbox.Definitions;
    using Sandbox.ModAPI;
    using VRage.Game.Components;
    using VRage.Game.ModAPI;
    using VRage.ModAPI;
    using VRage.ObjectBuilders;
    using VRageMath;

    /// <summary>
    /// Sun Sensor block logic.
    /// Name the sensor with "/AT [Rotor A]" or "/AT [Rotor A] [Rotor B]" (round brackets also work)
    /// and the named rotors or hinges will be driven so the sensor faces the sun.
    /// </summary>
    [MyEntityComponentDescriptor(typeof(MyObjectBuilder_SensorBlock), false, "SmallSunSensor", "LargeSunSensor")]
    public class SunSensorLogic : MyGameLogicComponent
    {
        enum RotateDirections { Unknown, RollPositive, RollNegative, PitchPositive, PitchNegative, YawPositive, YawNegative };

        /// <summary>Tracking runs every Nth 10-frame update (3 x 10 frames = every half second, as before).</summary>
        private const int UpdateInterval = 3;

        /// <summary>Rotor speed cap, in RPM.</summary>
        private const float MaxVelocityRpm = 4f;

        private static readonly Regex SquareBracketPattern = new Regex(@"(\s+|^)/AT\s*(?:\[(?<NAME>[^\]]*)\]){1,2}(\s+|$)", RegexOptions.IgnoreCase);
        private static readonly Regex RoundBracketPattern = new Regex(@"(\s+|^)/AT\s*(?:\((?<NAME>[^\)]*)\)){1,2}(\s+|$)", RegexOptions.IgnoreCase);

        #region fields

        private bool _isInitialized;
        private bool _autoTrackOn;
        private IMySensorBlock _sunSensorEntity;
        private readonly List<IMyCubeBlock> _attachedRotors = new List<IMyCubeBlock>();
        private readonly List<RotateDirections> _rotorDirections = new List<RotateDirections>();
        private int _updateCounter;

        #endregion

        public override void Init(MyObjectBuilder_EntityBase objectBuilder)
        {
            _sunSensorEntity = (IMySensorBlock)Entity;
            NeedsUpdate |= MyEntityUpdateEnum.BEFORE_NEXT_FRAME;
        }

        public override void UpdateOnceBeforeFrame()
        {
            // Only the authoritative instance drives rotors. Clients get rotor movement through normal block sync.
            if (SunSensorScript.Instance == null || !SunSensorScript.Instance.IsServerRegistered)
                return;

            if (_sunSensorEntity == null || _sunSensorEntity.CubeGrid == null || _sunSensorEntity.CubeGrid.Physics == null)
                return; // Projections and other ghost grids.

            _isInitialized = true;
            _sunSensorEntity.CustomNameChanged += SunSensor_CustomNameChanged;

            // Entity CustomName hasn't been populated in the Init, and this is the first opportunity to read it.
            SetupCustomTrackingProperties();
            ResetSunSensor(_sunSensorEntity);

            NeedsUpdate |= MyEntityUpdateEnum.EACH_10TH_FRAME;
        }

        public override void Close()
        {
            if (_isInitialized && _sunSensorEntity != null)
                _sunSensorEntity.CustomNameChanged -= SunSensor_CustomNameChanged;

            _attachedRotors.Clear();
            _rotorDirections.Clear();
        }

        private void SunSensor_CustomNameChanged(IMyTerminalBlock obj)
        {
            try
            {
                SetupCustomTrackingProperties();
            }
            catch (Exception ex)
            {
                LogError("SetupCustomTrackingProperties", ex);
            }
        }

        public override void UpdateAfterSimulation10()
        {
            if (!_isInitialized || !_autoTrackOn)
                return;

            if (++_updateCounter < UpdateInterval)
                return;
            _updateCounter = 0;

            var sensor = _sunSensorEntity;
            if (sensor == null || sensor.MarkedForClose || string.IsNullOrEmpty(sensor.CustomName) || !sensor.IsWorking || !sensor.IsFunctional)
                return;

            try
            {
                // This is cheap vector maths, so it runs on the game thread.
                // The original ran it through MyAPIGateway.Parallel, but GetSunDirection() can read the world
                // checkpoint, which is not safe off the game thread.
                var sunDirection = Support.GetSunDirection();
                var matrix = sensor.WorldMatrix;
                var ang = GetRotationAngle(matrix.Forward, matrix.Up, matrix.Right, sunDirection);

                // ang.X Azimuth  (Yaw).
                // ang.Y Elevation (Pitch).

                if (_attachedRotors.Count >= 2 && _rotorDirections.Count >= 1)
                    TryTurn(_attachedRotors[0], _attachedRotors[1], ang, _rotorDirections[0], sensor.OwnerId);

                if (_attachedRotors.Count >= 4 && _rotorDirections.Count >= 2)
                    TryTurn(_attachedRotors[2], _attachedRotors[3], ang, _rotorDirections[1], sensor.OwnerId);
            }
            catch (Exception ex)
            {
                LogError("UpdateAfterSimulation10", ex);
            }
        }

        private void TryTurn(IMyCubeBlock part1, IMyCubeBlock part2, Vector2 heading, RotateDirections rotateDirection, long ownerId)
        {
            var motorBase = GetStator(part1, part2);
            if (motorBase == null || motorBase.Closed || motorBase.MarkedForClose)
                return;

            if (!motorBase.HasPlayerAccess(ownerId))
                return;

            TurnRotor(motorBase, heading, rotateDirection);
        }

        private static IMyMotorStator GetStator(IMyCubeBlock part1, IMyCubeBlock part2)
        {
            // Either part may be the stator (base) or the rotor/hinge head (top).
            var stator = part1 as IMyMotorStator;
            if (stator == null)
                stator = part2 as IMyMotorStator;
            return stator;
        }

        private void TurnRotor(IMyMotorStator motorBase, Vector2 heading, RotateDirections rotateDirection)
        {
            float turnAngle = 0;
            if (rotateDirection == RotateDirections.YawPositive) turnAngle = heading.X;
            if (rotateDirection == RotateDirections.YawNegative) turnAngle = -1 * heading.X;
            if (rotateDirection == RotateDirections.PitchPositive) turnAngle = -1 * heading.Y;
            if (rotateDirection == RotateDirections.PitchNegative) turnAngle = heading.Y;
            float velocity = GetTurnVelocity(turnAngle, MaxVelocityRpm); // cap off the speed.

            if (velocity == 0) // Has to be 0.
            {
                motorBase.TargetVelocityRPM = 0f;

                // Don't switch off Advanced rotors, because they need to be powered for the conveying of stuff.
                if (motorBase.BlockDefinition.TypeId != typeof(MyObjectBuilder_MotorAdvancedStator) && motorBase.Enabled)
                    motorBase.Enabled = false;
            }
            else
            {
                motorBase.TargetVelocityRPM = velocity;
                if (!motorBase.Enabled)
                    motorBase.Enabled = true;
            }
        }

        private static float GetTurnVelocity(float angle, float limit)
        {
            return (angle > +0.1f || angle < -0.1f) ? Math.Max(Math.Min(angle / 5f, limit), -limit) : 0f;
        }

        private static void ResetSunSensor(IMySensorBlock sensorBlock)
        {
            if (sensorBlock == null || !sensorBlock.IsWorking)
                return;

            // The sun sensor is a sensor block that is never meant to trigger, so shrink its field and turn off detection.
            sensorBlock.LeftExtend = 6f;
            sensorBlock.RightExtend = 6f;
            sensorBlock.TopExtend = 6f;
            sensorBlock.BottomExtend = 6f;
            sensorBlock.FrontExtend = 1f;
            sensorBlock.BackExtend = 1f;

            if (sensorBlock.DetectPlayers)
                sensorBlock.DetectPlayers = false;
            if (sensorBlock.DetectFloatingObjects)
                sensorBlock.DetectFloatingObjects = false;
            if (sensorBlock.DetectSmallShips)
                sensorBlock.DetectSmallShips = false;
            if (sensorBlock.DetectLargeShips)
                sensorBlock.DetectLargeShips = false;
            if (sensorBlock.DetectStations)
                sensorBlock.DetectStations = false;
            if (sensorBlock.DetectAsteroids)
                sensorBlock.DetectAsteroids = false;
            if (sensorBlock.DetectOwner)
                sensorBlock.DetectOwner = false;
            if (sensorBlock.DetectFriendly)
                sensorBlock.DetectFriendly = false;
            if (sensorBlock.DetectNeutral)
                sensorBlock.DetectNeutral = false;
            if (sensorBlock.DetectEnemy)
                sensorBlock.DetectEnemy = false;
        }

        private static void ResetRotor(IMyMotorStator motorBase)
        {
            if (motorBase == null)
                return;

            // Don't switch off Advanced rotors, because they need to be powered for the conveying of stuff.
            if (motorBase.BlockDefinition.TypeId != typeof(MyObjectBuilder_MotorAdvancedStator))
                motorBase.Enabled = false;

            var motorStatorDefinition = MyDefinitionManager.Static.GetCubeBlockDefinition(motorBase.BlockDefinition) as MyMotorStatorDefinition;
            if (motorStatorDefinition != null)
            {
                motorBase.Torque = motorStatorDefinition.MaxForceMagnitude;
                motorBase.BrakingTorque = motorStatorDefinition.MaxForceMagnitude;
            }

            motorBase.TargetVelocityRPM = 0f;
        }

        private void SetupCustomTrackingProperties()
        {
            var sunSensorEntity = _sunSensorEntity;
            _autoTrackOn = false;
            _attachedRotors.Clear();
            _rotorDirections.Clear();

            if (sunSensorEntity == null || string.IsNullOrEmpty(sunSensorEntity.CustomName))
                return;

            var match = SquareBracketPattern.Match(sunSensorEntity.CustomName);
            if (!match.Success)
            {
                match = RoundBracketPattern.Match(sunSensorEntity.CustomName);
                if (!match.Success)
                    return;
            }

            var rotor1Name = match.Groups["NAME"].Captures[0].Value;
            var rotor2Name = match.Groups["NAME"].Captures.Count > 1 ? match.Groups["NAME"].Captures[1].Value : string.Empty;

            IMyMotorStator motorBase1 = null;
            IMyMotorStator motorBase2 = null;
            int baseRotation1 = 1;
            int baseRotation2 = 1;

            var sensorGrid = sunSensorEntity.CubeGrid;
            var blocks = new List<IMySlimBlock>();

            foreach (var grid in sensorGrid.GetAttachedGrids())
            {
                if (motorBase1 == null)
                    motorBase1 = FindStatorByName(grid, rotor1Name, blocks);

                if (motorBase2 == null && !string.IsNullOrEmpty(rotor2Name))
                    motorBase2 = FindStatorByName(grid, rotor2Name, blocks);
            }

            if (motorBase1 == motorBase2)
                motorBase2 = null;

            IMyCubeBlock motorRotor1 = motorBase1 != null ? motorBase1.Top : null;
            IMyCubeBlock motorRotor2 = motorBase2 != null ? motorBase2.Top : null;

            // Work out which of the named rotors sits on the sensor's own grid, then walk to the next one.
            if (FindRotorLinks(sensorGrid, motorBase1, motorRotor1, ref baseRotation1))
                FindRotorLinks(_attachedRotors[_attachedRotors.Count - 1].CubeGrid, motorBase2, motorRotor2, ref baseRotation2);

            if (_attachedRotors.Count == 0)
            {
                if (FindRotorLinks(sensorGrid, motorBase2, motorRotor2, ref baseRotation2))
                    FindRotorLinks(_attachedRotors[_attachedRotors.Count - 1].CubeGrid, motorBase1, motorRotor1, ref baseRotation1);
            }

            if (_attachedRotors.Count >= 2)
            {
                // Both blocks are on the same grid here, so local matrices can be compared directly.
                var cross = GetRotationAngle(sunSensorEntity.LocalMatrix.Forward, sunSensorEntity.LocalMatrix.Up, sunSensorEntity.LocalMatrix.Right, _attachedRotors[0].LocalMatrix.Up);
                cross.Normalize();
                RotateDirections rotate = RotateDirections.Unknown;

                if (IsUnit(cross.Y, +1 * baseRotation1)) rotate = RotateDirections.YawPositive;
                if (IsUnit(cross.Y, -1 * baseRotation1)) rotate = RotateDirections.YawNegative;
                if (IsUnit(cross.X, +1 * baseRotation1)) rotate = RotateDirections.PitchPositive;
                if (IsUnit(cross.X, -1 * baseRotation1)) rotate = RotateDirections.PitchNegative;

                _rotorDirections.Add(rotate);
            }

            if (_attachedRotors.Count >= 4)
            {
                var cross = GetRotationAngle(sunSensorEntity.WorldMatrix.Forward, sunSensorEntity.WorldMatrix.Up, sunSensorEntity.WorldMatrix.Right, _attachedRotors[2].WorldMatrix.Up);
                cross.Normalize();
                RotateDirections rotate = RotateDirections.Unknown;

                if (IsUnit(cross.Y, -1)) rotate = RotateDirections.YawPositive;
                if (IsUnit(cross.Y, +1)) rotate = RotateDirections.YawNegative;
                if (IsUnit(cross.X, -1)) rotate = RotateDirections.PitchNegative;
                if (IsUnit(cross.X, +1)) rotate = RotateDirections.PitchPositive;

                _rotorDirections.Add(rotate);
            }

            ResetRotor(motorBase1);
            ResetRotor(motorBase2);

            _autoTrackOn = _attachedRotors.Count >= 2;
        }

        private static IMyMotorStator FindStatorByName(IMyCubeGrid grid, string name, List<IMySlimBlock> buffer)
        {
            buffer.Clear();
            grid.GetBlocks(buffer, b =>
            {
                var stator = b.FatBlock as IMyMotorStator;
                return stator != null && stator.CustomName != null && stator.CustomName.Equals(name, StringComparison.InvariantCultureIgnoreCase);
            });
            return buffer.Count > 0 ? (IMyMotorStator)buffer[0].FatBlock : null;
        }

        /// <summary>
        /// Float comparison for axis-aligned vectors: block orientations are multiples of 90 degrees,
        /// but the maths can leave values like 0.9999999 instead of exactly 1.
        /// </summary>
        private static bool IsUnit(float value, int expected)
        {
            return Math.Abs(value - expected) < 0.001f;
        }

        private bool FindRotorLinks(IMyCubeGrid cubeGrid, IMyMotorStator motorBase, IMyCubeBlock motorRotor, ref int baseRotation)
        {
            // A rotor with no head attached can't move anything.
            if (cubeGrid == null || motorBase == null || motorRotor == null)
                return false;

            if (motorBase.CubeGrid.EntityId == cubeGrid.EntityId)
            {
                _attachedRotors.Add(motorBase);
                _attachedRotors.Add(motorRotor);
                baseRotation = -1;
                return true;
            }

            if (motorRotor.CubeGrid.EntityId == cubeGrid.EntityId)
            {
                _attachedRotors.Add(motorRotor);
                _attachedRotors.Add(motorBase);
                baseRotation = +1;
                return true;
            }

            return false;
        }

        private static Vector2 GetRotationAngle(Vector3D sensorFoward, Vector3D sensorUp, Vector3D sensorRight, Vector3D targetVector)
        {
            targetVector = Vector3D.Normalize(targetVector);
            // http://stackoverflow.com/questions/10967130/how-to-calculate-azimut-elevation-relative-to-a-camera-direction-of-view-in-3d
            // rotate so the camera is pointing straight down the z axis
            // (this is essentially a matrix multiplication)
            var obj = new Vector3D(Vector3D.Dot(targetVector, sensorRight), Vector3D.Dot(targetVector, sensorUp), Vector3D.Dot(targetVector, sensorFoward));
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

        private static void LogError(string where, Exception ex)
        {
            VRage.Utils.MyLog.Default.WriteLineAndConsole(string.Format("##Mod## midspace.SolarTracker {0}: {1}", where, ex));
        }
    }
}
