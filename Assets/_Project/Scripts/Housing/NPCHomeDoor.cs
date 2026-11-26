using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Player;

namespace ScheduleI.Housing
{
    public enum DoorKnockScenario
    {
        None = 0,
        HomeReady = 1,
        Away = 2,
        AngryLateOrSpam = 3,
        PeepholeGate = 4
    }

    /// <summary>
    /// Full Schedule I Door-Knocking loop implementing all 4 scenarios:
    /// 1) Home & Ready: Unlock SFX -> Door_Pivot 0->85 deg -> NPC at Doorstep_Anchor (NPC_Door_Open_Greet) -> Camera Zoom -> Quick Action Menu
    /// 2) Away/Work: Subtitle "Không có ai ở nhà..." + schedule hint if known in Contacts
    /// 3) Late night / Low trust / Spam 3x: Door stays shut, angry speech bubble, -Trust, 3rd spam reports to police (+Heat)
    /// 4) Black Market / Faction Peephole: Peephole_Slide opens + NPC_Door_Peek_Suspicious -> requires Weekly Password, Faction Intro, or Bribe
    /// </summary>
    public class NPCHomeDoor : MonoBehaviour, IInteractable
    {
        [Header("Identity (matched with npc_houses_schedules.json)")]
        public string doorId = "door_apt_01";
        public string ownerNpcId = "npc_customer_01";
        public string displayNpcName = "Cư dân";
        public string roomNumber = "101";
        public bool isMetalDoor = false;
        public bool isPeepholeDoor = false;
        public string factionId = "";

        [Header("Timing & Balance")]
        [Tooltip("1.5 - 3.0s in normal play; set to 0 for instant PlayMode testing.")]
        public float responseDelay = 1.6f;
        public float doorOpenAngle = 85f;
        public float doorSwingSpeed = 5f;
        public float peepholeSlideOffsetX = 0.14f;
        public float bribeCost = 250f;
        public int requiredFactionRepForIntro = 25;
        public int lowTrustThreshold = -20;

        [Header("Standard Hierarchy References (auto-resolved if null)")]
        public Transform doorPivot;
        public Transform peepholeSlide;
        public Renderer windowGlowMesh;
        public Transform doorstepAnchor;
        public Transform playerKnockAnchor;
        public Transform dropBoxMount;
        public GameObject npcPrefabOrSceneInstance;

        [Header("Window Glow Visuals")]
        public Color windowGlowOnColor = new Color(1.0f, 0.82f, 0.45f) * 2.2f;
        public Color windowGlowOffColor = Color.black;

        public bool IsWindowLit { get; private set; }
        public bool IsDoorOpen { get; private set; }
        public bool IsPeepholeOpen { get; private set; }
        public bool IsPeepholeUnlocked { get; private set; }
        public bool IsMenuOpen { get; private set; }
        public bool IsPeepholeUiOpen { get; private set; }
        public DoorKnockScenario LastScenario { get; private set; } = DoorKnockScenario.None;

        public event Action<NPCHomeDoor, DoorKnockScenario> OnKnockResolved;
        public event Action<NPCHomeDoor, string> OnQuickActionExecuted;

        private readonly List<float> _recentKnockTimestamps = new List<float>();
        private Quaternion _doorClosedRot;
        private Quaternion _doorTargetRot;
        private Vector3 _peepholeClosedLocalPos;
        private Vector3 _peepholeTargetLocalPos;
        private GameObject _activeNpcInstance;
        private bool _isKnocking;
        private bool _isHighlighted;

        // UI state
        private string _subtitleText;
        private float _subtitleTimer;
        private string _angryBubbleText;
        private float _angryBubbleTimer;
        private string _passwordInput = "";
        private string _peepholeFeedback = "";
        private string _actionFeedback = "";

        public string InteractionPrompt
        {
            get
            {
                string lightIcon = isPeepholeDoor ? "[Lỗ nhìn]" : (IsWindowLit ? "[Đèn sáng]" : "[Đèn tắt]");
                string npcLabel = GetResolvedNpcName();
                string roomLabel = string.IsNullOrEmpty(roomNumber) ? doorId : $"Phòng {roomNumber}";
                return $"[E] Gõ cửa — {npcLabel} ({roomLabel}) {lightIcon}";
            }
        }

