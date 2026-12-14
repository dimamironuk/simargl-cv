using System;
using UnityEngine;

namespace Simargl.Flight
{
    public enum FlightArchetype
    {
        ReconUav,
        LoiteringMunition,
        CruiseMissile,
        MultirotorUav,
        Avian,
        Custom
    }

    [Flags]
    public enum FlightPatternMask
    {
        Straight = 1 << 0,
        Weaving = 1 << 1,
        Dive = 1 << 2,
        TreelineSkim = 1 << 3,
        OrbitLoiter = 1 << 4,
        HoverDart = 1 << 5
    }

    [CreateAssetMenu(fileName = "FlightProfile", menuName = "SIMARGL/Flight Profile")]
    public sealed class FlightProfile : ScriptableObject
    {
        [Header("Клас та дозволені маневри")]
        public FlightArchetype archetype = FlightArchetype.ReconUav;
        public FlightPatternMask allowedPatterns = FlightPatternMask.Straight | FlightPatternMask.Weaving | FlightPatternMask.OrbitLoiter;

        [Header("Швидкість і висота")]
        public Vector2 speedRangeMs = new Vector2(22f, 45f);
        public Vector2 altitudeRangeMeters = new Vector2(70f, 280f);
        [Min(2f)] public float minAglMeters = 25f;

        [Header("Аеродинаміка та орієнтація")]
        [Range(0f, 75f)] public float maxBankDegrees = 38f;
        [Range(2f, 180f)] public float maxTurnRateDegPerSec = 32f;
        [Range(-10f, 15f)] public float trimPitchDegrees = 2.8f;
        [Range(5f, 60f)] public float maxClimbPitchDegrees = 28f;
        [Range(5f, 80f)] public float maxDivePitchDegrees = 55f;
        public Vector2 diveAngleRangeDegrees = new Vector2(25f, 48f);
        [Range(0.5f, 20f)] public float bankSmoothing = 5.5f;
        [Range(0.5f, 20f)] public float pitchSmoothing = 6.5f;
        [Range(0f, 0.2f)] public float multirotorDrag = 0.045f;

        [Header("Маневри")]
        [Min(0f)] public float weaveAmplitudeMeters = 22f;
        [Range(0.05f, 2f)] public float weaveFrequencyHz = 0.14f;
        [Min(10f)] public float orbitRadiusMeters = 130f;

        [Header("Вітер, турбулентність і рельєф")]
        [Range(0f, 2f)] public float windSensitivity = 0.85f;
        [Range(0f, 5f)] public float turbulencePositionMeters = 0.65f;
        [Range(0f, 12f)] public float turbulenceRotationDegrees = 2.2f;
        [Range(0.1f, 6f)] public float turbulenceFrequencyHz = 0.9f;
        [Range(0f, 4f)] public float terrainLookaheadSeconds = 1.2f;
        [Range(0f, 1f)] public float terrainFollowWeight = 0.65f;

        [Header("Візуальні деталі")]
        [Min(0f)] public float propellerRpm = 3200f;

