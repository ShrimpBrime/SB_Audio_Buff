# SBAB Limiter Add-on

This x64 Equalizer APO plug-in provides a stereo-linked sample-peak ceiling of −1 dBFS. Each stereo pair uses one shared gain value with immediate attenuation and a 100 ms recovery. The filters for wider outputs are grouped in pairs by Equalizer APO. The processor reports its applied attenuation via a read-only meter for the desktop app. It shares no captured audio.

The ceiling applies to sample values at the output of this effect. Intersample peaks, another effect later in the chain, and Equalizer APO's crossfade during a live configuration change can produce higher output peaks. Bypass and Signal check skip the limiter.

## Install or remove

1. Find your Equalizer APO installation directory. Its usual x64 location is `C:\Program Files\EqualizerAPO`.
2. Copy **SBABLimiter08.dll** into its **VSTPlugins** folder. Create the folder if it is missing. Windows may request approval for the Program Files copy.
3. In SBAB select the playback output, connect EQ if needed, and click **Apply limiter**. **Audio setup** shows the exact folder associated with the detected installation.
4. To remove the plug-in, click **Disable limiter** in SBAB before deleting the copy from **VSTPlugins**. A device snapshot that remembers the limiter may restore it later. To update that snapshot, click **Remember for this output** with the limiter disabled.

## Read the limiter meter

After applying the limiter, the main window shows actual gain reduction while audio plays. Use a familiar local audio source or a quiet built-in speaker test at a comfortable level. The optional legacy test WAV is not shipped with 1.0. At the normal **−1 dBFS** ceiling, the louder pulses show about 0.9 dB reduction if there is unity gain ahead of the plug-in.

## Build and license

The add-on and its complete source are provided under GPL-2.0-or-later. **Source/aeffectx.h** is the VeSTige compatibility header by Javier Serrano Polo as distributed in the Equalizer APO project. Its license and copyright notice are retained. A GPLv2 license copy is in **COPYING**.

The full portable release includes the freshly built plug-in; the corresponding source archive contains its source and build instructions. For source builds, use Build_Release.cmd at the source root or run this command from **Source** with Zig 0.14.1.

```sh
zig c++ -target x86_64-windows-gnu -std=c++17 -O3 -shared -s Plugin.cpp -ladvapi32 -o ../SBABLimiter08.dll
```
