using System;

namespace Metroidvania.World
{
    /// <summary>
    /// Anything that can be on or off and drive a door, lift or conveyor: power nodes, slam plates,
    /// and later the co-op puzzle pieces (plates, levers). Doors don't care which kind it is.
    /// </summary>
    public interface ISwitch
    {
        bool IsOn { get; }
        event Action<bool> Changed;
    }
}