        public FlightProfileData ToData()
        {
            return new FlightProfileData
            {
                Archetype = archetype,
                AllowedPatterns = allowedPatterns == 0 ? FlightPatternMask.Straight : allowedPatterns,
                SpeedRangeMs = NormalizeRange(speedRangeMs, 1f),
                AltitudeRangeMeters = NormalizeRange(altitudeRangeMeters, 2f),
                MinAglMeters = Mathf.Max(2f, minAglMeters),
                MaxBankDegrees = Mathf.Clamp(maxBankDegrees, 0f, 75f),
                MaxTurnRateDegPerSec = Mathf.Clamp(maxTurnRateDegPerSec, 2f, 180f),
                TrimPitchDegrees = Mathf.Clamp(trimPitchDegrees, -10f, 15f),
                MaxClimbPitchDegrees = Mathf.Clamp(maxClimbPitchDegrees, 5f, 60f),
                MaxDivePitchDegrees = Mathf.Clamp(maxDivePitchDegrees, 5f, 80f),
                DiveAngleRangeDegrees = NormalizeRange(diveAngleRangeDegrees, 5f),
                BankSmoothing = Mathf.Max(0.5f, bankSmoothing),
                PitchSmoothing = Mathf.Max(0.5f, pitchSmoothing),
                MultirotorDrag = Mathf.Clamp(multirotorDrag, 0f, 0.2f),
                WeaveAmplitudeMeters = Mathf.Max(0f, weaveAmplitudeMeters),
                WeaveFrequencyHz = Mathf.Clamp(weaveFrequencyHz, 0.05f, 2f),
                OrbitRadiusMeters = Mathf.Max(10f, orbitRadiusMeters),
                WindSensitivity = Mathf.Clamp(windSensitivity, 0f, 2f),
                TurbulencePositionMeters = Mathf.Max(0f, turbulencePositionMeters),
                TurbulenceRotationDegrees = Mathf.Max(0f, turbulenceRotationDegrees),
                TurbulenceFrequencyHz = Mathf.Clamp(turbulenceFrequencyHz, 0.1f, 6f),
                TerrainLookaheadSeconds = Mathf.Clamp(terrainLookaheadSeconds, 0f, 4f),
                TerrainFollowWeight = Mathf.Clamp01(terrainFollowWeight),
                PropellerRpm = Mathf.Max(0f, propellerRpm)
            };
        }

        private static Vector2 NormalizeRange(Vector2 range, float floor)
        {
            float lo = Mathf.Max(floor, range.x);
            float hi = Mathf.Max(lo, range.y);
            return new Vector2(lo, hi);
        }
    }

    public struct FlightProfileData
    {
        public FlightArchetype Archetype;
        public FlightPatternMask AllowedPatterns;
        public Vector2 SpeedRangeMs;
        public Vector2 AltitudeRangeMeters;
        public float MinAglMeters;
        public float MaxBankDegrees;
        public float MaxTurnRateDegPerSec;
        public float TrimPitchDegrees;
        public float MaxClimbPitchDegrees;
        public float MaxDivePitchDegrees;
        public Vector2 DiveAngleRangeDegrees;
        public float BankSmoothing;
        public float PitchSmoothing;
        public float MultirotorDrag;
        public float WeaveAmplitudeMeters;
        public float WeaveFrequencyHz;
        public float OrbitRadiusMeters;
        public float WindSensitivity;
        public float TurbulencePositionMeters;
        public float TurbulenceRotationDegrees;
        public float TurbulenceFrequencyHz;
        public float TerrainLookaheadSeconds;
        public float TerrainFollowWeight;
        public float PropellerRpm;

        public static Vector3 CurrentGlobalWind()
        {
            Vector4 raw = Shader.GetGlobalVector("_SIMARGL_WindDirection");
            if (raw.w <= 0.001f) return Vector3.zero;
            Vector3 dir = new Vector3(raw.x, 0f, raw.z);
            return dir.sqrMagnitude > 0.0001f ? dir.normalized * raw.w : Vector3.zero;
        }

        public static FlightProfileData Resolve(FlightProfile profile, FlightArchetype fallback)
        {
            return profile ? profile.ToData() : Preset(fallback);
        }

