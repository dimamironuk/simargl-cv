using System.Collections.Generic;
using UnityEngine;

namespace Simargl.Flight
{
    public enum FlightPattern
    {
        Straight,
        Weaving,
        Dive,
        TreelineSkim,
        OrbitLoiter,
        HoverDart
    }

    public class DroneFlightController : MonoBehaviour
    {
        private const float Gravity = 9.81f;

        public Transform drone;
        public Transform propeller;
        public FlightProfile flightProfile;
        public FlightArchetype defaultArchetype = FlightArchetype.ReconUav;
        public float propellerRpm = 3000f;
        public Vector2 speedRange = new Vector2(25f, 45f);
        public float maxBank = 35f;

        public Vector3 Velocity { get; private set; }
        public bool Finished { get; private set; }

        private List<Vector3> pts;
        private float cachedLength;
        private float tParam;
        private float speed;
        private Vector3 lastPos;
        private Vector3 previousVelocity;
        private Vector3 activeWind;
        private FlightProfileData activeProfile;
        private float smoothedBank;
        private float smoothedPitch;

        public void Begin(FlightPattern pattern, Terrain terrain, System.Random rng, Vector3 center, float radius)
        {
            Begin(pattern, terrain, rng, center, radius, flightProfile, FlightProfileData.CurrentGlobalWind());
        }

        public void Begin(FlightPattern pattern, Terrain terrain, System.Random rng, Vector3 center, float radius, FlightProfile profileOverride, Vector3 wind)
        {
            activeProfile = FlightProfileData.Resolve(profileOverride ? profileOverride : flightProfile, defaultArchetype);
            if (!profileOverride && !flightProfile)
            {
                activeProfile.SpeedRangeMs = speedRange;
                activeProfile.MaxBankDegrees = maxBank;
                activeProfile.PropellerRpm = propellerRpm;
            }
            activeWind = wind;
            float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            Vector3 start = center - dir * radius;
            float agl = Mathf.Lerp(activeProfile.AltitudeRangeMeters.x, activeProfile.AltitudeRangeMeters.y, (float)rng.NextDouble());
            pts = new List<Vector3>();
            int n = 16;
            for (int i = 0; i < n; i++)
            {
                float f = i / (float)(n - 1);
                Vector3 p = start + dir * (2f * radius * f);
                float lateral = 0f;
                if (pattern == FlightPattern.Weaving)
                    lateral = Mathf.Sin(f * Mathf.PI * 3f) * activeProfile.WeaveAmplitudeMeters;
                else if (pattern == FlightPattern.OrbitLoiter)
                {
                    float orbitAngle = f * Mathf.PI * 2f;
                    p = center + (dir * Mathf.Cos(orbitAngle) + side * Mathf.Sin(orbitAngle)) * Mathf.Min(radius * 0.65f, activeProfile.OrbitRadiusMeters);
                }
                else if (pattern == FlightPattern.HoverDart)
                    lateral = Mathf.Sin(f * Mathf.PI * 5f) * activeProfile.WeaveAmplitudeMeters * 0.7f;

                float h = agl;
                if (pattern == FlightPattern.Dive)
                    h = Mathf.Lerp(agl + 65f, activeProfile.MinAglMeters, f * f);
                else if (pattern == FlightPattern.TreelineSkim)
                    h = activeProfile.MinAglMeters + 6f + Mathf.Sin(f * Mathf.PI * 3f) * 4f;
                p += side * lateral;
                float ground = SequenceRunner.GroundHeight(terrain, p);
                p.y = ground + Mathf.Max(activeProfile.MinAglMeters, h);
                pts.Add(p);
            }
            cachedLength = ComputeLength();
            speed = Mathf.Lerp(activeProfile.SpeedRangeMs.x, activeProfile.SpeedRangeMs.y, (float)rng.NextDouble());
            tParam = 0f;
            Finished = false;
            smoothedBank = 0f;
            smoothedPitch = 0f;
            previousVelocity = dir * speed;
            Velocity = previousVelocity;
            if (drone) drone.position = pts[0];
            lastPos = pts[0];
        }

