# SB Audio Buff

**Lightweight Windows Audio Equalizer, Mixer, Diagnostics & Wireless Phone Speaker**
<img width="1142" height="852" alt="SB_Audio_Buff" src="https://github.com/user-attachments/assets/e6b5d209-aefa-4493-96f0-f77067c80250" />

Developed by ShrimpBrime (SB)

**Version 1.0.0 | Windows 10/11 x64 | Free & Open Source | GPL-2.0-or-later**

## Overview

SB Audio Buff (SBAB) is a lightweight Windows audio utility designed to enhance, manage, monitor and distribute PC audio without the complexity of a professional digital audio workstation.

Whether you're listening to music, gaming, watching movies, adjusting individual application volumes or turning your smartphone into a wireless PC speaker, SB Audio Buff brings useful audio controls together in one straightforward application.

The project was originally inspired by a failing Bluetooth speaker and the desire to use a Samsung Galaxy S25 Ultra as a wireless PC speaker without installing an additional Android application.

## Key Features

### 15-Band Audio Equalizer

- Frequency adjustments from 31 Hz to 16 kHz
- Individual band adjustment of ±12 dB
- Automatic preamp headroom compensation
- Additional preamp attenuation
- Live equalizer response graph
- Bass, warmth, vocal clarity and treble controls
- EQ bypass and signal verification
- Custom audio profiles
- Profile import and export
- A/B equalizer comparison
- Automatic device-specific profile recall
- Undo and restore default controls

### Sound Effects

Seven adjustable audio effects are included:

- Echo
- Hallway
- Amphitheater
- Concert Hall
- Studio Room
- Cathedral
- Stereo Width

Each effect provides adjustable intensity. Supported effects can be applied to local Windows playback and the wireless phone audio stream.

### Audio Limiter and Channel Controls

- Digital sample-peak limiter targeting −1 dBFS
- Limiter gain reduction monitoring
- Adjustable left/right channel balance
- Mono audio toggle
- Direct phone-stream audio processing

### Per-Application Volume Mixer

Manage individual Windows audio sessions through a dedicated mixer window.

- Master volume and mute
- Individual application volume controls
- Individual application mute controls
- Automatic audio session detection
- Synchronization with Windows volume settings

### Live Audio Spectrum

Monitor audio activity in real time using the integrated spectrum analyzer.

- Automatic audio source selection
- Windows playback spectrum
- Wireless phone-stream spectrum
- Digital signal peak monitoring
- Configured equalizer response visualization

### Wireless Phone Speaker

Turn your smartphone, tablet or another compatible browser-equipped device into a wireless speaker for your Windows PC.

**No separate Android or iOS application is required.**

- QR code connection
- Local Wi-Fi and Ethernet streaming
- Up to six simultaneous browser receivers
- 16-bit PCM stereo audio streaming
- Adjustable playback buffering
- Low-latency and stable playback modes
- Synchronized multi-device playback mode
- Individual receiver volume
- Adjustable synchronization delay
- Automatic connection recovery
- Connected-device management
- Optional sleep timer
- Optional private-network server startup
- Background server operation while the PC Phone Speaker window is closed

The outgoing audio stream supports SB Audio Buff's equalizer, tone controls, effects, limiter, channel balance and mono processing.

### Phone Remote Control

With permission from the PC, the first active receiver can remotely manage supported audio settings through its browser.

Additional receivers can listen without receiving full control. Controller privileges can be revoked directly from the PC.

Remote commands are limited to supported audio functions.

### Audio Diagnostics

A dedicated diagnostic window provides information about your audio devices and playback signal.

- Windows WASAPI latency information
- Audio sample rate and format
- Windows audio buffer information
- Wireless phone-stream delay estimation
- Left, right and stereo speaker testing
- Adjustable test-tone frequency
- Signal and peak-hold monitoring
- Possible digital clipping detection
- Exportable diagnostic reports

Latency measurements are estimates and reported software measurements, not microphone-measured acoustic latency.

### Nano Audio Panel

Inspired by the Nano panel from R-Team OC, Nano Audio provides a compact interface for everyday audio control.

- Master volume and mute
- Audio preset selection
- Equalizer bypass
- Always-on-top option
- Quick access to the full application

### Custom Appearance

Choose from eight built-in color palettes:

- Graphite
- Gold Amber
- Red
- Chrome Cyan
- Chrome Magenta
- Chrome Lime
- Slate
- Warm Stone

Additional conveniences include system tray controls, favorite presets, optional global hotkeys, screenshot saving and optional Windows startup.

## Lightweight by Design

SB Audio Buff follows the same development philosophy as SB SSD Temps: useful functionality, simplicity and minimal system overhead.

