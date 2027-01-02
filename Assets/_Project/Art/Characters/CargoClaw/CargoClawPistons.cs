using UnityEngine;

/// <summary>
/// Optional. Keeps the Cargo Claw's three pistons joined when you move the Arm and Finger bones
/// inside Unity (by code or in the Animation window). Clips made in Blender do not need it.
/// Put it on the CargoClaw object.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class CargoClawPistons : MonoBehaviour
{
    static readonly string[] Sides = { "L", "R", "B" };

    readonly Transform[] pistons = new Transform[3];
    readonly Transform[] rods = new Transform[3];

    void OnEnable()
    {
        foreach (Transform bone in GetComponentsInChildren<Transform>(true))
        {
            for (int i = 0; i < Sides.Length; i++)
            {
                if (bone.name == "Piston_" + Sides[i]) pistons[i] = bone;
                else if (bone.name == "Rod_" + Sides[i]) rods[i] = bone;
            }
        }
    }

    // Runs after the Animator, so it always has the last word
    void LateUpdate()
    {
        for (int i = 0; i < Sides.Length; i++)
        {
            if (pistons[i] == null || rods[i] == null) continue;

            Vector3 toRod = rods[i].position - pistons[i].position;
            if (toRod.sqrMagnitude < 1e-8f) continue;

            Vector3 up = pistons[i].parent.up;
            pistons[i].rotation = Quaternion.LookRotation(toRod, up);
            rods[i].rotation = Quaternion.LookRotation(-toRod, up);
        }
    }
}
