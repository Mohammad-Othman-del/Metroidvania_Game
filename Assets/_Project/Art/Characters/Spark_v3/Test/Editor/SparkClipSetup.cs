using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Tools > Spark. Builds the Animator controller from the clips in Spark's FBX, and a small scene to try them in.</summary>
public static class SparkClipSetup
{
    const string ControllerName = "Spark_Clips.controller";

    [MenuItem("Tools/Spark/1. Build clip controller")]
    public static void BuildMenu() { AnimatorController c = Build(); if (c != null) { Selection.activeObject = c; EditorGUIUtility.PingObject(c); } }

    /// <summary>One state per clip, named like the clip, no transitions: the script does the blending. Run it again after new clips arrive.</summary>
    static AnimatorController Build()
    {
        string fbx = FindModel();
        if (fbx == null) { EditorUtility.DisplayDialog("Spark", "I could not find Spark's FBX: a model with a clip called Idle_SelfCheck.", "OK"); return null; }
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
            state.motion = clip; i++;
            if (clip.name == "Idle") machine.defaultState = state;
        }
        EditorUtility.SetDirty(controller); AssetDatabase.SaveAssets();
        Debug.Log("Spark: " + clips.Count + " clips in " + path + ": " + string.Join(", ", clips.Select(c => c.name).ToArray()));
        return controller;
    }

    [MenuItem("Tools/Spark/2. Open a movement test scene")]
    public static void TestScene()
    {
        AnimatorController controller = Build();
        if (controller == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        GameObject spark = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(FindModel()));
        spark.name = "Spark (movement test)";
        Animator animator = spark.GetComponent<Animator>();
        if (animator == null) animator = spark.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        SparkClipTester test = spark.AddComponent<SparkClipTester>();
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Floor"; floor.transform.localScale = new Vector3(200f, 1f, 6f); floor.transform.position = new Vector3(0f, -0.5f, 0f);
        for (int x = -40; x <= 40; x += 2)
        {
            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cube);
            post.name = "Marker"; post.transform.localScale = new Vector3(0.08f, 0.3f, 0.08f); post.transform.position = new Vector3(x, 0.15f, 1.6f);
        }
        Camera cam = Camera.main;
        if (cam != null) { cam.transform.position = new Vector3(0f, 1.3f, -7f); cam.transform.rotation = Quaternion.identity; cam.fieldOfView = 30f; test.followCamera = cam.transform; }
        Selection.activeGameObject = spark;
    }

    static readonly string[] Loops = { "Idle", "Idle_Empty", "Run", "Run_Empty", "Jump_Fall", "WallCling_Loop", "WallCling_Empty", "CutThrough_Hold", "PowerSurge_Hold1", "PowerSurge_Hold2", "PowerSurge_Hold3", "Downed_Loop", "AirSlam_H_Loop", "AirSlam_LH_Loop", "AirSlam_LLH_Loop", "AirSlam_LLLH_Loop" };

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
        foreach (string guid in AssetDatabase.FindAssets("t:Model Spark"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Clips(path).Any(c => c.name == "Idle_SelfCheck")) return path;
        }
        return null;
    }

    static List<AnimationClip> Clips(string path)
    {
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).OrderBy(c => c.name).ToList();
    }
}
