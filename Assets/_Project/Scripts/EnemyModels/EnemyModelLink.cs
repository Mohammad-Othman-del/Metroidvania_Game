using System.Collections.Generic;
using Metroidvania.Combat;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Connects an enemy to its 3D model. The model's own script (RivetGunnerAnimator, CargoClawAnimator...) already follows the
    /// enemy's state, facing and hits; this passes on the rest: where it aims, its shots, who the claw holds and how far it has
    /// dropped. It only shows things and runs on every machine, so the enemy scripts don't need to know about the model.
    /// Tools > Metroidvania > Art > Apply Enemy Models puts it on the prefabs.
    /// </summary>
    [RequireComponent(typeof(EnemyBase))]
    [DefaultExecutionOrder(90)] // after the enemy, before its model (100)
    [DisallowMultipleComponent]
    public class EnemyModelLink : MonoBehaviour
    {
        static readonly Color DebrisColor = new(0.95f, 0.95f, 0.85f); // not orange: that only ever means "attack coming"

        // The claw's model hangs from its rail; the enemy's own position is the claw itself.
        const float GrabBelowRail = 2.814f;  // from the rail down to the middle of the closed claw, in the model
        const float MaxRailHeight = 2.5f;    // the rail above the claw's resting place, when the ceiling leaves room
        const float GrabBelowClaw = 0.31f;   // the middle of the closed claw below the enemy's position, so the held player fits...
        const float GrabBelowClawForge = 0.05f; // ...and the same while it holds Forge, who is taller
        const float RailSection = 2f;

        [SerializeField] GameObject model;
        [Tooltip("Turrets only: the model for walls. The other one is for ceilings.")]
        [SerializeField] GameObject wallModel;
        [Tooltip("The enemy's own gun, beam or barrel: the model points the same way. Its +X is the direction.")]
        [SerializeField] Transform aim;
        [Tooltip("Placeholder shapes that stay visible in the editor and are hidden in the game.")]
        [SerializeField] Renderer[] hideInGame;

        [Header("Orange during the warning and the attack (only for models that don't do it themselves)")]
        [SerializeField] Material[] calmMaterials;
        [SerializeField] Material[] alertMaterials;

        [Header("Cargo Claw")]
        [Tooltip("One 2 m piece of rail.")]
        [SerializeField] GameObject railSection;

        EnemyBase enemy;
        InspectionDroneAnimator drone;
        RivetGunnerAnimator gunner;
        SentryTurretAnimator turret;
        CargoClawAnimator claw;
        WorkerAnimator worker;         // the Rivet Gunner or the Line Worker
        LineWorkerAnimator lineWorker;
        float blockedUntil = -1f;      // the wrench hit Forge's shield: its model still has to show that
        readonly List<(Renderer renderer, Material[] calm, Material[] alert)> swaps = new();
        bool alertShown;
        float railY;
        float grabOffset = GrabBelowClaw;
        GameObject rail;

        void Awake()
        {
            enemy = GetComponent<EnemyBase>();
            enemy.ShotFired += OnShotFired; // before the turret's model wakes up and listens too
            DamageSystem.BlockedHit += OnHitBlocked;
            foreach (Renderer r in hideInGame)
                if (r != null)
                    r.enabled = false;
        }

        void Start()
        {
            // By now a turret's aim is straight out of the surface it is fixed to.
            bool onWall = wallModel != null && Mathf.Abs(Mathf.Cos(enemy.AimAngle * Mathf.Deg2Rad)) > 0.5f;
            GameObject shown = onWall ? wallModel : model;
            if (shown == null)
                return;
            drone = shown.GetComponent<InspectionDroneAnimator>();
            gunner = shown.GetComponent<RivetGunnerAnimator>();
            turret = shown.GetComponent<SentryTurretAnimator>();
            claw = shown.GetComponent<CargoClawAnimator>();
            worker = shown.GetComponent<WorkerAnimator>();
            lineWorker = worker as LineWorkerAnimator;
            if (claw != null)
                HangRail();
            PassOn();
            shown.SetActive(true);

            if (drone != null) drone.ExplodeNow += Explode;
            if (worker != null) worker.ExplodeNow += Explode;
            if (turret != null) turret.ExplodeNow += Explode;
            if (claw != null) claw.ExplodeNow += Explode;
            FindSwaps(shown);
        }

        void OnDestroy()
        {
            DamageSystem.BlockedHit -= OnHitBlocked;
            if (enemy != null)
                enemy.ShotFired -= OnShotFired;
            if (rail != null)
                Destroy(rail);
        }

        void LateUpdate()
        {
            PassOn();
            bool alert = enemy.IsWarning || enemy.CurrentState == EnemyBase.State.Attack;
            if (alert == alertShown)
                return;
            alertShown = alert;
            foreach ((Renderer r, Material[] calm, Material[] orange) in swaps)
                r.sharedMaterials = alert ? orange : calm;
        }

        void PassOn()
        {
            if (aim != null)
            {
                Vector3 d = aim.TransformVector(Vector3.right); // also right while the visual is mirrored
                float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
                if (drone != null) drone.SetAim(angle);
                if (gunner != null) gunner.SetAim(angle);
                if (turret != null) turret.SetAim(angle);
            }
            if (claw != null)
                ShowClaw();
            if (lineWorker != null)
                ShowBlocked();
        }

        // ------------------------------------------------------------------ shots

        void OnShotFired(Vector2 from, float angle) => ShowShot();

        /// <summary>It fires now: muzzle flash and recoil. The host hears its own shots; on clients NetworkEnemy calls this.</summary>
        public void ShowShot()
        {
            if (turret != null) turret.Shot();
            if (gunner != null) gunner.Shot();
        }

        // ------------------------------------------------------------------ the workers

        /// <summary>The signal before a team move, on the model's own red chip light. False: this model has no light that blinks.</summary>
        public bool BlinkLight()
        {
            if (worker == null)
                return false;
            worker.BlinkLight();
            return true;
        }

        /// <summary>The Line Worker's wrench bounces off Forge's Shield Brace.</summary>
        void OnHitBlocked(Hurtbox target, DamageInfo info)
        {
            if (lineWorker == null || enemy.CurrentState is not (EnemyBase.State.Telegraph or EnemyBase.State.Attack or EnemyBase.State.Recover))
                return;
            // On the partner's screen the hit may not say who gave it, so the nearest blocked player counts.
            bool mine = info.Source == gameObject || info.Source == null && target != null
                && Vector3.Distance(target.transform.position, transform.position) < 2.5f;
            if (mine)
                blockedUntil = Time.time + 0.4f;
        }

        /// <summary>A hit can land on the very frame the attack starts, before the model shows the swing: the bounce waits for it.</summary>
        void ShowBlocked()
        {
            if (Time.time > blockedUntil || lineWorker.Clip is not ("Attack" or "Attack_Recover"))
                return;
            blockedUntil = -1f;
            lineWorker.Blocked();
        }

        // ------------------------------------------------------------------ the claw

        /// <summary>The enemy drops and rises as a whole; the model's trolley stays on the rail and lets its claw down to the same place.</summary>
        void ShowClaw()
        {
            PlayerController held = enemy.Held;
            bool forge = held != null && held.name.Contains("Forge");
            claw.SetCaught(held == null ? CargoClawAnimator.Caught.None : forge ? CargoClawAnimator.Caught.Forge : CargoClawAnimator.Caught.Spark,
                held != null ? held.Facing : 1);
            // The model's script doesn't know our Grab state and goes back to hanging; in its drop it closes round the player.
            if (held != null && enemy.CurrentState == EnemyBase.State.Grab && claw.Now == CargoClawAnimator.Stage.Free)
                claw.Drop();

            grabOffset = Mathf.MoveTowards(grabOffset, forge ? GrabBelowClawForge : GrabBelowClaw, Time.deltaTime);
            Vector3 p = transform.position;
            claw.transform.position = new Vector3(p.x, railY, p.z);
            claw.SetHoist(p.y - grabOffset - (railY - GrabBelowRail));
        }

        void HangRail()
        {
            Vector3 home = transform.position;
            bool ceiling = Physics.Raycast(home, Vector3.up, out RaycastHit hit, MaxRailHeight, LayerMask.GetMask("Default", "Ground"),
                QueryTriggerInteraction.Ignore);
            railY = ceiling ? hit.point.y : home.y + MaxRailHeight;
            if (railSection == null || enemy is not CargoClaw data)
                return;
            rail = new GameObject($"{name} rail");
            rail.transform.position = new Vector3(home.x, railY, home.z);
            int pieces = Mathf.CeilToInt((data.RailLength + RailSection) / RailSection);
            for (int i = 0; i < pieces; i++)
                Instantiate(railSection, rail.transform).transform.localPosition = new Vector3((i - (pieces - 1) * 0.5f) * RailSection, 0f, 0f);
        }

        // ------------------------------------------------------------------ looks

        void FindSwaps(GameObject shown)
        {
            if (calmMaterials == null || alertMaterials == null || calmMaterials.Length == 0)
                return;
            foreach (Renderer r in shown.GetComponentsInChildren<Renderer>(true))
            {
                Material[] calm = r.sharedMaterials;
                var alert = (Material[])calm.Clone();
                bool any = false;
                for (int i = 0; i < calm.Length; i++)
                {
                    int found = System.Array.IndexOf(calmMaterials, calm[i]);
                    if (found < 0 || found >= alertMaterials.Length)
                        continue;
                    alert[i] = alertMaterials[found];
                    any = true;
                }
                if (any)
                    swaps.Add((r, calm, alert));
            }
        }

        static void Explode(Vector3 point)
        {
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback == null)
                return;
            feedback.PlayImpact(point, Vector2.right, DebrisColor, 16);
            feedback.PlayImpact(point, Vector2.left, DebrisColor, 16);
        }
    }
}
