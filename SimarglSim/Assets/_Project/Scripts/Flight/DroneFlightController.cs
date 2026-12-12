using System.Collections.Generic;
using UnityEngine;

namespace Simargl.Flight
{
    public enum FlightPattern { Straight, Weaving, Dive, TreelineSkim }

    public class DroneFlightController : MonoBehaviour
    {
        public Transform drone;
        public Transform propeller;
        public float propellerRpm = 3000;
        public Vector2 speedRange = new Vector2(25, 45);
        public float maxBank = 35f;

        public Vector3 Velocity { get; private set; }
        public bool Finished { get; private set; }

        List<Vector3> pts; float tParam; float speed; Vector3 lastPos;

        public void Begin(FlightPattern pattern, Terrain terrain, System.Random rng, Vector3 center, float radius)
        {
            float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
            var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
            var side = Vector3.Cross(Vector3.up, dir);
            var start = center - dir * radius;
            float agl = Mathf.Lerp(15f, 120f, (float)rng.NextDouble());
            pts = new List<Vector3>();
            int n = 10;
            for (int i = 0; i < n; i++)
            {
                float f = i / (float)(n - 1);
                var p = start + dir * (2f * radius * f);
                float lateral = pattern == FlightPattern.Weaving ? Mathf.Sin(f * 9f) * 40f : 0f;
                float h = agl;
                if (pattern == FlightPattern.Dive) h = Mathf.Lerp(agl + 80f, 3f, f * f);
                if (pattern == FlightPattern.TreelineSkim) h = 12f + Mathf.Sin(f * 6f) * 4f;
                p += side * lateral;
                float ground = terrain.SampleHeight(p) + terrain.transform.position.y;
                p.y = ground + h;
                pts.Add(p);
            }
            speed = Mathf.Lerp(speedRange.x, speedRange.y, (float)rng.NextDouble());
            tParam = 0; Finished = false;
            drone.position = pts[0]; lastPos = pts[0];
        }

        public sealed class SampleMotion
        {
            internal Terrain Ground;
            internal Vector3 Center, Direction;
            internal FlightPattern Pattern;
            internal float Speed, Altitude, Phase, BankLimit, Pitch, DiveAngle;
            internal bool Fast;

            private Vector3 Position(float time)
            {
                float angle = Phase + time * .45f;
                Vector3 side = Vector3.Cross(Vector3.up, Direction);
                Vector3 point = Center + Direction * (Speed * time);
                float altitude = Altitude;
                if (Pattern == FlightPattern.Weaving)
                    point += side * ((Mathf.Sin(angle) - Mathf.Sin(Phase)) * (Fast ? 7f : 18f));
                if (Pattern == FlightPattern.Dive && !Fast)
                    altitude = Mathf.Max(60f, Altitude - Mathf.Tan(DiveAngle * Mathf.Deg2Rad) * Speed * time);
                if (Pattern == FlightPattern.TreelineSkim || Fast)
                    altitude += (Mathf.Sin(angle * .7f) - Mathf.Sin(Phase * .7f)) * (Fast ? 8f : 5f);
                altitude = Mathf.Clamp(altitude, Fast ? 20f : 60f, Fast ? 150f : 300f);
                point.y = SequenceRunner.GroundHeight(Ground, point) + altitude;
                return point;
            }

            public void Apply(Transform model, float time)
            {
                Vector3 position = Position(time);
                Vector3 direction = (Position(time + .02f) - position).normalized;
                if (direction.sqrMagnitude < .001f) direction = Direction;
                float bank = Pattern == FlightPattern.Weaving ? Mathf.Sin(Phase + time * .45f) * BankLimit : 0;
                Quaternion rotation = Quaternion.LookRotation(direction, Vector3.up);
                if (Pattern != FlightPattern.Dive || Fast) rotation *= Quaternion.Euler(-Pitch,0,bank);
                model.SetPositionAndRotation(position, rotation);
            }
        }

        public static SampleMotion CreateSampleMotion(int classId, System.Random rng, FlightPattern pattern, Terrain ground, Vector3 center)
        {
            bool fast = classId == 1;
            float heading = RandomRange(rng, 0, 360);
            float speed = fast ? RandomRange(rng, 235, 272) : RandomRange(rng, 42, 51);
            Vector3 direction = Quaternion.Euler(0, heading, 0) * Vector3.forward;
            return new SampleMotion
            {
                Ground = ground,
                Center = center - direction * speed * 3f,
                Direction = direction,
                Pattern = fast && pattern == FlightPattern.Dive ? FlightPattern.Straight : pattern,
                Speed = speed,
                Altitude = fast ? RandomRange(rng, 20, 150) : RandomRange(rng, 60, 300),
                Phase = RandomRange(rng, 0, Mathf.PI * 2),
                BankLimit = fast ? RandomRange(rng, 0, 10) : RandomRange(rng, 10, 20),
                Pitch = fast ? 0 : RandomRange(rng, 2, 5),
                DiveAngle = RandomRange(rng, 25, 45),
                Fast = fast
            };
        }

        private static float RandomRange(System.Random rng, float min, float max) => Mathf.Lerp(min,max,(float)rng.NextDouble());

        void Update()
        {
            if (pts == null || Finished) return;
            float dt = Time.deltaTime;
            tParam += speed * dt / Length();
            if (tParam >= 1f) { Finished = true; return; }

            var pos = Eval(tParam);
            var ahead = Eval(Mathf.Min(1f, tParam + 0.01f));
            var fwd = (ahead - pos).normalized;
            Velocity = dt > 0 ? (pos - lastPos) / dt : Vector3.zero;
            lastPos = pos;

            var prevFwd = (pos - Eval(Mathf.Max(0, tParam - 0.01f))).normalized;
            float yawRate = Vector3.SignedAngle(prevFwd, fwd, Vector3.up);
            float bank = Mathf.Clamp(-yawRate * 12f, -maxBank, maxBank);

            drone.position = pos;
            var rot = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(0, 0, bank);
            drone.rotation = Quaternion.Slerp(drone.rotation, rot, 10f * dt);
            if (propeller) propeller.Rotate(Vector3.forward, propellerRpm * 6f * dt, Space.Self);
        }

        float Length()
        {
            float l = 0; for (int i = 1; i < pts.Count; i++) l += Vector3.Distance(pts[i - 1], pts[i]);
            return Mathf.Max(1f, l);
        }

        Vector3 Eval(float t)
        {
            float f = Mathf.Clamp01(t) * (pts.Count - 1);
            int i = Mathf.Min((int)f, pts.Count - 2); float u = f - i;
            Vector3 p0 = pts[Mathf.Max(i - 1, 0)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Mathf.Min(i + 2, pts.Count - 1)];
            return 0.5f * ((2 * p1) + (-p0 + p2) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u + (-p0 + 3 * p1 - 3 * p2 + p3) * u * u * u);
        }
    }
}
