# SB Audio Buff 0.9.26 — source and stability audit

**Scope:** the Captain's tested 0.9.25 Nano release (archive verified against its extracted source). Feature freeze; no new feature dependencies. Review covers the WinForms application, managed state persistence, Windows Core Audio integration, worker ownership and cancellation, local phone HTTP/PCM server and receiver, diagnostic paths, and native effect/limiter source. This is a source audit plus available regression runs, not proof of absence of bugs or certification on Windows.

## Findings and targeted repairs

| Priority | Finding in 0.9.25 | Repair in 0.9.26 |
| --- | --- | --- |
| High | Phone capture join was bounded to 500 ms but a slow WASAPI open/close could outlast it. Resuming or restarting could create more native capture workers. Similar reopen paths existed for diagnostics and mixer windows. | NativeWorkerSlot leases keep one worker per operation family (phone, local monitor, diagnostic job, full mixer, Nano). Release is in the actual worker's finally block; constructor/start failure releases the lease. Reopen/retry reports busy rather than stacking native workers. |
| High | Temporary check/restore and remembered tuning used mutable EqSettings objects; a failed restore could mutate the in-memory saved SignalCheck flag before the file write succeeded. | Copy-on-commit for settings including EQ arrays; use copies for upgrade/restore; preserve real on-disk check state and flag unsaved restore on failure. Phone DSP uses the last committed settings, including normal flags during local test modes. |
| High | RefreshDevices swallowed an enumeration failure after notification consumption. When a previously available device list looked healthy, later recovery might never re-run discovery. | Keep a refresh-pending flag, retry through existing output watcher; do not auto-recall against a failed inventory. |
| Medium | The notification queues could grow while main UI was modal/blocked. | Bound to 128 retained events with O(1) callback enqueue; always re-read actual default/inventory on changes. Ignore overflow as proof of a departure. |
| Medium | Listener startup/accept failures and failed thread launches could leave a listening socket or accepted client alive, or a stale "running" state. | Close listener/accepted clients on failures and stop the session; dispose server timer, clear QR and release images via close/dispose. A closing server refuses subsequent request processing. Existing trusted-subnet and token checks retained. |
| Medium | Endpoint enumeration, activation/mix-format and watcher failure paths assumed successful resource acquisition. | Release non-null returned COM interfaces/mix format buffers; null-check successful results, make watcher disposal idempotent and guarantee cleanup after registration failure. |
| Medium | A disabled spectrum worker polled every 100 ms, even without a selected source; start failure could propagate into a UI timer. | Wait until requested/closed, wake on source change/dispose, report thread-start failure rather than throwing from the callback. Block scheduling and active capture/FFT logic remain unchanged. |
| Medium | Wrong-sized/invalid limiter mapping or a busy clipboard could propagate exceptions onto the UI thread. | Treat bad mapping or access as unavailable; report clipboard retry. |
| Medium | Close paths relied heavily on FormClosed; the main debounce timer was not disposed. | Stop the four main timers, explicitly dispose debounce, clean up diagnostics/phone on Dispose as well as normal close. Do not block OS shutdown on a failed-save confirmation. |
| Low | Config sharing-violation retry covered replacement but not the read-before-replace validation. | Extend the existing bounded retry to validation without weakening external edit detection. |

## Retained contracts

- The normal capture sample processing, 20 ms sender blocks, queue bounds, PCM wire format, receiver HTML/JavaScript, QR format, FFT algorithms, limiter amplitude and all effect coefficients are unchanged. The native add-on sources and bundled DLLs are byte-identical to 0.9.25.
- No new persistent timers, background services, startup behavior, data collection or installed driver. Full mixer and Nano remain independent. Idle spectrum wait replaces prior polling.
- EQ config marker versions, generated filter lines and profile/remembered-output formats are unchanged. SBAB still preserves bytes outside its managed APO block. Edits are not applied to the phone until committed; a failed-save status calls for restoring or rechecking config.
- Phone sharing is local HTTP on the selected private subnet, single receiver (as of 0.9.26; expanded to six in 0.9.30) and randomly generated session URL. Not encrypted; intentionally no public exposure, port-forwarding, online relay or recording.

## Verification

Executed in the available Linux environment:

- All ten Python source/reference suites, including new stability source guards. These are structural/reference checks, not managed program execution.
- The actual embedded receiver JavaScript under Node: 60-second jitter, fragment parsing, block scheduling, bounded queue, underrun, overflow, reconnect/EOF, stereo peaks and latency cases.
- Three native C++ harnesses compiled and executed with GCC undefined-behavior sanitizer: expanded VST entry point/processing at six rates, legacy-effects equivalence, and reference room/echo/linked limiter behavior.
- Exact archive integrity checks and comparison to 0.9.25 of retained audio paths and add-ons.

Added Windows-only **Tests/TestStability.cmd**: actual managed tests of committed EQ snapshot isolation, refusal to overwrite an externally edited config, restore/detach bytes, idempotent worker leases, fake-blocked mixer close/reopen, 50,000-event queue flood, and spectrum tap disposal/re-enable. The Windows .NET Framework C# compiler, WinForms, Core Audio and Equalizer APO are not available here; neither this managed test nor the native Windows app build was executed. Existing Windows tests remain included.

## Remaining risks and release gates

- A native driver or audio service can hang a COM call indefinitely; SBAB cannot safely abort such a thread. The new worker lease bounds repeated launches, not the duration of a stalled call. Some existing UI-thread endpoint/config calls may still pause while the OS or storage is unresponsive.
- External APO config edits are detected before the atomic replacement, not transactional with other programs. Avoid concurrent writes from a separate APO editor. Missing optional DLLs or inaccessible configuration require recheck/install or detach; the audit does not add an installer or change host behavior.
- On a real Windows system, exercise repeated window opens/closes, raw and tuned phone playback, hot-plug/driver restart, EQ attach/detach and temporary signal/meter checks. Confirm that saved settings survive failed access, and pending workers report retry without accumulating threads. Verify diagnostics cancellation and whole-app exit while streaming; check handles, private bytes and CPU over a longer session.
- Test the 0.9.26 build on at least another Windows 10/11 PC, with/without Equalizer APO, stereo/mono and supported mix formats, startup/hotkeys, and display scaling. Verify the phone listener binds only the selected trusted LAN and stops on expiry/close.
- Before 1.0 public distribution: complete the release README, dependency/install/remove instructions, privacy policy, and application license. The add-ons and managed adaptations already carry GPL notices; finalize the complete release licensing before distributing. Compile on Windows, test and sign actual executable(s), prepare a standalone/portable package with optional add-ons and checksums. No signing or publishing performed during this audit.

**Measured baseline:** Captain reported approximately 0.2% average CPU, 0–0.5% observed on his 0.9.25 PC. This is a user observation, not a new reproduced benchmark or a guarantee across hardware. Recheck the same workloads in 0.9.26.
