using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Wilds.Gameplay;
using Object = UnityEngine.Object;

namespace Wilds.EditorTools
{
    public static class CharacterMovementTestSetup
    {
        public const string ScenePath = "Assets/Scenes/CharacterMovementTest.unity";
        public const string PlayerControllerPath = "Assets/Animations/Controllers/PlayerHumanoid.controller";
        public const string EnemyControllerPath = "Assets/Animations/Controllers/CannibalHumanoid.controller";
        public const string VisualPrefab = "Assets/Prefabs/Characters/Ch42.prefab";
        static readonly string[] ModelPaths = {
            "Assets/Characters/Player/Ch42/Ch42_nonPBR.fbx",
            "Assets/Characters/Humans/Ch02/Ch02_nonPBR.fbx", "Assets/Characters/Humans/Ch10/Ch10_nonPBR.fbx",
            "Assets/Characters/Cannibals/Parasite/Parasite L Starkie.fbx",
            "Assets/Characters/Cannibals/ZombieGirl/Zombiegirl W Kurniawan.fbx" };
        static readonly string[] Names = { "Ch42", "Ch02", "Ch10", "Parasite", "ZombieGirl" };
        static AnimationClip[] Clips() => AssetDatabase.FindAssets("t:AnimationClip", new[] { "Assets/Animations" })
            .Select(g => AssetDatabase.LoadAssetAtPath<AnimationClip>(AssetDatabase.GUIDToAssetPath(g)))
            .OrderBy(c => c.name, StringComparer.Ordinal).ToArray();
        static void Folder(string p) { if (!Directory.Exists(p)) { Directory.CreateDirectory(p); AssetDatabase.Refresh(); } }
        static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }

