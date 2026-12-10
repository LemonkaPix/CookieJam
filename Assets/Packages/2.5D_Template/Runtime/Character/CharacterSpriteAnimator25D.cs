using UnityEngine;

namespace Template25D.Character
{
    public enum CharacterAnimAction
    {
        Idle = 0,
        Walk = 1,
        Run = 2,
        Jump = 3,
        Punch = 4,
        Interact = 5,
        Hit = 6
    }

    /// <summary>
    /// Drives the Unity Animator (built from Eris Esra's Character Template 4.2 sprite sheets)
    /// using 1D Directional BlendTrees (DirRow 0..4) + SpriteRenderer.flipX for crisp 8-directional 2.5D animation.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer), typeof(Animator))]
    public class CharacterSpriteAnimator25D : MonoBehaviour
    {
        [Header("References")]
        public SpriteRenderer spriteRenderer;
        public Animator animator;

        [Header("Current State (Read-Only)")]
        [SerializeField] private Facing8 currentFacing = Facing8.Down;
        [SerializeField] private CharacterAnimAction currentAction = CharacterAnimAction.Idle;

        private static readonly int DirRowHash = Animator.StringToHash("DirRow");
        private static readonly int MoveTierHash = Animator.StringToHash("MoveTier");
        private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");

        private static readonly int StateIdleHash = Animator.StringToHash("Idle");
        private static readonly int StateWalkHash = Animator.StringToHash("Walk");
        private static readonly int StateRunHash = Animator.StringToHash("Run");
        private static readonly int StateJumpHash = Animator.StringToHash("Jump");
        private static readonly int StatePunchHash = Animator.StringToHash("Punch");
        private static readonly int StateInteractHash = Animator.StringToHash("Interact");
        private static readonly int StateHitHash = Animator.StringToHash("Hit");

        private float _actionLockTimer;

        public Facing8 CurrentFacing => currentFacing;
        public bool IsActionLocked => _actionLockTimer > 0f;

        private void Awake()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            if (animator == null) animator = GetComponent<Animator>();
            ApplyDirection(currentFacing);
        }

        private void Update()
        {
            if (_actionLockTimer > 0f)
            {
                _actionLockTimer -= Time.deltaTime;
            }
        }

        public void SetLocomotion(Vector2 planarMoveInput, bool isRunning, bool isGrounded)
        {
            if (planarMoveInput.sqrMagnitude > 0.01f && !IsActionLocked)
            {
                currentFacing = SpriteDirection8.FromPlanarInput(planarMoveInput, currentFacing);
            }

            ApplyDirection(currentFacing);

            if (animator == null || animator.runtimeAnimatorController == null)
                return;

            int moveTier = planarMoveInput.sqrMagnitude > 0.01f ? (isRunning ? 2 : 1) : 0;
            animator.SetInteger(MoveTierHash, moveTier);
            animator.SetBool(IsGroundedHash, isGrounded);

            if (IsActionLocked)
                return;

            CharacterAnimAction targetAction;
            if (!isGrounded)
                targetAction = CharacterAnimAction.Jump;
            else if (moveTier == 2)
                targetAction = CharacterAnimAction.Run;
            else if (moveTier == 1)
                targetAction = CharacterAnimAction.Walk;
            else
                targetAction = CharacterAnimAction.Idle;

            PlayAction(targetAction);
        }

        public void TriggerOneShotAction(CharacterAnimAction action, float lockDuration)
        {
            _actionLockTimer = lockDuration;
            ApplyDirection(currentFacing);
            PlayAction(action, forceRestart: true);
        }

        public void SetFacing(Facing8 facing)
        {
            currentFacing = facing;
            ApplyDirection(facing);
        }

        private void ApplyDirection(Facing8 facing)
        {
            SpriteDirection8.ToSheetRowAndFlip(facing, out int row, out bool flipX);
            if (spriteRenderer != null)
                spriteRenderer.flipX = flipX;

            if (animator != null && animator.runtimeAnimatorController != null)
                animator.SetFloat(DirRowHash, row);
        }

        private void PlayAction(CharacterAnimAction action, bool forceRestart = false)
        {
            if (!forceRestart && currentAction == action)
                return;

            currentAction = action;
            if (animator == null || animator.runtimeAnimatorController == null)
                return;

            int stateHash = action switch
            {
                CharacterAnimAction.Idle => StateIdleHash,
                CharacterAnimAction.Walk => StateWalkHash,
                CharacterAnimAction.Run => StateRunHash,
                CharacterAnimAction.Jump => StateJumpHash,
                CharacterAnimAction.Punch => StatePunchHash,
                CharacterAnimAction.Interact => StateInteractHash,
                CharacterAnimAction.Hit => StateHitHash,
                _ => StateIdleHash
            };

            animator.Play(stateHash, 0, forceRestart ? 0f : float.NegativeInfinity);
        }
    }
}