        public static FlightProfileData Preset(FlightArchetype archetype)
        {
            switch (archetype)
            {
                case FlightArchetype.CruiseMissile:
                    return new FlightProfileData
                    {
                        Archetype = FlightArchetype.CruiseMissile,
                        AllowedPatterns = FlightPatternMask.Straight | FlightPatternMask.TreelineSkim | FlightPatternMask.Weaving | FlightPatternMask.Dive,
                        SpeedRangeMs = new Vector2(190f, 265f),
                        AltitudeRangeMeters = new Vector2(28f, 150f),
                        MinAglMeters = 18f,
                        MaxBankDegrees = 58f,
                        MaxTurnRateDegPerSec = 12f,
                        TrimPitchDegrees = 0.6f,
                        MaxClimbPitchDegrees = 22f,
                        MaxDivePitchDegrees = 55f,
                        DiveAngleRangeDegrees = new Vector2(22f, 42f),
                        BankSmoothing = 3.5f,
                        PitchSmoothing = 4.5f,
                        MultirotorDrag = 0f,
                        WeaveAmplitudeMeters = 28f,
                        WeaveFrequencyHz = 0.07f,
                        OrbitRadiusMeters = 900f,
                        WindSensitivity = 0.2f,
                        TurbulencePositionMeters = 0.25f,
                        TurbulenceRotationDegrees = 0.75f,
                        TurbulenceFrequencyHz = 1.6f,
                        TerrainLookaheadSeconds = 2.2f,
                        TerrainFollowWeight = 0.85f,
                        PropellerRpm = 0f
                    };

                case FlightArchetype.LoiteringMunition:
                    return new FlightProfileData
                    {
                        Archetype = FlightArchetype.LoiteringMunition,
                        AllowedPatterns = FlightPatternMask.Straight | FlightPatternMask.Weaving | FlightPatternMask.Dive | FlightPatternMask.TreelineSkim,
                        SpeedRangeMs = new Vector2(38f, 56f),
                        AltitudeRangeMeters = new Vector2(45f, 240f),
                        MinAglMeters = 20f,
                        MaxBankDegrees = 46f,
                        MaxTurnRateDegPerSec = 28f,
                        TrimPitchDegrees = 2.2f,
                        MaxClimbPitchDegrees = 26f,
                        MaxDivePitchDegrees = 62f,
                        DiveAngleRangeDegrees = new Vector2(28f, 52f),
                        BankSmoothing = 5f,
                        PitchSmoothing = 6f,
                        MultirotorDrag = 0f,
                        WeaveAmplitudeMeters = 24f,
                        WeaveFrequencyHz = 0.12f,
                        OrbitRadiusMeters = 180f,
                        WindSensitivity = 0.7f,
                        TurbulencePositionMeters = 0.55f,
                        TurbulenceRotationDegrees = 1.8f,
                        TurbulenceFrequencyHz = 1.1f,
                        TerrainLookaheadSeconds = 1.4f,
                        TerrainFollowWeight = 0.7f,
                        PropellerRpm = 4200f
                    };

                case FlightArchetype.MultirotorUav:
                    return new FlightProfileData
                    {
                        Archetype = FlightArchetype.MultirotorUav,
                        AllowedPatterns = FlightPatternMask.Straight | FlightPatternMask.Weaving | FlightPatternMask.HoverDart | FlightPatternMask.OrbitLoiter,
                        SpeedRangeMs = new Vector2(6f, 22f),
                        AltitudeRangeMeters = new Vector2(12f, 110f),
                        MinAglMeters = 6f,
                        MaxBankDegrees = 32f,
                        MaxTurnRateDegPerSec = 115f,
                        TrimPitchDegrees = 0f,
                        MaxClimbPitchDegrees = 35f,
                        MaxDivePitchDegrees = 35f,
                        DiveAngleRangeDegrees = new Vector2(15f, 30f),
                        BankSmoothing = 9.5f,
                        PitchSmoothing = 9.5f,
                        MultirotorDrag = 0.045f,
                        WeaveAmplitudeMeters = 10f,
                        WeaveFrequencyHz = 0.24f,
                        OrbitRadiusMeters = 32f,
                        WindSensitivity = 1.1f,
                        TurbulencePositionMeters = 0.4f,
                        TurbulenceRotationDegrees = 2.4f,
                        TurbulenceFrequencyHz = 1.5f,
                        TerrainLookaheadSeconds = 0.6f,
                        TerrainFollowWeight = 0.55f,
                        PropellerRpm = 6500f
                    };

                case FlightArchetype.Avian:
                    return new FlightProfileData
                    {
                        Archetype = FlightArchetype.Avian,
                        AllowedPatterns = FlightPatternMask.Weaving | FlightPatternMask.OrbitLoiter | FlightPatternMask.Straight,
                        SpeedRangeMs = new Vector2(9f, 18f),
                        AltitudeRangeMeters = new Vector2(15f, 120f),
                        MinAglMeters = 8f,
                        MaxBankDegrees = 36f,
                        MaxTurnRateDegPerSec = 65f,
                        TrimPitchDegrees = 1.5f,
                        MaxClimbPitchDegrees = 25f,
                        MaxDivePitchDegrees = 35f,
                        DiveAngleRangeDegrees = new Vector2(15f, 30f),
                        BankSmoothing = 7f,
                        PitchSmoothing = 7f,
                        MultirotorDrag = 0f,
                        WeaveAmplitudeMeters = 14f,
                        WeaveFrequencyHz = 0.28f,
                        OrbitRadiusMeters = 45f,
                        WindSensitivity = 1.0f,
                        TurbulencePositionMeters = 0.6f,
                        TurbulenceRotationDegrees = 3.5f,
                        TurbulenceFrequencyHz = 1.8f,
                        TerrainLookaheadSeconds = 0.8f,
                        TerrainFollowWeight = 0.5f,
                        PropellerRpm = 0f
                    };

                default:
                    return new FlightProfileData
                    {
                        Archetype = FlightArchetype.ReconUav,
                        AllowedPatterns = FlightPatternMask.Straight | FlightPatternMask.Weaving | FlightPatternMask.OrbitLoiter | FlightPatternMask.TreelineSkim,
                        SpeedRangeMs = new Vector2(22f, 45f),
                        AltitudeRangeMeters = new Vector2(70f, 300f),
                        MinAglMeters = 25f,
                        MaxBankDegrees = 38f,
                        MaxTurnRateDegPerSec = 32f,
                        TrimPitchDegrees = 2.8f,
                        MaxClimbPitchDegrees = 26f,
                        MaxDivePitchDegrees = 45f,
                        DiveAngleRangeDegrees = new Vector2(22f, 40f),
                        BankSmoothing = 5.5f,
                        PitchSmoothing = 6.5f,
                        MultirotorDrag = 0f,
                        WeaveAmplitudeMeters = 22f,
                        WeaveFrequencyHz = 0.14f,
                        OrbitRadiusMeters = 140f,
                        WindSensitivity = 0.85f,
                        TurbulencePositionMeters = 0.65f,
                        TurbulenceRotationDegrees = 2.2f,
                        TurbulenceFrequencyHz = 0.9f,
                        TerrainLookaheadSeconds = 1.2f,
                        TerrainFollowWeight = 0.65f,
                        PropellerRpm = 3200f
                    };
            }
        }

        public FlightPattern PickPattern(System.Random rng)
        {
            FlightPattern[] buffer = new FlightPattern[6];
            int count = 0;
            if ((AllowedPatterns & FlightPatternMask.Straight) != 0) buffer[count++] = FlightPattern.Straight;
            if ((AllowedPatterns & FlightPatternMask.Weaving) != 0) buffer[count++] = FlightPattern.Weaving;
            if ((AllowedPatterns & FlightPatternMask.Dive) != 0) buffer[count++] = FlightPattern.Dive;
            if ((AllowedPatterns & FlightPatternMask.TreelineSkim) != 0) buffer[count++] = FlightPattern.TreelineSkim;
            if ((AllowedPatterns & FlightPatternMask.OrbitLoiter) != 0) buffer[count++] = FlightPattern.OrbitLoiter;
            if ((AllowedPatterns & FlightPatternMask.HoverDart) != 0) buffer[count++] = FlightPattern.HoverDart;
            return count == 0 ? FlightPattern.Straight : buffer[rng.Next(count)];
        }
    }
}
