using System;
using System.Collections.Generic;
using UnityEngine;

namespace DutchGame
{
    public enum DealerPose
    {
        Dealer_Penalty_SnortTable,
        Dealer_Penalty_TakeDrug,
        S0_Idle_Neutral,
        S0_Mocking_Smirk,
        S0_Ominous_LeanIn,
        S0_Annoyed_Glare,
        S1_Idle_Buzzed,
        S1_Mocking_Manic,
        S1_Ominous_Intense,
        S1_Annoyed_Twitch,
        S2_Idle_High,
        S2_Cheat_Unhinged,
        S2_Ominous_Paranoid,
        S2_Laugh_LostIt,
        Dealer_Bored_Impatient,
        Dealer_HoldCard,
        Dealer_Defeated_Overdosed,
        Dealer_Victory_Boss,
        // Dedicated 3D physical gameplay animations
        Dealer_PlaceCard,
        Dealer_DrawCard,
        Dealer_DealCards,
        Dealer_RingBell,
        Dealer_CheatSwipe,
        Dealer_CollapseUnderTable
    }

    /// <summary>
    /// Controls the 3D animated NANA Dealer behind the card table.
    /// Combines 24 baked skeletal + facial blendshape clips with real-time 3D 2-bone Arm IK
    /// and upper-body/head tracking so NANA's hand physically reaches the exact card she draws,
    /// swaps, deals, steals, or drops onto the discard pile, and slams the exact Dutch bell.
    /// </summary>
    public class DealerVisualController : MonoBehaviour
    {
        [Header("3D Model Asset (Optional Override)")]
        [SerializeField] private GameObject _dealerModelPrefab;

        [Header("3D Placement Behind Table")]
        [SerializeField] private Vector3 _modelRootPosition = new Vector3(0f, -0.09f, 0.88f);
        [SerializeField] private Vector3 _modelRootEuler = new Vector3(0f, 180f, 0f);
        [SerializeField] private float _modelScale = 1.0f;

        [Header("Animation Crossfade")]
        [SerializeField] private float _poseBlendDuration = 0.26f;
        [SerializeField] private float _actionBlendDuration = 0.14f;

        [Header("Atmospheric 3D Lighting & Eye Glow")]
        [SerializeField] private Color _normalTint = new Color(0.94f, 0.92f, 0.90f, 1f);
        [SerializeField] private Color _cheatTint = new Color(1.0f, 0.72f, 0.68f, 1f);
        [SerializeField] private Color _tableBounceLightColor = new Color(1.0f, 0.90f, 0.78f, 1f);
        [SerializeField] private float _tableBounceLightIntensity = 0.26f;

        private const string PrefabResourcePath = "Dealer3D/NANA_Dealer";
        private const float SnortClipBaseDuration = 2.20f;

        // Spawned 3D model references
        private GameObject _modelInstance;
        private Animator _animator;
        private SkinnedMeshRenderer _smr;
        private Light _faceFillLight;

        // Cached skeleton bones for real-time 3D card/pile IK & look-at
        private Transform _spine;
        private Transform _spine1;
        private Transform _spine2;
        private Transform _neck;
        private Transform _head;
        private Transform _jawBone;

        private struct ArmBones
        {
            public Transform Shoulder;
            public Transform UpperArm;
            public Transform ForeArm;
            public Transform Hand;
            public Transform Middle1;
            public Transform Middle3;
            public Transform Index1;
            public Transform Pinky1;
            public Vector3 HandForwardLocal;
            public Vector3 HandPalmLocal;
            public float WristToTipLength;
            public bool Valid => UpperArm != null && ForeArm != null && Hand != null;
        }

        private ArmBones _rightArm;
        private ArmBones _leftArm;

        // Runtime instanced materials for darkness-intro emergence & cheat crimson eye glow
        private readonly List<Material> _bodyMaterials = new List<Material>();
        private readonly List<Color> _bodyBaseColors = new List<Color>();
        private readonly List<float> _bodyBaseSmoothness = new List<float>();
        private Material _eyeMaterial;
        private Color _eyeBaseColor = Color.white;
        private readonly List<Material> _runtimeInstancedMaterials = new List<Material>();

        // Blendshape indices (safe mouth control + darkness blinks)
        private int _bsJawOpen = -1;
        private int _bsBlinkL = -1;
        private int _bsBlinkR = -1;
        private readonly List<int> _visemeIndicesToZero = new List<int>();

        // Darkness-intro emergence state
        private DealerDarknessLighting _darknessLighting;
        private float _emergeBlend = 1f;
        private bool _isEmerging;
        private float _emergeElapsed;
        private float _emergeDuration = 2.3f;
        private float _darkBlinkTimer = 3.0f;
        private float _darkBlinkElapsed;
        private bool _darkBlinking;

        public bool IsHiddenInDarkness => _emergeBlend < 0.99f;
        public bool IsEmerging => _isEmerging;

        // Gameplay state
        private int _dealerLives = 3;
        private bool _matchOverLocked;
        private bool _isDealingLoop;
        private bool _isCollapsingUnderTable;
        private DealerPose _currentPose = DealerPose.S0_Idle_Neutral;
        private float _returnToIdleTimer;
        private bool _hasFollowUpPose;
        private DealerPose _followUpPose;
        private float _followUpDuration;

        // Smooth spatial & vocal procedural overlays
        private float _talkBounce;
        private float _talkPhase;
        private float _snortTargetX;
        private float _snortCurrentX;
        private float _snortSpeedScale = 1f;
        private Color _currentTint;

        // ==================== REAL-TIME 3D CARD / TABLE HAND IK STATE ====================
        private struct ReachLeg
        {
            public Vector3 StaticTarget;
            public Transform TrackedCard;
            public Vector3 TrackOffset;
            public float Duration;
            public float ArcHeight;
            public bool PalmDown;
        }

        private class ArmReachTrack
        {
            public readonly List<ReachLeg> Legs = new List<ReachLeg>();
            public int LegIndex;
            public float LegElapsed;
            public Vector3 SegmentStartPos;
            public Vector3 CurrentTipPos;
            public float Weight;
            public float TargetWeight;
            public float RetractSpeed = 4.2f;
            public bool Active;
            public bool PalmDown = true;

            public void StartSequence(Vector3 currentHandTipPos, IList<ReachLeg> legs, float retractSpeed = 4.2f)
            {
                Legs.Clear();
                for (int i = 0; i < legs.Count; i++)
                    Legs.Add(legs[i]);
                LegIndex = 0;
                LegElapsed = 0f;
                SegmentStartPos = currentHandTipPos;
                CurrentTipPos = currentHandTipPos;
                RetractSpeed = retractSpeed;
                Active = Legs.Count > 0;
                TargetWeight = Active ? 1f : 0f;
                if (Active)
                    PalmDown = Legs[0].PalmDown;
            }

            public void Release()
            {
                Active = false;
                TargetWeight = 0f;
            }

            public void ClearImmediate()
            {
                Legs.Clear();
                Active = false;
                Weight = 0f;
                TargetWeight = 0f;
            }

            public void UpdateTrack(float dt)
            {
                if (Active && LegIndex < Legs.Count)
                {
                    ReachLeg leg = Legs[LegIndex];
                    PalmDown = leg.PalmDown;
                    float dur = Mathf.Max(0.02f, leg.Duration);
                    LegElapsed += dt;
                    float rawT = Mathf.Clamp01(LegElapsed / dur);
                    // Smooth cubic ease-in-out
                    float smoothT = rawT * rawT * (3f - 2f * rawT);

                    Vector3 dest = leg.TrackedCard != null
                        ? leg.TrackedCard.position + leg.TrackOffset
                        : leg.StaticTarget;

                    Vector3 pos = Vector3.Lerp(SegmentStartPos, dest, smoothT);
                    if (leg.ArcHeight > 0.001f)
                        pos.y += Mathf.Sin(rawT * Mathf.PI) * leg.ArcHeight;

                    CurrentTipPos = pos;
                    TargetWeight = 1f;

                    if (LegElapsed >= dur)
                    {
                        SegmentStartPos = CurrentTipPos;
                        LegIndex++;
                        LegElapsed = 0f;
                        if (LegIndex >= Legs.Count)
                        {
                            Active = false;
                            TargetWeight = 0f;
                        }
                    }
                }
                else
                {
                    TargetWeight = 0f;
                }

                float blendRate = TargetWeight > Weight ? 9.5f : RetractSpeed;
                Weight = Mathf.MoveTowards(Weight, TargetWeight, dt * blendRate);
            }
        }

