using System;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A circuit socket that Spark's Power Surge switches on (GDD section 4: powers circuits at range).
    /// Doors, lifts and conveyors listen to it as an <see cref="ISwitch"/>. Needs a trigger collider so
    /// the bolt can find it without blocking players. Online, the host owns its state; a client's bolt
    /// asks the host, and timers run on the shared clock so every screen agrees.
    /// </summary>
    [DisallowMultipleComponent]
    public class PowerNode : MonoBehaviour, ISwitch, ISaveable
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public enum PowerMode
        {
            Timed,  // on for a while after each hit, then off again
            Toggle, // each hit flips it on or off
            Latch,  // stays on once powered
        }

        [SerializeField] PowerMode mode = PowerMode.Timed;
        [Tooltip("Timed mode: seconds it stays powered after a hit.")]
        [SerializeField, Min(0.1f)] float poweredTime = 4f;
        [Tooltip("Timed mode: it flickers this long before switching off, as a warning.")]
        [SerializeField, Min(0f)] float warningTime = 1f;

        [Header("Look")]
        [SerializeField] Renderer indicator;
        [SerializeField] Color offColor = new(0.2f, 0.24f, 0.32f);
        [SerializeField] Color onColor = new(0.45f, 0.95f, 1f);

        MaterialPropertyBlock block;
        double poweredUntil;
        bool lastShownOn;

        public bool IsPowered { get; private set; }

        /// <summary>Raised with the new state when the node switches on or off.</summary>
        public event Action<bool> PoweredChanged;

        bool ISwitch.IsOn => IsPowered;

        event Action<bool> ISwitch.Changed
        {
            add => PoweredChanged += value;
            remove => PoweredChanged -= value;
        }

        public event Action NetworkStateChanged;
        public int NetworkState => IsPowered ? 1 : 0;
        public double NetworkTime => poweredUntil;

        void Awake()
        {
            block = new MaterialPropertyBlock();
            ShowColor(false, force: true);
        }

        /// <summary>Called when a Power Surge bolt hits this node.</summary>
        public void ReceivePower()
        {
            if (GateNetwork.TryForward(this, 0))
                return; // a client: the host applies it and syncs the result

            switch (mode)
            {
                case PowerMode.Timed:
                    poweredUntil = DamageSystem.SharedTime + poweredTime;
                    SetPowered(true);
                    break;
                case PowerMode.Toggle:
                    SetPowered(!IsPowered);
                    break;
                case PowerMode.Latch:
                    SetPowered(true);
                    break;
            }
            NetworkStateChanged?.Invoke(); // also covers a re-hit that only extends the timer
        }

        public void PerformNetworkAction(int action) => ReceivePower();

        public void ApplyNetworkState(int state, double time)
        {
            poweredUntil = time;
            SetPowered(state == 1);
        }

        /// <summary>Only a node that stays on is remembered, not a timed one or one that can be switched off again.</summary>
        public bool IsDone => IsPowered && mode == PowerMode.Latch;
        public void RestoreDone() => SetPowered(true);

        void Update()
        {
            double now = DamageSystem.SharedTime;
            if (mode == PowerMode.Timed && IsPowered && now >= poweredUntil)
            {
                SetPowered(false);
                NetworkStateChanged?.Invoke();
            }

            // Flicker near the end so players know it's about to switch off.
            bool warning = mode == PowerMode.Timed && IsPowered && poweredUntil - now < warningTime;
            bool show = IsPowered && (!warning || Mathf.Repeat(Time.time * 8f, 1f) < 0.5f);
            ShowColor(show, force: false);
        }

        void SetPowered(bool powered)
        {
            if (powered == IsPowered)
                return;
            IsPowered = powered;
            PoweredChanged?.Invoke(powered);
        }

        void ShowColor(bool on, bool force)
        {
            if (indicator == null || (!force && on == lastShownOn))
                return;
            lastShownOn = on;
            block.SetColor(BaseColorId, on ? onColor : offColor);
            indicator.SetPropertyBlock(block);
        }

        /// <summary>Does this collider belong to a power node? Returns it if so.</summary>
        public static PowerNode Find(Collider collider) =>
            collider != null ? collider.GetComponentInParent<PowerNode>() : null;
    }
}
