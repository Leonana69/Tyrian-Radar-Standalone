# Tyrian Radar for SPT 5.0.1

This build targets the SPTushonka 5.0.1 client with BepInEx 6 IL2CPP and .NET 10. The old .NET Framework 4.x plugin and its reference DLLs are incompatible with this client.

## Build

Install the .NET 10 SDK and launch the SPT 5.0.1 client once to generate `BepInEx\interop\Assembly-CSharp.dll`. The default build path is `E:\5.0.0` for an installation updated in place to 5.0.1.

```powershell
dotnet build Radar.sln -c Release
```

For another installation, set `SptRoot` to the folder containing `BepInEx`.

```powershell
dotnet build Radar.sln -c Release "-p:SptRoot=D:\Games\SPT"
```

## Install and check

1. With the client closed, copy `Radar\bin\Release\net10.0\Tyrian-Radar.dll` into `BepInEx\plugins`. Keep only one copy of the radar plugin. The DLL includes all HUD sprites.
2. Launch SPT and check `BepInEx\LogOutput.log` for `Radar plugin enabled.` Enter a raid and look for `Radar loaded` when the player camera becomes available.
3. With the default settings, press **F10** to toggle the HUD, **F9** for loot, **F11** for corpses, and **F12** for configuration. Loot detection waits for trader and flea data on first use. Dropped and picked-up loot updates on the next scan.
4. Enter another raid and check that only one HUD appears and each shortcut toggles once.

## Settings

Open **F12 → Leonana69-Radar**. The menu groups common controls into **Radar**, **Layout**, **Scanning**, **Markers**, **Loot**, **Shortcuts**, and **Dot colors**. Hover over a setting for details.

Use **Dot colors** to customize USEC, BEAR, scav, boss, corpse, loot, and wishlist markers across all radar styles.

Turn on **Advanced settings** in the F12 toolbar to see minefield and Classic background colors, compass mode, corpse outlines, minimum range, distance scaling, and elevation threshold. Turning the filter off keeps your choices active.

The menu uses shorter labels while retaining the original sections and keys in `com.leonana69.radar.cfg`.

## Radar styles

Choose **Radar → Radar Style**. Changes take effect in the current raid and persist across restarts.

- **Phosphor Green** is the default. It has a circular dial, rotating sweep, and four compass bearings.
- **Amber Tactical** has a fixed square grid, a horizontal scan line, a north marker, and an outer range readout in metres.
- **Classic** retains the original artwork and uses the **Classic background** color.

**Scan animation** switches the sweep on or off. All styles use the original extraction icon, green for exits and orange for transits. Phosphor Green and Amber Tactical use squares for loot and diamonds for bosses and wishlist items. Your configured faction and loot colors still apply.

Turn until a green extraction icon is within 5° of 12 o’clock to see its name above the radar. If several exits line up, the radar shows the one closest to 12 o’clock. The nearer exit wins a tie. Transits keep their orange icons.
