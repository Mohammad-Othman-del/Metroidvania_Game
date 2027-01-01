using UnityEngine;
using UnityEngine.InputSystem;

namespace Metroidvania.Input
{
    /// <summary>
    /// Reads keyboard and gamepad through the Input System's PlayerControls asset.
    /// Button presses are latched by callbacks, so a press is never lost even if the controller
    /// reads input less often than once per frame (for example from FixedUpdate).
    /// Whether up was held is also captured at the moment Attack is pressed (for the launcher, up + attack).
    /// </summary>
    [DisallowMultipleComponent]
    public class HumanInputProvider : MonoBehaviour, IInputProvider
    {
        [Tooltip("Input actions with a 'Player' map containing Move, Jump, Dodge, Attack, Heal, Ability, Ability2, Ability3 and Interact.")]
        [SerializeField] InputActionAsset actions;

        InputActionAsset instance;
        const float UpThreshold = 0.5f; // how far up the stick must be for "up held"

        InputAction move, jump, dodge, attack, heal, ability, ability2, ability3, interact;
        bool jumpPressed, dodgePressed, attackPressed, abilityPressed, ability2Pressed, ability3Pressed, interactPressed;
        bool upAtAttackPress;

        void Awake()
        {
            if (actions == null)
            {
                Debug.LogError($"{nameof(HumanInputProvider)} on '{name}' has no Input Actions asset assigned.", this);
                enabled = false;
                return;
            }

            // Work on a copy so two providers in one scene never share action state.
            instance = Instantiate(actions);
            InputActionMap map = instance.FindActionMap("Player", throwIfNotFound: true);
            move = map.FindAction("Move", throwIfNotFound: true);
            jump = map.FindAction("Jump", throwIfNotFound: true);
            dodge = map.FindAction("Dodge", throwIfNotFound: true);
            attack = map.FindAction("Attack", throwIfNotFound: true);
            heal = map.FindAction("Heal", throwIfNotFound: true);
            ability = map.FindAction("Ability", throwIfNotFound: true);
            ability2 = map.FindAction("Ability2", throwIfNotFound: true);
            ability3 = map.FindAction("Ability3", throwIfNotFound: true);
            interact = map.FindAction("Interact", throwIfNotFound: true);
        }

        void OnEnable()
        {
            if (instance == null)
                return;

            jump.performed += OnJump;
            dodge.performed += OnDodge;
            attack.performed += OnAttack;
            ability.performed += OnAbility;
            ability2.performed += OnAbility2;
            ability3.performed += OnAbility3;
            interact.performed += OnInteract;
            instance.Enable();
        }

        void OnDisable()
        {
            if (instance == null)
                return;

            jump.performed -= OnJump;
            dodge.performed -= OnDodge;
            attack.performed -= OnAttack;
            ability.performed -= OnAbility;
            ability2.performed -= OnAbility2;
            ability3.performed -= OnAbility3;
            interact.performed -= OnInteract;
            instance.Disable();
            ForgetPresses();
        }

        void ForgetPresses()
        {
            jumpPressed = dodgePressed = attackPressed = abilityPressed = ability2Pressed = ability3Pressed = interactPressed = false;
            upAtAttackPress = false;
        }

        void OnDestroy()
        {
            if (instance != null)
                Destroy(instance);
        }

        void OnJump(InputAction.CallbackContext _) => jumpPressed = true;
        void OnDodge(InputAction.CallbackContext _) => dodgePressed = true;
        void OnAttack(InputAction.CallbackContext _)
        {
            attackPressed = true;
            upAtAttackPress = move.ReadValue<Vector2>().y > UpThreshold; // up let go before the next read still counts
        }

        void OnAbility(InputAction.CallbackContext _) => abilityPressed = true;
        void OnAbility2(InputAction.CallbackContext _) => ability2Pressed = true;
        void OnAbility3(InputAction.CallbackContext _) => ability3Pressed = true;
        void OnInteract(InputAction.CallbackContext _) => interactPressed = true;

        public PlayerInputFrame ReadInput()
        {
            if (!isActiveAndEnabled)
                return default;
            if (InputBlock.Active) // the map, a menu or a black screen is in front
            {
                ForgetPresses();
                return default;
            }

            Vector2 moveValue = move.ReadValue<Vector2>();
            var frame = new PlayerInputFrame
            {
                Move = moveValue,
                JumpHeld = jump.IsPressed(),
                JumpPressed = jumpPressed,
                DodgePressed = dodgePressed,
                AttackPressed = attackPressed,
                UpHeld = moveValue.y > UpThreshold || (attackPressed && upAtAttackPress),
                HealHeld = heal.IsPressed(),
                AbilityPressed = abilityPressed,
                AbilityHeld = ability.IsPressed(),
                Ability2Pressed = ability2Pressed,
                Ability2Held = ability2.IsPressed(),
                Ability3Pressed = ability3Pressed,
                Ability3Held = ability3.IsPressed(),
                InteractPressed = interactPressed,
            };

            ForgetPresses();
            return frame;
        }

#if UNITY_EDITOR
        // Auto-fill the asset when the component is added in the editor.
        void Reset()
        {
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("PlayerControls t:InputActionAsset"))
            {
                actions = UnityEditor.AssetDatabase.LoadAssetAtPath<InputActionAsset>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (actions != null)
                    break;
            }
        }
#endif
    }
}
