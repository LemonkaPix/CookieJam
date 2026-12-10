using UnityEngine;
using UnityEngine.InputSystem;
using Template25D.Environment;
using Template25D.Rendering;

namespace Template25D.Character
{
    /// <summary>
    /// Complete 8-directional 2.5D Player Controller in 3D Voxel space.
    /// Uses Unity's Input System + CharacterController to climb 0.5u voxel stairs, jump 1.0u voxel cliffs,
    /// bend interactive foliage via ShaderGlobalController, and attack/interact with world props (e.g. torches & bushes).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController25D : MonoBehaviour
    {
        [Header("Movement & Voxel Climbing")]
        public float walkSpeed = 3.6f;
        public float runSpeed = 6.0f;
        public float acceleration = 28f;
        public float jumpHeight = 1.35f;
        public float gravity = -24f;

        [Header("Combat & Interaction")]
        public float attackRange = 1.15f;
        public float attackRadius = 0.75f;
        public float punchDuration = 0.36f;
        public float interactDuration = 0.35f;

        [Header("Visual & Particle References")]
        public CharacterSpriteAnimator25D spriteAnimator;
        public ParticleSystem footstepDustParticles;
        public ParticleSystem punchSparkParticles;
        public InputActionAsset inputActions;

        private CharacterController _controller;
        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private float _coyoteTimer;
        private float _stepDustTimer;

        private InputAction _moveAction;
        private InputAction _sprintAction;
        private InputAction _jumpAction;
        private InputAction _attackAction;
        private InputAction _interactAction;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (spriteAnimator == null)
                spriteAnimator = GetComponentInChildren<CharacterSpriteAnimator25D>();

            BindInputActions();
        }

        private void OnEnable()
        {
            if (inputActions != null)
                inputActions.Enable();
        }

        private void BindInputActions()
        {
            if (inputActions == null)
                return;

            var playerMap = inputActions.FindActionMap("Player", false);
            if (playerMap == null)
                return;

            _moveAction = playerMap.FindAction("Move", false);
            _sprintAction = playerMap.FindAction("Sprint", false);
            _jumpAction = playerMap.FindAction("Jump", false);
            _attackAction = playerMap.FindAction("Attack", false);
            _interactAction = playerMap.FindAction("Interact", false);
        }

        private void Update()
        {
            ReadInputs(out Vector2 moveInput, out bool isSprinting, out bool jumpPressed, out bool attackPressed, out bool interactPressed);

            bool grounded = _controller.isGrounded;
            if (grounded)
            {
                _coyoteTimer = 0.12f;
                if (_verticalVelocity < -2f)
                    _verticalVelocity = -2f;
            }
            else
            {
                _coyoteTimer -= Time.deltaTime;
            }

            // Action triggers (Punch / Interact)
            if (attackPressed && (spriteAnimator == null || !spriteAnimator.IsActionLocked))
            {
                PerformAttack();
            }
            else if (interactPressed && grounded && (spriteAnimator == null || !spriteAnimator.IsActionLocked))
            {
                PerformInteract();
            }

            // Jump across 1.0u voxel cliffs
            if (jumpPressed && _coyoteTimer > 0f)
            {
                _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                _coyoteTimer = 0f;
                grounded = false;
                if (footstepDustParticles != null)
                    footstepDustParticles.Emit(6);
            }

            _verticalVelocity += gravity * Time.deltaTime;

            // Camera-relative planar movement
            Transform camTr = Camera.main != null ? Camera.main.transform : null;
            Vector3 fwd = camTr != null ? Vector3.ProjectOnPlane(camTr.forward, Vector3.up).normalized : Vector3.forward;
            Vector3 right = camTr != null ? Vector3.ProjectOnPlane(camTr.right, Vector3.up).normalized : Vector3.right;

            float targetSpeed = (spriteAnimator != null && spriteAnimator.IsActionLocked && grounded)
                ? 0f
                : (isSprinting ? runSpeed : walkSpeed);

            Vector3 desiredHorizontal = (right * moveInput.x + fwd * moveInput.y) * targetSpeed;
            _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, desiredHorizontal, acceleration * Time.deltaTime);

            Vector3 motion = (_horizontalVelocity + Vector3.up * _verticalVelocity) * Time.deltaTime;
            _controller.Move(motion);

