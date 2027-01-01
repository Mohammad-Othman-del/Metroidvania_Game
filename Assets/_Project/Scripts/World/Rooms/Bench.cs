using System;
using Metroidvania.Combat;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// Rest here (Interact): heals both players, saves the game, and makes this the place they come back to (GDD section 6).
    /// Its lamp is lit while it is that place. Online a client's rest is a request; the host heals and saves.
    /// Needs a trigger collider on this object: the area from which it can be used.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class Bench : MonoBehaviour, IInteractable, INetworkedGate
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("This bench's name in its room. Save files use it, so don't change it once players have saves.")]
        [SerializeField] string id = "bench";
        [Tooltip("Where players come back.")]
        [SerializeField] Transform standPoint;
        [SerializeField] Renderer lamp;
        [SerializeField] Color offColor = new(0.25f, 0.3f, 0.32f);
        [SerializeField] Color onColor = new(0.55f, 1f, 0.75f);
        [SerializeField] AudioClip restClip;

        MaterialPropertyBlock block;
        PlayerController user;
        int rests;
        bool lit;

        public string Id => id;
        public Vector3 StandPoint => standPoint != null ? standPoint.position : transform.position;
        public string Prompt => "REST";

        /// <summary>Someone rested, on every machine: (saved?). For the HUD's message.</summary>
        public static event Action<bool> Rested;

        void Awake()
        {
            block = new MaterialPropertyBlock();
            Show(WorldProgress.Bench == id && WorldProgress.BenchRoom == gameObject.scene.name);
        }

        void OnDisable() => LetGo();

        void OnTriggerStay(Collider other)
        {
            var player = other.GetComponentInParent<PlayerController>();
            if (player == null || !player.isActiveAndEnabled || player == user)
                return; // only on the machine that controls them
            LetGo();
            user = player;
            user.Nearby = this;
        }

        void OnTriggerExit(Collider other)
        {
            if (user != null && other.GetComponentInParent<PlayerController>() == user)
                LetGo();
        }

        void LetGo()
        {
            if (user != null && ReferenceEquals(user.Nearby, this))
                user.Nearby = null;
            user = null;
        }

        public void Interact(PlayerController player)
        {
            if (!GateNetwork.TryForward(this, 0))
                Rest();
        }

        /// <summary>Host or offline: heal, save, and light the lamp.</summary>
        void Rest()
        {
            if (RoomManager.Instance == null)
                return;
            bool saved = RoomManager.Instance.RestAt(this);
            rests++;
            Show(true);
            PlayRest(saved);
            NetworkStateChanged?.Invoke();
        }

        void PlayRest(bool saved)
        {
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback == null)
                return; // the room is just being loaded: nobody rested now
            feedback.PlayImpact(StandPoint + Vector3.up, Vector2.up, onColor, 16);
            feedback.PlaySfx(restClip, 0.7f, 0.8f);
            Rested?.Invoke(saved);
        }

        void Show(bool on)
        {
            lit = on;
            if (lamp == null)
                return;
            block.SetColor(BaseColorId, on ? onColor : offColor);
            lamp.SetPropertyBlock(block);
        }

        // ------------------------------------------------------------------ online

        // How often someone rested, and in the last bit whether the lamp is lit.
        public int NetworkState => (rests << 1) | (lit ? 1 : 0);
        public double NetworkTime => 0d;
        public event Action NetworkStateChanged;

        public void ApplyNetworkState(int state, double time)
        {
            Show((state & 1) == 1);
            if (state >> 1 == rests)
                return;
            rests = state >> 1;
            PlayRest(saved: true);
        }

        public void PerformNetworkAction(int action) => Rest();
    }
}
