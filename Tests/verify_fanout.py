"""Source invariants for the multi-receiver capture/ownership boundary.
TestRemote.cmd exercises the actual managed group and broker on Windows.
"""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def read(name): return (root/'Source'/name).read_text()
group=read('PhoneFanout.cs'); server=read('PhoneAudioServer.cs')
broker=read('PhoneRemoteProtocol.cs'); remote=read('PhoneRemote.cs'); web=read('PhoneReceiver.html')
assert 'const int Limit = 6' in group and 'receivers.Count >= Limit' in group
assert 'new PhonePcmQueue(tuning, Receivers.Publish)' in group
assert 'publish(building)' in server and server.count('LoopbackAudio.StreamPcm(')==1
assert 'new PhoneCaptureSession(endpointId, () => tuning)' in server
assert 'Queue<PhoneTimedBlock> blocks' in group and 'blocks.Dequeue();' in group
assert 'receiver.Enqueue(block)' in group and 'receiver.Take();' in server
assert 'receiver.End();' in group and 'if (!revoked && receivers.Count > 0)' in group
assert 'revoked = true;' in group and 'receiver.Controller = false;' in group
assert 'new byte[16]' in group and 'receiver.Token == token && receiver.Peer.Equals(peer)' in group
assert 'X-SBAB-Receiver: ' in server and 'request.ReceiverToken()' in server
assert 'if (!receiver.CanControl)' in server and 'Remote.Submit(command, receiver)' in server
assert 'Owner != null && Owner.CanControl' in broker and 'ticket.Authorized' in broker
assert 'session.Remote.Enabled && owner.CanControl' in remote
assert 'receiver.CanControl && Remote.Enabled' in server
assert "headers:{'X-SBAB-Receiver':r.receiverToken}" in web
assert "'X-SBAB-Receiver':r.receiverToken" in web and 'if(run!==r)' in web
assert 'if(!r||!r.receiverToken)' in web and 'Listening only' in web
assert 'receiver.Latency.TryReport' in server and 'LatestLatency' in server
print('PASS: six slots, shared capture/DSP, independent bounded queues, token-bound controller and role transition, stale-owner/master revocation, per-listener diagnostics and browser role gating.')
