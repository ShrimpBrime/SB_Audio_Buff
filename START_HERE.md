# SB Audio Buff 1.0.0 — release source

Close the older SBAB window. Extract the entire ZIP and run **Build_Release.cmd** on Windows to generate the full test portable package. Extract that package and run SBAB.exe. For development only, Source\Build.cmd builds the main executable. This is the matching release source, not a precompiled binary. SBAB loads the saved output, bypass state, EQ, trim, and custom profiles from 0.9.6. Upgrades from 0.2 start with the tone controls at zero.


## 1.0.0 — standalone release preparation

- The full release build is performed with **Build_Release.cmd** on Windows with either Zig 0.14.1 or Visual Studio C++ x64 build tools available (automatically detected). It stages a clean source snapshot, builds all three optional x64 plug-ins and the app, then produces a version-matched source ZIP, portable ZIP and SHA-256 checksums. The default build is an unsigned test package; signing is explicitly opt-in. See RELEASE_CHECKLIST.md.
- This release uses the approved GPL-2.0-or-later license and the posted privacy policy: https://sb-ssd-temps.proboards.com/thread/12/sb-audio-buff-privacy-policy
- The 0.9.35 audio, networking and settings behavior is unchanged. Old preview identifiers used internally for settings compatibility are deliberately retained. No precompiled DLLs or optional test WAVs are included in the public source archive.
- The portable package needs no installer or build tools at runtime. Equalizer APO is a separate installation for desktop EQ and optional native plug-ins; phone streaming and mixer can work without it.
- Windows build, acceptance of the packaged version, signing and publication are separate from preparing this source.

## 0.9.35 — approved GPL license and standalone-release preparation

- The publisher approved GPL-2.0-or-later on December 26, 2026. See the root LICENSE (unmodified GPL version 2 text) and LICENSE_NOTICE.txt (the explicit version 2-or-later grant), and retain all third-party notices.
- About and offline Help now state the finalized open-source license. No additional acceptance prompts, network calls or audio engine changes.
- Use RELEASE_CHECKLIST.md to prepare a version-matched portable release and source archive on Windows. The final 1.0 build, code signing, native testing and publication are still pending.

## 0.9.34 — licensing, privacy and warranty information

This is a documentation/release-preparation update; the capture, effects, EQ, mixer, diagnostics, phone listener and browser code are unchanged. There is no new startup prompt, telemetry or network request.

- Read `LICENSE_NOTICE.txt` for the application license status and `THIRD_PARTY_NOTICES.txt` for included components and attribution. Existing GPL-2.0-or-later notices and original add-on COPYING files are preserved; `GPL-2.0-COPYING.txt` is an unmodified copy of the license text.
- `PRIVACY.txt` describes local audio and device data, receiver identifiers and statistics, saved preferences, remote access, cleartext HTTP, voluntary exports and deletion controls.
- `DISCLAIMER.txt` describes the as-is/no-warranty terms subject to law, variable Wi-Fi/latency/sync, equipment/hearing limitations and ordinary noncritical intended use.
- All five files are embedded verbatim as five additional offline Help topics (19 topics total). About points to these topics. No agreement gate is imposed.
- A public release requires release-specific corresponding source and notices, confirmation of a working privacy/support contact (the forum is the proposed contact), the published privacy-policy URL when required, and review of the policy/security requirements for each intended distribution platform. The application-wide license choice is approved. Do not interpret preparation as Store certification or final legal review.

Compile with Source\Build.cmd and run Tests\TestUi.cmd to verify About, all 19 Help topics and the existing layout tests. The final 1.0 feature freeze remains in force.

## 0.9.33 — phone card layout and Help repair

- The Phone speaker header is now a dedicated top strip, with a larger fixed Connected devices button and clear spacing before the connection/QR panels. The footer independently reserves space. The window has larger default/minimum client heights; the QR and connection cards retain their existing functions.
- Phone action captions use the existing readable button drawing; Copy still copies the entire connection address. The address field starts at the beginning of the URL when sharing starts.
- The embedded, offline Help guide is versioned 0.9.33 and has 14 topics. The Phone speaker topic covers QR setup, direct tuning, privacy and sleep. Three dedicated topics cover connected devices/reconnect/preferences/network quality, synchronization/remote controls, and trusted Private network auto-start. The troubleshooting topic includes reconnect, sync and auto-start checks.
- No changes to audio processing, capture, receiver pacing, network protocol, security or startup semantics. The release feature freeze remains in force.

Build with Source\Build.cmd. On Windows, open Phone speaker at the default and minimum sizes, resize taller, test all captions and buttons, open the Connected devices window, start and stop an active server, scan the QR and confirm the Help topics. Run Tests\TestUi.cmd for the new native layout and guide checks.

## 0.9.32 — finishing the phone speaker

