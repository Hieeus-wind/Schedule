using System;
using UnityEngine;
using ScheduleI.Player;

namespace ScheduleI.V5.Movement
{
    /// <summary>
    /// Authoritative V4.1 movement mode state.
    /// Off-vehicle is always OnFoot; vehicles transition into MountedStanding, MountedSeated, Driver, or Passenger.
    /// </summary>
    public enum MovementMode
    {
        OnFoot = 0,
        MountedStanding = 1,
        MountedSeated = 2,
        Driver = 3,
        Passenger = 4
    }

    /// <summary>
    /// On-foot locomotion stance under the V4.1 Golden Speed Rule.
    /// </summary>
    public enum OnFootStance
    {
        Walk = 0,
        Sprint = 1,
        Crouch = 2
    }

    /// <summary>
    /// Enforces the V4.1 Golden Speed Rule:
    /// - Walk = 3.8 m/s, Sprint = 6.2 m/s, Crouch = 1.9 m/s.
    /// - Off-vehicle horizontal speed is HARD-CLAMPED to <= 6.5 m/s under ALL conditions
    ///   (even Sprint + speed effects + food + perks).
    /// - Holding skateboard/scooter/vehicle keys in the hotbar grants 0 speed bonus.
    /// - Mounting a vehicle disables FPSController & CharacterController so movement is driven
    ///   exclusively by VehicleControllerV5 (zero speed stacking).
    /// - Dismounting immediately resets player speed to Walk (3.8 m/s).
    /// </summary>
    public class MovementModeStateMachine : MonoBehaviour
    {
        public const float WalkSpeedMs = 3.8f;
        public const float SprintSpeedMs = 6.2f;
        public const float CrouchSpeedMs = 1.9f;
        public const float OffVehicleMaxSpeedMs = 6.5f;
        public const float TwoHandCarryMultiplier = 0.8f;
        public const float PhoneHoldMultiplier = 0.6f;

        [Header("Runtime State")]
        [SerializeField] private MovementMode currentMode = MovementMode.OnFoot;
        [SerializeField] private OnFootStance currentStance = OnFootStance.Walk;
        [SerializeField] private float currentSpeedMs = WalkSpeedMs;

        private FPSController _fpsController;
        private CharacterController _characterController;

        public MovementMode CurrentMode => currentMode;
        public OnFootStance CurrentStance => currentStance;
        public float CurrentSpeedMs => currentSpeedMs;
        public bool IsMounted => currentMode != MovementMode.OnFoot;
        public bool PlayerControllerDisabled { get; private set; }
        public VehicleControllerV5 ActiveVehicle { get; private set; }
        public int ActiveSeatIndex { get; private set; } = -1;

        public bool IsTwoHandCarrying { get; private set; }
        public bool IsHoldingPhone { get; private set; }
        public float SpeedEffectBonus { get; private set; }
        public float FoodSpeedBonus { get; private set; }
        public float PerkSpeedBonus { get; private set; }

        public event Action<MovementMode, MovementMode> OnModeChanged;
        public event Action<OnFootStance> OnStanceChanged;
        public event Action<float> OnSpeedChanged;

        private void Awake()
        {
            CacheControllers();
            ApplyGoldenWalkSpeedsToFpsController();
            currentMode = MovementMode.OnFoot;
            currentStance = OnFootStance.Walk;
            currentSpeedMs = WalkSpeedMs;
            PlayerControllerDisabled = false;
        }

        private void CacheControllers()
        {
            if (_fpsController == null)
                _fpsController = GetComponent<FPSController>();
            if (_characterController == null)
                _characterController = GetComponent<CharacterController>();
        }

        private void ApplyGoldenWalkSpeedsToFpsController()
        {
            if (_fpsController == null) return;
            _fpsController.walkSpeed = WalkSpeedMs;
            _fpsController.sprintSpeed = SprintSpeedMs;
            _fpsController.crouchSpeed = CrouchSpeedMs;
        }

        /// <summary>
        /// Computes the final off-vehicle horizontal speed in m/s.
        /// Holding skateboard, scooter, or vehicle keys in hotbar grants strictly 0 speed bonus.
        /// Result is hard-clamped to [0, 6.5] m/s under ALL conditions.
        /// </summary>
        public static float ComputeOffVehicleSpeed(
            OnFootStance stance,
            float speedEffectBonus = 0f,
            float foodBonus = 0f,
            float perkBonus = 0f,
            bool holdingVehicleItemInHotbar = false,
            bool isTwoHandCarrying = false,
            bool isHoldingPhone = false)
        {
            float baseSpeed;
            switch (stance)
            {
                case OnFootStance.Crouch:
                    baseSpeed = CrouchSpeedMs;
                    break;
                case OnFootStance.Sprint:
                    baseSpeed = SprintSpeedMs;
                    break;
                default:
                    baseSpeed = WalkSpeedMs;
                    break;
            }

            // V4.1 Golden Rule: hotbar ownership of skateboard/scooter/keys grants 0 speed bonus.
            float hotbarVehicleBonus = holdingVehicleItemInHotbar ? 0f : 0f;

            float combinedMultiplier = 1f + speedEffectBonus + foodBonus + perkBonus + hotbarVehicleBonus;
            if (combinedMultiplier < 0.1f)
                combinedMultiplier = 0.1f;

            float speed = baseSpeed * combinedMultiplier;

            if (isTwoHandCarrying)
                speed *= TwoHandCarryMultiplier;

            if (isHoldingPhone)
                speed *= PhoneHoldMultiplier;

            return Mathf.Clamp(speed, 0f, OffVehicleMaxSpeedMs);
        }

