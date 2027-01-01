using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Metroidvania.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Metroidvania.Tests
{
    /// <summary>
    /// The effects are found by clip and bone name, so a name that isn't in the model would simply never show. Checks that
    /// every name in ForgeEffects and SparkEffects exists, and that no effect comes after its clip is over.
    /// </summary>
    public class ClipEffectsTests
    {
        const float Forever = 1e5f;

        [TestCase(typeof(ForgeEffects), "Assets/_Project/Art/Characters/Forge/Forge.fbx")]
        [TestCase(typeof(SparkEffects), "Assets/_Project/Art/Characters/Spark_v3/Spark_v3.fbx")]
        public void EveryEffectHasItsClipAndBone(Type effects, string path)
        {
            AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().ToArray();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var table = (IDictionary)effects.GetField("table", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            Assert.Greater(table.Count, 20);
            foreach (DictionaryEntry entry in table)
            {
                AnimationClip clip = clips.FirstOrDefault(c => c.name == (string)entry.Key);
                Assert.IsNotNull(clip, $"no clip '{entry.Key}'");
                foreach (object effect in (IEnumerable)entry.Value)
                {
                    var bone = (string)effect.GetType().GetField("Bone").GetValue(effect);
                    if (bone != null)
                        Assert.IsNotNull(ModelBones.Find(model.transform, bone), $"{clip.name}: no bone '{bone}'");
                    var from = (float)effect.GetType().GetField("From").GetValue(effect);
                    var to = (float)effect.GetType().GetField("To").GetValue(effect);
                    Assert.Less(from, clip.length, $"{clip.name}, {bone}: starts after the clip is over");
                    if (to < Forever)
                        Assert.LessOrEqual(to, clip.length + 0.02f, $"{clip.name}, {bone}: ends after the clip is over");
                }
            }
        }

        [TestCase("Attack_1", "Attack_1")]
        [TestCase("Attack_1_Run_Mirror", "Attack_1")]
        [TestCase("Attack_4_Late", "Attack_4")]
        [TestCase("Launcher_After_2", "Launcher")]
        [TestCase("Launcher_Rise", "Launcher_Rise")]
        [TestCase("Air_2_Hang", "Air_2_Hang")]
        public void SparksAttackVersionsShareTheirEffects(string clip, string shared)
        {
            MethodInfo baseClip = typeof(SparkEffects).GetMethod("BaseClip", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.AreEqual(shared, baseClip.Invoke(null, new object[] { clip }));
        }
    }
}
