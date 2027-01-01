using System;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// Something Spark's Cut Through slices (GDD section 4): bars and grates that block a path, or a chain that holds a
    /// <see cref="HangingLoad"/>. Marked with the violet "cuttable" material so players can read it. Once cut it stays
    /// cut: the save file remembers it. Online the host owns the state; a client's cut is sent
    /// to the host. Enemy shields and armour are never cuttable.
    /// </summary>
    [DisallowMultipleComponent]
    public class CuttableObject : MonoBehaviour, ISaveable
    {
        public enum Kind { Bars, Grate, Chain }

        [SerializeField] Kind kind = Kind.Bars;
        [Tooltip("Chain only: the load it holds up. Cutting the chain drops it.")]
        [SerializeField] HangingLoad load;
        [Tooltip("Shown while intact, hidden once cut (bars, grate, chain links).")]
        [SerializeField] GameObject intactVisual;
        [Tooltip("Blocks the path while intact (bars and grates).")]
        [SerializeField] Collider blocker;
        [SerializeField] AudioClip cutClip;

        public Kind Type => kind;
        public bool IsCut { get; private set; }

        public event Action NetworkStateChanged;
        public int NetworkState => IsCut ? 1 : 0;
        public double NetworkTime => 0d;

        /// <summary>Where Spark aims: the middle of what's cut.</summary>
        public Vector3 AimPoint => blocker != null ? blocker.bounds.center : transform.position;

        void Awake() => Show();

        // A chain is drawn as a line from its anchor up to the top of its load, wherever the two are placed.
        void Start()
        {
            if (kind != Kind.Chain || load == null || intactVisual == null || !intactVisual.TryGetComponent(out LineRenderer line))
                return;
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.SetPosition(0, AimPoint);
            line.SetPosition(1, load.TopPoint);
        }

        /// <summary>Spark's charged cut landed. Clients ask the host; the host (or offline) cuts.</summary>
        public void Cut()
        {
            if (IsCut || GateNetwork.TryForward(this, 0))
                return;
            IsCut = true;
            Show();
            PlayCut();
            if (kind == Kind.Chain && load != null)
                load.Release(); // the load is its own networked object: its fall syncs by itself
            NetworkStateChanged?.Invoke();
        }

        public void PerformNetworkAction(int action) => Cut();

        public void ApplyNetworkState(int state, double time)
        {
            bool cut = state == 1;
            if (cut == IsCut)
                return;
            IsCut = cut;
            Show();
            if (cut)
                PlayCut();
        }

        public bool IsDone => IsCut;

        /// <summary>Its load remembers by itself that it fell.</summary>
        public void RestoreDone()
        {
            IsCut = true;
            Show();
        }

        void Show()
        {
            if (intactVisual != null)
                intactVisual.SetActive(!IsCut);
            if (blocker != null)
                blocker.enabled = !IsCut;
        }

        void PlayCut()
        {
            var feedback = Combat.CombatFeedback.Instance;
            if (feedback == null)
                return;
            feedback.PlayImpact(AimPoint, Vector2.zero, new Color(0.55f, 0.95f, 1f), 14);
            if (cutClip != null)
                feedback.PlaySfx(cutClip, 0.8f, 1.2f);
        }

        /// <summary>Does this collider belong to something still uncut? Returns it if so.</summary>
        public static CuttableObject FindIntact(Collider collider)
        {
            CuttableObject cuttable = collider != null ? collider.GetComponentInParent<CuttableObject>() : null;
            return cuttable != null && !cuttable.IsCut ? cuttable : null;
        }
    }
}
