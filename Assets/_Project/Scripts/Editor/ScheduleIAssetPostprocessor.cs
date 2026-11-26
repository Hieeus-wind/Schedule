using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ScheduleI.Editor
{
    /// <summary>
    /// Automatically configures palette_main.png, URP Lit palette materials, shared Humanoid Avatar from Base_NPC.fbx,
    /// and builds Humanoid_Animator.controller & FPS_Arms_Animator.controller.
    /// </summary>
    public class ScheduleIAssetPostprocessor : AssetPostprocessor
    {
        public const string PaletteTexturePath = "Assets/_Project/Art/Materials/palette_main.png";
        public const string MaterialsFolder = "Assets/_Project/Art/Materials";
        public const string AnimationsFolder = "Assets/_Project/Art/Animations";
        public const string BaseNpcPath = "Assets/_Project/Art/Models/Characters/Base_NPC.fbx";
        public const string HumanoidControllerPath = "Assets/_Project/Art/Animations/Humanoid_Animator.controller";
        public const string FpsArmsControllerPath = "Assets/_Project/Art/Animations/FPS_Arms_Animator.controller";
        public const string UpperBodyMaskPath = "Assets/_Project/Art/Animations/Mask_UpperBody.mask";

        private void OnPreprocessTexture()
        {
            if (assetPath.EndsWith("palette_main.png", StringComparison.OrdinalIgnoreCase))
            {
                var importer = (TextureImporter)assetImporter;
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.sRGBTexture = true;
            }
        }

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/_Project/Art/", StringComparison.OrdinalIgnoreCase))
                return;

            var importer = (ModelImporter)assetImporter;
            string fileName = Path.GetFileNameWithoutExtension(assetPath);

            if (assetPath.Equals(BaseNpcPath, StringComparison.OrdinalIgnoreCase))
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            }
            else if (fileName.StartsWith("FPS_", StringComparison.OrdinalIgnoreCase))
            {
                importer.animationType = ModelImporterAnimationType.Generic;
            }
            else if (assetPath.IndexOf("/Characters/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     fileName.StartsWith("NPC_", StringComparison.OrdinalIgnoreCase) ||
                     fileName.StartsWith("ANIM_NPC_", StringComparison.OrdinalIgnoreCase) ||
                     fileName.StartsWith("ANIM_Special_", StringComparison.OrdinalIgnoreCase))
            {
                importer.animationType = ModelImporterAnimationType.Human;
                var baseAvatar = LoadBaseNpcAvatar();
                if (baseAvatar != null)
                {
                    importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                    importer.sourceAvatar = baseAvatar;
                }
                else
                {
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                }
            }
        }

        private Material OnAssignMaterialModel(Material material, Renderer renderer)
        {
            if (!assetPath.StartsWith("Assets/_Project/Art/", StringComparison.OrdinalIgnoreCase))
                return null;

            string matName = material != null ? material.name : string.Empty;
            string targetMat = ResolveMaterialName(matName);
            string matPath = $"{MaterialsFolder}/{targetMat}.mat";

            var existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (existing != null)
                return existing;

            return null;
        }

        public static string ResolveMaterialName(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return "MAT_Palette_Matte";
            string lower = rawName.ToLowerInvariant();
            if (lower.Contains("screen") || lower.Contains("phone_screen")) return "MAT_Phone_Screen";
            if (lower.Contains("emission") || lower.Contains("glow") || lower.Contains("lamp") || lower.Contains("neon")) return "MAT_Emission_Glow";
            if (lower.Contains("metal") || lower.Contains("steel") || lower.Contains("chrome") || lower.Contains("iron")) return "MAT_Palette_Metal";
            if (lower.Contains("plastic") || lower.Contains("glass") || lower.Contains("gloss")) return "MAT_Palette_Plastic";
            return "MAT_Palette_Matte";
        }

        public static Avatar LoadBaseNpcAvatar()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(BaseNpcPath);
            if (assets == null) return null;
            return assets.OfType<Avatar>().FirstOrDefault();
        }

        [MenuItem("ScheduleI/Rebuild Materials & Animators")]
        public static void RebuildMaterialsAndAnimators()
        {
            EnsurePaletteTextureConfigured();
            EnsureCoreMaterials();
            BuildHumanoidAnimatorController();
            BuildFpsArmsAnimatorController();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ScheduleI] Materials & Animator Controllers rebuilt cleanly.");
        }

        public static void EnsurePaletteTextureConfigured()
        {
            var importer = AssetImporter.GetAtPath(PaletteTexturePath) as TextureImporter;
            if (importer == null) return;

            bool dirty = false;
            if (importer.filterMode != FilterMode.Point) { importer.filterMode = FilterMode.Point; dirty = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }

            if (dirty)
                importer.SaveAndReimport();
        }

        public static void EnsureCoreMaterials()
        {
            if (!AssetDatabase.IsValidFolder(MaterialsFolder))
            {
                Directory.CreateDirectory(MaterialsFolder);
                AssetDatabase.Refresh();
            }

            Texture2D palette = AssetDatabase.LoadAssetAtPath<Texture2D>(PaletteTexturePath);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            CreateOrUpdateMaterial($"{MaterialsFolder}/MAT_Palette_Matte.mat", urpLit, palette, 0.0f, 0.15f, false, Color.white);
            CreateOrUpdateMaterial($"{MaterialsFolder}/MAT_Palette_Plastic.mat", urpLit, palette, 0.0f, 0.55f, false, Color.white);
            CreateOrUpdateMaterial($"{MaterialsFolder}/MAT_Palette_Metal.mat", urpLit, palette, 0.85f, 0.72f, false, Color.white);
            CreateOrUpdateMaterial($"{MaterialsFolder}/MAT_Emission_Glow.mat", urpLit, palette, 0.0f, 0.4f, true, Color.white);
            CreateOrUpdateMaterial($"{MaterialsFolder}/MAT_Phone_Screen.mat", urpLit, null, 0.0f, 0.8f, true, new Color(0.08f, 0.14f, 0.22f, 1f));
        }

        private static Material CreateOrUpdateMaterial(string path, Shader shader, Texture2D baseMap, float metallic, float smoothness, bool emission, Color baseColor)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (shader != null && mat.shader != shader)
            {
                mat.shader = shader;
            }

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            if (baseMap != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", baseMap);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", baseMap);
            }
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

            if (emission)
            {
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionMap") && baseMap != null) mat.SetTexture("_EmissionMap", baseMap);
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", baseMap != null ? new Color(1.4f, 1.4f, 1.4f, 1f) : new Color(0.25f, 0.55f, 0.85f, 1f));
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static AnimatorController BuildHumanoidAnimatorController()
        {
            if (!Directory.Exists(AnimationsFolder))
                Directory.CreateDirectory(AnimationsFolder);

            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(UpperBodyMaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, false);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, false);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, false);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK, false);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFootIK, false);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
                AssetDatabase.CreateAsset(mask, UpperBodyMaskPath);
            }

            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(HumanoidControllerPath) != null)
                AssetDatabase.DeleteAsset(HumanoidControllerPath);

            var controller = AnimatorController.CreateAnimatorControllerAtPath(HumanoidControllerPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsCarrying", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsHoldingPhone", AnimatorControllerParameterType.Bool);
            controller.AddParameter("WorkState", AnimatorControllerParameterType.Int);
            controller.AddParameter("Greet", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Peek", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Surrender", AnimatorControllerParameterType.Trigger);

            // Layer 0: Base
            var baseLayer = controller.layers[0];
            baseLayer.name = "Base";
            var sm = baseLayer.stateMachine;

            var idle = AddState(sm, "Idle", FindAnimClip("NPC_Idle", "ANIM_NPC_Idle"));
            var walk = AddState(sm, "Walk", FindAnimClip("NPC_Walk"));
            var run = AddState(sm, "Run", FindAnimClip("NPC_Run"));
            var carryIdle = AddState(sm, "CarryIdle", FindAnimClip("NPC_Carry_Idle", "ANIM_NPC_Carry"));
            var carryWalk = AddState(sm, "CarryWalk", FindAnimClip("NPC_Carry_Walk", "ANIM_NPC_Carry"));
            var operate = AddState(sm, "OperateMachine", FindAnimClip("NPC_Operate_Machine", "ANIM_NPC_Operate_Machine"));
            var water = AddState(sm, "WaterPlant", FindAnimClip("NPC_Water_Plant", "ANIM_NPC_Water_Plant"));
            var pack = AddState(sm, "PackTable", FindAnimClip("NPC_Pack_Table", "ANIM_NPC_Pack_Table"));
            var depot = AddState(sm, "InteractDepot", FindAnimClip("NPC_Interact_Depot", "ANIM_NPC_Interact_Depot"));
            var greet = AddState(sm, "DoorGreet", FindAnimClip("NPC_Door_Open_Greet"));
            var peek = AddState(sm, "DoorPeek", FindAnimClip("NPC_Door_Peek_Suspicious"));
            var surrender = AddState(sm, "Surrender", FindAnimClip("NPC_Surrender_Arrested"));
            var tired = AddState(sm, "Tired", FindAnimClip("NPC_Tired_Slouch"));
            sm.defaultState = idle;

            AddFloatTransition(idle, walk, "Speed", AnimatorConditionMode.Greater, 0.1f);
            AddFloatTransition(walk, idle, "Speed", AnimatorConditionMode.Less, 0.1f);
            AddFloatTransition(walk, run, "Speed", AnimatorConditionMode.Greater, 3.5f);
            AddFloatTransition(run, walk, "Speed", AnimatorConditionMode.Less, 3.5f);

            AddBoolTransition(idle, carryIdle, "IsCarrying", true);
            AddBoolTransition(carryIdle, idle, "IsCarrying", false);
            AddFloatTransition(carryIdle, carryWalk, "Speed", AnimatorConditionMode.Greater, 0.1f);
            AddFloatTransition(carryWalk, carryIdle, "Speed", AnimatorConditionMode.Less, 0.1f);

            AddAnyTrigger(sm, greet, "Greet", idle);
            AddAnyTrigger(sm, peek, "Peek", idle);
            AddAnyTrigger(sm, surrender, "Surrender", null);

            // Suppress unused local warnings
            _ = operate; _ = water; _ = pack; _ = depot; _ = tired;

            // Layer 1: Mask_UpperBody
            var upperSm = new AnimatorStateMachine { name = "Mask_UpperBody", hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(upperSm, controller);
            var emptyUpper = upperSm.AddState("Empty");
            var phoneHold = AddState(upperSm, "PhoneHold", FindAnimClip("NPC_Phone_Hold_UpperBody", "ANIM_NPC_Phone_Hold_UpperBody"));
            upperSm.defaultState = emptyUpper;

            AddBoolTransition(emptyUpper, phoneHold, "IsHoldingPhone", true);
            AddBoolTransition(phoneHold, emptyUpper, "IsHoldingPhone", false);

            var layers = controller.layers.ToList();
            layers[0] = baseLayer;
            layers.Add(new AnimatorControllerLayer
            {
                name = "Mask_UpperBody",
                stateMachine = upperSm,
                avatarMask = mask,
                defaultWeight = 1f,
                blendingMode = AnimatorLayerBlendingMode.Override
            });
            controller.layers = layers.ToArray();

            EditorUtility.SetDirty(controller);
            return controller;
        }

        public static AnimatorController BuildFpsArmsAnimatorController()
        {
            if (!Directory.Exists(AnimationsFolder))
                Directory.CreateDirectory(AnimationsFolder);

            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(FpsArmsControllerPath) != null)
                AssetDatabase.DeleteAsset(FpsArmsControllerPath);

            var controller = AnimatorController.CreateAnimatorControllerAtPath(FpsArmsControllerPath);

            string[] triggers =
            {
                "RaisePhone", "LowerPhone", "TapPhone", "SwipePhone", "TossBurner",
                "Knock", "Use", "Deposit", "Watering", "Harvest", "MixPour", "PackBag"
            };
            foreach (var t in triggers)
                controller.AddParameter(t, AnimatorControllerParameterType.Trigger);

            controller.AddParameter("IsHoldingPhone", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsHoldingBox", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);

            var sm = controller.layers[0].stateMachine;
            var idle = AddState(sm, "Idle", FindAnimClip("FPS_Idle"));
            var phoneRaise = AddState(sm, "PhoneRaise", FindAnimClip("FPS_Phone_Raise"));
            var phoneIdle = AddState(sm, "PhoneIdle", FindAnimClip("FPS_Phone_Idle"));
            var phoneLower = AddState(sm, "PhoneLower", FindAnimClip("FPS_Phone_Lower"));
            var phoneTap = AddState(sm, "PhoneTap", FindAnimClip("FPS_Phone_Tap"));
            var phoneSwipe = AddState(sm, "PhoneSwipe", FindAnimClip("FPS_Phone_Swipe"));
            var tossBurner = AddState(sm, "TossBurner", FindAnimClip("FPS_Phone_TossBurner"));
            var knock = AddState(sm, "Knock", FindAnimClip("FPS_Interact_Knock"));
            var use = AddState(sm, "Use", FindAnimClip("FPS_Interact_Use"));
            var deposit = AddState(sm, "Deposit", FindAnimClip("FPS_Interact_Deposit"));
            var watering = AddState(sm, "Watering", FindAnimClip("FPS_Tool_Watering"));
            var harvest = AddState(sm, "Harvest", FindAnimClip("FPS_Tool_Harvest"));
            var mixPour = AddState(sm, "MixPour", FindAnimClip("FPS_Mix_Pour"));
            var packBag = AddState(sm, "PackBag", FindAnimClip("FPS_Pack_Bag"));
            var boxIdle = AddState(sm, "HoldBoxIdle", FindAnimClip("FPS_HoldBox_Idle"));
            var boxWalk = AddState(sm, "HoldBoxWalk", FindAnimClip("FPS_HoldBox_Walk"));
            sm.defaultState = idle;

            AddAnyTrigger(sm, phoneRaise, "RaisePhone", phoneIdle);
            AddAnyTrigger(sm, phoneLower, "LowerPhone", idle);
            AddAnyTrigger(sm, phoneTap, "TapPhone", phoneIdle);
            AddAnyTrigger(sm, phoneSwipe, "SwipePhone", phoneIdle);
            AddAnyTrigger(sm, tossBurner, "TossBurner", idle);
            AddAnyTrigger(sm, knock, "Knock", idle);
            AddAnyTrigger(sm, use, "Use", idle);
            AddAnyTrigger(sm, deposit, "Deposit", idle);
            AddAnyTrigger(sm, watering, "Watering", idle);
            AddAnyTrigger(sm, harvest, "Harvest", idle);
            AddAnyTrigger(sm, mixPour, "MixPour", idle);
            AddAnyTrigger(sm, packBag, "PackBag", idle);

            AddBoolTransition(idle, boxIdle, "IsHoldingBox", true);
            AddBoolTransition(boxIdle, idle, "IsHoldingBox", false);
            AddFloatTransition(boxIdle, boxWalk, "Speed", AnimatorConditionMode.Greater, 0.1f);
            AddFloatTransition(boxWalk, boxIdle, "Speed", AnimatorConditionMode.Less, 0.1f);

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimatorState AddState(AnimatorStateMachine sm, string stateName, AnimationClip clip)
        {
            var state = sm.AddState(stateName);
            state.motion = clip;
            return state;
        }

        private static void AddFloatTransition(AnimatorState from, AnimatorState to, string param, AnimatorConditionMode mode, float threshold)
        {
            var tr = from.AddTransition(to);
            tr.hasExitTime = false;
            tr.duration = 0.12f;
            tr.AddCondition(mode, threshold, param);
        }

        private static void AddBoolTransition(AnimatorState from, AnimatorState to, string param, bool value)
        {
            var tr = from.AddTransition(to);
            tr.hasExitTime = false;
            tr.duration = 0.12f;
            tr.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, param);
        }

        private static void AddAnyTrigger(AnimatorStateMachine sm, AnimatorState target, string triggerName, AnimatorState returnTo)
        {
            var anyTr = sm.AddAnyStateTransition(target);
            anyTr.hasExitTime = false;
            anyTr.duration = 0.08f;
            anyTr.AddCondition(AnimatorConditionMode.If, 0f, triggerName);

            if (returnTo != null)
            {
                var exitTr = target.AddTransition(returnTo);
                exitTr.hasExitTime = true;
                exitTr.exitTime = 0.9f;
                exitTr.duration = 0.1f;
            }
        }

        private static AnimationClip FindAnimClip(params string[] fbxNames)
        {
            foreach (var name in fbxNames)
            {
                string path = $"{AnimationsFolder}/{name}.fbx";
                var assets = AssetDatabase.LoadAllAssetsAtPath(path);
                if (assets == null) continue;
                var clip = assets.OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal));
                if (clip != null) return clip;
            }
            return null;
        }
    }
}
