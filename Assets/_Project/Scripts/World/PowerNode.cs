using System;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A circuit socket that Spark's Power Surge switches on (GDD section 4: powers circuits at range).
    /// Doors, lifts and conveyors listen to <see cref="PoweredChanged"/>. Needs a trigger collider so
    /// the bolt can find it without blocking players.
    /// (Phase 4's last task moves this state to the host so both players see the same thing.)
    /// </summary>
    [DisallowMultipleComponent]
    public class PowerNode : MonoBehaviour, ISwitch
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
        float poweredUntil;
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

        void Awake()
        {
            block = new MaterialPropertyBlock();
            ShowColor(false, force: true);
        }

        /// <summary>Called when a Power Surge bolt hits this node.</summary>
        public void ReceivePower()
        {
            switch (mode)
            {
                case PowerMode.Timed:
                    poweredUntil = Time.time + poweredTime;
                    SetPowered(true);
                    break;
                case PowerMode.Toggle:
                    SetPowered(!IsPowered);
                    break;
                case PowerMode.Latch:
                    SetPowered(true);
                    break;
            }
        }

        void Update()
        {
            if (mode == PowerMode.Timed && IsPowered && Time.time >= poweredUntil)
                SetPowered(false);

            // Flicker in the last second so players know it's about to switch off.
            bool warning = mode == PowerMode.Timed && IsPowered && poweredUntil - Time.time < warningTime;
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
