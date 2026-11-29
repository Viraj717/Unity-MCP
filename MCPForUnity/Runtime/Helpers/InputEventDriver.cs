using UnityEngine;

namespace MCPForUnity.Runtime.Helpers
{
    /// <summary>
    /// Kept as a MonoBehaviour for scene/package compatibility with builds that may
    /// have created the older hidden MCP input driver. New input dispatch uses the
    /// Editor-only InputEventScheduler.
    /// </summary>
    public sealed class InputEventDriver : MonoBehaviour { }
}