            // Update 8-directional sprite animation
            if (spriteAnimator != null)
            {
                spriteAnimator.SetLocomotion(moveInput, isSprinting, _controller.isGrounded);
            }

            // Footstep pixel dust particles
            if (_controller.isGrounded && _horizontalVelocity.sqrMagnitude > 0.4f && footstepDustParticles != null)
            {
                _stepDustTimer -= Time.deltaTime * (isSprinting ? 1.5f : 1f);
                if (_stepDustTimer <= 0f)
                {
                    _stepDustTimer = 0.24f;
                    footstepDustParticles.Emit(2);
                }
            }
        }

        private void PerformAttack()
        {
            if (spriteAnimator != null)
                spriteAnimator.TriggerOneShotAction(CharacterAnimAction.Punch, punchDuration);

            if (ShaderGlobalController.Instance != null)
                ShaderGlobalController.Instance.TriggerBendPulse(1.35f);

            Transform camTr = Camera.main != null ? Camera.main.transform : null;
            Facing8 facing = spriteAnimator != null ? spriteAnimator.CurrentFacing : Facing8.Down;
            Vector3 attackDir = SpriteDirection8.ToWorldForward(facing, camTr);
            Vector3 hitCenter = transform.position + Vector3.up * 0.6f + attackDir * attackRange;

            if (punchSparkParticles != null)
            {
                punchSparkParticles.transform.position = hitCenter;
                punchSparkParticles.Emit(14);
            }

            Collider[] hits = Physics.OverlapSphere(hitCenter, attackRadius);
            foreach (Collider col in hits)
            {
                if (col.gameObject == gameObject) continue;
                var hittable = col.GetComponentInParent<IHittable25D>();
                if (hittable != null)
                {
                    hittable.OnHit25D(transform.position, attackDir);
                }
            }
        }

        private void PerformInteract()
        {
            if (spriteAnimator != null)
                spriteAnimator.TriggerOneShotAction(CharacterAnimAction.Interact, interactDuration);

            if (ShaderGlobalController.Instance != null)
                ShaderGlobalController.Instance.TriggerBendPulse(0.8f);

            Transform camTr = Camera.main != null ? Camera.main.transform : null;
            Facing8 facing = spriteAnimator != null ? spriteAnimator.CurrentFacing : Facing8.Down;
            Vector3 dir = SpriteDirection8.ToWorldForward(facing, camTr);
            Vector3 center = transform.position + Vector3.up * 0.6f + dir * attackRange;

            Collider[] hits = Physics.OverlapSphere(center, attackRadius);
            foreach (Collider col in hits)
            {
                if (col.gameObject == gameObject) continue;
                var hittable = col.GetComponentInParent<IHittable25D>();
                if (hittable != null)
                {
                    hittable.OnHit25D(transform.position, dir);
                }
            }
        }

        private void ReadInputs(
            out Vector2 move,
            out bool sprint,
            out bool jumpPressed,
            out bool attackPressed,
            out bool interactPressed)
        {
            move = Vector2.zero;
            sprint = false;
            jumpPressed = false;
            attackPressed = false;
            interactPressed = false;

            if (_moveAction != null)
            {
                move = _moveAction.ReadValue<Vector2>();
                sprint = _sprintAction != null && _sprintAction.IsPressed();
                jumpPressed = _jumpAction != null && _jumpAction.WasPressedThisFrame();
                attackPressed = _attackAction != null && _attackAction.WasPressedThisFrame();
                interactPressed = _interactAction != null && _interactAction.WasPressedThisFrame();
            }

            // Direct Keyboard/Mouse fallback so prefabs work even without InputActionAsset assigned
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (move.sqrMagnitude < 0.001f)
                {
                    float x = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) -
                              (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
                    float y = (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f) -
                              (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f);
                    move = Vector2.ClampMagnitude(new Vector2(x, y), 1f);
                }
                sprint |= kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                jumpPressed |= kb.spaceKey.wasPressedThisFrame;
                attackPressed |= kb.jKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame;
                interactPressed |= kb.eKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame;
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                attackPressed |= mouse.leftButton.wasPressedThisFrame;
            }
        }
    }
}
