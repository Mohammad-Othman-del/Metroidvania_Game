using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Tools > Cargo Claw. Builds the Animator controller from the clips in the Cargo Claw's FBX, and a small scene to try them in.</summary>
public static class CargoClawClipSetup
{
    const string ControllerName = "CargoClaw_Clips.controller";

    [MenuItem("Tools/Cargo Claw/1. Build clip controller")]
    public static void BuildMenu() { AnimatorController c = Build(); if (c != null) { Selection.activeObject = c; EditorGUIUtility.PingObject(c); } }

    /// <summary>One state per clip, named like the clip, no transitions: the script does the blending. Run it again after new clips arrive.</summary>
    static AnimatorController Build()
    {
        string fbx = FindModel();
        if (fbx == null) { EditorUtility.DisplayDialog("Cargo Claw", "I could not find the Cargo Claw's FBX: a model with a clip called Grab_Windup.", "OK"); return null; }
        SetLoops(fbx);
        List<AnimationClip> clips = Clips(fbx);
        string path = Path.GetDirectoryName(fbx).Replace('\\', '/') + "/" + ControllerName;
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        foreach (ChildAnimatorState s in machine.states) if (!clips.Any(c => c.name == s.state.name)) machine.RemoveState(s.state);
        int i = 0;
        foreach (AnimationClip clip in clips)
        {
            AnimatorState state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == clip.name);
            if (state == null) state = machine.AddState(clip.name, new Vector3(260 + 240 * (i / 14), 50 * (i % 14), 0));
            state.motion = clip; state.writeDefaultValues = true; i++;
            if (clip.name == "Idle") machine.defaultState = state;
        }
        EditorUtility.SetDirty(controller); AssetDatabase.SaveAssets();
        Debug.Log("Cargo Claw: " + clips.Count + " clips in " + path + ": " + string.Join(", ", clips.Select(c => c.name).ToArray()));
        return controller;
    }

    [MenuItem("Tools/Cargo Claw/2. Open a test scene")]
    public static void TestScene()
    {
        AnimatorController controller = Build();
        if (controller == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        GameObject root = new GameObject("Cargo Claw (test)"); root.transform.position = new Vector3(0f, 5f, 0f);
        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(FindModel()));
        model.name = "Model"; model.transform.SetParent(root.transform, false);
        Animator animator = model.GetComponent<Animator>(); if (animator == null) animator = model.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        CargoClawClipTester test = root.AddComponent<CargoClawClipTester>(); test.claw = model.AddComponent<CargoClawAnimator>();
        test.rail = new GameObject("Rail").transform; test.rail.position = root.transform.position;
        GameObject section = AssetDatabase.LoadAssetAtPath<GameObject>(Path.GetDirectoryName(FindModel()).Replace('\\', '/') + "/CargoClaw_Rail.fbx");
        if (section != null) for (int i = -5; i <= 5; i++) { GameObject r = (GameObject)PrefabUtility.InstantiatePrefab(section); r.transform.SetParent(test.rail, false); r.transform.localPosition = new Vector3(2f * i, 0f, 0f); }
        Block("Floor", null, new Vector3(0f, -1f, 0f), new Vector3(24f, 2f, 3f), true);
        test.crate = Block("Crate", null, new Vector3(0f, 0.5f, 0.06f), Vector3.one, false);
        // stand-ins: only the size and the place of the two players, with the pivot between the feet
        test.spark = new GameObject("Spark (stand-in)").transform; test.spark.position = new Vector3(-3f, 0f, 0f);
        Block("Legs", test.spark, new Vector3(0f, 0.42f, 0f), new Vector3(0.26f, 0.84f, 0.42f), false); Block("Chest", test.spark, new Vector3(0f, 1.15f, 0f), new Vector3(0.32f, 0.62f, 0.46f), false); Block("Head", test.spark, new Vector3(0.03f, 1.64f, 0f), new Vector3(0.28f, 0.32f, 0.26f), false);
        test.forge = new GameObject("Forge (stand-in)").transform; test.forge.position = new Vector3(3f, 0f, 0f);
        Block("Legs", test.forge, new Vector3(0f, 0.42f, 0f), new Vector3(0.46f, 0.84f, 0.80f), false); Block("Chest", test.forge, new Vector3(0f, 1.22f, 0f), new Vector3(0.62f, 0.76f, 0.95f), false); Block("Head", test.forge, new Vector3(0.10f, 1.78f, 0f), new Vector3(0.32f, 0.34f, 0.32f), false);
        SerializedObject fields = new SerializedObject(test.claw); fields.FindProperty("crate").objectReferenceValue = test.crate; fields.ApplyModifiedPropertiesWithoutUndo();
        Camera cam = Camera.main;
        if (cam != null) { cam.transform.position = new Vector3(0f, 2.5f, -12.2f); cam.transform.rotation = Quaternion.identity; cam.fieldOfView = 30f; test.followCamera = cam.transform; }
        Selection.activeGameObject = root;
    }

    /// <summary>Only the floor keeps its collider: the claw looks for the floor with a ray.</summary>
    static Transform Block(string name, Transform parent, Vector3 at, Vector3 size, bool solid)
    {
        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube); b.name = name; if (!solid) Object.DestroyImmediate(b.GetComponent<Collider>());
        b.transform.SetParent(parent, false); b.transform.localPosition = at; b.transform.localScale = size; return b.transform;
    }

    static readonly string[] Loops = { "Idle", "Move", "Move_Fast", "Drop", "Grab_Hold_Spark", "Grab_Hold_Forge", "Miss_Stuck", "Stun_Loop", "Death_CutCables_Fall" };

    /// <summary>Makes sure every clip in the FBX is imported and the looping ones loop. Reimports only if something was missing.</summary>
    static void SetLoops(string fbx)
    {
        ModelImporter importer = (ModelImporter)AssetImporter.GetAtPath(fbx);
        List<ModelImporterClipAnimation> list = importer.clipAnimations.ToList(); bool changed = false;
        foreach (ModelImporterClipAnimation d in importer.defaultClipAnimations) if (!list.Any(c => c.takeName == d.takeName)) { list.Add(d); changed = true; }
        foreach (ModelImporterClipAnimation c in list) if (Loops.Contains(c.name) && !c.loopTime) { c.loopTime = true; changed = true; }
        if (!changed) return;
        importer.clipAnimations = list.ToArray(); importer.SaveAndReimport();
    }

    static string FindModel()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Model CargoClaw"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Clips(path).Any(c => c.name == "Grab_Windup")) return path;
        }
        return null;
    }

    static List<AnimationClip> Clips(string path)
    {
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).OrderBy(c => c.name).ToList();
    }
}