        /// <summary>
        /// Clamps any off-vehicle horizontal (XZ) velocity vector to <= 6.5 m/s while preserving vertical Y.
        /// </summary>
        public static Vector3 ClampOffVehicleHorizontalVelocity(Vector3 velocity)
        {
            Vector3 horizontal = new Vector3(velocity.x, 0f, velocity.z);
            float mag = horizontal.magnitude;
            if (mag > OffVehicleMaxSpeedMs)
            {
                horizontal = horizontal * (OffVehicleMaxSpeedMs / mag);
            }
            return new Vector3(horizontal.x, velocity.y, horizontal.z);
        }

        public void SetStance(OnFootStance stance)
        {
            if (IsMounted) return;
            currentStance = stance;
            RecalculateOffVehicleSpeed();
            OnStanceChanged?.Invoke(currentStance);
        }

        public void SetModifiers(
            float speedEffectBonus,
            float foodBonus,
            float perkBonus,
            bool isTwoHandCarrying,
            bool isHoldingPhone)
        {
            SpeedEffectBonus = speedEffectBonus;
            FoodSpeedBonus = foodBonus;
            PerkSpeedBonus = perkBonus;
            IsTwoHandCarrying = isTwoHandCarrying;
            IsHoldingPhone = isHoldingPhone;

            if (!IsMounted)
                RecalculateOffVehicleSpeed();
        }

        public float RecalculateOffVehicleSpeed(bool holdingVehicleItemInHotbar = false)
        {
            if (IsMounted)
                return ActiveVehicle != null ? ActiveVehicle.CurrentSpeedMs : 0f;

            float nextSpeed = ComputeOffVehicleSpeed(
                currentStance,
                SpeedEffectBonus,
                FoodSpeedBonus,
                PerkSpeedBonus,
                holdingVehicleItemInHotbar,
                IsTwoHandCarrying,
                IsHoldingPhone);

            currentSpeedMs = nextSpeed;
            OnSpeedChanged?.Invoke(currentSpeedMs);
            return currentSpeedMs;
        }

        /// <summary>
        /// Transitions player into a vehicle movement mode, disabling FPSController & CharacterController
        /// so movement is exclusively driven by VehicleControllerV5.
        /// </summary>
        public bool EnterVehicleMode(MovementMode mode, VehicleControllerV5 vehicle, int seatIndex)
        {
            if (mode == MovementMode.OnFoot || vehicle == null || seatIndex < 0)
                return false;

            CacheControllers();

            MovementMode previous = currentMode;
            currentMode = mode;
            ActiveVehicle = vehicle;
            ActiveSeatIndex = seatIndex;

            if (_fpsController != null)
                _fpsController.enabled = false;

            if (_characterController != null)
                _characterController.enabled = false;

            PlayerControllerDisabled = true;
            currentSpeedMs = vehicle.CurrentSpeedMs;

            OnModeChanged?.Invoke(previous, currentMode);
            OnSpeedChanged?.Invoke(currentSpeedMs);
            return true;
        }

        /// <summary>
        /// Exits vehicle mode, re-enables player controllers, and immediately resets speed to Walk (3.8 m/s).
        /// </summary>
        public void ExitVehicleMode()
        {
            CacheControllers();

            MovementMode previous = currentMode;
            currentMode = MovementMode.OnFoot;
            currentStance = OnFootStance.Walk;
            ActiveVehicle = null;
            ActiveSeatIndex = -1;

            if (_characterController != null)
                _characterController.enabled = true;

            if (_fpsController != null)
            {
                ApplyGoldenWalkSpeedsToFpsController();
                _fpsController.SetVehicleMountMode(VehicleMountMode.OnFoot);
                _fpsController.enabled = true;
            }

            PlayerControllerDisabled = false;
            currentSpeedMs = WalkSpeedMs;

            OnModeChanged?.Invoke(previous, currentMode);
            OnStanceChanged?.Invoke(currentStance);
            OnSpeedChanged?.Invoke(currentSpeedMs);
        }

        public bool CanControlActiveVehicle()
        {
            if (!IsMounted || ActiveVehicle == null)
                return false;

            if (currentMode == MovementMode.Passenger || ActiveSeatIndex > 0)
                return false;

            return true;
        }

        /// <summary>
        /// Updates reported speed while mounted so HUD queries reflect VehicleControllerV5 speed directly.
        /// </summary>
        public void SyncMountedSpeed(float vehicleSpeedMs)
        {
            if (!IsMounted) return;
            currentSpeedMs = vehicleSpeedMs;
            OnSpeedChanged?.Invoke(currentSpeedMs);
        }
    }
}
