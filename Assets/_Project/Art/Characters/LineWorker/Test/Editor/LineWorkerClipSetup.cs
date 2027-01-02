using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Tools > Line Worker. Builds the Animator controller from the clips in the Line Worker's FBX, and a small scene to try them in.</summary>
public static class LineWorkerClipSetup
{
    const string ControllerName = "LineWorker_Clips.controller";

    [MenuItem("Tools/Line Worker/1. Build clip controller")]
    public static void BuildMenu() { AnimatorController c = Build(); if (c != null) { Selection.activeObject = c; EditorGUIUtility.PingObject(c); } }

    /// <summary>One state per clip, named like the clip, no transitions: the script does the blending. Run it again after new clips arrive.</summary>
    static AnimatorController Build()
    {
        string fbx = FindModel();
        if (fbx == null) { EditorUtility.DisplayDialog("Line Worker", "I could not find the Line Worker's FBX: a model with a clip called Attack_Windup.", "OK"); return null; }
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
        Debug.Log("Line Worker: " + clips.Count + " clips in " + path + ": " + string.Join(", ", clips.Select(c => c.name).ToArray()));
        return controller;
    }

    [MenuItem("Tools/Line Worker/2. Open a test scene")]
    public static void TestScene()
    {
        AnimatorController controller = Build();
        if (controller == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        GameObject root = new GameObject("Line Worker (test)");
        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(FindModel()));
        model.name = "Model"; model.transform.SetParent(root.transform, false);
        Animator animator = model.GetComponent<Animator>(); if (animator == null) animator = model.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        LineWorkerClipTester test = root.AddComponent<LineWorkerClipTester>(); test.worker = model.AddComponent<LineWorkerAnimator>();
        Material alert = AssetDatabase.FindAssets("M_LineWorker_Wrench_Alert t:Material").Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault();
        SerializedObject fields = new SerializedObject(test.worker); fields.FindProperty("wrenchAlert").objectReferenceValue = alert; fields.ApplyModifiedPropertiesWithoutUndo();
        float up = test.slopeAngle * Mathf.Deg2Rad, high = test.slopeLength * Mathf.Sin(up), far = test.slopeStart + test.slopeLength * Mathf.Cos(up);
        Block("Floor", new Vector3((-8f + test.slopeStart) / 2f, -1f, 0f), new Vector3(8f + test.slopeStart, 2f, 3f), 0f);
        Block("Lower floor", new Vector3(-11f, -2.5f, 0f), new Vector3(6f, 2f, 3f), 0f);
        Block("Slope", new Vector3(test.slopeStart + test.slopeLength * Mathf.Cos(up) / 2f + Mathf.Sin(up), high / 2f - Mathf.Cos(up), 0f), new Vector3(test.slopeLength, 2f, 3f), test.slopeAngle);
        Block("Upper floor", new Vector3(far + 4f, high - 1f, 0f), new Vector3(8f, 2f, 3f), 0f);
        Camera cam = Camera.main;
        if (cam != null) { cam.transform.position = new Vector3(0f, 1.1f, -6.5f); cam.transform.rotation = Quaternion.identity; cam.fieldOfView = 30f; test.followCamera = cam.transform; }
        Selection.activeGameObject = root;
    }

    static void Block(string name, Vector3 at, Vector3 size, float tilt) { GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube); b.name = name; b.transform.position = at; b.transform.localScale = size; b.transform.rotation = Quaternion.Euler(0f, 0f, tilt); }

    static readonly string[] Loops = { "Idle", "Idle_Tighten_Loop", "Walk_Patrol", "Walk_Fast", "Guard_Idle", "Guard_Walk_Forward", "Guard_Walk_Back", "Rush_Run", "Fall", "Jump_Rise", "Jump_Fall", "Stun_Loop", "Air_Held", "Air_Fall" };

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
        foreach (string guid in AssetDatabase.FindAssets("t:Model LineWorker"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Clips(path).Any(c => c.name == "Attack_Windup")) return path;
        }
        return null;
    }

    static List<AnimationClip> Clips(string path)
    {
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).OrderBy(c => c.name).ToList();
    }
}
