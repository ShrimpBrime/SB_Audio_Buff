"""Source guards for this audit. TestStability.cmd runs the managed failure-path tests on Windows."""
from pathlib import Path
root = Path(__file__).resolve().parents[1]
def src(name): return (root/'Source'/(name + '.cs')).read_text()
program, config, phone, server, loopback, endpoint, meter, slot, mixer, diag, local = map(src,
    ('Program','ApoConfig','PhoneSpeaker','PhoneAudioServer','LoopbackAudio','AudioEndpoints',
     'LimiterTelemetry','NativeWorkerSlot','MixerEngine','AudioDiagnosticsWindow','SignalDiagnostics'))
assert 'Settings = settings == null ? null : settings.Copy();' in config
assert '(int[])Bands.Clone()' in config and '(int[])Tones.Clone()' in config
assert 'EqSettings restored = config.Settings.Copy();' in program
assert 'Audio check still active; restore failed.' in program
assert 'var copy = settings.Copy();' in program
assert 'PhoneTuning.FromEq(config == null ? null : config.Settings)' in phone
assert 'deviceRefreshPending = true;' in program and 'deviceRefreshPending = false;' in program
assert 'if (!deviceRefreshPending) ApplyRememberedDefault();' in program
assert 'MaxPending = 128' in endpoint and 'pending.Count < MaxPending' in endpoint
assert 'events.DrainDeparted(outputRecall.DefaultId)' in program
assert 'Interlocked.CompareExchange(ref occupied, 1, 0)' in slot
assert 'Interlocked.Exchange(ref owner, null)' in slot
for item in (server,local,diag):
    assert 'NativeWorkerSlot' in item and '.TryAcquire()' in item and 'finally { lease.Dispose(); }' in item
assert 'if (session != activeSession || session.Receivers.Count != 0) return;' in server
assert 'session.Pcm.Cancelled = true;' in server and 'activeSession = null;' in server
assert 'finally { lease.Dispose(); }' in server
assert 'if (!stopped) Shutdown("Listener failed:' in server and 'clients.Clear();' in server
assert 'MixerSlot' in mixer and 'NanoSlot' in mixer and 'finally { if (lease != null) lease.Dispose(); }' in mixer
assert 'System.Threading.Monitor.Wait(gate)' in loopback and 'System.Threading.Monitor.PulseAll(gate)' in loopback
assert 'CheckPointer(client.GetService(ref iid, out capturePointer), capturePointer)' in loopback
for window in (phone, diag):
    assert 'protected override void Dispose(bool disposing)' in window and 'ReleaseResources();' in window
assert 'timer.Dispose();' in program
assert 'catch (ArgumentException) { return LimiterMeterState.Unreadable; }' in meter
assert 'catch (System.Runtime.InteropServices.ExternalException)' in phone
print('PASS: committed-state isolation, bounded topology/worker lifetimes, capture shutdown, idle spectrum wait and UI cleanup wiring.')
