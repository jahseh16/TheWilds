using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using If = UnityEditor.Animations.AnimatorConditionMode;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Connects the animations (menu Wilds/Personajes/Conectar animaciones; can be run again, the controllers keep their GUID):
    ///  - PlayerHumanoid.controller, for the man and the woman: AvatarAnimator sets its parameters;
    ///  - CannibalAI.controller and its overrides (men, woman): whoever moves the cannibals sets them;
    ///  - a few CC0 clips (Quaternius) for what the Mixamo set does not have: chopping, fist, picking up, working on the ground.
    /// The clips that walk are put in step (same foot at the same moment), so the blends between gaits do not shuffle.
    /// </summary>
    public static class AnimationSetup
    {
        const string Extra = "Assets/Characters/Player/Animations/", Cannibal = "Assets/Characters/Cannibals/Animations/";
        const string UpperMask = Extra + "UpperBody.mask", FemalePath = Cannibal + "CannibalAI_Female.overrideController";
        static readonly (string zip, string[] clips)[] Library =
        {
            ("02_Quaternius_UniversalAnimationLibrary_CC0.zip", new[] { "Fixing_Kneeling", "PickUp_Table" }),
            ("03_Quaternius_UniversalAnimationLibrary2_CC0.zip", new[] { "TreeChopping_Loop", "Farm_Harvest" }),
        };
        static Dictionary<string, AnimationClip> clips;
        static AnimationClip C(string name) => clips.TryGetValue(name, out var c) ? c : throw new Exception("Missing clip " + name);

        [MenuItem("Wilds/Personajes/Conectar animaciones")]
        public static void Menu() => Debug.Log(Run());

        public static string Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Leave Play mode first");
            if (Library.SelectMany(l => l.clips).Any(n => !File.Exists(Extra + n + ".anim"))) CannibalSetup.Extract(Library, Extra, new List<string>());
            clips = new Dictionary<string, AnimationClip>();
            foreach (var guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { "Assets/Animations", Extra.TrimEnd('/'), Cannibal.TrimEnd('/') }))
            {
                var c = AssetDatabase.LoadAssetAtPath<AnimationClip>(AssetDatabase.GUIDToAssetPath(guid));
                if (c != null) clips[c.name] = c;
            }
            Steps();
            int player = Player(), cannibal = Cannibals();
            AssetDatabase.SaveAssets();
            return $"AnimationSetup: player {player} clips, cannibals {cannibal} clips";
        }

        // ------------------------------------------------------------------ clips
        static void Settings(string name, Action<AnimationClipSettings> change)
        {
            var c = C(name); var s = AnimationUtility.GetAnimationClipSettings(c);
            change(s); AnimationUtility.SetAnimationClipSettings(c, s); EditorUtility.SetDirty(c);
        }

        static void Steps()
        {
            // where in each clip the left foot is farthest ahead (measured on Ch42)
            foreach (var (name, phase) in new[] { ("Walking", 0.275f), ("Standard_Run", 0.225f), ("Running", 0.2f), ("Demo_Run", 0.975f), ("Sprint_Loop", 0.85f) })
                Settings(name, s => s.cycleOffset = phase);
            // kneeling down and standing up are the blends; only the work itself repeats
            Part("Fixing_Kneeling", "Work_Kneeling", 0.9f, 3.6f);
            // the end of the walk, standing with the hands still up: how one waits with a log on the shoulder
            Part("Walk_To_Stop", "Stand_Loaded", 3.4f, 4.85f);
        }

        /// <summary>A loop out of a stretch of another clip.</summary>
        static void Part(string from, string name, float start, float stop)
        {
            string path = Extra + name + ".anim";
            var c = UnityEngine.Object.Instantiate(C(from)); c.name = name;
            var s = AnimationUtility.GetAnimationClipSettings(c);
            s.startTime = start; s.stopTime = stop; s.loopTime = true; s.loopBlend = true; s.cycleOffset = 0f;
            AnimationUtility.SetAnimationClipSettings(c, s);
            var old = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (old != null) { EditorUtility.CopySerialized(c, old); old.name = name; UnityEngine.Object.DestroyImmediate(c); c = old; }
            else AssetDatabase.CreateAsset(c, path);
            clips[name] = c;
        }

        // ------------------------------------------------------------------ building blocks
        /// <summary>Takes out every state and transition except the "Clip_" ones (the movement test scene plays those by name).</summary>
        static AnimatorStateMachine Clean(AnimatorController c)
        {
            while (c.layers.Length > 1 && c.layers[c.layers.Length - 1].name == "Upper") c.RemoveLayer(c.layers.Length - 1);
            var sm = c.layers[0].stateMachine;
            foreach (var t in sm.anyStateTransitions) sm.RemoveAnyStateTransition(t);
            foreach (var child in sm.states)
            {
                if (child.state.name.StartsWith("Clip_")) { foreach (var t in child.state.transitions) child.state.RemoveTransition(t); continue; }
                if (child.state.motion is BlendTree tree && AssetDatabase.GetAssetPath(tree) == AssetDatabase.GetAssetPath(c)) UnityEngine.Object.DestroyImmediate(tree, true);
                sm.RemoveState(child.state);
            }
            return sm;
        }

        static void Parameters(AnimatorController c, AnimatorControllerParameterType type, params string[] names)
        {
            foreach (var n in names) if (!c.parameters.Any(p => p.name == n)) c.AddParameter(n, type);
        }

        static AnimatorState Tree(AnimatorController c, string name, params (string clip, float at, float speed)[] steps)
        {
            var state = c.CreateBlendTreeInController(name, out var tree);
            tree.blendType = BlendTreeType.Simple1D; tree.blendParameter = "Speed"; tree.useAutomaticThresholds = false;
            foreach (var (clip, at, _) in steps) tree.AddChild(C(clip), at);
            var children = tree.children;
            for (int i = 0; i < children.Length; i++) children[i].timeScale = steps[i].speed;
            tree.children = children;
            return state;
        }

        static AnimatorState State(AnimatorStateMachine sm, string name, string clip, float speed = 1f)
        {
            var s = sm.AddState(name); s.motion = C(clip); s.speed = speed;
            return s;
        }

        static AnimatorStateTransition Setup(AnimatorStateTransition t, float blend, float offset, (string name, If mode, float value)[] when)
        {
            t.hasExitTime = false; t.hasFixedDuration = true; t.duration = blend; t.offset = offset; t.canTransitionToSelf = false;
            foreach (var (name, mode, value) in when) t.AddCondition(mode, value, name);
            return t;
        }

        static AnimatorStateTransition Go(AnimatorState a, AnimatorState b, float blend, float offset, params (string, If, float)[] when) => Setup(a.AddTransition(b), blend, offset, when);
        static AnimatorStateTransition Any(AnimatorStateMachine sm, AnimatorState b, float blend, float offset, params (string, If, float)[] when) => Setup(sm.AddAnyStateTransition(b), blend, offset, when);

        static void End(AnimatorState a, AnimatorState b, float at, float blend = 0.2f)
        {
            var t = a.AddTransition(b); t.hasExitTime = true; t.exitTime = at; t.hasFixedDuration = true; t.duration = blend;
        }

        static (string, If, float) On(string p) => (p, If.If, 0f);
        static (string, If, float) Off(string p) => (p, If.IfNot, 0f);
        static (string, If, float) Faster(float v) => ("Speed", If.Greater, v);
        static (string, If, float) Slower(float v) => ("Speed", If.Less, v);

        /// <summary>A second layer for the torso, head and arms: what the hands do while the legs keep walking.</summary>
        static AnimatorStateMachine Upper(AnimatorController c)
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(UpperMask);
            if (mask == null) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask, UpperMask); }
            for (var p = AvatarMaskBodyPart.Root; p < AvatarMaskBodyPart.LastBodyPart; p++)
                mask.SetHumanoidBodyPartActive(p, p == AvatarMaskBodyPart.Body || p == AvatarMaskBodyPart.Head || p == AvatarMaskBodyPart.LeftArm || p == AvatarMaskBodyPart.RightArm
                    || p == AvatarMaskBodyPart.LeftFingers || p == AvatarMaskBodyPart.RightFingers);
            EditorUtility.SetDirty(mask);
            var sm = new AnimatorStateMachine { name = "Upper", hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(sm, c);
            sm.defaultState = sm.AddState("None");                       // no motion: the layer below shows through
            c.AddLayer(new AnimatorControllerLayer { name = "Upper", stateMachine = sm, avatarMask = mask, defaultWeight = 1f, blendingMode = AnimatorLayerBlendingMode.Override });
            return sm;
        }

        static int Count(AnimatorController c)
        {
            var used = new HashSet<Motion>();
            void Add(Motion m) { if (m is BlendTree t) foreach (var k in t.children) Add(k.motion); else if (m != null) used.Add(m); }
            foreach (var l in c.layers) foreach (var s in l.stateMachine.states) if (!s.state.name.StartsWith("Clip_")) Add(s.state.motion);
            return used.Count;
        }

        // ------------------------------------------------------------------ the survivor
        static int Player()
        {
            var c = AssetDatabase.LoadAssetAtPath<AnimatorController>(CharacterMovementTestSetup.PlayerControllerPath);
            var sm = Clean(c);
            Parameters(c, AnimatorControllerParameterType.Bool, "Work", "Talk", "Carried");
            Parameters(c, AnimatorControllerParameterType.Trigger, "Attack2", "Drink", "DieFast");

            // gaits at the speed of their own feet, or as near as it still looks natural
            var loco = Tree(c, "Locomotion", ("Demo_Idle", 0f, 1f), ("Walking", 1.5f, 1f), ("Demo_Walk", 2.6f, 1.55f), ("Demo_Run", 3.6f, 1.1f), ("Standard_Run", 4.4f, 1.05f), ("Running", 5.6f, 1.05f));
            sm.defaultState = loco;
            var low = Tree(c, "CrouchLocomotion", ("Male_Crouch_Pose", 0f, 1f), ("Demo_Crouch_Walk", 1.3f, 1f));
            var loaded = Tree(c, "Loaded", ("Stand_Loaded", 0f, 1f), ("Walk_With_Briefcase", 1.5f, 1f), ("Walk_With_Briefcase", 2.6f, 1.55f));
            Go(loco, low, 0.2f, 0f, On("Crouch")); Go(low, loco, 0.2f, 0f, Off("Crouch"));
            Go(loco, loaded, 0.25f, 0f, On("Carry")); Go(loaded, loco, 0.25f, 0f, Off("Carry"));

            // in the air: a leap when running, a hop on the spot, and waving arms when the fall gets long
            var leap = State(sm, "Leap", "Demo_Jump", 0.7f); var hop = State(sm, "Hop", "Jump", 1f); var fall = State(sm, "Fall", "Floating", 1.3f);
            foreach (var from in new[] { loco, low, loaded })
            {
                Go(from, leap, 0.1f, 0.22f, On("Airborne"), Faster(1.2f)); Go(from, hop, 0.1f, 0.34f, On("Airborne"), Slower(1.2f));
            }
            Go(leap, loco, 0.15f, 0f, Off("Airborne"));
            Go(hop, loco, 0.15f, 0f, Off("Airborne"), Faster(0.5f));
            foreach (var (air, at) in new[] { (leap, 0.60f), (hop, 0.62f) })
            {
                var t = Go(air, fall, 0.25f, 0f, On("Airborne")); t.hasExitTime = true; t.exitTime = at;
            }
            End(hop, loco, 0.82f);
            Go(fall, loco, 0.15f, 0f, Off("Airborne"));

            // water
            var swim = Tree(c, "Swim", ("Floating", 0f, 1f), ("Swimming", 1.5f, 1.3f), ("Swimming", 5.6f, 1.9f));
            var ashore = State(sm, "Ashore", "Swimming_To_Edge", 1.8f);
            Any(sm, swim, 0.35f, 0f, On("Swim"), Off("Carried"));
            Go(swim, loco, 0.25f, 0f, Off("Swim"), Slower(0.3f)); Go(swim, ashore, 0.25f, 0.34f, Off("Swim"));
            End(ashore, loco, 0.56f, 0.3f);

            // hands. Standing, the whole body does it; on the move only the torso, over the legs that keep walking
            var upper = Upper(c); var none = upper.defaultState;
            void Action(string name, string trigger, string clip, float speed, float from, float to, string movingClip = null, float movingFrom = -1f, bool standing = true)
            {
                if (standing)
                {
                    var s = State(sm, name, clip, speed);
                    Any(sm, s, 0.08f, from, On(trigger), Slower(0.6f), Off("Swim"));
                    Go(s, loco, 0.15f, 0f, Faster(0.6f)); End(s, loco, to);
                }
                var u = State(upper, name, movingClip ?? clip, speed);
                if (standing) Any(upper, u, 0.08f, movingFrom < 0f ? from : movingFrom, On(trigger), Faster(0.6f)); else Any(upper, u, 0.08f, from, On(trigger));
                End(u, none, movingClip != null ? 0.9f : to);
            }
            Action("Chop", "Chop", "TreeChopping_Loop", 1.1f, 0.02f, 0.85f);
            Action("Swing", "Attack", "Great_Sword_Slash", 1.25f, 0.30f, 0.92f);
            Action("SwingBack", "Attack2", "Stable_Sword_Outward_Slash", 1.4f, 0.27f, 0.80f);
            Action("Punch", "Punch", "Punch_Cross", 1.2f, 0.12f, 0.90f);
            Action("Pickup", "Pickup", "Farm_Harvest", 1.9f, 0.10f, 0.72f, "PickUp_Table", 0.1f);
            Action("Hit", "Hit", "Hit_Chest", 0.8f, 0f, 0.92f, null, -1f, false);

            // drinking: on the knees, the mouth to the water
            var drink = State(sm, "Drink", "Administering_Cpr", 1.05f);
            Any(sm, drink, 0.45f, 0.30f, On("Drink"), Off("Swim")); Go(drink, loco, 0.3f, 0f, Faster(0.4f)); End(drink, loco, 0.94f, 0.45f);
            // on the crafting mat, and two survivors who stand together
            var work = State(sm, "Work", "Work_Kneeling", 1f); var talk = State(sm, "Talk", "Demo_Talk", 1f);
            Go(loco, work, 0.4f, 0f, On("Work")); Go(work, loco, 0.35f, 0f, Off("Work"));
            Go(loco, talk, 0.35f, 0f, On("Talk"), Slower(0.2f)); Go(talk, loco, 0.3f, 0f, Off("Talk")); Go(talk, loco, 0.2f, 0f, Faster(0.2f));

            // blows and death
            var shove = State(sm, "Shoved", "Shove_Reaction", 1.5f);
            Any(sm, shove, 0.08f, 0.02f, On("HitHead"), Off("Swim")); End(shove, loco, 0.45f);
            Death(sm, "Die", "DieFast", loco);

            // in somebody's arms: nobody sets it yet
            var carried = State(sm, "Carried", "Being_Carried", 1f);
            Any(sm, carried, 0.3f, 0f, On("Carried")); Go(carried, loco, 0.3f, 0f, Off("Carried"));

            EditorUtility.SetDirty(c);
            return Count(c);
        }

        /// <summary>Two ways of falling; after the slow one the body still shakes for a moment. Both lie still until Revive.</summary>
        static void Death(AnimatorStateMachine sm, string slow, string quick, AnimatorState back)
        {
            var fall = State(sm, "Dying", "Falling_Back_Death", 1.3f); var shake = State(sm, "Agony", "Convulsing", 1f);
            var lie = State(sm, "Dead", "Falling_Back_Death", 0f); var drop = State(sm, "DyingFast", "Demo_Death", 1.1f);
            Any(sm, fall, 0.12f, 0f, On(slow)); Any(sm, drop, 0.12f, 0f, On(quick));
            End(fall, shake, 0.80f, 0.35f);
            var t = shake.AddTransition(lie); t.hasExitTime = true; t.exitTime = 1.9f; t.hasFixedDuration = true; t.duration = 0.6f; t.offset = 0.98f;
            if (back == null) return;
            foreach (var s in new[] { fall, shake, lie, drop }) Go(s, back, 0.15f, 0f, On("Revive"));
        }

        // ------------------------------------------------------------------ the cannibals
        static int Cannibals()
        {
            var c = AssetDatabase.LoadAssetAtPath<AnimatorController>(CannibalSetup.ControllerPath);
            var sm = Clean(c);
            Parameters(c, AnimatorControllerParameterType.Bool, "Stalk", "Airborne", "Swim", "Feed", "Drag");
            Parameters(c, AnimatorControllerParameterType.Trigger, "Attack", "Heavy", "Punch", "Shout", "Hit", "Stagger", "Die", "DieBack", "DieSlow");

            var loco = Tree(c, "Locomotion", ("Zombie_Idle", 0f, 1f), ("Zombie_Walk_Fwd_Loop", 0.95f, 1f), ("Standard_Run", 3.95f, 1f), ("Running", 5.35f, 1f), ("Sprint_Loop", 7.07f, 1f));
            sm.defaultState = loco;
            var stalk = Tree(c, "Stalk", ("Crouch_Idle_Loop", 0f, 1f), ("Crouch_Fwd_Loop", 0.57f, 1f), ("Crouch_Fwd_Loop", 1.2f, 2f));
            Go(loco, stalk, 0.25f, 0f, On("Stalk")); Go(stalk, loco, 0.25f, 0f, Off("Stalk"));
            var feed = State(sm, "Feed", "Administering_Cpr", 0.8f);      // bent over what it eats
            Go(loco, feed, 0.5f, 0.05f, On("Feed")); End(feed, feed, 0.97f, 0.4f); Go(feed, loco, 0.35f, 0f, Off("Feed"));
            var drag = Tree(c, "Drag", ("Zombie_Idle", 0f, 1f), ("Walk_With_Briefcase", 1.5f, 1f));
            Go(loco, drag, 0.3f, 0f, On("Drag")); Go(drag, loco, 0.3f, 0f, Off("Drag"));
            var leap = State(sm, "Leap", "Demo_Jump", 0.7f);
            Go(loco, leap, 0.1f, 0.22f, On("Airborne")); Go(leap, loco, 0.15f, 0f, Off("Airborne"));
            var swim = Tree(c, "Swim", ("Floating", 0f, 1f), ("Swimming", 1.5f, 1.3f));
            Any(sm, swim, 0.35f, 0f, On("Swim")); Go(swim, loco, 0.3f, 0f, Off("Swim"));

            foreach (var (trigger, clip, speed, from, to) in new[]
            {
                ("Attack", "Zombie_Scratch", 1f, 0f, 0.95f), ("Punch", "Punch_Cross", 1f, 0f, 0.95f), ("Heavy", "Great_Sword_Slash", 1f, 0f, 0.95f),
                ("Shout", "Zombie_Scream", 1f, 0f, 0.95f), ("Hit", "Hit_Chest", 1f, 0f, 0.95f), ("Stagger", "Shove_Reaction", 1.3f, 0.02f, 0.5f),
                ("Die", "Death01", 1f, 0f, -1f), ("DieBack", "Hit_Knockback", 1f, 0f, -1f),
            })
            {
                var s = State(sm, trigger, clip, speed);
                Any(sm, s, 0.12f, from, On(trigger));
                if (to > 0f) End(s, loco, to, 0.15f);
            }
            var slow = State(sm, "Dying", "Falling_Back_Death", 1.2f); var shake = State(sm, "Agony", "Convulsing", 1f); var lie = State(sm, "Dead", "Falling_Back_Death", 0f);
            Any(sm, slow, 0.12f, 0f, On("DieSlow")); End(slow, shake, 0.80f, 0.35f);
            var t = shake.AddTransition(lie); t.hasExitTime = true; t.exitTime = 2.9f; t.hasFixedDuration = true; t.duration = 0.6f; t.offset = 0.98f;

            // the woman stalks lower, on one knee when she stops
            var female = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(FemalePath);
            if (female == null) { female = new AnimatorOverrideController(c); AssetDatabase.CreateAsset(female, FemalePath); }
            female.runtimeAnimatorController = c;
            female[C("Crouch_Idle_Loop")] = C("Male_Crouch_Pose"); female[C("Crouch_Fwd_Loop")] = C("Demo_Crouch_Walk"); female[C("Death01")] = C("Demo_Death");
            EditorUtility.SetDirty(female);
            var male = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(CannibalSetup.MalePath);
            male.runtimeAnimatorController = c;
            male[C("Zombie_Idle")] = C("Mutant_Breathing_Idle"); male[C("Zombie_Scream")] = C("Mutant_Roaring");
            EditorUtility.SetDirty(male); EditorUtility.SetDirty(c);
            const string woman = "Assets/Prefabs/Cannibals/Cannibal_ZombieGirl.prefab";
            var prefab = PrefabUtility.LoadPrefabContents(woman);
            try { prefab.GetComponentInChildren<Animator>(true).runtimeAnimatorController = female; PrefabUtility.SaveAsPrefabAsset(prefab, woman); }
            finally { PrefabUtility.UnloadPrefabContents(prefab); }
            return Count(c) + 5;                                         // and the ones of the two overrides
        }

        /// <summary>NetworkAnimator keeps its own tables of the controller in the prefab: written again after every change.</summary>
        internal static void Refresh(Unity.Netcode.Components.NetworkAnimator network)
        {
            typeof(Unity.Netcode.Components.NetworkAnimator).GetMethod("OnValidate", BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(network, null);
            EditorUtility.SetDirty(network);
        }
    }
}