1. **Connected devices** opens a small PC session manager. Inspect up to six receiver IPs, controller/listener role, uptime, sender queue, drops, slow writes and the latest manually measured RTT (when fresh). Select a row and Disconnect selected. That session's automatic reconnect is denied; the phone user can deliberately tap Start listening again. Same-IP tabs remain separate.
2. **Automatic reconnect** on the receiver: temporary connection loss retries up to five times, with 1/2/4/8/12 second backoff. A connection that has streamed for 15 seconds resets the retry allowance. Stop listening and page exit cancel retries. A PC removal or invalid session stops reconnect. Reopen/rescan after the PC server restarts, because each launch has a fresh URL path. The oldest remaining listener retains controller priority.
3. **Remember receiver settings**: browser-local receiver volume, playback buffer mode and synchronization adjustment persist on change. The PC prefers port 47851 (falls back to a free port if unavailable), so preferences can survive a server restart on the same address and port in the same browser. Clearing site data, private browsing, address/port changes or storage restrictions can reset the preferences. No control permission, listening intent or receiver token is saved.
4. **Network quality**: Good/Fair/Poor combines measured local HTTP RTT, sender queue and recent sender/receiver delays or losses. A single short probe about every ten seconds while connected; unavailable is shown when a probe fails. Not Wi-Fi signal strength or an acoustic measurement.
5. **Start saved server with SBAB**: opt in on the PC and confirm. Saves the selected working endpoint, adapter GUID, IPv4/mask and current Windows Private network profile GUID. On subsequent SBAB launches, including tray start, server starts hidden only if all match. No remote control permission is restored. If the saved network changes, is no longer Private, or verification fails, an automatically started server stops (periodic check). Disable by unticking; to change the saved target, untick, select the new output/network and enable again. This is separate from Start with Windows. Manual starting remains available on the trusted LAN. No firewall rule is added or changed.

The QR path is now 128 random bits, and all HTTP requests must present the exact local Host. This is still cleartext HTTP on a trusted local network only, not an authenticated or encrypted Internet service. The capture, audio DSP, native add-ons, synchronization algorithm, mixer and main controls are preserved.

**Read FINAL_AUDIT.md and Tests/TEST_STATUS.md before release.** Windows build/runtime, real device tests, measured resource usage and distribution/license checks remain required before calling this 1.0.

## Synchronized phone playback (0.9.31)

- On each receiver, choose **Synchronized · 600 ms** in Playback buffer and tap Start listening. All synchronized receivers aim to play the same timestamped PCM at the same PC-clock deadline. Late joining devices automatically align to the live shared timeline.
- Clock alignment uses five short local HTTP probes initially (three every 30 seconds), the lowest-RTT sample, the browser audio-output clock where available, and small bounded playback-rate correction. No additional capture, DSP, FFT, background service, Android app or cloud connection.
- Optional **Sync delay adjustment** is per device, from -150 to +150 ms; positive values make that device play later. Start at 0 ms. Use a small adjustment only if one speaker still sounds early/late.
- A badly delayed receiver skips expired audio and rejoins rather than permanently falling behind. Normal independent buffer modes are still available and remain the default; receivers must all select Synchronized to align.
- The 600 ms target is relative to the shared capture-block timestamp, not measured acoustic latency. Wi-Fi asymmetry, browser output estimates, phone speaker processing and external Bluetooth hardware can leave residual skew. Use the same output type and good Wi-Fi. Screen-off playback is still not guaranteed.

Windows acceptance: compile, use two or more devices, compare a repeating quiet click/music track, try a late join, pause/resume, and adjust trim only if needed. The modeled scheduler passed simulated clock drift and stalls; real acoustic synchronization needs device testing.

## Shared phone speaker (0.9.30)

- Scan the same QR link on up to six phones, tablets or browsers on the trusted LAN. Tap Start listening to occupy a slot. A seventh receiver gets a clear retry message.
- The first active receiver is the sole controller when PC remote permission is enabled. The remaining receivers have independent local volume, buffer and latency tests. If the controller leaves, the oldest remaining listener is promoted; expand its remote panel to refresh. A lost connection forfeits its place.
- One WASAPI capture and direct EQ/effects/limiter pipeline fans out immutable PCM to six bounded queues. A stalled receiver drops only its own blocks. PC status totals bytes/drops/writes and shows the worst active send queue; PC spectrum and diagnostics follow the first active receiver.
- At 48 kHz stereo PCM16, six streams use about 9.2 Mbps combined PCM payload (plus network overhead). The normal buffers are independent; use the new Synchronized mode to align receivers approximately. No Internet service, extra app or new driver.

Run Tests\TestRemote.cmd and test with two devices first, followed by all six if available. The Windows build and real LAN/audio validation are pending.

## Phone remote control (introduced 0.9.29; permission updated in 0.9.30)

Start the Phone speaker server, tick **Allow phone remote control** on the PC, scan/open the existing QR link, tap Start listening on the first receiver, then expand **PC remote control** in the browser. No additional Android app is required.

- Previous / Play-pause / Next use the three standard Windows media keys; application support varies.
- PC default master volume and mute are separate from receiver volume; master writes are queued with endpoint guards and read back. 
- Built-in and custom EQ presets (first 256 custom profiles), EQ bypass, installed sound effects and amount follow the same committed EQ state, Undo history and direct phone DSP. The remote cannot install add-ons, edit files, execute shell commands or change device routing.
- Live stereo received meters and phone limiter peak reduction, sleep countdown/rearm and confirmed Stop PC server.
- Permission is OFF at every new server start. Only the first active receiver may control the listed audio settings while enabled; the server checks its individual receiver token. Use only your trusted private network; the link and audio/control traffic are unencrypted. Disable via the PC checkbox or tray **Disable phone remote control** without stopping playback. In-flight actions may finish; pending requests are invalidated. Closing the remote page's panel stops polling; the separate master-only worker is released after 15 seconds idle.
- Remote actions are limited to exact same-origin POSTs under the existing random session path, bounded requests and a single pending action. Remote controls use the same committed audio DSP algorithms.

