# Mixed Reality Portals

Open **MR Portals** in the Beat Saber gameplay settings. Enable **Standard Maps**, **360/90 Maps**, or **Menus**. The first time you enable a mode, restart Beat Saber so OpenXR can register passthrough. Settings are saved in `UserData/MixedRealityPortals.json`.

## Passthrough

- For native Quest passthrough, install [OpenXR Feature Manager](https://github.com/nicoco007/BeatSaber-ExtraOpenXRFeatures/releases) and enable passthrough in Horizon Link. The runtime must advertise `XR_FB_passthrough` and allow the session to use it. The mod selects native passthrough automatically.
- For **Steam Link on Quest**, join the Steam Link beta on the headset. The SteamVR 2.19 PC release supports chroma keying. Connect through Steam Link, launch Beat Saber and open **SteamVR Settings → Video → Per-Application Video Settings → Beat Saber** on the PC. Select **Key Content** and match the default green, RGB (0, 255, 0). See [Valve’s SteamVR 2.19 notes](https://store.steampowered.com/news/app/250820/view/683019904491719692).
- Virtual Desktop and ALVR also support the green screen. When connecting through one of those apps, configure chroma keying in that app.
- Choose **Round**, **Rectangular** or **Full Passthrough** for gameplay. Glass Desert uses circular floor and ceiling portals in both window modes. Full Passthrough lets you keep stage lights and lane rings independently. Menus have their own portal style.
- AutoBS is optional and supplies the directional arrows on 360/90 maps. MR Portals leaves those arrows alone. If you use an older AutoBS version with integrated portals, turn off its three mixed reality modes and restart so only one mod controls the passthrough layer.

## OBS

Turn on **Desktop Green Screen (OBS)** during native passthrough. Steam Link chroma keying already uses a green background, so this toggle has no effect in that mode. Capture the Beat Saber desktop window in OBS and apply a green chroma key. The mod uses the mirror image and its alpha channel, so a solid black object can remain black. It does not send a green layer to the headset or capture room video.

This option is off by default. It needs a runtime that provides a readable eye image for the mirror. If the mirror cannot be read, check `Logs/_latest.log` for `[OBS]` messages. Camera mods that replace the desktop view may conflict.

## Development

Build the solution with Visual Studio and the .NET Framework 4.8 targeting pack. Install BSIPA, BSML and SiraUtil in the target BSManager instance.

| Beat Saber | Debug configuration | Release configuration |
| --- | --- | --- |
| 1.47.0 | `Debug-1.47.0` | `Release-1.47.0` |
| 1.44.1 | `Debug-1.44.1` | `Release-1.44.1` |
| 1.40.8 | `Debug-1.40.8` | `Release-1.40.8` |

Plain `Debug` and `Release` still default to 1.44.1. All 1.44.1 builds define `BS1441` and embed `Compatibility\BS1441\manifest.json`.

Each configuration builds against the matching instance and writes directly to its Plugins folder. For example, `Release-1.47.0` installs `MixedRealityPortals.dll` and its PDB in `D:\BSManager\BSInstances\1.47.0\Plugins`. Override `BeatSaberDir` for a different install or set `/p:DeployToPlugins=false` to keep output under bin.
