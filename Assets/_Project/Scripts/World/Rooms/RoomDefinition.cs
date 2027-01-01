using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// What the game knows about a room while its scene isn't loaded: its scene, its name and where it lies in the world.
    /// Every room has its own place in the world (they never overlap), so a position always tells which room it is in.
    /// Area and exits are filled in by Tools > Metroidvania > World > Give Save Ids, from the room's scene.
    /// </summary>
    [CreateAssetMenu(menuName = "Metroidvania/Room", fileName = "SO_Room_New")]
    public class RoomDefinition : ScriptableObject
    {
        [Tooltip("The room's scene, by name. It must be in the Build Settings. Save files use this name, so don't rename it once players have saves.")]
        [SerializeField] string sceneName;
        [Tooltip("Shown on the map.")]
        [SerializeField] string displayName;
        [SerializeField] string zone = "Intake Yard";

        [Header("Filled in by Give Save Ids")]
        [Tooltip("The room's place in the world, in metres.")]
        [SerializeField] Rect area;
        [Tooltip("Where its doors are, for the map.")]
        [SerializeField] Vector2[] exits = System.Array.Empty<Vector2>();
        [Tooltip("Has a bench, for the map.")]
        [SerializeField] bool hasBench;

        public string SceneName => sceneName;
        public string DisplayName => string.IsNullOrEmpty(displayName) ? sceneName : displayName;
        public string Zone => zone;
        public Rect Area => area;
        public Vector2[] Exits => exits;
        public bool HasBench => hasBench;
    }
}
