# 1.0.0 release-builder compiler discovery repair

- Publisher reported zig.exe was not found on Windows. Auto mode now uses Zig if available, otherwise locates Visual Studio C++ x64 tools via vswhere or an existing x64 developer environment. -NativeCompiler MSVC and -NativeCompiler Zig allow explicit selection.
- Build_Native_MSVC.cmd compiles all three x64 plug-ins using the corresponding source and static C runtime; limiter links advapi32. The release builder checks the x64 DLL PE headers and records the selected native compiler.
- PASS: standalone source inventory/ZIP round trip and static build paths, About layout, effects wiring, legal notices, and release features checks (five checks rerun). Application source, DSP and other native implementation files are byte-identical to the tested 1.0.0 source.
- Actual MSVC and Windows PowerShell execution require the publisher's Windows build machine; no Windows binary or signature was produced here.

# 1.0.0 validation — standalone release preparation

- PASS: all 18 Python source/reference checks (including the new explicit source inventory, release version, privacy URL and source-ZIP round-trip test), 4 JavaScript simulations, 3 C++ reference harnesses built/run with UBSan: 25 automated checks. Browser harness syntax also passed.
- The 0.9.35 audio/DSP, receiver, remote controls and native plug-in implementation are byte-identical. Changed executable source only in assembly metadata, manifest version, About text, version/screenshot label and portable setup messages. The internal mutex, setting locations and APO markers are preserved.
- The full release builder is included with a strict source allowlist, clean native and managed build, verified archive inventories, explicit signing option and SHA-256 checksums. Windows PowerShell/SignTool/Zig and Windows .NET Framework compiler are not available here, so the builder has not been executed against actual Windows binaries.
- The posted privacy policy URL was supplied by the publisher; anonymous access could not be independently verified. Confirm it before publishing.
- Build Build_Release.cmd on Windows, extract the unsigned test package, run the native WinForms/WASAPI/phone acceptance checks in FINAL_AUDIT.md, then verify the final signed package. No signed executable or public release is claimed.

# 0.9.35 validation — approved GPL-2.0-or-later license

- PASS: 17 Python source/reference checks, 4 Node JavaScript simulation tests, 3 C++ reference harnesses compiled with UBSan (24 total); browser harness syntax checked. Legal-notice checks rerun after final privacy wording.
- Publisher approved GPL-2.0-or-later; root LICENSE is the unmodified GPL text, LICENSE_NOTICE.txt states the version 2-or-later grant, and About and Help identify the finalized license. The privacy/support contact points to the SB SSD Temps forum, subject to confirmation that the thread and private contact are accessible.
- No audio, DSP, phone receiver or networking behavior changed. The portable-release workflow is documented in RELEASE_CHECKLIST.md; no executable is signed or published here.
- Windows compilation and runtime acceptance remain pending. Validate the new version (0.9.35.0), then promote to 1.0 only after tests, provenance and signing/release checks.

# 0.9.34 validation — legal and privacy documentation

- PASS: 17 Python source/reference checks, 4 JavaScript simulation tests, 3 C++ reference harnesses compiled and run with UBSan (24 total); browser harness syntax also checked.
- The new legal-notice test checks exact GPL text and existing attribution, five canonical resources in both build commands, Help topic and About wiring, privacy/warranty coverage and explicit license status. This is not a legal compliance certification.
- Audio, DSP, network, remote controls and native add-on source remain unchanged from 0.9.33. No new service, tracking, consent prompt or background activity.
- Windows compilation, actual UI/layout, WASAPI and phone hardware checks remain pending. Build Source\Build.cmd, verify 0.9.34.0, run Tests\TestUi.cmd and check the 19 offline topics, About and existing features. Complete the release checklist in FINAL_AUDIT.md.
- At the time of 0.9.34, the application-wide license choice and other release gates were unresolved; the license has since been approved in 0.9.35.

# 0.9.33 validation — phone card layout and Help

- PASS: all 16 Python checks, 4 Node mock/simulation tests and 3 C++ reference harnesses with UBSan rerun; browser harness Python syntax checked.
- Revised nominal layout budgets check the independent docked header, footer and body; default, minimum and taller sizes; the QR panel, status space, and 14 offline Help topics with explicit coverage of the five newer phone features.
- Windows TestUi.cmd now checks the actual shown phone header/body/footer for overlap, caption geometry/ink, all skins, default/minimum/taller sizes and running/idle states. It verifies the three new embedded help topics and still exercises Connected devices and background listener lifecycle.
- Actual Windows compilation, visual layout and DPI scaling are pending; none of the Linux checks substitutes for this. Rebuild Source\Build.cmd and verify 0.9.33.0. The existing 1.0 acceptance checklist in FINAL_AUDIT.md is unchanged apart from the current version/layout repair.

# 0.9.32 validation — release polish and final source audit

- PASS: all 16 Python checks, all 4 Node mock/simulation tests, all 3 C++ reference harnesses with UBSan. Browser harness syntax checked; actual Chromium executable unavailable. Windows compiler, native COM/WASAPI, WinForms, hardware and resource measurements pending.
- New Tests/test_reconnect.js executes the actual receiver JavaScript against deterministic mock transport/timers/storage and validates preferences, recovery, role, network quality, kick, explicit stop, capped retries and stalled stream detection. TestRemote.cmd and TestUi.cmd include additional managed cases (Windows execution pending).
- See FINAL_AUDIT.md for reviewed areas, limitations, full Windows acceptance checklist and 1.0 release gates. Run Source\Build.cmd (0.9.32.0), then TestRemote.cmd and TestUi.cmd first. Do not treat source checks as native runtime validation.

