# Viraj Unity MCP fork

This is one MCP package forked from CoplayDev's MCP for Unity. It keeps the upstream dockable Editor window and the upstream tool architecture, with the Unity Editor package under `MCPForUnity/` and its Python MCP server under `Server/`.

## Install in Unity

1. Upload this repository to GitHub.
2. In Unity, open **Window > Package Management > Package Manager**.
3. Select **+ > Add package from git URL...** and paste:

   ```text
   https://github.com/<owner>/<repository>.git?path=/MCPForUnity#main
   ```

4. Open **Window > MCP for Unity** and use the Connect tab to configure your MCP client.

The UPM package advertises Unity `6000.0` as its minimum version. The Device Simulator adapter uses optional reflection and reports a clear error if a Unity 6 editor does not expose that module. The rest of the tools detect project packages and rendering pipelines at runtime. The Unity package and Python server follow the same Git repository branch, so updating the repository updates both together.

Unity Package Manager installs the Editor package; it does not install Python or `uv`. The MCP server setup requires Python 3.10+ and `uv`. The Connect workflow launches this repository's `Server/` package from the same GitHub URL.

## Local development install

For this checkout at `D:\Unity\Git\Viraj-Unity-MCP`, add this dependency in the Unity project's `Packages/manifest.json`:

```json
"com.viraj.unity-mcp": "file:../../Viraj-Unity-MCP/MCPForUnity"
```

The package detects the sibling `Server/` directory and uses it for stdio client setup. This local path is for development on this machine; the GitHub URL above is the portable install form.

## Device Simulator capture

Use `manage_camera(action="screenshot", capture_source="device_simulator", include_image=true)`. This captures the Device Simulator's own render texture and returns the selected profile name, orientation, effective screen resolution, safe area, capture mode, and Play Mode state. It never falls back to a Camera or Game View screenshot. Open the Device Simulator and enable a device first. It can capture in Edit Mode when the Simulator render texture is ready; the tool does not enter or exit Play Mode. Batch mode, camera overrides, positioned views, and supersize above 1 are explicitly unsupported for this source.

The Simulator render texture is a private Unity Editor implementation detail. It is resolved through a narrow allowlist and checked before use. If Unity changes it, capture fails with a diagnostic instead of returning mislabeled output. The adapter does not directly reference Device Simulator assemblies, which keeps the package importable when that optional module is absent.

## Compatibility and limits

- Target: Unity 6, minimum 6000.0. Device Simulator APIs were inspected in Unity 6000.3.8f1 on Windows; the forked capture route still needs an end-to-end compile and screenshot check in the reloaded project.
- The inherited common tools cover scenes, hierarchy, GameObjects, components, serialized properties, assets, prefabs, scripts, packages, UI, editor actions, tests, and diagnostics.
- Optional features depend on installed package APIs. Cinemachine, URP/HDRP, ProBuilder, UI Toolkit, TMP, Device Simulator, and project-defined tools are discovered or reported as unavailable; no pipeline-specific feature is assumed to exist in every project.
- This repository does not claim every Unity 6 patch release or every third-party package has been verified. The Device Simulator adapter uses allowlisted reflection and returns a clear unsupported-state error if required data is missing.

## Upstream and licensing

The fork is based on [CoplayDev/unity-mcp](https://github.com/CoplayDev/unity-mcp), currently tracking the upstream remote `upstream`. The project preserves the upstream MIT `LICENSE`, author notices, and package attribution. See [UPSTREAM.md](UPSTREAM.md) for the source revision and changes.
