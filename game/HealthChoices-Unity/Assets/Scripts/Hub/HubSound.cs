using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace HealthChoices.Hub
{
    /// <summary>
    /// A quiet second layer of sound under the station: the motorway outside and the fridges inside, a truck or a car
    /// going past now and then, your footsteps (wet asphalt outside, tiles inside) and small sounds for what you do
    /// (door chime, till, fuel pump, coffee, a can). Kept low on purpose: it should be felt more than heard.
    /// The clips are in Resources/Audio (ElevenLabs sound effects, see ASSET_CREDITS.md).
    /// </summary>
    public class HubSound : MonoBehaviour
    {
        public bool Muted;          // cutscenes and endings
        HubDirector D;
        AudioSource bedA, bedB, fx;
        string bedKey;
        float nextPass, stepDist;
        Vector3 lastPos;
        bool hasLast;
        int stepIdx;
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();

        const float BedOutside = 0.26f, BedInside = 0.2f, Steps = 0.16f;

        public void Init(HubDirector d)
        {
            D = d;
            bedA = Source("BedA", true); bedB = Source("BedB", true); fx = Source("Fx", false);
            nextPass = Time.time + Random.Range(10f, 20f);
        }

        AudioSource Source(string name, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.spatialBlend = 0; s.volume = 0;
            return s;
        }

        public static AudioClip Clip(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (!clips.TryGetValue(key, out var c)) clips[key] = c = Resources.Load<AudioClip>("Audio/" + key);
            return c;
        }

        /// <summary>A one-shot, with a little random pitch so repeats don't sound like a loop.</summary>
        public void Play(string key, float volume, float pitchJitter = 0.04f)
        {
            var c = Clip(key);
            if (!c || !fx) return;
            fx.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            fx.PlayOneShot(c, volume);
        }

        /// <summary>The sound of a hotspot option (pay, fill up, coffee, a can, the car door).</summary>
        public void ForOption(HotspotDef h, HotspotOption o)
        {
            if (h == null || o == null) return;
            var f = o.flags ?? new List<string>();
            if (f.Contains("HUB_FUEL_PAID") || (h.id == "counter" && f.Contains("HUB_WATER"))) Play("sfx_register", 0.35f);
            else if (f.Contains("HUB_FUELLED")) Play("sfx_fuel_pump", 0.4f);
            else if (f.Contains("HUB_COFFEE")) Play("sfx_coffee", 0.35f);
            else if (f.Contains("HUB_ENERGY")) Play("sfx_can_open", 0.4f);
            else if (h.id == "car" && o.action != "drive") Play("sfx_car_door", 0.35f);
        }

        void Update()
        {
            var p = D ? D.Player : null;
            var roaming = !Muted && D && D.Roaming && p && p.gameObject.activeInHierarchy;
            var inside = roaming && p.transform.position.x > 50;
            SetBed(roaming ? inside ? "amb_shop_fridge" : "amb_motorway" : null, inside ? BedInside : BedOutside);
            if (!roaming) { hasLast = false; return; }

            // now and then a truck or a car on the motorway (outside only)
            if (!inside && Time.time > nextPass)
            {
                nextPass = Time.time + Random.Range(18f, 40f);
                Play(Random.value < 0.4f ? "sfx_truck_pass" : "sfx_car_pass", Random.Range(0.16f, 0.26f), 0.08f);
            }

            // footsteps, one every ~0.7 m walked
            var pos = p.transform.position; pos.y = 0;
            if (hasLast && p.Actor && p.Actor.Current == "walk")
            {
                stepDist += Vector3.Distance(pos, lastPos);
                if (stepDist > 0.68f)
                {
                    stepDist = 0;
                    stepIdx = 1 - stepIdx;
                    Play((inside ? "sfx_step_tile_" : "sfx_step_wet_") + (stepIdx + 1), Steps, 0.1f);
                }
            }
            else stepDist = 0.4f; // the first step comes soon after you start walking
            lastPos = pos; hasLast = true;
        }

        void SetBed(string key, float volume)
        {
            if (key == bedKey) return;
            bedKey = key;
            StopAllCoroutines();
            StartCoroutine(Swap(key, volume));
        }

        IEnumerator Swap(string key, float volume)
        {
            // bedA is always the one playing: fade it out into bedB, then swap the names
            (bedA, bedB) = (bedB, bedA);
            var clip = Clip(key);
            if (clip) { bedA.clip = clip; bedA.volume = 0; bedA.time = Random.Range(0f, Mathf.Max(0, clip.length - 1)); bedA.Play(); }
            var b0 = bedB.volume;
            for (float t = 0; t < 1.6f; t += Time.unscaledDeltaTime)
            {
                var k = t / 1.6f;
                bedB.volume = Mathf.Lerp(b0, 0, k);
                if (clip) bedA.volume = Mathf.Lerp(0, volume, k);
                yield return null;
            }
            bedB.volume = 0; bedB.Stop();
            if (clip) bedA.volume = volume; else bedA.Stop();
        }
    }
}