# 0.9.31 validation — synchronized playback

- All Python source/reference checks, both existing JavaScript regressions, the new synchronization simulation, and all three C++ effect references with UBSan passed. The real Chromium harness was updated but its executable is unavailable here.
- Added managed timeline and shared timed-block cases to TestRemote.cmd (Windows execution pending). All 0.9.30 fanout, role and controller ownership rules are unchanged.
- Embedded JavaScript tests cover timed wire framing, independent buffering, remote controls and a 100-second two-device model with different audio clocks (+350/-380 ppm), 35/95 ms output delay, simulated Wi-Fi jitter, an idle timestamp gap and one isolated one-second network stall. The modeled p99/worst matched-block output skew was 1.64 ms with symmetric probe RTTs and accurately modeled output delays. This is not a real acoustic measurement and is not a performance guarantee.
- Windows acceptance: close older build, compile Source\Build.cmd, run Tests\TestRemote.cmd and TestPhoneDsp.cmd. Open two or more browsers, choose Synchronized · 600 ms on each, listen together for several minutes. Compare a quiet click/tone or music; check late join, stop/reconnect, silence/resume, Wi-Fi stalls, mixed independent modes, manual delay adjustment, remote control, EQ/FX/limiter/spectrum and diagnostics. Verify status, CPU and drops. Use a trusted LAN. Browser/OS/hardware timing may differ; actual Windows and device testing pending.

# 0.9.30 validation — six shared receivers

- Added actual managed fanout, slot, token, queue isolation, ownership handoff, broker revocation, and shutdown cases to **TestRemote.cmd**. Windows .NET Framework build/execution is pending.
- All Python source/reference checks, embedded receiver/remote JavaScript mock tests, and all three native C++ effect reference tests with UBSan passed. The real Chromium harness was updated but could not be run here. Browser hardware playback and actual Windows WASAPI/socket/CPU validation are pending.

Windows acceptance:
1. Close older SBAB and build Source\Build.cmd. Open version 0.9.30.0; run Tests\TestRemote.cmd and Tests\TestPhoneDsp.cmd.
2. Start PC audio, enable remote control, scan one QR on device A, tap Start listening. Join B through the same QR. Verify 2/6, both audio streams, independent gain and buffer, A remote works, B remote reports listening only. Turn remote permission off/on and confirm B stays read-only.
3. Stop A only. Verify B keeps playing and becomes controller after opening/refreshing its remote panel. Reconnect A and confirm it joins as a listener. Hide PC card, check spectrum and latency on the current controller, then reopen.
4. Join up to six browsers/devices, including tabs on the same IP if needed. Seventh must reject, and a released slot must become available. Allow a moment for TCP close detection. Verify no dropped blocks on healthy receivers when one stalls; watch CPU and network usage. No guarantee of synchronized audio.
5. Confirm controller Stop PC server, tray stop, sleep timeout, capture endpoint removal/reconnect and app exit close all streams; new server resets permissions/tokens.

# 0.9.29 validation — phone remote control

- PASS: 13 Python source/reference checks, actual embedded receiver JS regression, actual embedded remote JS with mocked DOM/HTTP, and three native C++ reference harnesses with GCC undefined-behavior detection. No actual Windows audio/COM or remote command execution was performed here.
- Browser test scripts Tests/test_receiver.py and Tests/test_remote_browser.py are included. The existing real Chromium test could not launch: the Chromium wrapper exists but its binary is missing in the workspace. The new full browser test is included for use on a system with Chromium and Playwright. Native C# compiler and WinForms are unavailable, so Windows build, TestRemote.cmd, TestUi.cmd and actual phone controls/Origin headers remain pending.
- Tests/TestRemote.cmd: actual C# allowlist ranges, same-origin/Host/marker/content-length and body limits, duplicate/invalid headers, opt-in, single-ticket admission, revocation, ignored expired commands, JSON escaping and native INPUT layout without sending media keys. TestUi.cmd also verifies PC remote permission default off, enable/revoke, retention while hidden and listener disposal.
- Capture, PCM queue/transport scheduling, DSP algorithms, native add-ons and local EQ writer are unchanged. Only the listener HTTP dispatch, the optional remote control plane, phone browser UI/meters, and the master-only worker factory changed.

## Windows acceptance
1. Close older SBAB, compile Source/Build.cmd, run 0.9.29.0. Run Tests/TestRemote.cmd and optionally TestUi.cmd. Start a server with remote unchecked. Scan the URL; the audio receiver should function, but remote panel should report disabled. 
2. Tick Allow phone remote control. Expand PC remote control on the phone. Check state loads, meters, PC volume/mute separate from receiver level, media keys in a supported player, presets/bypass/effect and amount. Verify the PC controls, saved EQ, Undo and phone sound match. Check raw mode and disconnected EQ/master or missing effect add-ons. Use a comfortable volume.
3. Close the PC Phone speaker card with X while sharing. Verify music and remote commands, reopening the same QR, and hide to tray. Revoke permission from the tray; playback stays active and commands are refused. Reenable only deliberately.
4. Test a sleep duration and expiry while hidden, then confirm Stop PC server on the phone and verify old URL invalid. New server starts with permission off. Exit SBAB while active and confirm the listener terminates. Switch Windows default outputs and test master readback; verify CPU/memory with remote panel open vs closed (idle master worker should stop within ~15 seconds); check PC and phone UI at normal scaling.
5. Verify on trusted LAN only. Do not expose the port. No phone background/screen-off change is claimed.