        public bool RequiresHold => false;
        public float HoldDuration => 0f;

        private void Awake()
        {
            AutoResolveHierarchy();
            if (doorPivot != null)
            {
                _doorClosedRot = doorPivot.localRotation;
                _doorTargetRot = _doorClosedRot;
            }
            if (peepholeSlide != null)
            {
                _peepholeClosedLocalPos = peepholeSlide.localPosition;
                _peepholeTargetLocalPos = _peepholeClosedLocalPos;
            }
        }

        private void Start()
        {
            SyncMetadataFromRegistry();
            if (NPCScheduleSystem.Instance != null)
                NPCScheduleSystem.Instance.RegisterDoor(this);
        }

        private void OnDestroy()
        {
            if (NPCScheduleSystem.Instance != null)
                NPCScheduleSystem.Instance.UnregisterDoor(this);
        }

        private void Update()
        {
            if (_subtitleTimer > 0f) _subtitleTimer -= Time.deltaTime;
            if (_angryBubbleTimer > 0f) _angryBubbleTimer -= Time.deltaTime;

            if (doorPivot != null)
                doorPivot.localRotation = Quaternion.Slerp(doorPivot.localRotation, _doorTargetRot, Time.deltaTime * doorSwingSpeed);

            if (peepholeSlide != null)
                peepholeSlide.localPosition = Vector3.Lerp(peepholeSlide.localPosition, _peepholeTargetLocalPos, Time.deltaTime * 8f);
        }

        // ======================== SETUP & HIERARCHY ========================

        public void AutoResolveHierarchy()
        {
            if (doorPivot == null) doorPivot = FindDeepChild(transform, "Door_Pivot");
            if (peepholeSlide == null) peepholeSlide = FindDeepChild(transform, "Peephole_Slide");
            if (doorstepAnchor == null) doorstepAnchor = FindDeepChild(transform, "Doorstep_Anchor");
            if (playerKnockAnchor == null) playerKnockAnchor = FindDeepChild(transform, "Player_Knock_Anchor");
            if (dropBoxMount == null) dropBoxMount = FindDeepChild(transform, "DropBox_Mount");

            if (windowGlowMesh == null)
            {
                Transform win = FindDeepChild(transform, "Window_Glow_Mesh");
                if (win != null) windowGlowMesh = win.GetComponent<Renderer>();
            }
        }

        public void SyncMetadataFromRegistry()
        {
            var reg = GameDataRegistry.Instance;
            if (reg == null) return;
            if (!reg.IsLoaded) reg.LoadAllData();

            var house = !string.IsNullOrEmpty(doorId) ? reg.GetHouseByDoor(doorId) : null;
            if (house == null && !string.IsNullOrEmpty(ownerNpcId))
                house = reg.GetHouseByNpc(ownerNpcId);

            if (house != null)
            {
                doorId = house.doorId;
                ownerNpcId = house.ownerNpcId;
                if (!string.IsNullOrEmpty(house.doorNumber))
                    roomNumber = house.doorNumber;
                if (house.hasPeephole)
                {
                    isPeepholeDoor = true;
                    isMetalDoor = true;
                }
            }

            var npc = !string.IsNullOrEmpty(ownerNpcId) ? reg.GetSpecialNpc(ownerNpcId) : null;
            if (npc != null)
            {
                if (npc.doorPasswordRequired)
                {
                    isPeepholeDoor = true;
                    isMetalDoor = true;
                }
                if (string.IsNullOrEmpty(factionId) && !string.IsNullOrEmpty(npc.group) && npc.group != "black_market")
                    factionId = npc.group;

                string localized = LocalizationManager.GetText(npc.nameKey);
                if (!string.IsNullOrEmpty(localized) && localized != npc.nameKey)
                    displayNpcName = localized;
            }
        }

        public void SetWindowGlow(bool lit)
        {
            IsWindowLit = lit;
            if (windowGlowMesh == null) return;

            Material mat = windowGlowMesh.material;
            if (mat == null) return;

            if (lit)
            {
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor"))
                    mat.SetColor("_EmissionColor", windowGlowOnColor);
            }
            else
            {
                if (mat.HasProperty("_EmissionColor"))
                    mat.SetColor("_EmissionColor", windowGlowOffColor);
            }
        }