        [MenuItem("Wilds/Personajes/Preparar prueba de movimiento")]
        public static void Build()
        {
            // Additive creation keeps the currently open scene and its unsaved changes intact.
            BuildAssets();
            Folder("Assets/Scenes");
            var previous = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
            try
            {
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = "TestFloor"; floor.transform.position = new Vector3(0, -.25f, 0);
                floor.transform.localScale = new Vector3(50, .5f, 50);
                string materialPath = "Assets/Prefabs/Characters/TestFloor.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, materialPath); }
                mat.SetColor("_BaseColor", new Color(.18f,.23f,.20f));
                floor.GetComponent<Renderer>().sharedMaterial = mat;
                var light = new GameObject("Sun").AddComponent<Light>();
                light.type = LightType.Directional; light.intensity = 1.4f;
                light.transform.rotation = Quaternion.Euler(45,-30,0);
                var camera = new GameObject("TestCamera").AddComponent<Camera>();
                camera.tag = "MainCamera"; camera.nearClipPlane = .1f; camera.farClipPlane = 80;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.13f,.18f,.22f);
                camera.gameObject.AddComponent<AudioListener>();
                var actor = new GameObject("TestActor"); actor.transform.position = Vector3.up * .1f;
                var cc = actor.AddComponent<CharacterController>();
                cc.height = 1.8f; cc.radius = .3f; cc.center = Vector3.up * .9f;
                var test = actor.AddComponent<HumanoidMovementTest>();
                test.models = new GameObject[5]; test.clips = Clips(); test.view = camera;
                for (int i=0;i<5;i++)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Characters/" + Names[i] + ".prefab");
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, actor.transform);
                    test.models[i] = instance; instance.SetActive(i==0);
                }
                camera.transform.position = actor.transform.position + new Vector3(0,2.7f,-5.2f);
                camera.transform.LookAt(actor.transform.position + Vector3.up);
                UI(test);
                EditorSceneManager.SaveScene(scene, ScenePath);
                AssetDatabase.SaveAssets();
                Debug.Log("CHARACTER TEST BUILT " + ScenePath + " with 5 characters / 28 clips");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded) UnityEngine.SceneManagement.SceneManager.SetActiveScene(previous);
            }
        }
        public static void OpenForReview()
        {
            Build();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            SceneView.lastActiveSceneView?.Frame(new Bounds(Vector3.up, new Vector3(5,5,5)), false);
        }
        public static void BuildAssets()
        {
            var clips = Clips(); Require(clips.Length==28 && clips.All(c=>c.humanMotion), "Expected 28 Humanoid clips");
            Folder("Assets/Animations/Controllers"); Folder("Assets/Prefabs/Characters");
            var player = Controller(PlayerControllerPath, false, clips);
            var enemy = Controller(EnemyControllerPath, true, clips);
            for (int i=0;i<ModelPaths.Length;i++)
                if (i==0 || !File.Exists("Assets/Prefabs/Characters/"+Names[i]+".prefab")) Visual(i, i<3?player:enemy);
            AssetDatabase.SaveAssets();
        }
        public static GameObject BuildPlayerVisual()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VisualPrefab);
            if (prefab == null) { Visual(0, AssetDatabase.LoadAssetAtPath<AnimatorController>(PlayerControllerPath)); AssetDatabase.SaveAssets(); prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VisualPrefab); }
            return prefab;
        }
        static AnimatorController Controller(string path, bool enemy, AnimationClip[] clips)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null) return existing;
            var c = AnimatorController.CreateAnimatorControllerAtPath(path);
            foreach (var n in new[] {"Speed","AimPitch"}) c.AddParameter(n, AnimatorControllerParameterType.Float);
            foreach (var n in new[] {"Airborne","Crouch","Aim","Carry","Swim"}) c.AddParameter(n, AnimatorControllerParameterType.Bool);
            foreach (var n in new[] {"Jump","Attack","Roar","Hit","HitHead","Die","Revive","Chop","Punch","Pickup","Shoot","Reload"})
                c.AddParameter(n, AnimatorControllerParameterType.Trigger);
            var sm=c.layers[0].stateMachine;
            AnimationClip Get(string n) => clips.Single(x=>x.name==n);
            var loco=c.CreateBlendTreeInController("Locomotion",out var tree);
            tree.blendType=BlendTreeType.Simple1D; tree.blendParameter="Speed"; tree.useAutomaticThresholds=false;
            tree.AddChild(Get(enemy?"Zombie_Idle":"Demo_Idle"),0);
            tree.AddChild(Get(enemy?"Walking":"Demo_Walk"),2.6f);
            tree.AddChild(Get(enemy?"Running":"Demo_Run"),5.6f);
            sm.defaultState=loco;
            var low=c.CreateBlendTreeInController("CrouchLocomotion",out var crouch);
            crouch.blendType=BlendTreeType.Simple1D; crouch.blendParameter="Speed"; crouch.useAutomaticThresholds=false;
            crouch.AddChild(Get("Male_Crouch_Pose"),0); crouch.AddChild(Get("Demo_Crouch_Walk"),1.3f);
            Transition(loco,low,"Crouch",AnimatorConditionMode.If);
            Transition(low,loco,"Crouch",AnimatorConditionMode.IfNot);
            var states=clips.ToDictionary(x=>x.name,x=> { var s=sm.AddState("Clip_"+x.name);s.motion=x;return s; });
            var jump=states["Demo_Jump"];
            Transition(loco,jump,"Airborne",AnimatorConditionMode.If);
            Transition(low,jump,"Airborne",AnimatorConditionMode.If);
            foreach (var pair in new[] {("Jump","Demo_Jump"),("Attack","Great_Sword_Slash"),("Chop","Stable_Sword_Outward_Slash"),
                ("Roar","Mutant_Roaring"),("Hit","Shove_Reaction"),("HitHead","Shove_Reaction"),("Die","Falling_Back_Death")})
            {
                var t=sm.AddAnyStateTransition(states[pair.Item2]);
                t.hasExitTime=false;t.duration=.12f;t.hasFixedDuration=true;t.canTransitionToSelf=false;
                t.AddCondition(AnimatorConditionMode.If,0,pair.Item1);
            }
            foreach (var name in new[] {"Demo_Jump","Great_Sword_Slash","Stable_Sword_Outward_Slash","Mutant_Roaring","Shove_Reaction"})
            {
                var t=states[name].AddTransition(loco);t.hasExitTime=true;t.exitTime=.98f;t.duration=.12f;t.hasFixedDuration=true;
            }
            Transition(states["Falling_Back_Death"],loco,"Revive",AnimatorConditionMode.If);
            return c;
        }
        static void Transition(AnimatorState a,AnimatorState b,string parameter,AnimatorConditionMode mode)
        { var t=a.AddTransition(b);t.hasExitTime=false;t.duration=.12f;t.hasFixedDuration=true;t.AddCondition(mode,0,parameter); }
        static void Visual(int index, RuntimeAnimatorController controller)
        {
            var root=new GameObject(Names[index]);
            try
            {
                var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPaths[index]),root.transform);
                foreach(var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    renderer.quality=SkinQuality.Bone2;renderer.updateWhenOffscreen=false;renderer.skinnedMotionVectors=false;
                }
                var bounds=new Bounds(); bool any=false;
                foreach(var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                    if(!any) { bounds=renderer.bounds;any=true; } else bounds.Encapsulate(renderer.bounds);
                Require(any && bounds.size.y>.1f,"Missing body bounds "+Names[index]);
                // the soles from the mesh itself: the renderer's bounds are padded and left the models 15 cm in the air
                float sole=float.PositiveInfinity;
                foreach(var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var baked=new Mesh(); renderer.BakeMesh(baked,true);
                    foreach(var v in baked.vertices) sole=Mathf.Min(sole,renderer.transform.localToWorldMatrix.MultiplyPoint3x4(v).y);
                    Object.DestroyImmediate(baked);
                }
                float scale=1.75f/bounds.size.y;
                model.transform.localScale*=scale;
                model.transform.localPosition-=Vector3.up*sole*scale;
                var animator=model.GetComponent<Animator>();
                Require(animator!=null && animator.avatar!=null && animator.avatar.isValid && animator.avatar.isHuman,"Invalid avatar "+Names[index]);
                animator.runtimeAnimatorController=controller;animator.applyRootMotion=false;
                animator.cullingMode=AnimatorCullingMode.CullUpdateTransforms;
                PrefabUtility.SaveAsPrefabAsset(root,"Assets/Prefabs/Characters/"+Names[index]+".prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }
        static RectTransform Rect(Transform parent,string name,Vector2 anchor,Vector2 pos,Vector2 size)
        {
            var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();rect.SetParent(parent,false);
            rect.anchorMin=rect.anchorMax=anchor;rect.anchoredPosition=pos;rect.sizeDelta=size;return rect;
        }
        static void UI(HumanoidMovementTest test)
        {
            var font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var canvas=new GameObject("TestControls",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster)).GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,720);
            var events=new GameObject("EventSystem",typeof(EventSystem)).AddComponent<InputSystemUIInputModule>();events.AssignDefaultActions();
            Text Label(Transform parent,string text) { var go=new GameObject("Label",typeof(RectTransform),typeof(Text));go.transform.SetParent(parent,false);
                var r=(RectTransform)go.transform;r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=Vector2.zero;r.offsetMax=Vector2.zero;
                var t=go.GetComponent<Text>();t.text=text;t.font=font;t.fontSize=20;t.alignment=TextAnchor.MiddleCenter;t.color=Color.white;t.raycastTarget=false;return t; }
            Button Button(string text,Vector2 pos,UnityAction action)
            {
                var r=Rect(canvas.transform,text,new Vector2(0,0),pos,new Vector2(160,54));r.gameObject.AddComponent<Image>().color=new Color(.05f,.08f,.09f,.9f);
                var b=r.gameObject.AddComponent<Button>();Label(r,text);if(action!=null)UnityEventTools.AddPersistentListener(b.onClick,action);return b;
            }
            Dropdown Menu(string name,Vector2 position,string[] options,UnityAction<int> callback)
            {
                var go=DefaultControls.CreateDropdown(new DefaultControls.Resources());go.name=name;go.transform.SetParent(canvas.transform,false);
                var r=(RectTransform)go.transform;r.anchorMin=r.anchorMax=new Vector2(0,1);r.anchoredPosition=position;r.sizeDelta=new Vector2(380,50);
                foreach(var t in go.GetComponentsInChildren<Text>(true)) {t.font=font;t.fontSize=19;}
                var menu=go.GetComponent<Dropdown>();menu.ClearOptions();menu.AddOptions(options.ToList());
                UnityEventTools.AddPersistentListener(menu.onValueChanged,callback);return menu;
            }
            test.characterMenu=Menu("Character",new Vector2(210,-40),Names,test.SelectCharacter);
            test.clipMenu=Menu("Clip",new Vector2(210,-102),new[]{"Movimiento"}.Concat(test.clips.Select(c=>c.name)).ToArray(),test.SelectClip);
            var label=Rect(canvas.transform,"Status",new Vector2(.5f,1),new Vector2(150,-45),new Vector2(520,58));
            test.status=Label(label,"WASD · Shift correr · Ctrl agacharse · Espacio saltar\nTab personaje · Esc movimiento");
            foreach(var item in new[]{("↑",new Vector2(190,170),Vector2.up),("↓",new Vector2(190,50),Vector2.down),
                ("←",new Vector2(85,110),Vector2.left),("→",new Vector2(295,110),Vector2.right)})
            {
                var b=Button(item.Item1,item.Item2,null);b.GetComponent<RectTransform>().sizeDelta=new Vector2(90,54);
                var hold=b.gameObject.AddComponent<TestMovementButton>();hold.target=test;hold.direction=item.Item3;
            }
            Button("Correr",new Vector2(485,50),test.ToggleRun);Button("Agacharse",new Vector2(665,50),test.ToggleCrouch);
            Button("Saltar",new Vector2(845,50),test.Jump);Button("Movimiento",new Vector2(1025,50),test.ReturnToMovement);
            Button("Volver al inicio",new Vector2(1025,115),test.ResetPosition);
        }
    }
}