---

# 0.9.28 validation — background phone and About

- PASS: all twelve Python source/reference checks (new background lifecycle wiring included), actual embedded receiver JavaScript regression and three native C++ reference harnesses with GCC undefined-behavior detection.
- All capture, DSP, server/socket/peer policy, receiver, native add-on source and binaries remain byte-identical to 0.9.27. No additional poll, server instance or capture worker is introduced by the background card.
- Included updated Tests/TestUi.cmd: native About caption/bounds/actions in all eight skins; actual local-only listener with injected fake endpoint, X hide/reopen, same URL/QR, hidden timer/tuning, tray stop action, owner exit and idle-card disposal. The existing LAN policy rejects loopback audio requests; the test does not activate audio capture. Windows compiler/WinForms are unavailable here; the native test, Windows build and real phone playback remain pending.
- Windows acceptance: close all older SBAB instances, extract and build Source/Build.cmd; confirm 0.9.28 in the title/About. Check both About captions and buttons. Play music on the phone and click X on the PC Phone speaker card. Confirm uninterrupted music, EQ changes/FX, Auto live spectrum and phone diagnostics; reopen and verify same QR/address and counters. Hide to tray and use Stop phone server while streaming. Repeat with one-minute sleep while hidden; verify the old QR/URL becomes invalid and the tray indicator clears. Finally, close SBAB with a hidden active phone server and confirm it disconnects. Use the trusted private network only; phone browser screen-off behavior is unchanged.

---

# 0.9.27 validation — About layout repair

- PASS: eleven Python source/reference tests (including the new About-footer sizing and wiring test), actual embedded receiver JavaScript regression, and three native C++ reference harnesses with GCC undefined-behavior detection.
- The About dialog now has a separately docked footer, explicit button sizes, a larger default window and 11-point text; the existing skin colors, project URL and Close/Escape behavior are retained. The audio engine, phone receiver and add-on source/binaries are byte-identical to 0.9.26.
- Updated Tests/TestUi.cmd native UI smoke test checks the About dialog at its default and minimum sizes, in all eight skins, with pixel-caption, bounds, color, and action checks (project launch simulated). Windows compiler/WinForms are unavailable here, so the actual Windows build and native visual checks remain pending.
- Windows acceptance: build Source/Build.cmd, confirm 0.9.27.0, open Settings > About SB Audio Buff, verify both captions are fully visible, click the project link and Close, reopen and press Escape. Check the normal display scaling and 125%/150% if available.

---

# 0.9.26 validation — stability preview

- PASS: all ten Python source/reference checks and actual embedded receiver Node regression. PASS: all three native C++ effect/limiter reference harnesses with GCC UBSan. Audio DSP, receiver, native add-on code/binaries remain unchanged.
- Included Windows Tests/TestStability.cmd for actual managed checks of config snapshots/failed restore, external-edit guard, lease isolation, fake blocked mixer, bounded endpoint events and spectrum disposal. All other Windows test commands retained. Build and managed execution are pending Windows compiler and hardware.
- See STABILITY_AUDIT.md for detailed findings and residual risks.

## Focused Windows acceptance checklist

1. Compile Source/Build.cmd, confirm 0.9.26.0, run Tests/TestStability.cmd and other existing tests. Verify previous saved profiles and settings still load.
2. Close/reopen Nano, Mixer and diagnostics repeatedly (including while monitoring or running tests). Verify no steady growth in thread/handle count; a slow driver can cause a temporary busy message, then retry. Toggle spectrum off/on while phone streaming and after disconnect.
3. With EQ connected, run Signal check and Audio setup meter check and close normally or early; both restore previous settings. Test failed access only against a disposable copy/test setup, not a production config. UI and phone must not claim an unsaved EQ was applied. Recheck/restore after an interrupted check.
4. Disconnect/reconnect active capture and EQ outputs; check recovery with USB/HDMI/Bluetooth if available. Phone might need Start listening again after previous capture closes; allow a moment before retry. Rapidly stop/start server, close window, and test one-minute sleep expiry. No stale QR/URL or old receiver access.
5. Play music for at least 30–60 minutes and test presets, effects, limiter, balance/mono, mixer, A/B, diagnostics and hotkeys. Record CPU/memory/handles/threads during idle, playback and phone streaming. Repeat with spectrum disabled. Do not assume previously observed 0.2% applies to all PCs.
6. Complete cross-PC clean-install, startup/exit and DPI checks before signing or calling the build 1.0.

---

# 0.9.25 validation — Nano release preview

- PASS: all nine Python source/reference checks (diagnostics, effects wiring, Nano/final touches, phone DSP, QR, release features, skin contrast, spectrum and UI layout) plus the actual embedded receiver JavaScript regression test, including 60-second jitter, reconnect, EOF and buffer scheduling.
- Byte comparison to the user-validated 0.9.24 verifies unchanged audio capture/render, EQ configuration format/DSP, limiter, effects, phones' browser/stream server, QR, spectrum, signal diagnostics, full mixer engine/model/window, hotkeys, profile persistence and add-on source/binaries. The mixer native class only adds a master-only path for Nano.
- Included Windows Tests/TestNanoFeatures.cmd: A/B deep-copy and device-scope checks, preservation of non-EQ flags, neutral reset/undo, startup quoting and path-state tests (no registry writes). Tests/TestUi.cmd adds fake-master volume snapshot, mute command, preset, bypass, pin, full-app and offline-control checks. These managed tests, native WinForms rendering and Source/Build.cmd are NOT executed here because the Windows compiler/audio/UI environment is unavailable.

