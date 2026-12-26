using System.Collections.Generic;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Player
{
    /// <summary>
    /// Spark's clip effects (Spark_effects_list.md, for the sword): weapon trails, sparks, bursts and dust on his bones at
    /// set moments of each clip, all cyan (orange stays for enemies), plus small sparks where the sword's tip scrapes the
    /// floor while he moves. Power Surge's glow grows with its phase; the hero landing kicks up dust and shakes the camera
    /// (only for the player who landed). It watches the clip on his <see cref="SparkAnimator"/>, so it works the same on
    /// every machine. Times are seconds from the start of the clip at the lengths in the timing table (the attacks are fitted
    /// to those lengths). Placeholder look: trails are TrailRenderers on the bones, sparks and dust go through CombatFeedback.
    /// </summary>
    [DefaultExecutionOrder(150)] // after SparkAnimationLink has told the model what to play this frame
    [DisallowMultipleComponent]
    public class SparkEffects : MonoBehaviour
    {
        enum Kind : byte
        {
            Trail,  // a streak behind the bone while it moves (arcs, thrust lines, rings, speed lines)
            Burst,  // one flash of sparks
            Dust,   // one puff of grey dust
            Sparks, // sparks again and again (glows, arcs, cutting); grows with the Power Surge phase
            Puffs,  // dust again and again (feet sliding, smoke)
            Shake,  // a camera kick, for the player who did it
        }

        readonly struct Effect
        {
            public readonly string Clip, Bone;
            public readonly Kind Kind;
            public readonly float From, To, Every;
            public readonly int Count;

            public Effect(string clip, Kind kind, string bone, float from, float to, float every, int count)
            {
                Clip = clip;
                Kind = kind;
                Bone = bone;
                From = from;
                To = to < 0f ? from : to;
                Every = every;
                Count = count;
            }
        }

        const float Forever = 1e6f;

        [Tooltip("Spark's model. Found under this object if empty.")]
        [SerializeField] SparkAnimator model;
        [Tooltip("Material for the weapon trails (additive or unlit particles). Made at runtime if empty.")]
        [SerializeField] Material trailMaterial;
        [SerializeField] Color color = new(0.45f, 0.95f, 1f);
        [SerializeField] Color dustColor = new(0.62f, 0.58f, 0.52f);
        [Tooltip("Seconds a trail stays on screen.")]
        [SerializeField, Min(0.02f)] float trailTime = 0.14f;
        [SerializeField, Min(0.01f)] float trailWidth = 0.14f;
        [Tooltip("Floor scrape: sparks per second at run speed (5 m/s) while the sword's tip drags on the floor.")]
        [SerializeField, Min(0f)] float scrapeRate = 22f;
        [Tooltip("Turns every effect off, for comparing.")]
        [SerializeField] bool effectsOn = true;

        static readonly Dictionary<string, List<Effect>> table = BuildTable();

        readonly Dictionary<string, Transform> bones = new();
        readonly Dictionary<string, TrailRenderer> trails = new();
        readonly HashSet<string> trailsWanted = new();
        PlayerCombat combat;
        PlayerController controller;
        string clip;
        float clipTime, lastClipTime;
        bool restart;
        Vector3 lastPosition;
        float scrapeDue;

        void Awake()
        {
            if (model == null)
                model = GetComponentInChildren<SparkAnimator>(true);
            combat = GetComponent<PlayerCombat>();
            controller = GetComponent<PlayerController>();
        }

        void OnEnable()
        {
            lastPosition = transform.position;
            if (combat != null)
                combat.AnimationRequested += OnAttackStarted;
            if (model != null)
            {
                model.SpikeThrown += OnSpikeMoved;
                model.SpikeCaught += OnSpikeMoved;
            }
        }

        void OnDisable()
        {
            if (combat != null)
                combat.AnimationRequested -= OnAttackStarted;
            if (model != null)
            {
                model.SpikeThrown -= OnSpikeMoved;
                model.SpikeCaught -= OnSpikeMoved;
            }
            foreach (TrailRenderer trail in trails.Values)
                if (trail != null)
                    trail.emitting = false;
        }

        // The same clip again (a new combo starting with the same attack): its effects start over.
        void OnAttackStarted(string attackClip, float duration) => restart = true;

        // The sword leaves his hand, or is back in it: a small flash at the palm.
        void OnSpikeMoved() => Burst("Palm_L", 6);

        bool Local => controller != null && controller.isActiveAndEnabled;

        void LateUpdate()
        {
            if (model == null)
                return;
            float dt = Time.deltaTime;
            string now = model.Clip;
            if (now != clip || restart)
            {
                // Death from lying down starts 2.2 s into its clip; the hero landing's run-off starts 0.35 s into the landing.
                bool fromLying = now == "Death" && (clip == "Knockdown" || clip == "Downed_Loop");
                clip = now;
                clipTime = fromLying ? 2.2f : 0f;
                lastClipTime = clipTime - 1e-4f; // only moments from here on
                restart = false;
            }
            else
            {
                lastClipTime = clipTime;
                clipTime += dt;
            }

            trailsWanted.Clear();
            if (effectsOn && clip != null && table.TryGetValue(clip, out List<Effect> effects))
                foreach (Effect effect in effects)
                    Play(effect);
            foreach (KeyValuePair<string, TrailRenderer> pair in trails)
                if (pair.Value != null)
                    pair.Value.emitting = trailsWanted.Contains(pair.Key);

            Scrape(dt);
        }

        // Small sparks where the sword's tip drags on the floor while he moves: more at higher speed, none standing still.
        void Scrape(float dt)
        {
            float moved = transform.position.x - lastPosition.x;
            float speed = dt > 0f ? Mathf.Abs(moved) / dt : 0f;
            lastPosition = transform.position;
            if (!effectsOn || !model.TipOnFloor || speed < 0.5f)
            {
                scrapeDue = 0f;
                return;
            }
            scrapeDue += dt * scrapeRate * Mathf.Min(speed / 5f, 2f);
            CombatFeedback feedback = CombatFeedback.Instance;
            var spray = new Vector2(-Mathf.Sign(moved), 0.6f); // thrown back behind the moving tip
            while (scrapeDue >= 1f)
            {
                scrapeDue -= 1f;
                if (feedback != null)
                    feedback.PlayImpact(model.TipPosition, spray, color, 1);
            }
        }

        void Play(in Effect effect)
        {
            switch (effect.Kind)
            {
                case Kind.Trail:
                    if (clipTime >= effect.From && clipTime <= effect.To)
                    {
                        Trail(effect.Bone); // made on first use
                        trailsWanted.Add(effect.Bone);
                    }
                    break;
                case Kind.Burst:
                    if (Crossed(effect.From))
                        Burst(effect.Bone, effect.Count);
                    break;
                case Kind.Dust:
                    if (Crossed(effect.From))
                        Dust(effect.Bone, effect.Count);
                    break;
                case Kind.Shake:
                    if (Crossed(effect.From) && Local && CombatFeedback.Instance != null)
                        CombatFeedback.Instance.ShakeCamera(effect.Count * 0.1f);
                    break;
                case Kind.Sparks:
                case Kind.Puffs:
                    if (!Repeats(effect))
                        break;
                    // A Power Surge glow grows with the phase he has reached.
                    int count = effect.Count * Mathf.Max(1, model.SurgePhase);
                    if (effect.Kind == Kind.Sparks)
                        Burst(effect.Bone, count);
                    else
                        Dust(effect.Bone, count);
                    break;
            }
        }

        /// <summary>Did the clip pass this moment during the last frame?</summary>
        bool Crossed(float moment) => lastClipTime < moment && clipTime >= moment;

        /// <summary>Inside its window: once at the start, then every few hundredths of a second.</summary>
        bool Repeats(in Effect effect)
        {
            if (clipTime < effect.From || clipTime > effect.To)
                return false;
            if (lastClipTime < effect.From)
                return true;
            return Mathf.Floor((clipTime - effect.From) / effect.Every) > Mathf.Floor((lastClipTime - effect.From) / effect.Every);
        }

        Transform Bone(string boneName)
        {
            if (!bones.TryGetValue(boneName, out Transform bone))
            {
                bone = ModelBones.Find(model.transform, boneName);
                bones[boneName] = bone;
            }
            return bone;
        }

        void Burst(string boneName, int count)
        {
            Transform bone = Bone(boneName);
            CombatFeedback feedback = CombatFeedback.Instance;
            if (bone == null || feedback == null)
                return;
            feedback.PlayImpact(bone.position, new Vector2(model.Facing, 0.25f), color, count);
        }

        void Dust(string boneName, int count)
        {
            Transform bone = Bone(boneName);
            CombatFeedback feedback = CombatFeedback.Instance;
            if (bone == null || feedback == null)
                return;
            feedback.PlayImpact(bone.position, Vector2.up, dustColor, count);
        }

        TrailRenderer Trail(string boneName)
        {
            if (trails.TryGetValue(boneName, out TrailRenderer trail))
                return trail;
            Transform bone = Bone(boneName);
            if (bone != null)
            {
                var holder = new GameObject($"Trail_{boneName}");
                holder.transform.SetParent(bone, false);
                trail = holder.AddComponent<TrailRenderer>();
                bool wide = boneName == "Chest"; // the Air Dash speed lines
                trail.time = wide ? 0.2f : trailTime;
                trail.startWidth = wide ? 0.7f : trailWidth;
                trail.endWidth = 0f;
                trail.minVertexDistance = 0.03f;
                trail.emitting = false;
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.receiveShadows = false;
                trail.startColor = new Color(color.r, color.g, color.b, wide ? 0.45f : 0.9f);
                trail.endColor = new Color(color.r, color.g, color.b, 0f);
                trail.sharedMaterial = TrailMaterial();
            }
            trails[boneName] = trail;
            return trail;
        }

        Material TrailMaterial()
        {
            if (trailMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null)
                    shader = Shader.Find("Sprites/Default");
                trailMaterial = new Material(shader) { name = "SparkTrail (runtime)" };
            }
            return trailMaterial;
        }

        // ------------------------------------------------------------------ the list

        static Dictionary<string, List<Effect>> BuildTable()
        {
            var list = new List<Effect>
            {
                // Light combo
                S("Atk_L", "Spike_Tip", 0.05f, 0.19f), T("Atk_L", "Spike_Tip", 0.17f, 0.30f),
                S("Atk_L_Run", "Spike_Tip", 0.05f, 0.19f), T("Atk_L_Run", "Spike_Tip", 0.17f, 0.30f),
                T("Atk_LL", "Spike_Tip", 0.17f, 0.28f), B("Atk_LL", "Spike_Tip", 0.29f), D("Atk_LL", "Spike_Tip", 0.29f),
                T("Atk_LLL", "Spike_Tip", 0.15f, 0.30f),
                T("Atk_LLLL", "Spike_Tip", 0.05f, 0.35f), T("Atk_LLLL", "Spike_Tip", 0.52f, 0.72f), D("Atk_LLLL", "Foot_L", 0.57f),

                // Ground combos
                T("Atk_LLLH", "Cutter_Tip", 0.42f, 0.60f), B("Atk_LLLH", "Cutter_Tip", 0.60f, 18),
                T("Atk_LLH", "Cutter_Tip", 0.26f, 0.42f),
                S("Atk_LLHL", "Spike_Tip", 0.24f, 0.34f), T("Atk_LLHL", "Spike_Tip", 0.34f, 0.54f),
                T("Atk_LH", "Cutter_Tip", 0.26f, 0.42f),
                T("Atk_LHL", "Spike_Tip", 0.34f, 0.54f), T("Atk_LHL", "Cutter_Tip", 0.34f, 0.54f),
                B("Atk_LHL", "Spike_Tip", 0.55f), D("Atk_LHL", "Spike_Tip", 0.55f),
                T("Atk_LHLL", "Spike_Tip", 0.54f, 0.76f),
                B("Atk_LHH", "Cutter_Tip", 0.44f, 18), P("Atk_LHH", "Foot_L", 0.46f, 0.66f, 0.1f), P("Atk_LHH", "Foot_R", 0.46f, 0.66f, 0.1f),
                T("Atk_H", "Cutter_Tip", 0.26f, 0.42f),
                T("Atk_HH", "Cutter_Tip", 0.26f, 0.42f),
                T("Atk_HHH", "Cutter_Tip", 0.52f, 0.80f), T("Atk_HHH", "Spike_Tip", 0.52f, 0.80f), S("Atk_HHH", "Spike_Tip", 0.52f, 0.80f),
                T("Atk_HHL", "Spike_Tip", 0.15f, 0.28f),
                T("Atk_HHLL", "Spike_Tip", 0.15f, 0.28f),
                T("Atk_HHLLL", "Spike_Tip", 0.54f, 0.66f), B("Atk_HHLLL", "Spike_Tip", 0.67f, 18), D("Atk_HHLLL", "Spike_Tip", 0.67f),
                B("Atk_HHLLH", "Spike_Tip", 0.18f, 8), T("Atk_HHLLH", "Cutter_Tip", 0.62f, 0.80f),
                B("Atk_HHLLH", "Cutter_Tip", 0.80f, 20), D("Atk_HHLLH", "Cutter_Tip", 0.80f),

                // Launcher and air
                T("Atk_Launcher", "Cutter_Tip", 0.26f, 0.42f),
                T("AirAtk_L", "Spike_Tip", 0.15f, 0.28f),
                T("AirAtk_LL", "Spike_Tip", 0.23f, 0.40f),
                B("AirAtk_LLL", "Claw_Middle_R", 0.23f), T("AirAtk_LLL", "Spike_Tip", 0.25f, 0.40f),
                T("AirAtk_LLLL", "Spike_Tip", 0.48f, 0.68f), T("AirAtk_LLLL", "Cutter_Tip", 0.48f, 0.68f),
                B("AirSlam_LH_Land", "Spike_Tip", 0.15f), D("AirSlam_LH_Land", "Spike_Tip", 0.15f),

                // Power Surge: the glow grows with the phase (Sparks scale with SparkAnimator.SurgePhase)
                S("PowerSurge_Charge", "Cutter_Tip", 0.15f, Forever, 0.08f, 1),
                S("PowerSurge_Air_Charge", "Cutter_Tip", 0.15f, Forever, 0.08f, 1),
                S("PowerSurge_Hold1", "Cutter_Tip", 0f, Forever, 0.07f, 2),
                S("PowerSurge_To2", "Cutter_Tip", 0f, Forever, 0.06f, 2), S("PowerSurge_To2", "Head", 0f, Forever, 0.15f, 1),
                S("PowerSurge_Hold2", "Cutter_Tip", 0f, Forever, 0.06f, 2), S("PowerSurge_Hold2", "Head", 0f, Forever, 0.15f, 1),
                S("PowerSurge_To3", "Cutter_Tip", 0f, Forever, 0.05f, 2), B("PowerSurge_To3", "Spike_Tip", 0.18f, 16), D("PowerSurge_To3", "Spike_Tip", 0.18f),
                S("PowerSurge_Hold3", "Cutter_Tip", 0f, Forever, 0.05f, 2), S("PowerSurge_Hold3", "Spike_Tip", 0f, Forever, 0.1f, 1),
                S("PowerSurge_Air_Hold", "Cutter_Tip", 0f, Forever, 0.06f, 2),
                B("PowerSurge_Fire1", "Cutter_Tip", 0.07f, 8), B("PowerSurge_Air_Fire1", "Cutter_Tip", 0.07f, 8),
                B("PowerSurge_Fire2", "Cutter_Tip", 0.08f, 16), D("PowerSurge_Fire2", "Foot_R", 0.08f),
                B("PowerSurge_Air_Fire2", "Cutter_Tip", 0.08f, 16),
                B("PowerSurge_Fire3", "Cutter_Tip", 0.10f, 28), P("PowerSurge_Fire3", "Foot_L", 0.10f, 0.45f, 0.06f), P("PowerSurge_Fire3", "Foot_R", 0.10f, 0.45f, 0.06f),
                B("PowerSurge_Air_Fire3", "Cutter_Tip", 0.10f, 28),
                P("PowerSurge_Fire1", "Cutter_Tip", 0.25f, 0.6f, 0.12f, 2), P("PowerSurge_Fire2", "Cutter_Tip", 0.25f, 0.8f, 0.12f, 2),
                P("PowerSurge_Fire3", "Cutter_Tip", 0.25f, 1.1f, 0.12f, 2),

                // Cut Through
                S("CutThrough_Charge", "Cutter_Tip", 0.65f, Forever, 0.06f), S("CutThrough_Charge", "Spike_Tip", 0.65f, Forever, 0.08f),
                S("CutThrough_Hold", "Spike", 0f, Forever, 0.06f), S("CutThrough_Hold", "Spike_Tip", 0f, Forever, 0.06f),
                T("CutThrough_Slash", "Spike_Tip", 0.23f, 0.40f),

                // Other abilities
                T("AirDash", "Chest", 0.12f, 0.36f),
                T("SpikeThrow_Air", "Spike_Tip", 0.12f, 0.36f),
                T("SpikeCatch", "Spike_Tip", 0.28f, 0.45f), T("SpikeCatch_Air", "Spike_Tip", 0.28f, 0.45f),
                S("ChargedFists", "Spike_Tip", 0.45f, 0.65f, 0.05f), S("ChargedFists", "Cutter_Tip", 0.45f, 0.65f, 0.05f),
                S("WallCling_Grab", "Claw_Middle_L", 0.12f, 0.17f, 0.04f), S("WallCling_Grab", "Claw_Middle_R", 0.12f, 0.17f, 0.04f),
                B("WallCling_Grab", "Spike_Tip", 0.25f),
                D("WallJump", "Claw_Middle_L", 0.20f), D("WallJump", "Claw_Middle_R", 0.20f),

                // Hero landing
                D("Land_Hero", "Foot_L", 0.05f, 18), D("Land_Hero", "Cutter_Tip", 0.14f, 22), K("Land_Hero", 0.14f, 4),
                B("Land_Hero", "MidLeg_R", 0.14f, 6), B("Land_Hero", "Cutter_Tip", 0.14f, 8),
                P("Land_Hero_ToRun", "Foot_L", 0.10f, 0.25f, 0.05f),

                // Damage
                B("Hit_Light", "Chest", 0f), B("Hit_Light_Back", "Chest", 0f),
                B("Hit_Heavy", "Chest", 0f), S("Hit_Heavy", "LowerArm_R", 0.15f, 0.70f, 0.12f), D("Hit_Heavy", "Spike_Tip", 0.40f),
                B("Hit_Heavy_Back", "Chest", 0f), D("Hit_Heavy_Back", "Foot_L", 0.22f), S("Hit_Heavy_Back", "LowerArm_R", 0.15f, 0.70f, 0.12f),
                D("Knockdown", "Hips", 0.58f), B("Knockdown", "Spike_Tip", 0.72f), D("Knockdown", "Spike_Tip", 0.72f),
                S("Downed_Loop", "Chest", 0f, Forever, 1.8f),
                B("GetUp", "Chest", 0.30f), D("GetUp", "Spike_Tip", 0.90f),
                B("Death", "LowerArm_R", 0.10f), B("Death", "LowerArm_L", 0.40f), D("Death", "Hips", 1.56f), B("Death", "Chest", 2.75f),
            };

            // The four air slams: a falling streak through the dive, then a floor burst and dust on landing.
            foreach ((string slam, string[] slamBones) in new[]
                     {
                         ("H", new[] { "Spike_Tip" }), ("LLLH", new[] { "Spike_Tip" }),
                         ("LH", new[] { "Claw_Middle_L", "Claw_Middle_R" }), ("LLH", new[] { "Cutter_Tip" }),
                     })
                foreach (string bone in slamBones)
                {
                    list.Add(T($"AirSlam_{slam}_Loop", bone, 0f, Forever));
                    list.Add(B($"AirSlam_{slam}_Land", bone, 0f, 18));
                    list.Add(D($"AirSlam_{slam}_Land", bone, 0f));
                }

            var byClip = new Dictionary<string, List<Effect>>();
            foreach (Effect effect in list)
            {
                if (!byClip.TryGetValue(effect.Clip, out List<Effect> forClip))
                    byClip[effect.Clip] = forClip = new List<Effect>();
                forClip.Add(effect);
            }
            return byClip;
        }

        static Effect T(string clip, string bone, float from, float to) => new(clip, Kind.Trail, bone, from, to, 0f, 0);
        static Effect B(string clip, string bone, float at, int count = 14) => new(clip, Kind.Burst, bone, at, -1f, 0f, count);
        static Effect D(string clip, string bone, float at, int count = 12) => new(clip, Kind.Dust, bone, at, -1f, 0f, count);
        static Effect K(string clip, float at, int strength) => new(clip, Kind.Shake, null, at, -1f, 0f, strength);
        static Effect S(string clip, string bone, float from, float to, float every = 0.06f, int count = 2) =>
            new(clip, Kind.Sparks, bone, from, to, every, count);
        static Effect P(string clip, string bone, float from, float to, float every, int count = 4) =>
            new(clip, Kind.Puffs, bone, from, to, every, count);
    }
}