        // ======================== IINTERACTABLE ========================

        public void SetHighlighted(bool on)
        {
            _isHighlighted = on;
        }

        public void Interact(GameObject interactor)
        {
            Knock(interactor);
        }

        public void Knock(GameObject interactor = null)
        {
            if (_isKnocking || IsMenuOpen || IsPeepholeUiOpen) return;
            StartCoroutine(KnockSequenceRoutine(interactor));
        }

        private IEnumerator KnockSequenceRoutine(GameObject interactor)
        {
            _isKnocking = true;

            // 1. Trigger FPS_Interact_Knock animation
            FPSArmsController arms = interactor != null
                ? interactor.GetComponentInChildren<FPSArmsController>()
                : (FPSController.Instance != null ? FPSController.Instance.armsController : null);
            if (arms != null)
                arms.TriggerKnock();

            // 2. Play 3-beat 3D knock SFX
            string knockSfx = isMetalDoor ? "SFX_Door_Knock_Metal" : "SFX_Door_Knock_Wood";
            Vector3 sfxPos = doorPivot != null ? doorPivot.position : transform.position;
            SimpleAudioPlayer.PlaySfx3D(knockSfx, sfxPos);

            float delay = Mathf.Max(0f, responseDelay);
            if (delay > 0f)
                yield return new WaitForSeconds(delay);

            // 3. Evaluate the 4 Knock Scenarios
            EvaluateKnockOutcome();
            _isKnocking = false;
        }

        private void EvaluateKnockOutcome()
        {
            var sched = NPCScheduleSystem.Instance;
            var bus = ServerAuthorityBus.Instance;
            ulong clientId = bus != null ? bus.LocalClientId : 0UL;

            var rules = sched != null ? sched.GetKnockRules() : new KnockRulesDef
            {
                spamKnockThreshold = 3,
                spamKnockWindowSeconds = 12f,
                lateNightHeatPenalty = 8f,
                spamKnockTrustPenalty = -5
            };

            // Track spam knocks within window
            float now = Time.time;
            _recentKnockTimestamps.RemoveAll(t => now - t > rules.spamKnockWindowSeconds);
            _recentKnockTimestamps.Add(now);

            int spamThreshold = Mathf.Min(3, Mathf.Max(2, rules.spamKnockThreshold));
            bool isSpamKnock = _recentKnockTimestamps.Count >= spamThreshold;

            int trust = bus != null ? bus.GetOrCreatePlayerState(clientId).GetNpcTrust(ownerNpcId) : 0;
            bool isLowTrust = trust < lowTrustThreshold;
            bool isLateNight = sched != null && sched.IsLateNight();
            bool isSleeping = sched != null && sched.IsNpcSleeping(ownerNpcId);

            // Scenario 3: Spam 3x / Low Trust / Late Night while sleeping (non-peephole residential)
            if (isSpamKnock || isLowTrust || (isLateNight && isSleeping && !isPeepholeDoor))
            {
                TriggerScenario3_AngryLateOrSpam(isSpamKnock, isLateNight, isLowTrust, rules);
                return;
            }

            // Scenario 4: Black Market / Faction Peephole Gate
            if (isPeepholeDoor && !IsPeepholeUnlocked)
            {
                bool available = sched == null || sched.IsNpcAtDoorAvailable(ownerNpcId, true);
                if (!available)
                {
                    TriggerScenario2_Away();
                    return;
                }
                TriggerScenario4_PeepholeGate();
                return;
            }

            // Scenario 2: Away / Work / Hangout
            bool isHome = sched == null || sched.IsNpcAtDoorAvailable(ownerNpcId, isPeepholeDoor);
            if (!isHome)
            {
                TriggerScenario2_Away();
                return;
            }

            // Scenario 1: Home & Ready
            TriggerScenario1_HomeReady();
        }

        // ======================== 4 SCENARIO IMPLEMENTATIONS ========================

