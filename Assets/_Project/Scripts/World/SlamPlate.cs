using System;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A heavy floor plate that only Forge's Ground Slam can press (GDD: Ground Slam opens plates).
    /// It is a switch, so a <see cref="PoweredDoor"/> can listen to it. Latches down by default.
    /// Online, the host owns whether it is pressed.
    /// </summary>
    [DisallowMultipleComponent]
    public class SlamPlate : MonoBehaviour, ISlamTarget, ISwitch, ISaveable
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("Stays pressed once slammed. Off: pops back up after Pressed Time.")]
        [SerializeField] bool latch = true;
        [SerializeField, Min(0.1f)] float pressedTime = 5f;
        [Tooltip("The part that sinks when pressed.")]
        [SerializeField] Transform plate;
        [SerializeField, Min(0f)] float pressDepth = 0.12f;
        [SerializeField] Renderer indicator;
        [SerializeField] Color offColor = new(0.5f, 0.42f, 0.32f);
        [SerializeField] Color onColor = new(1f, 0.75f, 0.3f);

        MaterialPropertyBlock block;
        Vector3 plateRest;
        double releaseAt = double.PositiveInfinity;

        public bool IsOn { get; private set; }
        public event Action<bool> Changed;

        public event Action NetworkStateChanged;
        public int NetworkState => IsOn ? 1 : 0;
        public double NetworkTime => releaseAt;

        void Awake()
        {
            block = new MaterialPropertyBlock();
            if (plate != null)
                plateRest = plate.localPosition;
            Show();
        }

        public void OnSlammed(GameObject slammer)
        {
            if (GateNetwork.TryForward(this, 0))
                return;
            releaseAt = latch ? double.PositiveInfinity : DamageSystem.SharedTime + pressedTime;
            SetOn(true);
            NetworkStateChanged?.Invoke();
        }

        public void PerformNetworkAction(int action) => OnSlammed(null);

        public void ApplyNetworkState(int state, double time)
        {
            releaseAt = time;
            SetOn(state == 1);
        }

        /// <summary>Only a plate that stays down is remembered.</summary>
        public bool IsDone => IsOn && latch;
        public void RestoreDone() => SetOn(true);

        void Update()
        {
            if (IsOn && DamageSystem.IsAuthority && DamageSystem.SharedTime >= releaseAt)
            {
                releaseAt = double.PositiveInfinity;
                SetOn(false);
                NetworkStateChanged?.Invoke();
            }
        }

        void SetOn(bool on)
        {
            if (on == IsOn)
                return;
            IsOn = on;
            Show();
            Changed?.Invoke(on);
        }

        void Show()
        {
            if (plate != null)
                plate.localPosition = plateRest + (IsOn ? Vector3.down * pressDepth : Vector3.zero);
            if (indicator != null)
            {
                block.SetColor(BaseColorId, IsOn ? onColor : offColor);
                indicator.SetPropertyBlock(block);
            }
        }
    }
}