Windows testing: verify permission off/on, each remote action while the PC card is hidden, permission revocation, default-device switch, sleep expiry and remote server stop. Run **Tests\TestRemote.cmd** for actual managed protocol and broker checks. See TEST_STATUS.md.

## Background phone streaming (0.9.28)

- Closing the running Phone speaker card with X hides it, rather than stopping the server. Reopen from the main header or tray to return to the same connection, QR and sleep deadline. Direct EQ/FX, diagnostics and spectrum continue while hidden. The phone browser itself still needs to stay active.
- The main phone button and tray tooltip/menu indicate when the server is running. Stop server, tray Stop phone server, sleep expiry and app exit still terminate the listener. After a hidden session stops, its card is disposed; reopening refreshes available adapters. Closing an idle card releases it normally.
- Includes the 0.9.27 About repair, with initial dock layout performed after all children are installed. No DSP, transport, browser, security-boundary or native add-on changes.

## About dialog repair (0.9.27)

- Replaced the nested action table with a separately docked footer and explicit, readable button sizes. The Equalizer APO project and Close buttons stay outside the scrollable text area.
- Enlarged the dialog and body font; the Close button uses the selected skin accent. Existing About content, link and Escape action are retained. No audio or streaming changes.
- Check both buttons and text with each skin at your normal Windows scaling. The updated Tests/TestUi.cmd includes native About layout, caption and click checks.

## Source & stability audit (0.9.26)

Feature freeze. This build targets failure paths, not new controls or effects. Existing Windows audio routing, DSP, receiver buffering, QR format, add-ons, presets, hotkeys and appearance remain intact.

- Bounded native-worker lifecycle across reconnects/window reopen; previous capture must finish before starting a replacement of the same kind.
- Phone listener and socket cleanup on startup/accept failures; timer/QR cleanup on close and dispose. Busy clipboard is handled.
- Saved APO settings are isolated from mutable trial settings, diagnostics and failed restore attempts. The phone uses the last successfully committed tuning.
- Failed device discovery triggers a retry instead of consuming the only recovery notification. Topology queue is bounded; EQ auto recall waits for successful discovery.
- Spectrum worker waits while disabled, COM failure paths release returned resources, limiter mapping errors become an unavailable meter, and shutdown stops all UI timers.

See **STABILITY_AUDIT.md** for findings, residual limitations and release gates. Run the existing Windows tests plus **Tests\TestStability.cmd**. This source preview has not been compiled or hardware-tested on Windows here.

## Final polishing features (0.9.25)

- **Nano Audio**: Settings or tray menu → Nano Audio. Compact master volume, mute, presets and EQ bypass with a separate optional Pin (always on top) and Open full app button. It stays visible when the main window is hidden. Windows master volume follows the default playback device; the EQ target may be different. Phone receiver volume is still separate. No app-session scan; the master worker stops when Nano closes. Reopen after changing the skin.
- **A/B comparison**: Settings → A/B comparison → Capture current as A; adjust the EQ or apply another preset; Capture current as B. Apply A, Apply B or Switch A/B. The temporary pair is device-scoped and lasts until exit; capturing on another device replaces it. Only bands, tone and trim are compared. Limiter, balance, mono, effects and bypass remain as currently configured. Keep EQ enabled to hear differences. A/B uses the normal applied EQ path, including the directly tuned phone stream.
- **Restore defaults**: Settings → Restore defaults… → confirm. Current target stays attached, but EQ becomes flat and bypassed, trim zero, effects/limiter off, balance centered and mono off. Windows master volume, custom profiles, remembered outputs, and app preferences are untouched. Undo can restore the previous tuning.
- **Start with Windows (tray)**: disabled by default. Confirm to register only this executable for the current Windows account. Use a permanent extracted path. If updating/moving the build, use the same menu to update the old path or remove its entry. Windows may disable startup entries in its own Startup Apps settings; SBAB does not override those controls. To try manually without enabling startup, launch SBAB.exe --tray from a terminal with the previous instance closed. This does not start phone streaming unless 0.9.32 phone auto-start is separately enabled and its saved network checks pass. It does not start the Nano window.
- **About SB Audio Buff**: version, creator, Nano concept, acknowledgments and included GPL add-on notices. The product website and final app distribution/license details are reserved for 1.0, rather than guessing the URL or assigning a new license.

See Tests/TEST_STATUS.md for acceptance checks. Following this preview, focus on 1.0 release testing.

## Final feature update (0.9.24)

- **Settings → Profile import / export**: import/export custom EQ profiles as .sbabprofiles (compatible with the existing v1 text format). Imports validate the whole file, merge new names only and never apply a profile automatically. Limit per import: 1 MiB, 4096 profiles. Backups include bands, tones and trim, not device-specific recall or processing options.
- **Settings → Global hotkeys**: opt in to Ctrl+Alt+Shift+Up/Down (default master volume ±5 percentage points), M (mute toggle), P (next preset in current category). No keyboard hook; works while the main window is hidden in the tray. A conflicting binding prevents the whole set from registering.
- **Device recovery**: selected outputs remain selected by endpoint identity when unplugged. Reconnect the original device or explicitly choose a new one. No automatic reroute to a different device. A disconnected phone capture keeps its server URL; once the output returns, tap Start listening again. A new endpoint created by re-pairing must be selected explicitly.
- **Audio diagnostics → Export report**: save a local text snapshot of the selected Windows output, latest device read, signal monitor and fresh phone latency result. Does not record audio or export the phone URL/token. Output display names are included.
- **Phone speaker → Sleep timer**: Off (default), 1, 15, 30, 60 or 120 minutes. Starts with the server; changing the choice while running re-arms it. Expiry stops the listener and audio connection, clears the QR and URL; previously buffered audio may play briefly. It does not put Windows or your phone to sleep.

