# Tyrian Radar for SPT 5.0.0

This build targets the SPTushonka 5.0.0 client with BepInEx 6 IL2CPP and .NET 10. The old .NET Framework 4.x plugin and its reference DLLs are incompatible with this client.

## Build

Install the .NET 10 SDK and launch the SPT client once to generate `BepInEx\interop\Assembly-CSharp.dll`. The project reads references directly from the installation under `E:\5.0.0` by default.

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
