using System;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using ScheduleI.Core;

namespace ScheduleI.Player
{
    public enum VehicleMountMode
    {
        OnFoot = 0,
        Skateboard = 1,
        Scooter = 2
    }

    /// <summary>
    /// CharacterController-based First-Person Controller with:
    /// - WASD movement, Mouse Look, Sprint, Crouch, Jump (New Input System + Legacy fallback)
    /// - Automatic 40% movement slowdown (0.6x) when IsHoldingPhone is true
    /// - Skateboard / Scooter mount speed mode toggle
    /// - Raycast IInteractable detector with highlight + tap E / hold E radial progress ring
    /// - Subtle camera zoom helper for NPC doorstep conversations
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class FPSController : MonoBehaviour
    {
        public static FPSController Instance { get; private set; }

        [Header("References")]
        public Camera playerCamera;
        public FPSArmsController armsController;
        public InventorySystem inventorySystem;

        [Header("Movement Speeds")]
        public float walkSpeed = 4.5f;
        public float sprintSpeed = 7.2f;
        public float crouchSpeed = 2.4f;
        public float skateboardSpeed = 9.5f;
        public float scooterSpeed = 12.5f;
        [Range(0.2f, 1f)]
        public float phoneMoveSpeedMultiplier = 0.6f; // 40% slower while holding phone

        [Header("Jump & Gravity")]
        public float jumpHeight = 1.2f;
        public float gravity = -19.62f;

        [Header("Crouch")]
        public float standingHeight = 1.8f;
        public float crouchHeight = 1.15f;
        public float standingCameraY = 1.6f;
        public float crouchCameraY = 1.0f;
        public float crouchLerpSpeed = 10f;

        [Header("Mouse Look")]
        public float mouseSensitivity = 2.0f;
        public float minPitch = -80f;
        public float maxPitch = 80f;
        public bool lockCursorOnStart = true;

        [Header("Camera Zoom")]
        public float defaultFov = 70f;
        public float zoomFov = 48f;
        public float fovLerpSpeed = 8f;

        [Header("Interaction Raycast")]
        public float interactDistance = 3.2f;
        public LayerMask interactLayerMask = ~0;

        [Header("HUD Overlay")]
        public bool showBuiltinHud = true;

        // Public runtime state
        public bool IsHoldingPhone { get; private set; }
        public VehicleMountMode MountMode { get; private set; } = VehicleMountMode.OnFoot;
        public bool IsCrouching { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool IsGrounded => _controller != null && _controller.isGrounded;
        public bool IsInputLocked { get; private set; }
        public IInteractable CurrentInteractable { get; private set; }
        public float HoldInteractProgress { get; private set; }

        public event Action<bool> OnPhoneHoldChanged;
        public event Action<VehicleMountMode> OnMountModeChanged;
        public event Action<IInteractable> OnInteractableChanged;

        private CharacterController _controller;
        private Vector3 _velocity;
        private float _pitch;
        private float _targetFov;
        private bool _isHoldingInteract;
        private float _holdTimer;
        private bool _holdTriggered;
        private string _statusToast;
        private float _statusToastTimer;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            _controller = GetComponent<CharacterController>();
            if (playerCamera == null)
                playerCamera = GetComponentInChildren<Camera>();
            if (armsController == null)
                armsController = GetComponentInChildren<FPSArmsController>();
            if (inventorySystem == null)
                inventorySystem = GetComponent<InventorySystem>();

            if (playerCamera != null)
            {
                defaultFov = playerCamera.fieldOfView;
                _targetFov = defaultFov;
            }
            else
            {
                _targetFov = defaultFov;
            }
        }

        private void Start()
        {
            if (lockCursorOnStart)
                SetCursorLocked(true);
        }

        private void Update()
        {
            if (_statusToastTimer > 0f)
                _statusToastTimer -= Time.deltaTime;

            UpdateCameraFov();

            if (IsInputLocked)
            {
                ClearInteractableHighlight();
                return;
            }

            HandleUtilityHotkeys();
            HandleMouseLook();
            HandleMovement();
            HandleInteractionRaycast();
        }

        // ======================== PUBLIC API ========================

        public void SetHoldingPhone(bool holding)
        {
            if (IsHoldingPhone == holding) return;
            IsHoldingPhone = holding;
            if (armsController != null)
            {
                if (holding) armsController.TriggerRaisePhone();
                else armsController.TriggerLowerPhone();
            }
            OnPhoneHoldChanged?.Invoke(holding);
        }

        public void SetVehicleMountMode(VehicleMountMode mode)
        {
            if (MountMode == mode) return;
            MountMode = mode;
            if (mode != VehicleMountMode.OnFoot)
                IsCrouching = false;

            string label = mode == VehicleMountMode.OnFoot ? "Đi bộ"
                : mode == VehicleMountMode.Skateboard ? "Ván trượt (Skateboard)"
                : "Xe điện (Scooter)";
            ShowToast($"Chế độ di chuyển: {label}", 2f);
            OnMountModeChanged?.Invoke(mode);
        }

        public void ToggleVehicleMountMode()
        {
            int next = ((int)MountMode + 1) % 3;
            SetVehicleMountMode((VehicleMountMode)next);
        }

        public void SetInputLocked(bool locked, bool unlockCursor = true)
        {
            IsInputLocked = locked;
            if (locked && unlockCursor)
                SetCursorLocked(false);
            else if (!locked)
                SetCursorLocked(true);
        }

        public void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        public void SetCameraZoom(bool active, float customZoomFov = -1f)
        {
            if (active)
                _targetFov = customZoomFov > 0f ? customZoomFov : zoomFov;
            else
                _targetFov = defaultFov;
        }

        public void ShowToast(string message, float duration = 2.5f)
        {
            _statusToast = message;
            _statusToastTimer = duration;
        }

        public float GetCurrentMoveSpeed()
        {
            float baseSpeed;
            switch (MountMode)
            {
                case VehicleMountMode.Skateboard:
                    baseSpeed = IsSprinting ? skateboardSpeed * 1.15f : skateboardSpeed;
                    break;
                case VehicleMountMode.Scooter:
                    baseSpeed = IsSprinting ? scooterSpeed * 1.15f : scooterSpeed;
                    break;
                default:
                    if (IsCrouching) baseSpeed = crouchSpeed;
                    else if (IsSprinting) baseSpeed = sprintSpeed;
                    else baseSpeed = walkSpeed;
                    break;
            }

            if (IsHoldingPhone)
                baseSpeed *= phoneMoveSpeedMultiplier;

            return baseSpeed;
        }

        // ======================== MOVEMENT & LOOK ========================

        private void HandleUtilityHotkeys()
        {
            if (GetKeyDownV())
                ToggleVehicleMountMode();
        }

        private void HandleMouseLook()
        {
            if (Cursor.lockState != CursorLockMode.Locked) return;

            Vector2 look = ReadLookDelta();
            float yaw = look.x * mouseSensitivity;
            float pitchDelta = look.y * mouseSensitivity;

            transform.Rotate(Vector3.up * yaw);
            _pitch = Mathf.Clamp(_pitch - pitchDelta, minPitch, maxPitch);

            if (playerCamera != null)
                playerCamera.transform.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }

        private void HandleMovement()
        {
            Vector2 moveInput = ReadMoveInput();
            bool sprintHeld = ReadSprintHeld();
            bool crouchHeld = ReadCrouchHeld();
            bool jumpPressed = ReadJumpDown();

            IsCrouching = crouchHeld && MountMode == VehicleMountMode.OnFoot;
            IsSprinting = sprintHeld && !IsCrouching && moveInput.y > 0.1f;

            // Smooth crouch height
            float targetHeight = IsCrouching ? crouchHeight : standingHeight;
            _controller.height = Mathf.Lerp(_controller.height, targetHeight, Time.deltaTime * crouchLerpSpeed);
            _controller.center = new Vector3(0f, _controller.height * 0.5f, 0f);

            if (playerCamera != null)
            {
                Vector3 camPos = playerCamera.transform.localPosition;
                float targetCamY = IsCrouching ? crouchCameraY : standingCameraY;
                camPos.y = Mathf.Lerp(camPos.y, targetCamY, Time.deltaTime * crouchLerpSpeed);
                playerCamera.transform.localPosition = camPos;
            }

            Vector3 moveDir = (transform.right * moveInput.x + transform.forward * moveInput.y);
            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

            float speed = GetCurrentMoveSpeed();
            Vector3 horizontalMove = moveDir * speed;

            if (_controller.isGrounded && _velocity.y < 0f)
                _velocity.y = -2f;

            if (jumpPressed && _controller.isGrounded && !IsCrouching)
                _velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);

            _velocity.y += gravity * Time.deltaTime;

            Vector3 totalMove = horizontalMove + Vector3.up * _velocity.y;
            _controller.Move(totalMove * Time.deltaTime);
        }