        public sealed class SampleMotion
        {
            internal Terrain Ground;
            internal Vector3 Center;
            internal Vector3 Direction;
            internal Vector3 Side;
            internal Vector3 Wind;
            internal FlightPattern Pattern;
            internal FlightProfileData Profile;
            internal float Speed;
            internal float Altitude;
            internal float Phase;
            internal float DiveAngle;
            internal float OrbitSign;
            internal float TurbulenceSeed;
            internal float BaseGroundY;
            internal float LastTime = -1f;
            internal float SmoothedBank;
            internal float SmoothedPitch;

            public Vector3 CurrentVelocity { get; private set; }

            private float SmoothedTerrainY(Vector3 p, Vector3 forwardFlat)
            {
                if (!Ground) return BaseGroundY;
                float look = Profile.TerrainLookaheadSeconds * Speed;
                float h0 = SequenceRunner.GroundHeight(Ground, p);
                if (look <= 0.1f) return Mathf.Lerp(BaseGroundY, h0, Profile.TerrainFollowWeight);
                float h1 = SequenceRunner.GroundHeight(Ground, p + forwardFlat * (look * 0.5f));
                float h2 = SequenceRunner.GroundHeight(Ground, p + forwardFlat * look);
                float anticipated = Mathf.Max(h0, h0 * 0.35f + h1 * 0.4f + h2 * 0.25f);
                return Mathf.Lerp(BaseGroundY, anticipated, Profile.TerrainFollowWeight);
            }

            private Vector3 TurbulenceOffset(float time)
            {
                if (Profile.TurbulencePositionMeters <= 0.0001f) return Vector3.zero;
                float windBoost = 1f + Mathf.Clamp(Wind.magnitude / 18f, 0f, 1.5f) * Profile.WindSensitivity;
                float amp = Profile.TurbulencePositionMeters * windBoost;
                float w = time * Profile.TurbulenceFrequencyHz * Mathf.PI * 2f;
                float x = Mathf.Sin(w * 0.73f + TurbulenceSeed) * 0.6f + Mathf.Sin(w * 1.61f + TurbulenceSeed * 1.7f) * 0.4f;
                float y = Mathf.Sin(w * 0.91f + TurbulenceSeed * 2.3f) * 0.7f + Mathf.Cos(w * 1.93f + TurbulenceSeed) * 0.3f;
                float z = Mathf.Cos(w * 0.67f + TurbulenceSeed * 3.1f) * 0.6f + Mathf.Sin(w * 1.47f + TurbulenceSeed * 0.9f) * 0.4f;
                return new Vector3(x, y * 0.55f, z) * amp;
            }