Feature-complete preview: next step is compatibility, stability and release testing, not additional major features. See Tests/TEST_STATUS.md for acceptance checks.

## Signal diagnostics (0.9.23)

Open **Settings → Audio diagnostics**. The **Signal monitor** source also selects the target for the speaker tests.

- **Windows output** uses the selected Windows playback endpoint.
- **Phone stream** uses the active receiver's actual capture endpoint for test tones and the transmitted post-DSP PCM for levels. Connect and start listening first.
- **Start monitor** displays live sample peaks in dBFS, a held maximum, and a latched full-scale/possible-clipping sample count. **Reset hold** clears hold and clipping; **Stop monitor** stops analysis and preserves the held result. On reconnect, select/start a fresh measurement.
- Enter a **Frequency (Hz)** from 20–20,000 (default 550; below half the endpoint sample rate), then Left, Right or Both. Existing quiet, faded 0.7 s tone and cancellation remain. Use comfortable volume; allow phone-buffer delay.

The meter scans only while enabled, refreshing at 5 Hz, with no extra phone capture, no FFT and no packet or DSP changes. A full-scale warning is not proof of audible distortion or true-peak clipping; the phone meter describes the sent PCM, not phone acoustic output or receiver volume. The offline guide includes the details.

## Latency readout fix (0.9.22)

If the WASAPI stream-latency query returns zero, Audio diagnostics now displays **Not reported by driver** rather than 0.0 ms. Positive values are preserved, including values below the display resolution. The engine period, exclusive-mode minimum period, and allocated buffer remain independent readings; none is substituted for missing measured latency. No changes to capture, playback, audio tuning, effects, or networking.

## Audio diagnostics (0.9.21)

Open **Settings → Audio diagnostics**. Choose the Windows output, then **Read device and latency** for WASAPI-reported maximum stream latency, shared-mode mix format, engine period and diagnostic buffer size. These are reported values, not measured acoustic delay.

**Left / Right / Both** play a short adjustable-frequency tone at −24 dBFS before tuning. Use comfortable volume, and center balance and disable mono/effects for stereo isolation. Choose Phone stream in Signal monitor to target the active phone capture output automatically. **Stop** cancels a tone. Both supports mono; surround tests are not supported.

**Phone latency:** start listening on your phone, tap **Test phone latency**, then click **Read phone result** on the PC within 60 seconds. The result shows median and range of five measured HTTP RTTs, sender/receiver buffering, browser-reported latency if present, and an estimated queued stream delay. It is a snapshot, not true end-to-end acoustic latency. Unknown browser components are marked partial. No microphone permission, persistent diagnostics thread, new driver or dependency. The Help guide includes a new Audio diagnostics chapter.

## Five new appearance options (0.9.20)

Choose **Settings → Appearance**. Chrome Cyan, Chrome Magenta and Chrome Lime use dark steel-toned panels and vivid accents; Slate and Warm Stone offer restrained neutral palettes. Graphite, Gold Amber and Red remain unchanged. All eight use the existing native UI, saved appearance preference and spectrum colors. Help updates with the main skin; reopen the separate Mixer or Phone speaker window to see a new palette. The phone browser receiver and Windows-native slider styling are unchanged. No animation, additional rendering loop, assets or DSP changes.

The expanded sound effects DLL from 0.9.19 does not need reinstalling if it is already in Equalizer APO's VSTPlugins folder.

## Four new sound effects (0.9.19)

Concert Hall, Studio Room, Cathedral and Stereo Width are appended to the existing Sound effects menu. Use Amount as before. They have matching native VST and managed phone-stream algorithms; no new controls or audio routing changes. Studio Room limits its wet mix to 40% at maximum Amount; Stereo Width increases side-to-mid ratio up to 2× by attenuating the center, not boosting the side. The three classic modes retain their original IDs and sound.

**Important: build and install the expanded DLL.** `Source\Build.cmd` builds SBAB.exe, then attempts to build `Effects_Addon\SBABSpace19.dll` using installed x64 Visual Studio C++ tools or Zig. The new DLL is not precompiled in this source ZIP. If the optional build fails, run `Effects_Addon\Build.cmd` with Visual Studio 2022 Desktop development with C++ (x64 tools) or Zig available. Copy the generated **SBABSpace19.dll** into Equalizer APO's **VSTPlugins** folder alongside the original **SBABSpace.dll** (included). Open Audio setup > Recheck, or Sound effects > Setup to refresh availability. The app rejects selecting unsupported modes rather than passing new chunk IDs to the old DLL.

For phone playback, keep main EQ connected and active, and **Apply main audio tuning to phone stream** checked. All seven modes use the same main selector and Amount; the new modes need the updated local add-on installed for selection. The PC-side phone DSP does not load the VST. When the capture already includes the local APO effect, disable direct phone tuning to avoid applying it twice. Stereo Width is strongest on actual stereo content and separate speakers or headphones, not mono audio.

Older applications cannot parse the new effect IDs in saved tuning. Before rolling back, select Off or a classic mode and update/forget remembered outputs using any of the new modes. Do not replace the legacy DLL with the expanded DLL.

## Limiter-row repair (0.9.18)