During development testing on the developer's PC, CPU utilization was typically around 0.2%, frequently reporting 0% and occasionally reaching approximately 0.5%.

Actual resource usage varies depending on hardware, enabled features, audio processing and measurement conditions.

- Portable application
- No dedicated background service
- No bundled virtual audio driver
- No mandatory user account
- No advertising
- No developer telemetry
- No cloud audio processing

## System Requirements

- Windows 10 or Windows 11, 64-bit
- Microsoft .NET Framework 4.x
- Windows-compatible audio playback device
- Equalizer APO for desktop equalization and associated processing
- Trusted local network for wireless audio streaming
- Compatible web browser on receiving devices

Equalizer APO is a separate installation. Basic Phone Speaker streaming, the mixer and live spectrum can operate without it.

SB Audio Buff normally runs with standard user privileges. Installing Equalizer APO, configuring firewall permissions or copying optional plug-ins may require administrator privileges.

## Download and Installation

Visit the [GitHub Releases page](https://github.com/ShrimpBrime/SB-Audio-Buff/releases) to obtain the latest version.

1. Download `SBAB_1.0.0_Portable.zip`.
2. Extract the complete archive into a writable folder.
3. Run `SBAB.exe`.
4. Open Audio setup to configure optional desktop equalization.
5. Press F1 or select Help for detailed instructions.

No SB Audio Buff installer is required.

Keep the included add-on folders and documentation together with the executable.

## Using Your Phone as a PC Speaker

1. Connect your PC and phone to the same trusted local network.
2. Open SB Audio Buff.
3. Select Phone speaker.
4. Choose your active Windows audio playback device.
5. Select the appropriate network adapter.
6. Click Start server.
7. Scan the displayed QR code with your phone.
8. Open the link and tap Start listening.

Repeat the QR code connection on additional devices if desired.

Playback continuity, latency and synchronization depend on your network, browser and receiving hardware. Screen-off playback is not guaranteed.

## Privacy and Network Security

SB Audio Buff is designed around local-first operation.

Captured audio is processed in memory and is not uploaded to the developer or an external cloud service. Application settings and profiles are stored locally.

Phone Speaker uses unencrypted HTTP communication over the local network. Use it only on trusted private networks, keep connection URLs and QR codes private, and never forward the streaming port to the Internet.

Read the full [SB Audio Buff Privacy Policy](https://sb-ssd-temps.proboards.com/thread/12/sb-audio-buff-privacy-policy).

## Source Code and Building

SB Audio Buff is written using C# and native C++ audio components.

The corresponding source archive includes application source code, audio add-on source code, build scripts, test materials and documentation.

Run `Build_Release.cmd` on Windows to build the portable distribution using the supported native compiler toolchain.

See the included build documentation for detailed instructions.

Official release binaries are signed and timestamped using the SB SSD Temps Development certificate. This is a self-signed development certificate and is not automatically trusted on all Windows computers.

SHA-256 checksums are provided for release archive verification.

## License and Disclaimer

SB Audio Buff is released under the GNU General Public License, version 2 or later (GPL-2.0-or-later).

The software is provided without warranty, subject to the terms of its license. Uninterrupted wireless playback, exact synchronization, hardware compatibility and fixed playback latency are not guaranteed.

Always use comfortable listening levels. The digital audio limiter is not a hearing-protection system.

See the included LICENSE, third-party notices, privacy policy and disclaimer for additional information.

## Support and Feedback

Bug reports, feature suggestions and constructive feedback are welcome.

- [GitHub Issues](https://github.com/ShrimpBrime/SB-Audio-Buff/issues)
- [SB SSD Temps Community Forum](https://sb-ssd-temps.proboards.com/)

When reporting an issue, please include your Windows version, SB Audio Buff version and relevant audio hardware information. Do not post private audio connection URLs or sensitive personal information.

## Acknowledgments

- Equalizer APO
- Windows Core Audio
- The open-source software community
- Everyone who tests and supports independent software development

SB Audio Buff is free to use. Donations are entirely optional.

**Developed by ShrimpBrime (SB)**

*Keep it simple. Keep it lightweight. Buff up your audio.*

Enjoying our software? Consider supporting independent development with an optional contribution. Thank you!
https://paypal.me/ShrimpBrime

## Related tools

- [SB Stability Tracker](https://github.com/ShrimpBrime/Stability-Tracker) — Windows stability diagnostics, hardware telemetry, and frame-time analysis.
- [SB SSD Temps](https://github.com/ShrimpBrime/SB-SSD-Temps-Releases) — SSD and NVMe temperatures, thermal history, and live read/write activity.
