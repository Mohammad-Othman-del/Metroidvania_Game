using System.Collections.Generic;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Player
{
    /// <summary>
    /// Forge's clip effects (Forge_effects_list.md): pale streaks behind his fists, white-yellow metal sparks, grey dust and
    /// pale steam on his bones at set moments of each clip. Never orange: that stays for enemy attacks. Cyan is only
    /// Spark's current: the glow on his gauntlets while they are charged, which this keeps on his fists.
    /// It watches the clip on his <see cref="ForgeAnimator"/>, so it works the same on every machine. Times are seconds into
    /// the clip. Placeholder look, like Spark's: TrailRenderers on the bones, everything else goes through CombatFeedback.
    /// </summary>
    [DefaultExecutionOrder(150)] // after the model has its pose for this frame
    [DisallowMultipleComponent]
    public class ForgeEffects : MonoBehaviour
    {
        enum Kind : byte { Trail, Sparks, Dust, Steam, Shake }

        readonly struct Effect
        {
            public readonly Kind Kind;
            public readonly string Bone;
            public readonly float From, To, Every; // Every 0 = once, at From
            public readonly int Count;

            public Effect(Kind kind, string bone, float from, float to, float every, int count)
            {
                Kind = kind;
                Bone = bone;
                From = from;
                To = to;
                Every = every;
                Count = count;
            }
        }

        const float Forever = 1e6f;
        const string FistL = "Fist_Hit_L", FistR = "Fist_Hit_R", FootL = "Foot_L", FootR = "Foot_R",
            VentL = "Vent_L", VentR = "Vent_R", ElbowL = "ElbowPiston_L", ElbowR = "ElbowPiston_R";

        [Tooltip("Forge's model. Found under this object if empty.")]
        [SerializeField] ForgeAnimator model;
        [Tooltip("Material for the streaks (unlit particles). Made at runtime if empty.")]
        [SerializeField] Material trailMaterial;
        [Tooltip("The glow on his gauntlets (Charged Fists): its Left and Right children follow his fists.")]
        [SerializeField] Transform fistGlow;
        [SerializeField] Color streakColor = new(0.93f, 0.95f, 0.97f);
        [SerializeField] Color sparkColor = new(1f, 0.96f, 0.72f);
        [SerializeField] Color dustColor = new(0.6f, 0.59f, 0.57f);
        [SerializeField] Color steamColor = new(0.88f, 0.91f, 0.93f);
        [SerializeField, Min(0.02f)] float trailTime = 0.16f;
        [SerializeField, Min(0.01f)] float trailWidth = 0.28f;
        [Tooltip("Turns every effect off, for comparing.")]
        [SerializeField] bool effectsOn = true;

        static readonly Dictionary<string, List<Effect>> table = BuildTable();
        /// <summary>Loops whose steps kick up dust: how long one cycle is.</summary>
        static readonly Dictionary<string, float> cycles = new()
        {
            { "Run", 58f / 60f }, { "HeavyThrow_Walk", 1.2f }, { "FurnaceCharge_Loop", 0.40f },
            { "ShieldBrace_Walk", 0.90f }, { "ShieldBrace_Walk_Back", 0.73f },
        };

        readonly Dictionary<string, Transform> bones = new();
        readonly Dictionary<string, TrailRenderer> trails = new();
        readonly HashSet<string> trailsWanted = new();
        PlayerController controller;
        Transform glowLeft, glowRight;
        string clip;
        float time, lastTime;

        void Awake()
        {
            if (model == null)
                model = GetComponentInChildren<ForgeAnimator>(true);
            controller = GetComponent<PlayerController>();
            if (fistGlow != null)
            {
                glowLeft = fistGlow.Find("Left");
                glowRight = fistGlow.Find("Right");
            }
        }

        void OnDisable()
        {
            foreach (TrailRenderer trail in trails.Values)
                if (trail != null)
                    trail.emitting = false;
        }

        void LateUpdate()
        {
            if (model == null)
                return;
            if (fistGlow != null && fistGlow.gameObject.activeSelf)
            {
                if (glowLeft != null)
                    glowLeft.position = model.LeftFist;
                if (glowRight != null)
                    glowRight.position = model.RightFist;
            }

            string now = model.Clip;
            float clipTime = model.ClipTime;
            if (now != clip || clipTime < time - 1e-4f)
            {
                // A new clip (or the same one again). It may start part of the way in: only the moments from there on count.
                clip = now;
                lastTime = Mathf.Max(0f, clipTime - Time.deltaTime * 1.5f) - 1e-4f;
            }
            else
                lastTime = time;
            time = clipTime;

            trailsWanted.Clear();
            if (effectsOn && clip != null && table.TryGetValue(clip, out List<Effect> effects))
                foreach (Effect effect in effects)
                    Play(effect);
            foreach (KeyValuePair<string, TrailRenderer> pair in trails)
                if (pair.Value != null)
                    pair.Value.emitting = trailsWanted.Contains(pair.Key);
        }

        void Play(in Effect effect)
        {
            if (effect.Kind == Kind.Trail)
            {
                if (time >= effect.From && time <= effect.To)
                {
                    EnsureTrail(effect.Bone);
                    trailsWanted.Add(effect.Bone);
                }
                return;
            }
            if (!Due(effect))
                return;

            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback == null)
                return;
            if (effect.Kind == Kind.Shake)
            {
                if (controller != null && controller.isActiveAndEnabled) // only for the player who did it
                    feedback.ShakeCamera(effect.Count * 0.1f);
                return;
            }
            Transform bone = Bone(effect.Bone);
            Vector3 at = bone != null ? bone.position : transform.position; // no bone: on the floor under him
            switch (effect.Kind)
            {
                case Kind.Sparks: feedback.PlayImpact(at, new Vector2(model.Facing, 0.25f), sparkColor, effect.Count); break;
                case Kind.Dust: feedback.PlayImpact(at, Vector2.up, dustColor, effect.Count); break;
                case Kind.Steam: feedback.PlayImpact(at, new Vector2(-model.Facing * 0.4f, 1f), steamColor, effect.Count); break;
            }
        }

        /// <summary>Did the clip pass a moment of this effect during the last frame?</summary>
        bool Due(in Effect effect)
        {
            float every = effect.Every, to = effect.To;
            if (every <= 0f && cycles.TryGetValue(clip, out float cycle))
            {
                every = cycle; // a step: once in every cycle
                to = Forever;
            }
            if (every <= 0f)
                return lastTime < effect.From && time >= effect.From;
            if (time < effect.From || lastTime >= to)
                return false;
            return Mathf.Floor((time - effect.From) / every) > Mathf.Floor((lastTime - effect.From) / every);
        }

        Transform Bone(string boneName)
        {
            if (boneName == null)
                return null;
            if (!bones.TryGetValue(boneName, out Transform bone))
            {
                bone = ModelBones.Find(model.transform, boneName);
                bones[boneName] = bone;
            }
            return bone;
        }

        void EnsureTrail(string boneName)
        {
            if (trails.ContainsKey(boneName))
                return;
            TrailRenderer trail = null;
            Transform bone = Bone(boneName);
            if (bone != null)
            {
                var holder = new GameObject($"Trail_{boneName}");
                holder.transform.SetParent(bone, false);
                trail = holder.AddComponent<TrailRenderer>();
                trail.time = trailTime;
                trail.startWidth = trailWidth;
                trail.endWidth = 0f;
                trail.minVertexDistance = 0.03f;
                trail.emitting = false;
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.receiveShadows = false;
                trail.startColor = new Color(streakColor.r, streakColor.g, streakColor.b, 0.7f);
                trail.endColor = new Color(streakColor.r, streakColor.g, streakColor.b, 0f);
                trail.sharedMaterial = TrailMaterial();
            }
            trails[boneName] = trail;
        }

        Material TrailMaterial()
        {
            if (trailMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null)
                    shader = Shader.Find("Sprites/Default");
                trailMaterial = new Material(shader) { name = "ForgeTrail (runtime)" };
            }
            return trailMaterial;
        }

        // ------------------------------------------------------------------ the list

        static Dictionary<string, List<Effect>> BuildTable()
        {
            var all = new Dictionary<string, List<Effect>>();
            void Add(string clipName, params Effect[] effects)
            {
                if (!all.TryGetValue(clipName, out List<Effect> list))
                    all[clipName] = list = new List<Effect>();
                list.AddRange(effects);
            }

            // Movement
            Add("Idle", Steam(VentL, 0.5f, Forever, 1.6f, 1), Steam(VentR, 1.3f, Forever, 1.6f, 1)); // thin smoke, very little
            Add("Run", Dust(FootL, 0f, 4), Dust(FootR, 0.48f, 4), Steam(VentL, 0.2f, Forever, 0.8f, 1), Steam(VentR, 0.6f, Forever, 0.8f, 1));
            Add("Run_Start", Dust(FootL, 0.15f, 6));
            Add("Run_Stop", Puffs(FootL, 0.05f, 0.15f, 0.05f));
            Add("Run_Stop_Mirror", Puffs(FootR, 0.05f, 0.15f, 0.05f));
            // Turning round he slides on one foot, then on both, and pushes off with the first.
            foreach ((string turn, string first, string second) in new[] { ("Turn_RightToLeft", FootL, FootR), ("Turn_LeftToRight", FootR, FootL) })
                Add(turn, Puffs(first, 0.05f, 0.30f, 0.05f), Puffs(second, 0.17f, 0.30f, 0.05f), Sparks(first, 0.05f, 0.30f, 0.08f, 2), Dust(first, 0.32f, 6));
            Add("Jump_Takeoff", Dust(null, 0.05f, 10));
            Add("Land", Dust(null, 0.03f, 6), Dust(null, 0.12f, 14));
            Add("Land_ToRun", Dust(null, 0.03f, 6), Dust(null, 0.12f, 14));
            Add("Dash", Dust(FootL, 0.03f, 10), Trail("Pad_R", 0.08f, 0.22f));
            Add("Dash_End", Dust(FootR, 0f, 16), Puffs(FootR, 0.02f, 0.12f, 0.05f)); // the front foot lands as the dash ends
            Add("Dash_ToRun", Dust(FootR, 0f, 16));
            Add("Dash_Air", Trail("Pad_R", 0.03f, 0.20f));
            foreach ((string version, string front) in new[] { ("Dash_Back", FootL), ("Dash_Back_Mirror", FootR) })
                Add(version, Dust(front, 0f, 18), Sparks(front, 0f, 8), Puffs(front, 0.05f, 0.15f, 0.05f, 2));
            Add("Dash_Back_End", Dust(FootR, 0f), Dust(FootL, 0.07f), Puffs(FootR, 0.02f, 0.18f, 0.05f), Puffs(FootL, 0.08f, 0.18f, 0.05f),
                Jet(VentL, 0.15f), Jet(VentR, 0.15f));
            Add("Dash_Back_ToRun", Puffs(FootL, 0f, 0.29f, 0.05f), Puffs(FootR, 0f, 0.29f, 0.05f), Dust(FootL, 0.45f, 8));
            Add("Dash_Back_Turn", Puffs(FootR, 0f, 0.12f, 0.05f));
            Add("Dash_Back_Turn_Mirror", Puffs(FootR, 0f, 0.12f, 0.05f));
            Add("Land_Hero", Dust(FistR, 0.10f, 26), Sparks(FistR, 0.10f, 10), Shake(0.10f, 4));

            // Attacks: steam at the elbow of the arm that hits as the swing starts, a streak behind the fist, bursts for the finishers
            foreach (string version in new[] { "", "_Run", "_Run_Mirror" }) // the versions out of the run have the same times
            {
                Add("Attack_1" + version, Dust(FootL, 0.23f, 5), Jet(ElbowR, 0.27f), Trail(FistR, 0.27f, 0.42f));
                Add("Launcher" + version, Sparks(FistL, 0.28f, 0.38f, 0.04f, 3), Sparks(FistR, 0.28f, 0.38f, 0.04f, 3),
                    Jet(ElbowL, 0.34f), Jet(ElbowR, 0.34f), Jet(VentL, 0.34f), Jet(VentR, 0.34f), Trail(FistL, 0.38f, 0.56f), Trail(FistR, 0.38f, 0.56f));
            }
            Add("Attack_2", Jet(ElbowL, 0.27f), Trail(FistL, 0.27f, 0.43f));
            Add("Attack_3", Steam(VentL, 0.25f, 0.45f, 0.06f, 2), Steam(VentR, 0.28f, 0.45f, 0.06f, 2), Dust(FootL, 0.48f),
                Trail(FistL, 0.48f, 0.66f), Trail(FistR, 0.48f, 0.66f), Jet(ElbowL, 0.54f), Jet(ElbowR, 0.54f), Jet(VentL, 0.54f, 10), Jet(VentR, 0.54f, 10),
                Dust(FistR, 0.66f, 26), Dust(FistL, 0.70f, 14));
            Add("Launcher_Rise", Trail(FistL, 0f, 0.15f), Trail(FistR, 0f, 0.15f));
            Add("Air_1", Jet(ElbowR, 0.27f), Trail(FistR, 0.27f, 0.42f));
            Add("Air_2", Jet(ElbowL, 0.27f), Trail(FistL, 0.27f, 0.43f));
            foreach (string hang in new[] { "Air_1_Hang", "Air_2_Hang" }) // held in the air: now and then
                Add(hang, Steam(VentL, 0.15f, Forever, 0.7f, 2), Steam(VentR, 0.45f, Forever, 0.7f, 2),
                    Puffs(FootL, 0.25f, Forever, 0.8f, 1), Puffs(FootR, 0.60f, Forever, 0.8f, 1));
            Add("Air_3", Trail(FistL, 0.38f, 0.52f), Trail(FistR, 0.38f, 0.52f), Jet(ElbowL, 0.43f), Jet(ElbowR, 0.43f),
                Sparks(FistL, 0.52f), Sparks(FistR, 0.52f), Steam(FistR, 0.52f, 12));

            // Abilities (the slam's shockwave, shake and dust are in GroundSlamAbility; blocked hits spark in CombatFeedback)
            Add("ShieldBrace_Walk", Dust(FootL, 0f, 5), Dust(FootR, 0.45f, 5));
            Add("ShieldBrace_Walk_Back", Dust(FootR, 0f, 5), Dust(FootL, 0.35f, 5));
            Add("ShieldBrace_Block", Puffs(FootL, 0f, 0.15f, 0.06f), Puffs(FootR, 0f, 0.15f, 0.06f));
            Add("GroundSlam_Air_Start", Jet(VentL, 0.05f), Jet(VentR, 0.05f));
            Add("GroundSlam_Air_Loop", Trail(FistL, 0f, Forever), Trail(FistR, 0f, Forever));
            Add("GroundSlam_Air_Land", Dust(FistL, 0.05f, 26), Dust(FistR, 0.05f, 26), Sparks(FistR, 0.05f, 12));
            Add("HeavyThrow_Lift", Dust(FistR, 0.55f));
            Add("HeavyThrow_Walk", Dust(FootL, 0f, 8), Dust(FootR, 0.60f, 8));
            Add("HeavyThrow_LaunchPartner", Dust(null, 1.05f, 20));
            Add("FurnaceCharge_Start", Steam(VentL, 0.10f, 0.53f, 0.06f, 2), Steam(VentR, 0.13f, 0.53f, 0.06f, 2), Dust(FootR, 0.18f), Dust(FootR, 0.45f));
            Add("FurnaceCharge_Loop", Steam(VentL, 0f, Forever, 0.04f, 4), Steam(VentR, 0.02f, Forever, 0.04f, 4),
                Dust(FootL, 0f, 8), Dust(FootR, 0.20f, 8), Puffs("LowerArm_L", 0f, Forever, 0.1f), Puffs("LowerArm_R", 0.05f, Forever, 0.1f));
            Add("FurnaceCharge_Smash", Dust("LowerArm_L", 0f, 14), Dust("LowerArm_R", 0f, 14), Shake(0f, 4), Jet(VentL, 0.18f), Jet(VentR, 0.18f));
            Add("FurnaceCharge_Stop", Puffs(FootL, 0.03f, 0.15f, 0.05f), Puffs(FootR, 0.03f, 0.15f, 0.05f), Jet(VentL, 0.40f), Jet(VentR, 0.40f));
            foreach (string heat in new[] { "HeatShield_Loop", "HeatShield_Walk" })
                Add(heat, Steam("Chest", 0f, Forever, 0.3f, 1), Steam("Pad_L", 0.1f, Forever, 0.3f, 1), Steam("Pad_R", 0.2f, Forever, 0.3f, 1));
            Add("HeatShield_End", Jet(VentL, 0.20f, 14), Jet(VentR, 0.20f, 14));

            // Damage (the hit itself already sparks at the point of the hit)
            Add("Hit_Heavy", Sparks(ElbowR, 0.15f, 0.80f, 0.16f, 2), Sparks(ElbowR, 1f, 4));
            Add("Hit_Heavy_Back", Dust(FistL, 0.32f));
            Add("Knockdown", Dust("Hips", 0.60f, 16), Dust("Chest", 0.83f, 14));
            Add("Downed_Loop", Sparks("Wires", 0.8f, Forever, 2.6f, 3), Steam(VentL, 0.4f, Forever, 1.1f, 1));
            Add("GetUp", Jet("Hand_L", 0.20f, 4), Jet("Hand_R", 0.50f, 4), Jet("Chest", 0.60f, 5), Jet("UpperLeg_L", 1.40f, 4), Jet("UpperLeg_R", 1.40f, 4));
            Add("Death", Sparks(ElbowR, 0.20f, 10), Dust("Hips", 1.80f, 16), Dust("Chest", 2.10f, 14), Steam(VentL, 0f, 4f, 0.9f, 1));
            return all;
        }

        static Effect Trail(string bone, float from, float to) => new(Kind.Trail, bone, from, to, 0f, 0);
        static Effect Sparks(string bone, float at, int count = 14) => new(Kind.Sparks, bone, at, at, 0f, count);
        static Effect Sparks(string bone, float from, float to, float every, int count) => new(Kind.Sparks, bone, from, to, every, count);
        static Effect Dust(string bone, float at, int count = 12) => new(Kind.Dust, bone, at, at, 0f, count);
        static Effect Puffs(string bone, float from, float to, float every, int count = 3) => new(Kind.Dust, bone, from, to, every, count);
        static Effect Steam(string bone, float at, int count) => new(Kind.Steam, bone, at, at, 0f, count);
        static Effect Steam(string bone, float from, float to, float every, int count) => new(Kind.Steam, bone, from, to, every, count);
        static Effect Jet(string bone, float at, int count = 6) => new(Kind.Steam, bone, at, at, 0f, count);
        static Effect Shake(float at, int strength) => new(Kind.Shake, null, at, at, 0f, strength);
    }
}