        private void TriggerScenario1_HomeReady()
        {
            LastScenario = DoorKnockScenario.HomeReady;
            Vector3 sfxPos = doorPivot != null ? doorPivot.position : transform.position;

            SimpleAudioPlayer.PlaySfx3D("SFX_Door_Unlock_Bolt", sfxPos);
            SimpleAudioPlayer.PlaySfx3D("SFX_Door_Open_Creak", sfxPos);

            IsDoorOpen = true;
            if (doorPivot != null)
                _doorTargetRot = _doorClosedRot * Quaternion.Euler(0f, doorOpenAngle, 0f);

            PositionAndAnimateNpc("NPC_Door_Open_Greet");

            if (FPSController.Instance != null)
            {
                FPSController.Instance.SetCameraZoom(true, 48f);
                FPSController.Instance.SetInputLocked(true, true);
            }

            _actionFeedback = $"\"{GetResolvedNpcName()}: Có chuyện gì thế?\"";
            IsMenuOpen = true;
            OnKnockResolved?.Invoke(this, LastScenario);
        }

        private void TriggerScenario2_Away()
        {
            LastScenario = DoorKnockScenario.Away;
            Vector3 sfxPos = doorPivot != null ? doorPivot.position : transform.position;
            SimpleAudioPlayer.PlaySfx3D("SFX_Door_Locked_Rattle", sfxPos);

            string msg = "Không có ai ở nhà...";
            if (NPCScheduleSystem.Instance != null && NPCScheduleSystem.Instance.IsScheduleKnown(ownerNpcId))
            {
                msg += " (" + NPCScheduleSystem.Instance.GetScheduleHint(ownerNpcId) + ")";
            }

            _subtitleText = msg;
            _subtitleTimer = 4.5f;
            OnKnockResolved?.Invoke(this, LastScenario);
        }

        private void TriggerScenario3_AngryLateOrSpam(bool isSpam, bool isLateNight, bool isLowTrust, KnockRulesDef rules)
        {
            LastScenario = DoorKnockScenario.AngryLateOrSpam;
            Vector3 sfxPos = doorPivot != null ? doorPivot.position : transform.position;
            SimpleAudioPlayer.PlaySfx3D("SFX_Door_Angry_Shout", sfxPos);

            var bus = ServerAuthorityBus.Instance;
            ulong clientId = bus != null ? bus.LocalClientId : 0UL;

            int trustPenalty = rules.spamKnockTrustPenalty != 0 ? rules.spamKnockTrustPenalty : -5;
            if (bus != null)
                bus.ModifyNpcTrust(clientId, ownerNpcId, trustPenalty);

            if (isSpam)
            {
                float heatPenalty = rules.lateNightHeatPenalty > 0f ? rules.lateNightHeatPenalty : 8f;
                if (bus != null)
                    bus.AddHeat(clientId, heatPenalty);
                _angryBubbleText = $"\"{GetResolvedNpcName()}: Đập cửa hoài vậy?! Tao gọi cảnh sát đây!\" (+{heatPenalty:0} Heat, {trustPenalty} Trust)";
            }
            else if (isLateNight)
            {
                float heatPenalty = Mathf.Max(3f, rules.lateNightHeatPenalty * 0.5f);
                if (bus != null)
                    bus.AddHeat(clientId, heatPenalty);
                _angryBubbleText = $"\"{GetResolvedNpcName()}: Đêm hôm khuya khoắt gõ cái gì?! Biến đi!\" (+{heatPenalty:0} Heat, {trustPenalty} Trust)";
            }
            else if (isLowTrust)
            {
                _angryBubbleText = $"\"{GetResolvedNpcName()}: Tao không tiếp mày! Đi chỗ khác!\" ({trustPenalty} Trust)";
            }

            _angryBubbleTimer = 5f;
            OnKnockResolved?.Invoke(this, LastScenario);
        }