The 0.9.17 Windows screenshot still showed a blank limiter toggle and missing status, despite the explicit caption renderer. This revision returns the button and auto-sized status to the same non-wrapping flow layout used by the working pre-refresh interface. The second rectangle is the gain-reduction indicator, not a button; it is now a thin bar. The limiter processing, gain-reduction telemetry, setup controls and Help are unchanged. Windows visual confirmation is required.

## Help and caption repair (introduced in 0.9.17)

Click **Help** in the main header or press **F1** in the main window to open the built-in, offline user guide. Eleven selectable topics cover local audio setup, equalizer, tone controls, effects, limiter, channels, profiles, spectrum, mixer, phone speaker, tray and troubleshooting. The resizable guide is read-only and modeless; it does not stop playback or alter tuning. Its source is `Source/UserGuide.txt`, embedded in SBAB.exe by Build.cmd, so no separate help file or network connection is needed.

The main action buttons retain standard WinForms Button input/keyboard handling but paint their captions with the skin foreground explicitly, including when disabled. The 0.9.17 revision widened the limiter button and tried separate table cells; 0.9.18 replaces those cells with the preferred-size flow layout described above. Audio processing and limiter behavior are unchanged.

## Organized interface (introduced in 0.9.16)

The main window now uses four grouped tuning cards and a fixed header:

- **Header:** Audio setup, Mixer, Phone speaker, Settings, Help and Hide to tray. **Settings → Appearance** contains all eight skins; Windows Sound and Save screenshot are also in Settings.
- **Playback:** EQ target, Refresh, Connect/Disconnect EQ, Signal check, bypass, live spectrum/source, limiter and routing status.
- **Equalizer / Sound tuning:** a larger spectrum/response graph, all 15 native EQ sliders, extra trim and preamp at left; tone, space effect, amount, balance and mono at right. The spectrum identifies the selected source on a separate line.
- **Profiles:** category and preset selection, Apply, Undo, Save profile, Delete and remembered-output controls together.

The desktop Phone Speaker window groups connection controls with a separate QR panel; Mixer has coordinated buttons, larger rows and the same Windows-session behavior. Newly opened windows use the selected appearance; reopen an existing separate window after changing appearance. Native WinForms TrackBars retain their existing input, live update, and double-click-to-reset behavior (with fewer visual ticks). The UI uses no new libraries or background workers. Default startup sizing is clamped to the working area when the minimum size fits; extreme DPI/small screens remain to be tested.

## Live spectrum source repair (introduced in 0.9.15)

Keep **Live spectrum** checked and choose **Auto source** next to it. When a phone receiver is streaming, the graph automatically shows the actual outgoing stereo PCM after all enabled direct phone DSP (EQ, effects, routing and limiter), not the unrelated EQ target. The visible readout becomes **Phone peak**. This uses the existing stream rather than opening a duplicate WASAPI capture client. When the last phone disconnects, Auto returns to the Windows default multimedia playback output; if no default is available, it uses the selected EQ endpoint.

Choose **EQ target** in the new spectrum-source selector to explicitly monitor the selected local endpoint, even while streaming to the phone. The selector does not change the EQ target, Windows routing, or phone capture device. The graph labels its source and distinguishes no capture packets from silence. The spectrum/peak measure digital PCM, not physical phone speaker output. Turning off Live spectrum stops analysis and discards any pending visualization blocks without interrupting phone playback.

## Phone sound effects and limiter (introduced in 0.9.14)

Echo, Hallway, Amphitheater, **Amount** and the existing **Apply limiter** control now also affect the direct phone stream. Use the main window controls as before. In Phone Speaker, leave **Apply main audio tuning to phone stream** checked and main EQ bypass off. The Phone Speaker window shows the currently selected effect and a separate phone-stream limiter reduction readout. The main-window native limiter meter still measures the local APO, not the phone stream.

The phone effects use managed versions of the existing SBAB ambience algorithms (dry signal plus stereo taps and room tails). The −1 dBFS stereo-linked sample limiter runs after EQ, sound effects, mono and balance; it applies immediate peak reduction and a 100 ms recovery. It is not an intersample/true-peak limiter, and the phone's own volume/speaker processing remains independent. No new DLL or audio service is needed for direct phone processing. The existing main-window effect/limiter controls still use the existing local add-on setup; the local APO path is unchanged. The desktop −24 dBFS meter check is not applied to the phone.

Test with music playing, select Echo and raise Amount; try the two room modes. Effects fade between modes, and nonzero amount adjustments preserve the delay history. If the Windows capture fully stops delivering samples, the stream's idle-silence fallback does not generate ambience tails until capture returns. To test limiter gain reduction, set the EQ flat, extra trim to 0, effect Off, balance centered, mono off, keep a comfortable phone volume, and play a suitable local test signal (the legacy optional Limiter_Test.wav is not part of the 1.0 ZIP). Toggle Apply limiter; the Phone Speaker reduction readout should register the loud pulses (roughly 0.9 dB with unity-gain capture). The receiver's PCM peak readouts should stay around −1 dBFS or below when limiting.

## Direct phone stream EQ (introduced in 0.9.13)

Phone Speaker optionally applies the main audio tuning to captured stereo PCM on the PC, before transmission. Start Phone Speaker normally; leave **Apply main audio tuning to phone stream** checked (the default). Keep the main EQ connected and **Bypass EQ** unchecked. Adjust settings from the main window during playback; changes are picked up automatically and may take the length of your playback buffer to reach the phone.

