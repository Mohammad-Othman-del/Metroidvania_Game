using System;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A gate whose state the host owns online (GDD: door and puzzle states are network variables).
    /// The state is a small number (powered, pressed, broken, open, taken) plus an optional time on the
    /// shared clock (when a timed node switches off, when a floor rebuilds). The network layer syncs it;
    /// offline nothing changes.
    /// </summary>
    public interface INetworkedGate
    {
        int NetworkState { get; }
        double NetworkTime { get; }

        /// <summary>Raised on the host whenever the state or time changes.</summary>
        event Action NetworkStateChanged;

        /// <summary>Clients: show the host's state.</summary>
        void ApplyNetworkState(int state, double time);

        /// <summary>Host: a client asked for this action (e.g. "my bolt hit you").</summary>
        void PerformNetworkAction(int action);
    }

    /// <summary>
    /// Lets gates send an action to the host without depending on the network code. The network layer
    /// sets <see cref="ForwardToHost"/> while a session runs; offline it is null.
    /// </summary>
    public static class GateNetwork
    {
        /// <summary>Returns true if the action was sent to the host, meaning: don't apply it here.</summary>
        public static Func<MonoBehaviour, int, bool> ForwardToHost;

        public static bool TryForward(MonoBehaviour gate, int action) => ForwardToHost != null && ForwardToHost(gate, action);
    }
}
