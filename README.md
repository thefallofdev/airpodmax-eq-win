# airpodmax-eq-win

A minimal equalizer for AirPods Max on Windows 11.

![The sound curve, presets and listening tools](docs/screenshot.png)

- **One curve.** Drag a point to shape the sound, scroll on it to change its width, double-click to reset it.
- **Presets.** Balanced, Warm, Clear and Night, plus your own.
- **Correction.** A starting point towards a neutral studio target.
- **Honest comparison.** Compare with the original at matched loudness, from any app, with `Ctrl + Alt + E`.
- **Listening tools.** Crossfeed, quiet listening and left/right balance.
- **No clipping from boosts.** The level is lowered automatically by just enough.

Only AirPods Max are affected. Other speakers and headphones keep their normal sound.

## Set up

1. Install [Equalizer APO](https://sourceforge.net/projects/equalizerapo/). It is the free engine that applies the sound.
2. In its device list, tick **AirPods Max**. Restart Windows if the sound does not change.
3. Download `airpodmax-eq-win.exe` from the [latest release](https://github.com/thefallofdev/airpodmax-eq-win/releases/latest) and open it.
   There is nothing to install. It needs a 64-bit Intel or AMD PC.

The app is not code-signed, so Windows may warn about an unknown publisher. The download is built by GitHub from this
source code, and its SHA-256 checksum is published next to it. You can also build it yourself (see [Develop](#develop)).

To open the app in the tray whenever you sign in, right-click its tray icon and tick **Start with Windows**.

Closing the window keeps the app in the tray. Your sound settings stay active even after you quit.

### Before you install Equalizer APO

Its setup turns on a Windows setting named `DisableProtectedAudioDG`, so that Windows will load audio add-ons that are
not signed by Microsoft. This also lets other unsigned audio add-ons load, and may affect some copy-protected media.

### Undo everything

1. Turn **EQ** off, untick **Start with Windows** in the tray menu, then quit from the tray.
2. In `C:\Program Files\EqualizerAPO\config`, restore `config.before-airpodmax-eq-win.txt` over `config.txt`, and delete `airpodmax-eq-win.txt`.
3. To remove the engine too, uninstall Equalizer APO. Then check whether `DisableProtectedAudioDG` is still present in
   `HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Audio`, and delete it if nothing else needs it.

## Good to know

- **Correction uses original AirPods Max data.** No ready-made correction for AirPods Max 2 was available when this was
  written. The headphones also adapt their own sound to fit and volume, so trust your ears over the curve.
- **Noise control and battery are not included.** See [what the USB-C connection exposes](docs/usb-notes.md).
- **Tested with** AirPods Max over USB-C and Bluetooth on Windows 11 with Equalizer APO 1.4.2. Tick both connections in its
  device list to keep the EQ when you switch. The headphones are matched by name, so if you renamed them, keep
  "AirPods Max" in the name.
- **Exclusive-mode apps** (some music players and studio software) bypass Windows audio effects, including this one.

## Develop

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet run --project src/App -c Release
dotnet test tests/Tests.csproj
```

To also check the real, installed engine against the app's maths, set `MAXEQ_ENGINE_TEST` to `1` first. This briefly
replaces your live engine settings, then puts them back.

## Credits

[Equalizer APO](https://sourceforge.net/projects/equalizerapo/) by Jonas Thedering does the audio processing and is
installed separately. Correction values are from [AutoEq](https://github.com/jaakkopasanen/AutoEq), measured by oratory1990.

MIT licensed. Not affiliated with or endorsed by Apple. AirPods Max is a trademark of Apple Inc.
