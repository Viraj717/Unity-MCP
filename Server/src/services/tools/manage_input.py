"""Fast pointer input dispatch to the live Unity game through EventSystem/physics."""
from typing import Annotated, Any, Literal

from fastmcp import Context
from mcp.types import ToolAnnotations

from services.registry import mcp_for_unity_tool
from services.tools import get_unity_instance_from_context
from transport.unity_transport import send_with_unity_instance
from transport.legacy.unity_connection import async_send_command_with_retry


@mcp_for_unity_tool(
    group="core",
    description=(
        "Dispatch fast click, double-click, tap, or drag input directly into a running Unity game. "
        "Use position=[x,y] in screenshot coordinates (origin at top-left) for Game View or Device Simulator, or target a visible "
        "GameObject by name/path. Supports live EventSystem UI and 2D/3D collider targets in Play mode."
    ),
    annotations=ToolAnnotations(title="Manage Input", destructiveHint=True),
)
async def manage_input(
    ctx: Context,
    action: Annotated[Literal["ping", "click", "double_click", "tap", "drag"], "Pointer action."],
    position: Annotated[list[float] | None, "Start/click point [x,y] in screenshot pixels, origin at top-left."] = None,
    target: Annotated[str | None, "Visible GameObject name or hierarchy path; alternative to position."] = None,
    end_position: Annotated[list[float] | None, "Drag destination [x,y] in screenshot pixels, origin at top-left."] = None,
    end_target: Annotated[str | None, "Drag destination GameObject name/path."] = None,
    coordinate_space: Annotated[Literal["game_view", "device_simulator"] | None, "Coordinate space used for reporting/validation."] = None,
) -> dict[str, Any]:
    instance = await get_unity_instance_from_context(ctx)
    params = {k: v for k, v in {
        "action": action, "position": position, "target": target,
        "endPosition": end_position, "endTarget": end_target,
        "coordinateSpace": coordinate_space,
    }.items() if v is not None}
    result = await send_with_unity_instance(async_send_command_with_retry, instance, "manage_input", params)
    return result if isinstance(result, dict) else {"success": False, "message": str(result)}