This processing uses the main window's current tuning even if the phone captures a different endpoint. It does not change Windows playback routing or require a new driver/DLL. If your particular capture already contains Equalizer APO processing, uncheck the new box for the original raw-stream behavior to avoid applying EQ twice. Main EQ bypass/disconnect also bypasses the additional phone processing. The lightweight shelf-based phone EQ approximates the graphic curve; it is not the exact Equalizer APO implementation. In 0.9.14 the sender also reproduces the ambience effects and sample-peak limiter. Final PCM16 samples retain the existing clipping bounds.

The phone page now shows the peak of each received stereo channel, before phone volume and speaker routing. This is especially useful if the phone's physical speakers sound similar. Use the built-in left, right and both speaker tests or your own quiet stereo test material (the older optional Phone_Channels_Test.wav is not shipped). Keep your media volume comfortable. With balance centered and mono off, the phone's received levels should alternate. On the final both-channel section, full left/right balance should make the opposite level show −∞ dBFS. With mono on and balance centered, both levels should match even on the left-only/right-only sections. Use extra trim −12 dB versus 0 dB for a clear level-change test.

## Channel balance and mono audio (introduced in 0.9.12)

A single row below the sound effects controls adjusts the selected EQ output.

- **Balance:** center is unchanged stereo (L 100%, R 100%). Move toward left or right to reduce the opposite channel, without boosting either side. Double-click the slider to center it.
- **Mono audio:** when checked, both channels receive the same 50/50 mix of the original left and right channels, then the balance is applied. Uncheck to restore stereo.
- For local playback, both controls require an active Equalizer APO stereo playback endpoint with SBAB connected and **Bypass EQ** unchecked. They are intentionally skipped for non-stereo layouts and signal/meter checks. They do not alter Windows' global accessibility mono setting or the separate per-app mixer's session levels.
- Settings apply live and survive a restart. Undo and **Remember for this output** include the channel controls. EQ presets/custom profiles only change the EQ curve, leaving balance and mono alone. Older configurations load centered with mono off.
- No new add-on, driver, service or capture stream is required.

## Audio Mixer (introduced in 0.9.11)

Click **Mixer** in the main header, or **Audio Mixer** in the tray menu. The separate, resizable window follows the Windows multimedia default playback device (not the independently selected EQ target). The master slider and mute control operate on that endpoint; the rows below control individual Windows audio sessions.

- Play sound in an app to create its audio session. Active and idle sessions appear automatically on the next refresh; expired sessions disappear. The Refresh button requests an immediate rescan.
- Adjust an app from 0–100% or use **Mute** / **Unmute**. Sliders represent stored Windows levels rather than amplification. Mute is independent of the set volume. Changes persist according to Windows audio-session policy; SBAB does not reset them on exit.
- Where possible, sessions from the same executable are grouped into a single row. Mixed volumes show a range and the slider represents their average; moving it sets all sessions in that row to the chosen level. **Mute all** handles a partially muted group. System sounds and shared/ambiguous sessions are kept separate to avoid changing unrelated apps.
- Changes from the native Windows volume mixer and media keys are read back automatically. Switching the default output changes the rows, without changing Windows routing. Closing the mixer (or hiding the main window to tray) stops its polling and releases its audio resources.
- Apps routed to another, non-default endpoint, exclusive-mode streams, and apps with no existing audio session may not appear. Browser tabs cannot necessarily be controlled individually. The mixer does not supply per-app EQ or virtual audio devices. Phone speaker streaming still captures the selected endpoint mix; hardware endpoint volume may not affect loopback audio depending on the hardware. Phone receiver volume remains independent.

The mixer uses Windows Core Audio and does not require a new driver, Equalizer APO, or elevation. It makes no automatic volume changes until you move a control. Optional test: run `Tests\TestMixer.cmd` to compile/run grouping and coalescing tests, or `Tests\TestMixer.cmd native` for an additional read-only native audio snapshot.

## Phone speaker

Use your Galaxy S25 Ultra (or a modern phone browser) as a PC audio receiver. No Android app, Equalizer APO, extra audio driver, account, or internet service is required for raw streaming. The Windows sender runs on demand as the current user.

1. Connect your phone and PC to the same trusted home network. The PC may be wired by Ethernet.
2. In Windows Sound, select an **active** playback output (for example, Realtek speakers or an HDMI display). Start some audio. The physical speaker itself need not work, but the Windows endpoint must be active. Avoid muting Windows initially; use the phone volume.
3. In SBAB, click **Phone speaker** in the header or tray menu. The separate window defaults to the Windows multimedia playback output. Choose the correct audio output and local network adapter. A Wi-Fi adapter is preferred when present; for a wired PC, select its Ethernet address. Do not choose VPN or virtual adapters.
4. Click **Start server**. If Windows Firewall asks, permit SBAB on **private networks only**. Firewall changes may require permission even though SBAB itself does not require elevation.
5. Scan the QR code in the **Scan to connect** panel with your S25 Ultra camera, then open the recognized link. Alternatively, copy or type the displayed **http://…** address including the port and randomized path in Chrome. A new QR code is generated for each server start and cleared when the server stops. If the browser attempts HTTPS, enter the full HTTP address and allow the local HTTP connection only on your trusted LAN.
6. Tap **Start listening** on the phone. Adjust its media volume or the receiver slider. Keep the phone browser visible and the screen awake. Start with Smooth (300 ms). Try Stable (600 ms) or Maximum (1000 ms) if audio breaks up; try Low latency (120 ms) for video. Changing modes re-buffers the stream. These are playback buffer targets, not measured end-to-end delay.
7. Click **X** on the Phone speaker card to hide it without interrupting an active server. Click **Phone speaker** in the header or tray to restore the same session. To end sharing, click **Stop server** in the card, **Stop phone server** from the tray, or exit SBAB. The phone Stop button disconnects the receiver without shutting the Windows listener. The sleep timer still applies when the PC card is hidden.

