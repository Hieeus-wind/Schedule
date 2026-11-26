using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using ScheduleI.Core;
using ScheduleI.Player;
using ScheduleI.V5.City;
using ScheduleI.V5.Inventory;
using ScheduleI.V5.Life;
using ScheduleI.V5.Minigames;
using ScheduleI.V5.Movement;
using ScheduleI.V5.Online;
using ScheduleI.V5.Perf;
using ScheduleI.V5.Story;

namespace ScheduleI.Tests.EditMode
{
    /// <summary>
    /// V5 Phase 8 Mandatory Automated EditMode Test Suite (T13 - T32).
    /// Complements T01 - T12 in ScheduleIAutomatedTests.cs for 32 total NUnit EditMode tests.
    /// </summary>
    [TestFixture]
    public class ScheduleIV5AutomatedTests
    {
        private readonly List<UnityEngine.Object> _spawnedObjects = new List<UnityEngine.Object>();
        private readonly List<string> _tempFilesToDelete = new List<string>();

        [SetUp]
        public void SetUp()
        {
            _spawnedObjects.Clear();
            _tempFilesToDelete.Clear();
            LogAssert.ignoreFailingMessages = false;
        }

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = false;

            for (int i = _spawnedObjects.Count - 1; i >= 0; i--)
            {
                if (_spawnedObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_spawnedObjects[i]);
                }
            }
            _spawnedObjects.Clear();

