"""Nominal layout budget and wiring checks for the WinForms UI refresh.
These checks do not render native Windows controls or replace DPI/manual testing."""
from pathlib import Path
import re

ROOT=Path(__file__).resolve().parents[1]
program=(ROOT/'Source/Program.cs').read_text()
phone=(ROOT/'Source/PhoneSpeaker.cs').read_text()
mixer=(ROOT/'Source/MixerWindow.cs').read_text()
graph=(ROOT/'Source/ResponseGraph.cs').read_text()
style=(ROOT/'Source/UiStyle.cs').read_text()
help_ui=(ROOT/'Source/HelpWindow.cs').read_text()
guide=(ROOT/'Source/UserGuide.txt').read_text()
build=(ROOT/'Source/Build.cmd').read_text()

for action in ('OpenSetup','OpenMixer','OpenPhoneSpeaker','OpenAudioDiagnostics','OpenHelp','HideToTray','RefreshDevices',
               'ConnectOrDetach','SignalCheck','ToggleLimiter','OpenEffectsSetup',
               'ApplyPreset','UndoTuning','SaveProfile','DeleteProfile',
               'RememberOutput','ForgetOutput','OpenSound','SaveScreenshot','ImportProfiles','ExportProfiles','ConfigureHotkeys'):
    assert re.search(r'ActionButton\([^\n]*\b'+action+r'\b',program) or re.search(r'ToolStripMenuItem\([^\n]*\b'+action+r'\b',program), f'Action unreachable: {action}'
for text in ('SectionTitle("Playback")','SectionTitle("Equalizer")','SectionTitle("Sound tuning")',
             'SectionTitle("Profiles")','spectrumSource.Items.AddRange','trim.Enabled = attached;',
             'BindSlider(control);','BindSlider(effectAmount);','BindSlider(balance);','BindSlider(slider);',
             'monoAudio.CheckedChanged','timer.Tick += delegate { timer.Stop(); Save(); }',
             'settingsMenu.Items.Add(appearance)'):
    assert text in program, text
for text in ('StartServer();','StopServer();','Clipboard.SetText(server.Url)',
             'RefreshTuning();','SetQr(PhoneQr.Create(server.Url))','ActiveSpectrum'):
    assert text in phone, text
for text in ('engine.Refresh();','slider.Scroll += delegate','mute.Click += delegate','engine.Set(id, group, volume, mute)'):
    assert text in mixer, text
assert 'Phone peak' in graph and 'Loopback peak' in graph and 'monitorSource' in graph

# Nominal logical pixels. Window chrome estimate of 16 x 39 at 100%.
# Actual control text and DPI wrapping must be checked on Windows.
for label, cw, ch in [('default',1140,820),('minimum',1020-16,780-39)]:
    width, height=cw-32,ch-22
    center=height-54-122-116-34
    content_h=center-8-16
    content_w=width-326-8-20
    graph_h=(content_h-34)*.51-9
    eq_slider_h=(content_h-34)*.49-48-4
    tone_h=(content_h-(26+24+34+33+24+23+30+29))/4
    assert content_w/15>=40, (label,'band width',content_w/15)
    assert graph_h>=155, (label,'graph height',graph_h)
    assert eq_slider_h>=100, (label,'slider travel',eq_slider_h)
    assert tone_h>=34, (label,'tone row',tone_h)
    assert width-20-365-137-114>=300, (label,'limiter status')
    assert width-(112+76+136+100+72+112)>=300, (label,'header title')
    print(f'{label}: EQ card {content_w:.0f}px, spectrum {graph_h:.0f}px, slider area {eq_slider_h:.0f}px, tone rows {tone_h:.0f}px')
