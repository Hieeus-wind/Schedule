using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.Production.Automation
{
    public enum SocketLinkType
    {
        ConveyorOrPipe,
        Power
    }

    [Serializable]
    public class SocketConnection
    {
        public string connectionId;
        public SocketLinkType linkType;
        public MachineInteractable sourceMachine;
        public MachineInteractable targetMachine;
        public Transform sourceSocket;
        public Transform targetSocket;
        public float distance;
    }

    [Serializable]
    public class PlacedMachineRecord
    {
        public string instanceKey;
        public string machineId;
        public string category;
        public int tier;
        public Vector3 snappedGridPosition;
        public float yRotationDegrees;
        public MachineInteractable machine;
    }

    /// <summary>
    /// Phase 4.2 Grid Placement & Socket Auto-Snapping System.
    /// Registers all 108 machines from machines.json, snaps placements to a 0.5m grid,
    /// and auto-links conveyor/pipe (Output_Socket_01 -> Input_Socket_01) and Power_Socket connections.
    /// </summary>
    public class GridPlacementSystem : MonoBehaviour
    {
        public static GridPlacementSystem Instance { get; private set; }

        [Header("Grid Snapping")]
        [Tooltip("World-space placement grid size in meters (default 0.5m).")]
        public float gridCellSize = 0.5f;
        [Tooltip("Rotation increment in degrees when rotating machines.")]
        public float rotationStepDegrees = 90f;

        [Header("Socket Auto-Snapping")]
        [Tooltip("Maximum distance between Output_Socket_01 and Input_Socket_01 to auto-link conveyors/pipes.")]
        public float flowSocketSnapRadius = 1.25f;
        [Tooltip("Maximum distance between Power_Socket transforms to auto-link power.")]
        public float powerSocketSnapRadius = 2.0f;
        [Tooltip("If true, aligns a newly placed machine slightly so its Input_Socket_01 meets an adjacent Output_Socket_01.")]
        public bool autoAlignInputToNearbyOutput = true;

        private readonly List<MachineDef> _catalog = new List<MachineDef>();
        private readonly Dictionary<string, MachineDef> _catalogById = new Dictionary<string, MachineDef>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<MachineDef>> _catalogByCategory = new Dictionary<string, List<MachineDef>>(StringComparer.OrdinalIgnoreCase);

        private readonly List<PlacedMachineRecord> _placedMachines = new List<PlacedMachineRecord>();
        private readonly Dictionary<Vector3Int, PlacedMachineRecord> _occupiedCells = new Dictionary<Vector3Int, PlacedMachineRecord>();
        private readonly List<SocketConnection> _connections = new List<SocketConnection>();

        public IReadOnlyList<MachineDef> MachineCatalog => _catalog;
        public IReadOnlyList<PlacedMachineRecord> PlacedMachines => _placedMachines;
        public IReadOnlyList<SocketConnection> SocketConnections => _connections;
        public int RegisteredCatalogCount => _catalog.Count;

        public event Action<PlacedMachineRecord> OnMachinePlaced;
        public event Action<PlacedMachineRecord> OnMachineRemoved;
        public event Action<SocketConnection> OnSocketConnected;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Start()
        {
            RefreshCatalogFromRegistry();
            RegisterExistingSceneMachines();
        }

        /// <summary>
        /// Loads and indexes all 108 machine definitions from machines.json via GameDataRegistry.
        /// </summary>
        public int RefreshCatalogFromRegistry()
        {
            _catalog.Clear();
            _catalogById.Clear();
            _catalogByCategory.Clear();

            var reg = GameDataRegistry.Instance;
            if (reg == null) return 0;
            if (!reg.IsLoaded) reg.LoadAllData();
            if (reg.MachinesData == null || reg.MachinesData.machines == null) return 0;

            for (int i = 0; i < reg.MachinesData.machines.Count; i++)
            {
                MachineDef def = reg.MachinesData.machines[i];
                if (def == null || string.IsNullOrEmpty(def.id)) continue;

                _catalog.Add(def);
                _catalogById[def.id] = def;

                string cat = string.IsNullOrEmpty(def.category) ? "uncategorized" : def.category;
                if (!_catalogByCategory.TryGetValue(cat, out var list))
                {
                    list = new List<MachineDef>();
                    _catalogByCategory[cat] = list;
                }
                list.Add(def);
            }

            return _catalog.Count;
        }

        public MachineDef GetMachineDef(string machineId)
        {
            if (_catalog.Count == 0) RefreshCatalogFromRegistry();
            if (string.IsNullOrEmpty(machineId)) return null;
            return _catalogById.TryGetValue(machineId, out var def) ? def : null;
        }

        public IReadOnlyList<MachineDef> GetMachinesByCategory(string category)
        {
            if (_catalog.Count == 0) RefreshCatalogFromRegistry();
            if (string.IsNullOrEmpty(category)) return Array.Empty<MachineDef>();
            return _catalogByCategory.TryGetValue(category, out var list)
                ? (IReadOnlyList<MachineDef>)list
                : Array.Empty<MachineDef>();
        }

        /// <summary>
        /// Snaps any world position to the 0.5m grid.
        /// </summary>
        public Vector3 SnapToGrid(Vector3 worldPosition)
        {
            float step = Mathf.Max(0.05f, gridCellSize);
            return new Vector3(
                Mathf.Round(worldPosition.x / step) * step,
                Mathf.Round(worldPosition.y / step) * step,
                Mathf.Round(worldPosition.z / step) * step
            );
        }

        public Vector3Int WorldToGridCell(Vector3 worldPosition)
        {
            float step = Mathf.Max(0.05f, gridCellSize);
            return new Vector3Int(
                Mathf.RoundToInt(worldPosition.x / step),
                Mathf.RoundToInt(worldPosition.y / step),
                Mathf.RoundToInt(worldPosition.z / step)
            );
        }

        public float SnapRotation(float yDegrees)
        {
            float step = Mathf.Max(1f, rotationStepDegrees);
            return Mathf.Repeat(Mathf.Round(yDegrees / step) * step, 360f);
        }

        public bool IsCellOccupied(Vector3 worldPosition)
        {
            return _occupiedCells.ContainsKey(WorldToGridCell(worldPosition));
        }

        /// <summary>
        /// Scans the current scene for existing MachineInteractable components and registers them into the grid & socket graph.
        /// </summary>
        public void RegisterExistingSceneMachines()
        {
            var existing = FindObjectsByType<MachineInteractable>(FindObjectsSortMode.None);
            for (int i = 0; i < existing.Length; i++)
            {
                RegisterPlacedMachine(existing[i], snapTransformToGrid: false);
            }
        }

        /// <summary>
        /// Places a new machine from machines.json onto the 0.5m grid, creates standard sockets if absent,
        /// auto-snaps Input_Socket_01 -> Output_Socket_01 and Power_Socket links, and registers with Utility/Security managers.
        /// </summary>
        public PlacedMachineRecord TryPlaceMachine(
            string machineId,
            Vector3 worldPosition,
            float yRotationDegrees = 0f,
            GameObject prefabOverride = null,
            Transform parent = null)
        {
            MachineDef def = GetMachineDef(machineId);
            if (def == null)
            {
                Debug.LogWarning($"[GridPlacementSystem] Unknown machineId '{machineId}'.");
                return null;
            }

            Vector3 snappedPos = SnapToGrid(worldPosition);
            float snappedRot = SnapRotation(yRotationDegrees);
            Vector3Int cell = WorldToGridCell(snappedPos);

            if (_occupiedCells.ContainsKey(cell))
            {
                Debug.LogWarning($"[GridPlacementSystem] Grid cell {cell} is already occupied.");
                return null;
            }

            GameObject go;
            if (prefabOverride != null)
            {
                go = Instantiate(prefabOverride, snappedPos, Quaternion.Euler(0f, snappedRot, 0f), parent);
            }
            else
            {
                go = new GameObject($"Machine_{def.id}");
                if (parent != null) go.transform.SetParent(parent, true);
                go.transform.position = snappedPos;
                go.transform.rotation = Quaternion.Euler(0f, snappedRot, 0f);
                CreateDefaultSockets(go.transform);
            }

            MachineInteractable machine = go.GetComponent<MachineInteractable>();
            if (machine == null)
            {
                machine = go.AddComponent<MachineInteractable>();
            }

            machine.machineId = def.id;
            machine.category = def.category;
            machine.tier = def.tier;
            machine.power = def.power;
            machine.noise = def.noise;
            machine.smell = def.smell;
            machine.heat = def.heat;
            machine.ResolveSockets();
            machine.EnsureSerialNumber();

            return RegisterPlacedMachine(machine, snapTransformToGrid: true);
        }

        /// <summary>
        /// Registers an already-instantiated MachineInteractable into the grid and auto-snaps its sockets.
        /// </summary>
        public PlacedMachineRecord RegisterPlacedMachine(MachineInteractable machine, bool snapTransformToGrid = true)
        {
            if (machine == null) return null;

            for (int i = 0; i < _placedMachines.Count; i++)
            {
                if (_placedMachines[i].machine == machine)
                    return _placedMachines[i];
            }

            machine.ResolveSockets();
            if (snapTransformToGrid)
            {
                machine.transform.position = SnapToGrid(machine.transform.position);
                machine.transform.rotation = Quaternion.Euler(0f, SnapRotation(machine.transform.eulerAngles.y), 0f);
            }

            if (autoAlignInputToNearbyOutput && snapTransformToGrid && machine.Input_Socket_01 != null)
            {
                TryAlignMachineInputToNearbyOutput(machine);
            }

            Vector3 snappedPos = SnapToGrid(machine.transform.position);
            Vector3Int cell = WorldToGridCell(snappedPos);

            var record = new PlacedMachineRecord
            {
                instanceKey = $"{machine.machineId}_{machine.GetInstanceID()}",
                machineId = machine.machineId,
                category = machine.category,
                tier = machine.tier,
                snappedGridPosition = snappedPos,
                yRotationDegrees = SnapRotation(machine.transform.eulerAngles.y),
                machine = machine
            };

            _placedMachines.Add(record);
            _occupiedCells[cell] = record;

            AutoSnapSocketsForMachine(machine);

            UtilityGridManager.Instance?.RegisterMachine(machine);
            SecuritySystemManager.Instance?.RegisterMachine(machine);

            OnMachinePlaced?.Invoke(record);
            return record;
        }

        public bool RemovePlacedMachine(MachineInteractable machine, bool destroyGameObject = false)
        {
            if (machine == null) return false;

            PlacedMachineRecord found = null;
            for (int i = _placedMachines.Count - 1; i >= 0; i--)
            {
                if (_placedMachines[i].machine == machine)
                {
                    found = _placedMachines[i];
                    _placedMachines.RemoveAt(i);
                    break;
                }
            }

            if (found == null) return false;

            Vector3Int cell = WorldToGridCell(found.snappedGridPosition);
            if (_occupiedCells.TryGetValue(cell, out var occ) && occ == found)
            {
                _occupiedCells.Remove(cell);
            }

            for (int i = _connections.Count - 1; i >= 0; i--)
            {
                if (_connections[i].sourceMachine == machine || _connections[i].targetMachine == machine)
                {
                    _connections.RemoveAt(i);
                }
            }

            UtilityGridManager.Instance?.UnregisterMachine(machine);
            SecuritySystemManager.Instance?.UnregisterMachine(machine);
            OnMachineRemoved?.Invoke(found);

            if (destroyGameObject)
            {
                Destroy(machine.gameObject);
            }

            return true;
        }

        /// <summary>
        /// Automatically links Output_Socket_01 -> Input_Socket_01 (conveyor/pipe) and Power_Socket -> Power_Socket
        /// between the target machine and all neighboring placed machines.
        /// </summary>
        public int AutoSnapSocketsForMachine(MachineInteractable machine)
        {
            if (machine == null) return 0;
            int added = 0;

            for (int i = 0; i < _placedMachines.Count; i++)
            {
                MachineInteractable other = _placedMachines[i].machine;
                if (other == null || other == machine) continue;

                // 1. other.Output_Socket_01 -> machine.Input_Socket_01
                if (other.Output_Socket_01 != null && machine.Input_Socket_01 != null)
                {
                    float dist = Vector3.Distance(other.Output_Socket_01.position, machine.Input_Socket_01.position);
                    if (dist <= flowSocketSnapRadius && !HasConnection(other, machine, SocketLinkType.ConveyorOrPipe))
                    {
                        AddConnection(SocketLinkType.ConveyorOrPipe, other, machine, other.Output_Socket_01, machine.Input_Socket_01, dist);
                        added++;
                    }
                }

                // 2. machine.Output_Socket_01 -> other.Input_Socket_01
                if (machine.Output_Socket_01 != null && other.Input_Socket_01 != null)
                {
                    float dist = Vector3.Distance(machine.Output_Socket_01.position, other.Input_Socket_01.position);
                    if (dist <= flowSocketSnapRadius && !HasConnection(machine, other, SocketLinkType.ConveyorOrPipe))
                    {
                        AddConnection(SocketLinkType.ConveyorOrPipe, machine, other, machine.Output_Socket_01, other.Input_Socket_01, dist);
                        added++;
                    }
                }

                // 3. Power_Socket -> Power_Socket
                if (machine.Power_Socket != null && other.Power_Socket != null)
                {
                    float dist = Vector3.Distance(machine.Power_Socket.position, other.Power_Socket.position);
                    if (dist <= powerSocketSnapRadius && !HasUndirectedPowerConnection(machine, other))
                    {
                        AddConnection(SocketLinkType.Power, machine, other, machine.Power_Socket, other.Power_Socket, dist);
                        added++;
                    }
                }
            }

            return added;
        }

        public List<MachineInteractable> GetDownstreamMachines(MachineInteractable source)
        {
            var result = new List<MachineInteractable>();
            if (source == null) return result;

            for (int i = 0; i < _connections.Count; i++)
            {
                var c = _connections[i];
                if (c.linkType == SocketLinkType.ConveyorOrPipe && c.sourceMachine == source && c.targetMachine != null)
                {
                    result.Add(c.targetMachine);
                }
            }
            return result;
        }

        private void TryAlignMachineInputToNearbyOutput(MachineInteractable machine)
        {
            Transform bestOutput = null;
            float bestDist = flowSocketSnapRadius;

            for (int i = 0; i < _placedMachines.Count; i++)
            {
                var other = _placedMachines[i].machine;
                if (other == null || other == machine || other.Output_Socket_01 == null) continue;

                float d = Vector3.Distance(machine.Input_Socket_01.position, other.Output_Socket_01.position);
                if (d <= bestDist)
                {
                    bestDist = d;
                    bestOutput = other.Output_Socket_01;
                }
            }

            if (bestOutput != null)
            {
                Vector3 delta = bestOutput.position - machine.Input_Socket_01.position;
                Vector3 candidatePos = SnapToGrid(machine.transform.position + delta);
                Vector3Int candidateCell = WorldToGridCell(candidatePos);
                if (!_occupiedCells.ContainsKey(candidateCell))
                {
                    machine.transform.position = candidatePos;
                }
            }
        }

        private bool HasConnection(MachineInteractable source, MachineInteractable target, SocketLinkType linkType)
        {
            for (int i = 0; i < _connections.Count; i++)
            {
                var c = _connections[i];
                if (c.linkType == linkType && c.sourceMachine == source && c.targetMachine == target)
                    return true;
            }
            return false;
        }

        private bool HasUndirectedPowerConnection(MachineInteractable a, MachineInteractable b)
        {
            for (int i = 0; i < _connections.Count; i++)
            {
                var c = _connections[i];
                if (c.linkType != SocketLinkType.Power) continue;
                if ((c.sourceMachine == a && c.targetMachine == b) || (c.sourceMachine == b && c.targetMachine == a))
                    return true;
            }
            return false;
        }

        private void AddConnection(
            SocketLinkType linkType,
            MachineInteractable src,
            MachineInteractable dst,
            Transform srcSock,
            Transform dstSock,
            float distance)
        {
            var conn = new SocketConnection
            {
                connectionId = $"{linkType}_{src.GetInstanceID()}_{dst.GetInstanceID()}",
                linkType = linkType,
                sourceMachine = src,
                targetMachine = dst,
                sourceSocket = srcSock,
                targetSocket = dstSock,
                distance = distance
            };
            _connections.Add(conn);
            OnSocketConnected?.Invoke(conn);
        }

        private static void CreateDefaultSockets(Transform root)
        {
            CreateSocket(root, "Input_Socket_01", new Vector3(-0.5f, 0.5f, 0f));
            CreateSocket(root, "Output_Socket_01", new Vector3(0.5f, 0.5f, 0f));
            CreateSocket(root, "Power_Socket", new Vector3(0f, 0.25f, -0.5f));
            CreateSocket(root, "Worker_Stand_Anchor", new Vector3(0f, 0f, 0.75f));
        }

        private static void CreateSocket(Transform parent, string socketName, Vector3 localPos)
        {
            var go = new GameObject(socketName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
        }
    }
}