        private void UpdateCameraFov()
        {
            if (playerCamera == null) return;
            if (Mathf.Abs(playerCamera.fieldOfView - _targetFov) > 0.05f)
            {
                playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, _targetFov, Time.deltaTime * fovLerpSpeed);
            }
        }

        // ======================== INTERACTION RAYCAST ========================

        private void HandleInteractionRaycast()
        {
            IInteractable hitInteractable = null;
            if (playerCamera != null)
            {
                Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
                if (Physics.Raycast(ray, out RaycastHit hit, interactDistance, interactLayerMask, QueryTriggerInteraction.Collide))
                {
                    hitInteractable = hit.collider.GetComponentInParent<IInteractable>();
                }
            }

            if (hitInteractable != CurrentInteractable)
            {
                if (CurrentInteractable != null)
                    CurrentInteractable.SetHighlighted(false);

                CurrentInteractable = hitInteractable;
                ResetHoldState();

                if (CurrentInteractable != null)
                    CurrentInteractable.SetHighlighted(true);

                OnInteractableChanged?.Invoke(CurrentInteractable);
            }

            if (CurrentInteractable == null) return;

            bool interactDown = ReadInteractDown();
            bool interactHeld = ReadInteractHeld();

            if (!CurrentInteractable.RequiresHold)
            {
                HoldInteractProgress = 0f;
                if (interactDown)
                {
                    CurrentInteractable.Interact(gameObject);
                }
            }
            else
            {
                if (interactDown)
                {
                    _isHoldingInteract = true;
                    _holdTimer = 0f;
                    _holdTriggered = false;
                }

                if (_isHoldingInteract && interactHeld && !_holdTriggered)
                {
                    float duration = Mathf.Max(0.15f, CurrentInteractable.HoldDuration);
                    _holdTimer += Time.deltaTime;
                    HoldInteractProgress = Mathf.Clamp01(_holdTimer / duration);

                    if (_holdTimer >= duration)
                    {
                        _holdTriggered = true;
                        HoldInteractProgress = 1f;
                        CurrentInteractable.Interact(gameObject);
                        ResetHoldState();
                    }
                }
                else if (!interactHeld)
                {
                    ResetHoldState();
                }
            }
        }

        private void ResetHoldState()
        {
            _isHoldingInteract = false;
            _holdTimer = 0f;
            _holdTriggered = false;
            HoldInteractProgress = 0f;
        }

        private void ClearInteractableHighlight()
        {
            if (CurrentInteractable != null)
            {
                CurrentInteractable.SetHighlighted(false);
                CurrentInteractable = null;
                OnInteractableChanged?.Invoke(null);
            }
            ResetHoldState();
        }

        // ======================== INPUT ABSTRACTION ========================

        private Vector2 ReadMoveInput()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                float x = 0f;
                float y = 0f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) y -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) y += 1f;
                return new Vector2(x, y);
            }
            return Vector2.zero;
