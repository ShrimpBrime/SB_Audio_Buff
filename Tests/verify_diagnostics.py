"""Source wiring, nominal layout budget and independent tone reference checks.
The Windows-only TestDiagnostics.cmd exercises the actual C# implementations."""
from pathlib import Path
import math
root=Path(__file__).resolve().parents[1]
def source(name):
    return (root/'Source'/name).read_text()
ui=source('AudioDiagnosticsWindow.cs')
native=source('AudioDiagnosticsNative.cs')
server=source('PhoneAudioServer.cs')
state=source('PhoneLatency.cs')
fanout=source('PhoneFanout.cs')
receiver=source('PhoneReceiver.html')
assert 'OpenAudioDiagnostics' in source('Program.cs')
assert 'window.Show(this)' in ui
assert 'worker.IsBackground' not in ui and 'IsBackground = true' in ui
assert 'Interval = 200' in ui and 'levelTimer.Start()' in ui and 'levelTimer.Stop()' in ui
assert 'FormClosing += delegate { cancel = true; StopLevels(false); }' in ui
assert 'FormClosed += delegate { ReleaseResources(); }' in ui and 'levelTimer.Dispose();' in ui and 'if (disposing) ReleaseResources();' in ui
assert 'GetStreamLatency(out latency)' in native and 'GetDevicePeriod(out period, out minimum)' in native
assert 'WithDiagnosticClient(endpointId, 0,' in native and 'GetBufferSize(out frames)' in native
assert 'if (StreamMs <= 0) return "Not reported by driver";' in native
assert 'if (StreamMs < 0.1)' in native
assert 'data.FormatReportedLatency(CultureInfo.CurrentCulture)' in ui
assert 'WASAPI reported maximum: {4}' in ui and 'WASAPI reported maximum: {4:0.0} ms' not in ui
assert 'exclusive min {6:0.0}' in ui
assert 'ReadAudioDiagnostics' in ui and 'PlaySpeakerTest' in ui and 'SpeakerChannel.Left' in ui and 'SpeakerChannel.Right' in ui
assert 'Math.Min(capacity - padding' in native and 'clock.ElapsedMilliseconds < 3000' in native
assert 'finally { client.Stop(); }' in native
assert 'new Size(820, 760)' in ui and 'new Size(740, 780)' in ui and '44, 42, 146, 142, 110' in ui
for label,h in [('default',760),('minimum',780-39)]:
    phone_body=h-22-44-42-146-142-110-34-22-26-40-37
    assert phone_body>=70 and 142-22-25-36-17-22>=18 and 110-22-25-35>=28, (label,phone_body)
    print(f'{label}: phone results {phone_body}px; device result {146-22-27-38}px')
assert 'network.Allows(' in server or '.Allows(' in server
assert 'path == route + "latency"' in server and 'receiver.Latency.TryReport(peer,' in server
assert 'Latency.Begin(' in fanout and 'Latency.End(Epoch)' in fanout and 'receiver.Depth * 20' in server
assert 'values[0] != generation' in state and 'receiver.Equals(peer)' in state
assert 'Stopwatch.GetTimestamp() - latest.ReceivedAt' in state and 'Stopwatch.Frequency > 60' in state
assert 'MedianRttMs / 2.0' in state
assert "for(let i=0;i<5;i++)" in receiver and "performance.now()" in receiver
assert "rtts.sort((a,b)=>a-b)" in receiver and "latency/report/" in receiver
assert 'setTimeout(()=>abort.abort(),8000)' in receiver
assert 'Read phone result' in ui and 'Not acoustic latency' in ui
assert abs(20*math.log10(.06309573445)+24)<1e-7
for rate in (8000,44100,48000,96000,384000):
    frames=round(.7*rate); ramp=max(1,rate//50)
    tone=[.06309573445*(.5-.5*math.cos(math.pi*min(1,min(i,frames-1-i)/ramp)))*math.sin(2*math.pi*550*i/rate) for i in range(frames)]
    assert tone[0]==0 and tone[-1]==0
    assert .062<max(map(abs,tone))<=.06309573445
    assert max(abs(x) for x in tone[:ramp//4])<.01
assert 'MinimumFrequency = 20, MaximumFrequency = 20000, DefaultFrequency = 550' in native
assert 'frequencyHz * 2 >= format.SampleRate' in native
assert 'frequencyHz * i / format.SampleRate' in native
assert 'LoopbackAudio.PlaySpeakerTest(id, channel, hz,' in ui and 'id = tap.EndpointId' in ui
assert 'if (receiver.Diagnostics.Meter.Enabled) receiver.Diagnostics.Meter.ObservePhone(block);' in server
assert server.index('WriteChunk(stream, block, timed.TimeMs);') < server.index('receiver.Diagnostics.Meter.ObservePhone(block)')
assert 'Diagnostics.Meter.Stop();' in fanout
assert 'phoneTap() != activePhone' in ui
signal=source('SignalDiagnostics.cs')
assert 'if (!enabled || generation != epoch) return' in signal
assert 'if (sample == short.MaxValue || sample == short.MinValue) clips++;' in signal
assert 'if (sample >= positiveRail || sample <= -1.0) clips++;' in signal
assert 'peak = 0; received = false;' in signal and 'hold = Math.Max(hold, max)' in signal
assert 'LoopbackAudio.StreamPcm(endpointId, () => !stopped, null, Meter.ObserveLocal)' in signal
assert 'Meter.Stop();' in signal and 'levelSource.Enabled = idle && activeMeter == null' in ui
# Reference adjustable frequency test: positive crossings in a half-second
# unfaded interval remain within one crossing of the chosen frequency.
for freq in (20, 100, 550, 1000, 10000, 20000):
    rate=48000
    samples=[math.sin(2*math.pi*freq*i/rate) for i in range(rate//10,rate*6//10+1)]
    crossings=sum(a<=0<b for a,b in zip(samples,samples[1:]))
    assert abs(crossings-freq/2)<=1
print('PASS: diagnostics wiring, on-demand level monitoring, post-write phone tap, tone frequency/Nyquist, nominal card budgets and scoped LAN latency.')
