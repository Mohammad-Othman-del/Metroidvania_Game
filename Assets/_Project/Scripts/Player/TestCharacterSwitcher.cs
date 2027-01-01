using Metroidvania.Input;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Metroidvania.Player
{
    /// <summary>
    /// Test-scene helper for comparing characters: keeps one of several player objects active and
    /// swaps to the next one in place (Tab, or the debug panel button). The camera follows along.
    /// Playing alone uses it too, until the AI companion takes the second character (Phase 7).
    /// </summary>
    public class TestCharacterSwitcher : MonoBehaviour
    {
        [Tooltip("Player objects already in the scene. The first one starts active, the rest inactive.")]
        [SerializeField] PlayerController[] characters;
        [Tooltip("Camera that should follow whichever character is active.")]
        [SerializeField] CinemachineCamera followCamera;

        int current;

        public PlayerController Current => characters != null && characters.Length > 0 ? characters[current] : null;
        public int Count => characters?.Length ?? 0;

        /// <summary>Makes one while playing: puts both characters in the world, and the first one is yours.</summary>
        public static TestCharacterSwitcher Create(Vector3 position, CinemachineCamera camera, params PlayerController[] prefabs)
        {
            var go = new GameObject("SoloPlayers");
            go.SetActive(false); // Awake waits until the characters are set
            var switcher = go.AddComponent<TestCharacterSwitcher>();
            switcher.followCamera = camera;
            switcher.characters = new PlayerController[prefabs.Length];
            for (int i = 0; i < prefabs.Length; i++)
            {
                switcher.characters[i] = Instantiate(prefabs[i], position, Quaternion.identity, go.transform);
                switcher.characters[i].name = prefabs[i].name;
            }
            go.SetActive(true);
            return switcher;
        }

        void Awake()
        {
            if (Count == 0)
            {
                enabled = false;
                return;
            }

            for (int i = 0; i < characters.Length; i++)
                characters[i].gameObject.SetActive(i == 0);
            current = 0;
            PointCamera(characters[0]);
        }

        void Update()
        {
            if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame && !InputBlock.Active)
                SwitchToNext();
        }

        public void SwitchToNext()
        {
            if (Count < 2)
                return;

            PlayerController from = characters[current];
            if (from.TryGetComponent(out PlayerLife life) && life.State != LifeState.Alive)
                return; // no slipping out of a respawn
            current = (current + 1) % characters.Length;
            PlayerController to = characters[current];

            Vector3 position = from.transform.position;
            from.gameObject.SetActive(false);
            to.gameObject.SetActive(true); // runs Awake on first activation, so Teleport is safe right after
            to.Teleport(position + Vector3.up * 0.05f);
            PointCamera(to);
        }

        void PointCamera(PlayerController player)
        {
            if (followCamera == null)
                return;
            var target = player.GetComponent<CameraFollowTarget>();
            followCamera.Follow = target != null && target.Target != null ? target.Target : player.transform;
        }
    }
}
