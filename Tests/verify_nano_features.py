"""Check the wiring and layout budget, not native C# execution."""
from pathlib import Path
root = Path(__file__).resolve().parents[1]
def read(name): return (root / "Source" / (name + ".cs")).read_text()
nano, native, program, tray, ab, startup, about = map(read, (
    "NanoAudio", "MixerNative", "Program", "TrayControls", "TuningComparison", "StartupPreference", "AboutWindow"))
assert 'MixerEngine.CreateMasterOnly()' in nano and 'new MixerEngine(new MixerNative().ReadMaster, NanoSlot)' in read('MixerEngine')
assert 'window.Show();' in nano and 'window.Show(this)' not in nano
assert 'engine.Dispose()' in nano and 'refresh.Stop(); refresh.Dispose()' in nano
assert 'OpenNanoAudio();' in tray and 'OpenNanoAudio();' in program
assert 'nanoAudio.Close();' in program
assert 'new MixerRow(skin, Send)' in nano and 'return engine == null ? 0 : engine.Set' in nano
master = native[native.index('internal MixerSnapshot ReadMaster('):native.index('internal MixerSnapshot Read(')]
assert 'Activate<IEndpointVolume>' in master and 'ApplyMaster(' in master
assert 'ISessionManager2' not in master and 'GetSessionEnumerator' not in master
assert 'AudioEndpoints.DefaultPlaybackId()' in master and 'Marshal.ReleaseComObject(device)' in master
assert 'Device = current.Device' in ab and '(int[])current.Bands.Clone()' in ab and '(int[])curve.Bands.Clone()' in ab
assert 'current.Device == device' in ab and 'a = b = null' in ab
assert 'Limiter = current.Limiter' in ab and 'Space = current.Space' in ab and 'Bypass = current.Bypass' in ab
assert 'CommitSnapshot(current, TuningComparison.Defaults(current)' in ab
assert ab.index('config = config.Write(configPath, next)') < ab.index('LoadTuning(next)')
assert 'history.Record(previous, next, 0)' in ab
assert 'profiles.' not in ab and 'outputTunings.' not in ab
assert 'Registry.CurrentUser' in startup and 'Registry.LocalMachine' not in startup
assert 'RegistryValueKind.String' in startup and 'key.DeleteValue(Entry, false)' in startup
assert 'StartupPreference.StartsInTray(args)' in program and 'if (startInTray) HideToTray();' in program
assert 'if (!startInTray) MessageBox.Show' in program and 'StartupPreference.Set(enable)' in startup
assert 'BuildStartupMenu()' in program and 'OpenAbout();' in program
assert 'Assembly.GetName().Version' in about and 'GPL-2.0-or-later' in about
assert 'https://sb-ssd-temps.proboards.com/thread/12/sb-audio-buff-privacy-policy' in about
assert 'new Size(450, 268)' in nano
w, h = 450 - 24, 268 - 16
assert w - 64 - 120 >= 160
assert w - 68 - 112 >= 180
assert w - 22 - 90 - 93 >= 125
assert h - sum((32,26,72,28,36)) >= 40
print("PASS: Nano master-only wiring and layout, A/B snapshots, restore/undo, opt-in tray launch and About.")