## Windows acceptance checklist

1. Close 0.9.24, extract 0.9.25, run Source/Build.cmd and confirm 0.9.25.0. Optionally run Tests/TestNanoFeatures.cmd, Tests/TestUi.cmd and Tests/TestReleaseFeatures.cmd. Confirm previous profiles, settings, phone controls and diagnostics are intact.
2. Settings or right-click tray > Nano Audio. Verify latest default-output volume/mute follows Windows and the Mixer, including when changed externally with a hotkey. Test preset selection/Apply and Bypass EQ/Enable EQ against the connected target; check sound on local output and on the processed phone stream. Verify Pin and Open full app, Hide to tray leaves Nano visible, and closing Nano or exiting the app stops its worker. Change the Windows default output while open; master follows the default and EQ target stays separate.
3. A/B: capture A, edit EQ bands/tones/trim, capture B. Apply A, B and Switch A/B repeatedly. Check Undo, bypass state, limiter/effects and channel balance unchanged, and the comparison through the phone after buffering. A different EQ output must not receive the old slots. Closing/restarting the app clears the pair.
4. Restore defaults: use a non-flat EQ with effects and channel controls, confirm reset for current output. Verify flat/bypassed state, effects/limiter off, centered channels and mono off. Verify saved profiles, remembered output snapshots, Windows master volume and appearance are unchanged. Undo restores previous changed tuning.
5. Startup: with app closed, launch SBAB.exe --tray (no registry changes). Confirm tray icon without full window, Nano or phone server; restore full window. In a stable folder, enable Start with Windows (tray), sign out/in, verify launch and no second instance, disable and sign out/in once more to verify off. Windows may suppress startup entries via its own settings. An old path is explicitly updateable/removable in the same menu; no silent path rewrite.
6. About: verify version and readable notices, close, review offline Help. Recheck at Windows display scaling and alternate skins. Leave website/final licensing to the release preparation phase.

Complete these before freezing features and moving to the 1.0 packaging/compatibility phase.

---

# 0.9.24 validation — feature-complete preview

- PASS: all eight Python source/reference checks (diagnostics, expanded effects wiring, phone DSP, QR, skins, spectrum, UI layout, release features) and the actual embedded receiver JavaScript test in Node, including 60-second jitter, buffering, EOF and reconnect simulations.
- Byte comparison to 0.9.23: existing EQ/DSP, capture/render implementation, signal statistics, phone PCM queue, receiver HTML/JS, QR, mixer engine/window/model, skins and native add-on code and binaries are unchanged. The mixer native file adds only an on-demand master hotkey operation; the phone server adds recovery and shutdown control around existing audio processing.
- Included: Tests/TestReleaseFeatures.cmd for managed profile merge/validation/rollback, exact-device recovery, injected hotkey conflict/handle lifecycle, deterministic sleep-deadline boundaries and diagnostic formatting. TestUi.cmd checks the new report button at minimum size. These tests and Source/Build.cmd have NOT executed here: Windows C# compiler, WinForms rendering and audio hardware are unavailable.

## Windows acceptance checklist

1. Extract and compile with Source/Build.cmd. Verify 0.9.24.0. Run Tests/TestReleaseFeatures.cmd and Tests/TestUi.cmd if desired. Existing profiles/tuning should survive the update.
2. Settings > Profile import / export: export profiles; reimport the identical backup (skip all, no duplicates). Add a test profile to a separate backup and import; verify new profile and no automatic tuning application. Malformed backup must not alter saved profiles.
3. Settings > Global hotkeys: enable, hide main window, verify Ctrl+Alt+Shift+Up/Down adjusts Windows default master volume, M toggles mute and P cycles current preset category. Verify disable and restart. Phone receiver volume is separate; default endpoint may differ from capture target. Do not assume P changes an unattached EQ target.
4. With a USB/HDMI endpoint selected as the main EQ target and phone capture, disconnect it. Check offline status, retained selection and QR address; reconnect the same endpoint and tap Start listening on phone. If Windows creates a new endpoint, explicitly select it. Confirm no unintended default-output changes and start a new diagnostic measurement; already-enabled remembered-device auto recall may follow the Windows default as before.
5. Phone speaker: select 1 minute, start server/listening and wait for expiry. Verify URL/QR clear, server stops and the existing page cannot reconnect; any buffered audio can finish briefly. Start again, rearm a 1-minute timer before expiry and verify no early stop; Off cancels it. Manual Stop/close must still stop server immediately. Default Off.
6. Audio diagnostics: export before measuring, after reading Windows latency and while/after monitoring; check unavailable readings, peak hold/count, and fresh phone RTT report. Output display names may be personal; no recorded audio, phone URL or token. Recheck speaker tests, spectrum, limiter/effects and phone buffering on a comfortable-volume playback session.

After these pass, feature-freeze for 1.0 and focus on clean-install/upgrade, compatibility and extended-session testing.

---

# 0.9.23 validation — signal diagnostics