**First-preview limitations:** 16-bit stereo PCM, common source rates from 8–96 kHz (48 kHz recommended). Use Windows speaker configuration Stereo, not 5.1/7.1. Phone playback mirrors the selected Windows endpoint; it does not create a new Windows sound device or automatically mute/reroute the original endpoint. EQ/effect capture placement depends on the original device and audio path. Protected content and exclusive-mode audio may not be captured. Latency varies with Windows, Wi-Fi and phone buffering, so this is not a guaranteed lip-sync or gaming solution. Phone browser screen-off/background playback is not guaranteed. USB tethering via a local IPv4 interface may work but is not tested.

**Privacy:** the random URL is valid only for the server session. It grants access to the stream, so do not share it publicly. The listener binds only to the selected private IPv4 address and checks the same subnet. It supports up to six simultaneous active receivers; audio and the link are not encrypted. Do not expose the port via router forwarding or use untrusted Wi-Fi. Nothing is recorded to disk or uploaded.

**0.9.9 buffering:** each sender can hold up to 1000 ms of PCM during network stalls (not a mandatory delay). The phone preserves normal network bursts, pre-fills its selected buffer, maintains a continuous Web Audio timeline, and automatically re-buffers if starved. The Windows status shows sender queue depth/peak, discarded 20 ms blocks and slow socket writes (40 ms or longer). The phone shows estimated buffered audio, underruns and receiver overflow drops. TCP retransmits network packet loss; these are audio-buffer events, not network packet-loss counters. The larger buffers trade potential latency for continuity.

**Troubleshooting:** if the page will not load, confirm both devices are on the same LAN, the PC network profile is Private, and firewall access is limited to private networks. Guest networks and AP/client isolation may block connections. Stop the server, then close/reopen the phone speaker window if the network adapter changes, or choose the desired active audio output and start again. If the page loads but no audio plays, verify that Windows is sending audio to the chosen endpoint and that the device is configured for stereo at 48 kHz; raise phone volume. After tapping Stop, allow a second for the receiver socket to close before restarting. In Auto source mode Live spectrum reuses outgoing phone PCM without duplicate capture; disable Live spectrum to avoid FFT analysis altogether.

## Choose a skin

Use **Settings → Appearance** at the upper right to switch between **Graphite**, **Gold Amber**, **Red**, **Chrome Cyan**, **Chrome Magenta**, **Chrome Lime**, **Slate** and **Warm Stone**. Graphite is the default. SBAB remembers your choice. The status at the top right of **Playback** shows whether processing is on or bypassed, and **Profiles** shows the applied curve for the selected output.

## Windows tray

Click **Hide to tray** in the header to keep SBAB running with its window hidden. Double-click the waveform icon to bring the window back. If Windows hides the icon, look under the arrow beside the clock.

Right-click the icon to see the current EQ output, toggle **Bypass EQ**, or apply a preset under **Favorite presets**. Use **Choose favorites** to pin or unpin built-in presets and custom profiles. SBAB remembers your choices. Tray tuning changes can be undone from the main window.

Use **Exit SB Audio Buff** or close the main window to quit the app. Applied Equalizer APO settings continue to affect playback after SBAB exits.

## Undo and reset

Click **Undo** next to **Apply**, or press **Ctrl+Z**, to restore the previous applied tuning for the current output. Undo covers presets, EQ bands, tone controls, extra trim, bypass, limiter, effects, balance, and mono changes. Double-click an EQ or tone slider to reset it to **0 dB**. A mouse drag counts as one edit even when the live EQ updates during the drag.

Undo is available for the current listening session. Switching outputs or restarting SBAB clears the history. Your saved profiles and remembered output settings are stored separately.

## Audio setup

Open **Audio setup** to see the Equalizer APO configuration, selected EQ target, Windows default output, and optional limiter. You can choose an EQ target, open **Device Selector**, connect EQ, and run Signal check and apply the limiter from this panel. Click **Recheck** after installing Equalizer APO, pairing a device, or adding the plug-in.

1. Pair your soundbar and choose its playback entry in **Windows Sound**. If Windows lists separate Stereo and Hands-Free outputs, use Stereo.
2. Open **Device Selector** and enable the playback endpoint in Equalizer APO. Restart if prompted. Back in SBAB, choose that output and use **Connect EQ**.
3. Play audio and run **Signal check** to compare flat and −12 dB. A clear volume change confirms the settings are affecting playback. Closing the check restores the previous EQ and bypass.

The setup panel shows when configuration is available and EQ is connected. Audio still needs to pass through the selected endpoint for the check to work.

## Use sound effects

Keep **Effects_Addon/SBABSpace.dll** in the **VSTPlugins** folder of your x64 Equalizer APO installation. Build and copy **SBABSpace19.dll** alongside it for the new modes (see above). The **Setup** button in Sound effects shows the path. In SBAB, open **Audio setup** and click **Recheck** after copying.

Choose **Echo** for distinct repeats, **Hallway** for quick reflections, **Amphitheater** for broader decay, **Concert Hall** for spacious ambience, **Studio Room** for subtle ambience, **Cathedral** for a long reverb tail or **Stereo Width** for widening. Adjust **Amount** while audio plays. The effect sits after EQ and before the optional limiter. Select **Off** to remove ambience, or use **Bypass EQ** to bypass the whole SBAB audio chain. Undo and remembered output settings include the effect and its amount.

