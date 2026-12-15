using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace GhostTag.EditorTools
{
    /// <summary>
    /// Kenney Mini Characters (CC0) as fighters. All six share one skeleton, so one Animator Controller built from
    /// character-male-a's embedded clips drives every one of them.
    /// Parameters match FighterAnimator: Speed (0..1), Grounded, Punch, Victory, Defeat.
    /// </summary>
    public static class KenneyCharacters
    {
        public const string Folder = KenneyDecor.Root + "/MiniCharacters";
        const string ControllerPath = "Assets/Art/Animation/GT_MiniCharacter.controller";
        public const string GhostModelPath = KenneyDecor.Root + "/GraveyardKit/character-ghost.fbx";
        const string GhostControllerPath = "Assets/Art/Animation/GT_Ghost.controller";
        public const float FighterHeight = 1.6f;

        public static bool Available => AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{ArtImportRules.AnimSource}.fbx") != null;

        public static GameObject Model(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{name}.fbx");

        static string _clipSource;
        static AnimationClip Clip(string name)
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(_clipSource ?? $"{Folder}/{ArtImportRules.AnimSource}.fbx")
                .OfType<AnimationClip>().FirstOrDefault(c => c.name == name);
            if (clip == null) Debug.LogWarning("[GT] Mini Characters clip missing: " + name);
            return clip;
        }

        public static RuntimeAnimatorController BuildController() { _clipSource = null; return Build(ControllerPath); }

        /// <summary>Same state machine driven by the Graveyard Kit ghost's own clips (its rig differs from the Mini Characters).</summary>
        public static RuntimeAnimatorController BuildGhostController() { _clipSource = GhostModelPath; var c = Build(GhostControllerPath); _clipSource = null; return c; }

        static RuntimeAnimatorController Build(string controllerPath)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(controllerPath));
            AssetDatabase.DeleteAsset(controllerPath);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Punch", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Victory", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Defeat", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Scared", AnimatorControllerParameterType.Trigger);
            ac.parameters = ac.parameters.Select(p => { if (p.name == "Grounded") p.defaultBool = true; return p; }).ToArray();

            var sm = ac.layers[0].stateMachine;

            var loco = ac.CreateBlendTreeInController("Locomotion", out var tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(Clip("idle"), 0f);
            tree.AddChild(Clip("walk"), 0.3f);
            tree.AddChild(Clip("sprint"), 1f);
            sm.defaultState = loco;

            var jump = sm.AddState("Jump"); jump.motion = Clip("jump"); jump.speed = 1.4f;
            var air = sm.AddState("Air"); air.motion = Clip("fall");
            var punch = sm.AddState("Punch"); punch.motion = Clip("attack-melee-right"); punch.speed = 1.8f;
            var win = sm.AddState("Victory"); win.motion = Clip("emote-yes");
            var lose = sm.AddState("Defeat"); lose.motion = Clip("die");
            var scared = sm.AddState("Scared"); scared.motion = Clip("emote-no"); scared.speed = 1.6f;

            AnimatorStateTransition T(AnimatorState from, AnimatorState to, float dur, float? exit = null)
            {
                var t = from.AddTransition(to);
                t.duration = dur; t.hasExitTime = exit.HasValue; if (exit.HasValue) t.exitTime = exit.Value;
                return t;
            }
            T(loco, jump, 0.08f).AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");
            T(jump, air, 0.15f, 0.85f);
            T(jump, loco, 0.1f).AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            T(air, loco, 0.1f).AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            T(punch, loco, 0.1f, 0.8f);
            T(scared, loco, 0.15f, 0.85f);

            AnimatorStateTransition Any(AnimatorState to, string trigger, float dur)
            {
                var t = sm.AddAnyStateTransition(to);
                t.duration = dur; t.canTransitionToSelf = false; t.hasExitTime = false;
                t.AddCondition(AnimatorConditionMode.If, 0, trigger);
                return t;
            }
            Any(punch, "Punch", 0.05f);
            Any(win, "Victory", 0.2f);
            Any(lose, "Defeat", 0.2f);
            Any(scared, "Scared", 0.05f);

            EditorUtility.SetDirty(ac);
            return ac;
        }

        /// <summary>Instantiates the model under the fighter's Visual root, scaled to fighter height, with the shared controller.</summary>
        public static GameObject Attach(string modelName, Transform visual, RuntimeAnimatorController controller)
            => AttachModel(Model(modelName), visual, controller, FighterHeight);

        public static GameObject AttachModel(GameObject src, Transform visual, RuntimeAnimatorController controller, float height)
        {
            if (src == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, visual);
            go.name = "Model";
            var b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            float s = height / Mathf.Max(0.01f, b.size.y);
            go.transform.localScale = Vector3.one * s;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            var anim = go.GetComponent<Animator>();
            if (anim == null) anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                smr.quality = SkinQuality.Bone2;
                smr.updateWhenOffscreen = false;
            }
            return go;
        }
    }
}
