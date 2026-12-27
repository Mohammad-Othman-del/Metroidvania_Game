using Metroidvania.Combat;
using Metroidvania.Input;
using Metroidvania.Player;
using Metroidvania.Player.States;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Spark's side of Charged Fists (a co-op move): standing next to Forge and facing him, Ability (Q / RT) sends a
    /// current from Spark's spike and cutter into Forge's gauntlets instead of firing Power Surge. Spark plays the
    /// ChargedFists clip: the current goes over from 0.7 s to 1.1 s, and at 0.7 s Forge is charged (the same charge
    /// a Power Surge bolt gives him). Needs Charged Fists unlocked (the same unlock as Forge's). Moving or jumping can
    /// end the move from 1.1 s on; a dodge before 0.7 s cancels it.
    /// Online the charge reaches every machine through Forge's ChargedFistsAbility; the partner sees the clip and arc.
    /// </summary>
    public class ChargeTransferAbility : AbilityBehaviour
    {
        [Tooltip("Furthest Forge can stand in front of Spark, in metres.")]
        [SerializeField, Min(0.5f)] float reach = 3f;
        [Tooltip("Seconds the move lasts (ChargedFists clip).")]
        [SerializeField, Min(0f)] float castTime = 1.8f;
        [Tooltip("Seconds in when the current reaches Forge.")]
        [SerializeField, Min(0f)] float transferAt = 0.7f;
        [Tooltip("Seconds the current is shown going over.")]
        [SerializeField, Min(0f)] float arcTime = 0.4f;
        [Tooltip("From this many seconds in, moving or jumping ends the move early.")]
        [SerializeField, Min(0f)] float cancelFrom = 1.1f;
        [Tooltip("The arc drawn to Forge (made at runtime if empty).")]
        [SerializeField] LineRenderer arc;
        [SerializeField] Material arcMaterial;
        [SerializeField] AudioClip transferClip;
        [SerializeField] Color arcColor = new(0.55f, 0.95f, 1f);

        SparkAnimator model;
        Transform spikeTip, cutterTip;
        ChargedFistsAbility target;
        float startedAt = -1f;
        readonly Vector3[] arcPoints = new Vector3[12];

        // Before Power Surge, which shares the button.
        public override int Priority => 10;

        protected override void Awake()
        {
            base.Awake();
            model = GetComponentInChildren<SparkAnimator>(true);
            if (model != null)
            {
                spikeTip = ModelBones.Find(model.transform, "Spike_Tip");
                cutterTip = ModelBones.Find(model.transform, "Cutter_Tip");
            }
        }

        public override bool WantsActivation(in PlayerInputFrame input)
        {
            if (!input.AbilityPressed || !Player.IsGrounded || !Player.CanStartCast(allowAir: false))
                return false;
            target = FindForge();
            return target != null;
        }

        /// <summary>A Forge in front of Spark, close enough, who can take a charge and isn't charged yet.</summary>
        ChargedFistsAbility FindForge()
        {
            ChargedFistsAbility best = null;
            float bestDistance = float.MaxValue;
            foreach (ChargedFistsAbility fists in ChargedFistsAbility.All)
            {
                if (fists == null || fists.gameObject == gameObject || !fists.CanBeCharged || fists.IsCharged)
                    continue;
                Vector3 offset = fists.transform.position - transform.position;
                float ahead = offset.x * Player.Facing;
                if (ahead < -0.2f || ahead > reach || Mathf.Abs(offset.y) > 1.5f)
                    continue;
                if (ahead < bestDistance)
                {
                    bestDistance = ahead;
                    best = fists;
                }
            }
            return best;
        }

        public override void Activate(in PlayerInputFrame input)
        {
            if (target == null || !Player.EnterCast(castTime, transferAt, cancelFrom, Transfer, allowAir: false))
                return;
            Begin();
        }

        /// <summary>Partner's machine: the clip and the arc (the charge itself arrives through Forge).</summary>
        public override void ActivateRemote()
        {
            target = FindForgeAnyFacing();
            Begin();
        }

        ChargedFistsAbility FindForgeAnyFacing()
        {
            ChargedFistsAbility best = null;
            float bestDistance = reach + 1f;
            foreach (ChargedFistsAbility fists in ChargedFistsAbility.All)
            {
                if (fists == null || fists.gameObject == gameObject)
                    continue;
                float distance = Vector3.Distance(fists.transform.position, transform.position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = fists;
                }
            }
            return best;
        }

        void Begin()
        {
            startedAt = Time.time;
            if (model != null)
                model.PlayMove("ChargedFists", Player.Facing);
            if (target != null)
                target.BeginReceive(transform.position); // Forge holds his fists out on the same frame
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null && transferClip != null)
                feedback.PlaySfx(transferClip, 0.7f, 1.2f);
        }

        void Transfer()
        {
            if (target == null)
                return;
            if (Vector3.Distance(target.transform.position, transform.position) > reach + 1.5f)
                return; // he walked away during the wind-up
            target.ReceiveSurge();
        }

        // The current going over, on every screen.
        void LateUpdate()
        {
            float t = startedAt < 0f ? -1f : Time.time - startedAt;
            bool show = t >= transferAt && t < transferAt + arcTime && target != null && Player != null
                        && Player.ObservedState == PlayerStateId.Cast;
            if (t > castTime)
                startedAt = -1f;
            if (!show)
            {
                if (arc != null && arc.enabled)
                    arc.enabled = false;
                return;
            }
            EnsureArc();
            arc.enabled = true;

            Vector3 from = spikeTip != null && cutterTip != null
                ? (spikeTip.position + cutterTip.position) * 0.5f
                : transform.position + new Vector3(Player.Facing * 0.4f, 1.1f, 0f);
            Vector3 to = target.transform.position + Vector3.up * 1.1f;
            for (int i = 0; i < arcPoints.Length; i++)
            {
                float k = i / (arcPoints.Length - 1f);
                Vector3 p = Vector3.Lerp(from, to, k);
                if (i > 0 && i < arcPoints.Length - 1)
                    p += (Vector3)(Random.insideUnitCircle * 0.18f);
                arcPoints[i] = p;
            }
            arc.positionCount = arcPoints.Length;
            arc.SetPositions(arcPoints);
        }

        void EnsureArc()
        {
            if (arc != null)
                return;
            var holder = new GameObject("ChargeArc");
            holder.transform.SetParent(transform, false);
            arc = holder.AddComponent<LineRenderer>();
            arc.useWorldSpace = true;
            arc.widthMultiplier = 0.08f;
            arc.startColor = arc.endColor = arcColor;
            arc.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (arcMaterial != null)
                arc.sharedMaterial = arcMaterial;
        }
    }
}