#else
            return new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
#endif
        }

        private Vector2 ReadLookDelta()
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 delta = mouse.delta.ReadValue();
                return delta * 0.1f;
            }
            return Vector2.zero;
#else
            return new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y"));
#endif
        }

        private bool ReadSprintHeld()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            return kb != null && kb.leftShiftKey.isPressed;
#else
            return Input.GetKey(KeyCode.LeftShift);
#endif
        }

        private bool ReadCrouchHeld()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            return kb != null && (kb.leftCtrlKey.isPressed || kb.cKey.isPressed);
#else
            return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
#endif
        }

        private bool ReadJumpDown()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            return kb != null && kb.spaceKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Space);
#endif
        }

        private bool ReadInteractDown()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            return kb != null && kb.eKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.E);
#endif
        }

        private bool ReadInteractHeld()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            return kb != null && kb.eKey.isPressed;
#else
            return Input.GetKey(KeyCode.E);
#endif
        }

        private bool GetKeyDownV()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            return kb != null && kb.vKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.V);
#endif
        }

        // ======================== BUILT-IN HUD (CROSSHAIR & HOLD RING) ========================

        private void OnGUI()
        {
            if (!showBuiltinHud) return;

            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;

            // Crosshair dot
            if (!IsInputLocked)
            {
                GUI.color = CurrentInteractable != null ? new Color(1f, 0.85f, 0.25f, 0.95f) : new Color(1f, 1f, 1f, 0.75f);
                GUI.Box(new Rect(cx - 3f, cy - 3f, 6f, 6f), GUIContent.none);
                GUI.color = Color.white;
            }

            // Interaction prompt & hold radial progress bar
            if (!IsInputLocked && CurrentInteractable != null)
            {
                string prompt = CurrentInteractable.InteractionPrompt;
                if (!string.IsNullOrEmpty(prompt))
                {
                    GUIStyle style = new GUIStyle(GUI.skin.box)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        fontSize = 14,
                        fontStyle = FontStyle.Bold,
                        wordWrap = true
                    };
                    Rect promptRect = new Rect(cx - 210f, cy + 28f, 420f, 36f);
                    GUI.Box(promptRect, prompt, style);
                }

                if (CurrentInteractable.RequiresHold && HoldInteractProgress > 0.01f)
                {
                    DrawHoldProgressRing(cx, cy, 24f, HoldInteractProgress);
                }
            }

            // Bottom-left compact status strip (Mount mode + Phone slowdown)
            string mountText = MountMode == VehicleMountMode.OnFoot ? "On Foot"
                : MountMode == VehicleMountMode.Skateboard ? "Skateboard"
                : "Scooter";
            string phoneTag = IsHoldingPhone ? " | Phone Active (-40% Speed)" : "";
            GUI.Box(new Rect(14f, Screen.height - 40f, 320f, 26f), $"[V] {mountText}{phoneTag}");

            // Toast notification
            if (_statusToastTimer > 0f && !string.IsNullOrEmpty(_statusToast))
            {
                GUI.Box(new Rect(cx - 200f, Screen.height - 92f, 400f, 30f), _statusToast);
            }
        }

        private void DrawHoldProgressRing(float cx, float cy, float radius, float progress)
        {
            int segments = 24;
            int filled = Mathf.RoundToInt(segments * Mathf.Clamp01(progress));
            for (int i = 0; i < segments; i++)
            {
                float angle = (-90f + (360f / segments) * i) * Mathf.Deg2Rad;
                float px = cx + Mathf.Cos(angle) * radius;
                float py = cy + Mathf.Sin(angle) * radius;
                GUI.color = i < filled ? new Color(0.25f, 0.95f, 0.55f, 0.95f) : new Color(0.2f, 0.2f, 0.2f, 0.5f);
                GUI.Box(new Rect(px - 3f, py - 3f, 6f, 6f), GUIContent.none);
            }
            GUI.color = Color.white;
        }
    }
}
