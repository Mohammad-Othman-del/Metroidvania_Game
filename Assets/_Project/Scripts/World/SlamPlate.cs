using System;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A heavy floor plate that only Forge's Ground Slam can press (GDD: Ground Slam opens plates).
    /// It is a switch, so a <see cref="PoweredDoor"/> can listen to it. Latches down by default.
    /// </summary>
    [DisallowMultipleComponent]
    public class SlamPlate : MonoBehaviour, ISlamTarget, ISwitch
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
        float releaseAt = float.PositiveInfinity;

        public bool IsOn { get; private set; }
        public event Action<bool> Changed;

        void Awake()
        {
            block = new MaterialPropertyBlock();
            if (plate != null)
                plateRest = plate.localPosition;
            Show();
        }

        public void OnSlammed(GameObject slammer)
        {
            if (!latch)
                releaseAt = Time.time + pressedTime;
            SetOn(true);
        }

        void Update()
        {
            if (IsOn && Time.time >= releaseAt)
            {
                releaseAt = float.PositiveInfinity;
                SetOn(false);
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