        private readonly ArmReachTrack _rightReach = new ArmReachTrack();
        private readonly ArmReachTrack _leftReach = new ArmReachTrack();
        private bool _lastDrawnUsedLeftHand;
        private Vector3 _reachBodyOffsetCurrent;
        private float _reachLeanPitchCurrent;
        private float _reachLeanYawCurrent;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static readonly Dictionary<DealerPose, int> StateHashes = new Dictionary<DealerPose, int>();

        static DealerVisualController()
        {
            foreach (DealerPose pose in Enum.GetValues(typeof(DealerPose)))
                StateHashes[pose] = Animator.StringToHash(pose.ToString());
        }

        private void Awake()
        {
            _currentTint = _normalTint;
            CleanupLegacy2DSprites();
            SpawnDealer3DModel();
            EnsureFaceFillLight();
            _darknessLighting = GetComponent<DealerDarknessLighting>();
            if (_darknessLighting == null) _darknessLighting = gameObject.AddComponent<DealerDarknessLighting>();

            transform.position = _modelRootPosition;
            transform.rotation = Quaternion.Euler(_modelRootEuler);
            transform.localScale = Vector3.one * _modelScale;

            SetPoseImmediate(DealerPose.S0_Idle_Neutral);
            ApplyVisualShading(1f, forceImmediate: true);
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _runtimeInstancedMaterials.Count; i++)
            {
                if (_runtimeInstancedMaterials[i] != null)
                    Destroy(_runtimeInstancedMaterials[i]);
            }
            _runtimeInstancedMaterials.Clear();
            _bodyMaterials.Clear();
            _bodyBaseColors.Clear();
            _bodyBaseSmoothness.Clear();
        }

