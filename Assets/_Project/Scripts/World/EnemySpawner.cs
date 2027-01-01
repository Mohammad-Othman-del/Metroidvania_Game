using System;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// Makes and removes enemies while playing (the arena's waves). Online only the host calls it, and the network layer
    /// makes them appear and disappear on the clients too.
    /// </summary>
    public static class EnemySpawner
    {
        /// <summary>Set by the network layer during a session: shows a new object to every player.</summary>
        public static Action<GameObject> SpawnOnline;

        /// <summary>Set by the network layer during a session: removes an object for every player. False = not a network object.</summary>
        public static Func<GameObject, bool> DespawnOnline;

        public static GameObject Spawn(GameObject prefab, Vector3 position)
        {
            GameObject enemy = UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity);
            SpawnOnline?.Invoke(enemy);
            return enemy;
        }

        public static void Despawn(GameObject enemy)
        {
            if (enemy == null || (DespawnOnline != null && DespawnOnline(enemy)))
                return;
            UnityEngine.Object.Destroy(enemy);
        }
    }
}
