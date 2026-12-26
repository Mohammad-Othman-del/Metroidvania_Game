using UnityEngine;

namespace Metroidvania.Player
{
    /// <summary>Finds a bone of a character model by name (e.g. Spark's Cutter_Tip), searching the whole hierarchy.</summary>
    public static class ModelBones
    {
        public static Transform Find(Transform root, string boneName)
        {
            if (root == null)
                return null;
            if (root.name == boneName)
                return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = Find(root.GetChild(i), boneName);
                if (found != null)
                    return found;
            }
            return null;
        }
    }
}