            for (int i = 0; i < _tempFilesToDelete.Count; i++)
            {
                try
                {
                    if (!string.IsNullOrEmpty(_tempFilesToDelete[i]) && File.Exists(_tempFilesToDelete[i]))
                    {
                        File.Delete(_tempFilesToDelete[i]);
                    }
                }
                catch
                {
                    // Ignore cleanup IO errors on temp files
                }
            }
            _tempFilesToDelete.Clear();
        }

        private GameObject CreateTempGo(string name)
        {
            var go = new GameObject(name);
            _spawnedObjects.Add(go);
            return go;
        }

        private T CreateManager<T>(string name = null) where T : Component
        {
            var go = CreateTempGo(string.IsNullOrEmpty(name) ? typeof(T).Name : name);
            var comp = go.AddComponent<T>();
            InvokePrivateMethodIfExists(comp, "Awake");
            return comp;
        }

        private static T AddComponentAwake<T>(GameObject go) where T : Component
        {
            var comp = go.AddComponent<T>();
            InvokePrivateMethodIfExists(comp, "Awake");
            return comp;
        }

        private static void InvokePrivateMethodIfExists(object target, string methodName, params object[] args)
        {
            Type type = target.GetType();
            while (type != null && type != typeof(MonoBehaviour) && type != typeof(Component))
            {
                MethodInfo mi = type.GetMethod(
                    methodName,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (mi != null)
                {
                    mi.Invoke(target, args);
                    return;
                }
                type = type.BaseType;
            }
        }

        // =========================================================================
        // T13: HouseKit v2 Diversity & Detached DoorUnit (1.5m Foyer)
        // =========================================================================
        [Test]
        public void T13_HouseKitV2DiversityAndDetachedDoor()
        {
            var gen = CreateManager<HouseKitV2Generator>();
            Assert.IsTrue(gen.IsLoaded, "HouseKitV2Generator must load districts.json & buildings.json.");
            Assert.AreEqual(16, gen.LoadedDistrictCount, "Meridian City must have all 16 districts.");

            string[] testDistricts = { "old_town", "maple_suburbs", "meridian_port", "golden_hills", "neon_strip" };
            for (int d = 0; d < testDistricts.Length; d++)
            {
                string districtId = testDistricts[d];
                GeneratedStreetBlock block = gen.GenerateStreetBlock(districtId, blockIndex: d, houseCount: 8, worldSeed: 5000 + d);

                Assert.IsNotNull(block, $"GeneratedStreetBlock null for {districtId}.");
                Assert.AreEqual(8, block.Houses.Count, $"Expected 8 houses in block for {districtId}.");
                Assert.IsFalse(block.HasAdjacentDuplicate, $"Adjacent houses in {districtId} MUST NOT share (BodyId, WallColorId, RoofId).");
                Assert.GreaterOrEqual(block.DistinctVariationCount, 3, $"Row in {districtId} must have >= 3 distinct variations.");

                for (int i = 0; i < block.Houses.Count; i++)
                {
                    GeneratedHouseSpec house = block.Houses[i];
                    Assert.IsNotNull(house.DoorUnit, $"House {house.HouseId} must have a DoorUnit.");
                    Assert.IsTrue(house.IsDetachedDoorUnit, $"House {house.HouseId} DoorUnit must be detached.");
                    Assert.AreEqual(1.5f, house.FoyerDepthMeters, 0.001f, $"House {house.HouseId} foyer depth must be 1.5m.");

                    if (i + 1 < block.Houses.Count)
                    {
                        Assert.IsFalse(
                            house.SharesCoreTuple(block.Houses[i + 1]),
                            $"Adjacent houses {i} and {i + 1} in {districtId} share (BodyId, WallColorId, RoofId).");
                    }
                }
            }
        }

        // =========================================================================
        // T14: NPC Diversity (420+ Adults), 30m Anti-Duplicate, Tier-A Cap & 24h Routines
        // =========================================================================
        [Test]
        public void T14_NpcDiversityAnd24hRoutines()
        {
            var gen = CreateManager<NPCAppearanceGeneratorV5>();
            Assert.IsTrue(gen.IsLoaded, "NPCAppearanceGeneratorV5 must load npc_archetypes.json & routines.json.");

            IReadOnlyList<GeneratedNpcResident> residents = gen.GenerateCityPopulation(420, worldSeed: 5000);
            Assert.GreaterOrEqual(residents.Count, 420, "Meridian City must generate >= 420 citizens.");

            // 1. All adults >= 20 years old & 16-byte deterministic seed
            for (int i = 0; i < residents.Count; i++)
            {
                GeneratedNpcResident npc = residents[i];
                Assert.IsTrue(npc.IsAdult, $"Resident {npc.NpcId} must be adult.");
                Assert.GreaterOrEqual(npc.AgeYears, 20, $"Resident {npc.NpcId} AgeYears must be >= 20.");
                Assert.IsNotNull(npc.AppearanceSeed);
                Assert.AreEqual(NPCAppearanceGeneratorV5.SeedByteLength, npc.AppearanceSeed.Length);
            }

            // 2. 30m anti-duplicate rule: <= 2/6 shared primary features for any pair within 30m
            float radiusSq = NPCAppearanceGeneratorV5.AntiDuplicateRadiusMeters * NPCAppearanceGeneratorV5.AntiDuplicateRadiusMeters;
            for (int i = 0; i < residents.Count; i++)
            {
                for (int j = i + 1; j < residents.Count; j++)
                {
                    Vector3 delta = residents[i].HomePosition - residents[j].HomePosition;
                    if (delta.sqrMagnitude <= radiusSq)
                    {
                        int shared = residents[i].Features.CountSharedPrimaryFeatures(residents[j].Features);
                        Assert.LessOrEqual(
                            shared,
                            NPCAppearanceGeneratorV5.MaxSharedPrimaryFeatures,
                            $"Residents {residents[i].NpcId} and {residents[j].NpcId} within 30m share {shared}/6 features.");
                    }
                }
            }

            // 3. Tier-A cap <= 60 even when all 420 NPCs are clustered right next to the player
            Vector3 clusterCenter = Vector3.zero;
            for (int i = 0; i < residents.Count; i++)
            {
                residents[i].CurrentPosition = clusterCenter + new Vector3((i % 10) * 1.5f, 0f, (i / 10) * 0.5f);
            }
            int activeTierA = gen.UpdateCrowdLod(clusterCenter);
            Assert.LessOrEqual(activeTierA, NPCAppearanceGeneratorV5.TierAServerCap, "Tier-A active NPCs must be capped <= 60.");
            Assert.AreEqual(activeTierA, gen.GetTierCount(CrowdLodTier.TierA));

            // 4. Morning commute (07:30) vs night home (22:00)
            gen.EvaluateDailySchedule(7.5f);
            int commutingOrWorkingMorning = 0;
            for (int i = 0; i < residents.Count; i++)
            {
                if (!residents[i].IsAtHome) commutingOrWorkingMorning++;
            }
            Assert.Greater(commutingOrWorkingMorning, 0, "At 07:30 morning commute, citizens must leave home.");

            gen.EvaluateDailySchedule(22.0f);
            int atHomeNight = 0;
            int litWindowsNight = 0;
            for (int i = 0; i < residents.Count; i++)
            {
                if (residents[i].IsAtHome) atHomeNight++;
                if (residents[i].IsHomeWindowLit) litWindowsNight++;
            }
            Assert.Greater(atHomeNight, 0, "At 22:00 night, citizens must be at home.");
            Assert.Greater(litWindowsNight, 0, "At 22:00 night, home windows should glow.");
        }

        // =========================================================================
        // T15: Production Minigames (Group A) & Machine State Controller V5
        // =========================================================================
        [Test]
        public void T15_ProductionMinigamesAndMachineStates()
        {
            var machine = CreateManager<MachineStateControllerV5>("TestMachineV5");
            machine.autoTickInUpdate = false;
            machine.cycleDurationSeconds = 5f;

            var interactor = CreateTempGo("TestPlayer");

            // 1. Interact on Idle NEVER auto-starts production
            bool loadRequested = false;
            machine.OnLoadRequested += _ => loadRequested = true;
            Assert.AreEqual(MachineStateV5.Idle, machine.CurrentState);
            machine.Interact(interactor);
            Assert.IsTrue(loadRequested, "Interact on Idle should request loading materials.");
            Assert.AreEqual(MachineStateV5.Idle, machine.CurrentState, "Interact on Idle MUST NEVER auto-start production.");
            Assert.IsFalse(machine.StartProduction(), "StartProduction must fail from Idle.");

            // 2. Full lifecycle: LoadMaterials -> StartProduction -> Fault (Jam & Overheat) -> Complete -> CollectOutput
            Assert.IsTrue(machine.LoadMaterials("rec_mix_verdis", 4, 0.75f, "mixed_verdis"));
            Assert.AreEqual(MachineStateV5.Loaded, machine.CurrentState);
            Assert.IsTrue(machine.StartProduction());
            Assert.AreEqual(MachineStateV5.Running, machine.CurrentState);

            // Trigger & resolve Jam
            Assert.IsTrue(machine.TriggerFault(MachineFaultV5.Jam));
            Assert.IsTrue(machine.HasFault);
            Assert.AreEqual(MachineFaultV5.Jam, machine.ActiveFault);
            Assert.IsTrue(machine.ResolveFault());
            Assert.IsFalse(machine.HasFault);

            // Trigger & resolve Overheat
            Assert.IsTrue(machine.TriggerFault(MachineFaultV5.Overheat));
            Assert.AreEqual(MachineFaultV5.Overheat, machine.ActiveFault);
            Assert.IsTrue(machine.ResolveFault());
            Assert.IsFalse(machine.HasFault);

            Assert.IsTrue(machine.CompleteProduction());
            Assert.AreEqual(MachineStateV5.Done, machine.CurrentState);
            Assert.IsTrue(machine.CollectOutput(out MachineBatchOutputV5 output));
            Assert.IsNotNull(output);
            Assert.AreEqual("mixed_verdis", output.outputItemId);
            Assert.AreEqual(MachineStateV5.Collected, machine.CurrentState);

            // 3. Group A Minigames: SoilAndSeedSession
            var soil = new SoilAndSeedSession(seedSlotCount: 3, difficulty: 1);
            soil.PourSoil(1.8f, 0.45f); // 0.81 inside [0.75..0.88]
            Assert.IsTrue(soil.PlaceSeed(0));
            Assert.IsTrue(soil.PlaceSeed(1));
            Assert.IsTrue(soil.PlaceSeed(2));
            Assert.IsTrue(soil.CoverSeeds());
            var soilRes = soil.FinalizePlanting();
            Assert.IsTrue(soilRes.success, "SoilAndSeedSession should succeed.");
            Assert.IsTrue(soilRes.isPerfect, "SoilAndSeedSession with optimal fill + all seeds + cover should be perfect.");

            // 4. Group A Minigames: MixingStationSwirlSession
            var mix = new MixingStationSwirlSession(targetAdditiveRatio: 0.30f, swirlRotationsRequired: 6, difficulty: 3);
            mix.PourBase(70f);
            mix.PourAdditive(30f);
            mix.AddSwirlDelta(360f * 6f);
            mix.SetCustomBrandName("Meridian Mint");
            var mixRes = mix.FinalizeMix();
            Assert.IsTrue(mixRes.success, "MixingStationSwirlSession should succeed.");
            Assert.IsTrue(mix.SynergyUnlocked, "Perfect ratio + 6 rotations should unlock synergy.");

            // 5. Group A Minigames: PillPressRhythmSession (including Jam + Unjam clearing machine fault)
            machine.ResetToIdle();
            Assert.IsTrue(machine.LoadMaterials("rec_pill_batch", 4, 0.8f, "pressed_tabs"));
            Assert.IsTrue(machine.StartProduction());

            var press = new PillPressRhythmSession(pressCycles: 4, difficulty: 4, linkedMachine: machine);
            // Force 2 misses at phase 0 -> triggers Jam
            Assert.IsFalse(press.PullLever());
            Assert.IsFalse(press.PullLever());
            Assert.IsTrue(press.IsJammed, "2 consecutive misses must jam PillPressRhythmSession.");
            Assert.AreEqual(MachineFaultV5.Jam, machine.ActiveFault, "Linked machine must enter Jam fault.");

            Assert.IsTrue(press.PullUnjamLever(1f), "PullUnjamLever must clear Jam.");
            Assert.IsFalse(press.IsJammed);
            Assert.IsFalse(machine.HasFault, "Linked machine Jam fault must be resolved by PullUnjamLever.");
        }

        // =========================================================================
        // T16: Verdis Plant & Watering Can V5
        // =========================================================================
        [Test]
        public void T16_VerdisPlantAndWateringCan()
        {
            var can = CreateManager<WateringCanV5>("TestWateringCan");
            can.waterLevel = 50f;
            can.defaultPourAmount = 25f;

            var plant = CreateManager<VerdisPlantV5>("TestVerdisPlant");
            plant.autoTickInUpdate = false;
            plant.waterEvaporationPerSecond = 0f;
            plant.growthRatePerSecond = 0.2f;
            plant.PlantSeed("verdis_seeds", initialWaterPercent: 10f);

            // 1. WateringCan depletes & triggers IsEmptyWarning until RefillAtTap()
            Assert.IsFalse(can.IsEmptyWarning);
            Assert.IsTrue(can.TryPour(plant, 25f));
            Assert.AreEqual(25f, can.waterLevel, 0.01f);
            Assert.IsTrue(can.TryPour(plant, 25f));
            Assert.AreEqual(0f, can.waterLevel, 0.01f);
            Assert.IsTrue(can.IsEmptyWarning, "Depleted watering can must raise IsEmptyWarning.");
            Assert.IsFalse(can.TryPour(plant, 10f), "Empty watering can cannot pour.");

            can.RefillAtTap();
            Assert.AreEqual(WateringCanV5.MaxWaterLevel, can.waterLevel, 0.01f);
            Assert.IsFalse(can.IsEmptyWarning, "RefillAtTap() must clear IsEmptyWarning.");

            // 2. Plant does NOT grow without light or with low water
            plant.SetWaterPercent(20f);
            plant.SetLightAvailable(true);
            plant.TickGrowth(2f);
            Assert.AreEqual(0f, plant.GrowthProgress, 0.0001f, "Plant must NOT grow below 40% water.");

            plant.SetWaterPercent(60f);
            plant.SetLightAvailable(false);
            plant.TickGrowth(2f);
            Assert.AreEqual(0f, plant.GrowthProgress, 0.0001f, "Plant must NOT grow without light.");

            // 3. Plant grows in [40..80%] water + light
            plant.SetLightAvailable(true);
            plant.TickGrowth(2f);
            Assert.Greater(plant.GrowthProgress, 0f, "Plant must grow with water in 40..80% and light.");
            Assert.IsFalse(plant.IsWilted);

            // 4. Plant wilts at <= 0% (dry)
            var dryPlant = CreateManager<VerdisPlantV5>("DryPlant");
            dryPlant.autoTickInUpdate = false;
            dryPlant.PlantSeed("verdis_seeds", initialWaterPercent: 50f);
            dryPlant.SetWaterPercent(0f);
            Assert.IsTrue(dryPlant.IsWilted, "Plant must wilt at <= 0% water.");
            Assert.AreEqual("dry", dryPlant.WiltReason);

            // 5. Plant wilts at > 90% (overwatered)
            var overwateredPlant = CreateManager<VerdisPlantV5>("OverwateredPlant");
            overwateredPlant.autoTickInUpdate = false;
            overwateredPlant.PlantSeed("verdis_seeds", initialWaterPercent: 50f);
            overwateredPlant.SetWaterPercent(95f);
            Assert.IsTrue(overwateredPlant.IsWilted, "Plant must wilt at > 90% water.");
            Assert.AreEqual("overwatered", overwateredPlant.WiltReason);
        }

        // =========================================================================
        // T17: Off-Vehicle Speed Cap V4.1 (<= 6.5 m/s & Dismount Walk Reset 3.8 m/s)
        // =========================================================================
        [Test]
        public void T17_OffVehicleSpeedCapV41()
        {
            var playerGo = CreateTempGo("SpeedTestPlayer");
            var sm = AddComponentAwake<MovementModeStateMachine>(playerGo);

            // 1. Even with Sprint + huge speed effects + food + perks + holding skate/scooter/keys in hotbar, speed <= 6.5 m/s
            float computed = MovementModeStateMachine.ComputeOffVehicleSpeed(
                OnFootStance.Sprint,
                speedEffectBonus: 2.0f,
                foodBonus: 1.5f,
                perkBonus: 1.0f,
                holdingVehicleItemInHotbar: true,
                isTwoHandCarrying: false,
                isHoldingPhone: false);

            Assert.LessOrEqual(computed, MovementModeStateMachine.OffVehicleMaxSpeedMs, "Off-vehicle speed MUST NEVER exceed 6.5 m/s.");
            Assert.AreEqual(6.5f, computed, 0.001f);

            // Holding skate/scooter/keys in hotbar gives strictly 0 bonus to walk speed
            float walkNoVehItem = MovementModeStateMachine.ComputeOffVehicleSpeed(OnFootStance.Walk, holdingVehicleItemInHotbar: false);
            float walkWithVehItem = MovementModeStateMachine.ComputeOffVehicleSpeed(OnFootStance.Walk, holdingVehicleItemInHotbar: true);
            Assert.AreEqual(walkNoVehItem, walkWithVehItem, 0.0001f, "Hotbar vehicle items must grant 0 speed bonus.");

            // Horizontal velocity clamping preserves Y while capping XZ <= 6.5 m/s
            Vector3 clamped = MovementModeStateMachine.ClampOffVehicleHorizontalVelocity(new Vector3(12f, -3.5f, 9f));
            float horizMag = new Vector2(clamped.x, clamped.z).magnitude;
            Assert.LessOrEqual(horizMag, MovementModeStateMachine.OffVehicleMaxSpeedMs + 0.001f);
            Assert.AreEqual(-3.5f, clamped.y, 0.001f);

            // 2. Mounting vehicle then dismounting resets to Walk (3.8 m/s)
            var vehGo = CreateTempGo("SpeedTestSedan");
            var veh = AddComponentAwake<VehicleControllerV5>(vehGo);
            veh.InitializeFromCatalog("veh_sedan");

            Assert.IsTrue(sm.EnterVehicleMode(MovementMode.Driver, veh, 0));
            sm.SyncMountedSpeed(20f);
            Assert.AreEqual(20f, sm.CurrentSpeedMs, 0.001f);

            sm.ExitVehicleMode();
            Assert.AreEqual(MovementMode.OnFoot, sm.CurrentMode);
            Assert.AreEqual(OnFootStance.Walk, sm.CurrentStance);
            Assert.AreEqual(MovementModeStateMachine.WalkSpeedMs, sm.CurrentSpeedMs, 0.001f, "Dismounting must reset speed to Walk 3.8 m/s.");
        }

        // =========================================================================
        // T18: 8-Slot Hotbar, Backpack Stack Bonus, Two-Hand Carry & Anti-Dupe Handoff
        // =========================================================================
        [Test]
        public void T18_Hotbar8SlotsAndAntiDupeHandoff()
        {
            var bus = CreateManager<ServerAuthorityBus>();

            var p1Go = CreateTempGo("Player1Hotbar");
            var hb1 = p1Go.AddComponent<Hotbar8System>();
            hb1.ownerClientId = 101UL;
            hb1.authorityBusOverride = bus;
            InvokePrivateMethodIfExists(hb1, "Awake");

            var p2Go = CreateTempGo("Player2Hotbar");
            var hb2 = p2Go.AddComponent<Hotbar8System>();
            hb2.ownerClientId = 102UL;
            hb2.authorityBusOverride = bus;
            InvokePrivateMethodIfExists(hb2, "Awake");

            // 1. Strictly 8 slots, no grid inventory
            Assert.AreEqual(8, hb1.SlotCount);
            Assert.IsFalse(hb1.HasGridInventory);

            // 2. sizeClass stack limits & backpack % bonus WITHOUT adding slots
            Assert.AreEqual(50, hb1.GetMaxStackForSizeClass("tiny"));
            Assert.AreEqual(20, hb1.GetMaxStackForSizeClass("small"));
            Assert.AreEqual(8, hb1.GetMaxStackForSizeClass("medium"));
            Assert.AreEqual(2, hb1.GetMaxStackForSizeClass("large"));
            Assert.AreEqual(1, hb1.GetMaxStackForSizeClass("bulky"));

            hb1.SetBackpackTier(BackpackTier.Large); // +100%
            Assert.AreEqual(8, hb1.SlotCount, "Backpack MUST NOT add hotbar slots.");
            Assert.AreEqual(16, hb1.GetMaxStackForSizeClass("medium"), "Large backpack should double medium stack to 16.");
            Assert.AreEqual(1, hb1.GetMaxStackForSizeClass("bulky"), "Bulky remains 1 even with Large backpack.");

            // 3. Two-hand carry: 0.8x speed multiplier & uses 0 hotbar slots
            Assert.IsTrue(hb1.TryStartTwoHandCarry("crate_verdis"));
            Assert.IsTrue(hb1.IsTwoHandCarrying);
            Assert.AreEqual(0.8f, hb1.TwoHandMoveSpeedMultiplier, 0.001f);
            for (int i = 0; i < hb1.SlotCount; i++)
            {
                Assert.IsTrue(hb1.GetSlot(i).IsEmpty, "Two-hand carry must occupy 0 hotbar slots.");
            }
            Assert.AreEqual("crate_verdis", hb1.StopTwoHandCarry());
            Assert.AreEqual(1f, hb1.TwoHandMoveSpeedMultiplier, 0.001f);

            // 4. Server-authoritative TryHandoffToPeer anti-dupe
            Assert.IsTrue(hb1.TryAddItem("bagged_verdis", 6, "medium"));
            bool firstHandoff = hb1.TryHandoffToPeer(101UL, 102UL, 0, hb2);
            bool secondHandoff = hb1.TryHandoffToPeer(101UL, 102UL, 0, hb2);

            Assert.IsTrue(firstHandoff, "First handoff should succeed.");
            Assert.IsFalse(secondHandoff, "Second handoff of same slot must fail (anti-dupe).");
            Assert.IsTrue(hb1.GetSlot(0).IsEmpty, "Sender slot must be empty after handoff.");
            Assert.AreEqual("bagged_verdis", hb2.GetSlot(0).itemId);
            Assert.AreEqual(6, hb2.GetSlot(0).quantity);
        }

        // =========================================================================
        // T19: Currency Clean/Dirty HUD Snapshot & Co-op Bank Transfer Anti-Fraud
        // =========================================================================
        [Test]
        public void T19_CurrencyAndCoopBankTransfer()
        {
            var bus = CreateManager<ServerAuthorityBus>();
            var currency = CreateManager<CurrencyTransferSystem>();
            currency.authorityBusOverride = bus;

            const ulong p1 = 201UL;
            const ulong p2 = 202UL;
            float p1StartClean = currency.GetCleanCash(p1);
            float p2StartClean = currency.GetCleanCash(p2);
            bus.AddCash(p1, 2500f, 900f);
            bus.AddCash(p2, 500f, 100f);

            float p1ExpectedClean = p1StartClean + 2500f;
            float p2ExpectedClean = p2StartClean + 500f;

            CashHudSnapshot snap1 = currency.GetHudSnapshot(p1);
            Assert.AreEqual(p1ExpectedClean, snap1.cleanCash, 0.01f);
            Assert.AreEqual(900f, snap1.dirtyCash, 0.01f);
            Assert.AreEqual(p1ExpectedClean + 900f, snap1.totalCash, 0.01f);

            // Valid co-op transfer
            Assert.IsTrue(currency.TryTransferCoopBank(p1, p2, 1000f));
            Assert.AreEqual(p1ExpectedClean - 1000f, currency.GetCleanCash(p1), 0.01f);
            Assert.AreEqual(p2ExpectedClean + 1000f, currency.GetCleanCash(p2), 0.01f);

            // Server rejects negative, zero, self, and overdraft transfers
            Assert.IsFalse(currency.TryTransferCoopBank(p1, p2, -250f), "Negative transfer must be rejected.");
            Assert.IsFalse(currency.TryTransferCoopBank(p1, p2, 0f), "Zero transfer must be rejected.");
            Assert.IsFalse(currency.TryTransferCoopBank(p1, p1, 100f), "Self transfer must be rejected.");
            Assert.IsFalse(currency.TryTransferCoopBank(p1, p2, 99999f), "Overdraft transfer must be rejected.");

            // Balances unchanged after rejected attempts
            Assert.AreEqual(p1ExpectedClean - 1000f, currency.GetCleanCash(p1), 0.01f);
            Assert.AreEqual(p2ExpectedClean + 1000f, currency.GetCleanCash(p2), 0.01f);
        }

        // =========================================================================
        // T20: Self-Use 16 Effects, Max 3 Concurrent, Smooth URP Volume 0f & Overdose
        // =========================================================================
        [Test]
        public void T20_SelfUse16EffectsAndOverdose()
        {
            var bus = CreateManager<ServerAuthorityBus>();
            const ulong clientId = 301UL;
            bus.AddCash(clientId, 5000f, 0f);

            var sys = CreateManager<SelfUseEffectsSystem>();
            sys.ownerClientId = clientId;
            sys.authorityBusOverride = bus;
            sys.autoTickInUpdate = false;
            sys.EnsureLoaded();

            Assert.AreEqual(16, sys.LoadedEffectCount, "effects_use.json must load all 16 effects.");
            Assert.AreEqual(3, sys.MaxConcurrentEffects, "MaxConcurrentEffects must be 3.");

            var effectIds = new List<string>();
            foreach (var def in sys.GetAllEffectDefinitions())
            {
                effectIds.Add(def.id);
            }
            Assert.GreaterOrEqual(effectIds.Count, 4);

            // Apply 3 concurrent effects with short duration (2s)
            Assert.IsTrue(sys.TryApplyEffect(effectIds[0], 2f));
            Assert.IsTrue(sys.TryApplyEffect(effectIds[1], 2f));
            Assert.IsTrue(sys.TryApplyEffect(effectIds[2], 2f));
            Assert.AreEqual(3, sys.ActiveEffectCount);

            // Tick partway -> volume weight blends up (> 0)
            sys.Tick(1f);
            Assert.Greater(sys.CurrentVolumeWeight, 0f, "Volume weight must blend > 0 while effects active.");

            // Tick past expiry + fade-out -> smooth return to exactly 0f
            for (int i = 0; i < 40; i++)
            {
                sys.Tick(0.25f);
            }
            Assert.AreEqual(0, sys.ActiveEffectCount);
            Assert.AreEqual(0f, sys.CurrentVolumeWeight, 0.0001f, "URP Volume weight must smoothly return to 0f on expiry.");

            // Advance past rapid dose window so we test a clean 4-dose overdose
            sys.Tick(sys.rapidDoseWindowSeconds + 5f);
            float cashBefore = bus.GetOrCreatePlayerState(clientId).cleanCash;

            Assert.IsTrue(sys.TryApplyEffect(effectIds[0], 30f));
            Assert.IsTrue(sys.TryApplyEffect(effectIds[1], 30f));
            Assert.IsTrue(sys.TryApplyEffect(effectIds[2], 30f));
            // 4th rapid dose triggers overdose hospital admission & fee
            bool fourthApplied = sys.TryApplyEffect(effectIds[3], 30f);
            Assert.IsFalse(fourthApplied, "4th rapid dose must trigger overdose instead of normal application.");
            Assert.AreEqual(1, sys.OverdoseHospitalAdmissions, "Overdose must increment OverdoseHospitalAdmissions.");
            Assert.Greater(sys.LastHospitalFeeCharged, 0f, "Hospital admission must deduct a fee.");
            Assert.Less(bus.GetOrCreatePlayerState(clientId).cleanCash, cashBefore, "Player cash must decrease after hospital fee.");
        }

        // =========================================================================
        // T21: Stardew Vertical-Bar Fishing, 45 Fish Catalog & CrabTrap
        // =========================================================================
        [Test]
        public void T21_StardewFishingAnd45Fish()
        {
            var catalog = new FishCatalog();
            Assert.IsTrue(catalog.LoadFromDataLocator(), "FishCatalog must load fish.json.");
            Assert.AreEqual(45, catalog.Count, "fish.json must contain exactly 45 fish (40 + 5 legendaries).");
            Assert.AreEqual(5, catalog.LegendaryCount, "fish.json must contain exactly 5 legendary fish.");

            var portFish = catalog.FilterEligibleFish("meridian_port", 19, "clear");
            Assert.Greater(portFish.Count, 0, "District/hour/weather filter must return eligible fish.");

            // Verify all 5 FishBehaviorTypes work cleanly through Cast -> Wait -> 0.6s Bite Window -> Reeling
            FishBehaviorType[] behaviors =
            {
                FishBehaviorType.Mixed,
                FishBehaviorType.Dart,
                FishBehaviorType.Smooth,
                FishBehaviorType.Sinker,
                FishBehaviorType.Floater
            };

            for (int b = 0; b < behaviors.Length; b++)
            {
                var testFish = new FishDefinition
                {
                    id = $"test_fish_{behaviors[b]}",
                    behavior = behaviors[b],
                    difficulty = 1,
                    basePrice = 100f,
                    minWeightKg = 1f,
                    maxWeightKg = 3f
                };

                var session = new StardewFishingSession(testFish, rodTier: 4, seed: 42 + b, forceTreasureChest: true);
                Assert.AreEqual(0.6f, StardewFishingSession.BiteReactionWindowSeconds, 0.0001f);

                Assert.IsTrue(session.BeginCast());
                session.Tick(0.8f);
                Assert.IsTrue(session.ReleaseCast(overrideWaitSeconds: 2.0f));
                Assert.AreEqual(FishingPhase.WaitingForBite, session.Phase);

                session.Tick(2.05f);
                Assert.AreEqual(FishingPhase.BiteWindow, session.Phase);
                Assert.AreEqual("!", session.BitePromptText);

                // Hook within 0.6s window
                session.Tick(0.25f);
                Assert.IsTrue(session.AttemptHook(), $"Hook within 0.6s window must succeed for {behaviors[b]}.");
                Assert.AreEqual(FishingPhase.Reeling, session.Phase);

                // Actively track fish with reel input
                for (int step = 0; step < 250 && !session.IsComplete; step++)
                {
                    float barCenter = session.BarBottom + session.BarHeight * 0.5f;
                    session.SetReelInput(session.FishPosition > barCenter);
                    session.Tick(0.05f);
                }

                Assert.IsTrue(
                    session.Phase == FishingPhase.Caught || session.Phase == FishingPhase.Reeling || session.Phase == FishingPhase.Escaped,
                    $"Behavior {behaviors[b]} must remain in a valid fishing phase.");
            }

            // Deterministic perfect catch + treasure chest capture verification
            var smoothFish = new FishDefinition
            {
                id = "fish_harbor_sardine",
                behavior = FishBehaviorType.Smooth,
                difficulty = 1,
                basePrice = 50f,
                minWeightKg = 0.2f,
                maxWeightKg = 0.6f
            };
            var catchSession = new StardewFishingSession(smoothFish, rodTier: 4, seed: 7, forceTreasureChest: true);
            catchSession.BeginCast();
            catchSession.Tick(1.4f);
            catchSession.ReleaseCast(overrideWaitSeconds: 2.0f);
            catchSession.Tick(2.01f);
            Assert.IsTrue(catchSession.AttemptHook());

            // Drive bar onto treasure & fish until caught
            for (int step = 0; step < 400 && !catchSession.IsComplete; step++)
            {
                float target = (!catchSession.TreasureChestCaptured && catchSession.CatchProgress > 0.45f)
                    ? catchSession.TreasurePosition
                    : catchSession.FishPosition;
                float barCenter = catchSession.BarBottom + catchSession.BarHeight * 0.5f;
                catchSession.SetReelInput(target > barCenter);
                catchSession.Tick(0.04f);
            }
            Assert.IsTrue(catchSession.IsComplete && catchSession.IsSuccess, "Smooth difficulty-1 fish should be caught.");
            Assert.GreaterOrEqual(catchSession.FinalStarRating, 2);

            // CrabTrap lifecycle
            var trap = new CrabTrap("trap_port_01", readyHours: 12f);
            Assert.IsTrue(trap.Deploy("meridian_port", baited: true));
            Assert.IsFalse(trap.AdvanceHours(6f, catalog, new System.Random(1)));
            Assert.IsTrue(trap.AdvanceHours(6f, catalog, new System.Random(1)));
            Assert.IsTrue(trap.HasCatch);
            Assert.IsTrue(trap.CollectCatch(catalog, out FishDefinition crab));
            Assert.IsNotNull(crab, "CrabTrap must yield a valid fish/shellfish from catalog.");
        }

        // =========================================================================
        // T22: 12 Interior Pockets (y=-500, FloorY >= -500.01f), Co-op Sync & Supermarket
        // =========================================================================
        [Test]
        public void T22_TwelveInteriorPocketsNoFallThrough()
        {
            var mgr = CreateManager<InteriorPocketManager>();
            Assert.IsTrue(mgr.IsLoaded, "InteriorPocketManager must load interiors.json.");
            Assert.AreEqual(12, mgr.PocketCount, "Meridian City must have all 12 Interior Pockets.");

            var player1 = CreateTempGo("PocketPlayer1");
            player1.transform.position = new Vector3(10f, 1f, 20f);
            var player2 = CreateTempGo("PocketPlayer2");
            player2.transform.position = new Vector3(12f, 1f, 20f);

            IReadOnlyList<InteriorPocketInstance> pockets = mgr.GetAllPockets();
            for (int i = 0; i < pockets.Count; i++)
            {
                InteriorPocketInstance p = pockets[i];
                Assert.GreaterOrEqual(p.FloorY, -500.01f, $"Pocket {p.InteriorId} FloorY must be >= -500.01f.");

                Assert.IsTrue(mgr.TryEnterInterior(1UL, p.InteriorId, player1), $"Failed to enter {p.InteriorId}.");
                Assert.GreaterOrEqual(player1.transform.position.y, -500.01f, $"Player fell below floor in {p.InteriorId}.");
                Assert.IsNotNull(p.FloorCollider, $"Pocket {p.InteriorId} must have a FloorCollider.");
                Assert.AreEqual(1, mgr.GetOccupancyCount(p.InteriorId));

                Assert.IsTrue(mgr.TryEnterInterior(2UL, p.InteriorId, player2), $"Co-op peer failed to enter {p.InteriorId}.");
                Assert.AreEqual(2, mgr.GetOccupancyCount(p.InteriorId));

                Assert.IsTrue(mgr.TryExitInterior(2UL, player2));
                Assert.IsTrue(mgr.TryExitInterior(1UL, player1));
                Assert.AreEqual(0, mgr.GetOccupancyCount(p.InteriorId));
            }

            // Supermarket basket -> unpaid exit triggers security alert -> paid checkout clears alert
            Assert.IsTrue(mgr.TryEnterInterior(1UL, InteriorPocketManager.SupermarketInteriorId, player1));
            Assert.IsTrue(mgr.AddItemToSupermarketBasket(1UL, "groceries_pack", 2, 60f));
            Assert.IsTrue(mgr.CheckSupermarketExitSecurity(1UL), "Unpaid supermarket basket must trigger security alert.");
            Assert.IsTrue(mgr.GetSupermarketBasket(1UL).SecurityAlertTriggered);

            Assert.IsTrue(mgr.CheckoutSupermarketBasket(1UL, out float paid));
            Assert.AreEqual(120f, paid, 0.01f);
            Assert.IsFalse(mgr.CheckSupermarketExitSecurity(1UL), "Paid basket must not trigger security alert.");
            Assert.IsTrue(mgr.TryExitInterior(1UL, player1));
        }

        // =========================================================================
        // T23: Underground Night Market Access V4 (No Password, Referral OR Trust/Fame, Blacklist)
        // =========================================================================
        [Test]
        public void T23_UndergroundNightMarketAccessV4()
        {
            var gate = CreateManager<NightMarketAccessGate>();
            Assert.IsTrue(gate.IsLoaded, "NightMarketAccessGate must load access_rules.json.");
            Assert.IsFalse(gate.UsesPassword, "V5 Underground Night Market MUST NOT use passwords.");

            // 1. Referral grants entry even with low trust/fame
            var refResult = gate.EvaluateUndergroundAccess(hasReferral: true, trust: 10, fame: 5, isBlacklisted: false);
            Assert.IsTrue(refResult.Allowed, "Valid referral must grant Night Market entry.");
            Assert.IsFalse(refResult.UsesPassword);
            Assert.AreEqual(AccessDecisionReason.GrantedByReferral, refResult.Reason);

            // 2. Trust >= 60 && Fame >= 40 grants entry without referral
            var repResult = gate.EvaluateUndergroundAccess(hasReferral: false, trust: 60, fame: 40, isBlacklisted: false);
            Assert.IsTrue(repResult.Allowed, "Trust >= 60 && Fame >= 40 must grant entry.");
            Assert.AreEqual(AccessDecisionReason.GrantedByReputation, repResult.Reason);

            // 3. Below threshold without referral denied
            var deniedResult = gate.EvaluateUndergroundAccess(hasReferral: false, trust: 59, fame: 40, isBlacklisted: false);
            Assert.IsFalse(deniedResult.Allowed, "Trust < 60 without referral must be denied.");
            Assert.AreEqual(AccessDecisionReason.DeniedInsufficientStanding, deniedResult.Reason);

            // 4. Blacklisted permanently denied even with referral + max standing
            var blacklistedResult = gate.EvaluateUndergroundAccess(hasReferral: true, trust: 100, fame: 100, isBlacklisted: true);
            Assert.IsFalse(blacklistedResult.Allowed, "Blacklisted player must be permanently denied.");
            Assert.AreEqual(AccessDecisionReason.DeniedBlacklisted, blacklistedResult.Reason);
        }

        // =========================================================================
        // T24: Main Menu Offline Local Host & 1-Click Online Host + Version Mismatch
        // =========================================================================
        [Test]
        public void T24_MenuOfflineAndOneClickOnlineHost()
        {
            var menu = CreateManager<MainMenuController>();
            Assert.IsNotNull(menu.OnlineService, "MainMenuController must bind OneClickOnlineHostService.");

            // 1. Offline local host: OpenNetworkSockets == false
            menu.OpenOfflineSetup();
            Assert.AreEqual(MenuFlowState.OfflineSetup, menu.CurrentState);
            OnlineHostSessionInfo offline = menu.StartOfflineGame("world_offline_test", "Standard", storyEnabled: true);
            Assert.IsNotNull(offline);
            Assert.AreEqual(OnlineSessionMode.OfflineLocalHost, menu.OnlineService.ActiveMode);
            Assert.IsFalse(menu.OnlineService.OpenNetworkSockets, "Offline mode MUST NOT open network sockets.");

            // 2. 1-Click Online Host generates 6-char RoomCode
            menu.OpenOnlineHub();
            OnlineHostSessionInfo online = menu.HostOnlineOneClick("world_coop_test", "HostPlayer", isPublic: true, maxPlayers: 4);
            Assert.IsNotNull(online);
            Assert.AreEqual(OnlineSessionMode.OnlineOneClickHost, menu.OnlineService.ActiveMode);
            Assert.IsTrue(menu.OnlineService.OpenNetworkSockets);
            Assert.IsFalse(string.IsNullOrEmpty(online.roomCode));
            Assert.AreEqual(6, online.roomCode.Length, "1-Click Online Host must generate a 6-character RoomCode.");

            // 3. Valid client joins
            JoinResult validJoin = menu.JoinOnlineByRoomCode(online.roomCode, online.gameVersion, "peer_02", "CoopBuddy");
            Assert.IsTrue(validJoin.succeeded, "Valid client with matching version must join.");
            Assert.AreEqual(JoinStatus.Success, validJoin.status);
            Assert.IsNotNull(validJoin.lateJoinSnapshot);

            // 4. Mismatched version returns JoinStatus.VersionMismatch
            JoinResult mismatchJoin = menu.OnlineService.TryJoinByCode(online.roomCode, "1.0.0-mismatch", "peer_03", "OldClient");
            Assert.IsFalse(mismatchJoin.succeeded, "Mismatched client version must be rejected.");
            Assert.AreEqual(JoinStatus.VersionMismatch, mismatchJoin.status);
        }

        // =========================================================================
        // T25: Perf Budget & 8-Hour Soak Audit (GTX 1060 60 FPS + perf_report.md)
        // =========================================================================
        [Test]
        public void T25_PerfBudgetAnd8HourSoak()
        {
            var perf = CreateManager<PerfBudgetManager>();
            PerfAuditReport report = perf.RunPerfBudgetAndSoakAudit(8);

            Assert.IsNotNull(report);
            Assert.AreEqual(8, report.simulatedHours);
            Assert.IsTrue(report.allBudgetsPassed, "GTX 1060 60 FPS soak audit must pass: " + string.Join("; ", report.failures));
            Assert.Less(report.avgFrameTimeMs, 16.6f, "Average frame time must be < 16.6ms (60 FPS).");
            Assert.Less(report.peakOutdoorDrawCalls, 1500, "Peak outdoor draw calls must be < 1500.");
            Assert.Less(report.ramGrowthPercent, 5.0f, "8-hour RAM growth must be < 5%.");
            Assert.IsTrue(report.ikDisabledBeyond20m, "IK must be disabled beyond 20m.");

            Assert.IsFalse(string.IsNullOrEmpty(report.reportFilePath), "perf_report.md path must be populated.");
            Assert.IsTrue(File.Exists(report.reportFilePath), $"Expected perf_report.md at {report.reportFilePath}.");
            string content = File.ReadAllText(report.reportFilePath);
            Assert.IsFalse(string.IsNullOrWhiteSpace(content), "perf_report.md must be non-empty.");
        }

        // =========================================================================
        // T26: Main Story 1-Week (48 Quests M01..M48), 5 Acts, 8 Endings & Save/Load
        // =========================================================================
        [Test]
        public void T26_MainStory1Week48QuestsAnd8Endings()
        {
            var story = CreateManager<StoryManagerV5>();
            Assert.IsTrue(story.IsInitialized, "StoryManagerV5 must initialize from V5 story JSON catalogs.");
            Assert.AreEqual(48, story.Data.MainQuestsById.Count, "Main story must load all 48 Main Quests (M01..M48).");
            Assert.AreEqual(8, story.Data.EndingsById.Count, "Endings catalog must contain 8 endings (6 Main + 2 Secret).");

            // 1. Advance through all 48 quests M01..M48 across Prologue + 5 Acts with 0 soft-locks
            Assert.IsTrue(story.StartCampaign(), "StartCampaign must start M01.");
            Assert.AreEqual("M01", story.ActiveQuestId);

            // Mid-quest Save/Load check at M01 after completing 1 objective
            MainQuestData m01 = story.Data.MainQuestsById["M01"];
            if (m01.Objectives.Count > 0)
            {
                story.CompleteObjective("M01", m01.Objectives[0].Id, autoCompleteQuest: false);
            }
            story.SetStoryFlag("flag_mid_quest_save_test", true);
            string savedJson = story.SerializeState();
            Assert.IsFalse(string.IsNullOrWhiteSpace(savedJson));

            var restoredGo = CreateTempGo("RestoredStoryManager");
            var restoredStory = restoredGo.AddComponent<StoryManagerV5>();
            restoredStory.Initialize(story.Data);
            Assert.IsTrue(restoredStory.DeserializeState(savedJson), "DeserializeState must succeed mid-quest.");
            Assert.AreEqual("M01", restoredStory.ActiveQuestId);
            Assert.IsTrue(restoredStory.HasStoryFlag("flag_mid_quest_save_test"));
            if (m01.Objectives.Count > 0)
            {
                Assert.IsTrue(restoredStory.IsObjectiveCompleted("M01", m01.Objectives[0].Id));
            }

            // Advance all 48 quests in order
            for (int q = 1; q <= 48; q++)
            {
                string qid = $"M{q:D2}";
                Assert.IsTrue(story.Data.MainQuestsById.ContainsKey(qid), $"Missing quest {qid}.");
                if (!story.IsQuestActive(qid) && !story.IsQuestCompleted(qid))
                {
                    Assert.IsTrue(story.StartQuest(qid), $"Soft-lock: could not start {qid}.");
                }
                Assert.IsTrue(story.CompleteQuest(qid), $"Soft-lock: could not complete {qid}.");
            }
            Assert.AreEqual(48, story.CompletedQuestIds.Count, "All 48 main quests must complete with 0 soft-locks.");

            // 2. Verify ALL 6 Main + 2 Secret Endings are reachable & activate PostGameFreeplayActive
            int mainEndings = 0;
            int secretEndings = 0;
            foreach (var ending in story.Data.EndingsCatalog.Endings)
            {
                if (string.Equals(ending.Category, "secret", StringComparison.OrdinalIgnoreCase)) secretEndings++;
                else mainEndings++;

                story.ResetState();
                // Satisfy every requirement of this ending cleanly
                for (int i = 0; i < ending.RequiredFlags.Count; i++)
                {
                    story.SetStoryFlag(ending.RequiredFlags[i], true);
                }
                if (ending.AnyOfFlags.Count > 0)
                {
                    story.SetStoryFlag(ending.AnyOfFlags[0], true);
                }
                foreach (var kv in ending.RequiredTrust)
                {
                    story.SetNpcTrust(kv.Key, kv.Value);
                }
                for (int lp = 1; lp <= ending.RequiredLedgerPages; lp++)
                {
                    story.RegisterCollectedLedgerPage($"ledger_page_{lp:D2}");
                }
                story.SetFame(ending.RequiredFame);

                Assert.IsTrue(story.IsEndingAvailable(ending.Id), $"Ending '{ending.Id}' must be reachable when requirements are met.");
                Assert.IsTrue(story.TriggerEnding(ending.Id), $"TriggerEnding('{ending.Id}') must succeed.");
                Assert.IsTrue(story.PostGameFreeplayActive, $"Ending '{ending.Id}' must activate PostGameFreeplayActive.");
            }

            Assert.AreEqual(6, mainEndings, "Expected 6 Main Endings.");
            Assert.AreEqual(2, secretEndings, "Expected 2 Secret Endings.");
        }

        // =========================================================================
        // T27: Vehicle Seats & Controls V4.1 (Driver disables FPSController, Passenger cannot steer)
        // =========================================================================
        [Test]
        public void T27_VehicleSeatsAndControlsV41()
        {
            var vehGo = CreateTempGo("SedanV41");
            var veh = AddComponentAwake<VehicleControllerV5>(vehGo);
            veh.InitializeFromCatalog("veh_sedan");

            var driverGo = CreateTempGo("DriverPlayer");
            var driverCc = driverGo.AddComponent<CharacterController>();
            var driverFps = driverGo.AddComponent<FPSController>();

            var passengerGo = CreateTempGo("PassengerPlayer");
            passengerGo.AddComponent<CharacterController>();

            // 1. Driver seat disables player controller
            Assert.IsTrue(veh.TryMountVehicle(driverGo, seatIndex: 0));
            Assert.IsTrue(veh.PlayerControllerDisabled, "Mounting driver seat must set PlayerControllerDisabled == true.");
            Assert.IsFalse(driverCc.enabled, "CharacterController must be disabled while mounted.");
            Assert.IsFalse(driverFps.enabled, "FPSController must be disabled while mounted.");

            // 2. Passenger (seatIndex = 1) CANNOT steer or accelerate
            Assert.IsTrue(veh.TryMountVehicle(passengerGo, seatIndex: 1));
            Assert.IsFalse(veh.TrySteerOrAccelerate(1, 1f, 0.5f, 0.1f), "Passenger seatIndex=1 MUST NOT be able to steer or accelerate.");

            // 3. Driver accelerates -> vehicle speed matches vehicle without stacking player speed
            Assert.IsTrue(veh.TrySteerOrAccelerate(0, 1f, 0f, 1.0f));
            Assert.Greater(veh.CurrentSpeedMs, 0f);
            Assert.LessOrEqual(veh.CurrentSpeedMs, veh.MaxSpeedMs + 0.001f);

            var driverSm = driverGo.GetComponent<MovementModeStateMachine>();
            Assert.IsNotNull(driverSm);
            Assert.AreEqual(veh.CurrentSpeedMs, driverSm.CurrentSpeedMs, 0.001f, "Mounted speed must equal vehicle speed without stacking.");

            // Dismount resets driver to Walk 3.8 m/s
            Assert.IsTrue(veh.TryDismountVehicle(driverGo));
            Assert.AreEqual(MovementModeStateMachine.WalkSpeedMs, driverSm.CurrentSpeedMs, 0.001f);
        }

        // =========================================================================
        // T28: Vehicle Zoned Storage V4.1 (SizeClass, Bulky, Glovebox, Anti-Dupe, Save/Load, Impound)
        // =========================================================================
        [Test]
        public void T28_VehicleZonedStorageV41()
        {
            var bus = CreateManager<ServerAuthorityBus>();

            // 1. Sedan: trunk + glovebox (Glovebox rejects Large & Bulky; Trunk rejects Bulky)
            var sedanStorage = CreateManager<VehicleStorageSystem>("SedanStorage");
            sedanStorage.authorityBusOverride = bus;
            Assert.IsTrue(sedanStorage.InitializeFromCatalog("veh_sedan"));

            Assert.IsFalse(sedanStorage.IsSizeClassAllowedInZone(VehicleStorageSystem.ZoneGlovebox, "large"), "Glovebox must reject Large.");
            Assert.IsFalse(sedanStorage.IsSizeClassAllowedInZone(VehicleStorageSystem.ZoneGlovebox, "bulky"), "Glovebox must reject Bulky.");
            Assert.IsFalse(sedanStorage.IsSizeClassAllowedInZone(VehicleStorageSystem.ZoneTrunk, "bulky"), "Trunk must reject Bulky.");

            // 1 item type per slot + sizeClass stack limits
            Assert.IsTrue(sedanStorage.TryDepositItem(VehicleStorageSystem.ZoneTrunk, "bagged_verdis", 8, "medium", clientId: 1UL, preferredSlot: 0));
            Assert.IsFalse(sedanStorage.TryDepositItem(VehicleStorageSystem.ZoneTrunk, "other_item", 1, "medium", clientId: 1UL, preferredSlot: 0), "Slot must enforce 1 item type/slot.");
            Assert.IsFalse(sedanStorage.TryDepositItem(VehicleStorageSystem.ZoneTrunk, "bagged_verdis", 1, "medium", clientId: 1UL, preferredSlot: 0), "Medium stack must cap at 8.");

            // Co-op anti-dupe slot lock: peer 2 cannot withdraw while peer 1 holds the lock
            Assert.IsFalse(sedanStorage.TryWithdrawItem(VehicleStorageSystem.ZoneTrunk, 0, 4, clientId: 2UL, out _, out _), "Co-op peer 2 must be blocked by slot lock.");
            sedanStorage.ReleaseSlotLock(VehicleStorageSystem.ZoneTrunk, 0);
            Assert.IsTrue(sedanStorage.TryWithdrawItem(VehicleStorageSystem.ZoneTrunk, 0, 4, clientId: 2UL, out string wItem, out int wQty));
            Assert.AreEqual("bagged_verdis", wItem);
            Assert.AreEqual(4, wQty);

            // 2. Van cargo_bay & Pickup truck_bed allow Bulky
            var vanStorage = CreateManager<VehicleStorageSystem>("VanStorage");
            vanStorage.authorityBusOverride = bus;
            Assert.IsTrue(vanStorage.InitializeFromCatalog("veh_van"));
            Assert.IsTrue(vanStorage.IsSizeClassAllowedInZone(VehicleStorageSystem.ZoneCargoBay, "bulky"), "cargo_bay must allow Bulky.");
            Assert.IsTrue(vanStorage.TryDepositItem(VehicleStorageSystem.ZoneCargoBay, "bulk_machine_crate", 1, "bulky", clientId: 1UL));

            var pickupStorage = CreateManager<VehicleStorageSystem>("PickupStorage");
            pickupStorage.authorityBusOverride = bus;
            Assert.IsTrue(pickupStorage.InitializeFromCatalog("veh_pickup"));
            Assert.IsTrue(pickupStorage.IsSizeClassAllowedInZone(VehicleStorageSystem.ZoneTruckBed, "bulky"), "truck_bed must allow Bulky.");

            // 3. Save/Load preserves contents
            string savedJson = vanStorage.SerializeToJson();
            var restoredVan = CreateManager<VehicleStorageSystem>("RestoredVanStorage");
            Assert.IsTrue(restoredVan.DeserializeFromJson(savedJson));
            Assert.AreEqual(1, restoredVan.GetTotalStoredItemCount(), "Save/Load must preserve vehicle storage contents.");

            // 4. ImpoundVehicle() wipes all contents
            int wiped = restoredVan.ImpoundVehicle();
            Assert.AreEqual(1, wiped);
            Assert.AreEqual(0, restoredVan.GetTotalStoredItemCount(), "ImpoundVehicle() must wipe all stored items.");
        }

        // =========================================================================
        // T29: All 7 Group B (Underworld) + All 4 Group D (Street/Pub) Minigames
        // =========================================================================
        [Test]
        public void T29_Underworld7AndStreet4Minigames()
        {
            // --- Group B (7 Underworld Minigames) ---
            // B1. StreetHaggle
            var haggle = new StreetHaggleSession("npc_cust_01", basePrice: 100f, productQuality01: 0.9f);
            Assert.IsTrue(haggle.ExecuteTurn(StreetHaggleAction.OfferFreeSample));
            Assert.IsTrue(haggle.ExecuteTurn(StreetHaggleAction.CloseFairDeal));
            Assert.IsTrue(haggle.IsComplete && haggle.IsSuccess);
            Assert.Greater(haggle.FinalSalePrice, 100f);

            // B2. SyndicatePokerFace
            var pokerFace = new SyndicatePokerFaceSession("italian_mafia", new BossTraitProfile(80f, 70f, 30f));
            pokerFace.PlayTacticCard(SyndicateTacticCard.AppealToHonor);
            pokerFace.PlayTacticCard(SyndicateTacticCard.CleverConcession);
            pokerFace.PlayTacticCard(SyndicateTacticCard.WagerTurf);
            if (!pokerFace.IsComplete) pokerFace.PlayTacticCard(SyndicateTacticCard.DropIntel);
            Assert.IsTrue(pokerFace.IsComplete && pokerFace.IsSuccess);
            Assert.GreaterOrEqual(pokerFace.DiscountPercentEarned, 20f);

            // B3. LedgerAudit
            var ledger = new LedgerAuditSession(dirtyCashToLaunder: 2000f, capPerFront: 2000f, difficulty: 3);
            Assert.IsTrue(ledger.AllocateDirtyCash("dining_receipts", 1000f));
            Assert.IsTrue(ledger.AllocateDirtyCash("laundry_tickets", 1000f));
            var ledgerRes = ledger.SubmitLedger();
            Assert.IsTrue(ledgerRes.success);
            Assert.AreEqual(2000f, ledger.LaunderedCleanCash, 0.01f);

            // B4. LockpickAndSafe (both Lockpick & SafeDial)
            var lockpick = new LockpickAndSafeSession(LockSafeMode.Lockpick, difficulty: 3, sweetSpotCenterDeg: 72f);
            lockpick.SetPickAngle(72f);
            lockpick.ApplyTension(1.5f);
            Assert.IsTrue(lockpick.IsComplete && lockpick.IsSuccess);

            var safeDial = new LockpickAndSafeSession(LockSafeMode.SafeDial, difficulty: 3, safeCombination: new[] { 10, 25, 45 });
            Assert.IsTrue(safeDial.RotateDial(10) && safeDial.ConfirmDialNumber());
            Assert.IsTrue(safeDial.RotateDial(25) && safeDial.ConfirmDialNumber());
            Assert.IsTrue(safeDial.RotateDial(45) && safeDial.ConfirmDialNumber());
            Assert.IsTrue(safeDial.IsComplete && safeDial.IsSuccess);

            // B5. HotwireAndSerialScrub (both Hotwire & SerialScrub)
            var hotwire = new HotwireAndSerialScrubSession(HotwireScrubMode.Hotwire, difficulty: 3, wireMapping: new[] { 2, 0, 1 });
            Assert.IsTrue(hotwire.ConnectWirePair(0, 2));
            Assert.IsTrue(hotwire.ConnectWirePair(1, 0));
            Assert.IsTrue(hotwire.ConnectWirePair(2, 1));
            Assert.IsTrue(hotwire.IsComplete && hotwire.IsSuccess);

            var scrub = new HotwireAndSerialScrubSession(HotwireScrubMode.SerialScrub, difficulty: 3);
            for (int i = 0; i < 80 && !scrub.IsComplete; i++)
            {
                scrub.GrindStep(holdingGrinder: scrub.GrinderHeat < 0.65f, deltaTime: 0.25f);
            }
            Assert.IsTrue(scrub.IsComplete && scrub.IsSuccess && !scrub.IsHot, "SerialScrub must clear IsHot = false.");

            // B6. BugSweep
            var bugSweep = new BugSweepSession(new Vector3(5f, 0f, 5f));
            float farHz = bugSweep.UpdateScannerPosition(new Vector3(15f, 0f, 5f));
            float nearHz = bugSweep.UpdateScannerPosition(new Vector3(5.2f, 0f, 5f));
            Assert.Greater(nearHz, farHz);
            Assert.IsTrue(bugSweep.IsBugLocated);
            Assert.IsTrue(bugSweep.PlantFalseIntel());
            Assert.AreEqual(BugResolutionChoice.PlantedFalseIntel, bugSweep.Resolution);

            // B7. CourtroomShowdown (3 rounds with Mira)
            var court = new CourtroomShowdownSession(hasLawyerMira: true, miraTrust01: 0.9f);
            Assert.IsTrue(court.SubmitDefense(DefenseOptionType.RebuttalEvidence));
            Assert.IsTrue(court.SubmitDefense(DefenseOptionType.ProceduralLoophole));
            Assert.IsTrue(court.SubmitDefense(DefenseOptionType.AlibiWitness));
            Assert.IsTrue(court.IsComplete && court.IsSuccess);
            Assert.IsTrue(court.AssetSeizurePrevented);

            // --- Group D (4 Street & Pub Minigames) ---
            // D1. NightMarketRingToss
            Assert.IsTrue(NightMarketRingTossSession.IsNightMarketOpen(22));
            var ringToss = new NightMarketRingTossSession(difficulty: 2, targetYawDeg: 0f, targetPower01: 0.65f);
            for (int i = 0; i < 5; i++)
            {
                Assert.IsTrue(ringToss.ThrowRing(0f, 0.65f));
            }
            Assert.IsTrue(ringToss.IsComplete && ringToss.IsSuccess);
            Assert.GreaterOrEqual(ringToss.EarnedRewards.Count, 1);

            // D2. PubDartsAndPool (Darts301 & EightBallPool)
            var darts = new PubDartsAndPoolSession(PubGameMode.Darts301, wagerPot: 150f);
            for (int i = 0; i < 5; i++) darts.ThrowDart(20, 3); // 300 pts -> 1 remaining
            darts.ThrowDart(1, 1); // exact 0
            Assert.IsTrue(darts.IsComplete && darts.IsSuccess);

            var pool = new PubDartsAndPoolSession(PubGameMode.EightBallPool, wagerPot: 200f);
            for (int i = 0; i < 7; i++) Assert.IsTrue(pool.TakePoolShot(0.95f, 0.6f, targetEightBall: false));
            Assert.IsTrue(pool.TakePoolShot(0.95f, 0.6f, targetEightBall: true));
            Assert.IsTrue(pool.IsComplete && pool.IsSuccess && pool.EightBallPocketed);

            // D3. UndergroundPokerDiceCoop
            var table = new UndergroundPokerDiceCoopSession(UndergroundTableMode.TexasHoldemUnderground, TableWagerType.Cash, seed: 99);
            Assert.IsTrue(table.AddPlayer(1UL, "Alice"));
            Assert.IsTrue(table.AddPlayer(2UL, "Bob"));
            Assert.IsTrue(table.PlaceCashWager(1UL, 500f));
            Assert.IsTrue(table.PlaceCashWager(2UL, 500f));
            table.SetPlayerHandScore(1UL, 950);
            table.SetPlayerHandScore(2UL, 400);
            Assert.AreEqual(1UL, table.ResolveShowdown(localPlayerId: 1UL));
            Assert.IsTrue(table.IsComplete && table.IsSuccess);

            // D4. HomeCookingAndStreetRace (both modes)
            var cook = new HomeCookingAndStreetRaceSession(LifeRaceMode.HomeCooking, "food_street_noodles");
            cook.SetBurnerLevel(0.60f);
            for (int i = 0; i < 3; i++)
            {
                cook.TriggerTossPrompt();
                Assert.IsTrue(cook.PerformPanToss());
            }
            for (int t = 0; t < 16 && !cook.IsComplete; t++) cook.Tick(1f);
            Assert.IsTrue(cook.IsComplete && cook.IsSuccess);
            Assert.Greater(cook.FoodBuffBonus, 0f);

            Assert.IsTrue(HomeCookingAndStreetRaceSession.IsVehicleAllowed("skateboard"));
            var race = new HomeCookingAndStreetRaceSession(LifeRaceMode.StreetRace, "skateboard");
            for (int cp = 0; cp < 12; cp++)
            {
                Assert.IsTrue(race.PassCheckpoint(cp, 4.0f));
            }
            Assert.IsTrue(race.IsComplete && race.IsSuccess);
            Assert.Greater(race.CleanCashPrize, 0f);
            Assert.Greater(race.FameBonusEarned, 0);
        }

        // =========================================================================
        // T30: 7 Play Days Pacing & 12 Major Choices (+ Co-op Split -> flag_crew_fractured)
        // =========================================================================
        [Test]
        public void T30_SevenDayPacingAnd12MajorChoices()
        {
            var story = CreateManager<StoryManagerV5>();
            Assert.IsTrue(story.IsInitialized);

            // 1. Verify all 7 Play Days exist and contain quests
            Assert.AreEqual(7, story.Data.PlayDaysByNumber.Count, "Campaign must define all 7 Play Days.");
            for (int day = 1; day <= 7; day++)
            {
                Assert.IsTrue(story.Data.PlayDaysByNumber.ContainsKey(day), $"Missing Play Day {day}.");
                Assert.Greater(story.Data.PlayDaysByNumber[day].QuestIds.Count, 0, $"Play Day {day} must have quests.");
            }

            // 2. Verify all 12 Major Choices record & set branch flags cleanly
            Assert.AreEqual(12, story.Data.MajorChoicesById.Count, "Campaign must define all 12 Major Choices.");
            foreach (var kv in story.Data.MajorChoicesById)
            {
                MajorChoiceData choice = kv.Value;
                Assert.GreaterOrEqual(choice.Options.Count, 2, $"Major choice '{choice.Id}' must have >= 2 options.");
                string optionId = choice.Options[0].Id;
                Assert.IsTrue(story.RecordMajorChoice(choice.Id, optionId), $"Failed recording major choice '{choice.Id}'.");
                Assert.IsTrue(story.HasRecordedMajorChoice(choice.Id));
            }
            Assert.AreEqual(12, story.RecordedMajorChoices.Count);

            // 3. Co-op split vote -> sets flag_crew_fractured
            story.ResetState();
            story.SubmitCoopVote(1UL, StoryManagerV5.ChoiceCrewUnityId, "stay_united");
            CoopVoteResolution res = story.SubmitCoopVote(2UL, StoryManagerV5.ChoiceCrewUnityId, "split_crew");
            Assert.IsTrue(res.IsSplit, "50/50 co-op vote must be detected as split.");
            Assert.IsTrue(res.IsDeepSplit, "Split on choice_12_crew_unity must trigger deep split.");
            Assert.IsTrue(story.HasStoryFlag(StoryManagerV5.FlagCrewFractured), "Co-op deep split must set flag_crew_fractured.");
        }

        // =========================================================================
        // T31: Endgame 1-Month+ Arcs (Origins, Factions, Districts, Regulars, Ledger, Turf, Ops, 84 Achievements)
        // =========================================================================
        [Test]
        public void T31_Endgame1MonthPlusArcsAndTurf()
        {
            var story = CreateManager<StoryManagerV5>();
            var endgame = CreateManager<SideQuestAndEndgameManager>();
            endgame.Initialize(story.Data, story);

            // 1. Exact V5 catalog counts
            Assert.AreEqual(8, endgame.Data.OriginsById.Count, "Expected 8 Origin Arcs.");
            Assert.AreEqual(32, endgame.Data.OriginQuestsById.Count, "Expected 32 Origin Quests.");
            Assert.AreEqual(7, endgame.Data.FactionArcsById.Count, "Expected 7 Faction Arcs.");
            Assert.AreEqual(42, endgame.Data.FactionQuestsById.Count, "Expected 42 Faction Quests.");
            Assert.AreEqual(16, endgame.Data.DistrictArcsById.Count, "Expected 16 District Arcs.");
            Assert.AreEqual(48, endgame.Data.DistrictQuestsById.Count, "Expected 48 District Quests.");
            Assert.AreEqual(12, endgame.Data.RegularsByNpcId.Count, "Expected 12 Regulars.");
            Assert.AreEqual(12, endgame.Data.LedgerPagesById.Count, "Expected 12 Meridian Ledger Pages.");
            Assert.AreEqual(16, endgame.TurfByDistrict.Count, "Expected Dynamic Turf Control across 16 districts.");
            Assert.AreEqual(84, endgame.Data.AchievementsById.Count, "Expected 84 Achievements.");

            // 2. Origin selection + perk + quest completion
            string firstOriginId = endgame.Data.OriginsCatalog.Origins[0].Id;
            Assert.IsTrue(endgame.SelectOrigin(firstOriginId));
            Assert.IsNotNull(endgame.ActiveOriginPerk);
            var availableOriginQuests = endgame.GetAvailableOriginQuests();
            Assert.Greater(availableOriginQuests.Count, 0);
            Assert.IsTrue(endgame.CompleteOriginQuest(availableOriginQuests[0].Id));

            // 3. Collect all 12 Meridian Ledger pages
            foreach (var pageId in endgame.Data.LedgerPagesById.Keys)
            {
                Assert.IsTrue(endgame.CollectLedgerPage(pageId));
            }
            Assert.AreEqual(12, endgame.CollectedLedgerPageCount);
            Assert.AreEqual(0, endgame.GetMissingLedgerPages().Count);

            // 4. Dynamic Turf Control + Defense + Rival Pushback + Weekly Tribute
            string firstDistrict = null;
            foreach (var dId in endgame.TurfByDistrict.Keys)
            {
                firstDistrict = dId;
                break;
            }
            Assert.IsNotNull(firstDistrict);
            Assert.IsTrue(endgame.ModifyDistrictControl(firstDistrict, 80f));
            Assert.IsTrue(endgame.AssignDistrictDefense(firstDistrict, 1, 1, 1));
            Assert.Greater(endgame.GetCityWideControlPercent(), 0f);
            Assert.Greater(endgame.CollectWeeklyTurfTribute(), 0);
            var pushback = endgame.SimulateRivalPushback(weekNumber: 2);
            Assert.Greater(pushback.Count, 0);

            // 5. Weekly Syndicate Ops rotation across weeks
            var week1Ops = endgame.GenerateWeeklyOps(1);
            var week2Ops = endgame.GenerateWeeklyOps(2);
            Assert.AreEqual(3, week1Ops.Count, "Weekly Syndicate Ops must generate 3 ops per week.");
            Assert.AreEqual(3, week2Ops.Count);
            Assert.Greater(week2Ops[0].DifficultyMultiplier, week1Ops[0].DifficultyMultiplier, "Week 2 ops must scale difficulty.");
            Assert.IsTrue(endgame.CompleteWeeklyOp(week2Ops[0].InstanceId));

            // 6. Unlock Achievement
            string firstAchId = endgame.Data.EndgameWeeklyCatalog.Achievements[0].Id;
            Assert.IsTrue(endgame.UnlockAchievement(firstAchId));
            Assert.IsTrue(endgame.IsAchievementUnlocked(firstAchId));
            Assert.Greater(endgame.TotalAchievementPoints, 0);
        }

        // =========================================================================
        // T32: 22 V5 Hero NPC UIs (8 Canonical theme_* IDs) & Dedicated Server + build_game.py
        // =========================================================================
        [Test]
        public void T32_V5HeroUIsAndDedicatedServer()
        {
            // 1. V5HeroUIResolver: all 22 V5 Hero NPCs across all 8 canonical theme_* IDs
            var resolver = CreateManager<V5HeroUIResolver>();
            Assert.IsTrue(resolver.IsLoaded, "V5HeroUIResolver must load special_npcs.json.");
            Assert.IsTrue(V5HeroUIResolver.HasAllCanonicalV5Themes(), "All 8 canonical V5 theme_* IDs must be registered.");

            IReadOnlyList<V5HeroNpcDef> heroes = resolver.GetAllV5Heroes();
            Assert.AreEqual(V5HeroUIResolver.ExpectedV5HeroCount, heroes.Count, "Expected exactly 22 V5 Hero NPCs.");

            var seenThemes = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < heroes.Count; i++)
            {
                V5HeroNpcDef hero = heroes[i];
                Assert.IsTrue(resolver.TryResolveHeroUI(hero.id, out HeroUIResolution res), $"Failed resolving UI for hero '{hero.id}'.");
                Assert.IsNotNull(res);
                Assert.IsFalse(res.UsedFallbackUI, $"Hero '{hero.id}' MUST NOT use fallback UI.");
                Assert.IsNotNull(res.PortraitTexture, $"Hero '{hero.id}' must resolve a non-null PortraitTexture.");
                StringAssert.StartsWith("theme_", res.UiThemeId, $"Hero '{hero.id}' must use a canonical V5 theme_* ID.");
                seenThemes.Add(res.UiThemeId);
            }
            Assert.AreEqual(8, seenThemes.Count, "All 8 canonical V5 theme_* IDs must be covered across the 22 Hero NPCs.");

            // 2. DedicatedServerHost CLI init + admin commands (status, save, broadcast, kick, ban)
            string tempConfigPath = Path.Combine(Path.GetTempPath(), $"schedulei_v5_test_server_{Guid.NewGuid():N}.json");
            _tempFilesToDelete.Add(tempConfigPath);

            var server = CreateManager<DedicatedServerHost>();
            bool started = server.InitializeFromCommandLine(new[]
            {
                "-batchmode", "-nographics",
                "-config", tempConfigPath,
                "-port", "7788",
                "-maxplayers", "8",
                "-world", "world_v5_test"
            });
            Assert.IsTrue(started && server.IsRunning, "DedicatedServerHost must initialize and run from CLI args.");
            Assert.AreEqual(7788, server.ServerConfig.port);
            Assert.AreEqual("world_v5_test", server.ServerConfig.worldId);

            Assert.IsTrue(server.RegisterConnectedPeer(10UL, "player_alpha", "Alpha"));
            Assert.IsTrue(server.RegisterConnectedPeer(11UL, "player_bravo", "Bravo"));

            string statusResp = server.ExecuteAdminCommand("status");
            StringAssert.Contains("world_v5_test", statusResp);

            string saveResp = server.ExecuteAdminCommand("save");
            StringAssert.StartsWith("OK:", saveResp);
            Assert.GreaterOrEqual(server.AutosaveCount, 1);

            string broadcastResp = server.ExecuteAdminCommand("broadcast Server restart in 5m");
            StringAssert.StartsWith("OK:", broadcastResp);
            Assert.AreEqual("Server restart in 5m", server.LastBroadcastMessage);

            string kickResp = server.ExecuteAdminCommand("kick player_alpha");
            StringAssert.StartsWith("OK:", kickResp);
            Assert.AreEqual(1, server.ConnectedPeerCount);

            string banResp = server.ExecuteAdminCommand("ban player_bravo");
            StringAssert.StartsWith("OK:", banResp);
            Assert.IsTrue(server.IsPlayerBanned("player_bravo"));
            Assert.IsFalse(server.RegisterConnectedPeer(12UL, "player_bravo", "Bravo"), "Banned player must be rejected on rejoin.");

            // 3. Verify Pipeline/tools/build_game.py exists
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string buildScriptPath = Path.Combine(projectRoot, "Pipeline", "tools", "build_game.py");
            Assert.IsTrue(File.Exists(buildScriptPath), $"Expected build_game.py at {buildScriptPath}.");
        }
    }
}
