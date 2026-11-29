# Upstream relationship

- Upstream repository: https://github.com/CoplayDev/unity-mcp.git
- Upstream remote name in this checkout: `upstream`
- Resolved upstream branch: `beta`
- Source revision used for this fork: `19b66ecef4ac3a9be22a7a62ea21accb975c39e7`
- The original Unity project was using MCP for Unity 10.3.0 (Package Manager lock revision `aa5fc638d623f56178d50329d9ad8c541a57fe66`). The fork starts from the requested current repository tree and keeps the repository's MIT license and notices.

## Fork-owned changes

- Renamed the UPM identity to `com.viraj.unity-mcp` and set a Unity 6 minimum.
- Added `capture_source="device_simulator"` to the Python tool schema and request validation.
- Added a C# Editor adapter that reads only the selected Device Simulator's render texture and reports device, orientation, effective resolution, safe area, and play-state metadata. Camera/Game View fallback is forbidden for this source.
- Changed MCP server source discovery so a local checkout uses its sibling `Server/`, while a GitHub UPM install derives the server's Git source from the project manifest.
- Added installation, compatibility, and limitation notes in `FORK.md`.

## Updating upstream

Fetch upstream and review incoming changes before merging them into the fork. Keep the fork's package ID, server source resolver, Device Simulator route, and attribution files. Publish fork releases using your own tags; Unity projects can pin a tag in the UPM URL instead of tracking `#main`.