            public Vector3 EvaluatePosition(float time)
            {
                float omegaWeave = Profile.WeaveFrequencyHz * Mathf.PI * 2f;
                Vector3 point;
                float altitude = Altitude;

                switch (Pattern)
                {
                    case FlightPattern.OrbitLoiter:
                    {
                        float radius = Mathf.Max(12f, Profile.OrbitRadiusMeters);
                        float maxAngSpeed = Profile.MaxTurnRateDegPerSec * Mathf.Deg2Rad;
                        float angSpeed = Mathf.Min(Speed / radius, maxAngSpeed) * OrbitSign;
                        float theta = Phase + angSpeed * time;
                        Vector3 orbitCenter = Center + Side * (radius * OrbitSign);
                        point = orbitCenter - Side * (radius * OrbitSign * Mathf.Cos(theta - Phase)) + Direction * (radius * Mathf.Sin(theta - Phase));
                        altitude += Mathf.Sin(time * 0.35f + Phase) * (Profile.Archetype == FlightArchetype.MultirotorUav ? 3f : 6f);
                        break;
                    }
                    case FlightPattern.HoverDart:
                    {
                        float pulse = time * 0.75f + Phase;
                        float surge = Speed * (time * 0.55f + 0.35f * Mathf.Sin(pulse));
                        float sway = Profile.WeaveAmplitudeMeters * Mathf.Sin(pulse * 1.35f);
                        point = Center + Direction * surge + Side * sway;
                        altitude += Mathf.Sin(pulse * 1.9f) * 4.5f;
                        break;
                    }
                    default:
                    {
                        point = Center + Direction * (Speed * time);
                        if (Pattern == FlightPattern.Weaving)
                        {
                            float maxLateralForTurn = (Profile.MaxTurnRateDegPerSec * Mathf.Deg2Rad * Speed) / Mathf.Max(0.05f, omegaWeave * omegaWeave);
                            float amp = Mathf.Min(Profile.WeaveAmplitudeMeters, maxLateralForTurn);
                            point += Side * ((Mathf.Sin(Phase + time * omegaWeave) - Mathf.Sin(Phase)) * amp);
                        }
                        if (Pattern == FlightPattern.Dive)
                        {
                            float drop = Mathf.Tan(DiveAngle * Mathf.Deg2Rad) * Speed * time;
                            altitude = Mathf.Max(Profile.MinAglMeters, Altitude - drop);
                        }
                        if (Pattern == FlightPattern.TreelineSkim)
                        {
                            float skimBase = Mathf.Max(Profile.MinAglMeters, Mathf.Min(Altitude, Profile.MinAglMeters + 18f));
                            altitude = skimBase + (Mathf.Sin(Phase + time * omegaWeave * 0.8f) - Mathf.Sin(Phase)) * 4.5f;
                        }
                        break;
                    }
                }

                altitude = Mathf.Clamp(altitude, Profile.MinAglMeters, Mathf.Max(Profile.MinAglMeters + 5f, Profile.AltitudeRangeMeters.y));
                Vector3 flatDir = new Vector3(Direction.x, 0f, Direction.z);
                if (flatDir.sqrMagnitude < 0.001f) flatDir = Vector3.forward;
                float groundY = SmoothedTerrainY(point, flatDir.normalized);
                point.y = groundY + altitude;
                point += TurbulenceOffset(time);
                float absoluteFloor = SequenceRunner.GroundHeight(Ground, point) + Profile.MinAglMeters * 0.6f;
                if (point.y < absoluteFloor) point.y = absoluteFloor;
                return point;
            }

            public void EvaluatePose(float time, out Vector3 position, out Quaternion rotation, out Vector3 velocity)
            {
                const float eps = 0.04f;
                Vector3 pPrev = EvaluatePosition(time - eps);
                Vector3 pCurr = EvaluatePosition(time);
                Vector3 pNext = EvaluatePosition(time + eps);

                position = pCurr;
                velocity = (pNext - pPrev) / (2f * eps);
                CurrentVelocity = velocity;
                Vector3 acceleration = (pNext - 2f * pCurr + pPrev) / (eps * eps);

                float dt = LastTime >= 0f && time > LastTime ? time - LastTime : 0f;
                LastTime = time;

                rotation = ComputeAerodynamicRotation(velocity, acceleration, Wind, Profile, time, TurbulenceSeed, dt, ref SmoothedBank, ref SmoothedPitch);
            }

            public void Apply(Transform model, float time)
            {
                EvaluatePose(time, out Vector3 position, out Quaternion rotation, out _);
                model.SetPositionAndRotation(position, rotation);
            }
        }

