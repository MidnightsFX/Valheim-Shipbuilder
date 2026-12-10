using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // A launched ship slides from where it was built into the water: level along the cradle until its middle
    // passes the slipway's water end, then tipping over that end onto the ramp as it slides off, and on down into
    // the water, where it rights itself and slows to a drift at the spot it floats at. The server writes the slide
    // into the new ship's data; whoever owns the ship moves it along it and everyone else sees it through the
    // ship's synced transform. It runs on the world's clock, so a new owner carries on where the last one left
    // off, and a ship first seen after its slide was over is simply afloat.
    internal sealed class LaunchSlide {
        internal const string Key = "sb_slide";
        // Speeds in metres a second: along the ways the ship gathers speed up to a steady slide; the water slows it
        // to a drift.
        private const float FirstSpeed = 0.3f;
        private const float Gather = 1.1f;
        private const float Slide = 3.5f;
        private const float Drift = 0.8f;
        // Degrees: it never tips steeper than the ramp (SlipwayGeometry.RampSlope) or deeper than it needs to.
        private const float MaxTip = 9f;
        private const float MinTip = 2f;
        private const int RunSamples = 24, TipSamples = 32, WaterSamples = 40;

        // In the slipway's frame, from its origin and turned by its yaw: z towards the water end, y up. The ship
        // starts with its middle at FromZ and its keel at KeelY, tips over EdgeZ and floats at ToZ, ToY.
        public double Start;
        public Vector3 Origin;
        public float Yaw;
        public float FromZ, KeelY, EdgeZ, ToZ, ToY, Length;

        private float[] times;
        // z, y and pitch (degrees, nose down) at each time.
        private Vector3[] poses;

        internal float Duration {
            get {
                Prepare();
                return times[times.Length - 1];
            }
        }

        internal bool Over(double now) => now - Start >= Duration;

        // Where the ship is `now`, and how fast it moves there.
        internal void At(double now, out Vector3 position, out Quaternion rotation, out Vector3 velocity) {
            Prepare();
            float t = Mathf.Max(0f, (float)(now - Start));
            int i = 1;
            while (i < times.Length - 1 && times[i] < t) {
                i++;
            }
            float f = Mathf.Clamp01(Mathf.InverseLerp(times[i - 1], times[i], t));
            Vector3 pose = Vector3.Lerp(poses[i - 1], poses[i], f);
            Quaternion yaw = Quaternion.Euler(0f, Yaw, 0f);
            position = Origin + yaw * new Vector3(0f, pose.y, pose.x);
            rotation = yaw * Quaternion.Euler(pose.z, 0f, 0f);
            float dt = Mathf.Max(1e-3f, times[i] - times[i - 1]);
            Vector3 step = new Vector3(0f, poses[i].y - poses[i - 1].y, poses[i].x - poses[i - 1].x) / dt;
            velocity = t >= times[times.Length - 1] ? yaw * Vector3.forward * Drift : yaw * step;
        }

        // The path in samples, and the time the ship reaches each: it gathers speed along the ways and slows in
        // the water.
        private void Prepare() {
            if (times != null) {
                return;
            }
            float half = Length * 0.5f;
            float tip = Mathf.Clamp(Mathf.Asin(Mathf.Clamp01((KeelY - ToY + 1f) / Mathf.Max(1f, Length))) * Mathf.Rad2Deg, MinTip, MaxTip);
            int count = RunSamples + TipSamples + WaterSamples + 1;
            poses = new Vector3[count];
            int n = 0;
            for (int i = 0; i < RunSamples; i++) {
                poses[n++] = new Vector3(Mathf.Lerp(FromZ, EdgeZ, i / (float)RunSamples), KeelY, 0f);
            }
            // Over the edge, the keel still runs across it while the ship's middle slides `d` past it.
            Vector2 edge = new Vector2(EdgeZ, KeelY);
            for (int i = 0; i < TipSamples; i++) {
                float d = half * i / TipSamples;
                float pitch = tip * Mathf.SmoothStep(0f, 1f, d / half);
                Vector2 dir = new Vector2(Mathf.Cos(pitch * Mathf.Deg2Rad), -Mathf.Sin(pitch * Mathf.Deg2Rad));
                Vector2 p = edge + dir * d;
                poses[n++] = new Vector3(p.x, p.y, pitch);
            }
            // Off the ramp and into the water, along a curve that leaves the ramp at its slope and ends level.
            Vector2 tipDir = new Vector2(Mathf.Cos(tip * Mathf.Deg2Rad), -Mathf.Sin(tip * Mathf.Deg2Rad));
            Vector2 p0 = edge + tipDir * half;
            Vector2 p1 = new Vector2(ToZ, ToY);
            float reach = Vector2.Distance(p0, p1);
            for (int i = 0; i <= WaterSamples; i++) {
                float u = i / (float)WaterSamples;
                float u2 = u * u, u3 = u2 * u;
                Vector2 p = (2f * u3 - 3f * u2 + 1f) * p0 + (u3 - 2f * u2 + u) * reach * tipDir + (-2f * u3 + 3f * u2) * p1 + (u3 - u2) * reach * Vector2.right;
                poses[n++] = new Vector3(p.x, p.y, tip * (1f - Mathf.SmoothStep(0f, 1f, u)));
            }

            int water = RunSamples + TipSamples;
            float[] along = new float[count];
            for (int i = 1; i < count; i++) {
                along[i] = along[i - 1] + Vector2.Distance(poses[i], poses[i - 1]);
            }
            float onWays = along[water];
            float waterLength = Mathf.Max(0.01f, along[count - 1] - onWays);
            float Speed(int i) {
                if (i <= water) {
                    return Mathf.Min(Slide, Mathf.Sqrt(FirstSpeed * FirstSpeed + 2f * Gather * along[i]));
                }
                float launched = Mathf.Min(Slide, Mathf.Sqrt(FirstSpeed * FirstSpeed + 2f * Gather * onWays));
                return Mathf.Sqrt(Mathf.Lerp(launched * launched, Drift * Drift, (along[i] - onWays) / waterLength));
            }
            times = new float[count];
            for (int i = 1; i < count; i++) {
                times[i] = times[i - 1] + (along[i] - along[i - 1]) / ((Speed(i - 1) + Speed(i)) * 0.5f);
            }
        }

        internal byte[] ToBytes() {
            ZPackage pkg = new ZPackage();
            pkg.Write(1);
            pkg.Write(Start);
            pkg.Write(Origin);
            pkg.Write(Yaw);
            pkg.Write(FromZ);
            pkg.Write(KeelY);
            pkg.Write(EdgeZ);
            pkg.Write(ToZ);
            pkg.Write(ToY);
            pkg.Write(Length);
            return pkg.GetArray();
        }

        internal static LaunchSlide Read(byte[] bytes) {
            if (bytes == null || bytes.Length == 0) {
                return null;
            }
            ZPackage pkg = new ZPackage(bytes);
            if (pkg.ReadInt() != 1) {
                return null;
            }
            return new LaunchSlide {
                Start = pkg.ReadDouble(),
                Origin = pkg.ReadVector3(),
                Yaw = pkg.ReadSingle(),
                FromZ = pkg.ReadSingle(),
                KeelY = pkg.ReadSingle(),
                EdgeZ = pkg.ReadSingle(),
                ToZ = pkg.ReadSingle(),
                ToY = pkg.ReadSingle(),
                Length = pkg.ReadSingle(),
            };
        }
    }
}