**Soundbar Presence** keeps the original soundbar EQ curve under its new name. Existing favorites for that preset carry over.

## Apply the limiter

With EQ connected, click **Apply limiter** in the main window or in **Audio setup**. The limiter uses its normal **−1 dBFS** sample ceiling. The button becomes **Disable limiter**. Apply limiter also clears Bypass EQ so that playback passes through EQ and the limiter. The gain-reduction bar spans **0–24 dB**. A live reading of **0.0 dB** means the limiter is connected and the audio is below the ceiling.

With audio playing, **Audio setup → Check meter** runs an eight-second check using the −24 dBFS test ceiling. Read the live value and the recorded peak in the setup panel. Stopping the check, closing the panel, or waiting for it to finish restores the previous settings. A live **0.0 dB** during normal playback is expected when the signal is below −1 dBFS.

If the add-on is missing, copy **Limiter_Addon/SBABLimiter08.dll** to Equalizer APO's **VSTPlugins** folder. **Audio setup** shows the exact path and can open both folders. Click **Recheck** after copying.

## Remember an output

1. Play audio through your soundbar and select it in SBAB. With EQ connected, apply **Fuller Soundbar** or set your own curve.
2. Click **Remember for this output**. SBAB saves a snapshot of the EQ bands, tone controls, trim, limiter, and bypass state for this Windows endpoint. The Profiles card shows the selected device and tuning status.
3. With SBAB open, power-cycle the soundbar or switch the Windows default output away and back. When the soundbar returns as the default playback output, SBAB selects it and restores its saved tuning. Outputs without saved tuning do not trigger an EQ change.

Changes made after remembering a device are active immediately. Click **Remember for this output** again to update its saved tuning. **Forget** disables recall for that device and leaves its current EQ in place.

Recall watches the Windows default multimedia playback device while SBAB is running. It also checks the default at launch if EQ is connected. Windows continues to control routing, including any individual app output assignments. Each remembered output still needs Equalizer APO enabled in Device Selector. A new endpoint created by re-pairing needs its own saved tuning.

## Watch the audio

1. Play a track in your browser or Media Player. Keep **Live spectrum** checked.
2. Choose **Auto source** (default) to monitor the active phone stream, if connected, otherwise Windows' default multimedia output. Choose **EQ target** to monitor a particular local output selected at the top instead. Windows must actually route playback to that endpoint.
3. Watch the spectrum source and peak meter. **Phone peak** shows digital PCM written by the sender, including its direct processing. **Loopback peak** measures the actual Windows loopback stream; the exact point in that audio chain can vary by device. The EQ curve represents the configured gains before the preamp, on a separate scale.
4. Compare a familiar track while changing EQ, balance, mono, effects or limiter. When direct phone tuning is active, the phone spectrum reflects those changes. On a local output the spectrum and meter remain active during EQ bypass. If the endpoint disappears, the monitor follows the current Windows default in Auto mode; refresh/select it again for manual EQ target mode.

If no trace appears, look at the displayed source. **No loopback packets** means the selected Windows output has not supplied capture frames; **Silent** means frames are arriving but no measurable signal is present. App-specific routing or exclusive-mode playback can require selecting a different endpoint. The phone source follows the sender's digital PCM, which can precede playback on the phone by its buffer latency.

The spectrum works independently of Equalizer APO; local EQ processing still requires it. SBAB analyzes playback in memory while the monitor is enabled and writes no recording.

## Tune and compare

- **Bass** adjusts weight below 180 Hz. **Warmth** changes body around 250–500 Hz. **Vocal Clarity** adjusts presence around 2–4 kHz. **Treble** shapes brightness above roughly 6 kHz.
- Adjust the 15 EQ bands individually. The curve shows the combined EQ bands and tone controls before preamp. Extra trim lowers the output further. Automatic headroom subtracts the peak boost of the combined curve.
- Choose a category and preset, then click **Apply** to apply it and enable EQ. **Bypass EQ** compares with your existing audio path.
- **Music** offers Music and Softer Treble. **Movies & Voice** offers Movie, Clear Dialogue, and Late Night. **Gaming** offers Gaming and Game Clarity. **Soundbar** offers Soundbar Presence, Fuller Soundbar, and Less Boom. **All presets** also includes Flat, which resets EQ and trim.
- **Late Night** is a tonal preset that reduces bass and lifts dialogue presence. It applies no dynamic compression.
- **Save profile** stores the bands, tones, and extra trim under a name. You can apply it to the currently selected output. The profile leaves device selection and bypass state out of the saved tuning.
- **Settings → Save screenshot** saves the SBAB window to a PNG.
- **Disconnect EQ** removes the SBAB section from Equalizer APO's configuration. Equalizer APO and any separate effects remain installed.

SBAB settings stay active after the app closes. The preview uses shared-mode Windows playback through Equalizer APO. The source builds an unsigned portable .NET Framework executable on Windows. Source and a Windows rebuild script are under `Source`.

If SBAB is unavailable and you need to remove its effects, use Equalizer APO's editor or an elevated text editor. Remove the lines from `# SBAB preview v7` through `# End SBAB preview`, inclusive, and save the file. Other managed blocks use `v1` through `v6` in the opening line. Leave the rest of the existing Equalizer APO config in place.
