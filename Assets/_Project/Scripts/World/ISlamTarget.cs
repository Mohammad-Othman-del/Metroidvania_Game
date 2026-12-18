using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// Something that reacts to Forge's Ground Slam landing on or next to it: cracked floors break,
    /// heavy plates press down (GDD section 4: Ground Slam opens cracked floors and plates).
    /// </summary>
    public interface ISlamTarget
    {
        void OnSlammed(GameObject slammer);
    }
}