        private void TriggerScenario4_PeepholeGate()
        {
            LastScenario = DoorKnockScenario.PeepholeGate;
            Vector3 sfxPos = peepholeSlide != null ? peepholeSlide.position : transform.position;
            SimpleAudioPlayer.PlaySfx3D("SFX_Door_Peephole_Slide", sfxPos);

            IsPeepholeOpen = true;
            if (peepholeSlide != null)
                _peepholeTargetLocalPos = _peepholeClosedLocalPos + new Vector3(peepholeSlideOffsetX, 0f, 0f);

            PositionAndAnimateNpc("NPC_Door_Peek_Suspicious");

            // Auto-fill password if player already learned it via SMS/Fixer
            if (NPCScheduleSystem.Instance != null && NPCScheduleSystem.Instance.TryGetLearnedPassword(ownerNpcId, out string learned))
                _passwordInput = learned;
            else
                _passwordInput = "";

            _peepholeFeedback = $"\"{GetResolvedNpcName()}: Mật khẩu tuần này là gì? Hoặc có ai giới thiệu không?\"";
            IsPeepholeUiOpen = true;

            if (FPSController.Instance != null)
            {
                FPSController.Instance.SetCameraZoom(true, 52f);
                FPSController.Instance.SetInputLocked(true, true);
            }

            OnKnockResolved?.Invoke(this, LastScenario);
        }

        // ======================== PEEPHOLE GATE ACTIONS ========================

