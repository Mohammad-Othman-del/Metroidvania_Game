using System;
using System.Collections.Generic;
using Metroidvania.Combat;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// Scrap (GDD: enemies drop it): the pieces lying around and the team's shared total. Destroyed enemies call
    /// <see cref="Drop"/>. Online the host decides: it announces each drop, every machine shows its own copy of the pieces,
    /// and the first player to touch one asks the host, which adds it to the total once and removes it everywhere.
    /// The network part is NetworkScrap; with no session running nothing is sent. Creates itself when needed.
    /// </summary>
    public class ScrapField : MonoBehaviour
    {
        const int MaxPieces = 8; // per enemy; above this, pieces are worth more

        static ScrapField instance;
        static int nextId;

        readonly Dictionary<int, (ScrapPiece piece, int worth)> pieces = new();
        readonly List<PlayerController> players = new();
        float nextSearch;

        /// <summary>Scrap the team has collected (shared by both players).</summary>
        public static int Total { get; private set; }

        public static event Action<int> TotalChanged;

        /// <summary>Host: (first id, position, amount) of a new drop. The network layer tells the clients.</summary>
        public static event Action<int, Vector3, int> Dropped;

        /// <summary>Host: a piece was collected. The network layer removes it on the clients.</summary>
        public static event Action<int> Taken;

        /// <summary>Set on clients by the network layer: asks the host for a piece. Null offline and on the host.</summary>
        public static Action<int> AskHost;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            nextId = 0;
            Total = 0;
            TotalChanged = null;
            Dropped = null;
            Taken = null;
            AskHost = null;
        }

        static ScrapField Instance
        {
            get
            {
                if (instance == null)
                    instance = new GameObject("ScrapField").AddComponent<ScrapField>();
                return instance;
            }
        }

        /// <summary>A destroyed enemy drops scrap. Only the host (or a machine playing offline) may call this.</summary>
        public static void Drop(Vector3 position, int amount, ScrapPiece prefab)
        {
            if (amount <= 0 || prefab == null)
                return;
            int firstId = nextId;
            nextId += MaxPieces;
            Show(firstId, position, amount, prefab);
            Dropped?.Invoke(firstId, position, amount);
        }

        /// <summary>Makes the pieces. The same drop flies out the same way on every machine.</summary>
        public static void Show(int firstId, Vector3 position, int amount, ScrapPiece prefab)
        {
            int count = Mathf.Min(amount, MaxPieces);
            var random = new System.Random(firstId);
            for (int i = 0; i < count; i++)
            {
                int worth = amount / count + (i < amount % count ? 1 : 0);
                ScrapPiece piece = Instantiate(prefab, position, Quaternion.identity, Instance.transform);
                piece.Launch(Instance, firstId + i, new Vector2((float)random.NextDouble() * 8f - 4f, 4f + (float)random.NextDouble() * 4f));
                Instance.pieces[firstId + i] = (piece, worth);
            }
        }

        /// <summary>One of this machine's players touched a piece.</summary>
        internal void Take(ScrapPiece piece)
        {
            piece.gameObject.SetActive(false); // feels instant; the host's answer removes it for good
            if (AskHost != null)
                AskHost(piece.Id);
            else
                Collect(piece.Id);
        }

        /// <summary>Host: adds a piece to the total. A second request for the same piece does nothing.</summary>
        public static void Collect(int id)
        {
            if (instance == null || !instance.pieces.TryGetValue(id, out var entry))
                return;
            Remove(id);
            SetTotal(Total + entry.worth);
            Taken?.Invoke(id);
        }

        /// <summary>Takes a piece off this machine's screen.</summary>
        public static void Remove(int id)
        {
            if (instance == null || !instance.pieces.Remove(id, out var entry))
                return;
            if (entry.piece != null)
                Destroy(entry.piece.gameObject);
        }

        /// <summary>A room was unloaded: what still lay there is gone.</summary>
        public static void RemoveInside(Rect area)
        {
            if (instance == null)
                return;
            foreach (var pair in new List<KeyValuePair<int, (ScrapPiece piece, int worth)>>(instance.pieces))
                if (pair.Value.piece == null || area.Contains(pair.Value.piece.transform.position))
                    Remove(pair.Key);
        }

        /// <summary>The new total. Clients get the host's.</summary>
        public static void SetTotal(int total)
        {
            if (Total == total)
                return;
            Total = total;
            TotalChanged?.Invoke(total);
        }

        /// <summary>The nearest standing player within reach, on any machine.</summary>
        internal PlayerController Nearest(Vector3 position, float reach)
        {
            if (Time.time >= nextSearch) // looked up now and then, not for every piece in every frame
            {
                nextSearch = Time.time + 0.25f;
                players.Clear();
                foreach (Health health in Health.Active)
                    if (health.Team == Team.Players && health.TryGetComponent(out PlayerController found))
                        players.Add(found);
            }
            PlayerController best = null;
            foreach (PlayerController player in players)
            {
                if (player == null || !player.gameObject.activeInHierarchy || player.ObservedState == Player.States.PlayerStateId.Dead)
                    continue;
                float distance = Vector2.Distance(player.transform.position + Vector3.up, position);
                if (distance > reach)
                    continue;
                reach = distance;
                best = player;
            }
            return best;
        }
    }
}
