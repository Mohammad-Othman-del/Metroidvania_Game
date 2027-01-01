using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// The unique id under which the save file remembers the <see cref="ISaveable"/> on this object. Given once by
    /// Tools > Metroidvania > World > Give Save Ids and never changed, so old saves keep working.
    /// When its room loads, it puts the object back the way the players left it; when it is done, it notes that down.
    /// </summary>
    [DefaultExecutionOrder(50)] // after the gate's own Awake
    [DisallowMultipleComponent]
    public class SaveId : MonoBehaviour
    {
        [SerializeField] string id;

        ISaveable saveable;

        public string Id => id;

        void Awake()
        {
            saveable = GetComponent<ISaveable>();
            if (saveable == null || string.IsNullOrEmpty(id))
            {
                Debug.LogWarning($"[SaveId] '{name}' won't be saved: {(saveable == null ? "nothing on it can be saved" : "run Tools > Metroidvania > World > Give Save Ids")}.", this);
                return;
            }
            if (WorldProgress.IsDone(id))
                CombatFeedback.Silently(saveable.RestoreDone);
            saveable.NetworkStateChanged += OnChanged;
        }

        void OnDestroy()
        {
            if (saveable != null)
                saveable.NetworkStateChanged -= OnChanged;
        }

        void OnChanged()
        {
            if (saveable.IsDone)
                WorldProgress.MarkDone(id);
        }
    }
}
