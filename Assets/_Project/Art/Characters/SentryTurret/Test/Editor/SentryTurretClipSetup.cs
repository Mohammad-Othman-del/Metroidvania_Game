using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Tools > Sentry Turret. Builds the Animator controller from the clips in the turret's FBX, and a small scene to try them in.</summary>
public static class SentryTurretClipSetup
{
    const string ControllerName = "SentryTurret_Clips.controller";

    [MenuItem("Tools/Sentry Turret/1. Build clip controller")]
    public static void BuildMenu() { AnimatorController c = Build(); if (c != null) { Selection.activeObject = c; EditorGUIUtility.PingObject(c); } }

    /// <summary>One state per clip, named like the clip, no transitions: the script does the blending. Run it again after new clips arrive.</summary>
    static AnimatorController Build()
    {
        string fbx = FindModel();
        if (fbx == null) { EditorUtility.DisplayDialog("Sentry Turret", "I could not find the turret's FBX: a model with a clip called Burst_Windup.", "OK"); return null; }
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
            if (clip.name == "Guard") machine.defaultState = state;
        }
        EditorUtility.SetDirty(controller); AssetDatabase.SaveAssets();
        Debug.Log("Sentry Turret: " + clips.Count + " clips in " + path + ": " + string.Join(", ", clips.Select(c => c.name).ToArray()));
        return controller;
    }

    [MenuItem("Tools/Sentry Turret/2. Open a test scene")]
    public static void TestScene()
    {
        AnimatorController controller = Build();
        if (controller == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string wall = FindModel(), ceiling = wall.Replace("_Wall", "_Ceiling");
        if (AssetDatabase.LoadAssetAtPath<GameObject>(ceiling) == null) { EditorUtility.DisplayDialog("Sentry Turret", "I could not find " + ceiling, "OK"); return; }
        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        SentryTurretClipTester test = new GameObject("Sentry Turret (test)").AddComponent<SentryTurretClipTester>();
        test.turrets = new[]
        {
            Add(wall, controller, SentryTurretAnimator.Mount.LeftWall, new Vector3(-4.5f, 2.6f, 0f)),
            Add(wall, controller, SentryTurretAnimator.Mount.RightWall, new Vector3(4.5f, 2.6f, 0f)),
            Add(ceiling, controller, SentryTurretAnimator.Mount.Ceiling, new Vector3(0f, 4.8f, 0f)),
        };
        Block("Left wall", new Vector3(-5f, 2.4f, 0f), new Vector3(1f, 5.8f, 3f)); Block("Right wall", new Vector3(5f, 2.4f, 0f), new Vector3(1f, 5.8f, 3f));
        Block("Ceiling", new Vector3(0f, 5.3f, 0f), new Vector3(11f, 1f, 3f)); Block("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(11f, 1f, 3f));
        Camera cam = Camera.main;
        if (cam != null) { cam.transform.position = new Vector3(0f, 2.4f, -12.5f); cam.transform.rotation = Quaternion.identity; cam.fieldOfView = 30f; }
        Selection.activeGameObject = test.gameObject;
    }

    static SentryTurretClipTester.One Add(string path, AnimatorController controller, SentryTurretAnimator.Mount mount, Vector3 at)
    {
        GameObject root = new GameObject("Turret " + mount); root.transform.position = at;
        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        model.name = "Model"; model.transform.SetParent(root.transform, false);
        Animator animator = model.GetComponent<Animator>(); if (animator == null) animator = model.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        SentryTurretAnimator look = model.AddComponent<SentryTurretAnimator>(); SerializedObject fields = new SerializedObject(look);
        Material alert = AssetDatabase.FindAssets("M_Turret_Barrel_Alert t:Material").Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault();
        fields.FindProperty("barrelAlert").objectReferenceValue = alert; fields.ApplyModifiedPropertiesWithoutUndo();
        return new SentryTurretClipTester.One { turret = look, mount = mount };
    }

    static void Block(string name, Vector3 at, Vector3 size) { GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube); b.name = name; b.transform.position = at; b.transform.localScale = size; }

    static readonly string[] Loops = { "Idle", "Idle_Ceiling", "Idle_ScanCargo", "Idle_ScanCargo_Ceiling", "Guard", "Track", "Stun_Loop", "Stun_Loop_Ceiling" };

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
        foreach (string guid in AssetDatabase.FindAssets("t:Model SentryTurret"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Clips(path).Any(c => c.name == "Burst_Windup")) return path;
        }
        return null;
    }

    static List<AnimationClip> Clips(string path)
    {
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).OrderBy(c => c.name).ToList();
    }
}
