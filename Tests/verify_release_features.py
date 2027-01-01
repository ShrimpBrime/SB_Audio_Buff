"""Check release feature source wiring; actual managed behavior: TestReleaseFeatures.cmd."""
from pathlib import Path

source = Path(__file__).resolve().parents[1] / 'Source'
def read(name):
    return (source / (name + '.cs')).read_text()
profiles, program, hotkeys = map(read, ('Profiles', 'Program', 'GlobalHotkeys'))
phone, server, diagnostics, report = map(read, ('PhoneSpeaker', 'PhoneAudioServer', 'AudioDiagnosticsWindow', 'DiagnosticReport'))
recovery = read('DeviceRecovery')
assert 'var incoming = Parse(rows.ToArray());' in profiles
assert profiles.index('var incoming = Parse(rows.ToArray());') < profiles.index('if (added > 0) Write(existing);')
assert 'StringComparer.OrdinalIgnoreCase' in profiles and 'if (!names.Add(preset.Name))' in profiles
assert 'File.Replace(temp, target, null)' in profiles
assert 'RegisterHotKey' in hotkeys and 'UnregisterHotKey' in hotkeys and '0x4007' in hotkeys
assert 'hotkeys.Disable();' in program and 'RestoreHotkeys();' in program
assert 'Disable();' in hotkeys and 'MixerNative.AdjustDefaultMaster' in hotkeys and 'TrayApplyPreset' in hotkeys
assert 'e.Available && e.Id == preferred' in recovery and 'Available = false' in recovery
assert 'phoneSpeaker.RefreshOutputs(found)' in program and 'diagnosticsWindow.OnOutputsChanged(found)' in program
assert 'new Timer(SleepElapsed' in server and 'Timeout.Infinite' in server
assert 'Shutdown("Sleep timer ended' in server and 'listener.Stop()' in server and 'client.Close()' in server
assert 'if (stopped || !sleepDeadline.Armed) return;' in server
assert 'server.IsStopped' in phone and 'url.Clear();' in phone and 'SetQr(null);' in phone
assert 'SleepMinutes = { 0, 1, 15, 30, 60, 120 }' in phone
assert 'server.SetEndpointAvailable' in phone and 'DeviceRecovery.Preserve' in phone
assert 'MakeButton("Export report", ExportReport)' in diagnostics
assert 'DiagnosticReport.Build' in diagnostics and 'Profiles.WriteFile(dialog.FileName, lines)' in diagnostics
assert 'No device/latency reading.' in report and 'Unavailable' in report
assert '1.0.0' in program
print('PASS: profile validation/merge, OS hotkey lifecycle, endpoint recovery, one-shot shutdown and report export wiring.')
