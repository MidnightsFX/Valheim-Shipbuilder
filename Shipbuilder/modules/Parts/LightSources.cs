using Shipbuilder.modules.Geometry;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Parts {

    // The light a lantern or mist light gives and the mist a mist light clears, on its piece on a slipway and on
    // the launched ship it is part of. A mist light takes its wisp's colour and its clearing from the
    // wisplight's own wisp.
    internal static class LightSources {
        internal const string LightName = "sb_light";
        internal const string DemisterName = "sb_demister";
        // A ship's mist light clears this many times as far as a wisplight does.
        internal const float MistReach = 2f;

        private static bool read;
        private static ParticleSystemForceField wispField;
        private static Color wispColor = new Color(0.6f, 0.85f, 1f);
        private static float wispIntensity = 1.2f;
        private static float wispRange = 7f;

        private static void Read() {
            if (read) {
                return;
            }
            read = true;
            GameObject ball = Resources.FindObjectsOfTypeAll<SE_Demister>().Select(e => e.m_ballPrefab).FirstOrDefault(b => b != null);
            if (ball == null) {
                Logger.LogWarning("The wisplight's wisp was not found; mist lights use their own colour and reach.");
                return;
            }
            wispField = ball.GetComponentInChildren<ParticleSystemForceField>(true);
            Light light = ball.GetComponentsInChildren<Light>(true).OrderByDescending(l => l.range).FirstOrDefault();
            if (light != null) {
                wispColor = light.color;
                wispIntensity = light.intensity;
                wispRange = light.range;
            }
        }

        internal static float MistRange {
            get {
                Read();
                return (wispField != null ? wispField.endRange : 6f) * MistReach;
            }
        }

        // A point light at `at` in the parent's frame, faded out with distance and limited in number by the
        // game's graphics settings like its own torches. Returns the pivot that places it.
        internal static Transform AddLight(Transform parent, bool wisp, Vector3 at) {
            Read();
            Transform pivot = new GameObject(LightName).transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = at;
            // LightFlicker moves its light about the spot it woke at, so it sits on a pivot the piece can move.
            GameObject go = new GameObject("light");
            go.transform.SetParent(pivot, false);
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            if (wisp) {
                light.color = wispColor;
                light.intensity = wispIntensity;
                light.range = wispRange;
                light.shadows = LightShadows.None;
            } else {
                light.color = new Color(1f, 0.68f, 0.38f);
                light.intensity = 1.4f;
                light.range = 9f;
                light.shadows = LightShadows.Soft;
                LightFlicker flicker = go.AddComponent<LightFlicker>();
                flicker.m_flickerIntensity = 0.06f;
                flicker.m_flickerSpeed = 6f;
                flicker.m_movement = 0.01f;
            }
            LightLod lod = go.AddComponent<LightLod>();
            lod.m_lightDistance = 40f;
            lod.m_shadowDistance = 20f;
            return pivot;
        }

        internal static Transform AddDemister(Transform parent, Vector3 at) {
            Read();
            GameObject go = new GameObject(DemisterName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            ParticleSystemForceField field = go.AddComponent<ParticleSystemForceField>();
            if (wispField != null) {
                field.shape = wispField.shape;
                field.startRange = wispField.startRange;
                field.length = wispField.length;
                field.directionX = wispField.directionX;
                field.directionY = wispField.directionY;
                field.directionZ = wispField.directionZ;
                field.gravity = wispField.gravity;
                field.gravityFocus = wispField.gravityFocus;
                field.rotationSpeed = wispField.rotationSpeed;
                field.rotationAttraction = wispField.rotationAttraction;
                field.rotationRandomness = wispField.rotationRandomness;
                field.drag = wispField.drag;
                field.multiplyDragByParticleSize = wispField.multiplyDragByParticleSize;
                field.multiplyDragByParticleVelocity = wispField.multiplyDragByParticleVelocity;
            } else {
                field.shape = ParticleSystemForceFieldShape.Sphere;
            }
            field.endRange = MistRange;
            go.AddComponent<Demister>();
            return go.transform;
        }
    }

    // How a player has set a lantern: lit from dusk to dawn, always, or never. A lantern piece keeps it as its look,
    // and a launched ship in its own network data (ShipLamps).
    internal enum LampMode { Night, Always, Off }

    internal static class Lamps {
        internal static LampMode Of(int look) => (LampMode)Mathf.Clamp(look, 0, 2);

        internal static int Next(int look) => ((int)Of(look) + 1) % 3;

        internal static string HoverText(LampMode mode) {
            string setting = mode == LampMode.Always ? "$sb_lamp_always" : mode == LampMode.Off ? "$sb_lamp_off" : "$sb_lamp_night";
            return $"\n{setting}\n[<color=yellow><b>$KEY_Use</b></color>] $sb_lamp_switch";
        }
    }

    // Lights lanterns' flames and lights as each is set: from dusk to dawn and in weather dark enough to hide the sun,
    // always, or never. On a lantern piece it is that one lantern; a launched ship adds each of its own.
    internal sealed class NightLight : MonoBehaviour {
        private sealed class Lamp {
            public LightLod[] Lods;
            public Light[] Lights;
            public Renderer[] Flames;
            public bool? Lit;
        }

        private readonly List<Lamp> lamps = new List<Lamp>();
        // How lamp i is set.
        internal System.Func<int, LampMode> Mode;
        private float next;

        internal void Add(Transform root) {
            lamps.Add(new Lamp {
                Lods = root.GetComponentsInChildren<LightLod>(true),
                Lights = root.GetComponentsInChildren<Light>(true),
                Flames = root.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.EndsWith(MatKind.Flame.ToString())).ToArray(),
            });
        }

        private void Start() {
            if (lamps.Count == 0) {
                Add(transform);
                ShipPart part = GetComponent<ShipPart>();
                Mode = _ => part != null ? Lamps.Of(part.Look) : LampMode.Night;
            }
        }

        private void Update() {
            if (Time.time < next) {
                return;
            }
            next = Time.time + 0.25f;
            bool dark = EnvMan.instance == null || EnvMan.IsDaylight() == false;
            for (int i = 0; i < lamps.Count; i++) {
                LampMode mode = Mode?.Invoke(i) ?? LampMode.Night;
                bool on = mode == LampMode.Always || (mode == LampMode.Night && dark);
                Lamp lamp = lamps[i];
                if (lamp.Lit == on) {
                    continue;
                }
                lamp.Lit = on;
                // The light's distance fade turns the light itself on and off, so it is the fade that is switched.
                foreach (LightLod lod in lamp.Lods.Where(l => l != null)) {
                    lod.enabled = on;
                }
                foreach (Light light in lamp.Lights.Where(l => l != null && on == false)) {
                    light.enabled = false;
                }
                foreach (Renderer flame in lamp.Flames.Where(f => f != null)) {
                    flame.enabled = on;
                }
            }
        }
    }
}
