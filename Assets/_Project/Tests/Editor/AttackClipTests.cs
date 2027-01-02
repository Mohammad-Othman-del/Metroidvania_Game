using System.Linq;
using Metroidvania.Combat;
using Metroidvania.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Metroidvania.Tests
{
    /// <summary>Every attack's clip exists in the character's FBX and is as long as the attack, so it plays at its own speed.</summary>
    public class AttackClipTests
    {
        const float OneFrame = 1f / 30f;

        [TestCase("Forge", "Assets/_Project/Art/Characters/Forge/Forge.fbx")]
        [TestCase("Spark", "Assets/_Project/Art/Characters/Spark_v3/Spark_v3.fbx")]
        public void EveryAttackMatchesItsClip(string character, string model)
        {
            AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(model).OfType<AnimationClip>().ToArray();
            ComboDefinition combo = ComboSetup.BuildInMemory(character, out _);
            foreach (ComboStep step in combo.AllSteps)
            {
                AnimationClip clip = clips.FirstOrDefault(c => c.name == step.Attack.animationClip);
                Assert.IsNotNull(clip, $"{character} {step}: no clip '{step.Attack.animationClip}' in the FBX");
                Assert.That(step.Attack.TotalTime, Is.EqualTo(clip.length).Within(OneFrame), $"{character} {step}: {clip.name}");
            }
        }
    }
}
