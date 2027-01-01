using Metroidvania.World;
using Unity.Netcode;
using UnityEngine;

namespace Metroidvania.Network
{
    /// <summary>
    /// Scrap online (see <see cref="ScrapField"/>): the host announces drops and owns the shared total; a client that
    /// touches a piece asks the host for it. Lives on the scene's WorldState network object.
    /// </summary>
    [DisallowMultipleComponent]
    public class NetworkScrap : NetworkBehaviour
    {
        [Tooltip("The piece shown on clients. The same prefab the enemies' data uses.")]
        [SerializeField] ScrapPiece piecePrefab;

        readonly NetworkVariable<int> total = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                total.Value = ScrapField.Total;
                ScrapField.TotalChanged += OnServerTotalChanged;
                ScrapField.Dropped += OnServerDropped;
                ScrapField.Taken += OnServerTaken;
                return;
            }
            ScrapField.AskHost = AskHost;
            ScrapField.SetTotal(total.Value);
            total.OnValueChanged += OnTotalChanged;
        }

        public override void OnNetworkDespawn()
        {
            ScrapField.TotalChanged -= OnServerTotalChanged;
            ScrapField.Dropped -= OnServerDropped;
            ScrapField.Taken -= OnServerTaken;
            total.OnValueChanged -= OnTotalChanged;
            if (!IsServer)
                ScrapField.AskHost = null;
        }

        void OnServerTotalChanged(int value) => total.Value = value;
        void OnServerDropped(int firstId, Vector3 position, int amount) => DropRpc(firstId, position, amount);
        void OnServerTaken(int id) => TakenRpc(id);
        void OnTotalChanged(int previous, int next) => ScrapField.SetTotal(next);
        void AskHost(int id) => TakeRpc(id);

        [Rpc(SendTo.NotServer)]
        void DropRpc(int firstId, Vector3 position, int amount) => ScrapField.Show(firstId, position, amount, piecePrefab);

        [Rpc(SendTo.NotServer)]
        void TakenRpc(int id) => ScrapField.Remove(id);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void TakeRpc(int id) => ScrapField.Collect(id);
    }
}
