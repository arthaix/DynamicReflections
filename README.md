# Dynamic Reflections

Real-time reflections for **Cities: Skylines II**. A shop window can show the interior and reflect the building across the street, even when that building is behind the camera. Along the waterfront, reflections follow the waves and the riverbed stays visible in the shallows.

[Paradox Mods](https://mods.paradoxplaza.com/mods/174459/Windows) | [User guide](GUIDE.md) | [License](LICENSE)

## Getting started

Open a city and press **Ctrl+Shift+X**. Use the panel to tune windows, clear glass, water and vehicle paint independently. Drag the title bar to move the window or the lower-right corner to resize it. The panel follows the game's language.

| Default shortcut | Action |
| --- | --- |
| Ctrl+Shift+X | Show or hide the panel and composition grid |
| Ctrl+Shift+C | Toggle reflection effects |
| N | Straighten vertical lines |
| Alt+F11 | Toggle screenshot mode |
| Alt+F8 | Capture an additional reflection view |
| Alt+F10 | Cycle through the scene, material mask and reflection sources |

All six shortcuts can be reassigned in the game settings under **Dynamic Reflections**. Manual sun control and vertical correction work independently of the reflection switch.

## Architectural photography

Rotate the sun to move a shadow across a façade without changing the simulation time. Tilt the camera up, press **N** to keep building edges parallel, then use the polarizer to reduce glare. Leave a little space around the roofline for the correction crop.

Screenshot mode spends more GPU time on reflections. Hold the camera still while the glass accumulates detail. Hide the panel and grid before using your usual screenshot key.

## How it works

The renderer combines the visible frame with six views of the surrounding city. Those views refresh one at a time, so fast camera movement can leave a reflection briefly out of date. Geometry hidden from every view cannot appear in the reflection.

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