        public static Quaternion ComputeAerodynamicRotation(
            Vector3 groundVelocity,
            Vector3 acceleration,
            Vector3 wind,
            FlightProfileData profile,
            float time,
            float turbulenceSeed,
            float dt,
            ref float smoothedBank,
            ref float smoothedPitch)
        {
            Vector3 airVelocity = groundVelocity - wind * profile.WindSensitivity;
            if (airVelocity.sqrMagnitude < 0.01f)
                airVelocity = groundVelocity.sqrMagnitude > 0.01f ? groundVelocity : Vector3.forward;

            float turbAmp = profile.TurbulenceRotationDegrees * (1f + Mathf.Clamp(wind.magnitude / 20f, 0f, 1.2f) * profile.WindSensitivity);
            float w = time * profile.TurbulenceFrequencyHz * Mathf.PI * 2f;
            float turbRoll = Mathf.Sin(w * 1.13f + turbulenceSeed) * turbAmp;
            float turbPitch = Mathf.Cos(w * 0.87f + turbulenceSeed * 1.9f) * turbAmp * 0.55f;

            if (profile.Archetype == FlightArchetype.MultirotorUav)
            {
                Vector3 drag = -profile.MultirotorDrag * airVelocity.magnitude * airVelocity;
                Vector3 thrustDir = acceleration + Vector3.up * Gravity - drag;
                if (thrustDir.sqrMagnitude < 0.001f) thrustDir = Vector3.up;
                thrustDir.Normalize();
                float maxTiltCos = Mathf.Cos(profile.MaxBankDegrees * Mathf.Deg2Rad);
                if (Vector3.Dot(thrustDir, Vector3.up) < maxTiltCos)
                {
                    Vector3 tiltAxis = Vector3.Cross(Vector3.up, thrustDir).normalized;
                    thrustDir = Quaternion.AngleAxis(profile.MaxBankDegrees, tiltAxis) * Vector3.up;
                }
                Vector3 flatForward = new Vector3(airVelocity.x, 0f, airVelocity.z);
                if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
                flatForward.Normalize();
                Vector3 right = Vector3.Cross(thrustDir, flatForward).normalized;
                Vector3 forward = Vector3.Cross(right, thrustDir).normalized;
                Quaternion baseRot = Quaternion.LookRotation(forward, thrustDir);
                return baseRot * Quaternion.Euler(-turbPitch, 0f, -turbRoll);
            }

            Vector3 horizontalAir = new Vector3(airVelocity.x, 0f, airVelocity.z);
            if (horizontalAir.sqrMagnitude < 0.0001f) horizontalAir = Vector3.forward;
            horizontalAir.Normalize();

            Vector3 rightAxis = Vector3.Cross(Vector3.up, horizontalAir).normalized;
            float lateralAccel = Vector3.Dot(acceleration, rightAxis);
            float rawBankDeg = Mathf.Clamp(Mathf.Atan(lateralAccel / Gravity) * Mathf.Rad2Deg, -profile.MaxBankDegrees, profile.MaxBankDegrees);

            float speedMag = airVelocity.magnitude;
            float climbDeg = Mathf.Asin(Mathf.Clamp(airVelocity.y / Mathf.Max(0.01f, speedMag), -0.99f, 0.99f)) * Mathf.Rad2Deg;
            float cruiseRef = Mathf.Max(1f, (profile.SpeedRangeMs.x + profile.SpeedRangeMs.y) * 0.5f);
            float speedRatio = Mathf.Clamp(cruiseRef / Mathf.Max(1f, speedMag), 0.5f, 1.8f);
            float rawPitchDeg = Mathf.Clamp(climbDeg + profile.TrimPitchDegrees * speedRatio * speedRatio, -profile.MaxDivePitchDegrees, profile.MaxClimbPitchDegrees);

            if (dt > 0.0001f)
            {
                smoothedBank = Mathf.Lerp(smoothedBank, rawBankDeg, 1f - Mathf.Exp(-profile.BankSmoothing * dt));
                smoothedPitch = Mathf.Lerp(smoothedPitch, rawPitchDeg, 1f - Mathf.Exp(-profile.PitchSmoothing * dt));
            }
            else
            {
                smoothedBank = rawBankDeg;
                smoothedPitch = rawPitchDeg;
            }

            float yawDeg = Mathf.Atan2(airVelocity.x, airVelocity.z) * Mathf.Rad2Deg;
            Quaternion yawRot = Quaternion.Euler(0f, yawDeg, 0f);
            Quaternion pitchRot = Quaternion.Euler(-(smoothedPitch + turbPitch), 0f, 0f);
            Quaternion rollRot = Quaternion.Euler(0f, 0f, -(smoothedBank + turbRoll));
            return yawRot * pitchRot * rollRot;
        }