# The phone header and footer must be independent docked siblings, not a
# nested auto-sized grid in a fixed row (the 0.9.32 clipping regression).
assert 'Name = "PhoneHeader", Dock = DockStyle.Top, Height = 64' in phone
assert 'Name = "PhoneBody", Dock = DockStyle.Fill' in phone
assert 'Name = "PhoneFooter", Dock = DockStyle.Bottom, Height = 34' in phone
assert 'Text = "Connected devices", AutoSize = false' in phone
assert 'Dock = DockStyle.Right, Width = 192' in phone
assert 'header.Controls.Add(title);\n            header.Controls.Add(manage);' in phone
assert 'Controls.Add(body);\n            Controls.Add(footer);\n            Controls.Add(header);\n            ResumeLayout(true);' in phone
assert 'body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));' in phone
assert 'var header = new TableLayoutPanel' not in phone
assert 'ClientSize = new Size(860, 650)' in phone
assert 'MinimumSize = SizeFromClientSize(new Size(790, 625))' in phone
for label,cw,ch in [('phone default',860,650),('phone minimum',790,625),('phone tall',840,720)]:
    w,h=cw-32,ch-22-64-34
    status_h=h-20-sum((27,23,36,23,36,32,48,37,37,37))
    assert w-264-8-24>=450
    assert status_h>=80
    assert h-20-34-220-35-45-30>=90
    assert 64-3-12>=38 and w-192>=300
    print(f'{label}: header 64px with 12px bottom gap, connection/status {status_h:.0f}px, QR card {h:.0f}px')
print('PASS: nominal minimum/default layout budgets and retained UI wiring.')

# Reuse the earlier flow layout for BOTH the button and status, rather than
# mounting them in nested/fixed table columns where the text disappeared.
for snippet in ('UiStyle.AppendLimiterControls(audioActions, applyLimiter, reductionMeter, limiterStatus, skin)',
                'playback.Controls.Add(audioActions, 0, 2)',
                'new ReadableButton {',
                'applyLimiter.Text = attached && config.Settings.Limiter ? "Disable limiter" : "Apply limiter"',
                'if (keyData == Keys.F1)'):
    assert snippet in program, snippet
assert 'playbackTools' not in program
for snippet in ('toggle.AutoSize = true;', 'meter.Height = 10;',
                'readout.AutoSize = true;', 'row.Controls.Add(toggle);',
                'row.Controls.Add(meter);', 'row.Controls.Add(readout);'):
    assert snippet in style, snippet
assert 'args.Graphics.DrawString(Text, Font, brush, caption, format)' in style
assert 'button.Enabled ? skin.Text : skin.Muted' in style
assert 'OnTextChanged' in style and 'OnEnabledChanged' in style
assert 'window.Show(this)' in help_ui and 'ShowDialog' not in help_ui
assert 'article.ReadOnly = true' in help_ui and 'article.DetectUrls = false' in help_ui
assert 'GetManifestResourceStream("SBAB.UserGuide.txt")' in help_ui
assert '/resource:UserGuide.txt,SBAB.UserGuide.txt' in build
chapters=re.split(r'^## ',guide,flags=re.M)[1:]
expected=['Getting started','Equalizer and tone','Effects and limiter','Balance and mono',
          'Presets and recall','Live spectrum','Per-app mixer','Phone speaker',
          'Phone devices and reconnect','Phone sync and remote','Phone auto-start',
          'Audio diagnostics','Settings and tray','Troubleshooting']
assert [c.splitlines()[0] for c in chapters]==expected
assert all(len(c.splitlines())>5 for c in chapters)
for index,terms in [(7,['Copy','Sleep timer','up to six','Trusted']),
                    (8,['Connected devices','Disconnect selected','1, 2, 4, 8 and 12 seconds','47851','Network Good/Fair/Poor']),
                    (9,['Synchronized · 600 ms','Sync delay adjustment','Allow phone remote control','Stop PC server']),
                    (10,['Start saved server with SBAB','Private network','new QR','Start with Windows'])]:
    for term in terms:
        assert term.lower() in chapters[index].lower(), (expected[index],term)

assert 'F1' in guide and 'private networks only' in guide and '1.0.0' in guide
for label,cw,ch in [('help default',850,580),('help minimum',680-16,440-39)]:
    assert cw-32-206>=400, (label,'reading pane')
    assert ch-32-42-46>=230, (label,'reading height')
print('PASS: flow-based limiter row, caption wiring, header Help/F1, all fourteen technical guide topics and Help layout budgets.')
