using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// A door opened by switches (GDD gate: "powered door, needs Power Surge"): power nodes, slam plates,
    /// later levers and pressure plates. With "require all", every switch must be on, which is what
    /// co-op puzzles like dual plates need; otherwise any one switch opens it.
    /// </summary>
    [RequireComponent(typeof(SlidingDoor))]
    public class PoweredDoor : MonoBehaviour
    {
        [Tooltip("Components implementing ISwitch: PowerNode, SlamPlate...")]
        [SerializeField] MonoBehaviour[] sources;
        [Tooltip("On: every switch must be on. Off: any switch opens it.")]
        [SerializeField] bool requireAll = true;

        readonly List<ISwitch> switches = new();
        SlidingDoor door;

        void Awake()
        {
            door = GetComponent<SlidingDoor>();
            foreach (MonoBehaviour source in sources)
            {
                if (source is ISwitch s)
                    switches.Add(s);
                else if (source != null)
                    Debug.LogWarning($"PoweredDoor '{name}': {source.name} is not a switch (ISwitch) and is ignored.", this);
            }
        }

        void OnEnable()
        {
            foreach (ISwitch s in switches)
                s.Changed += OnSwitchChanged;
            Refresh();
        }

        void OnDisable()
        {
            foreach (ISwitch s in switches)
                s.Changed -= OnSwitchChanged;
        }

        void OnSwitchChanged(bool on) => Refresh();

        void Refresh()
        {
            if (switches.Count == 0)
                return;
            bool open = requireAll;
            foreach (ISwitch s in switches)
                open = requireAll ? open && s.IsOn : open || s.IsOn;
            door.SetOpen(open);
        }
    }
}