        private void CleanupLegacy2DSprites()
        {
            SpriteRenderer[] legacyRenderers = GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < legacyRenderers.Length; i++)
            {
                if (legacyRenderers[i] != null)
                    Destroy(legacyRenderers[i].gameObject);
            }
        }

        private void SpawnDealer3DModel()
        {
            GameObject prefab = _dealerModelPrefab != null
                ? _dealerModelPrefab
                : Resources.Load<GameObject>(PrefabResourcePath);

            if (prefab == null)
            {
                Debug.LogError($"[DealerVisualController] Missing 3D Dealer prefab at Resources/{PrefabResourcePath}!");
                return;
            }

            _modelInstance = Instantiate(prefab, transform);
            _modelInstance.name = "NANA_Dealer_3D";
            _modelInstance.transform.localPosition = Vector3.zero;
            _modelInstance.transform.localRotation = Quaternion.identity;
            _modelInstance.transform.localScale = Vector3.one;

            _animator = _modelInstance.GetComponentInChildren<Animator>(true);
            if (_animator != null)
            {
                _animator.applyRootMotion = false;
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            _smr = _modelInstance.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (_smr != null)
            {
                _smr.updateWhenOffscreen = true;
                CacheBlendShapeIndices(_smr.sharedMesh);
                SetupRuntimeMaterials(_smr);
            }

            CacheSkeletonBones(_modelInstance.transform);
        }

        private void CacheSkeletonBones(Transform root)
        {
            _spine = FindBoneRecursive(root, "Spine");
            _spine1 = FindBoneRecursive(root, "Spine1");
            _spine2 = FindBoneRecursive(root, "Spine2");
            _neck = FindBoneRecursive(root, "Neck");
            _head = FindBoneRecursive(root, "Head");
            _jawBone = FindBoneRecursive(root, "Jaw");

            _rightArm = BuildArmBones(root, "R", isLeft: false);
            _leftArm = BuildArmBones(root, "L", isLeft: true);
        }

        private static ArmBones BuildArmBones(Transform root, string suffix, bool isLeft)
        {
            ArmBones a = new ArmBones
            {
                Shoulder = FindBoneRecursive(root, "Shoulder_" + suffix),
                UpperArm = FindBoneRecursive(root, "UpperArm_" + suffix),
                ForeArm = FindBoneRecursive(root, "ForeArm_" + suffix),
                Hand = FindBoneRecursive(root, "Hand_" + suffix),
                Middle1 = FindBoneRecursive(root, "Middle1_" + suffix),
                Middle3 = FindBoneRecursive(root, "Middle3_" + suffix),
                Index1 = FindBoneRecursive(root, "Index1_" + suffix),
                Pinky1 = FindBoneRecursive(root, "Pinky1_" + suffix),
                HandForwardLocal = Vector3.up,
                HandPalmLocal = isLeft ? Vector3.left : Vector3.right,
                WristToTipLength = 0.095f
            };

            if (a.Hand != null && a.Middle1 != null)
            {
                Vector3 fwdWorld = (a.Middle1.position - a.Hand.position).normalized;
                if (fwdWorld.sqrMagnitude > 0.01f)
                    a.HandForwardLocal = a.Hand.InverseTransformDirection(fwdWorld).normalized;
            }
            if (a.Hand != null && a.Middle3 != null)
            {
                a.WristToTipLength = Mathf.Clamp(Vector3.Distance(a.Hand.position, a.Middle3.position) + 0.018f, 0.07f, 0.13f);
            }
            if (a.Hand != null && a.Index1 != null && a.Pinky1 != null)
            {
                Vector3 toIdx = (a.Index1.position - a.Hand.position).normalized;
                Vector3 toPnk = (a.Pinky1.position - a.Hand.position).normalized;
                // Left-handed cross product: Left hand (idx x pnk) = palm normal; Right hand (pnk x idx) = palm normal
                Vector3 palmWorld = isLeft ? Vector3.Cross(toIdx, toPnk) : Vector3.Cross(toPnk, toIdx);
                if (palmWorld.sqrMagnitude > 0.0001f)
                    a.HandPalmLocal = a.Hand.InverseTransformDirection(palmWorld.normalized).normalized;
            }

            return a;
        }

        private void CacheBlendShapeIndices(Mesh mesh)
        {
            _visemeIndicesToZero.Clear();
            if (mesh == null) return;
            _bsJawOpen = mesh.GetBlendShapeIndex("JawOpen");
            _bsBlinkL = mesh.GetBlendShapeIndex("Blink_L");
            _bsBlinkR = mesh.GetBlendShapeIndex("Blink_R");

            // Ensure un-keyed viseme blendshapes always stay cleanly at 0 (prevents stuck/stacked open mouth!)
            for (int i = 0; i < mesh.blendShapeCount; i++)
            {
                string n = mesh.GetBlendShapeName(i);
                if (n.StartsWith("viseme_", StringComparison.OrdinalIgnoreCase))
                    _visemeIndicesToZero.Add(i);
            }
        }

        private void SetupRuntimeMaterials(SkinnedMeshRenderer smr)
        {
            Material[] shared = smr.sharedMaterials;
            Material[] instanced = new Material[shared.Length];

            _bodyMaterials.Clear();
            _bodyBaseColors.Clear();
            _bodyBaseSmoothness.Clear();
            _eyeMaterial = null;

            for (int i = 0; i < shared.Length; i++)
            {
                if (shared[i] == null) continue;
                Material mat = new Material(shared[i]) { name = shared[i].name + " (Runtime)" };
                instanced[i] = mat;
                _runtimeInstancedMaterials.Add(mat);

                bool isEye = mat.name.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0 &&
                             mat.name.IndexOf("Eyelash", StringComparison.OrdinalIgnoreCase) < 0;

                if (isEye)
                {
                    _eyeMaterial = mat;
                    _eyeBaseColor = mat.HasProperty(BaseColorId) ? mat.GetColor(BaseColorId) : Color.white;
                    mat.EnableKeyword("_EMISSION");
                }
                else
                {
                    _bodyMaterials.Add(mat);
                    Color baseCol = mat.HasProperty(BaseColorId)
                        ? mat.GetColor(BaseColorId)
                        : (mat.HasProperty(ColorId) ? mat.GetColor(ColorId) : Color.white);
                    _bodyBaseColors.Add(baseCol);
                    float smooth = mat.HasProperty(SmoothnessId) ? mat.GetFloat(SmoothnessId) : 0.5f;
                    _bodyBaseSmoothness.Add(smooth);
                }
            }

            smr.materials = instanced;
        }

        private void EnsureFaceFillLight()
        {
            // Soft warm table-bounce fill light (kept gentle so skin/face never over-exposes!)
            GameObject lightGo = new GameObject("DealerFaceBounceLight");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.18f, 0.78f);
            _faceFillLight = lightGo.AddComponent<Light>();
            _faceFillLight.type = LightType.Point;
            _faceFillLight.range = 3.2f;
            _faceFillLight.color = _tableBounceLightColor;
            _faceFillLight.intensity = _tableBounceLightIntensity;
            _faceFillLight.shadows = LightShadows.None;
        }

        private static Transform FindBoneRecursive(Transform root, string boneName)
        {
            if (root == null) return null;
            if (root.name == boneName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindBoneRecursive(root.GetChild(i), boneName);
                if (found != null) return found;
            }
            return null;
        }

        private Vector3 GetCurrentHandTipWorld(bool isLeft)
        {
            ArmBones arm = isLeft ? _leftArm : _rightArm;
            if (arm.Middle3 != null) return arm.Middle3.position;
            if (arm.Hand != null) return arm.Hand.position + arm.Hand.TransformDirection(arm.HandForwardLocal) * arm.WristToTipLength;
            return transform.position + new Vector3(isLeft ? 0.22f : -0.22f, 0.96f, -0.34f);
        }

        private void ClearAllHandReaches(bool immediate = false)
        {
            if (immediate)
            {
                _rightReach.ClearImmediate();
                _leftReach.ClearImmediate();
            }
            else
            {
                _rightReach.Release();
                _leftReach.Release();
            }
        }

        // ==================== DARKNESS INTRO & EMERGENCE ====================

        public void SetHiddenInDarknessImmediate()
        {
            _darknessLighting?.BeginDarkness();
            ClearAllHandReaches(immediate: true);
            _emergeBlend = 0f;
            _isEmerging = false;
            _emergeElapsed = 0f;
            _darkBlinking = false;
            _darkBlinkTimer = UnityEngine.Random.Range(2.4f, 4.2f);
            SetPoseImmediate(DealerPose.S0_Idle_Neutral);
            ApplyVisualShading(0f, forceImmediate: true);
        }

        public void PlayEmergeFromDarkness(float duration = 2.3f)
        {
            _isEmerging = true;
            _emergeElapsed = 0f;
            _emergeDuration = Mathf.Max(0.6f, duration);
            _darkBlinking = false;
        }

        public void SetFullyVisibleImmediate()
        {
            _darknessLighting?.RestoreRoom();
            _emergeBlend = 1f;
            _isEmerging = false;
            _emergeElapsed = 0f;
            _darkBlinking = false;
            ApplyVisualShading(1f, forceImmediate: true);
        }

        // ==================== LIVES & STAGE POSES ====================

        public void SetLives(int lives, bool snapToIdle = false)
        {
            _dealerLives = Mathf.Clamp(lives, 0, 3);
            if (_dealerLives > 0)
            {
                _matchOverLocked = false;
                _isCollapsingUnderTable = false;
            }

            if (snapToIdle)
                ShowIdleForStage();
        }

        public int GetIntoxicationStage()
        {
            if (_dealerLives >= 3) return 0;
            if (_dealerLives == 2) return 1;
            return 2;
        }

        public void ShowIdleForStage()
        {
            if (_isDealingLoop) return;
            if (_dealerLives <= 0)
            {
                ShowPose(DealerPose.Dealer_Defeated_Overdosed);
                return;
            }

            DealerPose idle = GetIntoxicationStage() switch
            {
                0 => DealerPose.S0_Idle_Neutral,
                1 => DealerPose.S1_Idle_Buzzed,
                _ => DealerPose.S2_Idle_High
            };
            ShowPose(idle);
        }

        public void ShowMockingForStage(float holdSeconds = 0f)
        {
            DealerPose pose = GetIntoxicationStage() switch
            {
                0 => DealerPose.S0_Mocking_Smirk,
                1 => DealerPose.S1_Mocking_Manic,
                _ => DealerPose.S2_Laugh_LostIt
            };
            ShowPose(pose, holdSeconds);
        }

        public void ShowOminousForStage(float holdSeconds = 0f)
        {
            DealerPose pose = GetIntoxicationStage() switch
            {
                0 => DealerPose.S0_Ominous_LeanIn,
                1 => DealerPose.S1_Ominous_Intense,
                _ => DealerPose.S2_Ominous_Paranoid
            };
            ShowPose(pose, holdSeconds);
        }

        public void ShowAnnoyedForStage(float holdSeconds = 0f)
        {
            DealerPose pose = GetIntoxicationStage() switch
            {
                0 => DealerPose.S0_Annoyed_Glare,
                1 => DealerPose.S1_Annoyed_Twitch,
                _ => DealerPose.S2_Ominous_Paranoid
            };
            ShowPose(pose, holdSeconds);
        }

        // ==================== EXACT 3D TARGET-TRACKED CARD / TABLE ACTIONS ====================

        /// <summary>
        /// Reaches smoothly with the nearest hand directly to the exact card on Deck/Discard,
        /// lifts it into NANA's peeking position while tracking the card's live 3D position!
        /// </summary>
        public void PlayDrawCardFromTable(Vector3 sourceWorldPos, Vector3 holdWorldPos, Transform trackedCard = null,
                                          float reachDuration = 0.22f, float liftDuration = 0.30f, float holdDuration = 0.90f)
        {
            if (_matchOverLocked || _emergeBlend < 0.75f) return;

            // Choose anatomical side: Deck (X < 0) -> Right hand, Discard (X > 0) -> Left hand
            bool useLeft = sourceWorldPos.x > 0.03f;
            _lastDrawnUsedLeftHand = useLeft;

            ArmReachTrack activeTrack = useLeft ? _leftReach : _rightReach;
            ArmReachTrack otherTrack = useLeft ? _rightReach : _leftReach;
            otherTrack.Release();

            var legs = new List<ReachLeg>
            {
                new ReachLeg
                {
                    StaticTarget = sourceWorldPos + new Vector3(0f, 0.022f, 0f),
                    Duration = reachDuration,
                    ArcHeight = 0.07f,
                    PalmDown = true
                },
                new ReachLeg
                {
                    StaticTarget = holdWorldPos + new Vector3(0f, -0.02f, 0.02f),
                    TrackedCard = trackedCard,
                    TrackOffset = new Vector3(0f, -0.015f, 0.025f),
                    Duration = liftDuration,
                    ArcHeight = 0.03f,
                    PalmDown = false
                },
                new ReachLeg
                {
                    StaticTarget = holdWorldPos + new Vector3(0f, -0.02f, 0.02f),
                    TrackedCard = trackedCard,
                    TrackOffset = new Vector3(0f, -0.015f, 0.025f),
                    Duration = holdDuration,
                    ArcHeight = 0f,
                    PalmDown = false
                }
            };

            activeTrack.StartSequence(GetCurrentHandTipWorld(useLeft), legs, retractSpeed: 3.8f);
        }

        /// <summary>
        /// Carries a card smoothly from its current position directly onto the exact target world position
        /// (e.g. exact Discard Pile top or exact Dealer Hand slot!), tracking the card's motion!
        /// </summary>
        public void PlayPlaceCardAt(Vector3 targetWorldPos, Transform trackedCard = null,
                                    float moveDuration = 0.30f, float settleDuration = 0.10f, bool useLastDrawnHand = true)
        {
            if (_matchOverLocked || _emergeBlend < 0.75f) return;

            bool useLeft = useLastDrawnHand && (_leftReach.Weight > 0.25f || _rightReach.Weight > 0.25f)
                ? _lastDrawnUsedLeftHand
                : (targetWorldPos.x > 0.03f);

            ArmReachTrack activeTrack = useLeft ? _leftReach : _rightReach;
            ArmReachTrack otherTrack = useLeft ? _rightReach : _leftReach;
            otherTrack.Release();

            var legs = new List<ReachLeg>
            {
                new ReachLeg
                {
                    StaticTarget = targetWorldPos + new Vector3(0f, 0.024f, 0f),
                    TrackedCard = trackedCard,
                    TrackOffset = new Vector3(0f, 0.024f, 0f),
                    Duration = moveDuration,
                    ArcHeight = 0.045f,
                    PalmDown = true
                },
                new ReachLeg
                {
                    StaticTarget = targetWorldPos + new Vector3(0f, 0.024f, 0f),
                    Duration = settleDuration,
                    ArcHeight = 0f,
                    PalmDown = true
                }
            };

            activeTrack.StartSequence(GetCurrentHandTipWorld(useLeft), legs, retractSpeed: 4.0f);
        }

        /// <summary>
        /// Reaches directly to a card currently sitting on the table (e.g. Dealer's hand card),
        /// grabs it, and carries it smoothly onto the exact Discard Pile!
        /// </summary>
        public void PlayGrabCardAndDiscard(Vector3 cardStartPos, Vector3 discardWorldPos, Transform trackedCard = null,
                                           float grabDuration = 0.18f, float carryDuration = 0.30f)
        {
            if (_matchOverLocked || _emergeBlend < 0.75f) return;

            // Left hand naturally sits near the Discard Pile (+X); if card is far left, use Right hand
            bool useLeft = discardWorldPos.x > 0.02f && cardStartPos.x > -0.18f;
            ArmReachTrack activeTrack = useLeft ? _leftReach : _rightReach;
            ArmReachTrack otherTrack = useLeft ? _rightReach : _leftReach;
            otherTrack.Release();

            var legs = new List<ReachLeg>
            {
                new ReachLeg
                {
                    StaticTarget = cardStartPos + new Vector3(0f, 0.022f, 0f),
                    Duration = grabDuration,
                    ArcHeight = 0.06f,
                    PalmDown = true
                },
                new ReachLeg
                {
                    StaticTarget = discardWorldPos + new Vector3(0f, 0.024f, 0f),
                    TrackedCard = trackedCard,
                    TrackOffset = new Vector3(0f, 0.024f, 0f),
                    Duration = carryDuration,
                    ArcHeight = 0.055f,
                    PalmDown = true
                },
                new ReachLeg
                {
                    StaticTarget = discardWorldPos + new Vector3(0f, 0.024f, 0f),
                    Duration = 0.09f,
                    ArcHeight = 0f,
                    PalmDown = true
                }
            };

            activeTrack.StartSequence(GetCurrentHandTipWorld(useLeft), legs, retractSpeed: 4.0f);
        }

        /// <summary>
        /// Smooth, unhurried dealing motion: reaches cleanly to the exact top of the Deck,
        /// then glides/slides the card smoothly toward its actual destination slot on the table.
        /// </summary>
        public void PlayDealSingleCard(Vector3 deckWorldPos, Vector3 destWorldPos, float reachToDeckDuration = 0.17f, float slideDuration = 0.24f)
        {
            if (_matchOverLocked || _emergeBlend < 0.75f) return;

            // Glide along the exact deck -> destination vector, stopping smoothly within comfortable reach over the table
            Vector3 toDest = destWorldPos - deckWorldPos;
            Vector3 slideEnd = destWorldPos;
            if (slideEnd.z < -0.02f)
            {
                // Player-side card: slide briskly forward past the deck along the exact aim line toward the player's slot
                float t = Mathf.Clamp01((-0.02f - deckWorldPos.z) / Mathf.Min(-0.001f, toDest.z));
                slideEnd = deckWorldPos + toDest * Mathf.Max(0.45f, t);
            }
            slideEnd.x = Mathf.Clamp(slideEnd.x, -0.34f, 0.34f);
            slideEnd.y = Mathf.Max(destWorldPos.y + 0.028f, 0.808f);
            slideEnd.z = Mathf.Clamp(slideEnd.z, -0.04f, 0.44f);

            var legs = new List<ReachLeg>
            {
                new ReachLeg
                {
                    StaticTarget = deckWorldPos + new Vector3(0f, 0.025f, 0f),
                    Duration = reachToDeckDuration,
                    ArcHeight = 0.045f,
                    PalmDown = true
                },
                new ReachLeg
                {
                    StaticTarget = slideEnd,
                    Duration = slideDuration,
                    ArcHeight = 0.028f,
                    PalmDown = true
                },
                new ReachLeg
                {
                    StaticTarget = slideEnd + new Vector3(0f, 0.025f, 0.03f),
                    Duration = 0.07f,
                    ArcHeight = 0f,
                    PalmDown = true
                }
            };

            _leftReach.Release();
            _rightReach.StartSequence(GetCurrentHandTipWorld(isLeft: false), legs, retractSpeed: 2.8f);
        }

        /// <summary>
        /// Reaches smoothly directly onto a specific card on the table (Queen peek, Jack swap, etc.).
        /// </summary>
        public void PlayTouchTablePoint(Vector3 worldPos, float reachDuration = 0.22f, float holdDuration = 0.40f, Transform trackedCard = null)
        {
            if (_matchOverLocked || _emergeBlend < 0.75f) return;

            bool useLeft = worldPos.x > 0.03f;
            ArmReachTrack activeTrack = useLeft ? _leftReach : _rightReach;
            ArmReachTrack otherTrack = useLeft ? _rightReach : _leftReach;
            otherTrack.Release();

            Vector3 clampedPos = new Vector3(
                Mathf.Clamp(worldPos.x, -0.45f, 0.45f),
                Mathf.Max(worldPos.y + 0.025f, 0.80f),
                Mathf.Clamp(worldPos.z, -0.12f, 0.56f)
            );

            var legs = new List<ReachLeg>
            {
                new ReachLeg
                {
                    StaticTarget = clampedPos,
                    TrackedCard = trackedCard,
                    TrackOffset = new Vector3(0f, 0.025f, 0f),
                    Duration = reachDuration,
                    ArcHeight = 0.06f,
                    PalmDown = true
                },
                new ReachLeg
                {
                    StaticTarget = clampedPos,
                    TrackedCard = trackedCard,
                    TrackOffset = new Vector3(0f, 0.025f, 0f),
                    Duration = holdDuration,
                    ArcHeight = 0f,
                    PalmDown = true
                }
            };

            activeTrack.StartSequence(GetCurrentHandTipWorld(useLeft), legs, retractSpeed: 3.8f);
        }

        /// <summary>
        /// Reaches straight onto the exact DutchBell plunger position and slaps it cleanly!
        /// </summary>
        public void PlayRingBellAt(Vector3 bellWorldPos)
        {
            if (_matchOverLocked) return;
            _isDealingLoop = false;

            bool useLeft = bellWorldPos.x > 0.05f;
            ArmReachTrack activeTrack = useLeft ? _leftReach : _rightReach;
            ArmReachTrack otherTrack = useLeft ? _rightReach : _leftReach;
            otherTrack.Release();

            Vector3 aboveBell = bellWorldPos + new Vector3(0f, 0.14f, 0.02f);
            Vector3 strikeBell = bellWorldPos + new Vector3(0f, 0.055f, 0.01f);

            var legs = new List<ReachLeg>
            {
                new ReachLeg { StaticTarget = aboveBell, Duration = 0.20f, ArcHeight = 0.04f, PalmDown = true },
                new ReachLeg { StaticTarget = strikeBell, Duration = 0.09f, ArcHeight = 0f, PalmDown = true },
                new ReachLeg { StaticTarget = strikeBell, Duration = 0.14f, ArcHeight = 0f, PalmDown = true }
            };

            activeTrack.StartSequence(GetCurrentHandTipWorld(useLeft), legs, retractSpeed: 4.5f);
        }

        /// <summary>
        /// Two-handed brazen cheat grab reaching directly onto both cards being stolen/swapped!
        /// </summary>
        public void PlayCheatGrabCards(Vector3 cardAPos, Vector3 cardBPos, float holdDuration = 0.55f)
        {
            if (_matchOverLocked) return;
            _isDealingLoop = false;
            ShowPose(DealerPose.S2_Cheat_Unhinged, holdDuration + 0.9f);

            // Assign leftmost card to Right hand (-X) and rightmost card to Left hand (+X)
            Vector3 rightTarget = cardAPos.x <= cardBPos.x ? cardAPos : cardBPos;
            Vector3 leftTarget = cardAPos.x <= cardBPos.x ? cardBPos : cardAPos;

            rightTarget.z = Mathf.Clamp(rightTarget.z, -0.05f, 0.52f);
            leftTarget.z = Mathf.Clamp(leftTarget.z, -0.05f, 0.52f);

            _rightReach.StartSequence(GetCurrentHandTipWorld(false), new[]
            {
                new ReachLeg { StaticTarget = rightTarget + Vector3.up * 0.03f, Duration = 0.24f, ArcHeight = 0.07f, PalmDown = true },
                new ReachLeg { StaticTarget = rightTarget + Vector3.up * 0.03f, Duration = holdDuration, ArcHeight = 0f, PalmDown = true }
            }, retractSpeed: 3.6f);

            _leftReach.StartSequence(GetCurrentHandTipWorld(true), new[]
            {
                new ReachLeg { StaticTarget = leftTarget + Vector3.up * 0.03f, Duration = 0.24f, ArcHeight = 0.07f, PalmDown = true },
                new ReachLeg { StaticTarget = leftTarget + Vector3.up * 0.03f, Duration = holdDuration, ArcHeight = 0f, PalmDown = true }
            }, retractSpeed: 3.6f);
        }

        // Backwards-compatible wrapper overloads
        public void PlayPlaceCard(float holdSeconds = 1.05f, float targetWorldX = 0f)
        {
            PlayPlaceCardAt(new Vector3(targetWorldX, 0.784f, 0.01f), null, 0.30f, 0.10f);
        }

        public void PlayDrawCard(float holdSeconds = 0.95f, float targetWorldX = 0f, bool holdCardAfter = true)
        {
            PlayDrawCardFromTable(
                new Vector3(targetWorldX, 0.784f, 0.01f),
                new Vector3(0f, 0.96f, 0.54f),
                null, 0.22f, 0.28f, holdCardAfter ? holdSeconds : 0.1f
            );
        }

        public void SetDealingCards(bool active)
        {
            if (_matchOverLocked) return;
            _isDealingLoop = active;
            if (!active)
                ClearAllHandReaches();
        }

        public void PlayRingBell(float holdSeconds = 0.95f)
        {
            PlayRingBellAt(new Vector3(-0.66f, 0.78f, -0.18f));
        }

        public void PlayCheatSwipe(float holdSeconds = 1.45f)
        {
            PlayCheatGrabCards(new Vector3(-0.14f, 0.784f, 0.18f), new Vector3(0.14f, 0.784f, 0.18f), 0.55f);
        }

        /// <summary>
        /// Plays the 2-beat physical drug-taking sequence:
        /// 1) Plants both palms on the tabletop and smoothly slides her nose along the exact powder line (targetLineX)
        /// 2) Rises back up wiping/pinching her nose as the rush hits (Dealer_Penalty_TakeDrug)
        /// </summary>
        public void PlayTakeDrugPenalty(float snortDuration = 1.85f, float recoverDuration = 1.6f, float targetLineX = 0f)
        {
            _isDealingLoop = false;
            ClearAllHandReaches(immediate: true);
            _snortTargetX = targetLineX;
            _snortSpeedScale = SnortClipBaseDuration / Mathf.Clamp(snortDuration, 0.9f, 3.2f);
            _hasFollowUpPose = true;
            _followUpPose = DealerPose.Dealer_Penalty_TakeDrug;
            _followUpDuration = recoverDuration;
            ShowPose(DealerPose.Dealer_Penalty_SnortTable, snortDuration, keepFollowUp: true, forceRestart: true);
        }

        public void ShowHoldingCard(float holdSeconds = 1.4f)
        {
            if (_matchOverLocked) return;
            ShowPose(DealerPose.Dealer_HoldCard, holdSeconds);
        }

        public void ShowMatchOutcome(bool dealerWon)
        {
            _isDealingLoop = false;
            ClearAllHandReaches();
            _matchOverLocked = true;
            if (!dealerWon && _isCollapsingUnderTable)
                return;
            ShowPose(dealerWon ? DealerPose.Dealer_Victory_Boss : DealerPose.Dealer_Defeated_Overdosed);
        }

        public void PlayCollapseUnderTable()
        {
            _isDealingLoop = false;
            ClearAllHandReaches(immediate: true);
            _matchOverLocked = true;
            _hasFollowUpPose = false;
            _returnToIdleTimer = 0f;
            _isCollapsingUnderTable = true;
            ShowPose(DealerPose.Dealer_CollapseUnderTable, forceRestart: true);
        }

        public void ReturnToIdleIfNotMatchOver()
        {
            if (_matchOverLocked || _emergeBlend < 0.75f || _isDealingLoop) return;
            if (IsPriorityActionActive())
                return;
            ShowIdleForStage();
        }

        public void NotifyVoiceTick()
        {
            _talkBounce = 1f;
            _talkPhase += 1.75f;
        }

        private bool IsPriorityActionActive()
        {
            if (_returnToIdleTimer <= 0f) return false;
            return _currentPose == DealerPose.Dealer_Penalty_SnortTable ||
                   _currentPose == DealerPose.Dealer_Penalty_TakeDrug;
        }

        private static bool IsOneShotAction(DealerPose pose)
        {
            return pose == DealerPose.Dealer_Penalty_SnortTable ||
                   pose == DealerPose.Dealer_Penalty_TakeDrug ||
                   pose == DealerPose.Dealer_PlaceCard ||
                   pose == DealerPose.Dealer_DrawCard ||
                   pose == DealerPose.Dealer_RingBell ||
                   pose == DealerPose.Dealer_CheatSwipe ||
                   pose == DealerPose.Dealer_CollapseUnderTable;
        }

        public void ShowPose(DealerPose pose, float returnToIdleAfter = 0f, bool keepFollowUp = false, bool forceRestart = false)
        {
            if (!keepFollowUp)
                _hasFollowUpPose = false;
            _returnToIdleTimer = returnToIdleAfter;

            if (!forceRestart && _currentPose == pose)
                return;

            _currentPose = pose;
            CrossFadeToPose(pose, forceRestart);
        }

        private void SetPoseImmediate(DealerPose pose)
        {
            _currentPose = pose;
            if (_animator == null) return;
            _animator.speed = 1f;
            if (StateHashes.TryGetValue(pose, out int hash) && _animator.HasState(0, hash))
                _animator.Play(hash, 0, 0f);
        }

        private void CrossFadeToPose(DealerPose pose, bool forceRestart)
        {
            if (_animator == null) return;

            _animator.speed = (pose == DealerPose.Dealer_Penalty_SnortTable) ? _snortSpeedScale : 1f;

            if (StateHashes.TryGetValue(pose, out int hash) && _animator.HasState(0, hash))
            {
                bool oneShot = IsOneShotAction(pose);
                float blend = oneShot ? _actionBlendDuration : _poseBlendDuration;
                float normalizedOffset = (oneShot || forceRestart) ? 0f : float.NegativeInfinity;
                _animator.CrossFadeInFixedTime(hash, blend, 0, normalizedOffset);
            }
            else
            {
                Debug.LogWarning($"[DealerVisualController] Animator state not found: {pose}");
            }
        }

        // ==================== DIALOGUE TRIGGER REACTIONS ====================

        public void OnDialogueStarted(DealerDialogueTrigger? trigger, DialogueTone tone, int priority)
        {
            if (_emergeBlend < 0.75f || _isDealingLoop)
                return;

            if (IsPriorityActionActive())
                return;

            if (trigger.HasValue)
            {
                switch (trigger.Value)
                {
                    case DealerDialogueTrigger.IntroWakeUpDarkFirst:
                    case DealerDialogueTrigger.IntroWakeUpDarkReturning:
                    case DealerDialogueTrigger.IntroBeforeEmerge:
                        return;
                    case DealerDialogueTrigger.IntroEmergeTutorial:
                        ShowPose(DealerPose.S0_Idle_Neutral);
                        return;
                    case DealerDialogueTrigger.IntroEmergeSkipTutorial:
                        ShowPose(DealerPose.S0_Mocking_Smirk);
                        return;
                    case DealerDialogueTrigger.IntroPouringBaggies:
                    case DealerDialogueTrigger.IntroGameBegins:
                        ShowOminousForStage();
                        return;

                    case DealerDialogueTrigger.MatchOverDealerWin:
                        ShowMatchOutcome(dealerWon: true);
                        return;
                    case DealerDialogueTrigger.MatchOverPlayerWin:
                    case DealerDialogueTrigger.MatchOverPlayerWinAfterCheat:
                        ShowMatchOutcome(dealerWon: false);
                        return;

                    case DealerDialogueTrigger.DealerTakesDrugPenalty:
                    case DealerDialogueTrigger.RoundOverPlayerWin:
                    case DealerDialogueTrigger.RoundOverDealerFailedDutch:
                    case DealerDialogueTrigger.RoundOverZeroPointsPlayer:
                        if (_currentPose != DealerPose.Dealer_Penalty_SnortTable && _currentPose != DealerPose.Dealer_Penalty_TakeDrug)
                            ShowAnnoyedForStage();
                        return;

                    case DealerDialogueTrigger.PlayerTakesDrugPenalty:
                        ShowOminousForStage();
                        return;

                    case DealerDialogueTrigger.RoundStartDealerCheatMode:
                    case DealerDialogueTrigger.DealerCheatBrazenSwap:
                    case DealerDialogueTrigger.DealerCheatSleeveDig:
                    case DealerDialogueTrigger.DealerCheatIllegalDumpScramble:
                    case DealerDialogueTrigger.RulesSheetReadAfterCheat:
                        ShowPose(DealerPose.S2_Cheat_Unhinged);
                        return;

                    case DealerDialogueTrigger.PlayerIdleTurn:
                    case DealerDialogueTrigger.InitialPeekSlow:
                    case DealerDialogueTrigger.RulesSheetReadAgain:
                        ShowPose(DealerPose.Dealer_Bored_Impatient);
                        return;

                    case DealerDialogueTrigger.DealerAbilityQueenOwn:
                    case DealerDialogueTrigger.DealerTakeFromDiscard:
                    case DealerDialogueTrigger.InitialPeekFirstCard:
                        ShowPose(DealerPose.Dealer_HoldCard);
                        return;

                    case DealerDialogueTrigger.TouchDealerCardsForbidden:
                    case DealerDialogueTrigger.PlayerAbilityJackStoleGood:
                    case DealerDialogueTrigger.LockedBellClicked:
                        ShowAnnoyedForStage();
                        return;

                    case DealerDialogueTrigger.PlayerMatchFail:
                    case DealerDialogueTrigger.PlayerMatchFailHandLimit:
                    case DealerDialogueTrigger.PlayerSwapDiscardGoodCard:
                    case DealerDialogueTrigger.PlayerAbilityJackBadTrade:
                    case DealerDialogueTrigger.PlayerAbilityQueenPeekOwn:
                    case DealerDialogueTrigger.DealerAbilityJackStealKnown:
                    case DealerDialogueTrigger.DealerMatchChain:
                    case DealerDialogueTrigger.RoundOverDealerWin:
                    case DealerDialogueTrigger.RoundOverPlayerFailedDutch:
                    case DealerDialogueTrigger.RoundOverPlayerFailedDutchTie:
                    case DealerDialogueTrigger.RoundOverZeroPointsDealer:
                    case DealerDialogueTrigger.RoundOverPlayerDisaster:
                    case DealerDialogueTrigger.MatchRematchAfterDealerWin:
                        ShowMockingForStage();
                        return;

                    case DealerDialogueTrigger.MatchStartFirst:
                    case DealerDialogueTrigger.MatchRematchAfterPlayerWin:
                    case DealerDialogueTrigger.RoundStartPlayerLastLife:
                    case DealerDialogueTrigger.RoundStartSuddenDeath:
                    case DealerDialogueTrigger.PlayerCallDutch:
                    case DealerDialogueTrigger.PlayerCallDutchEarly:
                    case DealerDialogueTrigger.DealerCallDutch:
                    case DealerDialogueTrigger.DealerLowCardCount:
                    case DealerDialogueTrigger.PlayerMatchDownToLowCards:
                    case DealerDialogueTrigger.PlayerTakeLowFromDiscard:
                    case DealerDialogueTrigger.PlayerDiscardDrawnLow:
                    case DealerDialogueTrigger.PlayerAbilityQueenPeekDealer:
                    case DealerDialogueTrigger.DealerAbilityQueenPlayer:
                    case DealerDialogueTrigger.RoundOverCloseCall:
                    case DealerDialogueTrigger.TutorialCallDutch:
                    case DealerDialogueTrigger.TutorialDutchCalled:
                        ShowOminousForStage();
                        return;

                    case DealerDialogueTrigger.TutorialStartPeek:
                    case DealerDialogueTrigger.TutorialPeekConfirm:
                    case DealerDialogueTrigger.TutorialDealerTurn:
                        ShowPose(DealerPose.Dealer_HoldCard);
                        return;
                    case DealerDialogueTrigger.TutorialFinishWin:
                    case DealerDialogueTrigger.TutorialFinishLose:
                        ShowPose(DealerPose.S0_Mocking_Smirk);
                        return;
                }
            }

            switch (tone)
            {
                case DialogueTone.Cheat:
                    ShowPose(DealerPose.S2_Cheat_Unhinged);
                    break;
                case DialogueTone.Mocking:
                    ShowMockingForStage();
                    break;
                case DialogueTone.Ominous:
                    ShowOminousForStage();
                    break;
                default:
                    ShowIdleForStage();
                    break;
            }
        }

        // ==================== UPDATE & PROCEDURAL LATE IK OVERLAYS ====================

        private void Update()
        {
            if (_returnToIdleTimer > 0f)
            {
                _returnToIdleTimer -= Time.deltaTime;
                if (_returnToIdleTimer <= 0f)
                {
                    if (_hasFollowUpPose)
                    {
                        _hasFollowUpPose = false;
                        ShowPose(_followUpPose, _followUpDuration, forceRestart: true);
                    }
                    else if (!_matchOverLocked && !_isDealingLoop)
                    {
                        ShowIdleForStage();
                    }
                }
            }

            _talkBounce = Mathf.Lerp(_talkBounce, 0f, Time.deltaTime * 14f);

            // Advance darkness emergence smoothly
            if (_isEmerging)
            {
                _emergeElapsed += Time.deltaTime;
                float rawT = Mathf.Clamp01(_emergeElapsed / _emergeDuration);
                _emergeBlend = rawT * rawT * (3f - 2f * rawT);
                if (rawT >= 1f)
                {
                    _emergeBlend = 1f;
                    _isEmerging = false;
                }
            }

            // Advance real-time 3D hand reach sequences
            _rightReach.UpdateTrack(Time.deltaTime);
            _leftReach.UpdateTrack(Time.deltaTime);

            // Smooth horizontal alignment with the specific powder line when snorting
            bool isSnorting = _currentPose == DealerPose.Dealer_Penalty_SnortTable;
            float desiredSnortX = isSnorting ? _snortTargetX : 0f;
            _snortCurrentX = Mathf.Lerp(_snortCurrentX, desiredSnortX, Time.deltaTime * 7.5f);

            // Smooth whole-body step/lean assist so her arm effortlessly reaches Deck, Discard Pile, or Bell!
            Vector3 desiredBodyOffset = Vector3.zero;
            float desiredPitch = 0f;
            float desiredYaw = 0f;

            float maxW = Mathf.Max(_rightReach.Weight, _leftReach.Weight);
            if (!isSnorting && maxW > 0.005f)
            {
                Vector3 focusTarget = ComputeReachFocusTarget();
                // Step slightly closer toward the table edge (never clipping table edge at Z = 0.53!)
                float needFwd = Mathf.Clamp((0.52f - focusTarget.z) * 0.44f, 0f, 0.25f) * maxW;
                float needLat = Mathf.Clamp(focusTarget.x * 0.52f, -0.36f, 0.36f) * maxW;
                desiredBodyOffset = new Vector3(needLat, 0f, -needFwd);

                // Upper spine bends forward & yaws smoothly toward the exact target card!
                desiredPitch = Mathf.Clamp((0.52f - focusTarget.z) * 66f, 0f, 36f) * maxW;
                float relX = focusTarget.x - (_modelRootPosition.x + needLat);
                desiredYaw = Mathf.Clamp(relX * 42f, -22f, 22f) * maxW;
            }

            _reachBodyOffsetCurrent = Vector3.Lerp(_reachBodyOffsetCurrent, desiredBodyOffset, Time.deltaTime * 10f);
            _reachLeanPitchCurrent = Mathf.Lerp(_reachLeanPitchCurrent, desiredPitch, Time.deltaTime * 10f);
            _reachLeanYawCurrent = Mathf.Lerp(_reachLeanYawCurrent, desiredYaw, Time.deltaTime * 10f);

            float emergeRemain = 1f - _emergeBlend;
            float hiddenZ = emergeRemain * 0.28f;

            transform.position = _modelRootPosition + new Vector3(
                _snortCurrentX + _reachBodyOffsetCurrent.x,
                0f,
                hiddenZ + _reachBodyOffsetCurrent.z
            );
            transform.rotation = Quaternion.Euler(_modelRootEuler);
            transform.localScale = Vector3.one * _modelScale;

            ApplyVisualShading(_emergeBlend, forceImmediate: false);
            _darknessLighting?.SetReveal(_emergeBlend);
        }

        private Vector3 ComputeReachFocusTarget()
        {
            float rw = _rightReach.Weight;
            float lw = _leftReach.Weight;
            if (rw > 0.001f && lw > 0.001f)
                return (_rightReach.CurrentTipPos * rw + _leftReach.CurrentTipPos * lw) / (rw + lw);
            return rw >= lw ? _rightReach.CurrentTipPos : _leftReach.CurrentTipPos;
        }

        private void LateUpdate()
        {
            // 1. Real-time 3D Upper-Body Lean + Exact 2-Bone Arm IK + Head Look-At toward active card/pile/bell!
            ApplyProceduralCardReachIK();

            // 2. Clean, bug-free facial lip-sync & darkness eye blinks (NEVER lets visemes stack!)
            ApplyFacialOverlays();
        }

        private void ApplyProceduralCardReachIK()
        {
            if (_currentPose == DealerPose.Dealer_Penalty_SnortTable || _isCollapsingUnderTable)
                return;

            float maxW = Mathf.Max(_rightReach.Weight, _leftReach.Weight);
            if (maxW <= 0.002f)
                return;

            // 1) Smooth spine lean forward & yaw toward the exact target card (in world space, around X and Y!)
            // Facing -Z world: leaning forward toward -Z rotates around world -X!
            if (Mathf.Abs(_reachLeanPitchCurrent) > 0.05f || Mathf.Abs(_reachLeanYawCurrent) > 0.05f)
            {
                ApplyWorldBoneDelta(_spine,  Quaternion.Euler(-_reachLeanPitchCurrent * 0.34f, -_reachLeanYawCurrent * 0.35f, 0f));
                ApplyWorldBoneDelta(_spine1, Quaternion.Euler(-_reachLeanPitchCurrent * 0.34f, -_reachLeanYawCurrent * 0.35f, 0f));
                ApplyWorldBoneDelta(_spine2, Quaternion.Euler(-_reachLeanPitchCurrent * 0.32f, -_reachLeanYawCurrent * 0.30f, 0f));
            }

            // 2) Smooth head glance down toward the exact card/pile she's touching!
            Vector3 focusTarget = ComputeReachFocusTarget();
            if (_head != null)
            {
                Vector3 toTarget = (focusTarget - _head.position).normalized;
                Vector3 lookDir = Vector3.Slerp(-Vector3.forward, toTarget, 0.72f).normalized;
                // Compute pitch/yaw offset from straight forward (-Z): +yaw means target is on +X
                float headPitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(-lookDir.y, -0.8f, 0.8f)) * Mathf.Rad2Deg, -10f, 34f);
                float headYaw = Mathf.Clamp(Mathf.Atan2(lookDir.x, Mathf.Max(0.15f, -lookDir.z)) * Mathf.Rad2Deg, -28f, 28f);
                // Counteract part of spine pitch so head looks naturally down at the card
                float netPitch = (headPitch - _reachLeanPitchCurrent * 0.65f) * maxW;
                float netYaw = (headYaw - _reachLeanYawCurrent * 0.5f) * maxW;
                ApplyWorldBoneDelta(_neck, Quaternion.Euler(-netPitch * 0.35f, -netYaw * 0.35f, 0f));
                ApplyWorldBoneDelta(_head, Quaternion.Euler(-netPitch * 0.65f, -netYaw * 0.65f, 0f));
            }

            // 3) Solve exact anatomical 2-bone IK for Right and/or Left arm!
            if (_rightReach.Weight > 0.002f && _rightArm.Valid)
                SolveTwoBoneArmIK(_rightArm, isLeft: false, _rightReach.CurrentTipPos, _rightReach.Weight, _rightReach.PalmDown);

            if (_leftReach.Weight > 0.002f && _leftArm.Valid)
                SolveTwoBoneArmIK(_leftArm, isLeft: true, _leftReach.CurrentTipPos, _leftReach.Weight, _leftReach.PalmDown);
        }

        private static void ApplyWorldBoneDelta(Transform bone, Quaternion worldDelta)
        {
            if (bone == null) return;
            bone.rotation = worldDelta * bone.rotation;
        }

        private void SolveTwoBoneArmIK(ArmBones arm, bool isLeft, Vector3 tipTargetWorld, float weight, bool palmDown)
        {
            // Small natural clavicle protraction toward target when reaching far forward
            if (arm.Shoulder != null)
            {
                float sgn = isLeft ? 1f : -1f;
                Vector3 toT = tipTargetWorld - arm.Shoulder.position;
                float reachExtra = Mathf.Clamp((toT.magnitude - 0.38f) / 0.25f, 0f, 1f) * weight;
                if (reachExtra > 0.01f)
                    ApplyWorldBoneDelta(arm.Shoulder, Quaternion.Euler(-6f * reachExtra, 12f * sgn * reachExtra, 0f));
            }

            Vector3 S = arm.UpperArm.position;
            Vector3 E = arm.ForeArm.position;
            Vector3 W = arm.Hand.position;

            float L1 = Vector3.Distance(S, E);
            float L2 = Vector3.Distance(E, W);
            if (L1 < 0.02f || L2 < 0.02f) return;

            // Convert desired fingertip position -> desired wrist position so FINGERTIPS land exactly on the card!
            Vector3 approachDir = (tipTargetWorld - S);
            approachDir.y *= 0.35f; // Hand approaches roughly horizontally across table
            if (approachDir.sqrMagnitude < 0.0001f) approachDir = -Vector3.forward;
            approachDir.Normalize();

            Vector3 wristTarget = palmDown
                ? tipTargetWorld - approachDir * (arm.WristToTipLength * 0.82f) + Vector3.up * 0.016f
                : tipTargetWorld - Vector3.up * (arm.WristToTipLength * 0.45f) + Vector3.forward * (arm.WristToTipLength * 0.55f);

            Vector3 toW = wristTarget - S;
            float dist = toW.magnitude;
            float maxReach = (L1 + L2) * 0.992f;
            float minReach = Mathf.Abs(L1 - L2) + 0.03f;
            float d = Mathf.Clamp(dist, minReach, maxReach);
            Vector3 dir = dist > 0.0001f ? (toW / dist) : -Vector3.forward;

            // Law of cosines for exact elbow bend
            float cosA = Mathf.Clamp((L1 * L1 + d * d - L2 * L2) / (2f * L1 * d), -1f, 1f);
            float sinA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA));

            // Natural outward + slightly back + slightly up elbow pole (NANA faces -Z, so +Z is behind her!)
            float sideSign = isLeft ? 1f : -1f;
            Vector3 poleHint = S + new Vector3(sideSign * 0.42f, palmDown ? 0.10f : -0.14f, 0.28f);
            Vector3 poleVec = poleHint - S;
            Vector3 polePerp = poleVec - dir * Vector3.Dot(poleVec, dir);
            if (polePerp.sqrMagnitude < 0.0001f)
                polePerp = Vector3.Cross(dir, Vector3.up);
            polePerp.Normalize();

            Vector3 E_goal = S + dir * (L1 * cosA) + polePerp * (L1 * sinA);
            Vector3 W_goal = S + dir * d;

            // Step 1: Rotate UpperArm minimally to aim E -> E_goal
            Quaternion uaDelta = Quaternion.FromToRotation((E - S).normalized, (E_goal - S).normalized);
            arm.UpperArm.rotation = Quaternion.Slerp(arm.UpperArm.rotation, uaDelta * arm.UpperArm.rotation, weight);

            // Step 2: Re-read updated E and W, rotate ForeArm minimally to aim W -> W_goal
            Vector3 E_now = arm.ForeArm.position;
            Vector3 W_now = arm.Hand.position;
            Quaternion faDelta = Quaternion.FromToRotation((W_now - E_now).normalized, (W_goal - E_now).normalized);
            arm.ForeArm.rotation = Quaternion.Slerp(arm.ForeArm.rotation, faDelta * arm.ForeArm.rotation, weight);

            // Step 3: Smooth forearm pronation + wrist alignment so palm faces naturally down onto the card (or toward NANA when peeking!)
            Vector3 desiredHandFwd = palmDown
                ? (tipTargetWorld - arm.Hand.position).normalized
                : (Vector3.up * 0.72f + Vector3.forward * 0.42f + Vector3.right * (isLeft ? -0.35f : 0.35f)).normalized;
            Vector3 desiredPalm = palmDown
                ? Vector3.down
                : (Vector3.forward * 0.85f + Vector3.right * (isLeft ? -0.4f : 0.4f)).normalized;

            Vector3 faAxis = (arm.Hand.position - arm.ForeArm.position).normalized;
            Vector3 curPalm = arm.Hand.TransformDirection(arm.HandPalmLocal).normalized;

            // Project current and desired palm normals perpendicular to forearm axis -> smooth pronation twist (65% forearm, 35% hand!)
            Vector3 curPalmPerp = Vector3.ProjectOnPlane(curPalm, faAxis);
            Vector3 desPalmPerp = Vector3.ProjectOnPlane(desiredPalm, faAxis);
            if (curPalmPerp.sqrMagnitude > 0.01f && desPalmPerp.sqrMagnitude > 0.01f)
            {
                float twistDeg = Vector3.SignedAngle(curPalmPerp.normalized, desPalmPerp.normalized, faAxis);
                twistDeg = Mathf.Clamp(twistDeg, -85f, 85f) * weight;
                arm.ForeArm.rotation = Quaternion.AngleAxis(twistDeg * 0.65f, faAxis) * arm.ForeArm.rotation;
                arm.Hand.rotation = Quaternion.AngleAxis(twistDeg * 0.35f, faAxis) * arm.Hand.rotation;
            }

            // Gentle wrist alignment so fingertips point smoothly at the exact card
            if (desiredHandFwd.sqrMagnitude > 0.01f)
            {
                Vector3 curFwd = arm.Hand.TransformDirection(arm.HandForwardLocal).normalized;
                Quaternion wristAim = Quaternion.FromToRotation(curFwd, desiredHandFwd);
                arm.Hand.rotation = Quaternion.Slerp(arm.Hand.rotation, wristAim * arm.Hand.rotation, weight * 0.85f);
            }
        }

        private void ApplyFacialOverlays()
        {
            if (_smr == null) return;

            // ALWAYS zero out un-keyed viseme blendshapes so they can NEVER accumulate or lock the mouth open!
            for (int i = 0; i < _visemeIndicesToZero.Count; i++)
                _smr.SetBlendShapeWeight(_visemeIndicesToZero[i], 0f);

            // Subtle, tasteful voice-synced jaw motion ONLY while speaking (capped cleanly at 20%!)
            if (_talkBounce > 0.02f && _currentPose != DealerPose.Dealer_Penalty_SnortTable)
            {
                float wave = 0.50f + 0.50f * Mathf.Sin(_talkPhase);
                float talkJaw = _talkBounce * wave * 20f;
                if (_bsJawOpen >= 0)
                {
                    float clipJaw = _smr.GetBlendShapeWeight(_bsJawOpen);
                    _smr.SetBlendShapeWeight(_bsJawOpen, Mathf.Clamp(Mathf.Max(clipJaw, talkJaw), 0f, 28f));
                }
                if (_jawBone != null)
                    _jawBone.localRotation *= Quaternion.Euler(_talkBounce * wave * 2.2f, 0f, 0f);
            }

            // Natural eye blink while staring out from the dark intro
            if (_emergeBlend < 0.95f && !_isEmerging)
            {
                float blinkWeight = 0f;
                if (_darkBlinking)
                {
                    _darkBlinkElapsed += Time.deltaTime;
                    float bp = Mathf.Clamp01(_darkBlinkElapsed / 0.16f);
                    blinkWeight = (bp < 0.5f ? bp * 2f : (1f - bp) * 2f) * 100f;
                    if (_darkBlinkElapsed >= 0.16f)
                    {
                        _darkBlinking = false;
                        _darkBlinkTimer = UnityEngine.Random.Range(2.8f, 5.0f);
                    }
                }
                else
                {
                    _darkBlinkTimer -= Time.deltaTime;
                    if (_darkBlinkTimer <= 0f)
                    {
                        _darkBlinking = true;
                        _darkBlinkElapsed = 0f;
                    }
                }

                if (blinkWeight > 0.1f)
                {
                    SetMaxBlendShapeWeight(_bsBlinkL, blinkWeight);
                    SetMaxBlendShapeWeight(_bsBlinkR, blinkWeight);
                }
            }
        }

        private void SetMaxBlendShapeWeight(int index, float value)
        {
            if (index < 0) return;
            float cur = _smr.GetBlendShapeWeight(index);
            if (value > cur)
                _smr.SetBlendShapeWeight(index, Mathf.Clamp(value, 0f, 100f));
        }

        private void ApplyVisualShading(float emergeBlend, bool forceImmediate)
        {
            bool isCheat = _currentPose == DealerPose.S2_Cheat_Unhinged || _currentPose == DealerPose.Dealer_CheatSwipe;
            Color targetTint = isCheat ? _cheatTint : _normalTint;
            _currentTint = forceImmediate
                ? targetTint
                : Color.Lerp(_currentTint, targetTint, Time.deltaTime * 6f);

            float bodyReveal = Mathf.SmoothStep(0.18f, 1.0f, emergeBlend);
            Color darkSilhouette = new Color(0.008f, 0.006f, 0.010f, 1f);

            for (int i = 0; i < _bodyMaterials.Count; i++)
            {
                Material mat = _bodyMaterials[i];
                if (mat == null) continue;
                Color litColor = _bodyBaseColors[i] * _currentTint;
                Color finalCol = Color.Lerp(darkSilhouette, litColor, bodyReveal);
                if (mat.HasProperty(BaseColorId))
                    mat.SetColor(BaseColorId, finalCol);
                else if (mat.HasProperty(ColorId))
                    mat.SetColor(ColorId, finalCol);

                if (mat.HasProperty(SmoothnessId))
                    mat.SetFloat(SmoothnessId, Mathf.Lerp(0.02f, _bodyBaseSmoothness[i], bodyReveal));
            }

            if (_eyeMaterial != null)
            {
                Color eyeLit = _eyeBaseColor * _currentTint;
                Color eyeCol = Color.Lerp(new Color(0.01f, 0.005f, 0.005f, 1f), eyeLit, bodyReveal);
                if (_eyeMaterial.HasProperty(BaseColorId))
                    _eyeMaterial.SetColor(BaseColorId, eyeCol);

                float darkGlow = 1f - Mathf.SmoothStep(0.45f, 0.96f, emergeBlend);
                float voiceBoost = 1f + _talkBounce * 0.35f;
                float idlePulse = 0.92f + 0.08f * Mathf.Sin(Time.time * 2.4f);
                float cheatGlow = isCheat ? 1.45f : 0f;
                float glowStrength = Mathf.Max(0.22f, darkGlow * 2.8f * voiceBoost * idlePulse, cheatGlow);

                if (_eyeMaterial.HasProperty(EmissionColorId))
                    _eyeMaterial.SetColor(EmissionColorId, new Color(glowStrength, glowStrength * 0.06f, glowStrength * 0.06f, 1f));
            }

            if (_faceFillLight != null)
            {
                float lightReveal = Mathf.SmoothStep(0.22f, 1.0f, emergeBlend);
                _faceFillLight.intensity = _tableBounceLightIntensity * lightReveal;
                Color lightTargetCol = isCheat ? new Color(1.0f, 0.32f, 0.28f, 1f) : _tableBounceLightColor;
                _faceFillLight.color = forceImmediate
                    ? lightTargetCol
                    : Color.Lerp(_faceFillLight.color, lightTargetCol, Time.deltaTime * 6f);
            }
        }
    }
}
