# Dynamic Reflections

Real-time reflections and camera controls for architectural photography in **Cities: Skylines II**.

[Paradox Mods](https://mods.paradoxplaza.com/mods/174459/Windows) | [User guide](GUIDE.md) | [License](LICENSE)

## A note from the author

I made Dynamic Reflections for the architectural shots I take in Cities: Skylines II. In a close-up of a glass façade, the building I want to see reflected in the windows is often the one right behind the camera. On models with separate glass submeshes, I also wanted to be able to see the interior through the reflection of the street.

This is a test build. The mod is quite demanding on the GPU and uses a lot of video memory. I’d recommend turning the effects on just for the shot. I’ve only tested the mod on my own high-end PC, so I can’t say how well it’ll run on a mid-range system. I wouldn’t recommend it for low-end PCs.

Use the mod at your own risk. Please save your city before trying it and save often. Visual glitches and more serious bugs are both possible. If something goes wrong, email me at [contact@arthaix.com](mailto:contact@arthaix.com) with a short description of what happened, your GPU model and a screenshot if possible. That helps me track down the cause and work on a fix.

## Reflections

The mod renders the city in six directions around the camera, so buildings stay visible in reflections even when they’re out of frame. The window settings control the strength and distortion of the reflections. Glass submeshes have a separate transparency setting. A river reflects the opposite bank, with the riverbed still visible in the shallows. As a car drives down the street, the buildings it passes are reflected in the clear coat.

The six views update one at a time. When the camera moves quickly, it can take a moment for the reflections to catch up. Turning off “Auto offscreen reflections” reduces GPU load.

## Setting up a shot

**Ctrl+Shift+X** opens the mod panel. If the façade is in shadow, you can move the sun around to light it without changing the time of day. Lowering the sun lengthens the shadows. Rotating the polarizer reduces glare on glass submeshes. If you tilt the camera up to get the whole building in the shot, **N** keeps the vertical lines parallel.

**Alt+F11** toggles screenshot mode. Hold the camera still for a moment to let the reflections in the glass sharpen, then press **Ctrl+Shift+X** again to hide the panel and grid before taking the shot. **Ctrl+Shift+C** switches off the reflections without affecting the sun controls or vertical correction.

Leave a little space around the roofline when using vertical correction. The edges of the frame are cropped to keep the building upright.

## Panel and shortcuts

Open a city and press **Ctrl+Shift+X** to bring up the panel. Windows, glass submeshes, water and vehicle paint each have their own settings. Drag the title bar to move the panel or the lower-right corner to resize it. The panel follows the game's language.

| Default shortcut | Action |
| --- | --- |
| Ctrl+Shift+X | Show or hide the panel and composition grid |
| Ctrl+Shift+C | Toggle reflection effects |
| N | Straighten vertical lines |
| Alt+F11 | Toggle screenshot mode |
| Alt+F8 | Capture an additional reflection view |
| Alt+F10 | Cycle through the scene, material mask and reflection sources |

All six shortcuts can be reassigned in the game settings under **Dynamic Reflections**.

## How it works

The renderer combines the visible frame with six views of the surrounding city. Geometry hidden from every view cannot appear in the reflection. Screenshot mode uses more GPU time to refine the reflections in the glass.

Glass and vehicle paint use separate material masks. The vehicle pass targets glossy surfaces on models tagged as vehicles. The water pass uses the game's wave normals and depth data without changing water simulation.

## Building

Use PowerShell with a .NET SDK, Visual Studio 2022 C++ tools, a Windows SDK with `fxc`, and the game installed. The build references the game's local managed assemblies. Pass `-GameDir` for a non-default Steam library.

```powershell
.\build.ps1 -Test
.\obj\Test.exe hardware
```

The first command builds the shaders, native renderer and managed mod, and runs software D3D11, lifecycle and offline UI tests. The lifecycle test injects startup and cleanup failures at simulated game boundaries. It checks that the next mod can load and that stale callbacks cannot restart a disposed session. The offline panel test checks control bounds, input, and resize limits across all locales. It cannot verify font rendering or shadows in Unity. Build output goes to `Mods/ArthaixGlass`. The repository excludes game files and compiled binaries.

When the official Unity mod project is configured, the build uses its Entities generators and runs the game's ModPostProcessor for Windows. Without that project, the build uses the installed game assemblies directly. The current sun system uses managed callbacks and no generated queries or Burst jobs.

A normal clone only builds locally. The maintainer's workspace uses the local Git setting `dynamicreflections.syncScript` to run a release script after the software, hardware, lifecycle and panel tests pass. Use `-NoSync` to build without deploying from that workspace.

## Renderer

| Source | Responsibility |
| --- | --- |
| `Lifecycle.cs`, `LifecycleTest.cs` | Deferred startup, isolated shutdown and failure tests |
| `Mod.cs`, `Options.cs` | Renderer initialization, material registration and saved preferences |
| `KeyBindings.cs` | Game action registration, localization and shortcut labels |
| `Panel.cs`, `SuitePanel.cs` | Unity drawing and input, shared layout and control logic |
| `SunControl.cs`, `SunAngles.cs` | Direction override, restoration and world-space angle conversion |
| `PanelTest.cs` | Offline layout and interaction tests |
| `Localization.cs`, `Panel.tsv` | Locale selection and text in the 12 game locales |
| `Native.cs`, `Render.cpp` | HDRP frame data, D3D11 resources and render-thread events |
| `Surround.cs`, `Reflections.hlsli` | Automatic views, ray traversal and depth-aware filtering |
| `Windows.cs`, `Glass.hlsl` | Glass and paint masks, transmission, clear coat and reflection accumulation |
| `Water.cs`, `Water.hlsl` | Opaque scene capture and post-lighting water shading |
| `Perspective.cs`, `Perspective.hlsl` | Post-process perspective correction and resampling |
| `Test.cpp` | Synthetic depth, colour and stencil fixtures for the production plugin |

## Support

Questions, feedback and requests are welcome at [contact@arthaix.com](mailto:contact@arthaix.com).

Copyright (c) 2026 Aleksei Usenko (arthaix). All rights reserved.