- PASS: `Tests/verify_diagnostics.py` validates diagnostic wiring, bounded monitor lifetime, post-successful-write phone tap, reset/generation checking, adjustable frequency/Nyquist guards, numerical reference tone level/fade/frequency, and nominal window/card budgets. This is source/reference verification rather than execution of the managed implementation.
- PASS: UI/Help wiring/layout, appearance contrast, effect wiring, phone DSP reference, FFT reference and actual embedded receiver JS jitter, buffering, stereo peaks and latency regressions. Byte comparison confirms the original capture/PCM queue routines, phone browser, stream DSP, EQ configuration, mixer, QR, skins and native add-on sources/binaries are unchanged.
- Included Windows `Tests\TestDiagnostics.cmd`: actual managed checks for 20–20,000 Hz test tones, frequency validation, channel isolation, PCM/float precision at the rails, peak hold, reset/stop, silent/no-packet handling, post-DSP emitted phone PCM with and without limiter, and connection-scoped tap isolation. `Tests\TestUi.cmd` adds native control bounds and simulated phone-monitor start, clip warning, reset, stop and disconnect checks without playing audio. Windows C# compiler and WinForms are unavailable in this environment; these managed tests and the application build are pending.
- Windows acceptance: compile Source\Build.cmd, open Settings → Audio diagnostics. Choose Windows output and Start monitor; play familiar audio at a comfortable volume, verify live peak fluctuations, held maximum, Reset hold and Stop monitor. Try different frequencies (100/550/1000/8000 Hz) and Left/Right/Both/Stop. Connect the phone, select Phone stream, Start monitor, repeat tests and confirm tones use actual phone capture endpoint even if the diagnostic Windows output differs. Confirm PCM peak response to trim/balance/limiter, no unexpected drops and clean reset/stop/reconnect; monitor closes on window close. The clipping indicator is digital full-scale/over-range sample count, not a measurement of phone speaker distortion or true peak. Use synthetic test buffers rather than intentionally overdriving real speakers. Recheck the 0.9.22 WASAPI label and RTT readout.

---

# 0.9.22 validation — WASAPI readout fix

- PASS: diagnostics source/wiring, nominal layout and receiver regression checks. Updated Windows-only TestDiagnostics.cmd verifies positive, zero, negative and sub-display-resolution stream latency values and preservation of other device metrics. Actual C# execution/Windows build pending.
- Confirm on Windows by selecting the Realtek SPDIF output in Audio diagnostics and reading device/latency. The previously displayed 0.0 ms should now read Not reported by driver; engine period, exclusive minimum period and diagnostic buffer remain visible.
- No changes to the native render/capture implementation, DSP, limiter, effects, mixer, or phone networking.

---

# 0.9.21 validation — Audio diagnostics

