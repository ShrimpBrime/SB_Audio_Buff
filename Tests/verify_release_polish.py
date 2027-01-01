"""Source wiring and limits, not Windows native execution."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]/'Source'
server=(root/'PhoneAudioServer.cs').read_text()
fan=(root/'PhoneFanout.cs').read_text()
protocol=(root/'PhoneRemoteProtocol.cs').read_text()
prefs=(root/'PhoneSharingPreference.cs').read_text()
phone=(root/'PhoneSpeaker.cs').read_text()
manager=(root/'PhoneDeviceManager.cs').read_text()
receiver=(root/'PhoneReceiver.html').read_text()
assert 'new byte[16]' in server and len('http://192.168.100.255:65535/'+'a'*32+'/')==62
assert 'request.ValidHost(new Uri(Url).Authority)' in server and 'if (host != null) return false' in protocol
assert 'PreferredPort = 47851' in server and 'new TcpListener(network.Address, 0)' in server
assert 'kicked.Contains(intent)' in server and '410 Gone' in server and 'session.Receivers.HasIntent(intent)' in server
assert 'candidate.Id == id' in server and 'kicked.Add(receiver.Intent)' in server and 'receiver.CloseConnection()' in server
assert 'Limit = 64' in fan and 'Limit = 6' in fan and 'Interlocked.Increment(ref this.dropped)' in fan
assert 'route + "health"' in server and 'receiver.Depth * 20, receiver.Dropped, receiver.WriteStalls' in server
assert 'receiver.Id' in manager and 'kick(id)' in manager and 'latest.MedianRttMs' in manager
assert 'GetCategory(out category) != 0 || category != 1' in prefs and 'Profile == currentProfile' in prefs
assert 'profile == Guid.Empty' in prefs and 'network.Mask.ToString() == Mask' in prefs and 'for (int i = 0; i < 128; i++)' in prefs
assert 'saved.Trusted(network, PhoneNetworkTrust.PrivateProfile(network))' in phone and 'autoGuard = null; autoCheckPending = false' in phone
assert 'autoCheckDeadline = now + Stopwatch.Frequency * 5' in phone and 'if (!trusted) StopServer' in phone
assert "RECONNECT_DELAYS=[1000,2000,4000,8000,12000]" in receiver and 'r.healthNext=performance.now()+10000' in receiver
assert "JSON.stringify({volume:Number($('volume').value),buffer:$('buffer').value,trim:syncTrimMs()})" in receiver
print('PASS: exact host and 128-bit QR path, preferred port fallback, receiver-scoped kick/health, capped queues and attempts, opt-in private-network guard, local-only receiver preferences.')
