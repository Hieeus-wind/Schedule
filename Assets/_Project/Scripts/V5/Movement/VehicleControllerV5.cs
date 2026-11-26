using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Player;

namespace ScheduleI.V5.Movement
{
    [Serializable]
    public class VehicleSeatDefV5
    {
        public int seatIndex;
        public string role;
        public string socketName;
        public bool canDrive;
        public MovementMode mode;
    }

    [Serializable]
    public class VehicleStorageZoneDefV5
    {
        public string zoneId;
        public string nameKey;
        public int slots;
        public bool oneItemTypePerSlot = true;
        public List<string> allowedSizeClasses = new List<string>();
        public float policeSearchResistance;
        public bool requiresUpgrade;
    }

    [Serializable]
    public class VehicleUpgradeDefV5
    {
        public string id;
        public string nameKey;
        public int maxLevel;
        public float speedBonusPerLevel;
        public float handlingBonusPerLevel;
        public float fuelBonusPerLevel;
        public float durabilityBonusPerLevel;
        public string unlocksZone;
        public bool clearsVehicleHeat;
        public float baseCost;
    }

    [Serializable]
    public class VehicleDefinitionV5
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string category;
        public MovementMode movementMode = MovementMode.Driver;
        public List<VehicleSeatDefV5> seats = new List<VehicleSeatDefV5>();
        public float maxSpeedMs = 15f;
        public float acceleration = 7f;
        public float handling = 0.8f;
        public string fuelType = "gasoline";
        public float fuelCapacity = 50f;
        public float price = 1000f;
        public bool foldableHotbar;
        public int hotbarSlotCost;
        public bool requiresMountForSpeed = true;
        public string modelId;
        public string iconId;
        public List<VehicleStorageZoneDefV5> storageZones = new List<VehicleStorageZoneDefV5>();
        public List<VehicleUpgradeDefV5> upgrades = new List<VehicleUpgradeDefV5>();
    }

    /// <summary>
    /// Static loader and cache for vehicles.json via ScheduleIDataLocator.
    /// </summary>
    public static class VehicleCatalogV5
    {
        private static bool _loaded;
        private static readonly Dictionary<string, VehicleDefinitionV5> _byId =
            new Dictionary<string, VehicleDefinitionV5>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> _sizeClassMaxStack =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "tiny", 50 },
                { "small", 20 },
                { "medium", 8 },
                { "large", 2 },
                { "bulky", 1 }
            };

        public static int Count
        {
            get
            {
                EnsureLoaded();
                return _byId.Count;
            }
        }

        public static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            Reload();
        }

        public static void Reload()
        {
            _byId.Clear();
            string json = ScheduleIDataLocator.ReadDataText("vehicles.json");
            if (string.IsNullOrEmpty(json))
                return;

            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return;

            if (root.TryGetValue("storageRules", out var rulesObj) && rulesObj is Dictionary<string, object> rulesDict)
            {
                if (rulesDict.TryGetValue("sizeClassMaxStack", out var stackObj) && stackObj is Dictionary<string, object> stackDict)
                {
                    foreach (var kv in stackDict)
                    {
                        int parsed = SimpleJson.GetInt(stackDict, kv.Key, 1);
                        if (parsed > 0)
                            _sizeClassMaxStack[kv.Key] = parsed;
                    }
                }
            }

            if (!root.TryGetValue("vehicles", out var vehiclesObj) || !(vehiclesObj is List<object> vehicleList))
                return;

            for (int i = 0; i < vehicleList.Count; i++)
            {
                if (!(vehicleList[i] is Dictionary<string, object> vd)) continue;
                var def = ParseVehicle(vd);
                if (!string.IsNullOrEmpty(def.id))
                    _byId[def.id] = def;
            }
        }

        public static VehicleDefinitionV5 GetVehicle(string vehicleId)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(vehicleId)) return null;
            return _byId.TryGetValue(vehicleId, out var def) ? def : null;
        }

        public static IReadOnlyCollection<VehicleDefinitionV5> GetAllVehicles()
        {
            EnsureLoaded();
            return _byId.Values;
        }

        public static int GetMaxStackForSizeClass(string sizeClass)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(sizeClass)) return 8;
            return _sizeClassMaxStack.TryGetValue(sizeClass, out int maxStack) ? maxStack : 8;
        }

        public static MovementMode ParseMovementMode(string raw, MovementMode fallback = MovementMode.Driver)
        {
            if (string.IsNullOrEmpty(raw)) return fallback;
            if (string.Equals(raw, "MountedStanding", StringComparison.OrdinalIgnoreCase)) return MovementMode.MountedStanding;
            if (string.Equals(raw, "MountedSeated", StringComparison.OrdinalIgnoreCase)) return MovementMode.MountedSeated;
            if (string.Equals(raw, "Driver", StringComparison.OrdinalIgnoreCase)) return MovementMode.Driver;
            if (string.Equals(raw, "Passenger", StringComparison.OrdinalIgnoreCase)) return MovementMode.Passenger;
            if (string.Equals(raw, "OnFoot", StringComparison.OrdinalIgnoreCase)) return MovementMode.OnFoot;
            return fallback;
        }

        private static VehicleDefinitionV5 ParseVehicle(Dictionary<string, object> d)
        {
            var def = new VehicleDefinitionV5
            {
                id = SimpleJson.GetString(d, "id"),
                nameKey = SimpleJson.GetString(d, "nameKey"),
                descKey = SimpleJson.GetString(d, "descKey"),
                category = SimpleJson.GetString(d, "category"),
                movementMode = ParseMovementMode(SimpleJson.GetString(d, "movementMode"), MovementMode.Driver),
                maxSpeedMs = SimpleJson.GetFloat(d, "maxSpeedMs", 15f),
                acceleration = SimpleJson.GetFloat(d, "acceleration", 7f),
                handling = SimpleJson.GetFloat(d, "handling", 0.8f),
                fuelType = SimpleJson.GetString(d, "fuelType", "gasoline"),
                fuelCapacity = SimpleJson.GetFloat(d, "fuelCapacity", 50f),
                price = SimpleJson.GetFloat(d, "price", 1000f),
                foldableHotbar = SimpleJson.GetBool(d, "foldableHotbar", false),
                hotbarSlotCost = SimpleJson.GetInt(d, "hotbarSlotCost", 0),
                requiresMountForSpeed = SimpleJson.GetBool(d, "requiresMountForSpeed", true),
                modelId = SimpleJson.GetString(d, "modelId"),
                iconId = SimpleJson.GetString(d, "iconId")
            };

            if (d.TryGetValue("seats", out var seatsObj) && seatsObj is List<object> seatsList)
            {
                for (int i = 0; i < seatsList.Count; i++)
                {
                    if (!(seatsList[i] is Dictionary<string, object> sd)) continue;
                    int idx = SimpleJson.GetInt(sd, "seatIndex", i);
                    bool canDrive = SimpleJson.GetBool(sd, "canDrive", idx == 0);
                    MovementMode seatMode = ParseMovementMode(
                        SimpleJson.GetString(sd, "mode"),
                        canDrive ? def.movementMode : MovementMode.Passenger);

                    def.seats.Add(new VehicleSeatDefV5
                    {
                        seatIndex = idx,
                        role = SimpleJson.GetString(sd, "role", canDrive ? "driver" : "passenger"),
                        socketName = SimpleJson.GetString(sd, "socketName"),
                        canDrive = canDrive,
                        mode = seatMode
                    });
                }
            }

            if (def.seats.Count == 0)
            {
                def.seats.Add(new VehicleSeatDefV5
                {
                    seatIndex = 0,
                    role = "driver",
                    socketName = "Socket_Seat_Driver",
                    canDrive = true,
                    mode = def.movementMode
                });
            }

            if (d.TryGetValue("storage", out var storageObj) && storageObj is Dictionary<string, object> storageDict)
            {
                if (storageDict.TryGetValue("zones", out var zonesObj) && zonesObj is List<object> zonesList)
                {
                    for (int i = 0; i < zonesList.Count; i++)
                    {
                        if (!(zonesList[i] is Dictionary<string, object> zd)) continue;
                        var zone = new VehicleStorageZoneDefV5
                        {
                            zoneId = SimpleJson.GetString(zd, "zoneId"),
                            nameKey = SimpleJson.GetString(zd, "nameKey"),
                            slots = SimpleJson.GetInt(zd, "slots", 4),
                            oneItemTypePerSlot = SimpleJson.GetBool(zd, "oneItemTypePerSlot", true),
                            policeSearchResistance = SimpleJson.GetFloat(zd, "policeSearchResistance", 0f),
                            requiresUpgrade = SimpleJson.GetBool(zd, "requiresUpgrade", false)
                        };

                        if (zd.TryGetValue("allowedSizeClasses", out var allowedObj) && allowedObj is List<object> allowedList)
                        {
                            for (int a = 0; a < allowedList.Count; a++)
                            {
                                if (allowedList[a] != null)
                                    zone.allowedSizeClasses.Add(allowedList[a].ToString());
                            }
                        }

                        if (!string.IsNullOrEmpty(zone.zoneId))
                            def.storageZones.Add(zone);
                    }
                }
            }

            if (d.TryGetValue("upgrades", out var upgObj) && upgObj is List<object> upgList)
            {
                for (int i = 0; i < upgList.Count; i++)
                {
                    if (!(upgList[i] is Dictionary<string, object> ud)) continue;
                    def.upgrades.Add(new VehicleUpgradeDefV5
                    {
                        id = SimpleJson.GetString(ud, "id"),
                        nameKey = SimpleJson.GetString(ud, "nameKey"),
                        maxLevel = SimpleJson.GetInt(ud, "maxLevel", 1),
                        speedBonusPerLevel = SimpleJson.GetFloat(ud, "speedBonusPerLevel", 0f),
                        handlingBonusPerLevel = SimpleJson.GetFloat(ud, "handlingBonusPerLevel", 0f),
                        fuelBonusPerLevel = SimpleJson.GetFloat(ud, "fuelBonusPerLevel", 0f),
                        durabilityBonusPerLevel = SimpleJson.GetFloat(ud, "durabilityBonusPerLevel", 0f),
                        unlocksZone = SimpleJson.GetString(ud, "unlocksZone"),
                        clearsVehicleHeat = SimpleJson.GetBool(ud, "clearsVehicleHeat", false),
                        baseCost = SimpleJson.GetFloat(ud, "baseCost", 500f)
                    });
                }
            }

            return def;
        }
    }

    /// <summary>
    /// V5 Vehicle Controller implementing V4.1 movement rules:
    /// - Mounting disables player FPSController & CharacterController (PlayerControllerDisabled == true)
    ///   so there is zero speed stacking.
    /// - Sets MovementMode (MountedStanding / MountedSeated / Driver / Passenger) from vehicles.json.
    /// - Passengers (seatIndex > 0) CANNOT steer or accelerate.
    /// - Dismounting immediately resets player speed to Walk (3.8 m/s).
    /// </summary>
    public class VehicleControllerV5 : MonoBehaviour
    {
        [Header("Vehicle Identity")]
        public string vehicleId = "veh_sedan";
        public bool autoInitializeOnAwake = true;

        [Header("Runtime Physics")]
        public float fuelConsumptionPerSecondAtMaxSpeed = 0.08f;
        public float dragDeceleration = 4.5f;

        private readonly Dictionary<int, GameObject> _seatOccupants = new Dictionary<int, GameObject>();
        private readonly Dictionary<GameObject, int> _occupantToSeat = new Dictionary<GameObject, int>();

        public VehicleDefinitionV5 Definition { get; private set; }
        public VehicleStorageSystem StorageSystem { get; private set; }
        public bool IsPlacedInWorld { get; private set; } = true;
        public bool PlayerControllerDisabled { get; private set; }
        public float CurrentSpeedMs { get; private set; }
        public float CurrentSteeringAngle { get; private set; }
        public float FuelLevel { get; private set; }
        public float FuelCapacity => Definition != null ? Definition.fuelCapacity : 0f;
        public float MaxSpeedMs => Definition != null ? Definition.maxSpeedMs : 15f;
        public float Acceleration => Definition != null ? Definition.acceleration : 7f;
        public float Handling => Definition != null ? Definition.handling : 0.8f;

        public GameObject DriverObject => _seatOccupants.TryGetValue(0, out var driver) ? driver : null;
        public int OccupantCount => _seatOccupants.Count;
        public int SeatCount => Definition != null && Definition.seats != null ? Definition.seats.Count : 1;

        public event Action<GameObject, int, MovementMode> OnPlayerMounted;
        public event Action<GameObject, int> OnPlayerDismounted;

        private void Awake()
        {
            StorageSystem = GetComponent<VehicleStorageSystem>();
            if (autoInitializeOnAwake && Definition == null && !string.IsNullOrEmpty(vehicleId))
            {
                InitializeFromCatalog(vehicleId);
            }
        }

        public bool InitializeFromCatalog(string id)
        {
            vehicleId = id;
            var def = VehicleCatalogV5.GetVehicle(id);
            if (def == null)
            {
                // Fallback minimal definition if vehicles.json is unavailable in an isolated test.
                def = CreateFallbackDefinition(id);
            }
            Initialize(def);
            return true;
        }

        public void Initialize(VehicleDefinitionV5 def)
        {
            Definition = def ?? CreateFallbackDefinition(vehicleId);
            vehicleId = Definition.id;
            FuelLevel = Definition.fuelCapacity;
            CurrentSpeedMs = 0f;
            CurrentSteeringAngle = 0f;

            if (StorageSystem == null)
                StorageSystem = GetComponent<VehicleStorageSystem>();

            if (StorageSystem != null)
                StorageSystem.InitializeForVehicle(Definition);
        }

        /// <summary>
        /// Places a foldable hotbar vehicle (skateboard/scooter) into the world so the player can mount it.
        /// </summary>
        public void PlaceFromHotbar(Vector3 worldPosition, Quaternion worldRotation)
        {
            transform.SetPositionAndRotation(worldPosition, worldRotation);
            IsPlacedInWorld = true;
        }

        /// <summary>
        /// Folds a foldable vehicle back into the hotbar (only allowed when unoccupied).
        /// </summary>
        public bool FoldToHotbar()
        {
            if (Definition == null || !Definition.foldableHotbar)
                return false;
            if (_seatOccupants.Count > 0)
                return false;

            IsPlacedInWorld = false;
            CurrentSpeedMs = 0f;
            return true;
        }

        /// <summary>
        /// Mounts a player into the requested seatIndex.
        /// Disables the player's FPSController and CharacterController to guarantee zero speed stacking.
        /// </summary>
        public bool TryMountVehicle(GameObject player, int seatIndex = 0)
        {
            if (player == null)
                return false;

            if (Definition == null)
                InitializeFromCatalog(vehicleId);

            if (Definition.foldableHotbar && !IsPlacedInWorld)
                return false;

            if (seatIndex < 0 || seatIndex >= Definition.seats.Count)
                return false;

            if (_seatOccupants.ContainsKey(seatIndex) || _occupantToSeat.ContainsKey(player))
                return false;

            VehicleSeatDefV5 seat = Definition.seats[seatIndex];
            MovementMode resolvedMode = ResolveSeatMovementMode(seat, seatIndex);

            // Disable player locomotion controllers so movement is ONLY driven by VehicleControllerV5.
            var fps = player.GetComponent<FPSController>();
            if (fps != null)
                fps.enabled = false;

            var cc = player.GetComponent<CharacterController>();
            if (cc != null)
                cc.enabled = false;

            var stateMachine = player.GetComponent<MovementModeStateMachine>();
            if (stateMachine == null)
                stateMachine = player.AddComponent<MovementModeStateMachine>();

            stateMachine.EnterVehicleMode(resolvedMode, this, seatIndex);

            _seatOccupants[seatIndex] = player;
            _occupantToSeat[player] = seatIndex;
            PlayerControllerDisabled = true;

            OnPlayerMounted?.Invoke(player, seatIndex, resolvedMode);
            return true;
        }

        /// <summary>
        /// Dismounts a player and immediately resets their movement speed to Walk (3.8 m/s).
        /// </summary>
        public bool TryDismountVehicle(GameObject player)
        {
            if (player == null || !_occupantToSeat.TryGetValue(player, out int seatIndex))
                return false;

            return DismountSeat(seatIndex);
        }

        public bool DismountSeat(int seatIndex)
        {
            if (!_seatOccupants.TryGetValue(seatIndex, out GameObject player))
                return false;

            _seatOccupants.Remove(seatIndex);
            if (player != null)
                _occupantToSeat.Remove(player);

            if (player != null)
            {
                var stateMachine = player.GetComponent<MovementModeStateMachine>();
                if (stateMachine != null)
                {
                    stateMachine.ExitVehicleMode();
                }
                else
                {
                    var cc = player.GetComponent<CharacterController>();
                    if (cc != null) cc.enabled = true;

                    var fps = player.GetComponent<FPSController>();
                    if (fps != null)
                    {
                        fps.walkSpeed = MovementModeStateMachine.WalkSpeedMs;
                        fps.sprintSpeed = MovementModeStateMachine.SprintSpeedMs;
                        fps.crouchSpeed = MovementModeStateMachine.CrouchSpeedMs;
                        fps.SetVehicleMountMode(VehicleMountMode.OnFoot);
                        fps.enabled = true;
                    }
                }
            }

            if (seatIndex == 0)
            {
                CurrentSpeedMs = 0f;
                CurrentSteeringAngle = 0f;
            }

            PlayerControllerDisabled = _seatOccupants.Count > 0;
            OnPlayerDismounted?.Invoke(player, seatIndex);
            return true;
        }

        /// <summary>
        /// Attempts to steer or accelerate the vehicle from the given seatIndex.
        /// Passengers (seatIndex > 0 or !canDrive) ALWAYS return false and cannot alter speed or steering.
        /// </summary>
        public bool TrySteerOrAccelerate(int seatIndex, float throttleInput = 1f, float steerInput = 0f, float deltaTime = 0.016f)
        {
            if (Definition == null)
                InitializeFromCatalog(vehicleId);

            if (seatIndex != 0 || seatIndex < 0 || seatIndex >= Definition.seats.Count)
                return false;

            VehicleSeatDefV5 seat = Definition.seats[seatIndex];
            if (!seat.canDrive)
                return false;

            if (!_seatOccupants.TryGetValue(seatIndex, out GameObject driver) || driver == null)
                return false;

            bool usesFuel = !string.Equals(Definition.fuelType, "none", StringComparison.OrdinalIgnoreCase) && Definition.fuelCapacity > 0f;
            if (usesFuel && FuelLevel <= 0f)
            {
                CurrentSpeedMs = Mathf.MoveTowards(CurrentSpeedMs, 0f, dragDeceleration * Mathf.Max(0f, deltaTime));
                SyncOccupantsSpeed();
                return false;
            }

            float dt = Mathf.Max(0f, deltaTime);
            float clampedThrottle = Mathf.Clamp(throttleInput, -1f, 1f);
            float clampedSteer = Mathf.Clamp(steerInput, -1f, 1f);

            if (Mathf.Abs(clampedThrottle) > 0.01f)
            {
                float targetDelta = clampedThrottle * Acceleration * dt;
                CurrentSpeedMs = Mathf.Clamp(CurrentSpeedMs + targetDelta, -MaxSpeedMs * 0.35f, MaxSpeedMs);
            }
            else
            {
                CurrentSpeedMs = Mathf.MoveTowards(CurrentSpeedMs, 0f, dragDeceleration * dt);
            }

            CurrentSteeringAngle = clampedSteer * 35f * Mathf.Clamp(Handling, 0.25f, 1.5f);

            if (dt > 0f)
            {
                if (Mathf.Abs(CurrentSpeedMs) > 0.05f && Mathf.Abs(CurrentSteeringAngle) > 0.01f)
                {
                    float turnDir = CurrentSpeedMs >= 0f ? 1f : -1f;
                    transform.Rotate(Vector3.up, CurrentSteeringAngle * turnDir * dt);
                }

                transform.position += transform.forward * (CurrentSpeedMs * dt);

                if (usesFuel && Mathf.Abs(CurrentSpeedMs) > 0.1f)
                {
                    float speedRatio = Mathf.Abs(CurrentSpeedMs) / Mathf.Max(1f, MaxSpeedMs);
                    FuelLevel = Mathf.Max(0f, FuelLevel - fuelConsumptionPerSecondAtMaxSpeed * speedRatio * dt);
                }
            }

            SyncOccupantsSpeed();
            return true;
        }

        public bool IsSeatOccupied(int seatIndex)
        {
            return _seatOccupants.ContainsKey(seatIndex);
        }

        public MovementMode GetOccupantMode(GameObject player)
        {
            if (player == null || !_occupantToSeat.TryGetValue(player, out int seatIndex))
                return MovementMode.OnFoot;

            if (Definition == null || seatIndex < 0 || seatIndex >= Definition.seats.Count)
                return MovementMode.OnFoot;

            return ResolveSeatMovementMode(Definition.seats[seatIndex], seatIndex);
        }

        public void Refuel(float amount)
        {
            if (amount <= 0f || Definition == null) return;
            FuelLevel = Mathf.Clamp(FuelLevel + amount, 0f, Definition.fuelCapacity);
        }

        private void SyncOccupantsSpeed()
        {
            foreach (var kv in _seatOccupants)
            {
                if (kv.Value == null) continue;
                var sm = kv.Value.GetComponent<MovementModeStateMachine>();
                if (sm != null)
                    sm.SyncMountedSpeed(CurrentSpeedMs);
            }
        }

        private MovementMode ResolveSeatMovementMode(VehicleSeatDefV5 seat, int seatIndex)
        {
            if (seatIndex > 0 || !seat.canDrive)
                return MovementMode.Passenger;

            if (seat.mode != MovementMode.OnFoot)
                return seat.mode;

            return Definition != null ? Definition.movementMode : MovementMode.Driver;
        }

        private static VehicleDefinitionV5 CreateFallbackDefinition(string id)
        {
            string safeId = string.IsNullOrEmpty(id) ? "veh_sedan" : id;
            MovementMode mode = MovementMode.Driver;
            bool foldable = false;
            float maxSpeed = 22f;
            int seats = 4;

            if (safeId.IndexOf("skate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                safeId.IndexOf("scooter", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                mode = MovementMode.MountedStanding;
                foldable = true;
                maxSpeed = 12f;
                seats = 1;
            }
            else if (safeId.IndexOf("bike", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     safeId.IndexOf("bicycle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     safeId.IndexOf("moto", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     safeId.IndexOf("moped", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                mode = MovementMode.MountedSeated;
                maxSpeed = 16f;
                seats = safeId.IndexOf("moto", StringComparison.OrdinalIgnoreCase) >= 0 ? 2 : 1;
            }

            var def = new VehicleDefinitionV5
            {
                id = safeId,
                movementMode = mode,
                maxSpeedMs = maxSpeed,
                acceleration = 8f,
                handling = 0.8f,
                fuelType = foldable ? "none" : "gasoline",
                fuelCapacity = foldable ? 0f : 50f,
                foldableHotbar = foldable,
                requiresMountForSpeed = true
            };

            for (int i = 0; i < seats; i++)
            {
                def.seats.Add(new VehicleSeatDefV5
                {
                    seatIndex = i,
                    role = i == 0 ? "driver" : "passenger",
                    socketName = i == 0 ? "Socket_Seat_Driver" : $"Socket_Seat_{i:00}",
                    canDrive = i == 0,
                    mode = i == 0 ? mode : MovementMode.Passenger
                });
            }

            return def;
        }
    }
}