- PASS: `node Tests/test_receiver.js` executes the actual embedded JavaScript with mocked DOM/Web Audio/network. Tests five timed probes, median/range, report payload, unknown output delay, refused probe and unchanged audio scheduler, plus existing PCM fragmentation, stereo peaks, 60-second jitter, buffering, overflow and reconnect regressions.
- PASS: `Tests/verify_diagnostics.py` checks source wiring/scoped bounded HTTP reports, no diagnostic timer, native render cancellation and nominal layout budget; independently evaluates the reference tone level, duration/fade at five sample rates. Does not execute the managed COM implementation.
- PASS: UI/Help layout checks, palette contrast, expanded-effect wiring, phone DSP, spectrum and QR reference regressions. Exact comparison confirms original stream/capture methods, all DSP, mixer, QR, palette and native add-on source/binaries unchanged.
- Included Windows `Tests\TestDiagnostics.cmd` (actual C# tone encoding, channel isolation, format/unit conversion, scoped report acceptance/invalidation); optional `Tests\TestDiagnostics.cmd native` queries the default endpoint without playing audio. The Windows C# compiler/WinForms/audio devices are unavailable here, so the native tests and app build have not run. The updated real-browser test `Tests/test_receiver.py` could not launch Chromium (executable absent); real phone browser verification is pending.
- Windows acceptance: build using `Source\Build.cmd` and confirm 0.9.21.0. Open Settings → Audio diagnostics; select each intended playback endpoint, read reported latency and verify reasonable format/period/buffer. At comfortable volume and centered balance, mono/effects off, try Left, Right, Both and Stop; verify device switching and closing mid-test. Then capture that output in Phone speaker, scan the URL, listen, tap Test phone latency and click Read phone result in the PC window. Verify RTT, buffer, estimated queued delay, fresh report on retest/change of buffer, expired report on reconnect/after 60 seconds, uninterrupted audio and no new dropouts. Verify the diagnostics card readability/skin at normal and minimum size. Acoustic latency is intentionally not measured.

---

# 0.9.20 validation — five new palettes

- PASS: `Tests/verify_skin_palettes.py` checks all eight unique names, stable default, distinct color roles, normal/muted/active caption color contrast and spectrum contrast. All new palettes exceed 5:1 for the checked text combinations.
- PASS: nominal UI layout, expanded effects source wiring and receiver regression checks. All audio engines, plug-in sources/binaries and existing style/rendering behavior are byte-identical to the user-validated 0.9.19.
- Included: Windows `Tests\TestUi.cmd` covers all eight skins, save/load preference round trips, limiter captions and Help skin propagation. Native compilation/rendering was not available here. On Windows, run Source\Build.cmd and verify 0.9.20.0, cycle Settings > Appearance, test limiter status, dropdowns, tray and Help, reopen Mixer/Phone speaker, and restart to check persistence. Native trackbar/checkbox colors remain Windows-managed. Existing SBABSpace19.dll installation is reusable.

---

# 0.9.19 validation — expanded effects

- PASS: `Tests/verify_expanded_effects.cpp` compiled and executed the actual native expanded VST entry point and processing callbacks at 8, 44.1, 48, 96, 192 and 384 kHz. Checked two-byte mode/amount chunks and invalid input rejection, exact first-reflection timing, distinct short/long tails, mid/side width mathematics at 0/25/100%, bounded full-scale noise in all modes, and arbitrary VST block boundaries. Also passed UBSan.
- PASS: `Tests/verify_legacy_effects.cpp` compares the expanded processor against the original source: all original mode outputs sample-identical at six rates and three amounts. The bundled legacy DLL is unchanged.
- PASS: `Tests/verify_expanded_effects_wiring.py` confirms parallel managed/native IDs, coefficients, wet mixes and width math, expanded-plugin routing and validation, dropdown, phone DSP and recall wiring. This is a source check, not managed DSP execution.
- PASS: prior native FX/limiter regression, JS receiver, Python EQ/QR/FFT and nominal UI layout checks rerun.
- Included: updated Windows-only `Tests\TestPhoneDsp.cmd` checks all new effects in the actual C# stream DSP at 8–96 kHz, reflections on the emitted PCM, width, bypass, mono, limiter and transitions. Updated `Tests\TestStereo.cmd` checks expanded config chunks and saved-output round trips without touching actual APO configuration. Neither managed test was run here because no Windows C# compiler is available.
- **Windows build/activation pending:** this workspace has no Windows C++ cross-toolchain, so the new SBABSpace19.dll is supplied as complete source with `Effects_Addon\Build.cmd`, not as a binary. The existing SBABSpace.dll remains bundled. The main Build.cmd attempts the optional new DLL build using VS C++ x64 or Zig. Copy SBABSpace19.dll next to the installed legacy DLL and recheck.
- Windows acceptance: select each of the four new modes at Amount 0%, 25%, 100% with main EQ connected. Verify local and phone audible changes (direct phone tuning enabled), verify status names and spectrum, mono, balance, bypass and limiter, save/recall and restart, verify the three classic effects, and check CPU/stream drops. The user confirmed the prior 0.9.18 limiter row rendering. Actual listening and APO/phone activation remain pending.

---

# 0.9.18 validation

- The user reproduced blank limiter captions after 0.9.17. The limiter state and save path work; compare 0.9.15 (flow layout) versus 0.9.16/0.9.17 (fixed table cells). Limiter configure/readout/meter methods are unchanged. The change restores the prior preferred-size flow pattern rather than making more global painting changes. Exact native rendering cause has not been reproduced in this Linux workspace.
- PASS: `Tests/verify_ui_layout.py` initially failed against the 0.9.17 fixed-cell row, then passed after the flow-row implementation. Original audio engines and Help contents are unchanged apart from the version label.
- Included updated Windows-only `Tests\TestUi.cmd`: builds a host using the same neighboring controls and limiter flow helper, checks bounds and actual button/readout caption pixels for both states and all skins, and tests click and Help functionality. Run it on the Windows desktop if needed. The test does not start audio or modify the EQ configuration.
- Pending Windows compilation/native rendering: build `Source\Build.cmd` and confirm 0.9.18.0; check both Apply/Disable limiter caption states and the status beside the thin meter. Test resize and hover plus Audio setup's limiter button. No native compiler/WinForms runtime is available here.

---

# 0.9.17 validation

- PASS: nominal main/phone/Help layout budgets, all original actions and slider wiring, separate limiter cells, explicit-caption rendering path, Help button and F1 wiring, all ten nonempty guide sections and embedded resource wiring in `Tests/verify_ui_layout.py`.
- PASS: receiver JS, Python phone DSP/QR/spectrum references, and C++ effect/limiter reference regressions rerun. Audio engines, configuration, session mixer, phone browser and stream handling are unchanged.
- Included: optional `Tests\TestUi.cmd` builds the full C# source with a separate smoke-test entry point. It draws both limiter captions in all three skins and enabled states, checks click behavior, and loads every embedded guide chapter. It does not start MainForm, capture audio, or write EQ/volume settings. Run on a Windows desktop. **Not run here:** Windows compiler/WinForms are unavailable in this Linux workspace.
- Windows acceptance: build normally with `Source\Build.cmd`. Confirm version 0.9.17.0. Apply/disable limiter, check the live status on the same output, disconnect/bypass/reconnect, and check the readable disabled Delete/Forget/limiter buttons. Try all three skins and default/minimum/maximized sizes at your usual DPI. Click Help or F1; select all topics, scroll and copy text, change skin with Help open, close/reopen, then hide to tray. Confirm playback, phone tuning and mixer behavior are unchanged. Actual caption rendering and Windows compilation remain unverified here.

---

# 0.9.16 validation

- PASS: `Tests/verify_ui_layout.py` checks nominal layout budgets at 1140×820 client and 1020×780 window minimum, and at preferred/minimum phone size. It verifies retained action and slider wiring; it is not a native Windows UI render/DPI test. At nominal default size the spectrum has about 202 logical pixels height versus the former 132-pixel row (minus margins).
- PASS: existing receiver Node, shelf/FFT numerical reference, QR matrix, native effect/limiter reference tests rerun. All DSP, loopback, sender/server, QR, browser, mixer engine, presets and APO configuration source files are byte-identical to 0.9.15.
- Windows build and visual validation **pending**: this Linux workspace lacks the Windows/.NET Framework compiler. Build via `Source\Build.cmd` and confirm 0.9.16.0. At 100% and your usual DPI scaling, check default size, minimum size and maximized mode; check the long device/status labels, full gain values, all 15 bands, tone sliders, limiter readout, preset descriptions, and QR panel. Check all three skins and the Settings menu, screenshot and tray actions. Exercise bypass, connected and disconnected controls, live slider changes/reset/undo, profile save/apply/recall, mixer master/session controls, phone start/scan/stop/processing and auto spectrum. Reopen the phone/mixer after changing skin. Very small screens/high DPI beyond the minimum layout size may require maximizing or lowering scaling.

---

# 0.9.15 validation

- PASS: NumPy reference comparison for PCM16 stereo decode and existing FFT/bin mapping at 8/44.1/48/96 kHz (`Tests/verify_spectrum_reference.py`). This is a numerical port/reference test, not execution of C#.
- PASS: existing Node receiver (jitter, buffering, reconnect, channel peaks), EQ reference, QR matrix and original native FX/limiter reference regressions.
- Included `Tests\TestSpectrum.cmd`: builds actual analyzer, bounded tap, source-routing and asynchronous monitor tests, exercises both stereo channels, 1/2 kHz signals, peaks, source reconnect, stale-frame cleanup and monitor disable. Updated `Tests\TestPhoneDsp.cmd` for the added tap source. **Not run here:** Windows C# compiler unavailable.
- Windows acceptance: build `Source\Build.cmd` (0.9.15.0); run `Tests\TestSpectrum.cmd` and `Tests\TestPhoneDsp.cmd`; enable Live spectrum with Auto source. With PC playback before phone connection, verify Windows default spectrum. Start the phone receiver (even with a different EQ target), verify Phone stream spectrum/Phone peak, and adjust main EQ/trim/mono/FX while streaming. Pause audio, verify silence/no-packets status, resume, confirm live graph. Stop or close phone sender and verify return to Windows default; toggle EQ target mode, switch default output, and toggle Live spectrum off/on. Check stream continuity/dropped blocks, limiter meter and mixer. Windows UI layout, live capture and actual performance are pending.

---

# 0.9.14 validation

- PASS: compiled and ran the original native effect/limiter header reference harness `Tests/verify_phone_fx_reference.cpp` at 8/44.1/48/96 kHz. Verified echo/reflection timings, stable room impulse tails, linked limiter ceiling and recovery. This validates the reference algorithm, not execution of the managed port.
- PASS: Node receiver regression, Python EQ reference and QR matrix regression rerun; PCM format, buffering, QR, receiver, capture, local APO configuration, mixer, and native add-ons unchanged.
- Expanded `Tests\TestPhoneDsp.cmd`: includes managed effects, impulse timing/level and tails, history preservation after live amount/balance edits, limiter ceiling and recovery, PCM quantization, independent gain-reduction readout, bypass and original EQ/channel tests. **Not run here:** no Windows/.NET Framework C# compiler. Live performance and listening still require Windows testing.
- Windows acceptance: build `Source\Build.cmd` (0.9.14.0); run `Tests\TestPhoneDsp.cmd`; start direct tuning, play music at comfortable volume with EQ bypass off. Choose each space mode and adjust amount while streaming. Compare raw mode and bypass, and confirm L/R, mono and EQ still respond. With flat EQ, 0 dB trim, effect Off, centered balance and mono off, play `Limiter_Addon\Limiter_Test.wav`; apply limiter, observe phone-window reduction and receiver peaks. Test live switches, reconnect, sustained CPU usage/drops, and unchanged local APO controls. Phone limiter is for sample peaks; the local meter/diagnostic are separate.

---

# 0.9.13 validation

- PASS: Node receiver regression (PCM fragmentation, burst scheduling, jitter, buffer controls, reconnect and received left/right peak readouts).
- PASS: independent Python reference shelf design: pole stability across 8/44.1/48/96 kHz and all integer shelf gains −36…+36 dB, exact flat/trim response, bass/treble shaping and noisy extreme curves. This is a mathematical reference check, not a C# compilation or a live audio benchmark.
- PASS: QR reference comparison (32 matrices). Existing network protocol, buffering, QR, native loopback, and mixer source verified unchanged where applicable.
- Included: `Tests\TestPhoneDsp.cmd` compiles the actual C# DSP and sender queue and exercises float capture → emitted stereo PCM16, mono input, balance extremes, mono, bypass, trim, response, stability and crossfade. **Not run here**: Windows/.NET Framework C# compiler unavailable. Hardware performance and Windows playback remain untested by this workspace.
- Windows acceptance: close older SBAB, build `Source\Build.cmd`, optionally run both `Tests\TestPhoneDsp.cmd` and `Tests\TestStereo.cmd`. Start the phone stream, confirm Direct stream EQ active, keep EQ bypass off, and play `Tests\Phone_Channels_Test.wav` at comfortable volume, looping it if needed. Read the received L/R peaks, move balance hard left/right, center and switch mono on/off. Compare 0 and −12 dB extra trim; move bass/treble and listen to music; check that raw-stream mode restores the original stream. Test EQ bypass/undo, reconnect, buffer modes and existing local APO controls. Verify dropped blocks and CPU usage under sustained streaming. Optional FX and limiter are not reproduced in this stream DSP.

---

# 0.9.12 validation

- Added `Tests\TestStereo.cmd` to exercise actual C# channel generation, attenuation limits, culture-independent formatting, mono routing, processing order, bypass and check modes, managed config v3–v7 round trips, preserved unmanaged config, legacy remembered-output migration, undo and unchanged custom-profile schema. **Not run here:** no Windows/.NET Framework compiler is available.
- PASS: embedded receiver JS regression and independent 32-matrix QR reference comparison rerun. Existing mixer, phone streaming, QR and PCM capture source unchanged; these tests do not validate the new live APO commands.
- Windows acceptance: compile `Source\Build.cmd` (0.9.12.0), run `Tests\TestStereo.cmd`, connect your stereo EQ output and disable bypass. At a moderate volume play stereo audio with distinct left/right content. Move balance fully left/right and verify the opposite channel is silent, double-click to center, check mono and hear both channels carry the same mix. Verify mono + noncenter balance, bypass/re-enable, existing EQ/limiter/effects, signal check, Undo, preset application, restart and remembered-output recall. Confirm both controls have no effect on surround or mono endpoints if available. Test main-window layout at your usual scaling. Actual playback and Windows UI still need hardware validation.

---

# 0.9.11 validation

## Mixer
- Source reviewed for native COM interface order, HRESULT handling, COM release on the worker, exact endpoint/session-instance targeting, 0–100% ranges, group/mixed values, command coalescing and readback, UI-only user writes, close lifecycle and separate UI.
- Included: `Tests\TestMixer.cmd` compiles actual mixer source and executes managed grouping, targeting, clamping, queue coalescing, and shutdown guard tests. `Tests\TestMixer.cmd native` additionally performs a read-only real Windows snapshot. **Not run here:** the Linux workspace has no Windows/.NET Framework compiler.
- PASS: Existing receiver JS regression and independent QR matrix comparison rerun. The phone streaming and PCM capture source are unchanged from 0.9.10.
- Windows build, native COM activation/volume/mute, actual UI layout/DPI, resource usage and live compatibility must be tested on hardware. No executable included.

## Windows acceptance (about 30–60 minutes initially)
1. Close old SBAB; compile Source/Build.cmd and launch 0.9.11.0. Verify header Mixer and tray Audio Mixer open one resizable window.
2. Play audio in Chrome and a media player/game. Verify both appear within about one second. Pause, resume, close, and reopen apps. Windows may retain idle session rows while a stream exists; expired rows should disappear.
3. Adjust each app independently at moderate listening volume; compare native Windows mixer readings. Mute/unmute, rapid drag, and change values externally (keyboard volume and Windows mixer). Confirm only intended sessions change.
4. Verify master level/mute, system sounds, browser grouping, mixed ranges, and fallback labels for protected apps. Note any missing sessions.
5. Switch default output (HDMI/Realtek/Bluetooth if available); verify labels and rows follow it and no stale command changes another device. Disconnect/reconnect the active output.
6. Exercise EQ, effects, limiter, spectrum and phone streaming. Check phone receives changed per-app mix when capture is on that endpoint. Hardware master-volume behavior may differ from loopback.
7. Check Task Manager with mixer open, closed, and repeatedly reopen/close (CPU, memory, worker threads). Hide to tray then reopen. Confirm mixer polling stops when closed, phone server remains independent. Test at 1080p and any scaled DPI you use.
8. Restore desired Windows volume levels. Report missing sessions, unexpected slider behavior, CPU/memory changes or build errors.

## Prior QR/phone validation
# 0.9.10 validation

- PASS: a direct Python port of the QR encoding algorithm matches 32 independent ReportLab reference matrices (four payloads, eight masks), including max capacity.
- Included: `Tests\TestQr.cmd` compiles and checks the actual C# QR code against these reference hashes and verifies the black/white rendering and quiet zone. Not run here because the Windows C# compiler is unavailable.
- Pending on Windows: compile, start server, scan using the S25 Ultra Camera, confirm it opens the exact displayed URL, stop and verify the QR disappears, restart and verify the new QR opens the new session. Audio sender and browser playback have no changes from 0.9.9.

## Inherited 0.9.9 tests

- PASS: `node Tests/test_receiver.js` validates fragmented PCM, stereo decoding, 30-block burst preservation, 60 seconds of simulated jitter with repeated 180 ms gaps (zero underruns/drops), contiguous playback, genuine underrun recovery, bounded overflow, buffer selection and stop/reconnect/EOF. Web Audio and network are simulated.
- Included: `python Tests/test_receiver.py` tests actual Chromium against a synthetic HTTP PCM stream. Not run here (Chromium browser binary missing).
- NOT RUN: Windows C# build, live WASAPI/TCP sender, actual S25 Ultra playback and measurements, existing EQ regressions. Source-only; run Source/Build.cmd on Windows.
- The user confirmed 0.9.8 phone playback on the S25 Ultra; the 0.9.9 changes require a fresh hardware test.

## Windows acceptance
1. Build via Source/Build.cmd; expected version 0.9.10.0.
2. Use the same Windows audio endpoint and private Wi-Fi network that worked in 0.9.8.
3. Connect Chrome to the NEW URL and start Smooth (300 ms). Play audio for at least five minutes, watch both Windows drops/queue peak and phone underruns/receiver drops. Check audible skips.
4. Try Stable (600 ms), Maximum (1000 ms), and Low latency (120 ms). Each switch re-buffers. Compare lip sync and audible continuity.
5. Pause/resume PC playback; check receiver survives idle and reconnects after Stop.
6. Stop/close sender and verify old URL stops working. EQ, tray, presets and spectrum should remain unaffected.
