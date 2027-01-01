"""Source guards for the new bounded audio-only remote API. Windows = TestRemote.cmd."""
from pathlib import Path
import re
root=Path(__file__).resolve().parents[1]
def read(name): return (root/'Source'/name).read_text()
protocol=read('PhoneRemoteProtocol.cs'); server=read('PhoneAudioServer.cs')
remote=read('PhoneRemote.cs'); ui=read('PhoneSpeaker.cs'); web=read('PhoneReceiver.html')
mixer=read('MixerEngine.cs')
# Existing listener subnet and random per-start path; writes only POST exact route.
assert 'network.Allows(peer.Address)' in server and 'GetBytes(token)' in server
assert 'request.Method == "POST"' in server and 'path == route + "remote"' in server
assert server.index('request.Method == "POST"')<server.index('path == route + "audio"')
assert 'Remote.Close();' in server and 'Remote.Submit(command, receiver)' in server
assert 'if (!Remote.Enabled)' in server and 'RemoteHeaders(new Uri(Url).Authority' in server
for check in ('Method != "POST"','data.Count < 8192','clock.ElapsedMilliseconds < 5000',
              'headers.ContainsKey(key)','!headers.ContainsKey("Transfer-Encoding")',
              'host == expectedHost','origin == "http://" + expectedHost','marker == "1"',
              'length > 0 && length <= 512','b < 32 || b > 126','pending != null || now < nextAllowed',
              'if (!ticket.Taken && pending == ticket) pending = null','CancelLocked()'):
    assert check in protocol,check
assert 'Access-Control-Allow-Origin:' not in server and 'Access-Control-Allow-Origin:' not in protocol
assert 'remoteAllowed.Checked = false;' in remote and 'remoteAllowed.Enabled = false;' in remote
assert 'server.Remote.SetEnabled(remoteAllowed.Checked)' in remote
assert 'ResetRemoteOptions();' in ui and 'ReleaseRemoteMaster();' in ui
assert 'ProcessRemoteRequests();' in ui and 'session.Remote.IsCurrent(ticket)' in remote
assert 'RemoteSlot' in mixer and 'running() && authorized()' in mixer
assert '15 * Stopwatch.Frequency' in remote and 'CreateRemoteMasterOnly(() => !session.IsStopped && session.Remote.Enabled && owner.CanControl)' in remote
assert 'remoteMaster.Set(master.EndpointId, master.Master' in remote
assert 'CommitSnapshot(current, next, message)' in remote
assert 'SpaceModeAvailable(mode)' in remote and 'PhoneMediaKeys.Send(command.Kind)' in remote
assert 'SendInput(2' in remote and all(x in remote for x in ('0xB3','0xB1','0xB0'))
assert 'reply.StopAfterReply' in server and 'Shutdown("Phone requested stop' in server
assert 'remoteReduction = 0' in remote and 'server.ReadLimiterReductionDb()' in ui
assert 'PhoneRemotePreset.List(customPresets)' in remote and 'custom.Take(256)' in remote
assert '.innerHTML' not in web and 'new Option(p.name,p.key)' in web
assert "fetch('remote',{method:'POST',mode:'same-origin',redirect:'error'" in web
assert "'X-SBAB-Remote':'1'" in web and 'if(!remotePanel.open||commandBusy||stateRequest||document.hidden)return;' in web
assert 'clearInterval(remotePoll)' in web and 'setInterval(refreshRemote,2500)' in web
assert 'window.confirm(' in web and 'remoteAction(\'stop\')' in web
assert 'Allow phone remote control' in remote and 'Disable phone remote control' in read('TrayControls.cs')
assert 'PhoneRemoteProtocol.cs' in (root/'Tests/TestPhoneDsp.cmd').read_text()
print('PASS: opt-in, exact POST/origin/Host, bounded parser and dispatch, revoke/stop, master worker lease, existing EQ actions, browser control gating and no collapsed polling.')
