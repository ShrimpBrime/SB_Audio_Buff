"""Source checks for the shared timeline and bounded optional clock probes."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def read(f):return (root/'Source'/f).read_text()
fanout=read('PhoneFanout.cs');server=read('PhoneAudioServer.cs');loop=read('LoopbackAudio.cs');web=read('PhoneReceiver.html')
assert 'Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency)' in fanout
assert 'new PhoneTimedBlock(pcm, timeline.Real(PhoneBlockTimeline.NowMs))' in fanout
assert 'PublishTimed(new PhoneTimedBlock(silence, timestamp))' in fanout
assert 'receiver.Enqueue(block)' in fanout and 'Queue<PhoneTimedBlock>' in fanout
assert 'now - lastRealMs < 100' in fanout and 'if (nextMs > now) return false;' in fanout
assert 'created.Receivers.PublishIdle' in server and 'if (idle != null && running()) idle();' in loop
assert server.count('LoopbackAudio.StreamPcm(')==1
assert 'X-SBAB-Timing: 1' in server and 'WriteChunk(stream, block, timed.TimeMs)' in server
assert 'path == route + "clock"' in server and 'FindReceiver(request, peer) == null' in server
assert "getFloat64(0,true)" in web and "SYNC_DELAY_MS=600" in web
assert 'getOutputTimestamp()' in web and '0.25*(best.offset-r.clockOffset)' in web
assert "r.clockOffset==null?5:3" in web and 'performance.now()+30000' in web
assert 'if(syncSelected()){pumpSync(r);return;}' in web and 'generation!==(r.syncGeneration||0)' in web
assert 'clamp((r.next-desired)*0.5,-0.0075,0.0075)' in web
assert 'desired<now+SYNC_LEAD' in web and 'r.queue.shift();r.dropped++;' in web
assert 'value="sync">Synchronized · 600 ms' in web
print('PASS: one shared timestamp/idle timeline, unchanged capture count, token-scoped monotonic probes, optional scheduler, bounded drift correction and stale-frame handling.')
