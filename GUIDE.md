# Dynamic Reflections user guide

## Installation

Install the mod through Paradox Mods or extract a release and run **Install.cmd** with the game closed. Use one installation at a time. The renderer uses Direct3D 11 on Windows x64.

The installer verifies both libraries and backs up recognized builds. To roll back, close the game and restore both files together. Settings remain in `ModsData\ArthaixGlass\settings.ini` under the game's user data folder. The previous valid profile is kept in `settings.ini.bak`.

## Panel

Press **Ctrl+Shift+X** to open the panel. Drag the title bar to move it and the lower-right corner to resize it. Use the minus and plus buttons to scale the controls from 80% to 300%, subject to screen size. Select the percentage to restore 100%. Double-click a slider value to restore its default. Resetting visual effects keeps the window size and scale.

The interface follows the game language automatically. Reassign shortcuts in the game's Dynamic Reflections settings.

## Glass and vehicle paint

For a shop window, start with Gls clarity near 0.9 and Gls reflection strength near 1.5. If a window looks like a mirror, try a frontal sky contribution between 0.25 and 0.35. Transparency reveals existing geometry behind glass. Painted windows and distant models without glass materials keep their original appearance.

Enable vehicle clear coat and check the material mask. Raise the gloss threshold if tyres or matte trim appear in gold. A threshold of 0.60 and a transition width of 0.08 fade the coat in between 0.52 and 0.60. Try reflectivity at 1.35 and sharpness at 0.75. Fresnel controls how strongly curved surfaces reflect at grazing angles.

Outside screenshot mode, **Alt+F10** cycles through the normal scene, the material mask and reflection sources. Teal marks windows, blue marks clear glass, violet marks other glazing and gold marks vehicle paint. In the source view, red represents the current frame, green additional views and blue the sky.

## Camera and sunlight

Manual sun control starts from the current direction. Y rotates around the city through 360°. X changes elevation from −90° to +90°. At zero the sun is on the horizon. The adjacent buttons adjust either angle by 0.1°. Disable manual control to return lighting to the simulation. The last angles are remembered.

To reduce glare, start with polarizer strength at 100%. Rotate through 180° and then lower the strength until the desired amount of reflection returns. The effect depends on the viewing angle. Baked highlights may remain visible.

Press **N** to straighten verticals. The correction crops the edges and skips views pointing almost straight up or down. **Alt+F11** toggles screenshot mode. For a still image, pause the simulation, wait for the six views to refresh and let glass reflections accumulate 64–128 rays. Hide the grid and panel with **Ctrl+Shift+X** before taking the shot.

## Performance and troubleshooting

For everyday play, try 80–160 steps per ray. Screenshot mode allows up to 500 steps and removes the distance limit. Camera movement resets accumulation. Disable accumulation if moving objects leave trails.

The six surrounding views use about 54 MiB during play and 150 MiB in screenshot mode. At 4K the history buffer can add about 127 MiB. Disable automatic off-screen views to reduce GPU load. **Alt+F8** captures a manual view, which can be cleared in the panel. Refresh it after moving the sun.

If the glass pass pauses, toggle effects off and on with **Ctrl+Shift+C**. Look in `Logs\DynamicReflections.log` for diagnostics. D3D11 status 1 means the glass pass ran, 2 indicates unavailable sky or exposure data, and 3 indicates an unavailable isolated material mask.