        public bool SubmitPeepholePassword(string attempt)
        {
            string expected = NPCScheduleSystem.Instance != null
                ? NPCScheduleSystem.Instance.GetWeeklyPassword(ownerNpcId)
                : "IRON-LOTUS";

            if (!string.IsNullOrWhiteSpace(attempt) &&
                string.Equals(attempt.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                UnlockPeepholeAndOpen();
                return true;
            }

            _peepholeFeedback = "Sai mật khẩu! (Kiểm tra SMS từ Fixer hoặc hối lộ để vào)";
            SimpleAudioPlayer.PlaySfx3D("SFX_Door_Locked_Rattle", transform.position);
            return false;
        }

        public bool SubmitPeepholeFactionIntro()
        {
            var bus = ServerAuthorityBus.Instance;
            if (bus == null) return false;
            int rep = !string.IsNullOrEmpty(factionId)
                ? bus.GetOrCreatePlayerState(bus.LocalClientId).GetFactionRep(factionId)
                : bus.GetOrCreatePlayerState(bus.LocalClientId).GetNpcTrust(ownerNpcId);

            if (rep >= requiredFactionRepForIntro)
            {
                UnlockPeepholeAndOpen();
                return true;
            }

            _peepholeFeedback = $"Chưa đủ uy tín Phe/NPC ({rep}/{requiredFactionRepForIntro}) để dùng lời giới thiệu.";
            return false;
        }

        public bool SubmitPeepholeBribe()
        {
            var bus = ServerAuthorityBus.Instance;
            if (bus != null && bus.TrySpendAnyCash(bus.LocalClientId, bribeCost))
            {
                SimpleAudioPlayer.PlaySfx2D("SFX_Cash_Count_Paper");
                UnlockPeepholeAndOpen();
                return true;
            }

            _peepholeFeedback = $"Không đủ ${bribeCost:0} tiền mặt để hối lộ!";
            return false;
        }

        private void UnlockPeepholeAndOpen()
        {
            IsPeepholeUnlocked = true;
            IsPeepholeUiOpen = false;
            ClosePeepholeSlide();
            TriggerScenario1_HomeReady();
        }

        private void ClosePeepholeSlide()
        {
            IsPeepholeOpen = false;
            if (peepholeSlide != null)
                _peepholeTargetLocalPos = _peepholeClosedLocalPos;
        }

        // ======================== QUICK ACTION MENU HANDLERS ========================

        public void TriggerAction_PitchSample()
        {
            var inv = InventorySystem.Instance;
            var bus = ServerAuthorityBus.Instance;
            var product = inv != null ? inv.FindFirstSellableProduct() : null;

            if (product != null && inv.RemoveItem(product.itemId, 1))
            {
                float payout = Mathf.Round(product.GetUnitPrice() * (1f + product.qualityStars * 0.15f));
                if (bus != null)
                {
                    bus.AddCash(bus.LocalClientId, 0f, payout);
                    bus.ModifyNpcTrust(bus.LocalClientId, ownerNpcId, 6);
                }
                SimpleAudioPlayer.PlaySfx2D("SFX_UI_Cash_Register");
                _actionFeedback = $"Đã chào hàng {product.GetDisplayName()}! Nhận ${payout:0} tiền mặt (+6 Trust).";
            }
            else
            {
                _actionFeedback = "Bạn không có sản phẩm đã đóng gói (bagged_*) trong túi để chào hàng!";
            }

            OnQuickActionExecuted?.Invoke(this, "PitchSample");
        }

        public void TriggerAction_DeliverOrder()
        {
            var inv = InventorySystem.Instance;
            var bus = ServerAuthorityBus.Instance;
            var product = inv != null ? inv.FindFirstSellableProduct() : null;

            if (product != null && inv.RemoveItem(product.itemId, 1))
            {
                float payout = Mathf.Round(product.GetUnitPrice() * 1.25f);
                if (bus != null)
                {
                    bus.AddCash(bus.LocalClientId, 0f, payout);
                    bus.ModifyNpcTrust(bus.LocalClientId, ownerNpcId, 10);
                }
                SimpleAudioPlayer.PlaySfx2D("SFX_Cash_Count_Paper");
                _actionFeedback = $"Giao đơn thành công! +${payout:0} (+10 Trust).";
            }
            else
            {
                _actionFeedback = "Chưa có gói hàng thành phẩm trong túi để giao đơn.";
            }

            OnQuickActionExecuted?.Invoke(this, "DeliverOrder");
        }

        public void TriggerAction_AskIntel()
        {
            var sched = NPCScheduleSystem.Instance;
            if (sched != null)
            {
                sched.DiscoverSchedule(ownerNpcId);
                if (isPeepholeDoor)
                {
                    string pwd = sched.GetWeeklyPassword(ownerNpcId);
                    sched.LearnPassword(ownerNpcId, pwd);
                    _actionFeedback = $"Tin mật: {sched.GetScheduleHint(ownerNpcId)} | Mật khẩu tuần: {pwd}";
                }
                else
                {
                    _actionFeedback = $"Đã cập nhật danh bạ! {sched.GetScheduleHint(ownerNpcId)}";
                }
            }
            else
            {
                _actionFeedback = "Đã ghi nhận thông tin khu vực.";
            }

            OnQuickActionExecuted?.Invoke(this, "AskIntel");
        }

        public void TriggerAction_Chat()
        {
            var bus = ServerAuthorityBus.Instance;
            if (bus != null)
                bus.ModifyNpcTrust(bus.LocalClientId, ownerNpcId, 3);
            if (NPCScheduleSystem.Instance != null)
                NPCScheduleSystem.Instance.DiscoverSchedule(ownerNpcId);

            _actionFeedback = $"Trò chuyện vui vẻ với {GetResolvedNpcName()} (+3 Trust, mở khóa lịch sinh hoạt).";
            OnQuickActionExecuted?.Invoke(this, "Chat");
        }

        public void CloseDoorAndMenu()
        {
            IsMenuOpen = false;
            IsPeepholeUiOpen = false;
            ClosePeepholeSlide();

            if (IsDoorOpen)
            {
                IsDoorOpen = false;
                if (doorPivot != null)
                    _doorTargetRot = _doorClosedRot;
                SimpleAudioPlayer.PlaySfx3D("SFX_Door_Close_Latch", transform.position);
            }

            if (FPSController.Instance != null)
            {
                FPSController.Instance.SetCameraZoom(false);
                FPSController.Instance.SetInputLocked(false);
            }
        }

        // ======================== NPC POSITION & ANIMATION ========================

        private void PositionAndAnimateNpc(string animTrigger)
        {
            if (npcPrefabOrSceneInstance == null) return;

            if (_activeNpcInstance == null)
            {
                if (npcPrefabOrSceneInstance.scene.IsValid())
                    _activeNpcInstance = npcPrefabOrSceneInstance;
                else
                    _activeNpcInstance = Instantiate(npcPrefabOrSceneInstance);
            }

            if (doorstepAnchor != null)
            {
                _activeNpcInstance.transform.position = doorstepAnchor.position;
                _activeNpcInstance.transform.rotation = doorstepAnchor.rotation;
            }
            _activeNpcInstance.SetActive(true);

            var anim = _activeNpcInstance.GetComponentInChildren<Animator>();
            if (anim != null && anim.runtimeAnimatorController != null)
            {
                foreach (var p in anim.parameters)
                {
                    if (p.type == AnimatorControllerParameterType.Trigger && p.name == animTrigger)
                    {
                        anim.SetTrigger(animTrigger);
                        break;
                    }
                }
            }
        }

        private string GetResolvedNpcName()
        {
            return !string.IsNullOrEmpty(displayNpcName) ? displayNpcName : ownerNpcId;
        }

        private static Transform FindDeepChild(Transform root, string name)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (c.name == name) return c;
                Transform found = FindDeepChild(c, name);
                if (found != null) return found;
            }
            return null;
        }

