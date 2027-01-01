"""Source-level mode ordering, coefficients and routing checks; native/managed
execution tested separately (managed execution requires Windows csc)."""
from pathlib import Path
import re

root = Path(__file__).resolve().parents[1]
read = lambda path: (root/path).read_text()
apo = read('Source/ApoConfig.cs')
native = read('Effects_Addon/Source/SpaceProcessor.h')
managed = read('Source/PhoneSpaceProcessor.cs')
program = read('Source/Program.cs')
plugin = read('Effects_Addon/Source/Plugin.cpp')
phone = read('Source/PhoneStreamDsp.cs')
recall = read('Source/OutputTunings.cs')
names = ['Off','Echo','Hallway','Amphitheater','ConcertHall','StudioRoom','Cathedral','StereoWidth']
for source in (apo,native):
    order = re.search(r'enum(?: class)? SpaceMode\s*\{([^}]+)\}',source).group(1)
    assert [m.strip() for m in order.split(',')]==names,order

for name, nname, times, scale, decay, damp in (
    ('ConcertHall','concertTimes',[32,49,72,104,137,185],1.26,2.1,.20),
    ('StudioRoom','studioTimes',[6,11,17,24,36,49],.55,.22,.32),
    ('Cathedral','cathedralTimes',[61,95,139,191,277,389],2.35,3.8,.13)
):
    nums=lambda s: [float(x) for x in re.findall(r'\d*\.?\d+',s)]
    native_times = re.search(r'float '+nname+r'\[\] = \{([^}]+)\}',native).group(1)
    managed_times = re.search(r'case SpaceMode\.'+name+r':\s*times = new\[\] \{([^}]+)\}',managed).group(1)
    assert nums(native_times)==nums(managed_times)==times
    ncase=re.search(r'case SpaceMode::'+name+r':[^\n]+',native).group(0)
    mcase=re.search(r'case SpaceMode\.'+name+r':\s*[^\n]+',managed).group(0)
    for key, v in [('combScale',scale),('decay',decay),('damp',damp)]:
        for case in (ncase,mcase):
            assert float(re.search(key+r' = (\d*\.?\d+)f',case).group(1))==v

assert 'SpaceEffects.PluginForMode(settings.Space)' in apo
assert '(int)SpaceMode.StereoWidth, out space' in apo and '(int)SpaceMode.StereoWidth, out space' in recall
assert 'bytes[0] > static_cast<unsigned char>(SpaceMode::StereoWidth)' in plugin
assert 'effectChoices.Items.AddRange(SpaceEffects.Names)' in program
assert 'expandedEffectsInstalled = folder != null && File.Exists(Path.Combine(folder, SpaceEffects.ExpandedPluginFile))' in program
assert 'if (layoutReady && !updating && !SpaceModeAvailable((SpaceMode)choice))' in program
assert 'PhoneSpaceProcessor.Mix(Space, SpaceAmount)' in phone
assert 'SpaceEffects.Name(tuning.Space)' in read('Source/PhoneSpeaker.cs')
assert 'mode == SpaceMode::StudioRoom ? .004f : .008f' in native
assert 'mode == SpaceMode.StudioRoom ? .004f : .008f' in managed
for s in (managed,native):
    assert '.375f * mid + side' in s and '.375f * mid - side' in s
assert 'SBABSpace19.dll' in read('Source/Build.cmd')
print('PASS: identical mode IDs, room parameters, wet mixes and width target, plugin validation/routing, phone UI/stream wiring and recall range.')
