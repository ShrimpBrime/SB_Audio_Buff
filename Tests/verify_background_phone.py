"""Source lifecycle checks; the Windows TestUi harness exercises a real local-only listener."""
from pathlib import Path

root = Path(__file__).resolve().parents[1]
def src(n): return (root / "Source" / (n + ".cs")).read_text()
phone, program, tray, prefs = map(src, ("PhoneSpeaker", "Program", "TrayControls", "TrayFavorites"))
hide = phone[phone.index("protected override void OnFormClosing"):phone.index("internal PhoneLatencyReport")]
assert "e.CloseReason == CloseReason.UserClosing && ServerRunning" in hide
assert "e.Cancel = true;" in hide and "Hide();" in hide
assert "Dispose" not in hide and "StopServer" not in hide
reopen = phone[phone.index("internal void ShowForOwner"):phone.index("internal void StopSharing")]
assert "if (!Visible) Show(owner);" in reopen and "backgrounded = false;" in reopen
assert "new PhoneAudioServer" not in reopen and "ApplySleepSetting" not in reopen
assert "phoneSpeaker.ShowForOwner(this)" in phone
assert "return server != null && !server.IsStopped;" in phone
tick = phone[phone.index("timer.Tick +="):phone.index("private PhoneTuning RefreshTuning")]
assert "Visible" not in tick and "RefreshTuning();" in tick and "StopServer(server.StopReason);" in tick
stop = phone[phone.index("private void StopServer"):phone.index("private bool CanStartServer")]
for line in ("timer.Stop();", "server.Dispose(); server = null;", "url.Clear();", "SetQr(null);",
             "NotifyServerStateChanged();", "if (backgrounded && !Visible && !closing) Close();"):
    assert line in stop, line
assert "window.Dispose();" in program[program.index("FormClosed += delegate"):program.index("layoutReady = true;")]
assert "phoneSpeaker.Close();" not in program
assert "PhoneServerRunning" in tray and '"Stop phone server"' in tray and "StopPhoneSharing();" in tray
assert 'suffix += " · Phone on";' in prefs
assert 'Phone speaker · on' in phone and "ServerStateChanged" in phone
assert "phoneSpeaker.ActiveSpectrum" in program and "phoneSpeaker.RefreshOutputs(found)" in program
guide = (root / "Source/UserGuide.txt").read_text()
assert "Closing the Phone speaker window stops the server." not in guide
assert "Close the PC Phone speaker card with X" in guide and "Stop phone server" in guide
assert "VerifyBackgroundPhone();" in (root / "Tests/TestUi.cs").read_text()
print("PASS: background hide/reopen, ongoing tuning/expiry, explicit stop, owner shutdown, tray status and docs wiring.")