        // ======================== BUILT-IN DOOR UI (4 SCENARIOS) ========================

        private void OnGUI()
        {
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;

            // Scenario 2 subtitle
            if (_subtitleTimer > 0f && !string.IsNullOrEmpty(_subtitleText))
            {
                GUI.Box(new Rect(cx - 260f, Screen.height - 130f, 520f, 40f), _subtitleText);
            }

            // Scenario 3 angry speech bubble on door
            if (_angryBubbleTimer > 0f && !string.IsNullOrEmpty(_angryBubbleText))
            {
                GUI.color = new Color(1f, 0.45f, 0.4f);
                GUI.Box(new Rect(cx - 280f, cy - 120f, 560f, 54f), _angryBubbleText);
                GUI.color = Color.white;
            }

            // Scenario 4 Peephole Gate UI
            if (IsPeepholeUiOpen)
            {
                Rect r = new Rect(cx - 220f, cy - 135f, 440f, 270f);
                GUI.Box(r, $"LỖ NHÌN BÍ MẬT — {GetResolvedNpcName()} ({roomNumber})");

                GUI.Label(new Rect(r.x + 16f, r.y + 34f, r.width - 32f, 40f), _peepholeFeedback);

                GUI.Label(new Rect(r.x + 16f, r.y + 82f, 120f, 24f), "Mật khẩu tuần:");
                _passwordInput = GUI.TextField(new Rect(r.x + 136f, r.y + 82f, 180f, 24f), _passwordInput ?? "");
                if (GUI.Button(new Rect(r.x + 324f, r.y + 82f, 96f, 24f), "Đọc mật khẩu"))
                    SubmitPeepholePassword(_passwordInput);

                if (GUI.Button(new Rect(r.x + 16f, r.y + 124f, r.width - 32f, 32f), $"Dùng Lời Giới Thiệu Phe (Cần Rep >= {requiredFactionRepForIntro})"))
                    SubmitPeepholeFactionIntro();

                if (GUI.Button(new Rect(r.x + 16f, r.y + 164f, r.width - 32f, 32f), $"Hối lộ mở cửa (${bribeCost:0})"))
                    SubmitPeepholeBribe();

                if (GUI.Button(new Rect(r.x + 16f, r.y + 216f, r.width - 32f, 34f), "Rời đi"))
                    CloseDoorAndMenu();
            }

            // Scenario 1 Quick Action Menu
            if (IsMenuOpen)
            {
                Rect r = new Rect(cx - 210f, cy - 155f, 420f, 310f);
                GUI.Box(r, $"{GetResolvedNpcName()} — Phòng {roomNumber}");

                GUI.Label(new Rect(r.x + 16f, r.y + 34f, r.width - 32f, 44f), _actionFeedback);

                if (GUI.Button(new Rect(r.x + 16f, r.y + 88f, r.width - 32f, 34f), "1. Chào hàng / Mời thử (Pitch/Offer Sample)"))
                    TriggerAction_PitchSample();

                if (GUI.Button(new Rect(r.x + 16f, r.y + 128f, r.width - 32f, 34f), "2. Giao đơn hàng (Deliver Order)"))
                    TriggerAction_DeliverOrder();

                if (GUI.Button(new Rect(r.x + 16f, r.y + 168f, r.width - 32f, 34f), "3. Hỏi tin / Việc làm (Ask Intel/Job)"))
                    TriggerAction_AskIntel();

                if (GUI.Button(new Rect(r.x + 16f, r.y + 208f, r.width - 32f, 34f), "4. Trò chuyện (+Trust)"))
                    TriggerAction_Chat();

                if (GUI.Button(new Rect(r.x + 16f, r.y + 254f, r.width - 32f, 36f), "5. Rời đi (Leave)"))
                    CloseDoorAndMenu();
            }
        }
    }
}