        public static SampleMotion CreateSampleMotion(int classId, System.Random rng, FlightPattern pattern, Terrain ground, Vector3 center)
        {
            FlightArchetype fallback = classId == 1 ? FlightArchetype.CruiseMissile : FlightArchetype.LoiteringMunition;
            return CreateSampleMotion(null, fallback, rng, pattern, ground, center, FlightProfileData.CurrentGlobalWind());
        }

        public static SampleMotion CreateSampleMotion(
            FlightProfile profileAsset,
            FlightArchetype fallbackArchetype,
            System.Random rng,
            FlightPattern pattern,
            Terrain ground,
            Vector3 center,
            Vector3 wind)
        {
            FlightProfileData profile = FlightProfileData.Resolve(profileAsset, fallbackArchetype);
            float heading = RandomRange(rng, 0f, 360f);
            float speed = RandomRange(rng, profile.SpeedRangeMs.x, profile.SpeedRangeMs.y);
            Vector3 direction = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, direction).normalized;
            float leadTime = profile.Archetype == FlightArchetype.CruiseMissile ? 2.5f : 3f;
            Vector3 startCenter = pattern == FlightPattern.OrbitLoiter ? center : center - direction * (speed * leadTime);
            return new SampleMotion
            {
                Ground = ground,
                Center = startCenter,
                Direction = direction,
                Side = side,
                Wind = wind,
                Pattern = pattern,
                Profile = profile,
                Speed = speed,
                Altitude = RandomRange(rng, profile.AltitudeRangeMeters.x, profile.AltitudeRangeMeters.y),
                Phase = RandomRange(rng, 0f, Mathf.PI * 2f),
                DiveAngle = RandomRange(rng, profile.DiveAngleRangeDegrees.x, profile.DiveAngleRangeDegrees.y),
                OrbitSign = rng.Next(2) == 0 ? 1f : -1f,
                TurbulenceSeed = RandomRange(rng, 0f, 100f),
                BaseGroundY = SequenceRunner.GroundHeight(ground, center)
            };
        }

        private static float RandomRange(System.Random rng, float min, float max) => Mathf.Lerp(min, max, (float)rng.NextDouble());

        private void Update()
        {
            if (pts == null || Finished || !drone) return;
            float dt = Time.deltaTime;
            if (dt <= 0.0001f) return;
            tParam += speed * dt / cachedLength;
            if (tParam >= 1f)
            {
                Finished = true;
                return;
            }

            Vector3 pos = Eval(tParam);
            previousVelocity = Velocity;
            Velocity = (pos - lastPos) / dt;
            lastPos = pos;
            Vector3 acceleration = (Velocity - previousVelocity) / dt;

            drone.position = pos;
            Quaternion rot = ComputeAerodynamicRotation(Velocity, acceleration, activeWind, activeProfile, Time.time, 1.37f, dt, ref smoothedBank, ref smoothedPitch);
            drone.rotation = Quaternion.Slerp(drone.rotation, rot, 1f - Mathf.Exp(-10f * dt));
            if (propeller && activeProfile.PropellerRpm > 0f)
                propeller.Rotate(Vector3.forward, activeProfile.PropellerRpm * 6f * dt, Space.Self);
        }

        private float ComputeLength()
        {
            float l = 0f;
            for (int i = 1; i < pts.Count; i++) l += Vector3.Distance(pts[i - 1], pts[i]);
            return Mathf.Max(1f, l);
        }

        private Vector3 Eval(float t)
        {
            float f = Mathf.Clamp01(t) * (pts.Count - 1);
            int i = Mathf.Min((int)f, pts.Count - 2);
            float u = f - i;
            Vector3 p0 = pts[Mathf.Max(i - 1, 0)];
            Vector3 p1 = pts[i];
            Vector3 p2 = pts[i + 1];
            Vector3 p3 = pts[Mathf.Min(i + 2, pts.Count - 1)];
            return 0.5f * ((2f * p1) + (-p0 + p2) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u * u + (-p0 + 3f * p1 - 3f * p2 + p3) * u * u * u);
        }
    }
}
